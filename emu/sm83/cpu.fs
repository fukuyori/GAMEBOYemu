\ SM83, the CPU of the Game Boy (in the LR35902 chip): all instructions, interrupts, HALT and its bug.
\ Memory is the page table of bus.fs. CYCLES counts T-states (4,194,304 a second); one M-cycle is 4 of them.
\ Every memory access is one M-cycle: the CPU adds its 4 T-states first, then reads or writes, so that
\ I/O sees in IO-CYCLE the first T-state of that M-cycle. Cycles without memory add 4 T-states each.

\ ---- Registers. BC, DE and HL are cells holding 16 bits; the high register is the second byte of the
\ cell, the low one the first (Sigma runs on little-endian hosts only). F keeps only its high 4 bits.
VARIABLE R.A VARIABLE R.F VARIABLE R.BC VARIABLE R.DE VARIABLE R.HL VARIABLE R.SP VARIABLE R.PC
VARIABLE IME      \ interrupts enabled
VARIABLE EI-STATE \ 1 after EI; 2 while the instruction after EI runs. IME is set at the end of that one.
VARIABLE HALTED   \ 1 after HALT, until an interrupt is requested
VARIABLE HALT-BUG \ 1: the next opcode fetch does not move PC (HALT with IME 0 and an interrupt waiting)
VARIABLE LOCKED   \ 1 after an opcode that does not exist: the CPU stops for good
VARIABLE R.IE VARIABLE R.IF \ $FFFF and $FF0F. The machine reads and writes them, then calls STOP-UPDATE.

: AF@ ( -- n ) R.A @ 8 LSHIFT R.F @ OR ;
: AF! ( n -- ) DUP 240 AND R.F ! 8 RSHIFT 255 AND R.A ! ;

\ TEXT: name text   defines a word that compiles the text in place, without a call.
: TEXT: ( "name" "text" -- )
 CREATE IMMEDIATE 0 PARSE DUP , HERE SWAP DUP ALLOT MOVE ALIGN DOES> DUP CELL+ SWAP @ EVALUATE ;

\ ---- The bus
TEXT: +T ( n -- ) CYCLES +!
TEXT: IDLE ( -- ) 4 CYCLES +!
TEXT: OPCODE ( -- byte ) R.PC @ DUP 1+ 65535 AND R.PC ! 4 +T DUP 8 RSHIFT CELLS READ-PAGES + @ ?DUP IF + C@ ELSE 4 IO-READ THEN
: RD ( address -- byte ) 4 +T DUP 8 RSHIFT CELLS READ-PAGES + @ ?DUP IF + C@ ELSE 4 IO-READ THEN ;
: WR ( byte address -- ) 4 +T DUP 8 RSHIFT CELLS WRITE-PAGES + @ ?DUP IF + C! ELSE 4 IO-WRITE THEN ;
: IMM ( -- byte ) R.PC @ DUP 1+ 65535 AND R.PC ! RD ;
: IMM16 ( -- n ) IMM IMM 8 LSHIFT OR ;
: PUSH16 ( n -- ) \ high byte first; the cycle without memory before it is the instruction's
 R.SP @ 1- 65535 AND OVER 8 RSHIFT OVER WR 1- 65535 AND DUP R.SP ! SWAP 255 AND SWAP WR ;
: POP16 ( -- n ) R.SP @ DUP RD SWAP 1+ 65535 AND DUP RD 8 LSHIFT ROT OR SWAP 1+ 65535 AND R.SP ! ;
TEXT: SIGNED ( byte -- n ) DUP 128 AND 2* -
TEXT: CARRY ( -- 0|1 ) R.F @ 4 RSHIFT 1 AND

\ ---- Flags: Z 128, N 64, H 32, C 16
\ ADD-FLAGS and SUB-FLAGS: index carry * 65536 + A * 256 + operand
CREATE ADD-FLAGS 131072 ALLOT CREATE SUB-FLAGS 131072 ALLOT
CREATE INC-FLAGS 256 ALLOT CREATE DEC-FLAGS 256 ALLOT
: ADD-FLAG ( c a b -- flags )
 { c a b } a b + c + DUP 255 AND 0= 128 AND SWAP 255 > 16 AND OR a 15 AND b 15 AND + c + 15 > 32 AND OR ;
