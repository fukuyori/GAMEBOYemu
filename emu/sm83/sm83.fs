\ SM83, the CPU of the Game Boy. Run from the repository root.
\ INCLUDE emu/sm83/sm83.fs loads the words into the vocabulary SM83.
BASE @ DECIMAL
VOCABULARY SM83
ALSO SM83 DEFINITIONS
INCLUDE emu/6502/bus.fs
INCLUDE emu/sm83/cpu.fs
PREVIOUS DEFINITIONS
BASE !
