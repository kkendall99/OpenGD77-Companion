// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// SSTV pictures (core/Sstv.cs): every mode made into sound, sent through the
// radio's own frames of mu-law as the link carries them, and made back into a
// picture; then the same with what the air and the link do to it: noise, a
// sender whose clock is a little fast, a frame lost on the way, the squelch
// shut part way. And sound that is not a picture must not start one.
//
// The picture is smooth (gradients), so that the error measured is the
// decoder's and not the 8 kHz sound's softness across sharp edges.

using System;
using System.Collections.Generic;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static class SstvTests
    {
        public static void Run()
        {
            Modes();
            EveryMode();
            Impairments();
            NotAPicture();
        }

        private static void Modes()
        {
            // Seconds on the air, by the published timings: Robot 36 is 36 s of
            // lines, Martin 1 114 s, Scottie 1 110 s, PD 120 126 s; each plus the
            // VIS, 910 ms.
            Program.Check(Near(SstvMode.ByName("Robot 36").Seconds, 36.0 + 0.91, 0.01), "Robot 36 lasts " + SstvMode.ByName("Robot 36").Seconds + " s");
            Program.Check(Near(SstvMode.ByName("Martin 1").Seconds, 256 * 446.446 / 1000 + 0.91, 0.01), "Martin 1 lasts " + SstvMode.ByName("Martin 1").Seconds + " s");
            Program.Check(Near(SstvMode.ByName("Scottie 1").Seconds, 256 * 428.22 / 1000 + 0.91 + 0.009, 0.01), "Scottie 1 lasts " + SstvMode.ByName("Scottie 1").Seconds + " s");
            Program.Check(Near(SstvMode.ByName("PD 120").Seconds, 248 * 508.48 / 1000 + 0.91, 0.01), "PD 120 lasts " + SstvMode.ByName("PD 120").Seconds + " s");
            var seen = new HashSet<int>();
            foreach (SstvMode m in SstvMode.All)
            {
                Program.Check(seen.Add(m.Vis) && m.Vis > 0 && m.Vis < 128, m.Name + ": its VIS " + m.Vis + " is one of a kind and fits seven bits");
                Program.Check(m.Height % m.RowsPerPeriod == 0, m.Name + ": whole periods");
            }
            int[] pic = Gradient(SstvMode.ByName("Robot 36"));
            float[] s = SstvEncoder.Encode(SstvMode.ByName("Robot 36"), pic);
            Program.Check(Math.Abs(s.Length - SstvMode.ByName("Robot 36").Seconds * 8000) < 2, "Robot 36 is " + s.Length + " samples");
        }

        private static void EveryMode()
        {
            foreach (SstvMode m in SstvMode.All)
            {
                int[] pic = Gradient(m);
                SstvPicture got = Receive(Air(SstvEncoder.Encode(m, pic), 0, 0), 0, -1, 0);
                if (!Got(got, m.Name + ": a picture was received"))
                {
                    continue;
                }
                double err = Error(pic, got, 0, m.Height);
                Program.Check(got.Mode == m && got.Complete && got.Rows == m.Height, m.Name + ": the VIS named it and every row came (" + got.Rows + " of " + m.Height + ")");
                Program.Check(err < 6, m.Name + ": the picture came back with an average error of " + err.ToString("0.0") + " in 255");
                double edge = EdgeError(pic, got);
                Program.Check(edge < 12, m.Name + ": the last two columns came back with an average error of " + edge.ToString("0.0") + " (no stripe of the next tone)");
            }
        }

        private static void Impairments()
        {
            SstvMode m = SstvMode.ByName("Martin 1");
            int[] pic = Gradient(m);
            float[] clean = SstvEncoder.Encode(m, pic);

            SstvPicture got = Receive(Air(clean, 0.1, 0), 0, -1, 0);
            if (Got(got, "Martin 1 with noise: received"))
            {
                double err = Error(pic, got, 0, m.Height);
                Program.Check(got.Complete && err < 14, "Martin 1 with noise 20 dB down: error " + err.ToString("0.0"));
            }

            // A sender whose clock runs 0.1% fast: 114 ms over the picture, a
            // whole column and more of slant, which the fit takes out.
            got = Receive(Air(clean, 0, 0.001), 0, -1, 0);
            if (Got(got, "Martin 1 from a fast clock: received"))
            {
                double err = Error(pic, got, 0, m.Height);
                Program.Check(got.Complete && err < 8, "Martin 1 from a clock 0.1% fast comes out upright: error " + err.ToString("0.0"));
            }

            got = Receive(Air(SstvEncoder.Encode(SstvMode.ByName("PD 120"), Gradient(SstvMode.ByName("PD 120"))), 0, -0.001), 0, -1, 0);
            if (Got(got, "PD 120 from a slow clock: received"))
            {
                double err = Error(Gradient(SstvMode.ByName("PD 120")), got, 0, got.Height);
                Program.Check(got.Complete && err < 8, "PD 120 from a clock 0.1% slow comes out upright: error " + err.ToString("0.0"));
            }

            // A frame lost on the link half way down: the rows after it are in
            // their place, because the gap is filled by the frame's number.
            float[] air = Air(clean, 0, 0);
            int lose = (int)((SstvMode.VisMs / 1000 + m.Seconds / 2) * 8000 / 160);
            got = Receive(air, lose, -1, 0);
            if (Got(got, "Martin 1 with a frame lost: received"))
            {
                double err = Error(pic, got, m.Height / 2 + 4, m.Height);
                Program.Check(got.Complete && err < 6, "after a frame lost, the rows are in their place: error " + err.ToString("0.0"));
            }

            // The squelch shut for a second, a third of the way down: no frames
            // for a second, then the rest, which still lands in its place.
            int from = (int)((SstvMode.VisMs / 1000 + m.Seconds / 3) * 8000 / 160);
            got = Receive(air, -1, from, 50);
            if (Got(got, "Martin 1 with the squelch shut a second: received"))
            {
                int rowAfter = (int)((from + 50) * 160 / 8000.0 / (m.PeriodMs / 1000)) + 3;
                double err = Error(pic, got, rowAfter, m.Height);
                Program.Check(got.Complete && err < 6, "after the squelch shut for a second, the rows are in their place: error " + err.ToString("0.0") + " from row " + rowAfter);
            }

            // The sound stops for good part way: what came is kept, the rest dark.
            float[] half = new float[air.Length / 2];
            Array.Copy(air, half, half.Length);
            got = Receive(half, -1, -1, 0, 30000);
            if (Got(got, "Martin 1 cut off half way: what came is kept"))
            {
                Program.Check(!got.Complete && got.Rows > m.Height / 3 && got.Rows < m.Height * 2 / 3, "cut off half way: " + got.Rows + " rows kept");
                Program.Check(got.Pixels[(m.Height - 1) * m.Width] == SstvDecoder.NotReceived, "the rows that never came are dark");
            }
        }

        private static void NotAPicture()
        {
            var rnd = new Random(7);
            var noise = new float[8000 * 20];
            for (int i = 0; i < noise.Length; i++)
            {
                noise[i] = (float)(rnd.NextDouble() - 0.5);
            }
            Program.Check(Receive(noise, -1, -1, 0) == null && !lastReceiver.Decoder.Receiving, "twenty seconds of noise start no picture");

            // Speech-like: tones wandering 300 to 3000 Hz in syllables.
            var talk = new float[8000 * 20];
            double phase = 0, hz = 800;
            for (int i = 0; i < talk.Length; i++)
            {
                if (i % 1200 == 0)
                {
                    hz = 300 + rnd.NextDouble() * 2700;
                }
                phase += 2 * Math.PI * hz / 8000;
                talk[i] = (float)(0.6 * Math.Sin(phase) * (((i / 1200) % 3 == 2) ? 0.05 : 1));
            }
            Program.Check(Receive(talk, -1, -1, 0) == null && !lastReceiver.Decoder.Receiving, "twenty seconds of wandering tones start no picture");
        }

        // ------------------------------------------------------------------

        private static SstvReceiver lastReceiver;

        // Sound through the link and into a receiver, a frame at a time as the
        // radio sends them, a clock moving 20 ms a frame: lose (frame index, or
        // -1) is not sent and its number skipped; from shutFrames frames at
        // shutAt (or -1) nothing comes and the clock runs on, as when the
        // squelch shuts. Then quiet time for the decoder to finish. The last
        // picture finished, or null.
        private static SstvPicture Receive(float[] sound, int lose, int shutAt, int shutFrames, int quietMs = 2000)
        {
            var rx = new SstvReceiver { On = true };
            lastReceiver = rx;
            SstvPicture result = null;
            rx.Decoder.Finished += p => result = p;
            long now = 0;
            int number = 0;
            var data = new byte[SoundFrame.HeaderSize + SoundFrame.Samples];
            int frames = sound.Length / SoundFrame.Samples;
            for (int f = 0; f < frames; f++)
            {
                if (shutAt >= 0 && f >= shutAt && f < shutAt + shutFrames)
                {
                    now += SoundFrame.Ms; // the radio sends nothing, and keeps its numbers
                    rx.Tick(now);
                    continue;
                }
                if (f == lose)
                {
                    number = (number + 1) & 0xFF;
                    now += SoundFrame.Ms;
                    rx.Tick(now);
                    continue;
                }
                data[0] = (byte)number;
                data[1] = (byte)SoundSource.Fm;
                for (int i = 0; i < SoundFrame.Samples; i++)
                {
                    data[SoundFrame.HeaderSize + i] = MuLaw.Encode((int)Math.Round(sound[f * SoundFrame.Samples + i] * 16000));
                }
                rx.Take(SoundFrame.Parse((byte[])data.Clone()), now);
                number = (number + 1) & 0xFF;
                now += SoundFrame.Ms;
                rx.Tick(now);
            }
            for (int ms = 0; ms < quietMs; ms += 10)
            {
                now += 10;
                rx.Tick(now);
            }
            if (rx.Decoder.Receiving)
            {
                rx.Stop();
            }
            return result;
        }

        // Half a second of quiet hiss, the sound, half a second more. Noise at
        // the level given (0.1 is 20 dB under the tone); rate off by the share
        // given, as from a sender whose clock is that far out.
        private static float[] Air(float[] sound, double noise, double fast)
        {
            var rnd = new Random(1);
            double step = 1.0 + fast;
            int length = (int)(sound.Length / step);
            var output = new List<float>(length + 8000);
            for (int i = 0; i < 4000; i++)
            {
                output.Add((float)((rnd.NextDouble() - 0.5) * 0.02));
            }
            for (int i = 0; i < length; i++)
            {
                double at = i * step;
                int a = (int)at;
                double f = at - a;
                double v = (a + 1 < sound.Length) ? sound[a] * (1 - f) + sound[a + 1] * f : sound[a];
                output.Add((float)(v + noise * 2 * (rnd.NextDouble() - 0.5) * 1.7));
            }
            for (int i = 0; i < 4000; i++)
            {
                output.Add((float)((rnd.NextDouble() - 0.5) * 0.02));
            }
            return output.ToArray();
        }

        private static int[] Gradient(SstvMode m)
        {
            var p = new int[m.Width * m.Height];
            for (int y = 0; y < m.Height; y++)
            {
                for (int x = 0; x < m.Width; x++)
                {
                    int r = 40 + x * 170 / m.Width;
                    int g = 40 + y * 170 / m.Height;
                    int b = 200 - (x + y) * 150 / (m.Width + m.Height);
                    p[y * m.Width + x] = SstvColour.Argb(r, g, b);
                }
            }
            return p;
        }

        // The average difference per colour, 0 to 255, over rows from..to,
        // every point, the edges included.
        private static double Error(int[] want, SstvPicture got, int from, int to)
        {
            double sum = 0;
            long n = 0;
            int w = got.Width;
            for (int y = from; y < to; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int a = want[y * w + x], b = got.Pixels[y * w + x];
                    for (int shift = 0; shift <= 16; shift += 8)
                    {
                        sum += Math.Abs(((a >> shift) & 0xFF) - ((b >> shift) & 0xFF));
                        n++;
                    }
                }
            }
            return (n == 0) ? 999 : sum / n;
        }

        // The same, over the last two columns alone, where a scan meets the tone after it.
        private static double EdgeError(int[] want, SstvPicture got)
        {
            double sum = 0;
            long n = 0;
            int w = got.Width;
            for (int y = 0; y < got.Height; y++)
            {
                for (int x = w - 2; x < w; x++)
                {
                    int a = want[y * w + x], b = got.Pixels[y * w + x];
                    for (int shift = 0; shift <= 16; shift += 8)
                    {
                        sum += Math.Abs(((a >> shift) & 0xFF) - ((b >> shift) & 0xFF));
                        n++;
                    }
                }
            }
            return sum / Math.Max(1, n);
        }

        private static bool Got(SstvPicture p, string what)
        {
            Program.Check(p != null, what);
            return p != null;
        }

        private static bool Near(double a, double b, double within)
        {
            return Math.Abs(a - b) <= within;
        }
    }
}
