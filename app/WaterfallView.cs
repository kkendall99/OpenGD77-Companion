// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Waterfall page's picture of a band scan (core/Sweep.cs), from the top:
//
//   spikes      the newest reading of every frequency, as high as it is
//               strong, against a scale in dBm; a mark over each where its
//               strongest reading was (Hold peaks)
//   the scale   the range in MHz, a tick for every saved channel in it, and
//               a light where the scan is
//   waterfall   a line for every pass of the range, the newest at the top,
//               coloured by strength; the pass coming in fills the top line
//               from the left as the radio reads it
//
// A frequency the radio read is a column as wide as its share of the
// picture. Where a range has more readings than the picture has columns, a
// column shows the strongest of its readings, so that nothing is lost by a
// narrow window.
//
// Colours run from the level the empty parts of the range sit at (the
// board's floor) to 60 dB over it; the scale in dBm beside the spikes says
// what each is.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // A saved channel on the scale.
    internal sealed class WaterMark
    {
        public long Hz;
        public string Name;
    }

    internal sealed class WaterfallView : Control
    {
        private static readonly Color Ground = Color.FromArgb(0x0B, 0x0E, 0x13);
        private static readonly Color ScaleFace = Color.FromArgb(0x1D, 0x22, 0x29);
        private static readonly Color ScaleEdge = Color.FromArgb(0x39, 0x41, 0x4B);
        private static readonly Color Grid = Color.FromArgb(26, 255, 255, 255);
        private static readonly Color PlateFace = Color.FromArgb(178, 0, 0, 0);
        private static readonly Color PlateEdge = Color.FromArgb(56, 255, 255, 255);
        private static readonly Color PlateRule = Color.FromArgb(44, 255, 255, 255);
        private static readonly Color Hair = Color.FromArgb(110, 255, 255, 255);

        public const int SpanDb = 60;          // of the colours, from the floor up
        private const int AxisDb = 80;         // of the spikes' scale
        private const int PeakClearDb = 6;     // a peak is marked when it stood this far over the floor
        private const int DarkArgb = unchecked((int)0xFF06080D);

        private static readonly int[] shade = MakeShades();

        private SweepBoard board;
        private int[] spikes = new int[0], water = new int[0];
        private Bitmap spikesPicture, waterPicture;
        private int waterWide, waterHigh, waterRows;
        private SweepBoard waterOf;
        private long waterLinesDone;
        private byte[] column = new byte[0], peakColumn = new byte[0];
        private Point pointer = new Point(-1, -1);
        private string note;
        private Tone noteTone;

        public WaterfallView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Ground;
            Marks = new List<WaterMark>();
        }

        // The scan to show; null for none yet.
        public SweepBoard Board
        {
            get { return board; }
            set
            {
                board = value;
                Cursor = (value != null) ? Cursors.Cross : Cursors.Default;
                Invalidate();
            }
        }

        public bool Scanning { get; set; }      // the light on the scale where the scan is
        public bool ShowPeaks { get; set; }
        public List<WaterMark> Marks { get; set; }

        // With no scan to show: what to do, in the middle.
        public string Hint { get; set; }
        public string HintMore { get; set; }

        // A frequency was clicked: the one read that is nearest it, in Hz.
        public event Action<long> Picked;

        // A sentence on a plate at the foot; null for none.
        public void Say(string text, Tone tone)
        {
            if (note != text || noteTone != tone)
            {
                note = text;
                noteTone = tone;
                Invalidate();
            }
        }

        public string Note { get { return note; } }

        // Readings have come. Drawn again at most some fifteen times a
        // second, counted from when the last drawing was done, so that the
        // window always has time for the keys and the pointer; whoever owns
        // this draws it once more when the readings have stopped.
        public void Changed()
        {
            if (Clock.Now - paintedAt >= 66)
            {
                Invalidate();
            }
        }

        private long paintedAt = Clock.LongAgo;

        // ------------------------------------------------------------------
        // Where things are

        private Rectangle Plot
        {
            get
            {
                int left = Theme.S(54), right = Theme.S(14);
                return new Rectangle(left, Theme.S(12), Math.Max(1, Width - left - right), Math.Max(1, Height - Theme.S(12) - Theme.S(12)));
            }
        }

        private Rectangle SpikesBox
        {
            get
            {
                Rectangle p = Plot;
                int high = Math.Max(Theme.S(130), Math.Min(Theme.S(230), p.Height * 3 / 10));
                return new Rectangle(p.X, p.Y, p.Width, Math.Min(high, Math.Max(1, p.Height - ScaleHigh - Theme.S(20))));
            }
        }

        private static int ScaleHigh { get { return Theme.S(30); } }
        private static int RowHigh { get { return Math.Max(2, Theme.S(3)); } }

        private Rectangle ScaleBox
        {
            get
            {
                Rectangle s = SpikesBox;
                return new Rectangle(s.X, s.Bottom, s.Width, ScaleHigh);
            }
        }

        private Rectangle WaterBox
        {
            get
            {
                Rectangle p = Plot, s = ScaleBox;
                return new Rectangle(s.X, s.Bottom, s.Width, Math.Max(1, p.Bottom - s.Bottom));
            }
        }

        // The readings a column of the picture stands for: first to last.
        private static void LooksOf(int x, int wide, int looks, out int first, out int last)
        {
            first = (int)((long)x * looks / wide);
            last = Math.Max(first, (int)(((long)(x + 1) * looks - 1) / wide));
            if (last >= looks)
            {
                last = looks - 1;
            }
        }

        // The strongest of them in a line of readings; 0 when none was read.
        private static void Columns(byte[] levels, byte[] into, int wide)
        {
            int looks = levels.Length;
            for (int x = 0; x < wide; x++)
            {
                int a, b;
                LooksOf(x, wide, looks, out a, out b);
                byte most = levels[a];
                for (int i = a + 1; i <= b; i++)
                {
                    if (levels[i] > most)
                    {
                        most = levels[i];
                    }
                }
                into[x] = most;
            }
        }

        // The reading under a place across the picture: the strongest of its column.
        private int LookUnder(int x)
        {
            Rectangle p = Plot;
            int at = Math.Max(0, Math.Min(p.Width - 1, x - p.X));
            int a, b;
            LooksOf(at, p.Width, board.Newest.Length, out a, out b);
            int best = a;
            for (int i = a + 1; i <= b; i++)
            {
                if (board.Newest[i] > board.Newest[best])
                {
                    best = i;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------
        // The colours

        // Black through blue, light blue, yellow and orange to red: 256 steps.
        private static int[] MakeShades()
        {
            double[] at = { 0.00, 0.16, 0.36, 0.54, 0.70, 0.86, 1.00 };
            int[] rgb = { 0x06080D, 0x0F2258, 0x1B5BCB, 0x22B4D4, 0xE9E04C, 0xF07C2C, 0xE8272F };
            var t = new int[256];
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0;
                int k = 0;
                while (k < at.Length - 2 && v > at[k + 1])
                {
                    k++;
                }
                double part = (v - at[k]) / (at[k + 1] - at[k]);
                part = Math.Max(0.0, Math.Min(1.0, part));
                int r = Mix((rgb[k] >> 16) & 0xFF, (rgb[k + 1] >> 16) & 0xFF, part);
                int g = Mix((rgb[k] >> 8) & 0xFF, (rgb[k + 1] >> 8) & 0xFF, part);
                int b = Mix(rgb[k] & 0xFF, rgb[k + 1] & 0xFF, part);
                t[i] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
            }
            return t;
        }

        private static int Mix(int from, int to, double part)
        {
            return (int)Math.Round(from + (to - from) * part);
        }

        // The colour of a reading; floor: the board's.
        private static int ShadeOf(int level, int floor)
        {
            if (level == 0)
            {
                return DarkArgb;
            }
            int i = (level - floor) * 255 / SpanDb;
            return shade[(i < 0) ? 0 : (i > 255) ? 255 : i];
        }

        // ------------------------------------------------------------------
        // Drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Ground);
            if (board == null)
            {
                DrawHint(g);
                DrawNote(g);
                return;
            }
            Rectangle sp = SpikesBox, sc = ScaleBox, wf = WaterBox;
            int floor = (board.FloorLevel != 0) ? board.FloorLevel : SweepFrame.LevelOffset - 120;
            // The spikes' scale starts at the ten under the floor, so that it
            // stays put while the floor moves a dB or two.
            int bottomDbm = (int)Math.Floor((SweepFrame.Dbm((byte)floor) - 4) / 10.0) * 10;
            if (column.Length != sp.Width)
            {
                column = new byte[sp.Width];
                peakColumn = new byte[sp.Width];
            }

            DrawSpikes(g, sp, floor, bottomDbm);
            DrawWater(g, wf, floor);
            DrawScale(g, sc);
            DrawAxes(g, sp, wf, bottomDbm);
            DrawPointer(g, sp, sc, wf);
            DrawNote(g);
            paintedAt = Clock.Now;
        }

        private void DrawHint(Graphics g)
        {
            if (string.IsNullOrEmpty(Hint))
            {
                return;
            }
            int high = Theme.Heading.Height + Theme.S(6) + Theme.Small.Height * 2;
            int y = (Height - high) / 2 - Theme.S(10);
            int icon = Theme.S(40);
            Icons.Draw(g, Glyph.Bars, new RectangleF((Width - icon) / 2f, y - icon - Theme.S(10), icon, icon), Theme.InkLine);
            Theme.DrawCentre(g, Hint, Theme.Heading, new Rectangle(Theme.S(20), y, Width - Theme.S(40), Theme.Heading.Height + Theme.S(4)), Theme.OnInkSoft);
            if (!string.IsNullOrEmpty(HintMore))
            {
                TextRenderer.DrawText(g, HintMore, Theme.Small, new Rectangle(Theme.S(20), y + Theme.Heading.Height + Theme.S(10), Width - Theme.S(40), Theme.Small.Height * 3),
                    Theme.OnInkMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }

        private static Bitmap Fit(ref Bitmap picture, int wide, int high)
        {
            if (picture == null || picture.Width != wide || picture.Height != high)
            {
                if (picture != null)
                {
                    picture.Dispose();
                }
                picture = new Bitmap(wide, high, PixelFormat.Format32bppRgb);
            }
            return picture;
        }

        private static void Put(Graphics g, Bitmap picture, int[] pixels, Rectangle where)
        {
            BitmapData data = picture.LockBits(new Rectangle(0, 0, picture.Width, picture.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                Marshal.Copy(pixels, 0, data.Scan0, picture.Width * picture.Height);
            }
            finally
            {
                picture.UnlockBits(data);
            }
            g.DrawImageUnscaled(picture, where.X, where.Y);
        }

        private void DrawSpikes(Graphics g, Rectangle box, int floor, int bottomDbm)
        {
            int wide = box.Width, high = box.Height;
            if (spikes.Length != wide * high)
            {
                spikes = new int[wide * high];
            }
            Columns(board.Newest, column, wide);
            if (ShowPeaks)
            {
                Columns(board.Peak, peakColumn, wide);
            }
            // A colour for each height: what a reading that high is.
            var atHeight = new int[high];
            for (int h = 0; h < high; h++)
            {
                int level = bottomDbm + SweepFrame.LevelOffset + h * AxisDb / high;
                // Never the black of nothing: the grass at the foot shows.
                int i = Math.Max(40, Math.Min(255, (level - floor) * 255 / SpanDb));
                atHeight[h] = shade[i];
            }
            int ground = Ground.ToArgb();
            int peakInk = unchecked((int)0xFFD7DCE2);
            for (int x = 0; x < wide; x++)
            {
                int top = HeightOf(column[x], bottomDbm, high);
                // Not over the hiss: only what stood well clear of the floor.
                int peak = (ShowPeaks && peakColumn[x] >= floor + PeakClearDb) ? HeightOf(peakColumn[x], bottomDbm, high) : 0;
                for (int h = 0; h < high; h++)
                {
                    spikes[(high - 1 - h) * wide + x] = (h < top) ? atHeight[h] : ground;
                }
                if (peak > top && peak >= 2)
                {
                    spikes[(high - peak) * wide + x] = peakInk;
                    spikes[(high - peak + 1) * wide + x] = peakInk;
                }
            }
            Put(g, Fit(ref spikesPicture, wide, high), spikes, box);
        }

        // How many rows of the spikes a reading fills.
        private static int HeightOf(byte level, int bottomDbm, int high)
        {
            if (level == 0)
            {
                return 0;
            }
            int h = (SweepFrame.Dbm(level) - bottomDbm) * high / AxisDb;
            return Math.Max(1, Math.Min(high, h));
        }

        private void DrawWater(Graphics g, Rectangle box, int floor)
        {
            int wide = box.Width, high = box.Height, rowHigh = RowHigh;
            int rows = (high + rowHigh - 1) / rowHigh;
            bool afresh = water.Length != wide * high || waterOf != board || waterWide != wide || waterHigh != high || board.LinesDone < waterLinesDone;
            if (afresh)
            {
                water = new int[wide * high];
                waterOf = board;
                waterWide = wide;
                waterHigh = high;
                waterRows = rows;
                for (int i = 0; i < water.Length; i++)
                {
                    water[i] = DarkArgb;
                }
                for (int r = 1; r < rows; r++)
                {
                    byte[] line = board.Line(r - 1);
                    if (line == null)
                    {
                        break;
                    }
                    PaintRow(line, r, wide, high, floor);
                }
            }
            else if (board.LinesDone > waterLinesDone)
            {
                // The lines drawn go down by those that have come: they keep
                // the colours they were drawn in.
                long came = board.LinesDone - waterLinesDone;
                int down = (int)Math.Min(rows, came) * rowHigh * wide;
                if (down < water.Length)
                {
                    Array.Copy(water, 0, water, down, water.Length - down);
                }
                for (int r = 1; r <= came && r < rows; r++)
                {
                    byte[] line = board.Line(r - 1);
                    if (line != null)
                    {
                        PaintRow(line, r, wide, high, floor);
                    }
                }
            }
            waterLinesDone = board.LinesDone;
            PaintRow(board.Coming, 0, wide, high, floor);
            Put(g, Fit(ref waterPicture, wide, high), water, box);
        }

        private void PaintRow(byte[] line, int row, int wide, int high, int floor)
        {
            int rowHigh = RowHigh;
            int y0 = row * rowHigh;
            if (y0 >= high)
            {
                return;
            }
            Columns(line, column, wide);
            int at = y0 * wide;
            for (int x = 0; x < wide; x++)
            {
                water[at + x] = ShadeOf(column[x], floor);
            }
            for (int y = y0 + 1; y < y0 + rowHigh && y < high; y++)
            {
                Array.Copy(water, at, water, y * wide, wide);
            }
        }

        // A round figure in MHz between two labels of the scale, so that they
        // stand at least this far apart.
        private static decimal StepFor(decimal spanMhz, int wide, int apart)
        {
            decimal[] steps = { 0.025m, 0.05m, 0.1m, 0.2m, 0.5m, 1m, 2m, 5m, 10m, 20m, 50m };
            foreach (decimal s in steps)
            {
                if (spanMhz / s * apart <= wide)
                {
                    return s;
                }
            }
            return 100m;
        }

        private int XOf(long hz, Rectangle box)
        {
            SweepPlan plan = board.Plan;
            // The middle of the column of the reading on that frequency.
            double look = (hz - plan.LoHz) / (double)SweepPlan.StepHz + 0.5;
            return box.X + (int)Math.Floor(look * box.Width / board.Newest.Length);
        }

        private void DrawScale(Graphics g, Rectangle box)
        {
            Theme.Fill(g, ScaleFace, box);
            Theme.Hairline(g, ScaleEdge, box.X, box.Y, box.Right);
            Theme.Hairline(g, ScaleEdge, box.X, box.Bottom - Theme.EdgeWidth, box.Right);
            SweepPlan plan = board.Plan;
            decimal lo = plan.LoHz / 1000000m, hi = plan.HzAt(board.Newest.Length - 1) / 1000000m;
            string widest = hi.ToString("0.000", CultureInfo.InvariantCulture);
            int apart = Theme.Measure(widest, Theme.Small).Width + Theme.S(34);
            decimal step = StepFor(hi - lo, box.Width, apart);
            decimal small = step / ((step == 0.025m || step == 0.2m || step == 2m || step == 20m) ? 2m : 5m);
            string form = (step >= 1m) ? "0" : (step >= 0.1m) ? "0.0" : "0.000";
            int tick = Theme.S(5);
            for (decimal f = Math.Ceiling(lo / small) * small; f <= hi; f += small)
            {
                int x = XOf((long)(f * 1000000m), box);
                if (x >= box.X && x < box.Right)
                {
                    Theme.Upright(g, ScaleEdge, x, box.Y, box.Y + tick);
                }
            }
            for (decimal f = Math.Ceiling(lo / step) * step; f <= hi; f += step)
            {
                int x = XOf((long)(f * 1000000m), box);
                if (x < box.X || x >= box.Right)
                {
                    continue;
                }
                Theme.Upright(g, Theme.OnInkMuted, x, box.Y, box.Y + tick * 2);
                string text = f.ToString(form, CultureInfo.InvariantCulture);
                int w = Theme.Measure(text, Theme.Small).Width + Theme.S(6);
                int left = Math.Max(box.X, Math.Min(box.Right - w, x - w / 2));
                Theme.DrawCentre(g, text, Theme.Small, new Rectangle(left, box.Y + tick + Theme.S(2), w, box.Height - tick - Theme.S(3)), Theme.OnInkSoft);
            }
            // Every saved channel in the range: a tick in the display's own light.
            foreach (WaterMark m in Marks)
            {
                if (m.Hz >= plan.LoHz && m.Hz <= plan.HiHz)
                {
                    int x = XOf(m.Hz, box);
                    Theme.Fill(g, Theme.Lit, new Rectangle(x - Theme.EdgeWidth / 2, box.Bottom - Theme.S(6), Math.Max(2, Theme.EdgeWidth), Theme.S(5)));
                }
            }
            if (Scanning && board.At >= 0)
            {
                int x = XOf(plan.HzAt(board.At), box);
                Theme.Fill(g, Theme.Lit, new Rectangle(x - 1, box.Y + Theme.EdgeWidth, 2, tick * 2));
            }
        }

        private void DrawAxes(Graphics g, Rectangle sp, Rectangle wf, int bottomDbm)
        {
            // dBm beside the spikes: a line every 10, a figure every 20.
            int room = sp.X - Theme.S(8);
            for (int dbm = bottomDbm + 10; dbm < bottomDbm + AxisDb; dbm += 10)
            {
                int y = sp.Bottom - (dbm - bottomDbm) * sp.Height / AxisDb;
                Theme.Hairline(g, Grid, sp.X, y, sp.Right);
                if (((dbm % 20) + 20) % 20 == 0)
                {
                    Theme.DrawRight(g, dbm.ToString(CultureInfo.InvariantCulture), Theme.Small,
                        new Rectangle(0, y - Theme.Small.Height / 2 - Theme.S(1), room, Theme.Small.Height + Theme.S(2)), Theme.OnInkMuted);
                }
            }
            Theme.DrawLegend(g, "dBm", new Rectangle(0, sp.Y - Theme.S(4), room, Theme.Small.Height), Theme.OnInkMuted, 1);

            // How long ago beside the waterfall, by when each line was finished.
            long now = Clock.Now;
            int rowHigh = RowHigh, every = Math.Max(1, Theme.S(64) / rowHigh);
            Theme.DrawRight(g, "now", Theme.Small, new Rectangle(0, wf.Y + Theme.S(1), room, Theme.Small.Height + Theme.S(2)), Theme.OnInkMuted);
            for (int r = every; r < waterRows; r += every)
            {
                long at = board.LineAt(r - 1);
                int y = wf.Y + r * rowHigh;
                if (at == 0 || y + Theme.Small.Height > wf.Bottom)
                {
                    break;
                }
                Theme.DrawRight(g, Ago(now - at), Theme.Small, new Rectangle(0, y - Theme.Small.Height / 2, room, Theme.Small.Height + Theme.S(2)), Theme.OnInkMuted);
                Theme.Hairline(g, Grid, wf.X - Theme.S(5), y, wf.X);
            }
        }

        // "45 s", "2:05": how long ago.
        public static string Ago(long ms)
        {
            long s = Math.Max(0, ms / 1000);
            return (s < 60) ? s.ToString(CultureInfo.InvariantCulture) + " s"
                 : (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        // What is under the pointer: the frequency, its reading now, its
        // strongest, the reading of the waterfall's line there, and the
        // saved channel on it. White on a black plate the picture shows
        // through, in the corner away from the pointer.
        private void DrawPointer(Graphics g, Rectangle sp, Rectangle sc, Rectangle wf)
        {
            var all = Rectangle.FromLTRB(sp.X, sp.Y, sp.Right, wf.Bottom);
            if (!all.Contains(pointer))
            {
                return;
            }
            int look = LookUnder(pointer.X);
            long hz = board.Plan.HzAt(look);
            Theme.Upright(g, Hair, pointer.X, sp.Y, wf.Bottom);

            var facts = new List<KeyValuePair<string, string>>();
            facts.Add(new KeyValuePair<string, string>("Freq", RadioSettings.FrequencyText(hz) + " MHz"));
            byte newest = board.Newest[look];
            facts.Add(new KeyValuePair<string, string>("Now", (newest == 0) ? "not read yet" : RadioMeter.SignalText(SweepFrame.Dbm(newest))));
            if (ShowPeaks && board.Peak[look] != 0)
            {
                facts.Add(new KeyValuePair<string, string>("Peak", RadioMeter.SignalText(SweepFrame.Dbm(board.Peak[look]))));
            }
            if (wf.Contains(pointer))
            {
                int row = (pointer.Y - wf.Y) / RowHigh;
                byte[] line = (row >= 1) ? board.Line(row - 1) : null;
                if (line != null)
                {
                    // The strongest of that line's readings in the column.
                    int a, b;
                    LooksOf(Math.Max(0, Math.Min(wf.Width - 1, pointer.X - wf.X)), wf.Width, line.Length, out a, out b);
                    byte then = 0;
                    for (int i = a; i <= b; i++)
                    {
                        then = Math.Max(then, line[i]);
                    }
                    Theme.Hairline(g, Hair, wf.X, wf.Y + row * RowHigh, wf.Right);
                    facts.Add(new KeyValuePair<string, string>(Ago(Clock.Now - board.LineAt(row - 1)) + " ago",
                        (then == 0) ? "not read" : RadioMeter.SignalText(SweepFrame.Dbm(then))));
                }
            }
            WaterMark mark = MarkAt(hz);
            if (mark != null)
            {
                facts.Add(new KeyValuePair<string, string>("Channel", mark.Name));
            }

            int padX = Theme.S(12), padY = Theme.S(5), gap = Theme.S(14);
            int rowHigh = Theme.Small.Height + Theme.S(9);
            int nameWide = 0, valueWide = 0;
            foreach (KeyValuePair<string, string> f in facts)
            {
                nameWide = Math.Max(nameWide, Theme.LegendWidth(f.Key));
                valueWide = Math.Max(valueWide, Theme.Measure(f.Value, Theme.SmallBold).Width);
            }
            nameWide += Theme.S(4);
            // As wide as its widest words have been, so that it does not
            // jump about as the pointer crosses the band.
            plateWide = Math.Max(plateWide, padX + nameWide + gap + valueWide + Theme.S(10) + padX);
            int wide = Math.Min(plateWide, sp.Width - Theme.S(16));
            bool atLeft = pointer.X > sp.X + sp.Width / 2;
            var plate = new Rectangle(atLeft ? sp.X + Theme.S(8) : sp.Right - Theme.S(8) - wide, sp.Y + Theme.S(8), wide, padY * 2 + rowHigh * facts.Count);
            Theme.Smooth(g);
            Theme.FillRound(g, PlateFace, plate, Theme.PanelCorner);
            Theme.StrokeRound(g, PlateEdge, plate, Theme.PanelCorner, Theme.EdgeWidth);
            int y = plate.Y + padY;
            int valueX = plate.X + padX + nameWide + gap;
            for (int i = 0; i < facts.Count; i++)
            {
                var row = new Rectangle(plate.X + padX, y, plate.Width - padX * 2, rowHigh - Theme.EdgeWidth);
                Theme.DrawLegend(g, facts[i].Key, new Rectangle(row.X, row.Y, nameWide, row.Height), Theme.OnInkMuted);
                Theme.Draw(g, facts[i].Value, Theme.SmallBold, new Rectangle(valueX, row.Y, Math.Max(0, row.Right - valueX), row.Height), Theme.OnInk,
                           Theme.OneLine | TextFormatFlags.EndEllipsis);
                if (i < facts.Count - 1)
                {
                    Theme.Hairline(g, PlateRule, row.X, row.Bottom, row.Right);
                }
                y += rowHigh;
            }
        }

        private int plateWide;

        // The saved channel on a frequency read: the nearest within half a step.
        public WaterMark MarkAt(long hz)
        {
            WaterMark best = null;
            foreach (WaterMark m in Marks)
            {
                long off = Math.Abs(m.Hz - hz);
                if (off <= SweepPlan.StepHz / 2 && (best == null || off < Math.Abs(best.Hz - hz)))
                {
                    best = m;
                }
            }
            return best;
        }

        private void DrawNote(Graphics g)
        {
            if (string.IsNullOrEmpty(note))
            {
                return;
            }
            int pad = Theme.S(12), dot = Theme.S(9), gap = Theme.S(9);
            int room = Width - Theme.S(28) - Theme.S(54);
            int wide = Math.Min(room, pad + dot + gap + Theme.Measure(note, Theme.SmallBold).Width + Theme.S(6) + pad);
            if (wide <= pad * 2 + dot + gap)
            {
                return;
            }
            var plate = new Rectangle(Theme.S(54) + Theme.S(8), Height - Theme.S(12) - Theme.S(8) - (Theme.Small.Height + Theme.S(14)), wide, Theme.Small.Height + Theme.S(14));
            Theme.Smooth(g);
            Theme.FillRound(g, PlateFace, plate, Theme.PanelCorner);
            Theme.StrokeRound(g, PlateEdge, plate, Theme.PanelCorner, Theme.EdgeWidth);
            Color lamp = (noteTone == Tone.Green) ? Theme.GreenBright : (noteTone == Tone.Red) ? Theme.Red : (noteTone == Tone.Grey) ? Theme.OnInkMuted : Theme.Amber;
            Theme.FillCircle(g, lamp, plate.X + pad + dot / 2f, plate.Y + plate.Height / 2f, dot / 2f);
            int x = plate.X + pad + dot + gap;
            Theme.Draw(g, note, Theme.SmallBold, new Rectangle(x, plate.Y, Math.Max(0, plate.Right - pad - x), plate.Height), Theme.OnInk,
                       Theme.OneLine | TextFormatFlags.EndEllipsis);
        }

        // ------------------------------------------------------------------
        // The mouse

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pointer != e.Location)
            {
                pointer = e.Location;
                if (board != null)
                {
                    Invalidate();
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pointer = new Point(-1, -1);
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (board == null || e.Button != MouseButtons.Left)
            {
                return;
            }
            Rectangle sp = SpikesBox, wf = WaterBox;
            if (Rectangle.FromLTRB(sp.X, sp.Y, sp.Right, wf.Bottom).Contains(e.Location))
            {
                Picked?.Invoke(board.Plan.HzAt(LookUnder(e.X)));
            }
        }

        // For the preview: the pointer put somewhere, or taken away.
        internal void PointAt(Point p)
        {
            pointer = p;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (spikesPicture != null) { spikesPicture.Dispose(); }
                if (waterPicture != null) { waterPicture.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }
}
