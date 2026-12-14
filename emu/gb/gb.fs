\ The Game Boy (DMG). Run from the repository root. INCLUDE emu/gb/gb.fs loads the words into the vocabulary GB.
\ Memory: RAM of bus.fs holds VRAM, WRAM, OAM and HRAM at their own addresses; the cartridge (cartridge.fs) maps
\ ROM and its RAM. VRAM, OAM and page FF are I/O pages, so that the PPU is brought up to each access.
\ Times are T-states in CYCLES; an access happens at IO-CYCLE, the first T-state of its M-cycle.
[UNDEFINED] SM83 [IF] INCLUDE emu/sm83/sm83.fs [THEN]
BASE @ DECIMAL
VOCABULARY GB
ALSO SM83 ALSO GB DEFINITIONS
\ Requests of interrupts. RAISE knows when: a request in the last 2 T-states before an M-cycle is LATE-BITS for it.
VARIABLE EVENT-T \ the time of the event being worked out
: RAISE ( bits t -- )
 OVER R.IF @ OR R.IF ! DUP 3 + -4 AND TUCK SWAP - 1 > IF 2DROP EXIT THEN ( bits m-cycle )
 DUP LATE-AT @ = IF DROP LATE-BITS @ OR LATE-BITS ! EXIT THEN
 DUP LATE-AT @ > IF LATE-AT ! LATE-BITS ! ELSE 2DROP THEN ;
: REQUEST ( bits -- ) EVENT-T @ RAISE ;
INCLUDE emu/gb/ppu.fs

\ ---- The cartridge: cartridge.fs sets these
DEFER MAP-CART ( -- )               \ maps 0000-7FFF and A000-BFFF
DEFER CART-WRITE ( byte address -- ) \ writes to 0000-7FFF, and to A000-BFFF when it is not plain RAM
DEFER CART-READ ( address -- byte )  \ reads of A000-BFFF when it is not plain RAM
:NONAME 0 128 MAP-IO $A0 32 MAP-IO ; IS MAP-CART
:NONAME 2DROP ; IS CART-WRITE
:NONAME DROP 255 ; IS CART-READ

\ ---- The timer. SYS is the counter whose high byte is DIV, counted from DIV-BASE without wrapping. TIMA goes up
\ at each falling edge of one of its bits (TAC 0: bit 9, 1: bit 3, 2: bit 5, 3: bit 7), that is each time
\ SYS >> SHIFT goes up; TIMA holds its value of when SYS >> SHIFT was EDGES. After an overflow TIMA is 0 for an
\ M-cycle; then TMA is loaded and interrupt 2 requested (RELOAD-AT); during the M-cycle after that a write to TIMA
\ is lost and one to TMA goes to TIMA, too (LAST-RELOAD).
VARIABLE DIV-BASE VARIABLE TIMA VARIABLE EDGES VARIABLE TMA VARIABLE TAC VARIABLE RELOAD-AT VARIABLE LAST-RELOAD
: SYS ( cycle -- sys ) DIV-BASE @ - ;
: SHIFT ( -- n ) TAC @ 3 AND CASE 0 OF 10 ENDOF 1 OF 4 ENDOF 2 OF 6 ENDOF 3 OF 8 ENDOF ENDCASE ;
: ON? ( -- flag ) TAC @ 4 AND 0<> ;
: EDGE# ( cycle -- n ) SYS SHIFT RSHIFT ;
: SEL-BIT ( cycle -- 0|1 ) SYS SHIFT 1- RSHIFT 1 AND ;
: OVERFLOW-AT ( -- cycle )
 ON? RELOAD-AT @ NEVER = AND IF EDGES @ 256 + TIMA @ - SHIFT LSHIFT DIV-BASE @ + ELSE NEVER THEN ;
