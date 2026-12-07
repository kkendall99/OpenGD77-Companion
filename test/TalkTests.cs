// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// Talking on the radio from this PC (core/Talk.cs, and Connection's PTT):
// the frames, the resampler, WAV files, the level and a file's pace. The
// same with the firmware's own code is TalkConversation, in section 11: what
// the radio put on the air is measured from its PWM pin (radiosim's P).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    // A microphone that says a steady tone, as the clock goes.
    public sealed class ToneTalkSource : ITalkSource
    {
        private readonly IClock clock;
        private readonly double hz;
        private readonly float amplitude;
        private long startAt = -1;
        private long given;

        public ToneTalkSource(IClock clock, double hz, float amplitude)
        {
            this.clock = clock;
            this.hz = hz;
            this.amplitude = amplitude;
        }

        public bool IsFile { get { return false; } }
        public bool Ended { get { return false; } }
        public bool Stopped { get; private set; }

        public bool Start(out string problem)
        {
            problem = null;
            startAt = clock.NowMs;
            given = 0;
            return true;
        }

        public void Take(List<float[]> frames)
        {
            long due = (clock.NowMs - startAt) * Resampler.OutRate / 1000;
            while (given + TalkFrame.Samples <= due)
            {
                var f = new float[TalkFrame.Samples];
                for (int i = 0; i < f.Length; i++)
                {
                    f[i] = amplitude * (float)Math.Sin(2 * Math.PI * hz * (given + i) / Resampler.OutRate);
                }
                given += TalkFrame.Samples;
                frames.Add(f);
            }
        }

        public void Stop()
        {
            Stopped = true;
        }
    }

    public static partial class Program
    {
        private static float[] Sine(int rate, double hz, double seconds, float amplitude)
        {
            var s = new float[(int)(rate * seconds)];
            for (int i = 0; i < s.Length; i++)
            {
                s[i] = amplitude * (float)Math.Sin(2 * Math.PI * hz * i / rate);
            }
            return s;
        }

        // Cycles of a tone, by its rising zero crossings.
        private static int Crossings(IList<float> s, int from, int to)
        {
            int n = 0;
            for (int i = Math.Max(1, from); i < Math.Min(to, s.Count); i++)
            {
                if (s[i - 1] < 0f && s[i] >= 0f)
                {
                    n++;
                }
            }
            return n;
        }

        private static float Loudest(IList<float> s, int from, int to)
        {
            float most = 0f;
            for (int i = Math.Max(0, from); i < Math.Min(to, s.Count); i++)
            {
                most = Math.Max(most, Math.Abs(s[i]));
            }
            return most;
        }

        // A WAV file's bytes: the samples given as -1 to 1, in the form asked.
        private static byte[] Wav(int rate, int channels, int bits, bool real, float[] mono)
        {
            int width = bits / 8;
            int align = width * channels;
            var data = new MemoryStream();
            foreach (float v in mono)
            {
                for (int c = 0; c < channels; c++)
                {
                    if (real)
                    {
                        data.Write(BitConverter.GetBytes(v), 0, 4);
                    }
                    else if (bits == 8)
                    {
                        data.WriteByte((byte)Math.Round(128 + v * 127));
                    }
                    else if (bits == 16)
                    {
                        data.Write(BitConverter.GetBytes((short)Math.Round(v * 32767)), 0, 2);
                    }
                    else
                    {
                        int x = (int)Math.Round(v * 8388607);
                        data.WriteByte((byte)x);
                        data.WriteByte((byte)(x >> 8));
                        data.WriteByte((byte)(x >> 16));
                    }
                }
            }
            byte[] body = data.ToArray();
            var w = new MemoryStream();
            Action<string> ascii = t => w.Write(Encoding.ASCII.GetBytes(t), 0, 4);
            Action<int> u32 = x => w.Write(BitConverter.GetBytes(x), 0, 4);
            Action<int> u16 = x => w.Write(BitConverter.GetBytes((ushort)x), 0, 2);
            ascii("RIFF");
            u32(4 + 8 + 16 + 8 + 4 + 8 + body.Length);
            ascii("WAVE");
            ascii("fmt ");
            u32(16);
            u16(real ? 3 : 1);
            u16(channels);
            u32(rate);
            u32(rate * align);
            u16(align);
            u16(bits);
            ascii("LIST"); // a chunk of no interest, to be passed over
            u32(4);
            ascii("INFO");
            ascii("data");
            u32(body.Length);
            w.Write(body, 0, body.Length);
            return w.ToArray();
        }

        private static void TalkChecks()
        {
            // A frame.
            var samples = new short[TalkFrame.Samples];
            samples[0] = 1000;
            samples[159] = -1000;
            byte[] frame = TalkFrame.Build(300, samples);
            Equal(162, frame.Length, "a frame of the PC's sound is 162 bytes");
            Check(frame[0] == 44 && frame[1] == TalkFrame.KindMuLaw, "its number, counted round 256, and its kind: " + frame[0] + " " + frame[1]);
            Check(frame[2] == MuLaw.Encode(1000) && frame[161] == MuLaw.Encode(-1000) && frame[3] == MuLaw.Encode(0), "its samples, mu-law");
            byte[] cmd = Kiss.Encode(Kiss.CommandTalk, frame);
            Check(cmd.Length >= 165 && cmd[1] == 0x08, "as KISS command 8");

            // The resampler: 8000 is passed through as it is.
            var output = new List<float>();
            float[] eight = Sine(8000, 1000, 0.1, 0.5f);
            var same = new Resampler(8000);
            same.Push(eight, eight.Length, output);
            same.Finish(output);
            Check(output.Count == eight.Length && output.SequenceEqual(eight), "8000 a second is passed through");

            // 48000 to 8000: a 1 kHz tone keeps its pitch and its strength;
            // 6 kHz, which 8000 a second cannot hold, is taken away, not
            // folded down to 2 kHz.
            foreach (int rate in new[] { 48000, 44100, 16000 })
            {
                float[] tone = Sine(rate, 1000, 1.0, 0.5f);
                output.Clear();
                var r = new Resampler(rate);
                for (int at = 0; at < tone.Length; at += 441) // in blocks of an odd size, as Windows gives them
                {
                    var block = new float[Math.Min(441, tone.Length - at)];
                    Array.Copy(tone, at, block, 0, block.Length);
                    r.Push(block, block.Length, output);
                }
                r.Finish(output);
                Check(Math.Abs(output.Count - 8000) <= 40, rate + " to 8000: a second is 8000 samples: " + output.Count);
                int cycles = Crossings(output, 400, 7600);
                Check(cycles >= 895 && cycles <= 905, rate + " to 8000: 1 kHz stays 1 kHz (900 cycles in 0.9 s): " + cycles);
                float loud = Loudest(output, 400, 7600);
                Check(loud > 0.47f && loud < 0.53f, rate + " to 8000: its strength kept: " + loud.ToString("0.000"));
            }
            float[] high = Sine(48000, 6000, 0.5, 0.5f);
            output.Clear();
            var down = new Resampler(48000);
            down.Push(high, high.Length, output);
            down.Finish(output);
            float folded = Loudest(output, 400, output.Count - 400);
            Check(folded < 0.01f, "6 kHz at 48000 is taken away before it can fold back: " + folded.ToString("0.0000"));

            // WAV files.
            float[] wavTone = Sine(8000, 1000, 0.25, 0.5f);
            string problem;
            int wavRate;
            foreach (var form in new[] { new { Rate = 8000, Ch = 1, Bits = 16, Real = false }, new { Rate = 44100, Ch = 2, Bits = 16, Real = false },
                                         new { Rate = 22050, Ch = 1, Bits = 8, Real = false }, new { Rate = 48000, Ch = 2, Bits = 24, Real = false },
                                         new { Rate = 16000, Ch = 1, Bits = 32, Real = true } })
            {
                float[] src = Sine(form.Rate, 1000, 0.25, 0.5f);
                float[] got = TalkFile.ReadWav(Wav(form.Rate, form.Ch, form.Bits, form.Real, src), out wavRate, out problem);
                string name = form.Bits + "-bit " + (form.Real ? "float " : "") + (form.Ch == 2 ? "stereo" : "mono") + " at " + form.Rate;
                Check(got != null && got.Length == src.Length && wavRate == form.Rate, "a WAV file, " + name + ", is read: " + (problem ?? (got.Length + " samples")));
                if (got != null)
                {
                    float worst = 0f;
                    for (int i = 0; i < got.Length; i++)
                    {
                        worst = Math.Max(worst, Math.Abs(got[i] - src[i]));
                    }
                    Check(worst < ((form.Bits == 8) ? 0.02f : 0.001f), "and its samples are right, within " + worst.ToString("0.00000"));
                }
            }
            Check(TalkFile.ReadWav(Encoding.ASCII.GetBytes("ID3 not a wave at all"), out wavRate, out problem) == null && problem == "it is not a WAV file", "an MP3 is not read as WAV: " + problem);
            byte[] adpcm = Wav(8000, 1, 16, false, wavTone);
            adpcm[20] = 2; // the format: Microsoft ADPCM
            Check(TalkFile.ReadWav(adpcm, out wavRate, out problem) == null && problem.StartsWith("its sound is in a form", StringComparison.Ordinal), "a compressed WAV is refused in a sentence: " + problem);

            // Made ready to send.
            float[] quiet = Sine(44100, 1000, 0.5, 0.1f);
            for (int i = 0; i < quiet.Length; i++)
            {
                quiet[i] += 0.2f; // and a DC offset
            }
            float[] ready = TalkFile.Prepare(quiet, 44100, out problem);
            Check(ready != null && Math.Abs(ready.Length - 4000) <= 30, "a file made ready: 8000 a second: " + (ready?.Length.ToString() ?? problem));
            if (ready != null)
            {
                float mean = ready.Skip(200).Take(3600).Average();
                Check(Math.Abs(mean) < 0.02f, "its DC taken out: " + mean.ToString("0.000"));
                Check(Math.Abs(Loudest(ready, 0, ready.Length) - 1f) < 0.001f, "its loudest moment at full scale");
            }
            Check(TalkFile.Prepare(new float[8000], 8000, out problem) == null && problem == "it is silent", "a silent file is refused: " + problem);
            Check(TalkFile.Prepare(new float[1000], 1, out problem) == null && problem.StartsWith("it is longer than", StringComparison.Ordinal), "a file longer than 15 minutes is refused: " + problem);

            // The level. A file: its loudest moment goes out at the level set.
            var level = new TalkLevel { Target = 0.5f };
            level.Begin(true);
            var full = new float[TalkFrame.Samples];
            full[10] = 1f;
            full[11] = -0.25f;
            short[] sent = level.Apply(full);
            Check(Math.Abs(sent[10] - 16384) <= 2 && Math.Abs(sent[11] + 4096) <= 2, "a file's loudest moment goes out at the level, the rest in step: " + sent[10] + " " + sent[11]);

            // A microphone: too loud is brought down within 2 ms, quiet raised
            // slowly, silence not raised at all, its DC taken out, and the
            // gain never stepped between frames (the first build stepped it
            // fifty times a second, and the user heard it broken on the air).
            level.Begin(false);
            double phase = 0;
            Func<float, float, float[]> micTone = (amp, dc) =>
            {
                var f = new float[TalkFrame.Samples];
                for (int i = 0; i < f.Length; i++)
                {
                    f[i] = dc + amp * (float)Math.Sin(phase);
                    phase += 2 * Math.PI * 1000 / 8000;
                }
                return f;
            };
            sent = level.Apply(micTone(0.9f, 0f));
            int overshoot = sent.Skip(TalkLevel.FallSamples).Max(v => Math.Abs((int)v));
            Check(overshoot <= 16384 + 40, "a shout is down to the level within 2 ms: " + overshoot);
            for (int i = 0; i < 4; i++)
            {
                sent = level.Apply(micTone(0.9f, 0f));
            }
            int shout = sent.Max(v => Math.Abs((int)v));
            Check(Math.Abs(shout - 16384) <= 40, "a shout goes out at the level: " + shout);
            var run = new List<short>();
            int first = level.Apply(micTone(0.05f, 0f)).Max(v => Math.Abs((int)v));
            int later = 0;
            for (int i = 0; i < 50; i++)
            {
                short[] f = level.Apply(micTone(0.05f, 0f));
                if (i >= 4)
                {
                    run.AddRange(f); // once the DC filter has settled from the test's sudden change of loudness
                }
                later = f.Max(v => Math.Abs((int)v));
            }
            Check(later > first * 2 && later <= 16384 + 40, "a quiet voice is raised over a second, to the level at most: " + first + " then " + later);
            double steepest = 0;
            for (int i = 8; i < run.Count; i++)
            {
                if (Math.Abs(run[i - 8]) > 500)
                {
                    steepest = Math.Max(steepest, run[i] / (double)run[i - 8]); // a cycle apart: the same point of the wave
                }
            }
            Check(steepest < 1.005, "the gain glides, never steps from one frame to the next: " + steepest.ToString("0.0000") + " in a cycle at most");
            int hushFirst = 0, hushLater = 0;
            for (int i = 0; i < 100; i++)
            {
                int loudest = level.Apply(micTone(0.004f, 0f)).Max(v => Math.Abs((int)v));
                if (i == 5)
                {
                    hushFirst = loudest; // once the DC filter has settled
                }
                hushLater = loudest;
            }
            Check(Math.Abs(hushLater - hushFirst) <= 2, "silence and the room are not raised into hiss: " + hushFirst + " then " + hushLater);
            short[] offset = null;
            for (int i = 0; i < 25; i++)
            {
                offset = level.Apply(micTone(0.1f, 0.3f));
            }
            double offsetMean = offset.Average(v => (double)v);
            Check(Math.Abs(offsetMean) < 0.02 * offset.Max(v => Math.Abs((int)v)), "a microphone's DC is taken out: the mean is " + offsetMean.ToString("0"));

            // A file's pace: a little ahead of the clock, then as it goes.
            var clock = new ManualClock { NowMs = 5000 };
            var fileSource = new FileTalkSource(Sine(8000, 1000, 1.0, 1f), clock);
            Check(fileSource.Start(out problem), "a file starts");
            var frames = new List<float[]>();
            fileSource.Take(frames);
            Equal(5, frames.Count, "at once, the first 100 ms");
            clock.NowMs += 500;
            fileSource.Take(frames);
            Equal(30, frames.Count, "half a second later, 600 ms in all");
            clock.NowMs += 5000;
            fileSource.Take(frames);
            Check(frames.Count == 50 && fileSource.Ended, "a second's file is fifty frames, and then it has ended: " + frames.Count);

            // The words for the radio's answers.
            Check(Talker.RefusalText("FM only").Contains("DMR"), "FM only is said in words");
            Check(Talker.EndText("time out").Contains("time-out timer"), "the time-out timer is said in words");
            Check(Talker.EndText("not keyed").Contains("Radio Setup") && Talker.EndText("no repeater").Contains("repeater"), "the two ends of a DMR over are said in words");
            Check(Talker.RefusalText("strange").Contains("strange"), "an answer this program does not know is passed on");
        }

        // With the firmware's own code (radiosim): the radio is keyed, plays
        // what this PC sends into its transmitter, and lets go.
        private static void TalkConversation(SimRig r)
        {
            Func<RadioStatus> radio = () => r.Link.Radio;
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && radio() != null, 30000), "connected for the PTT tests");
            r.Sim.Set("mode=FM");
            r.Run(300);
            Check(radio().KnowsPtt, "the firmware says it takes the PC's sound (link version 7 or later): " + radio().Text);

            var talker = new Talker(r.Link);
            r.EachStep = talker.Tick;
            var clock = new SimClock(r.Sim);
            try
            {
                // A file: a second of 1 kHz, keyed, played to its end, let go.
                r.Sim.Played.Clear();
                talker.Press(new FileTalkSource(TalkFile.Prepare(Sine(8000, 1000, 1.0, 0.9f), 8000, out _), clock));
                Check(talker.Held && r.RunUntil(() => talker.OnAir, 2000), "PTT with a file: the radio is keyed");
                Check(r.RunUntil(() => !talker.Held, 3000), "the file played to its end lets PTT go");
                Check(talker.Problem == null, "with nothing to say: " + talker.Problem);
                Check(r.RunUntil(() => r.Sim.Played.Count == 1, 2000), "the radio stops playing into its transmitter");
                int cycles, peak;
                Played(r, 0, out cycles, out peak);
                Check(cycles >= 995 && cycles <= 1003, "a second of 1 kHz went on the air, whole: " + Last(r.Sim.Played));
                Check(peak > 100, "and at a level that moves the transmitter: " + Last(r.Sim.Played));
                Check(!r.Link.PttOn, "the link says PTT is off");

                // The level set lower: the same file goes out quieter.
                talker.Level = 0.25f;
                talker.Press(new FileTalkSource(TalkFile.Prepare(Sine(8000, 1000, 0.5, 0.9f), 8000, out _), clock));
                Check(r.RunUntil(() => r.Sim.Played.Count == 2, 4000), "half a second at a quarter");
                int quieterCycles, quieterPeak;
                Played(r, 1, out quieterCycles, out quieterPeak);
                Check(quieterPeak > 0 && quieterPeak < peak * 0.65, "goes out quieter than at half: " + quieterPeak + " against " + peak);
                talker.Level = 0.5f;

                // A microphone held, then let go: what was said goes out, and no more.
                var mic = new ToneTalkSource(clock, 800, 0.3f);
                talker.Press(mic);
                Check(r.RunUntil(() => talker.OnAir, 2000), "PTT with a microphone: the radio is keyed");
                r.Run(700);
                talker.Release();
                Check(mic.Stopped && !talker.Held, "let go: the microphone stops");
                Check(r.RunUntil(() => r.Sim.Played.Count == 3, 2000), "the radio stops soon after");
                int micCycles, micPeak;
                Played(r, 2, out micCycles, out micPeak);
                Check(micCycles >= 560 && micCycles <= 760, "about what was said went on the air (800 Hz for 0.7 to 0.9 s): " + Last(r.Sim.Played));
                Check(talker.Problem == null, "with nothing to say: " + talker.Problem);

                // On a DMR channel the radio's transmit screen makes the call, and
                // the encoder takes this PC's sound in place of the microphone's.
                r.Sim.Set("mode=DMR");
                r.Run(300);
                var dmrMic = new ToneTalkSource(clock, 800, 0.3f);
                talker.Press(dmrMic);
                Check(r.RunUntil(() => talker.OnAir, 2000), "on DMR: the radio is keyed");
                r.Run(700);
                talker.Release();
                Check(r.RunUntil(() => r.Sim.Played.Count == 4, 2000), "on DMR: the over ends soon after");
                int dmrCycles, dmrPeak;
                Played(r, 3, out dmrCycles, out dmrPeak);
                Check(dmrCycles >= 560 && dmrCycles <= 760, "on DMR about what was said reached the encoder (800 Hz for 0.7 to 0.9 s): " + Last(r.Sim.Played));
                Check(talker.Problem == null, "on DMR with nothing to say: " + talker.Problem);
                r.Sim.Set("mode=FM");
                r.Run(300);

                // A key pressed on the radio ends it.
                talker.Press(new ToneTalkSource(clock, 800, 0.3f));
                Check(r.RunUntil(() => talker.OnAir, 2000), "keyed again");
                r.Run(400);
                r.Sim.Set("touch=1");
                Check(r.RunUntil(() => !talker.Held, 2000), "a key pressed on the radio: PTT is let go");
                Equal(Talker.EndText("radio"), talker.Problem, "and says why");
                r.Sim.Set("touch=0");
                Check(r.RunUntil(() => r.Sim.Played.Count == 5, 2000), "the radio stopped transmitting");

                // The channel's time-out timer.
                r.Sim.Set("tot=1"); // 15 seconds
                talker.Press(new ToneTalkSource(clock, 800, 0.3f));
                Check(r.RunUntil(() => talker.OnAir, 2000), "keyed for the time-out");
                Check(r.RunUntil(() => !talker.Held, 17000), "the time-out timer lets PTT go");
                Equal(Talker.EndText("time out"), talker.Problem, "and says why");
                r.Sim.Set("tot=0");
                r.Run(1000);

                // Pressed again after a problem: the problem is forgotten.
                talker.Press(new ToneTalkSource(clock, 800, 0.3f));
                Check(talker.Problem == null && r.RunUntil(() => talker.OnAir, 2000), "pressed again: on the air, the last problem gone");
                talker.Release();
                r.Run(1000);
                Check(!r.Link.PttOn, "and let go");
            }
            finally
            {
                talker.Release();
                r.EachStep = null;
            }
        }

        private static string Last(List<string> played)
        {
            return (played.Count > 0) ? played[played.Count - 1] : "(nothing)";
        }

        // "samples=n cycles=c peak=p", radiosim's account of a transmission.
        private static void Played(SimRig r, int index, out int cycles, out int peak)
        {
            cycles = peak = -1;
            if (index >= r.Sim.Played.Count)
            {
                return;
            }
            foreach (string part in r.Sim.Played[index].Split(' '))
            {
                string[] kv = part.Split('=');
                if (kv.Length == 2 && kv[0] == "cycles")
                {
                    int.TryParse(kv[1], out cycles);
                }
                else if (kv.Length == 2 && kv[0] == "peak")
                {
                    int.TryParse(kv[1], out peak);
                }
            }
        }
    }
}
