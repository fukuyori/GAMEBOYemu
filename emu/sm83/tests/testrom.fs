\ Runs a test ROM for the CPU on a small test machine. From the repository root:
\ sigma emu/sm83/tests/testrom.fs FILE.gb [SECONDS]   (exit code 1 unless it passed)
\ Blargg's ROMs: prints what they send to the serial port or leave at A000, and passes on "Passed".
\ Mooneye's ROMs: they end with LD B,B (40); they pass when B C D E H L are 3 5 8 13 21 34, fail when all are 42.
\ The machine has only what these tests use: ROM with the banks of MBC1, RAM, the serial port (a transfer ends at
\ once), the timer (DIV, TIMA, TMA, TAC), IF, IE and LY. It is not the Game Boy of emu/gb.
INCLUDE emu/sm83/sm83.fs
ALSO SM83 DEFINITIONS DECIMAL

1048576 CONSTANT ROM-MAX
CREATE ROM ROM-MAX ALLOT ROM ROM-MAX 255 FILL
VARIABLE ROM-SIZE VARIABLE BANK
: MAP-BANK ( -- ) BANK @ 16384 * ROM-SIZE @ 1- AND ROM + $40 64 MAP-ROM ;

\ ---- The timer. SYS is the counter whose high byte is DIV, counted from DIV-BASE without wrapping. TIMA goes
\ up at each falling edge of one of its bits (TAC 0: bit 9, 1: bit 3, 2: bit 5, 3: bit 7), that is each time
\ SYS >> SHIFT goes up. TIMA holds the value when SYS >> SHIFT was EDGES.
VARIABLE DIV-BASE VARIABLE TIMA VARIABLE EDGES VARIABLE TMA VARIABLE TAC
: SYS ( cycle -- sys ) DIV-BASE @ - ;
: SHIFT ( -- n ) TAC @ 3 AND CASE 0 OF 10 ENDOF 1 OF 4 ENDOF 2 OF 6 ENDOF 3 OF 8 ENDOF ENDCASE ;
: ON? ( -- flag ) TAC @ 4 AND 0<> ;
: OVERFLOW-AT ( -- cycle ) ON? IF EDGES @ 256 + TIMA @ - SHIFT LSHIFT DIV-BASE @ + ELSE NEVER THEN ;
: TIMER-TO ( cycle -- ) \ each overflow up to this cycle loads TMA and requests interrupt 2
 BEGIN DUP OVERFLOW-AT < 0= WHILE EDGES @ 256 + TIMA @ - EDGES ! TMA @ TIMA ! R.IF @ 4 OR R.IF ! REPEAT DROP ;
: TIMA@ ( cycle -- byte ) DUP TIMER-TO ON? IF SYS SHIFT RSHIFT EDGES @ - TIMA @ + ELSE DROP TIMA @ THEN ;
: TIMER-NOW ( cycle -- ) \ before a write: TIMA is the value at this cycle
 DUP TIMA@ TIMA ! SYS SHIFT RSHIFT EDGES ! ;
: DIV-WRITE ( cycle -- ) \ SYS becomes 0; when the bit of TIMA was 1, that is a falling edge
 DUP TIMER-NOW ON? IF DUP SYS SHIFT 1- RSHIFT 1 AND IF
  TIMA @ 1+ DUP 256 = IF DROP TMA @ R.IF @ 4 OR R.IF ! THEN TIMA ! THEN THEN
 DIV-BASE ! 0 EDGES ! ;
: TAC-WRITE ( byte cycle -- ) DUP TIMER-NOW SWAP 7 AND TAC ! SYS SHIFT RSHIFT EDGES ! ;

\ ---- The serial port: what is sent goes to the terminal, and the last 64 characters are kept
CREATE OUT 64 ALLOT VARIABLE OUT# VARIABLE SB
: SENT ( char -- ) DUP EMIT OUT# @ 64 < IF OUT OUT# @ + C! 1 OUT# +! ELSE OUT 1+ OUT 63 MOVE OUT 63 + C! THEN ;
: SENT? ( c-addr u -- flag ) OUT OUT# @ 2SWAP SEARCH NIP NIP ;

\ ---- I/O: the ROM page writes choose the bank; page FF has the registers, the rest of it is RAM
: IO-RD ( address -- byte )
 DUP $FF00 < IF DROP 255 EXIT THEN
 CASE
  $FF01 OF SB @ ENDOF  $FF02 OF $7E ENDOF
  $FF04 OF IO-CYCLE @ SYS 8 RSHIFT 255 AND ENDOF  $FF05 OF IO-CYCLE @ TIMA@ ENDOF
  $FF06 OF TMA @ ENDOF  $FF07 OF TAC @ $F8 OR ENDOF
  $FF0F OF IO-CYCLE @ TIMER-TO R.IF @ $E0 OR ENDOF
  $FF44 OF IO-CYCLE @ 456 / 154 MOD ENDOF
  $FFFF OF R.IE @ ENDOF
  DUP RAM + C@ SWAP ENDCASE ;
