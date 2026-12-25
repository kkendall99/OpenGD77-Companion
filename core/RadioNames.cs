// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The names list as the radio keeps it in its own flash, so that the radio
// itself names the DMR stations it hears (Push to radio on the Settings
// page). Made from RadioID.net's list (core/DmrIds.cs), written by
// Connection.PushNames (core/ConnectionNames.cs).
//
// The form is the firmware's (uiUtilities.c, dmrIDCacheInit() and
// dmrIDLookup()), the one the CPS writes:
//
//   0x50000   12 bytes: "IdN", the length of a record + 0x4A, "001" and 0,
//             how many records (4 bytes, low first)
//             then records, as many whole ones as fit before 0x90000
//   0xD8000   the rest of them
//
// "IdN" says that an ID is three bytes (low first), that the text after it is
// packed six bits to a letter, and that the second part starts behind the
// voice prompts, which are left alone ("Idn" would write over them). The
// records are in the order of their IDs. The radio has 16 MB of flash, of
// which the GPS log has the last 2.
//
// A record's text is what the radio's small screen has room for: callsign,
// first name, town, state, with the states of the USA and Canada as their two
// letters. The radio shows the first word on one line and the rest under it.
// Its letters are A to Z, a to z, 0 to 9, the space and the full stop.

using System;
using System.Collections.Generic;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class RadioNames
    {
        public const int SectorLong = 4096;      // the flash is erased and written so many bytes at a time
        public const int TextLong = 32;          // a multiple of 4: three bytes hold four letters
        public const int RecordLong = 3 + TextLong * 3 / 4;
        public const int FirstAt = 0x50000;
        public const int FirstLong = 0x40000;
        public const int SecondAt = 0xD8000;
        public const int EndAt = 14 * 1024 * 1024;   // the GPS log starts here
        public const int HeaderLong = 12;
        private const int InFirst = (FirstLong - HeaderLong) / RecordLong;
        public const int Most = InFirst + (EndAt - SecondAt) / RecordLong;

        private readonly byte[] first, second;

        // records: in the order of their IDs, no ID twice.
        private RadioNames(IList<KeyValuePair<int, string>> records)
        {
            Count = Math.Min(Most, records.Count);
            int inFirst = Math.Min(InFirst, Count), inSecond = Count - inFirst;
            first = Blank(HeaderLong + inFirst * RecordLong);
            second = Blank(inSecond * RecordLong);
            first[0] = (byte)'I';
            first[1] = (byte)'d';
            first[2] = (byte)'N';
            first[3] = (byte)(RecordLong + 0x4A);
            first[4] = first[5] = (byte)'0';
            first[6] = (byte)'1';
            first[7] = 0;
            for (int i = 0; i < 4; i++)
            {
                first[8 + i] = (byte)(Count >> (8 * i));
            }
            for (int i = 0; i < Count; i++)
            {
                byte[] part = (i < inFirst) ? first : second;
                int at = (i < inFirst) ? HeaderLong + i * RecordLong : (i - inFirst) * RecordLong;
                int id = records[i].Key;
                part[at] = (byte)id;
                part[at + 1] = (byte)(id >> 8);
                part[at + 2] = (byte)(id >> 16);
                Pack(records[i].Value, part, at + 3);
            }
        }

        public int Count { get; private set; }

        // How many sectors of the radio's flash it takes; sector 0 is the one
        // with the heading, without which the radio has no list.
        public int Sectors { get { return (first.Length + second.Length) / SectorLong; } }

        public int AddressOf(int sector)
        {
            int inFirst = first.Length / SectorLong;
            return (sector < inFirst) ? FirstAt + sector * SectorLong : SecondAt + (sector - inFirst) * SectorLong;
        }

        // A part of a sector, into the bytes of a request.
        public void Copy(int sector, int from, byte[] into, int at, int count)
        {
            int inFirst = first.Length / SectorLong;
            Buffer.BlockCopy((sector < inFirst) ? first : second, ((sector < inFirst) ? sector : sector - inFirst) * SectorLong + from, into, at, count);
        }

        // From records in any order; of an ID that is there twice, the first.
        public static RadioNames From(IEnumerable<DmrIdRecord> records)
        {
            var byId = new SortedDictionary<int, string>();
            foreach (DmrIdRecord r in records)
            {
                if (r != null && r.Id > 0 && r.Id <= DmrTalker.MaxId && !byId.ContainsKey(r.Id))
                {
                    string text = TextOf(r);
                    if (text.Length > 0)
                    {
                        byId.Add(r.Id, text);
                    }
                }
            }
            return new RadioNames(new List<KeyValuePair<int, string>>(byId));
        }

        // Whole sectors of erased flash with room for so many bytes.
        private static byte[] Blank(int bytes)
        {
            var b = new byte[(bytes + SectorLong - 1) / SectorLong * SectorLong];
            for (int i = 0; i < b.Length; i++)
            {
                b[i] = 0xFF;
            }
            return b;
        }

        // "W7ABC Kevin Phoenix AZ": as many whole words as fit.
        public static string TextOf(DmrIdRecord r)
        {
            string state = r.State;
            string letters;
            if ((r.Country == "United States" || r.Country == "Canada") && States.TryGetValue(state, out letters))
            {
                state = letters;
            }
            if (string.Equals(state, r.City, StringComparison.OrdinalIgnoreCase))
            {
                state = ""; // Berlin, Berlin
            }
            var text = new StringBuilder();
            foreach (string word in Plain(r.Callsign + " " + r.FirstName + " " + r.City + " " + state).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (text.Length + 1 + word.Length > TextLong)
                {
                    if (text.Length == 0)
                    {
                        text.Append(word, 0, TextLong);
                    }
                    break;
                }
                if (text.Length > 0)
                {
                    text.Append(' ');
                }
                text.Append(word);
            }
            return text.ToString();
        }

        // Only the letters the radio has: accents dropped, a hyphen or another
        // sign a space, an alphabet it cannot show left out.
        private static string Plain(string s)
        {
            var b = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                string plain;
                if (c < 128)
                {
                    b.Append((IndexOf(c) >= 0) ? c.ToString() : (c == '\'' || c == '`') ? "" : " ");
                }
                else if (Folded.TryGetValue(c, out plain))
                {
                    b.Append(plain);
                }
            }
            return b.ToString();
        }

        // A letter's place in the radio's table (DECOMPRESS_LUT in
        // uiUtilities.c); -1 for one that is not in it.
        private static int IndexOf(char c)
        {
            return (c == ' ') ? 0
                 : (c >= '0' && c <= '9') ? 1 + (c - '0')
                 : (c >= 'A' && c <= 'Z') ? 11 + (c - 'A')
                 : (c >= 'a' && c <= 'z') ? 37 + (c - 'a')
                 : (c == '.') ? 63 : -1;
        }

        private static void Pack(string text, byte[] into, int at)
        {
            for (int i = 0; i < TextLong; i += 4)
            {
                int bits = 0;
                for (int k = 0; k < 4; k++)
                {
                    bits = (bits << 6) | ((i + k < text.Length) ? Math.Max(0, IndexOf(text[i + k])) : 0);
                }
                into[at++] = (byte)(bits >> 16);
                into[at++] = (byte)(bits >> 8);
                into[at++] = (byte)bits;
            }
        }

        private static readonly Dictionary<char, string> Folded = Fold(
            "A ÀÁÂÃÄÅĀĂĄ", "a àáâãäåāăą", "C ÇĆĈĊČ", "c çćĉċč", "D ĎĐÐ", "d ďđð", "E ÈÉÊËĒĔĖĘĚ", "e èéêëēĕėęě",
            "G ĜĞĠĢ", "g ĝğġģ", "H ĤĦ", "h ĥħ", "I ÌÍÎÏĨĪĬĮİ", "i ìíîïĩīĭįı", "J Ĵ", "j ĵ", "K Ķ", "k ķ",
            "L ĹĻĽĿŁ", "l ĺļľŀł", "N ÑŃŅŇ", "n ñńņň", "O ÒÓÔÕÖØŌŎŐ", "o òóôõöøōŏő", "R ŔŖŘ", "r ŕŗř",
            "S ŚŜŞŠȘ", "s śŝşšș", "T ŢŤŦȚ", "t ţťŧț", "U ÙÚÛÜŨŪŬŮŰŲ", "u ùúûüũūŭůűų", "W Ŵ", "w ŵ",
            "Y ÝŶŸ", "y ýŷÿ", "Z ŹŻŽ", "z źżž", "ss ß", "AE Æ", "ae æ", "OE Œ", "oe œ", "Th Þ", "th þ");

        private static Dictionary<char, string> Fold(params string[] lines)
        {
            var made = new Dictionary<char, string>();
            foreach (string line in lines)
            {
                int gap = line.IndexOf(' ');
                foreach (char c in line.Substring(gap + 1))
                {
                    made[c] = line.Substring(0, gap);
                }
            }
            return made;
        }

        // As RadioID.net's list spells them.
        private static readonly Dictionary<string, string> States = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Alabama", "AL" }, { "Alaska", "AK" }, { "Arizona", "AZ" }, { "Arkansas", "AR" }, { "California", "CA" }, { "Colorado", "CO" },
            { "Connecticut", "CT" }, { "Delaware", "DE" }, { "District of Columbia", "DC" }, { "Florida", "FL" }, { "Georgia", "GA" }, { "Hawaii", "HI" },
            { "Idaho", "ID" }, { "Illinois", "IL" }, { "Indiana", "IN" }, { "Iowa", "IA" }, { "Kansas", "KS" }, { "Kentucky", "KY" },
            { "Louisiana", "LA" }, { "Maine", "ME" }, { "Maryland", "MD" }, { "Massachusetts", "MA" }, { "Michigan", "MI" }, { "Minnesota", "MN" },
            { "Mississippi", "MS" }, { "Missouri", "MO" }, { "Montana", "MT" }, { "Nebraska", "NE" }, { "Nevada", "NV" }, { "New Hampshire", "NH" },
            { "New Jersey", "NJ" }, { "New Mexico", "NM" }, { "New York", "NY" }, { "North Carolina", "NC" }, { "North Dakota", "ND" }, { "Ohio", "OH" },
            { "Oklahoma", "OK" }, { "Oregon", "OR" }, { "Pennsylvania", "PA" }, { "Rhode Island", "RI" }, { "South Carolina", "SC" }, { "South Dakota", "SD" },
            { "Tennessee", "TN" }, { "Texas", "TX" }, { "Utah", "UT" }, { "Vermont", "VT" }, { "Virginia", "VA" }, { "Washington", "WA" },
            { "West Virginia", "WV" }, { "Wisconsin", "WI" }, { "Wyoming", "WY" },
            { "Alberta", "AB" }, { "British Columbia", "BC" }, { "Manitoba", "MB" }, { "New Brunswick", "NB" }, { "Newfoundland", "NL" },
            { "Newfoundland and Labrador", "NL" }, { "Nova Scotia", "NS" }, { "Nunavut", "NU" }, { "Northwest Territories", "NT" }, { "Northern Territories", "NT" },
            { "Ontario", "ON" }, { "Prince Edward Island", "PE" }, { "Quebec", "QC" }, { "Saskatchewan", "SK" }, { "Yukon", "YT" },
        };
    }
}
