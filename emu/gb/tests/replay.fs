\ For compare_gb.py: a program of 32 KiB, then one frame after the other. Each prints the values read from VRAM,
\ OAM and page FF (HRAM and the registers), then = and the state; the file gets the picture, and at the end the
\ memory from $8000.
INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB DEFINITIONS DECIMAL
VARIABLE OUT
: OUT-OPEN ( c-addr u -- ) W/O BIN CREATE-FILE THROW OUT ! ;
: OUT-CLOSE ( -- ) OUT @ CLOSE-FILE THROW ;
: PUT ( c-addr u -- ) OUT @ WRITE-FILE THROW ;
: LOGGED@ ( address -- byte ) DUP IO@ SWAP DUP $FE00 < 0= SWAP $8000 $A000 WITHIN OR IF DUP . THEN ;
: PROGRAM ( c-addr u -- ) LOAD-GAME GB-POWER-ON ['] LOGGED@ IO-READ-XT ! ;
: STEP ( keys -- )
 KEYS! ['] FRAME CATCH ?DUP IF ." stopped at " R.PC @ . CR THROW THEN
 ." = " CYCLES @ . AF@ . R.BC @ . R.DE @ . R.HL @ . R.SP @ . R.PC @ . IME @ . HALTED @ . R.IF @ . R.IE @ .
 LY @ . MODE @ . LYC-FLAG @ 1 AND . STAT-LINE @ 1 AND . CYCLES @ TIMA@ . CYCLES @ SYS . CYCLES @ SB@ . SC @ .
 LINE @ . LINE-T @ . EI-STATE @ . CR PIXELS WIDTH HEIGHT * PUT ;
: MEM ( -- ) RAM $8000 + 32768 PUT ;
