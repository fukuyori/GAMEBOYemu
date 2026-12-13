\ The APU of the DMG; loaded by emu/gb/gb.fs after the timer (it needs SYS and DIV-BASE).
\ From Pan Docs (Audio, Audio Registers, Audio details) and the gbdev wiki "Gameboy sound hardware".
\ The APU is brought up to a cycle lazily (APU-TO): at each access to FF10-FF3F, at a write to DIV, at the end of a
\ frame. Up to there, each channel adds up its analog level times the T-states it held it (its area); the frame
\ sequencer and the samples are events on the way.
\ Levels: a DAC turns digital d (0-15) into 15 - 2d (Pan Docs: 0 is +1, 15 is -1; here 15 times that); a DAC that is
\ off gives 0. Left and right are the sums of the channels that NR51 sends there, times NR50's volume + 1.
\ Sample n of 48000 a second is the mean over the T-states c with c * 48000 / 4194304 = n (rounded down), times 64:
\ at most 60 * 8 * 64 = 30720. RAW-L and RAW-R keep it; the PCM is that through the high-pass filter.
\ Chosen here, where the documents leave it open, is marked "chosen".

\ ---- Registers as written (FF10-FF3F); reads OR in the bits that are not there (gbdev wiki's table)
CREATE SOUND 48 ALLOT
CREATE SOUND-MASK $80 C, $3F C, $00 C, $FF C, $BF C, $FF C, $3F C, $00 C, $FF C, $BF C, $7F C, $FF C, $9F C, $FF C,
 $BF C, $FF C, $FF C, $00 C, $00 C, $BF C, $00 C, $00 C, $70 C, $FF C, $FF C, $FF C, $FF C, $FF C, $FF C, $FF C,
 $FF C, $FF C, 16 ALLOT SOUND-MASK 32 + 16 ERASE
: NR ( address -- c-addr ) $FF10 - SOUND + ;
: NR@ ( address -- byte ) NR C@ ;
: WAVE-RAM ( -- c-addr ) $FF30 NR ;

\ ---- The channels 0-3 (Pan Docs' CH1-CH4)
: CHANNELS CREATE 4 CELLS ALLOT DOES> SWAP CELLS + ;
CHANNELS CH-ON    \ the generator runs (NR52 bits 0-3)
CHANNELS LEN      \ length counter: down to 0
CHANNELS LEN-EN
CHANNELS FREQ     \ the 11-bit period of channels 0-2
CHANNELS CH-NEXT     \ the cycle of the next step of the channel's timer
CHANNELS CH-POS      \ duty position 0-7, wave position 0-31
CHANNELS AT       \ the area is counted up to this cycle
CHANNELS VOL      \ envelope volume
CHANNELS ENV-TIMER CHANNELS ENV-PER CHANNELS ENV-UP
CHANNELS DUTY-BIT \ a pulse channel's output bit, taken at its last step (0 after the APU is turned on)
: NRX ( n i -- address ) SWAP 5 * + $FF10 + ; \ register i (0-4) of channel n
: DAC? ( n -- flag ) DUP 2 = IF DROP $FF1A NR@ 128 AND 0<> ELSE 2 NRX NR@ $F8 AND 0<> THEN ;
: CAP ( n -- 64|256 ) 2 = IF 256 ELSE 64 THEN ;
CREATE DUTIES $01 C, $81 C, $87 C, $7E C, \ the gbdev wiki's waveforms; position 0 is the leftmost bit (chosen)
VARIABLE SAMPLE-BUF \ the wave channel's last sample
VARIABLE LAST-READ  \ the cycle when it read it
VARIABLE LFSR
VARIABLE SHADOW VARIABLE SWEEP-TIMER VARIABLE SWEEP-EN VARIABLE NEG-USED
VARIABLE SWEEP-OFF-AT \ the tick at which the sweep last turned channel 0 off: NR52 shows it on during that cycle
VARIABLE POWER
VARIABLE FS-STEP \ the next step of the frame sequencer, 0-7
VARIABLE FS-AT   \ the cycle of its next tick
VARIABLE FS-SKIP \ the next tick does nothing (the APU was turned on while DIV bit 4 was 1)
VARIABLE APU-T   \ everything is done up to this cycle

: PERIOD ( n -- T-states ) \ of the channel's timer
 CASE 0 OF 2048 0 FREQ @ - 4 * ENDOF 1 OF 2048 1 FREQ @ - 4 * ENDOF 2 OF 2048 2 FREQ @ - 2* ENDOF
  3 OF $FF22 NR@ DUP 7 AND ?DUP IF 16 * ELSE 8 THEN SWAP 4 RSHIFT LSHIFT ENDOF ENDCASE ;
: DIGITAL ( n -- 0-15 )
 DUP CH-ON @ 0= IF DROP 0 EXIT THEN
 CASE
  0 OF 0 DUTY-BIT @ IF 0 VOL @ ELSE 0 THEN ENDOF
  1 OF 1 DUTY-BIT @ IF 1 VOL @ ELSE 0 THEN ENDOF
  2 OF SAMPLE-BUF @ $FF1C NR@ 5 RSHIFT 3 AND ?DUP IF 1- RSHIFT ELSE DROP 0 THEN ENDOF
  3 OF LFSR @ 1 AND IF 3 VOL @ ELSE 0 THEN ENDOF ENDCASE ;
: LEVEL ( n -- level ) DUP DAC? IF DIGITAL 2* 15 SWAP - ELSE DROP 0 THEN ;

\ ---- One step of a channel's timer, at CH-NEXT
: WAVE-READ ( -- ) \ the wave channel moves to its next sample
 2 CH-NEXT @ LAST-READ ! 2 CH-POS @ 1+ 31 AND DUP 2 CH-POS ! DUP 2/ WAVE-RAM + C@ SWAP 1 AND IF 15 AND ELSE 4 RSHIFT THEN SAMPLE-BUF ! ;
: LFSR-STEP ( -- ) \ Pan Docs: XNOR of bits 0 and 1 into bit 15 (and 7 in 7-bit mode), then a shift right
 LFSR @ DUP 1 RSHIFT XOR 1 AND 1 XOR >R
 LFSR @ $7FFF AND R@ 15 LSHIFT OR $FF22 NR@ 8 AND IF $FF7F AND R@ 7 LSHIFT OR THEN 1 RSHIFT LFSR ! R> DROP ;
: PULSE-STEP ( n -- ) \ the next position, and its bit of the duty that NRx1 has now
 DUP CH-POS @ 1+ 7 AND 2DUP SWAP CH-POS ! OVER 5 * $FF11 + NR@ 6 RSHIFT DUTIES + C@ SWAP 7 SWAP - RSHIFT 1 AND
 SWAP DUTY-BIT ! ;
: STEP ( n -- )
 DUP CASE
  0 OF 0 PULSE-STEP ENDOF
  1 OF 1 PULSE-STEP ENDOF
  2 OF WAVE-READ ENDOF
  3 OF $FF22 NR@ 4 RSHIFT 14 < IF LFSR-STEP THEN ENDOF ENDCASE
 DUP PERIOD SWAP CH-NEXT +! ;
VARIABLE HEARD \ for tests: a channel sent to an output had a digital output above 0 for a time
: HEAR ( n end -- ) \ from AT to end
 HEARD @ IF 2DROP EXIT THEN OVER AT @ > 0= IF DROP EXIT THEN
 $FF25 NR@ OVER RSHIFT $11 AND IF DIGITAL IF TRUE HEARD ! THEN ELSE DROP THEN ;
\ Many steps at once: a pulse channel goes round 8 positions, the wave channel 32, and between two writes to the
\ APU and two ticks of the frame sequencer its level at each position stays the same. LV keeps, for channels 0-2,
\ the sums of the levels at positions 0 to k-1 (k = 0 to the round); made again when LV-OK is false. (A high wave,
\ such as the 65 kHz one that Marble Madness keeps playing, takes 35000 steps a frame one at a time.)
CREATE LV 3 33 * CELLS ALLOT CREATE LV-OK 3 CELLS ALLOT
VARIABLE LEAP? TRUE LEAP? ! \ for tests: false steps one at a time
: LV-DIRTY ( -- ) LV-OK 3 CELLS ERASE ;
: ROUND ( n -- positions ) 2 = IF 32 ELSE 8 THEN ;
: LV-TABLE ( n -- addr ) 33 * CELLS LV + ;
: LEVEL-AT ( n k -- level ) \ the level the channel has after a step to position k
 OVER 2 = IF NIP DUP 2/ WAVE-RAM + C@ SWAP 1 AND IF 15 AND ELSE 4 RSHIFT THEN
  SAMPLE-BUF @ SWAP SAMPLE-BUF ! 2 LEVEL SWAP SAMPLE-BUF ! EXIT THEN
 OVER 5 * $FF11 + NR@ 6 RSHIFT DUTIES + C@ SWAP 7 SWAP - RSHIFT 1 AND { n bit }
 n DUTY-BIT @ bit n DUTY-BIT ! n LEVEL SWAP n DUTY-BIT ! ;
: LV-MAKE ( n -- ) { n } n LV-TABLE { t } 0 t ! n ROUND 0 DO t I CELLS + @ n I LEVEL-AT + t I 1+ CELLS + ! LOOP
 TRUE n CELLS LV-OK + ! ;
: LV-SUM ( n from count -- sum ) \ the levels at the positions from, from+1, ... (count of them, round and round)
 ROT DUP CELLS LV-OK + @ 0= IF DUP LV-MAKE THEN DUP ROUND SWAP LV-TABLE { from count r t }
 count r /MOD t r CELLS + @ * SWAP ( sum rest ) from + DUP r > IF
  r - CELLS t + @ t r CELLS + @ + ELSE CELLS t + @ THEN t from CELLS + @ - + ;
: CH-LEAP ( area n b -- area ) \ the steps up to b but the last, at once; n is channel 0-2, right after a step
 { n b } b n CH-NEXT @ - n PERIOD / { m } \ m + 1 steps are due; m of them here
 n n CH-POS @ m LV-SUM n PERIOD * + \ the levels at the positions it leaves
 m n PERIOD * n CH-NEXT +! n CH-NEXT @ n PERIOD - n AT ! \ AT at the last step of these, CH-NEXT at the next
 n CH-POS @ m + n ROUND 1- AND n CH-POS !
 n 2 = IF n AT @ LAST-READ ! 2 CH-POS @ DUP 2/ WAVE-RAM + C@ SWAP 1 AND IF 15 AND ELSE 4 RSHIFT THEN SAMPLE-BUF !
 ELSE n CH-POS @ n 5 * $FF11 + NR@ 6 RSHIFT DUTIES + C@ SWAP 7 SWAP - RSHIFT 1 AND n DUTY-BIT !
 THEN ;
: CH-TO ( n b -- area ) \ the channel's area from AT to b; its steps up to b are done
 { n b } 0
 n CH-ON @ IF BEGIN n CH-NEXT @ b > 0= WHILE
  n n CH-NEXT @ HEAR n LEVEL n CH-NEXT @ n AT @ - * + n CH-NEXT @ n AT ! n STEP
  n 3 < HEARD @ AND LEAP? @ AND IF b n CH-NEXT @ - n PERIOD 2* > IF n b CH-LEAP THEN THEN REPEAT THEN
 n b HEAR n LEVEL b n AT @ - * + b n AT ! ;

\ ---- Samples
4194304 CONSTANT GB-HZ 48000 CONSTANT RATE
VARIABLE SAMPLE-N  \ the sample being made, since power on
VARIABLE SAMPLE-END \ the cycle where it ends
VARIABLE SUM-L VARIABLE SUM-R VARIABLE ACC-L VARIABLE ACC-R
2048 CONSTANT MOST-SAMPLES
CREATE RAW-L MOST-SAMPLES CELLS ALLOT CREATE RAW-R MOST-SAMPLES CELLS ALLOT
CREATE SAMPLES MOST-SAMPLES 4 * ALLOT \ the PCM: left and right, 16 bits each
VARIABLE SAMPLE# \ samples in the buffers
: START-OF ( n -- cycle ) GB-HZ * RATE 1- + RATE / ;
\ The high-pass filter of Pan Docs, with the DMG's 0.999958 a T-state: 0.999958 ^ (4194304 / 48000) = 0.996337,
\ 65296 / 65536 here. CHARGE is the capacitor times 65536. Without a DAC on, the output is 0.
65296 CONSTANT HPF-K
VARIABLE CHARGE-L VARIABLE CHARGE-R
: ANY-DAC? ( -- flag ) 0 DAC? 1 DAC? OR 2 DAC? OR 3 DAC? OR ;
: HPF ( in a-charge -- out )
 ANY-DAC? 0= IF 2DROP 0 EXIT THEN
 { in ch } in 65536 * ch @ - 65536 / DUP HPF-K * in 65536 * SWAP - ch ! ;
: CLAMP ( n -- n ) -32768 MAX 32767 MIN ;
: SAMPLE-DONE ( -- )
 SAMPLE-END @ SAMPLE-N @ START-OF - >R
 SAMPLE# @ MOST-SAMPLES < IF
  SUM-L @ 64 * R@ / SUM-R @ 64 * R@ / 2DUP RAW-R SAMPLE# @ CELLS + ! RAW-L SAMPLE# @ CELLS + !
  CHARGE-R HPF CLAMP SWAP CHARGE-L HPF CLAMP SAMPLES SAMPLE# @ 4 * + DUP >R W! R> 2 + W!
  1 SAMPLE# +! THEN R> DROP
 0 SUM-L ! 0 SUM-R ! 1 SAMPLE-N +! SAMPLE-N @ 1+ START-OF SAMPLE-END ! ;
: MIX-TO ( b -- ) \ every channel up to b, into the sums
 0 ACC-L ! 0 ACC-R !
 4 0 DO DUP I SWAP CH-TO $FF25 NR@ I RSHIFT DUP 16 AND IF OVER ACC-L +! THEN 1 AND IF ACC-R +! ELSE DROP THEN LOOP
 ACC-L @ $FF24 NR@ 4 RSHIFT 7 AND 1+ * SUM-L +! ACC-R @ $FF24 NR@ 7 AND 1+ * SUM-R +! APU-T ! ;

\ ---- The frame sequencer: a tick at each falling edge of DIV bit 4 (SYS bit 12), steps 0-7:
\ length at 0 2 4 6, sweep at 2 6, envelope at 7. Chosen from gambatte's ch2_init_reset_env_counter_timing tests:
\ when the APU is turned on while DIV bit 4 is 1 (4 T-states after the write), the first tick does nothing; a trigger
\ takes a tick of the next 4 T-states as before it.
: CH-OFF ( n -- ) FALSE SWAP CH-ON ! ;
: SWEEP-CALC ( -- freq ) \ and the overflow check
 SHADOW @ DUP $FF10 NR@ 7 AND RSHIFT $FF10 NR@ 8 AND IF NEGATE TRUE NEG-USED ! THEN +
 DUP 2047 > IF 0 CH-OFF THEN ;
: SWEEP-CLOCK ( cycle -- )
 SWEEP-EN @ 0= IF DROP EXIT THEN
 -1 SWEEP-TIMER +! SWEEP-TIMER @ IF DROP EXIT THEN
 $FF10 NR@ 4 RSHIFT 7 AND ?DUP 0= IF 8 SWEEP-TIMER ! DROP EXIT THEN SWEEP-TIMER !
 0 CH-ON @ >R SWEEP-CALC DUP 2047 > 0= $FF10 NR@ 7 AND 0<> AND IF DUP SHADOW ! 0 FREQ ! SWEEP-CALC THEN DROP
 R> 0 CH-ON @ 0= AND IF SWEEP-OFF-AT ! ELSE DROP THEN ; \ NR52 still shows it on at this cycle (gambatte's
 \ ch1_init_reset_sweep_counter_timing_nr52)
: LEN-CLOCK ( -- ) 4 0 DO I LEN-EN @ I LEN @ 0<> AND IF -1 I LEN +! I LEN @ 0= IF I CH-OFF THEN THEN LOOP ;
: ENV-CLOCK ( -- )
 4 0 DO I 2 <> I ENV-PER @ 0<> AND IF
  -1 I ENV-TIMER +! I ENV-TIMER @ 0= IF I ENV-PER @ I ENV-TIMER !
   I ENV-UP @ IF I VOL @ 15 < IF 1 I VOL +! THEN ELSE I VOL @ 0> IF -1 I VOL +! THEN THEN THEN THEN LOOP ;
: FS-TICK ( cycle -- ) \ the tick of this cycle
 LV-DIRTY
 FS-SKIP @ IF FALSE FS-SKIP ! DROP EXIT THEN
 POWER @ 0= IF DROP EXIT THEN
 FS-STEP @ 1 AND 0= IF LEN-CLOCK THEN
 FS-STEP @ 3 AND 2 = IF SWEEP-CLOCK ELSE DROP THEN
 POWER @ IF
  FS-STEP @ 7 = IF ENV-CLOCK THEN
  FS-STEP @ 1+ 7 AND FS-STEP ! THEN ;

: APU-TO ( cycle -- ) \ everything up to this cycle, events at it included
 BEGIN FS-AT @ SAMPLE-END @ MIN 2DUP < 0= WHILE
  DUP APU-T @ MAX MIX-TO DUP FS-AT @ = IF FS-AT @ FS-TICK 8192 FS-AT +! THEN SAMPLE-END @ = IF SAMPLE-DONE THEN
 REPEAT DROP APU-T @ MAX MIX-TO ;
: APU-DIV ( cycle -- ) \ before a write to DIV: SYS becomes 0, a tick when bit 12 was 1
 DUP APU-TO DUP SYS 4096 AND IF DUP FS-TICK THEN 8192 + FS-AT ! ;

\ ---- Writes
: NEXT-NO-LEN? ( -- flag ) FS-SKIP @ FS-STEP @ 1 AND 0<> OR ; \ the next tick does not clock length
: ENV-STEP ( cycle -- step ) DROP FS-SKIP @ IF -1 ELSE FS-STEP @ THEN ; \ the next tick's step, -1 for none
: ENV-START ( n cycle -- )
 OVER 2 NRX NR@ { n t v } v 4 RSHIFT n VOL ! v 7 AND n ENV-PER ! v 8 AND 0<> n ENV-UP !
 v 7 AND ?DUP 0= IF 8 THEN t ENV-STEP 7 = IF 1+ THEN n ENV-TIMER ! ;
: SWEEP-START ( -- )
 0 FREQ @ SHADOW ! FALSE NEG-USED !
 $FF10 NR@ 4 RSHIFT 7 AND ?DUP 0= IF 8 THEN SWEEP-TIMER !
 $FF10 NR@ $77 AND 0<> SWEEP-EN ! $FF10 NR@ 7 AND IF SWEEP-CALC DROP THEN ;
VARIABLE PULSE-DELAY 8 PULSE-DELAY ! \ T-states from a trigger to a pulse channel's first count (gambatte's tests)
VARIABLE WAVE-DELAY 6 WAVE-DELAY ! \ T-states from a trigger to the wave channel's first count (chosen, see tests)
VARIABLE CORRUPT-AT 2 CORRUPT-AT ! \ a trigger this many T-states before the wave channel reads corrupts (chosen)
: WAVE-CORRUPT ( cycle -- ) \ DMG: a trigger just as the running wave channel reads overwrites the start of wave RAM
 2 CH-ON @ 0= IF DROP EXIT THEN 2 CH-NEXT @ SWAP - CORRUPT-AT @ <> IF EXIT THEN
 2 CH-POS @ 1+ 31 AND 2/ DUP 4 < IF WAVE-RAM + C@ WAVE-RAM C! ELSE -4 AND WAVE-RAM + WAVE-RAM 4 MOVE THEN ;
: TRIGGER ( n cycle -- )
 { n t } n 2 = IF t WAVE-CORRUPT THEN
 FS-AT @ t 4 + > 0= IF FS-AT @ FS-TICK 8192 FS-AT +! THEN \ a trigger counts a tick of the next 4 T-states as before it
 TRUE n CH-ON !
 n LEN @ 0= IF n CAP NEXT-NO-LEN? n LEN-EN @ AND IF 1- THEN n LEN ! THEN
 t n PERIOD + n CH-NEXT ! t n AT !
 n CASE
  0 OF 0 t ENV-START SWEEP-START PULSE-DELAY @ 0 CH-NEXT +! ENDOF
  1 OF 1 t ENV-START PULSE-DELAY @ 1 CH-NEXT +! ENDOF
  2 OF 0 2 CH-POS ! WAVE-DELAY @ 2 CH-NEXT +! ENDOF
  3 OF 3 t ENV-START 0 LFSR ! ENDOF ENDCASE
 n DAC? 0= IF n CH-OFF THEN ;
: NRX4-WRITE ( byte n cycle -- )
 { v n t } n LEN-EN @ 0= v 64 AND 0<> AND NEXT-NO-LEN? AND n LEN @ 0<> AND IF \ an extra length clock
  -1 n LEN +! n LEN @ 0= v 128 AND 0= AND IF n CH-OFF THEN THEN
 v 64 AND 0<> n LEN-EN !
 n 3 < IF n FREQ @ 255 AND v 7 AND 8 LSHIFT OR n FREQ ! THEN
 v 128 AND IF n t TRIGGER THEN ;
: ZOMBIE ( old new n -- ) \ a write to NRx2 while the channel runs (Pan Docs; the DMG differs in some cases)
 { old new n } n VOL @
 old 7 AND 0= IF 1+ ELSE old 8 AND 0= IF 2 + THEN THEN
 old new XOR 8 AND IF 16 SWAP - THEN 15 AND n VOL !
 new 7 AND n ENV-PER ! new 8 AND 0<> n ENV-UP ! ; \ the new pace and direction count from now (gambatte's tests)
: LEN-WRITE ( byte n -- ) DUP 2 = IF SWAP 256 SWAP - ELSE SWAP 63 AND 64 SWAP - THEN SWAP LEN ! ;
: POWER-OFF ( -- ) $FF10 NR 22 ERASE FALSE POWER ! 4 0 DO I CH-OFF FALSE I LEN-EN ! 0 I FREQ ! LOOP ;
: POWER-UP ( cycle -- ) 4 + SYS 4096 AND 0<> FS-SKIP ! TRUE POWER ! 0 FS-STEP ! 0 0 CH-POS ! 0 1 CH-POS ! 0 0 DUTY-BIT ! 0 1 DUTY-BIT ! 0 SAMPLE-BUF ! ;
DEFER WAVE-ACCESS ( address cycle -- address' true | false ) \ wave RAM while the wave channel runs; set below
: APU-WRITE-REG ( byte address cycle -- )
 { v a t } t APU-TO
 a $FF30 $FF40 WITHIN IF 2 CH-ON @ IF a t WAVE-ACCESS IF v SWAP NR C! THEN ELSE v a NR C! THEN EXIT THEN
 a $FF26 = IF v 128 AND IF POWER @ 0= IF t POWER-UP THEN ELSE POWER @ IF POWER-OFF THEN THEN EXIT THEN
 POWER @ 0= IF \ the DMG keeps its length counters writable
  a CASE $FF11 OF v 0 LEN-WRITE ENDOF $FF16 OF v 1 LEN-WRITE ENDOF $FF1B OF v 2 LEN-WRITE ENDOF
   $FF20 OF v 3 LEN-WRITE ENDOF ENDCASE EXIT THEN
 a NR@ v a NR C!
 a CASE
  $FF10 OF 8 AND v 8 AND 0= AND NEG-USED @ AND IF 0 CH-OFF THEN ENDOF
  $FF11 OF DROP v 0 LEN-WRITE ENDOF $FF16 OF DROP v 1 LEN-WRITE ENDOF
  $FF1B OF DROP v 2 LEN-WRITE ENDOF $FF20 OF DROP v 3 LEN-WRITE ENDOF
  $FF12 OF 0 CH-ON @ IF v 0 ZOMBIE ELSE DROP THEN 0 DAC? 0= IF 0 CH-OFF THEN ENDOF
  $FF17 OF 1 CH-ON @ IF v 1 ZOMBIE ELSE DROP THEN 1 DAC? 0= IF 1 CH-OFF THEN ENDOF
  $FF21 OF 3 CH-ON @ IF v 3 ZOMBIE ELSE DROP THEN 3 DAC? 0= IF 3 CH-OFF THEN ENDOF
  $FF1A OF DROP 2 DAC? 0= IF 2 CH-OFF THEN ENDOF
  $FF13 OF DROP 0 FREQ @ $700 AND v OR 0 FREQ ! ENDOF
  $FF18 OF DROP 1 FREQ @ $700 AND v OR 1 FREQ ! ENDOF
  $FF1D OF DROP 2 FREQ @ $700 AND v OR 2 FREQ ! ENDOF
  $FF14 OF DROP v 0 t NRX4-WRITE ENDOF $FF19 OF DROP v 1 t NRX4-WRITE ENDOF
  $FF1E OF DROP v 2 t NRX4-WRITE ENDOF $FF23 OF DROP v 3 t NRX4-WRITE ENDOF
  NIP ENDCASE ;

: APU-WRITE ( byte address cycle -- ) APU-WRITE-REG LV-DIRTY ;

\ ---- Reads
: APU-READ ( address cycle -- byte )
 { a t } t APU-TO
 a $FF30 $FF40 WITHIN IF 2 CH-ON @ IF a t WAVE-ACCESS IF NR C@ ELSE 255 THEN ELSE a NR C@ THEN EXIT THEN
 a $FF26 = IF POWER @ 128 AND $70 OR 4 0 DO I CH-ON @ IF 1 I LSHIFT OR THEN LOOP
  SWEEP-OFF-AT @ t = IF 1 OR THEN EXIT THEN
 a NR@ a $FF10 - SOUND-MASK + C@ OR ;

\ ---- Wave RAM while the wave channel runs (DMG): only at the cycle when the channel reads it, and then the byte it
\ reads; else reads give $FF and writes are lost. LAST-READ: the cycle of the last read (chosen: an access at it).
:NONAME ( address cycle -- address' true | false )
 NIP LAST-READ @ = IF 2 CH-POS @ 2/ $FF30 + TRUE ELSE FALSE THEN ; IS WAVE-ACCESS

\ ---- Power on: what the boot ROM leaves: channel 0 runs (the boot sound, period $7C1), its volume chosen 0
CREATE SOUND-BOOT $80 C, $BF C, $F3 C, $FF C, $BF C, $00 C, $3F C, $00 C, $FF C, $BF C, $7F C, $FF C, $9F C, $FF C,
 $BF C, $00 C, $FF C, $00 C, $00 C, $BF C, $77 C, $F3 C, $F1 C,
CREATE WAVE-BOOT $84 C, $40 C, $43 C, $AA C, $2D C, $78 C, $92 C, $3C C, $60 C, $59 C, $59 C, $B0 C, $34 C, $B8 C, $2E C, $DA C,
: APU-POWER-ON ( -- ) \ at cycle 0, after the timer's
 SOUND 48 ERASE SOUND-BOOT SOUND 23 MOVE WAVE-BOOT WAVE-RAM 16 MOVE
 4 0 DO FALSE I CH-ON ! 0 I LEN ! FALSE I LEN-EN ! 0 I FREQ ! NEVER I CH-NEXT ! 0 I CH-POS ! 0 I AT ! 0 I VOL !
  0 I ENV-TIMER ! 0 I ENV-PER ! FALSE I ENV-UP ! 0 I DUTY-BIT ! LOOP
 TRUE POWER ! 0 SAMPLE-BUF ! NEVER LAST-READ ! 0 LFSR ! 0 SHADOW ! 0 SWEEP-TIMER ! FALSE SWEEP-EN ! FALSE NEG-USED ! NEVER SWEEP-OFF-AT !
 $7C1 0 FREQ ! TRUE 0 CH-ON ! 2 0 CH-POS ! 24 0 CH-NEXT ! 3 0 ENV-PER ! 8 0 ENV-TIMER ! \ from gambatte's ch1_init_pos
 0 APU-T ! 1 FS-STEP ! FALSE FS-SKIP ! 0 SYS 8191 AND 8192 SWAP - FS-AT !
 \ step 1 next: from gambatte's ch2_init_env_counter_timing (the boot ROM's last tick was step 0)
 LV-DIRTY 0 SAMPLE-N ! 1 START-OF SAMPLE-END ! 0 SUM-L ! 0 SUM-R ! 0 SAMPLE# ! 0 CHARGE-L ! 0 CHARGE-R ! ;
: SAMPLES-TAKEN ( -- ) 0 SAMPLE# ! ; \ after the samples of a frame are used
