#!/usr/bin/env python3
"""Runs the DMG test ROMs of c-sp/game-boy-test-roms that suite.py and gambatte.py leave out.
From the repository root: python3 emu/gb/tests/more.py SIGMA FOLDER [GROUP ...]
FOLDER is the release (such as roms/game-boy-test-roms-v7.0). GROUP (default all): age, same, gbmicrotest,
wilbertpol, mooneye-extra, bully, little-things, strikethrough, turtle, scribbl.
Each folder's game-boy-test-roms-howto.md tells how its tests end and are judged:
- age: LD B,B with Fibonacci in B C D E H L (testrom.fs), or a picture (the -dmgC files);
- same: LD B,B with Fibonacci; only div_write_trigger(_10) are known to pass on a DMG (apu/README.md), and
  interrupt/ei_delay_halt is taken in as it uses nothing of the CGB; the rest need the CGB;
- gbmicrotest: 0xFF82 is 01 (passed) or FF (failed) after 2 frames (is_if_set_during_ime0: 0.38 s); the ROMs that
  never write 0xFF82 are for a logic analyser and are left out;
- wilbertpol: mooneye's tests of 2016, which end with the opcode ED (the CPU locks), Fibonacci in B C D E H L;
- mooneye-extra: madness/mgb_oam_dma_halt_sprites (an MGB test; its picture is in other greys, so it is compared
  shade for shade) and manual-only/sprite_priority (both suites);
- bully: a picture, but its howto says a DMG-C itself fails it (Bad Echo RAM Reads); the picture is the CGB's;
- little-things (firstwhite; tellinglys with all eight keys pressed, each at another line), strikethrough, turtle,
  scribbl: pictures.
wilbertpol, gbmicrotest and tellinglys need what testrom.fs does not do (the end by ED, the byte at FF82, keys
pressed within a frame); they run with a small Forth driver (PROBE below) that more.py writes to a temporary folder.
Prints one line a test and a count; the pictures of failed screen tests go to .work/screens-more."""
import re, shutil, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent.parent
sys.path.insert(0, str(HERE))
import screens  # noqa: E402

