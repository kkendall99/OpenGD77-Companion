// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The companion's core, checked here on the PC: first its pieces one by one,
// then the connect sequence against ports that are not the radio, then whole
// conversations with the firmware's own code (md9600/hosttest/radiosim, built
// by this program with make). Ends with ALL PASSED (0 failures), as make
// hosttest does.
//
//   cd companion/test && dotnet run -c Release

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static int failures;
        private static int checks;
        private static List<string> details = new List<string>();

        public static int Main(string[] args)
        {
            // dotnet run -c Release -- sat: the Satellites section alone.
            if (args.Length > 0 && args[0] == "sat")
            {
                showPassed = args.Length > 1 && args[1] == "show";
                Section("13. Satellites: the orbit model, passes, the sky, Doppler, the radio's own figures, the list");
                SatChecks(FindRoot());
                Console.WriteLine();
                Console.WriteLine(checks + " checks.");
                Console.WriteLine((failures == 0) ? "ALL PASSED (0 failures)" : (failures + " FAILED"));
                return (failures == 0) ? 0 : 1;
            }

            // dotnet run -c Release -- api: the API's section alone.
            if (args.Length > 0 && args[0] == "api")
            {
                Section("12. The API: its web server, networks and JSON");
                ApiTests.Run();
                Console.WriteLine();
                Console.WriteLine(checks + " checks.");
                Console.WriteLine((failures == 0) ? "ALL PASSED (0 failures)" : (failures + " FAILED"));
                return (failures == 0) ? 0 : 1;
            }

            // dotnet run -c Release -- decode: Decode Channel alone, and the firmware doing it.
            if (args.Length > 0 && args[0] == "decode")
            {
                Section("Decode Channel");
                DecodeTests.Run();
                string firmware = FindRoot();
                string simulator = (firmware != null) ? BuildRadioSim(firmware) : null;
                Check(simulator != null, "the firmware's simulator is there");
                if (simulator != null)
                {
                    using (var r = new SimRig(simulator))
                    {
                        r.Plug("COM7");
                        Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "connects to the radio");
                        DecodeConversation(r);
                        Check(r.Sim.Errors.Count == 0, "no errors inside the simulated radio: " + string.Join("; ", r.Sim.Errors) + "\n" + r.Sim.Stderr);
                    }
                }
                Console.WriteLine();
                Console.WriteLine(checks + " checks.");
                Console.WriteLine((failures == 0) ? "ALL PASSED (0 failures)" : (failures + " FAILED"));
                return (failures == 0) ? 0 : 1;
            }

            // dotnet run -c Release -- sniff [raw files]: what Decode Channel makes of sounds, as figures.
            if (args.Length > 0 && args[0] == "sniff")
            {
                var files = new string[args.Length - 1];
                Array.Copy(args, 1, files, 0, files.Length);
                DecodeTests.Show(files);
                return 0;
            }

            // dotnet run -c Release -- names: the names list written into the radio, alone.
            if (args.Length > 0 && args[0] == "names")
            {
                Section("The names list written into the radio");
                NamesChecks();
                if (args.Length > 2)
                {
                    WholeListCheck(args[1], args[2]);
                }
                Console.WriteLine();
                Console.WriteLine(checks + " checks.");
                Console.WriteLine((failures == 0) ? "ALL PASSED (0 failures)" : (failures + " FAILED"));
                return (failures == 0) ? 0 : 1;
            }

            // dotnet run -c Release -- crossband: what the crossband can be asked for, and the firmware doing it.
            if (args.Length > 0 && args[0] == "crossband")
            {
                Section("The crossband");
                CrossbandChecks();
                string firmware = FindRoot();
                string simulator = (firmware != null) ? BuildRadioSim(firmware) : null;
                Check(simulator != null, "the firmware's simulator is there");
                if (simulator != null)
                {
                    using (var r = new SimRig(simulator))
                    {
                        r.Plug("COM7");
                        Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "connects to the radio");
                        CrossbandConversation(r);
                        Check(r.Sim.Errors.Count == 0, "no errors inside the simulated radio: " + string.Join("; ", r.Sim.Errors) + "\n" + r.Sim.Stderr);
                    }
                }
                Console.WriteLine();
                Console.WriteLine(checks + " checks.");
                Console.WriteLine((failures == 0) ? "ALL PASSED (0 failures)" : (failures + " FAILED"));
                return (failures == 0) ? 0 : 1;
            }

            Section("Decode Channel");
            DecodeTests.Run();
            Section("1. KISS");
            KissChecks();
            Section("2. AX.25");
            Ax25Checks();
            Section("3. APRS messages and descriptions");
            AprsChecks();
            Section("4. What the radio says about itself");
            RadioChecks();
            Section("5. Which ports are candidates");
            PortRuleChecks();
            Section("6. The Heard list and its file");
            HeardChecks();
            Section("7. Looking for the radio among ports that are not it");
            LookingChecks();
            Section("8. Positions, weather, distance");
            PositionTests.Run();
            TravelTests.Run();
            MapChecks();
            Section("9. Messages, settings, CSV, and the radio's zones and channels");
            CompanionChecks();
            Section("10. The radio's sound: decoding, filtering, levelling, playing, and asking for it; the volume knob; talking from this PC");
            SoundChecks();
            KnobChecks();
            TalkChecks();
            Section("10b. SSTV pictures: every mode sent and received, and what the air and the link do to them");
            SstvTests.Run();
            Section("10c. Who is talking on DMR: the radio's CALL, the calls, the names list, a recording's caller");
            DmrChecks();
            CodeChecks();
            NamesChecks();
            Section("10d. DMR text messages: the captures, the three forms, putting a message together, the tries and receipts, the file");
            DmrTextChecks();
            Section("12. The API: its web server, networks and JSON");
            ApiTests.Run();
            Section("13. Satellites: the orbit model, passes, the sky, Doppler, the radio's own figures, the list");
            SatChecks(FindRoot());

            // The firmware's source: beside this repository in the maintainer's
            // workspace, or where OPENGD77_FIRMWARE says (a clone of
            // OpenGD77-MD9600-KD7YCX). Without it, section 11 is not run, and
            // the last line says so; when it is there and will not build, that
            // is a failure.
            string root = FindRoot();
            string notRun = null;
            if (root == null)
            {
                notRun = "Section 11 not run: the firmware's source was not found. Clone https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX " +
                         "and set OPENGD77_FIRMWARE to its folder.";
                Console.WriteLine(notRun);
            }
            else
            {
                string sim = BuildRadioSim(root);
                if (sim == null)
                {
                    Check(false, "radiosim could not be built: the conversations were not run");
                }
                else
                {
                    Section("11. Conversations with the firmware (radiosim)");
                    Conversations(sim);
                }
            }

            Console.WriteLine();
            Console.WriteLine(checks + " checks.");
            Console.WriteLine((failures == 0) ? "ALL PASSED (0 failures)" : (failures + " FAILED"));
            if (notRun != null)
            {
                Console.WriteLine(notRun);
            }
            return (failures == 0) ? 0 : 1;
        }

        // ------------------------------------------------------------------

        private static void Section(string name)
        {
            Console.WriteLine(name);
        }

        // The Maps page's arithmetic: the tile Phoenix is on at zoom 10 (as
        // openstreetmap.org numbers it), there and back, and the scale's lengths.
        private static void MapChecks()
        {
            double world = MapMath.WorldSize(10, 256);
            double x, y, lat, lon;
            MapMath.ToWorld(33.4484, -112.0740, world, out x, out y);
            Check((int)(x / 256) == 193 && (int)(y / 256) == 410, "Phoenix is on tile 10/193/410 (got " + (int)(x / 256) + "/" + (int)(y / 256) + ")");
            MapMath.FromWorld(x, y, world, out lat, out lon);
            Check(Math.Abs(lat - 33.4484) < 1e-9 && Math.Abs(lon + 112.0740) < 1e-9, "a place goes onto the map and back unchanged");
            Check(MapMath.RoundDown(7.3) == 5 && MapMath.RoundDown(19) == 10 && MapMath.RoundDown(0.27) == 0.2 && MapMath.RoundDown(2) == 2, "the scale's lengths are 1, 2 or 5 times a power of ten");
            Check(MapMath.Wrap(-1, 3) == 7 && MapMath.Wrap(8, 3) == 0, "tiles go round the world");
            Check(MapLayers.Topo.Url(10, 193, 410) == "https://a.tile.opentopomap.org/10/193/410.png", "a tile's address: " + MapLayers.Topo.Url(10, 193, 410));
            int z = MapMath.ZoomToFit(33.3, -112.3, 33.8, -111.5, 1000, 600, 256, 13);
            Check(z == 10, "Phoenix and its suburbs fit 1000 by 600 pixels at zoom 10 (got " + z + ")");
        }

        private static bool showPassed;   // "sat show": every check's line, passed or not

        internal static void Check(bool ok, string what)
        {
            checks++;
            if (ok && showPassed)
            {
                Console.WriteLine("  ok: " + what);
            }
            if (!ok)
            {
                failures++;
                Console.WriteLine("  FAIL: " + what);
                if (details.Count > 0)
                {
                    Console.WriteLine("    Details, last lines:");
                    foreach (string d in details.Skip(Math.Max(0, details.Count - 12)))
                    {
                        Console.WriteLine("      " + d);
                    }
                }
            }
        }

        internal static void Equal<T>(T expected, T actual, string what)
        {
            Check(Equals(expected, actual), what + ": expected \"" + expected + "\", got \"" + actual + "\"");
        }

        private static bool Same(byte[] a, byte[] b)
        {
            return a != null && b != null && a.SequenceEqual(b);
        }

        private static string Hex(byte[] b)
        {
            return (b == null) ? "null" : BitConverter.ToString(b);
        }

        // ------------------------------------------------------------------
        // 1

        private static void KissChecks()
        {
            byte[] data = { 1, 0xC0, 2, 0xDB, 3, 0xDC, 0xDD };
            byte[] encoded = Kiss.Encode(Kiss.CommandData, data);
            Check(Same(encoded, new byte[] { 0xC0, 0, 1, 0xDB, 0xDC, 2, 0xDB, 0xDD, 3, 0xDC, 0xDD, 0xC0 }), "C0 and DB are escaped: " + Hex(encoded));

            // One byte at a time, with CPS bytes before, between and after, and an
            // empty frame in the middle.
            var stream = new List<byte> { (byte)'-' };
            stream.AddRange(encoded);
            stream.AddRange(Encoding.ASCII.GetBytes("R"));
            stream.Add(0xC0);
            stream.Add(0xC0);
            stream.AddRange(Kiss.EncodeText("INFO v=1"));
            stream.Add((byte)'+');

            var reader = new KissReader();
            var frames = new List<KissFrame>();
            var loose = new List<byte>();
            foreach (byte b in stream)
            {
                reader.Push(new[] { b }, 1, frames, loose);
            }
            Equal(2, frames.Count, "frames found");
            if (frames.Count == 2)
            {
                Check(frames[0].IsPacket && Same(frames[0].Data, data), "the packet comes back as it went: " + Hex(frames[0].Data));
                Check(frames[1].IsCompanionMessage && frames[1].Text == "INFO v=1", "the companion message comes back: " + frames[1].Text);
            }
            Equal("-R+", Encoding.ASCII.GetString(loose.ToArray()), "the bytes outside frames");

            // An escape as the first data byte, and one at the very end.
            frames.Clear();
            reader.Reset();
            byte[] edge = Kiss.Encode(Kiss.CommandData, new byte[] { 0xDB, 0xC0 });
            reader.Push(edge, edge.Length, frames, null);
            Check(frames.Count == 1 && Same(frames[0].Data, new byte[] { 0xDB, 0xC0 }), "escapes at both ends of a frame");
        }

        // ------------------------------------------------------------------
        // 2

        private static void Ax25Checks()
        {
            Ax25Address a = Ax25Address.Parse("w7abc-9");
            Check(a != null && a.Call == "W7ABC" && a.Ssid == 9, "an address is read, in capitals");
            Check(Ax25Address.Parse("WIDE2-2*").Repeated, "a star marks a repeated digipeater");
            Check(Ax25Address.Parse("TOOLONG1") == null, "seven characters is not a callsign");
            Check(Ax25Address.Parse("W7ABC-16") == null, "SSID 16 is not an SSID");
            Check(Ax25Address.Parse("W7/ABC") == null, "a slash is not in a callsign");

            Ax25Frame f = Ax25Frame.Build(Ax25Address.Parse("KD7YCX-9"), "APOG77", "WIDE1-1,WIDE2-1", ":W7ABC    :hello{A1");
            byte[] bytes = f.Encode();
            Equal(7 * 4 + 2 + 19, bytes.Length, "frame length");
            Equal((byte)(('A' << 1)), bytes[0], "destination first, shifted");
            Equal((byte)0x60, bytes[6], "destination SSID byte as the radio writes it");
            Equal((byte)(0x60 | (9 << 1)), bytes[13], "source SSID byte: not the last address");
            Equal((byte)(0x60 | (1 << 1) | 1), bytes[27], "the last digipeater ends the addresses");

            Ax25Frame back = Ax25Frame.Decode(bytes);
            Check(back != null && Same(back.Encode(), bytes), "decode and encode again gives the same bytes");
            Equal("KD7YCX-9>APOG77,WIDE1-1,WIDE2-1::W7ABC    :hello{A1", back?.ToString(), "TNC2 text");
            Check(back != null && back.IsUi, "a UI frame");

            byte[] heard = (byte[])bytes.Clone();
            heard[20] |= 0x80; // WIDE1-1 has repeated it
            Ax25Frame h = Ax25Frame.Decode(heard);
            Equal("WIDE1-1", h.HeardVia?.ToString(), "heard through the digipeater that repeated it");
            Equal("KD7YCX-9>APOG77,WIDE1-1*,WIDE2-1::W7ABC    :hello{A1", h.ToString(), "TNC2 marks it");
            Check(f.HeardVia == null, "heard direct");

            // The digipeater heard: a callsign before the alias it used up, else the alias.
            Func<string, Ax25Frame> pathed = path => new Ax25Frame(Ax25Address.Parse("APRS"), Ax25Address.Parse("W7ABC-9"),
                path.Split(',').Select(x => { Ax25Address a = Ax25Address.Parse(x.TrimEnd('*')); return new Ax25Address(a.Call, a.Ssid, x.EndsWith("*")); }).ToList(),
                Encoding.ASCII.GetBytes("x"));
            Equal("W7MOT-3", pathed("W7MOT-3*,WIDE2*").HeardVia?.ToString(), "a digipeater's callsign before WIDE2 used up");
            Equal("W7MOT-3", pathed("N7XYZ-1*,WIDE1*,W7MOT-3*,WIDE2-1").HeardVia?.ToString(), "the last callsign with hops still to go");
            Equal("WIDE2", pathed("N7XYZ-1*,WIDE1*,WIDE2*").HeardVia?.ToString(), "an alias used up by one that left no callsign");
            Equal("SHAWBT", pathed("SHAWBT*,WIDE2-1").HeardVia?.ToString(), "a digipeater that goes by a name");
            Check(pathed("WIDE1-1,WIDE2-1").HeardVia == null, "nothing repeated: direct");

            Check(Ax25Frame.Decode(new byte[10]) == null, "too short is not a frame");
            byte[] endless = new byte[7 * 12];
            Check(Ax25Frame.Decode(endless) == null, "no end of the addresses is not a frame");
        }

        // ------------------------------------------------------------------
        // 3

        private static void AprsChecks()
        {
            AprsMessage m = Aprs.ParseMessage(":KD7YCX-9 :Hello there{12");
            Check(m != null && m.Addressee == "KD7YCX-9" && m.Text == "Hello there" && m.Id == "12" && !m.IsAck, "a message with an id");

            m = Aprs.ParseMessage(":KD7YCX   :no id here");
            Check(m != null && m.Text == "no id here" && m.Id == "", "a message without an id");

            m = Aprs.ParseMessage(":W7ABC    :ack12");
            Check(m != null && m.IsAck && m.Id == "12", "an acknowledgement");

            m = Aprs.ParseMessage(":W7ABC    :rejA3");
            Check(m != null && m.IsRej && m.Id == "A3", "a rejection");

            m = Aprs.ParseMessage(":W7ABC    :Hi{MM}AA");
            Check(m != null && m.Text == "Hi" && m.Id == "MM", "the newer {id}ackid form");

            m = Aprs.ParseMessage(":W7ABC    :acknowledge this");
            Check(m != null && !m.IsAck && m.Text == "acknowledge this", "text that starts with ack is not an acknowledgement");

            m = Aprs.ParseMessage(":W7ABC    :Hi{MM}AA");
            Check(m != null && m.AckedInPassing == "AA", "the {id}ackid form acknowledges AA in passing");
            m = Aprs.ParseMessage(":W7ABC    :Hi{MM}");
            Check(m != null && m.Text == "Hi" && m.Id == "MM" && m.AckedInPassing == "", "{id} with nothing after it acknowledges nothing");

            m = Aprs.ParseMessage(":KD7YCX   :good{44\r");
            Check(m != null && m.Text == "good" && m.Id == "44", "a carriage return after the id (as KJ7JC-9 sent it, 9 December)");
            m = Aprs.ParseMessage(":KD7YCX   :good{44\r\n");
            Check(m != null && m.Text == "good" && m.Id == "44", "a line end after the id");
            m = Aprs.ParseMessage(":KD7YCX   :good{44  ");
            Check(m != null && m.Text == "good" && m.Id == "44", "spaces after the id");
            m = Aprs.ParseMessage(":KD7YCX   :ackA01\r\n");
            Check(m != null && m.IsAck && m.Id == "A01", "an acknowledgement with a line end");

            Ax25Address via;
            m = Aprs.ParseThirdPartyMessage("}KJ7JC-9>APDR16,TCPIP,K7GATE*::KD7YCX   :ackA01", out via);
            Check(m != null && m.IsAck && m.Id == "A01" && via != null && via.ToString() == "KJ7JC-9", "an acknowledgement an igate brought from the internet");
            m = Aprs.ParseThirdPartyMessage("}KJ7JC-9>APDR16,TCPIP,K7GATE*:!4903.50N/07201.75W-", out via);
            Check(m == null, "a third-party position is not a message");
            Check(Aprs.ParseThirdPartyMessage("}nonsense", out via) == null, "a broken third-party packet is not a message");

            Check(Aprs.ParseMessage(":short:x") == null, "an addressee that is not nine wide is not a message");

            Equal(":W7ABC    :hi there{A1", Aprs.BuildMessage("w7abc", " hi th~ere|{ ", "A1"), "a message, padded and cleaned");
            Equal(":W7ABC-12 :ackA1", Aprs.BuildAck("W7ABC-12", "A1"), "an acknowledgement");
            Equal(67, Aprs.CleanText(new string('x', 80)).Length, "67 characters at most");

            Equal("Position", Aprs.Describe("!4903.50N/07201.75W-", "KD7YCX"), "position");
            Equal("Weather", Aprs.Describe("@092345z4903.50N/07201.75W_090/000g000t066", "KD7YCX"), "weather with a position");
            Equal("Weather", Aprs.Describe("_10090556c220s004g005t077", "KD7YCX"), "weather alone");
            Equal("Weather", Aprs.Describe("!4903.50N/07201.75W_090/000g000t066", "KD7YCX"), "weather with a position, no time");
            Equal("Weather", Aprs.Describe("=/5L!!<*e7_7P[g005t077", "KD7YCX"), "weather, compressed position");
            Equal("Position", Aprs.Describe("=/5L!!<*e7>7P[", "KD7YCX"), "a compressed position");
            Equal("Position", Aprs.Describe("@092345z4903.50N/07201.75W>088/036", "KD7YCX"), "a position with a time");
            Equal("Position", Aprs.Describe("!_903.50N/07201.75W-", "KD7YCX"), "an underscore elsewhere is not weather");
            Equal("Position", Aprs.Describe("`(_fn\"Oj/", "KD7YCX"), "Mic-E");
            Equal("Status", Aprs.Describe(">On the road", "KD7YCX"), "status");
            Equal("Object", Aprs.Describe(";LEADER   *092345z4903.50N/07201.75W>", "KD7YCX"), "object");
            Equal("Message for you", Aprs.Describe(":KD7YCX   :hi{1", "kd7ycx"), "a message for this station");
            Equal("Message to W7ABC", Aprs.Describe(":W7ABC    :hi{1", "KD7YCX"), "a message for another");
            Equal("Ack to W7ABC", Aprs.Describe(":W7ABC    :ack1", "KD7YCX"), "an acknowledgement");
            Equal("Bulletin", Aprs.Describe(":BLN1     :Net tonight", "KD7YCX"), "a bulletin");
            Equal("Telemetry", Aprs.Describe("T#005,199,000,255,073,123,01101001", "KD7YCX"), "telemetry");
            Equal("Empty", Aprs.Describe("", "KD7YCX"), "nothing");
        }

        // ------------------------------------------------------------------
        // 4

        private static void RadioChecks()
        {
            var noise = new List<byte> { (byte)'-', (byte)'R', 0 };
            byte[] reply = Radios.IdentityReply(5, "abc1234", "20261205143000");
            noise.AddRange(reply.Take(30));
            Check(RadioIdentity.Find(noise) == null, "half an answer is not an answer");
            noise.AddRange(reply.Skip(30));
            RadioIdentity id = RadioIdentity.Find(noise);
            Check(id != null && id.IsMd9600 && id.Commit == "abc1234" && id.BuildDateText == "2026-12-05 14:30", "the answer found after noise");
            Equal("MD-UV380/UV390", RadioIdentity.Find(Radios.IdentityReply(6)).TypeName, "the UV390 by name");

            RadioStatus s = RadioStatus.Parse("INFO v=1 fw=KD7YCX-1.2 call=KD7YCX ssid=9 path=WIDE1-1,WIDE2-1 freq=144390000 mode=FM heard=41 good=37 lost=2");
            Check(s != null, "INFO is read");
            Equal("KD7YCX-9", s.CallWithSsid, "call and SSID");
            Equal("144.390 MHz", s.FrequencyText, "frequency");
            Equal("WIDE1-1,WIDE2-1", s.Path, "path");
            Check(s.IsFm && s.Heard == 41 && s.Good == 37 && s.Lost == 2 && s.Version == 1, "mode and counters");
            Equal("KD7YCX", RadioStatus.Parse("INFO v=1 call=KD7YCX ssid=0").CallWithSsid, "SSID 0 is not shown");
            Check(!RadioStatus.Parse("INFO v=1 call= ssid=0 mode=DMR").HasCall, "no callsign");
            Check(RadioStatus.Parse("TX ok") == null, "a TX answer is not INFO");
        }

        // ------------------------------------------------------------------
        // 5

        private static void PortRuleChecks()
        {
            Check(PortRules.LooksLikeRadio("OpenGD77 (COM7)"), "OpenGD77 (COM7)");
            Check(PortRules.LooksLikeRadio("OPENGD77 (COM12)"), "in capitals");
            Check(PortRules.LooksLikeRadio("opengd77"), "in small letters");
            Check(PortRules.LooksLikeRadio("Serial port for openGD77 radios (COM3)"), "anywhere in the name");
            Check(!PortRules.LooksLikeRadio("USB Serial Device (COM4)"), "Windows' own driver name is not it");
            Check(!PortRules.LooksLikeRadio("Open GD77 (COM4)"), "a space in the middle is not it");
            Check(!PortRules.LooksLikeRadio(null), "no name is not it");
        }

        // ------------------------------------------------------------------
        // 6

        private static void HeardChecks()
        {
            var list = new HeardList();
            DateTime t0 = new DateTime(2026, 12, 5, 20, 0, 0, DateTimeKind.Utc);

            Ax25Frame p1 = Ax25Frame.Build(Ax25Address.Parse("W7ABC-9"), "APRS", "WIDE1-1", "!4903.50N/07201.75W-");
            Ax25Frame p2 = Ax25Frame.Build(Ax25Address.Parse("N7XYZ"), "APRS", "", ">Status text");
            byte[] e3 = p1.Encode();
            e3[20] |= 0x80; // repeated by WIDE1-1... as a digipeater calls itself after it has
            Ax25Frame p3 = Ax25Frame.Decode(e3);

            list.Add(p1, t0, "KD7YCX");
            list.Add(p2, t0.AddMinutes(1), "KD7YCX");
            HeardStation s = list.Add(p3, t0.AddMinutes(2), "KD7YCX");
            Equal(2, list.Count, "two stations");
            Equal(2, s.Count, "W7ABC-9 twice");
            Equal("WIDE1-1", s.Via, "through the digipeater");
            List<HeardStation> rows = list.Stations();
            Equal("W7ABC-9", rows[0].Call, "the most recent first");
            Equal("direct", rows[1].Via, "N7XYZ heard direct");
            Equal("Status", rows[1].What, "N7XYZ sent a status");

            list.Add(p2, t0.AddMinutes(-5), "KD7YCX"); // an old packet from the file
            Equal("Status", list.Stations()[1].What, "an older packet does not replace a newer one");
            Equal(t0.AddMinutes(1), list.Stations()[1].LastHeardUtc, "nor its time");

            // A digipeater's repeat of a packet heard direct is the same packet (the map's card).
            var reps = new HeardList();
            reps.Add(p1, t0, "KD7YCX", new HeardOn(144390000, 64, "APRS", -79));
            reps.Add(p3, t0.AddSeconds(3), "KD7YCX", new HeardOn(144390000, 64, "APRS", -60));
            Reception rep = reps.Receptions(DateTime.MinValue)["W7ABC-9"];
            Check(rep.Direct && rep.LastDirect && !rep.Last.Direct, "heard direct, then repeated: the last packet was heard direct too");
            Check(rep.Dbm == -79 && rep.BestDirectDbm == -79, "the signal is the station's own, not the stronger digipeater's: " + rep.Dbm);
            Ax25Frame moved = Ax25Frame.Decode(Ax25Frame.Build(Ax25Address.Parse("W7ABC-9"), "APRS", "WIDE1-1", "!4904.50N/07201.75W-").Encode());
            byte[] e4 = moved.Encode();
            e4[20] |= 0x80;
            reps.Add(Ax25Frame.Decode(e4), t0.AddMinutes(4), "KD7YCX");
            rep = reps.Receptions(DateTime.MinValue)["W7ABC-9"];
            Check(rep.Direct && !rep.LastDirect, "a later packet heard only through the digipeater");
            reps.Add(p3, t0.AddMinutes(6), "KD7YCX");
            Check(!reps.Receptions(DateTime.MinValue)["W7ABC-9"].LastDirect, "the same text again minutes later is a new packet");

            Equal("just now", HeardList.AgoText(TimeSpan.FromSeconds(40)), "seconds");
            Equal("5 min ago", HeardList.AgoText(TimeSpan.FromMinutes(5.5)), "minutes");
            Equal("2 h 10 min ago", HeardList.AgoText(TimeSpan.FromMinutes(130)), "hours");
            Equal("1 h ago", HeardList.AgoText(TimeSpan.FromMinutes(60)), "an hour");
            Equal("1 day ago", HeardList.AgoText(TimeSpan.FromHours(30)), "a day");
            Equal("3 days ago", HeardList.AgoText(TimeSpan.FromDays(3.2)), "days");

            string folder = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Process.GetCurrentProcess().Id);
            try
            {
                var log = new PacketLog(folder);
                byte[] odd = Ax25Frame.Build(Ax25Address.Parse("W7ABC"), "APRS", "", "x").Encode();
                Array.Resize(ref odd, odd.Length + 3);
                odd[odd.Length - 3] = 0x0A; // a line feed in the information field
                odd[odd.Length - 2] = 0xC0;
                odd[odd.Length - 1] = 0xFF;
                log.Append(t0, p1.Encode(), p1);
                log.Append(t0.AddSeconds(90), odd, Ax25Frame.Decode(odd), new HeardOn(144390000, 3, "APRS\t2M"));

                var loaded = log.Load(1000);
                Equal(2, loaded.Count, "two packets read back");
                if (loaded.Count == 2)
                {
                    Equal(t0, loaded[0].WhenUtc, "the time comes back");
                    Check(!loaded[0].On.Known, "a packet without a frequency (as before 1.12) has none");
                    Check(Same(loaded[1].Frame.Encode(), odd), "odd bytes come back exactly");
                    Equal(144390000L, loaded[1].On.FrequencyHz, "the frequency comes back");
                    Equal(3, loaded[1].On.Number, "the channel number comes back");
                    Equal("APRS.2M", loaded[1].On.Channel, "a tab in the channel's name does not split the line");
                    Equal("144.390 MHz, CH 3 APRS.2M", loaded[1].On.Text, "where it was heard");
                    Equal("144.390 MHz, CH 3", loaded[1].On.ShortText, "short, for the column");
                }
                Equal("446.00625 MHz, VFO A", new HeardOn(446006250, 0, "VFO A").ShortText, "on the VFO");
                Equal(1, log.Load(1).Count, "only the last when asked for one");
                Equal(2, File.ReadAllLines(log.FilePath).Length, "a line feed in a packet does not split its line");
                log.Append(t0.AddSeconds(120), p1.Encode(), p1, new HeardOn(144390000, 3, "APRS", -104));
                loaded = log.Load(1000);
                Check(loaded.Count == 3 && loaded[2].On.Dbm == -104, "the signal comes back (from 1.14)");
                Check(loaded.Count == 3 && loaded[1].On.Dbm == null && loaded[1].On.Number == 3, "a line of 1.12 has no signal, and keeps its channel");
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // ------------------------------------------------------------------
        // 7

        private sealed class FakeRig
        {
            public readonly World World = new World();
            public readonly ManualClock Clock = new ManualClock();
            public readonly Connection Link;
            public readonly List<string> Statuses = new List<string>();

            public FakeRig()
            {
                details = new List<string>();
                Link = new Connection(World, Clock);
                Link.Detail += d => details.Add(d);
                Link.StatusChanged += () => Statuses.Add(Link.StatusLine);
            }

            public void Run(int ms)
            {
                for (int t = 0; t < ms; t += 10)
                {
                    Link.Tick();
                    Clock.NowMs += 10;
                }
            }
        }

        private static void LookingChecks()
        {
            var r = new FakeRig();
            r.Run(3000);
            Equal(Connection.LookingText, r.Link.StatusLine, "no ports at all");
            Check(details.Contains("Serial ports: none."), "Details says so");

            r = new FakeRig();
            r.World.Add("COM4", "USB Serial Device (COM4)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(5)));
            r.Run(3000);
            Equal(Connection.LookingText, r.Link.StatusLine, "a port with another name is not tried");
            Check(details.Any(d => d.Contains("COM4 \"USB Serial Device (COM4)\": passed over")), "Details lists it, and why");
            Equal(0, r.World.Opened.Count, "it was never opened");

            r = new FakeRig();
            r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Uv390)));
            r.Run(3000);
            Equal("Found a handheld (MD-UV380/UV390) on COM5. Still looking for the MD-9600.", r.Link.StatusLine, "the UV390 handheld");
            Equal(0, r.World.Opened.Count, "and the port is let go");

            r = new FakeRig();
            r.World.Add("COM6", "OpenGD77 (COM6)", World.Busy);
            r.Run(3000);
            Equal("The radio is there (COM6) but another program is using it. Close the CPS.", r.Link.StatusLine, "a port another program holds");

            r = new FakeRig();
            r.World.Add("COM8", "OpenGD77 (COM8)", (w, n) => new ScriptPort(w, n, Radios.Silent()));
            r.Run(3000);
            Equal("Something on COM8 looks like the radio but does not answer.", r.Link.StatusLine, "a port that says nothing");

            r = new FakeRig();
            r.World.Add("COM9", "OpenGD77 (COM9)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Md9600)));
            r.Run(3000);
            Equal("Found the MD-9600, but its firmware cannot talk to this program. It needs " + Connection.FirmwareNeeded +
                  ". On the radio now: 1a2b3c4, built 2026-12-05 14:30.", r.Link.StatusLine, "an MD-9600 that answers HELLO with '-'");
            Equal(0, r.World.Opened.Count, "and the port is let go");

            r = new FakeRig();
            r.World.Add("COM9", "OpenGD77 (COM9)", (w, n) => new ScriptPort(w, n, Radios.QuietAfterRead()));
            r.Run(3000);
            Check(r.Link.StatusLine.StartsWith("Found the MD-9600, but its firmware cannot talk", StringComparison.Ordinal), "an MD-9600 that does not answer HELLO at all");

            // Several at once: the line names the most telling.
            r = new FakeRig();
            r.World.Add("COM3", "OpenGD77 (COM3)", (w, n) => new ScriptPort(w, n, Radios.Silent()));
            r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Uv390)));
            r.World.Add("COM6", "OpenGD77 (COM6)", World.Busy);
            r.Run(3000);
            Equal("The radio is there (COM6) but another program is using it. Close the CPS.", r.Link.StatusLine, "busy outranks a handheld and a silent port");
            Check(details.Any(d => d.StartsWith("COM3", StringComparison.Ordinal)) && details.Any(d => d.StartsWith("COM5", StringComparison.Ordinal)), "Details has every one");

            r = new FakeRig();
            r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Uv390)));
            r.World.Add("COM9", "OpenGD77 (COM9)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Md9600)));
            r.Run(3000);
            Check(r.Link.StatusLine.StartsWith("Found the MD-9600", StringComparison.Ordinal), "old MD-9600 firmware outranks a handheld");

            // The list of ports is not repeated in Details every two seconds.
            r = new FakeRig();
            r.World.Add("COM4", "USB Serial Device (COM4)", (w, n) => new ScriptPort(w, n, Radios.Silent()));
            r.Run(10000);
            Equal(1, details.Count(d => d.StartsWith("Serial ports:", StringComparison.Ordinal)), "the port list goes to Details when it changes");
            r.World.Add("COM5", "OpenGD77 (COM5)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Uv390)));
            r.Run(3000);
            Equal(2, details.Count(d => d.StartsWith("Serial ports:", StringComparison.Ordinal)), "and again when it has");

            r = new FakeRig();
            r.World.ListFails = true;
            r.Run(3000);
            Equal(Connection.LookingText, r.Link.StatusLine, "listing the ports failing");
            Check(details.Any(d => d.StartsWith("Could not list the serial ports", StringComparison.Ordinal)), "is in Details");

            // With the USB KISS setting on, the radio may be part way through
            // sending a packet when the question goes, and the answer lands in
            // the middle of it. The rest of that packet, which has a '-' in it,
            // must not be taken for old firmware's answer to HELLO.
            r = new FakeRig();
            byte[] packet = Kiss.Encode(Kiss.CommandData, Ax25Frame.Build(Ax25Address.Parse("W7ABC-9"), "APRS", "WIDE1-1", "!4903.50N/07201.75W-Test").Encode());
            int cut = packet.Length - 8;
            r.World.Add("COM7", "OpenGD77 (COM7)", (w, n) => new ScriptPort(w, n, (port, data) =>
            {
                if (data[0] == (byte)'R')
                {
                    return packet.Take(cut).Concat(Radios.IdentityReply(5)).ToArray();
                }
                if (data[0] == 0xC0 && data[1] == Kiss.CommandCompanion)
                {
                    port.Later(Kiss.EncodeText("INFO v=1 fw=x call=KD7YCX ssid=9 path=WIDE1-1 freq=144390000 mode=FM heard=0 good=0 lost=0"), 50);
                    return packet.Skip(cut).ToArray();
                }
                return null;
            }, r.Clock));
            r.Run(1000);
            Equal("Connected: KD7YCX-9 on 144.390 MHz.", r.Link.StatusLine, "a packet cut by the answer to the read");

            var lone = new FakeRig();
            Check(!lone.Link.Send(Ax25Frame.Build(Ax25Address.Parse("KD7YCX"), "APOG77", "", "x")), "Send is refused when not connected");
        }

        // ------------------------------------------------------------------
        // 8

        private sealed class SimRig : IDisposable
        {
            public readonly RadioSim Sim;
            public readonly World World = new World();
            public readonly Connection Link;
            public readonly List<KeyValuePair<Ax25Frame, byte[]>> Heard = new List<KeyValuePair<Ax25Frame, byte[]>>();
            public readonly List<int?> HeardDbm = new List<int?>();   // Link.LastPacketDbm for each of Heard
            public readonly List<KeyValuePair<Ax25Frame, string>> Finished = new List<KeyValuePair<Ax25Frame, string>>();
            public readonly List<string> Statuses = new List<string>();
            public readonly Messenger Messages;
            public readonly List<ChatMessage> Arrived = new List<ChatMessage>();
            public readonly List<RadioMeter> Meters = new List<RadioMeter>();
            private int nextId;

            // Called in every step, after the link: what the window's thread
            // does with the link, such as the PTT key's talker.
            public Action EachStep;

            public SimRig(string binary)
            {
                details = new List<string>();
                Sim = new RadioSim(binary);
                Link = new Connection(World, new SimClock(Sim));
                Messages = new Messenger(new SimClock(Sim), (f, first) => Link.Send(f, first), () => MessageIds.ForNumber(nextId++), f => Link.Withdraw(f));
                Link.Detail += d => details.Add(d);
                Link.StatusChanged += () => Statuses.Add(Link.StatusLine);
                Link.PacketReceived += (f, b) => Heard.Add(new KeyValuePair<Ax25Frame, byte[]>(f, b));
                Link.PacketReceived += (f, b) => HeardDbm.Add(Link.LastPacketDbm);
                Link.SendFinished += (f, r) => Finished.Add(new KeyValuePair<Ax25Frame, string>(f, r));
                Link.PacketReceived += (f, b) => Messages.OnPacket(f);
                Link.SendFinished += (f, r) => Messages.OnSendFinished(f, r);
                Messages.Arrived += m => Arrived.Add(m);
                Link.MeterChanged += m => Meters.Add(m);
            }

            private void Step()
            {
                Link.Tick();
                EachStep?.Invoke();
                Messages.Me = (Link.State == LinkPhase.Connected && Link.Radio != null) ? Link.Radio.Address : null;
                if (Link.Radio != null)
                {
                    Messages.Path = Link.Radio.Path;
                }
                Messages.Tick();
                Sim.Run(10);
            }

            public void Plug(string portName)
            {
                World.Add(portName, "OpenGD77 (" + portName + ")", (w, n) => new SimRadioPort(Sim, w, n));
            }

            public void Run(int ms)
            {
                long end = Sim.Clock + ms;
                while (Sim.Clock < end)
                {
                    Step();
                }
            }

            public bool RunUntil(Func<bool> done, int ms)
            {
                long end = Sim.Clock + ms;
                while (!done() && Sim.Clock < end)
                {
                    Step();
                }
                return done();
            }

            public void Dispose()
            {
                Link.Close();
                Sim.Dispose();
            }
        }

        private static void Conversations(string binary)
        {
            using (var r = new SimRig(binary))
            {
                // A PC with a handheld, a port of another name and the radio.
                r.World.Add("COM1", "Communications Port (COM1)", (w, n) => new ScriptPort(w, n, Radios.Silent()));
                r.World.Add("COM3", "OpenGD77 (COM3)", (w, n) => new ScriptPort(w, n, Radios.WithoutLink(Radios.Uv390)));

                // DTMF the radio decodes before this program is there waits for it.
                var waited = new List<HeardCode>();
                Action<HeardCode> takeWaited = waited.Add;
                r.Link.CodeHeard += takeWaited;
                r.Sim.Set("rssi=-88");
                r.Sim.Code("dtmf:4711");
                r.Sim.Run(5000);
                r.Plug("COM7");

                Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "connects to the radio");
                r.RunUntil(() => waited.Count > 0, 1000);
                Check(waited.Count == 1 && waited[0].Text == "4711" && waited[0].Dbm == -88 && waited[0].Channel == "APRS" && DateTime.UtcNow - waited[0].StartUtc > TimeSpan.FromSeconds(7),
                      "DTMF decoded before the program was there comes with the connection, dated when it was heard (" + waited.Count + ")");
                r.Link.CodeHeard -= takeWaited;
                Equal("COM7", r.Link.PortName, "on its port");
                Check(r.Link.Identity != null && r.Link.Identity.IsMd9600, "which said it is an MD-9600");
                string me = r.Link.Radio?.CallWithSsid;
                Check(me != null && me.StartsWith("KK7TST", StringComparison.Ordinal), "the radio's callsign: " + me);
                Equal("Connected: " + me + " on APRS, 144.390 MHz.", r.Link.StatusLine, "the status line");
                Check(!r.World.Opened.Contains("COM3") && !r.World.Opened.Contains("COM1"), "only the radio's port stays open");
                Check(details.Any(d => d.StartsWith("COM3: an OpenGD77 MD-UV380/UV390", StringComparison.Ordinal)), "Details says what COM3 was");
                Ax25Address myAddress = r.Link.Radio?.Address;

                // A packet on the air reaches the PC, with the strength it came in at.
                r.Sim.Set("rssi=-97");
                r.Sim.Air("W7ABC-9>APRS,WIDE1-1:!4903.50N/07201.75W-Test 1");
                Check(r.RunUntil(() => r.Heard.Count == 1, 2000), "a packet heard on the air comes to the PC");
                Check(r.HeardDbm.Count == 1 && r.HeardDbm[0] == -97, "its signal came with it: " + string.Join(",", r.HeardDbm));
                Check(r.Link.LastPacketDbm == null, "the signal is the packet's alone");
                if (r.Heard.Count == 1)
                {
                    Ax25Frame f = r.Heard[0].Key;
                    Equal("W7ABC-9", f.Source.ToString(), "from");
                    Equal("!4903.50N/07201.75W-Test 1", f.InfoText, "what it said");
                    Equal("WIDE1-1", string.Join(",", f.Path.Select(p => p.ToString())), "its path");
                }

                // C0 and DB inside a packet heard.
                r.Heard.Clear();
                byte[] tricky = Encoding.Latin1.GetBytes("W7ABC-9>APRS:>odd À and Û bytes");
                r.Sim.Air(Encoding.Latin1.GetString(tricky));
                Check(r.RunUntil(() => r.Heard.Count == 1, 2000), "a packet with C0 and DB in it comes through");
                if (r.Heard.Count == 1)
                {
                    Check(Same(r.Heard[0].Key.Info, Encoding.Latin1.GetBytes(">odd À and Û bytes")), "byte for byte: " + Hex(r.Heard[0].Key.Info));
                }

                // A frame from the PC goes on the air as it was given.
                Ax25Frame msg = Ax25Frame.Build(myAddress, Aprs.ToCall, "WIDE1-1,WIDE2-1", Aprs.BuildMessage("W7ABC-9", "Hello from the PC", "A1"));
                Check(r.Link.Send(msg), "Send takes it");
                Check(r.RunUntil(() => r.Finished.Count == 1, 10000), "the radio answers for it");
                if (r.Finished.Count == 1)
                {
                    Equal("ok", r.Finished[0].Value, "it went");
                }
                Equal(1, r.Sim.OnAir.Count, "one transmission");
                if (r.Sim.OnAir.Count == 1)
                {
                    Check(Same(r.Sim.OnAir[0], msg.Encode()), "on the air byte for byte as the PC built it");
                    Equal(msg.ToString(), Ax25Frame.Decode(r.Sim.OnAir[0])?.ToString(), "as text");
                }

                // Two at once go one after the other; C0 and DB go through.
                r.Finished.Clear();
                r.Sim.OnAir.Clear();
                var odd = new Ax25Frame(Ax25Address.Parse(Aprs.ToCall), myAddress, null, new byte[] { (byte)'>', 0xC0, 0xDB, 0xC0, (byte)'x' });
                Ax25Frame second = Ax25Frame.Build(myAddress, Aprs.ToCall, "WIDE1-1", ">second");
                r.Link.Send(odd);
                r.Link.Send(second);
                Equal(2, r.Link.Waiting, "two waiting");
                Check(r.RunUntil(() => r.Finished.Count == 2, 20000), "both answered");
                Check(r.Finished.Count == 2 && r.Finished[0].Key == odd && r.Finished[1].Key == second, "in the order given");
                Check(r.Finished.All(p => p.Value == "ok"), "both went");
                Check(r.Sim.OnAir.Count == 2 && Same(r.Sim.OnAir[0], odd.Encode()) && Same(r.Sim.OnAir[1], second.Encode()), "both on the air, byte for byte");
                Equal(0, r.Link.Waiting, "nothing waiting");

                // The radio counts what it hears, and says so in INFO.
                Check(r.RunUntil(() => r.Link.Radio != null && r.Link.Radio.Heard >= 2, 12000), "INFO counts the packets heard: " + r.Link.Radio?.Text);

                // A DMR channel.
                r.Sim.Set("mode=DMR");
                Check(r.RunUntil(() => r.Link.StatusLine == "Connected. The radio is on a DMR channel. APRS needs an FM channel.", 3000), "the DMR line: " + r.Link.StatusLine);
                r.Finished.Clear();
                r.Link.Send(Ax25Frame.Build(myAddress, Aprs.ToCall, "", ">on DMR"));
                Check(r.RunUntil(() => r.Finished.Count == 1, 3000), "an answer on DMR");
                Check(r.Finished.Count == 1 && r.Finished[0].Value == "FM only", "refused: " + (r.Finished.Count > 0 ? r.Finished[0].Value : ""));
                r.Sim.Set("mode=FM");
                Check(r.RunUntil(() => r.Link.StatusLine == "Connected: " + me + " on APRS, 144.390 MHz.", 3000), "back on FM");

                // Another frequency.
                r.Sim.Set("freq=145050000");
                Check(r.RunUntil(() => r.Link.StatusLine == "Connected: " + me + " on APRS, 145.050 MHz.", 3000), "a new frequency: " + r.Link.StatusLine);
                r.Sim.Set("freq=144390000");
                r.Run(2000);

                // A busy channel: the radio waits 30 seconds, answering HELLO all
                // the while, and gives up.
                r.Finished.Clear();
                r.Sim.Set("busy=1");
                r.Link.Send(Ax25Frame.Build(myAddress, Aprs.ToCall, "", ">busy"));
                Check(r.RunUntil(() => r.Finished.Count == 1, 40000), "an answer after the wait");
                Check(r.Finished.Count == 1 && r.Finished[0].Value == "chan. busy", "the channel stayed busy: " + (r.Finished.Count > 0 ? r.Finished[0].Value : ""));
                Equal(LinkPhase.Connected, r.Link.State, "still connected after 30 seconds of waiting");
                r.Sim.Set("busy=0");

                // No callsign in the radio.
                r.Sim.Set("call=");
                Check(r.RunUntil(() => r.Link.Radio != null && !r.Link.Radio.HasCall, 12000), "INFO with no callsign");
                Check(r.Link.StatusLine.Contains("the radio has no callsign"), "says so: " + r.Link.StatusLine);
                r.Sim.Set("call=KK7TST");
                Check(r.RunUntil(() => r.Link.StatusLine == "Connected: " + me + " on APRS, 144.390 MHz.", 12000), "and the callsign back");

                // Two minutes with nothing happening: the link stays up.
                int before = details.Count(d => d.StartsWith("Link lost", StringComparison.Ordinal));
                r.Run(120000);
                Equal(LinkPhase.Connected, r.Link.State, "connected after two quiet minutes");
                Equal(before, details.Count(d => d.StartsWith("Link lost", StringComparison.Ordinal)), "never lost on the way");

                // The cable is pulled while a frame waits; the radio comes back
                // on another port.
                r.Finished.Clear();
                r.Sim.Set("busy=1");
                Ax25Frame stuck = Ax25Frame.Build(myAddress, Aprs.ToCall, "", ">stuck");
                Ax25Frame queued = Ax25Frame.Build(myAddress, Aprs.ToCall, "", ">queued");
                r.Link.Send(stuck);
                r.Link.Send(queued);
                r.Run(1000);
                r.World.SetPresent("COM7", false);
                r.Run(100);
                Equal(LinkPhase.Looking, r.Link.State, "the link is lost when the cable is pulled");
                Check(r.Statuses.Contains(Connection.LookingText) && !r.Link.StatusLine.StartsWith("Connected", StringComparison.Ordinal), "and the line no longer says Connected: " + r.Link.StatusLine);
                Check(r.Finished.Count == 2 && r.Finished.All(p => p.Value == "link lost"), "both frames are answered: link lost");
                Check(!r.World.Opened.Contains("COM7"), "the port is let go");
                r.Sim.Set("busy=0");
                r.Run(5000);
                Equal(LinkPhase.Looking, r.Link.State, "still looking with the radio gone");
                r.Plug("COM12");
                Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "found again on another port, untouched");
                Equal("COM12", r.Link.PortName, "the new port's name");

                // The port leaves the list but still answers (Windows can be slow
                // to fail a read).
                r.World.SetPresent("COM12", false);
                r.Run(100);
                Equal(LinkPhase.Looking, r.Link.State, "the port gone from the list ends the link");
                r.World.SetPresent("COM12", true);
                Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "and it comes back");

                // The radio stops answering, the port stays: two HELLOs unanswered.
                r.World.RadioMute = true;
                Check(r.RunUntil(() => r.Link.State == LinkPhase.Looking, 30000), "the link is lost when HELLO goes unanswered");
                Check(details.Any(d => d == "Link lost: the radio stopped answering HELLO."), "Details says why");
                r.Run(3000);
                Equal("Something on COM12 looks like the radio but does not answer.", r.Link.StatusLine, "a radio that does not answer");
                r.World.RadioMute = false;
                Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected, 5000), "and back when it answers again");

                ChannelConversation(r);
                ScanConversation(r);
                SettingsConversation(r);
                MessageConversation(r);
                SoundConversation(r);
                TalkConversation(r);
                SweepConversation(r);
                CrossbandConversation(r);
                DecodeConversation(r);
                SatConversation(r);
                CodeConversation(r);
                DmrConversation(r);
                DmrTextConversation(r);
                MeterConversation(r); // the last: it ends by closing the program's end of the link

                Check(r.Sim.Errors.Count == 0, "no errors inside the simulated radio: " + string.Join("; ", r.Sim.Errors) + "\n" + r.Sim.Stderr);
            }
        }

        // ------------------------------------------------------------------

        private static string FindRoot()
        {
            string given = Environment.GetEnvironmentVariable("OPENGD77_FIRMWARE");
            if (!string.IsNullOrEmpty(given) && File.Exists(Path.Combine(given, "md9600", "Makefile")))
            {
                return given;
            }
            foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            {
                for (DirectoryInfo d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    if (File.Exists(Path.Combine(d.FullName, "md9600", "Makefile")))
                    {
                        return d.FullName;
                    }
                }
            }
            return null;
        }

        private static string BuildRadioSim(string root)
        {
            var start = new ProcessStartInfo("make", "-C \"" + Path.Combine(root, "md9600") + "\" radiosim")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (Process p = Process.Start(start))
            {
                string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                {
                    Console.WriteLine(output);
                    return null;
                }
            }
            string bin = Path.Combine(root, "md9600", "hosttest", "build", "radiosim");
            return File.Exists(bin) ? bin : null;
        }
    }
}
