#!/usr/bin/env python3
"""Run the data of https://github.com/SingleStepTests/sm83 (MIT License; not part of this repository) on emu/sm83.
From the repository root: python3 emu/sm83/tests/public.py SIGMA FOLDER [NAME ...]   (FOLDER holds the files of v1;
NAME is a file name without .json, such as 3e or "cb 46")
Compares the registers, IME, the state after EI, memory, the number of M-cycles, and every memory access: read or
write, address, data and the M-cycle it is in. HALT (76) and STOP (10): the data count 3 M-cycles, which come from
the next instructions of the emulator that made them, so only the state and memory are compared. EI (FB) with IME
already 1: the data mark EI as waiting, but nothing waits then (the next instruction can be interrupted), so ei is
not compared there."""
import json, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

KEYS = ['pc', 'sp', 'a', 'f', 'b', 'c', 'd', 'e', 'h', 'l', 'ime', 'ei']


def run(job):
    sigma, path = job; cases = json.loads(path.read_text()); lines = []
    for c in cases:
        i = c['initial']; ram = i['ram']
        lines.append(' '.join(f'{v} {a}' for a, v in ram) + f' {len(ram)} M')
        lines.append(' '.join(str(i[k]) for k in KEYS[:11]) + ' REGS GO')
        lines.append(' '.join(str(a) for a, _ in reversed(c['final']['ram'])) + f" {len(c['final']['ram'])} M?")
    with tempfile.TemporaryDirectory() as d:
        f = Path(d, 'cases.fs'); f.write_text('\n'.join(lines) + '\n')
        r = subprocess.run([sigma, 'emu/sm83/tests/steps.fs', '-e', f'INCLUDE {f}', '-e', 'BYE'], capture_output=True, text=True)
    got = r.stdout.splitlines(); bad = 0; first = ''
    timeless = path.stem in ('76', '10')
    for c, line in zip(cases, got):
        bus, _, state = line.partition(' = '); w = bus.split()
        events = [(w[n], int(w[n + 1]), int(w[n + 2]), int(w[n + 3])) for n in range(0, len(w), 4)]
        s = state.split(); e = c['final']
        want = [str(e.get(k, 0)) for k in KEYS] + [str(len(c['cycles']))] + [str(v) for _, v in e['ram']] + ['0']
        names = KEYS + ['cycles']
        skip = {'cycles'} if timeless else {'ei'} if path.stem == 'fb' and c['initial']['ime'] else set()
        problems = [f'{k} {g} not {x}' for k, g, x in zip(names, s, want) if g != x and k not in skip]
        if s[len(names):] != want[len(names):]: problems.append('memory')
        if not problems and not timeless:
            expected = [('r' if k == 'r-m' else 'w', a, v, n) for n, (a, v, k) in enumerate(c['cycles']) if k in ('r-m', '-wm')]
            if events != expected: problems.append(f'bus {events} not {expected}')
        if problems: bad += 1; first = first or f"{c['name']}: " + '; '.join(problems[:4])
    if len(got) != len(cases): bad += len(cases) - len(got); first = first or (r.stdout[-300:] + r.stderr[-300:])
    return path.stem, len(cases), bad, first


def main():
    sigma, folder = str(Path(sys.argv[1]).resolve()), Path(sys.argv[2])
    files = [folder / f'{n}.json' for n in sys.argv[3:]] or sorted(folder.glob('*.json'))
    total = wrong = 0; bad_files = 0
    with ThreadPoolExecutor(8) as pool:
        for name, n, bad, text in pool.map(run, [(sigma, f) for f in files]):
            total += n; wrong += bad
            if bad: bad_files += 1; print(f'{name}: {bad} of {n} different. {text[:400]}', flush=True)
    print(f'{len(files)} files, {total} cases, {wrong} different in {bad_files} files')
    sys.exit(wrong != 0)


if __name__ == '__main__': main()
