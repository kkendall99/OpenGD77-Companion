// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Audio page's deck, made like the radio's panel in the band
// (RadioDisplay.cs): the same dark plate and lit glass, two lamps at the left
// (REC, red while a recording is being made; PLAY, green while one plays),
// and at the right the keys (RadioKey.cs): the recording before, play or
// pause, the recording after, the volume knob for playing (VolumeKnob.cs, a
// setting of its own, apart from the Listen key's), the recorder's two
// choices one over the other (SKIP APRS, its lamp lit while packets are left
// out; SHORTEST, which opens a menu of lengths), and REC, whose lamp is
// lit, its whole face red, while recording is switched on; the glass then has
// a REC flag at its top right, as the band's display does. While the knob is turned, and a moment
// after, the bars show the volume, with VOL beside them.
//
// The glass shows, in this order of preference: the recording playing or
// paused; the one being made now; the one picked in the list; or what the
// recorder is waiting for. Its top row is the channel's name in the radio's
// dots with the time at the right, then the place in the recording and its
// length in seven-segment figures with the frequency and mode, then a row of
// bars that fills as it plays. A click on the bars goes to that place.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class DeckView
    {
        public bool RecordOn;       // recording is switched on: the REC flag at the glass's top right
        public bool Recording;      // the left REC lamp: the squelch is open and it is being recorded
        public bool Playing;        // the PLAY lamp
        public bool Paused;
        public bool Loaded;         // there is a recording on the glass that the bars belong to
        public bool Live;           // the glass shows the recording being made
        public string Name = "";
        public string When = "";
        public long Hz;
        public string Mode = "";
        public int PositionMs;
        public int LengthMs;
        public string Note = "";    // the bars' row when there is no recording on the glass
        public bool Blink;          // REC on the glass, on its off turn

        public string Signature()
        {
            return string.Join("|", RecordOn, Recording, Playing, Paused, Loaded, Live, Name, When, Hz, Mode, PositionMs / 100, LengthMs / 100, Note, Blink);
        }
    }

    internal sealed class AudioDeck : Control
    {
        private const int Bars = 48;

        public readonly RadioKey BackKey = new RadioKey { Picture = KeyPicture.Back, AccessibleName = "The recording before", Visible = true, Ready = true };
        public readonly RadioKey PlayKey = new RadioKey { Picture = KeyPicture.Play, AccessibleName = "Play", Visible = true, Ready = true };
        public readonly RadioKey ForwardKey = new RadioKey { Picture = KeyPicture.Forward, AccessibleName = "The recording after", Visible = true, Ready = true };
        public readonly RadioKey RecordKey = new RadioKey { Text = "REC", HasLamp = true, RedLamp = true, AccessibleName = "Record", Visible = true, Ready = true };
        public readonly VolumeKnob Knob = new VolumeKnob { AccessibleName = "Volume of the recordings", Visible = true };
        public readonly RadioKey SkipKey = new RadioKey { Text = "SKIP APRS", HasLamp = true, AccessibleName = "Leave out APRS packets", Visible = true, Ready = true };
        public readonly RadioKey ShortestKey = new RadioKey { Text = "SHORTEST 1 SEC", AccessibleName = "Shortest recording to keep", Visible = true, Ready = true };

        public const int VolumeShownMs = 1500;
        private long volumeUntil = Clock.LongAgo;
        private bool volumeDrawn;

        private DeckView view = new DeckView();
        private string signature = "";
        private Rectangle plate, glass, barsBox;
        private bool dragging;
        private float dragAt = -1f;

        // Where in the recording, 0 to 1, a click or drag on the bars asked for.
        public event Action<double> SeekAsked;

        public AudioDeck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(88);
            Controls.Add(BackKey);
            Controls.Add(PlayKey);
            Controls.Add(ForwardKey);
            Controls.Add(Knob);
            Controls.Add(SkipKey);
            Controls.Add(ShortestKey);
            Controls.Add(RecordKey);
            Knob.Touched += () =>
            {
                volumeUntil = Clock.Now + VolumeShownMs;
                volumeDrawn = true;
                Invalidate(glass);
            };
        }

        private bool VolumeShown { get { return Knob.Held || Clock.Now < volumeUntil; } }

        public void Show(DeckView v)
        {
            string sig = v.Signature();
            view = v;
            KeyPicture picture = v.Playing ? KeyPicture.Pause : KeyPicture.Play;
            if (PlayKey.Picture != picture)
            {
                PlayKey.Picture = picture;
                PlayKey.AccessibleName = v.Playing ? "Pause" : "Play";
            }
            Knob.Lit = v.Playing;
            bool volume = VolumeShown;
            if (sig != signature || volume != volumeDrawn)
            {
                signature = sig;
                volumeDrawn = volume;
                Invalidate(glass);
                Invalidate(new Rectangle(0, 0, glass.X, Height)); // the lamps
            }
        }

        private static int LampsWidth { get { return Theme.S(11) + Theme.S(6) + Theme.Measure("PLAY", Theme.Caps).Width; } }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            plate = new Rectangle(0, 0, Width - 1, Height - 1);
            int keyHeight = Theme.S(32);
            int keyTop = (Height - keyHeight) / 2;
            int step = Theme.S(42), gap = Theme.S(5);
            int recWidth = Theme.Measure("REC", Theme.Caps).Width + Theme.S(36);
            int x = Width - Theme.S(12) - recWidth;
            RecordKey.SetBounds(x, keyTop, recWidth, keyHeight);
            // The recorder's two choices, one over the other, beside REC.
            int small = Theme.S(26), between = Theme.S(6);
            int choiceWidth = Math.Max(Theme.Measure("SHORTEST 30 SEC", Theme.Caps).Width, Theme.Measure("SKIP APRS", Theme.Caps).Width + Theme.S(12)) + Theme.S(20);
            int choiceTop = (Height - small * 2 - between) / 2;
            x -= Theme.S(10) + choiceWidth;
            SkipKey.SetBounds(x, choiceTop, choiceWidth, small);
            ShortestKey.SetBounds(x, choiceTop + small + between, choiceWidth, small);
            int knobSide = Math.Min(Height - Theme.S(24), Theme.S(52));
            x -= Theme.S(14) + knobSide;
            Knob.SetBounds(x, (Height - knobSide) / 2, knobSide, knobSide);
            Knob.Plate = plate;
            x -= Theme.S(12) + step;
            ForwardKey.SetBounds(x, keyTop, step, keyHeight);
            x -= gap + step;
            PlayKey.SetBounds(x, keyTop, step, keyHeight);
            x -= gap + step;
            BackKey.SetBounds(x, keyTop, step, keyHeight);
            foreach (RadioKey k in new[] { BackKey, PlayKey, ForwardKey, SkipKey, ShortestKey, RecordKey })
            {
                k.Plate = plate;
            }
            int glassLeft = Theme.S(13) + LampsWidth + Theme.S(12);
            glass = new Rectangle(glassLeft, Theme.S(8), Math.Max(0, x - Theme.S(16) - glassLeft), Height - Theme.S(16));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Page);
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            RadioDisplay.PaintPlate(g, plate);

            float r = Theme.S(5.5f);
            int stepY = Math.Max(Theme.Caps.Height + Theme.S(6), Height / 3);
            float middle = Height / 2f;
            float cx = Theme.S(13) + r;
            RadioDisplay.PaintLamp(g, cx, middle - stepY / 2f, r, view.Recording, RadioDisplay.RedOn, RadioDisplay.RedOff, "REC");
            RadioDisplay.PaintLamp(g, cx, middle + stepY / 2f, r, view.Playing, RadioDisplay.GreenOn, RadioDisplay.GreenOff, "PLAY");

            barsBox = Rectangle.Empty;
            if (glass.Width < Theme.S(120))
            {
                return;
            }
            RadioDisplay.PaintGlass(g, glass);
            int padX = Theme.S(10), padY = Theme.S(7);
            var inner = new Rectangle(glass.X + padX, glass.Y + padY, glass.Width - padX * 2, glass.Height - padY * 2);
            int pitch = RadioDisplay.Dot(false);
            int nameHeight = LcdFont.Rows * pitch;
            int barsHeight = Theme.S(11);
            int figuresHeight = inner.Height - nameHeight - barsHeight - Theme.S(4) - Theme.S(5);
            if (figuresHeight < Theme.S(10))
            {
                return;
            }
            using (var ink = new SolidBrush(Color.FromArgb(238, RadioDisplay.Dark)))
            using (var ghost = new SolidBrush(Color.FromArgb(20, RadioDisplay.Dark)))
            {
                PaintTopRow(g, ink, new Rectangle(inner.X, inner.Y, inner.Width, nameHeight), pitch);
                PaintFigures(g, ink, ghost, new Rectangle(inner.X, inner.Y + nameHeight + Theme.S(4), inner.Width, figuresHeight));
                PaintBars(g, ink, ghost, new Rectangle(inner.X, inner.Bottom - barsHeight, inner.Width, barsHeight));
            }
        }

        // The channel's name at the left, the time at the right, in dots; at
        // the far right, while recording is switched on, the REC flag.
        private void PaintTopRow(Graphics g, Brush ink, Rectangle row, int pitch)
        {
            if (view.RecordOn)
            {
                int flagWidth = RadioDisplay.RecFlagWidth;
                int flagHeight = Math.Min(row.Height + Theme.S(2), Theme.Caps.Height + Theme.S(2));
                RadioDisplay.PaintRecFlag(g, new Rectangle(row.Right - flagWidth, row.Y + (row.Height - flagHeight) / 2, flagWidth, flagHeight));
                row.Width -= flagWidth + Theme.S(10);
            }
            int fits = row.Width / (LcdFont.Columns * pitch);
            string when = view.When ?? "";
            if (when.Length > 0 && when.Length + 4 <= fits)
            {
                RadioDisplay.PaintDots(g, ink, when, row.Right - when.Length * LcdFont.Columns * pitch + pitch, row.Y, when.Length, pitch);
                fits -= when.Length + 2;
            }
            string name = view.Name ?? "";
            RadioDisplay.PaintDots(g, ink, name, row.X, row.Y, Math.Min(name.Length, fits), pitch);
        }

        // The place and the length at the left; the frequency, MHz and the mode at the right.
        private void PaintFigures(Graphics g, Brush ink, Brush ghost, Rectangle row)
        {
            Theme.Smooth(g);
            float h = row.Height;
            bool known = view.Loaded || view.Live;
            int at = dragging && dragAt >= 0f ? (int)(dragAt * view.LengthMs) : view.PositionMs;
            string place = known ? Recording.LengthText(view.Live ? view.LengthMs : at) : "-:--";
            float x = RadioDisplay.PaintNumber(g, ink, ghost, place, row.X, row.Y, h);
            float small = (float)Math.Round(h * 0.60f);
            if (view.Loaded)
            {
                // A slash, then the length in smaller figures.
                float t = Math.Max(1.6f, small * 0.125f);
                using (var pen = new Pen(ink, t))
                {
                    g.DrawLine(pen, x + h * 0.10f, row.Bottom - t / 2f, x + h * 0.10f + small * 0.45f, row.Bottom - small + t / 2f);
                }
                x = RadioDisplay.PaintNumber(g, ink, ghost, Recording.LengthText(view.LengthMs), x + h * 0.14f + small * 0.55f, row.Bottom - small, small);
            }

            if (!known || view.Hz <= 0)
            {
                return;
            }
            int words = Theme.Caps.Height;
            string mode = view.Mode ?? "";
            int modeWidth = (mode.Length > 0) ? Theme.Measure(mode, Theme.Caps).Width + Theme.S(10) : 0;
            int unitWidth = Theme.Measure("MHz", Theme.Caps).Width;
            string mhz = Recording.FrequencyText(view.Hz);
            float freqWidth = RadioDisplay.NumberWidth(mhz, small);
            float left = row.Right - modeWidth - unitWidth - Theme.S(5) - freqWidth;
            if (left < x + Theme.S(16))
            {
                return; // no room beside the time: the list says it
            }
            RadioDisplay.PaintNumber(g, ink, ghost, mhz, left, row.Bottom - small, small);
            var unit = new Rectangle((int)Math.Ceiling(left + freqWidth + Theme.S(5)), row.Bottom - words + Theme.S(1), unitWidth + Theme.S(2), words);
            Theme.Draw(g, "MHz", Theme.Caps, unit, RadioDisplay.Dark);
            if (modeWidth > 0)
            {
                Theme.Draw(g, mode, Theme.Caps, new Rectangle(row.Right - modeWidth + Theme.S(10), row.Bottom - words + Theme.S(1), modeWidth, words), RadioDisplay.Dark);
            }
        }

        // PLAY, PAUSE or REC and a row of bars: lit as far as it has played.
        // With nothing on the glass, the note in their place.
        private void PaintBars(Graphics g, Brush ink, Brush ghost, Rectangle row)
        {
            int words = Theme.Caps.Height;
            int wordTop = row.Bottom - words + Theme.S(2);
            bool volume = VolumeShown;
            if (!view.Loaded && !view.Live && !volume)
            {
                Theme.Draw(g, view.Note ?? "", Theme.Caps, new Rectangle(row.X, wordTop, row.Width, words), RadioDisplay.Dark);
                return;
            }
            int labelWidth = Theme.Measure("PAUSE", Theme.Caps).Width;
            string label = volume ? "VOL" : view.Live ? (view.Blink ? "" : "REC") : view.Playing ? "PLAY" : view.Paused ? "PAUSE" : "";
            Theme.Draw(g, label, Theme.Caps, new Rectangle(row.X, wordTop, labelWidth + Theme.S(2), words), RadioDisplay.Dark);

            float left = row.X + labelWidth + Theme.S(8);
            float right = row.Right;
            float step = (right - left) / Bars;
            if (step < Theme.S(3f))
            {
                return;
            }
            float width = Math.Max(Theme.S(1.5f), step - Math.Max(1.5f, Theme.S(1.8f)));
            float done;
            if (volume)
            {
                // The volume, Off to 10: the bars rise from left to right, as a radio's volume does.
                SmoothingMode was = g.SmoothingMode;
                Theme.Smooth(g);
                float lit = (float)Knob.Value / SoundShaper.VolumeMax * Bars;
                for (int i = 0; i < Bars; i++)
                {
                    float tall = row.Height * (0.30f + 0.70f * (i + 1) / Bars);
                    g.FillRectangle(i < lit - 0.001f ? ink : ghost, left + i * step, row.Bottom - tall, width, tall);
                }
                g.SmoothingMode = was;
                return;
            }
            barsBox = Rectangle.Round(new RectangleF(left, row.Y - Theme.S(6), right - left, row.Height + Theme.S(10)));
            if (view.Live)
            {
                done = -1f; // nothing to show how far: it is still being made
            }
            else
            {
                float at = dragging && dragAt >= 0f ? dragAt : (view.LengthMs > 0 ? (float)view.PositionMs / view.LengthMs : 0f);
                done = at * Bars;
            }
            SmoothingMode smoothing = g.SmoothingMode;
            Theme.Smooth(g);
            for (int i = 0; i < Bars; i++)
            {
                bool on = view.Loaded && (i < done - 0.001f) && (view.Playing || view.Paused || dragging || view.PositionMs > 0);
                g.FillRectangle(on ? ink : ghost, left + i * step, row.Bottom - row.Height * 0.70f, width, row.Height * 0.70f);
            }
            g.SmoothingMode = smoothing;
        }

        // ------------------------------------------------------------------
        // The mouse on the bars

        private float FractionAt(int x)
        {
            if (barsBox.Width <= 0)
            {
                return 0f;
            }
            return Math.Max(0f, Math.Min(1f, (float)(x - barsBox.X) / barsBox.Width));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool over = view.Loaded && barsBox.Contains(e.Location);
            Cursor = (over || dragging) ? Cursors.Hand : Cursors.Default;
            if (dragging)
            {
                dragAt = FractionAt(e.X);
                Invalidate(glass);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && view.Loaded && barsBox.Contains(e.Location))
            {
                dragging = true;
                dragAt = FractionAt(e.X);
                Capture = true;
                Invalidate(glass);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging && e.Button == MouseButtons.Left)
            {
                dragging = false;
                Capture = false;
                float at = FractionAt(e.X);
                dragAt = -1f;
                SeekAsked?.Invoke(at);
                Invalidate(glass);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragging && !Capture)
            {
                dragging = false;
                dragAt = -1f;
                Invalidate(glass);
            }
        }
    }
}
