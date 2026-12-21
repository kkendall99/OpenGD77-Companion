// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The satellites the Companion knows (the Satellites tab, its My satellites
// window), and the orbit data they are worked out from.
//
// The list: each satellite with its catalogue number, a short name, whether
// its passes are shown, and up to three pairs of frequencies (voice, with its
// tone and arm tone; APRS, with the path and the callsigns it repeats under;
// a third, for pictures and the like). It comes with a built-in table of the
// working FM and APRS satellites (docs/satellites.md 5.4, from AMSAT's and
// ARISS's pages of November and December 2026); the person adds, changes and
// removes satellites, and can put the built-in ones back, keeping their own.
// Kept in Satellites\satellites.txt in the data folder, one to a line,
// separated by tabs. Each has its mode, FMW (25 kHz, as amateur FM satellites
// send: the default) or FMN, which the radio is put on it in.
//
// The orbit data: Satellites\orbits.csv, CelesTrak's CSV as fetched
// (app/OrbitFetcher.cs), or written from elements read from a file. Matched
// to the list by catalogue number; a satellite the built-in table has no
// number for is found by a word of its name.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class SatelliteEntry
    {
        public int Catalogue;           // 0: not known yet, found by Match
        public string Name = "";        // as shown: "ISS", "SO-50"
        public string Match = "";       // a word of its name in the orbit file, for one with no number yet
        public bool Show = true;        // its passes are listed
        public bool Alarm;              // told a minute before it rises
        public bool Go;                 // and the radio is put on it then, by itself (only with Alarm)
        public long VoiceDown, VoiceUp; // Hz: what the radio receives, what it sends; 0 none
        public int Tone;                // the voice uplink's CTCSS, tenths of a hertz; 0 none
        public int ArmTone;             // the tone that switches the repeater on, tenths of a hertz; 0 none
        public long AprsDown, AprsUp;
        public string AprsPath = "";    // what an APRS packet through it carries: ARISS
        public string AprsCalls = "";   // the callsigns it repeats under, space between: RS0ISS NA1SS
        public long OtherDown, OtherUp;
        public string OtherUse = "";    // what the third pair is for
        public string Note = "";
        public bool BuiltIn;            // came with the program
        public bool Narrow;             // the radio is put on it in FMN (12.5 kHz); otherwise FMW, as amateur FM satellites send

        // The mode the radio is put on it in: FMW or FMN (RadioSettings.Modes).
        public string Mode { get { return Narrow ? "FMN" : "FMW"; } }

        public bool HasVoice { get { return VoiceDown > 0 || VoiceUp > 0; } }
        public bool HasAprs { get { return AprsDown > 0 || AprsUp > 0; } }
        public bool HasOther { get { return OtherDown > 0 || OtherUp > 0; } }

        // FM, APRS, or both.
        public string Uses
        {
            get
            {
                if (HasVoice && HasAprs)
                {
                    return "FM APRS";
                }
                return HasVoice ? "FM" : (HasAprs ? "APRS" : (HasOther ? "Other" : ""));
            }
        }

        public SatelliteEntry Copy()
        {
            return (SatelliteEntry)MemberwiseClone();
        }

        // The pair the panel shows before a pair is chosen: voice, else APRS,
        // else the third.
        public void FirstPair(out long down, out long up, out int tone)
        {
            if (HasVoice)
            {
                down = VoiceDown;
                up = VoiceUp;
                tone = Tone;
            }
            else if (HasAprs)
            {
                down = AprsDown;
                up = AprsUp;
                tone = 0;
            }
            else
            {
                down = OtherDown;
                up = OtherUp;
                tone = 0;
            }
        }

        // "FUNCUBE-1 (AO-73)" is AO-73; "ISS (ZARYA)" and "LILACSAT-2" are
        // what stands before the brackets.
        public static string ShortName(string fileName)
        {
            string n = (fileName ?? "").Trim();
            int open = n.IndexOf('('), close = n.IndexOf(')');
            if (open > 0 && close > open)
            {
                string inside = n.Substring(open + 1, close - open - 1).Trim();
                int dash = inside.IndexOf('-');
                if (dash > 0 && dash < inside.Length - 1 && char.IsLetter(inside[0]) && char.IsDigit(inside[dash + 1]) && inside.IndexOf(' ') < 0)
                {
                    return inside;
                }
                return n.Substring(0, open).Trim();
            }
            return n;
        }
    }

    // One pass of one satellite, as the tab lists it.
    public sealed class SatellitePass
    {
        public SatelliteEntry Satellite;
        public OrbitElements Elements;
        public Sgp4 Model;
        public SatPass Pass;
    }

    public sealed class SatelliteList
    {
        public const string FolderName = "Satellites";
        public const string FileName = "satellites.txt";
        private const string Heading = "# OpenGD77 Companion satellites, one to a line, tab between fields: catalogue, name, " +
                                       "show, alarm (1: told a minute before it rises, 2: and the radio goes to it), voice receive Hz, voice send Hz, tone, arm tone, APRS receive Hz, APRS send Hz, " +
                                       "APRS path, callsigns, other receive Hz, other send Hz, other use, note, built in, name to look for, mode (FMW or FMN)";

        private readonly string folder;
        public readonly List<SatelliteEntry> Items = new List<SatelliteEntry>();

        public SatelliteList(string dataFolder)
        {
            folder = (dataFolder == null) ? null : Path.Combine(dataFolder, FolderName);
        }

        // The built-in table (docs/satellites.md 5.4). Ticked: those working
        // on FM or APRS as AMSAT last reported them.
        public static List<SatelliteEntry> BuiltIn()
        {
            return new List<SatelliteEntry>
            {
                new SatelliteEntry
                {
                    Catalogue = 25544, Name = "ISS", Show = true, VoiceUp = 145990000, Tone = 670, VoiceDown = 437800000,
                    AprsUp = 145825000, AprsDown = 145825000, AprsPath = "ARISS", AprsCalls = "RS0ISS NA1SS",
                    OtherDown = 437550000, OtherUse = "Pictures (SSTV, Robot 36) during ARISS events",
                    Note = "Voice repeater and APRS digipeater. Its picture events are announced by ARISS.",
                },
                new SatelliteEntry
                {
                    Catalogue = 27607, Name = "SO-50", Show = true, VoiceUp = 145850000, Tone = 670, ArmTone = 744, VoiceDown = 436795000,
                    Note = "Must be armed before use: two seconds of the 74.4 Hz tone start its ten-minute timer.",
                },
                new SatelliteEntry
                {
                    Catalogue = 61781, Name = "AO-123", Show = true, VoiceUp = 145850000, Tone = 670, VoiceDown = 435400000,
                },
                new SatelliteEntry
                {
                    Catalogue = 43017, Name = "AO-91", Show = true, VoiceUp = 435250000, Tone = 670, VoiceDown = 145960000,
                    Note = "Only while it is in sunlight. OpenGD77's list gives the 67.0 Hz tone; AMSAT's page names none.",
                },
                new SatelliteEntry
                {
                    Catalogue = 40908, Name = "CAS-3H", Show = false, VoiceUp = 144350000, VoiceDown = 437200000,
                    Note = "No set schedule.",
                },
                new SatelliteEntry
                {
                    Name = "RS95S", Match = "RS95S", Show = false, VoiceUp = 145920000, Tone = 670, VoiceDown = 436950000,
                    Note = "On while it is being tested.",
                },
                new SatelliteEntry
                {
                    Name = "SO-131", Match = "SO-131", Show = false, VoiceUp = 145925000, VoiceDown = 436888000,
                    AprsUp = 145925000, AprsDown = 436888000,
                    Note = "Telemetry breaks into contacts. APRS on the same pair, Wednesdays only.",
                },
                new SatelliteEntry
                {
                    Catalogue = 43678, Name = "PO-101", Show = false, VoiceUp = 437500000, Tone = 1413, VoiceDown = 145900000,
                    Note = "Switched on by schedule. AMSAT: \"seems to be dying\".",
                },
                new SatelliteEntry
                {
                    Catalogue = 40931, Name = "IO-86", Show = false, VoiceUp = 145880000, Tone = 885, VoiceDown = 435880000,
                    AprsUp = 145825000, AprsDown = 145825000, AprsPath = "ARISS", AprsCalls = "YB0X",
                    Note = "Stays within 30 degrees of the equator.",
                },
                new SatelliteEntry
                {
                    Catalogue = 26931, Name = "NO-44", Show = false,
                    AprsUp = 145825000, AprsDown = 145825000, AprsPath = "W3ADO-1", AprsCalls = "W3ADO-1 PCSAT-1",
                },
                new SatelliteEntry
                {
                    Catalogue = 59112, Name = "SONATE-2", Show = false,
                    AprsUp = 145825000, AprsDown = 145825000, AprsPath = "DP0SNX", AprsCalls = "DP0SNX",
                },
            }.Select(e =>
            {
                e.BuiltIn = true;
                return e;
            }).ToList();
        }

        // The file, or the built-in table when there is none.
        public void Load()
        {
            Items.Clear();
            string path = (folder == null) ? null : Path.Combine(folder, FileName);
            if (path == null || !File.Exists(path))
            {
                Items.AddRange(BuiltIn());
                return;
            }
            try
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    SatelliteEntry e = FromLine(line);
                    if (e != null)
                    {
                        Items.Add(e);
                    }
                }
            }
            catch (IOException)
            {
                Items.Clear();
                Items.AddRange(BuiltIn());
            }
            catch (UnauthorizedAccessException)
            {
                Items.Clear();
                Items.AddRange(BuiltIn());
            }
        }

        public void Save()
        {
            if (folder == null)
            {
                return;
            }
            var lines = new List<string> { Heading };
            lines.AddRange(Items.Select(ToLine));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName);
            File.WriteAllLines(path + ".new", lines.ToArray(), Encoding.UTF8);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            File.Move(path + ".new", path);
        }

        // The built-in satellites as they came, the person's own kept. A
        // built-in one that was changed or removed is as it came again.
        public void PutBackBuiltIn()
        {
            var own = Items.Where(e => !e.BuiltIn).ToList();
            Items.Clear();
            Items.AddRange(BuiltIn());
            foreach (SatelliteEntry e in own)
            {
                if (!Items.Any(b => b.Catalogue != 0 && b.Catalogue == e.Catalogue))
                {
                    Items.Add(e);
                }
            }
        }

        // A satellite from the orbit file, named as it is known on the air.
        public SatelliteEntry Add(OrbitElements e)
        {
            SatelliteEntry there = Items.FirstOrDefault(s => s.Catalogue == e.Catalogue);
            if (there != null)
            {
                there.Show = true;
                return there;
            }
            var added = new SatelliteEntry { Catalogue = e.Catalogue, Name = SatelliteEntry.ShortName(e.Name), Show = true };
            Items.Add(added);
            return added;
        }

        public SatelliteEntry Find(int catalogue)
        {
            return (catalogue == 0) ? null : Items.FirstOrDefault(s => s.Catalogue == catalogue);
        }

        // A built-in satellite with no catalogue number takes the number of
        // the orbit file's satellite with its word in the name. True when
        // one was found, and the list should be kept.
        public bool TakeNumbers(OrbitStore orbits)
        {
            bool changed = false;
            foreach (SatelliteEntry s in Items.Where(s => s.Catalogue == 0 && s.Match.Length > 0))
            {
                OrbitElements e = orbits.All.FirstOrDefault(o => o.Name.IndexOf(s.Match, StringComparison.OrdinalIgnoreCase) >= 0);
                if (e != null && Find(e.Catalogue) == null)
                {
                    s.Catalogue = e.Catalogue;
                    changed = true;
                }
            }
            return changed;
        }

        private static string ToLine(SatelliteEntry e)
        {
            return string.Join("\t", new[]
            {
                e.Catalogue.ToString(CultureInfo.InvariantCulture), Clean(e.Name), e.Show ? "1" : "0", e.Alarm ? (e.Go ? "2" : "1") : "0",
                Hz(e.VoiceDown), Hz(e.VoiceUp), e.Tone.ToString(CultureInfo.InvariantCulture), e.ArmTone.ToString(CultureInfo.InvariantCulture),
                Hz(e.AprsDown), Hz(e.AprsUp), Clean(e.AprsPath), Clean(e.AprsCalls),
                Hz(e.OtherDown), Hz(e.OtherUp), Clean(e.OtherUse), Clean(e.Note), e.BuiltIn ? "1" : "0", Clean(e.Match), e.Mode,
            });
        }

        private static SatelliteEntry FromLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#"))
            {
                return null;
            }
            string[] f = line.Split('\t');
            if (f.Length < 2)
            {
                return null;
            }
            Func<int, string> at = i => (i < f.Length) ? f[i].Trim() : "";
            var e = new SatelliteEntry
            {
                Catalogue = Int(at(0)),
                Name = at(1),
                Show = at(2) != "0",
                Alarm = at(3) == "1" || at(3) == "2",
                Go = at(3) == "2",
                VoiceDown = Long(at(4)),
                VoiceUp = Long(at(5)),
                Tone = Int(at(6)),
                ArmTone = Int(at(7)),
                AprsDown = Long(at(8)),
                AprsUp = Long(at(9)),
                AprsPath = at(10),
                AprsCalls = at(11),
                OtherDown = Long(at(12)),
                OtherUp = Long(at(13)),
                OtherUse = at(14),
                Note = at(15),
                BuiltIn = at(16) == "1",
                Match = at(17),
                Narrow = at(18).Equals("FMN", StringComparison.OrdinalIgnoreCase),   // a line written before 1.18 has none: FMW
            };
            return (e.Name.Length > 0 || e.Catalogue > 0) ? e : null;
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static string Hz(long hz)
        {
            return hz.ToString(CultureInfo.InvariantCulture);
        }

        private static int Int(string s)
        {
            int n;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        private static long Long(string s)
        {
            long n;
            return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0 ? n : 0;
        }

        // ------------------------------------------------------------------
        // Passes

        // Orbit data older than this gives no passes; older than Stale, passes
        // with a word that they may be off (my reading of "fresh daily if
        // practical": docs/satellites.md 4.7).
        public const double StaleDays = 7;
        public const double TooOldDays = 30;

        // Every pass of every satellite whose passes are shown, from now for
        // the hours given, soonest first; a pass under way first of all. Not
        // those whose highest point is under the lowest asked for.
        public List<SatellitePass> Passes(OrbitStore orbits, Observer here, DateTime nowUtc, double hours, double lowest)
        {
            var all = new List<SatellitePass>();
            foreach (SatelliteEntry s in Items.Where(i => i.Show))
            {
                OrbitElements e = orbits.Find(s.Catalogue);
                if (e == null || e.DeepSpace || e.AgeDays(nowUtc) > TooOldDays || e.AgeDays(nowUtc) < -TooOldDays)
                {
                    continue;
                }
                var model = new Sgp4(e);
                foreach (SatPass p in Sky.Passes(model, here, nowUtc, nowUtc.AddHours(hours)))
                {
                    if (p.MaxElevation >= lowest || p.IsUp(nowUtc))
                    {
                        all.Add(new SatellitePass { Satellite = s, Elements = e, Model = model, Pass = p });
                    }
                }
            }
            return all.OrderBy(p => p.Pass.IsUp(nowUtc) ? 0 : 1).ThenBy(p => p.Pass.Rise).ToList();
        }
    }

    // The orbit data kept: orbits.csv.
    public sealed class OrbitStore
    {
        public const string FileName = "orbits.csv";
        private readonly string folder;
        private Dictionary<int, OrbitElements> byNumber = new Dictionary<int, OrbitElements>();

        public OrbitStore(string dataFolder)
        {
            folder = (dataFolder == null) ? null : Path.Combine(dataFolder, SatelliteList.FolderName);
        }

        public IEnumerable<OrbitElements> All
        {
            get { return byNumber.Values.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase); }
        }

        public int Count
        {
            get { return byNumber.Count; }
        }

        public OrbitElements Find(int catalogue)
        {
            OrbitElements e;
            return (catalogue != 0 && byNumber.TryGetValue(catalogue, out e)) ? e : null;
        }

        public void Load()
        {
            byNumber = new Dictionary<int, OrbitElements>();
            string path = (folder == null) ? null : Path.Combine(folder, FileName);
            if (path == null || !File.Exists(path))
            {
                return;
            }
            try
            {
                Take(OrbitFile.Read(File.ReadAllText(path, Encoding.UTF8)));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        // Elements fetched or read: each replaces the satellite's elements
        // when it is newer; satellites not in them are kept. Written to the
        // file at once. Returns how many satellites were new or newer.
        public int Merge(IEnumerable<OrbitElements> list)
        {
            int changed = Take(list);
            if (changed > 0)
            {
                Write();
            }
            return changed;
        }

        private int Take(IEnumerable<OrbitElements> list)
        {
            int changed = 0;
            foreach (OrbitElements e in list)
            {
                OrbitElements had;
                if (!byNumber.TryGetValue(e.Catalogue, out had) || e.EpochUtc > had.EpochUtc)
                {
                    byNumber[e.Catalogue] = e;
                    changed++;
                }
            }
            return changed;
        }

        private void Write()
        {
            if (folder == null)
            {
                return;
            }
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName);
            File.WriteAllText(path + ".new", OrbitFile.WriteCsv(All), Encoding.UTF8);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            File.Move(path + ".new", path);
        }
    }
}
