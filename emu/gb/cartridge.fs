\ Cartridges: the mappers of Pan Docs ("Memory Bank Controllers") and their RAM.
\ LOAD-GAME ( c-addr u -- ) reads a game and maps it; then GB-POWER-ON. A .gb file, a .gbc file that also runs on the
\ DMG ($0143 not $C0; it runs as on a DMG), or a .zip with exactly one of them (case ignored); at most 8 MiB. Nothing
\ is unpacked to the disk. A game with a battery ($0147 $03 $06 $09 $0F $10 $13 $1B $1E) keeps its RAM in game.sav
\ beside it: the RAM's bytes, then for MBC3 with a clock the 48 bytes of the common format (CLOCK-BYTES). A file of
\ another size is not used (the game is not loaded) and stays as it is. SAVE-STORE writes it when the RAM has
\ changed, SAVE-LAST at the end (with the clock).
\ - $0147 chooses: $00 $08 $09 none; $01-$03 MBC1; $05 $06 MBC2; $0F-$13 MBC3; $19-$1E MBC5. $0149 the RAM.
\ - MBC1: a 1 MiB ROM whose banks $10 $20 $30 start with the Nintendo logo at $104 is a multicart (MBC1M): the
\   upper register gives ROM bits 4-5 and bit 4 of the lower is left out of the bank (but not of its 0 -> 1).
\ - MBC2: 512 half-bytes of RAM at A000-A1FF, repeated to BFFF, read with the upper half as 1s.
\ - MBC3: 7 bits of ROM bank (8 with a ROM over 2 MiB: MBC30), RAM banks 0-3 or the clock's registers 8-C at A000 (S M H DL DH, read as latched
\   by writing 0 then 1 to 6000-7FFF). The clock counts the machine's T-states (4194304 a second; while the game
\   is not running, LOAD-GAME's save adds the real time). Its registers keep their bits only (S M 6, H 5, DH bits
\   0 6 7); a counter past its range (S M 60-63, H 24-31) counts on to its top and wraps to 0 without a carry;
\   writing S starts its second again; DH bit 6 stops the clock, bit 7 is set when the day counter passes 511.
\ - MBC5: 9 bits of ROM bank (0 allowed), 4 of RAM bank; RAM on only with $0A.
ALSO SM83 ALSO GB DEFINITIONS
VARIABLE ROM VARIABLE ROM-SIZE VARIABLE CART-RAM VARIABLE CART-RAM-SIZE
VARIABLE MAPPER \ 0 none, 1 MBC1, 2 MBC2, 3 MBC3, 5 MBC5
VARIABLE MULTICART
VARIABLE RAM-ON VARIABLE BANK-LO VARIABLE BANK-HI VARIABLE BANK-MODE

: ROM-BANK ( bank -- host ) 16384 * ROM-SIZE @ 1- AND ROM @ + ; \ ROM-SIZE is a power of 2
: MAP-ROM-BANKS ( bank0 bank1 -- ) ROM-BANK $40 64 MAP-ROM ROM-BANK 0 64 MAP-ROM ;
: MAP-CART-RAM ( bank -- ) \ 8 KiB at A000, or I/O when there is none or it is off
 RAM-ON @ CART-RAM-SIZE @ 0<> AND IF
  8192 * CART-RAM-SIZE @ 1- AND CART-RAM @ + CART-RAM-SIZE @ 8192 MIN 256 / { host n }
  32 0 DO host I n MOD 256 * + $A0 I + 1 MAP-RAM LOOP
 ELSE DROP $A0 32 MAP-IO THEN ;

\ ---- MBC1
: MBC1-MAP ( -- )
 MULTICART @ IF 4 15 ELSE 5 31 THEN { shift mask }
 BANK-MODE @ IF BANK-HI @ shift LSHIFT ELSE 0 THEN
 BANK-LO @ ?DUP 0= IF 1 THEN mask AND BANK-HI @ shift LSHIFT OR MAP-ROM-BANKS
 BANK-MODE @ IF BANK-HI @ ELSE 0 THEN MAP-CART-RAM ;
: MBC1-WRITE ( byte address -- )
 13 RSHIFT CASE
  0 OF 15 AND 10 = RAM-ON ! ENDOF  1 OF 31 AND BANK-LO ! ENDOF
  2 OF 3 AND BANK-HI ! ENDOF  3 OF 1 AND BANK-MODE ! ENDOF ENDCASE ;
