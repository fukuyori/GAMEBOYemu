#!/usr/bin/env python3
"""Run gambatte's DMG tests of a folder (the files with dmg08 in their names) for 15 frames each, as its test runner
does, and judge them by their names (c-sp/game-boy-test-roms, gambatte/game-boy-test-roms-howto.md):
_outaudio1 / _outaudio0: sound must be heard / must not be (testrom.fs --audio);
_out<hex>: the screen shows the number in its top-left tiles, one 8x8 tile a digit.
The glyphs of the digits are not taken from gambatte's source: they are learnt from the screens, each digit's glyph
being the tile seen most often where the names say it should be. A test passes when its tiles are those glyphs.
From the repository root: python3 emu/gb/tests/gambatte.py SIGMA FOLDER  (e.g. roms/.../gambatte/sound)"""
import re, shutil, subprocess, sys, tempfile
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent


def want(name):
    """The DMG's answer: the out... right after dmg08 (alone or shared with cgb04c); None when the name gives none
    (an x before out marks a result that is not known)."""
    m = re.search(r'dmg08(?:_cgb04c)?_out(audio[01]|[0-9A-F]+)[._]', name)
    return m.group(1) if m else None


def run(sigma, rom, d):
    ppm = Path(d, rom.stem + '.ppm')
    r = subprocess.run([sigma, str(HERE / 'testrom.fs'), '--audio', '--frames', '15', '--ppm', str(ppm), str(rom)],
                       capture_output=True, cwd=HERE.parent.parent.parent, timeout=300)
    text = r.stdout.decode('latin-1')
    audio = 'heard' if 'audio: heard' in text else 'silent' if 'audio: silent' in text else '?'
    tiles = []
    if ppm.exists():
        px = ppm.read_bytes()[-160 * 144 * 3:]
        for t in range(4):
            tiles.append(tuple(px[((y * 160) + t * 8 + x) * 3] < 128 for y in range(8) for x in range(8)))
    return rom, audio, tiles


def main():
    sigma = shutil.which(sys.argv[1]) or str(Path(sys.argv[1]).resolve())
    roms = sorted(f for f in Path(sys.argv[2]).rglob('*') if 'dmg08' in f.name and f.suffix in ('.gb', '.gbc'))
    with tempfile.TemporaryDirectory() as d, ThreadPoolExecutor(8) as pool:
        results = list(pool.map(lambda f: run(sigma, f, d), roms))
    seen = {}
    for rom, audio, tiles in results:
        w = want(rom.name)
        if w and not w.startswith('audio'):
            for digit, tile in zip(w, tiles): seen.setdefault(digit, Counter())[tile] += 1
    glyph = {digit: c.most_common(1)[0][0] for digit, c in seen.items()}
    passed = judged = 0
    for rom, audio, tiles in results:
        w = want(rom.name)
        if w is None: continue
        judged += 1
        if w.startswith('audio'): ok = audio == ('heard' if w == 'audio1' else 'silent'); got = audio
        else:
            ok = all(glyph.get(dg) == t for dg, t in zip(w, tiles))
            got = ''.join(next((k for k, v in glyph.items() if v == t), '?') for t in tiles[:len(w)])
        passed += ok
        if not ok: print(f'failed {rom.name}: {got}')
    print(f'{passed} of {judged} passed ({len(results) - judged} without a known DMG result)')
    sys.exit(0 if passed == judged else 1)


if __name__ == '__main__':
    main()
