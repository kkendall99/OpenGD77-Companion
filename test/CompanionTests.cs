// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// Section 9: messages, settings, CSV, and what the radio says about its zones
// and channels, without the radio. And the parts of section 11 that talk to
// the firmware about channels and messages (ChannelConversation,
// MessageConversation), run from Conversations() once it has connected.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static void CompanionChecks()
        {
            RadioLineChecks();
            SweepChecks();
            CrossbandChecks();
            RadioSettingsChecks();
            MeterLineChecks();
            MeterMotionChecks();
            MessengerChecks();
            MessageFileChecks();
            SettingsChecks();
            HeardAndCsvChecks();
            OldFirmwareChecks();
            MessageSearchChecks();
            ModelNameChecks();
            DataFolderChecks();
        }

        // ------------------------------------------------------------------

        private static void MessageSearchChecks()
        {
            Equal("ping", MessageSearch.Clean("  ping "), "spaces round what is typed are not looked for");
            Equal("", MessageSearch.Clean(null), "an empty box looks for nothing");
            Func<string, string, string> marks = (text, find) =>
                string.Join(",", MessageSearch.Marks(text, find).Select(m => m.Start + "+" + m.Length));
            Equal("0+4,10+4", marks("Ping test ping", "PING"), "found in capitals or not, every place");
            Equal("0+2", marks("aaa", "aa"), "a word's places do not overlap");
            Equal("4+7", marks("the hamfest", "fest hamfest"), "two words found in one place: one mark");
            Equal("0+7", marks("hamfest", "ham fest"), "two words that touch: one mark");
            Equal("", marks("Ping test", ""), "nothing looked for, nothing found");
            Equal("", marks("Ping test", "   "), "spaces alone: nothing looked for");
            Equal("", marks("", "x"), "nothing in an empty text");
            Equal("", marks("ab", "abc"), "a word longer than the text");
            Equal("22+7,33+8", marks("Are you coming to the hamfest on Saturday?", "saturday  HAMFEST"), "each word, wherever it is, in order along the text");
            Equal("0+4,5+4", marks("Ping test", "ping test"), "two words side by side, a mark each");
            Equal("0+4", marks("Ping", "ping PING"), "a word typed twice, marked once");
            Check(MessageSearch.Has("Are you coming to the hamfest on Saturday?", "hamfest saturday"), "every word, in any order");
            Check(!MessageSearch.Has("Are you coming to the hamfest on Saturday?", "hamfest sunday"), "not when a word is missing");
            Check(!MessageSearch.Has("Ping", ""), "nothing looked for is not found");

            var r = new MessengerRig();
            r.M.Me = Ax25Address.Parse("KK7TST-7");
            string problem;
            r.M.Send("W7MOT-3", "Ping test", out problem);
            r.Radio("ok");
            r.Hear("W7MOT-3", ":KK7TST-7 :pong, test heard{4");
            r.Hear("W7ABC-9", ":KK7TST-7 :Lunch at noon?{5");

            Equal(2, MessageSearch.Matching(r.M.With("W7MOT-3"), "test").Count, "both messages with test in them");
            Equal("Ping test", MessageSearch.Matching(r.M.With("W7MOT-3"), "PING")[0].Text, "the one with ping");
            Equal(0, MessageSearch.Matching(r.M.With("W7MOT-3"), "").Count, "nothing looked for: nothing marked");
            Check(MessageSearch.Keeps("W7MOT-3", r.M.With("W7MOT-3"), "pong"), "a conversation kept for a message in it");
            Check(MessageSearch.Keeps("W7ABC-9", r.M.With("W7ABC-9"), "w7abc"), "a conversation kept for its callsign");
            Check(!MessageSearch.Keeps("W7ABC-9", r.M.With("W7ABC-9"), "ping"), "a conversation without it is left out");
            Check(MessageSearch.Keeps("W7ABC-9", r.M.With("W7ABC-9"), ""), "nothing looked for: every conversation");
            Check(MessageSearch.Keeps("N0NEW", new List<ChatMessage>(), "n0n"), "a conversation with nothing said yet, by its callsign");
            Check(MessageSearch.Keeps("W7MOT-3", r.M.With("W7MOT-3"), "heard pong"), "kept for a message with both words");
            Check(!MessageSearch.Keeps("W7MOT-3", r.M.With("W7MOT-3"), "ping heard"), "not for two words that are in two messages");
            Equal(1, MessageSearch.Matching(r.M.With("W7MOT-3"), "test PONG").Count, "the one message with both");
        }

        private static void ModelNameChecks()
        {
            Equal("TYT MD-9600", RadioIdentity.Find(Radios.IdentityReply(5)).ModelName, "the MD-9600 by maker and model");
            Equal("TYT MD-UV380/UV390", RadioIdentity.Find(Radios.IdentityReply(6)).ModelName, "the UV380 and UV390");
            Equal("Radioddity GD-77", RadioIdentity.Find(Radios.IdentityReply(0)).ModelName, "the GD-77");
            Equal("Baofeng DM-1701", RadioIdentity.Find(Radios.IdentityReply(10)).ModelName, "the DM-1701");
            Equal("OpenGD77 radio", RadioIdentity.Find(Radios.IdentityReply(42)).ModelName, "a radio type not known yet");
        }

        private static void DataFolderChecks()
        {
            string appData = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(appData, DataFolder.Name), old = Path.Combine(appData, DataFolder.OldName);
            var said = new List<string>();
            try
            {
                Directory.CreateDirectory(appData);
                Equal(folder, DataFolder.Choose(appData, said.Add), "first start ever: the new name");
                Check(!Directory.Exists(folder) && said.Count == 0, "and nothing made or said yet");

                // An APRS Companion was here before.
                Directory.CreateDirectory(old);
                File.WriteAllText(Path.Combine(old, "messages.txt"), "kept");
                Equal(folder, DataFolder.Choose(appData, said.Add), "the old folder renamed");
                Check(!Directory.Exists(old) && File.Exists(Path.Combine(folder, "messages.txt")) &&
                      File.ReadAllText(Path.Combine(folder, "messages.txt")) == "kept", "with what was in it");
                Check(said.Count == 1 && said[0].Contains(folder), "and the Details page told");

                // Both there (an old copy run again since): the new one is used, the old left alone.
                Directory.CreateDirectory(old);
                said.Clear();
                Equal(folder, DataFolder.Choose(appData, said.Add), "both there: the new one");
                Check(Directory.Exists(old) && said.Count == 1 && said[0].Contains("not used"), "the old one untouched, and said to be unused");

                // The rename refused: the old folder is used as it is.
                Directory.Delete(folder, true);
                said.Clear();
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(appData, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                    try
                    {
                        Equal(old, DataFolder.Choose(appData, said.Add), "a rename refused: the old folder");
                        Check(said.Count == 1 && said[0].Contains("could not be renamed"), "and why, on the Details page");
                    }
                    finally
                    {
                        File.SetUnixFileMode(appData, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    }
                }
            }
            finally
            {
                if (Directory.Exists(appData))
                {
                    Directory.Delete(appData, true);
                }
            }
        }

        // ------------------------------------------------------------------

        private static void MeterLineChecks()
        {
            RadioMeter m = RadioMeter.Parse("STAT rx=1 tx=0 s=-97 pw=25000");
            Check(m != null && m.Receiving && !m.Transmitting && m.Dbm == -97 && m.PowerMilliwatts == 25000, "STAT is read");
            Equal("25 W", m.PowerText, "the power in words");
            Equal("S8", RadioMeter.SText(m.Dbm), "-97 dBm on the radio's own scale");

            RadioMeter tx = RadioMeter.Parse("STAT rx=0 tx=1 s=-121 pw=750");
            Check(tx != null && !tx.Receiving && tx.Transmitting, "the red light");
            Equal("750 mW", tx.PowerText, "under a watt");
            Equal("1 W", RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=1000").PowerText, "one watt");
            Equal("40 W", RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=40000").PowerText, "full power");
            RadioMeter user = RadioMeter.Parse("STAT rx=0 tx=1 s=-121 pw=0");
            Check(user != null && !user.HasPower && user.PowerText == "" && user.PowerNumber == "" && user.PowerUnit == "", "the level the radio has no number for");

            // The radio's own scale: S0 at -129, 4 dB to a unit, S9 at -93, then tens of dB.
            Equal("S0", RadioMeter.SText(-150), "far under the scale");
            Equal("S0", RadioMeter.SText(-129), "S0");
            Equal("S0", RadioMeter.SText(-126), "not yet S1");
            Equal("S1", RadioMeter.SText(-125), "S1");
            Equal("S5", RadioMeter.SText(-109), "S5");
            Equal("S9", RadioMeter.SText(-93), "S9");
            Equal("S9", RadioMeter.SText(-84), "not yet ten over");
            Equal("S9+10", RadioMeter.SText(-83), "ten over");
            Equal("S9+40", RadioMeter.SText(-53), "forty over");
            Equal("S9+60", RadioMeter.SText(-20), "past the end of the scale");

            Check(RadioMeter.Parse(null) == null && RadioMeter.Parse("STAT") == null && RadioMeter.Parse("STAT rx=1") == null, "half a STAT is none");
            Check(RadioMeter.Parse("INFO v=3 call=KD7YCX") == null && RadioMeter.Parse("STATION rx=1 tx=0 s=1") == null, "another message is not STAT");
            RadioMeter later = RadioMeter.Parse("STAT rx=1 tx=0 s=-70 pw=5000 swr=12 volts=138");
            Check(later != null && later.Dbm == -70 && later.PowerMilliwatts == 5000, "fields a later firmware adds are passed over");
            Check(RadioMeter.Parse("STAT rx=1 tx=0 s=junk pw=-5").PowerMilliwatts == 0, "nonsense numbers do no harm");

            // Link version 4: whether the radio is scanning.
            Check(!m.Scanning && !m.ScanStopped && m.Scan == 0, "a STAT that does not speak of a scan: not scanning");
            RadioMeter moving = RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=1");
            Check(moving.Scan == 1 && moving.Scanning && !moving.ScanStopped, "scan=1: the scan is moving");
            RadioMeter stopped = RadioMeter.Parse("STAT rx=1 tx=0 s=-80 pw=25000 scan=2");
            Check(stopped.Scan == 2 && stopped.Scanning && stopped.ScanStopped && stopped.Receiving, "scan=2: stopped on a channel");
            Check(!RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=0").Scanning, "scan=0: not scanning");
            // Link version 18: which way the scan goes, and reverse repeater.
            Check(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=1 dir=-1").ScanDown, "dir=-1: the scan goes downwards");
            Check(!moving.ScanDown && !RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=1 dir=1").ScanDown, "no dir, or another: upwards");
            RadioStatus onInput = RadioStatus.Parse("INFO v=18 fw=1.9 call=KD7YCX ssid=7 freq=147180000 tx=147780000 rev=1 mode=FM zone=0 ch=4 name=Shaw Butte");
            Check(onInput.Reversed && onInput.ListenHz == 147780000 && onInput.FrequencyHz == 147180000, "rev=1: it listens on the transmit frequency");
            Check(onInput.TransmitHz == 147180000, "rev=1: it transmits on the output");
            Check(onInput.KnowsInput && onInput.KnowsScanWay, "link 18 knows INPUT and the scan's way");
            RadioStatus notOnInput = RadioStatus.Parse("INFO v=17 fw=1.9 call=KD7YCX ssid=7 freq=147180000 tx=147780000 mode=FM zone=0 ch=4 name=Shaw Butte");
            Check(!notOnInput.Reversed && notOnInput.ListenHz == 147180000 && !notOnInput.KnowsInput && !notOnInput.KnowsScanWay, "no rev, link 17: its own frequency, no INPUT");
            Check(notOnInput.TransmitHz == 147780000, "an offset: it transmits on the repeater's input");
            Check(RadioStatus.Parse("INFO v=25 fw=1.9 call=KD7YCX ssid=7 freq=147180000 tx=147780000 ta=1 mode=FM zone=0 ch=4 name=Shaw Butte").TransmitHz == 147180000, "ta=1: it transmits where it listens");
            Check(RadioStatus.Parse("INFO v=25 fw=1.9 call=KD7YCX ssid=7 freq=146520000 mode=FM zone=0 ch=5 name=Simplex").TransmitHz == 146520000, "simplex: it transmits where it listens");
            // Link version 19: the radio's own time-out timer and the PTT latch.
            RadioStatus latched = RadioStatus.Parse("INFO v=19 fw=1.9 call=KD7YCX ssid=7 freq=147180000 mode=FM heard=0 good=0 lost=0 tot=180 zone=0 ch=4 au=0 latch=1 name=Shaw Butte");
            Check(latched.KnowsTimeOut && latched.TimeOutSeconds == 180 && latched.PttLatch, "tot=180 latch=1, link 19: a three-minute time-out and the latch on");
            RadioStatus unlatched = RadioStatus.Parse("INFO v=19 fw=1.9 call=KD7YCX ssid=7 freq=147180000 mode=FM heard=0 good=0 lost=0 tot=300 zone=0 ch=4 au=0 name=Shaw Butte");
            Check(unlatched.TimeOutSeconds == 300 && !unlatched.PttLatch, "tot=300 and no latch: five minutes, the latch off");
            Check(!onInput.KnowsTimeOut && onInput.TimeOutSeconds == 0 && !onInput.PttLatch, "link 18 has neither");
            Check(Talker.EndText("time out") == "The time-out timer ended the transmission.", "what a time-out is called: " + Talker.EndText("time out"));
            // Link version 20: the radio's temperature at the end of STAT.
            RadioMeter warm = RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=0 t=312");
            Check(warm.HasTemperature && warm.Tenths == 312, "t=312: 31.2 degrees Celsius");
            Check(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=1 dir=-1 t=-45").Tenths == -45, "below freezing, after dir=-1");
            Check(!moving.HasTemperature && !RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=0 t=junk").HasTemperature && !RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=0 t=9999").HasTemperature, "no t, or nonsense: no temperature");
            Check(!latched.KnowsTemperature && RadioStatus.Parse("INFO v=20 fw=1.9 call=KD7YCX ssid=7 freq=147180000 mode=FM zone=0 ch=4 name=Shaw Butte").KnowsTemperature, "link 20 says its temperature");
            Equal("88\u00B0F", RadioHeat.Degrees(312, false), "31.2 C in Fahrenheit");
            Equal("31\u00B0C", RadioHeat.Degrees(312, true), "and in Celsius");
            Equal("23\u00B0F", RadioHeat.Degrees(-50, false), "below freezing");
            Equal("122\u00B0F", RadioHeat.LimitText(false), "the limit in Fahrenheit");
            var heat = new RadioHeat();
            Check(!heat.Known && heat.Text(true) == "" && !heat.Forget(), "nothing said: nothing shown");
            Check(heat.Note(312, 1000) && heat.Known && heat.Tenths == 312 && !heat.Hot, "the first reading stands as it is");
            bool moved = false;
            for (int i = 1; i <= 40; i++)
            {
                moved |= heat.Note(312 + ((i % 2 == 0) ? 3 : -3), 1000 + i * 250);   // one step of the converter up and down
            }
            Check(!moved && heat.Tenths == 312, "a reading that flickers a step either way moves nothing");
            int at = 11000;
            for (int i = 0; i < 80; i++, at += 250)
            {
                heat.Note(520, at);
            }
            Check(heat.Hot && heat.Tenths >= 510 && heat.Tenths <= 520, "52 degrees for twenty seconds: hot, " + heat.Tenths);
            for (int i = 0; i < 80; i++, at += 250)
            {
                heat.Note(495, at);
            }
            Check(heat.Hot, "half a degree under the limit: still hot");
            for (int i = 0; i < 80; i++, at += 250)
            {
                heat.Note(480, at);
            }
            Check(!heat.Hot && heat.Tenths >= 480 && heat.Tenths <= 485, "two degrees under: no longer hot, " + heat.Tenths);
            for (int i = 0; i < 80; i++, at += 250)
            {
                heat.Note(499, at);
            }
            Check(!heat.Hot, "just under the limit, coming from below: not hot");
            Check(heat.Note(520, at + 60000) && heat.Hot && heat.Tenths == 520, "after a long gap the next reading stands alone");
            Check(heat.Forget() && !heat.Known && !heat.Hot, "forgotten");
            Check(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=junk").Scan == 0 && RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=-1").Scan == 0, "nonsense for a scan state is no scan");
            Check(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=7").Scan == 1, "a state later firmware may have is a scan that moves: nothing is offered but stopping it");
            Check(RadioStatus.Parse("INFO v=4 fw=1.2 call=KD7YCX ssid=7 mode=FM bw=25 zone=0 ch=1 name=APRS").KnowsScan, "link version 4 scans for the PC");
            Check(!RadioStatus.Parse("INFO v=3 fw=1.2 call=KD7YCX ssid=7 mode=FM zone=0 ch=1 name=APRS").KnowsScan, "version 3 does not");

            Check(RadioStatus.Parse("INFO v=3 fw=1.2 call=KD7YCX ssid=7 mode=FM zone=0 ch=1 name=APRS").KnowsMeter, "link version 3 reports the lights and the meter");
            Check(!RadioStatus.Parse("INFO v=2 fw=1.2 call=KD7YCX ssid=7 mode=FM zone=0 ch=1 name=APRS").KnowsMeter, "version 2 does not");

            // The radio's first STAT comes right behind its answer to HELLO,
            // often in the same read: it is not dropped with the handshake.
            var r = new FakeRig();
            r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, data =>
            {
                if (data.Length >= 2 && data[0] == (byte)'R' && data[1] == 9)
                {
                    return Radios.IdentityReply(Radios.Md9600);
                }
                if (data.Length > 2 && data[0] == Kiss.Fend && data[1] == Kiss.CommandCompanion && Encoding.ASCII.GetString(data).Contains("HELLO"))
                {
                    var both = new List<byte>(Kiss.EncodeText("INFO v=3 fw=1.2 call=KK7TST ssid=0 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1 name=APRS"));
                    both.AddRange(Kiss.EncodeText("STAT rx=1 tx=0 s=-88 pw=5000"));
                    return both.ToArray();
                }
                return null;
            }));
            r.Run(3000);
            Equal(LinkPhase.Connected, r.Link.State, "a radio that says INFO and STAT in one breath connects");
            Check(r.Link.Meter != null && r.Link.Meter.Receiving && r.Link.Meter.Dbm == -88 && r.Link.Meter.PowerMilliwatts == 5000,
                  "and its first STAT is kept: the lights and the meter show from the first moment");
        }

        private static RadioMeter Stat(bool rx, bool tx, int dbm, int milliwatts)
        {
            return RadioMeter.Parse("STAT rx=" + (rx ? "1" : "0") + " tx=" + (tx ? "1" : "0") + " s=" + dbm.ToString(CultureInfo.InvariantCulture) +
                                    " pw=" + milliwatts.ToString(CultureInfo.InvariantCulture));
        }

        // How the bars, the marker and the figure of the panel move.
        private static void MeterMotionChecks()
        {
            // A quiet channel, then a signal at S9: up at once.
            var m = new MeterMotion();
            Check(m.Set(Stat(false, false, -121, 25000), 1000), "the first STAT changes the picture");
            Check(m.LitBars == 4 && m.Peak == 4 && m.HasReading && m.Reading == -121 && !m.Moving, "a quiet channel: four bars, the marker on them, the figure, and at rest");
            Check(m.Set(Stat(true, false, -93, 25000), 2000), "a signal changes the picture");
            Check(m.LitBars == 18 && m.Peak == 18 && m.Reading == -93, "S9 lights eighteen bars at once");
            Check(!m.Set(m.Meter, 2500) && !m.Step(2500), "the same STAT again, and a step with nothing moving, change nothing");

            // The signal goes after three seconds at rest: the bars fall from
            // where they stood, not from where three seconds of falling
            // would have left them, and the marker waits its whole time.
            Check(m.Set(Stat(false, false, -121, 25000), 5000), "the green light going out changes the picture");
            Check(m.LitBars == 18 && m.Peak == 18 && m.Moving, "the fall begins from the bars as they stood: " + m.LitBars + " bars, marker at " + m.Peak);
            m.Step(5100);
            Check(m.LitBars == 15, "a tenth of a second later three or four bars have gone: " + m.LitBars);
            for (int t = 5133; t <= 5600; t += 33)
            {
                m.Step(t);
            }
            Check(m.LitBars == 4 && m.Peak == 18 && m.Moving, "the bars are down in half a second and the marker still up: " + m.LitBars + " bars, marker at " + m.Peak);
            m.Step(5890);
            Equal(18, m.Peak, "the marker holds for 0.9 seconds");
            m.Step(5933);
            Equal(17, m.Peak, "then comes down a bar at a step");
            for (int t = 5966; t <= 6500; t += 33)
            {
                m.Step(t);
            }
            Check(m.Peak == 4 && m.LitBars == 4 && !m.Moving, "and comes to rest on the bars: marker at " + m.Peak);

            // The figure changes no faster than it can be read.
            m.Set(Stat(false, false, -120, 25000), 7000);
            Equal(-120, m.Reading, "a new figure after a rest is shown at once");
            m.Set(Stat(false, false, -119, 25000), 7100);
            Check(m.Reading == -120 && m.Moving, "another a tenth of a second later waits");
            m.Step(7200);
            Equal(-120, m.Reading, "and still waits");
            m.Step(7300);
            Check(m.Reading == -119 && !m.Moving, "0.3 seconds after the last it is shown, and all is at rest");

            // Transmitting: the power's bars, no marker, no dBm. And back:
            // the bars of the signal there is, not the power's falling away.
            m = new MeterMotion();
            m.Set(Stat(false, false, -121, 25000), 1000);
            Check(m.Set(Stat(false, true, -121, 25000), 2000), "the red light changes the picture");
            Check(m.LitBars == 28 && m.Peak == 0 && !m.HasReading && !m.Moving, "25 W: twenty-eight bars at once, no marker, no dBm: " + m.LitBars + " bars");
            Check(m.Set(Stat(false, false, -121, 25000), 3000), "the red light going out changes the picture");
            Check(m.LitBars == 4 && m.Peak == 4 && m.Reading == -121, "after transmitting the meter shows the quiet channel at once: " + m.LitBars + " bars, marker at " + m.Peak);
            m.Step(3033);
            Check(m.LitBars == 4 && m.Peak == 4 && !m.Moving, "and stays there");

            m = new MeterMotion();
            m.Set(Stat(true, false, -53, 5000), 1000);
            Equal(26, m.LitBars, "S9+40 lights twenty-six");
            m.Set(Stat(false, true, -53, 5000), 1500);
            Check(m.LitBars == 21 && !m.Moving, "from a strong signal into 5 W: the power's twenty-one bars at once: " + m.LitBars);
            m.Set(Stat(false, true, -53, 0), 1600);
            Check(m.LitBars == 0 && !m.Moving, "a power the radio does not know lights none");

            // Each bar under S9 is two dB, every one of them.
            var steps = new List<int>();
            for (int dbm = -130; dbm <= -119; dbm++)
            {
                var one = new MeterMotion();
                one.Set(Stat(false, false, dbm, 1000), 0);
                steps.Add(one.LitBars);
            }
            Equal("0,0,1,1,2,2,3,3,4,4,5,5", string.Join(",", steps), "bars from -130 to -119 dBm");
            Equal(30, (int)MeterMotion.BarsFor(-20), "past the end of the scale every bar is lit");
            Check(MeterMotion.BarsForPower(100) > 2.5f && MeterMotion.BarsForPower(100) < 3.5f && (int)MeterMotion.BarsForPower(40000) == 30, "100 mW lights three bars and 40 W all of them");

            // A long gap between steps counts as a quarter of a second, and
            // the clock running past its end does no harm.
            m = new MeterMotion();
            m.Set(Stat(true, false, -93, 1000), int.MaxValue - 200);
            m.Set(Stat(false, false, -121, 1000), int.MaxValue - 100);
            m.Step(unchecked(int.MaxValue - 100 + 10000));
            Equal(10, m.LitBars, "ten seconds without a step: the bars fall by a quarter of a second's worth");
            m.Step(unchecked(int.MaxValue - 100 + 10100));
            Equal(6, m.LitBars, "and go on falling past the end of the clock");

            // The radio gone: nothing lit, and said once.
            Check(m.Set(null, 5) && m.LitBars == 0 && m.Peak == 0 && !m.HasReading && !m.Moving, "no STAT any more: everything dark");
            Check(!m.Step(40) && !m.Set(null, 80), "and nothing more to draw");

            // A scan begun or ended is a change to draw, though nothing else moved.
            m = new MeterMotion();
            m.Set(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=0"), 0);
            Check(m.Set(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=1"), 100), "a scan begun changes the picture");
            Check(!m.Set(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=1"), 200), "the same again does not");
            Check(m.Set(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000 scan=2"), 300), "the scan stopping on a channel does");
            Check(m.Set(RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000"), 400), "and so does its end");

            // The PC's count of milliseconds turns negative after 24.9 days.
            // A signal that stood for thirty: the figure follows the next
            // change, and the marker comes down, as on the first day.
            m = new MeterMotion();
            m.Set(Stat(true, false, -93, 25000), 1000);
            int later = unchecked(1000 + (int)(30L * 24 * 3600 * 1000));
            Check(later < 0, "thirty days on, the count is below zero: " + later);
            m.Set(Stat(true, false, -80, 25000), later);
            Check(m.Reading == -80, "the figure follows a change after thirty days: " + m.Reading);
            int top = m.Peak;
            m.Set(Stat(false, false, -121, 25000), unchecked(later + 1000));
            for (int t = 1033; t <= 3000; t += 33)
            {
                m.Step(unchecked(later + t));
            }
            Check(m.LitBars == 4 && m.Peak == 4 && top > 4, "and the marker comes down after it: " + m.Peak + " from " + top);
        }

        private static void RadioLineChecks()
        {
            RadioStatus s = RadioStatus.Parse("INFO v=2 fw=1.2 call=KD7YCX ssid=7 path=WIDE1-1,WIDE2-1 freq=144390000 mode=FM heard=4 good=3 lost=0 zone=3 ch=17 lat=33.448400 lon=-112.074000 name=APRS 2M simplex");
            Check(s != null && s.KnowsChannels && !s.IsVfo, "INFO version 2 is read");
            Check(s.Zone == 3 && s.Channel == 17, "zone and channel: " + s.Zone + " " + s.Channel);
            Equal("APRS 2M simplex", s.ChannelName, "a channel name with spaces, last");
            Check(s.HasLocation && Math.Abs(s.Latitude - 33.4484) < 1e-9 && Math.Abs(s.Longitude + 112.074) < 1e-9, "the location");
            Equal("APRS 2M simplex, 144.390 MHz", s.WhereText, "where, in words");
            Equal(0L, s.Lost, "lost before zone");

            RadioStatus vfo = RadioStatus.Parse("INFO v=2 call=KD7YCX ssid=0 freq=146520000 mode=FM zone=-1 ch=0 name=VFO A");
            Check(vfo.IsVfo && !vfo.HasLocation, "VFO mode, no location");
            Equal("VFO A, 146.520 MHz", vfo.WhereText, "where in VFO mode");

            RadioStatus v1 = RadioStatus.Parse("INFO v=1 fw=1.1 call=KD7YCX ssid=7 path=WIDE1-1 freq=144390000 mode=FM heard=1 good=1 lost=0");
            Check(!v1.KnowsChannels && v1.Zone == -2 && v1.ChannelName == "", "version 1 knows nothing of channels");
            Equal("144.390 MHz", v1.WhereText, "where, from version 1");
            Check(!RadioStatus.Parse("INFO v=2 lat=95.0 lon=10 name=x").HasLocation, "a latitude past 90 is no location");

            // The width of an FM channel, from link version 4: FM is 25 kHz, FMN 12.5.
            RadioStatus wide = RadioStatus.Parse("INFO v=4 fw=1.2 call=KD7YCX ssid=7 path=WIDE1-1 freq=144390000 mode=FM bw=25 heard=0 good=0 lost=0 zone=0 ch=1 name=APRS");
            RadioStatus narrow = RadioStatus.Parse("INFO v=4 fw=1.2 call=KD7YCX ssid=7 path=WIDE1-1 freq=447575000 mode=FM bw=12.5 heard=0 good=0 lost=0 zone=0 ch=9 name=KC7GHT");
            Check(wide.IsFm && wide.Width == "25" && wide.ModeText == "FMW", "a 25 kHz channel is FMW: " + wide.ModeText);
            Check(narrow.IsFm && narrow.Width == "12.5" && narrow.ModeText == "FMN", "a 12.5 kHz channel is FMN, as on the radio's own screen: " + narrow.ModeText);
            Equal("KC7GHT, 447.575 MHz", narrow.WhereText, "the rest of a narrow channel's line is read as before");
            Equal(0L, narrow.Heard, "heard, behind bw");
            Equal("FMW", s.ModeText, "firmware that does not say the width: FMW");
            Equal("DMR", RadioStatus.Parse("INFO v=4 call=KD7YCX ssid=7 freq=447500000 mode=DMR zone=0 ch=4 name=BM Phoenix").ModeText, "a DMR channel has no width");
            Equal("DMR", RadioChannel.ModeName("DMR", "12.5"), "and would not be called narrow if it had");
            Equal("FMW", RadioChannel.ModeName("FM", ""), "no width: FMW");
            Equal("FMW", RadioChannel.ModeName("FM", "20"), "a width this program does not know: FMW");

            RadioZone z = RadioZone.Parse("ZONE n=4 name=Weather & Sat");
            Check(z != null && z.Number == 4 && z.Name == "Weather & Sat", "a zone line");
            Check(RadioZone.Parse("ZONES done n=4") == null, "the end of the zones is not a zone");

            RadioChannel c = RadioChannel.Parse("CHANNEL zone=0 n=3 ch=3 rx=147180000 tx=147780000 mode=FM aprs=0 rxonly=0 name=W7MOT Rptr");
            Check(c != null && c.Zone == 0 && c.Position == 3 && c.Number == 3 && c.IsFm && !c.HasAprs && !c.RxOnly, "a channel line");
            Equal("W7MOT Rptr", c.Name, "its name");
            Equal("147.1800", c.RxText, "its receive frequency");
            Equal("+0.600", c.OffsetText, "a repeater's offset");
            RadioChannel d = RadioChannel.Parse("CHANNEL zone=0 n=4 ch=4 rx=447500000 tx=442500000 mode=DMR aprs=0 rxonly=1 name=BM Phoenix");
            Check(!d.IsFm && d.RxOnly && d.OffsetText == "-5.000", "a DMR channel, receive only, offset " + d.OffsetText);
            Equal("", RadioChannel.Parse("CHANNEL zone=0 n=1 ch=1 rx=144390000 tx=144390000 mode=FM aprs=1 rxonly=0 name=APRS").OffsetText, "simplex has no offset");
            Check(RadioChannel.Parse("CHANNELS done zone=0 n=5") == null, "the end of the channels is not a channel");
            Equal("FMW", c.ModeText, "a channel line that does not say the width: FMW");
            RadioChannel n = RadioChannel.Parse("CHANNEL zone=0 n=3 ch=3 rx=147180000 tx=147780000 mode=FM bw=12.5 aprs=0 rxonly=0 name=W7MOT Rptr");
            Check(n != null && n.IsFm && n.Width == "12.5" && n.ModeText == "FMN" && n.Name == "W7MOT Rptr" && !n.HasAprs, "a narrow channel in the list is FMN");
            Equal("FMW", RadioChannel.Parse("CHANNEL zone=0 n=1 ch=1 rx=144390000 tx=144390000 mode=FM bw=25 aprs=1 rxonly=0 name=APRS").ModeText, "a wide one FMW");
            Equal("DMR", d.ModeText, "a DMR one DMR");
        }

        // ------------------------------------------------------------------
        // What the PC sets on the radio's channel, from link version 5

        private static void RadioSettingsChecks()
        {
            // The squelch in INFO.
            RadioStatus s = RadioStatus.Parse("INFO v=5 fw=1.2 call=KD7YCX ssid=7 path=WIDE1-1 freq=462550000 mode=FM bw=25 heard=0 good=0 lost=0 zone=2 ch=30 sq=10 lat=33.448400 lon=-112.074000 name=GMRS 550");
            Check(s.KnowsSettings && s.KnowsScan && s.HasSquelch && s.Squelch == 10, "INFO version 5 says the squelch: " + s.Squelch);
            Equal("GMRS 550", s.ChannelName, "the name, behind the squelch");
            Check(s.Zone == 2 && s.Channel == 30 && s.HasLocation, "and the fields each side of it are read as before");
            Equal("45%", RadioSettings.SquelchText(s.Squelch), "ten is 45%, as the radio's screen says");
            Equal("0%", RadioSettings.SquelchText(1), "one is open");
            Equal("100%", RadioSettings.SquelchText(21), "twenty-one is closed");
            RadioStatus dmr = RadioStatus.Parse("INFO v=5 call=KD7YCX ssid=7 freq=447500000 mode=DMR zone=0 ch=4 name=BM Phoenix");
            Check(dmr.KnowsSettings && !dmr.HasSquelch, "a DMR channel has no squelch");
            RadioStatus v4 = RadioStatus.Parse("INFO v=4 call=KD7YCX ssid=7 freq=144390000 mode=FM bw=25 zone=0 ch=1 name=APRS");
            Check(!v4.KnowsSettings && !v4.HasSquelch, "version 4 does not say it, and is not asked to set anything");
            Check(!RadioStatus.Parse("INFO v=5 freq=144390000 mode=FM bw=25 zone=0 ch=1 sq=40 name=APRS").HasSquelch, "a squelch past the radio's range is no squelch");
            Check(!RadioStatus.Parse("INFO v=5 freq=144390000 mode=FM bw=25 zone=0 ch=1 sq=x name=APRS").HasSquelch, "nor one that is no number");

            // Round the modes.
            Equal("FMN", RadioSettings.NextMode("FMW"), "after FMW, FMN");
            Equal("FMN", RadioSettings.NextMode("FM"), "after FM, the link's word for FMW, FMN");
            Equal("DMR", RadioSettings.NextMode("FMN"), "after FMN, DMR");
            Equal("FMW", RadioSettings.NextMode("DMR"), "after DMR, FMW again");
            Equal("FMW", RadioSettings.NextMode("C4FM"), "from a mode this program does not know, FMW");
            Equal("FMW", RadioSettings.NextMode(""), "and from none");

            // Round the radio's power settings.
            var round = new List<int>();
            int level = 40000;
            for (int i = 0; i < 9; i++)
            {
                level = RadioSettings.NextPower(level);
                round.Add(level);
            }
            Check(round.SequenceEqual(new[] { 100, 250, 500, 750, 1000, 5000, 10000, 25000, 40000 }), "from 40 W round all nine settings and back: " + string.Join(",", round));
            Equal(100, RadioSettings.NextPower(0), "from +W-, which has no number, the lowest");
            Equal(25000, RadioSettings.NextPower(15000), "from a power between two settings, the next above");
            Equal(100, RadioSettings.NextPower(50000), "from one above them all, the lowest");
            Equal("40 W", RadioSettings.PowerText(40000), "40 W in words");
            Equal("750 mW", RadioSettings.PowerText(750), "750 mW in words");
            Check(RadioSettings.IsPowerLevel(5000) && !RadioSettings.IsPowerLevel(15000) && !RadioSettings.IsPowerLevel(0), "what is a setting and what is not");

            // A frequency as it is typed.
            Func<string, long> typed = t => { long hz; return RadioSettings.TryParseFrequency(t, out hz) ? hz : -1; };
            Equal(449545000L, typed("449.545"), "449.545");
            Equal(449545000L, typed("449.545mhz"), "449.545mhz, as the request wrote it");
            Equal(449545000L, typed(" 449.545 MHz "), "with spaces and capitals");
            Equal(449545000L, typed("449,545"), "with a comma, as half of Europe writes it");
            Equal(449545000L, typed("449545"), "in kHz");
            Equal(449545000L, typed("449545 kHz"), "in kHz, said");
            Equal(449545000L, typed("449545000"), "in Hz");
            Equal(449545000L, typed("449545000 Hz"), "in Hz, said");
            Equal(146520000L, typed("146.52"), "146.52");
            Equal(446006250L, typed("446.00625"), "a 6.25 kHz channel");
            Equal(146000000L, typed("146"), "a whole number of MHz");
            Equal(144390000L, typed("144.390004"), "to the 10 Hz the radio counts in");
            Equal(-1L, typed(""), "nothing typed");
            Equal(-1L, typed("abc"), "letters");
            Equal(-1L, typed("-146.52"), "a minus");
            Equal(-1L, typed("146.52.0"), "two points");
            Equal(-1L, typed("1e3"), "an exponent");
            Equal(-1L, typed("0"), "nought");
            Equal(-1L, typed("99999999999"), "past what the link can carry");
            Equal("449.545", RadioSettings.FrequencyText(449545000), "a frequency for the box");
            Equal("446.00625", RadioSettings.FrequencyText(446006250), "one that needs five places");
            Equal("146.000", RadioSettings.FrequencyText(146000000), "one that needs none has three");

            // Channel up and channel down, in a zone's list.
            var zone = new List<RadioChannel>();
            foreach (int n in new[] { 4, 9, 2, 17 })
            {
                zone.Add(RadioChannel.Parse("CHANNEL zone=1 n=" + (zone.Count + 1) + " ch=" + n + " rx=146520000 tx=146520000 mode=FM bw=25 aprs=0 rxonly=0 name=Ch " + n));
            }
            Equal(2, RadioChannel.Neighbour(zone, 9, true).Number, "up from the second is the third, in the zone's order and not by number");
            Equal(4, RadioChannel.Neighbour(zone, 9, false).Number, "down from the second is the first");
            Equal(4, RadioChannel.Neighbour(zone, 17, true).Number, "up from the last goes round to the first");
            Equal(17, RadioChannel.Neighbour(zone, 4, false).Number, "down from the first goes round to the last");
            Equal(4, RadioChannel.Neighbour(zone, 300, true).Number, "up from a channel that is not in the zone is its first");
            Equal(17, RadioChannel.Neighbour(zone, 300, false).Number, "down from one is its last");
            Equal(4, RadioChannel.Neighbour(zone, 0, true).Number, "and so from VFO mode");
            Check(RadioChannel.Neighbour(new List<RadioChannel>(), 4, true) == null && RadioChannel.Neighbour(null, 4, false) == null, "an empty zone has no next channel");
            var one = new List<RadioChannel> { zone[0] };
            Equal(4, RadioChannel.Neighbour(one, 4, true).Number, "a zone of one channel stays on it");

            // What was asked and is not shown yet.
            var clock = new ManualClock();
            var asked = new Asked<string>(clock);
            Equal("FM", asked.From("FM"), "nothing asked: go on from what the radio shows");
            asked.Set("FMN");
            Equal("FMN", asked.From("FM"), "asked and not shown yet: go on from what was asked");
            clock.NowMs += 1000;
            Equal("FMN", asked.From("FM"), "a second later, still");
            Equal("FMN", asked.From("FMN"), "the radio shows it");
            Check(!asked.Waiting, "and the wait is over");
            Equal("DMR", asked.From("DMR"), "what the radio's own keys do next is followed");
            asked.Set("DMR");
            asked.Refused("FMN");
            Check(asked.Waiting, "the refusal of an older request does not end the wait for this one");
            asked.Refused("DMR");
            Equal("FM", asked.From("FM"), "refused: back to what the radio shows");
            // A request can be a long time on its way (behind a packet of
            // ours, asked three times): what was asked lasts as long.
            asked.Set("FMN");
            clock.NowMs += Asked<string>.LifeMs * 3;
            Equal("FMN", asked.From("FM"), "not answered yet, twelve seconds on: still what was asked");
            asked.Answered("DMR");
            clock.NowMs += Asked<string>.LifeMs;
            Equal("FMN", asked.From("FM"), "the answer to an older request does not start the clock for this one");
            asked.Answered("FMN");
            clock.NowMs += Asked<string>.LifeMs - 1;
            Equal("FMN", asked.From("FM"), "answered, and the radio's account not here yet");
            clock.NowMs += 1;
            Equal("FM", asked.From("FM"), "answered and never shown: forgotten after four seconds");
            asked.Set("FMN");
            clock.NowMs += Asked<string>.OutMs;
            Equal("FM", asked.From("FM"), "never answered at all: forgotten after a minute");
            asked.Set("DMR");
            asked.Answered("DMR");
            asked.Set("FMN");
            clock.NowMs += Asked<string>.LifeMs;
            Equal("FMN", asked.From("DMR"), "asked again after an answer: the wait starts afresh");
            asked.Clear();
            var power = new Asked<int>(clock);
            power.Set(5000);
            Equal(5000, power.From(1000), "the same for a number");
            Equal(5000, power.From(5000), "shown");
            Equal(10000, power.From(10000), "and over");
        }

        // ------------------------------------------------------------------

        private sealed class MessengerRig
        {
            public readonly ManualClock Clock = new ManualClock();
            public readonly Messenger M;
            public readonly List<KeyValuePair<Ax25Frame, bool>> Sent = new List<KeyValuePair<Ax25Frame, bool>>();
            public readonly List<ChatMessage> Arrived = new List<ChatMessage>();
            public readonly List<Ax25Frame> Withdrawn = new List<Ax25Frame>();
            public bool Connected = true;
            private int n;

            public MessengerRig()
            {
                M = new Messenger(Clock, (f, first) =>
                {
                    if (!Connected)
                    {
                        return false;
                    }
                    Sent.Add(new KeyValuePair<Ax25Frame, bool>(f, first));
                    return true;
                }, () => MessageIds.ForNumber(n++), f => Withdrawn.Add(f));
                M.Arrived += m => Arrived.Add(m);
            }

            public void Pass(int ms)
            {
                for (int t = 0; t < ms; t += 100)
                {
                    Clock.NowMs += 100;
                    M.Tick();
                }
            }

            // The radio says what became of the last frame handed to it.
            public void Radio(string result)
            {
                M.OnSendFinished(Sent[Sent.Count - 1].Key, result);
            }

            public void Hear(string from, string info)
            {
                M.OnPacket(Ax25Frame.Build(Ax25Address.Parse(from), "APRS", "WIDE1-1", info));
            }
        }

        private static void MessengerChecks()
        {
            var r = new MessengerRig();
            string problem;

            Check(r.M.Send("W7ABC-9", "hello", out problem) == null && problem.Contains("no callsign"), "no message before the radio says who this is");

            r.M.Me = Ax25Address.Parse("KK7TST-7");
            r.M.Path = "WIDE1-1,WIDE2-1";
            Check(r.M.Send("not a call!", "hello", out problem) == null && problem.Contains("not a callsign"), "a bad addressee: " + problem);
            Check(r.M.Send("W7ABC-9", " |~{ ", out problem) == null && problem == "There is nothing to send.", "nothing left to send");

            // Sent, sent again after 30 seconds, delivered by the acknowledgement.
            ChatMessage m = r.M.Send("w7abc-9", "Hi {there|~ " + new string('x', 80), out problem);
            Check(m != null && problem == null, "a message is taken");
            Equal("W7ABC-9", m.Peer, "to, in capitals");
            Equal("A01", m.Id, "the first identifier");
            Equal(67, m.Text.Length, "cut to 67 characters");
            Equal(1, r.Sent.Count, "handed to the radio at once");
            Equal(":W7ABC-9  :" + m.Text + "{A01", r.Sent[0].Key.InfoText, "as an APRS message");
            Equal("KK7TST-7>APOG77,WIDE1-1,WIDE2-1", r.Sent[0].Key.ToString().Split(':')[0], "from this station, through the path");
            Check(!r.Sent[0].Value, "not ahead of other frames");
            Equal(MessageState.Waiting, m.State, "waiting until the radio says it went");
            r.Pass(5000);
            Equal(1, r.Sent.Count, "not handed over twice while the radio is busy with it");
            r.Radio("ok");
            Check(m.State == MessageState.Sent && m.Tries == 1, "sent once");
            r.Pass(29000);
            Equal(1, r.Sent.Count, "not again within 30 seconds");
            r.Pass(1100);
            Equal(2, r.Sent.Count, "again after 30 seconds");
            r.Radio("ok");
            Equal("Sent 2 times, no answer yet", m.StateText, "the state in words");
            r.Hear("W7XYZ", ":KK7TST-7 :ackA01");
            Equal(MessageState.Sent, m.State, "an acknowledgement from another station does not count");
            r.Hear("W7ABC-9", ":KK7TST   :ackA01");
            Equal(MessageState.Sent, m.State, "an acknowledgement to another SSID does not count");
            r.Hear("W7ABC-9", ":KK7TST-7 :ackA01");
            Equal(MessageState.Delivered, m.State, "delivered");
            Equal(2, r.Sent.Count, "an acknowledgement is not acknowledged");
            r.Pass(300000);
            Equal(2, r.Sent.Count, "nothing more once delivered");

            // 9 December: the answer came in forms not read before.
            {
                var a = new MessengerRig();
                a.M.Me = Ax25Address.Parse("KD7YCX");
                ChatMessage first = a.M.Send("KJ7JC-9", "Radio test", out problem);
                a.Radio("ok");
                a.Hear("KJ7JC-9", ":KD7YCX   :good{44}A01");
                Equal(MessageState.Delivered, first.State, "a reply in the {id}ackid form delivers ours");
                Check(a.Arrived.Count == 1 && a.Arrived[0].Text == "good" && a.Arrived[0].Id == "44", "and is shown, without its id");
                Equal(":KJ7JC-9  :ack44", a.Sent[a.Sent.Count - 1].Key.InfoText, "and acknowledged");

                ChatMessage second = a.M.Send("KJ7JC-9", "Thank you", out problem);
                a.Radio("ok");
                a.Hear("KJ7JC-9", ":KD7YCX   :fine{45\r");
                Check(a.Arrived.Count == 2 && a.Arrived[1].Text == "fine" && a.Arrived[1].Id == "45", "a reply ending in a carriage return is shown without its id");
                Equal(":KJ7JC-9  :ack45", a.Sent[a.Sent.Count - 1].Key.InfoText, "and acknowledged by its id");
                a.Hear("K7GATE-10", "}KJ7JC-9>APDR16,TCPIP,K7GATE-10*::KD7YCX   :ackA02");
                Equal(MessageState.Delivered, second.State, "an acknowledgement an igate brought from the internet delivers ours");

                ChatMessage third = a.M.Send("KJ7JC-9", "73", out problem);
                a.Radio("ok");
                a.Hear("KJ7JC-9", ":KD7YCX   :acka03");
                Equal(MessageState.Delivered, third.State, "an acknowledgement with the id in small letters");
                a.Hear("K7GATE-10", "}KD7YCX>APOG77,TCPIP,K7GATE-10*::KJ7JC-9  :hello{A09");
                Equal(2, a.Arrived.Count, "our own message brought back by an igate is not a message to us");
            }

            // No answer at all: five times, then given up.
            ChatMessage lost = r.M.Send("N0CALL", "anyone?", out problem);
            Equal("A02", lost.Id, "the next identifier");
            for (int i = 0; i < 12 && lost.State != MessageState.Failed; i++)
            {
                if (r.Sent.Count > 0 && ReferenceEquals(lost.InFlightForTest(), r.Sent[r.Sent.Count - 1].Key))
                {
                    r.Radio("ok");
                }
                r.Pass(60000);
            }
            Equal(MessageState.Failed, lost.State, "given up");
            Equal(5, lost.Tries, "after five times on the air");
            Equal("Not delivered: no answer after 5 tries", lost.StateText, "and says so");
            Equal(7, r.Sent.Count, "five transmissions of it");
            r.Hear("N0CALL", ":KK7TST-7 :ackA02");
            Equal(MessageState.Delivered, lost.State, "an acknowledgement that comes late still counts");

            // The radio will not send it.
            int before = r.Sent.Count;
            ChatMessage refused = r.M.Send("W7ABC-9", "on DMR", out problem);
            r.Radio("FM only");
            Equal(MessageState.Waiting, refused.State, "waits after a refusal");
            Equal("Waiting: the radio says the channel is not FM", refused.StateText, "and says why");
            r.Pass(21000);
            r.Radio("FM only");
            r.Pass(21000);
            r.Radio("FM only");
            Equal(MessageState.Failed, refused.State, "given up after three refusals in a row");
            Equal(before + 3, r.Sent.Count, "three times handed over, never on the air");
            Equal(0, refused.Tries, "never on the air");

            // Not connected: it waits, and goes when the radio is back.
            r.Connected = false;
            ChatMessage later = r.M.Send("W7ABC-9", "when you can", out problem);
            Equal("Waiting: the radio is not connected", later.StateText, "waits for the radio");
            r.Pass(10000);
            r.Connected = true;
            before = r.Sent.Count;
            r.Pass(6000);
            Equal(before + 1, r.Sent.Count, "goes when the radio is back");
            r.Radio("link lost");
            Equal(MessageState.Waiting, later.State, "a link lost on the way: waits again");

            // A message for this station: acknowledged every time, shown once.
            before = r.Sent.Count;
            r.Hear("W7ABC-9", ":KK7TST-7 :Are you there?{42");
            Equal(1, r.Arrived.Count, "it arrives");
            Equal(before + 1, r.Sent.Count, "acknowledged");
            Equal(":W7ABC-9  :ack42", r.Sent[r.Sent.Count - 1].Key.InfoText, "with ack and its identifier");
            Check(r.Sent[r.Sent.Count - 1].Value, "the acknowledgement goes ahead of other frames");
            r.Hear("W7ABC-9", ":KK7TST-7 :Are you there?{42");
            Equal(1, r.Arrived.Count, "a second copy is not shown again");
            Equal(before + 2, r.Sent.Count, "but it is acknowledged again");
            Check(r.Arrived[0].Text == "Are you there?" && r.Arrived[0].Peer == "W7ABC-9" && r.Arrived[0].State == MessageState.Received, "the message as shown");
            r.Hear("W7ABC-9", ":KK7TST   :For the other SSID{43");
            r.Hear("W7ABC-9", ":KK7TST-77:Not a callsign{44");
            r.Hear("KK7TST-7", ":KK7TST-7 :From myself{45");
            Equal(1, r.Arrived.Count, "messages for another SSID, or from this station, are not for it");
            Equal(before + 2, r.Sent.Count, "and not acknowledged");
            r.Hear("W7ABC-9", ":KK7TST-7 :No identifier");
            r.Hear("W7ABC-9", ":KK7TST-7 :No identifier");
            Equal(2, r.Arrived.Count, "a message without an identifier is shown once");
            Equal(before + 2, r.Sent.Count, "and not acknowledged");
            r.Hear("W7ABC-9", ":KK7TST-7 :rejA05");
            Equal(before + 2, r.Sent.Count, "a rejection is not acknowledged");

            // A rejection.
            ChatMessage rej = r.M.Send("W7ABC-9", "full mailbox", out problem);
            r.Radio("ok");
            r.Hear("W7ABC-9", ":KK7TST-7 :rej" + rej.Id);
            Equal(MessageState.Rejected, rej.State, "refused by the other station");

            // Conversations, the latest first.
            List<string> peers = r.M.Peers();
            Check(peers.Count == 2 && peers.Contains("W7ABC-9") && peers.Contains("N0CALL"), "two conversations: " + string.Join(", ", peers));
            Equal("W7ABC-9", peers[0], "the latest first");
            Check(r.M.With("w7abc-9").All(x => x.Peer == "W7ABC-9") && r.M.With("W7ABC-9").Count == 6, "one conversation's messages: " + r.M.With("W7ABC-9").Count);

            StopAndRemoveChecks();

            // Addressees.
            Equal("WHO-IS", Messenger.CleanAddressee(" who-is "), "a service as addressee");
            Equal(null, Messenger.CleanAddressee("TOOLONGNAME"), "ten characters");
            Equal(null, Messenger.CleanAddressee("W7 ABC"), "a space");

            // Identifiers: a letter and two digits, never a number alone.
            Equal("A01", MessageIds.ForNumber(0), "first");
            Equal("A99", MessageIds.ForNumber(98), "99th");
            Equal("B01", MessageIds.ForNumber(99), "100th");
            Equal("Z99", MessageIds.ForNumber(MessageIds.Count - 1), "last");
            Equal("A01", MessageIds.ForNumber(MessageIds.Count), "round again");
        }

        // A message stopped by the person, and a conversation deleted.
        private static void StopAndRemoveChecks()
        {
            var r = new MessengerRig();
            string problem;
            r.M.Me = Ax25Address.Parse("KK7TST-7");
            int changes = 0;
            r.M.Changed += x => changes++;

            // Stopped between two tries: nothing more goes out.
            ChatMessage m = r.M.Send("N0CALL", "Testing PING", out problem);
            r.Radio("ok");
            r.Pass(31000);
            r.Radio("ok");
            Check(m.GoingOut && m.Tries == 2, "twice on the air, still going out");
            changes = 0;
            Check(r.M.Stop(m), "it can be stopped");
            Equal(MessageState.Failed, m.State, "stopped: not delivered");
            Equal("Not delivered: stopped after 2 tries", m.StateText, "and says so");
            Check(!m.GoingOut, "no longer going out");
            Equal(1, changes, "the window is told once");
            Equal(0, r.Withdrawn.Count, "nothing to take back: the radio had no copy");
            r.Pass(600000);
            Equal(2, r.Sent.Count, "never handed to the radio again");
            Check(!r.M.Stop(m), "it cannot be stopped twice");
            r.Hear("N0CALL", ":KK7TST-7 :ack" + m.Id);
            Equal(MessageState.Delivered, m.State, "an acknowledgement after the stop still counts");
            Check(!r.M.Stop(m) && !r.M.Stop(null), "nothing to stop in a delivered message, or in none");

            // Stopped while its copy waits its turn for the radio: taken back.
            int before = r.Sent.Count;
            ChatMessage queued = r.M.Send("N0CALL", "not yet on the air", out problem);
            Ax25Frame copy = queued.InFlightForTest();
            Check(copy != null && r.Sent.Count == before + 1, "handed over, no answer from the radio yet");
            Check(r.M.Stop(queued), "stopped before the radio said anything");
            Check(r.Withdrawn.Count == 1 && ReferenceEquals(r.Withdrawn[0], copy), "its copy is asked back");
            Equal("Not delivered: stopped; the radio may still send the copy it has", queued.StateText, "until it is known whether the copy went, it says so");
            r.M.OnSendFinished(copy, "withdrawn");
            Check(queued.Tries == 0 && queued.State == MessageState.Failed && queued.InFlightForTest() == null, "taken back: never on the air");
            Equal("Not delivered: stopped before it was sent", queued.StateText, "and then says it never went");
            r.Pass(600000);
            Equal(before + 1, r.Sent.Count, "and not handed over again");

            // Stopped when the radio already had the copy: it goes, and is counted.
            before = r.Sent.Count;
            ChatMessage gone = r.M.Send("N0CALL", "the radio has it", out problem);
            Check(r.M.Stop(gone), "stopped with the radio busy with it");
            Check(gone.StateText.EndsWith("the radio may still send the copy it has", StringComparison.Ordinal), "the radio may still send it: " + gone.StateText);
            r.Radio("ok");
            Check(gone.Tries == 1 && gone.State == MessageState.Failed, "the copy that went is counted, the message stays stopped");
            Equal("Not delivered: stopped after 1 try", gone.StateText, "one try, in words");
            r.Pass(600000);
            Equal(before + 1, r.Sent.Count, "nothing after it");
            ChatMessage refusedLate = r.M.Send("N0CALL", "the radio refuses it", out problem);
            r.M.Stop(refusedLate);
            r.Radio("chan. busy");
            Check(refusedLate.Tries == 0 && refusedLate.StateText == "Not delivered: stopped before it was sent", "a refusal after the stop changes nothing");

            // Stopped, and then the link is lost with the copy at the radio:
            // nobody knows whether it went, and the note goes on saying so.
            ChatMessage unknown = r.M.Send("N0CALL", "did it go?", out problem);
            r.Radio("ok");
            r.Pass(31000);
            r.M.Stop(unknown);
            r.Radio("link lost");
            Equal("Not delivered: stopped after 1 try; the radio may still send the copy it has", unknown.StateText, "not known whether the last copy went");
            Check(unknown.Tries == 1 && unknown.InFlightForTest() == null, "counted once, nothing in flight");

            // Acknowledged while a second copy waits its turn for the radio:
            // that copy is asked back, it need not go.
            ChatMessage answered = r.M.Send("N0CALL", "answered at once", out problem);
            r.Radio("ok");
            r.Pass(31000);
            Ax25Frame second = answered.InFlightForTest();
            int asked = r.Withdrawn.Count;
            r.Hear("N0CALL", ":KK7TST-7 :ack" + answered.Id);
            Check(second != null && r.Withdrawn.Count == asked + 1 && ReferenceEquals(r.Withdrawn[asked], second), "an acknowledged message's waiting copy is asked back");
            r.M.OnSendFinished(second, "withdrawn");
            Equal(MessageState.Delivered, answered.State, "and it stays delivered");

            // A received message cannot be stopped.
            r.Hear("W7ABC-9", ":KK7TST-7 :Hello{7");
            Check(r.Arrived.Count == 1 && !r.Arrived[0].GoingOut && !r.M.Stop(r.Arrived[0]), "a received message is not going out");

            // A conversation deleted: its messages gone, one still going out
            // stopped, the other conversation untouched.
            ChatMessage reply = r.M.Send("W7ABC-9", "Hello back", out problem);
            Ax25Frame replyCopy = reply.InFlightForTest();
            int withdrawn = r.Withdrawn.Count;
            int others = r.M.With("N0CALL").Count;
            Equal(2, r.M.With("W7ABC-9").Count, "a conversation of two messages");
            Equal(2, r.M.Remove("w7abc-9"), "both removed, whatever the case of the callsign");
            Check(r.Withdrawn.Count == withdrawn + 1 && ReferenceEquals(r.Withdrawn[r.Withdrawn.Count - 1], replyCopy), "the copy waiting for the radio is asked back");
            Check(r.M.With("W7ABC-9").Count == 0 && !r.M.Peers().Contains("W7ABC-9"), "the conversation is gone");
            Check(r.M.With("N0CALL").Count == others && r.M.Peers().Contains("N0CALL"), "the other conversation is as it was");
            Check(!r.M.All.Contains(reply), "not among all the messages, so not in the file");
            before = r.Sent.Count;
            r.M.OnSendFinished(replyCopy, "ok");   // the radio had it after all
            r.Hear("W7ABC-9", ":KK7TST-7 :ack" + reply.Id);
            r.Pass(600000);
            Equal(before, r.Sent.Count, "nothing is sent for a deleted conversation, whatever comes in about it");
            Check(!r.M.Stop(reply), "a deleted message cannot be stopped");
            r.Hear("W7ABC-9", ":KK7TST-7 :Hello{7");
            Equal(before + 1, r.Sent.Count, "a copy of a deleted message heard again is still acknowledged");
            Check(r.Arrived.Count == 1 && r.M.With("W7ABC-9").Count == 0, "and does not bring the conversation back");
            r.Hear("W7ABC-9", ":KK7TST-7 :Are you still there?{8");
            Check(r.Arrived.Count == 2 && r.M.With("W7ABC-9").Count == 1 && r.M.Peers()[0] == "W7ABC-9", "a new message from that station starts the conversation again");
            Equal(0, r.M.Remove("W1AW"), "nothing to remove for a station never talked to");

            // Deleted after a question: a message that came in while the
            // question was open was not asked about, and stays.
            var askedAbout = r.M.With("W7ABC-9");
            r.Hear("W7ABC-9", ":KK7TST-7 :One more thing{9");
            Equal(1, r.M.Remove("W7ABC-9", askedAbout), "only what was asked about is removed");
            Check(r.M.With("W7ABC-9").Count == 1 && r.M.With("W7ABC-9")[0].Text == "One more thing", "the message that came meanwhile is kept");
        }

        private static void MessageFileChecks()
        {
            string dir = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var r = new MessengerRig();
                r.M.Me = Ax25Address.Parse("KK7TST-7");
                string problem;
                ChatMessage a = r.M.Send("W7ABC-9", "first, with a , comma", out problem);
                r.Radio("ok");
                r.Hear("W7ABC-9", ":KK7TST-7 :ack" + a.Id);
                r.M.Send("W7ABC-9", "still going", out problem);
                r.Radio("ok");
                r.Hear("W7ABC-9", ":KK7TST-7 :A reply\twith a tab{7");

                var file = new MessageFile(dir);
                file.Save(r.M.All);
                List<ChatMessage> back = file.Load();
                Equal(3, back.Count, "three messages back from the file");
                if (back.Count == 3)
                {
                    Check(back[0].Outgoing && back[0].State == MessageState.Delivered && back[0].Text == "first, with a , comma" && back[0].Id == "A01", "the first as it was");
                    Check(back[2].Text == "A reply with a tab" && !back[2].Outgoing && back[2].Id == "7", "a tab in a message: " + back[2].Text);
                    Check(Math.Abs((back[0].WhenUtc - a.WhenUtc).TotalSeconds) < 1.5, "the time");
                }

                var m2 = new Messenger(new ManualClock(), (f, first) => true, () => "B01");
                m2.Load(back);
                Equal(MessageState.Failed, m2.All[1].State, "one still going when the program closed is not delivered");
                Equal("Not delivered: the program was closed before an answer came", m2.All[1].StateText, "and says why");
                Equal(MessageState.Delivered, m2.All[0].State, "a delivered one stays delivered");
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }

        private static void SettingsChecks()
        {
            string dir = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Settings fresh = Settings.Load(dir);
                Check(!fresh.Metric && fresh.SoundOnMessage && fresh.FlashOnMessage && !fresh.HasMyLocation, "the defaults");

                fresh.Metric = true;
                fresh.SoundOnMessage = false;
                fresh.MyLatitude = 33.4484;
                fresh.MyLongitude = -112.074;
                fresh.NextMessageNumber = 123;
                fresh.Save(dir);
                Settings back = Settings.Load(dir);
                Check(back.Metric && !back.SoundOnMessage && back.FlashOnMessage, "saved and read back");
                Check(back.HasMyLocation && Math.Abs(back.MyLatitude - 33.4484) < 1e-6 && Math.Abs(back.MyLongitude + 112.074) < 1e-6, "the location");
                Equal(123, back.NextMessageNumber, "the next message number");

                File.WriteAllText(Path.Combine(dir, Settings.FileName), "garbage\nMetric=1\nHideAfterHours=-3\nMyLatitude=200\n");
                Settings bad = Settings.Load(dir);
                Check(bad.Metric && !bad.HasMyLocation, "a damaged file gives what it can, defaults for the rest; a setting no longer kept is passed over");
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }

            double lat, lon;
            Check(Settings.ParseLocation("33.4484, -112.074", out lat, out lon) && lat == 33.4484 && lon == -112.074, "33.4484, -112.074");
            Check(Settings.ParseLocation("33.4484 N 112.074 W", out lat, out lon) && lat == 33.4484 && lon == -112.074, "with N and W");
            Check(Settings.ParseLocation("33.4484N,112.074w", out lat, out lon) && lat == 33.4484 && lon == -112.074, "letters stuck on");
            Check(Settings.ParseLocation("33.8S 151.2E", out lat, out lon) && lat == -33.8 && lon == 151.2, "south and east");
            Check(!Settings.ParseLocation("91, 0", out lat, out lon), "a latitude past 90");
            Check(!Settings.ParseLocation("33.1", out lat, out lon), "one number");
            Check(!Settings.ParseLocation("near Phoenix", out lat, out lon), "words");
            Check(!Settings.ParseLocation("", out lat, out lon), "nothing");
        }

        private static void HeardAndCsvChecks()
        {
            var heard = new HeardList();
            DateTime t0 = new DateTime(2026, 12, 5, 20, 0, 0, DateTimeKind.Utc);
            Func<string, string, Ax25Frame> f = (from, info) => Ax25Frame.Build(Ax25Address.Parse(from), "APRS", "WIDE1-1", info);

            heard.Add(f("W7ABC-9", "!3518.00N/11139.00W>Driving"), t0, "KK7TST");
            heard.Add(f("W7ABC-9", ";LEADER   *092345z3500.00N/11100.00W>An object far away"), t0.AddMinutes(1), "KK7TST");
            heard.Add(f("W7ABC-9", ">Status only"), t0.AddMinutes(2), "KK7TST");
            heard.Add(f("WX7FGZ-5", "@060353z3513.82N/11149.33W_000/000g000t030r000p001P001h76b10215L000.DsVP"), t0.AddMinutes(3), "KK7TST");
            heard.Add(f("N0CALL", "=formula"), t0.AddMinutes(4), "KK7TST");
            heard.Add(f("W7ABC-9", "!3518.00N/11139.00W>Older, from the file"), t0.AddMinutes(-5), "KK7TST");

            HeardStation abc = heard.Find("w7abc-9");
            Check(abc != null && abc.Count == 4, "four packets from one station");
            Check(abc.Position != null && Math.Abs(abc.Position.Latitude - 35.3) < 1e-6 && Math.Abs(abc.Position.Longitude + 111.65) < 1e-6,
                  "its own position, not its object's, nor the status's absence");
            Equal("Status only", HeardList.DetailsText(abc.LastDecoded, false), "its last packet, in words");
            Equal(6, heard.Packets.Count, "every packet kept");
            Check(heard.Packets.Select(p => p.WhenUtc).SequenceEqual(heard.Packets.Select(p => p.WhenUtc).OrderBy(x => x)), "oldest first, the one from the file in its place");
            List<PacketRecord> history = heard.PacketsFrom("W7ABC-9");
            Check(history.Count == 4 && history[0].WhenUtc == t0.AddMinutes(2) && history[3].WhenUtc == t0.AddMinutes(-5), "a station's history, newest first");
            Equal("LEADER: An object far away", HeardList.DetailsText(history[1].Decoded, false), "an object in words");
            string wx = HeardList.DetailsText(heard.Find("WX7FGZ-5").LastDecoded, false);
            Check(wx.Contains("30") && wx.Contains("76%"), "weather in words: " + wx);

            // Phoenix to the station at 35.3 N 111.65 W: 1.85 degrees north (205.7 km)
            // and 0.424 east (38.9 km at that latitude), so about 209.4 km, 130.1
            // miles, on a bearing of about 11 degrees: N, just short of NNE.
            string csv = Csv.Heard(heard.Stations(), 33.4484, -112.074, false);
            string[] lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            Equal(4, lines.Length, "a header and three stations");
            Check(lines[0].StartsWith("Station,Last heard,Packets,What it sent,Latitude,Longitude,Distance (miles),Direction", StringComparison.Ordinal), "the header: " + lines[0]);
            string abcLine = lines.FirstOrDefault(l => l.StartsWith("W7ABC-9,", StringComparison.Ordinal)) ?? "";
            string[] cells = abcLine.Split(',');
            Check(cells.Length >= 8 && cells[4] == "35.30000" && cells[5] == "-111.65000", "latitude and longitude as numbers: " + abcLine);
            double miles;
            Check(cells.Length >= 8 && double.TryParse(cells[6], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out miles) &&
                  Math.Abs(miles - 130.1) < 1 && cells[7] == "N", "distance in miles and direction: " + abcLine);
            Check(csv.Contains("'=formula"), "text that a spreadsheet would take for a formula is defused");
            string km = Csv.Heard(heard.Stations(), 33.4484, -112.074, true);
            Check(km.Contains("Distance (km)") && km.Contains(",209."), "in kilometres");
            string noMe = Csv.Heard(heard.Stations(), double.NaN, double.NaN, false);
            Check(noMe.Contains("35.30000,-111.65000,,,"), "no distance when this station's place is not known");

            Equal("plain", Csv.Text("plain"), "plain text");
            Equal("\"a,b\"", Csv.Text("a,b"), "a comma");
            Equal("\"say \"\"hi\"\"\"", Csv.Text("say \"hi\""), "quotes");
            Equal("'+1 555", Csv.Text("+1 555"), "a plus");
            Equal("'@SUM(A1)", Csv.Text("@SUM(A1)"), "an at sign");
            Equal("two lines", Csv.Text("two\nlines").Replace("  ", " "), "a line break");

            string packets = Csv.Packets(heard.Packets, 33.4484, -112.074, false);
            Equal(7, packets.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length, "a header and six packets");
            Check(packets.StartsWith("Time,From,Destination,Path,", StringComparison.Ordinal), "the packets' header says Destination, not To");
            Check(packets.Contains(",W7ABC-9,APRS,WIDE1-1,direct,Position,35.30000,-111.65000,"), "a packet row");

            // A message for this station heard before its callsign was known (the
            // history file is read before the radio connects): flagged once it is.
            var early = new HeardList();
            early.Add(f("K7XYZ", ":KK7TST-7 :Are you there?{B12"), t0, null);
            Equal("Message to KK7TST-7", early.Find("K7XYZ").What, "a message before this station's callsign is known");
            early.Redescribe("KK7TST-7");
            Equal("Message for you", early.Find("K7XYZ").What, "the same, once it is known");
            early.Redescribe("KK7TST-9");
            Equal("Message to KK7TST-7", early.Find("K7XYZ").What, "and not for another SSID");
            Equal("To KK7TST-7: Are you there?", HeardList.PacketText(early.Packets[0].Decoded, false), "a message's packet text says whom it is for");
            Check(Csv.Packets(early.Packets, double.NaN, double.NaN, false).Contains(",To KK7TST-7: Are you there?,"), "and so does the packets' CSV file");

            var r = new MessengerRig();
            r.M.Me = Ax25Address.Parse("KK7TST");
            string problem;
            r.M.Send("W7ABC-9", "Meet at 5, ok?", out problem);
            string msgs = Csv.Messages(r.M.All);
            Check(msgs.StartsWith("Time,Station,Direction,Message,Identifier,State\r\n", StringComparison.Ordinal) && msgs.Contains(",W7ABC-9,Sent,\"Meet at 5, ok?\",A01,"), "messages: " + msgs);

            string dir = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "heard.csv");
                Csv.Write(path, csv);
                byte[] b = File.ReadAllBytes(path);
                Check(b.Length > 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF, "the file starts with the UTF-8 mark, for Excel");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        // A radio whose firmware has the link but not channels: version 1.
        private static void OldFirmwareChecks()
        {
            var r = new FakeRig();
            r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, data =>
            {
                if (data.Length >= 2 && data[0] == (byte)'R' && data[1] == 9)
                {
                    return Radios.IdentityReply(Radios.Md9600);
                }
                if (data.Length > 2 && data[0] == Kiss.Fend && data[1] == Kiss.CommandCompanion && Encoding.ASCII.GetString(data).Contains("HELLO"))
                {
                    return Kiss.EncodeText("INFO v=1 fw=1.1 call=KK7TST ssid=0 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0");
                }
                return null;
            }));
            r.Run(3000);
            Equal(LinkPhase.Connected, r.Link.State, "firmware with the first version of the link connects");
            Equal("Connected: KK7TST on 144.390 MHz.", r.Link.StatusLine, "and says where without a channel name");
            Check(!r.Link.RequestZones() && !r.Link.RequestChannels(0) && !r.Link.Select(0, 1), "it is not asked for zones, channels or a change of channel");
            Check(!r.Link.Scan(Connection.ScanStart), "nor to scan");
            Check(!r.Link.Mode("DMR") && !r.Link.Power(5000) && !r.Link.Squelch(5) && !r.Link.Tune(146520000, "FM", 0), "nor to set its mode, power or squelch, or to tune");

            // Version 3: channels and the meter, no scanning for the PC. And a
            // radio that never answers SCAN at all.
            foreach (int version in new[] { 3, 4 })
            {
                r = new FakeRig();
                var asked = new List<string>();
                var scans = new List<string>();
                r.Link.ScanFinished += (what, result) => scans.Add(what + " " + result);
                r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, data =>
                {
                    if (data.Length >= 2 && data[0] == (byte)'R' && data[1] == 9)
                    {
                        return Radios.IdentityReply(Radios.Md9600);
                    }
                    string text = Encoding.Latin1.GetString(data);
                    if (data.Length > 2 && data[0] == Kiss.Fend && data[1] == Kiss.CommandCompanion && text.Contains("HELLO"))
                    {
                        return Kiss.EncodeText("INFO v=" + version + " fw=1.2 call=KK7TST ssid=0 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1 name=APRS");
                    }
                    if (text.Contains("SCAN "))
                    {
                        asked.Add(text.Substring(text.IndexOf("SCAN ", StringComparison.Ordinal)).TrimEnd((char)Kiss.Fend));
                    }
                    return null;
                }));
                r.Run(3000);
                Equal(LinkPhase.Connected, r.Link.State, "firmware with version " + version + " of the link connects");
                Check(!r.Link.Mode("DMR") && !r.Link.Power(5000) && !r.Link.Squelch(5) && !r.Link.Tune(146520000, "FM", 0), "version " + version + " is not asked to set its mode, power or squelch, or to tune");
                Check(!r.Link.Track(437800000, 145990000, null), "nor to follow a satellite");
                if (version == 3)
                {
                    Check(!r.Link.Scan(Connection.ScanStart) && !r.Link.Scan(Connection.ScanStop), "version 3 is not asked to scan");
                    r.Run(1000);
                    Check(asked.Count == 0 && scans.Count == 0, "and nothing was sent or reported: " + string.Join(", ", asked.Concat(scans)));
                    continue;
                }

                // Start is asked again when it goes unanswered: three times is as good as once.
                Check(r.Link.Scan(Connection.ScanStart), "version 4 is asked to scan");
                r.Run(12000);
                Check(asked.Count == Connection.RequestTries && asked.All(a => a == "SCAN start"), "an unanswered SCAN start is asked again: " + string.Join(", ", asked));
                Check(scans.Count == 1 && scans[0] == "start no answer from the radio", "then given up, and said: " + string.Join(", ", scans));
                // Nuisance is for the channel the scan stands on now: never asked twice.
                asked.Clear();
                scans.Clear();
                r.Link.Scan(Connection.ScanNuisance);
                r.Link.Scan(Connection.ScanContinue);
                r.Run(10000);
                Check(asked.Count == 2 && asked[0] == "SCAN nuisance" && asked[1] == "SCAN continue", "unanswered, Nuisance and Continue are each asked once only: " + string.Join(", ", asked));
                Check(scans.Count == 2 && scans[0] == "nuisance no answer from the radio" && scans[1] == "continue no answer from the radio", "and each is said to have failed: " + string.Join(", ", scans));
            }
        }

        // ------------------------------------------------------------------
        // Section 11, with the firmware

        private static void ChannelConversation(SimRig r)
        {
            List<RadioZone> zones = null;
            bool zonesDone = false;
            var channels = new Dictionary<int, List<RadioChannel>>();
            var selects = new List<string>();
            r.Link.ZonesListed += z => { zones = z; zonesDone = true; };
            r.Link.ChannelsListed += (zone, list) => channels[zone] = list;
            r.Link.SelectFinished += (zone, ch, result) => selects.Add(zone + "/" + ch + " " + result);

            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Link.Radio != null, 30000), "connected for the channel tests");
            RadioStatus s = r.Link.Radio;
            Check(s.KnowsChannels && s.Zone == 0 && s.Channel == 1 && s.ChannelName == "APRS", "the radio says it is on Local, channel 1, APRS: " + s.Text);

            // The zones, then the channels of two of them.
            Check(r.Link.RequestZones(), "the zones are asked for");
            Check(r.RunUntil(() => zonesDone, 3000), "and come");
            Check(zones != null && zones.Count == 4, "four zones: " + (zones == null ? "none" : string.Join(", ", zones.Select(z => z.Name))));
            if (zones != null && zones.Count == 4)
            {
                Check(zones[0].Name == "Local" && zones[1].Name == "Weather & Sat" && zones[3].Name == "All Channels" && zones[3].Number == 3, "their names and numbers");
            }
            r.Link.RequestChannels(0);
            r.Link.RequestChannels(3);
            Check(r.RunUntil(() => channels.ContainsKey(0) && channels.ContainsKey(3), 5000), "two zones' channels, asked for at once, both come");
            List<RadioChannel> local;
            if (channels.TryGetValue(0, out local) && local != null)
            {
                Equal(5, local.Count, "five channels in Local");
                if (local.Count == 5)
                {
                    Check(local[2].Name == "W7MOT Rptr" && local[2].OffsetText == "+0.600" && local[2].Number == 3, "a repeater");
                    Check(local[0].ModeText == "FMW" && local[2].ModeText == "FMN" && local[3].ModeText == "DMR", "wide, narrow and DMR channels in the list: " + string.Join(" ", local.Select(c => c.ModeText)));
                    Check(!local[3].IsFm && local[3].Name == "BM Phoenix", "a DMR channel");
                    Equal("Name of sixteen!", local[4].Name, "a name of sixteen characters");
                    Check(local[0].HasAprs && local[0].Number == 1, "the APRS channel");
                }
            }
            Check(channels.ContainsKey(3) && channels[3] != null && channels[3].Select(c => c.Number).SequenceEqual(new[] { 1, 2, 3, 4, 7, 12, 40 }), "All Channels, in number order");

            // A change of channel, and the radio's word on it.
            r.Link.Select(1, 7);
            Check(r.RunUntil(() => selects.Count == 1, 3000), "SELECT is answered");
            Check(selects.Count == 1 && selects[0] == "1/7 ok", "the radio changed channel: " + string.Join(", ", selects));
            Check(r.RunUntil(() => r.Link.Radio != null && r.Link.Radio.ChannelName == "NOAA WX1", 2000), "INFO says the new channel");
            Equal("Connected: KK7TST on NOAA WX1, 162.550 MHz.", r.Link.StatusLine, "and so does the status line");

            // Refused: a menu is open on the radio.
            r.Sim.Set("menu=1");
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => selects.Count == 2, 3000) && selects[1] == "0/1 menu open", "refused with a menu open: " + string.Join(", ", selects));
            r.Sim.Set("menu=0");

            // A packet of ours waiting for a busy channel goes first, on the channel
            // it was written for; the change of channel waits for it.
            r.Link.Select(0, 1);
            r.RunUntil(() => selects.Count == 3, 3000);
            r.Finished.Clear();
            r.Sim.Set("busy=1");
            Ax25Frame waiting = Ax25Frame.Build(r.Link.Radio.Address, Aprs.ToCall, "", ">before the change");
            r.Link.Send(waiting);
            r.Run(200);
            r.Link.Select(0, 2);
            r.Run(2000);
            Equal(3, selects.Count, "the change waits while a packet of ours waits");
            r.Sim.Set("busy=0");
            Check(r.RunUntil(() => selects.Count == 4, 10000), "then it is made");
            Check(r.Finished.Count == 1 && r.Finished[0].Value == "ok" && selects.Count == 4 && selects[3] == "0/2 ok", "the packet went, then the channel changed: " + string.Join(", ", selects));

            // A change made at the radio.
            r.Sim.Set("knob=1,12");
            Check(r.RunUntil(() => r.Link.Radio != null && r.Link.Radio.ChannelName == "APRS 2", 3000), "a channel changed with the knob shows: " + r.Link.Radio?.Text);
            r.Sim.Set("vfo=1");
            Check(r.RunUntil(() => r.Link.Radio != null && r.Link.Radio.IsVfo, 3000), "VFO mode shows");

            // The radio does not answer for a while: asked again.
            zonesDone = false;
            r.World.RadioMute = true;
            r.Link.RequestZones();
            r.Run(1000);
            r.World.RadioMute = false;
            Check(r.RunUntil(() => zonesDone, 8000) && zones != null && zones.Count == 4, "a question that went unanswered is asked again");
            Check(details.Any(d => d == "No answer from the radio to ZONES: asking again."), "Details says so");

            r.Link.Select(0, 1);
            Check(r.RunUntil(() => r.Link.Radio != null && r.Link.Radio.Channel == 1 && !r.Link.Radio.IsVfo, 5000), "back on the APRS channel");
            r.Sim.Set("loc=33.4484,-112.074");
            Check(r.RunUntil(() => r.Link.Radio != null && r.Link.Radio.HasLocation, 12000), "the radio's location comes with INFO");
            Check(r.Link.Radio != null && Math.Abs(r.Link.Radio.Latitude - 33.4484) < 1e-5 && Math.Abs(r.Link.Radio.Longitude + 112.074) < 1e-5, "and is right");
        }

        // The radio's scan, worked from the PC, and the width of its channel.
        private static void ScanConversation(SimRig r)
        {
            var scans = new List<string>();
            r.Link.ScanFinished += (what, result) => scans.Add(what + " " + result);
            Func<RadioMeter> now = () => r.Link.Meter;
            Func<int, bool> answered = n => r.RunUntil(() => scans.Count == n, 3000);
            Func<string> all = () => string.Join(", ", scans);

            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Link.Radio != null && now() != null && r.Link.Radio.Channel == 1, 30000), "connected for the scan tests");
            string me = r.Link.Radio.CallWithSsid;
            Check(r.Link.Radio.KnowsScan && !now().Scanning, "the firmware says it scans for the PC, and that it is not scanning: " + r.Link.Radio.Text + " / " + now().Text);

            // FM or FMN: the width of the channel the radio is on.
            Equal("FMW", r.Link.Radio.ModeText, "the APRS channel is 25 kHz wide");
            r.Link.Select(0, 3);
            Check(r.RunUntil(() => r.Link.Radio.Channel == 3, 3000) && r.Link.Radio.ModeText == "FMN", "a 12.5 kHz channel is FMN: " + r.Link.Radio.Text);
            Check(details.Any(d => d.StartsWith("Radio: INFO", StringComparison.Ordinal) && d.Contains("bw=12.5")), "Details has the radio's own words for it");
            r.Sim.Set("wide=1");
            Check(r.RunUntil(() => r.Link.Radio.ModeText == "FMW", 3000), "the width changed at the radio, and nothing else: FM within three seconds");
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => r.Link.Radio.Channel == 1 && r.Link.Radio.ModeText == "FMW", 3000), "back on the APRS channel");
            r.Run(500);
            string home = "Connected: " + me + " on APRS, 144.390 MHz.";
            Equal(home, r.Link.StatusLine, "the status line before the scan");

            // Start. The channels go by, a DMR one among them: the status line
            // says scanning and stays, and Details is not filled with them.
            scans.Clear();
            int detailsBefore = details.Count;
            Check(r.Link.Scan(Connection.ScanStart), "Scan is taken");
            Check(answered(1) && scans[0] == "start ok", "the radio starts its scan: " + all());
            Check(r.RunUntil(() => now().Scan == 1, 500), "and says that it is scanning: " + now().Text);
            Equal("Connected: " + me + ", scanning.", r.Link.StatusLine, "the status line while it scans");
            r.Statuses.Clear();
            var seen = new HashSet<int>();
            var modes = new HashSet<string>();
            r.RunUntil(() => { seen.Add(r.Link.Radio.Channel); modes.Add(r.Link.Radio.ModeText); return false; }, 4000);
            Check(seen.Count >= 4, "the channels the scan goes through are reported as they go by: " + string.Join(",", seen.OrderBy(c => c)));
            Check(modes.Contains("FMW") && modes.Contains("FMN") && modes.Contains("DMR"), "wide, narrow and DMR ones: " + string.Join(",", modes.OrderBy(c => c)));
            Equal(0, r.Statuses.Count, "the status line does not change while they go by");
            Check(!details.Skip(detailsBefore).Any(d => d.StartsWith("Radio: INFO", StringComparison.Ordinal)), "and they are not written into Details, four a second");
            Check(details.Skip(detailsBefore).Count(d => d == "The radio is scanning.") == 1, "Details says once that the radio is scanning");

            // A signal on the repeater: the scan stops there, and by the time
            // the program hears that it has stopped it knows on which channel.
            bool knewChannel = false;
            r.Link.MeterChanged += m => { if (m.ScanStopped) { knewChannel = r.Link.Radio.Channel == 3; } };
            r.Sim.Set("signal=3");
            Check(r.RunUntil(() => now().ScanStopped, 1000), "the scan stops on the channel with a signal: " + now().Text);
            Check(knewChannel && r.Link.Radio.ChannelName == "W7MOT Rptr" && r.Link.Radio.ModeText == "FMN", "and the channel was known the moment the stop was: " + r.Link.Radio.Text);
            Equal("Connected: " + me + ", scanning.", r.Link.StatusLine, "stopped on a channel is still scanning");
            Check(details.Contains("The radio's scan has stopped on a channel: W7MOT Rptr, 147.180 MHz FMN."), "Details says where it stopped");

            // Nuisance: that channel leaves the scan, and the scan goes on
            // though the signal is still there.
            Check(r.Link.Scan(Connection.ScanNuisance) && answered(2) && scans[1] == "nuisance ok", "Nuisance is obeyed: " + all());
            Check(r.RunUntil(() => now().Scan == 1 && r.Link.Radio.Channel != 3, 500), "the scan moves on: " + now().Text + " on channel " + r.Link.Radio.Channel);
            seen.Clear();
            r.RunUntil(() => { seen.Add(r.Link.Radio.Channel); return now().Scan != 1; }, 4000);
            Check(now().Scan == 1 && !seen.Contains(3) && seen.Count >= 3, "and passes the nuisance channel by from then on: " + string.Join(",", seen.OrderBy(c => c)));

            // Continue: the scan goes on, and the channel stays in it.
            r.Sim.Set("signal=2");
            Check(r.RunUntil(() => now().ScanStopped && r.Link.Radio.Channel == 2, 1000), "it stops on another channel: " + r.Link.Radio.Text);
            Check(r.Link.Scan(Connection.ScanContinue) && answered(3) && scans[2] == "continue ok", "Continue is obeyed: " + all());
            Check(r.RunUntil(() => now().Scan == 1 && r.Link.Radio.Channel != 2, 500), "the scan goes on from there");
            Check(r.RunUntil(() => now().ScanStopped && r.Link.Radio.Channel == 2, 2000), "and stops there again the next time round: the channel is still in the scan");

            // A packet of ours while it scans: the radio will not send it.
            r.Finished.Clear();
            r.Link.Send(Ax25Frame.Build(r.Link.Radio.Address, Aprs.ToCall, "", ">while scanning"));
            Check(r.RunUntil(() => r.Finished.Count == 1, 3000) && r.Finished[0].Value == "scanning", "a packet from the PC is refused while the radio scans: " + (r.Finished.Count > 0 ? r.Finished[0].Value : "no answer"));

            // Stop: the radio stays where it is, and the status line says where.
            Check(r.Link.Scan(Connection.ScanStop) && answered(4) && scans[3] == "stop ok", "Stop is obeyed: " + all());
            Check(r.RunUntil(() => !now().Scanning, 500), "the radio says it scans no more: " + now().Text);
            Equal("Connected: " + me + " on Simplex 52, 146.520 MHz.", r.Link.StatusLine, "and the status line says where it stayed");
            Check(details.Contains("The radio's scan has ended: Simplex 52, 146.520 MHz FMW."), "as does Details");
            r.Sim.Set("signal=0");

            // What the radio refuses, in its own words.
            scans.Clear();
            r.Link.Scan(Connection.ScanNuisance);
            Check(answered(1) && scans[0] == "nuisance not scanning", "Nuisance with no scan running: " + all());
            r.Link.Scan(Connection.ScanStart);
            r.Link.Scan(Connection.ScanContinue);
            Check(answered(3) && scans[1] == "start ok" && scans[2] == "continue not stopped", "Continue while the scan moves: " + all());
            r.Link.Scan(Connection.ScanStop);
            Check(answered(4) && scans[3] == "stop ok" && r.RunUntil(() => !now().Scanning, 500), "stopped again");
            r.Sim.Set("menu=1");
            r.Link.Scan(Connection.ScanStart);
            Check(answered(5) && scans[4] == "start menu open" && !now().Scanning, "no scan with a menu open on the radio: " + all());
            r.Sim.Set("menu=0");
            r.Sim.Set("vfo=1");
            r.Link.Scan(Connection.ScanStart);
            Check(answered(6) && scans[5] == "start VFO mode", "nor in VFO mode: " + all());
            Check(details.Contains("The radio refused SCAN start: VFO mode."), "Details has the refusal");

            // One of the VFO's own scans, started at the radio: shown, and
            // the PC can stop it.
            r.Sim.Set("vfoscan=1");
            Check(r.RunUntil(() => now().Scan == 1, 500), "a scan in VFO mode shows as a scan");
            r.Link.Scan(Connection.ScanStop);
            Check(answered(7) && scans[6] == "stop ok" && r.RunUntil(() => !now().Scanning, 500), "and is stopped from the PC: " + all());
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => r.Link.Radio.Channel == 1 && !r.Link.Radio.IsVfo, 5000), "back on the APRS channel");

            // A scan started with the radio's own key shows on the PC, and a
            // change of channel from the PC ends it.
            r.Sim.Set("scankey=1");
            Check(r.RunUntil(() => now().Scan == 1, 500), "a scan started at the radio shows within half a second");
            Equal("Connected: " + me + ", scanning.", r.Link.StatusLine, "in the status line too");
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => !now().Scanning && r.Link.Radio.Channel == 1, 3000), "picking a channel ends the scan");
            Check(r.RunUntil(() => r.Link.StatusLine == home, 1000), "and the status line is as it was before: " + r.Link.StatusLine);

            // Scan pressed while a packet of ours waits for a busy channel:
            // the packet goes first, as with a change of channel.
            scans.Clear();
            r.Finished.Clear();
            r.Sim.Set("busy=1");
            r.Link.Send(Ax25Frame.Build(r.Link.Radio.Address, Aprs.ToCall, "", ">before the scan"));
            r.Run(200);
            r.Link.Scan(Connection.ScanStart);
            r.Run(2000);
            Check(scans.Count == 0 && !now().Scanning, "the scan waits while a packet of ours waits");
            r.Sim.Set("busy=0");
            Check(answered(1) && r.RunUntil(() => now().Scanning, 12000), "then it starts");
            Check(r.Finished.Count == 1 && r.Finished[0].Value == "ok" && scans[0] == "start ok", "the packet went, then the scan began: " + (r.Finished.Count > 0 ? r.Finished[0].Value : "no answer") + ", " + all());

            // The cable out with a request on its way: it is answered, and
            // there is no scan of a radio that is not there.
            string port = r.Link.PortName;
            scans.Clear();
            r.Link.Scan(Connection.ScanStop);
            r.World.SetPresent(port, false);
            r.Run(100);
            Check(scans.Count == 1 && scans[0] == "stop link lost", "a request the link was lost under is said to have failed: " + all());
            Check(r.Link.State == LinkPhase.Looking && now() == null, "and with the link lost nothing says the radio scans");
            r.World.SetPresent(port, true);
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && now() != null, 5000), "connected again");
            Check(now().Scanning && r.Link.StatusLine == "Connected: " + me + ", scanning.", "the radio scanned on all the while, and the program says so at once: " + r.Link.StatusLine);
            r.Link.Scan(Connection.ScanStop);
            Check(answered(2) && scans[1] == "stop ok" && r.RunUntil(() => !now().Scanning, 500), "stopped from the PC");
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => r.Link.StatusLine == home, 5000), "and home on the APRS channel: " + r.Link.StatusLine);
        }

        // The mode, the power and the squelch of the radio's channel, and its
        // VFO tuned by hand, from the PC.
        private static void SettingsConversation(SimRig r)
        {
            var sets = new List<string>();
            r.Link.SetFinished += (what, value, result) => sets.Add(what + " " + value + " " + result);
            Func<int, bool> answered = n => r.RunUntil(() => sets.Count == n, 3000);
            Func<string> all = () => string.Join(", ", sets);
            Func<RadioStatus> radio = () => r.Link.Radio;

            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && radio() != null && r.Link.Meter != null && radio().Channel == 1, 30000), "connected for the settings tests");
            string me = radio().CallWithSsid;
            string home = "Connected: " + me + " on APRS, 144.390 MHz.";
            Check(radio().KnowsSettings && radio().Squelch == 10, "the firmware says it sets its channel for the PC, and what its squelch is: " + radio().Text);

            // The mode: round FM, FMN and DMR as a click on the display goes.
            Check(r.Link.Mode(RadioSettings.NextMode(radio().ModeText)) && answered(1) && sets[0] == "MODE FMN ok", "FM to FMN: " + all());
            Check(r.RunUntil(() => radio().ModeText == "FMN", 500), "and INFO says so at once: " + radio().Text);
            Check(r.Link.Mode(RadioSettings.NextMode(radio().ModeText)) && answered(2) && sets[1] == "MODE DMR ok", "FMN to DMR: " + all());
            Check(r.RunUntil(() => radio().ModeText == "DMR" && !radio().HasSquelch, 500), "INFO says DMR, and no squelch: " + radio().Text);
            Equal(Connection.OnDmrText, r.Link.StatusLine, "the status line says APRS needs an FM channel");
            Check(r.Link.Mode(RadioSettings.NextMode(radio().ModeText)) && answered(3) && sets[2] == "MODE FMW ok", "DMR to FM: " + all());
            Check(r.RunUntil(() => radio().ModeText == "FMW" && radio().Squelch == 10, 500), "INFO says FM, and the squelch again: " + radio().Text);
            Check(radio().Channel == 1 && radio().ChannelName == "APRS", "the radio is on the same channel all the while");
            Check(details.Contains("The radio did as asked: MODE DMR."), "Details has what was asked");
            Check(!r.Link.Mode("AM") && !r.Link.Mode("fm") && !r.Link.Mode(null), "what is not a mode is not sent");

            // The power: the radio's next setting, round them all.
            sets.Clear();
            var seen = new List<int>();
            for (int i = 0; i < 9; i++)
            {
                int next = RadioSettings.NextPower(r.Link.Meter.PowerMilliwatts);
                Check(r.Link.Power(next), "power " + next + " is asked for");
                r.RunUntil(() => r.Link.Meter.PowerMilliwatts == next, 1000);
                seen.Add(r.Link.Meter.PowerMilliwatts);
            }
            Check(seen.SequenceEqual(new[] { 40000, 100, 250, 500, 750, 1000, 5000, 10000, 25000 }), "nine clicks from 25 W go round every setting, and STAT says each: " + string.Join(",", seen));
            Check(sets.Count == 9 && sets.All(x => x.EndsWith(" ok", StringComparison.Ordinal)), "each was answered: " + all());
            Check(!r.Link.Power(15000) && !r.Link.Power(0), "a power the radio has no setting for is not sent");

            // The squelch. A slider dragged across: only where it stopped is
            // wanted, and the radio ends there.
            sets.Clear();
            for (int sq = 11; sq <= 18; sq++)
            {
                r.Link.Squelch(sq);
            }
            Check(r.RunUntil(() => radio().Squelch == 18, 3000), "the squelch ends where the slider stopped: " + radio().Text);
            r.Run(1000);
            Check(sets.Count <= 2 && sets[sets.Count - 1] == "SQUELCH 18 ok", "the steps on the way gave way to the last: " + all());
            // There and back while the first is on its way: the radio ends where the slider did.
            sets.Clear();
            r.Link.Squelch(5);
            r.Run(150);
            r.Link.Squelch(6);
            r.Link.Squelch(5);
            r.Run(1500);
            Check(radio().Squelch == 5, "5, 6 and back to 5: the radio ends on 5: " + radio().Text + " / " + all());
            Check(!r.Link.Squelch(0) && !r.Link.Squelch(22), "a squelch outside the radio's range is not sent");
            // Changed with the radio's own keys.
            r.Sim.Set("squelch=3");
            Check(r.RunUntil(() => radio().Squelch == 3, 3000), "a squelch changed at the radio shows: " + radio().Text);

            // The VFO, tuned by hand.
            sets.Clear();
            long hz;
            Check(RadioSettings.TryParseFrequency("449.545mhz", out hz) && r.Link.Tune(hz, "FMN", 12), "449.545 MHz is asked for");
            Check(answered(1) && sets[0] == "TUNE 449545000 ok", "the radio tunes: " + all());
            Check(r.RunUntil(() => radio().IsVfo && radio().FrequencyHz == 449545000 && radio().ModeText == "FMN" && radio().Squelch == 12, 500), "and INFO says where, how and with what squelch: " + radio().Text);
            Equal("Connected: " + me + " on VFO A, 449.545 MHz.", r.Link.StatusLine, "and so does the status line");
            Check(details.Contains("The radio did as asked: TUNE freq=449545000 mode=FMN sq=12."), "Details has the request as it went");
            r.Link.Tune(446500000, "DMR", 12);
            Check(answered(2) && sets[1] == "TUNE 446500000 ok" && r.RunUntil(() => radio().ModeText == "DMR" && radio().FrequencyHz == 446500000, 500), "a DMR frequency: " + all());
            Check(details.Contains("The radio did as asked: TUNE freq=446500000 mode=DMR."), "no squelch is sent for DMR");
            r.Link.Tune(300000000, "FM", 0);
            Check(answered(3) && sets[2] == "TUNE 300000000 out of band" && radio().FrequencyHz == 446500000, "a frequency the radio cannot tune is refused in its own words: " + all());
            Check(details.Contains("The radio refused TUNE freq=300000000 mode=FM: out of band."), "Details has the refusal");
            Check(!r.Link.Tune(0, "FM", 0) && !r.Link.Tune(146520000, "AM", 0) && !r.Link.Tune(3000000000L, "FM", 0) && !r.Link.Tune(146520000, "FM", 30), "what is not a frequency, a mode or a squelch is not sent");
            // Channel up from VFO mode: the zone's first channel.
            RadioChannel first = RadioChannel.Parse("CHANNEL zone=0 n=1 ch=1 rx=144390000 tx=144390000 mode=FM bw=25 aprs=1 rxonly=0 name=APRS");
            RadioChannel up = RadioChannel.Neighbour(new List<RadioChannel> { first }, radio().Channel, true);
            r.Link.Select(up.Zone, up.Number);
            Check(r.RunUntil(() => radio().Channel == 1 && !radio().IsVfo && radio().Squelch == 10, 3000), "back on the APRS channel, with its own squelch: " + radio().Text);

            // What the radio refuses, in its own words.
            sets.Clear();
            r.Sim.Set("menu=1");
            r.Link.Mode("DMR");
            r.Link.Power(5000);
            r.Link.Squelch(5);
            r.Link.Tune(146520000, "FM", 0);
            Check(answered(4) && sets.SequenceEqual(new[] { "MODE DMR menu open", "POWER 5000 menu open", "SQUELCH 5 menu open", "TUNE 146520000 menu open" }), "with a menu open on the radio: " + all());
            r.Sim.Set("menu=0");
            r.Sim.Set("monitor=1");
            r.Link.Squelch(5);
            Check(answered(5) && sets[4] == "SQUELCH 5 monitoring", "with the radio's monitor button held: " + all());
            r.Sim.Set("monitor=0");
            r.Sim.Set("typing=1");
            r.Link.Mode("FMN");
            Check(answered(6) && sets[5] == "MODE FMN typing", "with digits half typed on the radio: " + all());
            r.Sim.Set("typing=0");
            r.Sim.Set("nodmr=1");
            r.Link.Mode("DMR");
            Check(answered(7) && sets[6] == "MODE DMR no DMR", "on a radio flashed for FM only: " + all());
            r.Sim.Set("nodmr=0");
            sets.RemoveRange(5, 2);
            r.Link.Scan(Connection.ScanStart);
            Check(r.RunUntil(() => r.Link.Meter.Scanning, 3000), "the radio scans");
            r.Link.Mode("DMR");
            Check(answered(6) && sets[5] == "MODE DMR scanning", "while the radio scans: " + all());
            r.Link.Scan(Connection.ScanStop);
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => !r.Link.Meter.Scanning && radio().Channel == 1, 5000), "the scan is stopped, and the radio is on the APRS channel");
            r.Link.Mode("DMR");
            answered(7);
            r.Link.Squelch(5);
            Check(answered(8) && sets[7] == "SQUELCH 5 DMR", "the squelch on a DMR channel: " + all());
            r.Link.Mode("FM");
            Check(answered(9) && sets[8] == "MODE FMW ok" && r.RunUntil(() => radio().ModeText == "FMW", 500), "and FM again");

            // A packet of ours waiting for a busy channel goes first, in the
            // mode it was written for. What is asked after the mode keeps its
            // place behind it: a squelch asked for after a change of channel
            // is meant for the new channel.
            sets.Clear();
            r.Finished.Clear();
            r.Sim.Set("busy=1");
            r.Link.Send(Ax25Frame.Build(radio().Address, Aprs.ToCall, "", ">before the mode"));
            r.Run(200);
            r.Link.Mode("DMR");
            r.Link.Power(10000);
            r.Run(2000);
            Check(sets.Count == 0 && radio().ModeText == "FMW" && r.Link.Meter.PowerMilliwatts == 25000, "the mode waits while a packet of ours waits, and the power behind it: " + all());
            r.Sim.Set("busy=0");
            Check(answered(2) && sets[0] == "MODE DMR ok" && sets[1] == "POWER 10000 ok", "then both are done, in the order they were asked: " + all());
            Check(r.Finished.Count == 1 && r.Finished[0].Value == "ok", "and the packet went first: " + (r.Finished.Count > 0 ? r.Finished[0].Value : "no answer"));
            // The power alone does not wait for a packet.
            r.Link.Mode("FM");
            answered(3);

            // Channel down, down, up while a packet of ours holds them back:
            // the third is not a copy of the first, and the radio ends where
            // the last one said. The same channel asked twice running goes to
            // the radio once, and each asking is answered.
            Func<string, int> written = words =>
            {
                string all = System.Text.Encoding.Latin1.GetString(r.Sim.ToRadio.ToArray());
                int n = 0;
                for (int at = all.IndexOf(words, StringComparison.Ordinal); at >= 0; at = all.IndexOf(words, at + 1, StringComparison.Ordinal))
                {
                    n++;
                }
                return n;
            };
            int threesBefore = written("SELECT zone=0 ch=3");
            int twosBefore = written("SELECT zone=0 ch=2");
            var selects = new List<string>();
            Action<int, int, string> onSelect = (zone, channel, result) => selects.Add(channel + " " + result);
            r.Link.SelectFinished += onSelect;
            r.Finished.Clear();
            r.Sim.Set("busy=1");
            r.Link.Send(Ax25Frame.Build(radio().Address, Aprs.ToCall, "", ">before the channel"));
            r.Run(200);
            r.Link.Select(0, 2);
            r.Link.Select(0, 3);
            r.Link.Select(0, 3);
            r.Link.Select(0, 2);
            r.Run(1000);
            Check(selects.Count == 0 && radio().Channel == 1, "changes of channel wait for a packet of ours: " + string.Join(", ", selects));
            r.Sim.Set("busy=0");
            Check(r.RunUntil(() => selects.Count == 4, 10000) && string.Join(", ", selects) == "2 ok, 3 ok, 3 ok, 2 ok", "channel 2, 3 and 2 again are three changes, and each of the four askings is answered: " + string.Join(", ", selects));
            Equal(1, written("SELECT zone=0 ch=3") - threesBefore, "channel 3, asked twice running, went to the radio once");
            Equal(2, written("SELECT zone=0 ch=2") - twosBefore, "channel 2, asked before it and after it, went twice");
            Check(r.RunUntil(() => radio().Channel == 2, 1000), "and the radio ends on the one asked last: " + radio().Text);
            r.Link.SelectFinished -= onSelect;
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => radio().Channel == 1, 3000), "back on the APRS channel");
            r.Finished.Clear();
            r.Finished.Clear();
            r.Sim.Set("busy=1");
            r.Link.Send(Ax25Frame.Build(radio().Address, Aprs.ToCall, "", ">before the power"));
            r.Run(200);
            r.Link.Power(5000);
            Check(answered(4) && sets[3] == "POWER 5000 ok" && r.Finished.Count == 0, "the power is set while a packet of ours still waits: " + all());
            r.Sim.Set("busy=0");
            Check(r.RunUntil(() => r.Finished.Count == 1, 10000) && r.Finished[0].Value == "ok", "and the packet goes when the channel is free");
            sets.Clear();
            r.Link.Power(25000);
            Check(answered(1) && r.RunUntil(() => radio().ModeText == "FMW" && r.Link.Meter.PowerMilliwatts == 25000, 1000), "FM and 25 W again");

            // The radio does not answer: asked again, and three times is as good as once.
            sets.Clear();
            r.World.RadioMute = true;
            r.Link.Mode("FMN");
            r.Run(1000);
            r.World.RadioMute = false;
            Check(answered(1) && sets[0] == "MODE FMN ok" && r.RunUntil(() => radio().ModeText == "FMN", 500), "a request that went unanswered is asked again: " + all());
            r.Link.Mode("FM");
            answered(2);

            // The cable out with a request on its way.
            string port = r.Link.PortName;
            sets.Clear();
            r.Link.Power(5000);
            r.World.SetPresent(port, false);
            r.Run(100);
            Check(sets.Count == 1 && sets[0] == "POWER 5000 link lost", "a request the link was lost under is said to have failed: " + all());
            r.World.SetPresent(port, true);
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Link.Meter != null, 5000), "connected again");
            r.Link.Power(25000);
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => r.Link.StatusLine == home && r.Link.Meter.PowerMilliwatts == 25000 && radio().ModeText == "FMW", 5000), "and home on the APRS channel, FM, 25 W: " + r.Link.StatusLine);
        }

        private static void MessageConversation(SimRig r)
        {
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Messages.Me != null, 30000), "connected for the message tests");
            Equal("KK7TST", r.Messages.Me?.ToString(), "messages are from the radio's callsign");
            r.Sim.OnAir.Clear();
            r.Arrived.Clear();

            // A message from the PC, on the air as an APRS message, then delivered.
            string problem;
            ChatMessage m = r.Messages.Send("W7ABC-9", "Hello from the companion", out problem);
            Check(m != null, "the message is taken: " + problem);
            Check(r.RunUntil(() => m.State == MessageState.Sent, 10000), "it goes on the air");
            Ax25Frame onAir = (r.Sim.OnAir.Count > 0) ? Ax25Frame.Decode(r.Sim.OnAir[r.Sim.OnAir.Count - 1]) : null;
            Equal("KK7TST>APOG77,WIDE1-1,WIDE2-1::W7ABC-9  :Hello from the companion{" + m.Id, onAir?.ToString(), "as a receiver hears it");
            r.Sim.Air("W7ABC-9>APRS,WIDE1-1::KK7TST   :ack" + m.Id);
            Check(r.RunUntil(() => m.State == MessageState.Delivered, 3000), "delivered when the acknowledgement is heard");

            // A message for this station: acknowledged on the air, every copy; shown once.
            r.Sim.OnAir.Clear();
            r.Sim.Air("W7ABC-9>APRS,WIDE1-1::KK7TST   :Are you there?{42");
            Check(r.RunUntil(() => r.Arrived.Count == 1 && r.Sim.OnAir.Count == 1, 10000), "it arrives, and the radio sends the acknowledgement");
            Equal("KK7TST>APOG77,WIDE1-1,WIDE2-1::W7ABC-9  :ack42", r.Sim.OnAir.Count > 0 ? Ax25Frame.Decode(r.Sim.OnAir[0])?.ToString() : "", "the acknowledgement on the air");
            r.Sim.Air("W7ABC-9>APRS,W7MOT-3::KK7TST   :Are you there?{42");
            Check(r.RunUntil(() => r.Sim.OnAir.Count == 2, 10000), "a second copy is acknowledged again");
            r.Run(3000);
            Equal(1, r.Arrived.Count, "and shown once");

            // No answer: sent again after half a minute.
            r.Sim.OnAir.Clear();
            ChatMessage unanswered = r.Messages.Send("N0CALL", "anyone?", out problem);
            Check(r.RunUntil(() => unanswered.Tries == 2, 45000), "sent again when no acknowledgement comes: " + unanswered.StateText);
            Equal(2, r.Sim.OnAir.Count, "twice on the air");

            // Stopped: the third time, due a minute after the second, never comes.
            Check(r.Messages.Stop(unanswered), "the unanswered message is stopped");
            Equal("Not delivered: stopped after 2 tries", unanswered.StateText, "and says so");
            r.Run(70000);
            Equal(2, r.Sim.OnAir.Count, "the radio does not send it a third time");

            // Two messages at once: the second waits its turn while the radio
            // sends the first. Stopped there, it is taken back and never sent.
            r.Sim.OnAir.Clear();
            r.Finished.Clear();
            ChatMessage one = r.Messages.Send("N0CALL", "one", out problem);
            ChatMessage two = r.Messages.Send("N0CALL", "two", out problem);
            Ax25Frame twoCopy = two.InFlightForTest();
            Equal(2, r.Link.Waiting, "two frames wait for the radio");
            Check(r.Messages.Stop(two), "the second is stopped");
            Check(r.Finished.Count == 1 && ReferenceEquals(r.Finished[0].Key, twoCopy) && r.Finished[0].Value == "withdrawn", "its frame is taken back from the queue");
            Equal(1, r.Link.Waiting, "one frame left for the radio");
            Check(r.RunUntil(() => one.State == MessageState.Sent, 10000), "the first goes on the air");
            r.Run(5000);
            Check(r.Sim.OnAir.Count == 1 && Ax25Frame.Decode(r.Sim.OnAir[0]).InfoText.Contains(":one{"), "and nothing else does");
            Check(two.Tries == 0 && two.StateText == "Not delivered: stopped before it was sent", "the second says it never went: " + two.StateText);
            Check(details.Any(d => d.StartsWith("Taken back before it was sent: ", StringComparison.Ordinal)), "Details says a frame was taken back");
            Check(!r.Link.Withdraw(twoCopy) && !r.Link.Withdraw(null), "a frame that is not waiting cannot be taken back");

            // The conversation deleted with a message still going out: silence.
            r.Sim.OnAir.Clear();
            Check(one.GoingOut, "the first is still to be sent again");
            Equal(3, r.Messages.Remove("N0CALL"), "the conversation with its three messages is removed");
            r.Run(70000);
            Equal(0, r.Sim.OnAir.Count, "nothing more goes on the air for it");
        }
    }

    public static partial class Program
    {
        // The radio's lights, signal meter and power setting, against the firmware.
        private static void MeterConversation(SimRig r)
        {
            Func<RadioMeter> now = () => r.Link.Meter;
            string port = r.Link.PortName;

            r.Sim.Set("busy=0");
            r.Sim.Set("rssi=-121");
            r.Sim.Set("power=25000");
            r.Run(3000);
            Check(r.Link.State == LinkPhase.Connected && r.Link.Radio != null && r.Link.Radio.KnowsMeter, "the firmware says it reports its lights and meter: " + r.Link.Radio?.Text);
            Check(now() != null && !now().Receiving && !now().Transmitting && now().Dbm == -121 && now().PowerMilliwatts == 25000, "at rest: " + now()?.Text);

            // Nothing changes: the radio says so once a second, the program passes on nothing.
            r.Meters.Clear();
            r.Run(5000);
            Equal(0, r.Meters.Count, "no change is reported while nothing changes");

            // A signal: the squelch opens.
            r.Sim.Set("rssi=-87");
            r.Sim.Set("busy=1");
            Check(r.RunUntil(() => now().Receiving && now().Dbm == -87, 300), "the green light and the signal's strength within 300 ms: " + now().Text);
            r.Sim.Set("rssi=-60");
            Check(r.RunUntil(() => now().Dbm == -60, 300), "the meter follows a stronger signal: " + now().Text);
            Equal("S9+30", RadioMeter.SText(now().Dbm), "on the radio's scale");
            r.Sim.Set("busy=0");
            r.Sim.Set("rssi=-121");
            Check(r.RunUntil(() => !now().Receiving && now().Dbm == -121, 600), "and both back when the signal has gone: " + now().Text);

            // The microphone's button, at another power.
            r.Sim.Set("power=5000");
            Check(r.RunUntil(() => now().PowerMilliwatts == 5000, 300), "the power the radio was turned down to: " + now().Text);
            r.Sim.Set("ptt=1");
            Check(r.RunUntil(() => now().Transmitting, 300), "the red light within 300 ms of the button: " + now().Text);
            Equal("5 W", now().PowerText, "with the power it is sending at");
            r.Run(3000);
            Check(now().Transmitting, "still red three seconds into the over");
            r.Sim.Set("ptt=0");
            Check(r.RunUntil(() => !now().Transmitting, 300), "and off when it is let go: " + now().Text);
            r.Sim.Set("power=25000");
            r.Run(500);

            // A packet handed over by the program: red while it goes out, not after.
            r.Meters.Clear();
            r.Finished.Clear();
            r.Sim.OnAir.Clear();
            Ax25Frame frame = Ax25Frame.Build(r.Link.Radio.Address, Aprs.ToCall, "WIDE1-1", Aprs.BuildMessage("W7ABC-9", "with the red light on", "M1"));
            Check(r.Link.Send(frame), "a packet to send");
            bool redBeforeAnswer = false;
            Check(r.RunUntil(() => { redBeforeAnswer |= (r.Finished.Count == 0 && now().Transmitting); return r.Finished.Count == 1; }, 10000), "the radio answers for it");
            Check(r.Finished.Count == 1 && r.Finished[0].Value == "ok" && r.Sim.OnAir.Count == 1, "it went on the air");
            Check(redBeforeAnswer, "the red light was on while it went");
            Check(r.Meters.Count(m => m.Transmitting) == 1, "said once: " + r.Meters.Count(m => m.Transmitting));
            Check(r.RunUntil(() => !now().Transmitting, 500), "and off when it had gone: " + now().Text);
            Check(now().PowerMilliwatts == 25000, "the power it went out at: " + now().PowerText);

            Check(!details.Any(d => d.Contains("STAT rx=")), "the lights are not written into Details, ten times a second");

            // The cable out: no lights of a radio that is not there.
            r.World.SetPresent(port, false);
            r.Run(100);
            Check(r.Link.State == LinkPhase.Looking && now() == null, "with the link lost there is no meter");
            r.Sim.Set("rssi=-77");
            r.World.SetPresent(port, true);
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "connected again");
            Check(r.RunUntil(() => now() != null, 200), "and the lights are reported again at once, though the radio's session never ended");
            Check(now() != null && now().Dbm == -77, "as they stand now, not as they stood before the cable was pulled: " + ((now() != null) ? now().Text : "nothing"));
            r.Sim.Set("rssi=-121");

            // The program closes: it says BYE, and the radio falls silent at once
            // instead of going on for the 35 seconds a HELLO lasts.
            r.Link.Close();
            r.Sim.Set("reading=1"); // somebody else opens the port: the CPS
            r.Sim.Run(200);         // one transfer may still have been in the cable
            r.Sim.FromRadio.Clear();
            r.Sim.Set("busy=1");
            r.Sim.Run(500);
            r.Sim.Set("busy=0");
            r.Sim.Air("W7ABC-9>APRS:>after the program closed");
            r.Sim.Run(3000);
            Equal(0, r.Sim.FromRadio.Count, "bytes the radio sends after the program has closed");
        }
    }

    // A test's look at what the radio is busy with for a message.
    internal static class ChatMessageTestExtensions
    {
        public static Ax25Frame InFlightForTest(this ChatMessage m)
        {
            return m.InFlight;
        }
    }
}
