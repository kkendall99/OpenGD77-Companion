// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Slow-scan television (SSTV): a picture sent as sound, one line after
// another, the brightness of each point a tone between 1500 Hz (black) and
// 2300 Hz (white). Each line starts with a 1200 Hz sync pulse, and the whole
// picture with a VIS header that names the mode. It goes through an ordinary
// FM voice channel, which is why the ISS and many 2 m nets send it on FM.
//
// Here: the modes (SstvMode), a picture made into sound to send with the PTT
// key (SstvEncoder), and the radio's sound made back into a picture
// (SstvDecoder, and SstvReceiver, which feeds it the radio's frames). The
// radio's sound is 8,000 samples a second, enough for every mode below: the
// 640-point modes come out somewhat soft across, as in any 8 kHz decoder.
//
// The decoder: the sound is mixed down by 1700 Hz and low-pass filtered, and
// each sample's turn of phase from the one before is kept as a complex number;
// the tone over any stretch is the angle of their sum (weighted by strength,
// so noise counts for little). The VIS is looked for in 5 ms steps. After it,
// each line's sync pulse is looked for where it should be, and a straight line
// fitted through the ones found: that line puts every row in its place, so a
// sender whose clock runs a little fast or slow gives an upright picture, and
// a line whose sync was lost to noise is still drawn where it belongs. At the
// end the whole picture is drawn again with the final fit.
//
// No Windows types: a picture is an array of 0xAARRGGBB, row after row.

