# ゲームボーイのエミュレーターの計画

**このリポジトリ（GAMEBOYemu、https://github.com/fukuyori/GAMEBOYemu）で作る**（利用者の決定、2026-12-13）。macOS では `/Users/fuk/source/forth/gameboy`。ForthSigma（https://github.com/fukuyori/ForthSigma、この Mac では `/Users/fuk/source/zig/ForthSigma/` を仕様の確認と参照にだけ使う）の `sigma`（0.15.1 以降の全部入り）で動かす。tque は親 1866「Gameboy」。

## Context（なぜ行うか）

SG-1000・SC-3000・マークIII／マスターシステム（SG-1000M3emu、2026-12-12）が段階6まで済んだ。tque の次の機種の1つが「Gameboy」（1866）。ForthSigma の `docs/EMULATOR_CPU_PLAN.md` の見積もりでは、SM83 は1秒 40万〜60万命令で、Forth の解釈で実時間に届く見込み。

- **本体の ROM（ブート ROM）は同梱しない**：任天堂の著作物。ブート ROM が終わった時の状態（レジスター、I/O、VRAM のロゴは不要）をエミュレーターが作る。
- **ゲームは含めない**。利用者が持っているものを使う（置き場所は `roms/`、`.gitignore` に入れる）。

### 使い回せるもの（SG-1000M3emu・ForthSigma から写す）

- `emu/6502/bus.fs`（ページの表のメモリー）。ゲームボーイの $FF00〜$FFFF は I/O と HRAM が混ざるので、そのページは I/O の語にする。
- 主ループ、窓・キー・ゲームパッド・音（48 kHz の PCM、音を基準に速さを合わせる）・ZIP・`.sav`：`emu/sega/play.fs`、`cartridge.fs`。
- 試験の作り：Python の参照モデルとでたらめなプログラムで全ドット・時刻・読み出した値を比べる（`compare_sega.py`）、わざと入れた誤りが見つかること、`run-play.fs`、`try.fs`。

### 新しく作るもの

| | ゲームボーイ（DMG） | 備考 |
|---|---|---|
| CPU | SM83（LR35902）4.194304 MHz（1 M サイクル＝4 T） | Z80 に似るが別物：IX・IY・裏レジスター・IN/OUT なし。LDH、LD (HL+)、SWAP、STOP、フラグは Z N H C の4つだけ。Z80 のコードは写さず、新しく `emu/sm83` に書く |
| 画面 | PPU 160×144、4階調、BG・ウィンドウ・スプライト40個（1行10個） | モード 0〜3、モード3の長さはスプライト・SCX・ウィンドウで変わる。154行×456ドット |
| 音 | APU 4チャンネル（矩形2・波形・雑音） | スイープ、エンベロープ、長さ、フレームシーケンサー 512 Hz、左右の振り分け |
| タイマー | DIV・TIMA・TMA・TAC | DIV の下がり端で TIMA が進む仕組みと、その癖 |
| その他 | 割り込み5つ、OAM DMA、ジョイパッド（$FF00）、シリアル（内部クロックだけ） | |
| カートリッジ | ROM のみ、MBC1、MBC2、MBC3（＋RTC）、MBC5 | 電池の RAM は `.sav` |

## 範囲

- **作る**：DMG（初代ゲームボーイ）。CPU、PPU、APU、タイマー、割り込み、DMA、ジョイパッド、シリアル（内部クロック、相手なし）、上のマッパー、電池の RAM。
- **読み込むファイル**：`.gb`、`.gbc`、それを1つ入れた `.zip`。`.gbc` は DMG として動かし、ヘッダーの $0143 が $C0（CGB 専用）のものは断る（決めたこと14）。
- **作らない**（後から別の計画にできる）：
  - 通信ケーブル（2台の対戦）、赤外線、プリンター、カメラ
  - ゲームボーイカラー（CGB）。後から別の計画にする（利用者の決定、2026-12-13）
  - スーパーゲームボーイの色と枠
  - DMG の OAM の壊れ（OAM bug。Blargg の `oam_bug` は不合格と記録する。利用者の決定、2026-12-13）
  - MBC6・MBC7・HuC1・HuC3・MMM01 などのまれなマッパー
  - ブート ROM を動かすこと、途中の状態の保存

## 進め方

tque は親 1866、段階1〜6 は 1875〜1880（2026-12-13 登録）。段階ごとに codex の読取り専用レビューを受け、説明書と `docs/HANDOFF.md` を直し、タスクが終わったら commit・push する。30分を超えそうな作業は子タスクに分け（親1つに3〜7個ほど）、終わったものはすぐ `tque done` する。タスクを始める時は、そのタスクの番号と終了予定の時刻をメッセージで伝える（タスクの期日と備考には書かない）。並行してできるタスクは名前の頭に `[P]` を付け、サブエージェントに分担する。進み具合は auto（利用者、2026-12-13）。

