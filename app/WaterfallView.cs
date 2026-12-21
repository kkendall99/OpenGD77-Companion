// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Waterfall page's picture of a band scan (core/Sweep.cs), from the top:
//
//   spikes      the newest reading of every frequency as a line, as high
//               as it is strong, against a scale in dBm, filled under it
//               in the waterfall's colour for each height; a fainter line
//               over it where each frequency's strongest reading was (Hold
//               peaks)
//   the scale   the range in MHz, a tick for every saved channel in it, and
//               a light where the scan is
//   waterfall   a line for every pass of the range, the newest at the top,
//               coloured by strength; the top line is the newest reading
//               of every frequency, so the pass coming in shows in it from
//               the left as the radio reads it
//
// The radio reads a frequency every 12.5 kHz, which on a wide window is a
// reading every few pixels. The readings are joined by a curve that goes
// through every one of them and never over or under two neighbours
// (Spread), and the waterfall's lines are blended from each to the next
// down the picture, so that a signal is a peak and a streak and not a stack
// of boxes. Nothing is made up between readings that the two beside it do
// not bound; the pointer's figures are always the readings themselves.
// Where a range has more readings than the picture has columns, a column
// shows the strongest of its readings, so that nothing is lost by a narrow
// window.
//
// Colours run from a little under the level the empty parts of the range
// sit at (the board's floor), so that the hiss shows as a dark grain, to
// red as many dB over it as Sensitivity says (ReachDb: fewer, and weaker
// signals show brighter); the fill under the spikes, against the scale in
// dBm beside them, says what each colour is.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private static readonly Color PlateFace = Color.FromArgb(218, 0, 0, 0);     // darker than the map's: a white line runs behind it
        private static readonly Color PlateEdge = Color.FromArgb(56, 255, 255, 255);
        private static readonly Color PlateRule = Color.FromArgb(44, 255, 255, 255);
        private static readonly Color Hair = Color.FromArgb(110, 255, 255, 255);
        private static readonly Color TraceInk = Color.FromArgb(0xEE, 0xF3, 0xF8);
        private static readonly Color PeakInk = Color.FromArgb(120, 0xEE, 0xF3, 0xF8);

        private const int FloorShade = 26;     // where in the colours the floor is, a tenth of the way: the hiss is a dark grain, not black
        private const int AxisDb = 80;         // of the spikes' scale

        private static readonly int[] shade = MakeShades();

        private SweepBoard board;
        private int[] spikes = new int[0], water = new int[0];
        private Bitmap spikesPicture, waterPicture;
        private int waterWide, waterHigh, waterRows;
        private SweepBoard waterOf;
        private long waterLinesDone;
        // The waterfall's lines as places in the colours, a row of the
        // picture's width for each: row 0 the newest readings, row r the
        // line r - 1, and one more under the last to blend into.
        private byte[] rowShade = new byte[0];
        private float[] column = new float[0], peakColumn = new float[0], slope = new float[0];
        private Point pointer = new Point(-1, -1);
        private int reachDb = Settings.WaterReachDefault;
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

        // How many dB over the floor a signal has to be for the last of the
        // colours, red. Changed, every line of the waterfall is painted again
        // in the new colours.
        public int ReachDb
        {
            get { return reachDb; }
            set
            {
                value = Math.Max(Settings.WaterReachLeast, Math.Min(Settings.WaterReachMost, value));
                if (reachDb != value)
                {
                    reachDb = value;
                    waterOf = null;
                    Invalidate();
                }
            }
        }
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

        // A line of readings across the picture: for each column the level
        // there, or -1 where nothing was read. With more readings than
        // columns, the strongest of a column's readings. With fewer, the
        // readings stand at the middles of their shares and a curve joins
        // them: it goes through each, is level at a reading higher or lower
        // than both its neighbours, and between two readings never leaves
        // what lies between them (a monotone cubic), so a signal one reading
        // wide is a peak as high as it was read and no wider than its two
        // neighbours.
        private void Spread(byte[] levels, float[] into, int wide)
        {
            int looks = levels.Length;
            if (looks >= wide)
            {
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
                    into[x] = (most == 0) ? -1f : most;
                }
                return;
            }
            if (slope.Length != looks)
            {
                slope = new float[looks];
            }
            for (int i = 0; i < looks; i++)
            {
                float m = 0f;
                if (i > 0 && i < looks - 1 && levels[i - 1] != 0 && levels[i] != 0 && levels[i + 1] != 0)
                {
                    float before = levels[i] - levels[i - 1], after = levels[i + 1] - levels[i];
                    if (before * after > 0f)
                    {
                        m = 2f * before * after / (before + after);
                    }
                }
                slope[i] = m;
            }
            for (int x = 0; x < wide; x++)
            {
                double place = (x + 0.5) * looks / wide - 0.5;
                int i = (int)Math.Floor(place);
                if (i < 0)
                {
                    into[x] = (levels[0] == 0) ? -1f : levels[0];
                    continue;
                }
                if (i >= looks - 1)
                {
                    into[x] = (levels[looks - 1] == 0) ? -1f : levels[looks - 1];
                    continue;
                }
                float t = (float)(place - i);
                byte from = levels[i], to = levels[i + 1];
                if (from == 0 || to == 0)
                {
                    // Beside a frequency not read yet: the nearer of the two, as it is.
                    byte near = (t < 0.5f) ? from : to;
                    into[x] = (near == 0) ? -1f : near;
                    continue;
                }
                float t2 = t * t, t3 = t2 * t;
                into[x] = (2f * t3 - 3f * t2 + 1f) * from + (t3 - 2f * t2 + t) * slope[i]
                        + (-2f * t3 + 3f * t2) * to + (t3 - t2) * slope[i + 1];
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

        // Black through navy, blue, light blue, green and yellow to orange
        // and red: 256 steps.
        private static int[] MakeShades()
        {
            double[] at = { 0.00, 0.10, 0.22, 0.38, 0.52, 0.63, 0.74, 0.87, 1.00 };
            int[] rgb = { 0x04060A, 0x0A1230, 0x10296B, 0x1A5FD0, 0x23B5D6, 0x7EDB8C, 0xEDE04A, 0xF27F2B, 0xE9262E };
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
                t[i] = Blend(unchecked((int)0xFF000000) | rgb[k], unchecked((int)0xFF000000) | rgb[k + 1], part);
            }
            return t;
        }

        // One colour laid over another, this much of it.
        private static int Blend(int under, int over, double part)
        {
            int r = Mix((under >> 16) & 0xFF, (over >> 16) & 0xFF, part);
            int g = Mix((under >> 8) & 0xFF, (over >> 8) & 0xFF, part);
            int b = Mix(under & 0xFF, over & 0xFF, part);
            return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        private static int Mix(int from, int to, double part)
        {
            return (int)Math.Round(from + (to - from) * part);
        }

        // Where in the colours a level is: 0 to 255, and 0 for one not read.
        // floor: the board's, which is a tenth of the way along; red is
        // ReachDb over it.
        private int ShadeOf(float level, int floor)
        {
            if (level < 0f)
            {
                return 0;
            }
            int i = (int)(FloorShade + (level - floor) * (255f - FloorShade) / reachDb);
            return (i < 1) ? 1 : (i > 255) ? 255 : i;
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
                column = new float[sp.Width];
                peakColumn = new float[sp.Width];
            }
            ScaleSteps steps = StepsOf(sc);

            DrawSpikes(g, sp, floor, bottomDbm, steps);
            DrawWater(g, wf, floor);
            DrawScale(g, sc, steps);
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

        private void DrawSpikes(Graphics g, Rectangle box, int floor, int bottomDbm, ScaleSteps steps)
        {
            int wide = box.Width, high = box.Height;
            if (spikes.Length != wide * high)
            {
                spikes = new int[wide * high];
            }
            if (fillAt.Length != high)
            {
                fillAt = new int[high];
            }
            Spread(board.Newest, column, wide);
            // Under the line, every height in the waterfall's colour for a
            // reading that strong, thinner towards the foot; never the black
            // of nothing, so that the grass shows.
            int ground = Ground.ToArgb();
            float bottom = bottomDbm + SweepFrame.LevelOffset;
            for (int h = 0; h < high; h++)
            {
                int i = Math.Max(62, ShadeOf(bottom + (h + 0.5f) * AxisDb / high, floor));
                fillAt[h] = Blend(ground, shade[i], 0.40 + 0.42 * h / high);
            }
            for (int x = 0; x < wide; x++)
            {
                float top = HeightOf(column[x], bottom, high);
                int whole = (int)top;
                int at = (high - 1) * wide + x;
                for (int h = 0; h < high; h++, at -= wide)
                {
                    // The row the line goes through: as much of the colour as the line leaves under it.
                    spikes[at] = (h < whole) ? fillAt[h] : (h == whole && top > whole) ? Blend(ground, fillAt[h], top - whole) : ground;
                }
            }
            Put(g, Fit(ref spikesPicture, wide, high), spikes, box);

            // A line every 10 dB and at every figure of the scale.
            for (int dbm = bottomDbm + 10; dbm < bottomDbm + AxisDb; dbm += 10)
            {
                Theme.Hairline(g, Grid, box.X, box.Bottom - (dbm - bottomDbm) * high / AxisDb, box.Right);
            }
            for (decimal f = Math.Ceiling(steps.Lo / steps.Step) * steps.Step; f <= steps.Hi; f += steps.Step)
            {
                int x = XOf((long)(f * 1000000m), box);
                if (x > box.X && x < box.Right)
                {
                    Theme.Upright(g, Grid, x, box.Y, box.Bottom);
                }
            }

            GraphicsState before = g.Save();
            g.SetClip(box);
            Theme.Smooth(g);
            if (ShowPeaks)
            {
                Spread(board.Peak, peakColumn, wide);
                Trace(g, peakColumn, box, bottom, PeakInk, Theme.EdgeWidth);
            }
            Trace(g, column, box, bottom, TraceInk, Math.Max(1f, Theme.Scale * 1.25f));
            g.Restore(before);
        }

        private int[] fillAt = new int[0];

        // A line through the levels of the columns, broken where nothing was read.
        private static void Trace(Graphics g, float[] levels, Rectangle box, float bottom, Color color, float width)
        {
            using (var pen = new Pen(color, width))
            {
                pen.LineJoin = LineJoin.Round;
                var run = new List<PointF>(levels.Length);
                for (int x = 0; x <= levels.Length; x++)
                {
                    if (x < levels.Length && levels[x] >= 0f)
                    {
                        run.Add(new PointF(box.X + x + 0.5f, box.Bottom - HeightOf(levels[x], bottom, box.Height)));
                        continue;
                    }
                    if (run.Count >= 2)
                    {
                        g.DrawLines(pen, run.ToArray());
                    }
                    run.Clear();
                }
            }
        }

        // How many rows of the spikes a level fills, and what part of the
        // next; bottom: the level at the foot. 0 for one not read.
        private static float HeightOf(float level, float bottom, int high)
        {
            if (level < 0f)
            {
                return 0f;
            }
            return Math.Max(1f, Math.Min(high, (level - bottom) * high / AxisDb));
        }

        private void DrawWater(Graphics g, Rectangle box, int floor)
        {
            int wide = box.Width, high = box.Height, rowHigh = RowHigh;
            int rows = (high + rowHigh - 1) / rowHigh;
            bool afresh = water.Length != wide * high || waterOf != board || waterWide != wide || waterHigh != high || board.LinesDone < waterLinesDone;
            int again = 0;      // the rows from the top to paint again, less one
            if (afresh)
            {
                water = new int[wide * high];
                rowShade = new byte[(rows + 1) * wide];
                waterOf = board;
                waterWide = wide;
                waterHigh = high;
                waterRows = rows;
                for (int r = 1; r <= rows; r++)
                {
                    byte[] line = board.Line(r - 1);
                    if (line == null)
                    {
                        break;
                    }
                    ShadeRow(line, r, wide, floor);
                }
                again = rows - 1;
            }
            else if (board.LinesDone > waterLinesDone)
            {
                // The lines drawn go down by those that have come: they keep
                // the colours they were drawn in.
                int came = (int)Math.Min(rows, board.LinesDone - waterLinesDone);
                Array.Copy(rowShade, wide, rowShade, (1 + came) * wide, (rows - came) * wide);
                int down = came * rowHigh * wide;
                if (down < water.Length)
                {
                    Array.Copy(water, 0, water, down, water.Length - down);
                }
                for (int r = 1; r <= came; r++)
                {
                    byte[] line = board.Line(r - 1);
                    if (line != null)
                    {
                        ShadeRow(line, r, wide, floor);
                    }
                    else
                    {
                        Array.Clear(rowShade, r * wide, wide);
                    }
                }
                again = Math.Min(came, rows - 1);
            }
            waterLinesDone = board.LinesDone;
            // The top row: the newest reading of every frequency, which is
            // the pass coming in as far as it has got and the last line
            // beyond that.
            ShadeRow(board.Newest, 0, wide, floor);
            for (int r = 0; r <= again; r++)
            {
                PaintRow(r, wide, high);
            }
            Put(g, Fit(ref waterPicture, wide, high), water, box);
        }

        // A line's readings as places in the colours, across the picture.
        private void ShadeRow(byte[] line, int row, int wide, int floor)
        {
            Spread(line, column, wide);
            int at = row * wide;
            for (int x = 0; x < wide; x++)
            {
                rowShade[at + x] = (byte)ShadeOf(column[x], floor);
            }
        }

        // A row of the waterfall: its own colours along its top, going over
        // to those of the row under it (the pass before) down its height.
        private void PaintRow(int row, int wide, int high)
        {
            int rowHigh = RowHigh, own = row * wide, under = own + wide;
            for (int k = 0; k < rowHigh; k++)
            {
                int y = row * rowHigh + k;
                if (y >= high)
                {
                    return;
                }
                int at = y * wide, rest = rowHigh - k, half = rowHigh / 2;
                for (int x = 0; x < wide; x++)
                {
                    water[at + x] = shade[(rowShade[own + x] * rest + rowShade[under + x] * k + half) / rowHigh];
                }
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

        // The scale's figures: from where to where in MHz, how far apart
        // the figures and the small ticks between them, and how a figure is
        // written.
        private sealed class ScaleSteps
        {
            public decimal Lo, Hi, Step, Small;
            public string Form;
        }

        private ScaleSteps StepsOf(Rectangle box)
        {
            SweepPlan plan = board.Plan;
            var s = new ScaleSteps { Lo = plan.LoHz / 1000000m, Hi = plan.HzAt(board.Newest.Length - 1) / 1000000m };
            string widest = s.Hi.ToString("0.000", CultureInfo.InvariantCulture);
            int apart = Theme.Measure(widest, Theme.Small).Width + Theme.S(34);
            s.Step = StepFor(s.Hi - s.Lo, box.Width, apart);
            s.Small = s.Step / ((s.Step == 0.025m || s.Step == 0.2m || s.Step == 2m || s.Step == 20m) ? 2m : 5m);
            s.Form = (s.Step >= 1m) ? "0" : (s.Step >= 0.1m) ? "0.0" : "0.000";
            return s;
        }

        private void DrawScale(Graphics g, Rectangle box, ScaleSteps steps)
        {
            Theme.Fill(g, ScaleFace, box);
            Theme.Hairline(g, ScaleEdge, box.X, box.Y, box.Right);
            Theme.Hairline(g, ScaleEdge, box.X, box.Bottom - Theme.EdgeWidth, box.Right);
            SweepPlan plan = board.Plan;
            decimal lo = steps.Lo, hi = steps.Hi, step = steps.Step, small = steps.Small;
            string form = steps.Form;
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
            // dBm beside the spikes: a figure at every 20.
            int room = sp.X - Theme.S(8);
            for (int dbm = bottomDbm + 10; dbm < bottomDbm + AxisDb; dbm += 10)
            {
                if (((dbm % 20) + 20) % 20 != 0)
                {
                    continue;
                }
                int y = sp.Bottom - (dbm - bottomDbm) * sp.Height / AxisDb;
                Theme.DrawRight(g, dbm.ToString(CultureInfo.InvariantCulture), Theme.Small,
                    new Rectangle(0, y - Theme.Small.Height / 2 - Theme.S(1), room, Theme.Small.Height + Theme.S(2)), Theme.OnInkMuted);
            }
            Theme.DrawLegend(g, "dBm", new Rectangle(0, sp.Y - Theme.S(4), room, Theme.Small.Height), Theme.OnInkMuted, 1);

            // How long ago beside the waterfall, in round figures: a mark at
            // the first line that old. While it scans the ages are counted
            // from the newest line, so that the marks stand still between one
            // line and the next; once it has stopped, from now.
            int rowHigh = RowHigh;
            long from = Scanning ? board.LineAt(0) : Clock.Now;
            if (Scanning)
            {
                Theme.DrawRight(g, "now", Theme.Small, new Rectangle(0, wf.Y + Theme.S(1), room, Theme.Small.Height + Theme.S(2)), Theme.OnInkMuted);
            }
            int lineMs = Math.Max(1, (board.LineMs > 0) ? board.LineMs : board.Plan.LineMsPlanned);
            long stepMs = agoSteps[agoSteps.Length - 1] * 1000L;
            foreach (int s in agoSteps)
            {
                if (s * 1000L * rowHigh / lineMs >= Theme.S(56))
                {
                    stepMs = s * 1000L;
                    break;
                }
            }
            long next = stepMs;
            int clear = wf.Y + Theme.Small.Height + Theme.S(6);     // under "now"
            for (int r = 1; r < waterRows; r++)
            {
                long at = board.LineAt(r - 1);
                int y = wf.Y + r * rowHigh;
                if (at == 0 || y + Theme.Small.Height / 2 > wf.Bottom)
                {
                    break;
                }
                long age = from - at;
                if (age < next)
                {
                    continue;
                }
                long mark = age / stepMs * stepMs;
                next = mark + stepMs;
                if (y - Theme.Small.Height / 2 < clear)
                {
                    continue;
                }
                clear = y + Theme.Small.Height + Theme.S(4);
                Theme.DrawRight(g, AgoMark(mark / 1000, stepMs / 1000), Theme.Small, new Rectangle(0, y - Theme.Small.Height / 2 - Theme.S(1), room, Theme.Small.Height + Theme.S(2)), Theme.OnInkMuted);
                Theme.Hairline(g, ScaleEdge, wf.X - Theme.S(5), y, wf.X);
            }
        }

        private static readonly int[] agoSteps = { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600 };

        // A mark of the waterfall's scale of time: "30 s", "1:30", "5 min", "2 h".
        private static string AgoMark(long seconds, long step)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            if (step < 60)
            {
                return Ago(seconds * 1000);
            }
            return (seconds % 3600 == 0) ? (seconds / 3600).ToString(c) + " h" : (seconds / 60).ToString(c) + " min";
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
