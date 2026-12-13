\ Runs single instructions for public.py and prints every memory access, then the registers.
INCLUDE emu/sm83/sm83.fs
ALSO SM83 DEFINITIONS DECIMAL
\ All memory is I/O that behaves like RAM, so that each access is seen: r address byte M, w address byte M,
\ where M counts the M-cycles of the instruction from 0, the opcode fetch.
: LOG-READ ( address -- byte ) DUP RAM + C@ ." r " OVER . DUP . IO-CYCLE @ 4 / . NIP ;
: LOG-WRITE ( byte address -- ) 2DUP RAM + C! ." w " . . IO-CYCLE @ 4 / . ;
: LOG-MODE ( -- ) 0 256 MAP-IO ['] LOG-READ IO-READ-XT ! ['] LOG-WRITE IO-WRITE-XT ! ;
LOG-MODE
: REGS ( pc sp a f b c d e h l ime -- )
 IME ! R.HL C! R.HL 1+ C! R.DE C! R.DE 1+ C! R.BC C! R.BC 1+ C! R.F ! R.A ! R.SP ! R.PC !
 0 CYCLES ! 0 EI-STATE ! 0 HALTED ! 0 HALT-BUG ! 0 LOCKED ! 0 R.IE ! 0 R.IF ! ;
: M ( byte address ... count -- ) 0 ?DO RAM + C! LOOP ;
: GO ( -- ) \ one instruction, then the registers
 1 RUN ." = " R.PC @ . R.SP @ . R.A @ . R.F @ . R.BC 1+ C@ . R.BC C@ . R.DE 1+ C@ . R.DE C@ .
 R.HL 1+ C@ . R.HL C@ . IME @ . EI-STATE @ 0<> 1 AND . CYCLES @ 4 / . ;
: M? ( address ... count -- ) 0 ?DO RAM + C@ . LOOP DEPTH . CR ;
