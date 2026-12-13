\ The speed of the machine without a window or sound device: sigma emu/gb/bench/speed.fs FILE   (.gb, .gbc or .zip)
\ Runs 300 frames to get past the start (START and A held now and then, as in tests/try.fs), then times 600 more
\ (about 10 seconds of a real machine) with the sound computed, and prints the time a frame took. A real frame
\ lasts 16.74 ms (70224 T-states at 4194304 Hz).
INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB DEFINITIONS DECIMAL
: BUTTONS ( frame -- ) 120 /MOD SWAP 6 < IF 1 AND IF 16 ELSE 128 THEN ELSE DROP 0 THEN KEYS! ;
: RUN-SOME ( from to -- ) SWAP ?DO I BUTTONS FRAME SAMPLES-TAKEN LOOP ;
: SPEED ( c-addr u -- )
 LOAD-GAME GAME-START 0 300 RUN-SOME UTIME DROP 300 900 RUN-SOME UTIME DROP SWAP - { us }
 ." 600 frames: " us 1000 / . ." ms, " us 600 / 10 / 100 /MOD 0 .R [CHAR] . EMIT 0 <# # # #> TYPE ."  ms a frame" CR ;
: MAIN ( -- )
 NEXT-ARG DUP 0= IF 2DROP ." sigma emu/gb/bench/speed.fs FILE" CR EXIT THEN
 ['] SPEED CATCH ?DUP IF ." stopped: error " . CR THEN ;
MAIN BYE