PROBE = r"""INCLUDE emu/gb/gb.fs
INCLUDE emu/gb/cartridge.fs
ALSO SM83 ALSO GB DEFINITIONS DECIMAL
\ sigma probe.fs FRAMES GAME [PPM [F:K:C ...]]: runs until LD B,B with Fibonacci or 42s, an opcode that locks the
\ CPU, or FRAMES; then prints B C D E H L, the bytes at FF80 FF81 FF82, PC and whether the CPU locked, and writes
\ the picture to PPM (- for none). F:K:C holds the keys K (as testrom.fs --press) from C cycles into frame F, for
\ 5 frames: not at the start of a frame, so that a key comes at another line each time.
: FIB? ( -- flag )
 R.BC 1+ C@ 3 = R.BC C@ 5 = AND R.DE 1+ C@ 8 = AND R.DE C@ 13 = AND R.HL 1+ C@ 21 = AND R.HL C@ 34 = AND ;
: ALL-42? ( -- flag ) R.BC @ $4242 = R.DE @ $4242 = AND R.HL @ $4242 = AND ;
VARIABLE DONE
:NONAME FIB? ALL-42? OR IF 1 DONE ! 0 RUN-LIMIT! THEN ; $40 CELLS MAIN-OPS + !
: .B ( byte -- ) 0 <# # # #> TYPE SPACE ;
CREATE PPM-NAME 256 ALLOT VARIABLE PPM# 0 PPM# !
CREATE GREYS $FF C, $AA C, $55 C, $00 C,
: WRITE-PPM ( -- )
 PPM-NAME PPM# @ W/O CREATE-FILE THROW >R
 S" P6 160 144 255" R@ WRITE-LINE THROW
 WIDTH HEIGHT * 0 DO PIXELS I + C@ GREYS + C@ DUP PAD C! DUP PAD 1+ C! PAD 2 + C! PAD 3 R@ WRITE-FILE THROW LOOP
 R> CLOSE-FILE THROW ;
16 CONSTANT MAX-PRESSES
CREATE PF MAX-PRESSES CELLS ALLOT CREATE PK MAX-PRESSES CELLS ALLOT CREATE PCY MAX-PRESSES CELLS ALLOT
VARIABLE PRESSES 0 PRESSES !
: ARG>N ( c-addr u -- n ) S>NUMBER? 0= ABORT" not a number" D>S ;
: CUT ( c-addr u -- rest-a rest-u first-a first-u ) \ at the first colon
 2DUP S" :" SEARCH 0= ABORT" F:K:C" ( a u a2 u2 ) 2SWAP 2 PICK - 2SWAP 1 /STRING 2SWAP ;
: ADD-PRESS ( c-addr u -- )
 PRESSES @ MAX-PRESSES < 0= ABORT" too many presses" PRESSES @ CELLS >R
 CUT ARG>N PF R@ + ! CUT ARG>N PK R@ + ! ARG>N PCY R> + ! 1 PRESSES +! ;
: PRESS-AT ( frame -- ) \ before the frame
 PRESSES @ 0 ?DO PF I CELLS + @ OVER = IF CYCLES @ PCY I CELLS + @ + RUN-TO PK I CELLS + @ KEYS! THEN
  PF I CELLS + @ 5 + OVER = IF 0 KEYS! THEN LOOP DROP ;
: MAIN ( -- )
 NEXT-ARG S>NUMBER? 2DROP NEXT-ARG 2>R
 NEXT-ARG DUP IF 2DUP S" -" COMPARE IF DUP PPM# ! PPM-NAME SWAP MOVE ELSE 2DROP THEN ELSE 2DROP THEN
 BEGIN NEXT-ARG DUP WHILE ADD-PRESS REPEAT 2DROP
 2R> LOAD-GAME GB-POWER-ON 0 DONE !
 0 ?DO I PRESS-AT FRAME DONE @ LOCKED @ OR IF LEAVE THEN LOOP
 PPM# @ IF WRITE-PPM THEN
 HEX ." regs " R.BC 1+ C@ .B R.BC C@ .B R.DE 1+ C@ .B R.DE C@ .B R.HL 1+ C@ .B R.HL C@ .B
 ." hram " RAM $FF80 + C@ .B RAM $FF81 + C@ .B RAM $FF82 + C@ .B
 ." pc " R.PC @ 0 <# # # # # #> TYPE ."  locked " LOCKED @ . DECIMAL CR ;
MAIN BYE
"""
FIB = '03 05 08 0D 15 22'


def for_dmg(name):
    """Mooneye's naming: no suffix, or one that names the DMG (dmg, dmgABC, or G for all DMG and MGB)."""
    m = re.search(r'-([A-Za-z0-9]+)$', name)
    if not m: return True
    s = m.group(1)
    return s.startswith('dmg') or (s.isupper() and 'G' in s)


