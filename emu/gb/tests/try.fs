\ Runs a game without a window or sound device and reports how it goes:
\ sigma emu/gb/tests/try.fs FILE [frames [picture.ppm]]   (FILE .gb, .gbc or .zip; frames: 3000 by default)
\ From frame 300 on, START (and A on the next round) is held for 6 frames in every 120, to get past the title.
\ Every 250 frames one line: the PC, how many pixels changed since the last line, the lowest and highest sample
\ of those frames. The last picture goes to picture.ppm when it is given (shades FF AA 55 00). An error stops it
\ and is shown with its number (-4599: the CPU locked up on an opcode that does not exist).
INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB DEFINITIONS DECIMAL
WIDTH HEIGHT * CONSTANT DOTS
CREATE BEFORE DOTS ALLOT VARIABLE LOW VARIABLE HIGH
: CHANGED ( -- n ) 0 DOTS 0 DO PIXELS I + C@ BEFORE I + C@ <> - LOOP PIXELS BEFORE DOTS MOVE ;
: SIGNED16 ( u -- n ) $FFFF AND DUP $8000 AND IF $10000 - THEN ;
: SAMPLED ( -- ) \ the samples of this frame, left and right
 SAMPLE# @ 2* 0 ?DO SAMPLES I 2* + W@ SIGNED16 DUP LOW @ MIN LOW ! HIGH @ MAX HIGH ! LOOP SAMPLES-TAKEN ;
: .HEX ( n -- ) BASE @ >R HEX 0 <# # # # # #> TYPE R> BASE ! ;
: REPORT ( frame -- )
 ." frame " 5 .R ."   PC " R.PC @ .HEX ."   pixels changed " CHANGED 6 .R ."   samples " LOW @ 6 .R HIGH @ 6 .R CR
 32767 LOW ! -32768 HIGH ! ;
CREATE SHADES $FF C, $AA C, $55 C, $00 C,
CREATE PPM DOTS 3 * ALLOT
: PPM-WRITE ( c-addr u -- ) \ the picture in grey
 W/O BIN CREATE-FILE THROW >R S\" P6\n160 144\n255\n" R@ WRITE-FILE THROW
 DOTS 0 DO PIXELS I + C@ 3 AND SHADES + C@ DUP PPM I 3 * + C! DUP PPM I 3 * + 1+ C! PPM I 3 * + 2 + C! LOOP
 PPM DOTS 3 * R@ WRITE-FILE THROW R> CLOSE-FILE THROW ;
: BUTTONS ( frame -- ) \ start, then A on the next round
 DUP 300 < IF DROP 0 KEYS! EXIT THEN
 300 - 120 /MOD SWAP 6 < IF 1 AND IF 16 ELSE 128 THEN ELSE DROP 0 THEN KEYS! ;
: .TITLE ( -- ) 16 0 DO ROM @ $134 I + + C@ DUP 32 127 WITHIN IF EMIT ELSE DROP THEN LOOP ;
: .MAPPER ( -- ) MAPPER @ ?DUP IF ." MBC" 0 .R ELSE ." no MBC" THEN ;
: TRY-ERROR ( n -- ) \ shows a THROW code
 DUP . CASE
  -4599 OF ." (the CPU locked up on an opcode that does not exist)" ENDOF
  NOT-A-GAME OF ." (not a game: .gb, .gbc or .zip with a header)" ENDOF
  TOO-LARGE OF ." (too large: over 8 MiB)" ENDOF
  NOT-ONE-GAME OF ." (the zip file does not hold exactly one game)" ENDOF
  BAD-SAVE OF ." (bad save file)" ENDOF
  COLOR-ONLY OF ." (needs a Game Boy Color)" ENDOF
  NO-FILE OF ." (no such file)" ENDOF
 ENDCASE ;
: RUN-FRAMES ( frames -- )
 BEFORE DOTS ERASE 32767 LOW ! -32768 HIGH !
 0 ?DO I BUTTONS FRAME LOCKED @ IF -4599 THROW THEN SAMPLED I 1+ 250 MOD 0= IF I 1+ REPORT THEN LOOP ;
: MAIN ( -- )
 NEXT-ARG DUP 0= IF 2DROP ." sigma emu/gb/tests/try.fs FILE [frames [picture.ppm]]" CR EXIT THEN
 NEXT-ARG DUP IF 0 0 2SWAP >NUMBER 2DROP D>S ELSE 2DROP 3000 THEN >R
 ['] LOAD-GAME CATCH ?DUP IF NIP NIP R> DROP ." not loaded: error " TRY-ERROR CR EXIT THEN
 GB-POWER-ON .TITLE ." , " .MAPPER ." , " ROM-SIZE @ 1024 / . ." KiB ROM, " CART-RAM-SIZE @ 1024 / . ." KiB RAM" CR
 R> ['] RUN-FRAMES CATCH ?DUP IF NIP ." stopped at PC " R.PC @ .HEX ." : error " TRY-ERROR CR EXIT THEN
 NEXT-ARG DUP IF PPM-WRITE ELSE 2DROP THEN ;
MAIN BYE