: SUB-FLAG ( c a b -- flags )
 { c a b } a b - c - DUP 255 AND 0= 128 AND SWAP 0< 16 AND OR a 15 AND b 15 AND - c - 0< 32 AND OR 64 OR ;
: TABLES ( -- )
 256 0 DO
  I 0= 128 AND I 15 AND 0= 32 AND OR INC-FLAGS I + C!
  I 0= 128 AND I 15 AND 15 = 32 AND OR 64 OR DEC-FLAGS I + C! LOOP
 131072 0 DO
  I 16 RSHIFT I 8 RSHIFT 255 AND I 255 AND ADD-FLAG ADD-FLAGS I + C!
  I 16 RSHIFT I 8 RSHIFT 255 AND I 255 AND SUB-FLAG SUB-FLAGS I + C! LOOP ;
TABLES

\ 8-bit arithmetic on A
: ADD-C ( byte carry -- )
 OVER R.A @ + OVER + 255 AND >R 16 LSHIFT OR R.A @ 8 LSHIFT OR ADD-FLAGS + C@ R.F ! R> R.A ! ;
: SUB-C ( byte carry -- result )
 R.A @ 2 PICK - OVER - 255 AND >R 16 LSHIFT OR R.A @ 8 LSHIFT OR SUB-FLAGS + C@ R.F ! R> ;
: ADD-A ( byte -- ) 0 ADD-C ;
: ADC-A ( byte -- ) CARRY ADD-C ;
: SUB-A ( byte -- ) 0 SUB-C R.A ! ;
: SBC-A ( byte -- ) CARRY SUB-C R.A ! ;
: AND-A ( byte -- ) R.A @ AND DUP R.A ! 0= 128 AND 32 OR R.F ! ;
: XOR-A ( byte -- ) R.A @ XOR DUP R.A ! 0= 128 AND R.F ! ;
: OR-A ( byte -- ) R.A @ OR DUP R.A ! 0= 128 AND R.F ! ;
: CP-A ( byte -- ) 0 SUB-C DROP ;
: INC-8 ( byte -- byte ) 1+ 255 AND DUP INC-FLAGS + C@ R.F @ 16 AND OR R.F ! ;
: DEC-8 ( byte -- byte ) 1- 255 AND DUP DEC-FLAGS + C@ R.F @ 16 AND OR R.F ! ;

\ Shifts of CB. Each takes the value and gives the result: Z from it, C from the bit shifted out, N and H 0.
: SHIFTED ( result carry -- result ) 4 LSHIFT OVER 0= 128 AND OR R.F ! ;
: RLC-V ( v -- r ) DUP 7 RSHIFT TUCK SWAP 2* OR 255 AND SWAP SHIFTED ;
: RRC-V ( v -- r ) DUP 1 AND TUCK 7 LSHIFT SWAP 1 RSHIFT OR SWAP SHIFTED ;
: RL-V ( v -- r ) DUP 7 RSHIFT SWAP 2* CARRY OR 255 AND SWAP SHIFTED ;
: RR-V ( v -- r ) DUP 1 AND SWAP 1 RSHIFT CARRY 7 LSHIFT OR SWAP SHIFTED ;
: SLA-V ( v -- r ) DUP 7 RSHIFT SWAP 2* 255 AND SWAP SHIFTED ;
: SRA-V ( v -- r ) DUP 1 AND SWAP DUP 128 AND SWAP 1 RSHIFT OR SWAP SHIFTED ;
: SWAP-V ( v -- r ) DUP 4 RSHIFT SWAP 4 LSHIFT OR 255 AND 0 SHIFTED ;
: SRL-V ( v -- r ) DUP 1 AND SWAP 1 RSHIFT SWAP SHIFTED ;
: BIT-V ( v mask -- ) AND 0= 128 AND 32 OR R.F @ 16 AND OR R.F ! ;
\ RLCA, RRCA, RLA, RRA: as the shifts of CB, but Z is always 0
: A-SHIFTED ( -- ) R.F @ 16 AND R.F ! ;

