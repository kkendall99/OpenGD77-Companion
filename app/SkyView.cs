// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Satellites tab's picture of the sky, as the radio's Satellite screen
// draws it, on glass like the radio's display: north up, rings for the
// horizon, 30 and 60 degrees, the pass as a path from where it rises (a ring)
// to where it sets (an arrow), and a dot for the satellite while it is up.
//
// Under it, FactLines: the pass's facts, one to a line, a short legend at
// the left and the figure after it.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class SkyView : Control
    {
        private static readonly Color GlassTop = Color.FromArgb(0xD2, 0xE4, 0x84);
        private static readonly Color GlassBottom = Color.FromArgb(0xB2, 0xCB, 0x58);
        private static readonly Color Ink = RadioDisplay.Dark;
        private static readonly Color InkSoft = Color.FromArgb(120, RadioDisplay.Dark);
        private static readonly Color InkFaint = Color.FromArgb(60, RadioDisplay.Dark);

        private List<SkyPoint> track;
        private bool hasNow;
        private SkyPoint now;
        private string words = "";

        public SkyView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Surface;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "The pass across the sky";
        }

        // The pass's path; where the satellite is now, when it is up; a word
        // on the glass when there is no pass to draw.
        public void Show(List<SkyPoint> path, SkyPoint? at, string empty)
        {
            track = path;
            hasNow = at.HasValue;
            now = at.HasValue ? at.Value : new SkyPoint();
            words = empty ?? "";
            Invalidate();
        }

        private static PointF Place(RectangleF sky, double azimuth, double elevation)
        {
            double r = sky.Width / 2.0 * (90.0 - Math.Max(0.0, Math.Min(90.0, elevation))) / 90.0;
            double a = azimuth * Math.PI / 180.0;
            return new PointF((float)(sky.X + sky.Width / 2.0 + r * Math.Sin(a)), (float)(sky.Y + sky.Height / 2.0 - r * Math.Cos(a)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(12);
            int side = Math.Max(Theme.S(60), Math.Min(Width, Height) - pad * 2);
            var glass = new Rectangle((Width - side) / 2, (Height - side) / 2, side, side);
            Theme.Smooth(g);
            using (GraphicsPath shape = Theme.RoundPath(glass, Theme.S(3)))
            using (var face = new LinearGradientBrush(glass, GlassTop, GlassBottom, LinearGradientMode.Vertical))
            using (var rim = new Pen(RadioDisplay.Rim, Theme.EdgeWidth))
            {
                g.FillPath(face, shape);
                g.DrawPath(rim, shape);
            }

            int letter = Theme.Measure("W", Theme.SmallBold).Height;
            int inset = letter + Theme.S(6);
            var sky = new RectangleF(glass.X + inset, glass.Y + inset, glass.Width - inset * 2, glass.Height - inset * 2);
            float cx = sky.X + sky.Width / 2f, cy = sky.Y + sky.Height / 2f;
            using (var horizon = new Pen(Ink, Theme.S(2)))
            using (var ring = new Pen(InkSoft, Math.Max(1f, Theme.S(1))) { DashStyle = DashStyle.Dot })
            using (var cross = new Pen(InkFaint, Math.Max(1f, Theme.S(1))))
            {
                g.DrawLine(cross, sky.X, cy, sky.Right, cy);
                g.DrawLine(cross, cx, sky.Y, cx, sky.Bottom);
                foreach (double el in new[] { 30.0, 60.0 })
                {
                    float r = (float)(sky.Width / 2.0 * (90.0 - el) / 90.0);
                    g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                }
                g.DrawEllipse(horizon, sky);
            }
            // The compass points, outside the horizon.
            DrawLetter(g, "N", cx, glass.Y + Theme.S(3) + letter / 2f);
            DrawLetter(g, "S", cx, glass.Bottom - Theme.S(3) - letter / 2f);
            DrawLetter(g, "E", glass.Right - Theme.S(4) - letter / 2f, cy);
            DrawLetter(g, "W", glass.X + Theme.S(4) + letter / 2f, cy);
            // The rings' heights, along the line to the north-east.
            foreach (double el in new[] { 30.0, 60.0 })
            {
                PointF at = Place(sky, 45, el);
                Theme.Draw(g, ((int)el).ToString() + "°", Theme.Small, new Rectangle((int)at.X + Theme.S(2), (int)at.Y - Theme.S(1), Theme.S(40), letter), InkSoft, Theme.Plain | TextFormatFlags.SingleLine);
            }

            if (track != null && track.Count >= 2)
            {
                var points = new PointF[track.Count];
                for (int i = 0; i < track.Count; i++)
                {
                    points[i] = Place(sky, track[i].Azimuth, track[i].Elevation);
                }
                using (var path = new Pen(Ink, Theme.S(2)) { LineJoin = LineJoin.Round })
                {
                    g.DrawLines(path, points);
                }
                // Where it rises: a ring. Where it sets: an arrowhead along the path.
                float mark = Theme.S(5);
                using (var pen = new Pen(Ink, Theme.S(2)))
                using (var fill = new SolidBrush(GlassTop))
                {
                    g.FillEllipse(fill, points[0].X - mark, points[0].Y - mark, mark * 2, mark * 2);
                    g.DrawEllipse(pen, points[0].X - mark, points[0].Y - mark, mark * 2, mark * 2);
                }
                PointF end = points[points.Length - 1], before = points[Math.Max(0, points.Length - 3)];
                double dx = end.X - before.X, dy = end.Y - before.Y, len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 0.1)
                {
                    dx /= len;
                    dy /= len;
                    float a = Theme.S(10), w = Theme.S(6);
                    var head = new[]
                    {
                        new PointF(end.X + (float)(dx * a * 0.4), end.Y + (float)(dy * a * 0.4)),
                        new PointF(end.X - (float)(dx * a * 0.6 - dy * w), end.Y - (float)(dy * a * 0.6 + dx * w)),
                        new PointF(end.X - (float)(dx * a * 0.6 + dy * w), end.Y - (float)(dy * a * 0.6 - dx * w)),
                    };
                    using (var brush = new SolidBrush(Ink))
                    {
                        g.FillPolygon(brush, head);
                    }
                }
            }
            if (hasNow && now.Elevation >= 0)
            {
                PointF p = Place(sky, now.Azimuth, now.Elevation);
                float r = Theme.S(7);
                using (var brush = new SolidBrush(Ink))
                using (var halo = new Pen(Ink, Math.Max(1f, Theme.S(1))))
                {
                    g.FillEllipse(brush, p.X - r, p.Y - r, r * 2, r * 2);
                    g.DrawEllipse(halo, p.X - r - Theme.S(4), p.Y - r - Theme.S(4), (r + Theme.S(4)) * 2, (r + Theme.S(4)) * 2);
                }
            }
            if ((track == null || track.Count < 2) && words.Length > 0)
            {
                var box = new Rectangle((int)sky.X + Theme.S(16), (int)cy - letter * 2, (int)sky.Width - Theme.S(32), letter * 4);
                Theme.Draw(g, words, Theme.SmallBold, box, Ink, Theme.Wrapped | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private static void DrawLetter(Graphics g, string text, float cx, float cy)
        {
            Size size = Theme.Measure(text, Theme.SmallBold);
            Theme.Draw(g, text, Theme.SmallBold, new Rectangle((int)(cx - size.Width / 2f), (int)(cy - size.Height / 2f), size.Width + Theme.S(2), size.Height), Ink, Theme.Plain | TextFormatFlags.SingleLine);
        }
    }

    // Facts, one to a line: the legend in small capitals at the left, the
    // figure after it, a faint rule between lines.
    internal sealed class FactLines : Control
    {
        private List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>>();
        private string shown = "";

        public FactLines()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Surface;
        }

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
            Invalidate();
        }

        public static int LineHigh { get { return Theme.S(30); } }

        public int Count { get { return facts.Count; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(14), high = LineHigh, y = Theme.S(4);
            if (facts.Count * high > Height - y)
            {
                // More lines than room: they draw closer before any is left out.
                high = Math.Max(Theme.S(24), (Height - y) / facts.Count);
            }
            int legend = Theme.S(60);
            foreach (var f in facts)
            {
                legend = Math.Max(legend, Theme.LegendWidth(f.Key));
            }
            legend += Theme.S(16);
            for (int i = 0; i < facts.Count && y + high <= Height + Theme.S(2); i++)
            {
                if (i > 0)
                {
                    Theme.Hairline(g, Theme.Line, pad, y, Width - pad);
                }
                Theme.DrawLegend(g, facts[i].Key, new Rectangle(pad, y, legend, high), Theme.TextMuted);
                Theme.Draw(g, facts[i].Value, Theme.BodyBold, new Rectangle(pad + legend, y, Math.Max(1, Width - pad * 2 - legend), high), Theme.Text);
                y += high;
            }
        }
    }
}
