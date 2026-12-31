#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Writes AvifFixtures.g.cs: small AV1 and AVIF files made from pictures that this script draws, with what a second decoder gives for them.

usage: avif_fixtures.py <new directory for the files in between>

It runs aomenc (libaom 3.15.3), avifenc and avifdec (libavif 1.4.2) and dav1d (1.5.3) as programs. The planes of the .obu files are those of
dav1d, bit by bit; the pixels of the .avif files are those of avifdec with bilinear chroma. The commands are kept in the comments of the
result.
"""
import base64, hashlib, math, os, struct, subprocess, sys, zlib

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'AvifFixtures.g.cs')
WORK = sys.argv[1]
os.makedirs(WORK)
state = 1


def rnd():
    global state
    state = (state * 1103515245 + 12345) & 0x7FFFFFFF
    return state >> 16


def draw(w, h, kind):
    """RGB pixels from 0 to 1."""
    global state
    state = w * 31 + h * 7 + len(kind)
    blobs = [(rnd() % w, rnd() % h, 6 + rnd() % (w // 3), rnd() % 256, rnd() % 256, rnd() % 256) for _ in range(6)]
    colors = [(rnd() % 256, rnd() % 256, rnd() % 256) for _ in range(6)]
    if kind == 'columns':
        return repeat_columns(w, h)
    pixels = []
    for y in range(h):
        for x in range(w):
            if kind == 'screen':
                glyph = (x // 3) * 5 + (y // 4) * 11 + (x // 24) * (y // 16) * 7
                c = colors[((glyph * 2654435761) >> 7) % 3] if (y // 16) % 2 == 0 and (x // 8) % 3 else colors[3 + (x // 40 + y // 32) % 3]
            else:
                c = (x * 200 / w + y * 50 / h, 60 + y * 120 / h, 180 - x * 110 / w)
                for bx, by, br, r, g, b in blobs:
                    d = math.hypot(x - bx, y - by)
                    if d < br:
                        c = (r * .7 + c[0] * .3 + 10 * math.sin(d / 2), g * .6 + c[1] * .4, b * .6 + c[2] * .4)
                if kind == 'photo':
                    n = rnd() % 13 - 6
                    c = (c[0] + n, c[1] + n / 3, c[2] - n / 3)
            pixels.append(tuple(min(1, max(0, v / 255)) for v in c))
    return pixels


def repeat_columns(w, h):
    """Blocks that the right edge of the picture cuts, and in the last 128 rows the same blocks whole, with the last column repeated."""
    tiles = [[[(20, 90, 170, 240)[rnd() % 4] / 255 for _ in range(3)] for _ in range(256)] for _ in range(3)]
    edge, gray, pixels = w // 16 * 16, (128 / 255,) * 3, []
    for y in range(h):
        for x in range(w):
            first = y < 128
            column = x - edge if first else min(x % 16, w - 1 - edge)
            shown = x >= edge if first else y >= h - 128 and x // 16 % 3 == 1
            pixels.append(tuple(tiles[k][(y + y // 16 % 8 * 3) % 16 * 16 + column][k] for k in range(3)) if shown else gray)
    return pixels


def y4m(name, w, h, chroma, bits, kind):
    """The channels are used as Y, U and V as they are."""
    pixels = draw(w, h, kind)
    sx, sy = {'420': (1, 1), '422': (1, 0), '444': (0, 0), 'mono': (0, 0)}[chroma]
    tag = 'mono' if chroma == 'mono' else {'420': '420jpeg'}.get(chroma, chroma) if bits == 8 else f'{chroma}p{bits}'
    path = os.path.join(WORK, name + '.y4m')
    with open(path, 'wb') as f:
        f.write(f'YUV4MPEG2 W{w} H{h} F25:1 Ip A1:1 C{tag} XCOLORRANGE=FULL\nFRAME\n'.encode())
        for k in range(1 if chroma == 'mono' else 3):
            ax, ay = (sx, sy) if k else (0, 0)
            for y in range((h + ay) >> ay):
                for x in range((w + ax) >> ax):
                    v = round(pixels[min(h - 1, y << ay) * w + min(w - 1, x << ax)][k] * ((1 << bits) - 1))
                    f.write(v.to_bytes(1 if bits == 8 else 2, 'little'))
    return path


def png(name, w, h, kind, alpha=False, bits=8):
    pixels = draw(w, h, kind)
    raw = b''
    for y in range(h):
        raw += b'\0'
        for x in range(w):
            c = pixels[y * w + x] + ((min(1, (x + y) / (w + h - 2) * 1.2),) if alpha else ())
            raw += b''.join(round(v * ((1 << bits) - 1)).to_bytes(bits // 8, 'big') for v in c)
    chunk = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    path = os.path.join(WORK, name + '.png')
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, bits, 6 if alpha else 2, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw)) + chunk(b'IEND', b''))
    return path


def read_png(path):
    data = open(path, 'rb').read()
    at, idat = 8, b''
    while at < len(data):
        n, t = struct.unpack('>I4s', data[at:at + 8])
        if t == b'IHDR':
            w, h, bits, kind = struct.unpack('>IIBB', data[at + 8:at + 18])
        if t == b'IDAT':
            idat += data[at + 8:at + 8 + n]
        at += n + 12
    step = {0: 1, 2: 3, 4: 2, 6: 4}[kind] * bits // 8
    raw, out, last = zlib.decompress(idat), bytearray(), bytearray(w * step)
    for y in range(h):
        line = bytearray(raw[y * (w * step + 1) + 1:(y + 1) * (w * step + 1)])
        f = raw[y * (w * step + 1)]
        for i in range(len(line)):
            a, b, c = line[i - step] if i >= step else 0, last[i], last[i - step] if i >= step else 0
            p = a + b - c
            paeth = min((a, b, c), key=lambda v: abs(p - v))
            line[i] = (line[i] + [0, a, b, (a + b) // 2, paeth][f]) & 255
        out += line
        last = line
    return w, h, bits, step * 8 // bits, bytes(out)


def run(*args):
    subprocess.run(args, check=True, capture_output=True)


Q = '--end-usage=q --cq-level='
PLANES = [
    # name, width, height, chroma, bits, kind, options
    ('Common420', 107, 83, '420', 8, 'photo', '--cpu-used=1 --enable-cdef=1 ' + Q + '45'),
    ('Fine420', 70, 61, '420', 8, 'photo', '--cpu-used=0 --enable-restoration=1 ' + Q + '12'),
    ('Common422', 77, 69, '422', 8, 'photo', '--profile=2 --cpu-used=1 --enable-cdef=1 ' + Q + '40'),
    ('Common444', 77, 69, '444', 8, 'photo', '--profile=1 --cpu-used=1 --enable-cdef=1 ' + Q + '40'),
    ('Mono', 77, 69, 'mono', 8, 'photo', '--monochrome --cpu-used=1 --enable-cdef=1 ' + Q + '40'),
    ('Ten420', 77, 69, '420', 10, 'photo', '--bit-depth=10 --cpu-used=1 --enable-cdef=1 ' + Q + '40'),
    ('Ten444', 77, 69, '444', 10, 'photo', '--profile=1 --bit-depth=10 --cpu-used=1 --enable-cdef=1 ' + Q + '40'),
    ('Twelve420', 77, 69, '420', 12, 'photo', '--profile=2 --bit-depth=12 --cpu-used=1 --enable-cdef=1 ' + Q + '40'),
    ('Lossless420', 45, 37, '420', 8, 'photo', '--cpu-used=1 --lossless=1'),
    ('Lossless422', 45, 37, '422', 10, 'smooth', '--profile=2 --bit-depth=10 --cpu-used=1 --lossless=1'),
    ('Palette', 120, 96, '420', 8, 'screen', '--cpu-used=1 --tune-content=screen --enable-intrabc=0 ' + Q + '20'),
    ('BlockCopy', 200, 136, '420', 8, 'screen', '--cpu-used=1 --tune-content=screen ' + Q + '20'),
    ('BlockCopyLossless', 200, 136, '444', 8, 'screen', '--profile=1 --cpu-used=1 --tune-content=screen --lossless=1'),
    ('BlockCopyColumns', 186, 256, '420', 8, 'columns', '--cpu-used=1 --tune-content=screen --enable-palette=0 ' + Q + '45'),
    ('SmoothPalette', 160, 130, '420', 8, 'smooth', '--cpu-used=2 --tune-content=screen ' + Q + '30'),
    ('Superblock128', 200, 170, '420', 8, 'smooth', '--cpu-used=0 --sb-size=128 --enable-cdef=1 ' + Q + '55'),
    ('Tiles', 256, 192, '420', 8, 'smooth', '--cpu-used=4 --tile-columns=1 --tile-rows=1 --sb-size=64 ' + Q + '45'),
    ('SuperResolution', 211, 131, '420', 8, 'photo', '--cpu-used=2 --superres-mode=1 --superres-denominator=13 --superres-kf-denominator=13 --enable-cdef=1 ' + Q + '45'),
    ('QuantizerMatrix', 107, 83, '420', 8, 'photo', '--cpu-used=1 --enable-qm=1 --qm-min=2 --qm-max=9 ' + Q + '35'),
    ('DeltaQuantizer', 200, 170, '420', 8, 'photo', '--allintra --cpu-used=2 --deltaq-mode=3 --delta-lf-mode=1 ' + Q + '50'),
    ('Segments', 200, 170, '420', 8, 'photo', '--cpu-used=2 --aq-mode=1 ' + Q + '50'),
    ('ReducedTransforms', 107, 83, '420', 8, 'photo', '--allintra --cpu-used=1 --reduced-tx-type-set=1 ' + Q + '35'),
    ('FixedProbabilities', 107, 83, '420', 8, 'photo', '--allintra --cpu-used=1 --cdf-update-mode=0 ' + Q + '45'),
    ('Grain', 107, 83, '420', 8, 'smooth', '--cpu-used=3 --film-grain-test=3 ' + Q + '45'),
    ('TenGrain', 107, 83, '420', 10, 'smooth', '--bit-depth=10 --cpu-used=3 --film-grain-test=7 ' + Q + '45'),
    ('FullGrain', 107, 83, '444', 8, 'smooth', '--profile=1 --cpu-used=3 --film-grain-test=13 ' + Q + '45'),
]
PIXELS = [
    # name, width, height, kind, alpha, bits of the source, options
    ('Plain', 48, 40, 'smooth', False, 8, '-q 80 -y 420'),
    ('Full', 48, 40, 'smooth', False, 8, '-q 80 -y 444'),
    ('Limited', 48, 40, 'smooth', False, 8, '-q 80 -y 422 -r limited --cicp 1/13/1'),
    ('Exact', 32, 24, 'photo', False, 8, '--lossless'),
    ('Gray', 48, 40, 'smooth', False, 8, '-q 80 -y 400'),
    ('Alpha', 48, 40, 'smooth', True, 8, '-q 80 --qalpha 90 -y 444'),
    ('Premultiplied', 48, 40, 'smooth', True, 8, '-q 95 --qalpha 100 -y 444 --premultiply'),
    ('Deep', 48, 40, 'smooth', False, 16, '-q 80 -y 444 -d 10'),
    ('DeepAlpha', 48, 40, 'smooth', True, 16, '-q 80 -y 420 -d 12'),
    ('Pq', 48, 40, 'smooth', False, 16, '-q 80 -y 444 -d 10 --cicp 9/16/9 --clli 1000,400'),
    ('Hlg', 48, 40, 'smooth', False, 16, '-q 80 -y 444 -d 10 --cicp 9/18/9'),
    ('Grid', 256, 160, 'smooth', False, 8, '-q 40 -y 444 --grid 2x1'),
    ('Turned', 48, 40, 'smooth', False, 8, '-q 80 -y 444 --irot 1 --imir 0'),
    ('Cropped', 48, 40, 'smooth', False, 8, '-q 80 -y 444 --clap 32,1,24,1,2,1,-3,1'),
]


def text(value):
    value = base64.b64encode(value).decode()
    return '\n        + '.join(f'"{value[i:i + 160]}"' for i in range(0, len(value), 160))


with open(OUT, 'w', newline='\n') as f:
    f.write('// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n// <auto-generated/>\n// Written by avif_fixtures.py. Do not edit.\n')
    f.write('namespace PowerSharp.Imaging.Tests.Codecs.Avif;\n\n')
    f.write('/// <summary>Small AV1 and AVIF files with what a second decoder gives for them.</summary>\ninternal static class AvifFixtures\n{\n')
    for name, w, h, chroma, bits, kind, options in PLANES:
        source, obu, yuv = y4m(name, w, h, chroma, bits, kind), os.path.join(WORK, name + '.obu'), os.path.join(WORK, name + '.yuv')
        run('aomenc', '--obu', '--limit=1', '--threads=1', *options.split(), '-o', obu, source)
        run('dav1d', '--quiet', '-i', obu, '--muxer', 'yuv', '-o', yuv)
        data, planes = open(obu, 'rb').read(), open(yuv, 'rb').read()
        print(name, len(data))
        f.write(f'    // aomenc --obu --limit=1 --threads=1 {options}\n    public const string {name} =\n        {text(data)};\n\n')
        f.write(f'    public const string {name}Hash = "{hashlib.sha256(planes).hexdigest()}";\n\n')
    for name, w, h, kind, alpha, bits, options in PIXELS:
        source, avif, back = png(name, w, h, kind, alpha, bits), os.path.join(WORK, name + '.avif'), os.path.join(WORK, name + '.back.png')
        run('avifenc', '-s', '4', '-j', '1', *options.split(), source, avif)
        run('avifdec', '-u', 'bilinear', avif, back)
        data, pixels = open(avif, 'rb').read(), read_png(back)
        print(name, len(data), pixels[:4])
        f.write(f'    // avifenc -s 4 -j 1 {options}; {pixels[0]} by {pixels[1]}, {pixels[2]} bits, {pixels[3]} channels\n    public const string {name}File =\n        {text(data)};\n\n')
        f.write(f'    public const string {name}Pixels =\n        {text(zlib.compress(pixels[4], 9)[2:-4])};\n\n')
    f.write('}\n')
print(os.path.getsize(OUT))