: TIMER-NEXT ( -- cycle ) OVERFLOW-AT RELOAD-AT @ MIN ;
: TIMER-TO ( cycle -- )
 BEGIN DUP TIMER-NEXT < 0= WHILE
  RELOAD-AT @ NEVER <> IF RELOAD-AT @ DUP LAST-RELOAD ! NEVER RELOAD-AT ! TMA @ TIMA ! 4 SWAP RAISE
  ELSE OVERFLOW-AT DUP 4 + RELOAD-AT ! EDGE# EDGES ! 0 TIMA ! THEN
 REPEAT DROP ;
: TIMA@ ( cycle -- byte ) DUP TIMER-TO ON? IF EDGE# EDGES @ - TIMA @ + ELSE DROP TIMA @ THEN ;
: TIMER-NOW ( cycle -- ) \ before a change: TIMA is its value at this cycle, and counts from there
 DUP TIMA@ TIMA ! ON? IF EDGE# EDGES ! ELSE DROP THEN ;
: TICK ( cycle -- ) \ one more, from a glitch
 TIMA @ 1+ DUP 256 = IF DROP 0 TIMA ! 4 + RELOAD-AT ! ELSE TIMA ! DROP THEN ;
: DIV-WRITE ( cycle -- ) \ SYS becomes 0: when the bit of TIMA was 1, that is a falling edge
 DUP TIMER-NOW ON? IF DUP SEL-BIT IF DUP TICK THEN THEN DIV-BASE ! 0 EDGES ! ;
: TAC-WRITE ( byte cycle -- ) \ the bit that TIMA watches going from 1 to 0 is a falling edge (also when it stops)
 DUP TIMER-NOW ON? IF DUP SEL-BIT ELSE 0 THEN >R
 SWAP 7 AND TAC ! ON? IF DUP SEL-BIT ELSE 0 THEN 0= R> AND IF DUP TICK THEN
 ON? IF EDGE# EDGES ! ELSE DROP THEN ;
: TIMA-WRITE ( byte cycle -- )
 DUP TIMER-NOW RELOAD-AT @ NEVER <> IF NEVER RELOAD-AT ! DROP TIMA ! EXIT THEN \ the overflow is cancelled
 LAST-RELOAD @ 4 + < IF DROP EXIT THEN TIMA ! ;
: TMA-WRITE ( byte cycle -- ) DUP TIMER-TO OVER TMA ! LAST-RELOAD @ 4 + < IF TIMA ! ELSE DROP THEN ;

INCLUDE emu/gb/apu.fs

\ ---- The serial port, with the internal clock: bit 8 of SYS is the clock, and at each of its falling edges SB shifts
\ a bit out to the left; nothing is connected, so 1 comes in. The 8th edge after the write to SC ends the byte.
\ SB holds the value of when SB-LEFT edges were left; SERIAL-END is the time of the last edge.
VARIABLE SB VARIABLE SB-LEFT VARIABLE SC VARIABLE SERIAL-END
DEFER SERIAL-SENT ( byte -- ) ' DROP IS SERIAL-SENT \ for the tests
: SERIAL-LEFT ( cycle -- n ) \ edges after this cycle until the end
 SERIAL-END @ NEVER = IF DROP 0 EXIT THEN SYS 9 RSHIFT SERIAL-END @ SYS 9 RSHIFT SWAP - ;
: SB@ ( cycle -- byte ) SB @ SWAP SERIAL-LEFT SB-LEFT @ SWAP - DUP >R LSHIFT 1 R> LSHIFT 1- OR 255 AND ;
: SB-WRITE ( byte cycle -- ) SERIAL-LEFT SB-LEFT ! SB ! ;
: SC-WRITE ( byte cycle -- ) \ a write that starts a byte while one is going on starts it again
 >R $81 AND DUP SC ! $81 = IF R@ SB@ SB ! R@ SYS 9 RSHIFT 8 + 9 LSHIFT DIV-BASE @ + SERIAL-END ! 8 SB-LEFT ! SB @ SERIAL-SENT
 ELSE R@ SB@ SB ! 0 SB-LEFT ! NEVER SERIAL-END ! THEN R> DROP ;