: LOGO? ( bank -- flag ) ROM-BANK $104 + 48 ROM @ $104 + 48 COMPARE 0= ;
: MULTICART? ( -- flag ) ROM-SIZE @ $100000 = IF $10 LOGO? $20 LOGO? AND $30 LOGO? AND ELSE FALSE THEN ;

\ ---- MBC2
: MBC2-MAP ( -- ) 0 BANK-LO @ ?DUP 0= IF 1 THEN MAP-ROM-BANKS $A0 32 MAP-IO ;
: MBC2-WRITE ( byte address -- )
 DUP $4000 < IF $100 AND IF 15 AND BANK-LO ! ELSE 15 AND 10 = RAM-ON ! THEN MAP-CART EXIT THEN
 DUP $A000 $C000 WITHIN RAM-ON @ AND IF 511 AND CART-RAM @ + SWAP 15 AND SWAP C! EXIT THEN 2DROP ;
: MBC2-READ ( address -- byte ) RAM-ON @ IF 511 AND CART-RAM @ + C@ $F0 OR ELSE DROP 255 THEN ;

\ ---- MBC3 and its clock
4194304 CONSTANT SECOND
CREATE RTC 5 ALLOT CREATE LATCHED 5 ALLOT \ S M H DL DH
CREATE RTC-MASK $3F C, $3F C, $1F C, $FF C, $C1 C,
VARIABLE RTC-BASE \ the cycle at which the running second began (while halted: T-states of it already counted)
VARIABLE LATCH-0 \ 0 was written to 6000-7FFF
: RTC-HALTED? ( -- flag ) RTC 4 + C@ $40 AND 0<> ;
: DAYS ( -- n ) RTC 3 + C@ RTC 4 + C@ 1 AND 8 LSHIFT OR ;
: DAYS! ( n -- ) DUP 511 > IF RTC 4 + C@ $80 OR RTC 4 + C! THEN 511 AND
 DUP 255 AND RTC 3 + C! 8 RSHIFT RTC 4 + C@ $FE AND OR RTC 4 + C! ;
: STEP-FIELD ( i top limit -- carry ) \ one more in field i: past limit - 1 it carries, past top it wraps alone
 { i top limit } RTC i + C@ 1+ DUP limit = IF DROP 0 RTC i + C! TRUE EXIT THEN
 DUP top > IF DROP 0 ELSE THEN RTC i + C! FALSE ;
: RTC-SECOND ( -- ) \ one second
 0 63 60 STEP-FIELD 0= IF EXIT THEN  1 63 60 STEP-FIELD 0= IF EXIT THEN  2 31 24 STEP-FIELD 0= IF EXIT THEN
 DAYS 1+ DAYS! ;
: RTC-VALID? ( -- flag ) RTC C@ 60 < RTC 1+ C@ 60 < AND RTC 2 + C@ 24 < AND ;
: RTC-ADD ( seconds -- ) \ one at a time while a field is out of range, then at once
 BEGIN DUP 0> RTC-VALID? 0= AND WHILE RTC-SECOND 1- REPEAT
 DUP 0> 0= IF DROP EXIT THEN
 DAYS 24 * RTC 2 + C@ + 60 * RTC 1+ C@ + 60 * RTC C@ + +
 60 /MOD SWAP RTC C! 60 /MOD SWAP RTC 1+ C! 24 /MOD SWAP RTC 2 + C! DAYS! ;
: RTC-TO ( cycle -- )
 RTC-HALTED? IF DROP EXIT THEN
 DUP RTC-BASE @ - SECOND / ?DUP IF DUP RTC-ADD SECOND * RTC-BASE +! THEN DROP ;
: RTC-WRITE ( byte i cycle -- )
 { v i t } t RTC-TO RTC-HALTED? { was }
 v i RTC-MASK + C@ AND RTC i + C!
 i 0= IF was IF 0 ELSE t THEN RTC-BASE ! THEN \ a new second
 i 4 = IF was RTC-HALTED? <> IF \ stopped: keep what was counted; started: go on from it
  t RTC-BASE @ - RTC-BASE ! THEN THEN ;
: MBC3-MAP ( -- )
 0 BANK-LO @ ?DUP 0= IF 1 THEN MAP-ROM-BANKS
 BANK-MODE @ 8 < IF BANK-MODE @ MAP-CART-RAM ELSE $A0 32 MAP-IO THEN ;
