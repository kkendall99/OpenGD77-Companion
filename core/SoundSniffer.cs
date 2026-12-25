// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What kind of sound is it: somebody talking, or data? Heard on FM, for Decode
// Channel (core/Decode.cs). It does not decode anything. It says when it is
// worth looking for DMR, and what not to play on the speakers.
//
//   Digital  the 4,800 steps a second of DMR (and of Fusion, P25 and M17,
//            which it cannot tell from it). The signal squared has a steady
//            tone at the rate of its steps, whatever is being sent and
//            whatever the receiver has done to its low end. At 8,000 samples a
//            second 4,800 Hz shows as 3,200.
//   Data     two tones taking turns: packet, a weather alert.
//   Tone     one tone.
//   Steady   none of those, and as loud all the time as data is or noise is.
//   Voice    loud and soft by turns.

using System;

namespace OpenGD77Companion.Core
{
    public enum SoundKind
    {
        None,      // too little of it yet
        Voice,
        Data,
        Digital,
        Tone,
        Steady,
    }

    public sealed class SoundSniffer
    {
        private const int Rate = 8000;
        private const int Frame = SoundFrame.Samples;       // 20 ms
        private const int Block = Frame * 5;                // a verdict every 100 ms
        private const int LineBlocks = 4;                   // the steps are looked for over 400 ms: 2.5 Hz fine
        private const int Turns = 3200;                     // 2.5 Hz at 8,000 samples a second goes round once in this many
        private const int StepBin = 1280;                   // 4,800 Hz shows as 3,200: this many times 2.5
        private const int Beside = 12;                      // bins either side to compare it with
        public const double StepRatio = 5.0;                // the line is this many times what is beside it (noise: 1, now and then 3)
        private const int Levels = 50;                      // a second of 20 ms loudnesses

        // The band where a signal of 4,800 steps has its edges, 1,900 to 2,900 Hz.
        private static readonly double[] band = MakeBand();
        private readonly double[] past = new double[band.Length];
        private int pastAt;

        private readonly double[,] lineRe = new double[LineBlocks, Beside * 2 + 1], lineIm = new double[LineBlocks, Beside * 2 + 1];
        private int block, blocks;
        private long n;                                     // samples since the start
        private readonly double[] levels = new double[Levels];
        private int levelAt, levelCount;
        private double frameEnergy;
        private int inFrame, inBlock;

        // The pitch from one sample to the next, by its phase.
        private static readonly double[] arrowRe = MakeArrow(false), arrowIm = MakeArrow(true);
        private readonly double[] wide = new double[arrowRe.Length];
        private int wideAt;
        private double lastRe, lastIm, lengthSum, lengthSquares;
        private int onTones, onOne, pitched;
        private double pitchSum, pitchSquares;
        private int digitalRun;

        public SoundKind Kind { get; private set; }
        public double Ratio { get; private set; }           // the last look for the steps, for the tests and the Details page
        public double Unevenness { get; private set; }      // how much the loudness goes up and down: 0.1 noise or data, over 0.4 speech
        public double Ripple { get; private set; }          // the loudness from sample to sample: tones that take turns 0.2, noise and DMR 0.5
        public double OnTones { get; private set; }         // the share of the time the pitch is at one of two data tones
        public int Ms { get { return (int)(n * 1000 / Rate); } }

        private static readonly double[] cos = MakeCos();

        private static double[] MakeCos()
        {
            var c = new double[Turns];
            for (int i = 0; i < Turns; i++)
            {
                c[i] = Math.Cos(2 * Math.PI * i / Turns);
            }
            return c;
        }

        private static double[] MakeBand()
        {
            const int taps = 41;
            var h = new double[taps];
            for (int i = 0; i < taps; i++)
            {
                double t = i - (taps - 1) / 2.0;
                double low = (t == 0) ? 2 * 500.0 / Rate : Math.Sin(2 * Math.PI * 500.0 * t / Rate) / (Math.PI * t);
                h[i] = 2 * low * Math.Cos(2 * Math.PI * 2400.0 * t / Rate) * (0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (taps - 1)));
            }
            return h;
        }

