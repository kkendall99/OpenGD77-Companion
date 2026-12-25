// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A channel typed in by hand for the New key of the Channel page, to be added
// to the radio's codeplug (NEWCH, link version 10), or one of its channels
// changed by a double click on it (EDITCH): what it is, whether the
// radio can take it, and the request that asks for it. The checks are the
// radio's own (aprsKissRadio.c, kissRadioNewChannel()), made here first so
// that the person typing is told at once and in words.

using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenGD77Companion.Core
{
    public sealed class NewChannel
    {
        public const int MaxName = 16;           // the codeplug's names are 16 characters
        public const int MaxTalkGroup = 16777215;
        public const int MaxTgLists = 76;            // the radio's TG lists, numbered 1 to 76
        public const int MaxTalkGroupsInList = 32;

        private static readonly Regex ToneTyped = new Regex(@"^(?:PL|CTCSS|T)?\s*(\d{2,3})(?:\.(\d))?(?:\s*HZ)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex CodeTyped = new Regex(@"^(?:DCS|D)\s*([0-7]{3})\s*(I|N)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public int Number;              // RadioChannel.Number of the channel edited; 0 for a new one
        public string Name = "";
        public int Zone;                // RadioZone.Number; All Channels (the last) for no zone of its own
        public long RxHz;
        public long TxHz;               // RxHz when simplex
        public string Mode = "FMW";     // FMW, FMN or DMR (RadioSettings.Modes)
        public string RxTone = "0";     // FM: as TUNE says them, "0" none, "1000" (100.0 Hz), "D023", "D023I"
        public string TxTone = "0";
        public int ColourCode = 1;      // DMR: 0 to 15
        public int Slot = 1;            // 1 or 2
        public int TalkGroup;           // the talk group it transmits to, 0 for none (the radio then uses TG 9)
        public int TgList;              // the radio's TG list number, 0 for none
        public string Power = "";       // as CHANNEL's pw= says it: "radio" (Master), milliwatts, "+W-"; "" not said: Master when new, kept when edited
        public bool? RxOnly;            // the radio never transmits on it; null not said: not when new, kept when edited (link version 22)

        public bool Dmr { get { return Mode == "DMR"; } }

        // Why the radio would refuse it, in words for the person typing; null
        // when it can go.
        public string Problem()
        {
            if (Name.Length == 0)
            {
                return "Give the channel a name.";
            }
            if (Name.Length > MaxName || CleanName(Name) != Name)
            {
                return "A name is up to 16 letters, figures and signs the radio can show.";
            }
            if (!RadioSettings.IsMode(Mode))
            {
                return "Pick FMW, FMN or DMR.";
            }
            if (!RadioSettings.CanTune(RxHz))
            {
                return "The receive frequency is not one the radio can use: 127 to 178 MHz or 380 to 564 MHz.";
            }
            if (!RadioSettings.CanTune(TxHz))
            {
                return "With that offset the radio would transmit on " + RadioSettings.FrequencyText(TxHz) + " MHz, which it cannot use.";
            }
            if (Dmr)
            {
                if (ColourCode < 0 || ColourCode > 15 || (Slot != 1 && Slot != 2) || TgList < 0 || TgList > 76)
                {
                    return "Pick a colour code and a time slot.";
                }
                if (TalkGroup < 0 || TalkGroup > MaxTalkGroup)
                {
                    return "A talk group is a number up to 16777215, like 3100.";
                }
            }
            return null;
        }

        public bool Editing { get { return Number > 0; } }

        // NEWCH zone=3 rx=446150000 tx=441150000 mode=FMN rxtone=0 txtone=1000 pw=5000 rxonly=0 name=T-Bird,
        // or for a channel edited EDITCH ch=43 and the same less the zone.
        public string RequestText()
        {
            var b = new StringBuilder(Editing ? "EDITCH ch=" : "NEWCH zone=");
            b.Append((Editing ? Number : Zone).ToString(CultureInfo.InvariantCulture));
            b.Append(" rx=").Append(RxHz.ToString(CultureInfo.InvariantCulture));
            b.Append(" tx=").Append(TxHz.ToString(CultureInfo.InvariantCulture));
            b.Append(" mode=").Append(RadioSettings.LinkMode(Mode));
            if (Dmr)
            {
                b.Append(" cc=").Append(ColourCode.ToString(CultureInfo.InvariantCulture));
                b.Append(" ts=").Append(Slot.ToString(CultureInfo.InvariantCulture));
                if (TalkGroup > 0)
                {
                    b.Append(" tg=").Append(TalkGroup.ToString(CultureInfo.InvariantCulture));
                }
                if (TgList > 0)
                {
                    b.Append(" list=").Append(TgList.ToString(CultureInfo.InvariantCulture));
                }
            }
            else
            {
                b.Append(" rxtone=").Append(RxTone);
                b.Append(" txtone=").Append(TxTone);
            }
            if (Power.Length > 0)
            {
                b.Append(" pw=").Append(Power);
            }
            if (RxOnly.HasValue)
            {
                b.Append(" rxonly=").Append(RxOnly.Value ? "1" : "0");
            }
            b.Append(" name=").Append(Name); // last: it may hold spaces
            return b.ToString();
        }

        // A name as the radio can keep it: the characters of its font, no
        // spaces at the ends, 16 at most.
        public static string CleanName(string typed)
        {
            var b = new StringBuilder();
            foreach (char c in typed ?? "")
            {
                if (c >= ' ' && c <= '~')
                {
                    b.Append(c);
                }
            }
            string s = b.ToString().Trim();
            return (s.Length > MaxName) ? s.Substring(0, MaxName).TrimEnd() : s;
        }

        // A tone as people write it: empty or "none" for none, "100", "100.0",
        // "PL 100.0", "D023", "D023 I" (inverted). As TUNE and NEWCH say it,
        // "0", "1000", "D023", "D023I". False for a tone the radio does not have.
        public static bool TryParseTone(string typed, out string tone)
        {
            tone = "0";
            string t = (typed ?? "").Trim();
            if (t.Length == 0 || t.Equals("none", StringComparison.OrdinalIgnoreCase) || t.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            Match m = CodeTyped.Match(t);
            if (m.Success)
            {
                if (!VoiceChannel.DcsCodes.Contains(m.Groups[1].Value))
                {
                    return false;
                }
                bool inverted = m.Groups[2].Success && m.Groups[2].Value.Equals("I", StringComparison.OrdinalIgnoreCase);
                tone = "D" + m.Groups[1].Value + (inverted ? "I" : "");
                return true;
            }
            m = ToneTyped.Match(t);
            if (m.Success)
            {
                int whole = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                int tenths = whole * 10 + (m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0);
                if (!VoiceChannel.CtcssTenths.Contains(tenths))
                {
                    // Typed without its tenth, as hams often say it ("103"
                    // for 103.5): the one tone between it and the next whole.
                    int found = -1;
                    if (!m.Groups[2].Success)
                    {
                        foreach (int candidate in VoiceChannel.CtcssTenths)
                        {
                            if (candidate / 10 == whole)
                            {
                                found = candidate;
                            }
                        }
                    }
                    if (found < 0)
                    {
                        return false;
                    }
                    tenths = found;
                }
                tone = tenths.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            return false;
        }

        // The PL tones nearest a figure typed that is not one ("103.2"):
        // "103.5", or "100.0 or 103.5" when it lies between two; null when
        // nothing like a tone was typed.
        public static string NearestTones(string typed)
        {
            Match m = ToneTyped.Match((typed ?? "").Trim());
            if (!m.Success)
            {
                return null;
            }
            int tenths = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 10 +
                         (m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0);
            int below = -1, above = -1;
            foreach (int candidate in VoiceChannel.CtcssTenths)
            {
                if (candidate <= tenths && (below < 0 || candidate > below))
                {
                    below = candidate;
                }
                if (candidate >= tenths && (above < 0 || candidate < above))
                {
                    above = candidate;
                }
            }
            if (below < 0)
            {
                return ToneText(above.ToString(CultureInfo.InvariantCulture));
            }
            if (above < 0)
            {
                return ToneText(below.ToString(CultureInfo.InvariantCulture));
            }
            return ToneText(below.ToString(CultureInfo.InvariantCulture)) + " or " + ToneText(above.ToString(CultureInfo.InvariantCulture));
        }

        // A tone as the link says it ("0", "1000", "D023I") as people write
        // it: "", "100.0", "D023 I".
        public static string ToneText(string tone)
        {
            string t = tone ?? "";
            if (t.Length == 0 || t == "0")
            {
                return "";
            }
            if (t.StartsWith("D", StringComparison.Ordinal))
            {
                return t.EndsWith("I", StringComparison.Ordinal) ? t.Substring(0, t.Length - 1) + " I" : t;
            }
            int tenths;
            if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out tenths))
            {
                return (tenths / 10).ToString(CultureInfo.InvariantCulture) + "." + (tenths % 10).ToString(CultureInfo.InvariantCulture);
            }
            return t;
        }

        // The same in words, for a key that says which is chosen: "None",
        // "PL 100.0", "DCS 023", "DCS 023 inverted".
        public static string ToneName(string tone)
        {
            string t = ToneText(tone);
            return (t.Length == 0) ? "None"
                 : !t.StartsWith("D", StringComparison.Ordinal) ? "PL " + t
                 : "DCS " + t.Substring(1).Replace(" I", " inverted");
        }

        // The usual repeater shift of a band: 600 kHz on 2 m, 5 MHz on 70 cm
        // and on the GMRS repeater channels.
        public static long StandardOffsetHz(long rxHz)
        {
            if (rxHz >= 144000000 && rxHz <= 148000000)
            {
                return 600000;
            }
            if (rxHz >= 420000000 && rxHz <= 450000000)
            {
                return 5000000;
            }
            if (rxHz >= 462550000 && rxHz <= 462725000)
            {
                return 5000000; // a GMRS repeater: listens 5 MHz up, on 467.550 to 467.725
            }
            return 0;
        }
    }
}
