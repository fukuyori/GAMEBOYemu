# 引継ぎ

- 計画：[PLAN.md](PLAN.md)（利用者が作成と登録を指示、2026-12-13）。tque は親 1866、段階1〜6 は 1875〜1880。
- 進め方は SG-1000M3emu と同じ：報告は日本語、段階ごとに codex の読取り専用レビュー、tque は確かめたらすぐ `tque done`。tque のタスクが終わった時に commit・push する（利用者、2026-12-13）。確認の要る所までは自動で進め、事前に分かる確認は始める前に聞く。
- 実行体：`/usr/local/bin/sigma`（0.15.2、2026-12-13 21:25 に ForthSigma のセッションが入れ直した。署名に `disable-library-validation` が付き、ゲームパッドが使える）。このリポジトリの一番上から動かす。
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
- 段階6（1880）：子タスク 2046〜2052、2083。
  - 済み：
    - 2046 速さ：`emu/gb/bench/speed.fs FILE`（300フレームの後、600フレームを窓なし・音ありで測る）。M5 で11本のゲームは1フレーム 4.3〜7.0 ms、Marble Madness だけ 12.09 ms（実機は 16.74 ms）。i7 と Ryzen では実機に届かないおそれがある。
    - 2047 実際のゲーム：`roms/` の11本（12本ではない）を `try.fs` で3000フレーム。止まる・落ちるものなし、画面も正しい（サブエージェント。絵は作業場所の `games/`）。Bomberman の最後の白は画面の切り替えの途中。
    - 2048 ほかの公開試験：`emu/gb/tests/more.py sigma FOLDER [組...]`（サブエージェント、記録だけ、12秒）。609本中460本。SameSuite 3/3、scribbltests 5/5、turtle 2/2、gbmicrotest 374/482、wilbertpol 71/95、AGE 2/14、mooneye の madness 2/4、little-things 1/2、strikethrough 0/1、bully 0/1。通らないものはほとんどが STAT 割り込みの時刻（SCX によるモード0、モード2、0・144・153行の LYC）、ブート ROM の直後の状態（`poweron_*`）、モード3の間のレジスターへの書き込み。wilbertpol・gbmicrotest・tellinglys は `testrom.fs` でできないので、`more.py` の中の小さな Forth を一時フォルダーに書いて使う。
    - 2049 README・LICENSE：一番上の `README.md`・`README.ja.md`、`LICENSE`（MIT、SG-1000M3emu と同じ）。説明書 `docs/emu/gb` に「Speed／速さ」と `more.py` の結果を足した。
    - 2050 codex のレビュー（`.work/1880/review/`）：「`more.py` の正規表現が `.B` の書き方（1バイトごとに空白）と合わず、wilbertpol と gbmicrotest は判定されていない」は採らなかった。6バイトの17文字の後の空白は `hram` の前の空白に当たるので合っている。実際に wilbertpol の試験が pass と出る。`speed.fs` には指摘なし。
    - 2051 i7 と Ryzen の速さ（リモートの Claude、ゲームは利用者の指示で Dropbox の `.agent/gameboy-roms/` で渡した。後で消すかは利用者が決める）：Marble Madness・R-Type の1フレームは Ryzen 7 7700（Windows 11）16.91・8.01 ms、i7-8700K（Ubuntu）29.6・12.2〜12.7 ms。Marble Madness は i7 で実機の約半分の速さ。
    - 2083 音の計算を速くする：Marble Madness が重かったのは、波形のチャンネルを周期2 T（65 kHz）で鳴らし続けていて、1段ずつで1フレーム35,000段だったため（画面と CPU ではない。i7 と M5 で比は同じ）。`apu.fs` に、位置ごとのレベルの和の表 `LV` と、次の標本までをまとめて進める `CH-LEAP` を足した（パルス8・波形32の位置。表は APU への書き込みとフレームシーケンサーの段で作り直す。`HEARD` が真の時だけ、試験用の `LEAP?`）。`LEAP?` を切って比べ、4本のゲームの1500フレームの標本が同じ。`replay.fs` は `HEARD` を真にして、`compare_gb.py` がまとめて進める道を通る。全部の試験は前と同じ（run-play 128、CPU 56、suite 106/130、gambatte 139、more 460/609、compare 種1-5 違い0、Blargg の音12本）。M5 で Marble Madness 12.09 → 5.09 ms、ほかは変わらない。測り直し（f732ac3）：Ryzen は Marble Madness 7.78〜7.81・R-Type 8.01〜8.05 ms、i7 は 11.88〜12.07・12.09〜12.10 ms。3台とも実機の速さに届く。
  - 通らない149本の公開試験は記録だけにした（おすすめどおり。ゲームと mooneye の acceptance には表れていない）。
  - 2052 利用者の確認（2026-12-14）：実際のゲームで動き、「だいぶ早くなった」。
  - Dropbox の `.agent/gameboy-roms/` に置いたゲーム2本（速さの測定のため）は、利用者の指示で消した（2026-12-14）。i7 と Ryzen の `roms/` に写したものは残っている。
