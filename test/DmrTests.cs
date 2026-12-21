// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Who is talking on DMR (docs/DMR-whos-talking.md): the radio's CALL and
// myid, the calls and dmr.log, RadioID.net's names list, a recording's
// caller; and against the firmware (radiosim), a call heard from end to end.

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
        private static void DmrChecks()
        {
            DmrParseChecks();
            string dir = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                DmrTrackerChecks(dir);
                DmrIdsChecks(dir);
                DmrNamingChecks();
                DmrRecordingChecks(dir);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static void DmrParseChecks()
        {
            DmrTalker t;
            Check(DmrTalker.TryParse("CALL id=3104123 tg=3104 ts=1 name=W7ABC Kevin", out t) && t != null, "a CALL with a name is understood");
            Check(t != null && t.Id == 3104123 && t.To == 3104 && !t.Private && t.Slot == 1 && t.Name == "W7ABC Kevin", "its caller, talk group, slot and name (with its space)");
            Check(DmrTalker.TryParse("CALL id=3104123 pc=3104555 ts=2", out t) && t != null && t.Private && t.To == 3104555 && t.Slot == 2 && t.Name == "", "a private call, with no name");
            Check(DmrTalker.TryParse("CALL end", out t) && t == null, "CALL end: nobody");
            Check(!DmrTalker.TryParse("CALL id=0 tg=3104 ts=1", out t), "no ID: not a call");
            Check(!DmrTalker.TryParse("CALL id=3104123 ts=1", out t), "no talk group: not a call");
            Check(!DmrTalker.TryParse("CALL id=16777216 tg=3104 ts=1", out t), "an ID over 24 bits: not a call");
            Check(DmrTalker.TryParse("CALL id=3104123 tg=3104 ts=7", out t) && t.Slot == 0, "a slot that is no slot is not known");
            Check(!DmrTalker.TryParse("CALLS id=1 tg=1", out t) && !DmrTalker.TryParse("INFO v=14", out t), "other lines are not CALL");

            Check(DmrTalker.Make(1, 2, false, 1, "A").SameCall(DmrTalker.Make(1, 2, false, 1, "B")), "a name arriving does not make another call");
            Check(!DmrTalker.Make(1, 2, false, 1, "A").SameCall(DmrTalker.Make(1, 2, false, 2, "A")), "the other slot does");

            RadioStatus s = RadioStatus.Parse("INFO v=14 fw=1.9 call=KK7TST ssid=9 path=WIDE1-1 freq=442800000 mode=DMR heard=0 good=0 lost=0 zone=0 ch=1 sq=10 cc=1 myid=3104555 au=0 name=BM Phoenix");
            Check(s != null && s.KnowsCalls && s.MyDmrId == 3104555 && s.ChannelName == "BM Phoenix", "INFO v=14 on DMR: CALLs known, and the radio's own ID: " + s?.Text);
            s = RadioStatus.Parse("INFO v=14 fw=1.9 call=KK7TST ssid=9 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0 zone=0 ch=1 sq=10 au=0 name=APRS");
            Check(s != null && s.KnowsCalls && s.MyDmrId == 0, "on FM no ID");
            s = RadioStatus.Parse("INFO v=13 fw=1.8 call=KK7TST ssid=9 path=WIDE1-1 freq=442800000 mode=DMR heard=0 good=0 lost=0 zone=0 ch=1 sq=10 cc=1 au=0 name=BM Phoenix");
            Check(s != null && !s.KnowsCalls && s.MyDmrId == 0, "version 13 does not say who is talking");
            Equal("KD7YCX Edition v1.9 or later", Connection.FirmwareForCalls, "the firmware the DMR page asks for");
            s = RadioStatus.Parse("INFO v=26 fw=1.9 call=KD7YCX ssid=0 path=WIDE1-1 freq=144390000 mode=FM tot=180 dmrid=3186234 zone=0 ch=1 name=APRS");
            Check(s != null && s.KnowsOwnIds && s.DmrId == 3186234 && s.MyDmrId == 0, "version 26 says the DMR ID on FM too");
            string wrong;
            Equal("KD7YCX", RadioStatus.CleanCallsign(" kd7ycx ", out wrong), "a callsign as typed");
            Check(RadioStatus.CleanCallsign("KD7YCX-9", out wrong) == null && wrong.Contains("SSID"), "with an SSID: " + wrong);
            Check(RadioStatus.CleanCallsign("PHOENIX", out wrong) == null && RadioStatus.CleanCallsign("HELLO", out wrong) == null, "words are no callsign");
            Check(RadioStatus.CleanDmrId("3186234", out wrong) == 3186234 && RadioStatus.CleanDmrId("318623401", out wrong) == 0 && RadioStatus.CleanDmrId("KD7YCX", out wrong) == 0, "a DMR ID as typed");
        }

        private static RadioStatus DmrRadio(string channel, long hz, int ch)
        {
            return RadioStatus.Parse("INFO v=14 fw=1.9 call=KK7TST ssid=9 path=WIDE1-1 freq=" + hz.ToString(CultureInfo.InvariantCulture) +
                                     " mode=DMR heard=0 good=0 lost=0 zone=0 ch=" + ch.ToString(CultureInfo.InvariantCulture) + " sq=10 cc=1 myid=3104555 au=0 name=" + channel);
        }

        private static void DmrTrackerChecks(string dir)
        {
            var clock = new ManualClock { NowMs = 100000 };
            var tracker = new DmrCallTracker(dir, clock);
            var began = new List<DmrCall>();
            var changed = new List<DmrCall>();
            var ended = new List<DmrCall>();
            tracker.Began += began.Add;
            tracker.Changed += changed.Add;
            tracker.Ended += ended.Add;
            RadioStatus phoenix = DmrRadio("BM Phoenix", 442800000, 1);
            RadioMeter quiet = RadioMeter.Parse("STAT rx=0 tx=0 s=-121 pw=25000");
            RadioMeter strong = RadioMeter.Parse("STAT rx=1 tx=0 s=-73 pw=25000");
            RadioMeter weaker = RadioMeter.Parse("STAT rx=1 tx=0 s=-90 pw=25000");
            RadioMeter sending = RadioMeter.Parse("STAT rx=0 tx=1 s=-121 pw=25000");
            Check(quiet != null && strong != null && strong.Receiving && strong.Dbm == -73 && sending != null && sending.Transmitting, "the meters for these checks");

            // A call, its name a second in, its signal, and its end.
            DmrTalker kevin = DmrTalker.Make(3104123, 3104, false, 1, "");
            tracker.OnCall(kevin, phoenix, strong);
            Check(began.Count == 1 && tracker.Current != null && tracker.Current.Going, "a CALL begins a call");
            DmrCall c = tracker.Current;
            Check(c.Id == 3104123 && c.To == 3104 && !c.Private && c.Slot == 1 && c.ColourCode == 1 && c.FrequencyHz == 442800000 && c.Channel == "BM Phoenix" && c.Dbm == -73,
                  "with where the radio is and the signal: " + c.Id + " " + c.Channel + " cc" + c.ColourCode + " " + c.Dbm);
            clock.NowMs += 1000;
            tracker.OnCall(DmrTalker.Make(3104123, 3104, false, 1, "W7ABC Kevin"), phoenix, strong);
            Check(began.Count == 1 && changed.Count == 1 && changed[0].RadioName == "W7ABC Kevin", "the name arriving changes it, and begins nothing");
            tracker.OnCall(DmrTalker.Make(3104123, 3104, false, 1, "W7ABC Kevin"), phoenix, strong);
            Equal(1, changed.Count, "the same again changes nothing");
            tracker.OnMeter(weaker);
            Equal(-73, tracker.Current.Dbm, "the strongest reading is kept");
            clock.NowMs += 5000;
            Equal(6000, tracker.Current.Ms, "its length counts while it goes");
            tracker.OnCall(null, phoenix, quiet);
            Check(ended.Count == 1 && tracker.Current == null && !ended[0].Going, "CALL end ends it");
            Equal(6000 - DmrCallTracker.CallEndLagMs, ended[0].Ms, "its length less the time CALL end comes after the voice");

            // A short one: never less than it lasted, up to a second.
            tracker.OnCall(DmrTalker.Make(3104124, 3104, false, 1, ""), phoenix, strong);
            clock.NowMs += 700;
            tracker.OnCall(null, phoenix, quiet);
            Equal(700, ended[1].Ms, "a press of 0.7 s");

            // A change of talker without a pause: two calls.
            tracker.OnCall(DmrTalker.Make(3104123, 3104, false, 1, ""), phoenix, strong);
            clock.NowMs += 3000;
            tracker.OnCall(DmrTalker.Make(3020001, 3104, false, 1, ""), phoenix, strong);
            Check(ended.Count == 3 && ended[2].Id == 3104123 && ended[2].Ms == 3000 && began.Count == 4 && tracker.Current.Id == 3020001, "another talker ends the call and begins the next");

            // The receive light off two seconds: over, whatever the radio said.
            tracker.OnMeter(quiet);
            clock.NowMs += DmrCallTracker.LightOffEndMs - 20;
            tracker.Tick();
            Equal(3, ended.Count, "not ended before two seconds of no light");
            tracker.OnMeter(strong);
            clock.NowMs += 100;
            tracker.OnMeter(quiet);
            clock.NowMs += DmrCallTracker.LightOffEndMs;
            tracker.Tick();
            Check(ended.Count == 4 && ended[3].Ms == 2080, "the light coming back starts the wait again, and its length ends with the light: " + (ended.Count > 3 ? ended[3].Ms : -1));

            // Transmitting ends it; so does another channel.
            tracker.OnCall(DmrTalker.Make(3104123, 3104, false, 2, ""), phoenix, strong);
            tracker.OnMeter(sending);
            Equal(5, ended.Count, "transmitting ends the call");
            tracker.OnCall(DmrTalker.Make(3104123, 3104, false, 2, ""), phoenix, strong);
            tracker.OnRadio(phoenix);
            Equal(5, ended.Count, "the same channel again ends nothing");
            tracker.OnRadio(DmrRadio("BM Tucson", 443550000, 2));
            Equal(6, ended.Count, "another channel ends it");

            // A private call to this radio, and one to somebody else.
            tracker.OnCall(DmrTalker.Make(3104123, 3104555, true, 1, ""), phoenix, strong);
            Check(tracker.Current.Private && tracker.Current.ForMe, "a private call to this radio's own ID is for me");
            tracker.OnCall(DmrTalker.Make(3104123, 3104999, true, 1, ""), phoenix, strong);
            Check(tracker.Current.Private && !tracker.Current.ForMe, "one to another ID is not");
            tracker.OnCall(null, phoenix, quiet);
            Equal(8, ended.Count, "eight calls ended");

            // dmr.log: what was ended, read back newest first.
            var list = new DmrCallList(dir);
            Check(list.Load() == null && list.Count == 8, "dmr.log holds the eight: " + list.Count);
            DmrCall first = list.Items.Last();
            Check(first.Id == 3104123 && first.To == 3104 && !first.Private && first.Slot == 1 && first.ColourCode == 1 && first.FrequencyHz == 442800000 &&
                  first.Dbm == -73 && first.Channel == "BM Phoenix" && first.RadioName == "W7ABC Kevin" && first.Ms == 4800,
                  "the first call read back as it was: " + first.Id + " " + first.RadioName + " " + first.Ms);
            DmrCall newest = list.Items[0];
            Check(newest.Private && !newest.ForMe && newest.To == 3104999, "newest first, a private call kept as one");
            Check(list.Items[1].Private && list.Items[1].ForMe, "a private call for me kept as one");
            Check(list.Find(first.Key) != null && list.Find("none") == null, "found by its key");
            // Where it was heard, kept since 1.18 so that the radio can be put
            // back there: the zone, the channel's number, the frequency answered on.
            Check(first.Zone == 0 && first.ChannelNumber == 1 && first.TxHz == 442800000, "its zone, channel number and transmit frequency: " + first.Zone + " " + first.ChannelNumber + " " + first.TxHz);
            DmrCall old = DmrCallList.Parse("2026-12-01T10:00:00.000Z\t1000\t3104123\ttg\t3104\t1\t1\t442800000\t-80\tBM Phoenix\t");
            Check(old != null && old.Zone == -2 && old.ChannelNumber == 0 && old.TxHz == 0 && old.Channel == "BM Phoenix", "a call kept before 1.18 is read, where it was heard known by name and frequency alone");
            DmrCall offset = DmrCallList.Parse("2026-12-01T10:00:00.000Z\t1000\t3104123\ttg\t3104\t2\t7\t447500000\t-80\tVFO A\tW7ABC Kevin\t-1\t0\t442500000");
            Check(offset != null && offset.Zone == -1 && offset.ChannelNumber == 0 && offset.TxHz == 442500000 && offset.RadioName == "W7ABC Kevin", "one heard on the VFO through a repeater");
            string problem;
            Equal(2, list.Delete(new[] { list.Items[0], list.Items[1] }, out problem), "two deleted");
            Check(problem == null, "the file written again: " + problem);
            var again = new DmrCallList(dir);
            Check(again.Load() == null && again.Count == 6 && !again.Items.Any(x => x.Private), "and gone from the file");

            // A signal never read is kept as none; a line not understood is passed over.
            var none = new DmrCall { StartUtc = new DateTime(2026, 12, 13, 1, 2, 3, DateTimeKind.Utc), Ms = 1000, Id = 1234567, To = 91, Slot = 2, FrequencyHz = 145000000, Channel = "VFO A" };
            Check(DmrCallList.Append(dir, none) == null, "a call with no signal written");
            File.AppendAllText(Path.Combine(dir, DmrCallList.FileName), "rubbish\r\n2026-12-13\t1\r\n", Encoding.UTF8);
            again = new DmrCallList(dir);
            DmrCall noneBack = again.Load() == null ? again.Items.FirstOrDefault(x => x.Id == 1234567) : null;
            Check(again.Count == 7 && noneBack != null && !noneBack.HasSignal && noneBack.ColourCode == -1 && noneBack.Channel == "VFO A", "read back with no signal, the rubbish passed over");

            // The oldest go past 50,000.
            string big = Path.Combine(dir, "big");
            Directory.CreateDirectory(big);
            var lines = new StringBuilder();
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < DmrCallList.MostKept; i++)
            {
                lines.Append(start.AddSeconds(i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)).Append("\t1000\t3104123\ttg\t3104\t1\t1\t442800000\t-80\tBM Phoenix\t\r\n");
            }
            File.WriteAllText(Path.Combine(big, DmrCallList.FileName), lines.ToString(), Encoding.UTF8);
            var full = new DmrCallList(big);
            Check(full.Load() == null && full.Count == DmrCallList.MostKept, "50,000 calls are all kept");
            full.Add(new DmrCall { StartUtc = start.AddDays(10), Ms = 1000, Id = 3104123, To = 3104, Slot = 1, FrequencyHz = 442800000, Channel = "BM Phoenix" });
            var trimmed = new DmrCallList(big);
            Check(full.Count == DmrCallList.TrimTo && trimmed.Load() == null && trimmed.Count == DmrCallList.TrimTo && trimmed.Items[0].StartUtc == start.AddDays(10) &&
                  trimmed.Items.Last().StartUtc == start.AddSeconds(DmrCallList.MostKept + 1 - DmrCallList.TrimTo),
                  "one more and the oldest go, down to 49,000, the newest kept: " + full.Count + " " + trimmed.Count);
        }

        private static void DmrIdsChecks(string dir)
        {
            var ids = new DmrIds(dir);
            Check(ids.Load() == null && ids.Count == 0 && ids.Find(3104123) == null, "no list: nobody is known, and nothing fails");
            Equal("No list yet", ids.StateText, "Settings says so");

            // A list as RadioID.net's: its heading, then 100,000 lines and some
            // of every kind, not in the order of their IDs.
            Directory.CreateDirectory(ids.Folder);
            var text = new StringBuilder();
            text.Append(DmrIds.Heading).Append("\n");
            text.Append("3104123,W7ABC,Kevin,Jones,Phoenix,Arizona,United States\n");
            text.Append("2621234,dl1abc,Hans,\"Müller, Jr\",Berlin,Berlin,Germany\n");
            text.Append("3021234,VA3BOC,Hans,Smith,Cornwall,Ontario,Canada\n");
            for (int i = 0; i < DmrIds.FewestLines; i++)
            {
                text.Append((1000000 + i * 7).ToString(CultureInfo.InvariantCulture)).Append(",K7T").Append(i % 1000).Append(",Name,Last,Town,State,United States\n");
            }
            text.Append("3104999,W7XYZ,\"Bob \"\"the Builder\"\"\",Smith,Mesa,Arizona,United States\r\n");
            File.WriteAllText(ids.DownloadPath, text.ToString(), new UTF8Encoding(true));
            var listDate = new DateTime(2026, 12, 13, 5, 1, 54, DateTimeKind.Utc);
            string problem = ids.Install(listDate);
            Check(problem == null, "a whole list is put in place: " + problem);
            Check(!File.Exists(ids.DownloadPath) && File.Exists(ids.ListPath), "the download became the list");
            Equal(DmrIds.FewestLines + 4, ids.Count, "every ID in the index");
            Check(ids.ListUtc == listDate, "the list is dated as its server dated it: " + ids.ListUtc);
            Check(ids.StateText.StartsWith("100,004 names, list of ", StringComparison.Ordinal) && ids.StateText.EndsWith(" 2026", StringComparison.Ordinal), "Settings: " + ids.StateText);
            DmrIdRecord k = ids.Find(3104123);
            Check(k != null && k.Callsign == "W7ABC" && k.FirstName == "Kevin" && k.City == "Phoenix" && k.State == "Arizona" && k.Country == "United States", "a ham found by ID");
            DmrIdRecord h = ids.Find(2621234);
            Check(h != null && h.Callsign == "DL1ABC" && h.LastName == "Müller, Jr" && h.Country == "Germany", "a quoted name with a comma, and the callsign in capitals: " + h?.LastName);
            DmrIdRecord b = ids.Find(3104999);
            Check(b != null && b.FirstName == "Bob \"the Builder\"" && b.Country == "United States", "doubled quotes, and the last line's \\r\\n: " + b?.FirstName + "|" + b?.Country + "|");
            DmrIdRecord mid = ids.Find(1000000 + 54321 * 7);
            Check(mid != null && mid.Callsign == "K7T321", "one from the middle");
            Check(ids.Find(1000001) == null && ids.Find(3104124) == null, "an ID not in the list is nobody");
            Check(ReferenceEquals(ids.Find(3104123), k), "found again from what was kept");

            // A broken download never costs the list kept.
            File.WriteAllText(ids.DownloadPath, "<html>Too many requests</html>\n");
            problem = ids.Install(DateTime.UtcNow);
            Check(problem != null && problem.Contains("not RadioID.net's list"), "a page that is not the list is refused: " + problem);
            Check(ids.Count == DmrIds.FewestLines + 4 && ids.Find(3104123) != null && ids.ListUtc == listDate && !File.Exists(ids.DownloadPath), "and the old list stays, its date too");
            File.WriteAllText(ids.DownloadPath, DmrIds.Heading + "\n3104123,W7ABC,Kevin,Jones,Phoenix,Arizona,United States\n");
            problem = ids.Install(DateTime.UtcNow);
            Check(problem != null && problem.Contains("only 1 names"), "a list cut short is refused: " + problem);
            Check(ids.Count == DmrIds.FewestLines + 4, "the old list stays");

            // Read again at the next start.
            var next = new DmrIds(dir);
            Check(next.Load() == null && next.Count == DmrIds.FewestLines + 4 && next.Find(3021234)?.City == "Cornwall", "read in at the next start");

            // A week.
            DateTime now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            Check(DmrIds.Due(DateTime.MinValue, now), "never looked: due");
            Check(!DmrIds.Due(now.AddDays(-6.9), now), "looked 6.9 days ago: not due");
            Check(DmrIds.Due(now.AddDays(-7), now), "a week ago: due");
            Check(DmrIds.Due(now.AddDays(2), now), "a look in the future (a clock put back): due");
        }

        private static void DmrNamingChecks()
        {
            var kevin = new DmrIdRecord { Id = 3104123, Callsign = "W7ABC", FirstName = "Kevin", City = "Phoenix", State = "Arizona", Country = "United States" };
            var hans = new DmrIdRecord { Id = 2621234, Callsign = "DL1ABC", FirstName = "Hans", City = "Berlin", State = "Berlin", Country = "Germany" };
            var ont = new DmrIdRecord { Id = 3021234, Callsign = "VA3BOC", FirstName = "Hans", City = "Cornwall", State = "Ontario", Country = "Canada" };
            Equal("W7ABC Kevin", DmrNaming.Caller(kevin, "KD7YCX Someone", 3104123), "the list first");
            Equal("KD7YCX Kevin", DmrNaming.Caller(null, "KD7YCX Kevin", 3104123), "then the radio's name");
            Equal("ID 3104123", DmrNaming.Caller(null, "", 3104123), "then the number");
            Equal("KD7YCX", DmrNaming.Callsign(null, "KD7YCX Kevin"), "a callsign from the radio's name");
            Equal("Kevin", DmrNaming.Name(null, "KD7YCX Kevin"), "and the name after it");
            Equal("", DmrNaming.Callsign(null, "Net Control"), "a radio's name with no callsign");
            Equal("Net Control", DmrNaming.Name(null, "Net Control"), "is all name");
            Equal("Phoenix, Arizona", DmrNaming.From(kevin), "the town and the state in the United States");
            Equal("Cornwall, Ontario", DmrNaming.From(ont), "and in Canada");
            Equal("Berlin, Germany", DmrNaming.From(hans), "the town and the country elsewhere");
            Equal("", DmrNaming.From(null), "nothing known: nothing");
            Equal("Arizona 3104", DmrNaming.TalkGroup(3104, ""), "a talk group named from the table");
            Equal("Arizona 3104", DmrNaming.TalkGroup(3104, "TG 3104"), "the radio's TG 3104 is no name");
            Equal("AZ Statewide 3104", DmrNaming.TalkGroup(3104, "AZ Statewide"), "the radio's own name first");
            Equal("TG 31337", DmrNaming.TalkGroup(31337, ""), "one nobody named");
        }

        private static SoundFrame DmrFrame(int number, bool dmr)
        {
            var data = new byte[SoundFrame.HeaderSize + SoundFrame.Samples];
            data[0] = (byte)number;
            data[1] = (byte)(dmr ? SoundSource.Dmr : SoundSource.Fm);
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                data[SoundFrame.HeaderSize + i] = (byte)(((i / 4) % 2 == 0) ? 0x20 : 0xA0); // a loud square wave in mu-law
            }
            return SoundFrame.Parse(data);
        }

        private static void DmrRecordingChecks(string dir)
        {
            string folder = Path.Combine(dir, RecordingList.FolderName);
            var clock = new ManualClock { NowMs = 500000 };
            var recorder = new SoundRecorder(folder, clock) { On = true };
            var made = new List<Recording>();
            recorder.Finished += made.Add;
            RadioStatus phoenix = DmrRadio("BM Phoenix", 442800000, 1);
            int number = 0;
            Action<int, bool, DmrTalker> play = (ms, dmr, caller) =>
            {
                for (int t = 0; t < ms; t += SoundFrame.Ms)
                {
                    recorder.Take(DmrFrame(number++, dmr), phoenix, caller);
                    clock.NowMs += SoundFrame.Ms;
                    recorder.Tick();
                }
            };
            Action quiet = () =>
            {
                for (int t = 0; t < SoundRecorder.EndAfterMs + 100; t += SoundFrame.Ms)
                {
                    clock.NowMs += SoundFrame.Ms;
                    recorder.Tick();
                }
            };
            DmrTalker kevin = DmrTalker.Make(3104123, 3104, false, 1, "");
            DmrTalker kevinNamed = DmrTalker.Make(3104123, 3104, false, 1, "W7ABC Kevin");
            DmrTalker hans = DmrTalker.Make(3021234, 3104, false, 1, "VA3BOC Hans");

            // The caller told a moment after the sound began, the name a second in.
            play(60, true, null);
            play(1000, true, kevin);
            play(1500, true, kevinNamed);
            quiet();
            Check(made.Count == 1 && made[0].CallerId == 3104123 && made[0].CallerTo == 3104 && !made[0].CallerPrivate && made[0].CallerName == "W7ABC Kevin",
                  "a DMR recording knows its caller and the name that came: " + (made.Count > 0 ? made[0].CallerId + " " + made[0].CallerName : "none"));

            // Two stations one after the other without a pause: two recordings.
            made.Clear();
            play(3000, true, kevinNamed);
            play(40, true, kevinNamed); // the next one's first frames, before their CALL
            play(2500, true, hans);
            quiet();
            Check(made.Count == 2 && made[0].CallerId == 3104123 && made[1].CallerId == 3021234 && made[1].CallerName == "VA3BOC Hans",
                  "each caller a recording of their own: " + string.Join(", ", made.Select(m => m.CallerId + " " + m.Ms)));
            Check(made.Count == 2 && Math.Abs(made[0].Ms - 3040) <= 40 && Math.Abs(made[1].Ms - 2500) <= 40, "split where the new CALL came: " + string.Join(", ", made.Select(m => m.Ms)));

            // A pause, and the next station's CALL a moment after their sound: two, each with its own caller.
            made.Clear();
            play(2000, true, kevinNamed);
            clock.NowMs += 600; // the squelch closed
            recorder.Tick();
            play(60, true, kevinNamed);
            play(2000, true, hans);
            quiet();
            Check(made.Count == 2 && made[0].CallerId == 3104123 && made[1].CallerId == 3021234 && Math.Abs(made[1].Ms - 2060) <= 40,
                  "after a pause, the CALL coming late names the new recording: " + string.Join(", ", made.Select(m => m.CallerId + " " + m.Ms)));

            // A new recording whose first frames carried the last caller: it is the new one's.
            made.Clear();
            play(40, true, kevinNamed);
            play(2000, true, hans);
            quiet();
            Check(made.Count == 1 && made[0].CallerId == 3021234, "a recording just begun takes the caller who came: " + string.Join(", ", made.Select(m => m.CallerId + " " + m.Ms)));

            // FM has no caller.
            made.Clear();
            play(2000, false, kevinNamed);
            quiet();
            Check(made.Count == 1 && !made[0].HasCaller, "an FM recording has no caller");

            // The index: the caller kept after the old fields, which an older
            // version passes over, and an old line read with no caller.
            var list = new RecordingList(dir);
            Check(list.Load() == null && list.Count == 7, "the recordings read back: " + list.Count);
            List<Recording> items = list.Items;
            Check(items.Count == 7 && items[0].CallerId == 3104123 && items[0].CallerName == "W7ABC Kevin" && items[0].CallerTo == 3104 && !items[0].CallerPrivate,
                  "the caller read back from the index");
            Check(items.Count == 7 && !items[6].HasCaller, "and none for FM");
            string index = Path.Combine(folder, RecordingList.IndexName);
            string firstLine = File.ReadAllLines(index)[0];
            string[] f = firstLine.Split('\t');
            Check(f.Length == 10 && f[5] == "BM Phoenix" && f[6] == "3104123" && f[7] == "tg" && f[8] == "3104" && f[9] == "W7ABC Kevin", "the caller after the channel: " + firstLine);
            string oldName = "old.wav";
            File.Copy(Path.Combine(folder, items[0].File), Path.Combine(folder, oldName));
            File.AppendAllText(index, oldName + "\t2026-12-01T10:00:00.000Z\t442800000\tDMR\t2000\tBM Phoenix\r\n" +
                                      oldName + "x\t2026-12-01T10:00:00.000Z\t442800000\tDMR\t2000\tBM Phoenix\t0\ttg\t3104\t\r\n");
            var older = new RecordingList(dir);
            older.Load();
            Recording old = older.Items.FirstOrDefault(r => r.File == oldName);
            Check(old != null && !old.HasCaller && old.Channel == "BM Phoenix", "a line from 1.16 is read, with no caller");
            var privateCall = new Recording { File = "pc.wav", StartUtc = DateTime.UtcNow, FrequencyHz = 442800000, Mode = "DMR", Ms = 2000, Channel = "BM Phoenix" };
            privateCall.SetCaller(DmrTalker.Make(3104123, 3104555, true, 2, "W7ABC Kevin"));
            File.Copy(Path.Combine(folder, oldName), Path.Combine(folder, "pc.wav"));
            RecordingList.Append(folder, privateCall);
            var withPc = new RecordingList(dir);
            withPc.Load();
            Recording pc = withPc.Items.FirstOrDefault(r => r.File == "pc.wav");
            Check(pc != null && pc.CallerPrivate && pc.CallerTo == 3104555 && pc.CallerId == 3104123, "a private call's recording");
        }

        // ------------------------------------------------------------------
        // With the firmware (section 11)

        private static void DmrConversation(SimRig r)
        {
            var told = new List<DmrTalker>();
            Action<DmrTalker> keep = t => told.Add(t);
            r.Link.CallChanged += keep;
            string dir = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            var tracker = new DmrCallTracker(dir, new SimClock(r.Sim));
            var ended = new List<DmrCall>();
            tracker.Ended += ended.Add;
            Action<DmrTalker> onCall = t => tracker.OnCall(t, r.Link.Radio, r.Link.Meter);
            Action<RadioMeter> onMeter = tracker.OnMeter;
            r.Link.CallChanged += onCall;
            r.Link.MeterChanged += onMeter;
            Action before = r.EachStep;
            r.EachStep = () =>
            {
                before?.Invoke();
                tracker.OnRadio(r.Link.Radio);
                tracker.Tick();
            };
            try
            {
                Func<RadioStatus> radio = () => r.Link.Radio;
                r.Sim.Set("talker=");
                r.Sim.Set("myid=3104555");
                r.Sim.Set("mode=DMR");
                Check(r.RunUntil(() => radio() != null && radio().Mode == "DMR" && radio().MyDmrId == 3104555, 3000), "on DMR the radio says its own ID: " + radio()?.Text);
                Check(radio().KnowsCalls && r.Link.Call == null && told.Count == 0, "it says who talks, and nobody is");

                // A station talks; their name comes a second in; they stop.
                r.Sim.Set("busy=1");
                r.Sim.Set("rssi=-73");
                r.Sim.Set("talker=3104123,3104,1");
                Check(r.RunUntil(() => r.Link.Call != null, 300), "the caller within 300 ms");
                DmrTalker t = r.Link.Call;
                Check(t != null && t.Id == 3104123 && t.To == 3104 && !t.Private && t.Slot == 1 && t.Name == "", "who, on which talk group and slot: " + (t == null ? "nobody" : t.Id + " " + t.To + " " + t.Slot));
                Check(tracker.Current != null && tracker.Current.Channel == radio().ChannelName && tracker.Current.FrequencyHz == radio().FrequencyHz, "a call begun, where the radio is");
                r.Run(1000);
                r.Sim.Set("talker=3104123,3104,1,W7ABC Kevin");
                Check(r.RunUntil(() => r.Link.Call != null && r.Link.Call.Name == "W7ABC Kevin", 300), "the name that came a second in");
                Check(tracker.Current != null && tracker.Current.RadioName == "W7ABC Kevin", "on the call going");
                r.Run(2000);
                Check(tracker.Current != null && tracker.Current.Dbm == -73, "with the signal the meter read: " + tracker.Current?.Dbm);
                r.Sim.Set("talker=");
                r.Sim.Set("busy=0");
                r.Sim.Set("rssi=-121");
                Check(r.RunUntil(() => r.Link.Call == null, 600), "CALL end within 600 ms of the radio's");
                Check(told.Count == 3 && told[2] == null, "said three times: the call, the name, the end: " + told.Count);
                Check(ended.Count == 1 && ended[0].Id == 3104123 && ended[0].RadioName == "W7ABC Kevin", "the call ended and kept");
                var list = new DmrCallList(dir);
                Check(list.Load() == null && list.Count == 1 && list.Items[0].Id == 3104123, "in dmr.log");

                // Two stations one after the other: no CALL end between.
                told.Clear();
                r.Sim.Set("busy=1");
                r.Sim.Set("talker=3104123,3104,1,W7ABC Kevin");
                r.Run(1500);
                r.Sim.Set("talker=3021234,3104,1,VA3BOC Hans");
                Check(r.RunUntil(() => r.Link.Call != null && r.Link.Call.Id == 3021234, 300), "the next caller within 300 ms");
                Check(told.Count == 2 && told.All(x => x != null), "and no CALL end between them: " + told.Count);
                Equal(2, ended.Count, "the first one's call ended by the second's");

                // A private call to this radio.
                r.Sim.Set("talker=3104123,p3104555,2,W7ABC Kevin");
                Check(r.RunUntil(() => r.Link.Call != null && r.Link.Call.Private, 300), "a private call");
                Check(r.Link.Call.To == 3104555 && r.Link.Call.Slot == 2 && tracker.Current != null && tracker.Current.ForMe, "to this radio, on slot 2");

                // The radio goes to FM: the call is over.
                r.Sim.Set("mode=FM");
                Check(r.RunUntil(() => r.Link.Call == null && radio().Mode == "FM", 600), "FM: nobody talks on DMR");
                Check(tracker.Current == null && radio().MyDmrId == 0, "the call ended, and no ID on FM");
                r.Sim.Set("talker=");
                r.Sim.Set("busy=0");
                r.Run(500);

                // The radio put where a station was heard (link 24): the
                // channel with the call's time slot, colour code and talk
                // group in one request, and INFO says all three.
                var answers = new List<string>();
                Action<int, int, string> onSelect = (z, c, result) => answers.Add(z + " " + c + " " + result);
                r.Link.SelectFinished += onSelect;
                Check(radio().KnowsDmrPlace, "the firmware takes a station's time slot, colour code and talk group: link " + radio().Version);
                Check(r.Link.Select(3, 4, 2, 7, 3100), "asked");
                Check(r.RunUntil(() => answers.Count == 1, 2000) && answers[0] == "3 4 ok", "answered ok: " + string.Join(", ", answers));
                Check(r.RunUntil(() => radio().Channel == 4 && radio().Mode == "DMR" && radio().Slot == 2 && radio().ColourCode == 7 && radio().TalkGroup == 3100 && radio().PrivateTo == 0, 2000),
                      "the radio says it is there: " + radio().Text);
                Check(r.Link.Select(0, 2, 0, -1, 3100) && r.RunUntil(() => answers.Count == 2, 2000) && answers[1] == "0 2 FM" && radio().Channel == 4,
                      "an FM channel is not gone to for a talk group: " + string.Join(", ", answers));
                Check(r.Link.Select(3, 4, 0, -1, 0) && r.RunUntil(() => answers.Count == 3 && radio().TalkGroup == 3104, 2000), "a plain change of channel brings the channel's own talk group: " + radio().Text);
                Check(!r.Link.Select(3, 4, 3, 1, 0) && !r.Link.Select(3, 4, 1, 16, 0) && !r.Link.TuneDmr(0, 0, 1, 1, 9), "a slot, a colour code or a frequency there is not is not asked");
                Check(r.Link.TuneDmr(447500000, 442500000, 2, 7, 3100) &&
                      r.RunUntil(() => radio().IsVfo && radio().FrequencyHz == 447500000 && radio().TxHz == 442500000 && radio().Slot == 2 && radio().ColourCode == 7 && radio().TalkGroup == 3100, 2000),
                      "the VFO tuned to a station's frequency, offset, slot, colour code and talk group: " + radio().Text);
                r.Link.SelectFinished -= onSelect;
                r.Link.Select(0, 1);
                r.Run(500);

                // This station's DMR ID and callsign, written from here (link 26).
                string callBefore = radio().Call;
                var set = new List<string>();
                Action<string, string, string> onSet = (what, value, result) => set.Add(what + " " + value + " " + result);
                r.Link.SetFinished += onSet;
                Check(radio().DmrId == 3104555 && r.Link.DmrId(3186234), "the DMR ID asked for");
                Check(r.RunUntil(() => radio().DmrId == 3186234 && radio().MyDmrId == 0, 3000), "the radio has the new DMR ID, said on FM too: " + radio().Text);
                Check(r.Link.Callsign("w7abc") && r.RunUntil(() => radio().Call == "W7ABC", 3000), "and the new callsign: " + radio().Text);
                Check(set.Contains("DMRID 3186234 ok") && set.Contains("CALLSIGN W7ABC ok"), "both answered: " + string.Join(", ", set));
                Check(!r.Link.Callsign("W7ABC-9") && !r.Link.DmrId(0), "no callsign with an SSID, no DMR ID 0");
                Check(r.Link.DmrId(3104555) && r.Link.Callsign(callBefore) && r.RunUntil(() => radio().Call == callBefore && radio().DmrId == 3104555, 5000), "and back");
                r.Link.SetFinished -= onSet;
            }
            finally
            {
                r.Link.CallChanged -= keep;
                r.Link.CallChanged -= onCall;
                r.Link.MeterChanged -= onMeter;
                r.EachStep = before;
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }
    }
}
