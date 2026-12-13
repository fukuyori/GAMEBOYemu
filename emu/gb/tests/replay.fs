\ For compare_gb.py: a program of 32 KiB, then one frame after the other. Each prints the values read from VRAM,
\ OAM and page FF (HRAM and the registers), then = and the state; the file gets the picture and the samples of
\ the frame (their number, then left and right of each, before the filter: 4 bytes each, little-endian), and at
\ the end the memory from $8000.
INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB DEFINITIONS DECIMAL
VARIABLE OUT
: OUT-OPEN ( c-addr u -- ) W/O BIN CREATE-FILE THROW OUT ! ;
: OUT-CLOSE ( -- ) OUT @ CLOSE-FILE THROW ;
: PUT ( c-addr u -- ) OUT @ WRITE-FILE THROW ;
: PUT32 ( n -- ) PAD 4 0 DO 2DUP C! 1+ SWAP 8 RSHIFT SWAP LOOP 2DROP PAD 4 PUT ;
: SAMPLES-OUT ( -- ) SAMPLE# @ PUT32 SAMPLE# @ 0 ?DO RAW-L I CELLS + @ PUT32 RAW-R I CELLS + @ PUT32 LOOP SAMPLES-TAKEN ;
: LOGGED@ ( address -- byte ) DUP IO@ SWAP DUP $FE00 < 0= SWAP $8000 $A000 WITHIN OR IF DUP . THEN ;
: PROGRAM ( c-addr u -- ) LOAD-GAME GB-POWER-ON ['] LOGGED@ IO-READ-XT ! TRUE HEARD ! ; \ HEARD: the sound steps many at once, as in play
: STEP ( keys -- )
 KEYS! ['] FRAME CATCH ?DUP IF ." stopped at " R.PC @ . CR THROW THEN
 ." = " CYCLES @ . AF@ . R.BC @ . R.DE @ . R.HL @ . R.SP @ . R.PC @ . IME @ . HALTED @ . R.IF @ . R.IE @ .
 LY @ . MODE @ . LYC-FLAG @ 1 AND . STAT-LINE @ 1 AND . CYCLES @ TIMA@ . CYCLES @ SYS . CYCLES @ SB@ . SC @ .
 LINE @ . LINE-T @ . EI-STATE @ . CR PIXELS WIDTH HEIGHT * PUT SAMPLES-OUT ;
: MEM ( -- ) RAM $8000 + 32768 PUT ;
