// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The radio's sound on the PC (core/Sound.cs, and Connection's Listen):
// the decoder, the filters and the leveller, when frames are handed to a
// sound device that is a list here, and what the link asks of the radio.
// The same with the firmware's own code is SoundConversation, in section 11.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    // A sound device that plays in the test's time: what is written is played
    // at 8000 samples a second from when it was written, or from the end of
    // what was already waiting.
    public sealed class FakeSoundDevice : ISoundDevice
    {
        private readonly ManualClock clock;
        private double playedUntil;   // in the test's time; not whole milliseconds when its own clock runs fast or slow
        private long startsAt;

        public FakeSoundDevice(ManualClock clock)
        {
            this.clock = clock;
        }

        public string OpenFails;      // why it will not open; null when it will
        public string WriteFails;
        public bool Stalls;           // it takes what it is given and plays none of it
        public int DoneEarlyMs;       // it says sound is played this long before it is
        public int FailsAfterWrites;  // it takes this many writes each time it is opened and then no more; 0 for no such limit
        public string[] FailsWith = { "the sound device has gone" };   // why, one after the other
        public string CloseNote;      // what it has to say about being let go
        public double FastPpm;        // its own clock runs this many millionths faster than the PC's
        public int StartsAfterMs;     // it plays nothing for this long after it is opened
        public bool Forgets;          // what it is given is not kept (for hours of sound)
        public bool InBlocks;         // it counts as Windows does: a block of 20 ms waits whole until it is played to its end
        public int LooksAfterMs;      // it says nothing is played early until it has had sound for this long
        private long dryUntil;        // when it last began to play from nothing
        private int stalledMs, writesSinceOpen;
        public int Opens, OpenTries, Closes;
        public readonly List<KeyValuePair<long, int>> Writes = new List<KeyValuePair<long, int>>(); // when, how many samples
        public readonly List<short> Played = new List<short>();
        public long WrittenFrames;
        public int RanDry;            // writes that found nothing waiting, after the first since it was opened
        public int MostQueuedMs;
        private bool wroteSinceOpen;

        public bool IsOpen { get; private set; }

        public bool Open(out string problem)
        {
            OpenTries++;
            problem = OpenFails;
            if (OpenFails != null)
            {
                return false;
            }
            Opens++;
            IsOpen = true;
            startsAt = clock.NowMs + StartsAfterMs;
            playedUntil = startsAt;
            wroteSinceOpen = false;
            stalledMs = 0;
            writesSinceOpen = 0;
            return true;
        }

        public string Close()
        {
            if (!IsOpen)
            {
                return null;
            }
            Closes++;
            IsOpen = false;
            return CloseNote;
        }

        private double Left { get { return Math.Max(0.0, playedUntil - Math.Max(clock.NowMs, startsAt)); } }

        // What is truly still to be played.
        public int LeftMs
        {
            get { return IsOpen ? stalledMs + (int)Math.Ceiling(Left) : 0; }
        }

        public int QueuedMs
        {
            get
            {
                if (!IsOpen)
                {
                    return 0;
                }
                double counted = Math.Max(0.0, Left - ((clock.NowMs - dryUntil >= LooksAfterMs) ? DoneEarlyMs : 0));
                return stalledMs + (InBlocks ? SoundFrame.Ms * (int)Math.Ceiling(counted / SoundFrame.Ms) : (int)Math.Ceiling(counted));
            }
        }

        public bool Write(short[] samples, int count, out string problem)
        {
            problem = WriteFails;
            if (WriteFails == null && FailsAfterWrites > 0 && writesSinceOpen >= FailsAfterWrites)
            {
                problem = FailsWith[(Opens - 1) % FailsWith.Length];
            }
            if (!IsOpen || problem != null)
            {
                problem = problem ?? "not open";
                return false;
            }
            writesSinceOpen++;
            if (Stalls)
            {
                stalledMs += count * 1000 / SoundFrame.Rate;
            }
            else
            {
                double from = Math.Max(clock.NowMs, startsAt);
                if (playedUntil <= from)
                {
                    dryUntil = clock.NowMs;
                    RanDry += wroteSinceOpen ? 1 : 0;
                }
                playedUntil = Math.Max(playedUntil, from) + count * 1000.0 / SoundFrame.Rate / (1.0 + FastPpm / 1e6);
            }
            wroteSinceOpen = true;
            MostQueuedMs = Math.Max(MostQueuedMs, LeftMs);
            WrittenFrames += count / SoundFrame.Samples;
            if (!Forgets)
            {
                Writes.Add(new KeyValuePair<long, int>(clock.NowMs, count));
                for (int i = 0; i < count; i++)
                {
                    Played.Add(samples[i]);
                }
            }
            return true;
        }
    }

    public static partial class Program
    {
        // Frames as the radio makes them, of tones.
        private sealed class ToneMaker
        {
            private long sample;
            public int Number;

            public SoundFrame Next(SoundSource source, params double[] hzAndAmplitude)
            {
                var data = new byte[SoundFrame.HeaderSize + SoundFrame.Samples];
                data[0] = (byte)Number++;
                data[1] = (byte)source;
                for (int i = 0; i < SoundFrame.Samples; i++, sample++)
                {
                    double v = 0.0;
                    for (int t = 0; t + 1 < hzAndAmplitude.Length; t += 2)
                    {
                        v += hzAndAmplitude[t + 1] * Math.Sin(2.0 * Math.PI * hzAndAmplitude[t] * sample / SoundFrame.Rate);
                    }
                    data[SoundFrame.HeaderSize + i] = MuLaw.Encode((int)Math.Round(v));
                }
                return SoundFrame.Parse(data);
            }
        }

        // How strong one pitch is in some samples: its amplitude.
        private static double Strength(IList<short> samples, int from, int count, double hz)
        {
            double re = 0.0, im = 0.0;
            for (int i = 0; i < count; i++)
            {
                double a = 2.0 * Math.PI * hz * i / SoundFrame.Rate;
                re += samples[from + i] * Math.Cos(a);
                im += samples[from + i] * Math.Sin(a);
            }
            return 2.0 * Math.Sqrt(re * re + im * im) / count;
        }

        private static double Db(double ratio)
        {
            return 20.0 * Math.Log10(Math.Max(ratio, 1e-9));
        }

        private static int Peak(IList<short> samples, int from, int count)
        {
            int peak = 0;
            for (int i = 0; i < count; i++)
            {
                peak = Math.Max(peak, Math.Abs((int)samples[from + i]));
            }
            return peak;
        }

        // A shaper given frames of the same tones; what it made of them.
        private static List<short> Shaped(SoundShaper shaper, SoundSource source, int frames, params double[] hzAndAmplitude)
        {
            var tone = new ToneMaker();
            var output = new List<short>();
            var one = new short[SoundFrame.Samples];
            for (int i = 0; i < frames; i++)
            {
                shaper.Shape(tone.Next(source, hzAndAmplitude), one);
                output.AddRange(one);
            }
            return output;
        }

        private static void SoundChecks()
        {
            // --- The frame ---
            var bytes = new byte[162];
            bytes[0] = 200;
            bytes[1] = 1;
            SoundFrame f = SoundFrame.Parse(bytes);
            Check(f != null && f.Number == 200 && f.Source == SoundSource.Dmr, "a frame of DMR sound, number 200");
            bytes[1] = 0;
            Check(SoundFrame.Parse(bytes)?.Source == SoundSource.Fm, "a frame of FM sound");
            bytes[1] = 2;
            Check(SoundFrame.Parse(bytes) == null, "a source this program does not know is not a frame it plays");
            Check(SoundFrame.Parse(new byte[161]) == null && SoundFrame.Parse(new byte[163]) == null && SoundFrame.Parse(null) == null, "nor is another length");
            Check(new KissFrame(Kiss.CommandSound, bytes).IsSound && !new KissFrame(Kiss.CommandSound, bytes).IsPacket && !new KissFrame(Kiss.CommandSound, bytes).IsCompanionMessage, "KISS command 7 is sound and nothing else");
            Check(!new KissFrame(Kiss.CommandCompanion, bytes).IsSound && !new KissFrame(Kiss.CommandData, bytes).IsSound, "and a packet or a message is not sound");

            // --- The decoder: G.711 mu-law ---
            Equal((short)0, MuLaw.Decode(0xFF), "FF is silence");
            Equal((short)0, MuLaw.Decode(0x7F), "and so is 7F");
            Equal((short)32124, MuLaw.Decode(0x80), "80 is the loudest above");
            Equal((short)-32124, MuLaw.Decode(0x00), "00 the loudest below");
            Equal((short)8, MuLaw.Decode(0xFE), "FE is the first step: 8");
            Equal((byte)0xFF, MuLaw.Encode(0), "silence is sent as FF");
            Equal((byte)0x80, MuLaw.Encode(32767), "full scale above as 80");
            Equal((byte)0x00, MuLaw.Encode(-32768), "full scale below as 00");
            bool stable = true;
            for (int b = 0; b < 256; b++)
            {
                stable &= MuLaw.Decode(MuLaw.Encode(MuLaw.Decode((byte)b))) == MuLaw.Decode((byte)b);
            }
            Check(stable, "every byte's sample is sent as a byte that gives the same sample");
            int worst = 0, worstAt = 0;
            for (int x = -32635; x <= 32635; x++)
            {
                int err = Math.Abs(MuLaw.Decode(MuLaw.Encode(x)) - x) - (4 + Math.Abs(x) / 30);
                if (err > worst)
                {
                    worst = err;
                    worstAt = x;
                }
            }
            Check(worst <= 0, "every sample comes back within a thirtieth of itself: worst at " + worstAt);
            bool rising = true;
            for (int x = -32768; x < 32767; x++)
            {
                rising &= MuLaw.Decode(MuLaw.Encode(x)) <= MuLaw.Decode(MuLaw.Encode(x + 1));
            }
            Check(rising, "and a louder sample never comes back quieter");

            // --- The filters, FM only ---
            // A tone squelch's hum under speech: 100 Hz at twice the strength of 1 kHz.
            var shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            List<short> o = Shaped(shaper, SoundSource.Fm, 100, 100.0, 6000.0, 1000.0, 3000.0);
            double hum = Strength(o, 8000, 8000, 100.0), speech = Strength(o, 8000, 8000, 1000.0);
            Check(Db(speech / hum) > 30.0, "FM: a 100 Hz hum twice as strong as the speech comes out 30 dB under it: " + Db(speech / hum).ToString("0.0") + " dB");
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            o = Shaped(shaper, SoundSource.Fm, 100, 250.0, 3000.0, 1000.0, 3000.0);
            Check(Db(Strength(o, 8000, 8000, 1000.0) / Strength(o, 8000, 8000, 250.0)) > 6.0, "the highest squelch tones, 250 Hz, are taken down too");
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            o = Shaped(shaper, SoundSource.Fm, 100, 400.0, 3000.0, 1000.0, 3000.0, 3000.0, 3000.0);
            double low = Strength(o, 8000, 8000, 400.0), mid = Strength(o, 8000, 8000, 1000.0), high = Strength(o, 8000, 8000, 3000.0);
            Check(Math.Abs(Db(low / mid)) < 0.7 && Math.Abs(Db(high / mid)) < 0.5, "and speech, 400 to 3000 Hz, is left as it was: " + Db(low / mid).ToString("0.0") + " and " + Db(high / mid).ToString("0.0") + " dB");

            // Soften: 6 dB less for each doubling of the pitch.
            shaper = new SoundShaper { Soften = true, Volume = SoundShaper.VolumeMax };
            o = Shaped(shaper, SoundSource.Fm, 100, 500.0, 3000.0, 1000.0, 3000.0, 2000.0, 3000.0);
            low = Strength(o, 8000, 8000, 500.0);
            mid = Strength(o, 8000, 8000, 1000.0);
            high = Strength(o, 8000, 8000, 2000.0);
            Check(Db(low / mid) > 4.0 && Db(low / mid) < 6.5 && Db(mid / high) > 4.0 && Db(mid / high) < 6.5,
                  "Soften takes the treble down about 6 dB an octave: 500 Hz " + Db(low / mid).ToString("0.0") + " dB over 1 kHz, 2 kHz " + Db(mid / high).ToString("0.0") + " dB under");
            Check(new SoundShaper().Soften, "and it is on unless switched off");

            // A DMR call is the radio's own decoder's sound: nothing is filtered.
            shaper = new SoundShaper { Soften = true, Volume = SoundShaper.VolumeMax };
            o = Shaped(shaper, SoundSource.Dmr, 100, 100.0, 3000.0, 1000.0, 3000.0, 3000.0, 3000.0);
            low = Strength(o, 8000, 8000, 100.0);
            mid = Strength(o, 8000, 8000, 1000.0);
            high = Strength(o, 8000, 8000, 3000.0);
            Check(Math.Abs(Db(low / mid)) < 0.5 && Math.Abs(Db(high / mid)) < 0.5, "DMR: no pitch is changed: " + Db(low / mid).ToString("0.0") + " and " + Db(high / mid).ToString("0.0") + " dB");

            // --- The leveller ---
            foreach (double amplitude in new[] { 1000.0, 4000.0, 30000.0 })
            {
                foreach (SoundSource source in new[] { SoundSource.Fm, SoundSource.Dmr })
                {
                    shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
                    o = Shaped(shaper, source, 100, 1000.0, amplitude);
                    int peak = Peak(o, 8000, 8000);
                    Check(peak > 11000 && peak < 13000, source + " at " + amplitude + ": played at the same loudness whatever it came at: " + peak);
                    Check(Peak(o, 0, 16000) <= SoundShaper.Ceiling + 1, "and never past the ceiling on the way: " + Peak(o, 0, 16000));
                }
            }
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            o = Shaped(shaper, SoundSource.Dmr, 100, 1000.0, 300.0);
            Check(Math.Abs(Peak(o, 8000, 8000) - 300 * SoundShaper.MostGain) < 300, "something very quiet is turned up sixteen times and no more: " + Peak(o, 8000, 8000));
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            o = Shaped(shaper, SoundSource.Dmr, 100, 1000.0, 100.0);
            Check(Peak(o, 8000, 8000) < 130, "and near silence is not turned up at all: " + Peak(o, 8000, 8000));

            // Speech, a pause of hiss, speech again: the hiss is not turned
            // up in the pause, and the speech comes back as loud as it was.
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            var tone = new ToneMaker();
            var one = new short[SoundFrame.Samples];
            var all = new List<short>();
            Action<int, double> run = (frames, amplitude) =>
            {
                for (int i = 0; i < frames; i++)
                {
                    shaper.Shape(tone.Next(SoundSource.Dmr, 1000.0, amplitude), one);
                    all.AddRange(one);
                }
            };
            run(100, 6000.0);
            double gainInSpeech = shaper.Gain;
            run(50, 300.0); // a second of hiss, a twentieth as loud
            Check(shaper.Gain < gainInSpeech * 1.3, "a second's pause is hardly turned up: " + (shaper.Gain / gainInSpeech).ToString("0.00") + " times");
            int before = all.Count;
            run(50, 6000.0);
            Check(Peak(all, before, 8000) < 16000, "and the next word is not a shout: " + Peak(all, before, 8000));
            // A weaker station, for good: it is brought up, over some seconds.
            run(1500, 1500.0);
            Check(Peak(all, all.Count - 8000, 8000) > 9000, "a weaker station is brought up in time: " + Peak(all, all.Count - 8000, 8000));
            // And a strong one after it: held under the ceiling from its
            // first frame, and at the usual loudness within half a second.
            before = all.Count;
            run(50, 24000.0);
            Check(Peak(all, before, 8000) <= SoundShaper.Ceiling + 1 && Peak(all, before + 4000, 4000) < 13000, "a strong one after it is held under the ceiling, then taken down: " + Peak(all, before, 8000) + " then " + Peak(all, before + 4000, 4000));

            // The burst of noise as a squelch closes, a third of a second at
            // four times the speech: the next station is as loud as the last.
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            all.Clear();
            run(150, 5000.0);
            int speechPeak = Peak(all, all.Count - 8000, 8000);
            before = all.Count;
            run(14, 20000.0);
            Check(Peak(all, before, 14 * 160) <= SoundShaper.Ceiling + 1, "the burst as a squelch closes is held under the ceiling: " + Peak(all, before, 14 * 160));
            shaper.Start();
            before = all.Count;
            run(50, 5000.0);
            Check(Math.Abs(Peak(all, before, 1600) - speechPeak) < 600 && Math.Abs(Peak(all, before + 1600, 6400) - speechPeak) < 600,
                  "and the next station is as loud as the last, from its first word: " + speechPeak + " before, " + Peak(all, before, 1600) + " after");
            // A click as the very first sound: the speech after it is not left quiet.
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            all.Clear();
            run(1, 30000.0);
            run(30, 5000.0);
            Check(Peak(all, 3 * 160, 160) > 9000, "a click as the very first sound does not leave the speech after it quiet: " + Peak(all, 3 * 160, 160));
            // No step in the loudness where the frames meet.
            int jump = 0;
            for (int i = before + 1; i < all.Count; i++)
            {
                jump = Math.Max(jump, Math.Abs(all[i] - all[i - 1]));
            }
            Check(jump < 16000, "the loudness changes across a frame, not as a step: " + jump);

            // Each source keeps its own level: a DMR call does not set FM's.
            shaper = new SoundShaper { Soften = false, Volume = SoundShaper.VolumeMax };
            Shaped(shaper, SoundSource.Dmr, 50, 1000.0, 24000.0);
            o = Shaped(shaper, SoundSource.Fm, 50, 1000.0, 1000.0);
            Check(Peak(o, 0, 1600) > 9000, "FM after a loud DMR call starts at its own loudness: " + Peak(o, 0, 1600));

            // --- The volume ---
            int[] peaks = new int[SoundShaper.VolumeMax + 1];
            for (int v = 0; v <= SoundShaper.VolumeMax; v++)
            {
                shaper = new SoundShaper { Soften = false, Volume = v };
                o = Shaped(shaper, SoundSource.Dmr, 20, 1000.0, 5000.0);
                peaks[v] = Peak(o, 1600, 1600);
            }
            Equal(0, peaks[0], "volume 0 is silence");
            bool steps = true;
            for (int v = 2; v <= SoundShaper.VolumeMax; v++)
            {
                double db = Db((double)peaks[v] / peaks[v - 1]);
                steps &= db > 2.8 && db < 3.2;
            }
            Check(steps && peaks[SoundShaper.VolumeMax] > 11000, "each step of the volume is 3 dB, and 10 is the full loudness: " + string.Join(",", peaks));
            shaper = new SoundShaper();
            shaper.Volume = 99;
            Equal(SoundShaper.VolumeMax, shaper.Volume, "a volume past the top is the top");
            shaper.Volume = -5;
            Equal(0, shaper.Volume, "and one below nothing is nothing");
            Equal(SoundShaper.VolumeDefault, new SoundShaper().Volume, "the volume it starts with");

            PlayerChecks();
            ListenChecks();
            SoundSettingsChecks();
        }

        // ------------------------------------------------------------------

        private sealed class PlayerRig
        {
            public readonly ManualClock Clock = new ManualClock { NowMs = 1000000 };
            public readonly FakeSoundDevice Device;
            public readonly SoundPlayer Player;
            public readonly List<string> Said = new List<string>();
            public readonly List<string> Measured = new List<string>();   // what it found the device's count to be, kept apart
            public readonly ToneMaker Tone = new ToneMaker();

            public PlayerRig()
            {
                Device = new FakeSoundDevice(Clock);
                Player = new SoundPlayer(Device, Clock);
                Player.Detail += line => (line.Contains("sound output counts sound as played") ? Measured : Said).Add(line);
                Player.On = true;
            }

            // Time passes, the link's thread looking every 10 ms.
            public void Wait(int ms)
            {
                for (int t = 0; t < ms; t += 10)
                {
                    Clock.NowMs += 10;
                    Player.Tick();
                }
            }

            public void Frame(SoundSource source = SoundSource.Fm)
            {
                Player.Take(Tone.Next(source, 1000.0, 5000.0));
            }

            // Sound as it comes over a quiet link: a frame every 20 ms.
            public void Steady(int frames, SoundSource source = SoundSource.Fm)
            {
                for (int i = 0; i < frames; i++)
                {
                    Frame(source);
                    Wait(20);
                }
            }

            public int WrittenFrames { get { return Device.Writes.Sum(w => w.Value) / SoundFrame.Samples; } }
        }

        private static void PlayerChecks()
        {
            // Off: nothing is opened, nothing played.
            var r = new PlayerRig();
            r.Player.On = false;
            r.Steady(20);
            Check(r.Device.OpenTries == 0 && r.Device.Writes.Count == 0 && !r.Player.Flowing && r.Player.Frames == 0, "switched off, frames are passed over and the sound device is left alone");

            // A steady stretch: a tenth of a second is held back, then every
            // frame is played as it comes and the device never runs dry.
            r = new PlayerRig();
            long start = r.Clock.NowMs;
            r.Steady(100);
            Equal(1, r.Device.Opens, "the sound device is opened once");
            Check(r.Device.Writes.Count > 0 && r.Device.Writes[0].Key - start == 80, "nothing is played until five frames have come: first played after " + ((r.Device.Writes.Count > 0) ? (r.Device.Writes[0].Key - start) : -1) + " ms");
            Equal(100, r.WrittenFrames, "then every frame is played");
            Equal(0, r.Device.RanDry, "the device never ran dry");
            Check(r.Device.MostQueuedMs <= 120, "and never had more than a tenth of a second waiting: " + r.Device.MostQueuedMs + " ms");
            Check(r.Player.Frames == 100 && r.Player.Missing == 0 && r.Player.Shed == 0 && r.Player.Breaks == 0, "the counts: 100 frames, none lost, dropped or broken");
            Check(r.Player.Flowing, "sound is arriving");
            r.Wait(SoundPlayer.FlowingMs + 20);
            Check(!r.Player.Flowing, "and a third of a second after the last frame it is not");
            // What was played is the tone that went in.
            Check(Db(Strength(r.Device.Played, 8000, 4000, 1000.0) / Math.Max(1.0, Strength(r.Device.Played, 8000, 4000, 1700.0))) > 30.0, "what was played is the 1 kHz that came");

            // As a busy PC sees it: three frames at once every 60 ms.
            r = new PlayerRig();
            for (int i = 0; i < 40; i++)
            {
                r.Frame();
                r.Frame();
                r.Frame();
                r.Wait(60);
            }
            Check(r.WrittenFrames == 120 && r.Device.RanDry == 0 && r.Player.Breaks == 0 && r.Player.Shed == 0, "frames that come three at a time are all played, without a break: " + r.WrittenFrames + " played, dry " + r.Device.RanDry + " times");

            // A short sound, less than is held back: played when nothing more has come.
            r = new PlayerRig();
            start = r.Clock.NowMs;
            r.Frame();
            r.Wait(20);
            r.Frame();
            r.Wait(20);
            r.Frame();
            long last = r.Clock.NowMs;
            r.Wait(500);
            Check(r.WrittenFrames == 3 && r.Device.Writes[0].Key - last == SoundPlayer.ShortWaitMs, "three frames and no more: played " + SoundPlayer.ShortWaitMs + " ms after the last: " + ((r.Device.Writes.Count > 0) ? (r.Device.Writes[0].Key - last) : -1));

            // Frames lost on the way: counted by their numbers, and played on.
            r = new PlayerRig();
            r.Steady(20);
            r.Tone.Number += 3;
            r.Steady(20);
            Check(r.Player.Missing == 3 && r.WrittenFrames == 40, "three frames lost on the way are counted, and the rest played: " + r.Player.Missing);
            // The numbers go round at 255.
            r = new PlayerRig();
            r.Tone.Number = 250;
            r.Steady(20);
            Equal(0L, r.Player.Missing, "the numbers going round from 255 to 0 is nothing lost");
            // Lost while the PC was away: the numbers say how many, however long it took.
            r.Wait(1000);
            r.Tone.Number += 12;
            r.Steady(10);
            Equal(12L, r.Player.Missing, "twelve lost in a second's silence are counted too");
            // A new link: its first number says nothing.
            r.Wait(1000);
            r.Player.Forget();
            r.Tone.Number += 100;
            r.Steady(10);
            Equal(12L, r.Player.Missing, "after the link was made anew the first frame's number says nothing");

            // The PC held up for 200 ms in the middle: the device runs dry
            // once, and a tenth of a second is held back again.
            r = new PlayerRig();
            r.Steady(50);
            r.Wait(200);
            int writesBefore = r.Device.Writes.Count;
            long resumed = r.Clock.NowMs;
            r.Steady(50);
            Check(r.Player.Breaks == 1 && r.Device.RanDry == 1, "a hold-up of 200 ms is one break: " + r.Player.Breaks);
            Check(r.Device.Writes[writesBefore].Key - resumed == 80, "after it, sound is held back again before it plays: " + (r.Device.Writes[writesBefore].Key - resumed) + " ms");
            Equal(100, r.WrittenFrames, "and nothing is thrown away");
            // The same with what the radio sent meanwhile arriving at once.
            r = new PlayerRig();
            r.Steady(50);
            r.Wait(200);
            for (int i = 0; i < 10; i++)
            {
                r.Frame();
            }
            r.Steady(50);
            Check(r.Player.Breaks == 1 && r.WrittenFrames == 110 && r.Player.Shed == 0, "and when ten frames come at once after it, all are played: " + r.WrittenFrames);

            // Far more at once than should wait: the late part is dropped,
            // until what waits is back to a tenth of a second.
            r = new PlayerRig();
            r.Steady(50);
            for (int i = 0; i < 40; i++)
            {
                r.Frame();
            }
            Check(r.Device.MostQueuedMs <= SoundPlayer.MostMs + 20, "never more than " + SoundPlayer.MostMs + " ms waits to be played: " + r.Device.MostQueuedMs);
            Check(r.Player.Shed > 0, "what came beyond that was dropped: " + r.Player.Shed);
            r.Steady(100);
            Check(r.Device.QueuedMs <= SoundPlayer.StartMs + 20 && r.Device.QueuedMs > 0, "and the wait is back to a tenth of a second: " + r.Device.QueuedMs + " ms");
            long shed = r.Player.Shed;
            r.Steady(50);
            Check(r.Player.Shed == shed && r.Player.Breaks == 0, "after which every frame is played again");

            // From FM to a DMR call without a pause: the filters start afresh, nothing is lost.
            r = new PlayerRig();
            r.Steady(20, SoundSource.Fm);
            r.Steady(20, SoundSource.Dmr);
            Check(r.WrittenFrames == 40 && r.Player.Missing == 0, "FM and then DMR: all played");

            // No sound device, or one that will not open.
            r = new PlayerRig();
            r.Device.OpenFails = "this PC has no sound device";
            r.Steady(100);
            Equal(1, r.Device.OpenTries, "a device that will not open is not tried for every frame");
            Equal("Sound: the radio's sound cannot be played on this PC: this PC has no sound device.", string.Join("|", r.Said), "and Details says why, once");
            Equal("this PC has no sound device", r.Player.Problem, "the window can say so too");
            r.Steady(200);
            Check(r.Device.OpenTries == 2, "it is tried again five seconds later: " + r.Device.OpenTries);
            r.Device.OpenFails = null;
            r.Steady(300);
            Check(r.Device.Opens == 1 && r.Device.Writes.Count > 0 && r.Player.Problem == null, "and when it opens, the sound plays");
            Check(r.Said.Count == 2 && r.Said[1] == "Sound: this PC's sound device works again.", "and Details says that as well: " + string.Join("|", r.Said));

            // A device that stops taking sound in the middle (headphones unplugged).
            r = new PlayerRig();
            r.Steady(50);
            r.Device.WriteFails = "the sound device has gone";
            r.Steady(100);
            Check(r.Device.Closes == 1 && r.Player.Problem == "the sound device has gone", "a device that stops is let go");
            Check(r.Said.Count == 1 && r.Device.OpenTries == 1, "said once, and not opened again for every frame: " + string.Join("|", r.Said));
            r.Steady(400);
            Check(r.Said.Count == 1, "still said once, however often it fails the same way: " + string.Join("|", r.Said));
            r.Device.WriteFails = null;
            r.Steady(300);
            Check(r.Player.Problem == null && r.Said.Count == 2 && r.Said[1].Contains("works again"), "and it plays again when it can: " + string.Join("|", r.Said));

            // Silence: the device is let go after a minute, and opened again
            // for the next sound. The first line for Details comes sooner.
            r = new PlayerRig();
            r.Steady(50);
            r.Wait(SoundPlayer.ReportAfterMs - 1100);
            Equal(0, r.Said.Count, "four seconds after the first sound: no line yet");
            r.Wait(1200);
            Equal(1, r.Said.Count, "five: the line");
            r.Wait(SoundPlayer.CloseAfterMs - SoundPlayer.ReportAfterMs - 1200);
            Equal(0, r.Device.Closes, "not quite a minute of silence: the device is kept");
            r.Wait(1200);
            Equal(1, r.Device.Closes, "a minute: it is let go");
            r.Steady(50);
            Check(r.Device.Opens == 2 && r.WrittenFrames == 100, "and opened again when sound comes");
            r = new PlayerRig();
            r.Steady(50);
            r.Wait(SoundPlayer.ReportAfterMs + 100);

            // The line in Details: once the first stretch has ended, then
            // once a minute at most.
            Check(r.Said.Count == 1 && r.Said[0].StartsWith("Sound: 1.0 s from the radio (FM), loudest 16% of full scale as it came, turned up 8 dB; no frames lost on the way, no frames dropped as late, no breaks in the playing.", StringComparison.Ordinal),
                  "the line in Details after the first stretch: " + string.Join("|", r.Said));
            r.Steady(50);
            r.Wait(10000);
            Equal(1, r.Said.Count, "the next stretch is not reported at once");
            r.Tone.Number += 2;
            r.Steady(100, SoundSource.Dmr);
            r.Wait(60000);
            Check(r.Said.Count == 2 && r.Said[1].StartsWith("Sound: 3.0 s from the radio (FM and DMR), ", StringComparison.Ordinal) && r.Said[1].Contains("; 2 frames lost on the way, "),
                  "but within the minute, with what came since: " + string.Join("|", r.Said.Skip(1)));
            // Switched off: what was not yet reported is, the device is let go.
            r.Steady(25, SoundSource.Dmr);
            r.Player.On = false;
            Check(r.Said.Count == 3 && r.Said[2].StartsWith("Sound: 0.5 s from the radio (DMR)", StringComparison.Ordinal) && !r.Device.IsOpen, "switched off: the rest is reported and the device let go: " + r.Said[r.Said.Count - 1]);
            int writes = r.Device.Writes.Count;
            r.Steady(20);
            Equal(writes, r.Device.Writes.Count, "and nothing more is played");
            r.Player.On = true;
            r.Steady(20);
            Check(r.Device.Writes.Count > writes, "until it is switched on again");

            // A sound output that takes sound and plays none of it. Without
            // a limit this was silence for good with nothing said: every frame
            // "dropped as late", for ever.
            r = new PlayerRig();
            r.Steady(50);
            r.Device.Stalls = true;
            r.Steady(200);
            Check(r.Player.Problem == "the sound output has stopped playing" && r.Device.Closes == 1, "a sound output that takes sound and plays none is let go: " + (r.Player.Problem ?? "no problem") + ", closed " + r.Device.Closes + " times");
            Equal(1, r.Said.Count(s => s.Contains("cannot be played")), "and Details is told, once");
            r.Device.Stalls = false;
            writes = r.Device.Writes.Count;
            r.Steady(400);
            Check(r.Device.Opens >= 2 && r.Device.Writes.Count > writes + 100 && r.Player.Problem == null, "it is tried again, and when it plays, so does the radio's sound: opened " + r.Device.Opens + " times");
            Equal(1, r.Said.Count(s => s.Contains("works again")), "and Details is told that");

            // One that stalls with the end of a stretch in it is let go all
            // the same once nothing has come for a while.
            r = new PlayerRig();
            r.Steady(50);
            r.Device.Stalls = true;
            r.Steady(5);
            r.Wait(SoundPlayer.CloseAfterMs + 100);
            Check(!r.Device.IsOpen, "a device still holding sound a minute after the last frame is let go");

            int lines;

            // A device that says sound is played before it is, as Windows may:
            // its count reads low, and must not be taken for a device run dry.
            foreach (int early in new[] { 30, 60, 90, 150 })
            {
                r = new PlayerRig();
                r.Device.DoneEarlyMs = early;
                for (int i = 0; i < 2000; i++)
                {
                    r.Frame();
                    r.Frame();
                    r.Frame();
                    r.Wait(60);
                }
                Check(r.Player.Breaks == 0 && r.Device.RanDry == 0 && r.Player.Shed == 0 && r.WrittenFrames == 6000,
                      "a device that says sound is played " + early + " ms before it is: " + r.Player.Breaks + " breaks counted, ran dry " + r.Device.RanDry + " times, " + r.Player.Shed + " dropped");
                Check(r.Device.MostQueuedMs <= SoundPlayer.StartMs + 60, "and no more waits in it than should: " + r.Device.MostQueuedMs + " ms");
                Equal("Sound: this PC's sound output counts sound as played " + ((early < 100) ? early + " ms ahead of the clock; that is allowed for." : "as soon as it has it; the clock is used instead."),
                      string.Join("|", r.Measured), "and Details is told what was found, once");
            }

            // What was found is said for a device that counts truly as well,
            // and for one that is slow to begin; and not again while it stays
            // the same.
            r = new PlayerRig();
            r.Steady(100);
            r.Wait(2000);
            r.Steady(100);
            Equal("Sound: this PC's sound output counts sound as played in step with the clock.", string.Join("|", r.Measured), "a device that counts truly: Details is told so, once");
            r = new PlayerRig();
            r.Device.StartsAfterMs = 200;
            r.Steady(100);
            Equal("Sound: this PC's sound output counts sound as played 120 ms behind the clock.", string.Join("|", r.Measured), "a device that begins late is behind the clock");
            // The smallest difference found counts, not the first or the
            // middle one: here it reads 60 ms ahead at first and 20 behind
            // once it plays.
            r = new PlayerRig();
            r.Device.StartsAfterMs = 200;
            r.Device.DoneEarlyMs = 100;
            r.Steady(100);
            Equal("Sound: this PC's sound output counts sound as played 20 ms behind the clock.", string.Join("|", r.Measured), "of the differences found, the smallest counts");
            // Not from what the device says in the first moment, before it
            // has looked at what it was given.
            r = new PlayerRig();
            r.Device.DoneEarlyMs = 40;
            r.Device.LooksAfterMs = 30;
            for (int i = 0; i < 200; i++)
            {
                r.Frame();
                r.Frame();
                r.Frame();
                r.Wait(60);
            }
            Check(r.Player.Breaks == 0 && r.Measured.Count == 1 && r.Measured[0].Contains("40 ms ahead"), "a device that has not looked at the sound yet is not measured by it: " + string.Join("|", r.Measured));
            // Nothing waiting by the clock and nothing in the count is not
            // "a count that says nothing": seven frames, a pause, and the next
            // five held back just as the time for comparing runs out.
            r = new PlayerRig();
            r.Steady(7);
            r.Wait(480);
            r.Steady(5);
            Equal(0, r.Measured.Count, "an empty device is not taken for one whose count says nothing");
            r.Steady(100);
            Equal("Sound: this PC's sound output counts sound as played in step with the clock.", string.Join("|", r.Measured), "and is measured when there is sound to measure by");
            // Two comparisons are not believed.
            r = new PlayerRig();
            r.Device.DoneEarlyMs = 40;
            r.Steady(8);
            r.Wait(1000);
            r.Steady(8);
            r.Wait(1000);
            r.Steady(5);
            Equal(0, r.Measured.Count, "overs too short to compare in say nothing of it");
            // Short overs are enough to find it.
            r = new PlayerRig();
            r.Device.DoneEarlyMs = 40;
            r.Steady(20);
            r.Wait(1000);
            r.Steady(5);
            Check(r.Measured.Count == 1 && r.Measured[0].Contains("40 ms ahead"), "an over of four tenths of a second is enough to find it: " + string.Join("|", r.Measured));
            // Another device the next time it is opened: found anew, said anew.
            r.Wait(SoundPlayer.CloseAfterMs + 200);
            r.Device.DoneEarlyMs = 150;
            int dryBefore = r.Device.RanDry;
            r.Steady(200);
            Check(r.Player.Breaks == 0 && r.Device.RanDry == dryBefore && r.Measured.Count == 2 && r.Measured[1].Contains("as soon as it has it"),
                  "another device the next time: found anew, with no break: " + r.Player.Breaks + " breaks, " + string.Join("|", r.Measured.Skip(1)));

            // An output on the edge between two findings, one in one stretch
            // and the other in the next: each is said once, not every time it
            // changes. (Before, 79 to 153 lines in 300 overs.)
            r = new PlayerRig();
            for (int n = 0; n < 30; n++)
            {
                r.Device.DoneEarlyMs = (n % 2 == 0) ? 40 : 150;
                r.Steady(100);
                r.Wait(1000);
            }
            Check(r.Measured.Count == 2 && r.Measured[0].Contains("40 ms ahead") && r.Measured[1].Contains("as soon as it has it"), "an output that changes between two findings, thirty times: each said once: " + string.Join("|", r.Measured));
            // Nor every finding of one that changes all the time.
            r = new PlayerRig();
            for (int n = 0; n < 12; n++)
            {
                r.Device.DoneEarlyMs = 22 * (n % 6);
                r.Steady(100);
                r.Wait(1000);
            }
            Check(r.Measured.Count == SoundPlayer.SaidMost + 1, "an output that is found different every time: " + SoundPlayer.SaidMost + " findings said and the one that the clock is used, no more: " + string.Join("|", r.Measured));

            // The sound device's clock and the PC's do not keep the same time.
            // Forty minutes without a pause, on a device that runs a fiftieth
            // of a percent fast: it uses up what waits, in seven minutes or
            // less. Each time is seen and counted, and a tenth of a second is
            // held back again. (Going by the clock, it was never seen: from
            // then on every frame was played into an empty device.)
            foreach (int early in new[] { 0, 40 })
            {
                foreach (bool blocks in new[] { false, true })
                {
                    r = new PlayerRig();
                    r.Device.Forgets = true;
                    r.Device.InBlocks = blocks;
                    r.Device.DoneEarlyMs = early;
                    r.Device.FastPpm = 200.0;
                    r.Steady(120000);
                    Check(r.Player.Breaks >= 3 && r.Player.Breaks <= 16 && r.Device.RanDry <= r.Player.Breaks && r.Player.Shed == 0,
                          "forty minutes on a device 200 millionths fast, counting " + early + " ms early" + (blocks ? " and in blocks" : "") + ": ran dry " + r.Device.RanDry + " times, " + r.Player.Breaks + " breaks counted, " + r.Player.Shed + " dropped");
                }
            }
            // The radio and the sound device both fast of the PC's clock by
            // the same: nothing piles up, and nothing is dropped as late.
            // (Going by the clock, three tenths of a second were, every
            // eighteen minutes.)
            foreach (int early in new[] { 0, 40 })
            {
                r = new PlayerRig();
                r.Device.Forgets = true;
                r.Device.InBlocks = true;
                r.Device.DoneEarlyMs = early;
                r.Device.FastPpm = 300.0;
                for (int i = 0; i < 120000; i++)
                {
                    r.Frame();
                    if (i % 3333 == 3332)
                    {
                        r.Frame(); // one frame more in 3333
                    }
                    r.Wait(20);
                }
                Check(r.Player.Shed == 0 && r.Player.Breaks == 0 && r.Device.RanDry == 0,
                      "forty minutes with the radio and the device (counting " + early + " ms early) both 300 millionths fast: " + r.Player.Shed + " dropped, " + r.Player.Breaks + " breaks, ran dry " + r.Device.RanDry + " times");
            }
            // Both slow, frames three at a time, and a device whose count has
            // nothing in it at the first of each three: the clock carries on
            // from the count, not from where it stood half an hour ago.
            r = new PlayerRig();
            r.Device.Forgets = true;
            r.Device.DoneEarlyMs = 80;
            r.Device.FastPpm = -300.0;
            for (int i = 0; i < 40000; i++)
            {
                r.Frame();
                r.Frame();
                r.Frame();
                r.Wait((i % 1111 == 1110) ? 80 : 60); // one frame less in 3333
            }
            Check(r.Player.Shed == 0 && r.Player.Breaks == 0 && r.Device.RanDry == 0,
                  "forty minutes with the radio and the device both 300 millionths slow, the device counting 80 ms early: " + r.Player.Shed + " dropped, " + r.Player.Breaks + " breaks, ran dry " + r.Device.RanDry + " times");

            // A sound output that takes seconds to begin (Bluetooth): waited
            // for, not let go after two. What came meanwhile is dropped, so
            // that the sound is not seconds late once it plays.
            // Also when it says the first sound is played as soon as it has
            // it, as Windows may, long before any of it is heard. (Taken for
            // playing from that, it was let go after two seconds, every time,
            // and never played.)
            foreach (int[] slow in new[] { new[] { 2500, 0 }, new[] { 4000, 0 }, new[] { 2500, 40 }, new[] { 4000, 90 }, new[] { 8000, 60 } })
            {
                int late = slow[0];
                r = new PlayerRig();
                r.Device.StartsAfterMs = late;
                r.Device.DoneEarlyMs = slow[1];
                r.Steady(late / 20 + 400);
                Check(r.Device.Opens == 1 && r.Device.Closes == 0 && r.Player.Problem == null && !r.Said.Any(line => line.Contains("cannot be played")),
                      "an output that takes " + (late / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s to begin" + ((slow[1] > 0) ? " and says sound is played " + slow[1] + " ms early" : "") + " is waited for: closed " + r.Device.Closes + " times, " + (r.Player.Problem ?? "no problem"));
                // What waits is measured by the device's count, which cannot
                // be compared with the clock while nothing plays: in that
                // first stretch the sound is later by as much as it counts
                // early.
                Check(r.Player.Shed > 50 && r.Device.LeftMs > 0 && r.Device.LeftMs <= SoundPlayer.StartMs + 20 + slow[1] && r.Device.MostQueuedMs <= SoundPlayer.MostMs + 20 + slow[1],
                      "and once it plays, the sound is no later than it should be: " + r.Device.LeftMs + " ms waiting, " + r.Player.Shed + " frames dropped");
            }
            // That an output has played says nothing about the next one
            // opened: played, let go after a quiet minute, and slow to begin
            // the next time.
            r = new PlayerRig();
            r.Steady(50);
            r.Wait(SoundPlayer.CloseAfterMs + 200);
            r.Device.StartsAfterMs = 3000;
            r.Steady(300);
            Check(r.Device.Opens == 2 && r.Device.Closes == 1 && r.Player.Problem == null && r.Device.LeftMs > 0, "an output slow to begin is waited for the second time it is opened as well: closed " + r.Device.Closes + " times, " + (r.Player.Problem ?? "no problem"));
            // One that never begins: let go after ten seconds, and from then
            // on the window is shown the trouble without a break, however often
            // it is opened again. (Cleared by the first frame it took, it was
            // shown a third of the time.)
            r = new PlayerRig();
            r.Device.Stalls = true;
            r.Steady(450);
            Check(r.Device.Closes == 0 && r.Player.Problem == null, "an output that has played nothing after nine seconds is still waited for");
            r.Steady(100);
            Check(r.Device.Closes == 1 && r.Player.Problem == "the sound output does not start to play", "after ten it is let go: " + (r.Player.Problem ?? "no problem"));
            bool cleared = false;
            for (int i = 0; i < 30000; i++)
            {
                r.Frame();
                r.Wait(20);
                cleared |= r.Player.Problem == null;
            }
            Check(!cleared && r.Device.Opens > 10, "and for the ten minutes it stays so, opened " + r.Device.Opens + " times, the window is shown the trouble all the time");
            Equal(1, r.Said.Count(line => line.Contains("cannot be played")), "and Details was told once");

            // A device that fails in two ways, turn about: each is said once,
            // not every time. (715 lines an hour, before.)
            r = new PlayerRig();
            r.Device.FailsAfterWrites = 3;
            r.Device.FailsWith = new[] { "the sound device has gone", "Windows stopped taking the sound (error 5)" };
            r.Steady(180000);
            lines = r.Said.Count(line => line.Contains("cannot be played") || line.Contains("works again"));
            Check(lines == 2 && r.Device.Opens > 500, "a device that fails in two ways turn about, for an hour: " + lines + " lines in Details, opened " + r.Device.Opens + " times");
            // A device that works again, and then fails the same way within
            // the minute, for good: said again once the minute is over, and
            // the minute's line counts what could not be played. (Before, the
            // Details page's last word was "works again", and its lines said
            // nothing was lost.)
            r = new PlayerRig();
            r.Steady(50);
            r.Device.WriteFails = "the sound device has gone";
            r.Steady(100);
            r.Device.WriteFails = null;
            r.Steady(400);
            Check(r.Said.Count(line => line.Contains("works again")) == 1, "a device that failed and works again is said to: " + string.Join("|", r.Said));
            r.Device.FailsAfterWrites = 3;
            r.Steady(30000);
            Equal(2, r.Said.Count(line => line.Contains("cannot be played")), "failing again for good within the minute, it is said again after the minute, and only then");
            Check(r.Said.Any(line => line.StartsWith("Sound: ", StringComparison.Ordinal) && line.Contains(" frames could not be played on this PC.")) && r.Player.Unplayed > 25000,
                  "and the lines for Details count the frames that could not be played: " + r.Player.Unplayed + " in all");
            Check(!r.Said.Any(line => line.Contains("in the playing.") && r.Said.IndexOf(line) > 3), "no line after it says all was played");
            // Every frame that could not be played is counted: here the
            // device takes three of the five held back and fails at the
            // fourth, and the next ten come while it is not tried again.
            r = new PlayerRig();
            r.Device.FailsAfterWrites = 3;
            r.Steady(5);
            r.Wait(200);
            Check(r.WrittenFrames == 3 && r.Player.Unplayed == 2, "a device that fails at the fourth of five frames: 3 played, " + r.Player.Unplayed + " counted as not played (2)");
            r.Steady(10);
            Equal(12L, r.Player.Unplayed, "and the ten that come while it is not tried again are counted too");
            // Listen switched off and on again: what is wrong is said again
            // at once, not a minute later.
            r = new PlayerRig();
            r.Device.OpenFails = "this PC has no sound device";
            r.Steady(50);
            r.Player.On = false;
            r.Player.On = true;
            r.Steady(50);
            Equal(2, r.Said.Count(line => line.Contains("cannot be played")), "switched off and on again, what is wrong is said again");
            // Switched on again with the trouble gone: it starts afresh, and
            // "works again" is not said of a fault from before.
            r.Player.On = false;
            r.Device.OpenFails = null;
            r.Player.On = true;
            r.Steady(100);
            Check(r.Device.Writes.Count > 50 && !r.Said.Any(line => line.Contains("works again")), "switched on again with the trouble gone, nothing is said to be working again: " + string.Join("|", r.Said));

            // A device that takes a little each time it is opened and then no
            // more: Details is not filled with it.
            r = new PlayerRig();
            r.Device.FailsAfterWrites = 3;
            r.Steady(30000);
            lines = r.Said.Count(s => s.Contains("cannot be played") || s.Contains("works again"));
            Check(lines == 1 && r.Device.OpenTries > 50, "a device that fails again after three frames, each time it is opened, for ten minutes: " + lines + " lines in Details, opened " + r.Device.OpenTries + " times");
            // One that works for two seconds at a time: a line when it fails
            // and one when it works, and then not again within the minute.
            r = new PlayerRig();
            r.Device.FailsAfterWrites = 100;
            r.Steady(30000);
            lines = r.Said.Count(s => s.Contains("cannot be played") || s.Contains("works again"));
            Check(lines >= 4 && lines <= 22, "a device that works for two seconds at a time, for ten minutes: " + lines + " lines in Details");

            // A device that was not let go cleanly: said the first time and
            // the tenth, not every time.
            r = new PlayerRig();
            r.Device.CloseNote = "Windows kept 2 of the blocks of sound it was given: a little memory is left to it";
            for (int i = 0; i < 12; i++)
            {
                r.Steady(10);
                r.Wait(SoundPlayer.CloseAfterMs + 200);
            }
            Check(r.Device.Closes == 12 && r.Said.Count(s => s.Contains("Windows kept 2")) == 2 && r.Said.Any(s => s.EndsWith("left to it (10 times so far).", StringComparison.Ordinal)),
                  "a device not let go cleanly twelve times is said the first time and the tenth: " + string.Join("|", r.Said.Where(s => s.Contains("Windows kept"))));

            // A very quiet source: the line says how quiet, not "0%".
            r = new PlayerRig();
            for (int i = 0; i < 50; i++)
            {
                r.Player.Take(r.Tone.Next(SoundSource.Fm, 1000.0, 150.0));
                r.Wait(20);
            }
            r.Wait(SoundPlayer.ReportAfterMs + 100);
            Check(r.Said.Count == 1 && r.Said[0].Contains("loudest 0.5% of full scale"), "a source at half a percent of full scale is reported as that: " + string.Join("|", r.Said));

            // Short overs on FM, each ending in the crash of the squelch
            // closing, several times louder than the voice: the voice of the
            // twelfth is as loud as it should be. (Without forgetting the
            // crashes, 1.2 s overs came out 14 dB down.)
            foreach (int[] over in new[] { new[] { 150, 14 }, new[] { 60, 10 }, new[] { 40, 10 }, new[] { 40, 25 }, new[] { 40, 5 }, new[] { 15, 10 }, new[] { 60, 0 } })
            {
                r = new PlayerRig();
                r.Player.Volume = SoundShaper.VolumeMax;
                r.Player.Soften = false;
                int from = 0, second = 0;
                for (int n = 0; n < 12; n++)
                {
                    r.Wait(600);
                    from = r.Device.Played.Count;
                    second = (n == 1) ? from : second;
                    for (int i = 0; i < over[0]; i++)
                    {
                        r.Player.Take(r.Tone.Next(SoundSource.Fm, 1000.0, 5000.0));
                        r.Wait(20);
                    }
                    for (int i = 0; i < over[1]; i++)
                    {
                        r.Player.Take(r.Tone.Next(SoundSource.Fm, 700.0, 9000.0, 1900.0, 7000.0, 2600.0, 6000.0));
                        r.Wait(20);
                    }
                }
                r.Wait(600);
                int voice = Peak(r.Device.Played, from + 800, over[0] * SoundFrame.Samples - 1600);
                Check(voice > 10500 && voice < 13500, "overs of " + (over[0] * 20) + " ms with " + (over[1] * 20) + " ms of squelch crash after each: the voice of the twelfth is played at " + voice + " (12000 wanted)");
                if (over[0] >= 40)
                {
                    // The crash of the first over may have taken the gain down
                    // while it lasted; the second does not start from there.
                    voice = Peak(r.Device.Played, second + 800, 1600);
                    Check(voice > 10500 && voice < 13500, "and already the second over (" + (over[0] * 20) + " ms, " + (over[1] * 20) + " ms of crash) starts at its loudness: " + voice + " in its first fifth of a second");
                }
                int crash = (over[1] > 0) ? Peak(r.Device.Played, from + over[0] * SoundFrame.Samples, over[1] * SoundFrame.Samples) : 0;
                Check(crash <= SoundShaper.Ceiling + 1, "and its crash is held under the ceiling: " + crash);
            }

            // The volume and Soften reach the sound.
            r = new PlayerRig();
            r.Player.Volume = 0;
            r.Steady(20);
            Check(r.Device.Played.Count > 0 && r.Device.Played.All(s => s == 0), "volume 0 plays silence");
            Check(r.Player.Soften && r.Player.Volume == 0, "the player's settings are the shaper's");
        }

        // ------------------------------------------------------------------

        // A radio that answers as firmware with a given version of the link
        // would, and keeps what it was asked.
        private sealed class ListenRadio
        {
            public readonly FakeRig Rig = new FakeRig();
            public readonly List<string> Asked = new List<string>();
            public readonly List<long> AskedAt = new List<long>();
            public int Version = 6;
            public bool SendsSound;
            public string Refuses;        // what it answers AUDIO with instead of ok
            public bool Deaf;             // it does not answer AUDIO at all
            public bool NoInfoAfter;      // it answers AUDIO and does not say INFO afterwards
            public ScriptPort Port;

            public ListenRadio(int version = 6)
            {
                Version = version;
                Rig.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => Port = new ScriptPort(w, n, (port, data) =>
                {
                    if (data.Length >= 2 && data[0] == (byte)'R' && data[1] == 9)
                    {
                        return Radios.IdentityReply(Radios.Md9600);
                    }
                    if (data.Length < 3 || data[0] != Kiss.Fend || data[1] != Kiss.CommandCompanion)
                    {
                        return null;
                    }
                    string text = Encoding.ASCII.GetString(data, 2, data.Length - 3);
                    if (text.StartsWith("HELLO", StringComparison.Ordinal))
                    {
                        return Kiss.EncodeText(Info());
                    }
                    if (text == "BYE")
                    {
                        SendsSound = false;
                        return null;
                    }
                    Asked.Add(text);
                    AskedAt.Add(Rig.Clock.NowMs);
                    if (text.StartsWith("AUDIO", StringComparison.Ordinal) && !Deaf)
                    {
                        if (Refuses != null)
                        {
                            return Kiss.EncodeText("AUDIO no " + Refuses);
                        }
                        SendsSound = text == "AUDIO on";
                        var answer = new List<byte>(Kiss.EncodeText("AUDIO ok"));
                        if (!NoInfoAfter)
                        {
                            port.Later(Kiss.EncodeText(Info()), 20);
                        }
                        return answer.ToArray();
                    }
                    return null;
                }, Rig.Clock));
            }

            public string Info()
            {
                return "INFO v=" + Version + " fw=1.3 call=KK7TST ssid=0 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1" +
                       ((Version >= 5) ? " sq=10" : "") + ((Version >= 6) ? " au=" + (SendsSound ? "1" : "0") : "") + " name=APRS";
            }

            public void Sound(int number, SoundSource source = SoundSource.Fm, int length = 162)
            {
                var data = new byte[length];
                data[0] = (byte)number;
                data[1] = (byte)source;
                Port.Later(Kiss.Encode(Kiss.CommandSound, data), 0);
            }
        }

        private static void ListenChecks()
        {
            // Wanted before the radio is found: asked as soon as it is.
            var r = new ListenRadio();
            var frames = new List<SoundFrame>();
            r.Rig.Link.SoundReceived += frames.Add;
            r.Rig.Link.Listen(true);
            Check(r.Rig.Link.Listening, "Listen is kept while there is no radio");
            r.Rig.Run(3000);
            Equal(LinkPhase.Connected, r.Rig.Link.State, "connected to firmware with version 6 of the link");
            Check(r.Rig.Link.Radio.KnowsSound && r.Rig.Link.Radio.SendsSound, "INFO says the radio sends its sound: " + r.Rig.Link.Radio.Text);
            Equal("AUDIO on", string.Join(", ", r.Asked), "it was asked once");
            Check(details.Contains("The radio sends what it plays to this PC."), "Details says so");
            r.Rig.Run(30000);
            Equal(1, r.Asked.Count, "and not again while INFO says it does");

            // The frames reach whoever plays them.
            r.Sound(7);
            r.Sound(8, SoundSource.Dmr);
            r.Rig.Run(50);
            Check(frames.Count == 2 && frames[0].Number == 7 && frames[0].Source == SoundSource.Fm && frames[1].Number == 8 && frames[1].Source == SoundSource.Dmr && r.Rig.Link.SoundFrames == 2, "frames of sound are passed on as they come");
            r.Sound(9, (SoundSource)3);
            r.Sound(10, SoundSource.Fm, 100);
            r.Sound(11, (SoundSource)3);
            r.Rig.Run(50);
            Check(frames.Count == 2 && details.Count(d => d.StartsWith("Sound from the radio in a form this program does not know", StringComparison.Ordinal)) == 1, "sound in a form it does not know is not passed on, and said once");
            Equal(LinkPhase.Connected, r.Rig.Link.State, "and the link stays");

            // The radio stops by itself (its session ended, the CPS was used): asked again.
            r.SendsSound = false;
            r.Rig.Run(15000); // the next HELLO's INFO says au=0
            Check(r.Asked.Count == 2 && r.Asked[1] == "AUDIO on" && r.Rig.Link.Radio.SendsSound, "a radio that has stopped sending is asked again: " + string.Join(", ", r.Asked));

            // Switched off.
            r.Rig.Link.Listen(false);
            r.Rig.Run(500);
            Check(r.Asked.Count == 3 && r.Asked[2] == "AUDIO off" && !r.Rig.Link.Radio.SendsSound && !r.Rig.Link.Listening, "Listen off: the radio is told at once: " + string.Join(", ", r.Asked));
            Check(details.Contains("The radio has stopped sending what it plays."), "and Details says so");
            // On and off again quickly: the radio ends as last told.
            r.Asked.Clear();
            r.Rig.Link.Listen(true);
            r.Rig.Run(30);
            r.Rig.Link.Listen(false);
            r.Rig.Run(30);
            r.Rig.Link.Listen(true);
            r.Rig.Run(3000);
            Check(r.SendsSound && r.Rig.Link.Radio.SendsSound && r.Asked.Count <= 3 && r.Asked[r.Asked.Count - 1] == "AUDIO on", "on, off and on again within a tenth of a second ends on: " + string.Join(", ", r.Asked));
            r.Rig.Link.Listen(false);
            r.Rig.Run(30);
            r.Rig.Link.Listen(true);
            r.Rig.Run(30);
            r.Rig.Link.Listen(false);
            r.Rig.Run(3000);
            Check(!r.SendsSound && !r.Rig.Link.Radio.SendsSound, "and off, on and off ends off: " + string.Join(", ", r.Asked));

            // A radio that was left sending (the program was killed) and is not wanted to.
            r = new ListenRadio { SendsSound = true };
            r.Rig.Run(3000);
            Check(r.Asked.Count == 1 && r.Asked[0] == "AUDIO off" && !r.SendsSound, "a radio found sending when nobody listens is told to stop: " + string.Join(", ", r.Asked));

            // The answer came but the INFO after it did not: asked again, not at once.
            r = new ListenRadio { NoInfoAfter = true };
            r.Rig.Link.Listen(true);
            r.Rig.Run(7000);
            bool spaced = true;
            for (int i = 1; i < r.AskedAt.Count; i++)
            {
                spaced &= r.AskedAt[i] - r.AskedAt[i - 1] >= Connection.ListenAskGapMs;
            }
            Check(r.Asked.Count >= 2 && r.Asked.Count <= 4 && spaced, "while INFO still says no, it is asked again, no sooner than two seconds after the last time: " + r.Asked.Count + " times");
            r.Rig.Run(8000); // the next HELLO's INFO says it does
            int soFar = r.Asked.Count;
            r.Rig.Run(8000);
            Equal(soFar, r.Asked.Count, "and no more once INFO says it does");

            // Firmware that refuses.
            r = new ListenRadio { Refuses = "bad request" };
            r.Rig.Link.Listen(true);
            r.Rig.Run(20000);
            Check(r.Asked.Count == 1 && r.Rig.Link.ListenRefusal == "bad request", "a radio that refuses is not asked over and over: " + r.Asked.Count);
            Check(details.Contains("The radio refused AUDIO on: bad request."), "Details has the refusal");
            r.Refuses = null;
            r.Rig.Link.Listen(true);
            r.Rig.Run(1000);
            Check(r.Asked.Count == 2 && r.Rig.Link.ListenRefusal == null && r.Rig.Link.Radio.SendsSound, "asked for again by hand, it is asked again");

            // Firmware that does not answer AUDIO at all.
            r = new ListenRadio { Deaf = true };
            r.Rig.Link.Listen(true);
            r.Rig.Run(8000);
            Check(r.Asked.Count >= 2 && r.Asked.Count <= 3 && r.Asked.All(a => a == "AUDIO on"), "unanswered, AUDIO is asked again as other requests are: " + r.Asked.Count);
            Equal(LinkPhase.Connected, r.Rig.Link.State, "and the link stays up");
            r.Rig.Run(60000);
            int askedSoFar = r.Asked.Count;
            Check(r.Rig.Link.ListenRefusal == "no answer" && askedSoFar <= 3 * Connection.ListenTries, "but not for ever: after " + Connection.ListenTries + " rounds it is given up as a refusal is: asked " + askedSoFar + " times, " + (r.Rig.Link.ListenRefusal ?? "no refusal"));
            r.Rig.Run(120000);
            Equal(askedSoFar, r.Asked.Count, "and not asked again by itself");
            Equal(LinkPhase.Connected, r.Rig.Link.State, "the link still up");
            r.Deaf = false;
            r.Rig.Link.Listen(true);
            r.Rig.Run(3000);
            Check(r.Asked.Count == askedSoFar + 1 && r.Rig.Link.Radio.SendsSound && r.Rig.Link.ListenRefusal == null, "asked for again by hand, a radio that now answers is asked once: " + (r.Asked.Count - askedSoFar));

            // The rounds are counted from the last answer: two unanswered, an
            // answer, and two more are not three.
            r = new ListenRadio { Deaf = true };
            r.Rig.Link.Listen(true);
            r.Rig.Run(24000);
            Check(r.Rig.Link.ListenRefusal == null && r.Asked.Count >= 6, "two rounds unanswered: not given up yet (asked " + r.Asked.Count + " times)");
            r.Deaf = false;
            r.Rig.Run(6000);
            Check(r.Rig.Link.Radio.SendsSound, "then it answers");
            r.SendsSound = false;
            r.Deaf = true;
            r.Rig.Run(26000);
            Check(r.Rig.Link.ListenRefusal == null, "and stops by itself and is deaf again for a round and more: still not given up");
            r.Rig.Run(40000);
            Equal("no answer", r.Rig.Link.ListenRefusal, "three rounds in a row are");

            // Firmware from before the radio's sound: never asked.
            foreach (int version in new[] { 1, 5 })
            {
                r = new ListenRadio(version);
                r.Rig.Link.Listen(true);
                r.Rig.Run(15000);
                Check(r.Rig.Link.State == LinkPhase.Connected && !r.Rig.Link.Radio.KnowsSound && r.Asked.Count == 0, "firmware with version " + version + " of the link is not asked for its sound: " + string.Join(", ", r.Asked));
                Check(r.Rig.Link.Listening, "Listen stays as it was told, for a radio that can");
            }

            // The link lost with AUDIO on its way: nothing is left over, and
            // the radio found again is asked.
            r = new ListenRadio { Deaf = true };
            r.Rig.Link.Listen(true);
            r.Rig.Run(2500);
            r.Rig.World.SetPresent("COM5", false);
            r.Rig.Run(100);
            Equal(LinkPhase.Looking, r.Rig.Link.State, "the cable pulled while AUDIO waits for its answer");
            r.Deaf = false;
            r.Asked.Clear();
            r.Rig.World.SetPresent("COM5", true);
            r.Rig.Run(4000);
            Check(r.Rig.Link.State == LinkPhase.Connected && r.Asked.Count == 1 && r.Rig.Link.Radio.SendsSound, "the radio found again is asked once: " + string.Join(", ", r.Asked));

            // RadioStatus on its own.
            RadioStatus s = RadioStatus.Parse("INFO v=6 fw=1.3 call=KK7TST ssid=9 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1 sq=10 au=1 name=A B");
            Check(s != null && s.KnowsSound && s.SendsSound && s.Sound == 1 && s.ChannelName == "A B", "INFO with au=1");
            s = RadioStatus.Parse("INFO v=6 fw=1.3 call=KK7TST ssid=9 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1 sq=10 au=0 name=APRS");
            Check(s != null && s.KnowsSound && !s.SendsSound && s.Sound == 0, "INFO with au=0");
            s = RadioStatus.Parse("INFO v=5 fw=1.2 call=KK7TST ssid=9 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1 sq=10 name=APRS");
            Check(s != null && !s.KnowsSound && !s.SendsSound && s.Sound == -1, "INFO from version 5 says nothing of sound");
        }

        private static void SoundSettingsChecks()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Settings fresh = Settings.Load(dir);
                Check(!fresh.Listen && fresh.Volume == SoundShaper.VolumeDefault && fresh.SoftenFm, "a new setup does not listen, at volume 8, with Soften on");
                fresh.Listen = true;
                fresh.Volume = 3;
                fresh.SoftenFm = false;
                fresh.Save(dir);
                Settings back = Settings.Load(dir);
                Check(back.Listen && back.Volume == 3 && !back.SoftenFm, "Listen, the volume and Soften are saved and read back");
                Check(!fresh.DownloadMp3 && !back.DownloadMp3, "Download offers WAV first on a new setup");
                back.DownloadMp3 = true;
                back.Save(dir);
                Check(Settings.Load(dir).DownloadMp3, "the MP3 choice for Download is saved and read back");

                // Brought up to 32000 a second for the MP3 encoder: four times as
                // many samples, the old ones kept, a 1 kHz tone as loud as before.
                var tone = new short[800];
                for (int i = 0; i < tone.Length; i++)
                {
                    tone[i] = (short)Math.Round(10000 * Math.Sin(2 * Math.PI * 1000 * i / 8000.0));
                }
                short[] up = OpenGD77Companion.Core.Wav.FourTimes(tone);
                Equal(3200, up.Length, "four times as many samples");
                int worst = 0, peak = 0;
                for (int i = 40; i < 760; i++)
                {
                    worst = Math.Max(worst, Math.Abs(up[i * 4] - tone[i]));
                }
                for (int i = 160; i < 3040; i++)
                {
                    peak = Math.Max(peak, Math.Abs((int)up[i]));
                }
                Check(worst < 400, "the old samples are where they were (off by at most " + worst + ")");
                Check(peak > 9600 && peak < 10400, "a 1 kHz tone is as loud at 32000 a second (peak " + peak + ")");
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, Settings.FileName), "Volume=77\nVolume=-1\nVolume=loud\n");
                Equal(3, Settings.Load(dir).Volume, "a volume that is no volume is not taken");
            }
            finally
            {
                if (System.IO.Directory.Exists(dir))
                {
                    System.IO.Directory.Delete(dir, true);
                }
            }
        }

        // ------------------------------------------------------------------
        // With the firmware (section 11)

        private static void SoundConversation(SimRig r)
        {
            var frames = new List<SoundFrame>();
            Action<SoundFrame> keep = frames.Add;
            r.Link.SoundReceived += keep;
            Func<RadioStatus> radio = () => r.Link.Radio;

            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && radio() != null, 30000), "connected for the sound tests");
            r.Sim.Set("mode=FM");
            r.Run(500);
            Check(radio().KnowsSound && !radio().SendsSound, "the firmware says it can send its sound, and that it does not yet: " + radio().Text);

            // Nobody listens: the radio hears a tone, the PC gets none of it.
            r.Sim.Set("reading=1");
            r.Sim.Tone(false, 1000, 500, 8000);
            r.Run(300);
            Equal(0, frames.Count, "frames of sound while nobody listens");

            // Listen.
            r.Link.Listen(true);
            Check(r.RunUntil(() => radio().SendsSound, 1000), "Listen: the radio says it sends its sound: " + radio().Text);
            Check(details.Contains("The radio sends what it plays to this PC."), "Details says so");

            // An FM tone, one second: fifty frames, numbered one after the
            // other, and the tone that was on the air.
            r.Sim.Tone(false, 1000, 1000, 8000);
            r.Run(300);
            Check(frames.Count >= 49 && frames.Count <= 51, "a second of FM sound is fifty frames: " + frames.Count);
            Check(frames.All(f => f.Source == SoundSource.Fm), "all marked FM");
            Check(Enumerable.Range(1, Math.Max(0, frames.Count - 1)).All(i => frames[i].Number == ((frames[i - 1].Number + 1) & 0xFF)), "numbered one after the other");
            var pcm = new List<short>();
            foreach (SoundFrame f in frames)
            {
                for (int i = 0; i < SoundFrame.Samples; i++)
                {
                    pcm.Add(MuLaw.Decode(f.Data[SoundFrame.HeaderSize + i]));
                }
            }
            if (pcm.Count >= 6400)
            {
                double tone = Strength(pcm, 1600, 4000, 1000.0);
                Check(tone > 7000 && tone < 9000, "the firmware's bytes, decoded here, are the tone at the strength it had: " + tone.ToString("0"));
                Check(Db(tone / Math.Max(1.0, Strength(pcm, 1600, 4000, 1700.0))) > 35.0, "and nothing else");
            }
            else
            {
                Check(false, "not enough sound to look at");
            }

            // The same through the player: played whole, nothing lost.
            var clock = new ManualClock { NowMs = 5000 };
            var device = new FakeSoundDevice(clock);
            var player = new SoundPlayer(device, clock) { On = true, Volume = SoundShaper.VolumeMax, Soften = false };
            foreach (SoundFrame f in frames)
            {
                player.Take(f);
                clock.NowMs += 20;
                player.Tick();
            }
            Check(player.Missing == 0 && device.Played.Count == frames.Count * SoundFrame.Samples, "the player plays every frame of it");
            if (device.Played.Count >= 8000)
            {
                int peak = Peak(device.Played, 4000, 4000);
                Check(peak > 11000 && peak < 13000 && Db(Strength(device.Played, 4000, 4000, 1000.0) / Math.Max(1.0, Strength(device.Played, 4000, 4000, 1700.0))) > 30.0, "levelled, and still the tone: " + peak);
            }

            // A DMR call.
            frames.Clear();
            r.Sim.Set("mode=DMR");
            Check(r.RunUntil(() => radio().ModeText == "DMR", 3000), "on a DMR channel");
            r.Sim.Tone(true, 700, 1000, 6000);
            r.Run(300);
            Check(frames.Count >= 49 && frames.Count <= 51 && frames.All(f => f.Source == SoundSource.Dmr), "a second of a DMR call is fifty frames, marked DMR: " + frames.Count);
            pcm.Clear();
            foreach (SoundFrame f in frames)
            {
                for (int i = 0; i < SoundFrame.Samples; i++)
                {
                    pcm.Add(MuLaw.Decode(f.Data[SoundFrame.HeaderSize + i]));
                }
            }
            Check(pcm.Count >= 6400 && Math.Abs(Strength(pcm, 1600, 4000, 700.0) - 6000) < 600, "and the call's sound: " + ((pcm.Count >= 6400) ? Strength(pcm, 1600, 4000, 700.0).ToString("0") : "none"));
            r.Sim.Set("mode=FM");
            Check(r.RunUntil(() => radio().ModeText == "FMW", 3000), "back on FM");

            // Everything else goes on beside the sound: a packet, the meter,
            // a change of squelch.
            frames.Clear();
            r.Heard.Clear();
            r.Sim.Air("W7ABC-9>APRS:>while listening");
            Check(r.RunUntil(() => r.Heard.Count == 1, 3000), "a packet heard while listening comes to the PC");
            Check(frames.Count > 20, "with the sound of it, as the speaker has it: " + frames.Count + " frames");
            Check(r.Link.Squelch(9) && r.RunUntil(() => radio().Squelch == 9, 3000) && radio().SendsSound, "the squelch is set while listening, and the sound stays on: " + radio().Text);
            r.Link.Squelch(10);
            r.Run(1000);

            // Two minutes of listening with nothing heard: still on, the link up.
            r.Run(120000);
            Check(r.Link.State == LinkPhase.Connected && radio().SendsSound, "listening is kept up over two quiet minutes: " + radio()?.Text);
            Equal(1, details.Count(d => d == "The radio sends what it plays to this PC."), "without asking the radio again");

            // Listen off.
            frames.Clear();
            r.Link.Listen(false);
            Check(r.RunUntil(() => !radio().SendsSound, 1000), "Listen off: the radio says it has stopped: " + radio().Text);
            r.Sim.Tone(false, 1000, 500, 8000);
            r.Run(300);
            Equal(0, frames.Count, "and frames of sound after that");

            // The cable out and in again while listening: the radio found
            // again is sending, or is asked to.
            r.Link.Listen(true);
            Check(r.RunUntil(() => radio().SendsSound, 1000), "listening again");
            string port = r.Link.PortName;
            r.World.SetPresent(port, false);
            r.Run(100);
            Equal(LinkPhase.Looking, r.Link.State, "the cable pulled while listening");
            r.World.SetPresent(port, true);
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && radio() != null && radio().SendsSound, 6000), "found again, and it sends its sound: " + radio()?.Text);
            frames.Clear();
            r.Sim.Tone(false, 1000, 400, 8000);
            r.Run(300);
            Check(frames.Count >= 19, "which comes: " + frames.Count + " frames");

            r.Link.Listen(false);
            Check(r.RunUntil(() => !radio().SendsSound, 1000), "and off for the tests that follow");
            r.Link.SoundReceived -= keep;
        }
    }
}
