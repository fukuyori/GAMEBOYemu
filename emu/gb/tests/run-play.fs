\ The player (play.fs) with a scripted clock, keyboard, window, gamepads and sound device. Run from the repository root:
\ sigma emu/gb/tests/run-play.fs   Exit code 1 when a check fails. No window is opened. It writes files gb-test.*
\ here and deletes them.
\ The command line of play.fs reads its arguments from T-ARGV here.
CREATE T-ARGV 4 2* CELLS ALLOT VARIABLE T-ARGC VARIABLE T-ARG#
: NEXT-ARG ( -- c-addr u ) T-ARG# @ T-ARGC @ < IF T-ARGV T-ARG# @ 2* CELLS + 2@ 1 T-ARG# +! ELSE 0 0 THEN ;
: NO-PLAY-START ;
INCLUDE emu/gb/play.fs
ALSO AUDIO ALSO EXTENSION ALSO GRAPHICS ALSO SM83 ALSO GB DEFINITIONS DECIMAL
VARIABLE CHECKS VARIABLE FAILURES
: CHECK ( actual expected c-addr u -- )
 2SWAP 2DUP = IF 2DROP 2DROP ELSE 2SWAP ." FAIL " TYPE ."  expected " . ." actual " . CR 1 FAILURES +! THEN 1 CHECKS +! ;
: NEAR ( actual expected within c-addr u -- ) 2>R >R 2DUP - ABS R> > IF 2R> CHECK ELSE 2DROP TRUE TRUE 2R> CHECK THEN ;

\ ---- The scripted host. One poll of the keys is one frame, and costs T-STEP us.
VARIABLE T-US VARIABLE T-STEP VARIABLE T-POLLS VARIABLE T-END VARIABLE T-CLOSES VARIABLE T-CLOSE-AT
VARIABLE T-OPENS VARIABLE T-SHUTS VARIABLE T-SHOWS VARIABLE T-FOCUS VARIABLE T-PADS VARIABLE T-ERROR VARIABLE T-CHAR
CREATE T-EVENTS 8 2* CELLS ALLOT VARIABLE T-EVENTS# \ poll and key
CREATE T-SCAN 256 ALLOT CREATE T-PAD 5 CELLS ALLOT VARIABLE T-GIVEN VARIABLE T-SCANS VARIABLE T-JUMP VARIABLE T-JUMP-AT VARIABLE T-JUMPING
: EVENT ( key poll -- ) T-EVENTS T-EVENTS# @ 2* CELLS + 2! 1 T-EVENTS# +! ;
: S-NOW ( -- us ) T-US @ ;
: S-WAIT ( ms -- ) 1000 * T-US +! T-JUMPING @ IF FALSE T-JUMPING ! T-JUMP @ T-US +! THEN ; \ the clock is set while waiting
: S-KEY ( -- key | -1 )
 T-GIVEN @ IF FALSE T-GIVEN ! -1 EXIT THEN 1 T-POLLS +! T-STEP @ T-US +! T-POLLS @ T-JUMP-AT @ = T-JUMPING !
 T-POLLS @ T-END @ = IF TRUE T-GIVEN ! 27 EXIT THEN
 T-EVENTS# @ 0 ?DO T-EVENTS I 2* CELLS + 2@ T-POLLS @ = IF TRUE T-GIVEN ! UNLOOP EXIT THEN DROP LOOP -1 ;
