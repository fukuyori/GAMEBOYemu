# Game Boy (DMG, a machine written in Forth)

The Game Boy of 1989 (DMG): memory, timer, serial port, joypad, OAM DMA, interrupts, the PPU and the APU (sound), around the SM83 CPU of [`emu/sm83`](../sm83/README.md). It is written in Forth only, for [FORTH/Sigma](https://github.com/fukuyori/ForthSigma). [Japanese](README.ja.md)

Stages 2 to 6 of [the plan](../../PLAN.md).

## Play

From the repository root:

```
sigma emu/gb/play.fs [--gray] game.gb
```

`game.gb` can be a `.gb`, a `.gbc` that runs on a DMG, or a `.zip` with one of them. The window is 640 × 576 (4 times the screen), in the greens of the DMG's screen; `--gray` shows grays instead.

| Key | Button |
|---|---|
| Arrows | The cross |
| X | A |
| Z | B |
| Enter | Start |
| Right Shift | Select |
| F2 | Pause (again: go on) |
| F5 | Power on again |
| Esc, or the window's close button | Quit |

The first gamepad works too (FORTH/Sigma 0.15.2 or later with SDL3, for example from Homebrew, on macOS): the cross, the hat or the left stick; on a gamepad of the standard layout A is the right or the upper button, B the lower or the left one, select back and start start (on others B is button 0 or 3, A 1 or 2, select 8 or 10, start 9 or 11). The sound is 48 kHz stereo, and its stream sets the speed; without a sound device the game keeps to the computer's clock. A game with a battery keeps its RAM in `game.sav` beside it, written every 300 frames when it changed and at the end (with the clock of MBC3).

`INCLUDE emu/gb/play.fs` only loads the words: `ALSO GB S" game.gb" GB-PLAY`.

## Use

Load it from the repository root. The words go into the vocabulary `GB`.

```forth
INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB
S" game.gb" LOAD-GAME GB-POWER-ON
FRAME FRAME                    \ two frames
PIXELS 160 * 80 + C@ .         \ the shade (0 white .. 3 black) of pixel 80 of line 1
```

| File | What it has |
|---|---|
| `emu/gb/gb.fs` | The machine: memory, timer, serial, joypad, OAM DMA, the I/O registers, the loop, the state after the boot ROM |
| `emu/gb/apu.fs` | The APU: the four channels, the frame sequencer, the power of NR52, wave RAM, the samples and the high-pass filter |
| `emu/gb/ppu.fs` | The PPU: modes, LY and LYC, the STAT line, the OAM scan, the length of mode 3, VRAM and OAM locks, the picture |
| `emu/gb/play.fs` | Playing in a window: colours, keys, the gamepad, the sound stream, the speed, the save, the command line. The host's words are deferred (`HOST-*`) for the tests |
| `emu/gb/cartridge.fs` | The cartridges: no mapper, MBC1 (and the MBC1M multicart), MBC2, MBC3 with its clock (and MBC30), MBC5; `LOAD-GAME` and `game.sav` |

| Word | What it does |
|---|---|
| `LOAD-GAME ( c-addr u -- )` | Reads a `.gb` file, a `.gbc` file that runs on a DMG, or a `.zip` with one of them, and its `game.sav`; chooses the mapper from the header. After an error the game before stays |
| `SAVE-STORE` `SAVE-LAST` | Write `game.sav` when the RAM has changed; at the end also for the clock |
| `GB-POWER-ON` | The state that the DMG boot ROM leaves at PC $0100 (below) |
| `FRAME` | Runs to the start of the next V-blank, or 70224 T-states when the LCD is off. It stops between instructions |
| `RUN-TO ( cycle -- )` | Runs until `CYCLES` reaches the cycle |
| `PIXELS` | 160 × 144 bytes, shades 0 to 3 after the palettes |
| `KEYS! ( keys -- )` | The keys held: bits 0-7 right, left, up, down, A, B, select, start |
| `SERIAL-SENT` | Deferred, called with each byte that a transfer starts to send (for the tests) |
| `SAMPLES` `SAMPLE#` | The sound made since `SAMPLES-TAKEN`: `SAMPLE#` frames of left and right, 16 bits each, 48,000 a second, after the filter (at most 2048; about 804 a frame) |
| `RAW-L` `RAW-R` | The same samples before the filter, a cell each (for the tests) |
| `SAMPLES-TAKEN` | Empties the buffers, after a frame's samples are used |
| `FRAME-DONE` `BLANK-FRAME` | Set when V-blank starts; the frame after the LCD is turned on is not shown on a real DMG |

## Time

`CYCLES` counts T-states (4,194,304 a second); a dot of the PPU is a T-state. An access of the CPU happens at the first T-state of its M-cycle (`IO-CYCLE`).

Nothing runs in the background. VRAM, OAM and page FF are I/O pages: before each access there, `EVENTS-TO` brings the timer, the serial port, the PPU and DMA up to that T-state. Between accesses only the times of the next events are known (`NEXT-EVENT`: an overflow of TIMA or its reload, the end of a serial byte, the end of DMA, the next boundary of the PPU). `RUN-TO` and `FRAME` let the CPU run to the next event, bring everything up to it, and go on, so that an interrupt is seen between the instructions where the hardware would see it. A write that brings an event nearer (TAC, a serial start, LCD on, and the like) lowers the limit at once. When the CPU takes an interrupt, `INT-SYNC` brings the requests up to the M-cycle in which it chooses the interrupt.

## Memory

| Addresses | Reads | Writes |
|---|---|---|
| 0000-7FFF | ROM (banks of the mapper) | the mapper |
| 8000-9FFF | VRAM; $FF when the PPU holds it | lost when the PPU holds it |
| A000-BFFF | RAM of the cartridge; $FF when there is none or it is off | the same |
| C000-DFFF, E000-FDFF | WRAM, and its echo | |
| FE00-FE9F | OAM; $FF when the PPU or DMA holds it | lost then |
| FEA0-FEFF | 0, or $FF when the PPU holds OAM | lost |
| FF00-FF7F | the registers; unused bits read 1, unused registers $FF | |
| FF80-FFFE | HRAM | |
| FFFF | IE (all 8 bits) | |

## Timer

SYS is the 16-bit counter whose high byte is DIV; a write to DIV makes it 0. The signal of the timer is TAC bit 2 AND one bit of SYS (TAC 0: bit 9, 1: bit 3, 2: bit 5, 3: bit 7); TIMA goes up each time the signal falls, which also happens on a write to DIV or TAC (mooneye's `rapid_toggle`). After an overflow TIMA reads 0 for an M-cycle; then it is loaded with TMA and interrupt 2 is requested. A write to TIMA during that M-cycle cancels the reload; during the M-cycle of the reload a write to TIMA is lost and a write to TMA goes to TIMA too. The timer is counted, not stepped: TIMA is worked out from SYS when it is read or changed.

## Serial port

Only the internal clock is made, and nothing is connected. The clock is bit 8 of SYS (one bit each 512 T-states): at each of its falling edges SB shifts left and a 1 comes in; the 8th edge after SC gets $81 ends the byte (SC bit 7 becomes 0, interrupt 3). A write to DIV can make an edge, as for the timer. The edges are counted from the reset of SYS, not from the write to SC (mooneye's `boot_sclk_align`).

## Joypad

P1 bits 4 and 5 choose the directions and the buttons; a held key reads 0. Interrupt 4 is requested when a line goes low, by `KEYS!` or by a write to P1. STOP resets DIV and stops the CPU until a key is held.

## OAM DMA

A write to $FF46 at T starts DMA at T+8; byte i is copied at T+8+4i, from page XX of the source (pages E0-FF read WRAM). For 640 T-states from then DMA holds OAM and the bus of its source: the VRAM bus (source 80-9F) or the outside one (everything else but HRAM and the registers). The CPU reads $FF from OAM and the byte that DMA is moving from that bus; its writes there are lost; the other bus, HRAM and the registers are free (Pan Docs says only HRAM; mooneye's `oam_dma_restart`, verified on a DMG, writes $FF46 during DMA and the restart takes effect). A DMA started while one is running lets the old one go on until T+4 (and it is the one on the bus until T+8); then the buses stay held. A line whose OAM scan ends while DMA holds OAM has no objects. During DMA the page tables are swapped for I/O pages and the old ones kept, so that each access can be checked.

## PPU

A line is 456 dots and a frame 154 lines (70224 T-states). The PPU works from boundary to boundary of a line:

| Dot | Lines 0-143 |
|---|---|
| 0 | mode 2 (mode 0 on the first line after the LCD is turned on: it has no OAM scan) |
| 76 | VRAM can no longer be read; OAM can be written again until 80 |
| 80 | the OAM scan (the first 10 objects on the line), mode 3 |
| 77 + length | reads see mode 0 (VRAM and OAM can be read, OAM written); 79 + length on the first line after the LCD is turned on |
| 78 + length | the STAT line sees mode 0 (not on the first line after the LCD is turned on: there at 80 + length) |
| 80 + length | mode 0; the line is drawn |
| 452 | LY shows the next line, LY=LYC is false; OAM can no longer be read (before lines 1-143); the mode 2 source of the STAT line rises until dot 456 (before lines 1-144) |
| 454 | LY=LYC is compared for the next line; before line 144: mode 1 and interrupt 0 |

V-blank starts at dot 454 of line 143 (reads see mode 1 from line 144). Line 153: LY reads 0 from dot 0, but LY=LYC compares 153 until dot 4, is false at dots 4-5 and compares 0 from dot 6; from dot 452 reads see mode 0 (not a source of the STAT line) and OAM is held. Line 0 has the mode 2 source at its dots 0-3. Line 0 after the LCD is turned on: its mode 0 before mode 3 is not a source of the STAT line either.

The length of mode 3 is 172 dots, + SCX mod 8, + 6 when the window is on the line (7 when WX is 0 and SCX mod 8 is not), + for each object 6, and the wait for the background tile that holds its leftmost pixel: 5 minus its place in that tile, once a tile (objects at X 0-7 are in the tile before the screen; the first one at X 0 costs 11 whatever SCX is). For the length the window counts when WY was met and LCDC bit 5 is on, also with LCDC bit 0 off (it is then not drawn), but not at WX 166 (it is drawn there).

A read sees mode 3 end at dot 77 + length, the STAT line at 78 + length (79 + length and 80 + length on the first line after the LCD is turned on). The PPU holds VRAM for writes in mode 3 (to 80 + length), for reads also from dot 76; OAM for writes in modes 2 and 3 but not from dot 76 to 80 (mode 3 ending for them as for reads), for reads also from dot 452 of the line before.

The STAT line is the OR of the sources that STAT enables (mode 0, mode 1, the mode 2 source, LY=LYC); an interrupt is requested on each rising edge. The mode 2 source is not mode 2 itself but the 4 dots before it (452-455 of the line before; dots 0-3 of line 0). A write to STAT on the DMG is first a write of $FF for an M-cycle: when the line was low and is high with all sources enabled, it requests an interrupt (so not in the middle of mode 2).

A halted CPU sees a request 2 T-states later than a running one: a request in the last 2 T-states before an M-cycle (`LATE-BITS`, `LATE-AT` of cpu.fs, set by `RAISE`) ends HALT an M-cycle later (gbmicrotest's `int_*_halt` against `int_*_nops`). HALT with IME 0 decides about its bug in the M-cycle after its opcode: a request up to that M-cycle's first T-state counts (`HALT-OP` brings the machine up to it). While the LCD is off, LY=LYC keeps its value (a write to LYC does not change it) and the modes do not count; turning the LCD on compares again.

Turning the LCD on starts line 0 at that T-state, without OAM scan; that frame is drawn white (little-things-gb's `firstwhite`). Turning it off makes LY 0 and the mode 0.

Pictures: the PPU draws a line at the end of its mode 3. Objects are chosen at the OAM scan. When none of LCDC, SCY, SCX, BGP, OBP0, OBP1, WY and WX was written while the line was made (dots 76 to 78 + length), it is drawn at once from the registers as they are. Otherwise `DRAW-EXACT` makes it again dot by dot, as the fetcher and the two FIFOs do, with the registers as each write left them:

- The fetcher starts at dot 76; its first tile is thrown away (8 pixels of colour 0 at dot 82). SCX mod 8 is taken at dot 82, and that many pixels more are thrown away, so pixel x leaves at dot 90 + x + SCX mod 8 without objects or window.
- The fetcher's steps: dot 1 of a tile reads the tile number (the map and the column from LCDC 3, SCY and SCX: (SCX − SCX mod 8 as taken + 1 + 8 × tiles fetched) / 8), dot 3 the low byte, dot 5 the high byte (the row from SCY, the tile data from LCDC 4, each at its own dot), and from dot 6 the 8 pixels go into the background FIFO when it is empty.
- An object waits until its X − 8 is the next pixel; its fetch starts when the fetcher is at dot 5 or later of a tile and the FIFO is not empty, and takes 6 dots (the low byte at the 4th, the high byte at the 6th, with the object size of then); its pixels go into the object FIFO where it is transparent. LCDC 1 is seen a dot early for starting fetches; a fetch once started is not given up.
- The window starts when the next pixel is WX − 7 (WX as it was a dot before, or a dot before that) and WY was met, LCDC 0 and 5 are on, no object is being fetched: the FIFO is emptied and the fetcher starts again with the window's tiles (one dot more when WX is 0 and SCX mod 8 is not). It ends at the start of a tile when LCDC 5 is off; started again on the same line, it takes the next row of the window. WX met at the start of a tile without starting the window puts one pixel of colour 0 in.
- A pixel's shade: BGP as one dot later, ORed with BGP of its dot (the pixel at a write of BGP shows the old and the new value together); OBP0 and OBP1 as one dot later; LCDC 0 and 1 of its dot. Pixel 0 sees all of them one dot later.

These times were found from the expected pictures of the Mealybug Tearoom tests (with their sources) and of AGE's `m3-bg-*`, and checked against the drawing at once on lines without writes. The drawing dot by dot takes 1.5 to 3 times as long as at once (the 7 dots after each tile with nothing in them go at once); games use it for a few lines in a thousand (see Speed).

## Sound

The APU follows Pan Docs (Audio, Audio Registers, Audio details) and the gbdev wiki's "Gameboy sound hardware" (the bits that read as 1, the duty waveforms, the steps of the frame sequencer, the divisors of the noise, the power of NR52). It is worked out lazily: up to a cycle at each access to FF10-FF3F, at a write to DIV and at the end of a frame (`APU-TO`).

- Channels 1 and 2 (pulse, 1 with the sweep), 3 (wave), 4 (noise); length counters (64, 256 for the wave), envelopes, the sweep with its shadow, the negate quirk and the overflow checks; the DAC of each channel (NRx2 bits 7-3, NR30 bit 7) turns it off.
- The frame sequencer ticks when DIV bit 4 (SYS bit 12) falls, also from a write to DIV: length at steps 0 2 4 6, sweep at 2 6, envelope at 7. The extra length clock when length is enabled before a step that does not clock it, a trigger with length 0 then giving 63 (255), the envelope's extra count when the next step is 7, and period 0 counting as 8.
- Power: NR52 bit 7 off clears NR10-NR51 and stops writes to them but the length counters (as on the DMG); on, the next step is 0, the duty positions 0 and the wave's sample 0. Wave RAM is kept.
- Wave RAM while the wave channel runs: only at the T-state it reads, and then the byte it reads; else reads give $FF and writes are lost. A trigger 2 T-states before it reads rewrites the start of wave RAM (DMG).
- Output: a DAC turns digital d into 15 - 2d (0 when off), NR51 sends each channel left and right, NR50 multiplies by its volume + 1. Sample n of 48,000 a second is the mean over the T-states of its time, times 64 (at most 30720): no aliasing from fast tones. Then the high-pass filter of Pan Docs with the DMG's factor (0.999958 a T-state, 0.996337 a sample); without a DAC on it gives 0.
- Many steps at once: a pulse channel goes round 8 positions and the wave channel 32, and between two writes to the APU and two ticks of the frame sequencer its level at each position stays the same. So after one step the sums of the levels over the positions (`LV`) give the steps up to the next sample at once (`CH-LEAP`); the result is the same as one at a time (`LEAP?` off: the samples of 1500 frames of 4 games are the same, and `compare_gb.py` runs with it). A high wave, such as Marble Madness's 65 kHz one, took 35,000 steps a frame.

## Cartridges

`$0147` chooses the mapper ("Memory Bank Controllers" of Pan Docs): `$00 $08 $09` none, `$01-$03` MBC1, `$05 $06` MBC2, `$0F-$13` MBC3, `$19-$1E` MBC5; `$0149` the RAM (MBC2 has 512 half-bytes of its own).

- MBC1: 5 + 2 bits of ROM bank, the 0 -> 1 rule on the lower 5 bits, the mode that sends the upper 2 bits to bank 0 and to the RAM. A 1 MiB ROM with the Nintendo logo in banks $10, $20 and $30 is a multicart (MBC1M): the upper bits go to ROM bits 4-5 and bit 4 of the lower register is left out of the bank.
- MBC2: the bank and the RAM enable share 0000-3FFF, told apart by address bit 8; the RAM repeats over A000-BFFF and reads its upper half-byte as 1s.
- MBC3: 7 bits of ROM bank (8 with a ROM over 2 MiB: MBC30), RAM banks or the clock's registers (8-C: seconds, minutes, hours, day low, day high with halt and carry) at A000; writing 0 then 1 to 6000-7FFF latches the clock for reading.
- The clock counts the machine's T-states (4,194,304 a second), so it keeps time with the game, also when the game runs faster in the tests; the time between saving and loading is added from the real clock (the plan's decision 13). Its registers keep their bits (seconds and minutes 6, hours 5, day high bits 0, 6 and 7); a counter set past its range counts on to the top of its bits and wraps to 0 without a carry; writing the seconds starts the second again; halt stops it; passing day 511 sets the carry, which stays until written.
- MBC5: 9 bits of ROM bank (0 allowed), 4 of RAM bank, RAM on only with $0A.

Files: `.gb`, `.gbc` when `$0143` is not `$C0` (it runs as on a DMG), or a `.zip` with exactly one of them (case ignored, macOS's `._` files left out); at most 8 MiB; nothing is unpacked to the disk. A game with a battery (`$0147` `$03 $06 $09 $0F $10 $13 $1B $1E`) keeps its RAM in `game.sav` beside the game: the RAM's bytes, then for MBC3 with a clock 48 bytes in the common format (seconds, minutes, hours, day low, day high, the same latched, 4 bytes each, then the time of saving in seconds since 1970, 8 bytes; little-endian). A save of another size is not used and the game is not loaded; it is written through `game.sav.new`, so the old file is whole until the new one is on the disk.

## After the boot ROM

`GB-POWER-ON`: the registers of `POWER-ON` of the CPU, IF $01, IE 0, LCDC $91, STAT 0 (reads $85), BGP $FC, OBP0 and OBP1 $FF, SCY SCX WY WX LYC 0, the sound registers as the boot ROM leaves them (channel 1 still running the boot sound, period $7C1, at position 2 with its next step at cycle 24, volume 0; the frame sequencer's next step 1; wave RAM as on one DMG of the gbdev wiki), DMA $FF, SYS $ABCC (DIV $AB), and the PPU at dot 396 of line 153 (LY 0, mode 1). VRAM holds the logo of the cartridge's header as the boot ROM leaves it (the 48 bytes at $0104, each half-byte with its bits doubled, in tiles 1-24 from $8010, the ® mark as tile 25, on the map at $9904-$990F, $9924-$992F and $9910); the Mealybug tests use the ® tile. The phase of SYS comes from mooneye's `boot_div` and `boot_hwio`, that of the PPU from gbmicrotest's `poweron_*`.

## Decided here

The documents do not say these; each is set by tests that pass on a DMG:

- The PPU's line timing: LY changes at dot 452, the VRAM read lock at 76, the OAM write gap at 76-80, reads seeing mode 3 end 3 dots early: from mooneye's `lcdon_timing`, `lcdon_write_timing`, `intr_2_*`, `hblank_ly_scx_timing`.
- The times of the STAT and V-blank requests (gbmicrotest's `*_int_*`, `*_if_*`, `stat_write_glitch_*`, `line_153_*`, `lcdon_to_*`): the mode 2 source at 452-455, mode 0 at 78 + length, LY=LYC and V-blank at 454 (2 dots before line start: only a halted CPU can tell), LY=LYC on line 153.
- Interrupts out of HALT take 5 M-cycles, as without HALT, but a halted CPU sees requests 2 T-states later (gbmicrotest's `int_*_halt`, `oam_int_halt_*`, `vblank*_int_halt_*`).
- The interrupt is chosen, and its bit of IF cleared, at the M-cycle in which the high byte of PC is pushed.
- The fetcher's times in mode 3 (above): from the Mealybug Tearoom and AGE `m3-bg-*` pictures.
- The length of mode 3 (AGE's tables and wilbertpol's, verified on DMG-CPU C): an object at X 0 costs 11 also when SCX mod 8 is not 0 (`intr_2_mode0_timing_sprites_scx1-4_nops`, `stat-mode-sprites`); the window adds 7, not 5, when WX is 0 and SCX mod 8 is not, adds nothing at WX 166, and adds its time with LCDC bit 0 off (`stat-mode-window`, which runs with LCDC $A0).
- On the first line after the LCD is turned on, reads see mode 3 end at 79 + length (AGE's `stat-mode`, `vram-read`, `oam-read`); OAM writes see the end of mode 3 as reads do (`oam-write`, SCX 5-7). HALT with IME 0 sees a request up to the M-cycle after its opcode (`halt-m0-interrupt`: the mode 0 interrupt at 78 + 172 + SCX makes the HALT bug for SCX 0-2, not 3-7).
- SYS starts at $ABCC and the PPU at dot 396 of line 153.
- Sound, from Blargg's `dmg_sound` and gambatte's sound tests: the wave channel's first read 6 T-states after the period from a trigger, the corruption of wave RAM by a trigger 2 T-states before a read; a pulse channel's first step 8 T-states after its period from a trigger, its output bit taken at each step (so a change of duty shows at the next step; 0 after power on); a write to NRx2 while the channel runs changes the volume as Pan Docs' "zombie mode" says and the envelope's pace and direction at once; when the APU is turned on while DIV bit 4 is 1 (4 T-states after the write) the first tick does nothing and does not clock length; a trigger counts a tick of the next 4 T-states as before it; NR52 still shows channel 1 on in the cycle when the sweep turns it off; the boot state above.
- During OAM DMA the CPU on the bus of the source reads the byte that DMA moves; a byte for the DMA that a restart stops comes from the old source.

## Speed

`sigma emu/gb/bench/speed.fs FILE` runs 300 frames, then times 600 (about 10 s of a real machine) without a window but with the sound; a real frame lasts 16.74 ms. On the M5 (FORTH/Sigma 0.15.2), with 11 games: 4.3 to 6.9 ms a frame (Q*bert 4.28, Marble Madness 5.09, R-Type 5.29, Donkey Kong 5.74, Prince of Persia 6.90).

The same two games on the three machines, before and after the sound took many steps at once (see Sound):

| Machine | Marble Madness | R-Type |
|---|---|---|
| Apple M5 (macOS) | 5.09 ms (before 12.09) | 5.29 ms |
| AMD Ryzen 7 7700 (Windows 11) | 7.78-7.81 ms (before 16.91) | 8.01-8.05 ms |
| Intel Core i7-8700K (Ubuntu 26.04) | 11.88-12.07 ms (before 29.6) | 12.09-12.10 ms |

All keep up with a real machine on all three.

Lines drawn dot by dot (registers written in mode 3, see PPU) in 1500 frames of each of the 11 games: from 1 (Boxxle, Prince of Persia) to 1462 (Marble Madness) of about 210,000; R-Type 1051. R-Type stays at 5.3-5.6 ms a frame. A Mealybug test that writes on every line (`m3_lcdc_obj_size_change`) takes 10.2-10.4 ms a frame (8.6 with the drawing before, which drew such lines at once).

## Tests

From the repository root (the test ROMs are those of [c-sp/game-boy-test-roms](https://github.com/c-sp/game-boy-test-roms) v7.0, not in this repository):

- `python3 emu/gb/tests/suite.py sigma FOLDER [blargg mooneye acid mealybug]`: runs the ROMs that apply to a DMG with `emu/gb/tests/testrom.fs`, and compares pictures with `emu/gb/tests/screens.py`.
  - Pass: Blargg `cpu_instrs`, `instr_timing`, `mem_timing`, `mem_timing-2`, `halt_bug`, `dmg_sound` (all 12); dmg-acid2; mooneye: all 66 DMG tests of `acceptance` (timer, interrupts, HALT, EI and DI, the timing of the instructions, OAM DMA, PPU, serial, the boot state, the bits of the registers), and in `emulator-only` all of MBC1 (13, with the multicart), MBC2 (7) and MBC5 (8); all 24 of Mealybug Tearoom. 129 of 130 in all.
  - The `mbc` group: `mbc3-tester` (all 256 banks of a 4 MiB MBC30 ROM) and the three tests of `rtc3test` (basic, range, sub-second writes; chosen with keys by `testrom.fs --press FRAME:KEYS`).
  - Not passing: Blargg `oam_bug`: the OAM bug is not made (decided in the plan).
  - Mealybug Tearoom: all 24 pictures are the same as `*_dmg_blob.png`.
- `python3 emu/gb/tests/more.py sigma FOLDER [GROUP...]` (recorded only): the other DMG tests of the collection, 16 s. 602 of 609 pass: SameSuite (the 3 for the DMG), scribbltests, turtle-tests and little-things-gb all; gbmicrotest 480 of 482, wilbertpol 95 of 95, AGE 13 of 14 (with `m3-bg-bgp`, `m3-bg-lcdc` and `m3-bg-scx`). Not passing: gbmicrotest `halt_op_dupe_delay` and `stat_write_glitch_l154_d` (it expects IF $E0 although the V-blank of the frame before set bit 0 and, unlike `_c`, it does not clear IF), mooneye's `madness/mgb_oam_dma_halt_sprites` (its copies in mooneye-test-suite and in the wilbertpol suite, counted in the group `mooneye-extra`; an MGB test), AGE's `oam-write` (only its cases that write OAM at dots 80, 252 and 452: the results there differ from frame to frame and line to line at the same dot, and its write at dot 80 of the first line after LCD on passes where mooneye's `lcdon_write_timing-GS` expects it lost; likely the OAM corruption bug, which is not made), strikethrough (its OAM DMA starts 4 dots before line 68, yet an object is drawn on that line, while Pan Docs says objects are hidden on a line whose OAM scan overlaps DMA; what the scan sees then is not documented), bully (expects random RAM at power on; a real DMG fails it too).
- `python3 emu/gb/tests/gambatte.py sigma FOLDER/gambatte/sound`: gambatte's tests for the DMG, 15 frames each, judged by their names: sound heard or not in the last frame (`testrom.fs --audio`: a channel sent to an output with a digital output above 0), or the hex number in the top-left tiles (the glyphs are learnt from the screens, not taken from gambatte's source). 139 of 139 pass (3 more give no DMG result).
- `python3 emu/gb/tests/compare_gb.py sigma [programs] [seed] [frames]`: makes programs at random and runs them in the machine and in `emu/gb/tests/gb_model.py`, a plain model written apart from it that works one T-state at a time. After every frame it compares every value read from VRAM, OAM and page FF, the picture, the state and the samples before the filter (the model's APU, `emu/gb/tests/apu_model.py`, adds up each T-state); at the end the memory. Seeds 1-5, 40 programs of 20 frames each: 4000 frames, all the same.
- `sigma emu/gb/tests/run-play.fs`: the player with a scripted clock, keyboard, window, gamepads and sound device: the keys and the gamepad, `.gb` `.gbc` `.zip` and `game.sav`, the speed set by the sound or by the clock, a slow computer, a sound device that starts late or not at all, pause and power on again, the end; 128 checks.
- `sigma emu/gb/tests/try.fs FILE [frames [picture.ppm]]`: runs a game without a window and reports every 250 frames the PC, the pixels changed and the lowest and highest sample; from frame 300 it presses start and A now and then to get past a title.
- `python3 emu/gb/tests/test_model.py FOLDER`: checks the instructions of the model's CPU against SingleStepTests/sm83: 239 opcodes, 239,000 cases, all the same.
- Faults planted one at a time in a copy (the LY change, an object penalty, the TAC glitch, the length of DMA, the STAT write quirk, the pixel times, the OAM write gap, the window line, the bits of serial, the early end of mode 3 for reads, the HALT bug, DMA conflicts, object priority, the TIMA reload, the mode 2 STAT source), and in the sound (a pulse channel's first step, a duty waveform, the length from NRx1, the skipped tick after power on, the trigger's look-ahead, the envelope's extra count, the negate quirk, the 7-bit noise, the wave RAM lock, NR50's volume, the DAC's levels, zombie mode, clearing at power off, the wave RAM corruption, the order of ticks and samples): each makes `compare_gb.py` fail.