def tests(folder, groups):
    """(group, label, kind, rom, frames, extra): kind is fib (testrom.fs), screen (testrom.fs --ppm; extra is
    (png, presses, loose)), probe-ed (wilbertpol), probe-ff82 (gbmicrotest) or probe-screen (the driver's picture,
    with keys pressed within a frame: tellinglys)."""
    out = []
    def screen(g, rom, png, frames, presses=(), loose=False, label=None):
        out.append((g, label or str(rom.relative_to(folder)), 'screen', rom, frames, (png, list(presses), loose)))
    if 'age' in groups:
        a = folder / 'age-test-roms'
        for f in sorted(a.rglob('*.gb')):
            if re.search(r'-dmg[A-Z]*C', f.stem): out.append(('age', str(f.relative_to(folder)), 'fib', f, 600, None))
        for t in ['m3-bg-bgp', 'm3-bg-lcdc', 'm3-bg-scx']:
            screen('age', a / t / f'{t}.gb', a / t / f'{t}-dmgC.png', 60)
    if 'same' in groups:
        s = folder / 'same-suite'
        for f in ['apu/div_write_trigger.gb', 'apu/div_write_trigger_10.gb', 'interrupt/ei_delay_halt.gb']:
            out.append(('same', str((s / f).relative_to(folder)), 'fib', s / f, 600, None))
    if 'gbmicrotest' in groups:
        g = folder / 'gbmicrotest'
        for f in sorted(g.glob('*.gb')):
            data = f.read_bytes()
            if b'\xe0\x82' not in data and b'\xea\x82\xff' not in data: continue  # never writes FF82
            frames = 30 if f.stem == 'is_if_set_during_ime0' else 2
            out.append(('gbmicrotest', str(f.relative_to(folder)), 'probe-ff82', f, frames, None))
    if 'wilbertpol' in groups:
        w = folder / 'mooneye-test-suite-wilbertpol'
        for f in sorted((w / 'acceptance').rglob('*.gb')) + sorted((w / 'emulator-only').rglob('*.gb')):
            if for_dmg(f.stem): out.append(('wilbertpol', str(f.relative_to(folder)), 'probe-ed', f, 7200, None))
    if 'mooneye-extra' in groups:
        for m in ['mooneye-test-suite', 'mooneye-test-suite-wilbertpol']:
            d = folder / m
            screen('mooneye-extra', d / 'madness/mgb_oam_dma_halt_sprites.gb',
                   d / 'madness/mgb_oam_dma_halt_sprites_expected.png', 120, loose=True)
            screen('mooneye-extra', d / 'manual-only/sprite_priority.gb', d / 'manual-only/sprite_priority-dmg.png', 60)
    if 'bully' in groups:
        screen('bully', folder / 'bully/bully.gb', folder / 'bully/bully.png', 30)
    if 'little-things' in groups:
        l = folder / 'little-things-gb'
        screen('little-things', l / 'firstwhite.gb', l / 'firstwhite-dmg-cgb.png', 30)
        # All eight keys, one after another, each at another point of its frame (cycles into it), as a person would.
        presses = [(60 + 20 * i, 1 << i, (7919 * (i + 1) * 5) % 70224) for i in range(8)]
        out.append(('little-things', 'little-things-gb/tellinglys.gb', 'probe-screen', l / 'tellinglys.gb',
                    presses[-1][0] + 300, (l / 'tellinglys-dmg.png', presses, False)))
    if 'strikethrough' in groups:
        screen('strikethrough', folder / 'strikethrough/strikethrough.gb', folder / 'strikethrough/strikethrough-dmg.png', 30)
    if 'turtle' in groups:
        for t in ['window_y_trigger', 'window_y_trigger_wx_offscreen']:
            d = folder / 'turtle-tests' / t
            screen('turtle', d / f'{t}.gb', d / f'{t}.png', 30)
    if 'scribbl' in groups:
        s = folder / 'scribbltests'
        for rom, png, frames in [('lycscx/lycscx.gb', 'lycscx/lycscx-cgb-dmg.png', 10),
                                 ('lycscy/lycscy.gb', 'lycscy/lycscy-cgb-dmg.png', 10),
                                 ('palettely/palettely.gb', 'palettely/palettely-dmg.png', 10),
                                 ('scxly/scxly.gb', 'scxly/scxly-dmg.png', 10),
                                 ('statcount/statcount-auto.gb', 'statcount/statcount_auto-cgb-dmg.png', 270)]:
            screen('scribbl', s / rom, s / png, frames)
    return out


def same_picture(ppm, png, loose):
    """None when the pictures are the same; loose: the same up to the greys (one shade to one grey, in order)."""
    w1, h1, p1 = screens.read_ppm(ppm); w2, h2, p2 = screens.read_png(png)
    if (w1, h1) != (w2, h2): return f'size {w1}x{h1} not {w2}x{h2}'
    if loose:
        pairs = set(zip(p1, p2)); a = {x for x, _ in pairs}; b = {y for _, y in pairs}
        if len(pairs) == len(a) == len(b) and sorted(pairs) == sorted(pairs, key=lambda p: p[1]): return None
        return f'{len(pairs)} shade pairs, not one grey a shade'
    bad = [i for i, (x, y) in enumerate(zip(p1, p2)) if x != y]
    return f'{len(bad)} pixels differ, first at {(bad[0] % w1, bad[0] // w1)}' if bad else None


