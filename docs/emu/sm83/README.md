# SM83 (a CPU written in Forth)

The CPU of the Game Boy, inside its LR35902 chip. It has all instructions, with the CB prefix, the interrupts, HALT with its bug, and the opcodes that do not exist (they stop the CPU). It is written in Forth only, for [FORTH/Sigma](https://github.com/fukuyori/ForthSigma). [Japanese](README.ja.md)

Every memory access has its own time inside the instruction (an M-cycle), so that the machine can see when a register is read or written.

## Use

Load it from the repository root. The words go into the vocabulary `SM83`. Memory is the page table of `emu/6502/bus.fs`, copied from ForthSigma like the Z80 of SG-1000M3emu.

```forth
INCLUDE emu/sm83/sm83.fs
ALSO SM83
POWER-ON  0 R.PC !
$3E RAM C!  $2A RAM 1+ C!     \ at 0: LD A,$2A
CYCLES @ 1+ RUN               \ one instruction
R.A @ .                       \ 42
```

| Word | What it does |
|---|---|
| `POWER-ON` | The state that the DMG boot ROM leaves: AF $01B0, BC $0013, DE $00D8, HL $014D, SP $FFFE, PC $0100, IME 0, `CYCLES` 0 |
| `RUN ( cycle -- )` | Runs instructions and interrupts until `CYCLES` reaches the cycle. It does not stop inside an instruction |
| `CYCLES` | T-states (4,194,304 a second). One M-cycle is 4 |
| `R.A` `R.F` `R.BC` `R.DE` `R.HL` `R.SP` `R.PC` | Registers. The pairs are 16-bit values; F keeps only its high 4 bits (Z 128, N 64, H 32, C 16) |
| `AF@` `AF!` | AF as one value |
| `IME` `EI-STATE` | Interrupts enabled. `EI-STATE` is 1 after EI and 2 while the next instruction runs; IME is set at its end |
| `HALTED` `HALT-BUG` `LOCKED` | After HALT; the next opcode is read twice; stopped by an opcode that does not exist |
| `R.IE` `R.IF` | $FFFF and $FF0F. The machine keeps them here: after changing one, call `STOP-UPDATE` |
| `STOP-HOOK` | Deferred, called by STOP (opcode $10). It does nothing until the machine sets it |
| `INT-SYNC ( cycle -- )` | Deferred, called while an interrupt is taken, before the CPU chooses it: the machine brings its requests up to that cycle (the M-cycle of the high byte). It does nothing until the machine sets it |
| `MAP-RAM` `MAP-ROM` `MAP-IO` `IO-READ-XT` `IO-WRITE-XT` `IO-CYCLE` | Memory and memory-mapped I/O, as in the 6502 of ForthSigma. `IO-CYCLE` is the first T-state of the M-cycle of the access |

### Time

Each M-cycle adds 4 to `CYCLES` before its access, so `IO-CYCLE` = `CYCLES` − 4 at the access. The instruction's first M-cycle is its opcode fetch. Cycles without memory are counted where the data of SingleStepTests/sm83 have them: for example, CALL reads its two bytes, waits one M-cycle, then writes the high and the low byte of PC.

### Interrupts

`RUN` looks at the interrupts between instructions. When IME is 1 and `R.IE` AND `R.IF` has a bit among the low 5, the lowest one is taken: 5 M-cycles (two without memory, the high byte of PC, the low byte, one more), IME becomes 0, its bit of IF is cleared, and PC becomes $40, $48, $50, $58 or $60. The CPU chooses the interrupt after writing the high byte, from IE and IF as they are at the M-cycle of that write (it calls `INT-SYNC` with its first T-state), and clears its bit of IF then; a request after that waits for the next one. When the write went to IE and left no interrupt, PC becomes 0 and IF does not change (as in mooneye's `ie_push`).

EI sets IME after the next instruction. DI cancels that. EI when IME is already 1 delays nothing. RETI sets IME at once.

The machine requests an interrupt by setting a bit of `R.IF` and calling `STOP-UPDATE`. It should give `RUN` a limit at each time when its hardware may request one, so that the CPU sees the request in time.

### HALT

HALT with IME 1, or with nothing requested, waits until `R.IE` AND `R.IF` is not 0. With IME 1 the interrupt is taken at once, in the same 5 M-cycles as without HALT (the mooneye tests of HALT and of the PPU interrupts on the whole machine need this). With IME 0 the CPU goes on after the HALT. While waiting, `RUN` jumps to its limit in steps of an M-cycle.

When IME is 0 and an interrupt is already requested, the CPU does not halt, and the opcode after HALT is read twice (PC does not move the first time). Right after EI, HALT does not halt either: the interrupt is taken, and it returns to the HALT.

STOP calls `STOP-HOOK`; the rest of STOP belongs to the machine (stage 2). The opcodes D3, DB, DD, E3, E4, EB, EC, ED, F4, FC and FD stop the CPU for good: no interrupt wakes it.

## Tests

Run from the repository root.

- `sigma emu/sm83/tests/run.fs`: 56 checks of what the public data do not cover: interrupts, priority, EI and DI, RETI, HALT and its bug, EI before HALT, the write to IE during the push, the opcodes that do not exist, `POWER-ON`.
- `python3 emu/sm83/tests/public.py sigma FOLDER`: the data of [SingleStepTests/sm83](https://github.com/SingleStepTests/sm83) (MIT License, not in this repository; FOLDER is its `v1`). All 500 files, 500,000 cases are the same: registers, IME, EI, memory, the number of M-cycles, and each memory access with its M-cycle. Two exceptions, written in the script: for HALT and STOP the data count 3 M-cycles, which come from the instructions that follow in the emulator that made them, so the time is not compared there; after EI with IME already 1 the data mark EI as waiting, which has no effect, so that is not compared.
- `sigma emu/sm83/tests/testrom.fs FILE.gb [SECONDS]`: runs a test ROM on a small test machine (ROM with the banks of MBC1, RAM, the timer, the serial port, LY) and prints what the ROM reports. Blargg's ROMs pass on "Passed" (sent to the serial port or left at $A004); mooneye's pass when they end with LD B,B and B C D E H L = 3 5 8 13 21 34, and fail when all are $42. The ROMs are not in this repository; they come from [c-sp/game-boy-test-roms](https://github.com/c-sp/game-boy-test-roms) v7.0.
  - Passed, Blargg: `cpu_instrs` (all 11, and the one ROM with all), `instr_timing`, `mem_timing`, `mem_timing-2`.
  - Passed, mooneye `acceptance`: `ei_sequence`, `ei_timing`, `halt_ime1_timing`, `if_ie_registers`, `intr_timing`, `rapid_di_ei`, `reti_intr_timing`, `div_timing`, `pop_timing`, `instr/daa`, `interrupts/ie_push`.
  - Left for stage 2, which has the whole machine: Blargg's `halt_bug` and mooneye's `halt_ime0_ei`, `halt_ime0_nointr_timing`, `halt_ime1_timing2-GS`, `di_timing-GS` wait for interrupts of the PPU; the timing tests of mooneye for CALL, JP, RET, RETI, RST, PUSH, ADD SP and LD HL,SP use OAM DMA. The test machine has neither.
