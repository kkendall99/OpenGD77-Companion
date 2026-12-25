// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// DTMF and Morse the radio decoded (docs/development.md 4.2, CODE; link
// version 27): a log of each for every channel, opened from the channel's
// Edit window.
//
//   HeardCode       one code: when it began, the digits or the text, the
//                   strongest signal while it came in, and the channel.
//   HeardCodeList   the codes kept, in codes.log. Each is written as the link
//                   brings it, on the link's thread, so that one that comes as
//                   the program closes is kept; the list is the window's.
//
// The radio keeps what it decodes while this program is closed (the newest 64,
// until it is switched off) and hands it over at the next HELLO, each with how
// long ago it began: this PC's clock dates them, and the radio's need not be set.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public enum HeardCodeKind
    {
        Dtmf,
        Morse,
    }

    public sealed class HeardCode
    {
        public DateTime StartUtc;
        public HeardCodeKind Kind;
        public string Text = "";
        public int Dbm;
        public long FrequencyHz;      // the channel's receive frequency
        public int Zone = -1;         // the zone the radio was in, -1 on its VFO
        public int ChannelNumber;     // in the codeplug, 1 to 1024; 0 on the VFO
        public string Channel = "";

        public static string KindName(HeardCodeKind kind)
        {
            return (kind == HeardCodeKind.Morse) ? "Morse" : "DTMF";
        }

        // "CODE kind=dtmf age=2350 s=-97 freq=462675000 zone=0 ch=28 text=147*0# name=GMRS 675".
        // age: milliseconds since it began. Spaces in the text come as underscores.
        public static bool TryParse(string line, DateTime nowUtc, out HeardCode code)
        {
            code = null;
            if (line == null || !line.StartsWith("CODE ", StringComparison.Ordinal))
            {
                return false;
            }
            string name;
            Dictionary<string, string> f = RadioStatus.Fields(line, out name);
            string kind, text;
            if (!f.TryGetValue("kind", out kind) || (kind != "dtmf" && kind != "morse") ||
                !f.TryGetValue("text", out text) || text.Length == 0)
            {
                return false;
            }
            code = new HeardCode
            {
                StartUtc = nowUtc.AddMilliseconds(-Math.Max(0, RadioStatus.Number(f, "age"))),
                Kind = (kind == "morse") ? HeardCodeKind.Morse : HeardCodeKind.Dtmf,
                Text = text.Replace('_', ' '),
                Dbm = (int)RadioStatus.Number(f, "s"),
                FrequencyHz = RadioStatus.Number(f, "freq"),
                Zone = (int)RadioStatus.Number(f, "zone"),
                ChannelNumber = (int)RadioStatus.Number(f, "ch"),
                Channel = (name ?? "").Trim(),
            };
            return true;
        }

        // Whether it was heard on this channel. Two of its number, its name and
        // its frequency the same: a channel keeps its logs when it is renamed,
        // put on another frequency, or given another number by the CPS, and one
        // made later in a deleted channel's place does not take them over.
        public bool IsOf(int number, string name, long rxHz)
        {
            if (ChannelNumber <= 0)
            {
                return false; // the VFO's
            }
            int same = ((ChannelNumber == number) ? 1 : 0) + ((Channel == (name ?? "").Trim()) ? 1 : 0) + ((FrequencyHz == rxHz) ? 1 : 0);
            return same >= 2;
        }
    }

    public sealed class HeardCodeList
    {
        public const string FileName = "codes.log";
        public const int MostKept = 20000;     // the oldest go when there are more
        public const int TrimTo = 19000;       // and this many are left, so that the file is not written again for every code

        private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

        // Added to on the link's thread, written again by the window when codes are deleted.
        private static readonly object fileGate = new object();

        private readonly List<HeardCode> items = new List<HeardCode>();   // oldest first
        private readonly string path;

        public HeardCodeList(string dataFolder)
        {
            path = Path.Combine(dataFolder, FileName);
        }

        public int Count { get { return items.Count; } }

        // One kind's codes heard on a channel, the newest first.
        public List<HeardCode> Of(HeardCodeKind kind, int number, string name, long rxHz)
        {
            List<HeardCode> list = items.FindAll(c => c.Kind == kind && c.IsOf(number, name, rxHz));
            list.Reverse();
            return list;
        }

        // The codes in codes.log. Null, or why it could not be read.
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
                    HeardCode c = Parse(line);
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

        // A code already written to the file (Append). Null, or why the
        // oldest could not be let go.
        public string Add(HeardCode code)
        {
            int at = items.Count;
            while (at > 0 && items[at - 1].StartUtc > code.StartUtc)
            {
                at--; // a long Morse transmission, and a DTMF string that came and ended within it
            }
            items.Insert(at, code);
            return Trim();
        }

        // Its line in codes.log. Null, or why not.
        public static string Append(string dataFolder, HeardCode code)
        {
            try
            {
                lock (fileGate)
                {
                    Directory.CreateDirectory(dataFolder);
                    File.AppendAllText(Path.Combine(dataFolder, FileName), Line(code) + "\r\n", Encoding.UTF8);
                }
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // Takes the codes out of the list and the file. Null, or why the file
        // could not be written.
        public string Delete(ICollection<HeardCode> codes)
        {
            var gone = new HashSet<HeardCode>(codes);
            items.RemoveAll(gone.Contains);
            return Rewrite();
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
                List<string> lines = items.ConvertAll(Line);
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

        // When it began (UTC), dtmf or morse, the signal in dBm, the
        // frequency, the zone, the channel's number, its name, and the code.
        // Tab-separated; a later version may add fields after.
        private static string Line(HeardCode c)
        {
            return string.Join("\t", new[]
            {
                c.StartUtc.ToString(TimeFormat, CultureInfo.InvariantCulture),
                (c.Kind == HeardCodeKind.Morse) ? "morse" : "dtmf",
                c.Dbm.ToString(CultureInfo.InvariantCulture),
                c.FrequencyHz.ToString(CultureInfo.InvariantCulture),
                c.Zone.ToString(CultureInfo.InvariantCulture),
                c.ChannelNumber.ToString(CultureInfo.InvariantCulture),
                Clean(c.Channel),
                Clean(c.Text),
            });
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static HeardCode Parse(string line)
        {
            string[] f = line.Split('\t');
            DateTime start;
            int dbm, zone, number;
            long hz;
            if (f.Length < 8 || (f[1] != "dtmf" && f[1] != "morse") || f[7].Length == 0 ||
                !DateTime.TryParseExact(f[0], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out start) ||
                !int.TryParse(f[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out dbm) ||
                !long.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out hz) ||
                !int.TryParse(f[4], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out zone) ||
                !int.TryParse(f[5], NumberStyles.None, CultureInfo.InvariantCulture, out number))
            {
                return null;
            }
            return new HeardCode
            {
                StartUtc = start,
                Kind = (f[1] == "morse") ? HeardCodeKind.Morse : HeardCodeKind.Dtmf,
                Dbm = dbm,
                FrequencyHz = hz,
                Zone = zone,
                ChannelNumber = number,
                Channel = f[6],
                Text = f[7],
            };
        }
    }
}
