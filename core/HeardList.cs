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
    }

    // One packet as it was received.
    public sealed class PacketRecord
    {
        internal PacketRecord(DateTime whenUtc, Ax25Frame frame)
        {
            WhenUtc = whenUtc;
            Frame = frame;
            Decoded = AprsDecoded.Parse(frame);
            Ax25Address via = frame.HeardVia;
            Via = (via != null) ? via.ToString() : "direct";
        }

        public DateTime WhenUtc { get; }
        public Ax25Frame Frame { get; }
        public AprsDecoded Decoded { get; }
        public string Via { get; }
        public string From { get { return Frame.Source.ToString(); } }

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

    public sealed class HeardList
    {
        public const int MaxPackets = 20000;

        private readonly Dictionary<string, HeardStation> byCall = new Dictionary<string, HeardStation>(StringComparer.OrdinalIgnoreCase);
        private readonly List<PacketRecord> packets = new List<PacketRecord>();

        public int Count { get { return byCall.Count; } }

        // Every packet kept, oldest first.
        public IList<PacketRecord> Packets { get { return packets.AsReadOnly(); } }

        // Takes in a packet. Returns the station's row, new or updated.
        public HeardStation Add(Ax25Frame frame, DateTime whenUtc, string myCall)
        {
            var record = new PacketRecord(whenUtc, frame);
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
            }

            // An object or an item is somewhere else than the station that sends it.
            AprsDecoded d = record.Decoded;
            if (d != null && d.Position != null && d.ObjectName == null && (s.Position == null || whenUtc >= s.PositionUtc))
            {
                s.Position = d.Position;
                s.PositionUtc = whenUtc;
            }
            s.Count++;
            return s;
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
        public static string DetailsText(AprsDecoded d, bool metric)
        {
            if (d == null)
            {
                return "";
            }
            string text = d.Comment ?? "";
            if (d.Weather != null)
            {
                string w = d.Weather.Summary(metric);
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
        public static string PacketText(AprsDecoded d, bool metric)
        {
            string text = DetailsText(d, metric);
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

        public void Append(DateTime whenUtc, byte[] frame, Ax25Frame decoded)
        {
            var line = new StringBuilder();
            line.Append(whenUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("Z\t");
            foreach (byte b in frame)
            {
                line.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            line.Append('\t').Append(Printable(decoded.ToString())).Append("\r\n");

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.AppendAllText(path, line.ToString(), Encoding.UTF8);

            var info = new FileInfo(path);
            if (info.Length > MaxBytes)
            {
                Trim();
            }
        }

        // The packets in the file, oldest first: at most the last `most`.
        public List<KeyValuePair<DateTime, Ax25Frame>> Load(int most)
        {
            var result = new List<KeyValuePair<DateTime, Ax25Frame>>();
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
                    result.Add(new KeyValuePair<DateTime, Ax25Frame>(when, frame));
                }
            }
            return result;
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
