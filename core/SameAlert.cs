// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Weather and emergency alerts on NOAA Weather Radio (SAME): the burst of data
// before the voice, sent three times. ZCZC-WXR-TOR-004013+0045-3591830-KPSR/NWS-
//
// 520.83 bits a second as two tones, 2083.3 Hz for a one and 1562.5 Hz for a
// zero, eight bits to a character with the lowest first, after sixteen bytes
// of AB. There is no checksum: a message is believed when two of the three
// are the same, or when the three, taken character by character, make one that
// is whole; one alone, whole, is given after a while as heard once.
//
// SameDecoder takes the radio's sound, 8,000 samples a second. SameAlert is the
// message in words. counties.txt is the Census Bureau's list (public domain).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenGD77Companion.Core
{
    public sealed class SameAlert
    {
        private static readonly Regex Shape = new Regex(@"^ZCZC-([A-Z]{3})-([A-Z]{3})((?:-\d{6}){1,31})\+(\d{4})-(\d{3})(\d{2})(\d{2})-([\x20-\x2C\x2E-\x3E\x40-\x7E]{1,8})-$", RegexOptions.CultureInvariant);

        public string Text = "";           // as it was sent
        public string Event = "";          // TOR
        public string From = "";           // KPSR/NWS
        public string Originator = "";     // WXR
        public List<string> Areas = new List<string>();   // 004013
        public DateTime IssuedUtc;
        public int Minutes;                // how long it holds
        public int Heard;                  // how many of the three it was made from

        public DateTime EndsUtc { get { return IssuedUtc.AddMinutes(Minutes); } }

        public static bool IsWhole(string text)
        {
            return text != null && Shape.IsMatch(text);
        }

        // nowUtc: the message has the day of the year and no year.
        public static SameAlert Parse(string text, DateTime nowUtc)
        {
            Match m = (text != null) ? Shape.Match(text) : Match.Empty;
            if (!m.Success)
            {
                return null;
            }
            int day = int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture), hour = int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture), minute = int.Parse(m.Groups[7].Value, CultureInfo.InvariantCulture);
            int lasts = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
            if (day < 1 || day > 366 || hour > 23 || minute > 59)
            {
                return null;
            }
            int year = nowUtc.Year;
            if (day > 300 && nowUtc.DayOfYear < 60)
            {
                year--;
            }
            var a = new SameAlert
            {
                Text = text,
                Originator = m.Groups[1].Value,
                Event = m.Groups[2].Value,
                From = m.Groups[8].Value.Trim(),
                Minutes = lasts / 100 * 60 + lasts % 100,
                IssuedUtc = new DateTime(year, 1, 1, hour, minute, 0, DateTimeKind.Utc).AddDays(day - 1),
            };
            foreach (string area in m.Groups[3].Value.Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries))
            {
                a.Areas.Add(area);
            }
            return a;
        }

        public string EventName
        {
            get
            {
                string name;
                if (events.TryGetValue(Event, out name))
                {
                    return name;
                }
                // The third letter says what kind it is, for a code made since.
                char kind = (Event.Length == 3) ? Event[2] : ' ';
                return ((kind == 'W') ? "Warning" : (kind == 'A') ? "Watch" : (kind == 'E') ? "Emergency" : (kind == 'S') ? "Statement" : "Alert") + " (" + Event + ")";
            }
        }

        public string AreasText
        {
            get
            {
                var all = new List<string>();
                foreach (string a in Areas)
                {
                    all.Add(AreaName(a));
                }
                return string.Join("; ", all.ToArray());
            }
        }

        // "004013": Maricopa County, Arizona. The first figure is a part of the
        // county, 0 for all of it; county 000 is the whole state.
        public static string AreaName(string code)
        {
            if (code == null || code.Length != 6)
            {
                return code ?? "";
            }
            if (code == "000000")
            {
                return "United States";
            }
            string state;
            if (!states.TryGetValue(code.Substring(1, 2), out state))
            {
                return "Area " + code; // the marine areas, and codes made since
            }
            string part = parts[code[0] - '0'];
            string county = code.Substring(3);
            string name = state;
            if (county != "000")
            {
                if (!Counties.TryGetValue(code.Substring(1), out name))
                {
                    name = "Area " + county;
                }
                name += ", " + state;
            }
            return (part.Length > 0) ? part + " " + name : name;
        }

        private static Dictionary<string, string> counties;

        private static Dictionary<string, string> Counties
        {
            get
            {
                if (counties == null)
                {
                    var all = new Dictionary<string, string>();
                    using (Stream s = typeof(SameAlert).Assembly.GetManifestResourceStream("counties.txt"))
                    {
                        if (s != null)
                        {
                            using (var reader = new StreamReader(s, Encoding.UTF8))
                            {
                                string line;
                                while ((line = reader.ReadLine()) != null)
                                {
                                    if (line.Length > 5)
                                    {
                                        all[line.Substring(0, 5)] = line.Substring(5);
                                    }
                                }
                            }
                        }
                    }
                    counties = all;
                }
                return counties;
            }
        }

        private static readonly string[] parts = { "", "Northwest", "North", "Northeast", "West", "Central", "East", "Southwest", "South", "Southeast" };

        private static readonly Dictionary<string, string> events = Pairs(
            "EAN|National Emergency Message|NIC|National Information Center|NPT|National Test|RMT|Required Monthly Test|RWT|Required Weekly Test|" +
            "ADR|Administrative Message|AVW|Avalanche Warning|AVA|Avalanche Watch|BZW|Blizzard Warning|BLU|Blue Alert|CAE|Child Abduction Emergency|" +
            "CDW|Civil Danger Warning|CEM|Civil Emergency Message|CFW|Coastal Flood Warning|CFA|Coastal Flood Watch|DSW|Dust Storm Warning|" +
            "EQW|Earthquake Warning|EVI|Evacuation Immediate|EWW|Extreme Wind Warning|FRW|Fire Warning|FFW|Flash Flood Warning|FFA|Flash Flood Watch|" +
            "FFS|Flash Flood Statement|FLW|Flood Warning|FLA|Flood Watch|FLS|Flood Statement|HMW|Hazardous Materials Warning|HWW|High Wind Warning|" +
            "HWA|High Wind Watch|HUW|Hurricane Warning|HUA|Hurricane Watch|HLS|Hurricane Statement|LEW|Law Enforcement Warning|LAE|Local Area Emergency|" +
            "MEP|Missing and Endangered Persons|NMN|Network Message Notification|TOE|911 Telephone Outage Emergency|NUW|Nuclear Power Plant Warning|" +
            "DMO|Practice or Demo|RHW|Radiological Hazard Warning|SVR|Severe Thunderstorm Warning|SVA|Severe Thunderstorm Watch|SVS|Severe Weather Statement|" +
            "SPW|Shelter in Place Warning|SMW|Special Marine Warning|SPS|Special Weather Statement|SQW|Snow Squall Warning|SSA|Storm Surge Watch|SSW|Storm Surge Warning|" +
            "TOR|Tornado Warning|TOA|Tornado Watch|TRW|Tropical Storm Warning|TRA|Tropical Storm Watch|TSW|Tsunami Warning|TSA|Tsunami Watch|" +
            "VOW|Volcano Warning|WSW|Winter Storm Warning|WSA|Winter Storm Watch");

        private static readonly Dictionary<string, string> states = Pairs(
            "01|Alabama|02|Alaska|04|Arizona|05|Arkansas|06|California|08|Colorado|09|Connecticut|10|Delaware|11|District of Columbia|12|Florida|13|Georgia|" +
            "15|Hawaii|16|Idaho|17|Illinois|18|Indiana|19|Iowa|20|Kansas|21|Kentucky|22|Louisiana|23|Maine|24|Maryland|25|Massachusetts|26|Michigan|27|Minnesota|" +
            "28|Mississippi|29|Missouri|30|Montana|31|Nebraska|32|Nevada|33|New Hampshire|34|New Jersey|35|New Mexico|36|New York|37|North Carolina|38|North Dakota|" +
            "39|Ohio|40|Oklahoma|41|Oregon|42|Pennsylvania|44|Rhode Island|45|South Carolina|46|South Dakota|47|Tennessee|48|Texas|49|Utah|50|Vermont|51|Virginia|" +
            "53|Washington|54|West Virginia|55|Wisconsin|56|Wyoming|60|American Samoa|66|Guam|69|Northern Mariana Islands|72|Puerto Rico|78|US Virgin Islands");

        private static Dictionary<string, string> Pairs(string list)
        {
            string[] w = list.Split('|');
            var d = new Dictionary<string, string>();
            for (int i = 0; i + 1 < w.Length; i += 2)
            {
                d[w[i]] = w[i + 1];
            }
            return d;
        }
    }

    public sealed class SameDecoder
    {
        public const int Rate = 8000;
        public const double Baud = 520.0 + 5.0 / 6.0, OneHz = Baud * 4, ZeroHz = Baud * 3;
        private const int Window = 15;                 // samples of one bit: 15.36
        private const int MostChars = 268;
        private const int GiveUpSamples = Rate * 5;    // no other copy came: what there is is judged

        private readonly double[] ring = new double[Window];
        private int at;
        private readonly double[,] table;              // cos and sin of the two tones over a window
        private double clock;                          // of a bit, 0 to 1
        private bool lastBit;
        private uint bits;
        private int bitCount;
        private bool framed;                           // the bytes' edges are known
        private readonly StringBuilder text = new StringBuilder();
        private readonly List<string> copies = new List<string>();
        private long samples, lastCopyAt;
        private bool given;                            // this alert has been handed over: a third copy is not another

        public SameDecoder()
        {
            table = new double[4, Window];
            for (int i = 0; i < Window; i++)
            {
                table[0, i] = Math.Cos(2 * Math.PI * OneHz * i / Rate);
                table[1, i] = Math.Sin(2 * Math.PI * OneHz * i / Rate);
                table[2, i] = Math.Cos(2 * Math.PI * ZeroHz * i / Rate);
                table[3, i] = Math.Sin(2 * Math.PI * ZeroHz * i / Rate);
            }
        }

        // The data is coming in now.
        public bool Receiving { get { return framed; } }

        // The message as text, and how many copies agreed on it.
        public event Action<string, int> Heard;
        public event Action Ended;      // NNNN: the end of the alert's voice

        public void Feed(short[] s, int offset, int length)
        {
            for (int i = 0; i < length; i++)
            {
                One(s[offset + i]);
            }
        }

        private void One(double sample)
        {
            ring[at] = sample;
            at = (at + 1) % Window;
            samples++;
            double a = 0, b = 0, c = 0, d = 0;
            for (int i = 0, k = at; i < Window; i++)
            {
                double v = ring[k];
                a += v * table[0, i];
                b += v * table[1, i];
                c += v * table[2, i];
                d += v * table[3, i];
                if (++k == Window)
                {
                    k = 0;
                }
            }
            bool bit = a * a + b * b > c * c + d * d;
            clock += Baud / Rate;
            if (bit != lastBit)
            {
                lastBit = bit;
                // An edge belongs half a bit from where a bit is read.
                clock += (0.5 - clock) * (framed ? 0.08 : 0.25);
            }
            if (clock >= 1.0)
            {
                clock -= 1.0;
                Bit(bit);
            }
            if (copies.Count > 0 && samples - lastCopyAt > GiveUpSamples)
            {
                Judge(true);
                copies.Clear();
                given = false;
            }
        }

        private void Bit(bool one)
        {
            bits = (bits >> 1) | (one ? 0x80000000U : 0U);   // the lowest bit of a character comes first
            if (!framed)
            {
                if (bits == 0xABABABABU)
                {
                    framed = true;
                    bitCount = 0;
                    text.Length = 0;
                }
                return;
            }
            if (++bitCount < 8)
            {
                return;
            }
            bitCount = 0;
            byte ch = (byte)(bits >> 24);
            if (ch == 0xAB && text.Length == 0)
            {
                return;
            }
            if (ch < 0x20 || ch > 0x7E)
            {
                // A character lost to noise keeps its place: another copy may have it.
                bool over = text.Length < 4 || ch == 0 || ch == 0xFF;
                if (!over)
                {
                    text.Append('?');
                }
                if (over || Doubtful())
                {
                    Close();
                }
                return;
            }
            text.Append((char)ch);
            string now = text.ToString();
            if (now == "NNNN")
            {
                framed = false;
                bits = 0;
                Judge(true);
                copies.Clear();
                given = false;
                Ended?.Invoke();
            }
            else if (SameAlert.IsWhole(now) || text.Length >= MostChars)
            {
                Close();
            }
        }

        private bool Doubtful()
        {
            int lost = 0;
            for (int i = Math.Max(0, text.Length - 6); i < text.Length; i++)
            {
                lost += (text[i] == '?') ? 1 : 0;
            }
            return lost >= 4;
        }

        private void Close()
        {
            framed = false;
            bits = 0;
            string copy = text.ToString();
            text.Length = 0;
            int near = 0;
            for (int i = 0; i < 4 && i < copy.Length; i++)
            {
                near += (copy[i] == "ZCZC"[i]) ? 1 : 0;
            }
            if (copy.Length < 20 || near < 3)
            {
                return;
            }
            copies.Add(copy);
            lastCopyAt = samples;
            Judge(copies.Count >= 3);
        }

        private void Judge(bool last)
        {
            if (given || copies.Count == 0)
            {
                return;
            }
            for (int i = 0; i < copies.Count; i++)
            {
                int same = 0;
                foreach (string c in copies)
                {
                    same += (c == copies[i]) ? 1 : 0;
                }
                if (same >= 2 && SameAlert.IsWhole(copies[i]))
                {
                    Give(copies[i], same);
                    return;
                }
            }
            if (copies.Count >= 3)
            {
                // Two of three, character by character.
                int length = Math.Min(copies[0].Length, Math.Min(copies[1].Length, copies[2].Length));
                var voted = new StringBuilder();
                for (int i = 0; i < length; i++)
                {
                    char a = copies[0][i], b = copies[1][i], c = copies[2][i];
                    voted.Append((a == b || a == c) ? a : (b == c) ? b : '?');
                    if (SameAlert.IsWhole(voted.ToString()))
                    {
                        Give(voted.ToString(), 3);
                        return;
                    }
                }
            }
            if (last)
            {
                foreach (string c in copies)
                {
                    if (SameAlert.IsWhole(c))
                    {
                        Give(c, 1);
                        return;
                    }
                }
            }
        }

        private void Give(string message, int agreed)
        {
            given = true;
            Heard?.Invoke(message, agreed);
        }
    }
}
