\ Runs a test ROM on the Game Boy of emu/gb, without a window. From the repository root:
\ sigma emu/gb/tests/testrom.fs [--ppm FILE] [--frames N] [--press F:K ...] GAME.gb   (exit code 1 unless it passed)
\ Blargg's ROMs pass on "Passed", sent to the serial port or left at A004 (DE B0 61 at A001, the result at A000).
\ Mooneye's ROMs end with LD B,B; they pass when B C D E H L are 3 5 8 13 21 34, fail when all are 42.
\ Other ROMs (dmg-acid2 and the like) run the given frames (default 600); --ppm writes the last picture in the
\ shades of c-sp/game-boy-test-roms (FF, AA, 55, 00) for comparing with its PNG files.
\ --audio prints at the end "audio: heard" when a channel that NR51 sends to an output had a digital output above 0
\ in the last frame, else "audio: silent" (gambatte's _outaudio1 and _outaudio0 tests; DAC levels alone are silence).
\ --press F:K (up to 16 times) holds the keys K from the start of frame F (counted from 0 at power on) for 5 frames,
\ then lets them go; K is the number of KEYS!: 1 right, 2 left, 4 up, 8 down, 16 A, 32 B, 64 select, 128 start
\ (rtc3test's menu: --press 60:8 --press 80:16 runs the range tests).
INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB DEFINITIONS DECIMAL

CREATE OUT 64 ALLOT VARIABLE OUT#
: SENT ( char -- ) DUP EMIT OUT# @ 64 < IF OUT OUT# @ + C! 1 OUT# +! ELSE OUT 1+ OUT 63 MOVE OUT 63 + C! THEN ;
' SENT IS SERIAL-SENT
: SENT? ( c-addr u -- flag ) OUT OUT# @ 2SWAP SEARCH NIP NIP ;
: CART@ ( offset -- byte ) CART-RAM-SIZE @ OVER > IF CART-RAM @ + C@ ELSE DROP 0 THEN ;
: SIGNED? ( -- flag ) 1 CART@ $DE = 2 CART@ $B0 = AND 3 CART@ $61 = AND ;
: MEMORY-DONE? ( -- flag ) SIGNED? 0 CART@ $80 <> AND ;
: MEMORY-TEXT ( -- ) 4 BEGIN DUP CART@ ?DUP WHILE EMIT 1+ REPEAT DROP ;
: FIBONACCI? ( -- flag )
 R.BC 1+ C@ 3 = R.BC C@ 5 = AND R.DE 1+ C@ 8 = AND R.DE C@ 13 = AND R.HL 1+ C@ 21 = AND R.HL C@ 34 = AND ;
: ALL-42? ( -- flag ) R.BC @ $4242 = R.DE @ $4242 = AND R.HL @ $4242 = AND ;
VARIABLE LD-B-B
:NONAME FIBONACCI? ALL-42? OR IF 1 LD-B-B ! 0 RUN-LIMIT! THEN ; $40 CELLS MAIN-OPS + !

CREATE PPM-NAME 256 ALLOT VARIABLE PPM#
CREATE GREYS $FF C, $AA C, $55 C, $00 C,
: WRITE-PPM ( -- )
 PPM-NAME PPM# @ W/O CREATE-FILE THROW >R
 S" P6 160 144 255" R@ WRITE-LINE THROW
 WIDTH HEIGHT * 0 DO PIXELS I + C@ GREYS + C@ DUP PAD C! DUP PAD 1+ C! PAD 2 + C! PAD 3 R@ WRITE-FILE THROW LOOP
 R> CLOSE-FILE THROW ;

VARIABLE FRAMES 600 FRAMES !
16 CONSTANT MAX-PRESSES 5 CONSTANT PRESS-HELD
CREATE PRESS-FRAMES MAX-PRESSES CELLS ALLOT CREATE PRESS-KEYS MAX-PRESSES CELLS ALLOT VARIABLE PRESSES 0 PRESSES !
: ARG>N ( c-addr u -- n ) S>NUMBER? 0= ABORT" not a number" D>S ;
: ADD-PRESS ( c-addr u -- ) \ FRAME:KEYS
 PRESSES @ MAX-PRESSES < 0= ABORT" too many --press"
 2DUP S" :" SEARCH 0= ABORT" --press FRAME:KEYS" ( a u a2 u2 ) DUP >R 1 /STRING ARG>N PRESS-KEYS PRESSES @ CELLS + !
 R> - ARG>N PRESS-FRAMES PRESSES @ CELLS + ! 1 PRESSES +! ;
: PRESS-KEYS! ( frame -- ) \ before the frame
 PRESSES @ 0 ?DO PRESS-FRAMES I CELLS + @ 2DUP = IF PRESS-KEYS I CELLS + @ KEYS! THEN
  PRESS-HELD + OVER = IF 0 KEYS! THEN LOOP DROP ;
VARIABLE AUDIO?
: WATCH-AUDIO ( -- ) SAMPLES-TAKEN FALSE HEARD ! ; \ after a frame: only the last frame counts
: RESULT ( -- 0 passed | 1 failed | 2 running )
 LD-B-B @ IF FIBONACCI? IF ." mooneye: passed" 0 ELSE ." mooneye: failed, A " R.A @ HEX . ." BC " R.BC @ . ." DE " R.DE @ . ." HL " R.HL @ . DECIMAL 1 THEN EXIT THEN
 S" Passed" SENT? IF 0 EXIT THEN S" Failed" SENT? IF 1 EXIT THEN
 MEMORY-DONE? IF OUT# @ 0= IF MEMORY-TEXT THEN 0 CART@ IF 1 ELSE 0 THEN EXIT THEN 2 ;
: RUN-ROM ( -- result )
 FRAMES @ 0 ?DO I IF WATCH-AUDIO THEN I PRESS-KEYS! FRAME LD-B-B @ IF LEAVE THEN RESULT DUP 2 = IF DROP ELSE UNLOOP EXIT THEN LOOP
 RESULT DUP 2 = IF SIGNED? IF MEMORY-TEXT THEN THEN ;
: OPTIONS ( -- c-addr u ) \ the name of the game
 BEGIN NEXT-ARG 2DUP S" --ppm" COMPARE 0= IF 2DROP NEXT-ARG DUP PPM# ! PPM-NAME SWAP MOVE ELSE
  2DUP S" --audio" COMPARE 0= IF 2DROP TRUE AUDIO? ! ELSE
  2DUP S" --press" COMPARE 0= IF 2DROP NEXT-ARG ADD-PRESS ELSE
  2DUP S" --frames" COMPARE 0= IF 2DROP NEXT-ARG S>NUMBER? 2DROP FRAMES ! ELSE EXIT THEN THEN THEN THEN AGAIN ;
: MAIN ( -- )
 OPTIONS DUP 0= IF 2DROP ." usage: sigma emu/gb/tests/testrom.fs [--ppm FILE] [--frames N] [--press F:K ...] GAME.gb" CR -4599 THROW THEN
 LOAD-GAME GB-POWER-ON 0 OUT# ! 0 LD-B-B ! FALSE HEARD !
 RUN-ROM CR PPM# @ IF WRITE-PPM THEN
 AUDIO? @ IF HEARD @ IF ." audio: heard" ELSE ." audio: silent" THEN CR THEN
 CASE 0 OF ." -- passed" CR ENDOF 1 OF ." -- failed" CR -4599 THROW ENDOF
  ." -- ran " FRAMES @ . ." frames, PC " R.PC @ HEX . DECIMAL CR ENDCASE ;
MAIN BYE
