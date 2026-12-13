#!/usr/bin/env python3
"""Run short programs made at random in emu/gb/gb.fs and in gb_model.py; compare after every frame: every value read
from VRAM, OAM and page FF (HRAM and the registers), the picture, and the state (T-state, registers, IME, HALT, IF,
IE, LY, the mode, LY=LYC, the STAT line, TIMA, the system counter, SB, SC, the line and its T-state, EI) and the
sound's samples (before the filter); at the
end VRAM, WRAM, OAM and HRAM.
From the repository root: python3 emu/gb/tests/compare_gb.py SIGMA [programs] [seed] [frames]
The programs fill tiles, maps and OAM, then write and read the registers of the PPU, the timer, serial, the joypad,
IF and IE, the sound and unused ones; read and write VRAM and OAM at any time, also during mode 3, wait for a line
or a mode and change scroll, palettes, window and LCDC in mode 3; turn the LCD off and on; play with DIV, TAC, TIMA
and TMA; start OAM DMA from ROM, WRAM or VRAM (from VRAM the CPU goes on in ROM during it) and read OAM about when it
ends; write OAM just after mode 2 begins; power the APU on and off, set up and start its channels, write its
registers one at a time, read and write wave RAM, read NR52 again and again, write DIV, start a channel about a
tick after DIV is written, start the wave channel again just before it reads; use EI, DI, HALT and the HALT bug, with handlers for all five interrupts; and the keys change at each frame."""
import random, subprocess, sys, tempfile
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from gb_model import Machine

HANDLERS, DMA_CODE, DATA = 0x3000, 0x3200, 0x4000
LOG_REGS = [0x44, 0x41, 0x04, 0x05, 0x06, 0x07, 0x0F, 0x00, 0x01, 0x02, 0x40, 0x42, 0x43, 0x45, 0x46, 0x47, 0x48, 0x49,
            0x4A, 0x4B, 0xFF, 0x80, 0x90, 0xFE]


