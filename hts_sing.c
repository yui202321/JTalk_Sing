/* hts_sing.c - hts_engine API 1.10 に「歌わせる」ための入口を足す。公式のソースは変えていない。
   ラベル → 状態の長さ → [長さ・有声/無声を書き換え] → 線の生成 → [F0・声色を書き換え] → 音 */
#include <stdlib.h>
#include <string.h>
#include <locale.h>
#include <setjmp.h>
#include <math.h>
#include "HTS_hidden.h"
#include "HTS_engine.h"
#define X __declspec(dllexport)
#define GV_LIMIT 0.5          /* 声色。声ごとの幅の何倍まで動かしてよいか */
#define GV_LIMIT_POWER 0.3    /* 音量 */

static HTS_Engine e;
static int opened = 0;
static jmp_buf trap;

/* hts_engine は致命的なエラーで exit() を呼ぶ。アプリごと消えないように、ここへ来させる (build.bat の /Dexit=sing_exit) */
void sing_exit(int code) { longjmp(trap, code ? code : 1); }

X int sing_open(const char *utf8_path)
{
   char *v[1];
   setlocale(LC_CTYPE, ".UTF8");        /* 日本語のパスを開けるようにする */
   if (opened) HTS_Engine_clear(&e);
   opened = 0;
   HTS_Engine_initialize(&e);
   if (setjmp(trap)) return 0;
   v[0] = (char *) utf8_path;
   opened = HTS_Engine_load(&e, v, 1) ? 1 : 0;
   return opened;
}

/* 標本化周波数, 1 コマの標本数, 状態の数, 系統の数, 音量が対数か */
X void sing_info(int *o)
{
   o[0] = (int) e.condition.sampling_frequency;
   o[1] = (int) e.condition.fperiod;
   o[2] = (int) HTS_Engine_get_nstate(&e);
   o[3] = (int) HTS_Engine_get_nstream(&e);
   o[4] = (e.condition.stage == 0 || e.condition.use_log_gain) ? 1 : 0;
}

X void sing_beta(double beta) { HTS_Engine_set_beta(&e, beta); }

/* ラベルを渡す。戻り値 = 状態の総数 (0 = 失敗) */
X int sing_labels(char **labels, int n)
{
   if (setjmp(trap)) return 0;
   HTS_Engine_refresh(&e);
   return HTS_Engine_generate_state_sequence_from_strings(&e, labels, n) ? (int) e.sss.total_state : 0;
}

/* 話すときの長さ [コマ] と、声が出る確率 */
X void sing_get_states(int *dur, double *msd)
{
   size_t i;
   for (i = 0; i < e.sss.total_state; i++) {
      dur[i] = (int) e.sss.duration[i];
      msd[i] = e.sss.sstream[1].msd ? e.sss.sstream[1].msd[i] : 1.0;
   }
}

/* 話し声らしい変化の幅に広げる処理 (GV) は、「あー」と伸ばすだけのような変化の少ない歌では広げすぎて、
   音が割れたり暴走したりする。GV なしの線からの離れ方に、声ごとの幅 (GV の平均) に合わせた上限を付ける。 */
static int params_limited_gv(void)
{
   HTS_SStream *ss = &e.sss.sstream[0];
   HTS_PStream *p;
   size_t i, f, k, d, F = e.sss.total_frame;
   double *base;
   HTS_Boolean *sw;
   int ok;

   if (!ss->gv_switch || !ss->gv_mean) return HTS_Engine_generate_parameter_sequence(&e);
   d = ss->vector_length;
   sw = (HTS_Boolean *) malloc(e.sss.total_state * sizeof(HTS_Boolean));
   base = (double *) malloc(F * d * sizeof(double));
   if (!sw || !base) { free(sw); free(base); return 0; }
   memcpy(sw, ss->gv_switch, e.sss.total_state * sizeof(HTS_Boolean));
   for (i = 0; i < e.sss.total_state; i++) ss->gv_switch[i] = FALSE;
   ok = HTS_Engine_generate_parameter_sequence(&e);
   if (ok) {
      p = &e.pss.pstream[0];
      for (f = 0; f < F; f++) memcpy(base + f * d, p->par[f], d * sizeof(double));
      HTS_PStreamSet_clear(&e.pss);
      memcpy(ss->gv_switch, sw, e.sss.total_state * sizeof(HTS_Boolean));
      ok = HTS_Engine_generate_parameter_sequence(&e);
   }
   if (ok) {
      p = &e.pss.pstream[0];
      for (f = 0; f < F; f++)
         for (k = 0; k < d; k++) {
            double x0 = base[f * d + k], lim = (k == 0 ? GV_LIMIT_POWER : GV_LIMIT) * sqrt(ss->gv_mean[k]) + 1e-9, dx = p->par[f][k] - x0;
            p->par[f][k] = dx == dx ? x0 + lim * tanh(dx / lim) : x0;
         }
   }
   free(sw); free(base);
   return ok;
}

/* 歌う長さと、有声 (1) / 無声 (0) を決めて、線を生成する。戻り値 = コマ数 */
X int sing_generate(const int *dur, const int *voiced)
{
   size_t i, t = 0;
   for (i = 0; i < e.sss.total_state; i++) {
      e.sss.duration[i] = dur[i];
      t += dur[i];
      if (e.sss.sstream[1].msd) e.sss.sstream[1].msd[i] = voiced[i] ? 1.0 : 0.0;
   }
   e.sss.total_frame = t;
   if (setjmp(trap)) return 0;
   return params_limited_gv() ? (int) t : 0;
}

X int sing_dim(int s) { return (int) e.pss.pstream[s].vector_length; }

/* 生成した線を読む / 書く。a は コマ×次元。s=0 声色、s=1 F0 (log Hz)。F0 の無声のコマは飛ばす */
X void sing_par(int s, double *a, int write)
{
   HTS_PStream *p = &e.pss.pstream[s];
   size_t f, k, m = 0, d = p->vector_length;
   for (f = 0; f < e.pss.total_frame; f++) {
      if (p->msd_flag && !p->msd_flag[f]) {
         if (!write) for (k = 0; k < d; k++) a[f * d + k] = HTS_NODATA;
         continue;
      }
      for (k = 0; k < d; k++) {
         if (write) p->par[m][k] = a[f * d + k];
         else a[f * d + k] = p->par[m][k];
      }
      m++;
   }
}

/* 音にする。戻り値 = 標本数 */
X int sing_synth(void)
{
   if (setjmp(trap)) return 0;
   return HTS_Engine_generate_sample_sequence(&e) ? (int) HTS_Engine_get_nsamples(&e) : 0;
}

X void sing_wave(double *y)
{
   size_t i, n = HTS_Engine_get_nsamples(&e);
   for (i = 0; i < n; i++) y[i] = HTS_Engine_get_generated_speech(&e, i);
}
