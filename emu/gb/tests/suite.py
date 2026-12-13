#!/usr/bin/env python3
"""Runs the test ROMs of c-sp/game-boy-test-roms (not in this repository) that apply to a DMG (A, B or C).
From the repository root: python3 emu/gb/tests/suite.py SIGMA FOLDER [GROUP ...]
FOLDER is the release (such as roms/game-boy-test-roms-v7.0). GROUP: blargg, mooneye, acid, mealybug (default all).
Prints one line a ROM and a count; the pictures of failed screen tests go to .work/screens."""
import re, shutil, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent


def for_dmg(name):
    """Mooneye's naming: no suffix, or one that names the DMG A/B/C (dmgABC, or G for all DMG and MGB)."""
    m = re.search(r'-([A-Za-z0-9]+)$', name)
    if not m: return True
    s = m.group(1)
    return 'dmgABC' in s or (s.isupper() and 'G' in s)


def tests(folder, groups):
    out = []
    if 'blargg' in groups:
        b = folder / 'blargg'
        for f in ['cpu_instrs/cpu_instrs.gb', 'instr_timing/instr_timing.gb', 'mem_timing/mem_timing.gb',
                  'mem_timing-2/mem_timing.gb']:
            out.append(('blargg', b / f, None, 4000))
        out.append(('screen', b / 'halt_bug.gb', b / 'halt_bug-dmg-cgb.png', 200))
        out.append(('blargg', b / 'oam_bug/oam_bug.gb', None, 2000))
        out.append(('blargg', b / 'dmg_sound/dmg_sound.gb', None, 2400))
    if 'mooneye' in groups:
        m = folder / 'mooneye-test-suite'
        for f in sorted((m / 'acceptance').rglob('*.gb')) + sorted((m / 'emulator-only').rglob('*.gb')):
            if for_dmg(f.stem): out.append(('mooneye', f, None, 7200))
    if 'acid' in groups:
        out.append(('screen', folder / 'dmg-acid2/dmg-acid2.gb', folder / 'dmg-acid2/dmg-acid2-dmg.png', 100))
    if 'mealybug' in groups:
        mb = folder / 'mealybug-tearoom-tests'
        for f in sorted(mb.rglob('*.gb')):
            png = f.with_name(f.stem + '_dmg_blob.png')
            if png.exists(): out.append(('screen', f, png, 60))
    return out


def run(job):
    sigma, (kind, rom, png, frames) = job
    with tempfile.TemporaryDirectory() as d:
        ppm = Path(d, 'p.ppm')
        args = [sigma, str(HERE / 'testrom.fs'), '--frames', str(frames)] + (['--ppm', str(ppm)] if png else []) + [str(rom)]
        r = subprocess.run(args, capture_output=True, cwd=HERE.parent.parent.parent)
        text = r.stdout.decode('latin-1')
        if kind == 'screen':
            if not ppm.exists(): return rom, False, text[-200:]
            s = subprocess.run([sys.executable, str(HERE / 'screens.py'), 'same', str(ppm), str(png)], capture_output=True, text=True)
            ok = s.returncode == 0
            if not ok:
                keep = Path('.work/screens'); keep.mkdir(parents=True, exist_ok=True)
                subprocess.run([sys.executable, str(HERE / 'screens.py'), 'png', str(ppm), str(keep / (rom.stem + '.png'))])
            return rom, ok, s.stdout.strip()
        return rom, '-- passed' in text, ' '.join(text.split()[-8:])


def main():
    sigma, folder = shutil.which(sys.argv[1]) or str(Path(sys.argv[1]).resolve()), Path(sys.argv[2]).resolve()
    groups = sys.argv[3:] or ['blargg', 'mooneye', 'acid', 'mealybug']
    jobs = tests(folder, groups); passed = 0
    with ThreadPoolExecutor(8) as pool:
        for rom, ok, text in pool.map(run, [(sigma, j) for j in jobs]):
            passed += ok
            print(f"{'pass' if ok else 'FAIL'} {rom.relative_to(folder)}" + ('' if ok else f'  {text}'), flush=True)
    print(f'{passed} of {len(jobs)} passed')


if __name__ == '__main__': main()
