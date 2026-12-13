\ Run from the repository root: sigma emu/sm83/tests/run.fs   Exit code 1 when a check fails.
\ What the public data of single instructions does not cover: interrupts, EI, HALT and its bug, the run loop.
\ The expected values are worked out by hand in the comments. Times are T-states; an M-cycle is 4.
INCLUDE emu/sm83/sm83.fs
ALSO SM83 DEFINITIONS DECIMAL
VARIABLE CHECKS VARIABLE FAILURES
: CHECK ( actual expected c-addr u -- )
 2SWAP 2DUP = IF 2DROP 2DROP ELSE 2SWAP ." FAIL " TYPE ."  expected " . ." actual " . CR 1 FAILURES +! THEN 1 CHECKS +! ;
: FRESH ( -- ) \ NOPs everywhere, PC 8000, SP 9000, IME 1, IE 1 (V-blank), nothing requested
 BUS-RESET RAM 65536 ERASE POWER-ON $8000 R.PC ! $9000 R.SP ! 0 AF! 1 IME ! 1 R.IE ! STOP-UPDATE ;
: POKE ( byte address -- ) RAM + C! ;
: PEEK16 ( address -- n ) DUP RAM + C@ SWAP 1+ RAM + C@ 8 LSHIFT OR ;
: REQUEST ( bits -- ) R.IF @ OR R.IF ! STOP-UPDATE ;

: TEST-INT ( -- )
 \ 2 NOPs to 8; the request then: 20 T-states to 28, PC 40. NOPs to 100: 18 of them, PC 52.
 FRESH 8 RUN 1 REQUEST 100 RUN
 CYCLES @ 100 S" int cycles" CHECK R.PC @ $52 S" int PC" CHECK R.SP @ $8FFE S" int SP" CHECK
 $8FFE PEEK16 $8002 S" int return" CHECK IME @ 0 S" int IME" CHECK R.IF @ 0 S" int IF" CHECK
 \ IE 0: the request waits in IF
 FRESH 0 R.IE ! 1 REQUEST 40 RUN R.PC @ $800A S" masked PC" CHECK R.IF @ 1 S" masked IF" CHECK
 \ The lowest bit first: IF 1F, IE 1C gives timer (bit 2), vector 50; IF keeps the others
 FRESH $1C R.IE ! $1F REQUEST 20 RUN R.PC @ $50 S" priority PC" CHECK R.IF @ $1B S" priority IF" CHECK
 \ RETI to 1234 (16) enables at once: the interrupt follows, 20 more to 36
 FRESH 0 IME ! $D9 $8000 POKE $8FFE R.SP ! $34 $8FFE POKE $12 $8FFF POKE 1 REQUEST 36 RUN
 CYCLES @ 36 S" RETI cycles" CHECK R.PC @ $40 S" RETI PC" CHECK $8FFE PEEK16 $1234 S" RETI return" CHECK ;
: TEST-EI ( -- )
 \ EI (4) with a request: the NOP after it runs first, to 8; the interrupt to 28
 FRESH 0 IME ! $FB $8000 POKE 1 REQUEST 28 RUN
 CYCLES @ 28 S" EI cycles" CHECK R.PC @ $40 S" EI PC" CHECK $8FFE PEEK16 $8002 S" EI return" CHECK
 \ EI DI: no interrupt; NOPs to 40, PC 800A
 FRESH 0 IME ! $FB $8000 POKE $F3 $8001 POKE 1 REQUEST 40 RUN
 R.PC @ $800A S" EI DI PC" CHECK R.SP @ $9000 S" EI DI SP" CHECK IME @ 0 S" EI DI IME" CHECK
 \ EI EI: IME is set after the second EI, which the first one delays; the interrupt returns to 8002
 FRESH 0 IME ! $FB $8000 POKE $FB $8001 POKE 1 REQUEST 28 RUN
 R.PC @ $40 S" EI EI PC" CHECK $8FFE PEEK16 $8002 S" EI EI return" CHECK
 \ EI with IME already 1 delays nothing: a request at 4, after the EI, is taken at once, to 24
 FRESH $FB $8000 POKE 4 RUN 1 REQUEST 24 RUN R.PC @ $40 S" EI on PC" CHECK $8FFE PEEK16 $8001 S" EI on return" CHECK ;