- 段階7（2084、利用者が「修正して」と指示、2026-12-14）：通らない公開試験を直す。子タスク 2085〜2091。調べるのは3つのサブエージェントが別々の worktree（`.claude/worktrees/`、`.gitignore` 済み）で並べて行い、私が本体にまとめて全部の試験で確かめた。資料は Pan Docs・gbdev wiki・Gekkio と試験 ROM 自身（説明、ソース、逆アセンブル）だけ。
  - 2085・2088 STAT とモードの時刻：モード2 の源は前の行のドット452〜455 の4ドット（0行目は自分の0〜3）。LCD を入れた後の最初の行のモード3 より前のモード0 は源にならない（153行のドット452 からも）。モード0 の STAT の縁は 78 + 長さ（最初の行は 80）。LY=LYC と V-blank は前の行のドット454。153行は LY を0から0と読み、LY=LYC はドット4 まで153、4〜5 は偽、6 から0。STAT への書き込みの不具合は4つの源を全部有効にして見る。止まっている CPU は、M サイクルの前の2 T 状態の要求を1 M サイクル遅れて見る（`RAISE`、`LATE-BITS`・`LATE-AT`）。2086 のタイマーだけの `LATE-IRQ` はこれに置き換えた（両方だと二重に遅れる）。
  - 2086 電源直後：PC=$0100 で 153行のドット396（前は400）。ドット452 から読むとモード0、OAM は持たれる。LCD を入れた後の最初のフレームは白。
  - 2087・2090 モード3の途中の書き換え：モード3 の間（ドット76〜78 + 長さ）に LCDC・SCY・SCX・BGP・OBP0/1・WY・WX に書いた行だけ、フェッチャーと2つの FIFO で1ドットずつ描き直す（`DRAW-EXACT`）。ほかの行は前と同じ速い描き方。時刻は mealybug の期待の絵（とそのソース）と AGE の `m3-bg-*` から。電源で見出しのロゴと ® のタイルを VRAM に置く（ブート ROM と同じ、mealybug が ® を使う）。
  - 2089 残り：X 0 の物体は SCX によらず11、WX 0 で SCX mod 8 が0でなければ窓は7、WX 166 は0、LCDC ビット0 が切れていても窓の時間は数える（`WIN-TIME`）。LCD を入れた後の最初の行は、読み出しにモード3 の終わりが 79 + 長さ。OAM への書き込みも読み出しと同じ終わり。IME 0 の HALT は、命令の次の M サイクルまでの要求を見る。
  - 結果：suite 106 → 129/130（`oam_bug` だけ）、more.py 460 → 602/609。残り7本：AGE `oam-write`（OAM の不具合らしい、作らない）、gbmicrotest `halt_op_dupe_delay`（原因不明）と `stat_write_glitch_l154_d`（試験の誤りらしい）、`mgb_oam_dma_halt_sprites` 2本（MGB）、strikethrough（DMA 中の OAM スキャンが資料にない）、bully（実機の DMG でも通らない）。mooneye・gambatte・Blargg の音・compare_gb 種1-5・run-play・CPU は前と同じ。速さは R-Type 5.3 → 5.5 ms（M5）。
  - 2091 codex のレビュー（`.work/2084/review/`）：`GB-POWER-ON` が PPU の途中の印（`OAM-EARLY`・`LATE-M2`・`OAM-IRQ` など）と書き込みの記録を戻さず、F5 の後に残りうる、という指摘を採った（`LCD-OFF` を呼び、窓と物体の印も戻す）。ほかに指摘なし。日本語の説明書はサブエージェントが英語にそろえた。
  - 利用者の決めること（聞いたが返事なし、おすすめで進めた）：タイマーの遅れの置き換え、`oam_bug` は作らない、bully は外す。

