// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A voice frequency a station names in its packets, where it can be called:
// "145.310MHz C107 -060 Back in Q", "146.52 MHz Enroute", "Monitoring
// 446.000". The APRS frequency spec (aprs.org/info/freqspec.txt) puts it in
// the first ten bytes of the comment as FFF.FFFMHz or FFF.FF MHz, followed by
// a tone and an offset; people also write it anywhere in the comment, with or
// without MHz, so any 2 m or 70 cm frequency in the text is taken.
//
// After the frequency, in any order, up to six words are read:
//   T107  a tone sent (107.2 Hz: the spec drops the tenths); C107 sent and
//         opened on; D023 a DCS code sent; Toff no tone, and simplex. A small
//         first letter (t107) means narrow FM. PL103.5, "PL 103.5",
//         "Tone: 100", 100.0Hz and a bare 162.2 are read as T, "DCS 023" as
//         D. A tone is the radio's nearest to what is written: T104 and
//         "PL 104", rounded, are 103.5 Hz.
//   -060  the shift, in tens of kHz: -600 kHz; +500 is +5 MHz; -000 simplex.
//         People write -600 for 600 kHz, which as the spec reads it would be
//         6 MHz, more than 2 m has room for: on 2 m that is read as kHz. -5,
//         +0.6 and -5MHz are in MHz, -600k in kHz, and - or + alone is the
//         band's usual shift that way.
//   CC1   on DMR, the colour code; TS1 the time slot (TS1&2: the first).
//   R25m  the range: passed over.
// With no shift given, the spec says radios use the region's standard one:
// here the US band plan's, as the radio's users are in the US.
// DMR named just before the frequency or after it ("DMR RPTR 447.500 -5 CC1
// TS1&2") makes it a DMR channel. A frequency named with D-STAR, Fusion and
// the like is left alone: the radio cannot talk on it.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenGD77Companion.Core
{
    public sealed class VoiceChannel
    {
        // The CTCSS tones the MD-9600 has, in tenths of a hertz (trx.c).
        private static readonly int[] Tones =
        {
            670, 693, 719, 744, 770, 797, 825, 854, 885, 915, 948, 974, 1000, 1035, 1072, 1109, 1148, 1188, 1230, 1273,
            1318, 1365, 1413, 1462, 1514, 1567, 1598, 1622, 1655, 1679, 1713, 1738, 1773, 1799, 1835, 1862, 1899, 1928,
            1966, 1995, 2035, 2065, 2107, 2181, 2257, 2291, 2336, 2418, 2503, 2541,
        };

        // Its DCS codes (trx.c), as written: three octal figures.
        private static readonly string[] Codes =
        {
            "023", "025", "026", "031", "032", "043", "047", "051", "054", "065", "071", "072", "073", "074",
            "114", "115", "116", "125", "131", "132", "134", "143", "152", "155", "156", "162", "165", "172", "174",
            "205", "223", "226", "243", "244", "245", "251", "261", "263", "265", "271",
            "306", "311", "315", "331", "343", "345", "351", "364", "365", "371",
            "411", "412", "413", "423", "431", "432", "445", "464", "465", "466",
            "503", "506", "516", "532", "546", "565",
            "606", "612", "624", "627", "631", "632", "654", "662", "664",
            "703", "712", "723", "731", "732", "734", "743", "754",
        };

        // The radio's tones, for a channel typed in by hand (NewChannel).
        public static IList<int> CtcssTenths { get { return Array.AsReadOnly(Tones); } }
        public static IList<string> DcsCodes { get { return Array.AsReadOnly(Codes); } }

        // The other name of a DCS code. A code is 23 bits sent round and
        // round: 9 of the code, 3 fixed, 11 check bits (Golay). Sent inverted,
        // they are the bits of another code sent upright: D023 inverted is
        // D047, to any receiver. The radio's tone scan finds the bits and
        // names the upright code, so the words for a code found say the
        // other name as well. Takes and gives a tone as the link writes it
        // ("D023" gives "D047I"); "" for a tone that is not a DCS code, or
        // whose other name is not a code of the radio's list.
        public static string DcsSameAs(string tone)
        {
            Match m = Regex.Match(tone ?? "", "^D([0-7]{3})(I?)$", RegexOptions.CultureInvariant);
            if (!m.Success)
            {
                return "";
            }
            uint word = ~DcsWord(Convert.ToUInt32(m.Groups[1].Value, 8)) & 0x7FFFFF;
            for (int turn = 0; turn < 23; turn++)
            {
                uint w = ((word << turn) | (word >> (23 - turn))) & 0x7FFFFF;
                if (((w >> 9) & 7) == 4 && DcsWord(w & 0x1FF) == w)
                {
                    string name = Convert.ToString(w & 0x1FF, 8).PadLeft(3, '0');
                    if (name != "345" && Array.IndexOf(Codes, name) >= 0) // the list's 345 is 532 by another name
                    {
                        return "D" + name + ((m.Groups[2].Length > 0) ? "" : "I");
                    }
                }
            }
            return "";
        }

        // The 23 bits of a DCS code: the code, 100, and the check bits.
        private static uint DcsWord(uint code)
        {
            uint data = 0x800 | (code & 0x1FF), check = data;
            for (int i = 0; i < 12; i++)
            {
                if ((check & 1) != 0)
                {
                    check ^= 0xC75;
                }
                check >>= 1;
            }
            return (check << 12) | data;
        }

        // APRS frequencies: a station saying it is on one is saying where its
        // packets go, not where to call it. North America, Europe, Australia, the ISS.
        private static readonly long[] AprsHz = { 144390000, 144800000, 145175000, 145825000 };

        private static readonly Regex Figure = new Regex(@"(?<![\d.])((?:14[4-7]|4[2-4]\d)\.\d{2,4})(?!\d)(\s?MHz)?",
                                                         RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ToneWord = new Regex(@"^(PL|Pl|pl|[TtCcDd])[:=]?(\d{2,3})(?:\.(\d)\d?)?(?:[Hh][Zz])?$", RegexOptions.CultureInvariant);
        private static readonly Regex ToneFigures = new Regex(@"^(\d{2,3})(?:\.(\d)\d?)?(?:[Hh][Zz])?$", RegexOptions.CultureInvariant);
        // A tone written with no letter before it: 162.2, 100.0Hz, 100Hz.
        private static readonly Regex BareTone = new Regex(@"^\d{2,3}(?:\.\d\d?(?:[Hh][Zz])?|[Hh][Zz])$", RegexOptions.CultureInvariant);
        private static readonly Regex ShiftWord = new Regex(@"^([+-])(\d{3})$", RegexOptions.CultureInvariant);
        private static readonly Regex ShiftMHz = new Regex(@"^([+-])(\d{1,2}(?:\.\d{1,3})?)(?:M|MHz)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ShiftKHz = new Regex(@"^([+-])(\d{2,4})(?:k|kHz)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DmrWord = new Regex(@"^(CC|TS)[:=#]?(\d{1,2})(?:[&+/-]\d)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex RangeWord = new Regex(@"^R\d{1,3}[mk]$", RegexOptions.CultureInvariant);
        private static readonly Regex Digital = new Regex(@"\b(D-?STAR|C4FM|YSF|FUSION|WIRES|P25|NXDN|M17|DMR)\b",
                                                          RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private VoiceChannel()
        {
        }

        public long RxHz { get; private set; }          // what it is heard on
        public long TxHz { get; private set; }          // what to transmit on: RxHz when simplex
        public int ToneTenths { get; private set; }     // the CTCSS tone, 1072 for 107.2 Hz; 0 for none
        public string Dcs { get; private set; }         // the DCS code, "023"; null for none
        public bool ToneBothWays { get; private set; }  // C: the radio opens only on the tone too
        public bool Narrow { get; private set; }        // FMN
        public bool ShiftAssumed { get; private set; }  // the band plan's shift: the packet named none
        public bool Dmr { get; private set; }           // a DMR channel: no tones, a colour code and a time slot
        public int ColourCode { get; private set; } = -1; // on DMR, 0 to 15; -1 when the packet names none
        public int Slot { get; private set; }           // on DMR, 1 or 2; 0 when the packet names none

        public long ShiftHz { get { return TxHz - RxHz; } }

        public string Mode { get { return Dmr ? "DMR" : Narrow ? "FMN" : "FMW"; } }

        // For TUNE: "0" for none, "1072", "D023".
        public string TxTone
        {
            get
            {
                if (Dcs != null)
                {
                    return "D" + Dcs;
                }
                return ToneTenths.ToString(CultureInfo.InvariantCulture);
            }
        }

        public string RxTone
        {
            get { return (ToneBothWays && ToneTenths > 0) ? ToneTenths.ToString(CultureInfo.InvariantCulture) : "0"; }
        }

        // "145.310"
        public string FrequencyText
        {
            get { return (RxHz / 1000000m).ToString("0.000##", CultureInfo.InvariantCulture); }
        }

        // "-600 kHz", "+5 MHz", "simplex"
        public string ShiftText
        {
            get
            {
                long shift = ShiftHz;
                if (shift == 0)
                {
                    return "simplex";
                }
                string sign = (shift > 0) ? "+" : "-";
                long size = Math.Abs(shift);
                return sign + ((size % 1000000 == 0) ? (size / 1000000).ToString(CultureInfo.InvariantCulture) + " MHz"
                                                      : (size / 1000m).ToString("0.#", CultureInfo.InvariantCulture) + " kHz");
            }
        }

        // "tone 107.2 Hz", "DCS 023", "no tone"
        public string ToneText
        {
            get
            {
                if (Dcs != null)
                {
                    return "DCS " + Dcs;
                }
                if (ToneTenths > 0)
                {
                    return "tone " + (ToneTenths / 10m).ToString("0.0", CultureInfo.InvariantCulture) + " Hz" + (ToneBothWays ? " both ways" : "");
                }
                return "no tone";
            }
        }

        // "CC1, TS1" on DMR, what the packet names of them
        public string DmrText
        {
            get
            {
                string text = (ColourCode >= 0) ? "CC" + ColourCode.ToString(CultureInfo.InvariantCulture) : "";
                if (Slot > 0)
                {
                    text += ((text.Length > 0) ? ", " : "") + "TS" + Slot.ToString(CultureInfo.InvariantCulture);
                }
                return text;
            }
        }

        // What goes with the frequency: "-600 kHz, tone 107.2 Hz"; on DMR
        // "-5 MHz, CC1, TS1".
        public string SettingsText
        {
            get
            {
                string shift = ShiftText + (ShiftAssumed ? " (standard)" : "");
                if (Dmr)
                {
                    return shift + ((DmrText.Length > 0) ? ", " + DmrText : "");
                }
                return shift + ", " + ToneText;
            }
        }

        // "145.310 MHz FMW, -600 kHz, tone 107.2 Hz", "447.500 MHz DMR, -5 MHz, CC1, TS1"
        public string Text
        {
            get { return FrequencyText + " MHz " + Mode + ", " + SettingsText; }
        }

        // The map's tab: "447.500", and DMR after it for a DMR channel.
        public string TabText
        {
            get { return Dmr ? FrequencyText + " DMR" : FrequencyText; }
        }

        // How well one of the radio's saved channels fits this frequency, for
        // Tune radio to put the radio on the channel and not its VFO: -1 when
        // it cannot be used (another receive frequency, FM against DMR, or
        // receive only); otherwise the more of what the packet names agrees
        // with the channel, the higher: the transmit frequency most, then the
        // tone (on DMR the colour code), then the rest.
        public int Fits(RadioChannel c)
        {
            if (c == null || c.RxHz != RxHz || c.IsFm == Dmr || c.RxOnly)
            {
                return -1;
            }
            int fit = (c.TxHz == TxHz) ? 8 : 0;
            if (c.HasDetails)
            {
                if (Dmr)
                {
                    fit += (ColourCode >= 0 && c.ColourCode == ColourCode) ? 4 : 0;
                    fit += (Slot > 0 && c.Slot == Slot) ? 1 : 0;
                }
                else
                {
                    fit += (c.TxTone == TxTone) ? 4 : 0;
                    fit += (c.RxTone == RxTone) ? 2 : 0;
                }
            }
            if (!Dmr && (c.Width == "12.5") == Narrow)
            {
                fit += 1;
            }
            return fit;
        }

        // What of a channel that fits differs from what the packet names: its
        // name ("tone") and in words ("the channel has PL 100.0, the station
        // names tone 103.5 Hz"); none when the packet named nothing of it (a
        // band plan shift, no tone given).
        public List<KeyValuePair<string, string>> Differences(RadioChannel c)
        {
            var said = new List<KeyValuePair<string, string>>();
            if (c == null)
            {
                return said;
            }
            if (!ShiftAssumed && c.TxHz != TxHz)
            {
                string theirs = (c.OffsetText.Length > 0) ? c.OffsetText + " MHz" : "simplex";
                said.Add(new KeyValuePair<string, string>("offset", "the channel has " + theirs + ", the station names " + ShiftText));
            }
            if (c.HasDetails && Dmr && ColourCode >= 0 && c.ColourCode != ColourCode)
            {
                said.Add(new KeyValuePair<string, string>("colour code", "the channel has CC" + c.ColourCode.ToString(CultureInfo.InvariantCulture) +
                                                                         ", the station names CC" + ColourCode.ToString(CultureInfo.InvariantCulture)));
            }
            if (c.HasDetails && !Dmr && (ToneTenths > 0 || Dcs != null) && c.TxTone != TxTone)
            {
                string theirs = RadioChannel.ToneWords(c.TxTone, "0");
                said.Add(new KeyValuePair<string, string>("tone", "the channel has " + ((theirs.Length > 0) ? theirs : "no tone") + ", the station names " + ToneText));
            }
            return said;
        }

        // The first frequency in the text that the radio can be tuned to for
        // voice, leaving out the APRS ones and the one the packet came in on;
        // null when there is none.
        public static VoiceChannel Find(string text, long heardOnHz)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }
            int after = 0;   // where the last figure ended: the words before a figure are looked at from there
            foreach (Match m in Figure.Matches(text))
            {
                string before = text.Substring(after, m.Index - after);
                after = m.Index + m.Length;
                decimal mhz;
                if (!decimal.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out mhz))
                {
                    continue;
                }
                long hz = (long)Math.Round(mhz * 1000000m);
                if (hz == heardOnHz || Array.IndexOf(AprsHz, hz) >= 0 || !InBand(hz))
                {
                    continue;
                }
                var v = new VoiceChannel { RxHz = hz, TxHz = hz };
                if (v.ReadBefore(before) && v.ReadAfter(text.Substring(m.Index + m.Length)))
                {
                    return v;
                }
            }
            return null;
        }

        // 2 m and 70 cm, as amateurs have them in the US.
        public static bool InBand(long hz)
        {
            return (hz >= 144000000 && hz < 148000000) || (hz >= 420000000 && hz < 450000000);
        }

        private static readonly char[] Spaces = { ' ', '\t', '/', ',', ';', '(', ')' };

        // The two words before the frequency: "DMR RPTR 447.500". False when
        // they name a mode the radio does not have.
        private bool ReadBefore(string before)
        {
            string[] words = before.Split(Spaces, StringSplitOptions.RemoveEmptyEntries);
            for (int i = Math.Max(0, words.Length - 2); i < words.Length; i++)
            {
                if (!ReadDigital(words[i]))
                {
                    return false;
                }
            }
            return true;
        }

        // A word naming a digital mode: DMR makes this a DMR channel; any
        // other is one the radio cannot talk on (false).
        private bool ReadDigital(string word)
        {
            Match d = Digital.Match(word);
            if (!d.Success)
            {
                return true;
            }
            if (d.Groups[1].Value.Equals("DMR", StringComparison.OrdinalIgnoreCase))
            {
                Dmr = true;
                return true;
            }
            return false;
        }

        // The words after the frequency. False when they say it is not for
        // this radio.
        private bool ReadAfter(string rest)
        {
            string[] words = rest.Split(Spaces, StringSplitOptions.RemoveEmptyEntries);
            bool shiftSaid = false;
            for (int i = 0; i < words.Length && i < 6; i++)
            {
                string w = words[i];
                string next = (i + 1 < words.Length) ? words[i + 1] : "";
                string keyword = w.TrimEnd(':', '=');   // "Tone: 100", "PL= 100"
                if (w.Equals("MHz", StringComparison.OrdinalIgnoreCase) || w.Equals("FM", StringComparison.OrdinalIgnoreCase) ||
                    w.Equals("RPTR", StringComparison.OrdinalIgnoreCase) || w.Equals("RPT", StringComparison.OrdinalIgnoreCase))
                {
                    continue;   // "146.52  MHz": the figure's own word; "447.500 DMR RPTR"
                }
                if (Digital.IsMatch(w))
                {
                    if (!ReadDigital(w))
                    {
                        return false;
                    }
                    continue;
                }
                Match t = ToneWord.Match(w);
                Match s = ShiftWord.Match(w);
                Match mhz = ShiftMHz.Match(w);
                Match khz = ShiftKHz.Match(w);
                Match dmr = DmrWord.Match(w);
                if (dmr.Success)
                {
                    ReadDmr(dmr.Groups[1].Value, dmr.Groups[2].Value);
                }
                else if ((w.Equals("CC", StringComparison.OrdinalIgnoreCase) || w.Equals("TS", StringComparison.OrdinalIgnoreCase)) &&
                         Regex.IsMatch(next, @"^\d{1,2}$"))
                {
                    ReadDmr(w, next);   // "CC 1"
                    i++;
                }
                else if ((keyword.Equals("PL", StringComparison.OrdinalIgnoreCase) || keyword.Equals("tone", StringComparison.OrdinalIgnoreCase) ||
                          keyword.Equals("CTCSS", StringComparison.OrdinalIgnoreCase)) && ToneFigures.IsMatch(next))
                {
                    if (!ReadTone(ToneWord.Match("PL" + next)))   // "PL 103.5"
                    {
                        break;
                    }
                    i++;
                }
                else if (keyword.Equals("DCS", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(next, @"^\d{2,3}$"))
                {
                    if (!ReadTone(ToneWord.Match("D" + next)))   // "DCS 023"
                    {
                        break;
                    }
                    i++;
                }
                else if (ToneTenths == 0 && Dcs == null && BareTone.IsMatch(w))
                {
                    if (!ReadTone(ToneWord.Match("PL" + w)))   // "162.2", "100Hz"
                    {
                        break;
                    }
                }
                else if (t.Success)
                {
                    if (!ReadTone(t))
                    {
                        break;
                    }
                }
                else if (w.Equals("Toff", StringComparison.OrdinalIgnoreCase))
                {
                    Narrow = w[0] == 't';
                    shiftSaid = true;   // the spec: no tone, forced simplex
                }
                else if (s.Success)
                {
                    long size = int.Parse(s.Groups[2].Value, CultureInfo.InvariantCulture) * 10000L;
                    if (RxHz < 300000000 && size >= 2000000)
                    {
                        size /= 10;   // -600 on 2 m: 600 kHz, as people write it, not the spec's 6 MHz
                    }
                    Shift(s.Groups[1].Value, size);
                    shiftSaid = true;
                }
                else if (mhz.Success)
                {
                    decimal size = decimal.Parse(mhz.Groups[2].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
                    if (size > 10)
                    {
                        break;
                    }
                    Shift(mhz.Groups[1].Value, (long)(size * 1000000m));
                    shiftSaid = true;
                }
                else if (khz.Success)
                {
                    Shift(khz.Groups[1].Value, int.Parse(khz.Groups[2].Value, CultureInfo.InvariantCulture) * 1000L);
                    shiftSaid = true;
                }
                else if (w == "-" || w == "+")
                {
                    Shift(w, (RxHz < 300000000) ? 600000 : 5000000);   // the band's usual shift, that way
                    shiftSaid = true;
                }
                else if (w == "1750" || w == "l750")
                {
                    Narrow = w[0] == 'l';   // a tone burst: the radio's own key sends it
                }
                else if (!RangeWord.IsMatch(w))
                {
                    break;
                }
            }
            if (!shiftSaid)
            {
                TxHz = RxHz + StandardShift(RxHz);
                ShiftAssumed = TxHz != RxHz;
            }
            if (Dmr)
            {
                Narrow = false;
                ToneTenths = 0;
                Dcs = null;
                ToneBothWays = false;
            }
            return RadioSettings.CanTune(TxHz);
        }

        private void Shift(string sign, long size)
        {
            TxHz = RxHz + ((sign == "-") ? -size : size);
        }

        // CC1, TS2: kept on a DMR channel, the first of each.
        private void ReadDmr(string what, string figures)
        {
            int n = int.Parse(figures, CultureInfo.InvariantCulture);
            if (what.Equals("CC", StringComparison.OrdinalIgnoreCase))
            {
                if (ColourCode < 0 && n <= 15)
                {
                    ColourCode = n;
                }
            }
            else if (Slot == 0 && (n == 1 || n == 2))
            {
                Slot = n;
            }
        }

        private bool ReadTone(Match t)
        {
            if (!t.Success)
            {
                return false;
            }
            char letter = t.Groups[1].Value[0];
            if (t.Groups[1].Value.Length == 2)
            {
                letter = 'T';   // PL, pl: a tone sent, wide or narrow not said
            }
            string figures = t.Groups[2].Value;
            if (char.ToUpperInvariant(letter) == 'D')
            {
                string code = figures.PadLeft(3, '0');
                if (Array.IndexOf(Codes, code) < 0)
                {
                    return false;
                }
                Dcs = code;
            }
            else
            {
                int whole = int.Parse(figures, CultureInfo.InvariantCulture);
                int tenths = t.Groups[3].Success ? int.Parse(t.Groups[3].Value, CultureInfo.InvariantCulture) : -1;
                int found = NearestTone(whole, tenths);
                if (found == 0)
                {
                    return false;
                }
                ToneTenths = found;
                ToneBothWays = char.ToUpperInvariant(letter) == 'C';
            }
            Narrow = char.IsLower(letter);
            return true;
        }

        // The radio's tone for one written as whole hertz and tenths (-1 when
        // none are written), in tenths; 0 when none is near. 107 is 107.2,
        // as the spec drops the tenths; 104, rounded, is 103.5; 72 is 71.9.
        // With the tenths written, the nearest within half a hertz.
        public static int NearestTone(int whole, int tenths)
        {
            if (tenths < 0)
            {
                foreach (int tone in Tones)
                {
                    if (tone / 10 == whole)
                    {
                        return tone;
                    }
                }
            }
            int wanted = whole * 10 + Math.Max(tenths, 0);
            int reach = (tenths < 0) ? 10 : 5;
            int found = 0;
            foreach (int tone in Tones)
            {
                if (Math.Abs(tone - wanted) <= reach && (found == 0 || Math.Abs(tone - wanted) < Math.Abs(found - wanted)))
                {
                    found = tone;
                }
            }
            return found;
        }

        // The US band plan's repeater shift for an output frequency; 0 where
        // it is a simplex frequency.
        public static long StandardShift(long hz)
        {
            if ((hz >= 145100000 && hz < 145500000) || (hz >= 146610000 && hz < 147000000))
            {
                return -600000;
            }
            if (hz >= 147000000 && hz < 147400000)
            {
                return 600000;
            }
            if (hz >= 442000000 && hz < 445000000)
            {
                return 5000000;
            }
            if (hz >= 447000000 && hz < 450000000)
            {
                return -5000000;
            }
            return 0;
        }
    }
}
