\ Playing Game Boy games in a window with sound. From the command line:
\ sigma emu/gb/play.fs [--gray] game.gb   (.gb, .gbc that runs on a DMG, or a .zip with one of them; --gray shows
\ grays instead of the greens). INCLUDE emu/gb/play.fs only loads the words: ALSO GB S" game.gb" GB-PLAY
[UNDEFINED] GB [IF] INCLUDE emu/gb/gb.fs INCLUDE emu/gb/cartridge.fs [THEN]
REQUIRE-GRAPHICS REQUIRE-EXTENSION REQUIRE-AUDIO
BASE @ DECIMAL
ALSO AUDIO ALSO EXTENSION ALSO GRAPHICS ALSO SM83 ALSO GB DEFINITIONS
-4625 CONSTANT BAD-SETTING

\ ---- The host. The tests replace these words by a scripted clock, keyboard, window, gamepads and sound device.
DEFER HOST-NOW ( -- us ) DEFER HOST-WAIT ( ms -- ) DEFER HOST-KEY ( -- key | -1 )
DEFER HOST-HELD? ( key -- flag ) DEFER HOST-SCAN? ( scancode -- flag )
DEFER HOST-SCANS? ( -- flag ) \ keys can be read where they are (a window), not only as characters (a terminal)
DEFER HOST-FOCUS? ( -- flag ) DEFER HOST-CLOSES ( -- n )
DEFER HOST-OPEN ( -- ) DEFER HOST-SHOW ( -- ) DEFER HOST-CLOSE ( -- )
DEFER HOST-PADS ( -- n ) \ reads the gamepads: how many
DEFER HOST-PAD ( n -- x y hat buttons standard? ) \ x and y -32768..32767
DEFER HOST-SOUND-OPEN ( -- ) DEFER HOST-SOUND-CLOSE ( -- )
DEFER HOST-SOUND-WRITE ( c-addr n -- written ) DEFER HOST-SOUND-QUEUED ( -- n ) \ n: stereo frames

\ ---- The colours of the shades 0 (lightest) to 3: greens like the DMG's screen, or grays (--gray)
VARIABLE SCALE 4 SCALE ! \ window size: 640 x 576
VARIABLE GRAY \ grays instead of greens
CREATE GREENS $9BBC0F , $8BAC0F , $306230 , $0F380F ,
CREATE GRAYS $FFFFFF , $AAAAAA , $555555 , $000000 ,
CREATE SHADE-RGB 256 CELLS ALLOT SHADE-RGB 256 CELLS ERASE
: SET-COLOURS ( -- ) GRAY @ IF GRAYS ELSE GREENS THEN SHADE-RGB 4 CELLS MOVE ;
: DRAW-PICTURE ( -- ) PIXELS 160 144 SHADE-RGB 0 0 -1 GFX-INDEXED ;

\ ---- The real host
VARIABLE OLD-TARGET VARIABLE WINDOW? \ a picture in a terminal has no focus to lose
: REAL-NOW ( -- us ) UTIME DROP ;
: REAL-OPEN ( -- )
 GFX-TARGET@ OLD-TARGET ! SCREEN DRAW-TO 160 144 GFX-INIT 160 SCALE @ * 144 SCALE @ * WINDOW-SIZE
 0 WINDOW-FIT FALSE WINDOW-SMOOTH TRUE WINDOW-KEEP-OPEN ;
: REAL-SHOW ( -- ) DRAW-PICTURE SHOW WINDOW-OPEN? WINDOW? ! ;
: REAL-FOCUS? ( -- flag ) WINDOW? @ 0= WINDOW-FOCUSED? OR ;
: REAL-CLOSE ( -- ) FALSE WINDOW-KEEP-OPEN WINDOW-CLOSE FALSE WINDOW? ! OLD-TARGET @ DRAW-TO ;
VARIABLE PADS-GONE \ no way to read gamepads here: do not try again
: REAL-PADS ( -- n ) PADS-GONE @ IF 0 EXIT THEN GAMEPAD-POLL DUP 0< IF DROP 0 TRUE PADS-GONE ! THEN ;
: REAL-PAD { n -- x y hat buttons standard? }
 0 n GAMEPAD-AXIS 1 n GAMEPAD-AXIS 0 n GAMEPAD-HAT n GAMEPAD-BUTTONS n GAMEPAD-MAPPED? ;