: TEST-HALT ( -- )
 \ HALT (4), then nothing until 40
 FRESH $76 $8000 POKE 40 RUN
 CYCLES @ 40 S" halt cycles" CHECK R.PC @ $8001 S" halt PC" CHECK HALTED @ 1 S" halted" CHECK
 \ A request at 40: one M-cycle to leave HALT, 20 for the interrupt, to 64; NOPs to 100: 9, PC 49
 1 REQUEST 100 RUN
 R.PC @ $49 S" halt int PC" CHECK $8FFE PEEK16 $8001 S" halt int return" CHECK HALTED @ 0 S" halt left" CHECK
 \ IME 0: the request ends HALT at 40 without an interrupt; NOPs to 48, PC 8003. IF stays.
 FRESH 0 IME ! $76 $8000 POKE 40 RUN 1 REQUEST 48 RUN
 R.PC @ $8003 S" halt di PC" CHECK R.SP @ $9000 S" halt di SP" CHECK R.IF @ 1 S" halt di IF" CHECK
 \ The bug: IME 0 and a request already there. INC A after HALT runs twice: A 2, PC 8002, at 12.
 FRESH 0 IME ! $76 $8000 POKE $3C $8001 POKE 1 REQUEST 12 RUN
 CYCLES @ 12 S" bug cycles" CHECK R.A @ 2 S" bug A" CHECK R.PC @ $8002 S" bug PC" CHECK HALTED @ 0 S" bug not halted" CHECK
 \ EI HALT with a request: the interrupt at 8 to 28, returning to the HALT at 8001
 FRESH 0 IME ! $FB $8000 POKE $76 $8001 POKE 1 REQUEST 28 RUN
 R.PC @ $40 S" EI HALT PC" CHECK $8FFE PEEK16 $8001 S" EI HALT return" CHECK HALTED @ 0 S" EI HALT not halted" CHECK ;

\ IE at FFFF for the next test; the rest of the page is RAM
: IE-READ ( address -- byte ) DUP $FFFF = IF DROP R.IE @ ELSE RAM + C@ THEN ;
: IE-WRITE ( byte address -- ) DUP $FFFF = IF DROP R.IE ! STOP-UPDATE ELSE RAM + C! THEN ;
: IE-PAGE ( -- ) 255 1 MAP-IO ['] IE-READ IO-READ-XT ! ['] IE-WRITE IO-WRITE-XT ! ;
: TEST-IE-PUSH ( -- )
 \ SP 0: the high byte of PC (80) goes to IE, which leaves no interrupt: PC 0, IF stays 1
 FRESH IE-PAGE 0 R.SP ! 1 REQUEST 20 RUN
 R.PC @ 0 S" ie push PC" CHECK R.IE @ $80 S" ie push IE" CHECK R.IF @ 1 S" ie push IF" CHECK R.SP @ $FFFE S" ie push SP" CHECK
 \ SP 1: the low byte (00) goes to IE, too late to change anything: PC 40, IF 0
 FRESH IE-PAGE 1 R.SP ! 1 REQUEST 20 RUN
 R.PC @ $40 S" ie low PC" CHECK R.IE @ 0 S" ie low IE" CHECK R.IF @ 0 S" ie low IF" CHECK ;
: TEST-LOCK ( -- )
 \ D3 does not exist: the CPU stops, and no interrupt wakes it
 FRESH $D3 $8000 POKE 100 RUN CYCLES @ 100 S" lock cycles" CHECK R.PC @ $8001 S" lock PC" CHECK
 1 REQUEST 200 RUN R.PC @ $8001 S" lock stays" CHECK R.SP @ $9000 S" lock SP" CHECK ;
: TEST-POWER ( -- ) \ the registers of the DMG after its boot ROM
 POWER-ON AF@ $01B0 S" AF" CHECK R.BC @ $0013 S" BC" CHECK R.DE @ $00D8 S" DE" CHECK R.HL @ $014D S" HL" CHECK
 R.SP @ $FFFE S" SP" CHECK R.PC @ $0100 S" PC" CHECK ;

TEST-INT TEST-EI TEST-HALT TEST-IE-PUSH TEST-LOCK TEST-POWER
CHECKS @ . ." checks, " FAILURES @ . ." failures" CR
FAILURES @ [IF] -4599 THROW [THEN] BYE