: SERIAL-TO ( cycle -- )
 SERIAL-END @ < 0= IF SERIAL-END @ DUP SB@ SB ! 0 SB-LEFT ! SC @ $7F AND SC ! NEVER SERIAL-END ! 8 SWAP RAISE THEN ;
: SERIAL-DIV ( cycle -- ) \ before a write to DIV: SYS becomes 0, an edge when bit 8 was 1; the edges after count from 0
 SERIAL-END @ NEVER = IF DROP EXIT THEN
 DUP SERIAL-LEFT OVER SYS 256 AND IF 1- THEN 9 LSHIFT + SERIAL-END ! ;

\ ---- The joypad. KEYS: 1 for each key held, bits 0-7: right left up down A B select start.
VARIABLE KEYS VARIABLE P1-SEL
: JOY-LOW ( -- n ) \ the lines 0-3 that are low
 0 P1-SEL @ 16 AND 0= IF KEYS @ 15 AND OR THEN P1-SEL @ 32 AND 0= IF KEYS @ 4 RSHIFT OR THEN ;
: JOY-CHANGE ( old-low -- ) JOY-LOW SWAP INVERT AND IF 16 CYCLES @ RAISE STOP-UPDATE THEN ;
VARIABLE STOPPED
: KEYS! ( keys -- ) JOY-LOW >R KEYS ! R> JOY-CHANGE
 STOPPED @ IF JOY-LOW IF FALSE STOPPED ! 0 LOCKED ! 0 HALTED ! STOP-UPDATE THEN THEN ; \ the end of STOP
\ STOP: DIV is reset, and the CPU waits for a key: it is locked as by an opcode that does not exist, until KEYS!
:NONAME CYCLES @ DIV-WRITE JOY-LOW 0= IF TRUE STOPPED ! 1 LOCKED ! 1 HALTED ! STOP-UPDATE THEN ; IS STOP-HOOK

\ ---- OAM DMA: byte i is copied at DMA-START + 4 i. From DMA-START to DMA-END it holds OAM and the bus it reads
\ from: the VRAM bus (source 80-9F) or the external one (ROM, cartridge RAM, WRAM). The CPU cannot reach OAM then;
\ on the bus of DMA it reads the byte that DMA is moving, and its writes are lost. The other bus and HRAM are free.
\ The pages are swapped for I/O pages during DMA, and the old tables are kept in SAVED-READ and SAVED-WRITE.
VARIABLE DMA-REG VARIABLE DMA-ON VARIABLE DMA-SRC VARIABLE DMA-START VARIABLE DMA-DONE
CREATE SAVED-READ 256 CELLS ALLOT CREATE SAVED-WRITE 256 CELLS ALLOT
: DMA-END ( -- cycle ) DMA-ON @ IF DMA-START @ 640 + ELSE NEVER THEN ;
VARIABLE DMA-FROM \ the start of the time that DMA holds the buses: DMA-START, or earlier when restarted
VARIABLE OLD-SRC VARIABLE OLD-START \ the DMA that runs until a restarted one starts
: DMA-NOW? ( cycle -- flag ) DMA-ON @ IF DMA-FROM @ DMA-END WITHIN ELSE DROP FALSE THEN ;
: SAVED@ ( address -- byte ) \ memory as the CPU sees it without DMA
 DUP 8 RSHIFT CELLS SAVED-READ + @ ?DUP IF + C@ EXIT THEN
 DUP $A000 $C000 WITHIN IF CART-READ EXIT THEN RAM + C@ ; \ VRAM
: DMA-READ ( address -- byte ) DUP $E000 < 0= IF $2000 - THEN SAVED@ ; \ E0-FF read WRAM
: VRAM-BUS? ( address -- flag ) $8000 $A000 WITHIN ;
: SRC-AT ( cycle -- src start ) \ the DMA that moves a byte at this cycle
 DMA-START @ < IF OLD-SRC @ OLD-START @ ELSE DMA-SRC @ DMA-START @ THEN ;