: MBC3-WRITE ( byte address -- )
 DUP $A000 $C000 WITHIN IF DROP BANK-MODE @ 8 - DUP 0 5 WITHIN RAM-ON @ AND
  IF IO-CYCLE @ RTC-WRITE ELSE 2DROP THEN EXIT THEN
 13 RSHIFT CASE
  0 OF 15 AND 10 = RAM-ON ! ENDOF  1 OF ROM-SIZE @ $200000 > IF 255 ELSE 127 THEN AND BANK-LO ! ENDOF
  2 OF 15 AND BANK-MODE ! ENDOF
  3 OF DUP 1 = LATCH-0 @ AND IF IO-CYCLE @ RTC-TO RTC LATCHED 5 MOVE THEN 0= LATCH-0 ! ENDOF ENDCASE
 MAP-CART ;
: MBC3-READ ( address -- byte )
 DROP BANK-MODE @ 8 - DUP 0 5 WITHIN RAM-ON @ AND IF LATCHED + C@ ELSE DROP 255 THEN ;

\ ---- MBC5
: MBC5-MAP ( -- ) 0 BANK-HI @ 8 LSHIFT BANK-LO @ OR MAP-ROM-BANKS BANK-MODE @ MAP-CART-RAM ;
: MBC5-WRITE ( byte address -- )
 12 RSHIFT CASE
  0 OF 255 AND 10 = RAM-ON ! ENDOF  1 OF 255 AND 10 = RAM-ON ! ENDOF
  2 OF 255 AND BANK-LO ! ENDOF  3 OF 1 AND BANK-HI ! ENDOF
  4 OF 15 AND BANK-MODE ! ENDOF  5 OF 15 AND BANK-MODE ! ENDOF  NIP ENDCASE ;

:NONAME MAPPER @ CASE
  1 OF MBC1-MAP ENDOF  2 OF MBC2-MAP ENDOF  3 OF MBC3-MAP ENDOF  5 OF MBC5-MAP ENDOF
  0 1 MAP-ROM-BANKS RAM-ON @ TRUE RAM-ON ! 0 MAP-CART-RAM RAM-ON ! ENDCASE ; IS MAP-CART
:NONAME ( byte address -- )
 MAPPER @ 2 = IF MBC2-WRITE EXIT THEN  MAPPER @ 3 = IF MBC3-WRITE EXIT THEN
 DUP $8000 < 0= IF 2DROP EXIT THEN \ A000-BFFF while the RAM is off
 MAPPER @ CASE 1 OF MBC1-WRITE ENDOF 5 OF MBC5-WRITE ENDOF >R 2DROP R> ENDCASE MAP-CART ; IS CART-WRITE
:NONAME ( address -- byte ) MAPPER @ CASE 2 OF MBC2-READ ENDOF 3 OF MBC3-READ ENDOF NIP 255 SWAP ENDCASE ; IS CART-READ

\ ---- Loading: a file or a ZIP file, and the save; after an error the game before stays
REQUIRE-EXTENSION ALSO EXTENSION ALSO GB DEFINITIONS
-4620 CONSTANT NOT-A-GAME   \ not .gb, .gbc or .zip, or shorter than a header
-4621 CONSTANT TOO-LARGE    \ over 8 MiB
-4622 CONSTANT NOT-ONE-GAME \ a ZIP file without exactly one game
-4623 CONSTANT BAD-SAVE     \ a save file of another size, or one that could not be written
-4624 CONSTANT COLOR-ONLY   \ $0143 is $C0: the game needs a Game Boy Color
-514 CONSTANT NO-FILE \ of OPEN-FILE
$800000 CONSTANT ROM-LIMIT
48 CONSTANT CLOCK-BYTES \ after the RAM in the save of MBC3 with a clock: S M H DL DH, the same latched (4 bytes
                        \ each, little-endian), then the time of saving in seconds since 1970 (8 bytes)

: RAM-BYTES ( code -- n ) CASE 0 OF 0 ENDOF 1 OF 2048 ENDOF 2 OF 8192 ENDOF 3 OF 32768 ENDOF
 4 OF 131072 ENDOF 5 OF 65536 ENDOF 0 SWAP ENDCASE ;
: KIND ( type -- mapper )
 DUP 1 4 WITHIN IF DROP 1 EXIT THEN  DUP 5 7 WITHIN IF DROP 2 EXIT THEN
 DUP $0F $14 WITHIN IF DROP 3 EXIT THEN  $19 $1F WITHIN IF 5 ELSE 0 THEN ;
: BATTERY? ( type -- flag ) DUP 3 = OVER 6 = OR OVER 9 = OR OVER $0F = OR OVER $10 = OR OVER $13 = OR
 OVER $1B = OR SWAP $1E = OR ;
