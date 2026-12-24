// JTalk Sing — UST と .htsvoice から歌声の WAV を作る (Open JTalk 用の声に歌わせる、非公式のソフト)
//   画面:       JTalkSing.exe
//   コマンド:   JTalkSing.exe 曲.ust 声.htsvoice 出力.wav [キー] [ビブラート%]
// 流れ: UST → かな → 音素 → ラベル → 長さを決める → F0 と声色を決める → 音 (hts_sing.dll)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class SingException : Exception { public SingException(string m) : base(m) { } }

// ============================================================ 楽譜
class Seg { public double Start, Dur; public int Note; }              // 1 つの高さ
class Mora                                                             // 1 つの音 (「ー」は前の音につながる)
{
    public string Kana, Cons, Vowel;
    public List<Seg> Segs = new List<Seg>();
    public double Start { get { return Segs[0].Start; } }
    public double End { get { return Segs[Segs.Count - 1].Start + Segs[Segs.Count - 1].Dur; } }
    public double Dur { get { return End - Start; } }
}
class Score { public List<List<Mora>> Lines = new List<List<Mora>>(); public double Seconds; public List<string> Unknown = new List<string>(); }

static class Ust
{
    // かな → 子音・母音 (Open JTalk と同じ音素)
    static readonly Dictionary<string, string[]> Table = MakeTable();
    static Dictionary<string, string[]> MakeTable()
    {
        const string s =
            "あ:a い:i う:u え:e お:o ぁ:a ぃ:i ぅ:u ぇ:e ぉ:o か:k,a き:k,i く:k,u け:k,e こ:k,o が:g,a ぎ:g,i ぐ:g,u げ:g,e ご:g,o " +
            "さ:s,a し:sh,i す:s,u せ:s,e そ:s,o ざ:z,a じ:j,i ず:z,u ぜ:z,e ぞ:z,o た:t,a ち:ch,i つ:ts,u て:t,e と:t,o " +
            "だ:d,a ぢ:j,i づ:z,u で:d,e ど:d,o な:n,a に:n,i ぬ:n,u ね:n,e の:n,o は:h,a ひ:h,i ふ:f,u へ:h,e ほ:h,o " +
            "ば:b,a び:b,i ぶ:b,u べ:b,e ぼ:b,o ぱ:p,a ぴ:p,i ぷ:p,u ぺ:p,e ぽ:p,o ま:m,a み:m,i む:m,u め:m,e も:m,o " +
            "や:y,a ゆ:y,u よ:y,o ら:r,a り:r,i る:r,u れ:r,e ろ:r,o わ:w,a を:o ゔ:v,u ん:N っ:cl ゐ:i ゑ:e ゃ:y,a ゅ:y,u ょ:y,o ゎ:w,a " +
            "きゃ:ky,a きゅ:ky,u きょ:ky,o きぇ:ky,e ぎゃ:gy,a ぎゅ:gy,u ぎょ:gy,o ぎぇ:gy,e しゃ:sh,a しゅ:sh,u しょ:sh,o しぇ:sh,e " +
            "じゃ:j,a じゅ:j,u じょ:j,o じぇ:j,e ぢゃ:j,a ぢゅ:j,u ぢょ:j,o ちゃ:ch,a ちゅ:ch,u ちょ:ch,o ちぇ:ch,e " +
            "にゃ:ny,a にゅ:ny,u にょ:ny,o にぇ:ny,e ひゃ:hy,a ひゅ:hy,u ひょ:hy,o ひぇ:hy,e びゃ:by,a びゅ:by,u びょ:by,o びぇ:by,e " +
            "ぴゃ:py,a ぴゅ:py,u ぴょ:py,o ぴぇ:py,e みゃ:my,a みゅ:my,u みょ:my,o みぇ:my,e りゃ:ry,a りゅ:ry,u りょ:ry,o りぇ:ry,e " +
            "ふぁ:f,a ふぃ:f,i ふぇ:f,e ふぉ:f,o つぁ:ts,a つぃ:ts,i つぇ:ts,e つぉ:ts,o てぃ:t,i とぅ:t,u てゅ:ty,u " +
            "でぃ:d,i どぅ:d,u でゅ:dy,u うぃ:w,i うぇ:w,e うぉ:w,o ゔぁ:v,a ゔぃ:v,i ゔぇ:v,e ゔぉ:v,o " +
            "すぃ:s,i ずぃ:z,i いぇ:y,e くぁ:kw,a くぃ:kw,i くぇ:kw,e くぉ:kw,o ぐぁ:gw,a";
        var d = new Dictionary<string, string[]>();
        foreach (var x in s.Split(' '))
        {
            var kv = x.Split(':'); var p = kv[1].Split(',');
            d[kv[0]] = p.Length == 2 ? p : new[] { "", p[0] };
        }
        return d;
    }
    public static IEnumerable<string> AllKana() { return Table.Keys; }
    public static string[] Lookup(string k) { return Table[k]; }