: DMA-BLOCKS? ( address cycle -- flag ) \ the CPU's access to this address conflicts with DMA
 DUP DMA-NOW? 0= IF 2DROP FALSE EXIT THEN
 OVER $FE00 $FF00 WITHIN IF 2DROP TRUE EXIT THEN
 OVER $FE00 < 0= IF 2DROP FALSE EXIT THEN
 SRC-AT DROP 8 LSHIFT VRAM-BUS? SWAP VRAM-BUS? = ;
: DMA-BYTE ( cycle -- byte ) \ what DMA is moving at this cycle
 DUP SRC-AT >R 8 LSHIFT SWAP R> - 4 / 159 MIN + DMA-READ ;
: PAGES-SWAP ( -- ) \ the page tables of DMA and the saved ones change places
 256 0 DO READ-PAGES I CELLS + DUP @ SAVED-READ I CELLS + DUP @ >R ! R> SWAP !
  WRITE-PAGES I CELLS + DUP @ SAVED-WRITE I CELLS + DUP @ >R ! R> SWAP ! LOOP ;
: SAVED! ( byte address -- ) \ a write during DMA, as without it (a mapper changes the saved tables)
 PAGES-SWAP DUP 8 RSHIFT CELLS WRITE-PAGES + @ ?DUP IF + C! ELSE CART-WRITE THEN PAGES-SWAP ;
: DMA-TO ( cycle -- )
 DMA-ON @ 0= IF DROP EXIT THEN
 DUP DMA-START @ - DUP 0< IF 2DROP EXIT THEN 4 / 1+ 160 MIN
 DMA-DONE @ ?DO DMA-SRC @ 8 LSHIFT I + DMA-READ RAM $FE00 + I + C! LOOP
 DUP DMA-START @ - 4 / 1+ 160 MIN DMA-DONE !
 DMA-END < 0= IF FALSE DMA-ON ! SAVED-READ READ-PAGES 256 CELLS MOVE SAVED-WRITE WRITE-PAGES 256 CELLS MOVE THEN ;
: DMA-WRITE ( byte cycle -- )
 DUP DMA-TO OVER DMA-REG !
 DUP 4 + DMA-TO \ a running DMA goes on until the new one starts; DMA-ON: it has not ended before that
 DMA-ON @ IF DMA-SRC @ OLD-SRC ! DMA-START @ OLD-START ! DMA-FROM @ ELSE DUP 8 + THEN >R
 DMA-ON @ 0= IF READ-PAGES SAVED-READ 256 CELLS MOVE WRITE-PAGES SAVED-WRITE 256 CELLS MOVE 0 255 MAP-IO THEN
 8 + DMA-START ! DMA-SRC ! 0 DMA-DONE ! TRUE DMA-ON ! R> DMA-FROM ! ;
:NONAME ( from to -- hidden? ) DUP DMA-TO DMA-ON @ IF DMA-FROM @ > SWAP DMA-END < AND ELSE 2DROP FALSE THEN ;
 IS OAM-SCAN-HOOK
' DMA-TO IS OAM-TO

\ ---- Everything up to a cycle, and when the next thing happens
: EVENTS-TO ( cycle -- ) DUP TIMER-TO DUP SERIAL-TO DUP PPU-TO DMA-TO ; \ the PPU brings DMA to its own times
: NEXT-EVENT ( -- cycle ) TIMER-NEXT SERIAL-END @ MIN DMA-END MIN PPU-NEXT MIN ;
' EVENTS-TO IS INT-SYNC

\ ---- The registers
: READ-MODE ( cycle -- mode ) \ the mode that a read sees: mode 3 ends 3 dots earlier for reads than for the STAT line
 MODE @ 3 = IF LINE-T @ - M3-READ-END < IF 3 ELSE 0 THEN ELSE DROP MODE @ THEN ;
