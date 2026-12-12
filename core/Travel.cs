// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// How a station has been moving, worked out from the positions it sent (its
// own, not its objects'), each at the time it was heard: moving now, which
// way and how fast, or how long it has stood where it is; its trip, the
// distance, the average and the top speed; climbing or coming down; and all
// of it together. For its card on the map, the arrow on its picture, and its
// window. Nothing here comes from the speed and course a station reports,
// except the top speed of a trip, where its own reports are the better figure.
//
// And its places, one after another (Places): the positions at one place
// (its repeats, a GPS wandering) are one, so that the station panel's arrows
// step from place to place, back in time, and the map shows it there.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public sealed class Travel
    {
        // Closer than this, two positions are the same place: a GPS wanders
        // some tens of metres while it stands still.
        private const double SameKm = 0.1;
        // A gap this long between two positions is not part of a trip: what it
        // did in between is not known.
        private static readonly TimeSpan TripGap = TimeSpan.FromMinutes(30);
        // Standing at one place this long ends a trip; a shorter stop (traffic
        // lights) is part of it.
        private static readonly TimeSpan StopTime = TimeSpan.FromMinutes(5);
        // The leg leaving or reaching such a stop counts in the trip only when
        // this short: a longer one holds time spent standing, not driving.
        private static readonly TimeSpan EdgeLeg = TimeSpan.FromMinutes(3);
        // The way and the speed it is going now: over the last few minutes.
        private static readonly TimeSpan RecentTime = TimeSpan.FromMinutes(5);
        // A digipeater's repeat of a position comes in within this.
        private const int RepeatSeconds = 30;
        // Faster than this to a position and back is a bad position, not travel.
        private const double FastestKmh = 1200;
        // Climbing or coming down at least this fast is worth saying.
        private const double ClimbWorthMPerMin = 15;
        // A step to a new place slower than this, and shorter than SlowKm, is a
        // GPS wandering, not travel: a fixed station's can wander 150 m in an hour.
        private const double SlowKmh = 2, SlowKm = 1;

        private struct Fix
        {
            public DateTime T;
            public double Lat, Lon;
            public int Ambiguity;
            public double? Kmh;    // the speed it reported
            public double? AltM;
            public PacketRecord P;
        }

        private Travel()
        {
        }

        public int Positions { get; private set; }     // the positions used (repeats left out)
        public DateTime FirstUtc { get; private set; } // the first and the last of them
        public DateTime LastUtc { get; private set; }
        public double TotalKm { get; private set; }    // all the way it went, as far as the positions show

        // Moving: its last position is somewhere else than the one before.
        // Otherwise it stands: since StillSinceUtc (every position the same
        // place when StillAllAlong).
        public bool Moving { get; private set; }
        public DateTime StillSinceUtc { get; private set; }
        public bool StillAllAlong { get; private set; }

        // While moving: the way (0..360 from north) and the speed over the last
        // few minutes. The speed is NaN when there is no trip to measure it on
        // (the position before is long before, or it has just left a stop).
        public double HeadingDeg { get; private set; } = double.NaN;
        public double SpeedKmh { get; private set; } = double.NaN;

        // The trip it is on, or the last one before it stopped: from leaving
        // a stop (or the first position after a long gap) to now, or to the stop.
        public bool HasTrip { get; private set; }
        public DateTime TripStartUtc { get; private set; }
        public DateTime TripEndUtc { get; private set; }
        public double TripKm { get; private set; }
        public double TripTopKmh { get; private set; } = double.NaN;

        // Altitude: the last one it said, how fast it is changing (+ up), the highest. NaN when not known.
        public double AltitudeM { get; private set; } = double.NaN;
        public double ClimbMPerMin { get; private set; } = double.NaN;
        public double HighestM { get; private set; } = double.NaN;

        public double TripAverageKmh
        {
            get
            {
                double hours = (TripEndUtc - TripStartUtc).TotalHours;
                return (HasTrip && hours > 0) ? TripKm / hours : double.NaN;
            }
        }

        // The way it is going, for the arrow on its picture: NaN while it
        // stands, or when its last position is older than a trip's gap.
        public double HeadingNow(DateTime nowUtc)
        {
            return (Moving && nowUtc - LastUtc <= TripGap) ? HeadingDeg : double.NaN;
        }

        // packets: any of a station's, in any order. Null when fewer than two
        // positions of its own are among them: nothing to compare.
        public static Travel Of(IEnumerable<PacketRecord> packets)
        {
            List<Fix> f = Clean(packets);
            int n = f.Count;
            if (n < 2)
            {
                return null;
            }
            return Work(f);
        }

        // Its own positions, oldest first, without a digipeater's repeats and
        // the positions it cannot have been at.
        private static List<Fix> Clean(IEnumerable<PacketRecord> packets)
        {
            var all = new List<Fix>();
            if (packets != null)
            {
                foreach (PacketRecord p in packets)
                {
                    AprsDecoded d = p.Decoded;
                    if (d == null || d.Position == null || d.ObjectName != null)
                    {
                        continue;   // an object or an item is somewhere else than the station
                    }
                    AprsPosition q = d.Position;
                    if (double.IsNaN(q.Latitude) || double.IsNaN(q.Longitude) || (q.Latitude == 0 && q.Longitude == 0))
                    {
                        continue;   // 0 N 0 E: a GPS that has not found itself
                    }
                    all.Add(new Fix { T = p.WhenUtc, Lat = q.Latitude, Lon = q.Longitude, Ambiguity = q.Ambiguity, Kmh = q.SpeedKmh, AltM = q.AltitudeM, P = p });
                }
            }
            all.Sort((a, b) => a.T.CompareTo(b.T));

            // A repeat by a digipeater is the same position again.
            var f = new List<Fix>();
            foreach (Fix x in all)
            {
                if (f.Count > 0)
                {
                    Fix before = f[f.Count - 1];
                    if (Km(before, x) < 0.001 && (x.T - before.T).TotalSeconds <= RepeatSeconds)
                    {
                        continue;
                    }
                }
                f.Add(x);
            }
            // A bad position: impossibly far from the one before and the one
            // after, which are not far from each other.
            for (int i = f.Count - 2; i >= 1; i--)
            {
                if (TooFast(f[i - 1], f[i]) && TooFast(f[i], f[i + 1]) && !TooFast(f[i - 1], f[i + 1]))
                {
                    f.RemoveAt(i);
                }
            }
            // Still none it could not have reached: from the newest back, a
            // position it would have had to leave faster than anything flies
            // is somebody else's (two radios on one callsign, a bad GPS), not
            // a trip of 40,000 mph. The newest place is the one on the map.
            for (int i = f.Count - 2; i >= 0; i--)
            {
                if (TooFast(f[i], f[i + 1]))
                {
                    f.RemoveAt(i);
                }
            }
            return f;
        }

        private static Travel Work(List<Fix> f)
        {
            int n = f.Count;
            var t = new Travel { Positions = n, FirstUtc = f[0].T, LastUtc = f[n - 1].T };

            // The places it stood: runs of positions at the same place as the
            // newest of the run, found from the newest back. run[i]: the first
            // position of i's run; runEnd[i] its last.
            var run = new int[n];
            var runEnd = new int[n];
            for (int i = n - 1; i >= 0;)
            {
                int r = i;
                while (r > 0 && Near(f[r - 1], f[i]))
                {
                    r--;
                }
                for (int x = r; x <= i; x++)
                {
                    run[x] = r;
                    runEnd[x] = i;
                }
                i = r - 1;
            }
            Func<int, bool> isStop = i => f[runEnd[i]].T - f[run[i]].T >= StopTime;

            // Now: the newest run. One position: it has just come from
            // elsewhere, unless it only wandered there.
            int k = run[n - 1];
            if (k == n - 1 && Wander(f[n - 2], f[n - 1]))
            {
                k = run[n - 2];
            }
            t.Moving = k == n - 1;
            if (!t.Moving)
            {
                t.StillSinceUtc = f[k].T;
                t.StillAllAlong = k == 0;
            }

            // The trips, from the oldest: legs between stops and long gaps.
            int tripStart = -1, lastStart = -1, lastEnd = -1;
            double tripKm = 0, lastKm = 0;
            for (int i = 1; i < n; i++)
            {
                Fix a = f[i - 1], b = f[i];
                TimeSpan gap = b.T - a.T;
                double km = Km(a, b);
                bool sameRun = run[i] == run[i - 1];
                bool brk;
                if (sameRun)
                {
                    brk = isStop(i);    // standing; a short stop stays in the trip
                }
                else
                {
                    bool edge = isStop(i - 1) || isStop(i);   // leaving or reaching a stop
                    brk = gap > TripGap || (edge && gap > EdgeLeg);
                }
                if (brk)
                {
                    if (!sameRun && km > Same(a, b) && !Wander(a, b))
                    {
                        t.TotalKm += km;   // it went there unheard, or standing part of the time
                    }
                    tripStart = -1;
                    continue;
                }
                if (tripStart < 0)
                {
                    tripStart = i - 1;
                    tripKm = 0;
                }
                tripKm += km;
                t.TotalKm += km;
                lastStart = tripStart;
                lastEnd = i;
                lastKm = tripKm;
            }

            // The trip it is on, or the last before it stood.
            if (lastStart >= 0 && lastKm > SameKm && (!t.Moving || lastEnd == n - 1))
            {
                t.HasTrip = true;
                t.TripStartUtc = f[lastStart].T;
                t.TripEndUtc = f[lastEnd].T;
                t.TripKm = lastKm;
                double said = 0, worked = 0;
                for (int i = lastStart; i <= lastEnd; i++)
                {
                    if (f[i].Kmh.HasValue)
                    {
                        said = Math.Max(said, f[i].Kmh.Value);
                    }
                    if (i > lastStart)
                    {
                        double sec = (f[i].T - f[i - 1].T).TotalSeconds;
                        double km = Km(f[i - 1], f[i]);
                        if (sec >= 30 && km > Same(f[i - 1], f[i]))
                        {
                            worked = Math.Max(worked, km / (sec / 3600.0));
                        }
                    }
                }
                double top = (said > 0) ? said : worked;
                t.TripTopKmh = (top > 0) ? top : double.NaN;
            }

            // Moving: which way and how fast, over the last few minutes of the trip.
            Fix last = f[n - 1];
            if (t.Moving)
            {
                bool onTrip = t.HasTrip;
                int start = onTrip ? lastStart : n - 2;
                int from = n - 1;
                while (from > start && last.T - f[from - 1].T <= RecentTime)
                {
                    from--;
                }
                if (from == n - 1)
                {
                    from = n - 2;   // nothing that recent: the position before
                }
                Fix a = f[from];
                t.HeadingDeg = Geo.BearingDeg(a.Lat, a.Lon, last.Lat, last.Lon);
                double hours = (last.T - a.T).TotalHours;
                if (onTrip && from >= start && hours > 0)
                {
                    double km = 0;
                    for (int i = from + 1; i < n; i++)
                    {
                        km += Km(f[i - 1], f[i]);
                    }
                    t.SpeedKmh = km / hours;
                }
            }

            // Altitude.
            double highest = double.NaN;
            int lastAlt = -1;
            for (int i = 0; i < n; i++)
            {
                if (f[i].AltM.HasValue)
                {
                    highest = double.IsNaN(highest) ? f[i].AltM.Value : Math.Max(highest, f[i].AltM.Value);
                    lastAlt = i;
                }
            }
            t.HighestM = highest;
            if (lastAlt == n - 1)
            {
                t.AltitudeM = last.AltM.Value;
                int from = -1;
                for (int i = n - 2; i >= 0 && last.T - f[i].T <= TripGap; i--)
                {
                    if (f[i].AltM.HasValue)
                    {
                        if (from >= 0 && last.T - f[i].T > RecentTime)
                        {
                            break;
                        }
                        from = i;
                    }
                }
                if (from >= 0)
                {
                    double minutes = (last.T - f[from].T).TotalMinutes;
                    if (minutes > 0)
                    {
                        t.ClimbMPerMin = (last.AltM.Value - f[from].AltM.Value) / minutes;
                    }
                }
            }
            return t;
        }

        // ------------------------------------------------------------------
        // Its places, for stepping back through them.

        // The places it has been, the newest (where it is now) first: a run of
        // positions at the same place, or wandering there, is one. Empty with
        // no position of its own.
        public static List<TravelPlace> Places(IEnumerable<PacketRecord> packets)
        {
            List<Fix> f = Clean(packets);
            var places = new List<TravelPlace>();
            TravelPlace at = null;
            Fix first = default(Fix), last = default(Fix);
            foreach (Fix x in f)
            {
                if (at != null && (Near(first, x) || Wander(last, x)))
                {
                    at.LastUtc = x.T;
                    at.Positions++;
                    last = x;
                    continue;
                }
                var next = new TravelPlace { Latitude = x.Lat, Longitude = x.Lon, FirstUtc = x.T, LastUtc = x.T, Positions = 1, Packet = x.P };
                if (at != null)
                {
                    next.FromKm = Km(last, x);
                    next.FromTime = x.T - last.T;
                    next.HeadingDeg = Geo.BearingDeg(last.Lat, last.Lon, x.Lat, x.Lon);
                    double hours = next.FromTime.TotalHours;
                    if (next.FromTime <= TripGap && hours > 0)
                    {
                        next.SpeedKmh = next.FromKm / hours;
                    }
                }
                places.Add(next);
                at = next;
                first = last = x;
            }
            places.Reverse();
            return places;
        }

        // How far back its history goes, the station panel's choice under
        // History (10 December 2026): from 10 minutes to a week.
        public static readonly int[] HistoryMinutes = { 10, 30, 60, 120, 180, 240, 360, 720, 1440, 3 * 1440, 7 * 1440 };
        public static readonly string[] HistoryText =
        {
            "Last 10 minutes", "Last 30 minutes", "Last hour", "Last 2 hours", "Last 3 hours", "Last 4 hours", "Last 6 hours",
            "Last 12 hours", "Last 24 hours", "Last 3 days", "Last week",
        };
        public const int HistoryAll = 7 * 1440;

        // Its places (the newest first) that it was at in the last `minutes`:
        // the newest ones, up to the first it had left before then. A place it
        // came to earlier and was still at in that time is kept whole. Where it
        // is now is always kept, however long ago it was heard there.
        public static List<TravelPlace> Within(List<TravelPlace> places, int minutes, DateTime nowUtc)
        {
            DateTime since = nowUtc.AddMinutes(-minutes);
            int n = 1;
            while (n < places.Count && places[n].LastUtc >= since)
            {
                n++;
            }
            return (n >= places.Count) ? places : places.GetRange(0, n);
        }

        // ------------------------------------------------------------------
        // In words.

        // For its card: "Moving NE at about 42 mph", "Stationary for 8 h",
        // "Was moving NE at about 42 mph, 6 h ago".
        public string Summary(bool metric, DateTime nowUtc)
        {
            if (!Moving)
            {
                return "Stationary for " + SpanText(LastUtc - StillSinceUtc);
            }
            return Going(Geo.Compass(HeadingDeg), metric, nowUtc);
        }

        // "Moving NE at about 42 mph"; "Was moving NE at about 42 mph, 6 h ago"
        // when its last position is old.
        private string Going(string way, bool metric, DateTime nowUtc)
        {
            string text = "oving " + way + (double.IsNaN(SpeedKmh) ? "" : " at about " + SpeedText(SpeedKmh, metric));
            if (nowUtc - LastUtc > TripGap)
            {
                return "Was m" + text + ", " + HeardList.AgoText(nowUtc - LastUtc);
            }
            return "M" + text;
        }

        // For its window: the same with the heading in degrees, and where it
        // stands since when.
        public string NowText(bool metric, DateTime nowUtc)
        {
            if (!Moving)
            {
                string since = " (since " + StillSinceUtc.ToLocalTime().ToString(
                    (LastUtc - StillSinceUtc).TotalDays >= 1 ? "MMM d, HH:mm" : "HH:mm", CultureInfo.CurrentCulture) + ")";
                return "Stationary for " + SpanText(LastUtc - StillSinceUtc) + (StillAllAlong ? ", the same place in every position" : since);
            }
            return Going(Geo.Compass(HeadingDeg) + " (" + Math.Round(HeadingDeg).ToString("0", CultureInfo.InvariantCulture) + "°)", metric, nowUtc);
        }

        // "18.4 mi in 26 min, average 42 mph, top 68 mph"; "" with no trip.
        public string TripText(bool metric)
        {
            if (!HasTrip)
            {
                return "";
            }
            string text = Geo.DistanceText(TripKm, metric) + " in " + SpanText(TripEndUtc - TripStartUtc);
            double average = TripAverageKmh;
            if (!double.IsNaN(average) && (TripEndUtc - TripStartUtc).TotalMinutes >= 1)
            {
                text += ", average " + SpeedText(average, metric);
            }
            if (!double.IsNaN(TripTopKmh) && (double.IsNaN(average) || TripTopKmh > average * 1.05))
            {
                text += ", top " + SpeedText(TripTopKmh, metric);
            }
            return text;
        }

        // Climbing or coming down fast enough to say (50 ft a minute).
        public bool Climbs
        {
            get { return !double.IsNaN(AltitudeM) && !double.IsNaN(ClimbMPerMin) && Math.Abs(ClimbMPerMin) >= ClimbWorthMPerMin; }
        }

        // Well under (100 m) the highest it has been.
        public bool BelowHighest
        {
            get { return !double.IsNaN(AltitudeM) && !double.IsNaN(HighestM) && HighestM - AltitudeM >= 100; }
        }

        // "950 ft/min", up or down alike; "" when not known.
        public string ClimbRateText(bool metric)
        {
            if (double.IsNaN(ClimbMPerMin))
            {
                return "";
            }
            double rate = Math.Abs(metric ? ClimbMPerMin : ClimbMPerMin / 0.3048);
            return Math.Round(rate).ToString("N0", CultureInfo.InvariantCulture) + (metric ? " m/min" : " ft/min");
        }

        // "31,200 ft MSL, climbing 950 ft/min, highest 32,000 ft"; "" when its
        // altitude is not changing enough to say (its own report says it then).
        public string AltitudeText(bool metric)
        {
            if (!Climbs && !BelowHighest)
            {
                return "";
            }
            string text = HeightText(AltitudeM, metric);
            if (Climbs)
            {
                text += (ClimbMPerMin > 0 ? ", climbing " : ", descending ") + ClimbRateText(metric);
            }
            if (BelowHighest)
            {
                text += ", highest " + FeetText(HighestM, metric);
            }
            return text;
        }

        // "145 over 3 days, 312 mi traveled"; "145 over 3 days".
        public string AllText(bool metric)
        {
            string text = Positions.ToString("N0", CultureInfo.InvariantCulture) + " over " + SpanText(LastUtc - FirstUtc);
            if (TotalKm >= 0.05)
            {
                text += ", " + Geo.DistanceText(TotalKm, metric) + " traveled";
            }
            return text;
        }

        // "under a minute", "26 min", "8 h", "2 h 10 min", "1 day 4 h", "3 days"
        public static string SpanText(TimeSpan span)
        {
            if (span.TotalMinutes < 1)
            {
                return "under a minute";
            }
            if (span.TotalHours < 1)
            {
                return ((int)span.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min";
            }
            if (span.TotalDays < 1)
            {
                int h = (int)span.TotalHours;
                return h.ToString(CultureInfo.InvariantCulture) + " h" + ((span.Minutes > 0) ? " " + span.Minutes.ToString(CultureInfo.InvariantCulture) + " min" : "");
            }
            int d = (int)span.TotalDays;
            string days = d.ToString(CultureInfo.InvariantCulture) + ((d == 1) ? " day" : " days");
            return (d < 3 && span.Hours > 0) ? days + " " + span.Hours.ToString(CultureInfo.InvariantCulture) + " h" : days;
        }

        // "42 mph", "3.5 mph", "68 km/h"
        public static string SpeedText(double kmh, bool metric)
        {
            double v = metric ? kmh : kmh / 1.609344;
            string unit = metric ? " km/h" : " mph";
            return (v < 9.95 ? Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture) : Math.Round(v).ToString("0", CultureInfo.InvariantCulture)) + unit;
        }

        // "1,352 ft MSL", "412 m MSL": APRS gives a station's height above
        // mean sea level, the GPS's figure, not its height above the ground.
        public static string HeightText(double m, bool metric)
        {
            return FeetText(m, metric) + " MSL";
        }

        private static string FeetText(double m, bool metric)
        {
            double v = metric ? m : m / 0.3048;
            return Math.Round(v).ToString("N0", CultureInfo.InvariantCulture) + (metric ? " m" : " ft");
        }

        // ------------------------------------------------------------------

        private static double Km(Fix a, Fix b)
        {
            return Geo.DistanceKm(a.Lat, a.Lon, b.Lat, b.Lon);
        }

        // The same place: within SameKm, or within half the box an ambiguous
        // position stands for (it is the middle of that box, so a station
        // moving shows steps of a whole box).
        private static double Same(Fix a, Fix b)
        {
            return Math.Max(SameKm, Math.Max(BoxKm(a.Ambiguity), BoxKm(b.Ambiguity)) / 2);
        }

        private static bool Near(Fix a, Fix b)
        {
            return Km(a, b) <= Same(a, b);
        }

        // The north-south side of the box an ambiguous position hides in:
        // 0.1 minute of latitude for one blanked digit, 1 minute, 10, a degree.
        private static double BoxKm(int ambiguity)
        {
            switch (ambiguity)
            {
                case 1: return 0.1852;
                case 2: return 1.852;
                case 3: return 18.52;
                case 4: return 111.12;
                default: return 0;
            }
        }

        private static bool Wander(Fix a, Fix b)
        {
            double km = Km(a, b);
            double hours = (b.T - a.T).TotalHours;
            return km < SlowKm && hours > 0 && km / hours < SlowKmh;
        }

        private static bool TooFast(Fix a, Fix b)
        {
            double km = Km(a, b);
            if (km <= Same(a, b))
            {
                return false;
            }
            double hours = Math.Abs((b.T - a.T).TotalHours);
            return hours <= 0 || km / hours > FastestKmh;
        }
    }

    // One place a station has been (Travel.Places): from when to when it was
    // there, and how it came from the place before.
    public sealed class TravelPlace
    {
        public double Latitude, Longitude;          // its first position there
        public DateTime FirstUtc, LastUtc;          // its first and its last position there
        public int Positions;
        public PacketRecord Packet;                 // the first position there
        public double FromKm = double.NaN;          // from its last position at the place before; NaN for the oldest kept
        public TimeSpan FromTime;                   // ... and how long that took
        public double HeadingDeg = double.NaN;      // the way it came: 0..360 from north
        public double SpeedKmh = double.NaN;        // how fast: NaN when the gap is longer than a trip's (what it did is not known)

        // "Moving NE (42°) at about 42 mph"; "Moved 12 mi NE since its position 2 h before".
        // "" for the oldest place kept.
        public string CameText(bool metric)
        {
            if (double.IsNaN(HeadingDeg))
            {
                return "";
            }
            string way = Geo.Compass(HeadingDeg) + " (" + Math.Round(HeadingDeg).ToString("0", CultureInfo.InvariantCulture) + "°)";
            if (!double.IsNaN(SpeedKmh))
            {
                return "Moving " + way + " at about " + Travel.SpeedText(SpeedKmh, metric);
            }
            return "Moved " + Geo.DistanceText(FromKm, metric) + " " + Geo.Compass(HeadingDeg) + " since its position " + Travel.SpanText(FromTime) + " before";
        }

        // "Stood here 26 min, until 19:42"; "" when it was there for under a minute.
        public string StoodText()
        {
            TimeSpan span = LastUtc - FirstUtc;
            if (span.TotalMinutes < 1)
            {
                return "";
            }
            DateTime until = LastUtc.ToLocalTime();
            string when = until.ToString((until.Date == FirstUtc.ToLocalTime().Date) ? "HH:mm" : "MMM d, HH:mm", CultureInfo.CurrentCulture);
            return "Stood here " + Travel.SpanText(span) + ", until " + when;
        }
    }
}
