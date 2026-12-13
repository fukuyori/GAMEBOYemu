# 引継ぎ

- 計画：[PLAN.md](PLAN.md)（利用者が作成と登録を指示、2026-12-13）。tque は親 1866、段階1〜6 は 1875〜1880。
- 進め方は SG-1000M3emu と同じ：報告は日本語、段階ごとに codex の読取り専用レビュー、tque は確かめたらすぐ `tque done`。tque のタスクが終わった時に commit・push する（利用者、2026-12-13）。確認の要る所までは自動で進め、事前に分かる確認は始める前に聞く。
- 実行体：`/usr/local/bin/sigma`。このリポジトリの一番上から動かす。
- ForthSigma（`/Users/fuk/source/zig/ForthSigma/`）は仕様の確認と参照にだけ読む。中は変えない。部品は SG-1000M3emu（`/Users/fuk/source/forth/SG-1000M3emu`）から写す。
- 公開の試験 ROM：`roms/game-boy-test-roms-v7.0`（https://github.com/c-sp/game-boy-test-roms の v7.0、利用者が置いた）。手元だけで使う（PLAN の「公開の試験 ROM」）。
- 速さは段階6で3台で測る：M5（この Mac）は手元、i7 と Ryzen はそれぞれの Claude に頼む（利用者が伝える）。
- origin は https://github.com/fukuyori/GAMEBOYemu.git。

## 今

- 段階1（1875）：`emu/sm83/cpu.fs`（SM83 の全部の命令、割り込み、HALT とその不具合、ない命令で止まる）、`emu/sm83/sm83.fs`（語彙 `SM83`）、`emu/6502/bus.fs`（SG-1000M3emu の `4ebbd62` から写した）。説明書は `docs/emu/sm83`。
  - 試験：`emu/sm83/tests/public.py`（SingleStepTests/sm83、`.work/sm83` に落とした）500ファイル 500,000件 違い0。わざと入れた誤り6個は全部見つかった（誤りを入れる台本はリポジトリにない）。`emu/sm83/tests/run.fs` 56件 失敗0。`emu/sm83/tests/testrom.fs`（試験用の小さな機械）で Blargg の `cpu_instrs`（11本とまとめた1本）、`instr_timing`、`mem_timing`、`mem_timing-2`、mooneye の CPU と割り込みの11本が合格。
  - 決めたこと（データにないもの）：HALT と STOP の M サイクル数、IME が 1 の時の EI の印は、公開データと比べない（データを作ったエミュレーターの都合）。EI は IME が 1 の時は何も遅らせない。HALT から割り込みに入る時は 1 M サイクル多い（段階2でやめた：下）。STOP の働きは段階2で機種が `STOP-HOOK` に入れる。
  - 段階2に残すもの：Blargg の `halt_bug` と mooneye の HALT・DI の4本（PPU の割り込みを待つ）、mooneye の命令の時間の試験（OAM DMA を使う）。
  - 速さは測っていない（段階6で3台）。ただし `cpu_instrs` の 55 秒分が M5 で約 1.9 秒で終わる。
  - codex のレビュー（`.work/1875/review/`）：指摘なし。
