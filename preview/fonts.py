#!/usr/bin/env python3
# OpenGD77 Companion preview. Copyright (C) 2026 KD7YCX. Under the OpenGD77
# licence: see license.txt. No commercial use.
#
# The window is drawn in Segoe UI, which only Windows has. For the preview on
# Linux this fetches Selawik - Microsoft's open font with Segoe UI's widths
# (SIL Open Font Licence) - and writes copies of it under the names the
# program asks for, into ./fonts, so that Mono finds "Segoe UI" and "Segoe UI
# Semibold". The copies are for this preview only and are not kept in git.
#
#     python3 fonts.py          (needs fontTools: pip install fonttools)

import io
import os
import urllib.request
import zipfile

from fontTools.ttLib import TTFont

SOURCE = "https://github.com/microsoft/Selawik/releases/download/1.01/Selawik_Release.zip"
JOBS = [  # file in the zip, family, style
    ("selawk.ttf", "Segoe UI", "Regular"),
    ("selawkb.ttf", "Segoe UI", "Bold"),
    ("selawksb.ttf", "Segoe UI Semibold", "Regular"),
    ("selawkl.ttf", "Segoe UI Light", "Regular"),
    ("selawksl.ttf", "Segoe UI Semilight", "Regular"),
]


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, "fonts")
    os.makedirs(out, exist_ok=True)
    with urllib.request.urlopen(SOURCE) as reply:
        archive = zipfile.ZipFile(io.BytesIO(reply.read()))
    for file, family, style in JOBS:
        font = TTFont(io.BytesIO(archive.read(file)))
        names = font["name"]
        names.names = [n for n in names.names if n.nameID not in (16, 17, 21, 22)]
        full = family if style == "Regular" else family + " " + style
        for n in names.names:
            if n.nameID == 1:
                n.string = family
            elif n.nameID == 2:
                n.string = style
            elif n.nameID == 4:
                n.string = full
            elif n.nameID == 6:
                n.string = full.replace(" ", "")
            elif n.nameID == 3:
                n.string = "Preview:" + full
        if family != "Segoe UI":
            # A family of its own with one ordinary weight, as on Windows.
            font["OS/2"].usWeightClass = 400
            font["OS/2"].fsSelection = (font["OS/2"].fsSelection & ~0x21) | 0x40
            font["head"].macStyle = 0
        path = os.path.join(out, full.replace(" ", "") + ".ttf")
        font.save(path)
        print("wrote", path)


if __name__ == "__main__":
    main()