    static readonly HashSet<string> Rest = new HashSet<string> { "", "r", "R", "Ｒ", "rest", "pau", "sil", "息", "吸", "br", "・" };

    // 歌詞の欄から、かなを取り出す。連続音 (a か)、頭の「- 」、後ろの飾り (か2, か↑) に対応
    static List<string> Kana(string lyric)
    {
        string s = lyric.Trim().Normalize(NormalizationForm.FormKC);
        int sp = s.LastIndexOf(' ');
        if (sp >= 0) s = s.Substring(sp + 1);
        var b = new StringBuilder();
        foreach (char c0 in s)
        {
            char c = c0;
            if (c >= 'ァ' && c <= 'ヶ') c = (char)(c - 0x60);        // カタカナ → ひらがな
            if (c == 'ゕ') c = 'か'; if (c == 'ゖ') c = 'け';
            b.Append(c);
        }
        s = b.ToString();
        var o = new List<string>();
        for (int i = 0; i < s.Length;)
        {
            if (i + 1 < s.Length && Table.ContainsKey(s.Substring(i, 2))) { o.Add(s.Substring(i, 2)); i += 2; }
            else if (Table.ContainsKey(s.Substring(i, 1))) { o.Add(s.Substring(i, 1)); i++; }
            else if (s[i] == 'ー' || s[i] == '-' && s.Length == 1 || s[i] == '+') { o.Add("ー"); i++; }
            else if (o.Count == 0) i++;                              // 前の飾りは飛ばす
            else break;                                              // 後ろの飾りは読まない
        }
        return o;
    }

    static string Decode(byte[] b)
    {
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return Encoding.GetEncoding(932).GetString(b); }
    }

    static bool Num(string s, out double v) { return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v); }

    public static Score Read(string path, int key)
    {
        string text = Decode(File.ReadAllBytes(path));
        if (text.IndexOf("[#", StringComparison.Ordinal) < 0) throw new SingException("UST ファイルではないようです。");
        double tempo = 120, pos = 0; var sc = new Score(); List<Mora> cur = null; string head = null;
        var d = new Dictionary<string, string>();
        Action flush = () =>
        {
            if (head == null) return;
            string t; double v;
            if (d.TryGetValue("Tempo", out t) && Num(t, out v) && v >= 10 && v <= 1000) tempo = v;
            int no; if (!int.TryParse(head, out no)) return;          // 音符は [#0000] の形だけ
            double len = 480, nn = 60; string ly;
            if (d.TryGetValue("Length", out t) && Num(t, out v)) len = Math.Max(v, 0);
            if (d.TryGetValue("NoteNum", out t) && Num(t, out v)) nn = v;
            if (!d.TryGetValue("Lyric", out ly)) ly = "R";
            double dur = len / 480 * 60 / tempo; int note = Math.Min(Math.Max((int)nn + key, 12), 120);
            if (dur <= 0) return;
            ly = ly.Trim(); bool rest = Rest.Contains(ly.Substring(ly.LastIndexOf(' ') + 1));      // 連続音の「a R」も休み
            var ks = rest ? new List<string>() : Kana(ly);
            if (ks.Count == 0)
            {
                if (!rest && !sc.Unknown.Contains(ly)) sc.Unknown.Add(ly);
                cur = null;
            }
            for (int i = 0; i < ks.Count; i++)                        // 1 音符に 2 文字以上あれば、等分する
            {
                var sg = new Seg { Start = pos + dur * i / ks.Count, Dur = dur / ks.Count, Note = note };
                if (ks[i] == "ー") { if (cur != null) cur[cur.Count - 1].Segs.Add(sg); continue; }
                if (cur == null || cur.Count >= 90) { cur = new List<Mora>(); sc.Lines.Add(cur); }
                var p = Table[ks[i]];
                var m = new Mora { Kana = ks[i], Cons = p[0], Vowel = p[1] }; m.Segs.Add(sg); cur.Add(m);
            }
            pos += dur;
        };
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r');
            if (l.StartsWith("[#", StringComparison.Ordinal)) { flush(); int e = l.IndexOf(']'); head = e > 2 ? l.Substring(2, e - 2) : ""; d.Clear(); }
            else { int q = l.IndexOf('='); if (q > 0) d[l.Substring(0, q)] = l.Substring(q + 1); }
        }
        flush();
        sc.Seconds = pos;
        if (sc.Lines.Count == 0) throw new SingException("歌える音符がありません。歌詞が ひらがな / カタカナ か確かめてください。");
        return sc;
    }
}