def run(job):
    sigma, probe, (group, label, kind, rom, frames, extra) = job
    if kind == 'probe-screen':
        png, presses, loose = extra
        with tempfile.TemporaryDirectory() as d:
            ppm = Path(d, 'p.ppm')
            subprocess.run([sigma, probe, str(frames), str(rom), str(ppm)] + [f'{f}:{k}:{c}' for f, k, c in presses],
                           capture_output=True, cwd=ROOT, timeout=600)
            return judge_picture(group, label, ppm, png, loose, '')
    if kind.startswith('probe'):
        r = subprocess.run([sigma, probe, str(frames), str(rom)], capture_output=True, cwd=ROOT, timeout=600)
        text = r.stdout.decode('latin-1')
        m = re.search(r'regs ([0-9A-F ]{17}) hram ([0-9A-F ]{8}) pc (\w+) locked (\d)', text)
        if not m: return group, label, False, ' '.join(text.split()[-8:])
        regs, hram, pc, locked = m.groups()
        if kind == 'probe-ff82':
            r82 = hram.split()[2]
            return group, label, r82 == '01', f'FF80-82 {hram}' + ('' if r82 in ('01', 'FF') else ' (no result)')
        ok = regs == FIB and locked == '1'
        return group, label, ok, f'BCDEHL {regs} PC {pc}' + ('' if locked == '1' else ' (did not end)')
    with tempfile.TemporaryDirectory() as d:
        ppm = Path(d, 'p.ppm')
        args = [sigma, str(HERE / 'testrom.fs'), '--frames', str(frames)]
        if kind == 'screen':
            png, presses, loose = extra
            args += ['--ppm', str(ppm)]
            for f, k in presses: args += ['--press', f'{f}:{k}']
        args.append(str(rom))
        r = subprocess.run(args, capture_output=True, cwd=ROOT, timeout=600)
        text = r.stdout.decode('latin-1')
        if kind == 'fib': return group, label, '-- passed' in text, ' '.join(text.split()[-10:])
        return judge_picture(group, label, ppm, png, loose, text)


def judge_picture(group, label, ppm, png, loose, text):
    if not ppm.exists(): return group, label, False, text[-200:] or 'no picture'
    why = same_picture(ppm, png, loose)
    if why:
        keep = ROOT / '.work/screens-more'; keep.mkdir(parents=True, exist_ok=True)
        screens.write_png(str(keep / (label.replace('/', '_') + '.png')), *screens.read_ppm(ppm))
    return group, label, why is None, why or ''


def main():
    sigma, folder = shutil.which(sys.argv[1]) or str(Path(sys.argv[1]).resolve()), Path(sys.argv[2]).resolve()
    groups = sys.argv[3:] or ['age', 'same', 'gbmicrotest', 'wilbertpol', 'mooneye-extra', 'bully', 'little-things',
                              'strikethrough', 'turtle', 'scribbl']
    jobs = tests(folder, groups); passed = 0; start = time.time(); count = {}
    with tempfile.TemporaryDirectory() as d:
        probe = Path(d, 'probe.fs'); probe.write_text(PROBE)
        with ThreadPoolExecutor(8) as pool:
            for group, label, ok, text in pool.map(run, [(sigma, str(probe), j) for j in jobs]):
                passed += ok; c = count.setdefault(group, [0, 0]); c[0] += ok; c[1] += 1
                print(f"{'pass' if ok else 'FAIL'} {label}" + ('' if ok else f'  {text}'), flush=True)
    print(', '.join(f'{g} {p}/{n}' for g, (p, n) in count.items()))
    print(f'{passed} of {len(jobs)} passed ({time.time() - start:.0f} s)')


if __name__ == '__main__': main()
