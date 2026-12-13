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
  - 決めたこと（データにないもの）：HALT と STOP の M サイクル数、IME が 1 の時の EI の印は、公開データと比べない（データを作ったエミュレーターの都合）。EI は IME が 1 の時は何も遅らせない。HALT から割り込みに入る時は 1 M サイクル多い。STOP の働きは段階2で機種が `STOP-HOOK` に入れる。
  - 段階2に残すもの：Blargg の `halt_bug` と mooneye の HALT・DI の4本（PPU の割り込みを待つ）、mooneye の命令の時間の試験（OAM DMA を使う）。
  - 速さは測っていない（段階6で3台）。ただし `cpu_instrs` の 55 秒分が M5 で約 1.9 秒で終わる。
  - codex のレビュー（`.work/1875/review/`）：指摘なし。