- 段階2（1876）：`emu/gb/gb.fs`（語彙 `GB`：メモリー、タイマー、シリアル、ジョイパッド、OAM DMA、I/O レジスター、`RUN-TO`・`FRAME`、`GB-POWER-ON`）、`emu/gb/ppu.fs`（PPU）、`emu/gb/cartridge.fs`（マッパーなしと MBC1 だけ。残りは段階4）。説明書は `docs/emu/gb`。
  - 試験：`emu/gb/tests/suite.py`（`testrom.fs` で動かし、画面は `screens.py` で比べる）。Blargg の `cpu_instrs`、`instr_timing`、`mem_timing`、`mem_timing-2`、`halt_bug`、dmg-acid2、mooneye の `acceptance` の DMG 向け66本のうち65本、`emulator-only` の MBC1 12本と MBC2 `bits_unused` が合格。通らないのは段階3・4のもの（`dmg_sound`、MBC2、MBC5、MBC1 のマルチカート、`oam_dma/sources-GS`）と、作らないと決めた `oam_bug`。Mealybug は記録だけで 24枚中1枚。
  - 参照モデル：`emu/gb/tests/gb_model.py`（1 T 状態ずつ計算する。CPU は使う命令だけ）と `test_model.py`（SingleStepTests と比べて 239命令 239,000件 違い0）、`compare_gb.py`（でたらめなプログラムで比べる。`replay.fs` が Forth の側）。種1〜5 で 40本×20フレーム、4000フレーム 違い0。わざと入れた誤り15個は全部見つかる（誤りを入れる台本はリポジトリにない、`.work/1876/faults.py`）。初めは DMA の終わりの時刻と OAM の書き込みの隙間の2個を見逃したので、DMA の終わりごろに HRAM から OAM を読む動きと、モード2 の始めに OAM に書く動きを足した。Forth が止まらない時は5分で打ち切って違いとする。
  - 比べて見つかって直したもの：割り込みを選ぶ時に要求を進めていなかった（`INT-SYNC` を cpu.fs に足した）、IF のビットを消す時刻、DMA のやり直しの間のバス、PPU より先に DMA を進めていた、DMA の間の写し RAM とカートリッジへの書き込み、シリアルの途中で SB に書いた時の終わりの値、DIV に書いた時のシリアルのクロック。
  - 決めたこと（文書にないもの、DMG で通る試験から）：HALT から割り込みに入るのも 5 M サイクル（段階1の +1 をやめた）。LY はドット452 で変わる、VRAM の読み出しはドット76 から、OAM の書き込みはドット76〜80 で通る、読み出しにはモード3の終わりが3ドット早く見える。SYS は $ABCC、PPU は153行のドット400 から。点 x はドット 94 + x に出ていく（mealybug に合わせた）。割り込みは PC の上位を積む M サイクルで選び、IF のビットもその時に消す。詳しくは `docs/emu/gb` の「ここで決めたこと」。
  - codex のレビュー（`.work/1876/review/`）：「DMA の間は FF00〜FF7F のレジスターも使えないはず」は採らなかった（mooneye の `oam_dma_restart` は DMG で通り、DMA の間に $FF46 に書いてやり直しが効く）。モデルも同じ考えなので比べても見つからない、という指摘はそのとおりで、説明書に根拠を書いた。
  - 速さは測っていない（段階6で3台）。
- 段階3（1877）：`emu/gb/apu.fs`（APU：4チャンネル、フレームシーケンサー、NR52 の電源、波形 RAM、48 kHz の標本、ハイパスフィルター。必要な時に `APU-TO` でその時刻まで計算する）。`gb.fs` は FF10〜FF3F の読み書き、DIV への書き込み、`GB-POWER-ON`、`FRAME` の終わりで APU を呼ぶ。出力は 48 kHz・16ビット・ステレオ、フィルターをまねる（利用者、2026-12-13、PLAN の決めたこと12）。説明書は `docs/emu/gb` の「Sound」。
  - 試験：Blargg の `dmg_sound` 12本（`testrom.fs --frames 3000`）とまとめた1本（`suite.py` の中）が合格。`emu/gb/tests/gambatte.py`（gambatte の DMG の音の試験、名前の答えで判定。`testrom.fs --audio` で最後のフレームに音があるか、左上の16進の数）139本全部合格。`suite.py` は 126本中86本（段階2の85本 + `dmg_sound.gb`）、残りは段階4のものと `oam_bug` と mealybug。
  - 参照モデル：`emu/gb/tests/apu_model.py`（1 T 状態ずつ、`gb_model.py` が使う）。`compare_gb.py` に音の動き（電源、チャンネルの設定と開始、レジスター1つ、波形 RAM、NR52 の連続読み、DIV、DIV の 8192 T 後に近い開始、波形チャンネルの読む直前の開始し直し）と、フィルターの前の標本の比較を足した（`replay.fs` が標本をファイルに書く）。種1〜5 で 4000フレーム 違い0。わざと入れた音の誤り15個は全部見つかる（`.work/1877/faults.py`）。初めは開始の時の先の進みと波形 RAM の壊れの時刻の2個を見逃したので、DIV に書いてからちょうどの時刻に始める動きと、波形チャンネルを読む直前に始め直す動きを足した。
  - 決めたこと（試験から）：パルスの最初の歩みは周期 + 8、波形は周期 + 6、読む2 T 前の開始で波形 RAM が壊れる、デューティーのビットは歩むたびに取る、ブートの後のチャンネル1は位置2・次の歩み24、フレームシーケンサーの次の段は1、電源を入れた時に DIV のビット4が1なら最初の進みは何もしない、開始の時は4 T 先までの進みを先に済ませる、スイープが止めたサイクルの NR52、ゾンビモードでエンベロープの間隔と向きもすぐ変える。詳しくは `docs/emu/gb` の「Decided here」。
  - codex のレビュー（`.work/1877/review/`）：指摘なし（「モデルが同じ時刻の選び方をしているので、比較だけではその選び方は確かめられない」との注意だけ。選び方は Blargg と gambatte の試験で決めた）。
  - 速さ：Blargg の `cpu_instrs` 3300フレームが APU なしの 12.05 秒から 15.06 秒（+25%、実機の約3.6倍）。本式は段階6で3台。