: S-HELD? ( key -- flag ) T-CHAR @ = ;
: S-SCANS? ( -- flag ) T-SCANS @ ;
: S-SCAN? ( scancode -- flag ) DUP 256 U< IF T-SCAN + C@ 0<> ELSE DROP FALSE THEN ;
: S-SHOW ( -- ) 1 T-SHOWS +! T-ERROR @ T-SHOWS @ 5 = AND THROW ;
: S-PAD ( n -- x y hat buttons standard? ) DROP 5 0 DO T-PAD I CELLS + @ LOOP ;
: S-FOCUS? T-FOCUS @ ; : S-CLOSES T-CLOSE-AT @ DUP IF T-POLLS @ > 0= THEN T-CLOSES @ + ;
: S-OPEN 1 T-OPENS +! ; : S-SHUT 1 T-SHUTS +! ; : S-PADS T-PADS @ ;
' S-NOW IS HOST-NOW ' S-WAIT IS HOST-WAIT ' S-KEY IS HOST-KEY ' S-HELD? IS HOST-HELD? ' S-SCAN? IS HOST-SCAN? ' S-SCANS? IS HOST-SCANS?
' S-FOCUS? IS HOST-FOCUS? ' S-CLOSES IS HOST-CLOSES ' S-OPEN IS HOST-OPEN ' S-SHOW IS HOST-SHOW ' S-SHUT IS HOST-CLOSE
' S-PADS IS HOST-PADS ' S-PAD IS HOST-PAD
\ The sound device plays T-RATE stereo frames a second of the scripted clock, from T-ASLEEP us after it was opened.
\ It holds 8192; when it runs empty it waits for more.
VARIABLE T-RATE VARIABLE T-ASLEEP VARIABLE D-OPEN VARIABLE D-OPENS VARIABLE D-IN VARIABLE D-START VARIABLE D-HIGH VARIABLE D-LOW
VARIABLE D-ERROR VARIABLE D-STUCK VARIABLE D-BASE VARIABLE D-LOUD VARIABLE D-SIDES \ a sample other than 0 was sent; the sides that differed
: PLAYED ( -- n ) T-US @ D-START @ - 0 MAX T-RATE @ 1000000 */ D-BASE @ + ;
: S-SOUND-QUEUED ( -- n ) \ empty: it waits for more from now
 PLAYED D-IN @ < 0= IF D-IN @ D-BASE ! T-US @ D-START @ MAX D-START ! THEN D-IN @ PLAYED - ;
: S-SOUND-WRITE ( c-addr n -- written )
 2DUP 0 ?DO DUP I 4 * + DUP W@ SWAP 2 + W@ 2DUP OR IF TRUE D-LOUD ! THEN <> IF TRUE D-SIDES ! THEN LOOP DROP
 NIP 8192 S-SOUND-QUEUED - MIN DUP D-IN +! S-SOUND-QUEUED DUP D-HIGH @ MAX D-HIGH ! D-LOW @ MIN D-LOW ! ;
: S-SOUND-OPEN ( -- ) D-ERROR @ THROW D-OPEN @ IF -528 THROW THEN TRUE D-OPEN ! 1 D-OPENS +! 0 D-IN ! 0 D-BASE !
 T-US @ T-ASLEEP @ + D-START ! 0 D-HIGH ! 99999 D-LOW ! FALSE D-LOUD ! FALSE D-SIDES ! ;
: S-SOUND-CLOSE ( -- ) D-STUCK @ IF -1 D-STUCK +! -528 THROW THEN FALSE D-OPEN ! ; \ fails D-STUCK times
' S-SOUND-OPEN IS HOST-SOUND-OPEN ' S-SOUND-CLOSE IS HOST-SOUND-CLOSE ' S-SOUND-QUEUED IS HOST-SOUND-QUEUED
' S-SOUND-WRITE IS HOST-SOUND-WRITE
: SCRIPT ( frames -- ) \ Esc after so many
 1+ T-END ! 5000000000 T-US ! 3000 T-STEP ! 0 T-POLLS ! 7 T-CLOSES ! 0 T-CLOSE-AT ! 0 T-OPENS ! 0 T-SHUTS ! 0 T-SHOWS !
 TRUE T-FOCUS ! TRUE T-SCANS ! 0 T-JUMP-AT ! 0 T-JUMP ! FALSE T-JUMPING ! 0 T-PADS ! 0 T-ERROR ! 0 T-CHAR ! 0 T-EVENTS# !
 T-SCAN 256 ERASE T-PAD 5 CELLS ERASE FALSE T-GIVEN ! 48000 T-RATE ! 0 T-ASLEEP ! 0 D-ERROR ! 0 D-OPENS ! TRUE TO SOUND-ON ;
