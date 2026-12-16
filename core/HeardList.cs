// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Heard page: one row per station, the newest first; behind it every
// packet received (as many as MaxPackets), for the Packets page and a
// station's history. And the file that keeps every packet received, so that
// all of it is still there the next time the program starts.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class HeardStation
    {
        public string Call { get; internal set; }        // W7ABC-9
        public DateTime LastHeardUtc { get; internal set; }
        public string What { get; internal set; }        // Position, Weather, Message to ...
        public string Via { get; internal set; }         // the digipeater it came through, or "direct"
        public string LastText { get; internal set; }    // the information field of its last packet
        public AprsDecoded LastDecoded { get; internal set; }
        public AprsPosition Position { get; internal set; } // where it last said it was; null if it never has
        public DateTime PositionUtc { get; internal set; }
        public int Count { get; internal set; }
        public HeardOn LastOn { get; internal set; } = HeardOn.Unknown; // where the radio was for its last packet

        // The voice frequency it names in its comment or status (VoiceChannel);
        // null when none. Kept until a newer packet of the same kind says
        // something else without one.
        public VoiceChannel Voice { get; internal set; }
        internal string VoiceKind;
        internal DateTime VoiceUtc;

        // When it last sent each kind of packet (Aprs.KindOf): Position, Weather, Telemetry...
        internal readonly Dictionary<string, DateTime> KindsUtc = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        public ICollection<string> Kinds { get { return KindsUtc.Keys; } }

        // Its packets with a position of its own, for Travel; the last MaxFixes.
        internal const int MaxFixes = 5000;
        internal readonly List<PacketRecord> Fixes = new List<PacketRecord>();
        private Travel travel;
        private bool travelKnown;

        // How it has been moving (Travel); null with fewer than two positions.
        // Worked out again after each new position.
        public Travel Travel
        {
            get
            {
                if (!travelKnown)
                {
                    travel = Travel.Of(Fixes);
                    travelKnown = true;
                }
                return travel;
            }
        }

        internal void AddFix(PacketRecord p)
        {
            Fixes.Add(p);
            if (Fixes.Count > MaxFixes)
            {
                Fixes.RemoveRange(0, Fixes.Count - MaxFixes);   // the history file is read oldest first
            }
            travelKnown = false;
        }

        // When it last sent this kind of packet; DateTime.MinValue for never.
        public DateTime SentUtc(string kind)
        {
            DateTime t;
            return KindsUtc.TryGetValue(kind ?? "", out t) ? t : DateTime.MinValue;
        }
    }

    // Where the radio was when a packet came in: its frequency, and the
    // channel as its screen names it; and how strongly it heard it. Packets
    // kept before version 1.12 do not have the first, those before 1.14 the
    // second, and neither do any heard while not connected.
    public sealed class HeardOn
    {
        public static readonly HeardOn Unknown = new HeardOn(0, 0, "");

        public HeardOn(long frequencyHz, int number, string channel, int? dbm = null)
        {
            FrequencyHz = Math.Max(0, frequencyHz);
            Number = (number > 0 && number <= 1024) ? number : 0;
            Channel = (channel ?? "").Trim();
            Dbm = (dbm.HasValue && dbm.Value >= -200 && dbm.Value <= 50) ? dbm : null;
        }

        public long FrequencyHz { get; }
        public int Number { get; }        // as the radio's screen gives it (Ch:); 0 on the VFO, or when the radio does not say
        public string Channel { get; }    // the channel's name, or VFO A / VFO B; "" when the radio does not say

        // The radio's meter while the packet was on the air, its strongest
        // reading (SIG, from the firmware of 9 December 2026). For a packet
        // that came through a digipeater, the digipeater's signal. Null: not known.
        public int? Dbm { get; }

        public bool Known { get { return FrequencyHz > 0; } }

        public static HeardOn From(RadioStatus radio, int? dbm = null)
        {
            if (radio == null || radio.FrequencyHz <= 0)
            {
                return dbm.HasValue ? new HeardOn(0, 0, "", dbm) : Unknown;
            }
            return new HeardOn(radio.FrequencyHz, radio.IsVfo ? 0 : radio.ChannelShown, radio.ChannelName, dbm);
        }

        // "144.390 MHz"
        public string FrequencyText
        {
            get { return Known ? (FrequencyHz / 1000000m).ToString("0.000##", CultureInfo.InvariantCulture) + " MHz" : ""; }
        }

        // "CH 3 APRS 2M", "CH 3", "APRS 2M", "VFO A"; "" when not known.
        public string ChannelText
        {
            get
            {
                if (Number > 0)
                {
                    return "CH " + Number.ToString(CultureInfo.InvariantCulture) + ((Channel.Length > 0) ? " " + Channel : "");
                }
                return Channel;
            }
        }

        // "144.390 MHz, CH 3 APRS 2M"; "" when not known.
        public string Text
        {
            get
            {
                if (!Known)
                {
                    return "";
                }
                string channel = ChannelText;
                return (channel.Length > 0) ? FrequencyText + ", " + channel : FrequencyText;
            }
        }

        // "144.390 MHz, CH 3": short enough for a column.
        public string ShortText
        {
            get
            {
                if (!Known)
                {
                    return "";
                }
                if (Number > 0)
                {
                    return FrequencyText + ", CH " + Number.ToString(CultureInfo.InvariantCulture);
                }
                return (Channel.StartsWith("VFO", StringComparison.Ordinal)) ? FrequencyText + ", " + Channel : FrequencyText;
            }
        }
    }

    // One packet as it was received.
    public sealed class PacketRecord
    {
        internal PacketRecord(DateTime whenUtc, Ax25Frame frame, HeardOn on)
        {
            WhenUtc = whenUtc;
            Frame = frame;
            On = on ?? HeardOn.Unknown;
            Decoded = AprsDecoded.Parse(frame);
            Ax25Address via = frame.HeardVia;
            Via = (via != null) ? via.ToString() : "direct";
        }

        public DateTime WhenUtc { get; }
        public Ax25Frame Frame { get; }
        public AprsDecoded Decoded { get; }
        public string Via { get; }
        public HeardOn On { get; }        // where the radio was; never null, HeardOn.Unknown when not known
        public string From { get { return Frame.Source.ToString(); } }

        // Heard straight from the station that sent it, no digipeater between.
        public bool Direct { get { return Frame.HeardVia == null; } }

        // The path as APRS programs print it: WIDE1-1,W7MOT-3*,WIDE2-1
        public string PathText
        {
            get
            {
                var sb = new StringBuilder();
                foreach (Ax25Address a in Frame.Path)
                {
                    if (sb.Length > 0)
                    {
                        sb.Append(',');
                    }
                    sb.Append(a).Append(a.Repeated ? "*" : "");
                }
                return sb.ToString();
            }
        }
    }

    // How a station was heard over a time (HeardList.Receptions).
    public sealed class Reception
    {
        public bool Direct;          // at least one packet came straight from it
        public int? BestDirectDbm;   // the strongest of those, when the radio said
        public PacketRecord Last;    // its newest packet in the time
        public bool LastDirect;      // that packet was heard straight from it too: a digipeater's
                                     // repeat of it is the same packet, heard direct a moment before

        // What the card and the marker show: the strongest direct reading;
        // with none direct, the last packet's, which is the digipeater's.
        public int? Dbm { get { return Direct ? BestDirectDbm : Last.On.Dbm; } }
    }

    public sealed class HeardList
    {
        public const int MaxPackets = 20000;

        // A digipeater repeats a packet within seconds; APRS treats the same
        // text from the same station within 30 seconds as the same packet.
        private const int RepeatSeconds = 30;

        private readonly Dictionary<string, HeardStation> byCall = new Dictionary<string, HeardStation>(StringComparer.OrdinalIgnoreCase);
        private readonly List<PacketRecord> packets = new List<PacketRecord>();

        public int Count { get { return byCall.Count; } }

        // Every packet kept, oldest first.
        public IList<PacketRecord> Packets { get { return packets.AsReadOnly(); } }

        // Takes in a packet. Returns the station's row, new or updated.
        // on: where the radio was when it came in; null when not known.
        public HeardStation Add(Ax25Frame frame, DateTime whenUtc, string myCall, HeardOn on = null)
        {
            var record = new PacketRecord(whenUtc, frame, on);
            // The history file is read oldest first, and new packets come after it.
            int at = packets.Count;
            while (at > 0 && packets[at - 1].WhenUtc > whenUtc)
            {
                at--;
            }
            packets.Insert(at, record);
            if (packets.Count > MaxPackets)
            {
                packets.RemoveRange(0, packets.Count - MaxPackets);
            }

            string call = frame.Source.ToString();
            HeardStation s;
            if (!byCall.TryGetValue(call, out s))
            {
                s = new HeardStation { Call = call };
                byCall[call] = s;
            }

            // A packet from the history file can be older than one already in.
            if (s.Count == 0 || whenUtc >= s.LastHeardUtc)
            {
                string info = frame.InfoText;
                s.LastHeardUtc = whenUtc;
                s.What = Aprs.Describe(info, myCall);
                s.Via = record.Via;
                s.LastText = info;
                s.LastDecoded = record.Decoded;
                s.LastOn = record.On;
            }

            string kind = Aprs.KindOf(Aprs.Describe(frame.InfoText, null));
            DateTime before;
            if (!s.KindsUtc.TryGetValue(kind, out before) || whenUtc > before)
            {
                s.KindsUtc[kind] = whenUtc;
            }

            // An object or an item is somewhere else than the station that sends it.
            // So is the station inside a third-party packet (}...): a gateway
            // passing on another station's packet, from the internet or from
            // another band; the place and the voice frequency are that one's,
            // not the gateway's (KI6RVO-2 put in Turkey, 9 December 2026).
            AprsDecoded d = record.Decoded;
            if (Aprs.IsThirdParty(frame.InfoText))
            {
                d = null;
            }
            if (d != null && d.ObjectName == null && (d.Kind == "Position" || d.Kind == "Status" || d.Kind == "Weather") &&
                !string.IsNullOrWhiteSpace(d.Comment) && whenUtc >= s.VoiceUtc)
            {
                VoiceChannel voice = VoiceChannel.Find(d.Comment, record.On.FrequencyHz);
                if (voice != null || s.VoiceKind == d.Kind)
                {
                    s.Voice = voice;
                    s.VoiceKind = d.Kind;
                    s.VoiceUtc = whenUtc;
                }
            }
            if (d != null && d.Position != null && d.ObjectName == null)
            {
                s.AddFix(record);
            }
            if (d != null && d.Position != null && d.ObjectName == null && (s.Position == null || whenUtc >= s.PositionUtc))
            {
                s.Position = d.Position;
                s.PositionUtc = whenUtc;
            }
            s.Count++;
            return s;
        }

        // How each station was heard since a time (DateTime.MinValue: in every
        // packet kept): whether any packet came straight from it, the strongest
        // of those, and the last packet. One pass, the newest first.
        public Dictionary<string, Reception> Receptions(DateTime sinceUtc)
        {
            var result = new Dictionary<string, Reception>(StringComparer.OrdinalIgnoreCase);
            for (int i = packets.Count - 1; i >= 0; i--)
            {
                PacketRecord p = packets[i];
                if (p.WhenUtc < sinceUtc)
                {
                    break;
                }
                Reception r;
                result.TryGetValue(p.From, out r);
                result[p.From] = Heard(r, p);
            }
            return result;
        }

        // How one station was heard from one time to another, by the same
        // rules: its packets in that time, and a digipeater's repeats of them
        // that came just after it (not the next packet it sent). Null: none kept.
        public Reception ReceptionOf(string call, DateTime fromUtc, DateTime toUtc)
        {
            DateTime end = toUtc.AddSeconds(RepeatSeconds);
            var inTime = new List<PacketRecord>();
            var texts = new HashSet<string>(StringComparer.Ordinal);
            for (int i = packets.Count - 1; i >= 0 && packets[i].WhenUtc >= fromUtc; i--)
            {
                PacketRecord p = packets[i];
                if (p.WhenUtc <= end && string.Equals(p.From, call, StringComparison.OrdinalIgnoreCase))
                {
                    inTime.Add(p);
                    if (p.WhenUtc <= toUtc)
                    {
                        texts.Add(p.Frame.InfoText);
                    }
                }
            }
            Reception r = null;
            foreach (PacketRecord p in inTime)   // the newest first, as above
            {
                if (p.WhenUtc <= toUtc || texts.Contains(p.Frame.InfoText))
                {
                    r = Heard(r, p);
                }
            }
            return r;
        }

        // A packet added to how its station was heard, the newest first:
        // direct wins, with the strongest direct reading.
        private static Reception Heard(Reception r, PacketRecord p)
        {
            if (r == null)
            {
                r = new Reception { Last = p, LastDirect = p.Direct };
            }
            else if (!r.LastDirect && p.Direct && (r.Last.WhenUtc - p.WhenUtc).TotalSeconds <= RepeatSeconds &&
                     p.Frame.InfoText == r.Last.Frame.InfoText)
            {
                r.LastDirect = true;
            }
            if (p.Direct)
            {
                r.Direct = true;
                if (p.On.Dbm.HasValue && (!r.BestDirectDbm.HasValue || p.On.Dbm.Value > r.BestDirectDbm.Value))
                {
                    r.BestDirectDbm = p.On.Dbm;
                }
            }
            return r;
        }

        // A station's packets, the newest first.
        public List<PacketRecord> PacketsFrom(string call)
        {
            var list = new List<PacketRecord>();
            for (int i = packets.Count - 1; i >= 0; i--)
            {
                if (string.Equals(packets[i].From, call, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(packets[i]);
                }
            }
            return list;
        }

        public HeardStation Find(string call)
        {
            HeardStation s;
            return byCall.TryGetValue(call ?? "", out s) ? s : null;
        }

        // What a packet says, in words: a weather report, an object and what it
        // says, the comment, the message.
        public static string DetailsText(AprsDecoded d, bool metric, bool? celsius = null)
        {
            if (d == null)
            {
                return "";
            }
            string text = d.Comment ?? "";
            if (d.Weather != null)
            {
                string w = d.Weather.Summary(metric, celsius);
                if (w.Length > 0)
                {
                    text = (text.Length > 0) ? w + ". " + text : w;
                }
            }
            if (d.ObjectName != null)
            {
                text = d.ObjectName + (d.ObjectKilled ? " (removed)" : "") + ((text.Length > 0) ? ": " + text : "");
            }
            return text;
        }

        // What a packet says, as the Packets page and its CSV file show it: a
        // message also says whom it is for.
        public static string PacketText(AprsDecoded d, bool metric, bool? celsius = null)
        {
            string text = DetailsText(d, metric, celsius);
            if (d != null && d.Kind == "Message" && !string.IsNullOrEmpty(d.Addressee))
            {
                text = "To " + d.Addressee + ": " + text;
            }
            return text;
        }

        // "What it sent" again for every station, for this station's callsign:
        // learned after the packets came in (the history file is read before
        // the radio is connected), or changed. "Message for you" depends on it.
        public void Redescribe(string myCall)
        {
            foreach (HeardStation s in byCall.Values)
            {
                s.What = Aprs.Describe(s.LastText, myCall);
            }
        }

        // Every station, the most recently heard first.
        public List<HeardStation> Stations()
        {
            var list = new List<HeardStation>(byCall.Values);
            list.Sort((a, b) =>
            {
                int c = b.LastHeardUtc.CompareTo(a.LastHeardUtc);
                return (c != 0) ? c : string.CompareOrdinal(a.Call, b.Call);
            });
            return list;
        }

        public void Clear()
        {
            byCall.Clear();
            packets.Clear();
        }

        // "just now", "5 min ago", "2 h 10 min ago", "3 days ago"
        public static string AgoText(TimeSpan ago)
        {
            if (ago.TotalMinutes < 1)
            {
                return "just now";
            }
            if (ago.TotalHours < 1)
            {
                return ((int)ago.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min ago";
            }
            if (ago.TotalDays < 1)
            {
                int h = (int)ago.TotalHours;
                int m = ago.Minutes;
                return h.ToString(CultureInfo.InvariantCulture) + " h" + ((m > 0) ? " " + m.ToString(CultureInfo.InvariantCulture) + " min" : "") + " ago";
            }
            int d = (int)ago.TotalDays;
            return d.ToString(CultureInfo.InvariantCulture) + ((d == 1) ? " day ago" : " days ago");
        }
    }

    // Every packet received, one line each:
    //   2026-12-05 21:30:12Z <tab> the frame in hex <tab> the packet as text
    // The hex is what is read back; the text is for a person opening the file.
    // When the file passes MaxBytes, the older half goes.
    // A packet as the history file kept it.
    public sealed class LoggedPacket
    {
        public LoggedPacket(DateTime whenUtc, Ax25Frame frame, HeardOn on)
        {
            WhenUtc = whenUtc;
            Frame = frame;
            On = on ?? HeardOn.Unknown;
        }

        public DateTime WhenUtc { get; }
        public Ax25Frame Frame { get; }
        public HeardOn On { get; }
    }

    public sealed class PacketLog
    {
        public const long MaxBytes = 4 * 1024 * 1024;
        public const string FileName = "heard.log";

        private readonly string path;

        public PacketLog(string folder)
        {
            path = System.IO.Path.Combine(folder, FileName);
        }

        public string FilePath { get { return path; } }

        // A line: the time, the bytes, the packet as text, then (from 1.12)
        // the frequency in Hz, the channel's number and its name, then (from
        // 1.14) the signal in dBm. Versions before 1.12 read only the first
        // two, and 1.12 and 1.13 the first six, so they still read the file.
        public void Append(DateTime whenUtc, byte[] frame, Ax25Frame decoded, HeardOn on = null)
        {
            var line = new StringBuilder();
            line.Append(whenUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("Z\t");
            foreach (byte b in frame)
            {
                line.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            line.Append('\t').Append(Printable(decoded.ToString()));
            if (on != null && (on.Known || on.Dbm.HasValue))
            {
                line.Append('\t').Append(on.FrequencyHz.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(on.Number.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(Printable(on.Channel));
                if (on.Dbm.HasValue)
                {
                    line.Append('\t').Append(on.Dbm.Value.ToString(CultureInfo.InvariantCulture));
                }
            }
            line.Append("\r\n");

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.AppendAllText(path, line.ToString(), Encoding.UTF8);

            var info = new FileInfo(path);
            if (info.Length > MaxBytes)
            {
                Trim();
            }
        }

        // The packets in the file, oldest first: at most the last `most`.
        public List<LoggedPacket> Load(int most)
        {
            var result = new List<LoggedPacket>();
            if (!File.Exists(path))
            {
                return result;
            }

            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = Math.Max(0, lines.Length - most); i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\t');
                if (parts.Length < 2)
                {
                    continue;
                }

                DateTime when;
                if (!DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when))
                {
                    continue;
                }

                byte[] bytes = FromHex(parts[1]);
                Ax25Frame frame = (bytes != null) ? Ax25Frame.Decode(bytes) : null;
                if (frame != null)
                {
                    result.Add(new LoggedPacket(when, frame, ReadOn(parts)));
                }
            }
            return result;
        }

        // The frequency and channel after the packet's text, from 1.12; the
        // signal after them, from 1.14.
        private static HeardOn ReadOn(string[] parts)
        {
            long hz;
            int number, dbm = 0;
            if (parts.Length < 6
                || !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out hz)
                || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out number))
            {
                return HeardOn.Unknown;
            }
            bool strength = parts.Length >= 7 && int.TryParse(parts[6], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out dbm);
            return new HeardOn(hz, number, parts[5], strength ? (int?)dbm : null);
        }

        private void Trim()
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            var keep = new List<string>();
            for (int i = lines.Length / 2; i < lines.Length; i++)
            {
                keep.Add(lines[i]);
            }
            File.WriteAllLines(path, keep.ToArray(), Encoding.UTF8);
        }

        private static byte[] FromHex(string hex)
        {
            if ((hex.Length % 2) != 0)
            {
                return null;
            }
            byte[] b = new byte[hex.Length / 2];
            for (int i = 0; i < b.Length; i++)
            {
                if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b[i]))
                {
                    return null;
                }
            }
            return b;
        }

        // Control characters would break the line; they show as a dot.
        public static string Printable(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                sb.Append((c < ' ' || c == (char)0x7F) ? '.' : c);
            }
            return sb.ToString();
        }
    }
}