: CLOCK? ( type -- flag ) DUP $0F = SWAP $10 = OR ;
: POWER-OF-2 ( n -- m ) 32768 BEGIN 2DUP > WHILE 2* REPEAT NIP ;
: NOW ( -- seconds ) UTIME 1000000 UM/MOD NIP ;

\ names
: LETTER= ( char char -- flag ) OVER - DUP 0= SWAP ABS 32 = ROT 32 OR [CHAR] a [CHAR] z 1+ WITHIN AND OR ;
: ENDS? { a n b m -- flag } \ a n ends with b m, case ignored
 n m < IF FALSE EXIT THEN m 0 ?DO a n + m - I + C@ b I + C@ LETTER= 0= IF FALSE UNLOOP EXIT THEN LOOP TRUE ;
: GAME-ENDING? ( c-addr u -- flag ) 2DUP S" .gb" ENDS? >R S" .gbc" ENDS? R> OR ;
: HIDDEN? { a n | from -- flag } \ the ._ files that macOS adds
 n 0 ?DO a I + C@ [CHAR] / = IF I 1+ TO from THEN LOOP a from + n from - 2 MIN S" ._" COMPARE 0= ;
: GAME-NAME? ( c-addr u -- flag ) 2DUP HIDDEN? IF 2DROP FALSE ELSE GAME-ENDING? THEN ;
: NAME-END { a n -- n2 } \ without the ending, if there is one
 n BEGIN DUP 0> WHILE 1- a OVER + C@ DUP [CHAR] / = OVER [CHAR] \ = OR IF 2DROP n EXIT THEN [CHAR] . = IF EXIT THEN REPEAT DROP n ;

\ the save file
CREATE SAVE-FILE 1024 ALLOT VARIABLE SAVE-FILE# 0 SAVE-FILE# ! \ its name; 0 when the game has no battery
CREATE NEXT-FILE 1024 ALLOT VARIABLE NEXT-FILE#
CREATE NEW-FILE 1024 ALLOT
VARIABLE SAVED-RAM \ what the file holds, to see a change
VARIABLE CLOCK \ the game has MBC3's clock
VARIABLE GAME-A VARIABLE GAME-N
: SAVE-NAME> { a n buffer | m -- u } \ game.sav from the name of the game
 a n NAME-END TO m m 1000 > IF BAD-SAVE THROW THEN a buffer m MOVE S" .sav" buffer m + SWAP MOVE m 4 + ;
: SAVE-NAME ( -- c-addr u ) SAVE-FILE SAVE-FILE# @ ;
: LE@ ( addr n -- u ) 0 SWAP 0 ?DO OVER I + C@ I 8 * LSHIFT OR LOOP NIP ;
: LE! ( u addr n -- ) 0 ?DO 2DUP C! 1+ SWAP 8 RSHIFT SWAP LOOP 2DROP ;

VARIABLE NEW-ROM VARIABLE NEW-ROM-SIZE VARIABLE NEW-RAM VARIABLE NEW-RAM-SIZE VARIABLE NEW-TYPE
CREATE NEW-CLOCK CLOCK-BYTES ALLOT VARIABLE NEW-CLOCK? \ the clock read from the save
: SAVE-SIZE ( -- n ) CART-RAM-SIZE @ CLOCK @ IF CLOCK-BYTES + THEN ;
: NEW-SAVE-SIZE ( -- n ) NEW-RAM-SIZE @ NEW-TYPE @ CLOCK? IF CLOCK-BYTES + THEN ;
: SAVE-BYTES ( file -- ) \ a file of another size is not ours: the game is not loaded
 >R R@ FILE-SIZE THROW D>S { size }
 size NEW-SAVE-SIZE = size NEW-RAM-SIZE @ = OR 0= IF R> DROP BAD-SAVE THROW THEN
 NEW-RAM @ NEW-RAM-SIZE @ R@ READ-FILE THROW NEW-RAM-SIZE @ <> IF R> DROP BAD-SAVE THROW THEN
 size NEW-RAM-SIZE @ > IF NEW-CLOCK CLOCK-BYTES R@ READ-FILE THROW CLOCK-BYTES = NEW-CLOCK? ! THEN R> DROP ;