: USED ( -- us ) T-US @ 5000000000 - ;

\ ---- The test game (ROM + RAM + battery, 8 KiB RAM). It sounds channel 1 on the left only, writes $42 to $A000
\ (the battery RAM) and to $C000, counts its frames at $C001 by waiting for LY 144, and holds the keys it reads.
CREATE GAME 32768 ALLOT VARIABLE GAME-AT
: B, ( byte -- ) GAME GAME-AT @ + C! 1 GAME-AT +! ;
: REG, ( byte register -- ) $3E B, SWAP B, $E0 B, B, ; \ LD A,byte  LDH (register),A
: GAME-MAKE ( -- )
 GAME 32768 0 FILL $147 GAME-AT ! $09 B, 0 B, $02 B, \ ROM+RAM+BATTERY, 32 KiB, 8 KiB
 $100 GAME-AT ! $C3 B, $50 B, $01 B, \ JP $150
 $150 GAME-AT ! $80 $26 REG, $77 $24 REG, $10 $25 REG, $80 $11 REG, $F0 $12 REG, $00 $13 REG, $87 $14 REG,
 $3E B, $42 B, $EA B, $00 B, $A0 B, $EA B, $00 B, $C0 B, \ LD ($A000),A  LD ($C000),A
 GAME-AT @ \ the loop: wait for LY 144, count, wait for LY 0
 $F0 B, $44 B, $FE B, 144 B, $20 B, $FA B, \ LDH A,(LY)  CP 144  JR NZ,-6
 $FA B, $01 B, $C0 B, $3C B, $EA B, $01 B, $C0 B, \ LD A,($C001)  INC A  LD ($C001),A
 $F0 B, $44 B, $FE B, 0 B, $20 B, $FA B, \ wait for LY 0
 $C3 B, DUP 255 AND B, 8 RSHIFT B, ; \ JP the loop