// ============================================================ ラベル (Open JTalk と同じ形)
static class FullLabel
{
    // 1 行を、平らなアクセント句 1 つとして書く。高さは楽譜で決めるので、アクセントは使わない
    public static List<string> Make(List<Mora> L, out List<string> ph, out List<int> nucleus)
    {
        ph = new List<string> { "sil" }; nucleus = new List<int>(); var mo = new List<int> { -1 };
        for (int m = 0; m < L.Count; m++)
        {
            if (L[m].Cons != "") { ph.Add(L[m].Cons); mo.Add(m); }
            nucleus.Add(ph.Count); ph.Add(L[m].Vowel); mo.Add(m);
        }
        ph.Add("sil"); mo.Add(-1);
        int M = L.Count, n = ph.Count, W = (M + 4) / 5;               // 5 モーラずつを 1 語とみなす
        int c49 = Math.Min(M, 49), c99 = Math.Min(M, 99), c199 = Math.Min(M, 199);
        var o = new List<string>(); var P = ph;
        Func<int, string> at = i => i < 0 || i >= n ? "xx" : P[i];
        for (int i = 0; i < n; i++)
        {
            bool first = i == 0, last = i == n - 1, sil = first || last; int m = mo[i], w = m / 5;
            var b = new StringBuilder();
            b.AppendFormat("{0}^{1}-{2}+{3}={4}", at(i - 2), at(i - 1), at(i), at(i + 1), at(i + 2));
            if (sil) b.Append("/A:xx+xx+xx");
            else b.AppendFormat("/A:{0}+{1}+{2}", Math.Max(m + 1 - M, -49), Math.Min(m + 1, 49), Math.Min(M - m, 49));
            b.Append(last && W > 1 || !sil && w > 0 ? "/B:02-xx_xx" : "/B:xx-xx_xx");
            b.Append(sil ? "/C:xx_xx+xx" : "/C:02_xx+xx");
            b.Append(W > 1 && (first || !sil && w < W - 1) ? "/D:02+xx_xx" : "/D:xx+xx_xx");
            b.Append(last ? "/E:" + c49 + "_" + c49 + "!0_0-xx" : "/E:xx_xx!xx_xx-xx");
            b.Append(sil ? "/F:xx_xx#xx_xx@xx_xx|xx_xx" : "/F:" + c49 + "_" + c49 + "#0_0@1_1|1_" + c99);
            b.Append(first ? "/G:" + c49 + "_" + c49 + "%0_0_xx" : "/G:xx_xx%xx_xx_xx");
            b.Append(last ? "/H:1_" + c99 : "/H:xx_xx");
            b.Append(sil ? "/I:xx-xx@xx+xx&xx-xx|xx+xx" : "/I:1-" + c99 + "@1+1&1-1|1+" + c199);
            b.Append(first ? "/J:1_" + c99 : "/J:xx_xx");
            b.Append("/K:1+1-" + c199);
            o.Add(b.ToString());
        }
        return o;
    }
}

// ============================================================ 歌わせる
class SingOptions { public int Key; public double Vibrato = 1.0; }