using System;
using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    public enum SstvPart { Tone, Y, Cr, Cb, R, G, B }

    public sealed class SstvSegment
    {
        public SstvPart Part { get; private set; }
        public double Ms { get; private set; }
        public double Hz { get; private set; }     // a tone's frequency
        public int Row { get; private set; }       // which row of the period a Y scan is; -1 for the colour, which every row of the period shares
        public bool Sync { get; private set; }

        public static SstvSegment Tone(double hz, double ms)
        {
            return new SstvSegment { Part = SstvPart.Tone, Hz = hz, Ms = ms, Row = -1 };
        }

        public static SstvSegment SyncPulse(double ms)
        {
            return new SstvSegment { Part = SstvPart.Tone, Hz = SstvMode.SyncHz, Ms = ms, Row = -1, Sync = true };
        }

        public static SstvSegment Scan(SstvPart part, double ms, int row = 0)
        {
            return new SstvSegment { Part = part, Ms = ms, Row = row };
        }
    }

    public sealed class SstvMode
    {
        public const double BlackHz = 1500.0;
        public const double WhiteHz = 2300.0;
        public const double SyncHz = 1200.0;
        public const double VisMs = 300 + 10 + 300 + 30 + 8 * 30 + 30;   // leader, break, leader, start bit, seven bits and parity, stop bit

        public string Name { get; private set; }
        public int Vis { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int RowsPerPeriod { get; private set; }   // rows sent between one sync and the next
        public double LeadMs { get; private set; }       // a sync pulse after the VIS, before the first period (Scottie)
        public bool Rgb { get; private set; }            // red, green and blue; otherwise brightness and colour (Robot, PD)
        public SstvSegment[] Segments { get; private set; }
        public double PeriodMs { get; private set; }
        public double SyncOffsetMs { get; private set; } // from the start of a period to its sync pulse
        public double SyncMs { get; private set; }
        public double[] OffsetMs { get; private set; }   // from the start of a period to each segment

        public int Periods { get { return Height / RowsPerPeriod; } }

        // How long it is on the air, the VIS included.
        public double Seconds { get { return (VisMs + LeadMs + Periods * PeriodMs) / 1000.0; } }

        private SstvMode(string name, int vis, int width, int height, int rows, bool rgb, double leadMs, params SstvSegment[] segments)
        {
            Name = name;
            Vis = vis;
            Width = width;
            Height = height;
            RowsPerPeriod = rows;
            Rgb = rgb;
            LeadMs = leadMs;
            Segments = segments;
            OffsetMs = new double[segments.Length];
            double at = 0;
            bool syncSeen = false;
            for (int i = 0; i < segments.Length; i++)
            {
                OffsetMs[i] = at;
                if (segments[i].Sync && !syncSeen)
                {
                    syncSeen = true;
                    SyncOffsetMs = at;
                    SyncMs = segments[i].Ms;
                }
                at += segments[i].Ms;
            }
            PeriodMs = at;
        }

        private static SstvMode Martin(string name, int vis, double scanMs)
        {
            return new SstvMode(name, vis, 320, 256, 1, true, 0,
                SstvSegment.SyncPulse(4.862), SstvSegment.Tone(BlackHz, 0.572),
                SstvSegment.Scan(SstvPart.G, scanMs), SstvSegment.Tone(BlackHz, 0.572),
                SstvSegment.Scan(SstvPart.B, scanMs), SstvSegment.Tone(BlackHz, 0.572),
                SstvSegment.Scan(SstvPart.R, scanMs), SstvSegment.Tone(BlackHz, 0.572));
        }

        private static SstvMode Scottie(string name, int vis, double scanMs)
        {
            return new SstvMode(name, vis, 320, 256, 1, true, 9.0,
                SstvSegment.Tone(BlackHz, 1.5), SstvSegment.Scan(SstvPart.G, scanMs),
                SstvSegment.Tone(BlackHz, 1.5), SstvSegment.Scan(SstvPart.B, scanMs),
                SstvSegment.SyncPulse(9.0), SstvSegment.Tone(BlackHz, 1.5),
                SstvSegment.Scan(SstvPart.R, scanMs));
        }

        private static SstvMode Pd(string name, int vis, int width, int height, double scanMs)
        {
            return new SstvMode(name, vis, width, height, 2, false, 0,
                SstvSegment.SyncPulse(20.0), SstvSegment.Tone(BlackHz, 2.08),
                SstvSegment.Scan(SstvPart.Y, scanMs, 0), SstvSegment.Scan(SstvPart.Cr, scanMs, -1),
                SstvSegment.Scan(SstvPart.Cb, scanMs, -1), SstvSegment.Scan(SstvPart.Y, scanMs, 1));
        }

        // The modes this program sends and receives, the one it sends unless
        // told otherwise first: Robot 36 is the shortest, and the most used on
        // FM repeaters and nets.
        public static readonly SstvMode[] All =
        {
            // Robot 36: two rows to a period, each with its own sync; the first
            // carries R-Y after a 1500 Hz separator, the second B-Y after 2300 Hz.
            new SstvMode("Robot 36", 8, 320, 240, 2, false, 0,
                SstvSegment.SyncPulse(9.0), SstvSegment.Tone(BlackHz, 3.0), SstvSegment.Scan(SstvPart.Y, 88.0, 0),
                SstvSegment.Tone(BlackHz, 4.5), SstvSegment.Tone(1900, 1.5), SstvSegment.Scan(SstvPart.Cr, 44.0, -1),
                SstvSegment.Tone(SyncHz, 9.0), SstvSegment.Tone(BlackHz, 3.0), SstvSegment.Scan(SstvPart.Y, 88.0, 1),
                SstvSegment.Tone(WhiteHz, 4.5), SstvSegment.Tone(1900, 1.5), SstvSegment.Scan(SstvPart.Cb, 44.0, -1)),
            new SstvMode("Robot 72", 12, 320, 240, 1, false, 0,
                SstvSegment.SyncPulse(9.0), SstvSegment.Tone(BlackHz, 3.0), SstvSegment.Scan(SstvPart.Y, 138.0, 0),
                SstvSegment.Tone(BlackHz, 4.5), SstvSegment.Tone(1900, 1.5), SstvSegment.Scan(SstvPart.Cr, 69.0, -1),
                SstvSegment.Tone(WhiteHz, 4.5), SstvSegment.Tone(1900, 1.5), SstvSegment.Scan(SstvPart.Cb, 69.0, -1)),
            Martin("Martin 1", 44, 146.432),
            Martin("Martin 2", 40, 73.216),
            Scottie("Scottie 1", 60, 138.240),
            Scottie("Scottie 2", 56, 88.064),
            Scottie("Scottie DX", 76, 345.600),
            Pd("PD 50", 93, 320, 256, 91.520),
            Pd("PD 90", 99, 320, 256, 170.240),
            Pd("PD 120", 95, 640, 496, 121.600),
            Pd("PD 180", 96, 640, 496, 183.040),
        };

        public static SstvMode ByVis(int vis)
        {
            foreach (SstvMode m in All)
            {
                if (m.Vis == vis)
                {
                    return m;
                }
            }
            return null;
        }

        public static SstvMode ByName(string name)
        {
            foreach (SstvMode m in All)
            {
                if (string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return m;
                }
            }
            return null;
        }
    }

    // Brightness and colour as Robot and PD send them: ITU-R BT.601 with
    // black at 16 and white at 235, as MMSSTV, QSSTV and the Robot36 app use.
    public static class SstvColour
    {
        public static void ToYCrCb(int argb, out double y, out double cr, out double cb)
        {
            int r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
            y = 16 + (65.738 * r + 129.057 * g + 25.064 * b) / 256.0;
            cb = 128 + (-37.945 * r - 74.494 * g + 112.439 * b) / 256.0;
            cr = 128 + (112.439 * r - 94.154 * g - 18.285 * b) / 256.0;
        }

        public static int FromYCrCb(double y, double cr, double cb)
        {
            double yy = 298.082 * (y - 16);
            int r = Clamp((yy + 408.583 * (cr - 128)) / 256.0);
            int g = Clamp((yy - 100.291 * (cb - 128) - 208.120 * (cr - 128)) / 256.0);
            int b = Clamp((yy + 516.412 * (cb - 128)) / 256.0);
            return Argb(r, g, b);
        }

        public static int Argb(int r, int g, int b)
        {
            return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        public static int Clamp(double v)
        {
            return (v <= 0) ? 0 : (v >= 255) ? 255 : (int)(v + 0.5);
        }
    }

    // ----------------------------------------------------------------------

    public static class SstvEncoder
    {
        public const int Rate = 8000;
        public const float Amplitude = 0.9f;

        // A picture of exactly the mode's size, 0xAARRGGBB row after row, as
        // sound at 8,000 samples a second: the VIS, then every line.
        public static float[] Encode(SstvMode mode, int[] argb)
        {
            if (mode == null || argb == null || argb.Length != mode.Width * mode.Height)
            {
                throw new ArgumentException("The picture is not the size of the mode.");
            }
            var w = new Writer((int)(mode.Seconds * Rate) + 16);

            w.Tone(1900, 300);
            w.Tone(SstvMode.SyncHz, 10);
            w.Tone(1900, 300);
            w.Tone(SstvMode.SyncHz, 30);
            int parity = 0;
            for (int bit = 0; bit < 7; bit++)
            {
                int one = (mode.Vis >> bit) & 1;
                parity ^= one;
                w.Tone(one == 1 ? 1100 : 1300, 30);
            }
            w.Tone(parity == 1 ? 1100 : 1300, 30);
            w.Tone(SstvMode.SyncHz, 30);
            if (mode.LeadMs > 0)
            {
                w.Tone(SstvMode.SyncHz, mode.LeadMs);
            }

            int width = mode.Width;
            int rows = mode.RowsPerPeriod;
            var values = new double[rows][];
            var crs = new double[width];
            var cbs = new double[width];
            var line = new double[width];
            for (int r = 0; r < rows; r++)
            {
                values[r] = new double[width];
            }

            for (int p = 0; p < mode.Periods; p++)
            {
                int top = p * rows;
                foreach (SstvSegment s in mode.Segments)
                {
                    if (s.Part == SstvPart.Tone)
                    {
                        w.Tone(s.Hz, s.Ms);
                        continue;
                    }
                    for (int x = 0; x < width; x++)
                    {
                        line[x] = Value(mode, argb, top, x, s);
                    }
                    w.Scan(line, s.Ms);
                }
            }
            return w.Samples();
        }

        // A point's value, 0 to 255, for one scan.
        private static double Value(SstvMode mode, int[] argb, int top, int x, SstvSegment s)
        {
            int width = mode.Width;
            switch (s.Part)
            {
                case SstvPart.R: return (argb[top * width + x] >> 16) & 0xFF;
                case SstvPart.G: return (argb[top * width + x] >> 8) & 0xFF;
                case SstvPart.B: return argb[top * width + x] & 0xFF;
            }
            double y, cr, cb;
            if (s.Part == SstvPart.Y)
            {
                SstvColour.ToYCrCb(argb[(top + s.Row) * width + x], out y, out cr, out cb);
                return y;
            }
            // The colour: the average over the rows of the period.
            double sum = 0;
            for (int r = 0; r < mode.RowsPerPeriod; r++)
            {
                SstvColour.ToYCrCb(argb[(top + r) * width + x], out y, out cr, out cb);
                sum += (s.Part == SstvPart.Cr) ? cr : cb;
            }
            return sum / mode.RowsPerPeriod;
        }

        private sealed class Writer
        {
            private readonly List<float> output;
            private double phase;
            private double at;   // where the next segment starts, in samples: fractions kept, so that a picture is not sheared by rounding

            public Writer(int capacity)
            {
                output = new List<float>(capacity);
            }

            public void Tone(double hz, double ms)
            {
                double end = at + ms * Rate / 1000.0;
                while (output.Count < end)
                {
                    Emit(hz);
                }
                at = end;
            }

            public void Scan(double[] values, double ms)
            {
                double start = at;
                double length = ms * Rate / 1000.0;
                double end = at + length;
                int n = values.Length;
                while (output.Count < end)
                {
                    int i = (int)((output.Count + 0.5 - start) / length * n);
                    i = Math.Max(0, Math.Min(n - 1, i));
                    Emit(SstvMode.BlackHz + values[i] * (SstvMode.WhiteHz - SstvMode.BlackHz) / 255.0);
                }
                at = end;
            }

            private void Emit(double hz)
            {
                phase += 2 * Math.PI * hz / Rate;
                if (phase > 2 * Math.PI)
                {
                    phase -= 2 * Math.PI;
                }
                output.Add((float)(Amplitude * Math.Sin(phase)));
            }

            public float[] Samples()
            {
                return output.ToArray();
            }
        }
    }

    // ----------------------------------------------------------------------

    // A picture received: whole, or as far as it came.
    public sealed class SstvPicture
    {
        public SstvMode Mode { get; set; }
        public int[] Pixels { get; set; }     // Mode.Width by Mode.Height, 0xAARRGGBB; rows not received are dark
        public int Rows { get; set; }         // how many rows came
        public bool Complete { get; set; }    // every row; otherwise the sound stopped part way
        public DateTime When { get; set; }    // UTC, when it started

        public int Width { get { return Mode.Width; } }
        public int Height { get { return Mode.Height; } }
    }

    public sealed class SstvDecoder
    {
        public const int Rate = 8000;
        public const int NotReceived = unchecked((int)0xFF1E2226);   // rows still to come
        private const double Centre = 1700.0;
        private const int Taps = 41;
        private const int BinSamples = 40;          // 5 ms: the VIS is looked for in these steps
        private const int BinHistory = 128;
        private const int Preroll = 2048;           // the samples kept while waiting, so that the first line is all there
        private const int SyncSearchFirst = 160;    // samples either side of where the first sync should be: the VIS's end is known to 5 ms
        private const int SyncSearch = 64;          // and every other: 8 ms
        private const int EdgeSamples = 8;          // 1 ms before and after a sync pulse, compared with it
        private const int GiveUpPeriods = 10;       // no sync found for this many periods running: the sound has stopped being a picture
        private const double OutlierSamples = 20;   // a sync this far from the fitted line is not believed
        private const int EdgeGuard = 8;            // 1 ms at each end of a scan: the filter spreads the tone beside it this far, and swings past both as it passes

        private static readonly float[] Fir = MakeLowPass();
        private static readonly float[] Cos = new float[80];
        private static readonly float[] Sin = new float[80];

        // The mixer and filter.
        private readonly float[] histI = new float[Taps];
        private readonly float[] histQ = new float[Taps];
        private int histAt;
        private int oscAt;
        private float lastI, lastQ;
        private long count;                          // samples of turn produced so far

        // Waiting for a VIS.
        private readonly float[] ringRe = new float[Preroll];
        private readonly float[] ringIm = new float[Preroll];
        private double binRe, binIm;
        private int binFill;
        private readonly double[] binHz = new double[BinHistory];
        private long bins;

        // A picture coming.
        private float[] dRe, dIm;
        private long origin;                         // the sample dRe[0] is
        private double firstSync;                    // where the first sync should be, from the VIS
        private double period;                       // samples between syncs, as the mode says
        private int nextPeriod;
        private readonly List<int> syncK = new List<int>();
        private readonly List<double> syncT = new List<double>();
        private double fitA, fitB;
        private bool fitted;
        private int lastFoundK = -1;
        private DateTime startedUtc;

        static SstvDecoder()
        {
            for (int i = 0; i < 80; i++)
            {
                // 1700 Hz at 8000 a second comes round every 80 samples (17 turns).
                Cos[i] = (float)Math.Cos(2 * Math.PI * Centre * i / Rate);
                Sin[i] = (float)Math.Sin(2 * Math.PI * Centre * i / Rate);
            }
        }

        // A low-pass at 1500 Hz, Blackman window: the tones 1100 to 2300 Hz
        // are 600 Hz either side of 1700, and what the mixing makes at 2800 Hz
        // and up is taken out.
        private static float[] MakeLowPass()
        {
            var h = new float[Taps];
            double fc = 1500.0 / Rate;
            double sum = 0;
            int m = Taps - 1;
            for (int i = 0; i < Taps; i++)
            {
                double x = i - m / 2.0;
                double sinc = (x == 0) ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x);
                double win = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / m) + 0.08 * Math.Cos(4 * Math.PI * i / m);
                h[i] = (float)(sinc * win);
                sum += h[i];
            }
            for (int i = 0; i < Taps; i++)
            {
                h[i] = (float)(h[i] / sum);
            }
            return h;
        }

        public bool Receiving { get; private set; }
        public SstvMode Mode { get; private set; }
        public int[] Pixels { get; private set; }    // the picture as it comes; read it on the thread that feeds
        public int RowsDone { get; private set; }
        public int Version { get; private set; }     // one more each time rows are drawn

        public event Action<SstvMode> Started;
        public event Action<SstvPicture> Finished;

        // Samples of sound, 8,000 a second, as signed 16-bit.
        public void Feed(short[] samples, int offset, int length)
        {
            for (int i = 0; i < length; i++)
            {
                Step(samples[offset + i] / 32768f);
            }
        }

        public void Feed(float[] samples)
        {
            foreach (float s in samples)
            {
                Step(s);
            }
        }

        // Ends a picture that is coming, keeping what has come.
        public void Stop()
        {
            if (Receiving)
            {
                End(false);
            }
        }

        private void Step(float x)
        {
            int p = oscAt;
            oscAt = (p + 1) % 80;
            histI[histAt] = x * Cos[p];
            histQ[histAt] = -x * Sin[p];
            histAt = (histAt + 1) % Taps;

            float zi = 0, zq = 0;
            int k = histAt;
            for (int t = 0; t < Taps; t++)
            {
                zi += Fir[t] * histI[k];
                zq += Fir[t] * histQ[k];
                k++;
                if (k == Taps)
                {
                    k = 0;
                }
            }
            float re = zi * lastI + zq * lastQ;
            float im = zq * lastI - zi * lastQ;
            lastI = zi;
            lastQ = zq;
            Turn(re, im);
        }

        private void Turn(float re, float im)
        {
            long at = count++;
            int r = (int)(at % Preroll);
            ringRe[r] = re;
            ringIm[r] = im;

            if (Receiving)
            {
                long i = at - origin;
                if (i < dRe.Length)
                {
                    dRe[i] = re;
                    dIm[i] = im;
                }
                Draw();
                return;
            }

            binRe += re;
            binIm += im;
            if (++binFill == BinSamples)
            {
                binHz[bins % BinHistory] = Hz(binRe, binIm);
                bins++;
                binRe = binIm = 0;
                binFill = 0;
                LookForVis();
            }
        }

        private static double Hz(double re, double im)
        {
            if (re * re + im * im < 1e-18)
            {
                return 0;
            }
            return Centre + Math.Atan2(im, re) * Rate / (2 * Math.PI);
        }

        // ------------------------------------------------------------------
        // The VIS: 300 ms of 1900 Hz, 10 ms of 1200, 300 ms of 1900, a 30 ms
        // start bit of 1200, seven bits lowest first and an even parity bit,
        // 30 ms each (1100 Hz a one, 1300 a zero), a 30 ms stop bit of 1200.
        // Looked for each 5 ms as if the stop bit had just ended.

        private double Bin(long b)
        {
            return binHz[b % BinHistory];
        }

        // The middle four of six bins: the average, and whether they agree.
        private bool Middle(long first, double near, double within, out double hz)
        {
            double sum = 0;
            for (long b = first + 1; b <= first + 4; b++)
            {
                sum += Bin(b);
            }
            hz = sum / 4;
            if (Math.Abs(hz - near) > within)
            {
                return false;
            }
            for (long b = first + 1; b <= first + 4; b++)
            {
                if (Math.Abs(Bin(b) - hz) > 100)
                {
                    return false;
                }
            }
            return true;
        }

        private void LookForVis()
        {
            if (bins < 100)
            {
                return;
            }
            long last = bins - 1;
            double hz;
            if (!Middle(last - 5, SstvMode.SyncHz, 70, out hz) || !Middle(last - 59, SstvMode.SyncHz, 70, out hz))
            {
                return;
            }
            double leader = 0;
            for (long b = last - 95; b <= last - 64; b++)
            {
                if (Math.Abs(Bin(b) - 1900) > 120)
                {
                    return;
                }
                leader += Bin(b);
            }
            if (Math.Abs(leader / 32 - 1900) > 60)
            {
                return;
            }
            int code = 0, ones = 0;
            for (int bit = 0; bit < 8; bit++)
            {
                if (!Middle(last - 53 + 6 * bit, 1200, 170, out hz))
                {
                    return;
                }
                if (hz < 1200)
                {
                    ones++;
                    if (bit < 7)
                    {
                        code |= 1 << bit;
                    }
                }
            }
            if ((ones & 1) != 0)
            {
                return; // even parity: a bit was misread
            }
            SstvMode mode = SstvMode.ByVis(code);
            if (mode != null)
            {
                Begin(mode, bins * BinSamples);
            }
        }

        // ------------------------------------------------------------------

        private void Begin(SstvMode mode, long visEnd)
        {
            Mode = mode;
            Receiving = true;
            startedUtc = DateTime.UtcNow;
            origin = Math.Max(0, Math.Max(count - Preroll + 1, visEnd - Preroll / 2));
            int capacity = (int)((mode.Seconds * 1.03 + 2) * Rate) + Preroll;
            dRe = new float[capacity];
            dIm = new float[capacity];
            for (long at = origin; at < count; at++)
            {
                dRe[at - origin] = ringRe[at % Preroll];
                dIm[at - origin] = ringIm[at % Preroll];
            }
            period = mode.PeriodMs * Rate / 1000.0;
            firstSync = visEnd + (mode.LeadMs + mode.SyncOffsetMs) * Rate / 1000.0;
            nextPeriod = 0;
            syncK.Clear();
            syncT.Clear();
            fitted = false;
            lastFoundK = -1;
            RowsDone = 0;
            Pixels = new int[mode.Width * mode.Height];
            for (int i = 0; i < Pixels.Length; i++)
            {
                Pixels[i] = NotReceived;
            }
            Version++;
            Started?.Invoke(mode);
        }

        // Where period k's sync is, by what has been found so far.
        private double Predict(int k)
        {
            if (fitted)
            {
                return fitA + fitB * k;
            }
            if (syncK.Count == 1)
            {
                return syncT[0] + (k - syncK[0]) * period;
            }
            return firstSync + k * period;
        }

        // A straight line through the syncs found, those far off it left out.
        private void Fit()
        {
            fitted = false;
            if (syncK.Count < 2)
            {
                return;
            }
            var use = new bool[syncK.Count];
            for (int i = 0; i < use.Length; i++)
            {
                use[i] = true;
            }
            for (int round = 0; round < 3; round++)
            {
                double n = 0, sk = 0, st = 0, skk = 0, skt = 0;
                for (int i = 0; i < use.Length; i++)
                {
                    if (!use[i])
                    {
                        continue;
                    }
                    double k = syncK[i], t = syncT[i];
                    n++;
                    sk += k;
                    st += t;
                    skk += k * k;
                    skt += k * t;
                }
                double den = n * skk - sk * sk;
                if (n < 2 || den <= 0)
                {
                    return;
                }
                double b = (n * skt - sk * st) / den;
                if (Math.Abs(b / period - 1) > 0.02)
                {
                    b = period; // a sender's clock is not 2% out: the syncs believed are wrong; keep the mode's own spacing
                }
                double a = (st - b * sk) / n;
                fitA = a;
                fitB = b;
                fitted = true;

                bool changed = false;
                for (int i = 0; i < use.Length; i++)
                {
                    bool keep = Math.Abs(syncT[i] - (a + b * syncK[i])) <= OutlierSamples;
                    if (keep != use[i])
                    {
                        use[i] = keep;
                        changed = true;
                    }
                }
                if (!changed)
                {
                    return;
                }
            }
        }

        private void Sum(long from, long to, out double re, out double im)
        {
            re = 0;
            im = 0;
            long a = Math.Max(from, origin), b = Math.Min(to, count);
            for (long i = a; i < b; i++)
            {
                re += dRe[i - origin];
                im += dIm[i - origin];
            }
        }

        private double HzOver(long from, long to)
        {
            double re, im;
            Sum(from, to, out re, out im);
            return Hz(re, im);
        }

        // The sync pulse nearest where it should be: the stretch most like
        // 1200 Hz with something higher just before and just after it.
        private bool FindSync(double expected, int search, out double found)
        {
            found = expected;
            int length = (int)Math.Round(Mode.SyncMs * Rate / 1000.0);
            double best = double.MinValue, bestIn = 0;
            long centre = (long)Math.Round(expected);
            for (long t = centre - search; t <= centre + search; t++)
            {
                double inside = HzOver(t + 1, t + length - 1);
                double before = Math.Min(1600, HzOver(t - EdgeSamples, t));
                double after = Math.Min(1600, HzOver(t + length, t + length + EdgeSamples));
                double score = (before - inside) + (after - inside);
                if (score > best)
                {
                    best = score;
                    bestIn = inside;
                    found = t;
                }
            }
            return bestIn > 1000 && bestIn < 1330 && best > 350;
        }

        private void Draw()
        {
            while (Receiving && nextPeriod < Mode.Periods)
            {
                double expected = Predict(nextPeriod);
                int search = (syncK.Count == 0) ? SyncSearchFirst : SyncSearch;
                double after = (Mode.PeriodMs - Mode.SyncOffsetMs) * Rate / 1000.0;
                if (count < expected + after + search + EdgeSamples + 4)
                {
                    return; // not all here yet
                }
                double t;
                if (FindSync(expected, search, out t))
                {
                    syncK.Add(nextPeriod);
                    syncT.Add(t);
                    lastFoundK = nextPeriod;
                    Fit();
                }
                DrawPeriod(nextPeriod, Predict(nextPeriod));
                nextPeriod++;
                RowsDone = Math.Min(Mode.Height, nextPeriod * Mode.RowsPerPeriod);
                Version++;

                int sinceFound = nextPeriod - 1 - lastFoundK;
                if (sinceFound >= GiveUpPeriods)
                {
                    // Rows drawn without a sync since the last one found are taken back.
                    nextPeriod = lastFoundK + 1;
                    RowsDone = Math.Min(Mode.Height, nextPeriod * Mode.RowsPerPeriod);
                    End(false);
                    return;
                }
            }
            if (Receiving)
            {
                End(true);
            }
        }

        private void End(bool complete)
        {
            if (fitted)
            {
                for (int k = 0; k < nextPeriod; k++)
                {
                    DrawPeriod(k, Predict(k)); // with the final fit: upright
                }
            }
            for (int i = RowsDone * Mode.Width; i < Pixels.Length; i++)
            {
                Pixels[i] = NotReceived;
            }
            var picture = new SstvPicture
            {
                Mode = Mode,
                Pixels = (int[])Pixels.Clone(),
                Rows = RowsDone,
                Complete = complete,
                When = startedUtc,
            };
            Receiving = false;
            dRe = dIm = null;
            bins = 0;          // the VIS history starts again
            binRe = binIm = 0;
            binFill = 0;
            Version++;
            Finished?.Invoke(picture);
        }

        private double[][] ys;
        private double[] cr, cb, rr, gg, bb;

        private void DrawPeriod(int k, double sync)
        {
            SstvMode m = Mode;
            int width = m.Width;
            if (ys == null || ys.Length != m.RowsPerPeriod || ys[0].Length != width)
            {
                ys = new double[m.RowsPerPeriod][];
                for (int r = 0; r < ys.Length; r++)
                {
                    ys[r] = new double[width];
                }
            }
            if (cr == null || cr.Length != width)
            {
                cr = new double[width];
                cb = new double[width];
                rr = new double[width];
                gg = new double[width];
                bb = new double[width];
            }

            double perMs = Rate / 1000.0;
            for (int s = 0; s < m.Segments.Length; s++)
            {
                SstvSegment seg = m.Segments[s];
                if (seg.Part == SstvPart.Tone)
                {
                    continue;
                }
                double start = sync + (m.OffsetMs[s] - m.SyncOffsetMs) * perMs;
                double length = seg.Ms * perMs;
                double step = length / width;
                double half = Math.Max(step / 2, 1.5);
                double[] into;
                switch (seg.Part)
                {
                    case SstvPart.Y: into = ys[Math.Max(0, seg.Row)]; break;
                    case SstvPart.Cr: into = cr; break;
                    case SstvPart.Cb: into = cb; break;
                    case SstvPart.R: into = rr; break;
                    case SstvPart.G: into = gg; break;
                    default: into = bb; break;
                }
                // A point is read from its own stretch, a little widened where a
                // point is under two samples, but never past the scan's ends:
                // what is beside a scan (a sync, a separator) is no part of it.
                // And not from its first and last EdgeGuard samples either: the
                // filter spreads the tone beside a scan that far into it, which
                // made a stripe of the next tone's colour down the picture's
                // edge. The points there take the nearest clean samples.
                long first = (long)Math.Ceiling(start), last = (long)Math.Floor(start + length) - 1;
                if (last - first > EdgeGuard * 4)
                {
                    first += EdgeGuard;
                    last -= EdgeGuard;
                }
                for (int x = 0; x < width; x++)
                {
                    double c = start + (x + 0.5) * step;
                    long from = Math.Max(first, (long)Math.Ceiling(c - half));
                    long to = Math.Min(last, (long)Math.Floor(c + half));
                    if (to < from)
                    {
                        from = to = Math.Max(first, Math.Min(last, (long)Math.Round(c)));
                    }
                    double hz = HzOver(from, to + 1);
                    if (hz == 0)
                    {
                        into[x] = (seg.Part == SstvPart.Cr || seg.Part == SstvPart.Cb) ? 128 : 0; // silence: black, without colour
                    }
                    else
                    {
                        into[x] = (hz - SstvMode.BlackHz) * 255.0 / (SstvMode.WhiteHz - SstvMode.BlackHz);
                    }
                }
            }

            for (int r = 0; r < m.RowsPerPeriod; r++)
            {
                int row = k * m.RowsPerPeriod + r;
                if (row >= m.Height)
                {
                    break;
                }
                int at = row * width;
                for (int x = 0; x < width; x++)
                {
                    Pixels[at + x] = m.Rgb
                        ? SstvColour.Argb(SstvColour.Clamp(rr[x]), SstvColour.Clamp(gg[x]), SstvColour.Clamp(bb[x]))
                        : SstvColour.FromYCrCb(ys[r][x], cr[x], cb[x]);
                }
            }
        }
    }

    // ----------------------------------------------------------------------

    // The radio's frames of sound into the decoder. A frame lost on the way
    // (its number skipped) becomes 20 ms of silence, and so does the time the
    // squelch is shut while a picture is coming, so that what follows lands
    // in its proper place.
    public sealed class SstvReceiver
    {
        public const int GapMs = 400;   // no frame for this long while a picture comes: the squelch has shut

        private readonly SstvDecoder decoder = new SstvDecoder();
        private readonly short[] samples = new short[SoundFrame.Samples];
        private readonly short[] silence = new short[SoundFrame.Samples];
        private int lastNumber = -1;
        private long lastAt;
        private long filledTo;

        public SstvDecoder Decoder { get { return decoder; } }

        public bool On { get; set; }

        public void Take(SoundFrame frame, long nowMs)
        {
            if (!On || frame == null)
            {
                return;
            }
            if (lastNumber >= 0)
            {
                int missing = (frame.Number - lastNumber - 1) & 0xFF;
                if (missing > 0 && missing < 50 && filledTo < lastAt + SoundFrame.Ms)
                {
                    for (int i = 0; i < missing; i++)
                    {
                        decoder.Feed(silence, 0, silence.Length);
                    }
                }
            }
            lastNumber = frame.Number;
            lastAt = nowMs;
            filledTo = 0;
            byte[] data = frame.Data;
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                samples[i] = MuLaw.Decode(data[SoundFrame.HeaderSize + i]);
            }
            decoder.Feed(samples, 0, samples.Length);
        }

        // Called often: while a picture is coming and the sound has stopped,
        // the time goes by as silence; a picture is given up in the end by the
        // decoder when no line comes.
        public void Tick(long nowMs)
        {
            if (!On || !decoder.Receiving || lastNumber < 0 || nowMs - lastAt < GapMs)
            {
                return;
            }
            if (filledTo == 0)
            {
                filledTo = lastAt + SoundFrame.Ms;
            }
            while (filledTo + SoundFrame.Ms <= nowMs && decoder.Receiving)
            {
                decoder.Feed(silence, 0, silence.Length);
                filledTo += SoundFrame.Ms;
            }
        }

        public void Stop()
        {
            decoder.Stop();
        }
    }
}
