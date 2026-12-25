// OpenGD77 Companion preview. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// A radio that is not there: one serial port named as the OpenGD77 driver
// names it, which answers the way the firmware's link does
// (docs/development.md, section 4) - the radio-information read,
// HELLO with INFO, the zones and channels, SELECT, TX for a packet handed
// over, STAT for its lights and signal meter, and AUDIO with frames of a
// tone while somebody is said to be talking - and "hears" whatever
// packets the preview tells it to. Nothing here is
// the firmware's own code: the tests (companion/test) are what check the
// program against that. This only gives the window something to show.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Preview
{
    internal enum Pretend
    {
        Working,       // an MD-9600 with the link
        Unplugged,     // no port at all
        OldFirmware,   // an MD-9600 whose firmware has no link
    }

    internal sealed class PretendChannel
    {
        public int Number;
        public string Name;
        public long Rx, Tx;
        public bool Fm = true, Aprs, RxOnly, Skip;
        public bool Narrow;        // 12.5 kHz: FMN on the radio's screen
        public string TxTone = "0", RxTone = "0";   // as the link says them
        public string Power = "radio";                // as the link says it: Master, milliwatts, +W-
    }

    internal sealed class PretendRadio : IPortSystem, IRadioPort
    {
        public const string Call = "KD7YCX";
        public string OwnCall = Call;                            // what the radio is set up with, changed by CALLSIGN (link 26)
        public int OwnDmrId = 3186234;                          // and by DMRID; 0: none
        public int Ssid = 7;
        public bool DcOn;                                       // starts when its DC supply comes back (link 16)
        public bool Latch;                                      // the PTT latch (link 19)
        public int TimeOut = 300;                               // the radio's own time-out timer, in seconds (link 19)

        private readonly object gate = new object();
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private readonly List<byte> inbox = new List<byte>();
        private readonly List<KeyValuePair<long, byte[]>> later = new List<KeyValuePair<long, byte[]>>();
        private readonly KissReader reader = new KissReader();
        private readonly List<string> zones = new List<string>();
        private readonly List<List<PretendChannel>> channelsOf = new List<List<PretendChannel>>();
        private int zone, channel;
        private long heard = 1284, good = 1251;
        private bool open;
        private bool squelchOpen, keyed;
        private int signal = Floor;
        private readonly Random hiss = new Random(11);
        private int scan;                                       // 0 no scan, 1 moving through the zone, 2 stopped on a channel
        private long scanStepAt;
        private readonly HashSet<int> nuisance = new HashSet<int>();
        private const int ScanStepMs = 250;                     // the firmware says where its scan is four times a second
        private string modeNow;                                 // FM, FMN or DMR set from the PC on the channel the radio is on; null: the channel's own
        private int squelch = 10;                               // of the channel the radio is on: 1 to 21
        private long vfoHz;                                     // the VFO's frequency while the radio is on it; 0: on a channel
        private long vfoTx;                                     // where it transmits: vfoHz for simplex
        private string vfoTxTone = "0", vfoRxTone = "0";
        private bool toneScan;                                  // the VFO's scan for a tone: vfoRxTone the one tried

        public const int Floor = -119;                          // what its meter reads with nobody on the frequency

        public Pretend State = Pretend.Working;
        private bool reversed;                                  // reverse repeater is on (INPUT, link version 18)
        private bool talkaround;                                // talkaround is on (TALKAROUND, link version 25)
        private bool scanDown;                                  // the scan goes downwards (SCAN down)
        public int LinkVersion = 8;                             // 6: firmware that does not take the PC's sound for PTT; 5: nor sends its sound that does not send its sound; 4: nor sets its channel for the PC; 3: nor scans for it; 2: from before the lights and the meter
        public bool Talking;                                    // somebody is on the frequency: a radio asked for its sound sends it
        private float[] heardSound;
        public float[] Heard                                    // what is heard while Talking, from its start (an SSTV picture); null: a 600 Hz tone
        {
            get { return heardSound; }
            set { heardSound = value; soundSample = 0; }
        }
        private bool sound;                                     // AUDIO on has been asked
        private long soundSentMs;                               // the sound sent so far, as time on the radio's clock
        private int soundNumber;
        private long soundSample;
        public string SignalOn;                                 // the name of a channel with somebody on it: a scan stops there
        public int PowerMilliwatts = 25000;
        public int Temperature = 312;                           // tenths of a degree Celsius (link 20)
        public bool MenuOpen;                                   // SELECT is refused: "menu open"
        public int WatchChannel;                                // Channel Watch's channel (link 13), 0: none
        public bool WatchOn;
        public int WatchScan;                                   // its tone scans wanted: 1 output, 2 input
        public int MyDmrId = 3186234;                           // the radio's own DMR ID, said in INFO on DMR (link 14)
        public readonly HashSet<string> Answering = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // stations that acknowledge a message

        public PretendRadio()
        {
            int n = 0;
            // The repeaters on 70 cm are 12.5 kHz wide, as most are; the rest 25.
            Func<string, double, double, PretendChannel> fm = (name, rx, offset) =>
                new PretendChannel { Number = ++n, Name = name, Rx = (long)Math.Round(rx * 1e6), Tx = (long)Math.Round((rx + offset) * 1e6), Narrow = rx > 400 && offset != 0, TxTone = (offset != 0) ? "1000" : "0" };
            Func<string, double, double, PretendChannel> dmr = (name, rx, offset) =>
            {
                PretendChannel c = fm(name, rx, offset);
                c.Fm = false;
                return c;
            };

            PretendChannel aprs = fm("APRS", 144.390, 0);
            aprs.Aprs = true;
            PretendChannel weather = fm("NOAA Weather", 162.550, 0);
            weather.RxOnly = true;
            weather.Skip = true;
            var allFm = new List<PretendChannel>
            {
                aprs, fm("Simplex 2M", 146.520, 0), fm("White Tanks 2M", 146.940, -0.6), fm("Shaw Butte", 442.800, 5),
                fm("E Mesa 70cm", 448.275, -5), fm("E Mesa 2 70cm", 447.650, -5), fm("Bank 1 2M", 146.820, -0.6),
                fm("Carefree", 448.825, -5), fm("Crown King", 449.175, -5), fm("Mingus MT", 448.500, -5),
                fm("Casa Grand", 448.025, -5), fm("Signal Peak", 447.725, -5), fm("MT Lemon 2M", 146.880, -0.6),
                fm("Globe", 448.475, -5), fm("Payson", 446.300, -5), fm("Sunflower", 145.350, -0.6),
                fm("Mount Ord 70cm N", 444.500, 5), fm("Pinal Peak", 448.475, -5), weather,
            };
            allFm[6].Skip = allFm[11].Skip = true; // Bank 1 2M and Signal Peak: left out of the scan
            allFm[3].RxTone = "1000";               // Shaw Butte: tone squelch too
            allFm[7].TxTone = "D023";               // Carefree: DCS
            allFm[2].Power = allFm[8].Power = "40000"; // White Tanks 2M and Crown King: 40 W of their own
            allFm[3].Power = "5000";                // Shaw Butte: 5 W
            allFm[1].Power = "500";                 // Simplex 2M: 500 mW
            var phoenixDmr = new List<PretendChannel> { dmr("AZ Statewide", 449.625, -5), dmr("Local 9", 449.625, -5), dmr("TAC 310", 445.300, -5) };
            var mesaDmr = new List<PretendChannel> { dmr("Mesa TG 3104", 440.725, 5), dmr("Mesa Local", 440.725, 5) };
            var gmrs = new List<PretendChannel> { fm("GMRS 15", 462.550, 0), fm("GMRS 20 Rpt", 462.675, 5) };
            var frs = new List<PretendChannel> { fm("FRS 1", 462.5625, 0), fm("FRS 3", 462.6125, 0), fm("FRS 7", 462.7125, 0) };
            var prescott = new List<PretendChannel> { allFm[9], fm("Prescott 2M", 146.880, -0.6), fm("Mt Union", 145.290, -0.6) };

            Add("Phoenix FM", allFm.GetRange(0, 8));
            Add("Phoenix DMR", phoenixDmr);
            Add("GMRS Phoenix", gmrs);
            Add("All FM", allFm);
            Add("Mesa DMR", mesaDmr);
            Add("Prescott FM", prescott);
            Add("Prescott DMR", new List<PretendChannel>());
            Add("FRS", frs);
            var everything = new List<PretendChannel>(allFm);
            everything.AddRange(phoenixDmr);
            everything.AddRange(mesaDmr);
            everything.AddRange(gmrs);
            everything.AddRange(frs);
            Add("All Channels", everything);

            zone = 3;
            channel = allFm[0].Number;
        }

        private void Add(string name, List<PretendChannel> list)
        {
            zones.Add(name);
            channelsOf.Add(list);
        }

        // ------------------------------------------------------------------
        // The PC's ports

        public IList<SerialPortEntry> ListPorts()
        {
            var list = new List<SerialPortEntry> { new SerialPortEntry("COM1", "Communications Port (COM1)") };
            if (State != Pretend.Unplugged)
            {
                list.Add(new SerialPortEntry("COM7", "OpenGD77 (COM7)"));
            }
            return list;
        }

        public IRadioPort Open(string portName)
        {
            lock (gate)
            {
                if (portName != "COM7" || State == Pretend.Unplugged)
                {
                    throw new FileNotFoundException("The port '" + portName + "' does not exist.");
                }
                open = true;
                sound = false;
                inbox.Clear();
                later.Clear();
                reader.Reset();
                return this;
            }
        }

        public string PortName { get { return "COM7"; } }

        public void Dispose()
        {
            lock (gate)
            {
                open = false;
            }
        }

        // ------------------------------------------------------------------
        // The port

        public void Write(byte[] data)
        {
            lock (gate)
            {
                Check();
                if (data.Length >= 2 && data[0] == (byte)'R' && data[1] == 9)
                {
                    inbox.AddRange(Identity());
                    return;
                }
                if (data.Length >= 2 && (data[0] == (byte)'C' || data[0] == (byte)'X') && data[1] <= 6)
                {
                    // A sector takes as long as it would with a list a thousand times the preview's.
                    later.Add(new KeyValuePair<long, byte[]>(watch.ElapsedMilliseconds + ((data[0] == (byte)'X' && data[1] == 3) ? 2000 : 0),
                                                             (data[0] == (byte)'C') ? new[] { (byte)'-' } : new[] { data[0], data[1] }));
                    return;
                }
                if (State == Pretend.OldFirmware)
                {
                    inbox.Add((byte)'-'); // what firmware without the link says to anything it does not know
                    return;
                }
                var frames = new List<KissFrame>();
                reader.Push(data, data.Length, frames, null);
                foreach (KissFrame f in frames)
                {
                    if (f.IsCompanionMessage)
                    {
                        Asked(f.Text);
                    }
                    else if (f.IsPacket)
                    {
                        Transmit(f.Data);
                    }
                    else if (f.IsDmrSend && LinkVersion >= 15)
                    {
                        TransmitDmr(f.Data);
                    }
                }
            }
        }

        // The names list being written: it answers, and keeps nothing.
        public int Read(byte[] buffer, int waitMs)
        {
            for (int waited = 0; ; waited += 2)
            {
                int n = Read(buffer);
                if (n > 0 || waited >= waitMs)
                {
                    return n;
                }
                System.Threading.Thread.Sleep(2);
            }
        }

        public int Read(byte[] buffer)
        {
            lock (gate)
            {
                Check();
                long now = watch.ElapsedMilliseconds;
                StepScan(now);
                StepSound(now);
                StepSweep(now);
                for (int i = 0; i < later.Count; i++)
                {
                    if (later[i].Key <= now)
                    {
                        inbox.AddRange(later[i].Value);
                        later.RemoveAt(i);
                        i--;
                    }
                }
                int n = Math.Min(buffer.Length, inbox.Count);
                inbox.CopyTo(0, buffer, 0, n);
                inbox.RemoveRange(0, n);
                return n;
            }
        }

        private void Check()
        {
            if (!open || State == Pretend.Unplugged)
            {
                throw new IOException("The device does not recognize the command.");
            }
        }

        // A frame of sound for every 20 ms that somebody talks while the PC
        // listens: a tone, as the firmware would send it (KISS command 7).
        private void StepSound(long now)
        {
            if (!sound || !Talking || LinkVersion < 6)
            {
                soundSentMs = now;
                return;
            }
            soundSentMs = Math.Max(soundSentMs, now - 200);
            bool dmr = ModeNow == "DMR";
            while (soundSentMs + SoundFrame.Ms <= now)
            {
                soundSentMs += SoundFrame.Ms;
                var data = new byte[SoundFrame.HeaderSize + SoundFrame.Samples];
                data[0] = (byte)soundNumber++;
                data[1] = (byte)(dmr ? SoundSource.Dmr : SoundSource.Fm);
                for (int i = 0; i < SoundFrame.Samples; i++, soundSample++)
                {
                    double v = (heardSound != null) ? ((soundSample < heardSound.Length) ? heardSound[soundSample] * 12000.0 : 0)
                                               : 6000.0 * Math.Sin(2.0 * Math.PI * 600.0 * soundSample / SoundFrame.Rate);
                    data[SoundFrame.HeaderSize + i] = MuLaw.Encode((int)v);
                }
                inbox.AddRange(Kiss.Encode(Kiss.CommandSound, data));
            }
        }

        // ------------------------------------------------------------------
        // The band scan (link version 12): a reading for every step of the
        // range, each after its wait, in frames as the firmware sends them
        // (KISS command 9). What it "hears": every FM channel it has, on the
        // air some of the time, over a floor with a little hiss.

        private bool sweepOn;
        private int sweepId, sweepLooks, sweepAt, sweepPass, sweepWait;
        private long sweepLo, sweepStep, sweepSteppedAt, sweepRead;
        private double sweepOwed;
        private readonly Random sweepHiss = new Random(5);
        public int SweepSpeed = 1;                              // the preview: this many times faster than the wait asked for
        public const int SweepFloor = -122;

        // The radio ends its band scan by itself: "key", "packet" and so on.
        public void EndSweep(string why)
        {
            lock (gate)
            {
                if (sweepOn)
                {
                    sweepOn = false;
                    Say("SWEEP end " + why);
                }
            }
        }

        // A channel is on the air for some stretches of the scan's time and
        // not for others, each in its own rhythm.
        private bool OnAir(PretendChannel c, long ms)
        {
            if (c.Aprs)
            {
                return (ms / 900) % 7 == 2 || (ms / 900) % 11 == 6;   // packets: short and often
            }
            long stretch = 9000 + (c.Number * 37 % 5) * 3500;
            long turn = ms / stretch + c.Number * 3;
            return (turn * 2654435761L >> 7) % 5 < 2;
        }

        private int SweepDbm(long hz, long ms)
        {
            double mw = Math.Pow(10.0, (SweepFloor + sweepHiss.NextDouble() * 3.0) / 10.0);
            foreach (PretendChannel c in channelsOf[channelsOf.Count - 1])
            {
                long off = Math.Abs(c.Rx - hz);
                if (!c.Fm || off > 20000 || !OnAir(c, ms))
                {
                    continue;
                }
                int strength = -58 - (c.Number * 29 % 47) + (int)((ms / 700 + c.Number) % 3);
                // Through the 25 kHz filter: all of it within 7.5 kHz, little of it a channel away.
                mw += Math.Pow(10.0, (strength - ((off <= 7500) ? 0 : (off <= 12500) ? 22 : 45)) / 10.0);
            }
            return (int)Math.Round(10.0 * Math.Log10(mw));
        }

        private void StepSweep(long now)
        {
            if (!sweepOn || LinkVersion < 12 || now < sweepSteppedAt)
            {
                if (!sweepOn)
                {
                    sweepSteppedAt = now;
                }
                return;
            }
            sweepOwed += (now - sweepSteppedAt) * (double)SweepSpeed / sweepWait;
            sweepSteppedAt = now;
            int due = (int)Math.Min(4000, Math.Floor(sweepOwed));
            sweepOwed -= due;
            while (due > 0)
            {
                int n = Math.Min(due, 240);
                var data = new byte[SweepFrame.HeaderSize + n];
                data[0] = (byte)sweepId;
                data[1] = (byte)sweepPass;
                data[2] = (byte)(sweepAt >> 8);
                data[3] = (byte)sweepAt;
                for (int i = 0; i < n; i++)
                {
                    int dbm = SweepDbm(sweepLo + sweepAt * sweepStep, sweepRead++ * sweepWait);
                    data[SweepFrame.HeaderSize + i] = (byte)Math.Max(1, Math.Min(255, dbm + SweepFrame.LevelOffset));
                    if (++sweepAt >= sweepLooks)
                    {
                        sweepAt = 0;
                        sweepPass = (sweepPass + 1) & 0xFF;
                    }
                }
                inbox.AddRange(Kiss.Encode(Kiss.CommandSweep, data));
                due -= n;
            }
        }

        private static byte[] Fixed(string text, int size)
        {
            byte[] b = new byte[size];
            byte[] t = Encoding.ASCII.GetBytes(text);
            Array.Copy(t, b, Math.Min(size, t.Length));
            return b;
        }

        // The answer to the radio-information read: R, 0, 46, then 46 bytes.
        private static byte[] Identity()
        {
            var b = new List<byte> { (byte)'R', 0, 46 };
            b.AddRange(BitConverter.GetBytes((uint)3));
            b.AddRange(BitConverter.GetBytes((uint)5)); // an MD-9600
            b.AddRange(Fixed("22a23f+", 16));
            b.AddRange(Fixed("20261205215700", 16));
            b.AddRange(BitConverter.GetBytes((uint)0x00EF4018));
            b.AddRange(BitConverter.GetBytes((ushort)0));
            return b.ToArray();
        }

        private void Say(string text, int afterMs = 0)
        {
            byte[] frame = Kiss.EncodeText(text);
            if (afterMs <= 0)
            {
                inbox.AddRange(frame);
            }
            else
            {
                later.Add(new KeyValuePair<long, byte[]>(watch.ElapsedMilliseconds + afterMs, frame));
            }
        }

        private PretendChannel Current
        {
            get
            {
                PretendChannel c = channelsOf[zone].Find(x => x.Number == channel);
                return c ?? channelsOf[zone][0];
            }
        }

        // FM, FMN or DMR: what the radio is set to now, on its channel or its VFO.
        private string ModeNow
        {
            get
            {
                PretendChannel c = Current;
                return modeNow ?? (!c.Fm ? "DMR" : c.Narrow ? "FMN" : "FM");
            }
        }

        private int slot = 1;   // the DMR time slot
        private int colour = 1;        // the DMR colour code
        private int talkGroup = 3104;  // the talk group it calls on DMR (link 24): a channel come to starts on 3104

        private string Info()
        {
            PretendChannel c = Current;
            bool vfo = vfoHz > 0;
            string mode = ModeNow;
            string said = (mode == "DMR") ? "DMR" : (LinkVersion < 4) ? "FM" : (mode == "FMN") ? "FM bw=12.5" : "FM bw=25";
            return "INFO v=" + LinkVersion.ToString(CultureInfo.InvariantCulture) + " fw=" + ((LinkVersion >= 6) ? "1.3" : "1.2") + " call=" + OwnCall + " ssid=" + Ssid.ToString(CultureInfo.InvariantCulture) +
                   " path=WIDE1-1,WIDE2-1 freq=" + (vfo ? vfoHz : c.Rx).ToString(CultureInfo.InvariantCulture) + " mode=" + said +
                   " heard=" + heard.ToString(CultureInfo.InvariantCulture) + " good=" + good.ToString(CultureInfo.InvariantCulture) + " lost=0" +
                   " zone=" + (vfo ? -1 : zone).ToString(CultureInfo.InvariantCulture) + " ch=" + (vfo ? 0 : c.Number).ToString(CultureInfo.InvariantCulture) +
                   ((LinkVersion >= 8 && mode == "DMR") ? " ts=" + slot.ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 8 && !vfo) ? " num=" + (channelsOf[zone].IndexOf(c) + 1).ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 5 && mode != "DMR") ? " sq=" + squelch.ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 6) ? " au=" + (sound ? "1" : "0") : "") +
                   ((LinkVersion >= 16 && DcOn) ? " dcon=1" : "") +
                   ((LinkVersion >= 26) ? " dmrid=" + OwnDmrId.ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 19) ? " tot=" + TimeOut.ToString(CultureInfo.InvariantCulture) + (Latch ? " latch=1" : "") : "") +
                   ((LinkVersion >= 11 && (vfo ? vfoTx : c.Tx) != (vfo ? vfoHz : c.Rx)) ? " tx=" + (vfo ? vfoTx : c.Tx).ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 11 && mode != "DMR" && (vfo ? vfoRxTone : c.RxTone) != "0") ? " rxtone=" + (vfo ? vfoRxTone : c.RxTone) : "") +
                   ((LinkVersion >= 11 && mode != "DMR" && (vfo ? vfoTxTone : c.TxTone) != "0") ? " txtone=" + (vfo ? vfoTxTone : c.TxTone) : "") +
                   ((LinkVersion >= 18 && reversed) ? " rev=1" : "") +
                   ((LinkVersion >= 25 && talkaround && (vfo ? vfoTx : c.Tx) != (vfo ? vfoHz : c.Rx)) ? " ta=1" : "") +
                   ((LinkVersion >= 11 && vfo && toneScan) ? " tscan=1" : "") +
                   ((LinkVersion >= 14 && mode == "DMR") ? " cc=" + colour.ToString(CultureInfo.InvariantCulture) + " myid=" + MyDmrId.ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 24 && mode == "DMR") ? " tg=" + talkGroup.ToString(CultureInfo.InvariantCulture) : "") +
                   ((LinkVersion >= 13 && WatchChannel != 0) ? " watch=" + WatchChannel.ToString(CultureInfo.InvariantCulture) + " watchon=" + (WatchOn ? "1" : "0") + ((WatchScan != 0) ? " watchscan=" + WatchScan.ToString(CultureInfo.InvariantCulture) : "") : "") +
                   " lat=33.448400 lon=-112.074000 name=" + (vfo ? "VFO A" : c.Name);
        }

        // The radio has gone to a channel: what was set on the one before, or
        // on the VFO, is left behind.
        private void OnChannel()
        {
            modeNow = null;
            squelch = 10;
            vfoHz = 0;
            colour = 1;
            talkGroup = 3104;
        }

        // "FM bw=12.5": the width goes with the mode, from link version 4.
        private string Mode(PretendChannel c)
        {
            return !c.Fm ? "DMR" : (LinkVersion < 4) ? "FM" : c.Narrow ? "FM bw=12.5" : "FM bw=25";
        }

        // The scan goes to the zone's next channel that is still in it, says
        // where it is, and stops where somebody is on the air.
        private void StepScan(long now)
        {
            if (scan != 1 || !open || now < scanStepAt)
            {
                return;
            }
            scanStepAt = now + ScanStepMs;
            List<PretendChannel> list = channelsOf[zone];
            int at = list.FindIndex(x => x.Number == channel);
            for (int i = 1; i <= list.Count; i++)
            {
                PretendChannel next = list[(at + i) % list.Count];
                if (!nuisance.Contains(next.Number))
                {
                    channel = next.Number;
                    OnChannel();
                    break;
                }
            }
            Say(Info());
            if (Current.Name == SignalOn)
            {
                scan = 2;
                squelchOpen = true;
                signal = -83;
                SayLights(0);
            }
        }

        private static int Field(string text, string key)
        {
            foreach (string part in text.Split(' '))
            {
                int n;
                if (part.StartsWith(key + "=", StringComparison.Ordinal) &&
                    int.TryParse(part.Substring(key.Length + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n))
                {
                    return n;
                }
            }
            return int.MinValue;
        }

        private void Asked(string text)
        {
            if (text.StartsWith("HELLO", StringComparison.Ordinal))
            {
                Say(Info());
                SayLights(0);
            }
            else if (text == "BYE")
            {
                sound = false;
            }
            else if (text.StartsWith("PTT", StringComparison.Ordinal) && LinkVersion >= 7)
            {
                // Keyed for the PC's sound, which it does not play.
                if (text == "PTT on" || text == "PTT off")
                {
                    keyed = text == "PTT on";
                    Say("PTT ok");
                    SayLights(0);
                }
                else
                {
                    Say("PTT no bad request");
                }
            }
            else if (text.StartsWith("AUDIO", StringComparison.Ordinal) && LinkVersion >= 6)
            {
                if (text == "AUDIO on" || text == "AUDIO off")
                {
                    sound = text == "AUDIO on";
                    Say("AUDIO ok");
                    Say(Info());
                }
                else
                {
                    Say("AUDIO no bad request");
                }
            }
            else if (text == "ZONES")
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    Say("ZONE n=" + i.ToString(CultureInfo.InvariantCulture) + " name=" + zones[i]);
                }
                Say("ZONES done n=" + zones.Count.ToString(CultureInfo.InvariantCulture));
            }
            else if (text.StartsWith("ZONES ch=", StringComparison.Ordinal) && LinkVersion >= 23)
            {
                // The zones that hold one channel; All Channels, the last, never.
                int ch = Field(text, "ch");
                int n = 0;
                for (int i = 0; i < zones.Count - 1; i++)
                {
                    if (channelsOf[i].Exists(c => c.Number == ch))
                    {
                        n++;
                        Say("ZONE n=" + i.ToString(CultureInfo.InvariantCulture) + " name=" + zones[i]);
                    }
                }
                Say("ZONES done n=" + n.ToString(CultureInfo.InvariantCulture));
            }
            else if ((text.StartsWith("ZONEADD ", StringComparison.Ordinal) || text.StartsWith("ZONEDROP ", StringComparison.Ordinal) || text.StartsWith("DELCH ", StringComparison.Ordinal) ||
                      text.StartsWith("ZONENAME ", StringComparison.Ordinal) || text.StartsWith("DELZONE ", StringComparison.Ordinal)) && LinkVersion >= 23)
            {
                Say(text.Substring(0, text.IndexOf(' ')) + " ok", 300); // nothing changes in the pretend lists
            }
            else if (text.StartsWith("CHANNELS", StringComparison.Ordinal))
            {
                int z = Field(text, "zone");
                int n = 0;
                if (z >= 0 && z < zones.Count)
                {
                    foreach (PretendChannel c in channelsOf[z])
                    {
                        n++;
                        Say("CHANNEL zone=" + z.ToString(CultureInfo.InvariantCulture) + " n=" + n.ToString(CultureInfo.InvariantCulture) +
                            " ch=" + c.Number.ToString(CultureInfo.InvariantCulture) + " rx=" + c.Rx.ToString(CultureInfo.InvariantCulture) +
                            " tx=" + c.Tx.ToString(CultureInfo.InvariantCulture) + " mode=" + Mode(c) +
                            " aprs=" + (c.Aprs ? "1" : "0") + " rxonly=" + (c.RxOnly ? "1" : "0") +
                            ((LinkVersion >= 8) ? " skip=" + (c.Skip ? "1" : "0") : "") +
                            ((LinkVersion >= 12) ? " pw=" + c.Power : "") +
                            ((LinkVersion >= 10) ? ((Mode(c) == "DMR") ? ((LinkVersion >= 11) ? " cc=1 ts=2 tg=3104 list=1" : " cc=1 ts=2 tg=3100 list=0") : " rxtone=" + c.RxTone + " txtone=" + c.TxTone) : "") +
                            " name=" + c.Name);
                    }
                }
                Say("CHANNELS done zone=" + z.ToString(CultureInfo.InvariantCulture) + " n=" + n.ToString(CultureInfo.InvariantCulture));
            }
            else if (text.StartsWith("SELECT", StringComparison.Ordinal))
            {
                int z = Field(text, "zone"), ch = Field(text, "ch");
                if (MenuOpen)
                {
                    Say("SELECT no menu open", 300);
                }
                else if (z < 0 || z >= zones.Count)
                {
                    Say("SELECT no no such zone", 300);
                }
                else if (!channelsOf[z].Exists(x => x.Number == ch))
                {
                    Say("SELECT no no such channel", 300);
                }
                else if (LinkVersion >= 24 && (Field(text, "ts") > 0 || Field(text, "cc") >= 0 || Field(text, "tg") > 0) && channelsOf[z].Find(x => x.Number == ch).Fm)
                {
                    Say("SELECT no FM", 300); // where a DMR station was heard, asked of an FM channel
                }
                else
                {
                    zone = z;
                    channel = ch;
                    scan = 0;
                    OnChannel();
                    if (LinkVersion >= 24)
                    {
                        // Where a DMR station was heard: its time slot,
                        // colour code and talk group.
                        int ts = Field(text, "ts"), cc = Field(text, "cc"), tg = Field(text, "tg");
                        slot = (ts == 1 || ts == 2) ? ts : slot;
                        colour = (cc >= 0 && cc <= 15) ? cc : colour;
                        talkGroup = (tg > 0) ? tg : talkGroup;
                    }
                    talkaround = false; // it is for the channel it was switched on for
                    Say("SELECT ok", 120);
                    Say(Info(), 130);
                    SayLights(140);
                }
            }
            else if (LinkVersion >= 5 && (text.StartsWith("MODE ", StringComparison.Ordinal) || text.StartsWith("POWER ", StringComparison.Ordinal) ||
                                           text.StartsWith("SQUELCH ", StringComparison.Ordinal) || text.StartsWith("TUNE ", StringComparison.Ordinal) ||
                                           text.StartsWith("SLOT ", StringComparison.Ordinal)))
            {
                // The channel the radio is on, set from the PC, and its VFO tuned.
                string word = text.Substring(0, text.IndexOf(' '));
                string asked = text.Substring(word.Length + 1);
                string why = null;
                if (MenuOpen)
                {
                    why = "menu open";
                }
                else if (scan != 0 && word != "TUNE")
                {
                    why = "scanning";
                }
                else if (word == "MODE")
                {
                    modeNow = asked;
                }
                else if (word == "POWER")
                {
                    PowerMilliwatts = Field(text, "mw");
                }
                else if (word == "SLOT")
                {
                    if (ModeNow != "DMR")
                    {
                        why = "FM";
                    }
                    else
                    {
                        slot = Field(text, "ts");
                    }
                }
                else if (word == "SQUELCH")
                {
                    if (ModeNow == "DMR")
                    {
                        why = "DMR";
                    }
                    else
                    {
                        squelch = Field(text, "sq");
                    }
                }
                else
                {
                    long hz = Field(text, "freq");
                    if ((hz < 127000000 || hz > 178000000) && (hz < 380000000 || hz > 564000000))
                    {
                        why = "out of band";
                    }
                    else
                    {
                        int at = text.IndexOf(" mode=", StringComparison.Ordinal);
                        string mode = (at >= 0) ? text.Substring(at + 6).Split(' ')[0] : "FM";
                        vfoHz = hz;
                        int tx = Field(text, "tx");
                        vfoTx = (tx > 0) ? tx : hz;
                        foreach (string part in text.Split(' '))
                        {
                            if (part.StartsWith("txtone=", StringComparison.Ordinal))
                            {
                                vfoTxTone = part.Substring(7);
                            }
                            else if (part.StartsWith("rxtone=", StringComparison.Ordinal))
                            {
                                vfoRxTone = part.Substring(7);
                            }
                        }
                        modeNow = mode;
                        scan = 0;
                        if (text.Contains(" sq="))
                        {
                            squelch = Field(text, "sq");
                        }
                    }
                }
                Say(word + ((why == null) ? " ok" : " no " + why), 80);
                if (why == null)
                {
                    Say(Info(), 90);
                    SayLights(100);
                }
            }
            else if (text.StartsWith("TRACK ", StringComparison.Ordinal) && LinkVersion >= 17)
            {
                // The VFO moved for a satellite's Doppler shift, and nothing else:
                // obeyed with a menu open; INFO only when something changed.
                long rx = Field(text, "rx"), tx = Field(text, "tx");
                string tone = null;
                foreach (string part in text.Split(' '))
                {
                    if (part.StartsWith("txtone=", StringComparison.Ordinal))
                    {
                        tone = part.Substring(7);
                    }
                }
                string why = (rx <= 0 || tx <= 0) ? "bad request" : (vfoHz <= 0) ? "not VFO" : (ModeNow == "DMR") ? "not FM" : (scan != 0) ? "scanning" : null;
                if (why == null)
                {
                    bool changed = rx != vfoHz || tx != vfoTx || (tone != null && tone != vfoTxTone);
                    vfoHz = rx;
                    vfoTx = tx;
                    vfoTxTone = tone ?? vfoTxTone;
                    Say("TRACK ok", 60);
                    if (changed)
                    {
                        Say(Info(), 70);
                    }
                }
                else
                {
                    Say("TRACK no " + why, 60);
                }
            }
            else if (text.StartsWith("SSID ", StringComparison.Ordinal) && LinkVersion >= 9)
            {
                int n = Field(text, "ssid");
                if (n < 0 || n > 15)
                {
                    Say("SSID no bad request", 100);
                }
                else
                {
                    Ssid = n;
                    Say("SSID ok", 100);
                    Say(Info(), 110);
                }
            }
            else if (text.StartsWith("CALLSIGN call=", StringComparison.Ordinal) && LinkVersion >= 26)
            {
                OwnCall = text.Substring(14).ToUpperInvariant();
                Say("CALLSIGN ok", 100);
                Say(Info(), 110);
            }
            else if (text.StartsWith("DMRID ", StringComparison.Ordinal) && LinkVersion >= 26)
            {
                OwnDmrId = MyDmrId = Field(text, "id");
                Say("DMRID ok", 100);
                Say(Info(), 110);
            }
            else if (text.StartsWith("LATCH ", StringComparison.Ordinal) && LinkVersion >= 19)
            {
                if (text != "LATCH on" && text != "LATCH off")
                {
                    Say("LATCH no bad request", 100);
                }
                else
                {
                    Latch = text == "LATCH on";
                    Say("LATCH ok", 100);
                    Say(Info(), 110);
                }
            }
            else if (text.StartsWith("TOT s=", StringComparison.Ordinal) && LinkVersion >= 19)
            {
                int seconds;
                if (!int.TryParse(text.Substring(6), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || Array.IndexOf(Connection.TimeOutChoices, seconds) < 0)
                {
                    Say("TOT no bad request", 100);
                }
                else
                {
                    TimeOut = seconds;
                    Say("TOT ok", 100);
                    Say(Info(), 110);
                }
            }
            else if (text.StartsWith("DCON ", StringComparison.Ordinal) && LinkVersion >= 16)
            {
                if (text != "DCON on" && text != "DCON off")
                {
                    Say("DCON no bad request", 100);
                }
                else
                {
                    DcOn = text == "DCON on";
                    Say("DCON ok", 100);
                    Say(Info(), 110);
                }
            }
            else if (text == "TGLISTS" && LinkVersion >= 11)
            {
                Say("TGLIST n=1 used=3 name=BM Arizona", 60);
                Say("TGMEMBER n=1 tg=3104 name=Arizona", 62);
                Say("TGMEMBER n=1 tg=91 name=Worldwide", 64);
                Say("TGMEMBER n=1 tg=93 name=North America", 66);
                Say("TGMEMBER n=1 tg=3100 name=TG 3100", 68);
                Say("TGLIST n=3 used=0 name=Local TGs", 70);
                Say("TGMEMBER n=3 tg=9 name=Local", 72);
                Say("TGLISTS done n=7", 80);
            }
            else if (text.StartsWith("TGNAME ", StringComparison.Ordinal) && LinkVersion >= 11)
            {
                Say("TGNAME ok", 200);
            }
            else if (text.StartsWith("TGLISTSET ", StringComparison.Ordinal) && LinkVersion >= 11)
            {
                Say("TGLISTSET ok", 600);
            }
            else if (text == "TGLISTS" && LinkVersion >= 10)
            {
                Say("TGLIST n=1 name=BM Arizona", 60);
                Say("TGLIST n=3 name=Local TGs", 70);
                Say("TGLISTS done n=2", 80);
            }
            else if ((text.StartsWith("NEWZONE ", StringComparison.Ordinal) || text.StartsWith("NEWCH ", StringComparison.Ordinal) || text.StartsWith("EDITCH ", StringComparison.Ordinal)) && LinkVersion >= 10)
            {
                Say(text.Substring(0, text.IndexOf(' ')) + " ok", 300); // nothing is added to the pretend lists
            }
            else if (text.StartsWith("SKIP ", StringComparison.Ordinal) && LinkVersion >= 8)
            {
                int ch = Field(text, "ch");
                bool any = false;
                foreach (List<PretendChannel> list in channelsOf)
                {
                    foreach (PretendChannel c in list)
                    {
                        if (c.Number == ch)
                        {
                            c.Skip = text.StartsWith("SKIP on ", StringComparison.Ordinal);
                            any = true;
                        }
                    }
                }
                Say(any ? "SKIP ok" : "SKIP no no such channel", 100);
            }
            else if (text.StartsWith("WATCH ", StringComparison.Ordinal) && LinkVersion >= 13)
            {
                int was = WatchChannel;
                WatchChannel = Field(text, "ch");
                WatchOn = text.StartsWith("WATCH on ", StringComparison.Ordinal);
                if (WatchChannel != was)
                {
                    WatchScan = 0;
                }
                if (text.Contains(" scan="))
                {
                    WatchScan = Field(text, "scan") & 3;
                }
                Say("WATCH ok", 100);
                Say(Info(), 120);
            }
            else if (text.StartsWith("SWEEP ", StringComparison.Ordinal) && LinkVersion >= 12)
            {
                // The band scan, for the Waterfall page.
                if (text.StartsWith("SWEEP stop", StringComparison.Ordinal))
                {
                    sweepOn = false;
                    Say("SWEEP ok", 60);
                }
                else if (MenuOpen)
                {
                    Say("SWEEP no menu open", 60);
                }
                else
                {
                    sweepId = Field(text, "id");
                    sweepLo = Field(text, "lo");
                    sweepStep = Math.Max(1000, Field(text, "step"));
                    sweepLooks = (int)((Field(text, "hi") - sweepLo) / sweepStep) + 1;
                    sweepWait = Math.Max(2, Field(text, "wait"));
                    sweepAt = 0;
                    sweepPass = 0;
                    sweepOn = true;
                    sweepOwed = 0;
                    sweepSteppedAt = watch.ElapsedMilliseconds + 70;
                    Say("SWEEP ok", 60);
                }
            }
            else if (text.StartsWith("DECODE ", StringComparison.Ordinal) && LinkVersion >= 29)
            {
                // Decode Channel. A look at DMR finds it while DmrOnAir says so.
                Console.WriteLine("RADIO ASKED " + text);
                string word = text.Split(' ')[1];
                string own = !Current.Fm ? "DMR" : Current.Narrow ? "FMN" : "FM";
                Decode = (word == "off") ? 0 : (word == "dmr") ? (DmrOnAir ? 3 : 2) : (word == "on" && own == "DMR") ? 2 : 1;
                modeNow = (Decode == 0) ? null : (Decode == 1) ? "FM" : "DMR";
                Say("DECODE ok", 40);
                Say(Info(), 50);
                SayLights(60);
                if (word == "dmr" && !DmrOnAir)
                {
                    Decode = 1;
                    modeNow = "FM";
                    Say(Info(), 550);
                    SayLights(560);
                }
            }
            else if (text.StartsWith("XBAND ", StringComparison.Ordinal) && LinkVersion >= 28)
            {
                // The crossband repeater: the VFO on its input, and back.
                bool on = text.StartsWith("XBAND start", StringComparison.Ordinal);
                Console.WriteLine("RADIO ASKED " + text);   // for the walk through the Crossband page
                Crossband = on ? 1 : 0;
                vfoHz = on ? Field(text, "rx") : 0;
                vfoTx = on ? Field(text, "tx") : 0;
                modeNow = on ? "FM" : null;
                Say("XBAND ok", 80);
                Say(Info(), 90);
                SayLights(100);
            }
            else if (text.StartsWith("TALKAROUND ", StringComparison.Ordinal) && LinkVersion >= 25)
            {
                // Talkaround: the radio transmitting on the channel's output.
                PretendChannel c = Current;
                bool on = text == "TALKAROUND on";
                if (on && vfoHz == 0 && c.Tx == c.Rx)
                {
                    Say("TALKAROUND no simplex", 100);
                }
                else
                {
                    scan = 0;
                    talkaround = on;
                    if (on)
                    {
                        reversed = false;
                    }
                    Say("TALKAROUND ok", 100);
                    Say(Info(), 110);
                    SayLights(120);
                }
            }
            else if (text.StartsWith("INPUT ", StringComparison.Ordinal) && LinkVersion >= 18)
            {
                // Reverse repeater: the radio on the channel's input.
                PretendChannel c = Current;
                bool on = text == "INPUT on";
                if (on && vfoHz == 0 && c.Tx == c.Rx)
                {
                    Say("INPUT no simplex", 100);
                }
                else
                {
                    scan = 0;
                    reversed = on;
                    Say("INPUT ok", 100);
                    Say(Info(), 110);
                    SayLights(120);
                }
            }
            else if (text.StartsWith("SCAN ", StringComparison.Ordinal) && LinkVersion >= 4)
            {
                string what = text.Substring(5);
                if (what == "tone" && LinkVersion >= 11)
                {
                    // The VFO's tone scan, held on its third tone for the pictures.
                    if (vfoHz == 0)
                    {
                        Say("SCAN no not VFO", 100);
                    }
                    else
                    {
                        toneScan = true;
                        vfoRxTone = "719";
                        Say("SCAN ok", 100);
                        Say(Info(), 110);
                    }
                }
                else if (what == "start")
                {
                    if (MenuOpen)
                    {
                        Say("SCAN no menu open", 150);
                    }
                    else if (channelsOf[zone].Count < 2)
                    {
                        Say("SCAN no too few channels", 150);
                    }
                    else
                    {
                        if (scan == 0)
                        {
                            nuisance.Clear();
                            scan = 1;
                            scanStepAt = watch.ElapsedMilliseconds + ScanStepMs;
                        }
                        Say("SCAN ok", 100);
                        SayLights(110);
                    }
                }
                else if (what == "stop")
                {
                    scan = 0;
                    if (toneScan)
                    {
                        toneScan = false;
                        vfoRxTone = "0";
                        Say(Info(), 110);
                    }
                    Say("SCAN ok", 100);
                    SayLights(110);
                }
                else if (scan == 0)
                {
                    Say("SCAN no not scanning", 100);
                }
                else if ((what == "up" || what == "down") && LinkVersion >= 18)
                {
                    // The way the scan goes; stopped on a channel, it goes on.
                    scanDown = what == "down";
                    if (scan == 2)
                    {
                        scan = 1;
                        squelchOpen = false;
                        signal = Floor;
                        scanStepAt = watch.ElapsedMilliseconds + 60;
                    }
                    Say("SCAN ok", 50);
                    SayLights(55);
                }
                else if (scan != 2)
                {
                    Say("SCAN no not stopped", 100);
                }
                else
                {
                    // Nuisance: the channel leaves the scan. Either way it goes on.
                    if (what == "nuisance")
                    {
                        nuisance.Add(channel);
                    }
                    scan = 1;
                    squelchOpen = false;
                    signal = Floor;
                    scanStepAt = watch.ElapsedMilliseconds + 60;
                    Say("SCAN ok", 50);
                    SayLights(55);
                }
            }
        }

        // A packet handed over to send: it "goes out", and a station that is
        // answering acknowledges a message a moment later.
        private void Transmit(byte[] data)
        {
            // The red light for as long as the packet is on the air.
            keyed = true;
            SayLights(120);
            keyed = false;
            SayLights(880);
            Say("TX ok", 900);
            Ax25Frame frame = Ax25Frame.Decode(data);
            AprsMessage m = (frame != null) ? Aprs.ParseMessage(frame.InfoText) : null;
            if (m != null && !m.IsAck && !m.IsRej && !string.IsNullOrEmpty(m.Id) && Answering.Contains(m.Addressee))
            {
                Ax25Frame ack = Frame(m.Addressee, "APRS", "WIDE1-1*,WIDE2-1", Aprs.BuildAck(frame.Source.ToString(), m.Id));
                later.Add(new KeyValuePair<long, byte[]>(watch.ElapsedMilliseconds + 2600, Kiss.Encode(Kiss.CommandData, ack.Encode())));
            }
        }

        // DMR data to send (link 15), in parts: when the last has come, the
        // bursts "go out", 60ms each, and DMRTX ok. A text to a station in
        // DmrAnswering that asks Motorola's receipt is answered two seconds on.
        public readonly HashSet<int> DmrAnswering = new HashSet<int>();
        private readonly List<byte> dmrJob = new List<byte>();
        private int dmrNumber;
        private int dmrSlot;

        private void TransmitDmr(byte[] data)
        {
            if (data.Length < 2)
            {
                return;
            }
            if ((data[1] & 0x7F) == 0)
            {
                dmrJob.Clear();
                dmrJob.AddRange(data.Skip(3));
            }
            else
            {
                dmrJob.AddRange(data.Skip(2));
            }
            if ((data[1] & 0x80) == 0)
            {
                return;
            }
            var bursts = new List<DmrOutBurst>();
            byte[] body = dmrJob.ToArray();
            for (int at = 0; at + 2 <= body.Length;)
            {
                int reg = body[at], len = body[at + 1];
                int kind = (reg == 0x30) ? DmrKind.Control : (reg == 0x60) ? DmrKind.Header : (reg == 0x70) ? DmrKind.HalfRate : (reg == 0x80) ? DmrKind.ThreeQuarter : DmrKind.Terminator;
                var bytes = new byte[DmrKind.Length(kind)];
                Array.Copy(body, at + 2, bytes, 0, Math.Min(len, bytes.Length));
                if (len == 10)
                {
                    DmrData.SetHeaderChecksum(bytes, (kind == DmrKind.Control) ? DmrData.MaskControl : DmrData.MaskDataHeader);
                }
                bursts.Add(new DmrOutBurst { Kind = kind, Bytes = bytes });
                at += 2 + len;
            }
            int ms = 300 + 60 * bursts.Count;
            keyed = true;
            SayLights(250);
            keyed = false;
            SayLights(ms);
            Say("DMRTX ok id=" + data[0].ToString(CultureInfo.InvariantCulture) + " n=" + bursts.Count.ToString(CultureInfo.InvariantCulture) + " spi=0", ms + 50);

            // The text, as the other radio puts it together.
            var a = new DmrAssembler();
            DmrPacket got = null;
            a.Finished += p => got = p;
            int n = 0;
            foreach (DmrOutBurst b in bursts)
            {
                a.Take(new DmrBurst { Number = n & 0xFF, Kind = b.Kind, SlotCount = (n * 2) & 0xFF, Bytes = b.Bytes }, n * 60);
                n++;
            }
            a.Tick(n * 60 + 5000);
            DmrTextRead r = (got != null) ? DmrText.Read(got) : null;
            if (r != null && r.Text != null && r.MotorolaReceiptWanted && DmrAnswering.Contains(r.To))
            {
                byte[] receipt = DmrText.WriteMotorolaReceipt(r.To, r.From, r.MotorolaSequence, 7);
                List<DmrOutBurst> back = DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = r.From, From = r.To }, receipt, DmrKind.HalfRate, 2);
                HearDmr(back, ms + 2000);
            }
        }

        // A DMR text from another station (link 15): Motorola's form, half rate.
        public void HearDmrText(int from, int to, bool group, string text)
        {
            lock (gate)
            {
                byte[] payload = DmrText.Write(DmrTextForm.Motorola, from, to, group, text, 20 + dmrNumber % 10, !group);
                List<DmrOutBurst> bursts = DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, Group = group, To = to, From = from }, payload, DmrKind.HalfRate, 4);
                HearDmr(bursts, 0);
            }
        }

        private void HearDmr(List<DmrOutBurst> bursts, int afterMs)
        {
            if (!open || LinkVersion < 15)
            {
                return;
            }
            long at = watch.ElapsedMilliseconds + afterMs;
            foreach (DmrOutBurst b in bursts)
            {
                var f = new List<byte> { (byte)(dmrNumber++ & 0xFF), (byte)((b.Kind << 4) | 0x05), (byte)(dmrSlot & 0xFF) };
                dmrSlot += 2;
                f.AddRange(b.Bytes);
                later.Add(new KeyValuePair<long, byte[]>(at, Kiss.Encode(Kiss.CommandDmrHeard, f.ToArray())));
                at += 60;
            }
        }

        // ------------------------------------------------------------------
        // What the preview makes it hear

        // from: "W7ABC-9"; path: "WIDE1-1*,WIDE2-1", a * after each digipeater that repeated it.
        public static Ax25Frame Frame(string from, string to, string path, string info)
        {
            var hops = new List<Ax25Address>();
            if (!string.IsNullOrEmpty(path))
            {
                foreach (string hop in path.Split(','))
                {
                    Ax25Address a = Ax25Address.Parse(hop);
                    if (a != null)
                    {
                        hops.Add(a);
                    }
                }
            }
            return new Ax25Frame(Ax25Address.Parse(to), Ax25Address.Parse(from), hops, Encoding.UTF8.GetBytes(info));
        }

        // dbm: the strength it comes in at; left out, one at random.
        public void Hear(Ax25Frame frame, int? dbm = null)
        {
            lock (gate)
            {
                if (!open)
                {
                    return;
                }
                heard++;
                good++;

                // The squelch opened for it: the green light and the meter up
                // for the three quarters of a second a packet lasts, the
                // packet decoded at its end.
                int strength = dbm ?? (-98 + hiss.Next(34));
                squelchOpen = true;
                signal = strength;
                SayLights(0);
                signal = strength + 2;
                SayLights(250);
                signal = strength - 1;
                SayLights(500);
                // Its strength first, in the same write, as the firmware of 9 December 2026 sends it.
                var both = new List<byte>(Kiss.Encode(Kiss.CommandCompanion, Encoding.ASCII.GetBytes("SIG s=" + (strength + 2).ToString(CultureInfo.InvariantCulture))));
                both.AddRange(Kiss.Encode(Kiss.CommandData, frame.Encode()));
                later.Add(new KeyValuePair<long, byte[]>(watch.ElapsedMilliseconds + 700, both.ToArray()));
                squelchOpen = false;
                signal = Floor;
                SayLights(760);
            }
        }

        // STAT, as the firmware says it: now, or in a while.
        private void SayLights(int afterMs)
        {
            if (LinkVersion < 3)
            {
                return;
            }
            Say("STAT rx=" + (squelchOpen && !keyed ? "1" : "0") + " tx=" + (keyed ? "1" : "0") +
                " s=" + signal.ToString(CultureInfo.InvariantCulture) + " pw=" + PowerMilliwatts.ToString(CultureInfo.InvariantCulture) +
                (LinkVersion >= 4 ? " scan=" + scan.ToString(CultureInfo.InvariantCulture) : "") +
                ((LinkVersion >= 18 && scan != 0 && scanDown) ? " dir=-1" : "") +
                ((LinkVersion >= 28 && Crossband != 0) ? " xb=" + Crossband.ToString(CultureInfo.InvariantCulture) : "") +
                ((LinkVersion >= 29 && Decode != 0) ? " dec=" + Decode.ToString(CultureInfo.InvariantCulture) : "") +
                ((LinkVersion >= 20) ? " t=" + Temperature.ToString(CultureInfo.InvariantCulture) : ""), afterMs);
        }

        public bool DmrOnAir;                                    // what Decode Channel's look at DMR finds (link 29)
        private int Decode;                                      // as dec= says it
        private int Crossband;                                   // what its crossband is doing, as xb= says it (link 28)

        // The crossband goes to another state: 1 listening, 2 out, 3 back, 4 timed out.
        public void CrossbandNow(int state)
        {
            lock (gate)
            {
                Crossband = state;
                keyed = state == 2 || state == 3;
                SayLights(0);
            }
        }

        public void EndCrossband(string why)
        {
            lock (gate)
            {
                Crossband = 0;
                keyed = false;
                vfoHz = 0;
                modeNow = null;
                Say("XBAND end " + why);
                Say(Info(), 10);
                SayLights(20);
            }
        }

        // A signal on the frequency that stays until told otherwise: for the
        // pictures of the display. open: whether it opens the squelch.
        public void Signal(int dbm, bool opensSquelch)
        {
            lock (gate)
            {
                signal = dbm;
                squelchOpen = opensSquelch;
                if (open)
                {
                    SayLights(0);
                }
            }
        }

        // The person at the radio presses the microphone's button, or lets go.
        public void Key(bool down)
        {
            lock (gate)
            {
                keyed = down;
                if (open)
                {
                    SayLights(0);
                }
            }
        }

        // The person at the radio picks another zone and a channel of it.
        public void GoTo(string zoneName, string channelName)
        {
            lock (gate)
            {
                int z = zones.IndexOf(zoneName);
                PretendChannel c = (z >= 0) ? channelsOf[z].Find(x => x.Name == channelName) : null;
                if (c != null && open)
                {
                    zone = z;
                    channel = c.Number;
                    scan = 0;
                    OnChannel();
                    Say(Info());
                    SayLights(0);
                }
            }
        }

        // A station talks on DMR (link 14): the radio says who, and its green
        // light and meter as for any signal. to: the talk group, or the ID a
        // private call is for. name: the radio's name for them, "" for none.
        public void Talker(int id, int to, bool privateCall, int slotNow, string name, int dbm)
        {
            lock (gate)
            {
                signal = dbm;
                squelchOpen = true;
                if (open)
                {
                    Say("CALL id=" + id.ToString(CultureInfo.InvariantCulture) + (privateCall ? " pc=" : " tg=") + to.ToString(CultureInfo.InvariantCulture) +
                        " ts=" + slotNow.ToString(CultureInfo.InvariantCulture) + ((name.Length > 0) ? " name=" + name : ""));
                    SayLights(0);
                }
            }
        }

        // They stop: CALL end, a second after their voice as the radio says it.
        public void TalkerGone()
        {
            lock (gate)
            {
                signal = Floor;
                squelchOpen = false;
                if (open)
                {
                    SayLights(0);
                    Say("CALL end", 1200);
                }
            }
        }

        // DTMF or Morse the radio decoded on a channel (link 27), begun ageMs ago.
        public void Code(string kind, long ageMs, int dbm, RadioChannel c, string text)
        {
            lock (gate)
            {
                if (open)
                {
                    Say("CODE kind=" + kind + " age=" + ageMs.ToString(CultureInfo.InvariantCulture) + " s=" + dbm.ToString(CultureInfo.InvariantCulture) +
                        " freq=" + c.RxHz.ToString(CultureInfo.InvariantCulture) + " zone=0 ch=" + c.Number.ToString(CultureInfo.InvariantCulture) +
                        " text=" + text.Replace(' ', '_') + " name=" + c.Name);
                }
            }
        }

        // The person at the radio turns its knob.
        public void TurnTo(string channelName)
        {
            lock (gate)
            {
                PretendChannel c = channelsOf[zone].Find(x => x.Name == channelName);
                if (c != null && open)
                {
                    channel = c.Number;
                    OnChannel();
                    Say(Info());
                }
            }
        }
    }
}