: IO-WR ( byte address -- )
 DUP $4000 < IF DUP $2000 < IF 2DROP EXIT THEN DROP 31 AND 1 MAX BANK ! MAP-BANK EXIT THEN
 DUP $8000 < IF 2DROP EXIT THEN
 CASE
  $FF01 OF SB ! ENDOF  $FF02 OF 129 = IF SB @ SENT 255 SB ! R.IF @ 8 OR R.IF ! STOP-UPDATE THEN ENDOF
  $FF04 OF DROP IO-CYCLE @ DIV-WRITE ENDOF
  $FF05 OF IO-CYCLE @ TIMER-NOW TIMA ! ENDOF
  $FF06 OF IO-CYCLE @ TIMER-NOW TMA ! ENDOF
  $FF07 OF IO-CYCLE @ TAC-WRITE ENDOF
  $FF0F OF IO-CYCLE @ TIMER-TO 31 AND R.IF ! STOP-UPDATE ENDOF
  $FFFF OF R.IE ! STOP-UPDATE ENDOF
  DUP >R RAM + C! R> ENDCASE ;

: MACHINE ( -- )
 BUS-RESET RAM 65536 ERASE POWER-ON
 ROM 0 64 MAP-ROM 1 BANK ! MAP-BANK
 RAM $8000 + $80 96 MAP-RAM RAM $C000 + $E0 30 MAP-RAM \ E000-FDFF: the copy of C000-DDFF
 $FF 1 MAP-IO \ writes to the ROM pages go to IO-WR too: the banks
 ['] IO-RD IO-READ-XT ! ['] IO-WR IO-WRITE-XT !
 0 DIV-BASE ! 0 TIMA ! 0 EDGES ! 0 TMA ! 0 TAC ! 255 SB ! 0 OUT# ! ;

: LOAD-ROM ( c-addr u -- )
 R/O OPEN-FILE THROW >R ROM ROM-MAX R@ READ-FILE THROW ROM-SIZE ! R> CLOSE-FILE THROW ;
: FIBONACCI? ( -- flag )
 R.BC 1+ C@ 3 = R.BC C@ 5 = AND R.DE 1+ C@ 8 = AND R.DE C@ 13 = AND R.HL 1+ C@ 21 = AND R.HL C@ 34 = AND ;
: ALL-42? ( -- flag ) R.BC @ $4242 = R.DE @ $4242 = AND R.HL @ $4242 = AND ;
VARIABLE LD-B-B \ mooneye's ROMs end with LD B,B; Blargg's run it, too, without these registers
:NONAME FIBONACCI? ALL-42? OR IF 1 LD-B-B ! 0 RUN-LIMIT! THEN ; $40 CELLS MAIN-OPS + !
: SLICE ( until -- ) \ runs to this cycle, stopping at each timer overflow so that the request comes in time
 BEGIN DUP OVERFLOW-AT MIN RUN CYCLES @ TIMER-TO STOP-UPDATE DUP CYCLES @ > 0= UNTIL DROP ;
\ The newer tests also report in memory: DE B0 61 at A001, the result at A000 (80 while running, 0 passed),
\ and the text from A004 to a 0 byte.
: SIGNED? ( -- flag ) RAM $A001 + C@ $DE = RAM $A002 + C@ $B0 = AND RAM $A003 + C@ $61 = AND ;
: MEMORY-DONE? ( -- flag ) SIGNED? RAM $A000 + C@ $80 <> AND ;
: MEMORY-TEXT ( -- ) RAM $A004 + BEGIN DUP C@ ?DUP WHILE EMIT 1+ REPEAT DROP ;
: RUN-TEST ( seconds -- passed? )
 4194304 * BEGIN
  CYCLES @ 70224 + SLICE
  LD-B-B @ IF DROP FIBONACCI? DUP IF ." mooneye: passed" ELSE ." mooneye: failed" THEN EXIT THEN
  S" Passed" SENT? S" Failed" SENT? OR IF DROP S" Passed" SENT? EXIT THEN
  MEMORY-DONE? IF DROP OUT# @ 0= IF MEMORY-TEXT THEN RAM $A000 + C@ 0= EXIT THEN
 DUP CYCLES @ > 0= UNTIL DROP SIGNED? IF MEMORY-TEXT THEN FALSE ;

: MAIN ( -- )
 NEXT-ARG DUP 0= IF 2DROP ." usage: sigma emu/sm83/tests/testrom.fs FILE.gb [SECONDS]" CR -4599 THROW THEN
 MACHINE LOAD-ROM MAP-BANK
 NEXT-ARG DUP IF S>NUMBER? 2DROP ELSE 2DROP 60 THEN
 RUN-TEST CR IF ." -- passed" CR ELSE ." -- not passed at T " CYCLES @ . ." PC " R.PC @ HEX . DECIMAL CR -4599 THROW THEN ;
MAIN BYE
