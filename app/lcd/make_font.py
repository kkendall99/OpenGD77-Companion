#!/usr/bin/env python3
# OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
# see license.txt. No commercial use.
#
# Writes ../LcdFont.cs: the small font of the radio's own display (font_6x8 in
# the firmware's ST7567_charset.h), characters 33 to 126, for the display the
# program draws in its band. Run it again only if the firmware's font changes:
#
#     python3 companion/app/lcd/make_font.py
#
# LcdFont.cs is kept in git, as app.ico is.

import os
import re
import sys

here = os.path.dirname(os.path.abspath(__file__))
source = os.path.join(here, "..", "..", "..", "md9600", "MD9600_firmware", "application", "include", "hardware", "ST7567_charset.h")
target = os.path.join(here, "..", "LcdFont.cs")

text = open(source, encoding="latin-1").read()
start = text.index("const uint8_t font_6x8[] = {")
body = text[start:text.index("};", start)]
numbers = [int(n, 0) for n in re.findall(r"0x[0-9a-fA-F]+|\b\d+\b", re.sub(r"//[^\n]*", "", body.split("{", 1)[1]))]

first, last, width, height, lines, per_char = numbers[2:8]
if (first, width, height, per_char) != (33, 6, 8, 6):
    sys.exit("font_6x8 is not laid out as expected: %r" % (numbers[:8],))
glyphs = numbers[8:]

rows = []
for code in range(33, 127):
    at = (code - first) * per_char
    columns = glyphs[at:at + per_char]
    name = chr(code)
    rows.append("            %s, // %s" % (", ".join("0x%02X" % c for c in columns), name if name != "\\" else "backslash"))

out = """// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The small font of the radio's own display, so that a channel's name is drawn
// in the band in the dots the radio draws it in. Taken from font_6x8 in the
// firmware (ST7567_charset.h, Copyright (C) 2019-2024 Roger Clark, VK3KYY /
// G4KYF, and Daniel Caujolle-Bert, F1RMB) by lcd/make_font.py: do not edit.
//
// Six columns to a character, a byte to a column, the top dot in the lowest
// bit. Characters 33 to 126; a space is six empty columns.

namespace OpenGD77Companion
{
    internal static class LcdFont
    {
        public const int First = 33;
        public const int Last = 126;
        public const int Columns = 6;
        public const int Rows = 8;

        public static readonly byte[] Dots =
        {
%s
        };

        // The column of dots, or 0 for a space and for anything the font has not.
        public static byte Column(char c, int column)
        {
            if (c < First || c > Last || column < 0 || column >= Columns)
            {
                return 0;
            }
            return Dots[(c - First) * Columns + column];
        }
    }
}
""" % "\n".join(rows)

open(target, "w", newline="\n").write(out)
print("wrote %s: %d characters" % (os.path.normpath(target), len(rows)))