GAME-MAKE
: FILE! ( c-addr u size -- ) >R W/O BIN CREATE-FILE THROW GAME R@ 2 PICK WRITE-FILE THROW CLOSE-FILE THROW R> DROP ;
VARIABLE ZIP
: ZIP-NEW ( -- ) S" gb-test.zip" ZIP-CREATE THROW ZIP ! ;
: ZIP+ ( c-addr u size -- ) GAME SWAP 2SWAP ZIP @ ZIP-ADD THROW ;
: ZIP-DONE ( -- ) ZIP @ ZIP-CLOSE THROW ;
: TRY-PLAY ( frames c-addr u -- error ) ROT SCRIPT ['] GB-PLAY CATCH DUP IF NIP NIP THEN ;
: MARKED ( -- byte ) RAM $C000 + C@ ;
: FRAMES-COUNTED ( -- n ) RAM $C001 + C@ ;
: GAME-LOAD ( -- ) S" gb-test.gb" 32768 FILE! S" gb-test.sav" DELETE-FILE DROP S" gb-test.gb" LOAD-GAME ;

\ ---- The keys and the pads (KEYS: bit 0 right, 1 left, 2 up, 3 down, 4 A, 5 B, 6 select, 7 start)
: SCAN-BUTTONS ( scancode -- keys ) T-SCAN 256 ERASE 1 SWAP T-SCAN + C! BUTTONS-READ T-SCAN 256 ERASE KEYS @ ;
: CHAR-BUTTONS ( char -- keys ) FALSE T-SCANS ! T-CHAR ! BUTTONS-READ TRUE T-SCANS ! 0 T-CHAR ! KEYS @ ;
: PAD! ( x y hat buttons standard? -- ) 5 0 DO T-PAD 4 I - CELLS + ! LOOP ;
: ONE ( x y hat buttons standard? -- keys ) 1 T-PADS ! PAD! BUTTONS-READ KEYS @ ;
: TEST-KEYS ( -- )
 0 SCRIPT GAME-LOAD GAME-START AXES-SEEN 2 ERASE
 SC-RIGHT SCAN-BUTTONS 1 S" right" CHECK SC-LEFT SCAN-BUTTONS 2 S" left" CHECK SC-UP SCAN-BUTTONS 4 S" up" CHECK
 SC-DOWN SCAN-BUTTONS 8 S" down" CHECK SC-X SCAN-BUTTONS 16 S" X: A" CHECK SC-Z SCAN-BUTTONS 32 S" Z: B" CHECK
 SC-RSHIFT SCAN-BUTTONS 64 S" right Shift: select" CHECK SC-RETURN SCAN-BUTTONS 128 S" Enter: start" CHECK
 SC-LSHIFT SCAN-BUTTONS 0 S" left Shift: nothing" CHECK SC-A SCAN-BUTTONS 0 S" A key: nothing" CHECK
 [CHAR] x T-CHAR ! SC-Z SCAN-BUTTONS 32 S" in a window the place counts, not the character" CHECK 0 T-CHAR !
 K-RIGHT CHAR-BUTTONS 1 S" right as a character" CHECK K-UP CHAR-BUTTONS 4 S" up as a character" CHECK
 [CHAR] x CHAR-BUTTONS 16 S" x" CHECK [CHAR] X CHAR-BUTTONS 16 S" X with Shift" CHECK [CHAR] z CHAR-BUTTONS 32 S" z" CHECK
 13 CHAR-BUTTONS 128 S" Enter as a character" CHECK
 0 0 0 2 TRUE ONE 16 S" east: A" CHECK 0 0 0 8 TRUE ONE 16 S" north: A" CHECK
 0 0 0 1 TRUE ONE 32 S" south: B" CHECK 0 0 0 4 TRUE ONE 32 S" west: B" CHECK
 0 0 0 $10 TRUE ONE 64 S" back: select" CHECK 0 0 0 $40 TRUE ONE 128 S" start" CHECK 0 0 0 $20 TRUE ONE 0 S" guide: nothing" CHECK
 0 0 0 $800 TRUE ONE 4 S" cross up" CHECK 0 0 0 $1000 TRUE ONE 8 S" cross down" CHECK
 0 0 0 $2000 TRUE ONE 2 S" cross left" CHECK 0 0 0 $4000 TRUE ONE 1 S" cross right" CHECK
 0 0 0 $1800 TRUE ONE 0 S" cross up and down" CHECK
 20000 -20000 0 0 TRUE ONE 5 S" stick right and up" CHECK 16000 0 0 0 TRUE ONE 0 S" stick near the middle" CHECK
 0 0 1 0 FALSE ONE 4 S" hat up" CHECK 0 0 2 0 FALSE ONE 1 S" hat right" CHECK 0 0 10 0 FALSE ONE 0 S" hat both sides" CHECK
 0 0 0 1 FALSE ONE 32 S" unknown 0: B" CHECK 0 0 0 8 FALSE ONE 32 S" unknown 3: B" CHECK
 0 0 0 2 FALSE ONE 16 S" unknown 1: A" CHECK 0 0 0 4 FALSE ONE 16 S" unknown 2: A" CHECK
 0 0 0 $100 FALSE ONE 64 S" unknown 8: select" CHECK 0 0 0 $400 FALSE ONE 64 S" unknown 10: select" CHECK
 0 0 0 $200 FALSE ONE 128 S" unknown 9: start" CHECK 0 0 0 $800 FALSE ONE 128 S" unknown 11: start" CHECK
 0 0 0 $10 FALSE ONE 0 S" unknown 4: nothing" CHECK
 AXES-SEEN 2 ERASE -32768 -32768 0 0 FALSE ONE 0 S" untouched unknown pad" CHECK
 0 0 0 0 FALSE ONE DROP -32768 0 0 0 FALSE ONE 2 S" touched" CHECK
 0 0 0 2 TRUE PAD! SC-Z T-SCAN + 1 SWAP C! BUTTONS-READ KEYS @ 48 S" keys and pad together" CHECK
 FALSE T-FOCUS ! BUTTONS-READ KEYS @ 0 S" no focus" CHECK TRUE T-FOCUS ! T-SCAN 256 ERASE 0 T-PADS ! 0 KEYS! ;

\ ---- Files
: SAVE-BYTE ( -- byte ) S" gb-test.sav" R/O BIN OPEN-FILE THROW >R PAD 1 R@ READ-FILE THROW DROP R> CLOSE-FILE THROW PAD C@ ;
: SAVE-SIZE? ( -- n ) S" gb-test.sav" R/O BIN OPEN-FILE THROW DUP FILE-SIZE THROW D>S SWAP CLOSE-FILE THROW ;
: TEST-FILES ( -- )
 S" gb-test.sav" DELETE-FILE DROP
 S" gb-test.gb" 32768 FILE! 10 S" gb-test.gb" TRY-PLAY 0 S" .gb" CHECK MARKED $42 S" .gb: it ran" CHECK
 SAVE-SIZE? 8192 S" game.sav written at the end" CHECK SAVE-BYTE $42 S" its first byte" CHECK
 0 CART-RAM @ C! S" gb-test.gb" LOAD-GAME CART-RAM @ C@ $42 S" read again with the game" CHECK
 S" gb-test.sav" DELETE-FILE THROW
 $80 GAME $143 + C! S" gb-test.gbc" 32768 FILE! 10 S" gb-test.gbc" TRY-PLAY 0 S" .gbc for both" CHECK
 $C0 GAME $143 + C! S" gb-test.gbc" 32768 FILE! 10 S" gb-test.gbc" TRY-PLAY COLOR-ONLY S" .gbc for the Color only" CHECK
 0 GAME $143 + C!
 ZIP-NEW S" notes.txt" 10 ZIP+ S" d/._game.gb" 100 ZIP+ S" d/GAME.GB" 32768 ZIP+ ZIP-DONE
 0 RAM $C000 + C! 10 S" gb-test.zip" TRY-PLAY 0 S" zip" CHECK MARKED $42 S" zip: it ran" CHECK
 ZIP-NEW S" a.gb" 32768 ZIP+ S" b.gbc" 32768 ZIP+ ZIP-DONE 10 S" gb-test.zip" TRY-PLAY NOT-ONE-GAME S" zip with two" CHECK
 S" gb-test.txt" 32768 FILE! 10 S" gb-test.txt" TRY-PLAY NOT-A-GAME S" other file" CHECK
 S" gb-test.sav" 5 FILE! 10 S" gb-test.gb" TRY-PLAY BAD-SAVE S" a save of another size" CHECK
 SAVE-SIZE? 5 S" it stays as it was" CHECK
 S" gb-test.sav" DELETE-FILE THROW S" gb-test.gb" DELETE-FILE THROW S" gb-test.gbc" DELETE-FILE THROW
 S" gb-test.zip" DELETE-FILE THROW S" gb-test.txt" DELETE-FILE THROW ;

\ ---- Running: time, sound, the buttons, the end
: GO ( frames -- ) SCRIPT GAME-START PLAY-RUN ;
16742 CONSTANT FRAME-TIME \ us
: SENT ( frames -- samples ) FRAME-CYCLES * 48000 SECOND */ 2400 + ;
: TEST-SOUND ( -- )
 GAME-LOAD 500 GO FRAMES-RUN @ 500 S" frames" CHECK FRAMES-COUNTED 500 255 AND 2 S" the game's frames" NEAR
 USED 500 FRAME-TIME * 15000 S" time of a real DMG" NEAR
 SOUND-GAPS @ 0 S" no gap" CHECK SOUND-LOST @ 0 S" nothing lost" CHECK D-LOW @ 1000 > TRUE S" never near empty" CHECK
 D-HIGH @ 4000 < TRUE S" never too much" CHECK D-OPENS @ 1 S" opened" CHECK D-OPEN @ FALSE S" closed" CHECK
 D-IN @ 500 SENT 200 S" samples sent" NEAR D-LOUD @ TRUE S" the tone was sent" CHECK D-SIDES @ TRUE S" left and right differ" CHECK
 T-OPENS @ 1 S" window opened" CHECK T-SHUTS @ 1 S" window closed" CHECK T-SHOWS @ 501 S" every frame shown" CHECK
 500 SCRIPT 47900 T-RATE ! GAME-START PLAY-RUN USED 500 FRAME-TIME * 48000 47900 */ 15000 S" the sound sets the speed" NEAR
 SOUND-GAPS @ 0 S" slow device: no gap" CHECK
 500 SCRIPT 48100 T-RATE ! GAME-START PLAY-RUN USED 500 FRAME-TIME * 48000 48100 */ 15000 S" fast device" NEAR
 SOUND-GAPS @ 0 S" fast device: no gap" CHECK
 100 SCRIPT 200000 T-ASLEEP ! GAME-START PLAY-RUN FRAMES-RUN @ 100 S" a device that starts late" CHECK SOUND-LOST @ 0 S" late: nothing lost" CHECK
 100 SCRIPT 50000000 T-ASLEEP ! GAME-START PLAY-RUN FRAMES-RUN @ 100 S" a device that does not start" CHECK
 USED 100 34000 3000 + * 150000 S" waits two frames at most" NEAR
 100 SCRIPT FALSE TO SOUND-ON GAME-START PLAY-RUN D-OPENS @ 0 S" silent" CHECK USED 100 FRAME-TIME * 5000 S" silent: the clock" NEAR
 100 SCRIPT 30000 T-STEP ! FALSE TO SOUND-ON GAME-START PLAY-RUN FRAMES-RUN @ 100 S" slow computer: all frames" CHECK
 USED 101 30000 * 3000 S" slow computer: no waiting" NEAR T-SHOWS @ 30 60 WITHIN TRUE S" slow computer: a third or more shown" CHECK
 100 SCRIPT 30000 T-STEP ! GAME-START PLAY-RUN FRAMES-RUN @ 100 S" slow computer with sound: all frames" CHECK
 USED 101 30000 * 100000 S" slow computer with sound: hardly any waiting" NEAR
 T-SHOWS @ 101 < TRUE S" slow computer with sound: frames left out" CHECK
 100 SCRIPT 50000000 T-ASLEEP ! -1000000 T-JUMP ! 30 T-JUMP-AT ! GAME-START PLAY-RUN
 USED 100 34000 3000 + * 1000000 - 150000 S" a clock set back does not make the waits longer" NEAR
 100 SCRIPT -524 D-ERROR ! GAME-START ['] PLAY-RUN CATCH 0 S" no sound device" CHECK FRAMES-RUN @ 100 S" no sound device: it runs" CHECK
 SOUND-ERROR @ -524 S" no sound device: why" CHECK USED 100 FRAME-TIME * 5000 S" no sound device: the clock" NEAR
 100 SCRIPT 1 D-STUCK ! GAME-START ['] PLAY-RUN CATCH -528 S" sound does not close" CHECK T-SHUTS @ 1 S" the window closes all the same" CHECK
 100 SCRIPT GAME-START ['] PLAY-RUN CATCH 0 S" the next run closes it" CHECK SOUND-ERROR @ 0 S" and opens its own" CHECK
 D-OPEN @ FALSE S" closed at last" CHECK S" gb-test.sav" DELETE-FILE DROP ;
: TEST-BUTTONS ( -- )
 GAME-LOAD 200 SCRIPT PAUSE-KEY 50 EVENT PAUSE-KEY 100 EVENT GAME-START PLAY-RUN FRAMES-RUN @ 150 S" no frames while paused" CHECK
 FRAMES-COUNTED 150 2 S" the game stopped too" NEAR SOUND-GAPS @ 0 S" a pause is no gap" CHECK PAUSED @ FALSE S" going on" CHECK
 100 SCRIPT POWER-KEY 60 EVENT GAME-START PLAY-RUN FRAMES-COUNTED 40 2 S" F5: power on again" NEAR
 MARKED $42 S" F5: the game ran again" CHECK
 100 SCRIPT SC-RETURN T-SCAN + 1 SWAP C! GAME-START PLAY-RUN KEYS @ 0 S" the keys let go at the end" CHECK
 S" gb-test.sav" DELETE-FILE DROP S" gb-test.gb" DELETE-FILE DROP ;
: TEST-END ( -- )
 GAME-LOAD 100 SCRIPT 10 T-CLOSE-AT ! GAME-START PLAY-RUN FRAMES-RUN @ 9 S" close button" CHECK T-SHUTS @ 1 S" close button closes" CHECK
 100 SCRIPT -77 T-ERROR ! GAME-START ['] PLAY-RUN CATCH -77 S" error" CHECK T-SHUTS @ 1 S" closed after an error" CHECK
 D-OPEN @ FALSE S" sound closed after an error" CHECK
 SCALE @ 0 SCALE ! ['] PLAY-RUN CATCH BAD-SETTING S" scale 0" CHECK 9 SCALE ! ['] PLAY-RUN CATCH BAD-SETTING S" scale 9" CHECK SCALE !
 S" gb-test.sav" DELETE-FILE DROP S" gb-test.gb" DELETE-FILE DROP ;

\ ---- The command line
: NO-ARGS ( -- ) 0 T-ARGC ! 0 T-ARG# ! ; : ARG+ ( c-addr u -- ) T-ARGV T-ARGC @ 2* CELLS + 2! 1 T-ARGC +! ;
: COMMAND-TRY ( frames -- error ) SCRIPT ['] COMMAND-PLAY CATCH ;
: TEST-COMMAND ( -- )
 S" gb-test.gb" 32768 FILE!
 NO-ARGS S" gb-test.gb" ARG+ 10 COMMAND-TRY 0 S" FILE" CHECK SHADE-RGB @ $9BBC0F S" greens" CHECK
 NO-ARGS S" --gray" ARG+ S" gb-test.gb" ARG+ 10 COMMAND-TRY 0 S" --gray FILE" CHECK SHADE-RGB @ $FFFFFF S" grays" CHECK
 SHADE-RGB 3 CELLS + @ 0 S" grays: black" CHECK
 NO-ARGS S" gb-test.gb" ARG+ 10 COMMAND-TRY 0 S" FILE again" CHECK SHADE-RGB @ $9BBC0F S" the grays do not stay" CHECK
 NO-ARGS S" --gray" ARG+ 10 COMMAND-TRY BAD-SETTING S" --gray without a file" CHECK
 NO-ARGS S" --gray" ARG+ S" --gray" ARG+ S" gb-test.gb" ARG+ 10 COMMAND-TRY BAD-SETTING S" --gray twice" CHECK
 NO-ARGS S" --grey" ARG+ S" gb-test.gb" ARG+ 10 COMMAND-TRY BAD-SETTING S" an unknown option" CHECK
 NO-ARGS S" gb-test.gb" ARG+ S" more" ARG+ 10 COMMAND-TRY BAD-SETTING S" two files" CHECK
 NO-ARGS 10 COMMAND-TRY BAD-SETTING S" nothing" CHECK
 S" gb-test.gb" DELETE-FILE THROW S" gb-test.sav" DELETE-FILE DROP ;
TEST-KEYS TEST-FILES TEST-SOUND TEST-BUTTONS TEST-END TEST-COMMAND
DEPTH 0 S" stack" CHECK
CHECKS @ . .( checks, ) FAILURES @ . .( failures) CR
:NONAME FAILURES @ IF -4599 THROW THEN ; EXECUTE
BYE
