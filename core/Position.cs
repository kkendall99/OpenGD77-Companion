// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What a packet says, put the way a person would say it: where the station is,
// its symbol, its course, speed and height, its weather, and its words with the
// APRS codes around them taken out. Reads every way APRS 1.0.1 (with its 1.1 and
// 1.2 additions) gives a position: plain, compressed, Mic-E, objects, items and
// raw GPS sentences. Also the distance and direction from one place to another.
// Packets come off the air and are often broken, so nothing here throws: what
// cannot be read is left null.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public sealed class AprsPosition
    {
        internal AprsPosition(double latitude, double longitude, char symbolTable, char symbolCode)
        {
            Latitude = latitude;
            Longitude = longitude;
            SymbolTable = symbolTable;
            SymbolCode = symbolCode;
        }

        public double Latitude { get; }    // degrees, north positive
        public double Longitude { get; }   // degrees, east positive
        public char SymbolTable { get; }   // '/', '\\', or an overlay character
        public char SymbolCode { get; }
        public int? CourseDeg { get; internal set; }   // 1..360 when known
        public double? SpeedKmh { get; internal set; }
        public double? AltitudeM { get; internal set; }

        // How many of the last digits the sender blanked to hide exactly where it
        // is, 0..4, in plain positions and Mic-E. Latitude and Longitude are then
        // the middle of the area it could be anywhere in.
        public int Ambiguity { get; internal set; }

        // Mic-E only: the message picked on the radio ("En route", "Emergency!",
        // "Custom 0".."Custom 6", or "Unknown" when the bits mix standard and
        // custom, which the spec leaves undefined). Null for every other format.
        public string MicEStatus { get; internal set; }
    }

    public sealed class AprsWeather
    {
        private const double KmhPerMph = 1.609344;
        private const double MmPerInch = 25.4;

        public int? WindDirDeg { get; set; }
        public double? WindMph { get; set; }
        public double? GustMph { get; set; }
        public double? TempF { get; set; }
        public double? RainLastHourIn { get; set; }
        public double? Rain24hIn { get; set; }
        public double? RainSinceMidnightIn { get; set; }
        public int? HumidityPct { get; set; }
        public double? PressureMb { get; set; }
        public int? Luminosity { get; set; }   // watts per square metre

        public bool IsEmpty
        {
            get
            {
                return !(WindDirDeg.HasValue || WindMph.HasValue || GustMph.HasValue || TempF.HasValue ||
                         RainLastHourIn.HasValue || Rain24hIn.HasValue || RainSinceMidnightIn.HasValue ||
                         HumidityPct.HasValue || PressureMb.HasValue || Luminosity.HasValue);
            }
        }

        // One line for a person: "30 °F, wind S 5 mph gusting 12, humidity 76%,
        // 1021.5 mb". Rain and sunlight are mentioned only when there is some, so
        // that a dry night stays short. "" when nothing is known. celsius: the
        // temperature's own unit, set apart from the rest; left out, it follows
        // metric.
        public string Summary(bool metric, bool? celsius = null)
        {
            var parts = new List<string>();
            if (TempF.HasValue)
            {
                bool c = celsius ?? metric;
                double t = c ? (TempF.Value - 32.0) * 5.0 / 9.0 : TempF.Value;
                parts.Add(Whole(t) + (c ? " °C" : " °F"));
            }

            bool gusty = GustMph.HasValue && GustMph.Value >= 0.5;
            if (WindMph.HasValue)
            {
                if (WindMph.Value < 0.5 && !gusty)
                {
                    parts.Add("wind calm");
                }
                else
                {
                    string wind = "wind " + (WindDirDeg.HasValue ? Geo.Compass(WindDirDeg.Value) + " " : "") + Speed(WindMph.Value, metric);
                    if (gusty)
                    {
                        wind += " gusting " + Whole(metric ? GustMph.Value * KmhPerMph : GustMph.Value);
                    }
                    parts.Add(wind);
                }
            }
            else if (gusty)
            {
                parts.Add("gusts " + Speed(GustMph.Value, metric));
            }

            if (HumidityPct.HasValue)
            {
                parts.Add("humidity " + HumidityPct.Value.ToString(CultureInfo.InvariantCulture) + "%");
            }
            if (PressureMb.HasValue)
            {
                parts.Add(PressureMb.Value.ToString("0.0", CultureInfo.InvariantCulture) + (metric ? " hPa" : " mb"));
            }

            // Rain falling now matters more than what fell this morning.
            if (RainLastHourIn > 0)
            {
                parts.Add(Rain(RainLastHourIn.Value, metric) + " rain last hour");
            }
            else if (RainSinceMidnightIn > 0)
            {
                parts.Add(Rain(RainSinceMidnightIn.Value, metric) + " rain since midnight");
            }
            else if (Rain24hIn > 0)
            {
                parts.Add(Rain(Rain24hIn.Value, metric) + " rain in 24 h");
            }

            if (Luminosity > 0)
            {
                parts.Add("sunlight " + Luminosity.Value.ToString(CultureInfo.InvariantCulture) + " W/m²");
            }
            return string.Join(", ", parts.ToArray());
        }

        private static string Whole(double v)
        {
            // Through int, so that -0.4 shows as 0 and not as -0.
            return ((int)Math.Round(v, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
        }

        private static string Speed(double mph, bool metric)
        {
            return metric ? Whole(mph * KmhPerMph) + " km/h" : Whole(mph) + " mph";
        }

        private static string Rain(double inches, bool metric)
        {
            return metric ? (inches * MmPerInch).ToString("0.0", CultureInfo.InvariantCulture) + " mm"
                          : inches.ToString("0.00", CultureInfo.InvariantCulture) + " in";
        }

        // The weather fields of APRS 1.0.1 chapter 12 from text[i] on: a letter,
        // then a fixed number of digits, or of dots or spaces when the station
        // does not know. Stops at a letter it does not know, which starts the
        // software and station type or the comment. Returns where it stopped.
        // windGiven: the wind came before as ddd/sss, so s here is snowfall.
        internal int ReadFields(string text, int i, bool windGiven)
        {
            while (i < text.Length)
            {
                char letter = text[i];
                int width = FieldWidth(letter);
                if (width == 0 || i + 1 + width > text.Length)
                {
                    break;
                }

                string field = text.Substring(i + 1, width);
                if (!IsBlank(field))
                {
                    int value;
                    NumberStyles style = (letter == 't') ? NumberStyles.AllowLeadingSign : NumberStyles.None;
                    if (!int.TryParse(field, style, CultureInfo.InvariantCulture, out value))
                    {
                        break;
                    }
                    Store(letter, value, windGiven);
                }
                i += 1 + width;
            }
            return i;
        }

        private static int FieldWidth(char letter)
        {
            switch (letter)
            {
                case 'c':
                case 's':
                case 'g':
                case 't':
                case 'r':
                case 'p':
                case 'P':
                case 'L':
                case 'l':
                case '#':
                    return 3;
                case 'h':
                    return 2;
                case 'b':
                    return 5;
                default:
                    return 0;
            }
        }

        private static bool IsBlank(string field)
        {
            foreach (char c in field)
            {
                if (c != '.' && c != ' ')
                {
                    return false;
                }
            }
            return true;
        }

        private void Store(char letter, int value, bool windGiven)
        {
            switch (letter)
            {
                case 'c':
                    if (value <= 360)
                    {
                        WindDirDeg = value;
                    }
                    break;
                case 's':
                    if (!windGiven)
                    {
                        WindMph = value;
                    }
                    break;
                case 'g':
                    GustMph = value;
                    break;
                case 't':
                    TempF = value;
                    break;
                case 'r':
                    RainLastHourIn = value / 100.0;
                    break;
                case 'p':
                    Rain24hIn = value / 100.0;
                    break;
                case 'P':
                    RainSinceMidnightIn = value / 100.0;
                    break;
                case 'h':
                    // Two digits cannot say 100, so 00 does.
                    HumidityPct = (value == 0) ? 100 : value;
                    break;
                case 'b':
                    PressureMb = value / 10.0;
                    break;
                case 'L':
                    Luminosity = value;
                    break;
                case 'l':
                    Luminosity = 1000 + value;
                    break;
            }
        }
    }

    public sealed class AprsDecoded
    {
        private const double KmhPerKnot = 1.852;
        private const double KmhPerMph = 1.609344;
        private const double MetresPerFoot = 0.3048;
        private const int MostThirdPartyLevels = 3; // a packet inside a packet inside a packet, and no deeper

        // The message bits of a Mic-E destination, 111 down to 001.
        private static readonly string[] StandardMessages = { "Off duty", "En route", "In service", "Returning", "Committed", "Special", "Priority" };

        // The two characters some radios put at the end of a Mic-E comment that
        // starts with ` or ', from the Mic-E type list kept for aprs.fi: Yaesu
        // VX-8, FTM-350, VX-8G, FT1D, FTM-400, FT2D, FTM-100, FT3D, FTM-300,
        // FTM-200, FT5D, FTM-500; SainSonic AP510; Anytone D578 and D878; Byonics
        // TinyTrack 3 and 4; SCS P4dragon; HinzTec anyfrog; KissOZ.
        private static readonly string[] MicESuffixes =
        {
            "_ ", "_\"", "_#", "_$", "_%", "_(", "_)", "_0", "_1", "_2", "_3", "_4",
            " X", "(5", "(8", "|3", "|4", ":4", ":8", "^v", "*v",
        };

        private AprsDecoded(string kind)
        {
            Kind = kind;
            Comment = "";
        }

        // "Position", "Weather", "Status", "Object", "Item", "Message",
        // "Telemetry", "Third party", "Other", "Empty". A third-party packet comes
        // back as the packet inside it.
        public string Kind { get; private set; }
        public AprsPosition Position { get; private set; }   // null when the packet carries none
        public AprsWeather Weather { get; private set; }     // null when none
        public string ObjectName { get; private set; }       // objects and items, trimmed; null otherwise
        public bool ObjectKilled { get; private set; }       // the object or item has been taken off the map
        public string Addressee { get; private set; }        // messages: who it is for, trimmed; null otherwise

        // The words a person wrote: a position's comment with the data
        // extensions, altitude, telemetry and radio-type markers taken out; the
        // status text; the message text ("ack 12" for an acknowledgement). For a
        // packet of a kind not read here (Other), the whole information field, as
        // there is no telling which part is meant for people. "" when none.
        public string Comment { get; private set; }

        public static AprsDecoded Parse(Ax25Frame frame)
        {
            if (frame == null)
            {
                return new AprsDecoded("Empty");
            }
            return Parse((frame.Destination != null) ? frame.Destination.Call : null, frame.InfoText);
        }

        // The destination is needed only for Mic-E, which keeps the latitude in
        // it. Never returns null.
        public static AprsDecoded Parse(string destinationCall, string info)
        {
            return Parse(destinationCall, info, 0);
        }

        private static AprsDecoded Parse(string destinationCall, string info, int level)
        {
            if (string.IsNullOrEmpty(info))
            {
                return new AprsDecoded("Empty");
            }

            switch (info[0])
            {
                case '!':
                case '=':
                    return PositionReport(info, 1);
                case '/':
                case '@':
                    return PositionReport(info, 8); // after the 7-character time
                case '`':
                case '\'':
                case (char)0x1C:
                case (char)0x1D:
                    return MicEReport(destinationCall, info);
                case ';':
                    return ObjectReport(info);
                case ')':
                    return ItemReport(info);
                case '_':
                    return WeatherReport(info);
                case '>':
                    return StatusReport(info);
                case ':':
                    return MessageReport(info);
                case 'T':
                    return new AprsDecoded("Telemetry");
                case '}':
                    return ThirdParty(info, level);
                case '$':
                    return NmeaReport(info);
                default:
                    return Other(info);
            }
        }

        private static AprsDecoded Other(string info)
        {
            return new AprsDecoded("Other") { Comment = info.Trim() };
        }

        // ------------------------------------------------------------------
        // The kinds of packet

        private static AprsDecoded PositionReport(string info, int start)
        {
            var d = new AprsDecoded("Position");
            if (!d.ReadPositionAndRest(info, start))
            {
                // The same word the Heard list shows for it.
                d.Kind = Aprs.Describe(info, null);
            }
            else if (d.Position.SymbolCode == '_')
            {
                d.Kind = "Weather";
            }
            return d;
        }

        // ;NAME_____*DDHHMMz and a position: * for live, _ for killed.
        private static AprsDecoded ObjectReport(string info)
        {
            var d = new AprsDecoded("Object");
            if (info.Length < 18 || (info[10] != '*' && info[10] != '_'))
            {
                return d;
            }
            d.ObjectName = info.Substring(1, 9).Trim();
            d.ObjectKilled = info[10] == '_';
            d.ReadPositionAndRest(info, 18);
            return d;
        }

        // )NAME! or )NAME_ and a position, the name 3 to 9 characters with no !
        // or _ in it.
        private static AprsDecoded ItemReport(string info)
        {
            var d = new AprsDecoded("Item");
            int end = -1;
            for (int k = 1; k < info.Length && k <= 10; k++)
            {
                if (info[k] == '!' || info[k] == '_')
                {
                    end = k;
                    break;
                }
            }
            if (end < 4)
            {
                return d;
            }
            d.ObjectName = info.Substring(1, end - 1).Trim();
            d.ObjectKilled = info[end] == '_';
            d.ReadPositionAndRest(info, end + 1);
            return d;
        }

        // _MMDDHHMM, then the weather fields with c and s for the wind.
        private static AprsDecoded WeatherReport(string info)
        {
            var d = new AprsDecoded("Weather");
            int unused;
            if (!Digits(info, 1, 8, out unused))
            {
                return d;
            }
            var w = new AprsWeather();
            int i = w.ReadFields(info, 9, false);
            if (!w.IsEmpty)
            {
                d.Weather = w;
            }
            d.Comment = Tidy(info.Substring(i));
            return d;
        }

        private static AprsDecoded StatusReport(string info)
        {
            string text = info.Substring(1);
            int unused;
            if (text.Length >= 7 && Digits(text, 0, 6, out unused) && text[6] == 'z')
            {
                text = text.Substring(7);
            }
            return new AprsDecoded("Status") { Comment = text.Trim() };
        }

        private static AprsDecoded MessageReport(string info)
        {
            var d = new AprsDecoded("Message");
            AprsMessage m = Aprs.ParseMessage(info);
            if (m != null)
            {
                d.Addressee = m.Addressee;
                d.Comment = m.IsAck ? "ack " + m.Id : m.IsRej ? "rej " + m.Id : (m.Text ?? "").Trim();
            }
            return d;
        }

        // }SRC>DST,PATH:info, a packet passed on by a gateway: what is inside it.
        private static AprsDecoded ThirdParty(string info, int level)
        {
            int gt = info.IndexOf('>');
            int colon = (gt >= 0) ? info.IndexOf(':', gt) : -1;
            if (level < MostThirdPartyLevels && gt > 1 && colon > gt + 1)
            {
                string destination = info.Substring(gt + 1, colon - gt - 1);
                int comma = destination.IndexOf(',');
                if (comma >= 0)
                {
                    destination = destination.Substring(0, comma);
                }
                int dash = destination.IndexOf('-');
                if (dash >= 0)
                {
                    destination = destination.Substring(0, dash);
                }

                AprsDecoded inner = Parse(destination, info.Substring(colon + 1), level + 1);
                if (inner.Kind != "Empty")
                {
                    return inner;
                }
            }
            return new AprsDecoded("Third party");
        }

        // ------------------------------------------------------------------
        // Plain and compressed positions, and what follows them

        // A plain or compressed position at info[start], then what follows: the
        // weather if the symbol is a weather station's, else the data extension
        // and the comment. False when there is no position there.
        private bool ReadPositionAndRest(string info, int start)
        {
            bool compressed;
            AprsPosition p = ReadPosition(info, start, out compressed);
            if (p == null)
            {
                return false;
            }
            Position = p;

            // The altitude first: it can sit right after a PHG code, whose /
            // separator would otherwise be taken for the one before a comment.
            string rest = TakeAltitude(info.Substring(start + (compressed ? 13 : 19)), p);
            rest = (p.SymbolCode == '_') ? ReadWeather(rest, p, compressed) : TakeExtension(rest, p, !compressed);
            Comment = Tidy(rest);
            return true;
        }

        private static AprsPosition ReadPosition(string s, int i, out bool compressed)
        {
            compressed = false;
            if (i >= s.Length)
            {
                return null;
            }
            // A plain latitude starts with a digit; a compressed one with its
            // symbol table, which is never a digit.
            if (s[i] >= '0' && s[i] <= '9')
            {
                return ReadPlain(s, i);
            }
            compressed = true;
            return ReadCompressed(s, i);
        }

        // DDMM.hhN, table, DDDMM.hhW, symbol: 19 characters.
        private static AprsPosition ReadPlain(string s, int i)
        {
            if (i + 19 > s.Length)
            {
                return null;
            }

            int latDeg, latMin, latBlanks, lonDeg, lonMin, lonBlanks;
            if (!ReadDegMin(s, i, 2, out latDeg, out latMin, out latBlanks) ||
                !ReadDegMin(s, i + 9, 3, out lonDeg, out lonMin, out lonBlanks))
            {
                return null;
            }

            char ns = char.ToUpperInvariant(s[i + 7]);
            char ew = char.ToUpperInvariant(s[i + 17]);
            char table = s[i + 8];
            char code = s[i + 18];
            if ((ns != 'N' && ns != 'S') || (ew != 'E' && ew != 'W') || !IsPlainTable(table) || !IsSymbolCode(code))
            {
                return null;
            }

            // The spec has the latitude set the ambiguity of both; a station that
            // blanked more of its longitude is taken at that.
            int blanks = Math.Max(latBlanks, lonBlanks);
            double lat = latDeg + Middle(latMin, blanks) / 6000.0;
            double lon = lonDeg + Middle(lonMin, blanks) / 6000.0;
            if (lat > 90 || lon > 180)
            {
                return null;
            }
            return new AprsPosition((ns == 'S') ? -lat : lat, (ew == 'W') ? -lon : lon, table, code) { Ambiguity = blanks };
        }

        // "4903.50" or "07201.75" at s[i] (the caller has checked the length),
        // perhaps with its last digits blanked by spaces for position ambiguity:
        // "4903.5 ", "49  .  ". Blanks only ever run in from the right. The
        // minutes come out in hundredths.
        private static bool ReadDegMin(string s, int i, int degDigits, out int deg, out int hundredths, out int blanks)
        {
            deg = 0;
            hundredths = 0;
            blanks = 0;

            int m = i + degDigits;
            if (s[m + 2] != '.')
            {
                return false;
            }

            int[] at = { m + 4, m + 3, m + 1, m };   // hundredths, tenths, units, tens of minutes
            int[] scale = { 1, 10, 100, 1000 };
            for (int k = 0; k < 4; k++)
            {
                char c = s[at[k]];
                if (c == ' ' && blanks == k)
                {
                    blanks++;
                }
                else if (c >= '0' && c <= '9')
                {
                    hundredths += (c - '0') * scale[k];
                }
                else
                {
                    return false;
                }
            }

            for (int k = 0; k < degDigits; k++)
            {
                char c = s[i + k];
                if (c < '0' || c > '9')
                {
                    return false;
                }
                deg = deg * 10 + (c - '0');
            }
            return hundredths < 6000;
        }

        // The middle of the area the blanked digits leave open, in hundredths of
        // a minute: 40.5' for "40.  ", 45' for "4 .  ", half a degree for all four.
        private static int Middle(int hundredths, int blanks)
        {
            switch (blanks)
            {
                case 1:
                    return hundredths / 10 * 10 + 5;
                case 2:
                    return hundredths / 100 * 100 + 50;
                case 3:
                    return hundredths / 1000 * 1000 + 500;
                case 4:
                    return 3000;
                default:
                    return hundredths;
            }
        }

        // Table, 4 base-91 latitude, 4 base-91 longitude, symbol, two bytes of
        // course and speed (or altitude, or range), and the compression type: 13
        // characters (APRS 1.0.1 chapter 9).
        private static AprsPosition ReadCompressed(string s, int i)
        {
            if (i + 13 > s.Length)
            {
                return null;
            }

            char table = s[i];
            if (table >= 'a' && table <= 'j')
            {
                // Overlay digits are sent as a-j, since a digit here would look
                // like the start of a plain latitude.
                table = (char)('0' + (table - 'a'));
            }
            else if (table != '/' && table != '\\' && !(table >= 'A' && table <= 'Z'))
            {
                return null;
            }

            int y, x;
            char code = s[i + 9];
            if (!Base91(s, i + 1, 4, out y) || !Base91(s, i + 5, 4, out x) || !IsSymbolCode(code))
            {
                return null;
            }
            double lat = 90.0 - y / 380926.0;
            double lon = -180.0 + x / 190463.0;
            if (lat < -90 || lon > 180)
            {
                return null;
            }

            var p = new AprsPosition(lat, lon, table, code);
            char c = s[i + 10];
            char sp = s[i + 11];
            char t = s[i + 12];
            if (c != ' ' && IsBase91(c) && IsBase91(sp))
            {
                int cv = c - 33;
                int sv = sp - 33;
                if (IsBase91(t) && ((t - 33) & 0x18) == 0x10)
                {
                    // The fix came from a GGA sentence: the two bytes are altitude.
                    p.AltitudeM = Math.Pow(1.002, cv * 91 + sv) * MetresPerFoot;
                }
                else if (cv <= 89)
                {
                    // 0 is due north here; APRS keeps 0 for an unknown course.
                    p.CourseDeg = (cv == 0) ? 360 : cv * 4;
                    p.SpeedKmh = (Math.Pow(1.08, sv) - 1.0) * KmhPerKnot;
                }
                // c = '{' gives the radio range instead, which is not shown.
            }
            return p;
        }

        // A weather station's position is followed by its weather instead of a
        // data extension: the wind as ddd/sss (in the course and speed bytes when
        // compressed), then the weather fields. Returns what is left after them.
        private string ReadWeather(string rest, AprsPosition p, bool compressed)
        {
            var w = new AprsWeather();
            int i = 0;
            bool windGiven = false;
            if (compressed)
            {
                if (p.CourseDeg.HasValue || p.SpeedKmh.HasValue)
                {
                    w.WindDirDeg = p.CourseDeg;
                    w.WindMph = p.SpeedKmh / KmhPerMph;
                    windGiven = true;
                    p.CourseDeg = null;
                    p.SpeedKmh = null;
                }
            }
            else if (rest.Length >= 7 && rest[3] == '/' && NumberOrBlank(rest, 0, 3) && NumberOrBlank(rest, 4, 3))
            {
                int v;
                if (Digits(rest, 0, 3, out v) && v <= 360)
                {
                    w.WindDirDeg = v;
                }
                if (Digits(rest, 4, 3, out v))
                {
                    w.WindMph = v;
                }
                i = 7;
                windGiven = true;
            }

            i = w.ReadFields(rest, i, windGiven);
            if (!w.IsEmpty)
            {
                Weather = w;
            }
            return rest.Substring(i);
        }

        // The 7-character data extension that can follow a plain position's
        // symbol (APRS 1.0.1 chapter 7): course and speed, which are kept, or
        // power-height-gain, range or DF strength, which are codes and not words.
        // Many stations put a / between such a code and their comment.
        private static string TakeExtension(string s, AprsPosition p, bool courseAllowed)
        {
            if (s.Length < 7)
            {
                return s;
            }

            int v;
            if (courseAllowed && s[3] == '/' && NumberOrBlank(s, 0, 3) && NumberOrBlank(s, 4, 3))
            {
                if (Digits(s, 0, 3, out v) && v >= 1 && v <= 360)
                {
                    p.CourseDeg = v;
                }
                if (Digits(s, 4, 3, out v))
                {
                    p.SpeedKmh = v * KmhPerKnot;
                }
                return s.Substring(7);
            }

            // PHGphgd and DFSshgd: the height code can run past 9 into ASCII.
            bool code = (s.StartsWith("PHG", StringComparison.Ordinal) || s.StartsWith("DFS", StringComparison.Ordinal)) &&
                        IsDigit(s[3]) && s[4] >= '0' && s[4] <= '~' && IsDigit(s[5]) && IsDigit(s[6]);
            code |= s.StartsWith("RNG", StringComparison.Ordinal) && Digits(s, 3, 4, out v);
            if (!code)
            {
                return s;
            }
            return (s.Length > 7 && s[7] == '/') ? s.Substring(8) : s.Substring(7);
        }

        // /A=001234 (feet; /A=-00012 below sea level), anywhere in a comment.
        private static string TakeAltitude(string s, AprsPosition p)
        {
            int at = s.IndexOf("/A=", StringComparison.Ordinal);
            while (at >= 0)
            {
                bool below = at + 3 < s.Length && s[at + 3] == '-';
                int first = below ? at + 4 : at + 3;
                int count = below ? 5 : 6;
                int feet;
                if (Digits(s, first, count, out feet))
                {
                    if (p.AltitudeM == null)
                    {
                        p.AltitudeM = (below ? -feet : feet) * MetresPerFoot;
                    }
                    return Join(s.Substring(0, at), s.Substring(first + count));
                }
                at = s.IndexOf("/A=", at + 1, StringComparison.Ordinal);
            }
            return s;
        }

        // ------------------------------------------------------------------
        // Mic-E (APRS 1.0.1 chapter 10): the latitude and a message in the
        // destination callsign, the longitude, speed, course and symbol in 8 bytes
        // of the information field, then text.

        private static AprsDecoded MicEReport(string destination, string info)
        {
            var d = new AprsDecoded("Position");
            AprsPosition p = ReadMicE(destination, info);
            if (p == null)
            {
                return d;
            }
            d.Position = p;

            string text = TakeMicEAltitude(StripMicERadio(info.Substring(9)), p);
            d.Comment = Tidy(TakeAltitude(text, p));
            return d;
        }

        private static AprsPosition ReadMicE(string destination, string info)
        {
            if (destination == null || destination.Length < 6 || info.Length < 9)
            {
                return null;
            }
            destination = destination.ToUpperInvariant();

            int deg = 0, hundredths = 0, blanks = 0, bits = 0;
            bool standard = false, custom = false, north = false, offset = false, west = false;
            int[] scale = { 10, 1, 1000, 100, 10, 1 };
            for (int k = 0; k < 6; k++)
            {
                // Each character is a digit (or a blank, for ambiguity) and a bit:
                // 0-9 and L carry 0; P-Z carry 1; A-K carry a custom 1, only in
                // the first three.
                char c = destination[k];
                int digit;
                int kind;   // 0, standard 1, custom 1
                if (c >= '0' && c <= '9')
                {
                    digit = c - '0';
                    kind = 0;
                }
                else if (c == 'L')
                {
                    digit = -1;
                    kind = 0;
                }
                else if (c >= 'P' && c <= 'Y')
                {
                    digit = c - 'P';
                    kind = 1;
                }
                else if (c == 'Z')
                {
                    digit = -1;
                    kind = 1;
                }
                else if (k < 3 && c >= 'A' && c <= 'J')
                {
                    digit = c - 'A';
                    kind = 2;
                }
                else if (k < 3 && c == 'K')
                {
                    digit = -1;
                    kind = 2;
                }
                else
                {
                    return null;
                }

                if (digit < 0)
                {
                    if (k < 2)
                    {
                        return null; // the degrees are never blanked
                    }
                    blanks++;
                }
                else if (blanks > 0)
                {
                    return null; // blanks only run in from the right
                }
                else if (k < 2)
                {
                    deg += digit * scale[k];
                }
                else
                {
                    hundredths += digit * scale[k];
                }

                if (k < 3)
                {
                    bits = bits * 2 + ((kind != 0) ? 1 : 0);
                    standard |= kind == 1;
                    custom |= kind == 2;
                }
                else if (k == 3)
                {
                    north = kind == 1;
                }
                else if (k == 4)
                {
                    offset = kind == 1;
                }
                else
                {
                    west = kind == 1;
                }
            }
            if (hundredths >= 6000)
            {
                return null;
            }

            // The ranges the spec allows for the longitude bytes.
            if (info[1] < 0x26 || info[1] > 0x7F || info[2] < 0x26 || info[2] > 0x61 || info[3] < 0x1C || info[3] > 0x7F)
            {
                return null;
            }
            int lonDeg = info[1] - 28 + (offset ? 100 : 0);
            if (lonDeg >= 180 && lonDeg <= 189)
            {
                lonDeg -= 80;
            }
            else if (lonDeg >= 190 && lonDeg <= 199)
            {
                lonDeg -= 190;
            }
            int lonMin = info[2] - 28;
            if (lonMin >= 60)
            {
                lonMin -= 60;
            }
            int lonHundredths = info[3] - 28;
            if (lonDeg > 179 || lonHundredths > 99)
            {
                return null;
            }

            char code = info[7];
            char table = info[8];
            if (!IsSymbolCode(code) || !IsPlainTable(table))
            {
                return null;
            }

            // The longitude is as vague as the latitude.
            double lat = deg + Middle(hundredths, blanks) / 6000.0;
            double lon = lonDeg + Middle(lonMin * 100 + lonHundredths, blanks) / 6000.0;
            if (lat > 90)
            {
                return null;
            }
            var p = new AprsPosition(north ? lat : -lat, west ? -lon : lon, table, code) { Ambiguity = blanks };

            int sp = info[4] - 28;
            int dc = info[5] - 28;
            int se = info[6] - 28;
            if (sp >= 0 && sp <= 99 && dc >= 0 && dc <= 99 && se >= 0 && se <= 99)
            {
                int knots = sp * 10 + dc / 10;
                if (knots >= 800)
                {
                    knots -= 800;
                }
                int course = (dc % 10) * 100 + se;
                if (course >= 400)
                {
                    course -= 400;
                }
                p.SpeedKmh = knots * KmhPerKnot;
                if (course >= 1 && course <= 360)
                {
                    p.CourseDeg = course;
                }
            }

            if (standard && custom)
            {
                p.MicEStatus = "Unknown";
            }
            else if (bits == 0)
            {
                p.MicEStatus = "Emergency!";
            }
            else
            {
                p.MicEStatus = custom ? "Custom " + (7 - bits).ToString(CultureInfo.InvariantCulture) : StandardMessages[7 - bits];
            }
            return p;
        }

        // The marks radios put around their Mic-E text to say what they are, as
        // the Mic-E type list for aprs.fi has them: > first for the Kenwood
        // handhelds (= last for the TH-D72, ^ the TH-D74, & the TH-D75); ] first
        // for the Kenwood mobiles (= last for the TM-D710); ` or ' first, saying
        // whether it can take messages, and for many radios two characters last.
        // ` and ' were once followed by telemetry in hex, which goes too.
        private static string StripMicERadio(string s)
        {
            if (s.Length == 0)
            {
                return s;
            }

            char first = s[0];
            char last = s[s.Length - 1];
            if (first == '>')
            {
                return (s.Length >= 2 && (last == '=' || last == '^' || last == '&')) ? s.Substring(1, s.Length - 2) : s.Substring(1);
            }
            if (first == ']')
            {
                return (s.Length >= 2 && last == '=') ? s.Substring(1, s.Length - 2) : s.Substring(1);
            }
            if (first == '`' || first == '\'')
            {
                if (s.Length >= 3 && Array.IndexOf(MicESuffixes, s.Substring(s.Length - 2)) >= 0)
                {
                    return s.Substring(1, s.Length - 3);
                }
                if (first == '\'' && IsHex(s, 1, 4))
                {
                    return s.Substring(5);
                }
                if (first == '`' && IsHex(s, 1, 10))
                {
                    return s.Substring(11);
                }
                return s.Substring(1);
            }
            return s;
        }

        // Three base-91 characters and } : metres above a point 10 km below sea
        // level. Usually first in the text, but not always.
        private static string TakeMicEAltitude(string s, AprsPosition p)
        {
            for (int j = 3; j < s.Length; j++)
            {
                if (s[j] == '}' && IsBase91(s[j - 3]) && IsBase91(s[j - 2]) && IsBase91(s[j - 1]))
                {
                    p.AltitudeM = (s[j - 3] - 33) * 91 * 91 + (s[j - 2] - 33) * 91 + (s[j - 1] - 33) - 10000;
                    return Join(s.Substring(0, j - 3), s.Substring(j + 1));
                }
            }
            return s;
        }

        // ------------------------------------------------------------------
        // Raw GPS sentences, which some trackers put on the air as they are

        private static AprsDecoded NmeaReport(string info)
        {
            AprsPosition p = ReadNmea(info.Trim());
            if (p == null)
            {
                return Other(info);
            }
            return new AprsDecoded("Position") { Position = p };
        }

        // $GPRMC and $GPGGA, from any kind of receiver ($GN, $GL, $BD). They
        // carry no symbol: shown as the plain dot, /'s default.
        private static AprsPosition ReadNmea(string s)
        {
            int star = s.IndexOf('*');
            if (star >= 0)
            {
                int sum = 0;
                for (int k = 1; k < star; k++)
                {
                    sum ^= s[k];
                }
                int given;
                if (star + 3 > s.Length || !int.TryParse(s.Substring(star + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out given) || given != sum)
                {
                    return null;
                }
                s = s.Substring(0, star);
            }

            string[] f = s.Split(',');
            string sentence = (f[0].Length == 6) ? f[0].Substring(3) : "";
            double lat, lon, v;
            if (sentence == "RMC" && f.Length >= 9)
            {
                if (f[2] != "A" || !NmeaAngle(f[3], f[4], 'N', 'S', 90, out lat) || !NmeaAngle(f[5], f[6], 'E', 'W', 180, out lon))
                {
                    return null;
                }
                var p = new AprsPosition(lat, lon, '/', '/');
                if (NmeaNumber(f[7], false, out v))
                {
                    p.SpeedKmh = v * KmhPerKnot;
                }
                if (NmeaNumber(f[8], false, out v) && v <= 360)
                {
                    int course = (int)Math.Round(v, MidpointRounding.AwayFromZero);
                    p.CourseDeg = (course == 0) ? 360 : course;
                }
                return p;
            }
            if (sentence == "GGA" && f.Length >= 10)
            {
                if (f[6].Length == 0 || f[6] == "0" || !NmeaAngle(f[2], f[3], 'N', 'S', 90, out lat) || !NmeaAngle(f[4], f[5], 'E', 'W', 180, out lon))
                {
                    return null;
                }
                var p = new AprsPosition(lat, lon, '/', '/');
                if (NmeaNumber(f[9], true, out v) && (f.Length < 11 || f[10] == "M"))
                {
                    p.AltitudeM = v;
                }
                return p;
            }
            return null;
        }

        // "4807.038" and "N": degrees and minutes run together.
        private static bool NmeaAngle(string text, string side, char plus, char minus, int most, out double angle)
        {
            angle = 0;
            double v;
            if (!NmeaNumber(text, false, out v) || v >= 100000 || side.Length != 1)
            {
                return false;
            }
            int deg = (int)(v / 100);
            double minutes = v - deg * 100;
            angle = deg + minutes / 60.0;
            if (minutes >= 60 || angle > most)
            {
                return false;
            }
            if (side[0] == minus)
            {
                angle = -angle;
                return true;
            }
            return side[0] == plus;
        }

        private static bool NmeaNumber(string text, bool signed, out double v)
        {
            NumberStyles style = NumberStyles.AllowDecimalPoint | (signed ? NumberStyles.AllowLeadingSign : NumberStyles.None);
            return double.TryParse(text, style, CultureInfo.InvariantCulture, out v);
        }

        // ------------------------------------------------------------------
        // Small pieces

        // A comment as a person should see it: base-91 telemetry (APRS 1.2,
        // |ss11| up to |ss1122334455bb|: a sequence number, one to five channels
        // and perhaps bits, two characters each, between bars) taken out, and no
        // spaces at the ends.
        private static string Tidy(string s)
        {
            int a = s.IndexOf('|');
            while (a >= 0)
            {
                int b = s.IndexOf('|', a + 1);
                if (b < 0)
                {
                    break;
                }
                int n = b - a - 1;
                if (n >= 4 && n <= 14 && (n % 2) == 0 && IsBase91Run(s, a + 1, n))
                {
                    s = Join(s.Substring(0, a), s.Substring(b + 1));
                    break;
                }
                a = b;
            }
            return s.Trim();
        }

        // Two pieces of text back together after something was cut from between
        // them, without leaving two spaces where it was.
        private static string Join(string before, string after)
        {
            if (before.Length > 0 && before[before.Length - 1] == ' ' && after.Length > 0 && after[0] == ' ')
            {
                after = after.Substring(1);
            }
            return before + after;
        }

        private static bool IsDigit(char c)
        {
            return c >= '0' && c <= '9';
        }

        // count digits at s[start], as a number. False if any is not a digit.
        private static bool Digits(string s, int start, int count, out int value)
        {
            value = 0;
            if (start < 0 || start + count > s.Length)
            {
                return false;
            }
            for (int k = start; k < start + count; k++)
            {
                if (!IsDigit(s[k]))
                {
                    return false;
                }
                value = value * 10 + (s[k] - '0');
            }
            return true;
        }

        // Digits, or dots or spaces for "not known".
        private static bool NumberOrBlank(string s, int start, int count)
        {
            for (int k = start; k < start + count; k++)
            {
                if (!IsDigit(s[k]) && s[k] != '.' && s[k] != ' ')
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsHex(string s, int start, int count)
        {
            if (start + count > s.Length)
            {
                return false;
            }
            for (int k = start; k < start + count; k++)
            {
                char c = s[k];
                if (!IsDigit(c) && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F'))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsBase91(char c)
        {
            return c >= '!' && c <= '{';
        }

        private static bool IsBase91Run(string s, int start, int count)
        {
            for (int k = start; k < start + count; k++)
            {
                if (!IsBase91(s[k]))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool Base91(string s, int start, int count, out int value)
        {
            value = 0;
            for (int k = start; k < start + count; k++)
            {
                if (!IsBase91(s[k]))
                {
                    return false;
                }
                value = value * 91 + (s[k] - 33);
            }
            return true;
        }

        private static bool IsPlainTable(char c)
        {
            return c == '/' || c == '\\' || (c >= 'A' && c <= 'Z') || IsDigit(c);
        }

        private static bool IsSymbolCode(char c)
        {
            return c >= '!' && c <= '~';
        }
    }

    public static class Geo
    {
        private const double EarthRadiusKm = 6371.0088; // the mean radius
        private const double KmPerMile = 1.609344;

        private static readonly string[] Points =
        {
            "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW",
        };

        // Along the surface, on a round earth: within half a percent of the
        // real thing, which is closer than any APRS position.
        public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            double p1 = Radians(lat1);
            double p2 = Radians(lat2);
            double dp = Radians(lat2 - lat1);
            double dl = Radians(lon2 - lon1);
            double a = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
            a = Math.Min(1.0, Math.Max(0.0, a));
            return 2 * EarthRadiusKm * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        // The direction to set off in from 1 to reach 2, 0..360 from true north.
        public static double BearingDeg(double lat1, double lon1, double lat2, double lon2)
        {
            double p1 = Radians(lat1);
            double p2 = Radians(lat2);
            double dl = Radians(lon2 - lon1);
            double y = Math.Sin(dl) * Math.Cos(p2);
            double x = Math.Cos(p1) * Math.Sin(p2) - Math.Sin(p1) * Math.Cos(p2) * Math.Cos(dl);
            double deg = Math.Atan2(y, x) * 180.0 / Math.PI;
            return (deg + 360.0) % 360.0;
        }

        // "N", "NNE", "NE", ... "NNW". "" for a direction that is not a number.
        public static string Compass(double bearingDeg)
        {
            if (double.IsNaN(bearingDeg) || double.IsInfinity(bearingDeg))
            {
                return "";
            }
            double b = bearingDeg % 360.0;
            if (b < 0)
            {
                b += 360.0;
            }
            return Points[(int)Math.Floor((b + 11.25) / 22.5) % 16];
        }

        // "0.4 mi", "12 mi", "120 mi"; "0.6 km", "19 km": one decimal under 10,
        // where it still means something, none above.
        public static string DistanceText(double km, bool metric)
        {
            if (double.IsNaN(km) || double.IsInfinity(km) || km < 0)
            {
                return "";
            }
            double v = metric ? km : km / KmPerMile;
            string unit = metric ? " km" : " mi";
            double tenths = Math.Round(v, 1, MidpointRounding.AwayFromZero);
            if (tenths < 10)
            {
                return tenths.ToString("0.0", CultureInfo.InvariantCulture) + unit;
            }
            return Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + unit;
        }

        // "33.6670 N, 111.9802 W"
        public static string FormatLatLon(double lat, double lon)
        {
            return Math.Abs(lat).ToString("0.0000", CultureInfo.InvariantCulture) + ((lat < 0) ? " S, " : " N, ") +
                   Math.Abs(lon).ToString("0.0000", CultureInfo.InvariantCulture) + ((lon < 0) ? " W" : " E");
        }

        private static double Radians(double deg)
        {
            return deg * Math.PI / 180.0;
        }
    }
}