: SAVE-READ ( c-addr u -- ) \ into NEW-RAM, when there is a file
 R/O BIN OPEN-FILE DUP NO-FILE = IF 2DROP EXIT THEN THROW
 DUP >R ['] SAVE-BYTES CATCH DUP IF NIP THEN R> CLOSE-FILE DROP THROW ;
: CLOCK-LOAD ( -- ) \ the clock of the save, and the real time since it was written
 5 0 DO NEW-CLOCK I 4 * + 4 LE@ I RTC-MASK + C@ AND RTC I + C!
  NEW-CLOCK 20 + I 4 * + 4 LE@ I RTC-MASK + C@ AND LATCHED I + C! LOOP
 RTC-HALTED? 0= IF NOW NEW-CLOCK 40 + 8 LE@ - DUP 0> IF RTC-ADD ELSE DROP THEN THEN ;
: FREE-GAME ( -- ) ROM @ ?DUP IF FREE DROP THEN CART-RAM @ ?DUP IF FREE DROP THEN SAVED-RAM @ ?DUP IF FREE DROP THEN
 0 ROM ! 0 CART-RAM ! 0 SAVED-RAM ! ;
: CARTRIDGE! ( bytes n -- ) \ checks the game and reads its save; only then replaces the game
 DUP $150 < IF NOT-A-GAME THROW THEN DUP ROM-LIMIT > IF TOO-LARGE THROW THEN
 OVER $143 + C@ $C0 = IF COLOR-ONLY THROW THEN
 OVER $147 + C@ NEW-TYPE !
 DUP POWER-OF-2 DUP NEW-ROM-SIZE ! ALLOCATE THROW NEW-ROM ! NEW-ROM @ NEW-ROM-SIZE @ 255 FILL
 NEW-ROM @ SWAP MOVE
 NEW-TYPE @ KIND 2 = IF 512 ELSE NEW-ROM @ $149 + C@ RAM-BYTES THEN NEW-RAM-SIZE !
 NEW-RAM-SIZE @ 1 MAX ALLOCATE ?DUP IF NEW-ROM @ FREE DROP THROW THEN NEW-RAM ! NEW-RAM @ NEW-RAM-SIZE @ 255 FILL
 FALSE NEW-CLOCK? ! 0 NEXT-FILE# !
 NEW-TYPE @ BATTERY? IF
  GAME-A @ GAME-N @ NEXT-FILE SAVE-NAME> NEXT-FILE# ! NEXT-FILE NEXT-FILE# @ ['] SAVE-READ CATCH
  ?DUP IF NEW-ROM @ FREE DROP NEW-RAM @ FREE DROP THROW THEN THEN
 NEW-RAM-SIZE @ 1 MAX ALLOCATE ?DUP IF NEW-ROM @ FREE DROP NEW-RAM @ FREE DROP THROW THEN { snap }
 FREE-GAME snap SAVED-RAM !
 NEW-ROM @ ROM ! NEW-ROM-SIZE @ ROM-SIZE ! NEW-RAM @ CART-RAM ! NEW-RAM-SIZE @ CART-RAM-SIZE !
 NEW-TYPE @ KIND MAPPER ! NEW-TYPE @ CLOCK? CLOCK !
 NEXT-FILE SAVE-FILE 1024 MOVE NEXT-FILE# @ SAVE-FILE# !
 CART-RAM @ SAVED-RAM @ CART-RAM-SIZE @ MOVE
 MAPPER @ 1 = IF MULTICART? ELSE FALSE THEN MULTICART !
 FALSE RAM-ON ! 1 BANK-LO ! 0 BANK-HI ! 0 BANK-MODE !
 RTC 5 ERASE LATCHED 5 ERASE CYCLES @ RTC-BASE ! FALSE LATCH-0 !
 CLOCK @ NEW-CLOCK? @ AND IF CLOCK-LOAD THEN ;

\ ZIP files
: ZIP-TAKE { bytes size i zip -- } bytes size i zip ZIP-READ THROW bytes SWAP CARTRIDGE! ;
: ZIP-GAME { zip | found count -- }
 zip ZIP-COUNT 0 ?DO I zip ZIP-NAME GAME-NAME? IF I TO found count 1+ TO count THEN LOOP
 count 1 <> IF NOT-ONE-GAME THROW THEN
 found zip ZIP-SIZE DUP ROM-LIMIT > IF TOO-LARGE THROW THEN
 1 MAX DUP ALLOCATE THROW { size bytes -- }
 bytes size found zip ['] ZIP-TAKE CATCH bytes FREE DROP THROW ;
: ZIP-FILE? ( c-addr u -- flag ) \ by its first bytes
 R/O BIN OPEN-FILE THROW >R PAD 4 R@ READ-FILE R> CLOSE-FILE DROP THROW 4 = PAD 4 S\" PK\x03\x04" COMPARE 0= AND ;
: LOAD-ZIP ( c-addr u -- ) ZIP-OPEN THROW >R R@ ['] ZIP-GAME CATCH DUP IF NIP THEN R> ZIP-CLOSE DROP THROW ;
: FILE-BYTES { file | size bytes -- }
 file FILE-SIZE THROW D>S DUP ROM-LIMIT > IF TOO-LARGE THROW THEN 1 MAX TO size size ALLOCATE THROW TO bytes
 bytes size file READ-FILE ?DUP IF bytes FREE DROP THROW THEN { got }
 bytes got ['] CARTRIDGE! CATCH bytes FREE DROP THROW ;
: LOAD-FILE { a n -- }
 a n GAME-ENDING? 0= IF NOT-A-GAME THROW THEN
 a n R/O BIN OPEN-FILE THROW >R R@ ['] FILE-BYTES CATCH R> CLOSE-FILE DROP THROW ;
: LOAD-GAME ( c-addr u -- ) \ .gb, .gbc, or a .zip with one of them; and game.sav beside it
 2DUP GAME-N ! GAME-A ! 2DUP ZIP-FILE? IF LOAD-ZIP ELSE LOAD-FILE THEN ;

\ power on, also again (play.fs's F5): the mappers' registers as at first; the clock goes on, keeping its second
: GAME-START ( -- )
 CLOCK @ IF CYCLES @ RTC-TO THEN RTC-HALTED? IF RTC-BASE @ ELSE CYCLES @ RTC-BASE @ - THEN { part }
 FALSE RAM-ON ! 1 BANK-LO ! 0 BANK-HI ! 0 BANK-MODE ! FALSE LATCH-0 !
 GB-POWER-ON RTC-HALTED? IF part ELSE CYCLES @ part - THEN RTC-BASE ! ;

\ writing game.sav
: SAVE-CHECK ( -- ) \ a file of another size that came after the game started is not ours either: it stays
 SAVE-NAME R/O BIN OPEN-FILE DUP NO-FILE = IF 2DROP EXIT THEN THROW
 DUP >R FILE-SIZE R> CLOSE-FILE DROP THROW D>S DUP SAVE-SIZE = SWAP CART-RAM-SIZE @ = OR 0= IF BAD-SAVE THROW THEN ;
CREATE CLOCK-OUT CLOCK-BYTES ALLOT
: CLOCK-SAVE ( -- ) \ into CLOCK-OUT, as at CYCLES
 CYCLES @ RTC-TO
 5 0 DO RTC I + C@ CLOCK-OUT I 4 * + 4 LE! LATCHED I + C@ CLOCK-OUT 20 + I 4 * + 4 LE! LOOP
 NOW CLOCK-OUT 40 + 8 LE! ;
: SAVE-WRITE ( -- ) \ first a new file, then its name: the old one is whole until the new one is on the disk
 SAVE-CHECK SAVE-NAME NEW-FILE SWAP MOVE S" .new" NEW-FILE SAVE-FILE# @ + SWAP MOVE NEW-FILE SAVE-FILE# @ 4 + { a n -- }
 CLOCK @ IF CLOCK-SAVE THEN
 a n W/O BIN CREATE-FILE THROW >R CART-RAM @ CART-RAM-SIZE @ R@ WRITE-FILE
 CLOCK @ IF CLOCK-OUT CLOCK-BYTES R@ WRITE-FILE OR THEN R@ SYNC-FILE OR R> CLOSE-FILE OR
 IF a n DELETE-FILE DROP BAD-SAVE THROW THEN
 a n SAVE-NAME RENAME-FILE THROW CART-RAM @ SAVED-RAM @ CART-RAM-SIZE @ MOVE ;
: SAVE-CHANGED? ( -- flag ) CART-RAM @ CART-RAM-SIZE @ SAVED-RAM @ CART-RAM-SIZE @ COMPARE 0<> ;
: SAVE-STORE ( -- ) \ when the RAM has changed (from time to time while playing)
 SAVE-FILE# @ IF SAVE-CHANGED? IF SAVE-WRITE THEN THEN ;
: SAVE-LAST ( -- ) \ at the end: also the clock, which goes on
 SAVE-FILE# @ IF SAVE-CHANGED? CLOCK @ OR IF SAVE-WRITE THEN THEN ;
PREVIOUS PREVIOUS
PREVIOUS PREVIOUS DEFINITIONS
