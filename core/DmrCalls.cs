// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Who is talking on DMR (docs/development.md 4.2, CALL; link version 14).
//
//   DmrTalker       what the radio's CALL says: the caller's DMR ID, the talk
//                   group (or the ID a private call is for), the time slot,
//                   and the name the radio's own screen gives them.
//   DmrCall         one call: each press of a station's PTT, with where the
//                   radio was, how long it lasted and its strongest signal.
//   DmrCallTracker  CALL, STAT and INFO to calls, on the link's thread. The
//                   radio's CALL end is not waited for: a call also ends when
//                   the radio changes channel, transmits or loses the link,
//                   and when its receive light has been off for two seconds.
//                   Each call ended is written to dmr.log there, as a
//                   recording is, so that one ending as the program closes is
//                   kept.
//   DmrCallList     the calls kept, read from dmr.log: deleted, saved as CSV.
//                   On the window's thread.
//   DmrNaming       what a row shows for a caller and a talk group: the names
//                   list (DmrIds.cs) first, then the radio's name, then the ID.
//                   Names are looked up when a row is shown, never written
//                   into dmr.log, so a list fetched later names old rows too.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class DmrTalker
    {
        public const int MaxId = 16777215;

        public int Id { get; private set; }        // the caller's DMR ID
        public int To { get; private set; }        // the talk group, or the ID a private call is for
        public bool Private { get; private set; }
        public int Slot { get; private set; }      // 1 or 2; 0 when the radio did not say
        public string Name { get; private set; } = ""; // the radio's name for them; "" when it has only the number

        public static DmrTalker Make(int id, int to, bool isPrivate, int slot, string name)
        {
            return new DmrTalker { Id = id, To = to, Private = isPrivate, Slot = slot, Name = (name ?? "").Trim() };
        }

        // "CALL id=3104123 tg=3104 ts=1 name=W7ABC Kevin", "CALL id=3104123
        // pc=3104999 ts=2", "CALL end". True when the line is a CALL this
        // program understands; talker is then null for CALL end.
        public static bool TryParse(string text, out DmrTalker talker)
        {
            talker = null;
            if (text == null)
            {
                return false;
            }
            if (text == "CALL end" || text.StartsWith("CALL end ", StringComparison.Ordinal))
            {
                return true;
            }
            if (!text.StartsWith("CALL ", StringComparison.Ordinal))
            {
                return false;
            }
            string name;
            Dictionary<string, string> f = RadioStatus.Fields(text, out name);
            long id = RadioStatus.Number(f, "id");
            bool isPrivate = f.ContainsKey("pc");
            long to = RadioStatus.Number(f, isPrivate ? "pc" : "tg");
            long slot = RadioStatus.Number(f, "ts");
            if (id <= 0 || id > MaxId || to <= 0 || to > MaxId)
            {
                return false;
            }
            talker = Make((int)id, (int)to, isPrivate, (slot == 1 || slot == 2) ? (int)slot : 0, name);
            return true;
        }

        // Nothing has changed.
        public bool Same(DmrTalker other)
        {
            return SameCall(other) && Name == other.Name;
        }

        // The same call: the name the caller's radio sends, arriving a second
        // in, does not make another.
        public bool SameCall(DmrTalker other)
        {
            return other != null && Id == other.Id && To == other.To && Private == other.Private && Slot == other.Slot;
        }
    }

    // ----------------------------------------------------------------------

    public sealed class DmrCall
    {
        public const int NoSignal = int.MinValue;

        public DateTime StartUtc;
        public int Ms;                    // how long; while it goes, so far
        public int Id;                    // the caller's DMR ID
        public int To;                    // the talk group, or the ID a private call is for
        public bool Private;
        public bool ForMe;                // a private call to this radio's own DMR ID
        public int Slot;                  // 1 or 2; 0 not known
        public int ColourCode = -1;
        public long FrequencyHz;
        public string Channel = "";       // the channel's name as the radio said it, or VFO A / VFO B
        public int Zone = -2;             // the zone the radio was in, -1 on its VFO; -2 not known (a call kept before 1.18)
        public int ChannelNumber;         // the channel's number in the codeplug; 0 on the VFO and when not known
        public long TxHz;                 // the frequency the radio would have answered on (a repeater's input); 0 not known
        public string RadioName = "";     // the radio's name for the caller; "" when it had only the number
        public int Dbm = NoSignal;        // the strongest reading of the radio's meter while it lasted
        public bool Going;                // the station is talking now

        public bool HasSignal { get { return Dbm != NoSignal; } }

        public DateTime EndUtc { get { return StartUtc.AddMilliseconds(Ms); } }

        // Names the call wherever it goes (the API, the window's deletes): its
        // start to the millisecond and the caller.
        public string Key
        {
            get { return StartUtc.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + "-" + Id.ToString(CultureInfo.InvariantCulture); }
        }

        public DmrCall Copy()
        {
            return (DmrCall)MemberwiseClone();
        }
    }

    // ----------------------------------------------------------------------

    public sealed class DmrCallTracker
    {
        public const int LightOffEndMs = 2000;  // the receive light off this long: the call is over, whatever the radio said
        public const int CallEndLagMs = 1200;   // CALL end comes this long after the voice stops: the radio's second (its caller beep's), and the link's 0.2 s

        private readonly IClock clock;
        private readonly string dataFolder;
        private DmrCall current;
        private DmrTalker talker;
        private long startedAt;
        private long lightOffSince = -1;
        private int zone;
        private int channel;
        private string mode = "";
        private DateTime lastStartUtc = DateTime.MinValue;

        public DmrCallTracker(string dataFolder, IClock clock)
        {
            this.dataFolder = dataFolder;
            this.clock = clock;
        }

        // A call has begun, has changed (the caller's name has come, or its
        // signal is stronger), or has ended. Each is given a copy.
        public event Action<DmrCall> Began;
        public event Action<DmrCall> Changed;
        public event Action<DmrCall> Ended;
        public event Action<string> Detail;

        // The call going now, a copy; null when nobody is talking.
        public DmrCall Current
        {
            get
            {
                if (current == null)
                {
                    return null;
                }
                DmrCall c = current.Copy();
                c.Ms = (int)Math.Max(0, clock.NowMs - startedAt);
                return c;
            }
        }

        // The radio's CALL, and where the radio is as it comes: the INFO for
        // a channel a scan has stopped on comes before it.
        public void OnCall(DmrTalker said, RadioStatus radio, RadioMeter meter)
        {
            if (said == null)
            {
                End(CallEndLagMs);
                return;
            }
            if (current != null && said.SameCall(talker))
            {
                if (said.Name != talker.Name)
                {
                    talker = said;
                    current.RadioName = said.Name;
                    Changed?.Invoke(Current);
                }
                return;
            }
            End();

            talker = said;
            startedAt = clock.NowMs;
            lightOffSince = -1;
            DateTime now = DateTime.UtcNow;
            var start = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc); // as dmr.log keeps it
            if (start <= lastStartUtc)
            {
                start = lastStartUtc.AddMilliseconds(1); // each call's start, and so its key, its own, whatever the PC's clock does
            }
            lastStartUtc = start;
            current = new DmrCall
            {
                StartUtc = start,
                Id = said.Id,
                To = said.To,
                Private = said.Private,
                ForMe = said.Private && radio != null && radio.MyDmrId != 0 && said.To == radio.MyDmrId,
                Slot = (said.Slot != 0) ? said.Slot : ((radio != null) ? radio.Slot : 0),
                ColourCode = (radio != null) ? radio.ColourCode : -1,
                FrequencyHz = (radio != null) ? radio.FrequencyHz : 0,
                Channel = (radio != null) ? radio.ChannelName : "",
                Zone = (radio != null) ? radio.Zone : -2,
                ChannelNumber = (radio != null && radio.Zone >= 0) ? radio.Channel : 0,
                TxHz = (radio == null) ? 0 : (radio.TxHz > 0) ? radio.TxHz : radio.FrequencyHz,
                RadioName = said.Name,
                Going = true,
            };
            zone = (radio != null) ? radio.Zone : -2;
            channel = (radio != null) ? radio.Channel : 0;
            mode = (radio != null) ? radio.Mode : "";
            if (meter != null && meter.Receiving)
            {
                current.Dbm = meter.Dbm;
            }
            Began?.Invoke(Current);
        }

        // Where the radio is: another channel, frequency or mode ends the call.
        public void OnRadio(RadioStatus radio)
        {
            if (current == null || radio == null)
            {
                return;
            }
            if (radio.FrequencyHz != current.FrequencyHz || radio.Mode != mode || radio.Zone != zone || radio.Channel != channel)
            {
                End();
            }
        }

        // The radio's lights and meter: the call ends when it transmits, and
        // when the receive light has been off for LightOffEndMs; its signal is
        // the strongest reading while the light is on.
        public void OnMeter(RadioMeter meter)
        {
            if (current == null || meter == null)
            {
                return;
            }
            if (meter.Transmitting)
            {
                End();
                return;
            }
            if (meter.Receiving)
            {
                lightOffSince = -1;
                if (meter.Dbm > current.Dbm)
                {
                    current.Dbm = meter.Dbm;
                }
            }
            else if (lightOffSince < 0)
            {
                lightOffSince = clock.NowMs;
            }
        }

        // Each pass of the link's thread.
        public void Tick()
        {
            if (current != null && lightOffSince >= 0 && clock.NowMs - lightOffSince >= LightOffEndMs)
            {
                End((int)(clock.NowMs - lightOffSince));
            }
        }

        // The call going is over: it ended lagMs ago.
        public void End(int lagMs = 0)
        {
            if (current == null)
            {
                return;
            }
            DmrCall done = Current;
            done.Ms = Math.Max(Math.Min(done.Ms, 1000), done.Ms - lagMs); // never less than a second it was told of, or than it lasted
            done.Going = false;
            current = null;
            talker = null;
            if (dataFolder != null)
            {
                string problem = DmrCallList.Append(dataFolder, done);
                if (problem != null)
                {
                    Detail?.Invoke("A DMR call could not be written to " + DmrCallList.FileName + ": " + problem);
                }
            }
            Ended?.Invoke(done);
        }
    }

    // ----------------------------------------------------------------------

    public sealed class DmrCallList
    {
        public const string FileName = "dmr.log";
        public const int MostKept = 50000;     // the oldest go when there are more
        public const int TrimTo = 49000;       // and this many are left, so that the file is not written again for every call

        // dmr.log is added to by the tracker on the link's thread and written
        // again by the window when calls are deleted.
        private static readonly object fileGate = new object();

        private readonly List<DmrCall> items = new List<DmrCall>();   // oldest first
        private readonly string path;

        public DmrCallList(string dataFolder)
        {
            path = Path.Combine(dataFolder, FileName);
        }

        public int Count { get { return items.Count; } }

        // Newest first.
        public List<DmrCall> Items
        {
            get
            {
                var list = new List<DmrCall>(items);
                list.Reverse();
                return list;
            }
        }

        public DmrCall Find(string key)
        {
            return items.Find(c => c.Key == key);
        }

        // The calls in dmr.log. Null, or why it could not be read.
        public string Load()
        {
            items.Clear();
            try
            {
                string[] lines;
                lock (fileGate)
                {
                    if (!File.Exists(path))
                    {
                        return null;
                    }
                    lines = File.ReadAllLines(path, Encoding.UTF8);
                }
                foreach (string line in lines)
                {
                    DmrCall c = Parse(line);
                    if (c != null)
                    {
                        items.Add(c);
                    }
                }
                items.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));
                return Trim();
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // A call the tracker has ended, and already written to the file.
        // Null, or why the oldest could not be let go.
        public string Add(DmrCall call)
        {
            items.Add(call);
            return Trim();
        }

        // Its line in dmr.log, from the tracker. Null, or why not.
        public static string Append(string dataFolder, DmrCall call)
        {
            try
            {
                lock (fileGate)
                {
                    Directory.CreateDirectory(dataFolder);
                    File.AppendAllText(Path.Combine(dataFolder, FileName), Line(call) + "\r\n", Encoding.UTF8);
                }
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // The calls taken out of the list and the file: how many. problem is
        // null, or why the file could not be written.
        public int Delete(ICollection<DmrCall> calls, out string problem)
        {
            var keys = new HashSet<string>();
            foreach (DmrCall c in calls)
            {
                keys.Add(c.Key);
            }
            int before = items.Count;
            items.RemoveAll(c => keys.Contains(c.Key));
            problem = Rewrite();
            return before - items.Count;
        }

        private string Trim()
        {
            if (items.Count <= MostKept)
            {
                return null;
            }
            items.RemoveRange(0, items.Count - TrimTo);
            return Rewrite();
        }

        private string Rewrite()
        {
            try
            {
                var lines = new List<string>(items.Count);
                foreach (DmrCall c in items)
                {
                    lines.Add(Line(c));
                }
                lock (fileGate)
                {
                    File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
                }
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // When it began (UTC), how long, the caller, tg or pc (pcme: a private
        // call to this radio), the talk group or ID called, the slot, the
        // colour code, the frequency, the strongest signal ("" not known), the
        // channel's name, and the radio's name for the caller, which may hold
        // spaces. Since 1.18 three more, so that the radio can be put back
        // where the call was heard: the zone (-1 the VFO), the channel's
        // number in the codeplug, and the frequency the radio transmitted on
        // there. Tab-separated; a later version may add fields after.
        private static string Line(DmrCall c)
        {
            return string.Join("\t", new[]
            {
                c.StartUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                c.Ms.ToString(CultureInfo.InvariantCulture),
                c.Id.ToString(CultureInfo.InvariantCulture),
                c.Private ? (c.ForMe ? "pcme" : "pc") : "tg",
                c.To.ToString(CultureInfo.InvariantCulture),
                c.Slot.ToString(CultureInfo.InvariantCulture),
                c.ColourCode.ToString(CultureInfo.InvariantCulture),
                c.FrequencyHz.ToString(CultureInfo.InvariantCulture),
                c.HasSignal ? c.Dbm.ToString(CultureInfo.InvariantCulture) : "",
                Clean(c.Channel),
                Clean(c.RadioName),
                c.Zone.ToString(CultureInfo.InvariantCulture),
                c.ChannelNumber.ToString(CultureInfo.InvariantCulture),
                c.TxHz.ToString(CultureInfo.InvariantCulture),
            });
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        internal static DmrCall Parse(string line)
        {
            string[] f = line.Split('\t');
            DateTime start;
            int ms, id, to, slot, cc, dbm;
            long hz;
            if (f.Length < 11 ||
                !DateTime.TryParseExact(f[0], "yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out start) ||
                !int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out ms) ||
                !int.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                (f[3] != "tg" && f[3] != "pc" && f[3] != "pcme") ||
                !int.TryParse(f[4], NumberStyles.None, CultureInfo.InvariantCulture, out to) ||
                !int.TryParse(f[5], NumberStyles.None, CultureInfo.InvariantCulture, out slot) ||
                !int.TryParse(f[6], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out cc) ||
                !long.TryParse(f[7], NumberStyles.None, CultureInfo.InvariantCulture, out hz) ||
                id <= 0 || id > DmrTalker.MaxId || to <= 0 || to > DmrTalker.MaxId)
            {
                return null;
            }
            int zone = -2, number = 0;
            long txHz = 0;
            if (f.Length < 14 ||
                !int.TryParse(f[11], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out zone) ||
                !int.TryParse(f[12], NumberStyles.None, CultureInfo.InvariantCulture, out number) ||
                !long.TryParse(f[13], NumberStyles.None, CultureInfo.InvariantCulture, out txHz))
            {
                zone = -2; // a call kept before 1.18: where it was heard is known by the channel's name and frequency alone
                number = 0;
                txHz = 0;
            }
            return new DmrCall
            {
                StartUtc = start,
                Ms = ms,
                Id = id,
                Private = f[3] != "tg",
                ForMe = f[3] == "pcme",
                To = to,
                Slot = slot,
                ColourCode = cc,
                FrequencyHz = hz,
                Dbm = int.TryParse(f[8], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out dbm) ? dbm : DmrCall.NoSignal,
                Channel = f[9],
                RadioName = f[10],
                Zone = zone,
                ChannelNumber = number,
                TxHz = txHz,
            };
        }
    }

    // ----------------------------------------------------------------------

    // A call and a caller as the API gives them (docs/api.md): names looked
    // up as the DMR page shows them.
    public static class DmrJson
    {
        // known: what the names list says of the caller, null when nothing;
        // radioTgName: the radio's own name for the talk group, "" for none;
        // recordingFile: the call's recording, null when none.
        public static JsonObject Call(DmrCall c, DmrIdRecord known, string radioTgName, string recordingFile)
        {
            string callsign = DmrNaming.Callsign(known, c.RadioName);
            return new JsonObject
            {
                { "key", c.Key },
                { "start", c.StartUtc },
                { "ms", c.Ms },
                { "talking", c.Going },
                { "id", c.Id },
                { "callsign", (callsign.Length > 0) ? callsign : null },
                { "name", DmrNaming.Name(known, c.RadioName) },
                { "caller", DmrNaming.Caller(known, c.RadioName, c.Id) },
                { "from", DmrNaming.From(known) },
                { "radioName", c.RadioName },
                { "private", c.Private },
                { "forMe", c.ForMe },
                { "talkGroup", c.Private ? null : (object)c.To },
                { "to", c.To },
                { "talkGroupName", c.Private ? null : DmrNaming.TalkGroupName(c.To, radioTgName) },
                { "slot", (c.Slot > 0) ? (object)c.Slot : null },
                { "colourCode", (c.ColourCode >= 0) ? (object)c.ColourCode : null },
                { "frequencyHz", c.FrequencyHz },
                { "channel", c.Channel },
                { "dbm", c.HasSignal ? (object)c.Dbm : null },
                { "recording", recordingFile },
            };
        }

        // What the names list says of an ID; known is null when it says nothing.
        public static JsonObject Caller(int id, DmrIdRecord known)
        {
            return new JsonObject
            {
                { "id", id },
                { "known", known != null },
                { "callsign", (known != null) ? known.Callsign : null },
                { "firstName", (known != null) ? known.FirstName : null },
                { "lastName", (known != null) ? known.LastName : null },
                { "city", (known != null) ? known.City : null },
                { "state", (known != null) ? known.State : null },
                { "country", (known != null) ? known.Country : null },
                { "from", DmrNaming.From(known) },
            };
        }
    }

    // ----------------------------------------------------------------------

    // What the window and the API show for a caller and a talk group. The
    // names list first (callsign, first name, town), then the name the radio
    // gave (its contacts, its own ID list, the talker alias), then the number.
    public static class DmrNaming
    {
        // "W7ABC".
        public static string Callsign(DmrIdRecord known, string radioName)
        {
            if (known != null && known.Callsign.Length > 0)
            {
                return known.Callsign;
            }
            string first, rest;
            Split(radioName, out first, out rest);
            return first;
        }

        // "Kevin": the first name in the names list, or what the radio's name
        // has after its callsign.
        public static string Name(DmrIdRecord known, string radioName)
        {
            if (known != null)
            {
                return known.FirstName;
            }
            string first, rest;
            Split(radioName, out first, out rest);
            return rest;
        }

        // "W7ABC Kevin", the radio's name for them, or "ID 3104123".
        public static string Caller(DmrIdRecord known, string radioName, int id)
        {
            if (known != null && known.Callsign.Length > 0)
            {
                return (known.FirstName.Length > 0) ? known.Callsign + " " + known.FirstName : known.Callsign;
            }
            return (radioName ?? "").Trim().Length > 0 ? radioName.Trim() : IdText(id);
        }

        public static string IdText(int id)
        {
            return "ID " + id.ToString(CultureInfo.InvariantCulture);
        }

        // The town and the state in the United States and Canada, the town and
        // the country elsewhere: "Phoenix, Arizona", "Cornwall, Ontario",
        // "Berlin, Germany". "" when the list does not say.
        public static string From(DmrIdRecord known)
        {
            if (known == null)
            {
                return "";
            }
            bool northAmerica = known.Country == "United States" || known.Country == "Canada";
            string second = northAmerica ? known.State : known.Country;
            if (known.City.Length > 0 && second.Length > 0)
            {
                return known.City + ", " + second;
            }
            return (known.City.Length > 0) ? known.City : second;
        }

        // A talk group's name: the radio's own (from its TG lists), unless it
        // is only "TG 3104", then the built-in table's, then "TG 3104".
        public static string TalkGroupName(int number, string radioName)
        {
            string tg = "TG " + number.ToString(CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(radioName) && radioName.Trim() != tg)
            {
                return radioName.Trim();
            }
            string table = TalkGroupNames.For(number);
            return (table.Length > 0) ? table : tg;
        }

        // A call's talk group as the lists show it: "Arizona 3104"; a
        // private call "Private to you", or "Private to 3104999".
        public static string CallTalkGroup(DmrCall c, string radioTgName)
        {
            if (c.Private)
            {
                return c.ForMe ? "Private to you" : "Private to " + c.To.ToString(CultureInfo.InvariantCulture);
            }
            return TalkGroup(c.To, radioTgName);
        }

        // The words looked for by a search: callsign, name, place, talk
        // group, channel and the ID, in small letters.
        public static string SearchText(DmrCall c, DmrIdRecord known, string radioTgName)
        {
            var sb = new StringBuilder();
            sb.Append(Callsign(known, c.RadioName)).Append(' ').Append(Name(known, c.RadioName)).Append(' ');
            if (known != null)
            {
                sb.Append(known.LastName).Append(' ').Append(known.City).Append(' ').Append(known.State).Append(' ').Append(known.Country).Append(' ');
            }
            sb.Append(c.RadioName).Append(' ').Append(CallTalkGroup(c, radioTgName)).Append(' ').Append(c.Channel).Append(' ')
              .Append(c.Id.ToString(CultureInfo.InvariantCulture));
            return sb.ToString().ToLowerInvariant();
        }

        // True when every word of what was typed is in text (SearchText).
        public static bool Matches(string text, string typed)
        {
            foreach (string word in (typed ?? "").ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (text.IndexOf(word, StringComparison.Ordinal) < 0)
                {
                    return false;
                }
            }
            return true;
        }

        // "Arizona 3104", "TG 31337": the name with the number after it.
        public static string TalkGroup(int number, string radioName)
        {
            string name = TalkGroupName(number, radioName);
            string n = number.ToString(CultureInfo.InvariantCulture);
            return name.StartsWith("TG ", StringComparison.Ordinal) && name.Substring(3) == n ? name : name + " " + n;
        }

        // A radio's name split as "W7ABC" and "Kevin" when it starts with a
        // callsign; otherwise "" and the whole of it.
        private static void Split(string radioName, out string callsign, out string rest)
        {
            string text = (radioName ?? "").Trim();
            int space = text.IndexOf(' ');
            string first = (space > 0) ? text.Substring(0, space) : text;
            if (Qrz.Callsign(first) != null && first.IndexOf('-') < 0)
            {
                callsign = first.ToUpperInvariant();
                rest = (space > 0) ? text.Substring(space + 1).Trim() : "";
            }
            else
            {
                callsign = "";
                rest = text;
            }
        }
    }
}
