// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The position report the Send Beacon key sends (the APRS page): this
// station's place, the picture it shows as on maps, and a comment. Built here
// and handed to the radio as a message is (Connection.Send); the radio's own
// beacon settings are not used or changed.

using System;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    // A picture a station shows as on maps: its table and code in APRS.
    public sealed class BeaconSymbol
    {
        public BeaconSymbol(string name, char table, char code)
        {
            Name = name;
            Table = table;
            Code = code;
        }

        public string Name { get; }
        public char Table { get; }
        public char Code { get; }
    }

    public static class Beacon
    {
        // APRS 1.0.1: the comment of a position report without a time.
        public const int MaxComment = 43;

        // Between two beacons from the key: a second click is not a second beacon.
        public const int WaitSeconds = 30;

        // How often the key's beacon goes again, in minutes; 0 for once. No
        // less than ten: the usual courtesy for a station that does not move.
        public static readonly int[] IntervalMinutes = { 0, 10, 15, 20, 30, 60 };

        // After the radio would not send a timed one: try again this soon.
        public const int RetrySeconds = 60;

        // "Just once", "Every 10 minutes", "Every hour".
        public static string IntervalText(int minutes)
        {
            if (minutes <= 0)
            {
                return "Just once";
            }
            return (minutes == 60) ? "Every hour" : "Every " + minutes.ToString(CultureInfo.InvariantCulture) + " minutes";
        }

        // The same, short, for a line: "every 10 min", "every hour".
        public static string IntervalShort(int minutes)
        {
            return (minutes == 60) ? "every hour" : "every " + minutes.ToString(CultureInfo.InvariantCulture) + " min";
        }

        // The index in IntervalMinutes of this many minutes; once when it is not there.
        public static int IntervalIndex(int minutes)
        {
            int i = Array.IndexOf(IntervalMinutes, minutes);
            return (i >= 0) ? i : 0;
        }

        // A beacon not heard back from a digipeater within this is not looked for.
        public const int RepeatWindowMinutes = 10;

        public static readonly BeaconSymbol[] Symbols =
        {
            new BeaconSymbol("House", '/', '-'),
            new BeaconSymbol("Car", '/', '>'),
            new BeaconSymbol("Pickup truck", '/', 'k'),
            new BeaconSymbol("Van", '/', 'v'),
            new BeaconSymbol("RV", '/', 'R'),
            new BeaconSymbol("Person on foot", '/', '['),
            new BeaconSymbol("Boat", '/', 's'),
        };

        // The index in Symbols of the one with this name; the house when none has it.
        public static int SymbolIndex(string name)
        {
            for (int i = 0; i < Symbols.Length; i++)
            {
                if (string.Equals(Symbols[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return 0;
        }

        // Where APRS is sent around the world, in Hz: North America and
        // others, Europe and Africa, Australia, New Zealand, Japan and China,
        // Argentina, Brazil, Thailand.
        public static readonly long[] Frequencies =
        {
            144390000, 144800000, 145175000, 144575000, 144640000, 144930000, 145570000, 145525000,
        };

        public static bool IsAprsFrequency(long hz)
        {
            foreach (long f in Frequencies)
            {
                if (Math.Abs(hz - f) <= 2500)
                {
                    return true;
                }
            }
            return false;
        }

        // "=3303.07N/11202.47W-comment". "=": this station takes messages,
        // as this program answers them.
        public static string BuildPosition(double lat, double lon, BeaconSymbol symbol, string comment)
        {
            lat = Math.Max(-90.0, Math.Min(90.0, lat));
            lon = Math.Max(-180.0, Math.Min(180.0, lon));
            return "=" + DegMin(lat, 2) + ((lat < 0) ? "S" : "N") + symbol.Table +
                   DegMin(lon, 3) + ((lon < 0) ? "W" : "E") + symbol.Code + CleanComment(comment);
        }

        // Degrees and minutes to the hundredth: "3303.07", "11202.47".
        private static string DegMin(double value, int degreeDigits)
        {
            double a = Math.Abs(value);
            int deg = (int)Math.Floor(a);
            double min = Math.Round((a - deg) * 60.0, 2);
            if (min >= 60.0)
            {
                deg++;
                min = 0.0;
            }
            return deg.ToString(new string('0', degreeDigits), CultureInfo.InvariantCulture) +
                   min.ToString("00.00", CultureInfo.InvariantCulture);
        }

        // The comment as it goes on the air: plain letters, figures and marks
        // (APRS is not sure of anything else), no | or ~, which mean something
        // to receivers, and no more than MaxComment characters.
        public static string CleanComment(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in text ?? "")
            {
                if (c < ' ' || c > '~' || c == '|' || c == '~')
                {
                    continue;
                }
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            return (s.Length > MaxComment) ? s.Substring(0, MaxComment).TrimEnd() : s;
        }

        public static string FrequencyText(long hz)
        {
            return (hz / 1000000.0).ToString("0.000", CultureInfo.InvariantCulture) + " MHz";
        }
    }
}
