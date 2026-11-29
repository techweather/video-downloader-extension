#!/usr/bin/env python3
"""
Build the Windows app icon (dlwithit.ico) from the Mac iconset PNGs.

    python3 scripts/make_windows_ico.py

An .ico is a small directory of images; since Windows Vista each image can be
a plain PNG, so no image library is needed. Sizes: 16, 32, 48*, 64, 128, 256
(*48 is skipped when there's no 48 px source; Windows scales from 64).
"""

import struct
import zlib
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
ICONSET = REPO / 'assets' / 'dlwithit.iconset'
OUT = REPO / 'windows' / 'dlwithit.App' / 'Assets' / 'dlwithit.ico'

# size -> source file in the iconset
SOURCES = {
    16: 'icon_16x16.png',
    32: 'icon_32x32.png',
    64: 'icon_32x32@2x.png',
    128: 'icon_128x128.png',
    256: 'icon_256x256.png',
}


def png_size(data):
    """Width and height from a PNG's IHDR chunk."""
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('not a PNG')
    return struct.unpack('>II', data[16:24])


def build_ico(images):
    """images: list of PNG bytes. Returns the .ico file's bytes."""
    header = struct.pack('<HHH', 0, 1, len(images))
    entries, offset = b'', 6 + 16 * len(images)
    for data in images:
        w, h = png_size(data)
        # 0 means 256 in the one-byte width/height fields.
        entries += struct.pack('<BBBBHHII', w % 256, h % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    return header + entries + b''.join(images)


def _chunks(data):
    """(type, body) for each chunk of a PNG."""
    pos = 8
    while pos < len(data):
        length, = struct.unpack('>I', data[pos:pos + 4])
        yield data[pos + 4:pos + 8], data[pos + 8:pos + 8 + length]
        pos += 12 + length


def _png_chunk(kind, body):
    """One PNG chunk with its length and CRC."""
    return struct.pack('>I', len(body)) + kind + body + struct.pack('>I', zlib.crc32(kind + body) & 0xFFFFFFFF)


def recolor_png(data, rgb):
    """Every pixel of an 8-bit RGBA PNG painted `rgb`, alpha kept (a template icon in one colour)."""
    ihdr = next(body for kind, body in _chunks(data) if kind == b'IHDR')
    w, h, depth, ctype, _, _, interlace = struct.unpack('>IIBBBBB', ihdr)
    if (depth, ctype, interlace) != (8, 6, 0):
        raise ValueError('expected 8-bit RGBA, non-interlaced')
    raw = zlib.decompress(b''.join(body for kind, body in _chunks(data) if kind == b'IDAT'))
    stride, bpp = w * 4, 4
    prev, out = bytearray(stride), bytearray()
    for y in range(h):
        f = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):     # undo the PNG row filter
            a = line[i - bpp] if i >= bpp else 0
            b = prev[i]
            c = prev[i - bpp] if i >= bpp else 0
            if f == 1:
                line[i] = (line[i] + a) & 0xFF
            elif f == 2:
                line[i] = (line[i] + b) & 0xFF
            elif f == 3:
                line[i] = (line[i] + (a + b) // 2) & 0xFF
            elif f == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[i] = (line[i] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 0xFF
        prev = line
        painted = bytearray(line)
        for x in range(w):
            painted[x * 4:x * 4 + 3] = bytes(rgb)
        out += b'\x00' + painted
    return (b'\x89PNG\r\n\x1a\n' + _png_chunk(b'IHDR', ihdr)
            + _png_chunk(b'IDAT', zlib.compress(bytes(out), 9)) + _png_chunk(b'IEND', b''))


# Notification-area icons from the menu bar template: white for a dark taskbar,
# black for a light one (the app swaps them when the Windows theme changes).
TRAY_SOURCES = ('trayIconTemplate.png', 'trayIconTemplate@2x.png')
TRAY_OUT = {'TrayDark.ico': (255, 255, 255), 'TrayLight.ico': (0, 0, 0)}


def main():
    images = []
    for size, name in sorted(SOURCES.items()):
        data = (ICONSET / name).read_bytes()
        if png_size(data) != (size, size):
            raise SystemExit(f'{name} is {png_size(data)}, expected {size}x{size}')
        images.append(data)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_bytes(build_ico(images))
    print(f'Wrote {OUT.relative_to(REPO)} ({len(images)} sizes)')

    for out_name, rgb in TRAY_OUT.items():
        tray = [recolor_png((REPO / 'assets' / n).read_bytes(), rgb) for n in TRAY_SOURCES]
        (OUT.parent / out_name).write_bytes(build_ico(tray))
        print(f'Wrote {(OUT.parent / out_name).relative_to(REPO)}')


if __name__ == '__main__':
    main()
