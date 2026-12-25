// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The small pictures: line drawings made here from lines, arcs and dots, so
// that the program needs no picture files and no icon font, and they stay
// sharp at any screen scale. Each is drawn in a box 24 units square.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace OpenGD77Companion
{
    internal enum Glyph
    {
        None,
        // The pages.
        Tower, Chat, Stack, Radio, Sliders, Pulse, Speaker, Map, Picture, Bars, Satellite, Crossband,
        // Things to press.
        Search, Download, Plus, Minus, Send, Refresh, Check, Warning, Folder, Copy, ChevronDown, ChevronUp, Close, Trash, Play, Pause, Loop, Pencil, Filter, Back, Question,
        // What a station is.
        Car, Home, Cloud, Person, Plane, Pin, Wave, Envelope, Boat,
    }

    internal static class Icons
    {
        // glyph in box, in one colour. weight: the line's width in units of the
        // 24-unit box (1.8 suits 18 to 24 pixels).
        public static void Draw(Graphics g, Glyph glyph, RectangleF box, Color color, float weight = 1.8f)
        {
            if (glyph == Glyph.None || box.Width <= 0 || box.Height <= 0)
            {
                return;
            }
            GraphicsState state = g.Save();
            try
            {
                Theme.Smooth(g);
                float side = Math.Min(box.Width, box.Height);
                g.TranslateTransform(box.X + (box.Width - side) / 2f, box.Y + (box.Height - side) / 2f);
                g.ScaleTransform(side / 24f, side / 24f);
                using (var pen = new Pen(color, weight) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var brush = new SolidBrush(color))
                {
                    Paint(g, glyph, pen, brush);
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        // An arrow pointing the way of a compass bearing: 0 up (north), 90 right (east).
        public static void DrawBearing(Graphics g, double bearingDeg, RectangleF box, Color color)
        {
            if (double.IsNaN(bearingDeg))
            {
                return;
            }
            GraphicsState state = g.Save();
            try
            {
                Theme.Smooth(g);
                float side = Math.Min(box.Width, box.Height);
                g.TranslateTransform(box.X + box.Width / 2f, box.Y + box.Height / 2f);
                g.RotateTransform((float)bearingDeg);
                g.ScaleTransform(side / 24f, side / 24f);
                using (var brush = new SolidBrush(color))
                {
                    g.FillPolygon(brush, new[] { P(0, -9.5f), P(6.5f, 8.5f), P(0, 4.5f), P(-6.5f, 8.5f) });
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        // A glyph on a small square plate with an edge, softly coloured: what
        // a station is.
        public static void DrawChip(Graphics g, Glyph glyph, Tone tone, RectangleF box)
        {
            GraphicsState state = g.Save();
            Theme.Smooth(g);
            float r = Math.Min(box.Width, box.Height) / 2f;
            var plate = new RectangleF(box.X + box.Width / 2f - r, box.Y + box.Height / 2f - r, r * 2f, r * 2f);
            Theme.FillRound(g, Theme.Soft(tone), plate, Theme.Corner);
            Theme.StrokeRound(g, Theme.Mix(Theme.Soft(tone), Theme.InkOf(tone), 0.38f), plate, Theme.Corner, Theme.EdgeWidth);
            g.Restore(state);
            float inset = r * 0.40f;
            Draw(g, glyph, RectangleF.Inflate(box, -inset, -inset), Theme.InkOf(tone), 2.1f);
        }

        private static PointF P(float x, float y)
        {
            return new PointF(x, y);
        }

        private static void Lines(Graphics g, Pen pen, params float[] xy)
        {
            var points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            }
            g.DrawLines(pen, points);
        }

        private static void Closed(Graphics g, Pen pen, params float[] xy)
        {
            var points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            }
            g.DrawPolygon(pen, points);
        }

        private static void Circle(Graphics g, Pen pen, float cx, float cy, float r)
        {
            g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
        }

        private static void Dot(Graphics g, Brush brush, float cx, float cy, float r)
        {
            g.FillEllipse(brush, cx - r, cy - r, r * 2f, r * 2f);
        }

        // Part of a circle: from an angle, clockwise, both in degrees, 0 to the right.
        private static void Arc(Graphics g, Pen pen, float cx, float cy, float r, float from, float sweep)
        {
            g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, from, sweep);
        }

        private static void Box(Graphics g, Pen pen, float x, float y, float w, float h, float radius)
        {
            using (GraphicsPath path = Theme.RoundPath(new RectangleF(x, y, w, h), radius))
            {
                g.DrawPath(pen, path);
            }
        }

        private static void Paint(Graphics g, Glyph glyph, Pen pen, Brush brush)
        {
            switch (glyph)
            {
                case Glyph.Tower:
                    Dot(g, brush, 12, 8.5f, 2.1f);
                    Lines(g, pen, 12, 10.5f, 8, 21);
                    Lines(g, pen, 12, 10.5f, 16, 21);
                    Lines(g, pen, 9.6f, 17, 14.4f, 17);
                    Arc(g, pen, 12, 8.5f, 5.2f, -42, 84);
                    Arc(g, pen, 12, 8.5f, 5.2f, 138, 84);
                    Arc(g, pen, 12, 8.5f, 9.2f, -40, 80);
                    Arc(g, pen, 12, 8.5f, 9.2f, 140, 80);
                    break;

                case Glyph.Chat:
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(3, 4, 6, 6, 180, 90);
                        path.AddArc(15, 4, 6, 6, 270, 90);
                        path.AddArc(15, 11, 6, 6, 0, 90);
                        path.AddLine(18, 17, 11.5f, 17);
                        path.AddLine(11.5f, 17, 7, 21);
                        path.AddLine(7, 21, 7, 17);
                        path.AddArc(3, 11, 6, 6, 90, 90);
                        path.CloseFigure();
                        g.DrawPath(pen, path);
                    }
                    break;

                case Glyph.Stack:
                    Dot(g, brush, 4.5f, 6.5f, 1.4f);
                    Dot(g, brush, 4.5f, 12, 1.4f);
                    Dot(g, brush, 4.5f, 17.5f, 1.4f);
                    Lines(g, pen, 9, 6.5f, 20.5f, 6.5f);
                    Lines(g, pen, 9, 12, 20.5f, 12);
                    Lines(g, pen, 9, 17.5f, 20.5f, 17.5f);
                    break;

                case Glyph.Radio:
                    Box(g, pen, 3, 8.5f, 18, 12, 2.5f);
                    Lines(g, pen, 7, 8.5f, 16, 3);
                    Circle(g, pen, 8.5f, 14.5f, 2.6f);
                    Lines(g, pen, 14, 12.5f, 17.5f, 12.5f);
                    Lines(g, pen, 14, 16.5f, 17.5f, 16.5f);
                    break;

                case Glyph.Sliders:
                    Lines(g, pen, 3, 6.5f, 6.4f, 6.5f);
                    Circle(g, pen, 9, 6.5f, 2.4f);
                    Lines(g, pen, 11.6f, 6.5f, 21, 6.5f);
                    Lines(g, pen, 3, 12, 12.4f, 12);
                    Circle(g, pen, 15, 12, 2.4f);
                    Lines(g, pen, 17.6f, 12, 21, 12);
                    Lines(g, pen, 3, 17.5f, 5.4f, 17.5f);
                    Circle(g, pen, 8, 17.5f, 2.4f);
                    Lines(g, pen, 10.6f, 17.5f, 21, 17.5f);
                    break;

                case Glyph.Pulse:
                    Lines(g, pen, 2.5f, 12.5f, 7, 12.5f, 9.8f, 5.5f, 14, 19, 16.8f, 12.5f, 21.5f, 12.5f);
                    break;

                case Glyph.Crossband:
                    // One way over the other: in on one band, out on the other.
                    Lines(g, pen, 3, 8, 21, 8);
                    Lines(g, pen, 16.5f, 3.5f, 21, 8);
                    Lines(g, pen, 16.5f, 12.5f, 21, 8);
                    Lines(g, pen, 21, 17, 3, 17);
                    Lines(g, pen, 7.5f, 12.5f, 3, 17);
                    Lines(g, pen, 7.5f, 21.5f, 3, 17);
                    break;
                case Glyph.Bars:
                    // A band at a glance: signals of different strengths on a base line.
                    Lines(g, pen, 3, 20, 21, 20);
                    Lines(g, pen, 6, 16.2f, 6, 13.5f);
                    Lines(g, pen, 10, 16.2f, 10, 5);
                    Lines(g, pen, 14, 16.2f, 14, 10.5f);
                    Lines(g, pen, 18, 16.2f, 18, 8);
                    break;

                case Glyph.Satellite:
                    // A body with a solar panel either side, and its signal.
                    Closed(g, pen, 12, 8.6f, 15.4f, 12, 12, 15.4f, 8.6f, 12);
                    Closed(g, pen, 3.2f, 7.4f, 7.4f, 3.2f, 10.4f, 6.2f, 6.2f, 10.4f);
                    Closed(g, pen, 13.6f, 17.8f, 17.8f, 13.6f, 20.8f, 16.6f, 16.6f, 20.8f);
                    Lines(g, pen, 8.3f, 8.3f, 10.3f, 10.3f);
                    Lines(g, pen, 13.7f, 13.7f, 15.7f, 15.7f);
                    Arc(g, pen, 9.5f, 14.5f, 4.2f, 100, 70);
                    Arc(g, pen, 9.5f, 14.5f, 7.6f, 100, 70);
                    break;

                case Glyph.Speaker:
                    Closed(g, pen, 3.5f, 9, 7.5f, 9, 12.5f, 4.5f, 12.5f, 19.5f, 7.5f, 15, 3.5f, 15);
                    Arc(g, pen, 12.5f, 12, 4.2f, -45, 90);
                    Arc(g, pen, 12.5f, 12, 8.2f, -45, 90);
                    break;

                case Glyph.Picture:
                    // A framed picture: a hill and the sun.
                    Closed(g, pen, 3, 4.5f, 21, 4.5f, 21, 19.5f, 3, 19.5f);
                    Lines(g, pen, 3, 17, 9, 11, 13, 15, 15.5f, 12.5f, 21, 18);
                    Circle(g, pen, 15.8f, 8.8f, 1.8f);
                    break;

                case Glyph.Play:
                    using (var path = new GraphicsPath())
                    {
                        path.AddPolygon(new[] { P(7, 4.5f), P(19.5f, 12), P(7, 19.5f) });
                        g.FillPath(brush, path);
                    }
                    break;

                case Glyph.Pause:
                    g.FillRectangle(brush, 6.5f, 5, 4, 14);
                    g.FillRectangle(brush, 13.5f, 5, 4, 14);
                    break;

                case Glyph.Loop:
                    // Round and round: an arrow chasing its own tail.
                    Arc(g, pen, 12, 12, 7.5f, 20, 290);
                    Lines(g, pen, 17.4f, 2.6f, 17.4f, 7.4f, 12.6f, 7.4f);
                    break;

                case Glyph.Back:
                    // Back the way it came: an arrow to the left that turns round.
                    Lines(g, pen, 8.6f, 4.6f, 4, 9.2f, 8.6f, 13.8f);
                    Lines(g, pen, 4, 9.2f, 14.5f, 9.2f);
                    Arc(g, pen, 14.5f, 14.2f, 5, -90, 180);
                    Lines(g, pen, 14.5f, 19.2f, 9, 19.2f);
                    break;

                case Glyph.Search:
                    Circle(g, pen, 10.5f, 10.5f, 6.3f);
                    Lines(g, pen, 15.3f, 15.3f, 20.5f, 20.5f);
                    break;

                case Glyph.Download:
                    Lines(g, pen, 12, 3.5f, 12, 15);
                    Lines(g, pen, 7.2f, 10.4f, 12, 15.2f, 16.8f, 10.4f);
                    Lines(g, pen, 4, 16.5f, 4, 20, 20, 20, 20, 16.5f);
                    break;

                case Glyph.Plus:
                    Lines(g, pen, 12, 5, 12, 19);
                    Lines(g, pen, 5, 12, 19, 12);
                    break;

                case Glyph.Minus:
                    Lines(g, pen, 5, 12, 19, 12);
                    break;

                case Glyph.Map:
                    // A map folded in three, the middle panel lower.
                    Closed(g, pen, 3, 6, 9, 3.5f, 15, 6, 21, 3.5f, 21, 18, 15, 20.5f, 9, 18, 3, 20.5f);
                    Lines(g, pen, 9, 3.5f, 9, 18);
                    Lines(g, pen, 15, 6, 15, 20.5f);
                    break;

                case Glyph.Send:
                    Closed(g, pen, 3.5f, 11.2f, 20.5f, 3.8f, 14.2f, 20.2f, 11, 13.2f);
                    Lines(g, pen, 11, 13.2f, 20.5f, 3.8f);
                    break;

                case Glyph.Refresh:
                    Arc(g, pen, 12, 12, 7.8f, -35, 300);
                    Lines(g, pen, 19, 3.4f, 19, 8.2f, 14.2f, 8.2f);
                    break;

                case Glyph.Check:
                    Lines(g, pen, 4.5f, 12.6f, 9.6f, 17.6f, 19.5f, 6.6f);
                    break;

                case Glyph.Question:
                    Circle(g, pen, 12, 12, 9);
                    Arc(g, pen, 12, 9.8f, 2.9f, 180, 225);
                    Lines(g, pen, 14.05f, 11.85f, 12, 13.6f);
                    Dot(g, brush, 12, 16.9f, 1.15f);
                    break;

                case Glyph.Filter:
                    // A funnel.
                    Closed(g, pen, 3.5f, 4.5f, 20.5f, 4.5f, 14, 12.4f, 14, 18.6f, 10, 20.6f, 10, 12.4f);
                    break;

                case Glyph.Warning:
                    Closed(g, pen, 12, 3.6f, 21.4f, 19.8f, 2.6f, 19.8f);
                    Lines(g, pen, 12, 9.6f, 12, 14);
                    Dot(g, brush, 12, 16.9f, 1.15f);
                    break;

                case Glyph.Folder:
                    Closed(g, pen, 3, 6, 9.4f, 6, 11.6f, 8.6f, 21, 8.6f, 21, 19, 3, 19);
                    break;

                case Glyph.Copy:
                    Box(g, pen, 9, 9, 11.5f, 11.5f, 2);
                    Lines(g, pen, 5.6f, 15, 4.6f, 15, 3.6f, 14, 3.6f, 5, 5, 3.6f, 14, 3.6f, 15, 4.6f, 15, 5.6f);
                    break;

                case Glyph.ChevronDown:
                    Lines(g, pen, 6.5f, 9.5f, 12, 15, 17.5f, 9.5f);
                    break;

                case Glyph.ChevronUp:
                    Lines(g, pen, 6.5f, 14.5f, 12, 9, 17.5f, 14.5f);
                    break;

                case Glyph.Close:
                    Lines(g, pen, 6, 6, 18, 18);
                    Lines(g, pen, 18, 6, 6, 18);
                    break;

                case Glyph.Pencil:
                    Lines(g, pen, 15.5f, 4.5f, 19.5f, 8.5f, 9, 19, 4.5f, 19.5f, 5, 15, 15.5f, 4.5f);
                    Lines(g, pen, 13, 7, 17, 11);
                    break;

                case Glyph.Trash:
                    Lines(g, pen, 4, 7, 20, 7);
                    Lines(g, pen, 9.4f, 7, 9.4f, 4.2f, 14.6f, 4.2f, 14.6f, 7);
                    Lines(g, pen, 6.4f, 7, 7.4f, 20, 16.6f, 20, 17.6f, 7);
                    Lines(g, pen, 10.3f, 10.8f, 10.3f, 16.4f);
                    Lines(g, pen, 13.7f, 10.8f, 13.7f, 16.4f);
                    break;

                case Glyph.Car:
                    Lines(g, pen, 6.2f, 11, 8.2f, 6.2f, 15.8f, 6.2f, 17.8f, 11);
                    Box(g, pen, 3, 11, 18, 6.4f, 2);
                    Dot(g, brush, 7.4f, 18.2f, 2);
                    Dot(g, brush, 16.6f, 18.2f, 2);
                    break;

                case Glyph.Home:
                    Lines(g, pen, 3, 11.6f, 12, 3.8f, 21, 11.6f);
                    Lines(g, pen, 5.6f, 10, 5.6f, 20, 18.4f, 20, 18.4f, 10);
                    Lines(g, pen, 10, 20, 10, 14.4f, 14, 14.4f, 14, 20);
                    break;

                case Glyph.Cloud:
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(3, 11, 7.4f, 7.4f, 90, 170);
                        path.AddArc(6.4f, 5, 11, 11, 185, 150);
                        path.AddArc(13.6f, 11, 7.4f, 7.4f, 280, 170);
                        path.CloseFigure();
                        g.DrawPath(pen, path);
                    }
                    break;

                case Glyph.Person:
                    Circle(g, pen, 12, 7.6f, 3.4f);
                    Arc(g, pen, 12, 21.5f, 7.6f, 196, 148);
                    break;

                case Glyph.Plane:
                    Lines(g, pen, 12, 3.2f, 12, 20);
                    Lines(g, pen, 3, 13.6f, 12, 9, 21, 13.6f);
                    Lines(g, pen, 8.4f, 20.6f, 12, 18.2f, 15.6f, 20.6f);
                    break;

                case Glyph.Pin:
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(5.4f, 3.2f, 13.2f, 13.2f, 150, 240);
                        path.AddLine(17.7f, 13.1f, 12, 21.4f);
                        path.CloseFigure();
                        g.DrawPath(pen, path);
                    }
                    Dot(g, brush, 12, 9.8f, 2.1f);
                    break;

                case Glyph.Wave:
                    Dot(g, brush, 5.5f, 18.5f, 2);
                    Arc(g, pen, 5.5f, 18.5f, 6.6f, 270, 90);
                    Arc(g, pen, 5.5f, 18.5f, 12.4f, 270, 90);
                    break;

                case Glyph.Envelope:
                    Box(g, pen, 3, 5.5f, 18, 13, 2.2f);
                    Lines(g, pen, 3.8f, 7.4f, 12, 13.2f, 20.2f, 7.4f);
                    break;

                case Glyph.Boat:
                    Lines(g, pen, 3, 15, 21, 15, 18, 20, 6, 20, 3, 15);
                    Lines(g, pen, 12, 15, 12, 3.6f, 18.4f, 11.6f, 12, 11.6f);
                    break;
            }
        }
    }
}
