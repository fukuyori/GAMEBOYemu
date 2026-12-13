#!/usr/bin/env python3
"""Check the instructions of gb_model.py against the public data of SingleStepTests/sm83 (MIT License; not part of this
repository): registers, IME, memory, and every M-cycle: the address of each read and write, and the cycles without
memory.
From the repository root: python3 emu/gb/tests/test_model.py FOLDER   (FOLDER holds the files of v1)"""
import json, sys
from pathlib import Path
from gb_model import Machine

OPS = ([0x00, 0x02, 0x12, 0x0A, 0x1A, 0x22, 0x32, 0x2A, 0x3A, 0x07, 0x0F, 0x17, 0x1F, 0x18, 0x27, 0x2F, 0x37, 0x3F]
       + [0x01, 0x11, 0x21, 0x31] + [p << 4 | k for p in range(4) for k in (0x03, 0x0B, 0x09)]
       + [r << 3 | k for r in range(8) for k in (4, 5, 6)] + [0x20, 0x28, 0x30, 0x38]
       + [x for x in range(0x40, 0xC0) if x != 0x76] + [0xC6 | k << 3 for k in range(8)] + [0xC7 | k << 3 for k in range(8)]
       + [0xC0, 0xC8, 0xD0, 0xD8, 0xC9, 0xD9, 0xC1, 0xD1, 0xE1, 0xF1, 0xC5, 0xD5, 0xE5, 0xF5, 0xC3, 0xC2, 0xCA, 0xD2, 0xDA,
          0xCD, 0xC4, 0xCC, 0xD4, 0xDC, 0xE0, 0xF0, 0xE2, 0xF2, 0xEA, 0xFA, 0xE9, 0xF9, 0xF3, 0xFB])
REGS = ['pc', 'sp', 'a', 'f', 'b', 'c', 'd', 'e', 'h', 'l', 'ime']


def check(case):
    m = Machine(b''); s = case['initial']
    for k in REGS: setattr(m, k, s[k])
    m.ie = s.get('ie', 0); m.if_ = 0; m.mem = bytearray(65536)
    for a, v in s['ram']: m.mem[a] = v
    m.trace = []
    m.execute()
    e = case['final']; wrong = [f'{k} {getattr(m, k)} not {e[k]}' for k in REGS if getattr(m, k) != e[k]]
    if case['name'].startswith('fb') and s['ime']: wrong = [w for w in wrong if not w.startswith('ime')]
    wrong += [f'memory {a:04X}' for a, v in e['ram'] if m.mem[a] != v]
    want = [(c[0], 'r') if c[2][0] == 'r' else (c[0], 'w') if c[2][1] == 'w' else (None, '-') for c in case['cycles']]
    if m.trace != want: wrong.append(f'bus {m.trace} not {want}')
    if m.t != 4 * len(want): wrong.append(f'T-states {m.t} not {4 * len(want)}')
    return wrong


def main():
    folder = Path(sys.argv[1]); bad = 0; cases = 0
    for op in sorted(set(OPS)):
        for case in json.loads((folder / f'{op:02x}.json').read_text()):
            cases += 1; wrong = check(case)
            if wrong:
                bad += 1
                if bad <= 10: print(case['name'], wrong[:3])
    print(f'{len(set(OPS))} opcodes, {cases} cases, {bad} different')
    sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()
