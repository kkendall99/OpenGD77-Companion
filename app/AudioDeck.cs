// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Audio page's deck, laid out like the radio's panel in the band
// (RadioDisplay.cs) but drawn in the page's own light panel (as Card is, with
// the page's light keys and a light knob, so that it sits with the bar and the
// list under it): its glass silver with black figures, two lamps at the left
// (REC, red while a recording is being made; PLAY, green while one plays),
// and at the right the keys (RadioKey.cs): the recording before, play or
// pause, the recording after, the volume knob for playing (VolumeKnob.cs, a
// setting of its own, apart from the Listen key's), and REC, whose lamp is
// lit, its whole face red, while recording is switched on; the glass then has
// a REC flag at its top right, as the band's display does. While the knob is turned, and a moment
// after, the bars show the volume, with VOL beside them.
//
// The glass shows, in this order of preference: the recording playing or
// paused; the one being made now; the one picked in the list; or what the
// recorder is waiting for. Its top row is the channel's name in the radio's
// dots with the time at the right, then the place in the recording and its
// length in seven-segment figures with the frequency and mode, then a row of
// bars that fills as it plays. A click on the bars goes to that place. While a
// recording is being made the same bars are its level meter: how loud the
// sound coming from the radio is, a dB a bar up to the loudest a sample can be,
// the last six bars standing taller, and a mark left for a second at the peak.
//
// In the middle of the glass, SAVE TRANSMISSION, drawn as the band's display
// draws a flag that is clicked: lit while there is a transmission to save
// (one going now, or one heard in the last minute that was not kept), faint
// when there is none. A click keeps it whatever the Shortest and Skip APRS
// choices, with recording off as well: SAVING while it goes on, then SAVED.
// The glass shows a transmission going on while recording is off too, its
// length and level; REC by the bars and the REC lamp only when it is kept.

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
        public double LevelDb = SoundRecorder.MeterFloorDb;   // the meter, while Live
        public double PeakDb = SoundRecorder.MeterFloorDb;
        public SaveState Save;      // SAVE TRANSMISSION

        public string Signature()
        {
            return string.Join("|", RecordOn, Recording, Playing, Paused, Loaded, Live, Name, When, Hz, Mode, PositionMs / 100, LengthMs / 100, Note, Blink, Save,
                               Live ? AudioDeck.MeterBars(LevelDb) : 0, Live ? AudioDeck.MeterBars(PeakDb) : 0);
        }
    }

    internal sealed class AudioDeck : Control
    {
        private const int Bars = 48;
        private const int HotBars = 6;   // the meter's last bars, the loudest six dB: taller

        // Bars the meter lights for a level: one a dB above the floor.
        public static int MeterBars(double db)
        {
            double bars = (db - SoundRecorder.MeterFloorDb) / -SoundRecorder.MeterFloorDb * Bars;
            return (int)Math.Max(0.0, Math.Min(Bars, Math.Floor(bars + 0.5)));
        }

        public readonly RadioKey BackKey = new RadioKey { Picture = KeyPicture.Back, AccessibleName = "The recording before", Visible = true, Ready = true, Light = true };
        public readonly RadioKey PlayKey = new RadioKey { Picture = KeyPicture.Play, AccessibleName = "Play", Visible = true, Ready = true, Light = true };
        public readonly RadioKey ForwardKey = new RadioKey { Picture = KeyPicture.Forward, AccessibleName = "The recording after", Visible = true, Ready = true, Light = true };
        public readonly RadioKey RecordKey = new RadioKey { Text = "REC", HasLamp = true, RedLamp = true, AccessibleName = "Record", Visible = true, Ready = true, Light = true };
        public readonly VolumeKnob Knob = new VolumeKnob { AccessibleName = "Volume of the recordings", Visible = true, Light = true };

        public const int VolumeShownMs = 1500;
        private long volumeUntil = Clock.LongAgo;
        private bool volumeDrawn;

        private DeckView view = new DeckView();
        private string signature = "";
        private Rectangle plate, glass, barsBox, saveBox;
        private bool dragging;
        private float dragAt = -1f;
        private bool saveHot, saveDown;

        public const string SaveWords = "SAVE TRANSMISSION";

        // Where in the recording, 0 to 1, a click or drag on the bars asked for.
        public event Action<double> SeekAsked;

        // SAVE TRANSMISSION clicked while it was lit.
        public event Action SaveAsked;

        public AudioDeck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(88);
            Controls.Add(BackKey);
            Controls.Add(PlayKey);
            Controls.Add(ForwardKey);
            Controls.Add(Knob);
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
            foreach (RadioKey k in new[] { BackKey, PlayKey, ForwardKey, RecordKey })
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
            // The page's panel, as Card draws it: the face, a hard grey edge.
            Theme.Smooth(g);
            var face = new RectangleF(0, 0, Width, Height);
            Theme.FillRound(g, Theme.Surface, face, Theme.PanelCorner);
            Theme.StrokeRound(g, Theme.LineStrong, face, Theme.PanelCorner, Theme.EdgeWidth);

            float r = Theme.S(5.5f);
            int stepY = Math.Max(Theme.Caps.Height + Theme.S(6), Height / 3);
            float middle = Height / 2f;
            float cx = Theme.S(13) + r;
            RadioDisplay.PaintLamp(g, cx, middle - stepY / 2f, r, view.Recording, Theme.Red, Color.FromArgb(0x8A, 0x4A, 0x4F), "REC", Theme.TextMuted, Theme.Text, Theme.TextSoft);
            RadioDisplay.PaintLamp(g, cx, middle + stepY / 2f, r, view.Playing, Theme.Green, Color.FromArgb(0x4E, 0x6E, 0x5C), "PLAY", Theme.TextMuted, Theme.Text, Theme.TextSoft);

            barsBox = Rectangle.Empty;
            saveBox = Rectangle.Empty;
            if (glass.Width < Theme.S(120))
            {
                return;
            }
            RadioDisplay.PaintSilverGlass(g, glass);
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
            using (var ink = new SolidBrush(Color.FromArgb(238, RadioDisplay.SilverInk)))
            using (var ghost = new SolidBrush(Color.FromArgb(20, RadioDisplay.SilverInk)))
            {
                PaintTopRow(g, ink, new Rectangle(inner.X, inner.Y, inner.Width, nameHeight), pitch);
                var figures = new Rectangle(inner.X, inner.Y + nameHeight + Theme.S(4), inner.Width, figuresHeight);
                int saveWidth = Theme.Measure(SaveWords, Theme.Caps).Width + Theme.S(14) * 2;
                int saveHeight = Math.Min(figures.Height, Theme.Caps.Height + Theme.S(8));
                saveBox = new Rectangle(glass.X + (glass.Width - saveWidth) / 2, figures.Y + (figures.Height - saveHeight) / 2, saveWidth, saveHeight);
                PaintFigures(g, ink, ghost, figures);
                PaintSave(g, ghost);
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
                RadioDisplay.PaintRecFlag(g, new Rectangle(row.Right - flagWidth, row.Y + (row.Height - flagHeight) / 2, flagWidth, flagHeight), RadioDisplay.SilverInk, RadioDisplay.SilverLit);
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

            // SAVE TRANSMISSION keeps clear of the figures: moved right of
            // them in a narrow glass, left out when there is no room at all.
            int clear = (int)Math.Ceiling(x) + Theme.S(16);
            if (saveBox.X < clear)
            {
                saveBox.X = clear;
                if (saveBox.Right > row.Right)
                {
                    saveBox = Rectangle.Empty;
                }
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
            if (left < x + Theme.S(16) || (!saveBox.IsEmpty && left < saveBox.Right + Theme.S(16)))
            {
                return; // no room beside the time: the list says it
            }
            RadioDisplay.PaintNumber(g, ink, ghost, mhz, left, row.Bottom - small, small);
            var unit = new Rectangle((int)Math.Ceiling(left + freqWidth + Theme.S(5)), row.Bottom - words + Theme.S(1), unitWidth + Theme.S(2), words);
            Theme.Draw(g, "MHz", Theme.Caps, unit, RadioDisplay.SilverInk);
            if (modeWidth > 0)
            {
                Theme.Draw(g, mode, Theme.Caps, new Rectangle(row.Right - modeWidth + Theme.S(10), row.Bottom - words + Theme.S(1), modeWidth, words), RadioDisplay.SilverInk);
            }
        }

        // SAVE TRANSMISSION: lit when there is something to save, under the
        // pointer in the full dark and a pixel larger all round, pressed a
        // pixel lower; faint when there is nothing.
        private void PaintSave(Graphics g, Brush ghost)
        {
            if (saveBox.IsEmpty)
            {
                return;
            }
            SaveState state = view.Save;
            bool hot = state == SaveState.Ready && saveHot;
            Rectangle shape = hot ? Rectangle.Inflate(saveBox, 1, 1) : saveBox;
            if (hot && saveDown)
            {
                shape.Offset(0, 1);
            }
            Theme.Smooth(g);
            using (GraphicsPath path = Theme.RoundPath(shape, Theme.S(3f)))
            {
                if (state == SaveState.None)
                {
                    g.FillPath(ghost, path);
                }
                else
                {
                    using (var fill = new SolidBrush(hot ? RadioDisplay.SilverInk : Color.FromArgb(238, RadioDisplay.SilverInk)))
                    {
                        g.FillPath(fill, path);
                    }
                }
            }
            switch (state)
            {
                case SaveState.None:
                    Theme.DrawCentre(g, SaveWords, Theme.Caps, shape, Color.FromArgb(70, RadioDisplay.SilverInk));
                    break;
                case SaveState.Ready:
                    Theme.DrawCentre(g, SaveWords, Theme.Caps, shape, RadioDisplay.SilverLit);
                    break;
                case SaveState.Saving:
                    {
                        // A dot and SAVING, as the REC flag has them.
                        float d = Theme.S(7f);
                        int word = Theme.Measure("SAVING", Theme.Caps).Width;
                        float x = shape.X + (shape.Width - (d + Theme.S(5) + word)) / 2f;
                        Theme.FillCircle(g, RadioDisplay.SilverLit, x + d / 2f, shape.Y + shape.Height / 2f, d / 2f);
                        Theme.Draw(g, "SAVING", Theme.Caps, new Rectangle((int)Math.Round(x + d + Theme.S(5)), shape.Y, word + Theme.S(2), shape.Height), RadioDisplay.SilverLit);
                    }
                    break;
                case SaveState.Saved:
                    Theme.DrawCentre(g, "SAVED", Theme.Caps, shape, RadioDisplay.SilverLit);
                    break;
            }
        }

        private bool OverSave(Point p)
        {
            return view.Save == SaveState.Ready && !saveBox.IsEmpty && Rectangle.Inflate(saveBox, 1, 1).Contains(p);
        }

        // PLAY, PAUSE or REC and a row of bars: lit as far as it has played,
        // or while recording, the level meter. With nothing on the glass, the
        // note in their place.
        private void PaintBars(Graphics g, Brush ink, Brush ghost, Rectangle row)
        {
            int words = Theme.Caps.Height;
            int wordTop = row.Bottom - words + Theme.S(2);
            bool volume = VolumeShown;
            if (!view.Loaded && !view.Live && !volume)
            {
                Theme.Draw(g, view.Note ?? "", Theme.Caps, new Rectangle(row.X, wordTop, row.Width, words), RadioDisplay.SilverInk);
                return;
            }
            int labelWidth = Theme.Measure("PAUSE", Theme.Caps).Width;
            string label = volume ? "VOL" : view.Live ? ((view.Blink || !view.Recording) ? "" : "REC") : view.Playing ? "PLAY" : view.Paused ? "PAUSE" : "";
            Theme.Draw(g, label, Theme.Caps, new Rectangle(row.X, wordTop, labelWidth + Theme.S(2), words), RadioDisplay.SilverInk);

            float left = row.X + labelWidth + Theme.S(8);
            float right = row.Right;
            float step = (right - left) / Bars;
            if (step < Theme.S(3f))
            {
                return;
            }
            float width = Math.Max(Theme.S(1.5f), step - Math.Max(1.5f, Theme.S(1.8f)));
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
            if (view.Live)
            {
                // The level meter: lit up to the level, the peak's bar lit
                // apart, the hot bars at the right the whole height of the row.
                int level = MeterBars(view.LevelDb);
                int peak = MeterBars(view.PeakDb);
                SmoothingMode was = g.SmoothingMode;
                Theme.Smooth(g);
                for (int i = 0; i < Bars; i++)
                {
                    bool on = i < level || (peak > 0 && i == peak - 1);
                    float tall = row.Height * (i >= Bars - HotBars ? 1f : 0.70f);
                    g.FillRectangle(on ? ink : ghost, left + i * step, row.Bottom - tall, width, tall);
                }
                g.SmoothingMode = was;
                return;
            }
            barsBox = Rectangle.Round(new RectangleF(left, row.Y - Theme.S(6), right - left, row.Height + Theme.S(10)));
            float at = dragging && dragAt >= 0f ? dragAt : (view.LengthMs > 0 ? (float)view.PositionMs / view.LengthMs : 0f);
            float done = at * Bars;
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
            bool hot = !dragging && OverSave(e.Location);
            if (hot != saveHot)
            {
                saveHot = hot;
                Invalidate(glass);
            }
            bool over = view.Loaded && barsBox.Contains(e.Location);
            Cursor = (over || dragging || hot || saveDown) ? Cursors.Hand : Cursors.Default;
            if (dragging)
            {
                dragAt = FractionAt(e.X);
                Invalidate(glass);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && OverSave(e.Location))
            {
                saveDown = true;
                Capture = true;
                Invalidate(glass);
                return;
            }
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
            if (saveDown && e.Button == MouseButtons.Left)
            {
                saveDown = false;
                Capture = false;
                if (OverSave(e.Location))
                {
                    SaveAsked?.Invoke();
                }
                Invalidate(glass);
                return;
            }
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

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (saveHot)
            {
                saveHot = false;
                Invalidate(glass);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (saveDown && !Capture)
            {
                saveDown = false;
                Invalidate(glass);
            }
            if (dragging && !Capture)
            {
                dragging = false;
                dragAt = -1f;
                Invalidate(glass);
            }
        }
    }
}
