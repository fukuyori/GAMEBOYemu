#!/usr/bin/env python3
"""Pictures for the tests, without other packages.
python3 emu/gb/tests/screens.py png PICTURE.ppm OUT.png           writes a PNG (to look at)
python3 emu/gb/tests/screens.py same PICTURE.ppm EXPECTED.png     exit code 0 when every pixel is the same
The PPM files are those of testrom.fs --ppm; the expected PNG files are those of c-sp/game-boy-test-roms."""
import struct, sys, zlib


def read_ppm(path):
    data = open(path, 'rb').read()
    parts = data.split(maxsplit=4)
    w, h = int(parts[1]), int(parts[2])
    pixels = parts[4]
    return w, h, [tuple(pixels[i:i + 3]) for i in range(0, w * h * 3, 3)]


def read_png(path):
    data = open(path, 'rb').read()
    assert data[:8] == b'\x89PNG\r\n\x1a\n', 'not a PNG'
    pos, idat, palette = 8, b'', None
    while pos < len(data):
        n, kind = struct.unpack('>I4s', data[pos:pos + 8]); body = data[pos + 8:pos + 8 + n]; pos += 12 + n
        if kind == b'IHDR': w, h, depth, ctype, _, _, interlace = struct.unpack('>IIBBBBB', body)
        elif kind == b'PLTE': palette = [tuple(body[i:i + 3]) for i in range(0, len(body), 3)]
        elif kind == b'IDAT': idat += body
    assert interlace == 0, 'interlaced PNG'
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[ctype]
    bpp = max(1, channels * depth // 8); stride = (w * channels * depth + 7) // 8
    raw = zlib.decompress(idat); rows = []; prev = bytearray(stride); pos = 0
    for _ in range(h):
        f = raw[pos]; line = bytearray(raw[pos + 1:pos + 1 + stride]); pos += 1 + stride
        for i in range(stride):
            a = line[i - bpp] if i >= bpp else 0; b = prev[i]; c = prev[i - bpp] if i >= bpp else 0
            if f == 1: line[i] = (line[i] + a) & 255
            elif f == 2: line[i] = (line[i] + b) & 255
            elif f == 3: line[i] = (line[i] + (a + b) // 2) & 255
            elif f == 4:
                p = a + b - c; pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[i] = (line[i] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(line); prev = line
    out = []
    for line in rows:
        if depth == 8:
            for x in range(w):
                px = line[x * channels:(x + 1) * channels]
                if ctype == 0: out.append((px[0],) * 3)
                elif ctype == 3: out.append(palette[px[0]])
                elif ctype == 4: out.append((px[0],) * 3)
                else: out.append(tuple(px[:3]))
        else:  # palette or grey with fewer bits
            for x in range(w):
                bit = x * depth; v = (line[bit // 8] >> (8 - depth - bit % 8)) & ((1 << depth) - 1)
                out.append(palette[v] if ctype == 3 else ((v * 255 // ((1 << depth) - 1)),) * 3)
    return w, h, out


def write_png(path, w, h, pixels):
    raw = b''.join(b'\0' + bytes(c for p in pixels[y * w:(y + 1) * w] for c in p) for y in range(h))
    chunk = lambda k, b: struct.pack('>I', len(b)) + k + b + struct.pack('>I', zlib.crc32(k + b) & 0xffffffff)
    open(path, 'wb').write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0))
                           + chunk(b'IDAT', zlib.compress(raw)) + chunk(b'IEND', b''))


def main():
    what, a, b = sys.argv[1:4]
    if what == 'png':
        write_png(b, *read_ppm(a)); return
    w1, h1, p1 = read_ppm(a); w2, h2, p2 = read_png(b)
    if (w1, h1) != (w2, h2): print(f'size {w1}x{h1} not {w2}x{h2}'); sys.exit(1)
    bad = [(i % w1, i // w1) for i, (x, y) in enumerate(zip(p1, p2)) if x != y]
    if bad: print(f'{len(bad)} pixels differ, first at {bad[0]}'); sys.exit(1)
    print('same')


if __name__ == '__main__': main()