### 段階1 SM83（`emu/sm83/`）
- 全部の命令（CB を含む）、フラグ、M サイクルごとのメモリーの読み書きの時刻、HALT（HALT の癖を含む）、STOP、EI の1命令の遅れ、割り込みの受け付け（5 M サイクル）。
- 試験：公開データ SingleStepTests/sm83（MIT）と、Blargg の `cpu_instrs`・`instr_timing`・`mem_timing`（ライセンスを段階6の前に確かめる）。

### 段階2 本体の I/O と PPU（`emu/gb/`）
- メモリーの表、HRAM、Echo RAM、未使用の場所の読み出し値、ブート ROM の後の状態。
- タイマー、割り込み、OAM DMA、ジョイパッド、シリアル。
- PPU：LCDC・STAT・SCY/SCX・LY/LYC・WY/WX・BGP/OBP0/OBP1、BG・ウィンドウ・スプライト（8×8・8×16、優先度、10個の上限）、STAT 割り込み（モード・LYC と、その「STAT blocking」）、モード3の長さ、VRAM・OAM を読めない時間、LCD を切った時と入れた時。
- 描き方は SG-1000M3emu と同じく、PPU の I/O に書き込みがあるまで先送りし、その時刻まで追い付いて描く（行の途中の書き換えはドットの時刻で反映）。
- Python で1ドットずつ計算する参照モデルを書き、でたらめなプログラムで比べる。わざと入れた誤りが見つかることを確かめる。

### 段階3 音（APU）
- 4チャンネル、フレームシーケンサー、NR52 の電源、波形 RAM の読み書きの癖（DMG）、48 kHz の PCM。参照モデルと比べる。
- 資料：Pan Docs の Audio の3ページと、gbdev wiki の「Gameboy sound hardware」（読み出しの印、デューティーの形、フレームシーケンサーの段、ノイズの割る数、電源の働き、DMG の癖）。資料が決めていない DMG の時刻（波形チャンネルの始まりの遅れ、波形 RAM に触れる時刻、起動時の壊れ）は Blargg の `dmg_sound` 12本（試験の元の `.s` も読む）と、試験 ROM 集の gambatte の音の試験（DMG の答えがファイル名にある）で決める。
- フレームシーケンサーは DIV のビット4（SYS のビット12）が 1 から 0 になる時に進む（DIV への書き込みでも）。
- ゾンビモード（鳴っている時の NRx2 への書き込み）は Pan Docs の式で作り、DMG で違うことは説明書に書く。電源を入れた時の波形 RAM は gbdev wiki に載っている DMG の一例の値。
- 結果（2026-12-13）：Blargg の `dmg_sound` 12本とまとめた1本、gambatte の DMG の音の試験 139本が通る。参照モデル（`emu/gb/tests/apu_model.py`、1 T 状態ずつ）とフィルターの前の標本を比べ、種1-5 の4000フレームが同じ。わざと入れた音の誤り15個が全部見つかる。試験から決めた時刻は `docs/emu/gb/README.md` の「Decided here」に書いた。

### 段階4 カートリッジと読み込み
- ROM のみ、MBC1（大きい ROM の配線の違いを含む）、MBC2（内蔵の 4 ビット RAM）、MBC3（RTC は実時間に従い、`.sav` に時刻も保存）、MBC5。
- ヘッダー（$0147 の種類、$0148・$0149 の大きさ）を読んで選ぶ。`.gb`・`.zip`。
- 結果（2026-12-13）：mooneye の `emulator-only` の MBC1（マルチカートを入れて13本）・MBC2（7本）・MBC5（8本）、`oam_dma/sources-GS`、`mbc3-tester`、`rtc3test` の3つが通る。全部で130本中106本（残りは作らない `oam_bug` と、記録だけの mealybug）。時計にわざと入れた誤り3個は全部見つかる。

### 段階5 遊ぶ（`emu/gb/play.fs`）
- 窓、キー、ゲームパッド、音、一時停止、リセット、ZIP。`sigma emu/gb/play.fs game.gb`。
- 決めた時計・キー・窓・音で動かす自動の試験（`run-play.fs`）と `try.fs`。

### 段階6 確かめと文書
- 公開の試験：mooneye-test-suite（MIT）、dmg-acid2、Blargg（`dmg_sound`・`oam_bug` など）、ほかの DMG 向けのもの。
- 速さを3台で測る（M5 は手元のこの Mac、i7 と Ryzen はそれぞれの Claude に頼む）。速さを測るのはこの段階だけ（利用者の決定、2026-12-13）。説明書（英語と日本語）と README。
- 最後に利用者が実際のゲームで画面・音・キー・ゲームパッドを確かめる。

