// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The look of the program in one place: its colours, its type, its measures,
// and the few drawing calls everything on screen is made from. Every control
// in this folder draws itself with these (docs/development.md, 7.5),
// so a change here changes the whole window.
//
// The window is a dark band (the "ink") across the top, carrying the state of
// the radio and the pages' tabs, over a light page of white cards. Green is
// the colour of a live radio: connected, on the air now, delivered. Amber
// asks for attention, red says something failed, and nothing else is coloured.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    // What a colour is used to say. Each has a strong colour (a dot, a bar), a
    // soft one (the background of a tag) and an ink (text on the soft one).
    internal enum Tone { None, Green, Amber, Red, Blue, Violet, Grey }

    internal static class Theme
    {
        // The dark band: a navy that is plainly blue, also on a screen that
        // shows dark colours darker than they are, so that the band and the
        // title bar over it do not read as black and the radio's black panel
        // stands out in it. It runs from Ink at the left to InkFar at the right.
        public static readonly Color Ink = Color.FromArgb(0x12, 0x29, 0x4B);
        public static readonly Color InkFar = Color.FromArgb(0x1B, 0x3C, 0x6E);
        public static readonly Color InkRaised = Color.FromArgb(0x20, 0x41, 0x72);
        public static readonly Color InkLine = Color.FromArgb(0x31, 0x56, 0x8C);
        public static readonly Color OnInk = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static readonly Color OnInkSoft = Color.FromArgb(0xCB, 0xD7, 0xE8);
        public static readonly Color OnInkMuted = Color.FromArgb(0xA2, 0xB3, 0xCD);
        public static readonly Color InkBar = Color.FromArgb(0x48, 0x69, 0x9E);       // the quiet bars of the activity strip

        // The light page.
        public static readonly Color Page = Color.FromArgb(0xF1, 0xF4, 0xF8);
        public static readonly Color Surface = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static readonly Color Hover = Color.FromArgb(0xF1, 0xF5, 0xFA);
        public static readonly Color Selected = Color.FromArgb(0xE2, 0xEC, 0xFD);
        public static readonly Color Line = Color.FromArgb(0xE2, 0xE7, 0xEF);
        public static readonly Color LineStrong = Color.FromArgb(0xC3, 0xCC, 0xD9);
        public static readonly Color Text = Color.FromArgb(0x15, 0x1F, 0x2E);
        public static readonly Color TextSoft = Color.FromArgb(0x4D, 0x5B, 0x6E);
        public static readonly Color TextMuted = Color.FromArgb(0x6E, 0x7B, 0x8D);
        public static readonly Color Disabled = Color.FromArgb(0xA6, 0xB0, 0xBE);

        // The colours that say something.
        public static readonly Color Green = Color.FromArgb(0x1F, 0xC9, 0x80);
        public static readonly Color GreenBright = Color.FromArgb(0x4B, 0xE3, 0xA0);
        public static readonly Color GreenDeep = Color.FromArgb(0x17, 0xAE, 0x6E);
        public static readonly Color GreenSoft = Color.FromArgb(0xDF, 0xF7, 0xEA);
        public static readonly Color GreenInk = Color.FromArgb(0x0A, 0x6B, 0x41);
        public static readonly Color OnGreen = Color.FromArgb(0x04, 0x2A, 0x19);
        public static readonly Color Amber = Color.FromArgb(0xF5, 0xA6, 0x23);
        public static readonly Color AmberSoft = Color.FromArgb(0xFF, 0xF1, 0xD1);
        public static readonly Color Found = Color.FromArgb(0xFF, 0xD8, 0x4D);       // a highlighter's yellow, behind what a search found
        public static readonly Color AmberInk = Color.FromArgb(0x7A, 0x4A, 0x00);
        public static readonly Color OnAmber = Color.FromArgb(0x3D, 0x25, 0x00);
        public static readonly Color Red = Color.FromArgb(0xE5, 0x48, 0x4D);
        public static readonly Color RedSoft = Color.FromArgb(0xFD, 0xE8, 0xE8);
        public static readonly Color RedInk = Color.FromArgb(0xA8, 0x1F, 0x26);
        public static readonly Color Blue = Color.FromArgb(0x2B, 0x6C, 0xF0);
        public static readonly Color BlueSoft = Color.FromArgb(0xE4, 0xED, 0xFE);
        public static readonly Color BlueInk = Color.FromArgb(0x1B, 0x4D, 0xB8);
        public static readonly Color Violet = Color.FromArgb(0x7C, 0x5C, 0xF6);
        public static readonly Color VioletSoft = Color.FromArgb(0xEE, 0xE9, 0xFF);
        public static readonly Color VioletInk = Color.FromArgb(0x4C, 0x33, 0xB5);
        public static readonly Color GreySoft = Color.FromArgb(0xEA, 0xEE, 0xF4);
        public static readonly Color GreyInk = Color.FromArgb(0x47, 0x54, 0x66);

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
        public static Font Label { get; private set; }       // column headings, tags
        public static Font Caps { get; private set; }        // the small capitals over a figure
        public static Font Heading { get; private set; }     // a card's title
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
                case Tone.Violet: return Violet;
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
                case Tone.Violet: return VioletSoft;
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
                case Tone.Violet: return VioletInk;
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
                g.FillRectangle(brush, x1, y, x2 - x1, Math.Max(1, (int)Math.Round(Scale * 0.75f)));
            }
            g.SmoothingMode = before;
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

        // A tag: a word on a soft, rounded ground. Returns its width. The tag
        // is centred on the height of r and starts at its left edge.
        public static int Tag(Graphics g, string text, Rectangle r, Tone tone)
        {
            return Tag(g, text, r, Soft(tone), InkOf(tone));
        }

        public static int Tag(Graphics g, string text, Rectangle r, Color back, Color ink)
        {
            Size size = Measure(text, Label);
            int padX = S(9);
            int height = Math.Min(r.Height, size.Height + S(6));
            int width = Math.Min(r.Width, size.Width + padX * 2);
            if (width <= padX * 2)
            {
                return 0;
            }
            var box = new Rectangle(r.X, r.Y + (r.Height - height) / 2, width, height);
            FillRound(g, back, box, height / 2f);
            Draw(g, text, Label, new Rectangle(box.X + padX, box.Y, box.Width - padX * 2, box.Height), ink);
            return width;
        }

        public static int TagWidth(string text)
        {
            return Measure(text, Label).Width + S(9) * 2;
        }
    }

    // The right-click menus, in the window's own colours instead of the grey
    // of 2005.
    internal sealed class MenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Theme.Selected; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Selected; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Selected; } }
        public override Color MenuItemBorder { get { return Theme.Selected; } }
        public override Color MenuBorder { get { return Theme.LineStrong; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Surface; } }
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
                BackColor = Theme.Surface,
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
