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
// At the top of the glass, in the middle, SAVE TRANSMISSION: a key moulded
// into the glass's rim, which runs down round it and back up, with a lamp as
// REC has. Light while a transmission is going, grey and dead to a click when
// there is none. A click keeps it whatever the Shortest and Skip APRS choices, with recording
// off as well: held in, SAVING with the lamp red while it goes on, then SAVED
// with the lamp green. The name and the time stand either side of it.
// (First a black tag with silver words in the middle of the glass, which the
// user said "does not look like a button at all"; then, on 20 December 2026,
// a key standing there, which they asked to have moved up and "molded into
// the bevel at the top center of the display".)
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
                // SAVE TRANSMISSION hangs from the glass's upper rim, as deep
                // as the name's row; left out of a glass with no room for it.
                int saveWidth = Theme.Measure(SaveWords, Theme.Caps).Width + Theme.S(6) * 2 + Theme.S(6) + Theme.S(13) * 2;
                if (glass.Width >= saveWidth + Theme.S(60))
                {
                    saveBox = new Rectangle(glass.X + (glass.Width - saveWidth) / 2, glass.Y, saveWidth, padY + nameHeight + Theme.S(2));
                }
                PaintTopRow(g, ink, new Rectangle(inner.X, inner.Y, inner.Width, nameHeight), pitch);
                var figures = new Rectangle(inner.X, inner.Y + nameHeight + Theme.S(4), inner.Width, figuresHeight);
                PaintFigures(g, ink, ghost, figures);
                PaintSave(g);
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
            string when = view.When ?? "";
            if (!saveBox.IsEmpty)
            {
                // The name left of SAVE TRANSMISSION, the time right of it.
                int cell = LcdFont.Columns * pitch;
                int clear = SaveFillet + Theme.S(8);
                int rightFits = Math.Max(0, (row.Right - saveBox.Right - clear) / cell);
                if (when.Length > 0 && when.Length <= rightFits)
                {
                    RadioDisplay.PaintDots(g, ink, when, row.Right - when.Length * cell + pitch, row.Y, when.Length, pitch);
                }
                string title = view.Name ?? "";
                RadioDisplay.PaintDots(g, ink, title, row.X, row.Y, Math.Min(title.Length, Math.Max(0, (saveBox.X - clear - row.X) / cell)), pitch);
                return;
            }
            int fits = row.Width / (LcdFont.Columns * pitch);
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
            Theme.Draw(g, "MHz", Theme.Caps, unit, RadioDisplay.SilverInk);
            if (modeWidth > 0)
            {
                Theme.Draw(g, mode, Theme.Caps, new Rectangle(row.Right - modeWidth + Theme.S(10), row.Bottom - words + Theme.S(1), modeWidth, words), RadioDisplay.SilverInk);
            }
        }

        // How far the rim's curve reaches out each side of SAVE TRANSMISSION.
        private static int SaveFillet { get { return Theme.S(6); } }

        // The outline of SAVE TRANSMISSION: from the rim, round a hollow
        // curve, down its side, round its two lower corners, up the other
        // side and out into the rim again. closed: with the line along the
        // top, to fill it.
        private GraphicsPath SavePath(bool closed)
        {
            float top = glass.Y - Theme.S(0.75f); // the middle of the rim's line
            float left = saveBox.X, right = saveBox.Right, bottom = saveBox.Bottom;
            float f = SaveFillet, r = Theme.Corner;
            var path = new GraphicsPath();
            path.AddArc(left - 2f * f, top, 2f * f, 2f * f, 270f, 90f);
            path.AddArc(left, bottom - 2f * r, 2f * r, 2f * r, 180f, -90f);
            path.AddArc(right - 2f * r, bottom - 2f * r, 2f * r, 2f * r, 90f, -90f);
            path.AddArc(right, top, 2f * f, 2f * f, 180f, 90f);
            if (closed)
            {
                path.CloseFigure();
            }
            return path;
        }

        // SAVE TRANSMISSION: a key moulded into the glass's rim at the top,
        // in the middle. The rim's line runs down round it and back up, and
        // it shades the glass under it as the rim does. Its face is the
        // page's light key's (RadioKey, Light), with a lamp as REC has: light
        // while a transmission is going, lighter under the pointer, pushed
        // in while pressed; held in with its lamp red while it is SAVING, the
        // lamp green once SAVED; grey, its words dim, with none going.
        private void PaintSave(Graphics g)
        {
            if (saveBox.IsEmpty)
            {
                return;
            }
            SaveState state = view.Save;
            bool ready = state == SaveState.Ready;
            bool hot = ready && saveHot;
            bool pressed = (hot && saveDown) || state == SaveState.Saving || state == SaveState.Saved;
            Theme.Smooth(g);
            float rim = Theme.S(1.5f);

            Color top, bottom, ink;
            if (state == SaveState.None)
            {
                top = bottom = Theme.GreySoft;
                ink = Theme.Disabled;
            }
            else if (pressed)
            {
                top = Theme.KeyDown;
                bottom = Theme.KeyBottom;
                ink = Theme.Text;
            }
            else
            {
                top = Theme.KeyTop;
                bottom = hot ? Theme.KeyBottomHover : Theme.KeyBottom;
                ink = Theme.Text;
            }

            GraphicsState whole = g.Save();
            g.SetClip(glass, CombineMode.Intersect);
            using (GraphicsPath path = SavePath(true))
            {
                // Its shade on the glass, as under the rim.
                using (var shade = new SolidBrush(Color.FromArgb(20, RadioDisplay.SilverInk)))
                {
                    foreach (float deep in new[] { 1.5f, 3f, 4.5f })
                    {
                        GraphicsState moved = g.Save();
                        g.TranslateTransform(0f, Theme.S(deep));
                        g.FillPath(shade, path);
                        g.Restore(moved);
                    }
                }
                using (var fill = new LinearGradientBrush(new RectangleF(saveBox.X - SaveFillet, glass.Y - 1, saveBox.Width + SaveFillet * 2, saveBox.Height + 2), top, bottom, 90f))
                {
                    g.FillPath(fill, path);
                }
                if (ready && !pressed)
                {
                    // Light from above, under the rim.
                    GraphicsState inside = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    using (var shine = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(shine, saveBox.X - SaveFillet, glass.Y, saveBox.Width + SaveFillet * 2, Math.Max(1f, Theme.S(1.2f)));
                    }
                    g.Restore(inside);
                }
            }
            g.Restore(whole);
            using (GraphicsPath line = SavePath(false))
            using (var pen = new Pen(hot ? Theme.TextSoft : Theme.LineStrong, rim))
            {
                g.DrawPath(pen, line);
            }

            // The lamp and the word, together in the middle; a pressed key sits lower.
            string word = state == SaveState.Saving ? "SAVING" : state == SaveState.Saved ? "SAVED" : SaveWords;
            int drop = pressed ? Math.Max(1, Theme.S(1)) : 0;
            float lamp = Theme.S(3f);
            int lampRoom = (int)Math.Ceiling(lamp * 2f) + Theme.S(6);
            int words = Theme.Measure(word, Theme.Caps).Width;
            int x = saveBox.X + Math.Max(Theme.S(3), (saveBox.Width - words - lampRoom) / 2);
            float cx = x + lamp, cy = saveBox.Y + saveBox.Height / 2f + drop;
            Color lens = state == SaveState.Saving ? Theme.Red
                       : state == SaveState.Saved ? Theme.Green
                       : ready ? Color.FromArgb(0x8A, 0x4A, 0x4F)
                       : Theme.Disabled;
            if (state == SaveState.Saving || state == SaveState.Saved)
            {
                Theme.FillCircle(g, Color.FromArgb(60, lens), cx, cy, lamp + Theme.S(2.5f));
            }
            Theme.FillCircle(g, state == SaveState.None ? Theme.Disabled : Theme.TextMuted, cx, cy, lamp + Theme.S(1f));
            Theme.FillCircle(g, lens, cx, cy, lamp);
            Theme.Draw(g, word, Theme.Caps, new Rectangle(x + lampRoom, saveBox.Y + drop, Math.Max(1, saveBox.Right - x - lampRoom - Theme.S(2)), saveBox.Height), ink);
        }

        private bool OverSave(Point p)
        {
            return view.Save == SaveState.Ready && !saveBox.IsEmpty && saveBox.Contains(p);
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