## 公開の試験 ROM

利用者が `roms/game-boy-test-roms-v7.0` に置いた（https://github.com/c-sp/game-boy-test-roms の v7.0、2026-12-13）。Blargg、mooneye-test-suite、dmg-acid2、Mealybug Tearoom Tests、SameSuite、Gambatte、AGE などをまとめたもの。各試験の終わり方と合否の見方は、それぞれのディレクトリの `game-boy-test-roms-howto.md` に書いてある。

- ライセンスは試験ごとに違う：mooneye-test-suite は MIT、mooneye-test-suite-wilbertpol は GPLv3 以降、Gambatte は GPL-2.0。Blargg の readme にはライセンスが書いていない。
- `roms/` は `.gitignore` に入れてあり、リポジトリと配布物には入れない。手元で動かすだけにし、説明書には試験の名前と結果だけを書く。
- CGB 専用の試験（cgb-acid2、cgb-acid-hell、cgb_sound など）はこの計画では使わない。

## 確かめ方

- **CPU**：SingleStepTests/sm83 の全部のファイルと一致。
- **PPU・APU・タイマー**：Python の参照モデルとの比較（全ドット、時刻、読み出した値）、わざと入れた誤りが全部見つかること、公開の試験 ROM。
- **遊ぶ所**：`run-play.fs`。最後に利用者が実際のゲームで。
- **速さ**：600画面（約10秒）を M5・i7・Ryzen の3台で。目標は実機の速さ（1画面 16.74 ms の中）。

## 決めたこと（利用者、2026-12-13）

1. **置き場所**：このディレクトリを Git のリポジトリにし、origin は https://github.com/fukuyori/GAMEBOYemu.git。本体は `emu/gb`、CPU は `emu/sm83`。
2. **機種**：DMG だけ。CGB は後から別の計画。
3. **画面の色**：緑がかった4階調（実機の液晶に近い色）。灰色も起動時の選択肢（`--gray`）で選べる。
4. **キー**：矢印が方向、Z が B、X が A、Enter がスタート、右 Shift がセレクト。ゲームパッドの1つ目を使う。F2 が一時停止、F5 がリセット、Esc が終わり（SG-1000M3emu と同じ）。
5. **参照する資料**：Pan Docs（gbdev.io）と gbdev の公開の資料、Gekkio の「Game Boy: Complete Technical Reference」。ほかのエミュレーターのソースは読まない。読む必要が出た時は利用者に聞く。
6. **ForthSigma**：この Mac の `/Users/fuk/source/zig/ForthSigma/` は、sigma の語の仕様（窓・音・ゲームパッド・ZIP など）を確かめ、作りを参照するためだけに読む。ForthSigma の中は変えない。部品は SG-1000M3emu から写す。
7. **試すゲーム**：利用者がこのリポジトリの `roms/` に置く（`.gitignore` 済み、2026-12-13）。ほかへ写さず、Git には入れない。
8. **PPU の正確さ**（2026-12-13）：ドットの時刻まで（モード3の長さ、STAT 割り込み、行の途中の書き換え）。目標は mooneye と dmg-acid2 の合格。Mealybug Tearoom Tests（ピクセル FIFO の細かい癖）は合否を記録するだけ。
9. **OAM の壊れ**（2026-12-13）：作らない。
10. **MBC3 の時計の保存**（2026-12-13）：普及した形（RAM の後ろに 48 バイト：時計の値、止めた値、保存した時刻）。
11. **commit・push**（2026-12-13）：tque のタスクが終わった時に commit し、push する。確認の要る所までは自動で進め、事前に分かる確認は始める前に聞く。
12. **音の出力**（2026-12-13）：48 kHz・16ビット・ステレオ（NR51 の左右の割り振りと NR50 の左右の音量をそのまま出す）。出口のコンデンサー（ハイパスフィルター）をまねる。DMG の係数 0.999958（4194304 Hz あたり）を 48 kHz に直して使う。参照モデルとの比較はフィルターの前の値で行う。
13. **MBC3 の時計の進め方**（2026-12-13）：ゲームが動いている間はエミュレーターの中の時間で進め、保存してから次に開くまでの間は実際に過ぎた時間を足す（普通に遊べば実時間と同じ。rtc3test も通る）。
14. **読むファイル**（2026-12-13）：`.gb`、白黒でも動く `.gbc`（$0143 が $C0 でないもの。DMG として動かす）、それを1つだけ入れた `.zip`。カラー専用（$C0）は読まない。