static class Singer
{
    const string DLL = "hts_sing.dll";
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int sing_open(byte[] path);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern void sing_info(int[] o);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern void sing_beta(double b);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int sing_labels(IntPtr[] l, int n);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern void sing_get_states(int[] dur, double[] msd);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int sing_generate(int[] dur, int[] voiced);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int sing_dim(int s);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern void sing_par(int s, double[] a, int write);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern int sing_synth();
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] static extern void sing_wave(double[] y);

    public static int SR, NS; static double FP; static bool logGain;

    static readonly HashSet<string> Sonorant = new HashSet<string>("m n r y w my ny ry".Split(' '));        // いつも声が出る子音
    static readonly HashSet<string> VoicedCons = new HashSet<string>("g z b d j gy by dy v gw".Split(' ')); // 声の出方は声のデータに任せる
    static readonly Dictionary<string, double> ConsGain = new Dictionary<string, double> {                  // 弱い子音は上げ、刺さる子音は下げる [dB]
        {"k",2},{"ky",2},{"kw",2},{"p",2},{"py",2},{"h",2},{"hy",2},{"f",2},{"t",1},{"g",1},{"z",1},{"b",1},{"d",1},{"gy",1},{"by",1},{"dy",1},
        {"v",1},{"gw",1},{"s",-3},{"sh",-6},{"ch",-7},{"ts",-5},{"j",-1},{"ty",-1} };

    public static void Open(string voice)
    {
        byte[] h = new byte[4096]; int got;
        using (var f = File.OpenRead(voice)) got = f.Read(h, 0, h.Length);
        string t = Encoding.ASCII.GetString(h, 0, got);
        if (!t.StartsWith("[GLOBAL]", StringComparison.Ordinal)) throw new SingException("声のファイル (.htsvoice) ではないか、古い形式です。");
        if (t.IndexOf("HTS_TTS_JPN", StringComparison.Ordinal) < 0) throw new SingException("日本語 (Open JTalk 用) の声ではないので、使えません。");
        if (sing_open(Encoding.UTF8.GetBytes(Path.GetFullPath(voice) + "\0")) == 0) throw new SingException("声のファイルを読めませんでした。壊れているかもしれません。");
        var o = new int[5]; sing_info(o); SR = o[0]; NS = o[2]; FP = (double)o[1] / o[0]; logGain = o[4] == 1;
        if (o[3] < 2) throw new SingException("この声の形式には対応していません。");
        sing_beta(0.1);
    }

    // ガウスぼかし (端は折り返し)
    static double[] Blur(double[] x, double s)
    {
        int r = (int)(4 * s + .5), n = x.Length; if (r < 1 || n == 0) return (double[])x.Clone();
        var k = new double[2 * r + 1]; double sum = 0;
        for (int i = -r; i <= r; i++) sum += k[i + r] = Math.Exp(-.5 * i * i / (s * s));
        var y = new double[n];
        for (int i = 0; i < n; i++)
        {
            double v = 0;
            for (int j = -r; j <= r; j++)
            {
                int q = i + j; if (q < 0 || q >= n) { q = ((q % (2 * n)) + 2 * n) % (2 * n); if (q >= n) q = 2 * n - 1 - q; }
                v += x[q] * k[j + r];
            }
            y[i] = v / sum;
        }
        return y;
    }
    static double Clip(double x, double a, double b) { return x < a ? a : x > b ? b : x; }
    static double[] Noise(Random r, int n)
    {
        var y = new double[n];
        for (int i = 0; i < n; i++) y[i] = Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
        return y;
    }

    // 状態の長さを合計 T コマにする。hold があれば、伸びる分はその状態 (母音の真ん中) だけに足す
    static int[] Fit(int[] d, int off, int T, int hold)
    {
        T = Math.Max(T, NS); var w = new double[NS]; double sum = 0;
        for (int i = 0; i < NS; i++) sum += d[off + i];
        for (int i = 0; i < NS; i++) w[i] = hold >= 0 && T > sum ? d[off + i] + (i == hold ? T - sum : 0) : d[off + i] * T / Math.Max(sum, 1);
        sum = 0; for (int i = 0; i < NS; i++) sum += w[i] = Math.Max(w[i], 1);
        var o = new int[NS]; double c = 0; int p = 0;
        for (int i = 0; i < NS; i++) { c += w[i]; int q = (int)Math.Round(c * T / sum); o[i] = q - p; p = q; }
        while (o.Min() < 1) { o[Array.IndexOf(o, o.Min())]++; o[Array.IndexOf(o, o.Max())]--; }
        return o;
    }

    // 1 行を歌う。t0 = 波形の始まりの時刻 [秒]
    static double[] Line(List<Mora> L, int seed, double mid, SingOptions op, out double t0)
    {
        List<string> ph; List<int> nu; var lab = FullLabel.Make(L, out ph, out nu); int n = ph.Count;
        var ptr = lab.Select(x => Marshal.StringToHGlobalAnsi(x)).ToArray(); int S;
        try { S = sing_labels(ptr, n); } finally { foreach (var p in ptr) Marshal.FreeHGlobal(p); }
        if (S != n * NS) throw new SingException("この声では「" + string.Concat(L.Select(x => x.Kana).Take(10)) + "…」を歌えませんでした。");
        var d0 = new int[S]; var msd = new double[S]; sing_get_states(d0, msd);

        // --- 長さ: 子音は拍の前に出し、母音が拍の頭で始まる ---
        var con = new double[nu.Count];
        for (int m = 0; m < nu.Count; m++)
        {
            int a = m > 0 ? nu[m - 1] + 1 : 1; double c = 0; for (int q = a * NS; q < nu[m] * NS; q++) c += d0[q];
            c *= FP * 1.1; con[m] = m > 0 ? Math.Min(c, .45 * L[m - 1].Dur) : c;
        }
        double org = L[0].Start - con[0] - .12; t0 = org;
        Func<double, int> fr = t => (int)Math.Round((t - org) / FP);
        var dur = new int[S]; int pos = 0; var spans = new int[nu.Count][];
        Action<int, int, int> put = (i, T, hold) => { var o = Fit(d0, i * NS, T, hold); Array.Copy(o, 0, dur, i * NS, NS); pos += o.Sum(); };
        put(0, fr(L[0].Start - con[0]), -1);
        for (int m = 0; m < nu.Count; m++)
        {
            int i = nu[m]; if (L[m].Cons != "") put(i - 1, fr(L[m].Start) - pos, -1);
            double e = L[m].End - (m + 1 < nu.Count ? con[m + 1] : Math.Min(.05, .2 * L[m].Dur));
            int s = pos; put(i, fr(e) - pos, NS / 2); spans[m] = new[] { s, pos };
        }
        put(n - 1, Math.Max((int)(.15 / FP), NS), -1);

        // --- 有声 / 無声: 母音は必ず声を出す (「です」の「す」のように母音が消えるのを防ぐ) ---
        var vo = new int[S];
        for (int i = 1; i < n - 1; i++) for (int q = i * NS; q < (i + 1) * NS; q++)
                vo[q] = ph[i] == "cl" ? 0 : nu.BinarySearch(i) >= 0 || Sonorant.Contains(ph[i]) ? 1 : VoicedCons.Contains(ph[i]) && msd[q] > .5 ? 1 : 0;
        int F = sing_generate(dur, vo); if (F == 0) throw new SingException("声の線を作れませんでした。");

        // --- F0: 楽譜から 1 コマずつ描く ---
        var rnd = new Random(seed * 7919 + 17); var raw = new double[F]; var segs = L.SelectMany(x => x.Segs).ToList(); int si = 0;
        for (int f = 0; f < F; f++)
        {
            double t = f * FP + org; while (si + 1 < segs.Count && t >= segs[si + 1].Start - .03) si++;
            raw[f] = segs[si].Note;
        }
        var nt = Blur(raw, .028 / FP); var soft = Blur(nt, .05 / FP); var vib = new double[F];
        foreach (var g in segs)
        {
            if (g.Dur <= .5) continue;                                // 長い音にだけビブラート
            for (int f = Math.Max(0, fr(g.Start + .28)); f < Math.Min(F, fr(g.Start + g.Dur)); f++)
            {
                double z = f * FP + org - g.Start; if (z < .28) continue;
                vib[f] += Clip((z - .28) / .35, 0, 1) * Clip((g.Dur - z) / .1, 0, 1) * Math.Sin(2 * Math.PI * 5.6 * (z - .28));
            }
        }
        var wob = Blur(Noise(rnd, F), .06 / FP); double ws = Math.Sqrt(wob.Average(x => x * x)) + 1e-9; var lf = new double[F];
        for (int f = 0; f < F; f++)
        {
            double t = f * FP + org, p = nt[f] + .35 * (nt[f] - soft[f]);                   // 音の渡りで、少しだけ行き過ぎる
            p += -.8 * Math.Exp(-Clip(t - L[0].Start, 0, 9) / .06) + .4 * op.Vibrato * vib[f] + .06 * wob[f] / ws;
            lf[f] = Math.Log(440) + (p - 69) / 12 * Math.Log(2);
        }
        sing_par(1, lf, 1);

        // --- 声色と強さ ---
        int K = sing_dim(0); var mc = new double[F * K]; sing_par(0, mc, 0); var gain = new double[F]; int fpos = 0;
        for (int i = 0; i < n; i++)
        {
            int len = 0; for (int q = i * NS; q < (i + 1) * NS; q++) len += dur[q];
            double g; if (ConsGain.TryGetValue(ph[i], out g)) for (int f = fpos; f < fpos + len; f++) gain[f] += g;
            fpos += len;
        }
        var sd = new double[K];
        for (int k = 1; k < Math.Min(13, K); k++)
        {
            double a = 0, b = 0; for (int f = 0; f < F; f++) { a += mc[f * K + k]; b += mc[f * K + k] * mc[f * K + k]; }
            sd[k] = Math.Sqrt(Math.Max(b / F - a / F * (a / F), 0));
        }
        for (int m = 0; m < spans.Length; m++)                        // 伸ばす音: 声が止まって聞こえないよう、声色を少し揺らす
        {
            int a = spans[m][0], b = Math.Min(spans[m][1], F), len = b - a; if (len * FP < .3 || L[m].Vowel == "cl") continue;
            for (int k = 1; k < Math.Min(13, K); k++)
            {
                var w = Blur(Noise(rnd, len), .07 / FP); double s = Math.Sqrt(w.Average(x => x * x)) + 1e-9;
                for (int f = 0; f < len; f++) mc[(a + f) * K + k] += w[f] / s * .05 * sd[k] * Clip(f * FP / .12, 0, 1) * Clip((len - 1 - f) * FP / .08, 0, 1);
            }
            for (int f = 0; f < len; f++) gain[a + f] += 1.2 * Math.Sin(Math.PI * f / Math.Max(len - 1, 1)) - .5;
        }
        for (int f = 0; f < F; f++) gain[f] += .6 * op.Vibrato * vib[f] + .12 * Clip(raw[f] - mid, -8, 10);
        gain = Blur(gain, 2);
        for (int f = 0; f < F; f++) if (logGain) mc[f * K] += gain[f] / 8.686; else mc[f * K] *= Math.Pow(10, gain[f] / 20);
        sing_par(0, mc, 1);

        int N = sing_synth(); if (N == 0) throw new SingException("音を作れませんでした。");
        var y = new double[N]; sing_wave(y); int fade = Math.Min((int)(.005 * SR), N / 2);
        for (int i = 0; i < fade; i++) { y[i] *= (double)i / fade; y[N - 1 - i] *= (double)i / fade; }
        for (int i = 0; i < N; i++) { if (double.IsNaN(y[i]) || double.IsInfinity(y[i])) y[i] = 0; y[i] /= 32768; }
        return y;
    }

    // 二乗平均の包み (両側に ±w/2 の窓)
    static double[] Envelope(double[] y, int w)
    {
        int n = y.Length; var c = new double[n + 1]; for (int i = 0; i < n; i++) c[i + 1] = c[i] + y[i] * y[i];
        var r = new double[n]; for (int i = 0; i < n; i++) { int a = Math.Max(0, i - w / 2), b = Math.Min(n, i + w / 2 + 1); r[i] = Math.Sqrt((c[b] - c[a]) / (b - a)); }
        return r;
    }
    static void BoxSmooth(double[] g, int w)
    {
        int n = g.Length; var c = new double[n + 1]; for (int i = 0; i < n; i++) c[i + 1] = c[i] + g[i];
        for (int i = 0; i < n; i++) { int a = Math.Max(0, i - w / 2), b = Math.Min(n, i + w / 2 + 1); g[i] = (c[b] - c[a]) / (b - a); }
    }
    static double Percentile(List<double> v, double p) { if (v.Count == 0) return 0; v.Sort(); return v[(int)((v.Count - 1) * p)]; }

    // 急に大きくなる所を抑えて、音量をそろえる
    static void Level(double[] y)
    {
        foreach (var st in new[] { new[] { .06, .5, .6 }, new[] { .008, .5, 2.0 } })          // {窓[秒], 分位, 比 (0.6 = ゆるく / 2 倍を上限)}
        {
            var r = Envelope(y, (int)(st[0] * SR)); var act = new List<double>(); for (int i = 0; i < r.Length; i += 64) if (r[i] > 1e-4) act.Add(r[i]);
            double top = Percentile(act, .9); act.RemoveAll(x => x < top * .05); if (act.Count == 0) return;
            double med = Percentile(act, st[1]); bool hard = st[2] > 1; double lim = med * (hard ? st[2] : 1.1);
            var g = new double[y.Length];
            for (int i = 0; i < y.Length; i++) g[i] = r[i] > lim ? (hard ? lim / r[i] : Math.Pow(lim / r[i], st[2])) : 1;
            BoxSmooth(g, (int)(st[0] * SR * .7));
            for (int i = 0; i < y.Length; i++) y[i] *= g[i];
        }
        double pk = y.Max(x => Math.Abs(x)); if (pk > 0) for (int i = 0; i < y.Length; i++) y[i] *= .9 / pk;
    }

    public static double[] Sing(Score sc, SingOptions op, Action<double> progress)
    {
        var notes = sc.Lines.SelectMany(l => l).SelectMany(m => m.Segs).Select(s => (double)s.Note).ToList(); double mid = Percentile(notes, .5);
        double shift = sc.Lines[0][0].Start < .35 ? .5 : 0;           // 曲の頭すぐに歌が始まるなら、最初の子音が切れないように無音を足す
        var Y = new double[(int)((sc.Seconds + shift + .5) * SR)];
        for (int k = 0; k < sc.Lines.Count; k++)
        {
            double t0; var y = Line(sc.Lines[k], k, mid, op, out t0); int s = (int)Math.Round((t0 + shift) * SR);
            for (int i = Math.Max(0, -s); i < y.Length && s + i < Y.Length; i++) Y[s + i] += y[i];
            if (progress != null) progress((k + 1.0) / sc.Lines.Count);
        }
        Level(Y); LeadSilence = shift; return Y;
    }
    public static double LeadSilence;

    public static void Save(string path, double[] y)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            Action<string> tag = s => w.Write(Encoding.ASCII.GetBytes(s));
            tag("RIFF"); w.Write(36 + y.Length * 2); tag("WAVEfmt "); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
            tag("data"); w.Write(y.Length * 2); var b = new byte[y.Length * 2];
            for (int i = 0; i < y.Length; i++) { short v = (short)Math.Round(Clip(y[i], -1, 1) * 32767); b[2 * i] = (byte)v; b[2 * i + 1] = (byte)(v >> 8); }
            w.Write(b);
        }
    }

    // UST と声から WAV を作る。戻り値は画面に出す説明
    public static string Run(string ust, string voice, string wav, SingOptions op, Action<double> progress)
    {
        var sc = Ust.Read(ust, op.Key); Open(voice); Save(wav, Sing(sc, op, progress));
        string m = string.Format(CultureInfo.InvariantCulture, "{0:0} 秒の歌ができました。", sc.Seconds);
        if (LeadSilence > 0) m += " 曲の頭に 0.5 秒の無音を足しました。";
        if (sc.Unknown.Count > 0) m += " 読めない歌詞は休みにしました: " + string.Join("、", sc.Unknown.Take(8)) + (sc.Unknown.Count > 8 ? " など" : "");
        return m;
    }
}