: STAT@ ( cycle -- byte ) $80 STAT-EN @ OR LYC-FLAG @ 4 AND OR LCD-ON? IF SWAP READ-MODE OR ELSE NIP THEN ;
: STAT-WRITE ( byte -- ) \ on the DMG, a write is first a write of $FF for an M-cycle
 LCD-ON? STAT-LINE @ 0= AND IF STAT-EN @ $78 STAT-EN ! STAT-COND IF 2 REQUEST TRUE STAT-LINE ! THEN STAT-EN ! THEN
 $78 AND STAT-EN ! STAT-CHECK ;
: LCDC-WRITE ( byte cycle -- )
 OVER 128 AND LCD-ON? 0= AND IF LCD-START ELSE DROP THEN
 DUP 128 AND 0= LCD-ON? AND IF LCD-OFF THEN LCDC ! STAT-CHECK ;
: REG@ ( address cycle -- byte )
 { t } CASE
  $FF00 OF $C0 P1-SEL @ OR JOY-LOW 15 XOR OR ENDOF
  $FF01 OF t SB@ ENDOF  $FF02 OF SC @ $7E OR ENDOF
  $FF04 OF t SYS 8 RSHIFT 255 AND ENDOF  $FF05 OF t TIMA@ ENDOF  $FF06 OF TMA @ ENDOF  $FF07 OF TAC @ $F8 OR ENDOF
  $FF0F OF R.IF @ $E0 OR ENDOF
  $FF40 OF LCDC @ ENDOF  $FF41 OF t STAT@ ENDOF  $FF42 OF SCY @ ENDOF  $FF43 OF SCX @ ENDOF
  $FF44 OF LINE @ 153 = IF 0 ELSE LY @ THEN ENDOF  $FF45 OF LYC @ ENDOF  $FF46 OF DMA-REG @ ENDOF  $FF47 OF BGP @ ENDOF
  $FF48 OF OBP0 @ ENDOF  $FF49 OF OBP1 @ ENDOF  $FF4A OF WY @ ENDOF  $FF4B OF WX @ ENDOF
  $FFFF OF R.IE @ ENDOF
  DUP $FF10 $FF40 WITHIN IF DUP t APU-READ ELSE 255 THEN SWAP ENDCASE ;
: REG! ( byte address cycle -- )
 { t } CASE
  $FF00 OF JOY-LOW >R $30 AND P1-SEL ! R> JOY-CHANGE ENDOF
  $FF01 OF t SB-WRITE ENDOF  $FF02 OF t SC-WRITE ENDOF
  $FF04 OF DROP t SERIAL-DIV t SERIAL-TO t APU-DIV t DIV-WRITE ENDOF  $FF05 OF t TIMA-WRITE ENDOF  $FF06 OF t TMA-WRITE ENDOF  $FF07 OF t TAC-WRITE ENDOF
  $FF0F OF 31 AND R.IF ! ENDOF
  $FF40 OF DUP 0 t LOG-WRITE t LCDC-WRITE ENDOF  $FF41 OF STAT-WRITE ENDOF
  $FF42 OF DUP 1 t LOG-WRITE SCY ! ENDOF  $FF43 OF DUP 2 t LOG-WRITE SCX ! ENDOF
  $FF45 OF LYC-WRITE ENDOF  $FF46 OF t DMA-WRITE ENDOF
  $FF47 OF DUP 3 t LOG-WRITE BGP ! ENDOF  $FF48 OF DUP 4 t LOG-WRITE OBP0 ! ENDOF  $FF49 OF DUP 5 t LOG-WRITE OBP1 ! ENDOF
  $FF4A OF DUP 6 t LOG-WRITE WY ! ENDOF  $FF4B OF DUP 7 t LOG-WRITE WX ! ENDOF
  $FFFF OF R.IE ! ENDOF
  DUP $FF10 $FF40 WITHIN IF 2DUP t APU-WRITE THEN NIP ENDCASE ;

