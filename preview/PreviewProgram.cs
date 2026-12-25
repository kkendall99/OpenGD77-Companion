// OpenGD77 Companion preview. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The program's own window, with a pretend radio behind it (PretendRadio.cs)
// and a history of made-up stations, so that every page has something on it.
// It walks through the pages and saves a picture of each:
//
//     OpenGD77-Companion-Preview.exe <folder for the pictures>      then closes
//     OpenGD77-Companion-Preview.exe --stay                         stays open, stations keep arriving
//     OpenGD77-Companion-Preview.exe --scale 1.5 <folder>           as on a screen set to 150% text size
//
// Everything it shows is invented, and it keeps its files apart from the real
// program's (a folder of its own under the temporary folder). It reaches into
// the window by name (reflection) to press what a person would press, so the
// program itself carries nothing for the preview beyond LinkWorker.PortsFor,
// LinkWorker.SoundFor, TileStore.Pretend and Program.DataFolder.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Preview
{
    // A sound output that plays to nobody, in real time; or one that will
    // not open, for the picture of that.
    // A microphone that is not there, for the test on the Settings card: a
    // steady tone as loud as Loud says, in frames by the clock.
    internal sealed class PretendMic : ITalkSource
    {
        public static volatile float Loud = 0.2f;

        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private int given;

        public bool IsFile { get { return false; } }
        public bool Ended { get { return false; } }

        public bool Start(out string problem)
        {
            problem = null;
            given = 0;
            watch.Restart();
            return true;
        }

        public void Take(List<float[]> frames)
        {
            int due = (int)(watch.ElapsedMilliseconds / 20);
            for (; given < due; given++)
            {
                var f = new float[TalkFrame.Samples];
                for (int i = 0; i < f.Length; i++)
                {
                    f[i] = Loud * (float)Math.Sin(2 * Math.PI * 500 * (given * f.Length + i) / 8000.0);
                }
                frames.Add(f);
            }
        }

        public void Stop()
        {
            watch.Stop();
        }
    }

    internal sealed class PretendSound : ISoundDevice
    {
        private readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        private long playedUntil;

        public volatile string Fails;

        public bool IsOpen { get; private set; }

        public bool Open(out string problem)
        {
            problem = Fails;
            IsOpen = problem == null;
            playedUntil = watch.ElapsedMilliseconds;
            return IsOpen;
        }

        public string Close()
        {
            IsOpen = false;
            return null;
        }

        public int QueuedMs
        {
            get { return IsOpen ? (int)Math.Max(0, playedUntil - watch.ElapsedMilliseconds) : 0; }
        }

        public bool Write(short[] samples, int count, out string problem)
        {
            problem = Fails;
            if (!IsOpen || problem != null)
            {
                problem = problem ?? "not open";
                return false;
            }
            playedUntil = Math.Max(playedUntil, watch.ElapsedMilliseconds) + count * 1000 / SoundFrame.Rate;
            return true;
        }
    }

    internal static class PreviewProgram
    {
        private const string Me = "KD7YCX-7";
        private static readonly PretendSound sound = new PretendSound();

        private static MainForm form;
        private static PretendRadio radio;
        private static string folder;
        private static bool stay;
        private static string only;       // --only audio: just the Audio page's pictures
        private static readonly Random random = new Random(7);

        [STAThread]
        public static void Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--stay")
                {
                    stay = true;
                }
                else if (args[i] == "--only" && i + 1 < args.Length)
                {
                    only = args[++i];
                }
                else if (args[i] == "--scale" && i + 1 < args.Length)
                {
                    // As on a screen set to larger text: 1.25, 1.5, 2.
                    Theme.PretendScale = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                }
                else
                {
                    folder = args[i];
                }
            }
            if (folder != null)
            {
                Directory.CreateDirectory(folder);
            }

            Program.DataFolder = Path.Combine(Path.GetTempPath(), "OpenGD77-Companion-preview");
            if (Directory.Exists(Program.DataFolder))
            {
                Directory.Delete(Program.DataFolder, true);
            }
            Directory.CreateDirectory(Program.DataFolder);
            SeedHistory();
            SeedMessages();
            SeedDmr();
            SeedSatellites();

            radio = new PretendRadio { State = Pretend.Unplugged };
            radio.Answering.Add("W7ABC-9");
            LinkWorker.PortsFor = detail => radio;
            LinkWorker.SoundFor = () => sound;
            LinkWorker.ClipSoundFor = () => new PretendSound();
            TileStore.Pretend = PretendTile;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MeasureAsDrawn();
            Application.ThreadException += (s, e) => Console.Error.WriteLine(e.Exception);
            form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            form.Shown += (s, e) => Play();
            Application.Run(form);
        }

        // Under Mono, text measured without a window's drawing surface comes
        // out a few pixels narrower than it is then drawn in the window, and
        // every word sized by its measure would lose its end. Windows measures
        // as it draws; there this changes nothing that can be seen.
        private static void MeasureAsDrawn()
        {
            var hidden = new Control();
            Graphics surface = Graphics.FromHwnd(hidden.Handle);
            Theme.Measurer = (text, font, room, flags) => TextRenderer.MeasureText(surface, text, font, room, flags);
        }

        // ------------------------------------------------------------------
        // The made-up stations

        private sealed class Station
        {
            public string Call, To = "APRS", Path = "", Info;
            public int Weight = 1;
        }

        private static readonly Station[] stations =
        {
            new Station { Call = "W7ABC-9", Path = "SHAWBT*,WIDE2-1", Info = "!3331.42N/11204.11W>145/032 Heading to the club meeting", Weight = 6 },
            new Station { Call = "K7DEF", Info = "=3336.80N/11155.20W-PHG5130 Scottsdale, monitoring 146.52", Weight = 3 },
            new Station { Call = "WX7PHX", Path = "WIDE1*,WIDE2-1", Info = "@052150z3327.00N/11204.00W_180/004g009t068r000p000P000h31b10182 Phoenix weather", Weight = 4 },
            new Station { Call = "SHAWBT", Info = "!3335.68N/11205.20W#PHG5760 W2, AZn Shaw Butte digipeater", Weight = 4 },
            new Station { Call = "N7GHI-7", Path = "SHAWBT*,WIDE2-1", Info = "!3329.95N/11156.60W[Out for a walk by the canal", Weight = 2 },
            new Station { Call = "KJ7XYZ-14", Path = "WIDE1*,SHAWBT*,WIDE2", Info = "!3345.10N/11210.90Wk I-17 northbound", Weight = 3 },
            new Station { Call = "AA7BB-1", Info = "!3325.50N/11150.10W&Receive-only gateway, Tempe", Weight = 2 },
            new Station { Call = "KE7LMN", Path = "SHAWBT*,WIDE2-1", Info = ">Monitoring the Carefree repeater", Weight = 1 },
            new Station { Call = "W7MOT-11", Path = "WIDE2-1", Info = "!3350.00N/11130.00WO090/025/A=085000 High altitude balloon, school project", Weight = 2 },
            new Station { Call = "KG7OPQ-9", To = "SS4PPS", Path = "WIDE1-1,WIDE2-1", Info = "`(YnnPO>/]\"86}On the road=", Weight = 3 },
            new Station { Call = "AA7BB-1", Info = ";HAMFEST  *051600z3330.00N/11155.00WEArizona hamfest, talk-in on 146.82", Weight = 1 },
            new Station { Call = "SHAWBT", Info = "T#145,112,035,000,255,087,10110000", Weight = 1 },
            new Station { Call = "K7DEF", Info = ":N7GHI-7  :Lunch at noon?{22", Weight = 1 },
            new Station { Call = "W7RST", Path = "SHAWBT*,WIDE2-1", Info = ":BLN1     :Club net tonight at 7 on 146.82", Weight = 1 },
            new Station { Call = "N7UVW-5", Path = "WIDE1*,WIDE2-1", Info = "=3318.20N/11144.70W-Gilbert. Solar powered station", Weight = 1 },
            new Station { Call = "KI7CDE-9", Path = "SHAWBT*,WIDE2-1", Info = "!3338.30N/11213.40W>270/045 Westbound on the 101", Weight = 2 },
            new Station { Call = "N7CHS-9", Path = "SHAWBT*,WIDE2-1", Info = "!3341.20N/11159.10W>145.310MHz C107 -060 Back in QTH", Weight = 2 },
        };

        private static Ax25Frame FrameOf(Station s)
        {
            return PretendRadio.Frame(s.Call, s.To, s.Path, s.Info);
        }

        private static Station AnyStation()
        {
            int total = 0;
            foreach (Station s in stations)
            {
                total += s.Weight;
            }
            int pick = random.Next(total);
            foreach (Station s in stations)
            {
                pick -= s.Weight;
                if (pick < 0)
                {
                    return s;
                }
            }
            return stations[0];
        }

        // Satellites: orbit data for ten of them, fetched just now so that the
        // preview never asks CelesTrak; for the Satellites walk, a typed place
        // in north Phoenix.
        private static readonly string[] satOrbits =
        {
            "ISS (ZARYA),1998-067A,2026-12-15T20:06:22.086432,15.49886674,.00070697,51.6313,121.0569,132.6454,227.5132,0,U,25544,999,59991,.96993912E-4,.5063E-4,0",
            "SAUDISAT 1C (SO-50),2002-058C,2026-12-15T06:11:10.915008,14.83403491,.0065333,64.5528,288.6148,228.7991,130.7472,0,U,27607,999,29131,.85368E-4,.572E-5,0",
            "ASRTU-1 (AO-123),2024-199AY,2026-12-15T22:44:28.897152,15.38285862,.00137807,97.2711,216.9766,22.0566,338.1270,0,U,61781,999,16184,.19052296E-3,.7128E-4,0",
            "PCSAT (NO-44),2001-043C,2026-12-15T19:45:55.591776,14.32013916,.00066442,67.0494,134.4533,278.0926,81.9422,0,U,26931,999,31645,.59930648E-4,.78E-6,0",
            "FUNCUBE-1 (AO-73),2013-066AE,2026-12-15T11:45:31.407840,15.11756302,.00332113,97.8506,325.2624,308.1003,51.7233,0,U,39444,999,70703,.32856852E-3,.5606E-4,0",
            "LILACSAT-2,2015-049K,2026-12-15T22:31:41.422368,15.57692227,.00046219,97.4404,34.2213,318.1274,41.9627,0,U,40908,999,62398,.23720906E-3,.17476E-3,0",
            "RADFXSAT (FOX-1B),2017-073E,2026-12-15T13:44:14.337024,15.15226372,.0145137,97.4417,213.0827,61.1227,300.4480,0,U,43017,999,49283,.24199E-3,.5866E-4,0",
            "DIWATA-2B,2018-084H,2026-12-15T22:12:28.302912,15.01063631,.00106479,98.1207,194.1490,293.4355,66.5748,0,U,43678,999,44347,.16666269E-3,.2067E-4,0",
            "SONATE-2,2024-043Q,2026-12-15T16:23:48.035040,15.79450172,.00039018,97.5604,153.8099,249.1556,110.9293,0,U,59112,999,15631,.5814091E-3,.105864E-2,0",
            "TEVEL2-1,2025-052H,2026-12-15T17:05:45.867552,15.40120741,.00023694,97.3686,246.2257,134.0641,226.0800,0,U,63217,999,9797,.46001519E-3,.18365E-3,0",
        };

        private static void SeedSatellites()
        {
            string folder = Path.Combine(Program.DataFolder, SatelliteList.FolderName);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, OrbitStore.FileName),
                              OrbitFile.CsvHeading + "\r\n" + string.Join("\r\n", satOrbits) + "\r\n");
            string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            string lines = "SatOrbitsFetchedUtc=" + now + "\r\nSatOrbitsAskedUtc=" + now + "\r\n";
            if (only == "sat" || only == "satlive")
            {
                lines += "MyLatitude=33.652200\r\nMyLongitude=-112.098200\r\n";
            }
            File.AppendAllText(Path.Combine(Program.DataFolder, Settings.FileName), lines);
        }

        private static void SetSatClock(DateTime utc)
        {
            typeof(MainForm).GetField("satClock", Hidden).SetValue(form, (Func<DateTime>)(() => utc));
            Do("SatWorkOut", true);
            Do("SatTick");
        }

        private static SatelliteForm OpenSatForm()
        {
            foreach (Form f in Application.OpenForms)
            {
                var m = f as SatelliteForm;
                if (m != null)
                {
                    return m;
                }
            }
            throw new InvalidOperationException("no My satellites window is open");
        }

        // What the program finds in its files when it starts: an afternoon of packets.
        // DMR: a small names list in RadioID.net's form, looked for just now so
        // that the preview never fetches the real one; the calls of the last
        // hour in dmr.log; and recordings of two of them.
        private static void SeedDmr()
        {
            DateTime now = DateTime.UtcNow;
            File.WriteAllText(Path.Combine(Program.DataFolder, Settings.FileName),
                              "DmrIdsCheckedUtc=" + now.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture) + "\r\n");
            var ids = new DmrIds(Program.DataFolder);
            Directory.CreateDirectory(ids.Folder);
            File.WriteAllText(ids.ListPath, DmrIds.Heading + "\n" +
                "3104123,W7ABC,Kevin,Jones,Phoenix,Arizona,United States\n" +
                "3104124,W7ABC,Kevin,Jones,Phoenix,Arizona,United States\n" +
                "3104555,KF7QRS,Linda,Ortiz,Mesa,Arizona,United States\n" +
                "3021234,VA3BOC,Hans,Becker,Cornwall,Ontario,Canada\n" +
                "3106789,N7XYZ,Dave,Miller,Prescott Valley,Arizona,United States\n" +
                "2348012,G4ABC,Peter,Hughes,Leeds,England,United Kingdom\n" +
                "3104999,KE7TUV,Maria,Lopez,Tucson,Arizona,United States\n" +
                "5051234,VK3XYZ,Bruce,Taylor,Melbourne,Victoria,Australia\n");
            File.SetLastWriteTimeUtc(ids.ListPath, now.Date.AddHours(5));

            Func<double, int, int, string, int, int, string, int, DmrCall> call = (minutesAgo, ms, id, tg, to, dbm, name, slotOf) =>
                new DmrCall
                {
                    StartUtc = now.AddMinutes(-minutesAgo), Ms = ms, Id = id, To = to, Private = tg != "tg", ForMe = tg == "pcme", Slot = slotOf, ColourCode = 1,
                    FrequencyHz = 449625000, Channel = (to == 9) ? "Local 9" : "AZ Statewide", RadioName = name, Dbm = dbm,
                };
            var calls = new List<DmrCall>
            {
                call(58, 41000, 3021234, "tg", 93, -98, "", 1),
                call(51, 22000, 3104123, "tg", 3104, -74, "W7ABC Kevin", 1),
                call(50, 17000, 3104555, "tg", 3104, -81, "", 1),
                call(44, 63000, 2348012, "tg", 91, -103, "G4ABC Peter", 1),
                call(37, 9000, 3106789, "tg", 3104, -88, "", 1),
                call(31, 12000, 3104555, "pcme", 3186234, -79, "", 1),
                call(22, 28000, 3104999, "tg", 9, -92, "", 2),
                call(14, 35000, 5051234, "tg", 91, -110, "", 1),
                call(9, 19000, 3104123, "tg", 3104, -73, "W7ABC Kevin", 1),
                call(6, 7000, 3187654, "tg", 3104, -95, "Net Control", 1),
                call(3, 26000, 3021234, "tg", 3100, -97, "VA3BOC Hans", 1),
            };
            foreach (DmrCall c in calls)
            {
                DmrCallList.Append(Program.DataFolder, c);
            }
            string recordings = Path.Combine(Program.DataFolder, RecordingList.FolderName);
            Directory.CreateDirectory(recordings);
            foreach (DmrCall c in new[] { calls[8], calls[10] })
            {
                var r = new Recording
                {
                    File = c.StartUtc.ToLocalTime().ToString("yyyy-MM-dd HHmmss", System.Globalization.CultureInfo.InvariantCulture) + " AZ Statewide.wav",
                    StartUtc = c.StartUtc, FrequencyHz = c.FrequencyHz, Mode = "DMR", Ms = c.Ms, Channel = c.Channel,
                };
                r.SetCaller(DmrTalker.Make(c.Id, c.To, c.Private, c.Slot, c.RadioName));
                var samples = new short[8000];
                Wav.Write(Path.Combine(recordings, r.File), samples, samples.Length);
                RecordingList.Append(recordings, r);
            }
        }

        private static void SeedHistory()
        {
            var log = new PacketLog(Program.DataFolder);
            DateTime now = DateTime.UtcNow;
            var times = new List<DateTime>
            {
                now.AddDays(-1).AddHours(-2), now.AddHours(-5), now.AddHours(-3.2), now.AddHours(-2.1), now.AddHours(-1.4),
            };
            // The last three quarters of an hour, busier towards now, with a lull.
            for (int i = 0; i < 74; i++)
            {
                double minutes = 44.0 * Math.Pow(random.NextDouble(), 1.35);
                if (minutes > 17 && minutes < 21)
                {
                    continue;
                }
                times.Add(now.AddMinutes(-minutes - 0.4));
            }
            times.Sort();
            var kept = new List<KeyValuePair<DateTime, Ax25Frame>>();
            int n = 0;
            foreach (DateTime when in times)
            {
                // The oldest few are stations not heard since; then anybody.
                Station s = (n < 5) ? stations[stations.Length - 1 - n] : AnyStation();
                n++;
                kept.Add(new KeyValuePair<DateTime, Ax25Frame>(when, FrameOf(s)));
            }
            // A car parked all afternoon that has set off east, a position every
            // 2 minutes at about 30 mph; and a balloon climbing 900 ft a minute.
            for (int i = 0; i < 6; i++)
            {
                kept.Add(new KeyValuePair<DateTime, Ax25Frame>(now.AddMinutes(-180 + 30 * i),
                    PretendRadio.Frame("KF7TRK-9", "APRS", "WIDE1-1", PositionInfo(33.4610, -112.0740, '>', "Commuting"))));
            }
            for (int i = 1; i <= 13; i++)
            {
                kept.Add(new KeyValuePair<DateTime, Ax25Frame>(now.AddMinutes(-27 + 2 * i),
                    // It says its own course, speed (26 knots) and altitude; its last packet only through the digipeater.
                    PretendRadio.Frame("KF7TRK-9", "APRS", (i == 13) ? "SHAWBT*,WIDE2-1" : "WIDE1-1",
                        PositionInfo(33.4610 + 0.0028 * i, -112.0740 + 0.0170 * i, '>', "079/026/A=" + (1180 + 14 * i).ToString("000000", CultureInfo.InvariantCulture) + " Commuting"))));
            }
            for (int i = 0; i <= 8; i++)
            {
                kept.Add(new KeyValuePair<DateTime, Ax25Frame>(now.AddMinutes(-17 + 2 * i),
                    PretendRadio.Frame("KD7UP-11", "APRS", "WIDE2-1", PositionInfo(33.6200 - 0.0020 * i, -111.8800 + 0.0060 * i, 'O',
                        "/A=" + (42000 + 1800 * i).ToString("000000", CultureInfo.InvariantCulture) + " Science fair balloon"))));
            }
            kept.Sort((a, b) => a.Key.CompareTo(b.Key));
            n = 0;
            foreach (var k in kept)
            {
                n++;
                // The oldest were kept before 1.12, without where the radio was.
                log.Append(k.Key, k.Value.Encode(), k.Value, (n <= 5) ? null : new HeardOn(144390000, 1, "APRS"));
            }
        }

        // "!3327.66N/11204.44W>Commuting": a plain position, primary table.
        private static string PositionInfo(double lat, double lon, char symbol, string comment)
        {
            Func<double, int, string> dm = (deg, digits) =>
            {
                int d = (int)deg;
                double min = Math.Round((deg - d) * 60, 2);
                return d.ToString(new string('0', digits), CultureInfo.InvariantCulture) + min.ToString("00.00", CultureInfo.InvariantCulture);
            };
            return "!" + dm(Math.Abs(lat), 2) + (lat < 0 ? "S" : "N") + "/" + dm(Math.Abs(lon), 3) + (lon < 0 ? "W" : "E") + symbol + comment;
        }

        private static void SeedMessages()
        {
            DateTime now = DateTime.UtcNow;
            var list = new List<ChatMessage>
            {
                new ChatMessage { Peer = "N7GHI-7", Outgoing = true, Text = "Testing the new firmware from the PC", Id = "A07", WhenUtc = now.AddDays(-1).AddHours(-3), State = MessageState.Failed, Tries = 5, Note = "no answer after 5 tries" },
                new ChatMessage { Peer = "K7DEF", Outgoing = false, Text = "Good signal into Scottsdale this morning", Id = "14", WhenUtc = now.AddHours(-6), State = MessageState.Received },
                new ChatMessage { Peer = "K7DEF", Outgoing = true, Text = "Thanks! 50 watts into the new antenna", Id = "A08", WhenUtc = now.AddHours(-5.9), State = MessageState.Delivered, Tries = 1 },
                new ChatMessage { Peer = "W7ABC-9", Outgoing = false, Text = "Are you on the repeater tonight?", Id = "41", WhenUtc = now.AddMinutes(-52), State = MessageState.Received },
                new ChatMessage { Peer = "W7ABC-9", Outgoing = true, Text = "Yes, on Carefree 448.825 after 7", Id = "A09", WhenUtc = now.AddMinutes(-50), State = MessageState.Delivered, Tries = 1 },
                new ChatMessage { Peer = "W7ABC-9", Outgoing = false, Text = "See you there. Bringing the new handheld to show you, it finally decodes APRS on its own", Id = "42", WhenUtc = now.AddMinutes(-47), State = MessageState.Received },
                new ChatMessage { Peer = "W7ABC-9", Outgoing = true, Text = "Looking forward to it", Id = "A10", WhenUtc = now.AddMinutes(-46), State = MessageState.Delivered, Tries = 2 },
            };
            new MessageFile(Program.DataFolder).Save(list);
        }

        // ------------------------------------------------------------------
        // Reaching into the window

        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        // Moves a page so that the panel one of its controls is in starts at
        // the top: in a narrow window the panels are in one column, and the
        // one a picture is about is further down.
        private static void BringPanelUp(string field)
        {
            Control inside = Get<Control>(field);
            Control panel = inside.Parent;
            Control p = panel;
            while (p != null && !(p is ScrollArea))
            {
                p = p.Parent;
            }
            var area = p as ScrollArea;
            if (area == null)
            {
                throw new InvalidOperationException(field + " is not on a page that scrolls");
            }
            object bar = typeof(ScrollArea).GetField("bar", Hidden).GetValue(area);
            Rectangle r = area.Content.RectangleToClient(panel.RectangleToScreen(panel.ClientRectangle));
            typeof(SlimScroll).GetProperty("Value").SetValue(bar, Math.Max(0, r.Top - Theme.S(12)), null);
        }

        private static NewForm OpenNewForm()
        {
            foreach (Form f in Application.OpenForms)
            {
                var n = f as NewForm;
                if (n != null)
                {
                    return n;
                }
            }
            throw new InvalidOperationException("no New window is open");
        }

        private static MapFilterForm OpenFilterForm()
        {
            foreach (Form f in Application.OpenForms)
            {
                var m = f as MapFilterForm;
                if (m != null)
                {
                    return m;
                }
            }
            throw new InvalidOperationException("no Filters window is open");
        }

        private static ServicesForm OpenServicesForm()
        {
            foreach (Form f in Application.OpenForms)
            {
                var s = f as ServicesForm;
                if (s != null)
                {
                    return s;
                }
            }
            throw new InvalidOperationException("no Common Services window is open");
        }

        private static BeaconForm OpenBeaconForm()
        {
            foreach (Form f in Application.OpenForms)
            {
                var b = f as BeaconForm;
                if (b != null)
                {
                    return b;
                }
            }
            throw new InvalidOperationException("no Send Beacon window is open");
        }

        private static T Get<T>(string field) where T : class
        {
            FieldInfo f = typeof(MainForm).GetField(field, Hidden);
            if (f == null)
            {
                throw new InvalidOperationException("MainForm has no field " + field);
            }
            return (T)f.GetValue(form);
        }

        private static void Set(string field, object value)
        {
            FieldInfo f = typeof(MainForm).GetField(field, Hidden);
            if (f == null)
            {
                throw new InvalidOperationException("MainForm has no field " + field);
            }
            f.SetValue(form, value);
        }

        private static void Do(string method, params object[] args)
        {
            MethodInfo m = typeof(MainForm).GetMethod(method, Hidden);
            if (m == null)
            {
                throw new InvalidOperationException("MainForm has no method " + method);
            }
            m.Invoke(form, args);
        }

        // Typed in one of the window's boxes.
        private static void TypeIn(string box, string text)
        {
            Get<InputBox>(box).Text = text;
        }

        private static void Page(string field)
        {
            Do("ShowPage", Get<Panel>(field));
        }

        // ------------------------------------------------------------------
        // The walk through the pages

        private static readonly List<KeyValuePair<int, Action>> steps = new List<KeyValuePair<int, Action>>();

        private static void After(int ms, Action what)
        {
            steps.Add(new KeyValuePair<int, Action>(ms, what));
        }

        private static void Play()
        {
            if (only == "audio")
            {
                PlayAudio();
                Run();
                return;
            }
            if (only == "decode")
            {
                PlayDecode();
                Run();
                return;
            }
            if (only == "crossband")
            {
                PlayCrossband();
                Run();
                return;
            }
            if (only == "waterfall")
            {
                PlayWaterfall();
                Run();
                return;
            }
            if (only == "pictures")
            {
                PlayPictures();
                Run();
                return;
            }
            if (only == "talk")
            {
                PlayTalk();
                Run();
                return;
            }
            if (only == "sat")
            {
                // The Satellites page over north Phoenix on 16 Dec 2026: before
                // the ISS's 88-degree pass, then during it; My satellites, a
                // search for one to add, and the ISS's frequencies to change.
                After(300, () => SetSatClock(new DateTime(2026, 12, 16, 11, 34, 0, DateTimeKind.Utc)));
                After(300, () => Page("satPage"));
                After(800, () => Shot("sat-01-before"));
                After(100, () => SetSatClock(new DateTime(2026, 12, 16, 11, 46, 40, DateTimeKind.Utc)));
                After(800, () => Shot("sat-02-up"));
                // A radio connected, and a click on the ISS's pass: the radio on it.
                After(100, () =>
                {
                    radio.LinkVersion = 17;
                    radio.State = Pretend.Working;
                });
                After(5000, () => Do("SatRowClicked", 0));
                After(1600, () => Do("SatTick"));
                After(300, () => Shot("sat-02b-radio"));
                // Its APRS pair: two stations heard through it, a beacon sent and come back.
                After(100, () =>
                {
                    Get<ChoiceButton>("satPairChoice").SetChoices(SatRadio.PairNames, SatRadio.Aprs);
                    Do("SatPairChosen");
                });
                After(2500, () => Do("SatTick"));
                After(100, () =>
                {
                    Func<string, int, string, Ax25Frame> through = (call, ssid, info) => new Ax25Frame(Ax25Address.Parse(Aprs.ToCall), new Ax25Address(call, ssid),
                        new List<Ax25Address> { new Ax25Address("RS0ISS", 0, true) }, System.Text.Encoding.ASCII.GetBytes(info));
                    radio.Hear(through("W6ABC", 7, "=3407.50N/11822.30W-Hello via ISS"));
                    radio.Hear(through("KG7XYZ", 0, ":KD7YCX-7 :QSL and 73 via ISS"));
                    radio.Hear(new Ax25Frame(Ax25Address.Parse("CQ"), new Ax25Address("RS0ISS", 0), new List<Ax25Address>(), System.Text.Encoding.ASCII.GetBytes(">ARISS - International Space Station")));
                });
                After(600, () => Do("SatSendBeacon"));
                After(1500, () =>
                {
                    string info = (string)typeof(MainForm).GetField("satBeaconInfo", Hidden).GetValue(form);
                    radio.Hear(new Ax25Frame(Ax25Address.Parse(Aprs.ToCall), new Ax25Address(PretendRadio.Call, radio.Ssid),
                        new List<Ax25Address> { new Ax25Address("RS0ISS", 0, true) }, System.Text.Encoding.ASCII.GetBytes(info ?? "")));
                });
                After(1200, () => Do("SatTick"));
                After(300, () => Shot("sat-02c-aprs"));
                // SO-50's next pass, its voice pair: armed.
                After(100, () =>
                {
                    Get<ChoiceButton>("satPairChoice").SetChoices(SatRadio.PairNames, SatRadio.Voice);
                    Do("SatPairChosen");
                });
                After(2500, () =>
                {
                    var rows = (List<SatellitePass>)typeof(MainForm).GetField("satRows", Hidden).GetValue(form);
                    Do("SatRowClicked", rows.FindIndex(x => x.Satellite.Name == "SO-50"));
                });
                After(2500, () => Do("SatTick"));
                After(300, () => Shot("sat-02d-so50"));
                After(100, () => Do("SatArm"));
                After(5500, () => Do("SatTick"));
                After(500, () => Shot("sat-02e-armed"));
                // Told a minute before a satellite rises: the line under the band, with its key.
                After(100, () =>
                {
                    var rows = (List<SatellitePass>)typeof(MainForm).GetField("satRows", Hidden).GetValue(form);
                    DateTime now = new DateTime(2026, 12, 16, 11, 46, 40, DateTimeKind.Utc);
                    SatellitePass next = rows.Find(x => x.Pass.Rise > now && x.Satellite.Name != "SO-50");
                    next.Satellite.Alarm = true;
                    SetSatClock(next.Pass.Rise.AddSeconds(-40));
                });
                After(3500, () => Shot("sat-02f-told"));
                After(100, () => Do("SayScan", null, null, null, 12000));
                After(300, () => SetSatClock(new DateTime(2026, 12, 16, 11, 46, 40, DateTimeKind.Utc)));
                After(100, () => form.BeginInvoke((Action)(() => Do("OpenMySatellites", new object[] { null }))));
                After(1000, () => Shot("sat-03-mine"));
                After(100, () =>
                {
                    SatelliteForm f = OpenSatForm();
                    typeof(SatelliteForm).GetMethod("ShowAdd", Hidden).Invoke(f, null);
                    ((InputBox)typeof(SatelliteForm).GetField("search", Hidden).GetValue(f)).Text = "tevel";
                });
                After(700, () => Shot("sat-04-add"));
                After(100, () =>
                {
                    SatelliteForm f = OpenSatForm();
                    var list = (SatelliteList)typeof(SatelliteForm).GetField("list", Hidden).GetValue(f);
                    typeof(SatelliteForm).GetMethod("ShowEdit", Hidden).Invoke(f, new object[] { list.Items[0] });
                });
                After(700, () => Shot("sat-05-change"));
                Run();
                return;
            }
            if (only == "satlive")
            {
                // Track Live: turned on before the ISS's 88-degree pass, then
                // the pass rises and the radio is put on it by itself.
                After(300, () => SetSatClock(new DateTime(2026, 12, 16, 11, 34, 0, DateTimeKind.Utc)));
                After(100, () =>
                {
                    radio.LinkVersion = 17;
                    radio.State = Pretend.Working;
                });
                After(5000, () => Page("satPage"));
                After(300, () => Do("SatSetLive", true));
                After(800, () => Shot("satlive-01-on"));
                After(100, () => SetSatClock(new DateTime(2026, 12, 16, 11, 41, 0, DateTimeKind.Utc)));
                After(1600, () => Do("SatTick"));
                After(3000, () => Shot("satlive-02-taken"));
                Run();
                return;
            }
            if (only == "travel")
            {
                // How stations move: the arrows on the map, a moving car's card
                // and window, a balloon's card, a station that stands.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("mapPage"));
                After(100, () => Do("FitMapToStations"));
                After(1500, () => Shot("travel-01-map"));
                After(100, () => Do("PickOnMap", "KF7TRK-9"));
                After(800, () => Shot("travel-02-car-card"));
                // Back in time: three places back, the car alone with its track; then Play.
                After(100, () => Do("StepMap", -1));
                After(100, () => Do("StepMap", -1));
                After(100, () => Do("StepMap", -1));
                After(900, () => Shot("travel-02b-back-in-time"));
                After(100, () => Do("PlayMap"));
                After(1500, () => Shot("travel-02c-playing"));
                After(100, () => Do("MapToLive"));
                After(100, () => Do("PickOnMap", "KD7UP-11"));
                After(800, () => Shot("travel-03-balloon-card"));
                After(100, () => Do("PickOnMap", "K7DEF"));
                After(800, () => Shot("travel-04-standing-card"));
                After(100, () => Do("ShowStation", "KF7TRK-9"));
                After(900, () => Shot("travel-05-car-window"));
                After(100, () => Do("ShowStation", "KD7UP-11"));
                After(900, () => Shot("travel-06-balloon-window"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "back")
            {
                // Tune radio on a station's panel, the key turned to Back, and Back.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("mapPage"));
                After(100, () => Do("PickOnMap", "K7DEF"));
                After(800, () => Shot("back-01-tune-radio"));
                After(100, () => Do("TuneToStation", "K7DEF"));
                After(1500, () => Shot("back-02-back"));
                After(100, () => Do("TuneBack"));
                After(1500, () => Shot("back-03-gone-back"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "propagation")
            {
                // The Propagation tick box and its ring: the car at now, then
                // back in time with its track.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("mapPage"));
                After(100, () => Do("FitMapToStations"));
                After(1200, () => Do("PickOnMap", "KF7TRK-9"));
                // As a click on it: setting Checked does not say it changed.
                After(600, () => typeof(TickLabel).GetMethod("Flip", Hidden).Invoke(((MapPanel)typeof(MainForm).GetField("mapPanel", Hidden).GetValue(form)).ReachTick, null));
                After(1200, () => Shot("propagation-01-now"));
                After(100, () => Do("StepMap", -1));
                After(100, () => Do("StepMap", -1));
                After(100, () => Do("StepMap", -1));
                After(900, () => Shot("propagation-02-back-in-time"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "history")
            {
                // The History key: the car's panel at now, then its track.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("mapPage"));
                After(100, () => Do("FitMapToStations"));
                After(1200, () => Do("PickOnMap", "KF7TRK-9"));
                After(1200, () => Shot("history-01-off"));
                After(100, () => Do("ToggleMapHistory"));
                After(1200, () => Shot("history-02-on"));
                // How far back, under History: the last 10 minutes, the car's last five places.
                After(100, () => Do("SetMapHistorySpan", 10));
                After(1200, () => Shot("history-03-10-minutes"));
                After(100, () => Do("SetMapHistorySpan", Travel.HistoryAll));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "panel")
            {
                // The station panel whole, in a tall window (start a tall screen
                // first: development.md 7.6): a car that says its speed, course
                // and altitude, back in time, a balloon, a station at home.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("mapPage"));
                After(100, () => form.Size = new Size(Theme.S(1300), Theme.S(1400)));
                After(300, () => Do("FitMapToStations"));
                After(1200, () => Do("PickOnMap", "KF7TRK-9"));
                After(1200, () => Shot("panel-01-car"));
                After(100, () => Do("StepMap", -1));
                After(100, () => Do("StepMap", -1));
                After(900, () => Shot("panel-02-car-back-in-time"));
                After(100, () => Do("MapToLive"));
                After(100, () => Do("PickOnMap", "KD7UP-11"));
                After(900, () => Shot("panel-03-balloon"));
                After(100, () => Do("PickOnMap", "K7DEF"));
                After(900, () => Shot("panel-04-home"));
                After(100, () => Do("PickOnMap", "W7ABC-9"));
                After(900, () => Shot("panel-05-through-a-digipeater"));
                After(100, () => form.Size = new Size(Theme.S(1300), Theme.S(760)));
                After(900, () => Shot("panel-06-short-window"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "station")
            {
                // A station's window with where it was heard, and the tabs' counts.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => radio.Hear(FrameOf(stations[0])));
                After(800, () => Shot("station-heard"));
                After(100, () => Do("ShowStation", "W7ABC-9"));
                After(900, () => Shot("station-window"));
                Run();
                return;
            }
            if (only == "figures")
            {
                // The figures of the frequency clicked: the MHz up one, the
                // pointer resting on it, and then the radio tuned to it.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Do("OnFigureAsked", 1000000L, false));
                After(50, () => HotFigure(1000000L));
                After(200, () => Shot("figures-clicked"));
                After(2500, () => Shot("figures-tuned"));
                Run();
                return;
            }
            if (only == "services")
            {
                // Common Services: the key, the window as it opens, services
                // opened in it, and an example used. Every example is checked
                // against what a message can hold.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("messagesPage"));
                After(500, () => Shot("services-key"));
                After(100, () =>
                {
                    int examples = 0;
                    foreach (ServiceTopic t in AprsServices.All("KD7YCX-7"))
                    {
                        foreach (ServiceExample x in t.Examples)
                        {
                            if (Messenger.CleanAddressee(x.To) != x.To || Aprs.CleanText(x.Text) != x.Text || (x.Change != null && !x.Text.Contains(x.Change)))
                            {
                                Console.Error.WriteLine("Cannot be sent as written: " + x.To + ": " + x.Text);
                            }
                            examples++;
                        }
                    }
                    Console.Error.WriteLine(examples + " examples looked at.");
                });
                After(100, () => form.BeginInvoke((Action)(() => Do("OpenServices"))));
                After(800, () => Shot("services-window"));
                foreach (int n in new[] { 1, 4, 5, 11 })
                {
                    int one = n;
                    After(100, () => typeof(ServicesForm).GetMethod("OpenTopic", Hidden).Invoke(OpenServicesForm(), new object[] { one }));
                    After(400, () => Shot("services-topic-" + one));
                }
                After(100, () => typeof(ServicesForm).GetMethod("OpenTopic", Hidden).Invoke(OpenServicesForm(), new object[] { 5 }));
                After(200, () =>
                {
                    var bodies = (List<ServiceBody>)typeof(ServicesForm).GetField("bodies", Hidden).GetValue(OpenServicesForm());
                    ((List<FlatButton>)typeof(ServiceBody).GetField("uses", Hidden).GetValue(bodies[5]))[0].PerformClick();
                });
                After(500, () => Shot("services-used"));
                After(100, () => Do("SetMessagesKind", true));
                After(400, () => Shot("services-dmr"));
                Run();
                return;
            }
            if (only == "beacon")
            {
                // Send Beacon: the window, a comment typed, every 10 minutes
                // chosen, sent; the window again while the half-minute wait
                // runs, with Stop beaconing; the beacon repeated by a
                // digipeater and the line beside the key; the next one due.
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => radio.Hear(FrameOf(stations[0])));
                After(400, () => form.BeginInvoke((Action)(() => Do("OpenBeacon"))));
                After(800, () => Shot("beacon-window"));
                After(100, () => ((InputBox)typeof(BeaconForm).GetField("comment", Hidden).GetValue(OpenBeaconForm())).Text = "Mike, Maricopa, monitoring 146.52");
                After(100, () => ((ChoiceButton)typeof(BeaconForm).GetField("every", Hidden).GetValue(OpenBeaconForm())).Choose(1));
                After(300, () => Shot("beacon-typed"));
                After(100, () => typeof(BeaconForm).GetMethod("TrySend", Hidden).Invoke(OpenBeaconForm(), null));
                After(1500, () => Shot("beacon-sent"));
                After(100, () => form.BeginInvoke((Action)(() => Do("OpenBeacon"))));
                After(800, () => Shot("beacon-wait"));
                After(100, () => OpenBeaconForm().Close());
                After(300, () =>
                {
                    string info = (string)typeof(MainForm).GetField("beaconInfo", Hidden).GetValue(form);
                    var path = new List<Ax25Address> { new Ax25Address("W7MOT", 3, true), new Ax25Address("WIDE2", 1) };
                    radio.Hear(new Ax25Frame(Ax25Address.Parse(Aprs.ToCall), new Ax25Address(PretendRadio.Call, radio.Ssid), path, System.Text.Encoding.ASCII.GetBytes(info ?? "")));
                });
                After(1200, () => Shot("beacon-repeated"));
                // The next one made due now, past the half-minute after the
                // last: it goes by itself.
                After(25000, () => Set("beaconNextUtc", DateTime.UtcNow));
                After(2500, () => Shot("beacon-timed"));
                Run();
                return;
            }
            if (only == "settings")
            {
                // Settings; Details and Packets in their windows; Settings narrow.
                After(300, () => radio.State = Pretend.Working);
                for (int i = 0; i < stations.Length; i++)
                {
                    int k = i;
                    After((i == 0) ? 5200 : 150, () => radio.Hear(FrameOf(stations[k])));
                }
                After(1000, () => Page("settingsPage"));
                After(600, () => Shot("settings-01"));
                // The names list pushed to the radio, begun without its question.
                After(100, () => { Get<ScrollArea>("settingsArea").FollowFocus(); Get<Segmented>("dmrTextForm").Focus(); });
                After(500, () => Shot("settings-06-names"));
                After(100, () => Do("PushNames"));
                After(3500, () => Shot("settings-07-names-pushing"));
                After(5000, () => Shot("settings-08-names-pushed"));
                After(100, () => Page("settingsPage"));
                After(100, () => Do("OpenDetails"));
                After(600, () => Shot("settings-02-details"));
                After(100, () => CloseWindows());
                After(100, () => Page("heardPage"));
                After(400, () => Shot("settings-03-aprs-bar"));
                After(100, () => Do("OpenPackets"));
                After(600, () => Shot("settings-04-packets"));
                After(100, () => CloseWindows());
                After(100, () =>
                {
                    Page("settingsPage");
                    form.Size = form.MinimumSize;
                });
                After(600, () => Shot("settings-05-narrow"));
                Run();
                return;
            }
            if (only == "power")
            {
                // The Radio power group on the Settings page, ticked from here.
                radio.LinkVersion = 16;
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("settingsPage"));
                After(400, () => Shot("power-settings"));
                After(100, () => Do("AskDcOn", true));
                After(1500, () => Shot("power-ticked"));
                Run();
                return;
            }
            if (only == "transmit")
            {
                // The Transmitting group on the Settings page: the PTT latch
                // ticked and the time-out set to three minutes from here.
                radio.LinkVersion = 19;
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("settingsPage"));
                After(400, () => Shot("transmit-settings"));
                After(100, () => Do("AskLatch", true));
                After(600, () => Do("AskTimeOut", 2));
                After(1500, () => Shot("transmit-latched-3min"));
                Run();
                return;
            }
            if (only == "ident")
            {
                // The Station group on the Settings page: as the radio has it,
                // a DMR ID with a digit wrong, both changed from here, then
                // with firmware too old for it.
                radio.LinkVersion = 26;
                After(300, () => radio.State = Pretend.Working);
                After(5200, () => Page("settingsPage"));
                After(400, () => Shot("ident-settings"));
                After(100, () => TypeIn("dmrIdBox", "3104123"));
                After(300, () => Shot("ident-not-mine"));
                After(100, () => { TypeIn("callBox", "w7abc"); Do("SetTypedCallsign"); });
                After(1500, () => Do("SetTypedDmrId"));
                After(1500, () => { Do("AskSsid", 9); });
                After(1500, () => Shot("ident-changed"));
                After(100, () => { TypeIn("callBox", "W7ABC-9"); Do("SetTypedCallsign"); });
                After(300, () => Shot("ident-dash"));
                Run();
                return;
            }
            if (only == "heard")
            {
                // The Heard page: Packets, Type, Last, Export Callsigns and
                // Save List; then a station's Type clicked: the map, its panel open.
                After(300, () => radio.State = Pretend.Working);
                for (int i = 0; i < stations.Length; i++)
                {
                    int k = i;
                    After((i == 0) ? 5200 : 250, () => radio.Hear(FrameOf(stations[k])));
                }
                After(250, () => radio.Hear(FrameOf(stations[0])));
                After(250, () => radio.Hear(FrameOf(stations[0])));
                After(250, () => radio.Hear(FrameOf(stations[2])));
                After(3000, () => Shot("heard-list"));
                After(100, () => Do("ShowHeardOnMap", "KJ7XYZ-14"));
                After(4000, () => Shot("heard-to-map"));
                Run();
                return;
            }
            if (only == "map")
            {
                PlayMap();
                Run();
                return;
            }
            if (only == "new")
            {
                // New on the Channel page: the window for a channel on FM with
                // a repeater typed, on DMR, and for a zone.
                radio.LinkVersion = 10;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Shot("new-bar"));
                After(100, () => form.BeginInvoke((Action)(() => Do("OpenNew"))));
                After(800, () =>
                {
                    NewForm f = OpenNewForm();
                    ((InputBox)typeof(NewForm).GetField("channelName", Hidden).GetValue(f)).Text = "T-Bird 70cm";
                    ((InputBox)typeof(NewForm).GetField("rxBox", Hidden).GetValue(f)).Text = "446.150";
                    ((Segmented)typeof(NewForm).GetField("offset", Hidden).GetValue(f)).SelectedIndex = 2;
                    ((ToneBox)typeof(NewForm).GetField("txTone", Hidden).GetValue(f)).Pick("1000");
                    ((ToneBox)typeof(NewForm).GetField("rxTone", Hidden).GetValue(f)).Pick("D023I");
                });
                After(400, () => Shot("new-channel-fm"));
                Form tones = null;
                After(100, () =>
                {
                    // It opens as a drop-down, which the pictures do not take.
                    var picker = new TonePicker("Receive tone", "D023I", '\0');
                    tones = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = Theme.LineStrong, Padding = new Padding(1), Location = new Point(Theme.S(40), Theme.S(200)) };
                    tones.ClientSize = new Size(picker.Width + 2, picker.Height + 2);
                    picker.Dock = DockStyle.Fill;
                    tones.Controls.Add(picker);
                    tones.Show(OpenNewForm());
                });
                After(500, () => Shot("new-tones-dcs"));
                After(100, () => tones.Close());
                After(100, () => ((Segmented)typeof(NewForm).GetField("mode", Hidden).GetValue(OpenNewForm())).SelectedIndex = 1);
                After(1200, () => Shot("new-channel-dmr"));
                After(100, () => ((Segmented)typeof(NewForm).GetField("kind", Hidden).GetValue(OpenNewForm())).SelectedIndex = 1);
                After(400, () => Shot("new-zone"));
                After(100, () => ((InputBox)typeof(NewForm).GetField("zoneName", Hidden).GetValue(OpenNewForm())).Text = "Mesa Rptrs");
                After(100, () => typeof(NewForm).GetMethod("Save", Hidden).Invoke(OpenNewForm(), null));
                After(1500, () => Shot("new-zone-saved"));
                Run();
                return;
            }
            if (only == "talkgroups")
            {
                // A DMR channel's talk groups (link version 11): AZ Statewide,
                // whose TG list three channels use, then one added, then New.
                radio.LinkVersion = 11;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => ((DataList)typeof(MainForm).GetField("zoneList", Hidden).GetValue(form)).SelectedIndex = 1); // Phoenix DMR
                After(1500, () => form.BeginInvoke((Action)(() => Do("OpenEdit", 0))));
                After(1200, () => Shot("tg-edit"));
                After(100, () =>
                {
                    // The pencil on the last row: renamed in its row.
                    var rows = (TalkGroupRows)typeof(NewForm).GetField("tgRows", Hidden).GetValue(OpenNewForm());
                    rows.BeginEdit(3);
                    var name = (TextBox)typeof(TalkGroupRows).GetField("nameBox", Hidden).GetValue(rows);
                    name.Text = "USA Nationwide";
                });
                After(500, () => Shot("tg-rename"));
                After(100, () =>
                {
                    NewForm f = OpenNewForm();
                    ((TalkGroupRows)typeof(NewForm).GetField("tgRows", Hidden).GetValue(f)).Commit();
                    ((InputBox)typeof(NewForm).GetField("talkGroup", Hidden).GetValue(f)).Text = "5003106";
                    ((InputBox)typeof(NewForm).GetField("tgName", Hidden).GetValue(f)).Text = "TGIF 3106";
                });
                After(500, () => Shot("tg-typed"));
                After(100, () => typeof(NewForm).GetMethod("AddTalkGroup", Hidden).Invoke(OpenNewForm(), null));
                After(500, () => Shot("tg-edit-added"));
                After(100, () => typeof(NewForm).GetMethod("Save", Hidden).Invoke(OpenNewForm(), null));
                After(3000, () => Shot("tg-saved"));
                After(100, () => Do("OpenDetails"));
                After(800, () => Shot("tg-details"));
                After(100, () => CloseWindows());
                After(100, () => Page("channelPage"));
                After(100, () => form.BeginInvoke((Action)(() => Do("OpenNew"))));
                After(800, () => ((Segmented)typeof(NewForm).GetField("mode", Hidden).GetValue(OpenNewForm())).SelectedIndex = 1);
                After(1200, () => Shot("tg-new"));
                Run();
                return;
            }
            if (only == "dmr")
            {
                // Who is talking on DMR (link 14): the page with calls, a
                // station talking on the display and in the top row, a
                // private call, the caller's window, the Settings group, the
                // Audio page's Caller column, and older firmware.
                radio.LinkVersion = 14;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => radio.GoTo("Phoenix DMR", "AZ Statewide"));
                After(1500, () => Page("dmrPage"));
                After(800, () => Shot("dmr-01-list"));
                After(100, () => radio.Talker(3104123, 3104, false, 1, "", -73));
                After(2500, () => Shot("dmr-02-talking"));
                After(100, () => radio.TalkerGone());
                After(2500, () => radio.Talker(3104555, 3186234, true, 1, "", -79));
                After(1500, () => Shot("dmr-03-private-call"));
                After(100, () => radio.TalkerGone());
                After(2500, () => radio.Talker(3187654, 3104, false, 2, "Net Control", -95));
                After(1500, () => Shot("dmr-04-radio-name"));
                After(100, () => radio.TalkerGone());
                After(2500, () => Shot("dmr-05-ended"));
                After(100, () => Do("ShowCaller", Get<List<DmrCall>>("dmrRows").Find(c => c.Id == 3104123)));
                After(1200, () => Shot("dmr-06-caller"));
                // Tune radio and text (link 24): firmware that cannot, said in
                // the window; then the radio on an FM channel put back where
                // the caller was heard, the Messages page open to them and
                // the band saying where the radio is, with Back; and Back.
                After(100, () => Do("PutRadioOnDmrCall", Get<List<DmrCall>>("dmrRows").Find(c => c.Id == 3104123), true, TheCallerForm()));
                After(800, () => Shot("dmr-06b-caller-old-firmware"));
                After(100, () =>
                {
                    radio.LinkVersion = 24;
                    radio.GoTo("Phoenix FM", "Simplex 2M");
                });
                After(2500, () => Do("PutRadioOnDmrCall", Get<List<DmrCall>>("dmrRows").Find(c => c.Id == 3104123), true, TheCallerForm()));
                After(3500, () => Shot("dmr-06c-tuned-and-text"));
                After(100, () => Get<FlatButton>("scanNoteKey").PerformClick());
                After(3500, () => Shot("dmr-06d-back"));
                After(100, () =>
                {
                    radio.LinkVersion = 14;
                    radio.GoTo("Phoenix DMR", "AZ Statewide");
                    foreach (Form f in new List<Form>(Enumerate()))
                    {
                        if (f is CallerForm)
                        {
                            f.Close();
                        }
                    }
                });
                After(300, () => Page("settingsPage"));
                After(300, () => Get<FlatButton>("dmrFetchNow").Focus()); // the page scrolls down to the DMR group
                After(800, () => Shot("dmr-07-settings"));
                After(100, () => Page("audioPage"));
                After(800, () => Shot("dmr-08-audio"));
                After(100, () =>
                {
                    radio.LinkVersion = 13;
                    radio.GoTo("Phoenix DMR", "Local 9");
                });
                After(1500, () => Page("dmrPage"));
                After(800, () => Shot("dmr-09-old-firmware"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "dmrmsg" || only == "dmrmsgnew" || only == "dmrmsgold" || only == "dmrmsgother")
            {
                // DMR text messages (link 15). dmrmsg: a text arrives while
                // the page shows APRS (the DMR key's number), the conversation
                // on DMR, a reply delivered, a talk group's. dmrmsgnew: New
                // message to a callsign with two IDs, the list to pick from.
                // dmrmsgold: firmware of link 14. dmrmsgother: texts between
                // other stations, ticked in Settings: the list, their
                // conversation, the tick.
                radio.LinkVersion = (only == "dmrmsgold") ? 14 : 15;
                Action settingsAtDmrTexts = () =>
                {
                    Control tick = Get<Control>("dmrReceiptTick");
                    for (Control c = tick.Parent; c != null; c = c.Parent)
                    {
                        if (c.GetType().Name == "ScrollArea")
                        {
                            object bar = c.GetType().GetField("bar", Hidden).GetValue(c);
                            bar.GetType().GetProperty("Value").SetValue(bar, 400);
                            break;
                        }
                    }
                };
                radio.DmrAnswering.Add(3104123);
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => radio.GoTo("Phoenix DMR", "AZ Statewide"));
                After(1500, () => Page("messagesPage"));
                if (only == "dmrmsgold")
                {
                    After(300, () => Do("SetMessagesKind", true));
                    After(800, () => Shot("dmrmsgold-01"));
                    After(100, () => Do("StartDmrMessageTo", 3104123));
                    After(800, () => Shot("dmrmsgold-02-conversation"));
                    After(100, () => form.Close());
                    Run();
                    return;
                }
                if (only == "dmrmsgnew")
                {
                    After(300, () => Do("SetMessagesKind", true));
                    After(300, () => Do("StartMessageTo", (string)null));
                    After(300, () =>
                    {
                        Get<InputBox>("messageTo").Text = "W7ABC";
                        Get<InputBox>("messageText").Text = "Which radio are you on?";
                    });
                    After(500, () => Shot("dmrmsgnew-01-written"));
                    After(100, () => form.BeginInvoke((Action)(() => Do("SendMessageNow"))));
                    After(1000, () => Shot("dmrmsgnew-02-pick"));
                    After(100, () => form.Close());
                    Run();
                    return;
                }
                if (only == "dmrmsgother")
                {
                    After(300, () => Do("SetMessagesKind", true));
                    After(300, () => typeof(TickLabel).GetMethod("Flip", Hidden).Invoke(Get<TickLabel>("dmrOthersTick"), null)); // as a click does: the setter alone tells nobody
                    After(300, () => radio.HearDmrText(3104123, radio.MyDmrId, false, "Are you on the repeater tonight?"));
                    After(2500, () => radio.HearDmrText(3106789, 3104123, false, "Kevin, the net moved to 7 tonight"));
                    After(2500, () => radio.HearDmrText(3104123, 3106789, false, "Thanks, I will be there"));
                    After(2500, () => Shot("dmrmsgother-01-list"));
                    After(100, () => Get<DataList>("conversations").SelectedIndex = 0);
                    After(800, () => Shot("dmrmsgother-02-open"));
                    After(300, () => Page("settingsPage"));
                    After(300, settingsAtDmrTexts);
                    After(800, () => Shot("dmrmsgother-03-settings"));
                    After(100, () => form.Close());
                    Run();
                    return;
                }
                After(300, () => radio.HearDmrText(3104123, radio.MyDmrId, false, "Are you on the repeater tonight?"));
                After(2500, () => Shot("dmrmsg-01-arrived-on-aprs"));
                After(100, () => Do("SetMessagesKind", true));
                After(300, () => Get<DataList>("conversations").SelectedIndex = 0);
                After(800, () => Shot("dmrmsg-02-conversation"));
                After(100, () =>
                {
                    Get<InputBox>("messageText").Text = "Yes, on Mingus now";
                    Do("SendMessageNow");
                });
                After(1200, () => Shot("dmrmsg-03-sending"));
                After(4500, () => Shot("dmrmsg-04-delivered"));
                After(100, () => radio.HearDmrText(3106789, 3104, true, "Net at 7 tonight on 3104, all welcome"));
                After(2500, () => Shot("dmrmsg-05-talk-group"));
                After(100, () => Get<DataList>("conversations").SelectedIndex = 0);
                After(800, () => Shot("dmrmsg-06-talk-group-open"));
                After(300, () => Page("settingsPage"));
                After(300, settingsAtDmrTexts);
                After(800, () => Shot("dmrmsg-07-settings"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "display")
            {
                // The README's four pictures of the radio's display, with the
                // firmware of today (link 20, so the temperature and the INPUT
                // key show): on a repeater channel, so the offset and the tone
                // show between the frequency and the signal.
                radio.LinkVersion = 20;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(1500, () => Page("heardPage"));
                After(300, () => radio.Signal(-71, true));
                After(500, () => Shot("display-receiving"));
                After(100, () => radio.Signal(PretendRadio.Floor, false));
                After(1500, () =>
                {
                    Settings s = Get<Settings>("settings");
                    s.TalkFile = @"C:\Users\Ham\Music\Net announcement.mp3";
                    Set("talkSamples", new float[8000 * 42]);
                    Set("talkSamplesFor", s.TalkFile);
                    Do("ShowTalkFile");
                    Do("OnPttPressed");
                });
                After(1200, () => Shot("display-transmitting"));
                After(100, () => Do("OnPttReleased"));
                After(1500, () => PressKey(0));
                After(1200, () => radio.SignalOn = "Shaw Butte");
                After(5200, () => Shot("display-scanning"));
                After(100, () => PressKey(0));
                After(1500, () => PressKey(RadioDisplay.KeyListen));
                After(900, () =>
                {
                    radio.Talking = true;
                    radio.Signal(-82, true);
                });
                After(900, () => Shot("display-listening"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "txfreq")
            {
                // The frequency on the glass while the radio transmits on a
                // repeater channel: its input, then the output again; and with
                // reverse repeater on, the other way about.
                radio.LinkVersion = 20;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(1500, () => Page("heardPage"));
                After(900, () =>
                {
                    Settings s = Get<Settings>("settings");
                    s.TalkFile = @"C:\Users\Ham\Music\Net announcement.mp3";
                    Set("talkSamples", new float[8000 * 42]);
                    Set("talkSamplesFor", s.TalkFile);
                    Do("ShowTalkFile");
                    Shot("txfreq-01-receiving");
                });
                After(100, () => Do("OnPttPressed"));
                After(1200, () => Shot("txfreq-02-transmitting"));
                After(100, () => Do("OnPttReleased"));
                After(1500, () => Shot("txfreq-03-receiving-again"));
                After(100, () => PressKey(RadioDisplay.KeyInput));
                After(1500, () => Shot("txfreq-04-on-input"));
                After(100, () => Do("OnPttPressed"));
                After(1200, () => Shot("txfreq-05-on-input-transmitting"));
                After(100, () => Do("OnPttReleased"));
                After(900, () => form.Close());
                Run();
                return;
            }
            if (only == "heat")
            {
                // The radio's temperature on the glass (link 20), on a
                // repeater channel: as it stands, with a signal, transmitting,
                // and hot, where the glass turns red; then in Celsius and in
                // a short window.
                radio.LinkVersion = 20;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(1500, () => radio.Signal(-71, true));
                After(900, () => Shot("heat-01-receiving"));
                After(100, () => radio.Signal(PretendRadio.Floor, false));
                After(900, () => radio.Temperature = 524);
                After(100, () => radio.Signal(-96, true));
                After(12000, () => Shot("heat-02-hot"));   // the figure is a mean of the last seconds
                After(100, () =>
                {
                    Get<Settings>("settings").Metric = true;
                    radio.Signal(-95, true);
                });
                After(900, () => Shot("heat-03-hot-celsius"));
                After(100, () => form.Size = new Size(Theme.S(1300), Theme.S(640)));
                After(900, () => Shot("heat-04-hot-short-window"));
                After(100, () =>
                {
                    radio.Temperature = 361;
                    Get<Settings>("settings").Metric = false;
                });
                After(100, () => radio.Signal(PretendRadio.Floor, false));
                After(15000, () => Shot("heat-05-short-window"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "keys")
            {
                // The panel's keys and knobs with firmware of link 18, on a
                // repeater channel: as it stands with Listen on; on the
                // repeater's input; scanning downwards; the squelch knob turned.
                radio.LinkVersion = 18;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(1500, () => PressKey(RadioDisplay.KeyListen));
                After(900, () => radio.Signal(-71, true));
                After(900, () => Shot("keys-01-listening"));
                After(100, () => radio.Signal(PretendRadio.Floor, false));
                After(300, () => PressKey(RadioDisplay.KeyInput));
                After(1500, () => Shot("keys-02-on-the-input"));
                After(100, () => PressKey(RadioDisplay.KeyInput));
                // Another zone clicked, then Scan: that zone is the one scanned.
                After(1200, () => Get<DataList>("zoneList").SelectedIndex = 2);
                After(1200, () => PressKey(0));
                After(1500, () => PressKey(RadioDisplay.KeyDown));
                After(1500, () => Shot("keys-03-scanning-downwards"));
                After(100, () => PressKey(0));
                After(1500, () => SquelchKnob().Step(4));
                After(400, () => Shot("keys-04-squelch-turned"));
                After(1800, () => PressKey(RadioDisplay.KeySquelch));
                After(1500, () => Shot("keys-05-squelch-open"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "codes")
            {
                // A channel's DTMF log and Morse log (link 27), from its Edit window.
                radio.LinkVersion = 27;
                After(300, () => radio.State = Pretend.Working);
                After(4000, () => Page("channelPage"));
                After(2000, () =>
                {
                    RadioChannel c = Get<List<RadioChannel>>("shownChannels")[2];
                    radio.Code("dtmf", 93600000, -101, c, "0147*0#");
                    radio.Code("dtmf", 5400000, -88, c, "4711");
                    radio.Code("dtmf", 5380000, -88, c, "#");
                    radio.Code("dtmf", 600000, -97, c, "9D25538A");
                    radio.Code("morse", 90000000, -104, c, "DE KD7YCX/R");
                    radio.Code("morse", 1800000, -79, c, "CQ CQ CQ DE W7ABC W7ABC NET TONIGHT AT 8 ON THIS REPEAT");
                    radio.Code("morse", 60000, -80, c, "DE KD7YCX/R");
                });
                After(500, () => form.BeginInvoke((Action)(() => Do("OpenEdit", 2))));
                After(1200, () => Shot("codes-channel"));
                After(100, () => OpenNewForm().BeginInvoke((Action)(() => ((FlatButton)typeof(NewForm).GetField("dtmfLog", Hidden).GetValue(OpenNewForm())).PerformClick())));
                After(1000, () => Shot("codes-dtmf"));
                After(100, () => Get<CodeLogForm>("codeLogForm").Close());
                After(300, () => OpenNewForm().BeginInvoke((Action)(() => ((FlatButton)typeof(NewForm).GetField("morseLog", Hidden).GetValue(OpenNewForm())).PerformClick())));
                After(700, () => radio.Code("morse", 9000, -80, Get<List<RadioChannel>>("shownChannels")[2], "DE KD7YCX/R"));
                After(700, () => typeof(CodeLogForm).GetMethod("TickRow", Hidden).Invoke(Get<CodeLogForm>("codeLogForm"), new object[] { 1, false }));
                After(500, () => Shot("codes-morse"));
                After(100, () => Get<CodeLogForm>("codeLogForm").Close());
                After(300, () => CloseWindows());
                After(300, () => form.Close());
                Run();
                return;
            }
            if (only == "edit")
            {
                // A double click on a channel of the Channel page: the window filled in from it
                // (link 12: with the Scan key beside the tones, and Scan on the input;
                // link 22: with Receive only beside the power, then ticked;
                // link 23: with the zones it is in beside the name, their list
                // open, and Delete channel; then a zone's own window).
                radio.LinkVersion = 23;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => form.BeginInvoke((Action)(() => Do("OpenEdit", 2))));
                After(1200, () => Shot("edit-channel"));
                After(100, () => typeof(TickChoice).GetMethod("Open", Hidden).Invoke(typeof(NewForm).GetField("inZones", Hidden).GetValue(OpenNewForm()), null));
                After(600, () => Shot("edit-channel-zones"));
                After(100, () => ((TickChoice)typeof(NewForm).GetField("inZones", Hidden).GetValue(OpenNewForm())).CloseList());
                After(100, () =>
                {
                    NewForm edit = OpenNewForm();
                    var tick = (TickLabel)typeof(NewForm).GetField("rxOnlyTick", Hidden).GetValue(edit);
                    tick.Checked = true;
                    typeof(NewForm).GetMethod("Changed", Hidden).Invoke(edit, null);
                });
                After(500, () => Shot("edit-channel-rxonly"));
                After(100, () => typeof(NewForm).GetMethod("Save", Hidden).Invoke(OpenNewForm(), null));
                After(1500, () => Shot("edit-channel-saved"));
                After(3000, () => form.BeginInvoke((Action)(() => Do("OpenZoneRow", 1))));
                After(1000, () => Shot("edit-zone"));
                After(100, () => CloseWindows());
                After(300, () => form.Close());
                Run();
                return;
            }
            if (only == "watch")
            {
                // Channel Watch (link 13): its key lit on the Channel page's
                // bar, and its window: the channel picked and Active over the
                // channel's own settings.
                radio.LinkVersion = 13;
                radio.WatchChannel = 5;
                radio.WatchOn = true;
                radio.WatchScan = 3; // both tone scans still wanted: the two ticks ticked
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(4000, () => Shot("watch-bar"));
                After(100, () => form.BeginInvoke((Action)(() => Do("OpenWatch"))));
                After(1200, () => Shot("watch-window"));
                After(100, () => form.Close());
                Run();
                return;
            }
            if (only == "name")
            {
                // The channel's name on the radio's display: the pointer on
                // it, then a click, which opens the channel's window from
                // whatever page is open.
                radio.LinkVersion = 12;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(1500, () => Page("heardPage"));
                After(300, () => HotFlag(RadioDisplay.FlagName));
                After(300, () => Shot("name-pointer-on-it"));
                After(100, () => form.BeginInvoke((Action)(() => Do("OnNameAsked"))));
                After(1200, () => Shot("name-clicked"));
                Run();
                return;
            }
            if (only == "newvfo")
            {
                // New with the VFO set for a repeater: the window starts from
                // its offset and tones as well as its frequency.
                radio.LinkVersion = 11;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => { Get<InputBox>("tuneBox").Text = "446.300"; Do("TuneToTyped"); });
                After(1500, () => Do("AskShiftAndTone", -5000000L, "1230", true));
                After(1500, () => form.BeginInvoke((Action)(() => Do("OpenNew"))));
                After(1200, () => Shot("new-from-vfo"));
                Run();
                return;
            }
            if (only == "kind")
            {
                // The Channel page's kind keys over the zones: none lit, then DMR.
                radio.LinkVersion = 11;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Shot("channel-kind-none"));
                After(100, () => Do("PickKind", 1));
                After(2500, () => Shot("channel-kind-dmr"));
                Run();
                return;
            }
            if (only == "shift")
            {
                // The offset and tone panel alone, under the display's lines:
                // as it opens, with Talk around ticked and the display saying
                // it, with something typed wrong, and on DMR. The panel opens
                // as a drop-down, which the pictures do not take: the same
                // panel in a window of its own where it opens.
                radio.LinkVersion = 25;
                Form panel = null;
                Control inside = null;
                Action<object[]> open = args =>
                {
                    if (panel != null)
                    {
                        panel.Close();
                    }
                    Rectangle line = ((RadioDisplay)typeof(HeaderBar).GetField("display", Hidden).GetValue(Get<HeaderBar>("header"))).LineOf(RadioDisplay.FlagOffset);
                    inside = (Control)Activator.CreateInstance(typeof(ShiftTonePanel), BindingFlags.NonPublic | BindingFlags.Instance, null, args, null);
                    panel = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = Theme.LineStrong, Padding = new Padding(1) };
                    panel.ClientSize = new Size(inside.Width + 2, inside.Height + 2);
                    panel.Location = Get<HeaderBar>("header").PointToScreen(new Point(line.Left, line.Bottom + Theme.S(4)));
                    inside.Dock = DockStyle.Fill;
                    panel.Controls.Add(inside);
                    panel.Show(form);
                };
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(2500, () => open(new object[] { 147240000L, 600000L, "1622", "0", true, true, false, false, false }));
                After(800, () => Shot("shift-panel"));
                After(100, () => Do("AskTalkaround", true));
                After(1500, () => open(new object[] { 147240000L, 600000L, "1622", "D031", true, true, false, true, true }));
                After(800, () => Shot("shift-panel-talk-around"));
                After(100, () =>
                {
                    // The input tone's key: every tone, in the panel's place.
                    foreach (Control c in inside.Controls) { if (c is ToneBox) { ((ToneBox)c).Key.PerformClick(); break; } }
                    panel.ClientSize = new Size(Theme.S(502), Theme.S(292));
                });
                After(500, () => Shot("shift-panel-tones"));
                After(100, () => open(new object[] { 442850000L, 5000000L, "0", "0", false, true, false, false, false }));
                After(800, () => Shot("shift-panel-dmr"));
                Run();
                return;
            }
            if (only == "channel")
            {
                // The Channel page alone, with its Scan-skip boxes: one ticked from here.
                radio.LinkVersion = 11;
                After(300, () => radio.State = Pretend.Working);
                After(5000, () => Page("channelPage"));
                After(2500, () => Do("SwitchToRow", 3));
                After(2500, () => Shot("channel-tone"));
                After(100, () => { Get<InputBox>("tuneBox").Text = "447.725"; Do("TuneToTyped"); });
                After(1500, () => Do("AskShiftAndTone", -5000000L, "1000", true));
                After(1500, () => Shot("channel-vfo-tone"));
                // The panel opens as a drop-down, which the pictures do not
                // take: the same panel in a window of its own where it opens.
                Form panel = null;
                Control inside = null;
                After(100, () =>
                {
                    Rectangle line = ((RadioDisplay)typeof(HeaderBar).GetField("display", Hidden).GetValue(Get<HeaderBar>("header"))).LineOf(RadioDisplay.FlagTone);
                    inside = (Control)Activator.CreateInstance(typeof(ShiftTonePanel), BindingFlags.NonPublic | BindingFlags.Instance, null, new object[] { 447725000L, -5000000L, "1000", "D031", true, true, false, true, false }, null);
                    panel = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = Theme.LineStrong, Padding = new Padding(1) };
                    panel.ClientSize = new Size(inside.Width + 2, inside.Height + 2);
                    panel.Location = Get<HeaderBar>("header").PointToScreen(new Point(line.Left, line.Bottom + Theme.S(4)));
                    inside.Dock = DockStyle.Fill;
                    panel.Controls.Add(inside);
                    panel.Show(form);
                });
                After(800, () => Shot("channel-shift-tone"));
                After(100, () =>
                {
                    // Typed wrong: what the panel says.
                    var boxes = new System.Collections.Generic.List<InputBox>();
                    foreach (Control c in inside.Controls) { if (c is InputBox) boxes.Add((InputBox)c); }
                    boxes[0].Text = "+0.6x";
                });
                After(500, () => Shot("channel-shift-tone-typed"));
                After(100, () => panel.Close());
                After(100, () => Do("AskToneScan", false));
                After(1500, () => Shot("channel-tone-scan"));
                After(100, () => Do("OnScanAsked", Connection.ScanStop));
                After(100, () => Do("AskMode", "DMR", false));
                After(1500, () => Do("AskSlot", 2, false));
                After(1500, () => Shot("channel-dmr-slot"));
                Run();
                return;
            }

            // No radio yet: the cable is out.
            After(1600, () => Shot("01-looking"));
            After(100, () => radio.State = Pretend.Working);

            // Connected. A car is heard, and then a message for this station.
            After(5200, () => radio.Hear(FrameOf(stations[2])));
            After(1500, () => radio.Hear(PretendRadio.Frame("K7DEF", "APRS", "", ":" + Me.PadRight(9) + ":Are you coming to the hamfest on Saturday?{31")));
            After(1700, () => radio.Hear(FrameOf(stations[0])));
            After(450, () => Shot("02-heard"));
            After(100, () =>
            {
                Get<DataList>("heard").SelectedIndex = 3;
                Get<InputBox>("heardSearch").Text = "";
            });
            After(300, () => Shot("03-heard-picked"));

            // Messages: the conversation with the message just received.
            After(100, () => Page("messagesPage"));
            After(500, () => Shot("04-messages-new"));
            After(100, () =>
            {
                Get<DataList>("conversations").SelectedIndex = 1;
            });
            After(300, () =>
            {
                Get<InputBox>("messageText").Text = "On my way now";
                Do("SendMessageNow");
            });
            After(1500, () => Shot("05-messages-sent"));
            After(3200, () => Shot("06-messages-delivered"));

            // A message nobody answers: the button under it stops the tries.
            // Then its conversation is deleted (the question it asks first
            // is Windows' own box, and not pictured).
            After(100, () =>
            {
                Do("StartMessageTo", "N7GHI-7");
                Get<InputBox>("messageText").Text = "Are you on the air tonight?";
                Do("SendMessageNow");
            });
            After(1500, () => Shot("06b-messages-unanswered"));
            After(100, () =>
            {
                foreach (Control c in Get<ChatView>("conversation").Controls)
                {
                    var button = c as FlatButton;
                    if (button != null && button.Visible)
                    {
                        button.PerformClick();
                        return;
                    }
                }
                Console.Error.WriteLine("No Stop trying button to press.");
            });
            After(500, () => Shot("06c-messages-stopped"));
            After(100, () => Do("DeleteConversationNow", "N7GHI-7", null));
            After(500, () => Shot("06d-messages-deleted"));

            // The search: the conversations that have the word, and in the
            // one opened, the word marked. A long message is laid out line by
            // line for its marks. Then a callsign, two words in the other
            // order from the message's, and nothing found.
            After(100, () => Get<InputBox>("messageSearch").Text = "new");
            After(400, () => Shot("06e-messages-search"));
            After(100, () => Do("ShowConversation", "W7ABC-9"));
            After(400, () => Shot("06f-messages-search-opened"));
            After(100, () => Get<InputBox>("messageSearch").Text = "k7d");
            After(400, () => Shot("06g-messages-search-callsign"));
            After(100, () =>
            {
                Get<InputBox>("messageSearch").Text = "saturday hamfest";
                Do("ShowConversation", "K7DEF");
            });
            After(400, () => Shot("06h-messages-search-two-words"));
            After(100, () => Get<InputBox>("messageSearch").Text = "hamfest sunday");
            After(400, () => Shot("06i-messages-search-nothing"));
            After(100, () => Get<InputBox>("messageSearch").Text = "");

            After(100, () => Do("OpenPackets"));
            After(200, () => radio.Hear(FrameOf(stations[5])));
            After(500, () => Shot("07-packets"));
            After(100, () => CloseWindows());

            // Channel: the lists come from the radio; then switch.
            After(100, () => Page("channelPage"));
            After(2500, () => Shot("08-channel"));
            After(100, () =>
            {
                Get<DataList>("channelList").SelectedIndex = 9;
                Get<DataList>("channelList").EnsureVisible(9);
            });
            After(200, () => Do("SwitchToSelectedChannel"));
            After(1800, () => Shot("09-channel-switched"));
            After(100, () =>
            {
                radio.MenuOpen = true;
                Get<DataList>("channelList").SelectedIndex = 12;
                Do("SwitchToSelectedChannel");
            });
            After(1200, () => Shot("10-channel-refused"));
            After(50, () =>
            {
                radio.MenuOpen = false;
                Get<DataList>("zoneList").SelectedIndex = 1;
            });
            After(1500, () => Shot("11-channel-dmr-zone"));

            After(100, () => Page("settingsPage"));
            After(400, () => Shot("12-settings"));
            After(100, () => Do("OpenDetails"));
            After(400, () => Shot("13-details"));
            After(100, () => CloseWindows());

            // A station's own window.
            After(100, () =>
            {
                Page("heardPage");
                Do("ShowStation", "W7ABC-9");
            });
            After(700, () => Shot("14-station"));
            After(100, () =>
            {
                foreach (Form f in new List<Form>(Enumerate()))
                {
                    if (f != form)
                    {
                        f.Close();
                    }
                }
            });

            // A search with no match, and the smallest window.
            After(200, () => Get<InputBox>("heardSearch").Text = "weather");
            After(400, () => Shot("15-heard-search"));
            Size before = form.Size;
            After(100, () =>
            {
                Get<InputBox>("heardSearch").Text = "";
                before = form.Size;
                form.Size = form.MinimumSize;
            });
            After(500, () => Shot("16-heard-narrow"));
            After(100, () =>
            {
                Page("messagesPage");
                Get<DataList>("conversations").SelectedIndex = 0;
            });
            After(400, () => Shot("17-messages-narrow"));
            After(100, () =>
            {
                Get<InputBox>("messageSearch").Text = "the";
                Do("ShowConversation", "W7ABC-9");
            });
            After(400, () => Shot("17b-messages-search-narrow"));
            // While a found message is being read, messages arrive: the view
            // stays where it is, and a station the search leaves out is
            // listed all the same, its message being new.
            After(100, () =>
            {
                radio.Hear(PretendRadio.Frame("W7ABC-9", "APRS", "", ":" + Me.PadRight(9) + ":Parking is round the back{43"));
                radio.Hear(PretendRadio.Frame("KI7CDE-9", "APRS", "", ":" + Me.PadRight(9) + ":Lunch at noon?{12"));
            });
            After(1500, () => Shot("17c-messages-search-messages-arrive"));
            After(100, () => Get<InputBox>("messageSearch").Text = "");
            After(100, () => Page("channelPage"));
            After(400, () => Shot("18-channel-narrow"));
            After(100, () => Page("settingsPage"));
            After(400, () => Shot("19-settings-narrow"));
            After(100, () =>
            {
                Page("heardPage");
                form.Size = before;
            });

            // Something to put right: an MD-9600 with firmware too old to talk.
            After(300, () => radio.State = Pretend.Unplugged);
            After(3000, () => radio.State = Pretend.OldFirmware);
            After(5200, () => Shot("20-attention"));
            After(100, () => radio.State = Pretend.Working);
            After(4500, () => Shot("21-back"));

            // The radio's panel in the band: a strong signal, the same just
            // gone (the bars falling, the marker left at the top), the
            // microphone's button pressed at 25 W and at 750 mW, a channel
            // with the longest name, and firmware from before the lights.
            After(200, () => radio.Signal(-71, true));
            After(500, () => Shot("22-display-receiving"));
            After(100, () => radio.Signal(PretendRadio.Floor, false));
            After(330, () => Shot("23-display-signal-gone"));
            After(1500, () => radio.Key(true));
            After(500, () => Shot("24-display-transmitting"));
            After(100, () =>
            {
                radio.Key(false);
                radio.PowerMilliwatts = 750;
                radio.TurnTo("Mount Ord 70cm N");   // sixteen characters: the longest name a channel has
            });
            After(300, () => radio.Key(true));
            After(500, () => Shot("25-display-low-power"));
            After(100, () =>
            {
                radio.Key(false);
                radio.PowerMilliwatts = 25000;
                radio.TurnTo("APRS");
                radio.Signal(-104, true);
            });
            After(500, () =>
            {
                before = form.Size;
                form.Size = new Size(Theme.S(1180), Theme.S(620));   // a short window: the band is lower
            });
            After(500, () => Shot("26-display-short-window"));
            After(100, () =>
            {
                form.Size = before;
                radio.Signal(PretendRadio.Floor, false);
                radio.State = Pretend.Unplugged;
            });
            After(3000, () =>
            {
                radio.LinkVersion = 2;
                radio.State = Pretend.Working;
            });
            After(4500, () => Shot("27-display-older-firmware"));

            // The three keys beside the glass. First with firmware that has
            // the lights but does not scan for the PC: the keys are dim, and
            // pressing one says what is needed.
            After(100, () => radio.State = Pretend.Unplugged);
            After(3000, () =>
            {
                radio.LinkVersion = 3;
                radio.State = Pretend.Working;
            });
            After(4500, () => PressKey(0));
            After(600, () => Shot("28-scan-needs-newer-firmware"));
            After(100, () => radio.State = Pretend.Unplugged);
            After(3000, () =>
            {
                radio.LinkVersion = 4;
                radio.State = Pretend.Working;
            });

            // Firmware that scans for the PC but does not set its channel for
            // it (the one before this program's): the card on the Channel
            // page is dim and a note says what is needed; a click on the mode
            // on the glass says so under the band. Channel up still works.
            After(4500, () => Page("channelPage"));
            After(1500, () => Do("OnModeAsked"));
            After(700, () => Shot("28b-settings-need-newer-firmware"));
            After(100, () => PressKey(RadioDisplay.KeyUp));
            After(900, () => Shot("28c-channel-up-with-older-firmware"));
            After(100, () =>
            {
                Page("heardPage");
                radio.State = Pretend.Unplugged;
            });
            After(3000, () =>
            {
                radio.LinkVersion = 6;
                radio.State = Pretend.Working;
            });

            // Scan: the flag on the glass blinks while the channels go by
            // (both halves of the blink are pictured), and the Scan key is lit.
            After(4500, () => PressKey(0));
            After(1200, () => ShotWithFlag(true, "29-scan-moving"));
            After(100, () => ShotWithFlag(false, "30-scan-moving-blink"));
            After(100, () => Page("channelPage"));
            After(600, () => Shot("31-scan-channel-page"));
            After(100, () => Page("heardPage"));

            // Somebody on a repeater: the scan stops there. Nuisance and
            // Continue come alight; the flag stays lit.
            After(100, () => radio.SignalOn = "Shaw Butte");
            After(5200, () => Shot("32-scan-stopped-on-a-channel"));
            After(100, () => Page("channelPage"));
            After(1300, () => Shot("33-scan-stopped-channel-page"));
            After(100, () =>
            {
                Page("heardPage");
                before = form.Size;
                form.Size = form.MinimumSize;
            });
            After(500, () => Shot("34-scan-stopped-narrow"));
            After(100, () =>
            {
                form.Size = new Size(Theme.S(1180), Theme.S(620));
            });
            After(500, () => Shot("35-scan-stopped-short-window"));
            After(100, () => form.Size = before);

            // Nuisance pressed: the scan goes on without that channel.
            After(300, () => PressKey(1));
            After(1100, () => ShotWithFlag(true, "37-scan-after-nuisance"));

            // Stopped with the key; then what the window says when the radio
            // cannot scan (a menu open on it), and when Continue has nothing
            // to continue.
            After(100, () =>
            {
                radio.SignalOn = null;
                PressKey(0);
            });
            After(900, () => Shot("38-scan-ended"));
            After(100, () =>
            {
                radio.MenuOpen = true;
                PressKey(0);
            });
            After(900, () => Shot("39-scan-refused-menu-open"));
            After(100, () =>
            {
                radio.MenuOpen = false;
                PressKey(2);
            });
            After(600, () => Shot("40-continue-with-no-scan"));

            // A DMR channel: no APRS there, said in amber over the callsign,
            // and the panel and its keys stay. A scan of a zone of DMR
            // channels, and its end on one of them.
            After(100, () => radio.GoTo("Phoenix DMR", "Local 9"));
            After(2500, () => Shot("41-dmr-channel"));
            After(100, () => PressKey(0));
            After(1200, () => ShotWithFlag(true, "42-scan-over-dmr-channels"));
            After(100, () => PressKey(0));
            After(1200, () => Shot("43-scan-ended-on-dmr"));
            After(100, () =>
            {
                before = form.Size;
                form.Size = form.MinimumSize;
            });
            After(600, () => Shot("44-dmr-narrow"));
            After(100, () =>
            {
                form.Size = before;
                radio.GoTo("All FM", "APRS");
            });
            After(1500, () => Shot("45-back-on-fm"));

            // The radio set by hand. The card on the Channel page: a
            // frequency typed and tuned (the radio goes to its VFO), then the
            // mode and the squelch of what it is on.
            After(100, () => Page("channelPage"));
            After(600, () =>
            {
                InputBox box = Get<InputBox>("tuneBox");
                box.Box.Focus();
                box.Text = "449.545";
            });
            After(300, () => Shot("46-tune-typed"));
            After(100, () => Do("TuneToTyped"));
            After(900, () => Shot("47-tuned-to-vfo"));
            After(100, () => Do("AskMode", "FMN", false));
            After(700, () => Shot("48-mode-fmn-from-the-page"));
            After(100, () => Do("AskSquelch", 15));
            After(700, () => Shot("49-squelch-70"));
            After(100, () => Do("AskMode", "DMR", false));
            After(700, () => Shot("50-mode-dmr-no-squelch"));
            After(100, () =>
            {
                Get<InputBox>("tuneBox").Text = "300";
                Do("TuneToTyped");
            });
            After(700, () => Shot("51-tune-out-of-band"));
            After(100, () =>
            {
                Get<InputBox>("tuneBox").Text = "two metres";
                Do("TuneToTyped");
            });
            After(500, () => Shot("52-tune-not-a-frequency"));

            // Channel up from the VFO: the first channel of the zone picked.
            // Then three quick presses: three channels on.
            After(100, () =>
            {
                Get<DataList>("zoneList").Focus();
                PressKey(RadioDisplay.KeyUp);
            });
            After(900, () => Shot("53-channel-up-from-vfo"));
            After(100, () =>
            {
                PressKey(RadioDisplay.KeyUp);
                PressKey(RadioDisplay.KeyUp);
                PressKey(RadioDisplay.KeyUp);
            });
            After(1200, () => Shot("54-channel-up-three"));
            After(100, () => PressKey(RadioDisplay.KeyDown));
            After(900, () => Shot("55-channel-down"));

            // Another zone clicked on the page: channel down takes the radio
            // into it, to its last channel.
            After(100, () => Get<DataList>("zoneList").SelectedIndex = 2);
            After(900, () => PressKey(RadioDisplay.KeyDown));
            After(900, () => Shot("56-channel-down-into-another-zone"));

            // One click on a channel's row.
            After(100, () => Get<DataList>("zoneList").SelectedIndex = 3);
            After(900, () =>
            {
                Get<DataList>("channelList").SelectedIndex = 4;
                Do("SwitchToSelectedChannel");
            });
            After(900, () => Shot("57-channel-clicked"));

            // The flags on the glass: the mode clicked twice (FMN to DMR, to
            // FM), then the power: from 25 W up to 40 W and round to 100 mW.
            After(100, () => Do("OnModeAsked"));
            After(700, () => Shot("58-mode-flag-clicked"));
            After(100, () => Do("OnModeAsked"));
            After(700, () => Do("OnPowerAsked"));
            After(700, () => Shot("59-power-40w"));
            After(100, () =>
            {
                Do("OnPowerAsked");
                Do("OnPowerAsked");
            });
            After(900, () => HotFlag(RadioDisplay.FlagPower));
            After(200, () => Shot("60-power-250mw-pointer-on-it"));
            After(100, () => HotFlag(RadioDisplay.FlagMode));
            After(200, () => Shot("61-pointer-on-the-mode"));
            After(100, () =>
            {
                HotFlag(RadioDisplay.FlagNone);
                radio.PowerMilliwatts = 25000;
            });

            // What the radio refuses: a menu open on it, asked from the glass
            // (said under the band) and from the page (said at its foot).
            After(100, () =>
            {
                radio.MenuOpen = true;
                Do("OnModeAsked");
            });
            After(900, () => Shot("62-mode-refused-menu-open"));
            After(100, () => Do("AskSquelch", 5));
            After(700, () => Shot("63-squelch-refused-menu-open"));
            After(100, () => radio.MenuOpen = false);

            // While the radio scans: the mode and the power wait for the scan
            // to be stopped.
            After(100, () => PressKey(0));
            After(900, () => Do("OnPowerAsked"));
            After(900, () => Shot("64-power-while-scanning"));
            After(100, () => PressKey(0));

            // The page in the smallest window, and in a short one.
            After(900, () =>
            {
                before = form.Size;
                form.Size = form.MinimumSize;
            });
            After(600, () => Shot("65-channel-page-narrow"));
            After(100, () => form.Size = new Size(Theme.S(1180), Theme.S(620)));
            After(600, () => Shot("66-channel-page-short-window"));
            After(100, () =>
            {
                form.Size = before;
                Page("heardPage");
            });

            // Listen: the tall key at the right of the panel. Pressed, its
            // lamp is lit; while somebody talks the loudspeaker's waves are.
            After(300, () => PressKey(RadioDisplay.KeyListen));
            After(900, () => Shot("67-listen-on"));
            After(100, () =>
            {
                radio.Talking = true;
                radio.Signal(-82, true);
            });
            After(900, () => Shot("68-listen-sound-arriving"));

            // The volume knob over the Listen key: dragged up two steps, the
            // picture taken with the button still down (the display shows
            // VOL); let go, the meter is back a moment later; turned to Off
            // by the wheel; and back to 8 with the keys.
            After(300, () =>
            {
                // In one step: the preview moves the pointer away before each,
                // and a move without the button would end the drag.
                DragKnob(0);
                DragKnob(-Theme.S(7) * 2 - Theme.S(3));
            });
            After(400, () => Shot("68b-volume-turning"));
            After(100, () => DragKnob(int.MinValue));
            After(2200, () => Shot("68c-volume-set"));
            After(100, () => WheelKnob(-KnobTurn.Notch * 12));
            After(400, () => Shot("68d-volume-off"));
            After(2000, () => Knob().Step(8));
            After(100, () => Page("settingsPage"));
            After(300, () => BringPanelUp("listenSwitch"));
            After(300, () => Shot("69-listen-settings"));
            After(100, () => Do("OpenDetails"));
            After(600, () => Shot("70-listen-details"));
            After(100, () => CloseWindows());
            After(100, () =>
            {
                Page("heardPage");
                before = form.Size;
                form.Size = form.MinimumSize;
            });
            After(600, () => Shot("71-listen-narrow"));
            After(100, () => Page("settingsPage"));
            After(300, () => BringPanelUp("listenSwitch"));
            After(300, () => Shot("72-listen-settings-narrow"));
            After(100, () =>
            {
                Page("heardPage");
                form.Size = new Size(Theme.S(1180), Theme.S(620));
            });
            After(600, () => Shot("73-listen-short-window"));
            After(100, () => form.Size = before);

            // A DMR call is heard the same way.
            After(100, () => radio.GoTo("Phoenix DMR", "Local 9"));
            After(1500, () => Shot("74-listen-dmr-call"));
            After(100, () => radio.GoTo("All FM", "Shaw Butte"));

            // This PC cannot play it: a cross on the key, and a sentence.
            After(1200, () =>
            {
                PressKey(RadioDisplay.KeyListen);
                sound.Fails = SoundOut.NoOutput;
            });
            After(900, () => PressKey(RadioDisplay.KeyListen));
            After(1500, () => Shot("75-listen-no-sound-output"));
            After(100, () =>
            {
                sound.Fails = null;
                radio.Talking = false;
                radio.Signal(PretendRadio.Floor, false);
            });
            After(900, () => PressKey(RadioDisplay.KeyListen));
            After(1500, () => Shot("76-listen-off"));

            // Firmware from before the radio's sound: the key is dim, and
            // pressing it says what is needed.
            After(100, () => radio.State = Pretend.Unplugged);
            After(3000, () =>
            {
                radio.LinkVersion = 5;
                radio.State = Pretend.Working;
            });
            After(4500, () => PressKey(RadioDisplay.KeyListen));
            After(900, () => Shot("77-listen-needs-newer-firmware"));
            After(100, () => Page("settingsPage"));
            After(300, () => BringPanelUp("listenSwitch"));
            After(300, () => Shot("78-listen-settings-older-firmware"));
            After(100, () => Page("heardPage"));

            After(300, () =>
            {
                if (!stay)
                {
                    form.Close();
                    return;
                }
                // Left open: stations keep arriving, a few seconds apart.
                var air = new Timer { Interval = 2500 };
                air.Tick += (s, e) =>
                {
                    air.Interval = 1500 + random.Next(6000);
                    radio.Hear(FrameOf(AnyStation()));
                };
                air.Start();
            });

            Run();
        }

        // The Audio page: REC pressed, somebody talks three times (each a
        // recording), and one of them played.
        // The PTT key at the far right of the panel: ready, on the air with a
        // sound file (the pretend radio keys and does not play it), and the
        // Settings card that says where the sound comes from.
        private static void PlayTalk()
        {
            After(300, () => radio.State = Pretend.Working);
            After(5000, () => Shot("talk-01-ready"));
            After(100, () =>
            {
                Settings s = Get<Settings>("settings");
                s.TalkFile = @"C:\Users\Ham\Music\Net announcement.mp3";
                Set("talkSamples", new float[8000 * 42]);
                Set("talkSamplesFor", s.TalkFile);
                Do("ShowTalkFile");
                Do("OnPttPressed");
            });
            After(1200, () => Shot("talk-02-on-air"));
            After(100, () => Do("OnPttReleased"));
            After(800, () => Page("settingsPage"));
            After(300, () => BringPanelUp("talkMicChoice"));
            After(600, () => Shot("talk-03-settings"));
            // The microphone's test: talking, too quiet, and a microphone
            // that gives no sound at all.
            After(100, () =>
            {
                MicTest.Open = name => new PretendMic();
                PretendMic.Loud = 0.2f;
                Do("StartMicTest");
            });
            After(1200, () => Shot("talk-test-01-good"));
            After(100, () => PretendMic.Loud = 0.01f);
            After(2600, () => Shot("talk-test-02-quiet"));
            After(100, () => PretendMic.Loud = 0f);
            After(2600, () => Shot("talk-test-03-no-sound"));
            After(100, () => Do("StopMicTest"));
            After(300, () => Shot("talk-test-04-stopped"));
            After(100, () =>
            {
                radio.State = Pretend.Unplugged;
            });
            After(3000, () =>
            {
                radio.LinkVersion = 6;
                radio.State = Pretend.Working;
            });
            After(4500, () => Page("heardPage"));
            After(300, () => Do("OnPttPressed"));
            After(700, () => Shot("talk-04-needs-newer-firmware"));
        }

        // The Maps page: the afternoon's stations on the street map, a
        // station's card, the other two maps, the smallest window.
        private static void PlayMap()
        {
            After(300, () => radio.State = Pretend.Working);
            After(5200, () => radio.Hear(FrameOf(stations[0])));
            After(400, () => radio.Hear(FrameOf(stations[5])));
            After(400, () => Page("mapPage"));
            After(1500, () => Shot("map-01-street"));
            After(100, () => radio.Hear(FrameOf(new Station { Call = "KJ7XYZ-14", Path = "WIDE1-1", Info = ":W7ABC-9  :Running late, save me a seat{12" })));
            After(700, () => Shot("map-01b-message-heard"));
            After(4000, () => Shot("map-01c-message-after"));
            After(100, () => Do("PickOnMap", "W7ABC-9"));
            After(600, () => Shot("map-02-card"));
            After(100, () => Do("PickOnMap", "N7CHS-9"));
            After(600, () => Shot("map-02b-tune-card"));
            // Signal: a station heard direct (K7DEF), one through a digipeater the
            // map knows (W7ABC-9 through SHAWBT), weak and strong, the filter.
            After(100, () => radio.Hear(FrameOf(stations[3]), -71));
            After(900, () => radio.Hear(FrameOf(stations[1]), -104));
            After(900, () => radio.Hear(FrameOf(stations[6]), -88));
            After(900, () => radio.Hear(FrameOf(stations[0]), -79));
            After(1200, () => Do("PickOnMap", "K7DEF"));
            After(600, () => Shot("map-08-direct-card"));
            After(100, () => Do("PickOnMap", "W7ABC-9"));
            After(600, () => Shot("map-09-digi-card"));
            // Center on selected: the map keeps W7ABC-9 in its middle and goes after it as it moves;
            // then Center on new (Selected goes off), and Center on new clicked again (neither on).
            Size mapBefore = Size.Empty;
            After(100, () => { mapBefore = form.Size; form.Size = new Size(Theme.S(1920), Theme.S(900)); });   // wide: the bar has room for both
            After(100, () => Flip(Get<TickLabel>("mapFollowPicked")));
            After(1000, () => Shot("map-13-follow-selected"));
            After(100, () => radio.Hear(FrameOf(new Station { Call = "W7ABC-9", Path = "SHAWBT*,WIDE2-1", Info = "!3332.20N/11202.60W>060/035 Heading to the club meeting" })));
            After(1500, () => Shot("map-13b-follow-moved"));
            After(100, () => Flip(Get<TickLabel>("mapFollow")));
            After(400, () => Shot("map-13c-new-on"));
            After(100, () => Flip(Get<TickLabel>("mapFollow")));
            After(400, () => Shot("map-13d-neither"));
            After(100, () => form.Size = mapBefore);
            // The Filters window, under its key; Through a digipeater unticked: the map behind follows.
            After(100, () => Do("PickOnMap", new object[] { null }));
            After(100, () => form.BeginInvoke((Action)(() => Do("OpenMapFilters"))));
            After(1200, () => Shot("map-10-filters"));
            After(100, () => typeof(TickLabel).GetMethod("Flip", Hidden).Invoke(typeof(MapFilterForm).GetField("digi", Hidden).GetValue(OpenFilterForm()), null));
            After(1000, () => Shot("map-11-direct-only"));
            After(100, () => OpenFilterForm().Close());   // Cancel: back as it was
            After(100, () => Get<MapView>("map").ZoomBy(-2));
            After(1500, () => Shot("map-12-zoomed-out"));
            After(100, () => Get<MapView>("map").ZoomBy(2));
            After(100, () => Get<Segmented>("mapLayerChoice").SelectedIndex = 2);
            After(1500, () => Shot("map-03-dark"));
            After(100, () => Get<Segmented>("mapLayerChoice").SelectedIndex = 1);
            After(100, () => Do("PickOnMap", new object[] { null }));
            After(100, () => Do("FitMapToStations"));
            After(1500, () => Shot("map-04-topo-all"));
            After(100, () => SlideTo(Get<Slider>("mapOpacity"), 0.4));
            After(800, () => Shot("map-04a-topo-faded"));
            After(100, () => SlideTo(Get<Slider>("mapOpacity"), 1.0));
            After(100, () => Get<InputBox>("mapSearch").Text = "W7");
            After(800, () => Shot("map-04b-search"));
            After(100, () => Get<InputBox>("mapSearch").Text = "");
            After(100, () =>
            {
                MapFilter f = new MapFilter();
                f.HideKinds.UnionWith(Aprs.KindOrder);
                f.HideKinds.Remove("Weather");
                Get<Settings>("settings").MapFilter = f;
                Do("ShowMapFilterKey");
                Do("RefreshMapNow");
            });
            After(1000, () => Shot("map-07-weather"));
            After(100, () => form.Size = form.MinimumSize);
            After(100, () => Do("PickOnMap", "KJ7XYZ-14"));
            After(1500, () => Shot("map-05-smallest"));
            After(100, () => form.Close());
        }

        // A map tile made up here, in the colours of the map it stands for:
        // its land, streets every quarter, and its own address.
        private static Bitmap PretendTile(MapLayer layer, int z, int x, int y)
        {
            bool dark = false;   // the Dark map is the street map's tiles, turned dark by the program
            Color land = dark ? Color.FromArgb(0x26, 0x29, 0x2C) : (layer == MapLayers.Topo) ? Color.FromArgb(0xE6, 0xE4, 0xCF) : Color.FromArgb(0xF2, 0xEF, 0xE9);
            Color street = dark ? Color.FromArgb(0x3C, 0x40, 0x44) : Color.White;
            Color edge = dark ? Color.FromArgb(0x1A, 0x1C, 0x1E) : Color.FromArgb(0xD6, 0xD0, 0xC6);
            var b = new Bitmap(256, 256);
            using (Graphics g = Graphics.FromImage(b))
            using (var road = new Pen(street, 5))
            using (var side = new Pen(edge, 7))
            using (var ink = new SolidBrush(Color.FromArgb(dark ? 0x60 : 0xB0, dark ? 0x60 : 0xA8, dark ? 0x60 : 0x9C)))
            using (var font = new Font(FontFamily.GenericSansSerif, 9f))
            {
                g.Clear(land);
                for (int i = 32; i < 256; i += 64)
                {
                    g.DrawLine(side, i, 0, i, 256);
                    g.DrawLine(side, 0, i, 256, i);
                }
                for (int i = 32; i < 256; i += 64)
                {
                    g.DrawLine(road, i, 0, i, 256);
                    g.DrawLine(road, 0, i, 256, i);
                }
                g.DrawString(z + "/" + x + "/" + y, font, ink, 4, 4);
            }
            return b;
        }

        // The Pictures page: empty, Receive on, a Robot 36 picture heard from
        // the pretend radio (part way and done), and the smallest window.
        private static void PlayPictures()
        {
            SstvMode mode = SstvMode.ByName("Robot 36");
            float[] sound = SstvEncoder.Encode(mode, PreviewPicture(mode.Width, mode.Height));
            After(300, () => radio.State = Pretend.Working);
            After(5000, () => Page("picturesPage"));
            After(600, () => Shot("pictures-01-off"));
            After(100, () =>
            {
                Get<TickLabel>("receiveTick").Checked = true;
                Do("OnReceivePicturesChanged");
            });
            After(1500, () => Shot("pictures-02-waiting"));
            After(100, () =>
            {
                radio.Heard = sound;
                radio.Talking = true;
                radio.Signal(-72, true);
            });
            After(20000, () => Shot("pictures-03-receiving"));
            After((int)(mode.Seconds * 1000) - 20000 + 2500, () =>
            {
                radio.Talking = false;
                radio.Heard = null;
                radio.Signal(PretendRadio.Floor, false);
            });
            After(1500, () => Shot("pictures-04-received"));
            Size before = form.Size;
            After(100, () =>
            {
                before = form.Size;
                form.Size = form.MinimumSize;
            });
            After(600, () => Shot("pictures-05-smallest"));
            After(100, () => form.Size = before);
            string photo = Path.Combine(Program.DataFolder, "photo.png");
            After(100, () =>
            {
                using (var b = new Bitmap(800, 600))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.Clear(Color.FromArgb(30, 60, 110));
                        g.FillEllipse(Brushes.Orange, 250, 150, 300, 300);
                    }
                    b.Save(photo, ImageFormat.Png);
                }
                Do("SendPictureFile", photo);
            });
            After(4000, () => Shot("pictures-06-sending"));
            After(100, () => form.Close());
        }

        // A made-up photograph: sky, sun, hills, a mast, and a callsign.
        private static int[] PreviewPicture(int width, int height)
        {
            using (var b = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (var sky = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, width, height), Color.FromArgb(40, 90, 170), Color.FromArgb(250, 180, 110), 90f))
                    {
                        g.FillRectangle(sky, 0, 0, width, height);
                    }
                    g.FillEllipse(new SolidBrush(Color.FromArgb(255, 230, 120)), width * 0.65f, height * 0.18f, height * 0.22f, height * 0.22f);
                    g.FillPolygon(new SolidBrush(Color.FromArgb(70, 110, 60)), new[] { new PointF(0, height), new PointF(0, height * 0.7f), new PointF(width * 0.3f, height * 0.5f), new PointF(width * 0.55f, height * 0.72f), new PointF(width * 0.8f, height * 0.58f), new PointF(width, height * 0.75f), new PointF(width, height) });
                    using (var mast = new Pen(Color.FromArgb(40, 40, 45), 3))
                    {
                        g.DrawLine(mast, width * 0.3f, height * 0.5f, width * 0.3f, height * 0.18f);
                        g.DrawLine(mast, width * 0.25f, height * 0.24f, width * 0.35f, height * 0.24f);
                    }
                    using (var font = new Font(FontFamily.GenericSansSerif, height / 9f, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        g.DrawString("KD7YCX", font, Brushes.White, height / 30f, height / 40f);
                    }
                }
                var pixels = new int[width * height];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        pixels[y * width + x] = b.GetPixel(x, y).ToArgb();
                    }
                }
                return pixels;
            }
        }

        // Decode Channel: the key in the band, and its window as it waits,
        // with packets, codes and an alert decoded, then a DMR station found.
        private static void PlayDecode()
        {
            After(300, () =>
            {
                radio.LinkVersion = 29;
                radio.State = Pretend.Working;
            });
            After(4900, () => form.ClientSize = new Size(Theme.S(1390), Theme.S(880)));
            After(1500, () => Shot("decode-01-key"));
            After(100, () => form.BeginInvoke((Action)(() => Do("OnDecodeAsked"))));
            After(1500, () => Shot("decode-02-listening"));
            After(100, () => radio.Hear(FrameOf(stations[0])));
            After(1200, () => radio.Hear(FrameOf(stations[1])));
            After(1200, () =>
            {
                Do("OnDecoded", new DecodeItem { Kind = DecodeKind.Dtmf, WhenUtc = DateTime.UtcNow, Dbm = -97, Code = new HeardCode { Kind = HeardCodeKind.Dtmf, Text = "147*0#", Dbm = -97 } });
                Do("OnDecoded", new DecodeItem { Kind = DecodeKind.Morse, WhenUtc = DateTime.UtcNow, Dbm = -101, Code = new HeardCode { Kind = HeardCodeKind.Morse, Text = "DE W7ATV", Dbm = -101 } });
                Do("OnDecoded", new DecodeItem { Kind = DecodeKind.Digital, WhenUtc = DateTime.UtcNow.AddSeconds(-40), Earlier = true });
                Do("OnDecoded", new DecodeItem { Kind = DecodeKind.Alert, WhenUtc = DateTime.UtcNow, Alert = SameAlert.Parse("ZCZC-WXR-SVR-004013-004021-004007+0045-" +
                    DateTime.UtcNow.DayOfYear.ToString("000") + DateTime.UtcNow.ToString("HHmm") + "-KPSR/NWS-", DateTime.UtcNow) });
            });
            After(700, () => Shot("decode-03-text"));
            After(100, () =>
            {
                radio.DmrOnAir = true;
                radio.Signal(-84, false);
            });
            After(2500, () => radio.Talker(3104123, 3100, false, 2, "W7ABC Kevin", -84));
            After(1800, () => Shot("decode-04-dmr"));
            After(100, () => radio.TalkerGone());
            After(2500, () => Do("OnDecoded", new DecodeItem { Kind = DecodeKind.Sstv, WhenUtc = DateTime.UtcNow, Picture = new SstvPicture
            {
                Mode = SstvMode.All[0], Rows = SstvMode.All[0].Height, Complete = true, When = DateTime.UtcNow,
                Pixels = PreviewPicture(SstvMode.All[0].Width, SstvMode.All[0].Height),
            } }));
            After(700, () => Shot("decode-05-picture"));
            After(100, () =>
            {
                foreach (Form f in Application.OpenForms)
                {
                    if (f is DecodeForm)
                    {
                        f.Close();
                        break;
                    }
                }
            });
            After(1200, () => Shot("decode-06-closed"));
        }

        // The Crossband page: as it is first opened, filled from two channels,
        // listening, relaying both ways with recordings, and ended by a key.
        private static void PlayCrossband()
        {
            After(300, () =>
            {
                radio.LinkVersion = 28;
                radio.State = Pretend.Working;
            });
            After(4900, () => form.ClientSize = new Size(Theme.S(1380), Theme.S(880)));
            After(100, () => Page("crossPage"));
            After(2500, () => Shot("crossband-01-empty"));
            After(100, () =>
            {
                Get<InputBox>("crossIn").Text = "446";
                Get<ToneBox>("crossInTone").Pick("1000");
                Get<InputBox>("crossOut").Text = "146.52";
                Do("TakeCross", false);
                CrossSay("two frequencies typed, one way");
                Get<FlatButton>("crossKey").PerformClick();
            });
            After(600, () => Get<FlatButton>("crossKey").PerformClick());
            After(600, () =>
            {
                Get<Segmented>("crossWays").SelectedIndex = 1;
                CrossSay("the same, both ways");
                Get<FlatButton>("crossKey").PerformClick();
            });
            After(1500, () => Shot("crossband-02-listening"));
            After(100, () =>
            {
                radio.Talking = true;
                radio.CrossbandNow(2);
            });
            After(2600, () => Shot("crossband-03-relaying"));
            After(100, () =>
            {
                radio.Talking = false;
                radio.CrossbandNow(1);
            });
            After(2500, () =>
            {
                radio.Talking = true;
                radio.CrossbandNow(3);
            });
            After(2600, () =>
            {
                radio.Talking = false;
                radio.CrossbandNow(1);
            });
            After(2500, () => Shot("crossband-04-recordings"));
            After(100, () => radio.EndCrossband("radio"));
            After(700, () => Shot("crossband-05-key-on-radio"));
            After(100, () =>
            {
                // A repeater's channel as the output.
                var pick = Get<ChoiceButton>("crossOutPick");
                for (int i = 0; i < pick.Count; i++)
                {
                    if (pick.TextAt(i) == "White Tanks 2M")
                    {
                        pick.Choose(i);
                    }
                }
                Do("OnCrossPicked", false);
                Do("TakeCross", false);
                CrossSay("a repeater's saved channel as the output");
                Get<FlatButton>("crossKey").PerformClick();
            });
            After(1500, () => radio.CrossbandNow(2));
            After(700, () => Shot("crossband-05b-repeater"));
            After(100, () => Get<FlatButton>("crossKey").PerformClick());
            After(600, () =>
            {
                // The same frequency typed over the repeater's channel.
                Get<InputBox>("crossOut").Text = "146.94";
                Do("TakeCross", false);
                CrossSay("146.94 typed over it");
                Get<FlatButton>("crossKey").PerformClick();
            });
            After(600, () => Get<FlatButton>("crossKey").PerformClick());
            After(600, () =>
            {
                // What the build with offset boxes may have left in the settings.
                Get<Settings>("settings").Crossband.BackOutHz = 441000000;
                Do("FillCross");
                CrossSay("an input left transmitting elsewhere by old settings");
            });
            After(600, () => Shot("crossband-05c-old-settings"));
            After(100, () =>
            {
                Get<InputBox>("crossIn").Text = "446.0";
                Do("TakeCross", false);
                CrossSay("its frequency typed again");
                Get<FlatButton>("crossKey").PerformClick();
            });
            After(600, () => Get<FlatButton>("crossKey").PerformClick());
            After(700, () => form.ClientSize = new Size(Theme.S(780), Theme.S(540)));
            After(700, () => Shot("crossband-06-narrow"));
            After(100, () => Get<Segmented>("crossWays").SelectedIndex = 0);
            After(700, () => Shot("crossband-07-narrow-one-way"));
            After(300, () =>
            {
                if (!stay)
                {
                    form.Close();
                }
            });
        }

        // The Crossband page in a line: each side's channel, frequency and where
        // it transmits when the panel says so.
        private static void CrossSay(string what)
        {
            Func<string, string, string, string> side = (pick, box, sends) =>
            {
                var p = Get<ChoiceButton>(pick);
                var fact = Get<TextLabel>(sends);
                return "[" + p.TextAt(p.SelectedIndex) + "] " + Get<InputBox>(box).Text + (fact.Visible ? ", TRANSMITS ON " + fact.Text : "");
            };
            Console.WriteLine("PAGE SHOWS (" + what + ") input " + side("crossInPick", "crossIn", "crossInSends") + "; output " + side("crossOutPick", "crossOut", "crossOutSends"));
        }

        // The Waterfall page: empty, its first lines, a full picture with the
        // pointer on a signal, a key pressed on the radio, a wide range, and
        // a signal clicked (the radio put on it, and Back).
        private static void PlayWaterfall()
        {
            After(300, () =>
            {
                radio.LinkVersion = 12;
                radio.SweepSpeed = 12;   // lines enough for a picture in a few seconds
                radio.State = Pretend.Working;
            });
            After(5000, () => Page("waterPage"));
            After(1500, () => Shot("waterfall-01-empty"));
            After(100, () => Get<FlatButton>("waterKey").PerformClick());
            After(1800, () => Shot("waterfall-02-first-lines"));
            After(15000, () =>
            {
                // On White Tanks 2M, 146.940, a little way down the waterfall.
                WaterfallView view = Get<WaterfallView>("waterView");
                int wide = view.Width - Theme.S(54) - Theme.S(14);
                view.PointAt(new Point(Theme.S(54) + (int)((146.940 - 144.0) / 4.0125 * wide) + 1, view.Height - Theme.S(150)));
            });
            After(300, () => Shot("waterfall-03-pointer"));
            After(100, () => Get<WaterfallView>("waterView").PointAt(new Point(-1, -1)));
            After(300, () => Shot("waterfall-04-scanning"));
            After(100, () => SlideTo(Get<Slider>("waterReach"), 1.0));   // Sensitivity, all the way up
            After(500, () => Shot("waterfall-04b-most-sensitive"));
            After(100, () => SlideTo(Get<Slider>("waterReach"), (Settings.WaterReachMost - Settings.WaterReachDefault) / (double)(Settings.WaterReachMost - Settings.WaterReachLeast)));
            After(100, () => radio.EndSweep("key"));
            After(700, () => Shot("waterfall-05-key-on-radio"));
            After(100, () =>
            {
                Get<ChoiceButton>("waterRange").Choose(2);   // 70 cm repeaters
                Do("ShowWaterRange");
                Get<FlatButton>("waterKey").PerformClick();
            });
            After(12000, () => Shot("waterfall-06-70cm-repeaters"));
            After(100, () => Do("OnWaterPicked", 448275000L));   // E Mesa 70cm, a saved channel
            After(1500, () => Shot("waterfall-07-listening"));
            After(100, () => Get<FlatButton>("waterBackKey").PerformClick());
            After(1500, () => Shot("waterfall-08-back"));
            After(100, () =>
            {
                form.ClientSize = new Size(Theme.S(820), form.ClientSize.Height);
                Get<FlatButton>("waterKey").PerformClick();
            });
            After(4000, () => Shot("waterfall-09-narrow"));
            After(300, () =>
            {
                if (!stay)
                {
                    form.Close();
                }
            });
        }

        private static void PlayAudio()
        {
            After(300, () => radio.State = Pretend.Working);
            After(5000, () => Page("audioPage"));
            After(600, () => Shot("audio-01-empty"));
            // SAVE TRANSMISSION with recording off: a station talking, Save
            // pressed, then the transmission ended and saved.
            After(200, () =>
            {
                radio.Talking = true;
                radio.Signal(-80, true);
            });
            After(1600, () => Shot("audio-01b-held"));
            After(100, () => Do("OnSaveTransmission"));
            After(400, () => Shot("audio-01c-saving"));
            After(1, () =>
            {
                radio.Talking = false;
                radio.Signal(PretendRadio.Floor, false);
            });
            After(1800, () => Shot("audio-01d-saved"));
            After(2000, () => { });
            After(100, () => Get<AudioDeck>("deck").RecordKey.PerformClick());
            After(1500, () => Shot("audio-02-armed"));
            for (int i = 0; i < 3; i++)
            {
                int talk = 2500 + i * 1700;
                int dbm = -78 - i * 6;
                After(200, () =>
                {
                    radio.Talking = true;
                    radio.Signal(dbm, true);
                });
                if (i == 1)
                {
                    After(1600, () => Shot("audio-03-recording"));
                    After(talk - 1600, () => { });
                }
                else
                {
                    After(talk, () => { });
                }
                After(1, () =>
                {
                    radio.Talking = false;
                    radio.Signal(PretendRadio.Floor, false);
                });
                After(2200, () => { });
            }
            After(500, () => Shot("audio-04-list"));
            After(100, () =>
            {
                Get<DataList>("recordingsView").SelectedIndex = 1;
                Get<AudioDeck>("deck").PlayKey.PerformClick();
            });
            After(1700, () => Shot("audio-05-playing"));
            After(100, () => Get<AudioDeck>("deck").PlayKey.PerformClick());
            After(500, () => Shot("audio-06-paused"));
            After(100, () => { Do("TickRecording", 0, false); Do("TickRecording", 2, false); });
            After(400, () => Shot("audio-07-ticked"));
            After(100, () => Do("TickAll"));
            After(400, () => Shot("audio-08-all-ticked"));
            After(300, () =>
            {
                if (!stay)
                {
                    form.Close();
                }
            });
        }

        private static void Run()
        {
            var timer = new Timer();
            int at = 0;
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                if (at >= steps.Count)
                {
                    return;
                }
                try
                {
                    PointerAway();
                    steps[at].Value();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Step " + at + ": " + ex);
                }
                at++;
                if (at < steps.Count)
                {
                    timer.Interval = Math.Max(1, steps[at].Key);
                    timer.Start();
                }
            };
            timer.Interval = Math.Max(1, steps[0].Key);
            timer.Start();
        }

        // The keys on the radio's panel in the band: 0 Scan, 1 Skip, 2 Input, 7 SQL,
        // RadioDisplay.KeyUp and KeyDown for the channel, KeyListen for the sound.
        private static RadioKey Key(int which)
        {
            HeaderBar band = Get<HeaderBar>("header");
            FieldInfo f = typeof(HeaderBar).GetField("keys", Hidden);
            if (f == null)
            {
                throw new InvalidOperationException("HeaderBar has no field keys");
            }
            return ((RadioKey[])f.GetValue(band))[which];
        }

        // The volume knob over the Listen key.
        private static VolumeKnob Knob()
        {
            HeaderBar band = Get<HeaderBar>("header");
            FieldInfo f = typeof(HeaderBar).GetField("knob", Hidden);
            if (f == null)
            {
                throw new InvalidOperationException("HeaderBar has no field knob");
            }
            return (VolumeKnob)f.GetValue(band);
        }

        // The squelch knob over the SQL key.
        private static VolumeKnob SquelchKnob()
        {
            HeaderBar band = Get<HeaderBar>("header");
            return (VolumeKnob)typeof(HeaderBar).GetField("squelchKnob", Hidden).GetValue(band);
        }

        // A drag on the knob through its own mouse handling, as Windows would
        // send it: 0 presses the button at the knob's middle, another number
        // moves the pointer that far up (less than 0) or down from there with
        // the button held, and int.MinValue lets go.
        private static void DragKnob(int dy)
        {
            VolumeKnob knob = Knob();
            if (!knob.Visible)
            {
                Console.Error.WriteLine("The knob is not in the band to be turned.");
                return;
            }
            int x = knob.Width / 2, y = knob.Height / 2;
            string what = (dy == 0) ? "OnMouseDown" : (dy == int.MinValue) ? "OnMouseUp" : "OnMouseMove";
            var e = new MouseEventArgs(MouseButtons.Left, (dy == int.MinValue) ? 0 : 1, x, (dy == 0 || dy == int.MinValue) ? y : y + dy, 0);
            MethodInfo m = typeof(VolumeKnob).GetMethod(what, Hidden);
            m.Invoke(knob, new object[] { e });
        }

        // A click on a tick box or radio button, through its own handling.
        private static void Flip(TickLabel tick)
        {
            typeof(TickLabel).GetMethod("Flip", Hidden).Invoke(tick, null);
        }

        // A click on a slider, that far along its slot (0 to 1), through its own mouse handling.
        private static void SlideTo(Slider slider, double part)
        {
            int x = (int)Math.Round(Theme.S(10) + (slider.Width - Theme.S(20)) * part), y = slider.Height / 2;
            typeof(Slider).GetMethod("OnMouseDown", Hidden).Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
            typeof(Slider).GetMethod("OnMouseUp", Hidden).Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 0, x, y, 0) });
        }

        private static void WheelKnob(int delta)
        {
            VolumeKnob knob = Knob();
            MethodInfo m = typeof(VolumeKnob).GetMethod("OnMouseWheel", Hidden);
            m.Invoke(knob, new object[] { new HandledMouseEventArgs(MouseButtons.None, 0, knob.Width / 2, knob.Height / 2, delta) });
        }

        private static void PressKey(int which)
        {
            RadioKey key = Key(which);
            if (!key.Visible)
            {
                Console.Error.WriteLine("Key " + which + " is not in the band to be pressed.");
                return;
            }
            key.PerformClick();
        }

        // The pointer over one of the flags on the glass, as the band would
        // have it: drawn darker.
        private static void HotFlag(int flag)
        {
            HeaderBar band = Get<HeaderBar>("header");
            MethodInfo set = typeof(HeaderBar).GetMethod("SetHoverFlag", Hidden);
            if (set == null)
            {
                throw new InvalidOperationException("HeaderBar has no method SetHoverFlag");
            }
            set.Invoke(band, new object[] { flag });
        }

        private static void HotFigure(long place)
        {
            HeaderBar band = Get<HeaderBar>("header");
            typeof(HeaderBar).GetMethod("SetHoverFigure", Hidden).Invoke(band, new object[] { place });
        }

        // A picture taken when the blinking SCAN flag on the glass is lit, or
        // when it is not: the two halves of its blink.
        private static void ShotWithFlag(bool lit, string name)
        {
            HeaderBar band = Get<HeaderBar>("header");
            object display = typeof(HeaderBar).GetField("display", Hidden).GetValue(band);
            FieldInfo on = typeof(RadioDisplay).GetField("blinkOn", Hidden);
            for (int i = 0; i < 100 && (bool)on.GetValue(display) != lit; i++)
            {
                System.Threading.Thread.Sleep(15);
                Application.DoEvents();
            }
            if ((bool)on.GetValue(display) != lit)
            {
                Console.Error.WriteLine(name + ": the SCAN flag never was " + (lit ? "lit" : "unlit") + " in a second and a half.");
            }
            Shot(name);
        }

        // Every window but the main one closed (Packets and Details are only hidden).
        private static void CloseWindows()
        {
            foreach (Form f in new List<Form>(Enumerate()))
            {
                if (f != form)
                {
                    f.Close();
                }
            }
        }

        // The caller's window that is open; null for none.
        private static CallerForm TheCallerForm()
        {
            foreach (Form f in Enumerate())
            {
                if (f is CallerForm)
                {
                    return (CallerForm)f;
                }
            }
            return null;
        }

        private static IEnumerable<Form> Enumerate()
        {
            foreach (Form f in Application.OpenForms)
            {
                yield return f;
            }
        }

        // On a screen nobody is at, the pointer rests in the middle, over the
        // lists, where it lights the row under it and (as for a person
        // reading) holds the list still. For the pictures it is kept in a
        // corner; left open for a person (--stay) it is theirs.
        private static void PointerAway()
        {
            if (folder == null || stay)
            {
                return;
            }
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            var corner = new Point(screen.Right - 1, screen.Bottom - 1);
            if (Cursor.Position != corner)
            {
                Cursor.Position = corner;
            }
        }

        // A picture of the program's windows as they are on the screen now.
        private static void Shot(string name)
        {
            if (folder == null)
            {
                return;
            }
            Application.DoEvents();
            Rectangle all = form.RectangleToScreen(form.ClientRectangle);
            foreach (Form f in Enumerate())
            {
                if (f.Visible)
                {
                    all = Rectangle.Union(all, f.RectangleToScreen(f.ClientRectangle));
                }
            }
            all.Intersect(Screen.PrimaryScreen.Bounds);
            if (all.Width <= 0 || all.Height <= 0)
            {
                return;
            }
            using (var picture = new Bitmap(all.Width, all.Height))
            {
                using (Graphics g = Graphics.FromImage(picture))
                {
                    g.CopyFromScreen(all.Location, Point.Empty, all.Size);
                }
                picture.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
            }
            Console.WriteLine("Saved " + name);
        }
    }
}