- 段階4（1878）：`emu/gb/cartridge.fs`（マッパーなし、MBC1 と MBC1M、MBC2、MBC3 と時計と MBC30、MBC5。`LOAD-GAME` は `.gb`・DMG でも動く `.gbc`・それを1つ入れた `.zip`、電池のあるゲームは隣の `game.sav`、時計は普及した48バイトの形。`SAVE-STORE`・`SAVE-LAST` は段階5の play.fs が呼ぶ）。時計は動いている間は機械の T 状態で、保存から開くまでは実際の時間を足す。`.gbc` は $0143 が $C0 でなければ読む（利用者、2026-12-13、PLAN の決めたこと13・14）。
  - 試験：`suite.py` に `mbc` の組（`mbc3-tester`、`rtc3test` の3つ）と `testrom.fs --press フレーム:キー` を足した（サブエージェント）。全部で130本中106本、残りは `oam_bug` と mealybug。mooneye の MBC1・MBC2・MBC5 と `oam_dma/sources-GS` は全部通る。時計にわざと入れた誤り3個（秒を書いても始め直さない、範囲の外で桁上げする、止める印を無視する）は全部見つかる。読み込みは作業場所で確かめた（`.gbc` の $C0 を断る、2本入りの `.zip` を断る、大きさの違う `.sav` は使わずそのまま、時計の保存と、保存時刻をずらして読むと時計がその分進む）。この確かめの台本はリポジトリにない。
  - 決めたこと：4 MiB の ROM（`mbc3-tester`）は全部のバンクが ✓ になるのが答えなので、2 MiB を超える MBC3 は MBC30 として8ビットのバンクにした。MBC5 の RAM は $0A の時だけ有効（8ビット全部を見る）。
  - codex のレビュー（`.work/1878/review/`）：指摘2つを直した。PLAN の「読み込むファイル」が決めたこと14より古い書き方だった。`CARTRIDGE!` が古いゲームを消した後に保存の写しの場所を取っていたので、取れない時に半分だけ読んだ状態になった（先に取るようにした）。
- 段階5（1879）：`emu/gb/play.fs`（窓 640×576、緑の4階調と `--gray`、キー、ゲームパッドの1つ目、48 kHz ステレオの音の流れが速さを決める、音の装置がなければ時計、F2 一時停止、F5 電源の入れ直し（`GAME-START`：マッパーのレジスターを初めに戻し、時計は続ける）、Esc で終わり、300フレームごとと終わりに `game.sav`）。作りは SG-1000M3emu の play.fs を写した。
  - 試験：`emu/gb/tests/run-play.fs`（台本の時計・キー・窓・ゲームパッド・音の装置、128件 失敗0）。`emu/gb/tests/try.fs`（窓なしで動かして報告、サブエージェント）。
  - 利用者の確認（2026-12-13）：窓・キー・ゲームパッド・音が動いた。初めキーとゲームパッドが効かなかったのは、`/usr/local/bin/sigma` が 0.15.1（macOS のゲームパッドの直し 1e7eb0b より前）だったため。ForthSigma の 0.15.2 の PKG でもゲームパッドは使えなかった：署名の hardened runtime のライブラリ検証が Homebrew の SDL3 を断る。ForthSigma のセッションが `sign-and-notarize-macos.sh` に `disable-library-validation` を足した（公証は未確認）。それまでは `zig build -Doptimize=fast` で作った `zig-out/bin/sigma` を使う。ゲームパッドの番号は標準の配置でないもので、十字はハット、ボタン0〜3、セレクト8、スタート9（今の割り当てで合っていた）。
  - codex のレビュー（`.work/1879/review/`）：「`SOUND-PUT` がスタックを取り違えてメモリーを壊す」は採らなかった（`TUCK` で個数を残しているので正しい。10個のうち3個を受け取る装置で、失った数7、スタックも乱れないことを確かめた）。