// ============================================================ 画面
class MainForm : Form
{
    readonly TextBox ust = new TextBox(), voice = new TextBox(); readonly NumericUpDown key = new NumericUpDown(); readonly TrackBar vib = new TrackBar();
    readonly Button go = new Button(), play = new Button(), folder = new Button(); readonly ProgressBar bar = new ProgressBar(); readonly Label status = new Label(), vibText = new Label();
    readonly SoundPlayer player = new SoundPlayer(); string made; bool playing;
    static readonly Color Ink = Color.FromArgb(38, 42, 48), Sub = Color.FromArgb(105, 112, 122), Accent = Color.FromArgb(196, 62, 74);

    public MainForm(string[] args)
    {
        Text = "JTalk Sing"; Font = new Font("Yu Gothic UI", 10f); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(580, 392); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; BackColor = Color.White; ForeColor = Ink; AllowDrop = true;
        Put(new Label { Text = "UST と声を入れて、「歌わせる」を押してください。この画面にドラッグしても入ります。", ForeColor = Sub }, 24, 18, 540, 24);
        Row("楽譜 (.ust)", ust, 54, "UST (*.ust)|*.ust|すべて (*.*)|*.*"); Row("声 (.htsvoice)", voice, 112, "HTS Voice (*.htsvoice)|*.htsvoice|すべて (*.*)|*.*");
        Put(new Label { Text = "キー (半音)" }, 24, 176, 100, 24); key.Minimum = -24; key.Maximum = 24; Put(key, 126, 173, 70, 28);
        Put(new Label { Text = "ビブラート" }, 236, 176, 80, 24); vib.Maximum = 200; vib.Value = 100; vib.TickFrequency = 50; vib.LargeChange = 25; vib.AccessibleName = "ビブラート"; Put(vib, 314, 172, 180, 40); Put(vibText, 500, 176, 60, 24); vibText.Text = "100%"; vib.ValueChanged += (s, e) => vibText.Text = vib.Value + "%";
        go.Text = "歌わせる"; go.Font = new Font(Font.FontFamily, 12f, FontStyle.Bold); go.BackColor = Accent; go.ForeColor = Color.White; go.FlatStyle = FlatStyle.Flat; go.FlatAppearance.BorderSize = 0; Put(go, 24, 226, 532, 46); go.Click += (s, e) => Start(); AcceptButton = go;
        bar.Maximum = 1000; Put(bar, 24, 284, 532, 8); Put(status, 24, 300, 532, 42); status.ForeColor = Sub;
        play.Text = "聴く"; folder.Text = "フォルダを開く"; Put(play, 24, 346, 110, 32); Put(folder, 144, 346, 140, 32); play.Enabled = folder.Enabled = false; play.Click += (s, e) => Play(); folder.Click += (s, e) => Process.Start("explorer.exe", "/select,\"" + made + "\"");
        DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (s, e) => Take((string[])e.Data.GetData(DataFormats.FileDrop));
        FormClosing += (s, e) => { if (!go.Enabled) { e.Cancel = true; Say("作っている途中です。終わるまで待ってください。", true); } };
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice");
        if (Directory.Exists(dir)) voice.Text = Directory.GetFiles(dir, "*.htsvoice").OrderBy(x => x).FirstOrDefault() ?? "";
        Take(args);
    }
    void Put(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }
    void Row(string name, TextBox t, int y, string filter)
    {
        Put(new Label { Text = name }, 24, y, 300, 22); t.AccessibleName = name; Put(t, 24, y + 23, 440, 28); var b = new Button { Text = "選ぶ", AccessibleName = name + " を選ぶ" }; Put(b, 474, y + 21, 82, 30);
        b.Click += (s, e) => { using (var d = new OpenFileDialog { Filter = filter }) if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName; };
    }
    void Take(string[] fs)
    {
        foreach (var f in fs) { string x = Path.GetExtension(f).ToLowerInvariant(); if (x == ".ust") ust.Text = f; else if (x == ".htsvoice") voice.Text = f; else Say("使えるのは .ust と .htsvoice です: " + Path.GetFileName(f), true); }
    }
    void Say(string m, bool bad) { status.ForeColor = bad ? Accent : Sub; status.Text = m; }
    void Stop() { player.Stop(); playing = false; play.Text = "聴く"; }
    void Play()
    {
        if (playing) { Stop(); return; }
        try { player.SoundLocation = made; player.Load(); player.Play(); playing = true; play.Text = "止める"; } catch (Exception e) { Say("再生できませんでした: " + e.Message, true); }
    }
    void Start()
    {
        string u = ust.Text.Trim().Trim('"'), v = voice.Text.Trim().Trim('"');
        if (!File.Exists(u)) { Say("楽譜 (.ust) を選んでください。", true); return; }
        if (!File.Exists(v)) { Say("声 (.htsvoice) を選んでください。", true); return; }
        Stop(); var op = new SingOptions { Key = (int)key.Value, Vibrato = vib.Value / 100.0 }; go.Enabled = play.Enabled = folder.Enabled = false; bar.Value = 0; Say("歌っています…", false);
        string o = Program.NewName(u, v);
        new Thread(() =>
        {
            string msg; bool ok = false;
            try { msg = Singer.Run(u, v, o, op, p => BeginInvoke((Action)(() => bar.Value = (int)(p * 1000)))); ok = true; }
            catch (Exception e) { msg = Program.Explain(e); }
            BeginInvoke((Action)(() => { go.Enabled = true; if (ok) { made = o; msg = Path.GetFileName(o) + "\n" + msg; } else bar.Value = 0; play.Enabled = folder.Enabled = made != null; Say(msg, !ok); }));
        }) { IsBackground = true }.Start();
    }
}

