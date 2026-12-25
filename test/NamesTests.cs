// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The names list written into the radio: what is written, that nothing else
// in the radio's flash is touched, and what becomes of it when a request is
// refused, an answer is lost, it is stopped, or the cable is pulled.
//
// The radio here is a stand-in that does with the CPS's requests what
// usb_com.c does (cpsHandleWriteCommand(), cpsHandleCommand()), and finds an
// ID in its flash as uiUtilities.c does (dmrIDCacheInit(), dmrIDLookup()).
//
//   dotnet run -c Release -- names                      these checks alone
//   dotnet run -c Release -- names user.csv flash.bin   and RadioID.net's list, the flash saved

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public sealed class FlashRadio
    {
        public readonly byte[] Flash = new byte[16 * 1024 * 1024];
        public readonly HashSet<int> Written = new HashSet<int>();   // sectors
        public readonly List<string> Screen = new List<string>();
        public bool OnCpsScreen;
        public int Saved, Restarts, Requests;
        public int RefuseAt = -1, LoseAnswerAt = -1, PullAt = -1;    // at this request, counted from the first C 0

        private readonly World world;
        private readonly ManualClock clock;
        private readonly byte[] buffer = new byte[4096];
        private int sector = -1;

        public FlashRadio(World world, ManualClock clock)
        {
            this.world = world;
            this.clock = clock;
            for (int i = 0; i < Flash.Length; i++)
            {
                Flash[i] = (byte)(i * 7 + (i >> 12)); // anything: what is there already
            }
        }

        public IRadioPort Open(World w, string portName)
        {
            return new ScriptPort(w, portName, Answer, clock);
        }

        private byte[] Answer(ScriptPort port, byte[] d)
        {
            clock.NowMs += 1;
            if (d[0] == (byte)'R')
            {
                return Radios.IdentityReply(Radios.Md9600);
            }
            if (d[0] == Kiss.Fend)
            {
                return Kiss.EncodeText("INFO v=26 fw=1a2b3c4 call=KD7YCX ssid=7 path=WIDE1-1 freq=144390000 mode=FM heard=1 good=1 lost=0");
            }
            Requests++;
            if (Requests == PullAt)
            {
                world.SetPresent(port.PortName, false);
                return null;
            }
            byte[] answer = (Requests == RefuseAt) ? Refuse() : (d[0] == (byte)'X') ? Write(d) : Command(port, d);
            return (Requests == LoseAnswerAt) ? null : answer;
        }

        private byte[] Refuse()
        {
            sector = -1;
            return new[] { (byte)'-' };
        }

        private byte[] Write(byte[] d)
        {
            switch (d[1])
            {
                case 1:
                    if (sector != -1)
                    {
                        return Refuse();
                    }
                    sector = (d[2] << 16) + (d[3] << 8) + d[4];
                    Array.Copy(Flash, sector * 4096, buffer, 0, 4096);
                    break;
                case 2:
                    if (sector < 0 || d.Length > 2048)
                    {
                        return Refuse();
                    }
                    int address = (d[2] << 24) + (d[3] << 16) + (d[4] << 8) + d[5], length = (d[6] << 8) + d[7];
                    for (int i = 0; i < length; i++)
                    {
                        if ((address + i) / 4096 == sector)
                        {
                            buffer[(address + i) % 4096] = d[8 + i];
                        }
                    }
                    break;
                case 3:
                    if (sector < 0)
                    {
                        return Refuse();
                    }
                    clock.NowMs += 80;
                    Array.Copy(buffer, 0, Flash, sector * 4096, 4096);
                    Written.Add(sector);
                    sector = -1;
                    break;
            }
            return new[] { d[0], d[1] };
        }

        private byte[] Command(ScriptPort port, byte[] d)
        {
            if (d[1] == 0)
            {
                OnCpsScreen = true;
            }
            else if (d[1] == 2)
            {
                Screen.Add(Encoding.ASCII.GetString(d, 7, d.Length - 7));
            }
            else if (d[1] == 6 && d[2] == 2)
            {
                Saved++;
            }
            else if (d[1] == 6 && d[2] == 0)
            {
                Restarts++;
                OnCpsScreen = false;
                sector = -1;
            }
            return new[] { (byte)'-' };
        }

        // What the radio says of an ID after its restart; null for nothing.
        public string Find(int id)
        {
            const int one = 0x50000, two = 0xD8000;
            if (Flash[one] != 'I' || Flash[one + 1] != 'd' || Flash[one + 2] != 'N')
            {
                return null;
            }
            int record = Flash[one + 3] - 0x4A, count = BitConverter.ToInt32(Flash, one + 8), inFirst = (0x40000 - 12) / record;
            Func<int, int> at = i => (i < inFirst) ? one + 12 + i * record : two + (i - inFirst) * record;
            int from = 0, to = count - 1;
            while (from <= to)
            {
                int middle = (from + to) >> 1, a = at(middle), its = Flash[a] | (Flash[a + 1] << 8) | (Flash[a + 2] << 16);
                if (its == id)
                {
                    const string letters = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz.";
                    var text = new StringBuilder();
                    for (int i = a + 3; i < a + record; i += 3)
                    {
                        int bits = (Flash[i] << 16) | (Flash[i + 1] << 8) | Flash[i + 2];
                        for (int k = 18; k >= 0; k -= 6)
                        {
                            text.Append(letters[(bits >> k) & 63]);
                        }
                    }
                    return text.ToString().TrimEnd();
                }
                if (its < id) { from = middle + 1; } else { to = middle - 1; }
            }
            return null;
        }
    }

    public static partial class Program
    {
        private sealed class NamesRig
        {
            public readonly ManualClock Clock = new ManualClock { NowMs = 1000 };
            public readonly World World = new World();
            public readonly FlashRadio Radio;
            public readonly Connection Link;
            public string Result;

            public NamesRig()
            {
                Radio = new FlashRadio(World, Clock);
                World.Add("COM7", "OpenGD77 (COM7)", Radio.Open);
                Link = new Connection(World, Clock);
                Link.NamesFinished += r => Result = r;
                Until(() => Link.State == LinkPhase.Connected, 5000);
            }

            public bool Until(Func<bool> done, int ms)
            {
                for (long end = Clock.NowMs + ms; Clock.NowMs < end; Clock.NowMs += 20)
                {
                    Link.Tick();
                    if (done())
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        private static DmrIdRecord Ham(int id, string call, string name, string city, string state, string country)
        {
            return new DmrIdRecord { Id = id, Callsign = call, FirstName = name, City = city, State = state, Country = country };
        }

        private static void NamesChecks()
        {
            Equal("W7ABC Kevin Phoenix AZ", RadioNames.TextOf(Ham(1, "W7ABC", "Kevin", "Phoenix", "Arizona", "United States")), "a state as its letters");
            Equal("DL1ABC Jurgen Munchen Bayern", RadioNames.TextOf(Ham(1, "DL1ABC", "Jürgen", "München", "Bayern", "Germany")), "accents dropped");
            Equal("DL1ABC Hans Peter Berlin", RadioNames.TextOf(Ham(1, "DL1ABC", "Hans-Peter", "Berlin", "Berlin", "Germany")), "a town that is its own state, once; a hyphen is a space");
            Equal("KE6CQV Gareth South Lake Tahoe", RadioNames.TextOf(Ham(1, "KE6CQV", "Gareth", "South Lake Tahoe", "California", "United States")), "too long: whole words only");
            Equal("BG1ABC", RadioNames.TextOf(Ham(1, "BG1ABC", "王", "北京", "北京市", "China")), "an alphabet the radio does not have: the callsign");

            // Enough for both parts of the flash, handed over in the wrong order, one ID twice.
            var hams = new List<DmrIdRecord>();
            for (int i = 12000; i > 0; i--)
            {
                hams.Add(Ham(1000000 + i * 7, "K7T" + i, "Name", "Town", "Ohio", "United States"));
            }
            hams.Add(Ham(1000007, "W7TWICE", "Other", "Town", "Ohio", "United States"));
            RadioNames list = RadioNames.From(hams);
            Equal(12000, list.Count, "an ID once");
            Func<NamesRig, bool> whole = rig => rig.Radio.Find(1000007) == "K7T1 Name Town OH" && rig.Radio.Find(1084000) == "K7T12000 Name Town OH" &&
                                                Enumerable.Range(1, 12000).All(i => rig.Radio.Find(1000000 + i * 7) == "K7T" + i + " Name Town OH");

            var r = new NamesRig();
            Check(r.Link.State == LinkPhase.Connected, "connected");
            byte[] before = (byte[])r.Radio.Flash.Clone();
            Check(r.Link.PushNames(list) == null && r.Link.WritingNames && r.Link.State != LinkPhase.Connected && r.Link.StatusLine == Connection.WritingNamesText, "begun");
            Check(r.Link.PushNames(list) != null && !r.Link.RequestZones(), "nothing else is asked of the radio meanwhile");
            Check(r.Until(() => r.Link.NamesPercent >= 40, 60000) && r.Radio.OnCpsScreen && r.Radio.Find(1000007) == null, "part-way: the radio has no list");
            Check(r.Link.NamesSecondsLeft > 0 && r.Link.NamesSecondsLeft < 10, "how long is left: " + r.Link.NamesSecondsLeft);
            Check(r.Until(() => r.Result != null, 60000) && r.Result == Connection.NamesOk, "written: " + r.Result);
            Check(whole(r) && r.Radio.Find(1000008) == null, "every one of them found by the radio, and nobody else");
            Check(r.Radio.Written.Count == list.Sectors, "the sectors it takes: " + r.Radio.Written.Count);
            bool alone = true;
            for (int i = 0; i < before.Length; i++)
            {
                bool its = (i >= 0x50000 && i < 0x90000) || (i >= 0xD8000 && i < 0xD8000 + (list.Sectors - 64) * 4096);
                alone = alone && (its || before[i] == r.Radio.Flash[i]);
            }
            Check(alone, "nothing else in the flash is touched");
            Check(r.Radio.Saved == 1 && r.Radio.Restarts == 1 && !r.Radio.OnCpsScreen, "settings saved first, and one restart");
            Check(r.Radio.Screen.Contains("0%") && r.Radio.Screen.Contains("100%") && r.Radio.Screen.Count(t => t.EndsWith("%")) > 60, "the radio's screen counts along");
            int requests = r.Radio.Requests;
            Check(r.Until(() => r.Link.State == LinkPhase.Connected, 9000), "found again after its restart");

            // A request refused, and an answer lost, at every step of a sector.
            for (int at = 10; at < 24; at++)
            {
                foreach (bool lost in new[] { false, true })
                {
                    r = new NamesRig();
                    r.Radio.RefuseAt = lost ? -1 : at;
                    r.Radio.LoseAnswerAt = lost ? at : -1;
                    r.Link.PushNames(list);
                    bool ended = r.Until(() => r.Result != null, 90000);
                    Check(ended && r.Result == Connection.NamesOk && whole(r), (lost ? "answer " : "request ") + at + (lost ? " lost" : " refused") + ": written all the same");
                }
            }

            r = new NamesRig();
            r.Link.PushNames(list);
            r.Until(() => r.Link.NamesPercent >= 30, 60000);
            r.Link.StopNames();
            Check(r.Until(() => r.Result != null, 5000) && r.Result == Connection.NamesStopped && r.Radio.Restarts == 1 && r.Radio.Find(1000007) == null, "stopped: restarted, without a list");

            r = new NamesRig();
            r.Radio.PullAt = 300;
            r.Link.PushNames(list);
            Check(r.Until(() => r.Result != null, 60000) && r.Result.Contains("lost") && !r.Link.WritingNames, "the cable pulled: " + r.Result);
            r.Radio.PullAt = -1;
            r.World.SetPresent("COM7", true);
            r.Result = null;
            Check(r.Until(() => r.Link.State == LinkPhase.Connected, 9000) && r.Link.PushNames(list) == null && r.Until(() => r.Result != null, 60000) && whole(r), "and pushed again: whole");

            r = new NamesRig();
            r.Radio.PullAt = requests;
            r.Link.PushNames(list);
            Check(r.Until(() => r.Result != null, 60000) && r.Result == Connection.NamesOk && whole(r), "gone before it could answer the last request, the restart: written, " + r.Result);

            r = new NamesRig();
            r.Link.PushNames(list);
            r.Until(() => r.Link.NamesPercent >= 30, 60000);
            r.Link.Close();
            Check(r.Radio.Restarts == 1 && !r.Radio.OnCpsScreen, "the program closed: the radio is not left on the CPS's screen");
        }

        // RadioID.net's own list, whole; the flash saved for the firmware's own lookup.
        private static void WholeListCheck(string csv, string flash)
        {
            string dir = Path.Combine(Path.GetTempPath(), "names-" + Guid.NewGuid().ToString("N"));
            try
            {
                var ids = new DmrIds(dir);
                Directory.CreateDirectory(ids.Folder);
                File.Copy(csv, ids.ListPath);
                ids.Load();
                string problem;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                RadioNames list = ids.ForRadio(out problem);
                Check(list != null, "made in " + watch.ElapsedMilliseconds + " ms: " + problem);
                Console.WriteLine(list.Count + " names, " + list.Sectors + " sectors");
                var r = new NamesRig();
                r.Link.PushNames(list);
                Check(r.Until(() => r.Result != null, 3600000) && r.Result == Connection.NamesOk, "written: " + r.Result);
                int wrong = 0;
                using (var words = new StreamWriter(flash + ".txt"))
                {
                    foreach (string line in File.ReadLines(csv).Skip(1))
                    {
                        DmrIdRecord ham = DmrIds.Parse(line);
                        string text = RadioNames.TextOf(ham);
                        wrong += (r.Radio.Find(ham.Id) == text) ? 0 : 1;
                        words.Write(ham.Id + "\t" + text + "\n");
                    }
                }
                Equal(0, wrong, "every name found");
                File.WriteAllBytes(flash, r.Radio.Flash);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
