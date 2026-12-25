// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The crossband repeater behind the Crossband page: what is heard on one band
// goes out on the other at the same moment (link version 28, crossband.c in
// the firmware). The radio does all of it; here is what it is asked for: the
// two frequencies with their tones, widths and power, the way back when it is
// wanted, whether the radio can do that, and the request.
//
// There are two frequencies: what is heard on the input goes out on the output,
// and both ways what is heard on the output goes out on the input. Only a side
// that is a repeater has one more, the repeater's own input: the input's side
// listens on InHz and transmits on BackOutHz, the output's side listens on
// BackInHz and transmits on OutHz.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    // What the radio says it is doing (STAT xb=).
    public enum CrossbandState
    {
        Off = 0,
        Listening = 1,
        Out = 2,        // the input is going out on the output
        Back = 3,       // the way back
        TimedOut = 4,   // the radio's time-out timer ended it: it waits until that station has stopped
    }

    public sealed class CrossbandPlan
    {
        public const int LevelLeast = 10, LevelMost = 100, LevelUsual = 50;   // the firmware's own
        public const int HangMostMs = 5000, HangUsualMs = 500;
        public const int SquelchLeast = RadioSettings.SquelchMin + 1;          // never fully open: the radio would transmit without end
        public const int SquelchUsual = 10;
        public const int PowerUsual = 5000;
        public const string RecordingName = "Crossband";                       // its recordings' channel

        public long InHz, OutHz;              // the input, listened to; the output, transmitted on
        public string InTone = "0", OutTone = "0";   // as the link says them: "0" none, "1000", "D023I"
        public string InMode = "FMW", OutMode = "FMW";    // each band's width, both ways
        public int PowerMw = PowerUsual;

        public bool Both;                     // answers come back
        public long BackInHz, BackOutHz;      // heard here, sent out there
        public string BackInTone = "0", BackOutTone = "0";
        public int BackPowerMw = PowerUsual;

        public int Squelch = SquelchUsual;
        public int Level = LevelUsual;
        public int HangMs = HangUsualMs;

        // A side known only by one of its two frequencies is simplex on it, and
        // so is one with the other left on another band.
        public void Pair()
        {
            if (InHz == 0 || BackOutHz == 0 || SweepPlan.IsVhf(InHz) != SweepPlan.IsVhf(BackOutHz))
            {
                BackOutHz = InHz;
            }
            if (OutHz == 0 || BackInHz == 0 || SweepPlan.IsVhf(OutHz) != SweepPlan.IsVhf(BackInHz))
            {
                BackInHz = OutHz;
            }
        }

        // Why the radio cannot do it, in words for whoever typed it; null when it can.
        public string Problem()
        {
            string why = Side(InHz, "input") ?? Side(OutHz, "output");
            if (why == null && SweepPlan.IsVhf(InHz) == SweepPlan.IsVhf(OutHz))
            {
                why = "The input and the output have to be on different bands: one on VHF, one on UHF.";
            }
            if (why == null && Both)
            {
                why = Side(BackInHz, "output") ?? Side(BackOutHz, "input");
                if (why == null && SweepPlan.IsVhf(BackInHz) != SweepPlan.IsVhf(OutHz))
                {
                    why = "Both frequencies of the output's side have to be on its band: " + Band(OutHz) + ".";
                }
                if (why == null && SweepPlan.IsVhf(BackOutHz) != SweepPlan.IsVhf(InHz))
                {
                    why = "Both frequencies of the input's side have to be on its band: " + Band(InHz) + ".";
                }
            }
            return why;
        }

        private static string Side(long hz, string name)
        {
            return RadioSettings.CanTune(hz) ? null : "The " + name + " has to be a frequency of 127 to 178 MHz or 380 to 564 MHz.";
        }

        private static string Band(long hz)
        {
            return SweepPlan.IsVhf(hz) ? "VHF" : "UHF";
        }

        // XBAND start rx=446000000 tx=146340000 rxtone=1000 txtone=0 rxmode=FMN
        // txmode=FM pw=25000 sq=10 level=50 hang=500, then for the way back
        // both=1 rx2=146940000 tx2=446000000 rxtone2=0 txtone2=1000 pw2=5000.
        public string RequestText()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            var b = new StringBuilder("XBAND start rx=");
            b.Append(InHz.ToString(c)).Append(" tx=").Append(OutHz.ToString(c));
            b.Append(" rxtone=").Append(InTone).Append(" txtone=").Append(OutTone);
            b.Append(" rxmode=").Append(RadioSettings.LinkMode(InMode)).Append(" txmode=").Append(RadioSettings.LinkMode(OutMode));
            b.Append(" pw=").Append(PowerMw.ToString(c));
            b.Append(" sq=").Append(Squelch.ToString(c)).Append(" level=").Append(Level.ToString(c)).Append(" hang=").Append(HangMs.ToString(c));
            if (Both)
            {
                b.Append(" both=1 rx2=").Append(BackInHz.ToString(c)).Append(" tx2=").Append(BackOutHz.ToString(c));
                b.Append(" rxtone2=").Append(BackInTone).Append(" txtone2=").Append(BackOutTone);
                b.Append(" pw2=").Append(BackPowerMw.ToString(c));
            }
            return b.ToString();
        }

        // The page's settings as one line of settings.ini, whether or not the
        // radio could do them (a box may still be empty): a request with the
        // way back always in it.
        public string SettingText()
        {
            bool both = Both;
            Both = true;
            string text = RequestText();
            Both = both;
            return both ? text : text.Replace(" both=1 ", " both=0 ");
        }

        // Read back; what is missing or cannot be is left as it is at first.
        public static CrossbandPlan FromSetting(string text)
        {
            var p = new CrossbandPlan();
            string word;
            Dictionary<string, string> f = RadioStatus.Fields(text ?? "", out word);
            p.InHz = Hz(f, "rx");
            p.OutHz = Hz(f, "tx");
            p.BackInHz = Hz(f, "rx2");
            p.BackOutHz = Hz(f, "tx2");
            p.InTone = Tone(f, "rxtone");
            p.OutTone = Tone(f, "txtone");
            p.BackInTone = Tone(f, "rxtone2");
            p.BackOutTone = Tone(f, "txtone2");
            p.InMode = (RadioStatus.Field(f, "rxmode") == "FMN") ? "FMN" : "FMW";
            p.OutMode = (RadioStatus.Field(f, "txmode") == "FMN") ? "FMN" : "FMW";
            p.Both = RadioStatus.Field(f, "both") == "1";
            p.PowerMw = Power(f, "pw");
            p.BackPowerMw = Power(f, "pw2");
            p.Squelch = Within(f, "sq", SquelchLeast, RadioSettings.SquelchMax, SquelchUsual);
            p.Level = Within(f, "level", LevelLeast, LevelMost, LevelUsual);
            p.HangMs = Within(f, "hang", 0, HangMostMs, HangUsualMs);
            return p;
        }

        private static long Hz(Dictionary<string, string> f, string key)
        {
            long hz = RadioStatus.Number(f, key);
            return RadioSettings.CanTune(hz) ? hz : 0;
        }

        private static string Tone(Dictionary<string, string> f, string key)
        {
            string tone;
            return NewChannel.TryParseTone(NewChannel.ToneText(RadioStatus.Field(f, key)), out tone) ? tone : "0";
        }

        private static int Power(Dictionary<string, string> f, string key)
        {
            int mw = (int)Math.Max(0, Math.Min(1000000, RadioStatus.Number(f, key)));
            return RadioSettings.IsPowerLevel(mw) ? mw : PowerUsual;
        }

        private static int Within(Dictionary<string, string> f, string key, int least, int most, int usual)
        {
            long n = RadioStatus.Number(f, key);
            return (f.ContainsKey(key) && n >= least && n <= most) ? (int)n : usual;
        }

        // What the radio's refusal of a start means, in words; result as
        // CrossbandFinished gives it.
        public static string Refusal(string result)
        {
            switch (result)
            {
                case "menu open": return "The radio has a menu open. Press Back on the radio until it shows the channel, then press Start.";
                case "typing": return "A frequency is being typed on the radio. Finish that, then press Start.";
                case "monitoring": return "The radio's Monitor is on. Let it go, then press Start.";
                case "transmitting": return "The radio is transmitting. Press Start when it has finished.";
                case "sending": return "The radio is sending a packet. Press Start in a moment.";
                case "same band": return "The input and the output have to be on different bands: one on VHF, one on UHF.";
                case "out of band": return "The radio cannot receive on one of these frequencies.";
                case "TX out of band": return "The radio is not allowed to transmit on one of these frequencies (Band Limits, in its own menu).";
                case "link lost": return "The radio is not connected.";
                case "no answer from the radio": return "The radio did not answer. Check the cable, then press Start.";
                default: return "The radio said no: " + result + ".";
            }
        }

        // Why the radio ended it by itself (XBAND end), in words.
        public static string Ending(string why)
        {
            switch (why)
            {
                case "radio": return "Stopped: a key was pressed on the radio.";
                case "menu open": return "Stopped: a menu was opened on the radio.";
                case "moved": return "Stopped: the radio was put on another channel.";
                case "scanning": return "Stopped: the radio began a scan.";
                case "not keyed": return "Stopped: the radio would not transmit.";
                case "RX only": return "Stopped: the radio is set to receive only.";
                case "out of band": return "Stopped: the radio may not transmit on that frequency.";
                case "radio busy": return "Stopped: the radio was busy with something else.";
                default: return "Stopped by the radio: " + why + ".";
            }
        }
    }
}
