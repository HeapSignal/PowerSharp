#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Writes HeicFixtures.g.cs: small HEVC and HEIC files made from drawn pictures, with what a second decoder gives for them.

usage: heic_fixtures.py <new directory for the files in between>

It runs on macOS only: x265 (4.2) and ImageIO encode, ffmpeg (8.1.2) gives the planes, and ImageIO gives the pixels, or confirms the
computation that does where it places chroma otherwise than the standard. The checksums that x265
writes into its streams have to agree with ffmpeg. The pictures are those of avif_fixtures.py, whose first part is used here. The files of
HevcSyntaxFixtures.g.cs come from elsewhere; see there.
"""
import base64, hashlib, os, struct, subprocess, sys, zlib

HERE = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(HERE, '..', 'Avif', 'avif_fixtures.py')) as f:
    exec(f.read().split('\nQ = ')[0])  # draw, y4m, png, run
OUT = os.path.join(HERE, 'HeicFixtures.g.cs')
IO = os.path.join(WORK, 'io')

SWIFT = r'''
import Foundation
import ImageIO
import CoreGraphics
let a = CommandLine.arguments
let s = CGImageSourceCreateWithURL(URL(fileURLWithPath: a[2]) as CFURL, nil)!
let i = CGImageSourceCreateImageAtIndex(s, 0, nil)!
if a[1] == "encode" {
  let d = CGImageDestinationCreateWithURL(URL(fileURLWithPath: a[3]) as CFURL, "public.heic" as CFString, 1, nil)!
  CGImageDestinationAddImage(d, i, [kCGImageDestinationLossyCompressionQuality: Double(a[4])!, kCGImagePropertyOrientation: Int(a[5])!] as CFDictionary)
  precondition(CGImageDestinationFinalize(d))
} else {
  let bits = Int(a[4])!, w = i.width, h = i.height
  var data = Data(count: w * h * bits / 2)
  let space = i.colorSpace!.model == .monochrome ? CGColorSpace(name: CGColorSpace.sRGB)! : i.colorSpace!
  let alpha = !(i.alphaInfo == .none || i.alphaInfo == .noneSkipLast || i.alphaInfo == .noneSkipFirst)
  data.withUnsafeMutableBytes { p in
    let info = (alpha ? CGImageAlphaInfo.premultipliedLast.rawValue : CGImageAlphaInfo.noneSkipLast.rawValue) | (bits == 16 ? CGBitmapInfo.byteOrder16Big.rawValue : 0)
    let c = CGContext(data: p.baseAddress, width: w, height: h, bitsPerComponent: bits, bytesPerRow: w * bits / 2, space: space, bitmapInfo: info)!
    c.setBlendMode(.copy)
    c.interpolationQuality = .none
    c.draw(i, in: CGRect(x: 0, y: 0, width: w, height: h))
  }
  try! data.write(to: URL(fileURLWithPath: a[3]))
  print(w, h, i.bitsPerComponent, alpha, space.name ?? "?" as CFString)
}
'''


def box(kind, *parts):
    data = b''.join(parts)
    return struct.pack('>I4s', len(data) + 8, kind.encode()) + data


def full(kind, version, flags, *parts):
    return box(kind, struct.pack('>I', version << 24 | flags), *parts)


def units(stream):
    out = []
    for part in stream.replace(b'\0\0\0\1', b'\0\0\1').split(b'\0\0\1')[1:]:
        out.append(part)
    return out


def configuration(stream):
    """The hvcC box and the item: parameter sets go to the box, slices to the item."""
    sets, item = {}, b''
    for u in units(stream):
        kind = u[0] >> 1 & 63
        if kind in (32, 33, 34):
            sets.setdefault(kind, []).append(u)
        elif kind < 32:
            item += struct.pack('>I', len(u)) + u
    sps = sets[33][0].replace(b'\0\0\3', b'\0\0')
    chroma = stream_chroma(sps)
    head = b'\1' + sps[3:15] + struct.pack('>HBBBBHB', 0xF000, 0xFC, 0xFC | chroma[0], 0xF8 | chroma[1], 0xF8 | chroma[2], 0, 0x0F)
    arrays = b''.join(bytes([0x80 | k]) + struct.pack('>H', len(v)) + b''.join(struct.pack('>H', len(u)) + u for u in v) for k, v in sorted(sets.items()))
    return box('hvcC', head, bytes([len(sets)]), arrays), item


def stream_chroma(sps):
    bits = ''.join(f'{b:08b}' for b in sps[15:])
    at = 0

    def ue():
        nonlocal at
        n = 0
        while bits[at] == '0':
            at, n = at + 1, n + 1
        v = int(bits[at:at + n + 1], 2) - 1
        at += n + 1
        return v
    ue()
    chroma = ue()
    if chroma == 3:
        at += 1
    ue(), ue()
    at += 1
    if bits[at - 1] == '1':
        ue(), ue(), ue(), ue()
    return chroma, ue(), ue()


def container(items, properties, primary, references, inner=b''):
    """items: id, type, data, or None for data in idat; properties: id to boxes."""
    ftyp = box('ftyp', b'heic\0\0\0\0mif1heic')
    shared, table = [], b''
    for k, boxes in properties.items():
        indexes = b''
        for b in boxes:
            if b not in shared:
                shared.append(b)
            essential = 0x80 if b[4:8] in (b'hvcC', b'irot', b'imir', b'clap') else 0
            indexes += bytes([essential | shared.index(b) + 1])
        table += struct.pack('>HB', k, len(boxes)) + indexes

    def meta(offset):
        places = b''
        for k, kind, data in items:
            places += struct.pack('>HHHHII', k, 1 if data is None else 0, 0, 1, 0 if data is None else offset, len(inner) if data is None else len(data))
            offset += 0 if data is None else len(data)
        return full(
            'meta', 0, 0,
            full('hdlr', 0, 0, b'\0\0\0\0pict' + bytes(13)),
            full('pitm', 0, 0, struct.pack('>H', primary)),
            full('iloc', 1, 0, struct.pack('>HH', 0x4400, len(items)), places),
            full('iinf', 0, 0, struct.pack('>H', len(items)), *(full('infe', 2, 0, struct.pack('>HH4s', k, 0, kind.encode()), b'\0') for k, kind, _ in items)),
            full('iref', 0, 0, *(box(kind, struct.pack('>HH', a, len(b)), *(struct.pack('>H', v) for v in b)) for kind, a, b in references)) if references else b'',
            box('iprp', box('ipco', *shared), full('ipma', 0, 0, struct.pack('>I', len(properties)), table)),
            box('idat', inner) if inner else b'')
    data = b''.join(d for _, _, d in items if d is not None)
    return ftyp + meta(len(ftyp) + len(meta(0)) + 8) + box('mdat', data)


def ispe(w, h):
    return full('ispe', 0, 0, struct.pack('>II', w, h))


def nclx(primaries, transfer, matrix, full_range):
    return box('colr', b'nclx', struct.pack('>HHHB', primaries, transfer, matrix, full_range << 7))


def x265(name, source, bits, options):
    path = os.path.join(WORK, name + '.hevc')
    run('x265', '--input', source, '--y4m', '-D', str(bits), '--frames', '1', '--keyint', '1', '--no-info', '--hash', '1', '--frame-threads', '1', *options.split(), '-o', path)
    return path


def rgb_planes(name, w, h, chroma, bits, x0=0, y0=0, full_w=None, full_h=None, primaries=1):
    """The planes of a drawn picture with the matrix 1 or 9 and the full range."""
    full_w, full_h = full_w or w, full_h or h
    pixels = draw(full_w, full_h, 'smooth')
    kr, kb = (.2126, .0722) if primaries == 1 else (.2627, .0593)
    most, half = (1 << bits) - 1, 1 << bits - 1
    planes = [[], [], []]
    sx, sy = {'420': (1, 1), '422': (1, 0), '444': (0, 0), '400': (0, 0)}[chroma]
    get = lambda x, y: pixels[min(full_h - 1, y + y0) * full_w + min(full_w - 1, x + x0)]
    for y in range(h):
        for x in range(w):
            r, g, b = get(x, y)
            planes[0].append(round((kr * r + (1 - kr - kb) * g + kb * b) * most))
    for y in range(0, h, 1 << sy):
        for x in range(0, w, 1 << sx):
            cells = [get(x + i, y + j) for i in range(1 << sx) for j in range(1 << sy)]
            r, g, b = (sum(c[k] for c in cells) / len(cells) for k in range(3))
            l = kr * r + (1 - kr - kb) * g + kb * b
            planes[1].append(min(most, round((b - l) / 2 / (1 - kb) * most) + half))
            planes[2].append(min(most, round((r - l) / 2 / (1 - kr) * most) + half))
    tag = {'420': '420jpeg', '400': 'mono'}.get(chroma, chroma) if bits == 8 else 'mono' + str(bits) if chroma == '400' else f'{chroma}p{bits}'
    path = os.path.join(WORK, name + '.y4m')
    with open(path, 'wb') as f:
        f.write(f'YUV4MPEG2 W{w} H{h} F25:1 Ip A1:1 C{tag}\nFRAME\n'.encode())
        for p in planes[:1 if chroma == '400' else 3]:
            f.write(b''.join(v.to_bytes(1 if bits == 8 else 2, 'little') for v in p))
    return path


def at(position, place):
    """The chroma sample before a luma sample in one direction, and the distance from it."""
    if place == 'nearest':
        return position // 2, 0
    exact = {'first': position / 2, 'middle': (position - .5) / 2, 'second': (position - 1) / 2}[place]
    return int(exact // 1), exact % 1


def converted(planes, w, h, bits, matrix, column, row):
    """The colors of 4:2:0 planes of the full range, with chroma interpolated linearly from the places of its samples."""
    size, cw, ch = 1 if bits == 8 else 2, w // 2, h // 2
    values = [int.from_bytes(planes[i:i + size], 'little') for i in range(0, len(planes), size)]
    assert len(values) == w * h * 3 // 2
    luma, blue, red = values[:w * h], values[w * h:w * h + cw * ch], values[w * h + cw * ch:]
    kr, kb = {1: (.2126, .0722), 6: (.299, .114), 9: (.2627, .0593)}[matrix]
    most, half = (1 << bits) - 1, 1 << bits - 1
    result = []
    for y in range(h):
        b, fy = at(y, row)
        for x in range(w):
            a, fx = at(x, column)
            get = lambda p, i, j: p[min(ch - 1, max(0, j)) * cw + min(cw - 1, max(0, i))]
            u, v = (((get(p, a, b) * (1 - fx) + get(p, a + 1, b) * fx) * (1 - fy) + (get(p, a, b + 1) * (1 - fx) + get(p, a + 1, b + 1) * fx) * fy - half) / most for p in (blue, red))
            l = luma[y * w + x] / most
            r, bl = l + 2 * (1 - kr) * v, l + 2 * (1 - kb) * u
            result.append([min(1, max(0, c)) for c in (r, (l - kr * r - kb * bl) / (1 - kr - kb), bl)])
    return result


def placed(path, back, w, h, bits, matrix, location):
    """Writes the pixels for a chroma_sample_loc_type over those of ImageIO.

    ImageIO does not heed the type: it takes 8 bits for type 2 and repeats the samples of 10 bits. Converted in that way the planes must give its pixels.
    """
    planes = subprocess.run(['ffmpeg', '-v', 'error', '-noautorotate', '-i', path, '-map', '0:v:0', '-f', 'rawvideo', '-'], check=True, capture_output=True).stdout
    size, most = (1, 255) if bits == 8 else (2, 65535)
    raw = open(back, 'rb').read()
    result, worst = bytearray(raw), 0
    column = 'middle' if location & 1 else 'first'
    row = 'middle' if location < 2 else 'first' if location < 4 else 'second'
    depth, usual = (8, 'first') if bits == 8 else (10, 'nearest')
    same = converted(planes, w, h, depth, matrix, usual, usual)
    wanted = converted(planes, w, h, depth, matrix, column, row)
    for i in range(w * h):
        alpha = int.from_bytes(raw[(i * 4 + 3) * size:(i * 4 + 4) * size], 'big') / most
        for c in range(3):
            place = slice((i * 4 + c) * size, (i * 4 + c + 1) * size)
            worst = max(worst, abs(same[i][c] * alpha * most - int.from_bytes(raw[place], 'big')) * 255 / most)
            result[place] = round(wanted[i][c] * alpha * most).to_bytes(size, 'big')
    print(os.path.basename(path), 'the check differs from ImageIO by', round(worst, 2), 'of 255')
    assert worst < 3
    open(back, 'wb').write(result)


def joined(back, w, h, tile, streams):
    """Writes the pixels of a grid of 8 bits whose chroma is interpolated over the edges of its tiles; ImageIO converts each tile alone."""
    planes = [subprocess.run(['ffmpeg', '-v', 'error', '-i', s, '-f', 'rawvideo', '-'], check=True, capture_output=True).stdout for s in streams]
    columns, half = -(-w // tile), tile // 2

    def cut(x0, y0, width, height):
        result = b''
        for start, side, scale in ((0, tile, 1), (tile * tile, half, 2), (tile * tile + half * half, half, 2)):
            for y in range(y0 // scale, (y0 + height) // scale):
                for x in range(x0 // scale, (x0 + width) // scale):
                    result += planes[y // side * columns + x // side][start + y % side * side + x % side:][:1]
        return result

    raw, result, worst = open(back, 'rb').read(), bytearray(), 0
    for y0 in range(0, h, tile):
        for x0 in range(0, w, tile):
            width, height = min(tile, w - x0), min(tile, h - y0)
            for i, color in enumerate(converted(cut(x0, y0, width, height), width, height, 8, 1, 'first', 'first')):
                place = ((y0 + i // width) * w + x0 + i % width) * 4
                worst = max(worst, *(abs(color[c] * 255 - raw[place + c]) for c in range(3)))
    print('Grid the check differs from ImageIO by', round(worst, 2), 'of 255')
    assert worst < 3
    for color in converted(cut(0, 0, w, h), w, h, 8, 1, 'first', 'first'):
        result += bytes([*(round(c * 255) for c in color), 255])
    open(back, 'wb').write(result)


def text(value):
    value = base64.b64encode(value).decode()
    return '\n        + '.join(f'"{value[i:i + 160]}"' for i in range(0, len(value), 160))


PLANES = [
    # name, width, height, chroma, bits, options
    ('Common420', 106, 82, '420', 8, '--crf 30 --ctu 64 --tu-intra-depth 3'),
    ('Fine420', 70, 66, '420', 8, '--crf 12 --ctu 32 --min-cu-size 8 --tu-intra-depth 4 --rd 6 --tskip'),
    ('Coarse420', 200, 170, '420', 8, '--crf 45 --ctu 64 --max-tu-size 32 --strong-intra-smoothing --deblock 6:6'),
    ('Common422', 78, 70, '422', 8, '--crf 20 --ctu 32 --tu-intra-depth 3'),
    ('Common444', 78, 70, '444', 8, '--crf 24 --ctu 32 --tu-intra-depth 3 --tskip'),
    ('Mono', 78, 70, 'mono', 8, '--crf 24 --ctu 32'),
    ('Ten420', 78, 70, '420', 10, '--crf 24 --ctu 64 --aq-mode 3'),
    ('Ten422', 78, 70, '422', 10, '--crf 14 --ctu 16 --tu-intra-depth 2'),
    ('Twelve420', 78, 70, '420', 12, '--crf 24 --ctu 32 --cbqpoffs 5 --crqpoffs -7'),
    ('Twelve444', 78, 70, '444', 12, '--crf 30 --ctu 32'),
    ('Lossless420', 66, 64, '420', 8, '--lossless --ctu 16'),
    ('PartlyLossless', 78, 70, '420', 8, '--crf 20 --cu-lossless --rd 5 --ctu 32'),
    ('ScalingLists', 106, 82, '420', 8, '--crf 26 --scaling-list default --ctu 32'),
    ('Wavefront', 200, 170, '420', 8, '--crf 34 --wpp --ctu 16'),
    ('Slices', 200, 170, '420', 8, '--crf 34 --slices 3 --wpp --ctu 32'),
    ('NoFilters', 106, 82, '420', 8, '--crf 34 --no-deblock --no-sao --no-signhide --ctu 32'),
]
with open(OUT, 'w', newline='\n') as f:
    subprocess.run(['swiftc', '-O', '-o', IO, '-'], input=SWIFT.encode(), check=True)
    f.write('// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n// <auto-generated/>\n// Written by heic_fixtures.py. Do not edit.\n')
    f.write('namespace PowerSharp.Imaging.Tests.Codecs.Heic;\n\n/// <summary>Small HEVC and HEIC files with what a second decoder gives for them.</summary>\ninternal static class HeicFixtures\n{\n')
    for name, w, h, chroma, bits, options in PLANES:
        source = y4m(name, w, h, chroma, bits, 'photo')
        stream = x265(name, source, bits, ('--input-csp i400 ' if chroma == 'mono' else '') + options)
        planes = subprocess.run(['ffmpeg', '-v', 'debug', '-err_detect', 'crccheck', '-i', stream, '-f', 'rawvideo', '-'], check=True, capture_output=True)
        assert b'mismatching' not in planes.stderr and b'correct' in planes.stderr, name
        data = open(stream, 'rb').read()
        print(name, len(data))
        f.write(f'    // x265 --keyint 1 {options}; {w} by {h}, {chroma}, {bits} bits\n    public const string {name} =\n        {text(data)};\n\n')
        f.write(f'    public const string {name}Hash = "{hashlib.sha256(planes.stdout).hexdigest()}";\n\n')

    def add(name, data, bits, note, placement=None):
        path = os.path.join(WORK, name + '.heic')
        open(path, 'wb').write(data)
        back = path + '.raw'
        said = subprocess.run([IO, 'decode', path, back, str(bits)], check=True, capture_output=True, text=True).stdout.strip()
        print(name, len(data), said)
        if name == 'Grid':
            joined(back, *placement)
            said += '; the colors are computed from the planes of all tiles together'
        elif placement:
            placed(path, back, *placement)
            said += f'; the colors are computed from the planes for chroma_sample_loc_type {placement[-1]}'
        f.write(f'    // {note}; ImageIO: {said}\n    public const string {name}File =\n        {text(data)};\n\n')
        f.write(f'    public const string {name}Pixels =\n        {text(zlib.compress(open(back, "rb").read(), 9)[2:-4])};\n\n')

    for name, alpha, bits, orientation in [('Plain', False, 8, 1), ('Alpha', True, 8, 1), ('Deep', False, 16, 1), ('Turned', False, 8, 5)]:
        path = os.path.join(WORK, name + '.io.heic')
        run(IO, 'encode', png(name, 48, 40, 'smooth', alpha, bits), path, '0.9', str(orientation))
        add(name, open(path, 'rb').read(), bits, f'ImageIO, quality 0.9, orientation {orientation}', (48, 40, bits, 6, 0))

    def coded(name, w, h, chroma, bits, options='--crf 12', **more):
        stream = x265(name, rgb_planes(name, w, h, chroma, bits, **more), bits, ('--input-csp i400 ' if chroma == '400' else '') + '--range full ' + options)
        return configuration(open(stream, 'rb').read())

    for name, chroma, bits, extra, note in [
            ('Gray', '400', 8, [nclx(1, 13, 1, 1)], '4:0:0'),
            ('Full', '444', 8, [nclx(1, 13, 1, 1)], '4:4:4'),
            ('Half', '422', 8, [nclx(1, 13, 1, 1)], '4:2:2'),
            ('Cropped', '444', 8, [nclx(1, 13, 1, 1), box('clap', struct.pack('>IIIIiIiI', 32, 1, 24, 1, 2, 1, -3, 1))], 'a clean aperture'),
            ('Pq', '444', 10, [nclx(9, 16, 9, 1), box('clli', struct.pack('>HH', 1000, 400))], 'PQ'),
            ('Hlg', '420', 10, [nclx(9, 18, 9, 1)], 'HLG')]:
        conf, item = coded(name, 72, 64, chroma, bits, '--crf 12' + (' --chromaloc 2' if chroma == '420' else ''), primaries=9 if name in ('Pq', 'Hlg') else 1)
        add(name, container([(1, 'hvc1', item)], {1: [conf, ispe(72, 64), *extra]}, 1, []), 8 if bits == 8 else 16, 'x265, ' + note, (72, 64, 16, 9, 2) if name == 'Hlg' else None)

    for location in range(6):
        name = f'Location{location}'
        conf, item = coded(name, 64, 64, '420', 8, f'--crf 30 --chromaloc {location}')
        add(name, container([(1, 'hvc1', item)], {1: [conf, ispe(64, 64), nclx(1, 13, 1, 1)]}, 1, []), 8, f'x265, --chromaloc {location}', (64, 64, 8, 1, location))

    tiles = [coded(f'Grid{i}', 64, 64, '420', 8, '--crf 20 --chromaloc 2', x0=i % 2 * 64, y0=i // 2 * 64, full_w=120, full_h=100) for i in range(4)]
    items = [(1, 'grid', None)] + [(i + 2, 'hvc1', t[1]) for i, t in enumerate(tiles)]
    properties = {1: [ispe(120, 100), nclx(1, 13, 1, 1)], **{i + 2: [t[0], ispe(64, 64), nclx(1, 13, 1, 1)] for i, t in enumerate(tiles)}}
    add('Grid', container(items, properties, 1, [('dimg', 1, [2, 3, 4, 5])], struct.pack('>BBBBHH', 0, 0, 1, 1, 120, 100)), 8, 'x265, a grid of 2 by 2 tiles', (120, 100, 64, [os.path.join(WORK, f'Grid{i}.hevc') for i in range(4)]))
    f.write('}\n')
print(os.path.getsize(OUT))
