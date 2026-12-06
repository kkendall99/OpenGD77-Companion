#!/usr/bin/env python3
# OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
# see license.txt. No commercial use.
#
# Draws the program's picture and writes it as ../app.ico: the mark in the
# window's top band (HeaderBar.cs, PaintMark) - a point sending out waves, dark
# on a green rounded square. Run it again only to change the picture:
#
#     python3 make_icon.py            (needs Pillow)
#
# The .ico holds the sizes Windows asks for. The small ones are drawn simpler
# (one pair of waves, heavier lines) so that they read at 16 pixels; the 256
# one is stored as PNG, the others as plain bitmaps, which every Windows reads.

import io
import math
import os
import struct

from PIL import Image, ImageDraw

GREEN_LIGHT = (0x4B, 0xE3, 0xA0)
GREEN_DEEP = (0x17, 0xAE, 0x6E)
INK = (0x04, 0x2A, 0x19)
SIZES = [16, 20, 24, 32, 40, 48, 64, 256]
OVER = 8  # drawn this many times too large, then reduced: smooth edges


def arc(draw, cx, cy, radius, middle_deg, half_deg, width, color):
    """Part of a circle, with rounded ends. Angles in degrees, 0 to the right."""
    box = [cx - radius, cy - radius, cx + radius, cy + radius]
    draw.arc(box, middle_deg - half_deg, middle_deg + half_deg, fill=color, width=int(round(width)))
    mid = radius - width / 2.0
    for end in (middle_deg - half_deg, middle_deg + half_deg):
        x = cx + mid * math.cos(math.radians(end))
        y = cy + mid * math.sin(math.radians(end))
        draw.ellipse([x - width / 2.0, y - width / 2.0, x + width / 2.0, y + width / 2.0], fill=color)


def picture(size):
    n = size * OVER
    # The ground: green, lighter at the top left.
    ground = Image.new("RGB", (n, n))
    px = ground.load()
    for y in range(n):
        for x in range(n):
            t = (x + y) / (2.0 * (n - 1))
            px[x, y] = tuple(int(round(a + (b - a) * t)) for a, b in zip(GREEN_LIGHT, GREEN_DEEP))
    mask = Image.new("L", (n, n), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, n - 1, n - 1], radius=int(n * 0.225), fill=255)
    image = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    image.paste(ground, (0, 0), mask)

    draw = ImageDraw.Draw(image)
    c = n / 2.0
    u = n / 24.0  # the unit HeaderBar.cs draws in
    if size >= 32:
        dot, line, waves = 2.3 * u, 1.9 * u, [(5.2 * u, 40), (8.6 * u, 38)]
    else:
        dot, line, waves = 2.9 * u, 2.7 * u, [(7.4 * u, 42)]
    draw.ellipse([c - dot, c - dot, c + dot, c + dot], fill=INK)
    for radius, half in waves:
        outer = radius + line / 2.0
        arc(draw, c, c, outer, 0, half, line, INK)
        arc(draw, c, c, outer, 180, half, line, INK)
    return image.resize((size, size), Image.LANCZOS)


def as_bitmap(image):
    """One picture as an icon's bitmap: 32 bits a pixel, bottom row first, then an empty mask."""
    w, h = image.size
    header = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    rows = []
    pixels = image.load()
    for y in range(h - 1, -1, -1):
        row = bytearray()
        for x in range(w):
            r, g, b, a = pixels[x, y]
            row += bytes((b, g, r, a))
        rows.append(bytes(row))
    mask_row = bytes(((w + 31) // 32) * 4)
    return header + b"".join(rows) + mask_row * h


def as_png(image):
    out = io.BytesIO()
    image.save(out, format="PNG", optimize=True)
    return out.getvalue()


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    blobs = []
    for size in SIZES:
        image = picture(size)
        blobs.append((size, as_png(image) if size >= 256 else as_bitmap(image)))
    out = struct.pack("<HHH", 0, 1, len(blobs))
    offset = 6 + 16 * len(blobs)
    for size, blob in blobs:
        side = 0 if size >= 256 else size
        out += struct.pack("<BBBBHHII", side, side, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
    for _, blob in blobs:
        out += blob
    path = os.path.join(here, "..", "app.ico")
    with open(path, "wb") as f:
        f.write(out)
    print("wrote", os.path.normpath(path), len(out), "bytes")
    picture(256).save(os.path.join(here, "app-256.png"))


if __name__ == "__main__":
    main()