: DAA ( -- )
 R.A @ R.F @ { a f }
 f 64 AND IF
  a f 16 AND IF 96 - THEN f 32 AND IF 6 - THEN 255 AND f 16 AND
 ELSE
  0 a 153 > f 16 AND OR IF 96 OR THEN a 15 AND 9 > f 32 AND OR IF 6 OR THEN
  DUP a + 255 AND SWAP 64 AND 2 RSHIFT
 THEN ( result carry ) OVER 0= 128 AND OR f 64 AND OR R.F ! R.A ! ;

\ 16-bit arithmetic
: ADD-HL ( n -- ) \ Z stays; H from bit 11, C from bit 15
 R.HL @ 2DUP + >R XOR R@ XOR 4096 AND 7 RSHIFT R@ 65536 AND 12 RSHIFT OR R.F @ 128 AND OR R.F ! R> 65535 AND R.HL ! ;
: SP+E ( -- n ) \ for ADD SP,e and LD HL,SP+e: Z and N 0, H and C from the low byte as unsigned numbers
 IMM DUP R.SP @ 2DUP 15 AND SWAP 15 AND + 16 AND 2* >R 255 AND + 256 AND 4 RSHIFT R> OR R.F !
 SIGNED R.SP @ + 65535 AND ;

\ ---- Interrupts. RUN compares CYCLES with one number only, STOP-AT: RUN-LIMIT, or 0 when something
\ has to be looked at between two instructions (an interrupt, HALT, the instruction after EI).
\ The machine requests an interrupt by setting a bit of R.IF and calling STOP-UPDATE; it gives RUN a limit
\ at each time that its hardware may request one, so that the CPU sees the request at that time.
1 62 LSHIFT CONSTANT NEVER
VARIABLE RUN-LIMIT VARIABLE STOP-AT
DEFER STOP-HOOK ( -- ) \ the machine's part of STOP
:NONAME ; IS STOP-HOOK
DEFER INT-SYNC ( cycle -- ) \ the machine brings its requests up to this cycle, before the CPU chooses the interrupt
' DROP IS INT-SYNC
TEXT: PENDING ( -- bits ) R.IE @ R.IF @ AND 31 AND
\ A halted CPU sees a request 2 T-states later than a running one: the bits LATE-BITS, requested at or after 2 T-states
\ before the M-cycle that starts at LATE-AT, do not end HALT in that M-cycle (the machine sets them).
VARIABLE LATE-BITS VARIABLE LATE-AT
: HALT-PENDING ( -- bits ) PENDING LATE-AT @ CYCLES @ = IF LATE-BITS @ INVERT AND THEN ;
: STOP-UPDATE ( -- )
 EI-STATE @ HALT-BUG @ OR HALTED @ OR IF 0 ELSE IME @ IF PENDING IF 0 ELSE RUN-LIMIT @ THEN ELSE RUN-LIMIT @ THEN THEN
 STOP-AT ! ;
: RUN-LIMIT! ( cycle -- ) RUN-LIMIT ! STOP-UPDATE ;
CREATE VECTORS 0 , 64 , 72 , 0 , 80 , 0 , 0 , 0 , 88 , 0 , 0 , 0 , 0 , 0 , 0 , 0 , 96 ,
: TAKE-INT ( -- ) \ 5 M-cycles, also when it ends HALT
 0 HALTED !
 0 IME ! IDLE IDLE
 R.SP @ 1- 65535 AND DUP R.SP ! R.PC @ 8 RSHIFT SWAP WR
 \ After the high byte the CPU chooses and clears its bit of IF; when that byte went to IE and left no interrupt,
 \ PC becomes 0. A request after that waits.
 CYCLES @ 4 - INT-SYNC PENDING ?DUP IF DUP NEGATE AND DUP INVERT R.IF @ AND R.IF ! CELLS VECTORS + @ ELSE 0 THEN >R
 R.SP @ 1- 65535 AND DUP R.SP ! R.PC @ 255 AND SWAP WR
 R> R.PC ! IDLE ;