\ ---- The I/O pages
\ The PPU holds VRAM in mode 3 and OAM in modes 2 and 3; for reads, VRAM from dot 76 and OAM from dot 452 of the line
\ before, but writes to OAM still pass from dot 76 to 80.
: OAM-READ-LOCKED? ( cycle -- flag ) READ-MODE DUP 2 = SWAP 3 = OR OAM-EARLY @ OR LCD-ON? AND ;
: OAM-WRITE-LOCKED? ( cycle -- flag ) READ-MODE 3 = MODE @ 2 = LATE-M2 @ 0= AND OR LCD-ON? AND ; \ mode 3 ends as for reads
: VRAM-READ-LOCKED? ( cycle -- flag ) READ-MODE 3 = LATE-M2 @ OR LCD-ON? AND ;
: VRAM-WRITE-LOCKED? ( -- flag ) LCD-ON? MODE @ 3 = AND ;
: IO@ ( address -- byte )
 IO-CYCLE @ { t } t EVENTS-TO
 DUP t DMA-BLOCKS? IF $FE00 < IF t DMA-BYTE ELSE 255 THEN EXIT THEN
 DUP $8000 $A000 WITHIN 0= OVER $FE00 < AND IF \ the cartridge and WRAM: DMA may have ended at this access
  DUP 8 RSHIFT CELLS READ-PAGES + @ ?DUP IF + C@ ELSE DMA-ON @ IF SAVED@ ELSE CART-READ THEN THEN EXIT THEN
 DUP $FE00 < IF t VRAM-READ-LOCKED? IF DROP 255 ELSE RAM + C@ THEN EXIT THEN
 DUP $FF00 < IF t OAM-READ-LOCKED? IF DROP 255 ELSE DUP $FEA0 < IF RAM + C@ ELSE DROP 0 THEN THEN EXIT THEN
 DUP $FF80 $FFFF WITHIN IF RAM + C@ EXIT THEN
 t REG@ ;
: IO! ( byte address -- )
 IO-CYCLE @ { t } t EVENTS-TO
 DUP t DMA-BLOCKS? IF 2DROP EXIT THEN
 DUP $8000 $A000 WITHIN 0= OVER $FE00 < AND IF
  DUP 8 RSHIFT CELLS WRITE-PAGES + @ ?DUP IF + C! ELSE DMA-ON @ IF SAVED! ELSE CART-WRITE THEN THEN STOP-UPDATE EXIT THEN
 DUP $FE00 < IF VRAM-WRITE-LOCKED? IF 2DROP ELSE RAM + C! THEN EXIT THEN
 DUP $FF00 < IF t OAM-WRITE-LOCKED? OVER $FEA0 < 0= OR IF 2DROP ELSE RAM + C! THEN EXIT THEN
 DUP $FF80 $FFFF WITHIN IF RAM + C! EXIT THEN
 t REG! NEXT-EVENT RUN-LIMIT @ MIN RUN-LIMIT! ; \ a write may bring an event nearer

: MAP-MEMORY ( -- )
 MAP-CART $80 32 MAP-IO RAM $C000 + $C0 32 MAP-RAM RAM $C000 + $E0 30 MAP-RAM $FE 2 MAP-IO
 ['] IO@ IO-READ-XT ! ['] IO! IO-WRITE-XT ! ;

\ ---- Running
: RUN-STEP ( cycle -- ) \ to the next event, or this cycle, and everything up to there; a halted CPU with a LATE-BITS
 \ request waits an M-cycle for it
 NEXT-EVENT MIN HALTED @ LOCKED @ 0= AND IF PENDING IF CYCLES @ 4 + MIN THEN THEN RUN CYCLES @ EVENTS-TO STOP-UPDATE ;
