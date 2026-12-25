// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// Decode Channel: the kinds of sound told apart (core/SoundSniffer.cs), the
// weather alerts (core/SameAlert.cs), and what the session makes of it and
// asks of the radio (core/Decode.cs). The signals are made here: DMR's four
// levels with its shaping, through receivers with more or less of a low end.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class DecodeTests
    {
        // Four levels, 4,800 steps a second, root-raised-cosine 0.2, as an FM
        // receiver gives it. ruin: a low cut in Hz (0 none); soft: the treble
        // turned down as FM voice has it; noise as a share of the signal.
        public static short[] FourLevel(int ms, double lowCut, bool soft, double noise, bool bursts, int seed, double steps = 4800, double alpha = 0.2)
        {
            const int over = 6;                      // 48,000 samples a second
            const double rate = 8000.0 * over;
            var r = new Random(seed);
            int count = (int)(ms * rate / 1000);
            double per = rate / steps;
            var y = new double[count];
            int symbols = (int)(count / per) + 12;
            int half = (int)(per * 5);
            for (int k = 0; k < symbols; k++)
            {
                double level = (r.Next(4) * 2 - 3) / 3.0;
                int centre = (int)Math.Round(k * per);
                for (int t = -half; t <= half; t++)
                {
                    int i = centre + t;
                    if (i >= 0 && i < count)
                    {
                        y[i] += level * Rrc((i - k * per) / per, alpha);
                    }
                }
            }
            // A direct station sends 30 ms and is silent for 30: the receiver hears noise then.
            for (int i = 0; i < count; i++)
            {
                double hiss = (r.NextDouble() + r.NextDouble() + r.NextDouble() - 1.5) * 1.2;
                bool off = bursts && ((int)(i / (rate * 0.03)) & 1) == 1;
                y[i] = off ? hiss * 1.5 : y[i] + hiss * noise * 2;
            }
            return Receiver(y, over, lowCut, soft, 9000);
        }

        private static double Rrc(double t, double a)
        {
            if (Math.Abs(t) < 1e-9)
            {
                return 1 - a + 4 * a / Math.PI;
            }
            if (Math.Abs(Math.Abs(4 * a * t) - 1) < 1e-6)
            {
                return a / Math.Sqrt(2) * ((1 + 2 / Math.PI) * Math.Sin(Math.PI / (4 * a)) + (1 - 2 / Math.PI) * Math.Cos(Math.PI / (4 * a)));
            }
            return (Math.Sin(Math.PI * t * (1 - a)) + 4 * a * t * Math.Cos(Math.PI * t * (1 + a))) / (Math.PI * t * (1 - 16 * a * a * t * t));
        }

        // The receiver's filters, then 8,000 samples a second.
        private static short[] Receiver(double[] y, int over, double lowCut, bool soft, double loud)
        {
            double rate = 8000.0 * over;
            const int taps = 121;
            var h = new double[taps];
            double sum = 0;
            for (int i = 0; i < taps; i++)
            {
                double t = i - (taps - 1) / 2.0;
                h[i] = ((t == 0) ? 2 * 3100.0 / rate : Math.Sin(2 * Math.PI * 3100.0 * t / rate) / (Math.PI * t)) * (0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (taps - 1)));
                sum += h[i];
            }
            var o = new double[y.Length / over];
            double most = 1e-9;
            double low = 0, treble = 0;
            for (int i = 0; i < o.Length; i++)
            {
                double v = 0;
                for (int k = 0; k < taps; k++)
                {
                    int j = i * over - k;
                    if (j >= 0)
                    {
                        v += h[k] / sum * y[j];
                    }
                }
                if (lowCut > 0)
                {
                    low += (v - low) * (1 - Math.Exp(-2 * Math.PI * lowCut / 8000));
                    v -= low;
                }
                if (soft)
                {
                    treble += (v - treble) * (1 - Math.Exp(-2 * Math.PI * 212.0 / 8000));
                    v = treble;
                }
                o[i] = v;
                most = Math.Max(most, Math.Abs(v));
            }
            var s = new short[o.Length];
            for (int i = 0; i < s.Length; i++)
            {
                s[i] = MuLaw.Decode(MuLaw.Encode((int)(o[i] / most * loud)));
            }
            return s;
        }

        public static short[] Hiss(int ms, bool soft, int seed)
        {
            var r = new Random(seed);
            var y = new double[ms * 48];
            double last = 0;
            for (int i = 0; i < y.Length; i++)
            {
                double w = r.NextDouble() + r.NextDouble() + r.NextDouble() - 1.5;
                y[i] = w - last;          // an FM receiver's noise rises with the pitch
                last = w;
            }
            return Receiver(y, 6, 0, soft, 9000);
        }

        // Two tones, bits given: packet's 1200 and 2200, an alert's 2083 and 1562.
        public static short[] TwoTone(IList<bool> bits, double baud, double one, double zero, double noise, int seed)
        {
            var r = new Random(seed);
            var s = new short[(int)(bits.Count * 8000.0 / baud)];
            double phase = 0;
            for (int i = 0; i < s.Length; i++)
            {
                phase += 2 * Math.PI * (bits[Math.Min(bits.Count - 1, (int)(i * baud / 8000.0))] ? one : zero) / 8000.0;
                double hiss = (r.NextDouble() + r.NextDouble() + r.NextDouble() - 1.5) * noise * 2;
                s[i] = MuLaw.Decode(MuLaw.Encode((int)(8000 * (Math.Sin(phase) + hiss) / (1 + noise))));
            }
            return s;
        }

        public static List<bool> SameBits(string text, int ruin, int seed)
        {
            var r = new Random(seed);
            var bytes = new List<byte>();
            for (int i = 0; i < 16; i++)
            {
                bytes.Add(0xAB);
            }
            bytes.AddRange(Encoding.ASCII.GetBytes(text));
            for (int i = 0; i < ruin; i++)
            {
                int k = 20 + r.Next(bytes.Count - 24);
                bytes[k] = (byte)(bytes[k] ^ (1 << r.Next(5)));
            }
            var bits = new List<bool>();
            foreach (byte b in bytes)
            {
                for (int i = 0; i < 8; i++)
                {
                    bits.Add(((b >> i) & 1) != 0);
                }
            }
            return bits;
        }

        public static short[] Raw(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            var s = new short[b.Length / 2];
            Buffer.BlockCopy(b, 0, s, 0, s.Length * 2);
            for (int i = 0; i < s.Length; i++)
            {
                s[i] = MuLaw.Decode(MuLaw.Encode(s[i]));
            }
            return s;
        }

        // What the sniffer says, 100 ms at a time.
        public static string Trace(short[] s, out double most)
        {
            var sniff = new SoundSniffer();
            var t = new StringBuilder();
            most = 0;
            for (int i = 0; i + 160 <= s.Length; i += 160)
            {
                sniff.Feed(s, i, 160);
                if ((i / 160) % 5 == 4)
                {
                    t.Append(sniff.Kind.ToString()[(sniff.Kind == SoundKind.Digital) ? 1 : 0]);   // N V D i T S
                    most = Math.Max(most, sniff.Ratio);
                }
            }
            return t.ToString();
        }

        private static string Tones(short[] s)
        {
            var sniff = new SoundSniffer();
            var all = new List<double>();
            var ripple = new List<double>();
            for (int i = 0; i + 800 <= s.Length; i += 800)
            {
                sniff.Feed(s, i, 800);
                all.Add(sniff.OnTones);
                ripple.Add(sniff.Ripple);
            }
            ripple.Sort();
            all.Sort();
            return " tones " + all[0].ToString("0.00") + " " + all[all.Count / 2].ToString("0.00") + " " + all[all.Count - 1].ToString("0.00") + " ripple " + ripple[0].ToString("0.00") + " " + ripple[ripple.Count / 2].ToString("0.00") + " " + ripple[ripple.Count - 1].ToString("0.00");
        }

        // dotnet run -c Release -- sniff [file.raw ...]: the figures, to set the limits by.
        public static void Show(string[] files)
        {
            double most;
            foreach (double low in new[] { 0.0, 100, 300, 600 })
            {
                foreach (bool soft in new[] { false, true })
                {
                    foreach (double noise in new[] { 0.05, 0.3, 0.7 })
                    {
                        foreach (bool bursts in new[] { false, true })
                        {
                            string t = Trace(FourLevel(3000, low, soft, noise, bursts, 7), out most);
                            Console.WriteLine("DMR low cut " + low + (soft ? " soft" : "     ") + " noise " + noise + (bursts ? " bursts " : "        ") + t + " " + most.ToString("0.0"));
                        }
                    }
                }
            }
            Console.WriteLine("DMR   " + Tones(FourLevel(3000, 0, false, 0.1, false, 3)) + Tones(FourLevel(3000, 300, true, 0.3, false, 3)));
            Console.WriteLine("noise " + Tones(Hiss(6000, false, 1)) + Tones(Hiss(6000, true, 1)));
            for (int seed = 1; seed <= 3; seed++)
            {
                Console.WriteLine("noise      " + Trace(Hiss(6000, false, seed), out most) + " " + most.ToString("0.0"));
                Console.WriteLine("noise soft " + Trace(Hiss(6000, true, seed), out most) + " " + most.ToString("0.0"));
            }
            var r = new Random(5);
            var bits = new List<bool>();
            for (int i = 0; i < 2400; i++)
            {
                bits.Add(r.Next(2) == 0);
            }
            foreach (double noise in new[] { 0.05, 0.2, 0.5 })
            {
                Console.WriteLine("packet " + noise + Tones(TwoTone(bits, 1200, 1200, 2200, noise, 1)) + " alert" + Tones(TwoTone(bits, SameDecoder.Baud, SameDecoder.OneHz, SameDecoder.ZeroHz, noise, 1)));
            }
            Console.WriteLine("packet     " + Trace(TwoTone(bits, 1200, 1200, 2200, 0.1, 1), out most) + " " + most.ToString("0.0"));
            Console.WriteLine("packet n   " + Trace(TwoTone(bits, 1200, 1200, 2200, 0.5, 1), out most) + " " + most.ToString("0.0"));
            Console.WriteLine("alert      " + Trace(TwoTone(SameBits("ZCZC-WXR-TOR-004013-004021+0045-3591830-KPSR/NWS-", 0, 1), SameDecoder.Baud, SameDecoder.OneHz, SameDecoder.ZeroHz, 0.2, 1), out most) + " " + most.ToString("0.0"));
            foreach (string f in files)
            {
                Console.WriteLine(Path.GetFileName(f) + Tones(Raw(f)) + " " + Trace(Raw(f), out most) + " " + most.ToString("0.0"));
            }
        }

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, what);
        }

        private static SoundFrame Frame(short[] s, int offset, ref int number, SoundSource source)
        {
            var d = new byte[SoundFrame.HeaderSize + SoundFrame.Samples];
            d[0] = (byte)(number++);
            d[1] = (byte)source;
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                d[SoundFrame.HeaderSize + i] = MuLaw.Encode(s[offset + i]);
            }
            return SoundFrame.Parse(d);
        }

        // A radio of a few lines, for the session: DECODE, its half second
        // looks, STAT every 100 ms, and FM's sound only while it is on FM.
        private sealed class Rig
        {
            public readonly ManualClock Clock = new ManualClock();
            public readonly DecodeSession Session;
            public readonly List<string> Asked = new List<string>();
            public readonly List<DecodeItem> Items = new List<DecodeItem>();
            public int Played, Number;
            public bool DmrOnAir, SquelchShut;
            public string Refuse;
            public int Dbm = -120;
            public string Channel = "FM";
            private int mode;                    // 0 off, 1 FM, 2 DMR
            private long lookEnds = -1, heardAt = -1;

            public Rig()
            {
                Session = new DecodeSession(Clock, (what, look) =>
                {
                    string text = what + (look > 0 ? " " + look : "");
                    Asked.Add(text);
                    waiting = what;
                    waitingLook = look;
                    return true;
                }, f => Played++);
                Session.Decoded += i => Items.Add(i);
            }

            private string waiting;
            private int waitingLook;

            public void Run(int ms, short[] sound = null)
            {
                int at = 0;
                for (int n = 0; n < ms / 20; n++)
                {
                    Clock.NowMs += 20;
                    if (waiting != null)
                    {
                        string w = waiting;
                        waiting = null;
                        if (Refuse == null)
                        {
                            mode = (w == "off") ? 0 : (w == "on") ? ((Channel == "DMR") ? 2 : 1) : (w == "dmr") ? 2 : 1;
                            lookEnds = (w == "dmr" && waitingLook > 0) ? Clock.NowMs + waitingLook : -1;
                        }
                        Session.OnAnswer(w, Refuse ?? "ok");
                    }
                    bool heard = mode == 2 && DmrOnAir;
                    if (heard)
                    {
                        lookEnds = -1;
                        heardAt = Clock.NowMs;
                    }
                    if (lookEnds >= 0 && Clock.NowMs >= lookEnds)
                    {
                        mode = 1;
                        lookEnds = -1;
                    }
                    if (n % 5 == 0)
                    {
                        int dec = (mode < 2) ? mode : (heardAt >= 0 && Clock.NowMs - heardAt < 1000) ? 3 : 2;
                        Session.OnMeter(RadioMeter.Parse("STAT rx=" + ((sound != null && mode < 2 && !SquelchShut) ? 1 : 0) + " tx=0 s=" + Dbm + " pw=5000 scan=0 dec=" + dec));
                    }
                    Session.OnRadio(RadioStatus.Parse("INFO v=29 fw=x call=N0CALL ssid=0 path= freq=146520000 mode=" + ((mode == 0) ? Channel : (mode == 1) ? "FM" : "DMR") + " heard=0 good=0 lost=0 zone=0 ch=1 name=A"));
                    if (sound != null && at + SoundFrame.Samples <= sound.Length)
                    {
                        if (mode < 2 && !SquelchShut)
                        {
                            Session.OnSound(Frame(sound, at, ref Number, SoundSource.Fm));
                        }
                        at += SoundFrame.Samples;
                    }
                    Session.Tick(true);
                }
            }

            public string All { get { return string.Join(", ", Asked) + " | " + string.Join(", ", Items.ConvertAll(i => i.Kind.ToString() + (i.Earlier ? " earlier" : ""))); } }
        }

        private static short[] Join(params short[][] parts)
        {
            var all = new List<short>();
            foreach (short[] p in parts)
            {
                all.AddRange(p);
                while (all.Count % SoundFrame.Samples != 0)
                {
                    all.Add(0);
                }
            }
            return all.ToArray();
        }

        // Speech enough for the sniffer: a buzz of a few harmonics, by syllables.
        public static short[] Speech(int ms, int seed)
        {
            var r = new Random(seed);
            var s = new short[ms * 8];
            double phase = 0, loud = 0, want = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (i % 960 == 0)
                {
                    want = (r.Next(3) == 0) ? 0.03 : 0.3 + 0.7 * r.NextDouble();
                }
                loud += (want - loud) * 0.004;
                phase += 2 * Math.PI * (125 + 20 * Math.Sin(i / 3000.0)) / 8000;
                double v = 0;
                for (int k = 1; k < 20; k++)
                {
                    v += Math.Sin(k * phase) / (1 + Math.Abs(k * 125 - 700) / 300.0);
                }
                s[i] = (short)(loud * v * 3500);
            }
            return s;
        }

        public static void Run()
        {
            double most;
            // The kinds of sound.
            foreach (double low in new[] { 0.0, 300, 600 })
            {
                foreach (bool soft in new[] { false, true })
                {
                    string t = Trace(FourLevel(1500, low, soft, 0.3, false, 11), out most);
                    Check(t.IndexOf('i') >= 0 && t.IndexOf('i') <= 3 && t.EndsWith("iiii", StringComparison.Ordinal), "DMR through a receiver with a low cut of " + low + (soft ? ", softened" : "") + " is digital in 0.4 s: " + t);
                    t = Trace(FourLevel(3000, low, soft, 0.1, true, 11), out most);
                    Check(t.IndexOf('i') >= 0 && t.IndexOf('i') <= 6, "and a handheld's, half of it noise, in 0.7 s: " + t);
                }
            }
            for (int seed = 1; seed <= 4; seed++)
            {
                string t = Trace(Hiss(15000, seed % 2 == 0, seed), out most);
                Check(!t.Contains("i") && !t.Contains("D") && t.EndsWith("S", StringComparison.Ordinal), "15 s of noise is steady and nothing else: " + t);
                t = Trace(Speech(10000, seed), out most);
                Check(!t.Contains("i") && !t.Contains("D") && t.Contains("VVVVVVVV"), "speech is voice: " + t);
            }
            var r = new Random(2);
            var bits = new List<bool>();
            for (int i = 0; i < 1800; i++)
            {
                bits.Add(r.Next(2) == 0);
            }
            short[] packet = TwoTone(bits, 1200, 1200, 2200, 0.2, 3);
            string p = Trace(packet, out most);
            Check(p.IndexOf('D') >= 0 && p.IndexOf('D') <= 3 && !p.Contains("i"), "packet is data: " + p);

            // Weather alerts.
            const string message = "ZCZC-WXR-TOR-004013-004021+0045-3591830-KPSR/NWS-";
            Equal("2:" + message, Alerts(message, 0.2, 0, 3), "an alert, given once, as soon as two of its bursts agree");
            Equal("2:" + message, Alerts(message, 0.6, 0, 3), "with as much noise as that");
            Equal("3:" + message, Alerts(message, 0.2, 1, 3), "each burst with a character of its own wrong: made from the three");
            Equal("1:" + message, Alerts(message, 0.2, 0, 1), "one burst alone is given, as heard once");
            Equal("", Alerts("ZCZC-WXR-TOR-0040", 0.2, 0, 3), "one cut short is not");
            SameAlert a = SameAlert.Parse(message, new DateTime(2026, 12, 25, 19, 0, 0, DateTimeKind.Utc));
            Check(a != null && a.EventName == "Tornado Warning" && a.AreasText == "Maricopa County, Arizona; Pinal County, Arizona" && a.Minutes == 45 &&
                  a.IssuedUtc == new DateTime(2026, 12, 25, 18, 30, 0, DateTimeKind.Utc) && a.From == "KPSR/NWS", "and in words: " + a?.EventName + ", " + a?.AreasText + ", " + a?.IssuedUtc.ToString("u"));
            Equal("Northwest Harris County, Texas", SameAlert.AreaName("148201"), "a part of a county");
            Equal("Arizona", SameAlert.AreaName("004000"), "a state");
            Equal("Area 057535", SameAlert.AreaName("057535"), "a marine area by its number");
            a = SameAlert.Parse("ZCZC-WXR-XYW-004013+0100-3652330-KPSR/NWS-", new DateTime(2027, 1, 1, 0, 5, 0, DateTimeKind.Utc));
            Check(a != null && a.IssuedUtc == new DateTime(2026, 12, 31, 23, 30, 0, DateTimeKind.Utc) && a.EventName == "Warning (XYW)", "one from last year, of a kind made since: " + a?.IssuedUtc.ToString("u") + " " + a?.EventName);

            Sessions(packet, message);
        }

        private static string Alerts(string message, double noise, int ruin, int copies)
        {
            var got = new List<string>();
            var d = new SameDecoder();
            d.Heard += (text, agreed) => got.Add(agreed + ":" + text);
            for (int i = 0; i < copies; i++)
            {
                short[] s = Join(Hiss(300, true, i + 1), TwoTone(SameBits(message, ruin, i * 7 + 3), SameDecoder.Baud, SameDecoder.OneHz, SameDecoder.ZeroHz, noise, i + 1), new short[8000]);
                d.Feed(s, 0, s.Length);
            }
            d.Feed(new short[48000], 0, 48000);
            return string.Join(" ", got.ToArray());
        }

        private static void Sessions(short[] packet, string message)
        {
            short[] dmr = FourLevel(4000, 0, false, 0.1, false, 21);

            // FM channel: speech is played, and DMR is not looked for.
            var g = new Rig();
            g.Run(3000);
            g.Session.Start();
            g.Run(500);
            Check(g.All == "on | " && g.Session.State().Status == DecodeStatus.Listening, "opened, listening, and nothing tried without a signal: " + g.All);
            g.Dbm = -90;
            g.Run(6000, Speech(6000, 3));
            Check(g.All == "on | " && g.Played > 285 && g.Session.State().Now == DecodeKind.Voice, "speech is played whole and called voice: " + g.All + " " + g.Played + " of 300, " + g.Session.State().Now);

            // DMR on it: found within a second, its buzz never played.
            g.Dbm = -120;
            g.Run(2000);
            g.Played = 0;
            g.Dbm = -85;
            g.DmrOnAir = true;
            g.Run(1000, dmr);
            Check(g.All == "on, dmr 500 | " && g.Session.State().Dmr && g.Session.State().Now == DecodeKind.Dmr, "DMR is found within a second: " + g.All + " " + g.Session.State().Status);
            Check(g.Played == 0, "and its buzz is not played: " + g.Played);
            int none = g.Number;
            g.Session.OnSound(Frame(new short[160], 0, ref none, SoundSource.Dmr));
            Check(g.Played == 1, "its voice is");
            g.Session.Muted = true;
            g.Session.OnSound(Frame(new short[160], 0, ref none, SoundSource.Dmr));
            Check(g.Played == 1, "and not with Mute on");
            g.Session.Muted = false;
            g.DmrOnAir = false;
            g.Dbm = -120;
            g.Run(10000);
            Check(g.All == "on, dmr 500 | " && g.Session.State().Status == DecodeStatus.Listening, "it waits on DMR for the answer: " + g.All);
            g.Run(22000);
            Check(g.All == "on, dmr 500, fm | ", "and is back on FM half a minute after the last: " + g.All);
            g.Session.Stop();
            Check(g.Asked[g.Asked.Count - 1] == "off", "closed: the radio is put back");

            // Something digital that is not DMR: two looks, said once, the buzz not played.
            g = new Rig();
            g.Run(2000);
            g.Session.Start();
            g.Run(200);
            g.Dbm = -85;
            g.Run(12000, FourLevel(12000, 0, false, 0.1, false, 5));
            Check(g.All == "on, dmr 500, dmr 900 | Digital" && g.Played == 0 && g.Session.State().BuzzMuted, "digital and not DMR: two looks, said once, not played: " + g.All + " played " + g.Played);
            g.Dbm = -120;
            g.Run(2000);
            g.Dbm = -85;
            g.DmrOnAir = true;
            g.Run(1500, dmr);
            Check(g.All == "on, dmr 500, dmr 900, dmr 500 | Digital" && g.Session.State().Dmr, "the next signal is looked at afresh: " + g.All);

            // Packet: not played, no look while it lasts.
            g = new Rig();
            g.Run(2000);
            g.Session.Start();
            g.Run(200);
            g.Dbm = -90;
            g.Run(1500, packet);
            Check(g.All == "on | " && g.Played == 0, "packet is not played and is left to the radio: " + g.All + " " + g.Played);

            // A signal with the squelch shut: a handheld's DMR. One look.
            g = new Rig { SquelchShut = true };
            g.Run(3000);
            g.Session.Start();
            g.Run(200);
            g.Dbm = -95;
            g.Run(5000);
            Check(g.All == "on, dmr 500 | ", "a signal with the squelch shut has one look: " + g.All);
            g.Dbm = -120;
            g.Run(3000);
            g.Dbm = -95;
            g.DmrOnAir = true;
            g.Run(1500);
            Check(g.All == "on, dmr 500, dmr 500 | " && g.Session.State().Dmr, "and the next too, where DMR is found: " + g.All);

            // Noise from a squelch always open: one look, and no more.
            g = new Rig();
            g.Session.Start();
            g.Run(30000, Hiss(30000, false, 9));
            Check(g.All == "on, dmr 500 | " && g.Played > 1300, "a squelch always open: one look in half a minute: " + g.All + " " + g.Played);

            // A DMR channel, and FM on it.
            g = new Rig { Channel = "DMR" };
            g.Run(3000);
            g.Session.Start();
            g.Run(2000);
            Check(g.All == "on | " && g.Session.State().Dmr, "a DMR channel is listened to on DMR: " + g.All);
            g.Dbm = -85;
            g.Run(4000, Speech(4000, 8));
            Check(g.All == "on, fm | " && g.Played > 80, "FM on it is heard after a moment: " + g.All + " " + g.Played);
            g.Dbm = -120;
            g.Run(4000);
            Check(g.All == "on, fm, dmr | " && g.Session.State().Dmr, "and then it is DMR again: " + g.All);

            // Opened after the transmission.
            g = new Rig();
            g.Dbm = -90;
            var bursts = new List<short[]>();
            for (int i = 0; i < 3; i++)
            {
                bursts.Add(TwoTone(SameBits(message, 0, 1), SameDecoder.Baud, SameDecoder.OneHz, SameDecoder.ZeroHz, 0.2, i + 1));
                bursts.Add(new short[8000]);
            }
            short[] all = Join(bursts.ToArray());
            g.Run(all.Length / 8, all);
            g.Session.OnItem(new DecodeItem { Kind = DecodeKind.Dtmf, WhenUtc = DateTime.UtcNow.AddSeconds(-5) });
            g.Dbm = -120;
            g.Run(20000);
            g.Session.Start();
            g.Run(1000);
            Check(g.Items.Count == 2 && g.Items[0].Kind == DecodeKind.Dtmf && g.Items[1].Kind == DecodeKind.Alert && g.Items.TrueForAll(i => i.Earlier) && g.Items[1].Alert.Heard >= 2,
                  "opened 20 s after an alert, and it is there: " + g.All);
            g = new Rig();
            g.Dbm = -85;
            g.Run(4000, dmr);
            g.Dbm = -120;
            g.Run(5000);
            g.Session.Start();
            g.Run(1000);
            Check(g.All == "on | Digital earlier", "a digital signal that has gone is named: " + g.All);

            // It cannot begin yet, and the radio ends it.
            g = new Rig { Refuse = "menu open" };
            g.Session.Start();
            g.Run(3500);
            Check(g.Asked.Count >= 3 && g.Asked.Count <= 4 && g.Session.State().Status == DecodeStatus.Opening && g.Session.State().Why == "menu open", "a menu open on the radio: asked again each second: " + g.All);
            g.Refuse = null;
            g.Run(1500);
            Check(g.Session.State().Status == DecodeStatus.Listening && g.Session.State().Why == null, "and begun when it can be");
            g.Session.OnEnded("radio");
            int asked = g.Asked.Count;
            g.Run(3000);
            Check(g.Session.State().Status == DecodeStatus.Stopped && g.Asked.Count == asked, "a key pressed at the radio ends it, and nothing more is asked");
            g.Session.Start();
            g.Run(500);
            Check(g.Session.State().Status == DecodeStatus.Listening, "until it is started again");
        }

        private static void Equal(string expected, string got, string what)
        {
            Check(expected == got, what + ": " + got);
        }
    }

    public static partial class Program
    {
        // The session and the firmware's own DECODE, through radiosim.
        private static void DecodeConversation(SimRig r)
        {
            var finished = new List<string>();
            var ended = new List<string>();
            Action<string, string> note = (what, result) => finished.Add(what + " " + result);
            var session = new DecodeSession(new SimClock(r.Sim), (what, look) => r.Link.Decode(what, look), f => { });
            Action<string> end = why =>
            {
                ended.Add(why);
                session.OnEnded(why);
            };
            Action<RadioMeter> meter = m => session.OnMeter(m);
            r.Link.DecodeFinished += note;
            r.Link.DecodeFinished += session.OnAnswer;
            r.Link.DecodeEnded += end;
            r.Link.MeterChanged += meter;
            Action before = r.EachStep;
            r.EachStep = () =>
            {
                before?.Invoke();
                session.OnRadio(r.Link.Radio);
                session.Tick(r.Link.State == LinkPhase.Connected && r.Link.Radio != null);
            };
            Func<string> all = () => string.Join(", ", finished);
            Func<DecodeRadio> state = () => (r.Link.Meter != null) ? r.Link.Meter.Decode : DecodeRadio.Off;
            try
            {
                r.Sim.Set("busy=0");
                r.Sim.Set("mode=FM");
                r.Sim.Set("rssi=-120");
                r.Link.Select(0, 1);
                Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Link.Radio != null && r.Link.Radio.Channel == 1, 30000), "on a channel for Decode Channel: " + r.Link.Radio?.Text);
                Check(r.Link.Radio.KnowsDecode, "the firmware has Decode Channel: " + r.Link.Radio.Text);
                long hz = r.Link.Radio.FrequencyHz;
                r.Run(3000);

                session.Start();
                Check(r.RunUntil(() => session.State().Status == DecodeStatus.Listening && state() == DecodeRadio.Fm, 3000), "opened, listening on FM: " + all() + ", " + state());
                r.Run(3000);
                Check(all() == "on ok", "and nothing tried without a signal: " + all());

                // A packet of ours waits until the radio is back.
                int sent = r.Finished.Count;
                Check(r.Link.Send(new Ax25Frame(Ax25Address.Parse("APRS"), Ax25Address.Parse("N0CALL-5"), new List<Ax25Address>(), Encoding.ASCII.GetBytes(">test")), false), "a packet is taken");
                r.Run(3000);
                Check(r.Finished.Count == sent && r.Link.Waiting == 1, "and is kept meanwhile");

                r.Sim.Set("rssi=-80");
                Check(r.RunUntil(() => finished.Count == 2, 2500) && finished[1] == "dmr ok", "a signal with the squelch shut: a look at DMR: " + all());
                Check(r.RunUntil(() => session.State().Status == DecodeStatus.CheckingDmr, 500), "said as such: " + session.State().Status);
                Check(r.RunUntil(() => state() == DecodeRadio.Fm && session.State().Status != DecodeStatus.CheckingDmr, 1500), "none there: back on FM by itself: " + state());
                r.Sim.Set("rssi=-120");
                r.Run(3000);
                r.Sim.Set("dmr=1");
                r.Sim.Set("rssi=-80");
                Check(r.RunUntil(() => state() == DecodeRadio.DmrHeard, 2500), "a DMR station: found: " + state() + ", " + all());
                r.Run(3000);
                Check(state() == DecodeRadio.DmrHeard && session.State().Now == DecodeKind.Dmr && r.Link.Radio.Mode == "DMR" && r.Link.Radio.FrequencyHz == hz, "and stayed on: " + r.Link.Radio.Text);

                // Closed: the channel as it was, then the packet.
                r.Sim.Set("dmr=0");
                r.Sim.Set("rssi=-120");
                session.Stop();
                Check(r.RunUntil(() => state() == DecodeRadio.Off && r.Link.Radio.Mode.StartsWith("FM", StringComparison.Ordinal) && r.Link.Radio.Channel == 1, 3000), "closed: the radio is back on its channel: " + r.Link.Radio.Text);
                Check(r.RunUntil(() => r.Finished.Count == sent + 1, 40000), "and the packet that waited goes out");
                Equal(0, ended.Count, "nothing said of an end that was asked for");

                // Keep: closed, and the channel picked straight after.
                session.Start();
                Check(r.RunUntil(() => session.State().Status == DecodeStatus.Listening, 5000), "opened again: " + session.State().Status + " " + session.State().Why);
                session.Stop();
                Check(r.Link.TuneDmr(hz, 0, 2, 7, 3104), "Keep asks for the VFO on DMR");
                Check(r.RunUntil(() => r.Link.Radio.Mode == "DMR" && r.Link.Radio.Zone == -1 && r.Link.Radio.ColourCode == 7, 5000), "and the radio is there: " + r.Link.Radio.Text);
                r.Link.Select(0, 1);
                Check(r.RunUntil(() => r.Link.Radio.Channel == 1 && r.Link.Radio.Zone == 0, 5000), "back on the channel: " + r.Link.Radio.Text);

                // A key at the radio.
                session.Start();
                Check(r.RunUntil(() => session.State().Status == DecodeStatus.Listening, 5000), "opened a third time: " + session.State().Status + " " + session.State().Why);
                r.Sim.Set("touch=1");
                r.Sim.Set("touch=0");
                Check(r.RunUntil(() => ended.Count == 1, 3000) && ended[0] == "radio" && session.State().Status == DecodeStatus.Stopped, "a key at the radio ends it: " + string.Join(", ", ended));
                session.Stop();
                r.Run(500);
            }
            finally
            {
                session.Stop();
                r.Link.DecodeFinished -= note;
                r.Link.DecodeFinished -= session.OnAnswer;
                r.Link.DecodeEnded -= end;
                r.Link.MeterChanged -= meter;
                r.EachStep = before;
                r.Sim.Set("dmr=0");
                r.Sim.Set("rssi=-120");
                r.Run(500);
            }
        }
    }
}