def program(rnd):
    rom = bytearray(rnd.randbytes(32768))
    rom[0:0x150] = bytes(0x150)
    rom[0x100:0x104] = bytes((0x00, 0xC3, 0x50, 0x01))
    for k in range(5):                                   # JP to the handler, which counts and keeps a register
        h = HANDLERS + 32 * k; rom[0x40 + 8 * k:0x43 + 8 * k] = bytes((0xC3, h & 255, h >> 8))
        end = rnd.choice(((0xD9,), (0xD9,), (0xFB, 0xC9), (0xC9,)))
        code = bytes((0xF5, 0xF0, rnd.choice((0x44, 0x41, 0x04, 0x05, 0x0F)), 0xEA, 0x10 + k, 0xC0, 0xFA, k, 0xC0, 0x3C,
                      0xEA, k, 0xC0, 0xF1)) + bytes(end)
        rom[h:h + len(code)] = code
    rom[DMA_CODE:DMA_CODE + 5] = bytes((0xE0, 0x46, 0x05, 0x20, 0xFD)) + bytes()
    rom[DMA_CODE + 5] = 0xC9                             # LDH (46),A; DEC B; JR NZ,-3; RET
    rom[DMA_CODE + 6:DMA_CODE + 22] = bytes((0xE0, 0x46, 0x05, 0x20, 0xFD, 0x0D, 0x00, 0x20, 0xFC, 0x1A,
                                             0x06, 0x28, 0x05, 0x20, 0xFD, 0xC9))
    # at FF86: LDH (46),A; a wait of 4 M a turn (B) and of 5 M a turn (C), so the next read can fall on any M-cycle;
    # LD A,(DE); wait again so that RET comes after the end
    code = bytearray(); e = code.extend
    lcd = [True]

    def w16(n): return (n & 255, n >> 8)

    def copy(dst, src, n):                               # PUSH HL; LD HL,dst; LD DE,src; LD BC,n; the loop; POP HL
        e((0xE5, 0x21, *w16(dst), 0x11, *w16(src), 0x01, *w16(n), 0x1A, 0x22, 0x13, 0x0B, 0x78, 0xB1, 0x20, 0xF8, 0xE1))

    def reg(r, v): e((0x3E, v, 0xE0, r))

    def wait_ly(n):
        if lcd[0]: e((0xF0, 0x44, 0xFE, n, 0x20, 0xFA))

    def wait_mode(m):
        if lcd[0]: e((0xF0, 0x41, 0xE6, 0x03, 0xFE, m, 0x20, 0xF8))

    def lcdc():
        v = rnd.randrange(256) | 0x80 if rnd.random() < .85 else rnd.randrange(128)
        reg(0x40, v); lcd[0] = bool(v & 128)

    def sound():                                         # the APU
        k = rnd.random()
        if k < .08: reg(0x26, rnd.choice((0x80, 0x80, 0x00)))
        elif k < .45:                                    # a channel set up and started
            n = rnd.randrange(4); base = 0x10 + 5 * n
            if n == 0: reg(0x10, rnd.choice((0, rnd.randrange(128), rnd.randrange(8) << 4 | rnd.randrange(8))))
            if n == 2: reg(0x1A, rnd.choice((0x80, 0x80, 0)))
            reg(base + 1, rnd.randrange(256))
            if n != 2: reg(base + 2, rnd.choice((rnd.randrange(256), rnd.randrange(16) << 4 | rnd.randrange(8), 0x08)))
            else: reg(0x1C, rnd.randrange(256))
            if n != 3: reg(base + 3, rnd.randrange(256))
            else: reg(0x22, rnd.choice((rnd.randrange(256), rnd.randrange(4) << 4 | rnd.randrange(16))))
            reg(base + 4, rnd.choice((0x80, 0xC0, 0x40, 0)) | rnd.choice((7, rnd.randrange(8))))
        elif k < .6:                                     # one register
            r = rnd.choice(list(range(0x10, 0x27)) + [0x24, 0x25, 0x25, 0x14, 0x19, 0x1E, 0x23, 0x12, 0x17, 0x21])
            reg(r, rnd.randrange(256))
        elif k < .72:                                    # wave RAM, also while the channel runs
            a = 0x30 + rnd.randrange(16)
            if rnd.random() < .5: e((0xF0, a, 0x22))
            else: reg(a, rnd.randrange(256))
        elif k < .84:                                    # NR52 and the others read again and again
            for _ in range(rnd.randrange(1, 6)):
                e((0x00,) * rnd.randrange(4)); e((0xF0, rnd.choice((0x26, 0x26, rnd.randrange(0x10, 0x40))), 0x22))
        elif k < .88: reg(0x04, 0)                       # DIV: the frame sequencer
        elif k < .94:                                    # a trigger about a tick after DIV is written (8192 T-states)
            n = rnd.choice((0, 1, 3)); base = 0x10 + 5 * n
            reg(0x26, 0x80); reg(base + 1, rnd.choice((0x3F, 0x3F, 0x3F, 0x3E, rnd.randrange(64))))   # length 1: a tick then shows
            reg(base + 2, rnd.choice((0xF1, 0x09, 0xA7, 0x18)))
            # DIV is 0 at the write (the 3rd M-cycle of LDH), 4 T-states before the LDH ends; the tick comes 8192 later.
            # Then a delay D, LD A (8) and the write 8 T-states into the LDH: the trigger is k T-states before the tick.
            k = rnd.choice((-4, 0, 4, 4, 4, 8, 12)); d = 8192 - 4 - 16 - k   # a loop of n: 16n + 4; a NOP 4
            loops, nops = divmod(d - 8, 16); assert nops % 4 == 0
            reg(0x04, 0); e((0x06, loops - 255, 0x05, 0x20, 0xFD, 0x06, 255, 0x05, 0x20, 0xFD) + (0x00,) * (nops // 4))
            reg(base + 4, rnd.choice((0xC0, 0xC0, 0xC0, 0x80, 0x40)) | 7)
            for _ in range(rnd.randrange(1, 4)): e((0xF0, 0x26, 0x22))
        elif k < .97:                                    # the wave channel started again just before it reads
            reg(0x26, 0x80); reg(0x1A, 0x80); reg(0x1C, rnd.choice((0, 0x20))); reg(0x1D, rnd.choice((0xFE, 0xFD, 0xFC, 0xFA)))
            reg(0x1E, 0x87); e((0x00,) * rnd.randrange(8)); reg(0x1E, 0x87); e((0x00,) * rnd.randrange(4))
            reg(0x1A, 0)
            for i in range(4): e((0xF0, 0x30 + i, 0x22))
        else: e((0x06, rnd.randrange(1, 256), 0x05, 0x20, 0xFD))   # time

    e((0x31, 0xF0, 0xDF, 0x21, 0x00, 0xC1))             # LD SP,DFF0; LD HL,C100
    e((0xE5, 0x11, *w16(DMA_CODE), 0x0E, 0x80, 0x06, 0x16, 0x1A, 0xE2, 0x13, 0x0C, 0x05, 0x20, 0xF9, 0xE1))
    reg(0x40, 0); lcd[0] = False
    copy(rnd.choice((0x8000, 0x8800, 0x9000)), DATA + rnd.randrange(0x2000), rnd.choice((0x800, 0x1000)))
    copy(rnd.choice((0x9800, 0x9C00)), DATA + rnd.randrange(0x2000), 0x400)
    if rnd.random() < .5: copy(0x8000, DATA + rnd.randrange(0x2000), 0x800)
    oam = rnd.randrange(0x2000)
    for i in range(40):                                  # objects mostly on the screen
        rom[DATA + oam + 4 * i] = rnd.choice((rnd.randrange(256), rnd.randrange(16, 160), rnd.randrange(16, 160)))
        rom[DATA + oam + 4 * i + 1] = rnd.choice((rnd.randrange(256), rnd.randrange(0, 168), rnd.randrange(0, 12)))
    copy(0xFE00, DATA + oam, 160)
    for r in (0x47, 0x48, 0x49): reg(r, rnd.randrange(256))
    reg(0x4A, rnd.choice((0, rnd.randrange(150)))); reg(0x4B, rnd.choice((7, rnd.randrange(170))))
    reg(0xFF, rnd.randrange(32)); reg(0x0F, 0)
    loop = 0x150 + len(code)                          # the actions repeat from here, with the log and the LCD as at first
    e((0x21, 0x00, 0xC1)); lcdc()
    if rnd.random() < .7: e((0xFB,))
    for _ in range(rnd.randrange(60, 300)):
        if len(code) > HANDLERS - 0x150 - 160: break   # room for the longest action and the jump back
        if rnd.random() < .25: sound(); continue
        k = rnd.random()
        if k < .16:
            r = rnd.choice((0x40, 0x41, 0x41, 0x42, 0x43, 0x45, 0x45, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x04, 0x05, 0x06, 0x07,
                            0x07, 0x0F, 0xFF, 0x00, 0x01, 0x02, 0x44, rnd.randrange(0x10, 0x40), rnd.randrange(0x4C, 0x80)))
            if r == 0x40: lcdc()
            else:
                v = {0x07: rnd.randrange(8), 0x02: rnd.choice((0x81, 0x81, 0x80, 0x01, 0)), 0x00: rnd.choice((0, 0x10, 0x20, 0x30)),
                     0xFF: rnd.randrange(32), 0x45: rnd.choice((rnd.randrange(154), rnd.randrange(256))),
                     0x05: rnd.choice((0xFE, 0xFF, rnd.randrange(256)))}.get(r, rnd.randrange(256))
                reg(r, v)
        elif k < .32: e((0xF0, rnd.choice(LOG_REGS + [rnd.randrange(0x10, 0x80)]), 0x22))
        elif k < .42:
            a = rnd.choice((rnd.randrange(0x8000, 0xA000), rnd.randrange(0xFE00, 0xFF00), rnd.randrange(0xFE00, 0xFEA0),
                            rnd.randrange(0xE000, 0xFE00), rnd.randrange(0xA000, 0xC000)))
            if rnd.random() < .5: e((0xFA, *w16(a), 0x22))
            else:
                if 0xE000 <= a < 0xFE00: a = rnd.randrange(0xF000, 0xFDE0)   # the echo of D000-DDDF: not the log or the stack
                e((0x3E, rnd.randrange(256), 0xEA, *w16(a)))
        elif k < .52: e((0x06, rnd.randrange(1, 256), 0x05, 0x20, 0xFD))
        elif k < .62:                                    # changes in mode 3
            if rnd.random() < .5: wait_ly(rnd.randrange(144))
            wait_mode(rnd.choice((2, 3, 3, 0)))
            for _ in range(rnd.randrange(1, 6)):
                e((0x00,) * rnd.randrange(4))
                reg(rnd.choice((0x42, 0x43, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x43, 0x47)), rnd.randrange(256))
            if rnd.random() < .2: lcdc()
        elif k < .70:                                    # the timer
            for _ in range(rnd.randrange(1, 5)):
                r = rnd.choice((0x04, 0x07, 0x05, 0x06))
                reg(r, rnd.randrange(8) if r == 0x07 else rnd.choice((0xFF, 0xFE, rnd.randrange(256))))
                e((0x00,) * rnd.randrange(3))
                if rnd.random() < .4: e((0xF0, 0x05, 0x22))
        elif k < .75:
            e((rnd.choice((0xFB, 0xF3, 0xFB, 0x00)),))
        elif k < .81:                                    # HALT
            ie = rnd.randrange(32) | (1 if lcd[0] else 4)   # something that will come: V-blank, or the timer
            if not lcd[0]: reg(0x07, 4 | rnd.randrange(1, 4))
            reg(0xFF, ie)
            if rnd.random() < .5: e((0xFB,))
            e((0x76, 0x00))
        elif k < .86:                                    # OAM DMA from HRAM
            src = rnd.choice((rnd.randrange(0x80, 0xA0), rnd.randrange(0xC0, 0xE0), rnd.randrange(0x00, 0x80),
                              rnd.randrange(0xE0, 0x100), rnd.randrange(0xA0, 0xC0)))
            if 0x80 <= src < 0xA0:
                e((0x3E, src, 0x06, rnd.randrange(1, 60), 0xCD, 0x80, 0xFF))
                if rnd.random() < .5: e((0xFA, *w16(rnd.randrange(0x8000, 0xFF00)), 0x22))
            else: e((0xF3, 0x3E, src, 0x06, rnd.randrange(42, 60), 0xCD, 0x80, 0xFF))
        elif k < .875:                                   # read OAM from HRAM about when OAM DMA ends
            e((0xF3, 0x11, *w16(0xFE00 + rnd.randrange(160)), 0x3E, rnd.choice((0xC0, 0xC8, 0x40, 0x00)),
               0x0E, (c := rnd.randrange(1, 5)), 0x06, rnd.randrange(-(-(610 - 20 * c) // 16), (690 - 20 * c) // 16 + 1),
               0xCD, 0x86, 0xFF))                     # the read comes about 16 B + 20 C after the write: the end is 648
        elif k < .89:                                    # OAM writes just after mode 2 begins, read back in mode 0
            if lcd[0]:
                a = 0xFE00 + 4 * rnd.randrange(38)
                e((0xE5,)); wait_mode(0); wait_mode(2); e((0x00,) * rnd.randrange(25))
                e((0x21, *w16(a), 0x3E, rnd.randrange(256)) + (0x22,) * 8 + (0xE1,)); wait_mode(0)
                for i in range(8): e((0xFA, *w16(a + i)))
        elif k < .90: lcdc()
        elif k < .95:                                    # STAT and LYC, the STAT line
            reg(0x41, rnd.randrange(256)); reg(0x45, rnd.randrange(154))
            if rnd.random() < .5: e((0xF0, 0x41, 0x22))
        else:                                            # serial
            reg(0x01, rnd.randrange(256)); reg(0x02, 0x81)
            for _ in range(rnd.randrange(3)):
                e((0x06, rnd.randrange(1, 200), 0x05, 0x20, 0xFD, 0xF0, 0x01, 0x22))
                if rnd.random() < .3: reg(0x04, 0)
    e((0xC3, loop & 255, loop >> 8))
    rom[0x150:0x150 + len(code)] = code
    return bytes(rom)


def model_run(job):
    rom, keys = job; m = Machine(rom); out = []
    try:
        for k in keys: m.frame(k); out.append((list(m.reads), m.state(), bytes(m.pixels), list(m.apu.samples)))
    except ValueError as x: return out, f'model: {x}', b''
    return out, '', bytes(m.mem[0x8000:])


def main():
    sigma = sys.argv[1]; count = int(sys.argv[2]) if len(sys.argv) > 2 else 40
    seed = int(sys.argv[3]) if len(sys.argv) > 3 else 1; frames = int(sys.argv[4]) if len(sys.argv) > 4 else 10
    jobs = []
    for n in range(count):
        rnd = random.Random(seed * 100000 + n); rom = program(rnd)
        keys = [rnd.choice((0, 0, rnd.randrange(256))) for _ in range(frames)]
        jobs.append((rom, keys))
    with tempfile.TemporaryDirectory() as d, ProcessPoolExecutor(8) as pool:
        lines = []
        for n, (rom, keys) in enumerate(jobs):
            Path(d, f'{n}.gb').write_bytes(rom)
            lines.append(f'S" {d}/{n}.gb" PROGRAM S" {d}/{n}.out" OUT-OPEN')
            lines += [f'{k} STEP' for k in keys] + ['MEM OUT-CLOSE']
        Path(d, 'run.fs').write_text('\n'.join(lines) + '\n')
        models = pool.map(model_run, jobs)
        try: r = subprocess.run([sigma, 'emu/gb/tests/replay.fs', '-e', f'INCLUDE {d}/run.fs', '-e', 'BYE'],
                                capture_output=True, text=True, timeout=300)
        except subprocess.TimeoutExpired:      # a stuck Forth: its lines are lost, so the first frame fails below
            r = subprocess.CompletedProcess([], 1, '', 'the Forth did not end in 5 minutes')
        out = [x for x in r.stdout.splitlines() if '=' in x or 'stopped' in x]
        bad = 0; frames_done = 0
        for n, ((rom, keys), (want, error, mem)) in enumerate(zip(jobs, models)):
            data = Path(d, f'{n}.out').read_bytes() if Path(d, f'{n}.out').exists() else b''
            wrong = error; at = 0
            for f, (reads, state, picture, sound) in enumerate(want):
                line = out.pop(0) if out else 'nothing'
                got_reads, _, got_state = line.partition('= ')
                try: gr = [int(v) for v in got_reads.split()]; gs = [int(v) for v in got_state.split()]
                except ValueError: wrong = f'frame {f}: Forth printed {line[:100]!r}'; break
                if gr != reads:
                    i = next((i for i in range(min(len(gr), len(reads))) if gr[i] != reads[i]), min(len(gr), len(reads)))
                    wrong = f'frame {f}: read {i} of {len(reads)}: {gr[i:i + 6]} not {reads[i:i + 6]} (state {gs} model {state})'
                elif gs != state: wrong = f'frame {f}: state {gs} not {state}'
                elif data[at:at + 23040] != picture:
                    i = next(i for i in range(23040) if at + i >= len(data) or data[at + i] != picture[i])
                    wrong = f'frame {f}: pixel {i % 160},{i // 160} is {data[at + i] if at + i < len(data) else None} not {picture[i]}'
                if not wrong:
                    got = []; at2 = at + 23040; ns = int.from_bytes(data[at2:at2 + 4], 'little', signed=True)
                    for i in range(ns):
                        p = at2 + 4 + 8 * i
                        got.append((int.from_bytes(data[p:p + 4], 'little', signed=True),
                                    int.from_bytes(data[p + 4:p + 8], 'little', signed=True)))
                    if got != sound:
                        i = next((i for i in range(min(len(got), len(sound))) if got[i] != sound[i]), min(len(got), len(sound)))
                        wrong = f'frame {f}: sample {i} of {len(sound)} ({len(got)} made): {got[i:i + 3]} not {sound[i:i + 3]}'
                    at = at2 + 4 + 8 * ns - 23040
                if wrong: break
                at += 23040; frames_done += 1
            if not wrong and not error and data[at:at + 32768] != mem:
                i = next(i for i in range(32768) if at + i >= len(data) or data[at + i] != mem[i])
                wrong = f'memory at the end: {0x8000 + i:04X}'
            if wrong:
                bad += 1; print(f'seed {seed} program {n}: {wrong}')
                if r.stderr: print(r.stderr[-300:])
                break    # the lines of the later programs no longer fit
    print(f'{count} programs, {frames_done} frames compared, {bad} different')
    sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()