        // 500 to 3,100 Hz, one side of the spectrum only.
        private static double[] MakeArrow(bool imaginary)
        {
            const int taps = 31;
            var h = new double[taps];
            for (int i = 0; i < taps; i++)
            {
                double t = i - (taps - 1) / 2.0;
                double low = (t == 0) ? 2 * 1300.0 / Rate : Math.Sin(2 * Math.PI * 1300.0 * t / Rate) / (Math.PI * t);
                double turn = 2 * Math.PI * 1800.0 * t / Rate;
                h[i] = 2 * low * (imaginary ? Math.Sin(turn) : Math.Cos(turn)) * (0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (taps - 1)));
            }
            return h;
        }

        public void Reset()
        {
            Array.Clear(past, 0, past.Length);
            Array.Clear(lineRe, 0, lineRe.Length);
            Array.Clear(lineIm, 0, lineIm.Length);
            pastAt = block = blocks = levelAt = levelCount = inFrame = inBlock = onTones = onOne = pitched = digitalRun = 0;
            n = 0;
            Array.Clear(wide, 0, wide.Length);
            wideAt = 0;
            frameEnergy = lastRe = lastIm = lengthSum = lengthSquares = pitchSum = pitchSquares = 0;
            Kind = SoundKind.None;
            Ratio = Unevenness = 0;
        }

        public void Feed(short[] s, int offset, int length)
        {
            for (int k = 0; k < length; k++)
            {
                One(s[offset + k]);
            }
        }

        private void One(double x)
        {
            past[pastAt] = x;
            double y = 0;
            for (int i = 0, j = pastAt; i < band.Length; i++)
            {
                y += band[i] * past[j];
                if (--j < 0)
                {
                    j = band.Length - 1;
                }
            }
            pastAt = (pastAt + 1) % band.Length;

            double squared = y * y;
            for (int b = -Beside; b <= Beside; b++)
            {
                int turn = (int)((StepBin + b) * (n % Turns) % Turns);
                lineRe[block, b + Beside] += squared * cos[turn];
                lineIm[block, b + Beside] += squared * cos[(turn + Turns * 3 / 4) % Turns];
            }

            // The sound as a turning arrow: its length is the loudness from one sample
            // to the next, how fast it turns the pitch.
            wide[wideAt] = x;
            double re = 0, im = 0;
            for (int i = 0, j = wideAt; i < arrowRe.Length; i++)
            {
                re += arrowRe[i] * wide[j];
                im += arrowIm[i] * wide[j];
                if (--j < 0)
                {
                    j = arrowRe.Length - 1;
                }
            }
            wideAt = (wideAt + 1) % arrowRe.Length;
            double hz = Math.Atan2(im * lastRe - re * lastIm, re * lastRe + im * lastIm) * Rate / (2 * Math.PI);
            hz = (hz < -500) ? hz + Rate : hz;
            lastRe = re;
            lastIm = im;
            double length = Math.Sqrt(re * re + im * im);
            pitched++;
            lengthSum += length;
            lengthSquares += length * length;
            pitchSum += hz;
            pitchSquares += hz * hz;
            onTones += (Math.Abs(hz - 1200) < 200 || Math.Abs(hz - 2200) < 200) ? 1 : 0;
            onOne += (Math.Abs(hz - SameDecoder.OneHz) < 130 || Math.Abs(hz - SameDecoder.ZeroHz) < 130) ? 1 : 0;

            frameEnergy += x * x;
            n++;
            if (++inFrame == Frame)
            {
                levels[levelAt] = Math.Sqrt(frameEnergy / Frame);
                levelAt = (levelAt + 1) % Levels;
                levelCount = Math.Min(Levels, levelCount + 1);
                frameEnergy = 0;
                inFrame = 0;
            }
            if (++inBlock == Block)
            {
                inBlock = 0;
                Judge();
            }
        }

        private void Judge()
        {
            blocks++;
            double[] power = new double[Beside * 2 + 1];
            for (int b = 0; b < power.Length; b++)
            {
                double re = 0, im = 0;
                for (int k = 0; k < LineBlocks; k++)
                {
                    re += lineRe[k, b];
                    im += lineIm[k, b];
                }
                power[b] = re * re + im * im;
            }
            // Its neighbours: the middle one of them, which one strong tone nearby does not lift.
            var others = new double[Beside * 2 - 2];
            int o = 0;
            for (int b = 0; b < power.Length; b++)
            {
                if (Math.Abs(b - Beside) > 1)
                {
                    others[o++] = Math.Sqrt(power[b]);
                }
            }
            Array.Sort(others);
            double usual = others[others.Length / 2];
            double line = Math.Sqrt(Math.Max(power[Beside], Math.Max(power[Beside - 1], power[Beside + 1])));
            Ratio = (blocks >= 2 && usual > 0) ? line / usual : 0;

            double mean = 0, squares = 0;
            for (int k = 0; k < levelCount; k++)
            {
                mean += levels[k];
                squares += levels[k] * levels[k];
            }
            mean /= Math.Max(1, levelCount);
            Unevenness = (mean > 0) ? Math.Sqrt(Math.Max(0, squares / levelCount - mean * mean)) / mean : 0;

            double pitch = pitchSum / pitched, spread = Math.Sqrt(Math.Max(0, pitchSquares / pitched - pitch * pitch));
            double tones = OnTones = Math.Max(onTones, onOne) / (double)pitched;
            double usualLength = lengthSum / pitched;
            Ripple = (usualLength > 0) ? Math.Sqrt(Math.Max(0, lengthSquares / pitched - usualLength * usualLength)) / usualLength : 1;
            pitched = onTones = onOne = 0;
            pitchSum = pitchSquares = lengthSum = lengthSquares = 0;

            digitalRun = (Ratio >= StepRatio) ? digitalRun + 1 : 0;
            if (digitalRun >= 2 || (digitalRun == 1 && Ratio >= StepRatio * 2))
            {
                Kind = SoundKind.Digital;
            }
            else if (digitalRun == 1)
            {
                // The next look decides.
            }
            else if (spread < 60 && mean > 100)
            {
                Kind = SoundKind.Tone;
            }
            else if (tones > 0.4 && Ripple < 0.38)
            {
                Kind = SoundKind.Data;
            }
            else if (blocks >= 3)
            {
                Kind = (Unevenness < 0.22) ? SoundKind.Steady : SoundKind.Voice;
            }

            block = (block + 1) % LineBlocks;
            for (int b = 0; b < power.Length; b++)
            {
                lineRe[block, b] = lineIm[block, b] = 0;
            }
        }
    }
}