static class Program
{
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // 「曲_声.wav」。すでにあれば番号を付けて、上書きしない
    public static string NewName(string ust, string voice)
    {
        string b = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ust)), Path.GetFileNameWithoutExtension(ust) + "_" + Path.GetFileNameWithoutExtension(voice)), o = b + ".wav";
        for (int i = 2; File.Exists(o); i++) o = b + " (" + i + ").wav";
        return o;
    }
    public static string Explain(Exception e)
    {
        if (e is SingException) return e.Message;
        if (e is DllNotFoundException) return "hts_sing.dll が見つかりません。zip を全部展開してから使ってください。";
        if (e is UnauthorizedAccessException) return "書き込めない場所です。UST を別のフォルダに移してください。";
        return "うまくいきませんでした: " + e.Message;
    }

    [STAThread]
    static int Main(string[] a)
    {
        if (a.Length == 2 && a[0] == "--labels")                      // 確認用: UST のラベルを書き出す
        {
            var o = new StringBuilder(); List<string> p; List<int> q;
            foreach (var l in Ust.Read(a[1], 0).Lines) { o.AppendLine("# " + string.Concat(l.Select(m => m.Kana + " "))); foreach (var x in FullLabel.Make(l, out p, out q)) o.AppendLine(x); }
            File.WriteAllText(a[1] + ".lab", o.ToString()); return 0;
        }
        if (a.Length >= 3 && a[2].EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            AttachConsole(-1);
            try
            {
                var op = new SingOptions(); int k; double v;
                if (a.Length > 3 && int.TryParse(a[3], out k)) op.Key = k;
                if (a.Length > 4 && double.TryParse(a[4], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) op.Vibrato = v / 100;
                Console.WriteLine(Singer.Run(a[0], a[1], a[2], op, null)); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(Explain(e)); return 1; }
        }
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MainForm(a)); return 0;
    }
}