VARIABLE PCM
: REAL-SOUND-OPEN ( -- ) 48000 2 8192 PCM-OPEN THROW PCM ! ;
: REAL-SOUND-WRITE ( c-addr n -- written ) PCM @ PCM-WRITE THROW ;
: REAL-SOUND-QUEUED ( -- n ) PCM @ PCM-QUEUED THROW ;
: REAL-SOUND-CLOSE ( -- ) PCM @ IF PCM @ PCM-CLOSE THROW 0 PCM ! THEN ; \ kept for another try when it fails
: REAL-SCANS? ( -- flag ) WINDOW? @ ;
: HOST-REAL ( -- )
 ['] REAL-NOW IS HOST-NOW ['] MS IS HOST-WAIT ['] INKEY IS HOST-KEY ['] KEY-HELD? IS HOST-HELD? ['] SCAN-HELD? IS HOST-SCAN? ['] REAL-SCANS? IS HOST-SCANS?
 ['] REAL-FOCUS? IS HOST-FOCUS? ['] WINDOW-CLOSES IS HOST-CLOSES
 ['] REAL-OPEN IS HOST-OPEN ['] REAL-SHOW IS HOST-SHOW ['] REAL-CLOSE IS HOST-CLOSE
 ['] REAL-PADS IS HOST-PADS ['] REAL-PAD IS HOST-PAD
 ['] REAL-SOUND-OPEN IS HOST-SOUND-OPEN ['] REAL-SOUND-CLOSE IS HOST-SOUND-CLOSE
 ['] REAL-SOUND-WRITE IS HOST-SOUND-WRITE ['] REAL-SOUND-QUEUED IS HOST-SOUND-QUEUED ;
HOST-REAL

\ ---- Keys of the player
27 CONSTANT QUIT-KEY K-F2 CONSTANT PAUSE-KEY K-F5 CONSTANT POWER-KEY
: HELD? ( key -- flag ) \ a letter counts with and without Shift
 DUP 0= IF EXIT THEN DUP HOST-HELD? IF DROP TRUE EXIT THEN
 DUP 32 OR [CHAR] a [CHAR] z 1+ WITHIN OVER 128 < AND IF 32 XOR HOST-HELD? ELSE DROP FALSE THEN ;

\ ---- The buttons. A mask as KEYS! takes it: bit 0 right, 1 left, 2 up, 3 down, 4 A, 5 B, 6 select, 7 start.
\ The keys: arrows, X = A, Z = B, Enter = start, right Shift = select (read where they are in a window; in a terminal
\ by their characters, where there is no select). The first gamepad: the cross, the hat or the left stick; of the
\ standard layout A is the right or the upper button (east, north), B the lower or the left one (south, west),
\ select back and start start; others: B 0 or 3, A 1 or 2, select 8 or 10, start 9 or 11.
CREATE AXES-SEEN 2 ALLOT \ an unknown pad gives -32768 until it is touched
: AXIS ( value axis standard? -- value )
 IF DROP EXIT THEN AXES-SEEN + OVER -32768 <> IF 1 OVER C! THEN C@ 0= IF DROP 0 THEN ;
: PAD-BITS { | x y hat bits standard -- mask }
 0 HOST-PAD TO standard TO bits TO hat TO y TO x
 x 0 standard AXIS TO x y 1 standard AXIS TO y
 standard IF bits 10 AND 0<> 16 AND bits 5 AND 0<> 32 AND OR bits 16 AND 0<> 64 AND OR bits 64 AND 0<> 128 AND OR
 ELSE bits 6 AND 0<> 16 AND bits 9 AND 0<> 32 AND OR bits $500 AND 0<> 64 AND OR bits $A00 AND 0<> 128 AND OR THEN
 standard IF \ the cross (buttons 11-14: up, down, left, right) counts as the hat (1 up, 2 right, 4 down, 8 left)
  bits $800 AND 0<> 1 AND bits $1000 AND 0<> 4 AND OR bits $2000 AND 0<> 8 AND OR bits $4000 AND 0<> 2 AND OR
  hat OR TO hat THEN
 x 16384 > hat 2 AND OR IF 1 OR THEN x -16384 < hat 8 AND OR IF 2 OR THEN
 y -16384 < hat 1 AND OR IF 4 OR THEN y 16384 > hat 4 AND OR IF 8 OR THEN ;
: NO-OPPOSITES ( mask -- mask ) \ a real cross cannot be pressed on both sides, and some games fail then
 DUP 3 AND 3 = IF 3 INVERT AND THEN DUP 12 AND 12 = IF 12 INVERT AND THEN ;
: KEY-BUTTONS ( -- mask )
 HOST-SCANS? IF
  SC-RIGHT HOST-SCAN? 1 AND SC-LEFT HOST-SCAN? 2 AND OR SC-UP HOST-SCAN? 4 AND OR SC-DOWN HOST-SCAN? 8 AND OR
  SC-X HOST-SCAN? 16 AND OR SC-Z HOST-SCAN? 32 AND OR SC-RSHIFT HOST-SCAN? 64 AND OR SC-RETURN HOST-SCAN? 128 AND OR
 ELSE
  K-RIGHT HELD? 1 AND K-LEFT HELD? 2 AND OR K-UP HELD? 4 AND OR K-DOWN HELD? 8 AND OR
  [CHAR] x HELD? 16 AND OR [CHAR] z HELD? 32 AND OR 13 HELD? 128 AND OR THEN ;
: BUTTONS-READ ( -- ) \ to KEYS!; nothing is held while the window has not the focus
 KEY-BUTTONS HOST-PADS 0> IF PAD-BITS OR THEN HOST-FOCUS? 0= IF DROP 0 THEN NO-OPPOSITES KEYS! ;

\ ---- Sound: the samples of each frame, 48000 stereo frames a second, to one PCM stream. The stream sets the speed.
TRUE VALUE SOUND-ON           \ FALSE TO SOUND-ON: the next game is silent
VARIABLE SOUND-OPEN?
2400 CONSTANT SOUND-GOAL      \ samples in the stream after each frame: 50 ms
VARIABLE SOUND-GAPS VARIABLE SOUND-LOST \ of the last run: how often the stream was empty; samples that were left out
VARIABLE SOUND-ERROR          \ of the last run: why the stream did not open, or 0
VARIABLE RESUMED              \ after a pause the stream is empty, which is no gap
VARIABLE RAN-DRY               \ the stream was empty after this frame: the game is behind
CREATE FILLING SOUND-GOAL 4 * ALLOT
: SOUND-PUT ( c-addr n -- ) TUCK HOST-SOUND-WRITE - SOUND-LOST +! ;
: LAST-LEVEL ( -- lr ) SAMPLE# @ IF SAMPLES SAMPLE# @ 1- 4 * + L@ ELSE 0 THEN ; \ the last sample, both sides
: SOUND-FILL ( -- ) \ the level the APU holds, so that there is no click
 LAST-LEVEL SOUND-GOAL 0 DO DUP FILLING I 4 * + L! LOOP DROP FILLING SOUND-GOAL SOUND-PUT ;
: SOUND-STOP ( -- ) SOUND-OPEN? @ IF HOST-SOUND-CLOSE FALSE SOUND-OPEN? ! THEN ; \ after an error the next run tries again
: SOUND-START ( -- ) \ without a sound device the game goes on silent, at the speed of the clock
 SOUND-STOP 0 SOUND-GAPS ! 0 SOUND-LOST ! FALSE RESUMED ! FALSE RAN-DRY ! 0 SOUND-ERROR !
 SOUND-ON IF ['] HOST-SOUND-OPEN CATCH ?DUP IF SOUND-ERROR ! EXIT THEN TRUE SOUND-OPEN? ! SOUND-FILL THEN ;
: SOUND-SEND ( -- ) \ after each frame
 SOUND-OPEN? @ IF
  HOST-SOUND-QUEUED 0= DUP RAN-DRY ! IF RESUMED @ 0= IF 1 SOUND-GAPS +! THEN SOUND-FILL THEN FALSE RESUMED !
  SAMPLES SAMPLE# @ SOUND-PUT THEN
 SAMPLES-TAKEN ;

\ ---- Time. A frame lasts the T-states FRAME ran (70224, 16742 us, while the LCD is on). With sound, the game
\ waits while the stream holds more than SOUND-GOAL samples, but never more than 34 waits of 1 ms (two frames);
\ without sound it keeps to the clock.
VARIABLE QUITTING VARIABLE PAUSED VARIABLE CLOSES-BEFORE VARIABLE START-US VARIABLE LAST-US VARIABLE SKIPPED
VARIABLE START-CYCLES \ CYCLES at START-US
VARIABLE FRAMES-RUN VARIABLE FRAMES-SHOWN VARIABLE TIMES-LATE VARIABLE CLOCK-JUMPS \ of the last run
: FRAME-US ( -- us ) FRAME-CYCLES 1000000 SECOND */ ;
: REBASE ( us -- ) DUP LAST-US ! START-US ! CYCLES @ START-CYCLES ! ;
: DUE ( -- us ) CYCLES @ START-CYCLES @ - 1000000 SECOND */ START-US @ + ;
: NOW-US ( -- us ) \ the clock of the computer may be set while a game runs
 HOST-NOW DUP LAST-US @ - 0 1000001 WITHIN IF DUP LAST-US ! EXIT THEN 1 CLOCK-JUMPS +! DUP REBASE ;
: SOUND-PACE ( -- late-us ) \ a stream that ran dry was filled again: no wait then, and behind
 RAN-DRY @ IF FRAME-US NOW-US REBASE EXIT THEN
 0 BEGIN HOST-SOUND-QUEUED SOUND-GOAL > OVER 34 < AND WHILE 1 HOST-WAIT 1+ REPEAT DROP
 HOST-SOUND-QUEUED SOUND-GOAL 2/ < IF FRAME-US ELSE 0 THEN NOW-US REBASE ; \ little in the stream: behind
: CLOCK-PACE ( -- late-us )
 BEGIN NOW-US DUE - DUP -1000 < WHILE DROP 1 HOST-WAIT REPEAT
 DUP 100000 > IF 1 TIMES-LATE +! LAST-US @ REBASE THEN ; \ too slow: the delay is not made up later
: PACE ( -- late-us ) SOUND-OPEN? @ IF SOUND-PACE ELSE CLOCK-PACE THEN ;
: SHOW-FRAME ( late-us -- ) \ a slow computer shows at least every third frame
 14000 > SKIPPED @ 2 < AND IF 1 SKIPPED +! EXIT THEN 0 SKIPPED ! HOST-SHOW 1 FRAMES-SHOWN +! ;

\ ---- The RAM of a game with a battery goes to game.sav every 300 frames (when it changed) and at the end
300 CONSTANT SAVE-EVERY
VARIABLE SAVE-ERROR \ of the last try while the game ran, or 0; the try at the end throws
: SAVE-SOMETIMES ( -- ) FRAMES-RUN @ SAVE-EVERY MOD 0= IF ['] SAVE-STORE CATCH SAVE-ERROR ! THEN ;

\ ---- The loop
: POLL { | powering pausing -- }
 BEGIN HOST-KEY DUP -1 <> WHILE
  DUP QUIT-KEY = IF TRUE QUITTING ! THEN DUP POWER-KEY = IF TRUE TO powering THEN
  PAUSE-KEY = IF TRUE TO pausing THEN
 REPEAT DROP
 HOST-CLOSES CLOSES-BEFORE @ <> IF TRUE QUITTING ! THEN
 pausing IF PAUSED @ 0= PAUSED ! TRUE RESUMED ! THEN
 powering IF ['] SAVE-STORE CATCH SAVE-ERROR ! GAME-START TRUE RESUMED ! THEN
 BUTTONS-READ ;
: GAME-LOOP ( -- )
 HOST-OPEN HOST-SHOW HOST-CLOSES CLOSES-BEFORE ! SOUND-START HOST-NOW REBASE
 BEGIN POLL QUITTING @ 0= WHILE
  PAUSED @ IF 20 HOST-WAIT HOST-SHOW HOST-NOW REBASE
  ELSE FRAME 1 FRAMES-RUN +! SOUND-SEND SAVE-SOMETIMES PACE SHOW-FRAME THEN
 REPEAT ;
: AFTER ( error xt -- error ) CATCH OVER IF DROP ELSE NIP THEN ; \ the first error counts
: PLAY-RUN ( -- ) \ until Esc or the close button; the machine keeps its state
 SCALE @ 1 9 WITHIN 0= IF BAD-SETTING THROW THEN SET-COLOURS
 FALSE QUITTING ! FALSE PAUSED ! 0 SKIPPED ! 0 FRAMES-RUN ! 0 FRAMES-SHOWN ! 0 TIMES-LATE ! 0 CLOCK-JUMPS !
 0 SAVE-ERROR ! AXES-SEEN 2 ERASE SAMPLES-TAKEN
 ['] GAME-LOOP CATCH ['] SAVE-LAST AFTER ['] SOUND-STOP AFTER ['] HOST-CLOSE AFTER 0 KEYS! THROW ;
: GB-PLAY ( c-addr u -- ) LOAD-GAME GAME-START PLAY-RUN ;

\ ---- The command line
: ERROR-TEXT ( n -- )
 CASE
 -4599 OF ." the game ran an opcode that does not exist, and the CPU locked up" ENDOF
 NOT-A-GAME OF ." the file must be .gb, .gbc or .zip, with a header" ENDOF
 TOO-LARGE OF ." the game is too large: at most 8 MiB" ENDOF
 NOT-ONE-GAME OF ." the ZIP file must hold exactly one .gb or .gbc file" ENDOF
 BAD-SAVE OF ." the save file (.sav beside the game) cannot be written, or its size is not that of the game's RAM" ENDOF
 COLOR-ONLY OF ." the game needs a Game Boy Color" ENDOF
 BAD-SETTING OF ." invalid option or setting; use --help" ENDOF
 DUP -1024 -511 WITHIN IF ." cannot read or write a file, " THEN DUP ." error " . ENDCASE ;
CREATE USAGE-NAME 63 ALLOT S" sigma emu/gb/play.fs" USAGE-NAME PLACE \ the command, for the usage
: USAGE ( -- ) ." Usage: " USAGE-NAME COUNT TYPE ."  [--gray] FILE   (.gb, .gbc that runs on a DMG, or a ZIP with one)" CR
 ." --gray: grays instead of the greens of the DMG's screen." CR
 ." Arrows, X = A, Z = B, Enter = start, right Shift = select, and the first gamepad." CR
 ." F2 = pause, F5 = power on again, Esc = quit. A game with a battery keeps its RAM in a .sav beside it." CR ;
CREATE COMMAND-FILE 1024 ALLOT
: COMMAND-PLAY ( -- )
 NEXT-ARG 2DUP S" --help" COMPARE 0= IF 2DROP USAGE EXIT THEN
 FALSE GRAY ! 2DUP S" --gray" COMPARE 0= IF 2DROP TRUE GRAY ! NEXT-ARG THEN
 DUP 1 1001 WITHIN 0= IF 2DROP BAD-SETTING THROW THEN OVER C@ [CHAR] - = IF 2DROP BAD-SETTING THROW THEN
 NEXT-ARG NIP IF 2DROP BAD-SETTING THROW THEN
 TUCK COMMAND-FILE SWAP MOVE COMMAND-FILE SWAP GB-PLAY ;
: PLAY-ARGUMENT ( -- ) ['] COMMAND-PLAY CATCH ?DUP IF ." Game Boy: " ERROR-TEXT CR QUIT THEN ;
\ As a library: no argument, or -e first.
: PLAY-START ( -- ) 1 ARG DUP 0= IF 2DROP EXIT THEN S" -e" COMPARE 0= IF EXIT THEN PLAY-ARGUMENT BYE ;
PREVIOUS PREVIOUS PREVIOUS PREVIOUS PREVIOUS DEFINITIONS
BASE !
\ A script that loads play.fs for its words, with arguments of its own, defines NO-PLAY-START first
[UNDEFINED] NO-PLAY-START [IF] ALSO GB ' PLAY-START PREVIOUS EXECUTE [THEN]
