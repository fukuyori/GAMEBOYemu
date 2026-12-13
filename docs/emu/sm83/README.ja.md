# SM83（Forthで書いたCPU）

ゲームボーイのCPUです（LR35902のチップの中にあります）。全部の命令があります。前置きCBの命令、割り込み、HALTとその不具合、ない命令（CPUが止まる）も入っています。[FORTH/Sigma](https://github.com/fukuyori/ForthSigma)のためにForthだけで書いてあります。[English](README.md)

メモリーの読み書きの1回ごとに、命令の中での時刻（Mサイクル）があります。このため機種の側で、レジスターをいつ読み書きされたかが分かります。

## 使い方

リポジトリのルートから読み込みます。語は語彙`SM83`に入ります。メモリーは`emu/6502/bus.fs`のページの表です。SG-1000M3emuのZ80と同じく、ForthSigmaから写しました。

```forth
INCLUDE emu/sm83/sm83.fs
ALSO SM83
POWER-ON  0 R.PC !
$3E RAM C!  $2A RAM 1+ C!     \ 0番地に LD A,$2A
CYCLES @ 1+ RUN               \ 1命令
R.A @ .                       \ 42
```

| 語 | 働き |
|---|---|
| `POWER-ON` | DMGのブートROMが終わった時の状態：AF $01B0、BC $0013、DE $00D8、HL $014D、SP $FFFE、PC $0100、IME 0、`CYCLES` 0 |
| `RUN ( cycle -- )` | `CYCLES`がこの値に届くまで、命令と割り込みを動かす。命令の途中では止まらない |
| `CYCLES` | Tステート（1秒に4,194,304）。1 Mサイクルは4 |
| `R.A` `R.F` `R.BC` `R.DE` `R.HL` `R.SP` `R.PC` | レジスター。対のレジスターは16ビットの値。Fは上の4ビットだけ（Z 128、N 64、H 32、C 16） |
| `AF@` `AF!` | AFを1つの値として読み書きする |
| `IME` `EI-STATE` | 割り込みの許可。`EI-STATE`はEIの後で1、次の命令の間は2。その命令の終わりでIMEが1になる |
| `HALTED` `HALT-BUG` `LOCKED` | HALTの後。次の命令を2回読む。ない命令で止まった |
| `R.IE` `R.IF` | $FFFFと$FF0F。機種はここに持つ。変えたら`STOP-UPDATE`を呼ぶ |
| `STOP-HOOK` | 遅延語。STOP（$10）が呼ぶ。機種が設定するまでは何もしない |
| `INT-SYNC ( cycle -- )` | 遅延語。割り込みに入る途中、CPUがどれに入るか決める前に呼ぶ。機種はその時刻（PCの上位を書くMサイクル）まで割り込みの要求を進める。機種が設定するまでは何もしない |
| `MAP-RAM` `MAP-ROM` `MAP-IO` `IO-READ-XT` `IO-WRITE-XT` `IO-CYCLE` | メモリーと、メモリーに置いたI/O。ForthSigmaの6502と同じ。`IO-CYCLE`はその読み書きのMサイクルの最初のTステート |

### 時刻

Mサイクルごとに、読み書きの前に`CYCLES`に4を足します。このため読み書きの時は`IO-CYCLE`＝`CYCLES`−4です。命令の最初のMサイクルは命令の読み出しです。メモリーを使わないサイクルは、SingleStepTests/sm83のデータと同じ所に数えます。例えばCALLは2バイトを読み、1 Mサイクル待ち、PCの上位、下位の順に書きます。

### 割り込み

`RUN`は命令と命令の間で割り込みを見ます。IMEが1で、`R.IE` AND `R.IF`の下5ビットのどれかが1なら、一番下のビットの割り込みに入ります。5 Mサイクル（メモリーを使わない2つ、PCの上位、下位、もう1つ）かかり、IMEは0、IFのそのビットは0、PCは$40・$48・$50・$58・$60になります。CPUはPCの上位を書いた後で、その書き込みのMサイクルの時のIEとIFからどの割り込みに入るか決め（その最初のT状態で`INT-SYNC`を呼びます）、その時にIFのそのビットを0にします。それより後の要求は次まで待ちます。その書き込みがIEに入って割り込みがなくなった時は、PCは0になり、IFは変わりません（mooneyeの`ie_push`と同じ）。

EIは次の命令の後でIMEを1にします。DIはそれを取り消します。IMEがもう1の時のEIは何も遅らせません。RETIはすぐにIMEを1にします。

機種は`R.IF`のビットを1にして`STOP-UPDATE`を呼んで、割り込みを求めます。CPUが遅れずに見られるように、機種のハードウェアが割り込みを求めうる時刻ごとに、`RUN`の上限を区切ってください。

### HALT

IMEが1の時、または何も求められていない時、HALTは`R.IE` AND `R.IF`が0でなくなるまで待ちます。IMEが1なら、すぐ割り込みに入ります。HALTしていない時と同じ5 Mサイクルです（機械全体でのmooneyeのHALTとPPUの割り込みの試験がこれを求めます）。IMEが0なら、HALTの次から続けます。待っている間、`RUN`は1 Mサイクルきざみで上限まで進みます。

IMEが0で、もう割り込みが求められている時は、HALTしません。HALTの次の命令を2回読みます（1回目はPCが進みません）。EIの直後のHALTもHALTしません。割り込みに入り、HALTに戻ります。

STOPは`STOP-HOOK`を呼びます。STOPのほかの働きは機種の側で作ります（段階2）。D3、DB、DD、E3、E4、EB、EC、ED、F4、FC、FDの命令はCPUを止めたままにします。割り込みでも起きません。

## 試験

リポジトリのルートから動かします。

- `sigma emu/sm83/tests/run.fs`：公開のデータにないものの56件の確かめ。割り込み、優先順位、EIとDI、RETI、HALTとその不具合、EIの後のHALT、積む時のIEへの書き込み、ない命令、`POWER-ON`。
- `python3 emu/sm83/tests/public.py sigma FOLDER`：[SingleStepTests/sm83](https://github.com/SingleStepTests/sm83)のデータ（MIT License、このリポジトリにはない。FOLDERはその`v1`）。500ファイル、500,000件が全部一致します。レジスター、IME、EI、メモリー、Mサイクルの数、メモリーの読み書きの1回ごとのMサイクル。例外が2つあり、台本に書いてあります。HALTとSTOPでは、データは3 Mサイクルと数えています。これはデータを作ったエミュレーターでその後に続く命令の分なので、時間は比べません。IMEがもう1の時のEIでは、データはEIが待っていると記録しています。何の働きもないので比べません。
- `sigma emu/sm83/tests/testrom.fs FILE.gb [SECONDS]`：テストROMを、試験用の小さな機械（MBC1のバンクのあるROM、RAM、タイマー、シリアル、LY）で動かし、ROMの報告を表示します。BlarggのROMは「Passed」（シリアルに送るか、$A004に残す）で合格です。mooneyeのROMは、LD B,Bで終わり、B C D E H Lが3 5 8 13 21 34なら合格、全部$42なら不合格です。ROMはこのリポジトリにはありません。[c-sp/game-boy-test-roms](https://github.com/c-sp/game-boy-test-roms) v7.0のものを使います。
  - 合格、Blargg：`cpu_instrs`（11本全部と、全部をまとめた1本）、`instr_timing`、`mem_timing`、`mem_timing-2`。
  - 合格、mooneyeの`acceptance`：`ei_sequence`、`ei_timing`、`halt_ime1_timing`、`if_ie_registers`、`intr_timing`、`rapid_di_ei`、`reti_intr_timing`、`div_timing`、`pop_timing`、`instr/daa`、`interrupts/ie_push`。
  - 機械の全部がある段階2に残すもの：Blarggの`halt_bug`と、mooneyeの`halt_ime0_ei`、`halt_ime0_nointr_timing`、`halt_ime1_timing2-GS`、`di_timing-GS`はPPUの割り込みを待ちます。mooneyeのCALL、JP、RET、RETI、RST、PUSH、ADD SP、LD HL,SPの時間の試験はOAM DMAを使います。試験用の機械にはどちらもありません。