\ HALT: with IME 0 and an interrupt waiting, the CPU does not halt, and reads the next byte twice. Right after
\ EI it does not halt either: the interrupt is taken, and it returns to the HALT. With IME 0 the CPU decides in the
\ M-cycle after the opcode: a request up to its first T-state counts (AGE's halt-m0-interrupt).
: HALT-OP ( -- )
 IME @ 0= IF CYCLES @ INT-SYNC THEN
 IME @ 0= PENDING 0<> AND IF EI-STATE @ 2 = IF R.PC @ 1- 65535 AND R.PC ! ELSE 1 HALT-BUG ! THEN
 ELSE 1 HALTED ! THEN STOP-UPDATE ;
: LOCK ( -- ) 1 LOCKED ! 1 HALTED ! STOP-UPDATE ;

\ ---- Opcode tables
CREATE MAIN-OPS 256 CELLS ALLOT CREATE CB-OPS 256 CELLS ALLOT
VARIABLE OPS
\ Sigma does not compile :NONAME into another word, so it is evaluated
: OP: ( opcode -- opcode xt ) S" :NONAME" EVALUATE ;
: ;OP ( opcode xt -- ) POSTPONE ; SWAP CELLS OPS @ + ! ; IMMEDIATE
: OP-TEXT ( opcode c-addr u -- ) \ an opcode from a text, from inside a word
 2>R S" :NONAME" EVALUATE 2R> EVALUATE S" ;" EVALUATE SWAP CELLS OPS @ + ! ;
: LIT, ( n -- ) POSTPONE LITERAL ;
: FILL-OPS ( xt table -- ) 256 0 DO 2DUP I CELLS + ! LOOP 2DROP ;
' LOCK MAIN-OPS FILL-OPS \ D3 DB DD E3 E4 EB EC ED F4 FC FD stay so

\ Registers 0-7: B C D E H L (HL) A
: REG ( r -- address ) \ of the byte; not for 6
 CASE 0 OF R.BC 1+ ENDOF 1 OF R.BC ENDOF 2 OF R.DE 1+ ENDOF 3 OF R.DE ENDOF
  4 OF R.HL 1+ ENDOF 5 OF R.HL ENDOF 7 OF R.A ENDOF ENDCASE ;
: REG@, ( address -- ) LIT, POSTPONE C@ ;
: REG!, ( address -- ) LIT, POSTPONE C! ;

\ ---- Main opcodes
MAIN-OPS OPS !
$00 OP: ;OP
$01 OP: IMM16 R.BC ! ;OP  $11 OP: IMM16 R.DE ! ;OP  $21 OP: IMM16 R.HL ! ;OP  $31 OP: IMM16 R.SP ! ;OP
$02 OP: R.A @ R.BC @ WR ;OP  $12 OP: R.A @ R.DE @ WR ;OP
$22 OP: R.A @ R.HL @ DUP 1+ 65535 AND R.HL ! WR ;OP  $32 OP: R.A @ R.HL @ DUP 1- 65535 AND R.HL ! WR ;OP
$0A OP: R.BC @ RD R.A ! ;OP  $1A OP: R.DE @ RD R.A ! ;OP
$2A OP: R.HL @ DUP 1+ 65535 AND R.HL ! RD R.A ! ;OP  $3A OP: R.HL @ DUP 1- 65535 AND R.HL ! RD R.A ! ;OP
$03 OP: IDLE R.BC @ 1+ 65535 AND R.BC ! ;OP  $13 OP: IDLE R.DE @ 1+ 65535 AND R.DE ! ;OP
$23 OP: IDLE R.HL @ 1+ 65535 AND R.HL ! ;OP  $33 OP: IDLE R.SP @ 1+ 65535 AND R.SP ! ;OP
$0B OP: IDLE R.BC @ 1- 65535 AND R.BC ! ;OP  $1B OP: IDLE R.DE @ 1- 65535 AND R.DE ! ;OP
$2B OP: IDLE R.HL @ 1- 65535 AND R.HL ! ;OP  $3B OP: IDLE R.SP @ 1- 65535 AND R.SP ! ;OP
$09 OP: IDLE R.BC @ ADD-HL ;OP  $19 OP: IDLE R.DE @ ADD-HL ;OP  $29 OP: IDLE R.HL @ ADD-HL ;OP  $39 OP: IDLE R.SP @ ADD-HL ;OP
$34 OP: R.HL @ DUP RD INC-8 SWAP WR ;OP  $35 OP: R.HL @ DUP RD DEC-8 SWAP WR ;OP  $36 OP: IMM R.HL @ WR ;OP
$07 OP: R.A @ RLC-V R.A ! A-SHIFTED ;OP  $0F OP: R.A @ RRC-V R.A ! A-SHIFTED ;OP
$17 OP: R.A @ RL-V R.A ! A-SHIFTED ;OP  $1F OP: R.A @ RR-V R.A ! A-SHIFTED ;OP
$27 OP: DAA ;OP
$2F OP: R.A @ 255 XOR R.A ! R.F @ 96 OR R.F ! ;OP
$37 OP: R.F @ 128 AND 16 OR R.F ! ;OP
$3F OP: R.F @ DUP 128 AND SWAP 16 AND 16 XOR OR R.F ! ;OP
$08 OP: IMM16 R.SP @ 255 AND OVER WR R.SP @ 8 RSHIFT SWAP 1+ 65535 AND WR ;OP
$10 OP: STOP-HOOK ;OP
$76 OP: HALT-OP ;OP
$F3 OP: 0 IME ! 0 EI-STATE ! STOP-UPDATE ;OP
$FB OP: IME @ EI-STATE @ OR 0= IF 1 EI-STATE ! THEN STOP-UPDATE ;OP
\ Jumps. Conditions 0-3: NZ Z NC C
: CONDITION, ( c -- ) \ compiles the test
 POSTPONE R.F POSTPONE @ DUP 2/ IF 16 ELSE 128 THEN LIT, POSTPONE AND 1 AND 0= IF POSTPONE 0= THEN ;
: JR ( flag -- ) IMM SWAP IF SIGNED R.PC @ + 65535 AND R.PC ! IDLE ELSE DROP THEN ;
: JP ( flag -- ) IMM16 SWAP IF R.PC ! IDLE ELSE DROP THEN ;
: CALL ( flag -- ) IMM16 SWAP IF IDLE R.PC @ PUSH16 R.PC ! ELSE DROP THEN ;
: RET ( -- ) POP16 R.PC ! IDLE ;
: RET-IF ( flag -- ) IDLE IF RET THEN ;
: RST ( address -- ) IDLE R.PC @ PUSH16 R.PC ! ;
: MAKE-JUMPS ( -- )
 4 0 DO
  I 8 * $20 + S" :NONAME" EVALUATE I CONDITION, POSTPONE JR S" ;" EVALUATE SWAP CELLS MAIN-OPS + !
  I 8 * $C2 + S" :NONAME" EVALUATE I CONDITION, POSTPONE JP S" ;" EVALUATE SWAP CELLS MAIN-OPS + !
  I 8 * $C4 + S" :NONAME" EVALUATE I CONDITION, POSTPONE CALL S" ;" EVALUATE SWAP CELLS MAIN-OPS + !
  I 8 * $C0 + S" :NONAME" EVALUATE I CONDITION, POSTPONE RET-IF S" ;" EVALUATE SWAP CELLS MAIN-OPS + !
 LOOP
 8 0 DO I 8 * $C7 + S" :NONAME" EVALUATE I 8 * LIT, POSTPONE RST S" ;" EVALUATE SWAP CELLS MAIN-OPS + ! LOOP ;
MAKE-JUMPS
$18 OP: TRUE JR ;OP  $C3 OP: TRUE JP ;OP  $CD OP: TRUE CALL ;OP  $C9 OP: RET ;OP
$D9 OP: RET 1 IME ! STOP-UPDATE ;OP \ RETI
$E9 OP: R.HL @ R.PC ! ;OP
$C1 OP: POP16 R.BC ! ;OP  $D1 OP: POP16 R.DE ! ;OP  $E1 OP: POP16 R.HL ! ;OP  $F1 OP: POP16 AF! ;OP
$C5 OP: IDLE R.BC @ PUSH16 ;OP  $D5 OP: IDLE R.DE @ PUSH16 ;OP  $E5 OP: IDLE R.HL @ PUSH16 ;OP  $F5 OP: IDLE AF@ PUSH16 ;OP
\ The high page: $FF00 + n, $FF00 + C
$E0 OP: IMM 65280 + R.A @ SWAP WR ;OP  $F0 OP: IMM 65280 + RD R.A ! ;OP
$E2 OP: R.A @ R.BC C@ 65280 + WR ;OP  $F2 OP: R.BC C@ 65280 + RD R.A ! ;OP
$EA OP: R.A @ IMM16 WR ;OP  $FA OP: IMM16 RD R.A ! ;OP
\ The stack pointer
$E8 OP: SP+E IDLE IDLE R.SP ! ;OP
$F8 OP: SP+E IDLE R.HL ! ;OP
$F9 OP: IDLE R.HL @ R.SP ! ;OP
\ Arithmetic with a byte: ADD ADC SUB SBC AND XOR OR CP
: ALU-NAME ( n -- c-addr u )
 CASE 0 OF S" ADD-A" ENDOF 1 OF S" ADC-A" ENDOF 2 OF S" SUB-A" ENDOF 3 OF S" SBC-A" ENDOF
  4 OF S" AND-A" ENDOF 5 OF S" XOR-A" ENDOF 6 OF S" OR-A" ENDOF 7 OF S" CP-A" ENDOF ENDCASE ;
: MAKE-REGS ( -- ) \ LD r,r' (40-7F but 76), the arithmetic (80-BF and C6-FE), INC r, DEC r, LD r,n
 64 0 DO I 8 /MOD { s d } I 54 <> IF
  I 64 + S" :NONAME" EVALUATE
  s 6 = IF POSTPONE R.HL POSTPONE @ POSTPONE RD d REG REG!,
  ELSE d 6 = IF s REG REG@, POSTPONE R.HL POSTPONE @ POSTPONE WR
  ELSE s REG REG@, d REG REG!, THEN THEN
  S" ;" EVALUATE SWAP CELLS MAIN-OPS + ! THEN LOOP
 64 0 DO I 8 /MOD { s a }
  I 128 + S" :NONAME" EVALUATE
  s 6 = IF POSTPONE R.HL POSTPONE @ POSTPONE RD ELSE s REG REG@, THEN
  a ALU-NAME EVALUATE S" ;" EVALUATE SWAP CELLS MAIN-OPS + ! LOOP
 8 0 DO I 8 * $C6 + S" :NONAME" EVALUATE POSTPONE IMM I ALU-NAME EVALUATE S" ;" EVALUATE SWAP CELLS MAIN-OPS + ! LOOP
 8 0 DO I 6 <> IF
  I 8 * 4 + S" :NONAME" EVALUATE I REG DUP REG@, POSTPONE INC-8 REG!, S" ;" EVALUATE SWAP CELLS MAIN-OPS + !
  I 8 * 5 + S" :NONAME" EVALUATE I REG DUP REG@, POSTPONE DEC-8 REG!, S" ;" EVALUATE SWAP CELLS MAIN-OPS + !
  I 8 * 6 + S" :NONAME" EVALUATE POSTPONE IMM I REG REG!, S" ;" EVALUATE SWAP CELLS MAIN-OPS + ! THEN LOOP ;
MAKE-REGS
$CB OP: OPCODE CELLS CB-OPS + @ EXECUTE ;OP

\ ---- CB: shifts, BIT, RES, SET
: SHIFT-NAME ( n -- c-addr u )
 CASE 0 OF S" RLC-V" ENDOF 1 OF S" RRC-V" ENDOF 2 OF S" RL-V" ENDOF 3 OF S" RR-V" ENDOF
  4 OF S" SLA-V" ENDOF 5 OF S" SRA-V" ENDOF 6 OF S" SWAP-V" ENDOF 7 OF S" SRL-V" ENDOF ENDCASE ;
: CHANGE, ( op -- ) \ compiles ( v -- r ) of a shift, RES or SET
 DUP 6 RSHIFT DUP 0= IF DROP 3 RSHIFT 7 AND SHIFT-NAME EVALUATE EXIT THEN
 SWAP 3 RSHIFT 7 AND 1 SWAP LSHIFT SWAP 2 = IF 255 XOR LIT, POSTPONE AND ELSE LIT, POSTPONE OR THEN ;
: MAKE-CB ( -- )
 256 0 DO I DUP 7 AND { op z } op 3 RSHIFT 7 AND 1 SWAP LSHIFT { mask }
  op S" :NONAME" EVALUATE
  op 6 RSHIFT 1 = IF
   z 6 = IF POSTPONE R.HL POSTPONE @ POSTPONE RD ELSE z REG REG@, THEN mask LIT, POSTPONE BIT-V
  ELSE
   z 6 = IF POSTPONE R.HL POSTPONE @ POSTPONE DUP POSTPONE RD op CHANGE, POSTPONE SWAP POSTPONE WR
   ELSE z REG DUP REG@, op CHANGE, REG!, THEN
  THEN S" ;" EVALUATE SWAP CELLS CB-OPS + !
 LOOP ;
MAKE-CB

\ ---- Running
: HALT-STEPS ( -- ) \ a halted CPU does nothing, an M-cycle at a time, until RUN-LIMIT
 RUN-LIMIT @ CYCLES @ - 3 + 4 / 1 MAX 4 * +T ;
: BOUNDARY ( -- ) \ CYCLES has reached STOP-AT, and not yet RUN-LIMIT
 STOP-UPDATE LOCKED @ IF HALT-STEPS EXIT THEN
 HALTED @ IF HALT-PENDING ELSE PENDING THEN IF
  IME @ IF TAKE-INT STOP-UPDATE EXIT THEN
  HALTED @ IF 0 HALTED ! STOP-UPDATE EXIT THEN \ the request ends HALT, without an interrupt
 THEN
 HALTED @ IF HALT-STEPS EXIT THEN
 HALT-BUG @ IF 0 HALT-BUG ! STOP-UPDATE OPCODE R.PC @ 1- 65535 AND R.PC ! CELLS MAIN-OPS + @ EXECUTE EXIT THEN
 EI-STATE @ 1 = IF
  2 EI-STATE ! OPCODE CELLS MAIN-OPS + @ EXECUTE
  EI-STATE @ 2 = IF 1 IME ! 0 EI-STATE ! THEN STOP-UPDATE EXIT THEN
 CYCLES @ STOP-AT @ < 0= IF OPCODE CELLS MAIN-OPS + @ EXECUTE THEN ;
: RUN ( cycle -- ) \ whole instructions and interrupts until CYCLES reaches the given cycle
 RUN-LIMIT!
 BEGIN
  BEGIN CYCLES @ STOP-AT @ < WHILE OPCODE CELLS MAIN-OPS + @ EXECUTE REPEAT
  CYCLES @ RUN-LIMIT @ <
 WHILE BOUNDARY REPEAT ;
: POWER-ON ( -- ) \ the registers that the DMG boot ROM leaves, at $0100
 0 CYCLES ! $01B0 AF! $0013 R.BC ! $00D8 R.DE ! $014D R.HL ! $FFFE R.SP ! $0100 R.PC !
 0 IME ! 0 EI-STATE ! 0 HALTED ! 0 HALT-BUG ! 0 LOCKED ! 0 R.IE ! 0 R.IF ! 0 RUN-LIMIT ! 0 LATE-BITS ! -1 LATE-AT !
 STOP-UPDATE ;
POWER-ON
