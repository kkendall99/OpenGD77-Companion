// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The look of the program in one place: its colours, its type, its measures,
// and the few drawing calls everything on screen is made from. Every control
// in this folder draws itself with these (docs/development.md, 7.5),
// so a change here changes the whole window.
//
// The window is made to look like the front of an instrument. A dark band
// across the top carries the radio. Under it the page is the instrument's
// case, a steel grey, and on it lie panels: flat plates with a hard edge and
// square corners, each named by a strip of small capitals across its top, as
// the legends on a front panel name what is under them. What can be pressed
// is a key, with an edge and light along its upper side. What is on is a dark
// key with a lamp lit in the colour of the radio's display (Lit), as the Scan
// key on the radio's panel is.
//
// Colour says something, and is not there for decoration. The display's light
// says "on" and "where the radio is now". Green says live and done. Amber asks
// for attention, red says something failed. Blue, teal and grey only tell
// kinds apart.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    // What a colour is used to say. Each has a strong colour (a dot, a bar), a
    // soft one (the background of a tag) and an ink (text on the soft one).
    internal enum Tone { None, Green, Amber, Red, Blue, Teal, Grey, Lit }

    internal static class Theme
    {
        // The dark band: a steel grey, the case's own grey in a darker shade,
        // as deep as the navy it replaced (1.9, at the user's word), so that the
        // white words on it keep their contrast and the radio's black panel
        // stands out in it. It runs from Ink at the left to InkFar at the right.
        // (The navy was made lighter twice before: for 1.5 and for 1.8. The
        // quietest words on it keep 4.5 to 1 against its lightest end.)
        // After 1.12 a couple of shades darker, at the user's word, so that the
        // radio's grey panel stands out from it (was #394047 to #4C545E).
        public static readonly Color Ink = Color.FromArgb(0x2F, 0x35, 0x3B);
        public static readonly Color InkFar = Color.FromArgb(0x40, 0x47, 0x4F);
        public static readonly Color InkRaised = Color.FromArgb(0x5D, 0x66, 0x70);
        public static readonly Color InkLine = Color.FromArgb(0x73, 0x7D, 0x89);
        public static readonly Color OnInk = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static readonly Color OnInkSoft = Color.FromArgb(0xE1, 0xE5, 0xEA);
        public static readonly Color OnInkMuted = Color.FromArgb(0xC3, 0xC9, 0xD1);
        public static readonly Color InkBar = Color.FromArgb(0x7B, 0x85, 0x91);       // the quiet bars of the activity strip

        public static readonly Color InkEdge = Color.FromArgb(0x1A, 0x1E, 0x23);      // the line the band ends in

        // The page: the instrument's case, and the panels on it.
        public static readonly Color Page = Color.FromArgb(0xC8, 0xCD, 0xD3);         // the case's paint
        public static readonly Color Surface = Color.FromArgb(0xF3, 0xF4, 0xF5);      // a panel's face
        public static readonly Color Well = Color.FromArgb(0xFF, 0xFF, 0xFF);         // set into a panel: a box to type in, what another station said
        public static readonly Color Legend = Color.FromArgb(0xDC, 0xE0, 0xE5);       // the strip across a panel that names it
        public static readonly Color Slot = Color.FromArgb(0xB9, 0xC0, 0xC9);         // what keys and knobs are set in
        public static readonly Color Hover = Color.FromArgb(0xE5, 0xE8, 0xEC);
        public static readonly Color Selected = Color.FromArgb(0xCB, 0xD8, 0xE9);
        public static readonly Color Line = Color.FromArgb(0xB7, 0xBE, 0xC7);         // between rows
        public static readonly Color LineStrong = Color.FromArgb(0x6B, 0x76, 0x83);   // the edge of a panel, a key, a box
        public static readonly Color Text = Color.FromArgb(0x13, 0x1A, 0x23);
        public static readonly Color TextSoft = Color.FromArgb(0x3D, 0x48, 0x56);
        public static readonly Color TextMuted = Color.FromArgb(0x58, 0x63, 0x72);
        public static readonly Color Disabled = Color.FromArgb(0x97, 0xA0, 0xAB);

        // Keys. A light one for most things to press; a dark one for the one
        // thing a page is for; and a darker one, pressed in, with its lamp
        // lit, for what is on.
        public static readonly Color KeyTop = Color.FromArgb(0xFD, 0xFD, 0xFE);
        public static readonly Color KeyBottom = Color.FromArgb(0xE0, 0xE4, 0xE9);
        public static readonly Color KeyBottomHover = Color.FromArgb(0xEC, 0xEF, 0xF2);
        public static readonly Color KeyDown = Color.FromArgb(0xD2, 0xD7, 0xDD);
        public static readonly Color MainKeyTop = Color.FromArgb(0x2D, 0x4D, 0x82);
        public static readonly Color MainKeyBottom = Color.FromArgb(0x1A, 0x32, 0x59);
        public static readonly Color MainKeyTopHover = Color.FromArgb(0x38, 0x5C, 0x97);
        public static readonly Color MainKeyBottomHover = Color.FromArgb(0x21, 0x3D, 0x6B);
        public static readonly Color MainKeyEdge = Color.FromArgb(0x0C, 0x1D, 0x38);
        public static readonly Color OnKeyTop = Color.FromArgb(0x13, 0x1E, 0x32);
        public static readonly Color OnKeyBottom = Color.FromArgb(0x22, 0x34, 0x50);
        public static readonly Color OnKeyEdge = Color.FromArgb(0x09, 0x13, 0x23);

        // The radio's display: its light, and what that light is laid on in
        // the page. A row, a tag or a message in these is the radio's own.
        public static readonly Color Lit = RadioDisplay.Glow;
        public static readonly Color LitSoft = Color.FromArgb(0xE5, 0xED, 0xC4);
        public static readonly Color LitEdge = Color.FromArgb(0x97, 0xA5, 0x58);
        public static readonly Color LitStrong = Color.FromArgb(0x6F, 0x80, 0x24);
        public static readonly Color LitInk = Color.FromArgb(0x38, 0x43, 0x0E);
        public static readonly Color LitDark = Color.FromArgb(0x1C, 0x2A, 0x12);      // the dark of the display's flags

        // The colours that say something.
        public static readonly Color Green = Color.FromArgb(0x23, 0xA5, 0x66);
        public static readonly Color GreenBright = Color.FromArgb(0x4B, 0xE3, 0xA0);
        public static readonly Color GreenDeep = Color.FromArgb(0x17, 0xAE, 0x6E);
        public static readonly Color GreenSoft = Color.FromArgb(0xD9, 0xEA, 0xDD);
        public static readonly Color GreenInk = Color.FromArgb(0x1A, 0x5E, 0x3A);
        public static readonly Color OnGreen = Color.FromArgb(0x04, 0x2A, 0x19);
        public static readonly Color Amber = Color.FromArgb(0xF5, 0xA6, 0x23);
        public static readonly Color AmberSoft = Color.FromArgb(0xFB, 0xEA, 0xC6);
        public static readonly Color Found = Color.FromArgb(0xFF, 0xD8, 0x4D);        // a highlighter's yellow, behind what a search found
        public static readonly Color AmberInk = Color.FromArgb(0x6E, 0x44, 0x00);
        public static readonly Color OnAmber = Color.FromArgb(0x2E, 0x1C, 0x00);
        public static readonly Color Red = Color.FromArgb(0xD5, 0x37, 0x3C);
        public static readonly Color RedSoft = Color.FromArgb(0xF6, 0xDD, 0xDD);
        public static readonly Color RedInk = Color.FromArgb(0x8F, 0x1A, 0x20);
        public static readonly Color Blue = Color.FromArgb(0x2A, 0x63, 0xC0);         // where the keyboard is
        public static readonly Color BlueSoft = Color.FromArgb(0xD7, 0xE1, 0xF0);
        public static readonly Color BlueInk = Color.FromArgb(0x1E, 0x44, 0x79);
        public static readonly Color Teal = Color.FromArgb(0x1F, 0x7F, 0x86);
        public static readonly Color TealSoft = Color.FromArgb(0xD3, 0xE6, 0xE6);
        public static readonly Color TealInk = Color.FromArgb(0x0E, 0x54, 0x59);
        public static readonly Color GreySoft = Color.FromArgb(0xDB, 0xDF, 0xE4);
        public static readonly Color GreyInk = Color.FromArgb(0x3D, 0x48, 0x56);

        public static float Scale { get; private set; } = 1f;

        // Only the preview (companion/preview) sets this: the window as on a
        // screen set to larger text (1.5 for 150%), on a screen that is not.
        internal static float PretendScale { get; set; }

        // Type. Segoe UI throughout, as Windows itself uses; large, because many
        // of the people this is for read better large (dev-instructions, 9).
        public static Font Body { get; private set; }        // rows, boxes, sentences
        public static Font BodyBold { get; private set; }
        public static Font Small { get; private set; }       // second lines, notes, counts
        public static Font SmallBold { get; private set; }
        public static Font Label { get; private set; }       // the flags on the radio's display
        public static Font Caps { get; private set; }        // legends: headings, tags, the words over a figure
        public static Font Heading { get; private set; }     // the line over a conversation
        public static Font Title { get; private set; }       // a page's main line
        public static Font Big { get; private set; }         // the callsign in the band
        public static Font Mono { get; private set; }        // the Details page

        // Before the first window. scale: 1 at 96 dots to the inch.
        public static void Start(float scale)
        {
            if (Body != null)
            {
                return;
            }
            Scale = (scale > 0.5f) ? scale : 1f;
            // Sizes in points: Windows makes them larger itself on a screen
            // set to larger text. (f is 1 there; see PretendScale.)
            float f = (PretendScale > 0f) ? PretendScale : 1f;
            Body = new Font("Segoe UI", 12f * f);
            BodyBold = new Font("Segoe UI Semibold", 12f * f);
            Small = new Font("Segoe UI", 10.5f * f);
            SmallBold = new Font("Segoe UI Semibold", 10.5f * f);
            Label = new Font("Segoe UI Semibold", 9.75f * f);
            Caps = new Font("Segoe UI", 8.5f * f, FontStyle.Bold);
            Heading = new Font("Segoe UI Semibold", 12.5f * f);
            Title = new Font("Segoe UI Semibold", 15f * f);
            Big = new Font("Segoe UI Semibold", 21f * f);
            Mono = new Font("Consolas", 10.5f * f);
        }

        // The keys on the radio's panel (HeaderBar.OnKey): how long past a
        // double-click's time a second press of the same key is passed over
        // when the first went to the radio, and how long after the Scan key
        // has changed its word a press of it is.
        public const int KeyRestMs = 150;
        public const int KeyTurnMs = 400;

        public static int S(int pixels)
        {
            return (int)Math.Round(pixels * Scale);
        }

        public static float S(float pixels)
        {
            return pixels * Scale;
        }

        public static Color Strong(Tone tone)
        {
            switch (tone)
            {
                case Tone.Green: return Green;
                case Tone.Amber: return Amber;
                case Tone.Red: return Red;
                case Tone.Blue: return Blue;
                case Tone.Teal: return Teal;
                case Tone.Lit: return LitStrong;
                default: return TextMuted;
            }
        }

        public static Color Soft(Tone tone)
        {
            switch (tone)
            {
                case Tone.Green: return GreenSoft;
                case Tone.Amber: return AmberSoft;
                case Tone.Red: return RedSoft;
                case Tone.Blue: return BlueSoft;
                case Tone.Teal: return TealSoft;
                case Tone.Lit: return LitSoft;
                default: return GreySoft;
            }
        }

        public static Color InkOf(Tone tone)
        {
            switch (tone)
            {
                case Tone.Green: return GreenInk;
                case Tone.Amber: return AmberInk;
                case Tone.Red: return RedInk;
                case Tone.Blue: return BlueInk;
                case Tone.Teal: return TealInk;
                case Tone.Lit: return LitInk;
                default: return GreyInk;
            }
        }

        // Part of the way from one colour to another: 0 the first, 1 the second.
        public static Color Mix(Color from, Color to, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        // ------------------------------------------------------------------
        // Shapes

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        // A thin level line from x1 to x2, on the row of pixels y: filled, not
        // drawn with a pen, so that it is the same row whatever the drawing
        // was set to before.
        public static void Hairline(Graphics g, Color color, int x1, int y, int x2)
        {
            if (x2 <= x1)
            {
                return;
            }
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var brush = new SolidBrush(color))
            {
                g.FillRectangle(brush, x1, y, x2 - x1, EdgeWidth);
            }
            g.SmoothingMode = before;
        }

        // An upright line as thin, from y1 to y2 in the column of pixels x.
        public static void Upright(Graphics g, Color color, int x, int y1, int y2)
        {
            if (y2 <= y1)
            {
                return;
            }
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var brush = new SolidBrush(color))
            {
                g.FillRectangle(brush, x, y1, EdgeWidth, y2 - y1);
            }
            g.SmoothingMode = before;
        }

        // A plain rectangle, to the pixel.
        public static void Fill(Graphics g, Color color, Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var brush = new SolidBrush(color))
            {
                g.FillRectangle(brush, r);
            }
            g.SmoothingMode = before;
        }

        // How wide an edge is drawn: one pixel, two on a screen set to twice
        // the size. Hairline and Upright are as wide.
        public static int EdgeWidth
        {
            get { return Math.Max(1, (int)Math.Round(Scale * 0.75f)); }
        }

        // The corners: softly rounded, tighter than the first look's (8 on a
        // key, 12 on a panel). Corner for a key, a box and a tag; PanelCorner
        // for a panel, a card and the plate the glass sits in.
        public static float Corner
        {
            get { return S(4f); }
        }

        public static float PanelCorner
        {
            get { return S(6f); }
        }

        // A key: a face lit from above, inside an edge. shine: how bright the
        // line of light under its upper edge is, 0 for none (a key that is
        // pressed in, or cannot be pressed).
        public static void Key(Graphics g, RectangleF r, Color top, Color bottom, Color edge, int shine)
        {
            if (r.Width <= 2 || r.Height <= 2)
            {
                return;
            }
            float w = EdgeWidth;
            using (GraphicsPath path = RoundPath(r, Corner))
            using (var fill = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, 90f))
            {
                g.FillPath(fill, path);
            }
            float lightWidth = r.Width - w * 2f - Corner;
            if (shine > 0 && lightWidth > 0f)
            {
                using (var light = new SolidBrush(Color.FromArgb(Math.Min(255, shine), Color.White)))
                {
                    g.FillRectangle(light, r.X + w + Corner / 2f, r.Y + w, lightWidth, w);
                }
            }
            StrokeRound(g, edge, r, Corner, w);
        }

        // A small lamp: a dark lens, or lit in the display's light with a glow
        // round it. The same lamp as on the Scan key of the radio's panel.
        public static void Lamp(Graphics g, float cx, float cy, float radius, bool lit)
        {
            if (lit)
            {
                FillCircle(g, Color.FromArgb(46, Lit), cx, cy, radius + S(3f));
                FillCircle(g, Color.FromArgb(80, Lit), cx, cy, radius + S(1.5f));
            }
            FillCircle(g, Color.FromArgb(0x04, 0x09, 0x10), cx, cy, radius + S(1f));
            FillCircle(g, lit ? Lit : Color.FromArgb(0x4A, 0x55, 0x63), cx, cy, radius);
            if (lit)
            {
                FillCircle(g, Color.FromArgb(230, Color.White), cx - radius * 0.2f, cy - radius * 0.25f, radius * 0.38f);
            }
        }

        public static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(0f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
            if (d < 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // Rounded at the top only: a tab that joins the page under it.
        public static GraphicsPath TopRoundPath(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(0f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height * 2f)));
            if (d < 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddLine(r.Right, r.Y + d / 2f, r.Right, r.Bottom);
            path.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            path.CloseFigure();
            return path;
        }

        public static void FillTopRound(Graphics g, Color color, RectangleF r, float radius)
        {
            if (r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            using (var path = TopRoundPath(r, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
        {
            if (r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            using (var path = RoundPath(r, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        // A line one pixel wide (or width), just inside r.
        public static void StrokeRound(Graphics g, Color color, RectangleF r, float radius, float width = 1f)
        {
            if (r.Width <= width || r.Height <= width)
            {
                return;
            }
            var inner = new RectangleF(r.X + width / 2f, r.Y + width / 2f, r.Width - width, r.Height - width);
            using (var path = RoundPath(inner, Math.Max(0f, radius - width / 2f)))
            using (var pen = new Pen(color, width))
            {
                g.DrawPath(pen, path);
            }
        }

        public static void FillCircle(Graphics g, Color color, float cx, float cy, float radius)
        {
            using (var brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
        }

        // ------------------------------------------------------------------
        // Text. Drawn by Windows' own text drawing (TextRenderer), which is the
        // sharpest at these sizes. Never with the padding it adds by default,
        // and never taking an & for a keyboard shortcut: callsigns and what
        // stations say come from the air.

        public const TextFormatFlags Plain = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
        public const TextFormatFlags OneLine = Plain | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags Wrapped = Plain | TextFormatFlags.WordBreak;

        public static void Draw(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags = OneLine)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            TextRenderer.DrawText(g, text, font, r, color, flags);
        }

        public static void DrawRight(Graphics g, string text, Font font, Rectangle r, Color color)
        {
            Draw(g, text, font, r, color, OneLine | TextFormatFlags.Right);
        }

        public static void DrawCentre(Graphics g, string text, Font font, Rectangle r, Color color)
        {
            Draw(g, text, font, r, color, OneLine | TextFormatFlags.HorizontalCenter);
        }

        // How text is measured: by Windows, as it will be drawn. Only the
        // preview (companion/preview) puts another in its place, because Mono
        // measures a little narrower here than it then draws in a window.
        internal static Func<string, Font, Size, TextFormatFlags, Size> Measurer =
            (text, font, room, flags) => TextRenderer.MeasureText(text, font, room, flags);

        // The width and height of one line.
        public static Size Measure(string text, Font font)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new Size(0, font.Height);
            }
            return Measurer(text, font, new Size(int.MaxValue, int.MaxValue), Plain | TextFormatFlags.SingleLine);
        }

        // The width and height text takes when wrapped to a width.
        public static Size MeasureWrappedSize(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new Size(0, font.Height);
            }
            return Measurer(text, font, new Size(Math.Max(1, width), int.MaxValue), Wrapped);
        }

        // The height text takes when wrapped to a width.
        public static int MeasureWrapped(string text, Font font, int width)
        {
            return MeasureWrappedSize(text, font, width).Height;
        }

        // ------------------------------------------------------------------
        // Legends: small capitals, as words are printed on a front panel. They
        // name things: a panel, a column, a figure, a kind. Sentences are never
        // set this way.
        //
        // Drawn and measured as one word, with the font's own spacing. (Up to
        // 1.9 they were drawn a letter at a time with a pixel between; on
        // Windows each letter measured far wider alone than it draws, and the
        // words came out spaced like P O S I T I O N: docs/development.md, trap 82.)

        public static int LegendHeight
        {
            get { return Caps.Height; }
        }

        // A legend's letters: capitals, except that a unit keeps its own (MHz
        // is not MHZ). Only a word by itself is a unit: the callsign W1MHZ is
        // left as it is.
        private static string Capitals(string text)
        {
            text = text.ToUpperInvariant();
            if (text.IndexOf("HZ", StringComparison.Ordinal) > 0)
            {
                text = UnitWord(text, "MHZ", "MHz");
                text = UnitWord(text, "KHZ", "kHz");
            }
            return text;
        }

        private static string UnitWord(string text, string word, string unit)
        {
            int at = 0;
            while ((at = text.IndexOf(word, at, StringComparison.Ordinal)) >= 0)
            {
                int end = at + word.Length;
                bool before = at > 0 && (char.IsLetterOrDigit(text[at - 1]) || text[at - 1] == '-');
                bool after = end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '-');
                if (!before && !after)
                {
                    text = text.Substring(0, at) + unit + text.Substring(end);
                }
                at = end;
            }
            return text;
        }

        public static int LegendWidth(string text)
        {
            return string.IsNullOrEmpty(text) ? 0 : Measure(Capitals(text), Caps).Width;
        }

        // align: -1 from the left edge of r, 0 in its middle, 1 against its
        // right edge. Cut short with "..." when it does not fit.
        public static void DrawLegend(Graphics g, string text, Rectangle r, Color color, int align = -1)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            TextRenderer.DrawText(g, Capitals(text), Caps, r, color,
                OneLine | ((align > 0) ? TextFormatFlags.Right : (align == 0) ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }

        // A tag: a legend on a small plate with an edge, as a label is
        // stamped. Returns its width. The tag is centred on the height of r
        // and starts at its left edge.
        public static int Tag(Graphics g, string text, Rectangle r, Tone tone)
        {
            if (tone == Tone.Lit)
            {
                // As the flags on the radio's display are: its light on its dark.
                return Tag(g, text, r, LitDark, Lit);
            }
            return Tag(g, text, r, Soft(tone), InkOf(tone));
        }

        public static int Tag(Graphics g, string text, Rectangle r, Color back, Color ink)
        {
            int padX = S(7);
            int height = Math.Min(r.Height, LegendHeight + S(6));
            int width = Math.Min(r.Width, LegendWidth(text) + padX * 2);
            if (width <= padX * 2)
            {
                return 0;
            }
            var box = new Rectangle(r.X, r.Y + (r.Height - height) / 2, width, height);
            FillRound(g, back, box, Corner);
            StrokeRound(g, Mix(back, ink, 0.38f), box, Corner, EdgeWidth);
            DrawLegend(g, text, new Rectangle(box.X + padX, box.Y, box.Width - padX * 2, box.Height), ink);
            return width;
        }

        public static int TagWidth(string text)
        {
            return LegendWidth(text) + S(7) * 2;
        }

        // A count on a tab: its figure centred on a round-ended plate, no
        // edge. Centred both ways, because Windows measures a legend wider
        // than it draws it, and one set from the left looks pushed aside.
        public static int PillHeight
        {
            get { return LegendHeight + S(5); }
        }

        public static int PillWidth(string text)
        {
            return Math.Max(PillHeight, LegendWidth(text) + PillHeight);
        }

        public static void Pill(Graphics g, string text, Rectangle r, Color back, Color ink)
        {
            int height = Math.Min(r.Height, PillHeight);
            int width = Math.Min(r.Width, PillWidth(text));
            if (width <= 0 || height <= 0)
            {
                return;
            }
            var box = new Rectangle(r.X, r.Y + (r.Height - height) / 2, width, height);
            Smooth(g);
            FillRound(g, back, box, height / 2f);
            DrawLegend(g, text, box, ink, 0);
        }
    }

    // The right-click menus, in the window's own colours instead of the grey
    // of 2005: square, with a hard edge.
    internal sealed class MenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Theme.Selected; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Selected; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Selected; } }
        public override Color MenuItemBorder { get { return Theme.Selected; } }
        public override Color MenuBorder { get { return Theme.LineStrong; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Well; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Well; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Well; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Well; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Well; } }
    }

    internal static class Menus
    {
        // A right-click menu in the window's look. Each item: its words and what it does.
        public static ContextMenuStrip Make()
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false },
                Font = Theme.Small,
                ShowImageMargin = false,
                BackColor = Theme.Well,
                ForeColor = Theme.Text,
                Padding = new Padding(Theme.S(4)),
            };
            return menu;
        }

        public static ToolStripMenuItem Add(ContextMenuStrip menu, string text, Action act)
        {
            var item = new ToolStripMenuItem(text) { Padding = new Padding(Theme.S(8), Theme.S(5), Theme.S(8), Theme.S(5)) };
            item.Click += (s, e) => act();
            menu.Items.Add(item);
            return item;
        }
    }
}
