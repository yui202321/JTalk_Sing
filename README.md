# JTalk Sing

**Open JTalk 用の声（`.htsvoice`）に、歌を歌わせるソフトです。**
UST と `.htsvoice` を入れると、歌声の WAV ができます。

> Open JTalk / hts_engine API の開発元とは関係のない、**非公式**の個人制作ソフトです。

デモ（さくらさくら、声: メイ）: [demo/sakura.wav](demo/sakura.wav)

## 作ったきっかけ

「Open JTalk に歌わせてみよう」と思って調べていたとき、見つけたのが Sinsy でした。私の歌声合成は、ここから全てが始まりました。

今は ARIA SVS という歌唱 AI を自分で作っています。そこで最初の思いつきに戻って、Open JTalk の声を作る部分に手を入れ、本当に歌わせてみたのが JTalk Sing です。

## 特徴

- **しゃべる用の声が、そのまま歌います。** 声のデータを学習し直す必要はありません。
- できた声を後から伸び縮みさせるのではなく、**声を作る前に**、音の高さ（F0）と長さを楽譜から決めます。
- GPU も Python もいりません。

## 使い方

1. [Releases](../../releases) から zip を落として、全部展開します。
2. `JTalkSing.exe` を開きます。
3. UST と `.htsvoice` を選ぶか、画面にドラッグします（声は最初から「メイ」が入っています）。
4. 「歌わせる」を押すと、UST と同じフォルダに WAV ができます。

キーとビブラートの強さも変えられます。

コマンドでも使えます。

```
JTalkSing.exe 曲.ust 声.htsvoice 出力.wav [キー] [ビブラート%]
```

Python から呼ぶこともできます（`exe` は、zip を展開した場所に書きかえてください）。

```python
import subprocess

exe = r"C:\JTalkSing\JTalkSing.exe"
subprocess.run([exe, "曲.ust", "声.htsvoice", "出力.wav"], check=True)
```

動作環境: Windows 10 / 11（64bit）

初めて開くときに「Windows によって PC が保護されました」と出ることがあります。個人制作で、exe に署名を付けていないためです。

### 歌詞の書き方

- ひらがな・カタカナ（単独音、連続音の `a か` の形）に対応しています。
- `ー` は、前の音を伸ばしたまま高さだけ変えます。
- `R` と、読めない歌詞は休みになります。

### まだできないこと

- UST のピッチ曲線、ビブラート、音量などの設定は読みません（音のつなぎとビブラートは自動で付きます）。
- 日本語（`HTS_TTS_JPN` 形式）以外の声は使えません。

## しくみ

Open JTalk は、文章からラベル（音素と文脈の並び）を作り、hts_engine API がそれを声にします。
JTalk Sing は、文章の代わりに UST からラベルを作り、hts_engine の途中に入口を足しています。

1. **長さ**: 母音が拍の頭で始まるように、子音を前に出す。伸ばすのは母音の真ん中だけ。
2. **有声 / 無声**: 「です」の「す」のように母音が消えるのを防ぐ。
3. **F0**: 楽譜から 1 コマごとに描く（音の渡り、しゃくり、ビブラート）。
4. **声色と強さ**: 弱い子音を持ち上げ、刺さる子音を抑える。伸ばす音は少し揺らす。

`hts_engine_API-1.10/` のソースは公式のままです。足した部分は `hts_sing.c` にあります。

## ビルド

Visual Studio（C++ によるデスクトップ開発）を入れて `build.bat` を実行すると、`dist\JTalkSing\` にできます。

## ライセンス

- JTalk Sing: MIT License（[LICENSE](LICENSE)）
- hts_engine API: 修正 BSD ライセンス（[COPYING](hts_engine_API-1.10/COPYING)）
- HTS Voice "Mei": [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/)
  Copyright (c) 2009-2013 Nagoya Institute of Technology, Department of Computer Science / MMDAgent Project Team

「メイ」の声で作った歌を公開するときは、この声のクレジットを書いてください。ほかの声を使うときは、その声の利用規約に従ってください。

デモ曲の「さくらさくら」は日本古謡です。

---

**English:** JTalk Sing is an unofficial tool that makes Open JTalk voices (`.htsvoice`, Japanese) sing. Give it a UST file and a voice, and it writes a WAV. It sets F0 and durations from the score inside hts_engine API, before the waveform is generated. Not affiliated with the Open JTalk or HTS developers.
