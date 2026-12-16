// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// Section 8: positions in every APRS format, weather, distance and direction.
// Every expected value below was worked out by hand from the APRS 1.0.1 spec
// (the working is in the comment above it), not taken from what the code
// printed. Minutes become degrees as deg + min/60; knots become km/h by 1.852,
// feet metres by 0.3048, mph km/h by 1.609344. Most packets are compared whole,
// as one line (see Line below), so that a failure shows every field at once.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static class PositionTests
    {
        public static void Run()
        {
            PlainPositions();
            CompressedPositions();
            MicEPositions();
            ObjectsAndItems();
            WeatherReports();
            OtherKinds();
            BrokenPackets();
            Distances();
            VoiceFrequencies();
            Beacons();
        }

        // ------------------------------------------------------------------

        private static void PlainPositions()
        {
            // Lat 49 03.50 N = 49 + 3.5/60 = 49.058333; lon 072 01.75 W = -(72 +
            // 1.75/60) = -72.029167. Then 088/036: course 88, 36 knots = 66.672
            // km/h. /A=001234: 1234 ft = 376.1232 m, taken out of the comment.
            Expect("APRS", "!4903.50N/07201.75W>088/036/A=001234Going home",
                "Position 49.058333 -72.029167 /> course 88 speed 66.67 alt 376.1 \"Going home\"", "plain with course, speed, altitude");

            // From the air. 33 40.03 N = 33.667167; 114 03.53 W = -114.058833.
            // Table S is an overlay on the digipeater symbol #. PHG5760 and the /
            // after it are codes, not words.
            Expect("APRS", "!3340.03NS11403.53W#PHG5760/W2,AZn/Guadalupe Peak.",
                "Position 33.667167 -114.058833 S# \"W2,AZn/Guadalupe Peak.\"", "PHG digipeater with an overlay");

            // South and east: 33 51.57 S = -33.8595; 151 12.56 E = 151.209333.
            // /A=000150 at the end: 150 ft = 45.72 m.
            Expect("APRS", "=3351.57S/15112.56E-Sydney QTH /A=000150",
                "Position -33.859500 151.209333 /- alt 45.7 \"Sydney QTH\"", "south and east");

            // Ambiguity 2: "3340.  " hides the tenths and hundredths, so the
            // middle is 33 40.50 = 33.675; 114 03.50 = -114.058333.
            Expect("APRS", "!3340.  N/11403.  W-", "Position 33.675000 -114.058333 /- amb 2 \"\"", "ambiguity 2");
            // Ambiguity 4: "33  .  " leaves the whole degree: 33 30 = 33.5, 114 30 = -114.5.
            Expect("APRS", "!33  .  N/114  .  W-", "Position 33.500000 -114.500000 /- amb 4 \"\"", "ambiguity 4");
            // A digit to the right of a blank is not ambiguity, it is broken.
            Expect("APRS", "!3340. 5N/11403.53W-", "Position no position \"\"", "a blank with a digit after it");

            // @ with a local DDHHMM/ time, the alternate table.
            Expect("APRS", "@092345/4903.50N\\07201.75W-Home", "Position 49.058333 -72.029167 \\- \"Home\"", "timestamped @");

            // From the air, HHMMSSh time. 33 32.37 N = 33.5395; 112 01.82 W =
            // -112.030333. 317/000: course 317, speed 0.
            Expect("APRS", "/040045h3332.37N/11201.82Wk317/000Jon's Mobile Lab",
                "Position 33.539500 -112.030333 /k course 317 speed 0.00 \"Jon's Mobile Lab\"", "HHMMSSh time, course and speed");

            // From the air: text right after the symbol is kept as it is.
            // 32 19.65 N = 32.3275; 111 06.27 W = -111.1045.
            Expect("APRS", "/060356z3219.65N/11106.27W#DMR RPTR  447.500 -5 CC1 TS1&2  2M RPTR 145.180 -600",
                "Position 32.327500 -111.104500 /# \"DMR RPTR  447.500 -5 CC1 TS1&2  2M RPTR 145.180 -600\"", "repeater comment kept");

            Expect("APRS", "!4903.50N/07201.75W#RNG0050 digi", "Position 49.058333 -72.029167 /# \"digi\"", "RNG taken out");
            // Base-91 telemetry: |#%!!| is a sequence and one channel, 4 characters.
            Expect("APRS", "!4903.50N/07201.75W>Hi |#%!!|", "Position 49.058333 -72.029167 /> \"Hi\"", "base-91 telemetry taken out");
        }

        private static void CompressedPositions()
        {
            // The spec's own example. Lat "5L!!": 20*91^3 + 43*91^2 + 0 + 0 =
            // 15427503; 90 - 15427503/380926 = 90 - 40.5 = 49.5. Lon "<*e7": 27*91^3
            // + 9*91^2 + 68*91 + 22 = 20427156; 190463 * 107.25 = 20427156.75, so
            // -180 + 20427156/190463 = -72.75 - 0.75/190463 = -72.750004.
            // cs "7P": course (55-33)*4 = 88; speed 1.08^(80-33) - 1 = 36.232 knots
            // = 67.10 km/h. T '[' = 58 = 111010b: bits 4-3 are 11 (RMC), not GGA.
            Expect("APRS", "=/5L!!<*e7>7P[", "Position 49.500000 -72.750004 /> course 88 speed 67.10 \"\"", "compressed");

            // The spec's altitude example: cs "S]" = (83-33)*91 + (93-33) = 4610;
            // T 'S' = 50 = 110010b, bits 4-3 are 10 (GGA): 1.002^4610 = 10004.5 ft
            // = 3049.4 m, and no course or speed.
            Expect("APRS", "=/5L!!<*e7OS]S", "Position 49.500000 -72.750004 /O alt 3049.4 \"\"", "compressed with GGA altitude");

            // Overlay digit 0 sent as 'a'; c is a space, so no course or speed;
            // PHG at the start of the comment.
            Expect("APRS", "!a5L!!<*e7#  TPHG5132 igate", "Position 49.500000 -72.750004 0# \"igate\"", "compressed overlay a-j, PHG");
        }

        private static void MicEPositions()
        {
            // Destination SS4PPS: S=3 (standard 1), S=3 (standard 1), 4 (0), P=0
            // and North, P=0 and +100 longitude, S=3 and West. Lat 33 40.03 N =
            // 33.667167; message bits 110 = En route.
            // Info: '(' 40-28 = 12, +100 = 112 deg; 'Y' 89-28 = 61, -60 = 1 min;
            // 'n' 110-28 = 82 hundredths: 112 01.82 W = -112.030333.
            // 'n' SP = 82, 'P' DC = 52, 'O' SE = 51: speed 820 + 5 = 825 - 800 =
            // 25 knots = 46.3 km/h; course 2*100 + 51 = 251.
            // ] first and = last: a Kenwood TM-D710. "86}: 1*8281 + 23*91 + 21 -
            // 10000 = 395 m. Through a frame, for the destination.
            var frame = Ax25Frame.Build(Ax25Address.Parse("W7ABC-9"), "SS4PPS", "WIDE1-1", "`(YnnPO>/]\"86}Hello=");
            Program.Equal("Position 33.667167 -112.030333 /> course 251 speed 46.30 alt 395.0 [En route] \"Hello\"",
                Line(AprsDecoded.Parse(frame)), "Mic-E Kenwood TM-D710 with altitude");

            // Destination SUQQYP: 3, 5, 1 all standard (111 = Off duty); Q=1 North;
            // Y=9 and +100; P=0 West. Lat 35 11.90 N = 35.198333.
            // ''' 39-28 = 11 +100 = 111 deg; 'C' 67-28 = 39 min; '$' 36-28 = 8:
            // 111 39.08 W = -111.651333. 'l' SP 80, ' ' DC 4, 'v' SE 90: speed 800
            // + 0 - 800 = 0; course 4*100 + 90 - 400 = 90.
            // ` first and _" last: a Yaesu FTM-350.
            Expect("SUQQYP", "`'C$l v[/`On the road_\"",
                "Position 35.198333 -111.651333 /[ course 90 speed 0.00 [Off duty] \"On the road\"", "Mic-E Yaesu FTM-350");

            // Destination DD51U7: D=3 custom 1, D=3 custom 1, 5 (0): custom 110 =
            // Custom 1. 1 = South, U=5 and +100, 7 = East. Lat 33 51.57 S = -33.8595.
            // 'O' 79-28 = 51 +100 = 151 deg; '(' 40-28 = 12 min; 'T' 84-28 = 56:
            // 151 12.56 E = 151.209333. 'm' SP 81, '0' DC 20, ')' SE 13: speed 810
            // + 2 - 800 = 12 knots = 22.224 km/h; course 0*100 + 13 = 13.
            Expect("DD51U7", "`O(Tm0)j/G'day",
                "Position -33.859500 151.209333 /j course 13 speed 22.22 [Custom 1] \"G'day\"", "Mic-E south and east, past 100 E");

            // Destination SJ4TZZ: S=3 standard, J=9 custom, 4: a mix, Unknown. T=4
            // North; Z blank and +100; Z blank and West. Lat 39 44.__: ambiguity 2,
            // the middle 39 44.50 = 39.741667.
            // 'q' 113-28 = 85 +100 = 185, -80 = 105 deg; 'Z' 90-28 = 62 - 60 = 2;
            // '=' 61-28 = 33: 105 02.33, as vague as the latitude: 105 02.50 W =
            // -105.041667. 'l' SP 80, ' ' DC 4, 0x1C SE 0: speed 0; course 400 -
            // 400 = 0, which is "not known".
            Expect("SJ4TZZ", "`qZ=l \u001c-/",
                "Position 39.741667 -105.041667 /- speed 0.00 amb 2 [Unknown] \"\"", "Mic-E ambiguity, mixed message bits, 100-109 W");

            // Destination 332564: all digits, message 000 = Emergency!; 5 = South,
            // 6 no offset, 4 East. Lat 33 25.64 S = -33.427333; lon 12 01.82 E.
            Expect("332564", "`(YnnPO>/",
                "Position -33.427333 12.030333 /> course 251 speed 46.30 [Emergency!] \"\"", "Mic-E emergency");

            // From the air, with a made-up destination: only what the information
            // field holds is checked. '"83}': 1*8281 + 23*91 + 18 - 10000 = 392 m.
            // 'l' SP 80, ' ' DC 4, '.' SE 18: speed 0, course 418 - 400 = 18.
            AprsDecoded d = AprsDecoded.Parse("S32U6T", "`(6.l .&/]\"83}Greetings from Arizona!=");
            Program.Check(d.Comment == "Greetings from Arizona!" && d.Position != null && d.Position.AltitudeM == 392 && d.Position.CourseDeg == 18,
                "Mic-E from the air: \"Greetings from Arizona!\", 392 m, course 18; got " + Line(d));

            // Other radios' marks.
            Expect("SS4PPS", "`(YnnPO>/'Tiny tracker|3",
                "Position 33.667167 -112.030333 /> course 251 speed 46.30 [En route] \"Tiny tracker\"", "Mic-E Byonics TinyTrack3 marks");
            Program.Equal("Mobile", AprsDecoded.Parse("SS4PPS", "`(YnnPO>/>Mobile^").Comment, "Mic-E Kenwood TH-D74 marks");
            Program.Equal("text", AprsDecoded.Parse("SS4PPS", "`(YnnPO>/'1A2Btext").Comment, "Mic-E old two-channel hex telemetry");

            // A destination that cannot be Mic-E: D is not allowed in place 4.
            Expect("ABCDEF", "`(YnnPO>/", "Position no position \"\"", "Mic-E with a bad destination");
            Expect("S32U", "`(YnnPO>/", "Position no position \"\"", "Mic-E with a short destination");
        }

        private static void ObjectsAndItems()
        {
            // The spec's object example: the same position as the first plain one.
            Expect("APRS", ";LEADER   *092345z4903.50N/07201.75W>088/036",
                "Object 49.058333 -72.029167 /> course 88 speed 66.67 live \"LEADER\" \"\"", "object");
            Expect("APRS", ";LEADER   _092345z4903.50N/07201.75W>",
                "Object 49.058333 -72.029167 /> killed \"LEADER\" \"\"", "killed object");
            // A compressed object: the spec's 49.5 N 72.75 W.
            Expect("APRS", ";MOBILE   *092345z/5L!!<*e7>7P[Moving",
                "Object 49.500000 -72.750004 /> course 88 speed 67.10 live \"MOBILE\" \"Moving\"", "compressed object");

            // The spec's item example.
            Expect("APRS", ")AID #2!4903.50N/07201.75WA", "Item 49.058333 -72.029167 /A live \"AID #2\" \"\"", "item");
            Expect("APRS", ")AID #2_4903.50N/07201.75WAFirst aid", "Item 49.058333 -72.029167 /A killed \"AID #2\" \"First aid\"", "killed item");
        }

        private static void WeatherReports()
        {
            // The spec's positionless example: wind from 220 at 4 mph, gusts 5,
            // 77 F, no rain, humidity 50%, 990.0 mb; "wRSW" is the software and
            // station type.
            AprsDecoded d = Expect("APRS", "_10090556c220s004g005t077r000p000P000h50b09900wRSW", "Weather no position \"wRSW\"", "positionless weather");
            Program.Equal("dir 220 wind 4 gust 5 temp 77 rain 0.00/0.00/0.00 humidity 50 pressure 990.0", Line(d.Weather), "positionless weather: values");

            // Dots for what is not known; t-05 below zero; h00 means 100%.
            d = AprsDecoded.Parse("APRS", "_12051530c...s...g...t-05h00b.....");
            Program.Equal("temp -5 humidity 100", Line(d.Weather), "weather: dots, t-05 and h00");

            // From the air: a weather station's position. 35 13.82 N = 35.230333;
            // 111 49.33 W = -111.822167. 000/000 wind, g000 gust, t030 30 F, r000
            // 0.00 in, p001 0.01 in, P001 0.01 in, h76 76%, b10215 1021.5 mb, L000.
            // The wind is not a course.
            d = Expect("APRS", "@060353z3513.82N/11149.33W_000/000g000t030r000p001P001h76b10215L000.DsVP",
                "Weather 35.230333 -111.822167 /_ \".DsVP\"", "weather station");
            Program.Equal("dir 0 wind 0 gust 0 temp 30 rain 0.00/0.01/0.01 humidity 76 pressure 1021.5 light 0", Line(d.Weather), "weather station: values");
            Program.Equal("30 °F, wind calm, humidity 76%, 1021.5 mb, 0.01 in rain since midnight", (d.Weather != null) ? d.Weather.Summary(false) : "no weather", "weather station: summary");

            // From the air: the weather symbol and nothing else.
            d = Expect("APRS", "!3608.17N/11114.52W_NWS Tuba City", "Weather 36.136167 -111.242000 /_ \"NWS Tuba City\"", "weather symbol alone");
            Program.Check(d.Weather == null, "weather symbol alone: no weather values");

            // Compressed: the wind is in cs, 88 degrees at 36.232 knots = 41.70 mph.
            d = Expect("APRS", "@092345z/5L!!<*e7_7P[g005t077r000p000P000h50b09900wRSW",
                "Weather 49.500000 -72.750004 /_ \"wRSW\"", "compressed weather station");
            Program.Equal("dir 88 wind 41.7 gust 5 temp 77 rain 0.00/0.00/0.00 humidity 50 pressure 990.0", Line(d.Weather), "compressed weather: values");

            // Summary: 30 F = (30-32)*5/9 = -1.1 C; 5 mph = 8.0 km/h; 12 mph = 19.3 km/h.
            var w = new AprsWeather { WindDirDeg = 180, WindMph = 5, GustMph = 12, TempF = 30, HumidityPct = 76, PressureMb = 1021.5 };
            Program.Equal("30 °F, wind S 5 mph gusting 12, humidity 76%, 1021.5 mb", w.Summary(false), "summary");
            Program.Equal("-1 °C, wind S 8 km/h gusting 19, humidity 76%, 1021.5 hPa", w.Summary(true), "summary, metric");
            // 0.12 in = 3.048 mm.
            w = new AprsWeather { WindMph = 0, RainLastHourIn = 0.12 };
            Program.Equal("wind calm, 3.0 mm rain last hour", w.Summary(true), "summary: calm and raining, metric");
            Program.Equal("", new AprsWeather().Summary(false), "summary of nothing");
        }

        private static void OtherKinds()
        {
            Expect("APRS", ">092345zNet Control Center", "Status no position \"Net Control Center\"", "status without its time");
            Expect("APRS", ">On my way home", "Status no position \"On my way home\"", "status that has no time");

            AprsDecoded d = AprsDecoded.Parse("APRS", ":KD7YCX-9 :Hello there{12");
            Program.Check(d.Kind == "Message" && d.Comment == "Hello there" && d.Addressee == "KD7YCX-9", "message: " + Line(d));
            Expect("APRS", ":KD7YCX   :ack12", "Message no position \"ack 12\"", "acknowledgement");
            Expect("APRS", "T#005,199,000,255,073,123,01101001", "Telemetry no position \"\"", "telemetry");

            // Third party: what is inside, with the inner destination for Mic-E.
            Expect("APRS", "}W7ABC-9>APRS,TCPIP,KD7YCX*:!4903.50N/07201.75W>Hi", "Position 49.058333 -72.029167 /> \"Hi\"", "third party");
            Expect("APRS", "}W7ABC-9>SS4PPS-2,TCPIP,W7XYZ*:`(YnnPO>/]\"86}Hello=",
                "Position 33.667167 -112.030333 /> course 251 speed 46.30 alt 395.0 [En route] \"Hello\"", "third party Mic-E, inner destination");

            // Raw GPS. 33 49.4302 N = 33.823837; 117 00.3721 W = -117.006202;
            // 43.022 knots = 79.677 km/h; course 89.3 rounds to 89. Checksum 52
            // worked out by XOR over the characters between $ and *. No symbol:
            // the plain dot.
            Expect("APRS", "$GPRMC,063909,A,3349.4302,N,11700.3721,W,43.022,89.3,291099,13.6,E*52",
                "Position 33.823837 -117.006202 // course 89 speed 79.68 \"\"", "NMEA RMC");
            // 48 07.038 N = 48.1173; 011 31.000 E = 11.516667; 545.4 m.
            Expect("APRS", "$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*47",
                "Position 48.117300 11.516667 // alt 545.4 \"\"", "NMEA GGA");
            Expect("APRS", "$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*48",
                "Other no position \"$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*48\"", "NMEA with a wrong checksum");

            Expect("APRS", "<IGATE,MSG_CNT=0", "Other no position \"<IGATE,MSG_CNT=0\"", "other: the field as it is");
        }

        private static void BrokenPackets()
        {
            Program.Equal("Empty", AprsDecoded.Parse(null, null).Kind, "null: empty");
            Program.Equal("Empty", AprsDecoded.Parse("", "").Kind, "nothing: empty");
            Program.Equal("Empty", AprsDecoded.Parse((Ax25Frame)null).Kind, "null frame: empty");

            string[] noPosition =
            {
                "!", "!4903", "!4903.50N/07201.75", "!garbage here, nothing to see", "=/5L!!<*e7", "@092345z", "/", "`",
                "`(YnnPO>", "'", ";", ";LEADER   *", ")A!", ")", "_", "$GPRMC", "$GPRMC,,V,,,,,,,,,,N*53",
                "!99  .  N/07201.75W>", "!4903.50X/07201.75W>",
            };
            string wrong = "";
            foreach (string info in noPosition)
            {
                AprsDecoded d = AprsDecoded.Parse("SS4PPS", info);
                if (d == null || d.Position != null || d.Comment == null)
                {
                    wrong += " \"" + info + "\"";
                }
            }
            Program.Check(wrong == "", noPosition.Length + " broken packets give no position; wrong:" + wrong);
            Program.Check(AprsDecoded.Parse("SS4PPS", "`(YnnPO>/").Position != null, "Mic-E nine bytes and no text is enough");
            Program.Equal("Third party", AprsDecoded.Parse(null, "}junk").Kind, "third party that is not one");
            Program.Equal("Message", AprsDecoded.Parse(null, ":short").Kind, "message that is not one");

            // Every packet above cut short at every length, with characters
            // changed at random, and random noise: none of it may throw.
            string[] samples =
            {
                "!4903.50N/07201.75W>088/036/A=001234Going home", "!3340.03NS11403.53W#PHG5760/W2,AZn/Guadalupe Peak.",
                "!33  .  N/114  .  W-", "@060353z3513.82N/11149.33W_000/000g000t030r000p001P001h76b10215L000.DsVP",
                "=/5L!!<*e7>7P[", "=/5L!!<*e7OS]S", "@092345z/5L!!<*e7_7P[g005t077r000p000P000h50b09900wRSW",
                "`(YnnPO>/]\"86}Hello=", "`'C$l v[/`On the road_\"", "`qZ=l \u001c-/", "`(YnnPO>/'1A2Btext",
                ";LEADER   *092345z4903.50N/07201.75W>088/036", ")AID #2!4903.50N/07201.75WA",
                "_10090556c220s004g005t077r000p000P000h50b09900wRSW", ">092345zNet Control Center", ":KD7YCX-9 :Hello there{12",
                "}W7ABC-9>SS4PPS-2,TCPIP,W7XYZ*:`(YnnPO>/]\"86}Hello=", "}A>B:}C>D:}E>F:}G>H:!4903.50N/07201.75W>",
                "$GPRMC,063909,A,3349.4302,N,11700.3721,W,43.022,89.3,291099,13.6,E*52", "!4903.50N/07201.75W>Hi |#%!!|/A=-00012",
            };
            string[] destinations = { "SS4PPS", "SJ4TZZ", "ZZZZZZ", "LLLLLL", "AAAAAA", "S32U", "", null };
            var random = new Random(9600);
            var tries = new List<string>();
            foreach (string s in samples)
            {
                for (int n = 0; n <= s.Length; n++)
                {
                    tries.Add(s.Substring(0, n));
                }
                for (int k = 0; k < 200; k++)
                {
                    char[] c = s.ToCharArray();
                    for (int changes = random.Next(1, 4); changes > 0; changes--)
                    {
                        c[random.Next(c.Length)] = (random.Next(10) == 0) ? '�' : (char)random.Next(0, 128);
                    }
                    tries.Add(new string(c));
                }
            }
            const string likely = "!=/@`';)_>:T}$0123456789.NSEW _/\\|{}\"";
            for (int k = 0; k < 3000; k++)
            {
                char[] c = new char[random.Next(0, 60)];
                for (int i = 0; i < c.Length; i++)
                {
                    c[i] = (random.Next(2) == 0) ? likely[random.Next(likely.Length)] : (char)random.Next(0, 128);
                }
                tries.Add(new string(c));
            }

            string thrown = null;
            foreach (string info in tries)
            {
                string destination = destinations[random.Next(destinations.Length)];
                try
                {
                    AprsDecoded d = AprsDecoded.Parse(destination, info);
                    if (d == null || d.Kind == null || d.Comment == null)
                    {
                        thrown = thrown ?? ("a null result or field for \"" + info + "\"");
                    }
                    else if (d.Weather != null)
                    {
                        d.Weather.Summary(true);
                    }
                }
                catch (Exception e)
                {
                    thrown = thrown ?? (e.GetType().Name + " on \"" + info + "\" to " + (destination ?? "null") + ": " + e.Message);
                }
            }
            Program.Check(thrown == null, tries.Count + " broken packets read without an exception: " + (thrown ?? "none"));
        }

        // The voice frequency a station names (VoiceChannel), as the APRS
        // frequency spec writes it and as people write it.
        private static void VoiceFrequencies()
        {
            // A DCS code's other name: inverted, it is another code upright.
            Program.Equal("D047I", VoiceChannel.DcsSameAs("D023"), "DCS 023 is 047 inverted on the air");
            Program.Equal("D023", VoiceChannel.DcsSameAs("D047I"), "and 047 inverted is 023");
            Program.Equal("D244I", VoiceChannel.DcsSameAs("D025"), "DCS 025 is 244 inverted");
            Program.Equal("D532I", VoiceChannel.DcsSameAs("D343"), "DCS 343 is 532 inverted, not the list's 345");
            Program.Equal("", VoiceChannel.DcsSameAs("D172I"), "DCS 172 inverted is no code of the list upright");
            Program.Equal("", VoiceChannel.DcsSameAs("1000"), "a PL tone has no other name");

            VoiceChannel v = VoiceChannel.Find("145.310MHz C107 -060 Back in Q_%", 144390000);
            Program.Check(v != null && v.RxHz == 145310000 && v.TxHz == 144710000 && v.TxTone == "1072" && v.RxTone == "1072" && v.Mode == "FMW" && !v.ShiftAssumed,
                  "the spec's repeater: " + (v == null ? "none" : v.Text));
            Program.Equal("145.310 MHz FMW, -600 kHz, tone 107.2 Hz both ways", v == null ? "" : v.Text, "what the card says");
            v = VoiceChannel.Find("442.440MHz T107 -500 Repeater", 0);
            Program.Check(v != null && v.TxHz == 437440000 && v.TxTone == "1072" && v.RxTone == "0", "T, 5 MHz down: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("146.52 MHz Enroute Alabama", 0);
            Program.Check(v != null && v.RxHz == 146520000 && v.TxHz == 146520000 && v.TxTone == "0", "simplex: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("146.940MHz T162 R40m Phoenix", 0);
            Program.Check(v != null && v.TxHz == 146340000 && v.ShiftAssumed && v.TxTone == "1622", "no shift: the band plan's: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("146.805MHz D023 R25k", 0);
            Program.Check(v != null && v.TxTone == "D023" && v.RxTone == "0", "DCS: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("145.50 MHz t077 Simplex", 0);
            Program.Check(v != null && v.Mode == "FMN" && v.TxTone == "770" && v.TxHz == 145500000, "narrow, 77.0 Hz: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("147.200MHz Toff -000 forced simplex", 0);
            Program.Check(v != null && v.TxHz == 147200000 && v.TxTone == "0", "Toff -000: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("Mobile, monitoring 446.000 and 146.52", 0);
            Program.Check(v != null && v.RxHz == 446000000, "a frequency in the words, no MHz: " + (v == null ? "none" : v.Text));
            Program.Check(VoiceChannel.Find("144.390MHz iGate, 145.825 too", 0) == null, "APRS frequencies are not voice ones");
            Program.Check(VoiceChannel.Find("446.500MHz D-STAR>W7XYZ  B", 0) == null, "a D-STAR repeater is left alone");
            Program.Check(VoiceChannel.Find("3324.51N/11203.12W, 1450 ft, 12.5 V", 0) == null, "figures that are not a frequency");
            v = VoiceChannel.Find("DMR RPTR 447.500 -5 CC1 TS1&2 2M RPTR 145.180 -600, PL103.5", 144390000);
            Program.Check(v != null && v.Dmr && v.RxHz == 447500000 && v.TxHz == 442500000 && v.ColourCode == 1 && v.Slot == 1 && !v.ShiftAssumed,
                  "a DMR repeater, DMR before the frequency: " + (v == null ? "none" : v.Text));
            Program.Equal("447.500 MHz DMR, -5 MHz, CC1, TS1", v == null ? "" : v.Text, "what the card says of a DMR repeater");
            v = VoiceChannel.Find("2M RPTR 145.180 -600, PL103.5", 0);
            Program.Check(v != null && !v.Dmr && v.TxHz == 144580000 && v.TxTone == "1035", "-600 on 2 m is 600 kHz, PL is a tone: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("446.075MHz DMR CC 3 TS2", 0);
            Program.Check(v != null && v.Dmr && v.ColourCode == 3 && v.Slot == 2 && v.TxHz == 446075000, "DMR after the frequency, CC 3: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("146.520MHz then 147.320MHz T100", 146520000);
            Program.Check(v != null && v.RxHz == 147320000 && v.TxHz == 147920000 && v.TxTone == "1000", "the one it was heard on passed over: " + (v == null ? "none" : v.Text));
            v = VoiceChannel.Find("446.300MHz C123 -500 FreedomNet Repeater Organization_5", 144390000);
            Program.Check(v != null && v.TxHz == 441300000 && v.TxTone == "1230" && v.RxTone == "1230", "C123 -500: " + (v == null ? "none" : v.Text));
            string[,] tones =
            {
                { "147.240MHz T104 +060", "1035" },        // rounded, not cut: 103.5
                { "147.240MHz T72", "719" },                // 71.9
                { "147.240MHz PL 104", "1035" },
                { "147.240MHz Tone: 100", "1000" },
                { "147.240MHz PL=100.0", "1000" },
                { "147.240MHz 162.2", "1622" },             // a bare tone
                { "147.240 + 100.0Hz", "1000" },
                { "147.240MHz T123.0Hz", "1230" },
                { "147.240MHz pl 131.8", "1318" },
                { "147.240MHz DCS 023", "D023" },
            };
            for (int i = 0; i < tones.GetLength(0); i++)
            {
                v = VoiceChannel.Find(tones[i, 0], 0);
                Program.Equal(tones[i, 1], v == null ? "none" : v.TxTone, "the tone in \"" + tones[i, 0] + "\"");
            }
            v = VoiceChannel.Find("147.240MHz pl 131.8", 0);
            Program.Check(v != null && v.Mode == "FMW", "pl in small letters is not narrow FM");
            v = VoiceChannel.Find("147.240MHz 100 watts", 0);
            Program.Check(v != null && v.TxTone == "0", "a bare 100 is not a tone: " + (v == null ? "none" : v.Text));
        }

        private static void Distances()
        {
            // Phoenix 33.4484 N 112.0740 W to Flagstaff 35.1983 N 111.6513 W.
            // Haversine with R 6371.0 km gives 198.41 km; as a check on a flat map,
            // 1.7499 deg of latitude * 111.2 = 194.6 km and 0.4227 deg of longitude
            // * cos(34.3) * 111.2 = 38.8 km make sqrt(194.6^2 + 38.8^2) = 198.4 km.
            // Bearing atan2(sin dl cos p2, cos p1 sin p2 - sin p1 cos p2 cos dl) =
            // 11.16 deg: north (N runs to 11.25). Back the other way, 191.40.
            Near(198.4, Geo.DistanceKm(33.4484, -112.0740, 35.1983, -111.6513), 1.0, "Phoenix to Flagstaff km");
            double bearing = Geo.BearingDeg(33.4484, -112.0740, 35.1983, -111.6513);
            Near(11.16, bearing, 0.1, "Phoenix to Flagstaff bearing");
            Program.Equal("N", Geo.Compass(bearing), "Phoenix to Flagstaff: north");
            Near(191.40, Geo.BearingDeg(35.1983, -111.6513, 33.4484, -112.0740), 0.1, "Flagstaff to Phoenix bearing");
            // London 51.5074 N 0.1278 W to Paris 48.8566 N 2.3522 E: 343.6 km at
            // 148.1 deg, which is SSE (146.25 to 168.75).
            Near(343.6, Geo.DistanceKm(51.5074, -0.1278, 48.8566, 2.3522), 1.0, "London to Paris km");
            Program.Equal("SSE", Geo.Compass(Geo.BearingDeg(51.5074, -0.1278, 48.8566, 2.3522)), "London to Paris: SSE");
            Near(0, Geo.DistanceKm(33.4484, -112.0740, 33.4484, -112.0740), 0.000001, "no distance to itself");

            Program.Equal("N", Geo.Compass(0), "compass 0");
            Program.Equal("NNE", Geo.Compass(22.5), "compass 22.5");
            Program.Equal("N", Geo.Compass(359), "compass 359");
            Program.Equal("S", Geo.Compass(180), "compass 180");
            Program.Equal("NW", Geo.Compass(-45), "compass -45");
            Program.Equal("", Geo.Compass(double.NaN), "compass of not a number");

            // 0.6 km = 0.373 mi; 19 km = 11.8 mi; 193.12 km = 119.999 mi.
            Program.Equal("0.4 mi", Geo.DistanceText(0.6, false), "distance text 0.6 km in miles");
            Program.Equal("12 mi", Geo.DistanceText(19, false), "distance text 19 km in miles");
            Program.Equal("120 mi", Geo.DistanceText(193.12, false), "distance text 193 km in miles");
            Program.Equal("0.6 km", Geo.DistanceText(0.6, true), "distance text 0.6 km");
            Program.Equal("19 km", Geo.DistanceText(19, true), "distance text 19 km");
            Program.Equal("10 km", Geo.DistanceText(9.96, true), "distance text 9.96 km rounds to 10");

            Program.Equal("33.6670 N, 111.9802 W", Geo.FormatLatLon(33.667, -111.9802), "lat/lon north west");
            Program.Equal("33.8595 S, 151.2093 E", Geo.FormatLatLon(-33.8595, 151.209333), "lat/lon south east");
        }

        // ------------------------------------------------------------------

        // The Send Beacon key's packet (core/Beacon.cs), read back by the decoder.
        private static void Beacons()
        {
            // 33.0581 N: 0.0581 x 60 = 3.486 minutes, 03.49. 112.0476 W: 2.856, 02.86.
            string info = Beacon.BuildPosition(33.0581, -112.0476, Beacon.Symbols[0], "  Mike, Maricopa  ");
            Program.Equal("=3303.49N/11202.86W-Mike, Maricopa", info, "a beacon from Maricopa, a house");
            AprsDecoded d = AprsDecoded.Parse(Aprs.ToCall, info);
            Program.Check(d.Position != null && Math.Abs(d.Position.Latitude - 33.0581) < 0.0001 && Math.Abs(d.Position.Longitude + 112.0476) < 0.0001 &&
                          d.Position.SymbolTable == '/' && d.Position.SymbolCode == '-' && d.Comment == "Mike, Maricopa",
                          "the beacon read back: " + Line(d));
            // 0.999999 degrees is 59.99994 minutes: 60.00 is carried into the degrees.
            Program.Equal("=3400.00S/00100.00E>", Beacon.BuildPosition(-33.999999, 0.999999, Beacon.Symbols[1], ""), "minutes rounded to 60 carried");
            Program.Equal("abc d", Beacon.CleanComment("a|b~c\u00e9 d"), "the comment: no | ~ or letters APRS is not sure of");
            Program.Equal(Beacon.MaxComment, Beacon.CleanComment(new string('x', 60)).Length, "the comment cut to 43");
            Program.Check(Beacon.IsAprsFrequency(144390000) && Beacon.IsAprsFrequency(144800000) && Beacon.IsAprsFrequency(144391000) &&
                          !Beacon.IsAprsFrequency(146520000) && !Beacon.IsAprsFrequency(144400000), "APRS frequencies");
        }

        private static AprsDecoded Expect(string destination, string info, string expected, string what)
        {
            AprsDecoded d = AprsDecoded.Parse(destination, info);
            Program.Equal(expected, Line(d), what);
            return d;
        }

        // A packet as one line: kind; latitude and longitude to 6 decimals;
        // symbol; course; speed in km/h to 2 decimals; altitude in metres to 1;
        // ambiguity; Mic-E message in brackets; object or item; the comment in
        // quotes. What is not known is left out.
        private static string Line(AprsDecoded d)
        {
            var sb = new StringBuilder(d.Kind);
            AprsPosition p = d.Position;
            if (p == null)
            {
                sb.Append(" no position");
            }
            else
            {
                sb.Append(' ').Append(Number(p.Latitude, "0.000000")).Append(' ').Append(Number(p.Longitude, "0.000000"));
                sb.Append(' ').Append(p.SymbolTable).Append(p.SymbolCode);
                if (p.CourseDeg.HasValue)
                {
                    sb.Append(" course ").Append(p.CourseDeg.Value.ToString(CultureInfo.InvariantCulture));
                }
                if (p.SpeedKmh.HasValue)
                {
                    sb.Append(" speed ").Append(Number(p.SpeedKmh.Value, "0.00"));
                }
                if (p.AltitudeM.HasValue)
                {
                    sb.Append(" alt ").Append(Number(p.AltitudeM.Value, "0.0"));
                }
                if (p.Ambiguity != 0)
                {
                    sb.Append(" amb ").Append(p.Ambiguity.ToString(CultureInfo.InvariantCulture));
                }
                if (p.MicEStatus != null)
                {
                    sb.Append(" [").Append(p.MicEStatus).Append(']');
                }
            }
            if (d.ObjectName != null)
            {
                sb.Append(d.ObjectKilled ? " killed \"" : " live \"").Append(d.ObjectName).Append('"');
            }
            sb.Append(" \"").Append(d.Comment).Append('"');
            return sb.ToString();
        }

        // The weather as one line, in the units it came in.
        private static string Line(AprsWeather w)
        {
            if (w == null)
            {
                return "no weather";
            }
            var parts = new List<string>();
            if (w.WindDirDeg.HasValue)
            {
                parts.Add("dir " + w.WindDirDeg.Value.ToString(CultureInfo.InvariantCulture));
            }
            if (w.WindMph.HasValue)
            {
                parts.Add("wind " + Number(w.WindMph.Value, "0.##"));
            }
            if (w.GustMph.HasValue)
            {
                parts.Add("gust " + Number(w.GustMph.Value, "0.##"));
            }
            if (w.TempF.HasValue)
            {
                parts.Add("temp " + Number(w.TempF.Value, "0.##"));
            }
            if (w.RainLastHourIn.HasValue || w.Rain24hIn.HasValue || w.RainSinceMidnightIn.HasValue)
            {
                parts.Add("rain " + Rain(w.RainLastHourIn) + "/" + Rain(w.Rain24hIn) + "/" + Rain(w.RainSinceMidnightIn));
            }
            if (w.HumidityPct.HasValue)
            {
                parts.Add("humidity " + w.HumidityPct.Value.ToString(CultureInfo.InvariantCulture));
            }
            if (w.PressureMb.HasValue)
            {
                parts.Add("pressure " + Number(w.PressureMb.Value, "0.0"));
            }
            if (w.Luminosity.HasValue)
            {
                parts.Add("light " + w.Luminosity.Value.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(" ", parts);
        }

        private static string Rain(double? inches)
        {
            return inches.HasValue ? Number(inches.Value, "0.00") : "-";
        }

        private static string Number(double v, string format)
        {
            return v.ToString(format, CultureInfo.InvariantCulture);
        }

        private static void Near(double expected, double actual, double tolerance, string what)
        {
            Program.Check(Math.Abs(actual - expected) <= tolerance,
                what + ": expected " + Number(expected, "0.######") + ", got " + Number(actual, "0.######"));
        }
    }
}
