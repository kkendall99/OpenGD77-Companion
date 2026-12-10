// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Larger parts the pages share: a notice (a sentence on a coloured ground,
// with a bar of its colour at the left and a picture that says which kind), a
// row of figures each under its name, and the picture and colour that stand
// for what a station is.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // A sentence that must be noticed: amber for something to put right,
    // green for something that went well, red for something that failed,
    // none for a plain remark. As tall as its words need at its width.
    internal sealed class Notice : Control
    {
        private Tone tone = Tone.Amber;
        private bool plain;

        public Notice()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Font = Theme.Small;
            Height = Theme.S(44);
        }

        // Without a ground: only the picture and the words, on whatever is behind.
        public bool Plain
        {
            get { return plain; }
            set { plain = value; Invalidate(); }
        }

        public Tone Tone
        {
            get { return tone; }
            set { tone = value; Invalidate(); }
        }

        public void Say(string text, Tone how)
        {
            text = text ?? "";
            if (Text != text || tone != how)
            {
                tone = how;
                Text = text;
                Fit();
                Invalidate();
            }
        }

        private int Left0 { get { return (plain ? 0 : Theme.S(18)) + ((tone == Tone.None) ? 0 : Theme.S(20) + Theme.S(10)); } }

        // How high it would be with these words, at the width it has and in
        // the tone it has: for a caller that must know before it says them
        // whether they will move what is under it.
        public int HeightFor(string text)
        {
            int words = Theme.MeasureWrapped(text ?? "", Font, Math.Max(Theme.S(60), Width - Left0 - Theme.S(14)));
            return plain ? Math.Max(words, Theme.S(22)) + Theme.S(4) : Math.Max(Theme.S(44), words + Theme.S(12) * 2);
        }

        public void Fit()
        {
            if (Width <= 0)
            {
                return;
            }
            int height = HeightFor(Text);
            if (Height != height && Dock != DockStyle.Fill)
            {
                Height = height;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Fit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Page);
            if (Text.Length == 0)
            {
                return;
            }
            Theme.Smooth(g);
            if (!plain)
            {
                var all = new RectangleF(0, 0, Width, Height);
                Theme.FillRound(g, Theme.Soft(tone), all, Theme.Corner);
                Theme.StrokeRound(g, Theme.Mix(Theme.Soft(tone), Theme.InkOf(tone), 0.38f), all, Theme.Corner, Theme.EdgeWidth);
                if (tone != Tone.None)
                {
                    Theme.Fill(g, Theme.Strong(tone), new Rectangle(0, 0, Theme.S(5), Height));
                }
            }
            int x = plain ? 0 : Theme.S(18);
            Color ink = (tone == Tone.None) ? Theme.TextSoft : Theme.InkOf(tone);
            int words = Theme.MeasureWrapped(Text, Font, Math.Max(Theme.S(60), Width - Left0 - Theme.S(14)));
            int top = plain ? Theme.S(1) : Math.Max(Theme.S(6), (Height - words) / 2);
            if (tone != Tone.None)
            {
                int side = Theme.S(20);
                Glyph glyph = (tone == Tone.Green) ? Glyph.Check : ((tone == Tone.Blue || tone == Tone.Grey) ? Glyph.Refresh : Glyph.Warning);
                Icons.Draw(g, glyph, new RectangleF(x, top + (Math.Min(words, Font.Height) - side) / 2f, side, side), ink, 2.1f);
                x += side + Theme.S(10);
            }
            Theme.Draw(g, Text, Font, new Rectangle(x, top, Math.Max(1, Width - x - Theme.S(14)), words + Theme.S(2)), ink, Theme.Wrapped);
        }
    }

    // Figures, each under its name in small capitals, side by side with a
    // line between each two, and on to the next line when the window is
    // narrow: the top of the Details page.
    internal sealed class Facts : Control
    {
        private List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>>();
        private string shown = "";

        public Facts()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Surface;
            Height = Theme.S(60);
        }

        public event EventHandler HeightNeeded;

        public void Set(List<KeyValuePair<string, string>> list)
        {
            var key = new System.Text.StringBuilder();
            foreach (var f in list)
            {
                key.Append(f.Key).Append('\n').Append(f.Value).Append('\n');
            }
            if (key.ToString() == shown)
            {
                return;
            }
            shown = key.ToString();
            facts = list;
            Fit();
            Invalidate();
        }

        private void Fit()
        {
            int height = Place(null);
            if (height != Height)
            {
                Height = height;
                HeightNeeded?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Fit();
        }

        // Draws when g is given; returns the height all of it takes.
        private int Place(Graphics g)
        {
            int padX = Theme.S(14), gap = Theme.S(34), rowGap = Theme.S(12);
            int nameHeight = Theme.LegendHeight + Theme.S(4), valueHeight = Theme.BodyBold.Height;
            int rowHeight = nameHeight + valueHeight;
            int x = padX, y = Theme.S(8);
            foreach (var f in facts)
            {
                int w = Math.Max(Theme.LegendWidth(f.Key), Theme.Measure(f.Value, Theme.BodyBold).Width) + Theme.S(2);
                w = Math.Min(w, Math.Max(Theme.S(60), Width - padX * 2));
                if (x > padX && x + w > Width - padX)
                {
                    x = padX;
                    y += rowHeight + rowGap;
                }
                if (g != null)
                {
                    if (x > padX)
                    {
                        Theme.Upright(g, Theme.Line, x - gap / 2, y + Theme.S(2), y + rowHeight - Theme.S(2));
                    }
                    Theme.DrawLegend(g, f.Key, new Rectangle(x, y, w, nameHeight), Theme.TextMuted);
                    Theme.Draw(g, f.Value, Theme.BodyBold, new Rectangle(x, y + nameHeight, w, valueHeight), Theme.Text);
                }
                x += w + gap;
            }
            return y + rowHeight + Theme.S(10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            Place(e.Graphics);
        }
    }

    // What stands for a station in a list: a small picture on a square plate.
    // A car for anything on wheels, a house for a station at home, a cloud for
    // weather, a mast for digipeaters and gateways. APRS says what a station
    // is with two characters in its position (the "symbol"); this reads the
    // common ones. Colour: blue for stations, teal for weather, grey for the
    // network's own machinery, amber for a message to this station.
    internal static class StationLook
    {
        public static Glyph Picture(HeardStation s, out Tone tone)
        {
            if (s == null)
            {
                tone = Tone.Grey;
                return Glyph.Wave;
            }
            if (s.What == "Message for you")
            {
                tone = Tone.Amber;
                return Glyph.Envelope;
            }
            bool weather = s.LastDecoded != null && s.LastDecoded.Weather != null;
            return Picture(s.Position, weather, out tone);
        }

        public static Glyph Picture(AprsPosition p, bool weather, out Tone tone)
        {
            if (weather || (p != null && p.SymbolCode == '_'))
            {
                tone = Tone.Teal;
                return Glyph.Cloud;
            }
            if (p == null)
            {
                tone = Tone.Grey;
                return Glyph.Wave;
            }
            tone = Tone.Blue;
            switch (p.SymbolCode)
            {
                case '>': case 'k': case 'u': case 'v': case 'j': case 'R': case 'U':
                case 'f': case 'a': case 'P': case '<': case 'b': case '=': case '*':
                    return Glyph.Car;
                case '-': case 'y': case 'z':
                    return Glyph.Home;
                case '[': case 'e':
                    return Glyph.Person;
                case '\'': case '^': case 'O': case 'X': case 'g':
                    return Glyph.Plane;
                case 's': case 'Y': case 'C':
                    return Glyph.Boat;
                case '#': case '&': case 'r': case 'I': case 'm': case 'n':
                    tone = Tone.Grey;
                    return Glyph.Tower;
                default:
                    return Glyph.Pin;
            }
        }

        // What kind of station it is, for the Filters window (MapFilter.Looks):
        // by the picture it has on the map, a message for this station or not.
        public static string LookOf(HeardStation s)
        {
            Tone tone;
            Glyph g = Picture(s.Position, s.LastDecoded != null && s.LastDecoded.Weather != null, out tone);
            switch (g)
            {
                case Glyph.Car: return "Car";
                case Glyph.Home: return "Home";
                case Glyph.Person: return "Person";
                case Glyph.Plane: return "Plane";
                case Glyph.Boat: return "Boat";
                case Glyph.Cloud: return "Weather";
                case Glyph.Tower: return "Tower";
                default: return "Other";
            }
        }

        // The picture of a kind of station (MapFilter.Looks).
        public static Glyph LookPicture(string look)
        {
            switch (look)
            {
                case "Car": return Glyph.Car;
                case "Home": return Glyph.Home;
                case "Person": return Glyph.Person;
                case "Plane": return Glyph.Plane;
                case "Boat": return Glyph.Boat;
                case "Weather": return Glyph.Cloud;
                case "Tower": return Glyph.Tower;
                default: return Glyph.Pin;
            }
        }

        // The colour of the tag that names a kind of packet.
        public static Tone KindTone(string kind)
        {
            if (kind == "Message for you")
            {
                return Tone.Amber;
            }
            if (kind == "Position")
            {
                return Tone.Blue;
            }
            if (kind == "Weather")
            {
                return Tone.Teal;
            }
            return Tone.Grey;
        }
    }
}