: RUN-TO ( cycle -- ) \ stopping at each event, so that its interrupt comes in time
 BEGIN DUP RUN-STEP DUP CYCLES @ > 0= UNTIL DROP ;
70224 CONSTANT FRAME-CYCLES
: FRAME ( -- ) \ to the start of the next V-blank, or a frame's time when the LCD is off
 FALSE FRAME-DONE ! CYCLES @ FRAME-CYCLES + BEGIN DUP RUN-STEP
 FRAME-DONE @ OVER CYCLES @ > 0= OR UNTIL DROP CYCLES @ APU-TO ;

\ ---- Power on: the state that the DMG boot ROM leaves at PC $0100
\ The boot ROM leaves the logo of the cartridge's header ($0104-$0133) in VRAM: each half-byte with its bits doubled,
\ in the low plane of two rows, tiles 1-24 from $8010, then the (R) mark as tile 25, and the map rows $9904-$990F
\ (tiles 1-12), $9924-$992F (13-24) and $9910 (25). Games and tests that do not clear VRAM show them.
CREATE REGISTERED $3C C, $42 C, $B9 C, $A5 C, $B9 C, $A5 C, $42 C, $3C C,
: DOUBLED ( nibble -- byte ) 0 4 0 DO 2 LSHIFT OVER 8 AND IF 3 OR THEN SWAP 2* SWAP LOOP NIP ;
: BOOT-VRAM ( -- )
 RAM $8010 + { a } 48 0 DO $0104 I + DUP 8 RSHIFT CELLS READ-PAGES + @ + C@
  DUP 4 RSHIFT 15 AND DOUBLED DUP a C! a 2 + C! 15 AND DOUBLED DUP a 4 + C! a 6 + C! a 8 + TO a LOOP
 8 0 DO REGISTERED I + C@ a I 2* + C! LOOP
 12 0 DO I 1+ RAM $9904 + I + C! I 13 + RAM $9924 + I + C! LOOP $19 RAM $9910 + C! ;
VARIABLE BOOT-DIV $ABCC BOOT-DIV ! \ SYS at the start: DIV $AB
VARIABLE BOOT-DOT 396 BOOT-DOT !     \ the dot of line 153 at the start (LY reads 0, STAT $85)
: GB-POWER-ON ( -- )
 BUS-RESET RAM 65536 ERASE POWER-ON
 0 BOOT-DIV @ - DIV-BASE ! 0 TIMA ! 0 EDGES ! 0 TMA ! 0 TAC ! NEVER RELOAD-AT ! -100 LAST-RELOAD !
 0 SB ! 0 SB-LEFT ! 0 SC ! NEVER SERIAL-END ! 0 KEYS ! 0 P1-SEL ! FALSE STOPPED !
 APU-POWER-ON
 $FF DMA-REG ! FALSE DMA-ON ! 1 R.IF ! 0 R.IE ! 0 EVENT-T !
 $91 LCDC ! 0 STAT-EN ! 0 SCY ! 0 SCX ! 0 LYC ! $FC BGP ! $FF OBP0 ! $FF OBP1 ! 0 WY ! 0 WX !
 LCD-OFF FALSE WIN-LINE ! FALSE WIN-TIME ! FALSE OAM-HIDDEN ! 0 OBJ# ! \ the PPU's flags and write log, also for F5
 0 BOOT-DOT @ - LINE-T ! 153 LINE ! 452 NEXT-DOT ! 0 LY ! 1 MODE ! LYC-CHECK FALSE STAT-LINE ! STAT-CHECK
 FALSE FIRST-LINE ! FALSE WIN-Y ! 0 WLY ! FALSE BLANK-FRAME ! FALSE FRAME-DONE ! PIXELS WIDTH HEIGHT * ERASE
 MAP-MEMORY BOOT-VRAM STOP-UPDATE ;

PREVIOUS PREVIOUS DEFINITIONS
BASE !
