// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Where a satellite is in one observer's sky, and when it is up: azimuth,
// elevation, range and range rate (how fast it is coming or going) for any
// moment; the passes between two moments, each with its rise, its top and
// its set; and the Doppler-corrected pair of frequencies.
//
// The satellite's place comes from SGP4 (Orbit.cs) in the TEME frame; the
// Earth is turned under it by Greenwich mean sidereal time (IAU 1982, as
// SGP4's own frame expects), the observer stands on the WGS-84 ellipsoid.
// The pole's wander and the difference between UT1 and UTC (under a second)
// are left out: they move the satellite by a few hundredths of a degree.
//
// Everything takes the time as an argument; only the page asks the PC what
// time it is, so that the tests and the preview can name any moment.

using System;
using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    // Someone on the ground: a place, and the height above the ellipsoid.
    public sealed class Observer
    {
        public readonly double Latitude, Longitude, HeightMetres;
        internal readonly double SinLat, CosLat, SinLon, CosLon;
        internal readonly Vec3 Place;   // Earth-fixed, km

        public Observer(double latitude, double longitude, double heightMetres = 0)
        {
            Latitude = latitude;
            Longitude = longitude;
            HeightMetres = heightMetres;
            double lat = latitude * Math.PI / 180.0, lon = longitude * Math.PI / 180.0;
            SinLat = Math.Sin(lat);
            CosLat = Math.Cos(lat);
            SinLon = Math.Sin(lon);
            CosLon = Math.Cos(lon);
            const double a = 6378.137, f = 1.0 / 298.257223563;
            double e2 = f * (2.0 - f);
            double n = a / Math.Sqrt(1.0 - e2 * SinLat * SinLat);
            double h = heightMetres / 1000.0;
            Place = new Vec3((n + h) * CosLat * CosLon, (n + h) * CosLat * SinLon, (n * (1.0 - e2) + h) * SinLat);
        }
    }

    // Where the satellite is in the observer's sky at one moment.
    public struct SkyPoint
    {
        public DateTime Utc;
        public double Azimuth;        // degrees from north, clockwise
        public double Elevation;      // degrees above the horizon
        public double RangeKm;
        public double RangeRate;      // km/s, positive while it goes away
    }

    // One pass: from the moment it rises to the moment it sets.
    public sealed class SatPass
    {
        public DateTime Rise, Top, Set;
        public double RiseAzimuth, TopAzimuth, SetAzimuth;
        public double MaxElevation;

        public TimeSpan Length
        {
            get { return Set - Rise; }
        }

        public bool IsUp(DateTime utc)
        {
            return utc >= Rise && utc < Set;
        }
    }

    public static class Sky
    {
        private const double EarthTurn = 7.292115146706979e-5;   // radians a second
        private static readonly DateTime J2000 = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        // Greenwich mean sidereal time, radians (IAU 1982).
        public static double Gmst(DateTime utc)
        {
            double tut1 = (utc - J2000).TotalDays / 36525.0;
            double seconds = -6.2e-6 * tut1 * tut1 * tut1 + 0.093104 * tut1 * tut1 +
                             (876600.0 * 3600.0 + 8640184.812866) * tut1 + 67310.54841;
            double g = (seconds * Math.PI / 180.0 / 240.0) % (2.0 * Math.PI);
            return (g < 0.0) ? g + 2.0 * Math.PI : g;
        }

        // False when the model cannot place the satellite then.
        public static bool Look(Sgp4 sat, Observer o, DateTime utc, out SkyPoint p)
        {
            p = new SkyPoint { Utc = utc };
            Vec3 r, v;
            if (!sat.At(utc, out r, out v))
            {
                return false;
            }
            double g = Gmst(utc), c = Math.Cos(g), s = Math.Sin(g);
            // TEME to Earth-fixed, and the speed as seen from the turning Earth.
            double x = c * r.X + s * r.Y, y = -s * r.X + c * r.Y, z = r.Z;
            double vx = c * v.X + s * v.Y + EarthTurn * y, vy = -s * v.X + c * v.Y - EarthTurn * x, vz = v.Z;
            double rx = x - o.Place.X, ry = y - o.Place.Y, rz = z - o.Place.Z;
            double range = Math.Sqrt(rx * rx + ry * ry + rz * rz);
            double south = o.SinLat * o.CosLon * rx + o.SinLat * o.SinLon * ry - o.CosLat * rz;
            double east = -o.SinLon * rx + o.CosLon * ry;
            double up = o.CosLat * o.CosLon * rx + o.CosLat * o.SinLon * ry + o.SinLat * rz;
            p.RangeKm = range;
            p.Elevation = Math.Asin(Math.Max(-1.0, Math.Min(1.0, up / range))) * 180.0 / Math.PI;
            double az = Math.Atan2(east, -south) * 180.0 / Math.PI;
            p.Azimuth = (az < 0) ? az + 360.0 : az;
            p.RangeRate = (rx * vx + ry * vy + rz * vz) / range;
            return true;
        }

        public static double Elevation(Sgp4 sat, Observer o, DateTime utc)
        {
            SkyPoint p;
            return Look(sat, o, utc, out p) ? p.Elevation : -90.0;
        }

        // Every pass whose set is after fromUtc and whose rise is before
        // toUtc, soonest first. A pass under way at fromUtc is given whole,
        // its rise found by looking back. The sky is sampled every Step
        // seconds; a rise and a set are then found to a tenth of a second, the
        // top to half a second. A pass that would rise and set between two
        // samples is found from the top it makes in them.
        public const double Step = 30.0;

        public static List<SatPass> Passes(Sgp4 sat, Observer o, DateTime fromUtc, DateTime toUtc)
        {
            var passes = new List<SatPass>();
            if (sat.Error == 7 || toUtc <= fromUtc)
            {
                return passes;
            }
            DateTime t = fromUtc;
            double el = Elevation(sat, o, t);
            DateTime rise = DateTime.MinValue;
            if (el >= 0)
            {
                // Up already: back to where it rose, an hour at most.
                DateTime back = t;
                double backEl = el;
                for (int i = 0; i < 120 && backEl >= 0; i++)
                {
                    back = back.AddSeconds(-Step);
                    backEl = Elevation(sat, o, back);
                }
                rise = (backEl < 0) ? Cross(sat, o, back, t, true) : back;
            }
            DateTime prevT = t;
            double prevEl = el, prevPrevEl = -90;
            while (t < toUtc || rise != DateTime.MinValue)
            {
                t = t.AddSeconds(Step);
                el = Elevation(sat, o, t);
                if (rise == DateTime.MinValue)
                {
                    if (el >= 0 && prevEl < 0)
                    {
                        if (t > toUtc.AddSeconds(Step))
                        {
                            break;
                        }
                        rise = Cross(sat, o, prevT, t, true);
                    }
                    else if (el < prevEl && prevEl > prevPrevEl && prevEl > -1.0 && prevEl < 0)
                    {
                        // A top under the horizon in the samples: it may peep over between them.
                        SatPass grazing = Grazing(sat, o, prevT.AddSeconds(-Step), t);
                        if (grazing != null && grazing.Set > fromUtc && grazing.Rise < toUtc)
                        {
                            passes.Add(grazing);
                        }
                    }
                }
                else if (el < 0)
                {
                    DateTime set = Cross(sat, o, prevT, t, false);
                    SatPass p = Whole(sat, o, rise, set);
                    if (p.Set > fromUtc)
                    {
                        passes.Add(p);
                    }
                    rise = DateTime.MinValue;
                    if (t >= toUtc)
                    {
                        break;
                    }
                }
                if (sat.Error != 0 && sat.Error != 7 && el <= -90.0)
                {
                    break;     // it has come down, or the model has given up on it
                }
                prevPrevEl = prevEl;
                prevEl = el;
                prevT = t;
            }
            return passes;
        }

        // The moment between a and b where the elevation goes through zero,
        // upward (rising) or downward, to a tenth of a second.
        private static DateTime Cross(Sgp4 sat, Observer o, DateTime a, DateTime b, bool rising)
        {
            while ((b - a).TotalSeconds > 0.1)
            {
                DateTime m = a.AddTicks((b - a).Ticks / 2);
                bool up = Elevation(sat, o, m) >= 0;
                if (up == rising)
                {
                    b = m;
                }
                else
                {
                    a = m;
                }
            }
            return rising ? b : a;
        }

        // The highest point between a and b, to half a second (golden section).
        private static DateTime Highest(Sgp4 sat, Observer o, DateTime a, DateTime b)
        {
            const double k = 0.6180339887498949;
            double lo = 0, hi = (b - a).TotalSeconds;
            double x1 = hi - k * (hi - lo), x2 = lo + k * (hi - lo);
            double e1 = Elevation(sat, o, a.AddSeconds(x1)), e2 = Elevation(sat, o, a.AddSeconds(x2));
            while (hi - lo > 0.5)
            {
                if (e1 < e2)
                {
                    lo = x1;
                    x1 = x2;
                    e1 = e2;
                    x2 = lo + k * (hi - lo);
                    e2 = Elevation(sat, o, a.AddSeconds(x2));
                }
                else
                {
                    hi = x2;
                    x2 = x1;
                    e2 = e1;
                    x1 = hi - k * (hi - lo);
                    e1 = Elevation(sat, o, a.AddSeconds(x1));
                }
            }
            return a.AddSeconds((lo + hi) / 2.0);
        }

        private static SatPass Whole(Sgp4 sat, Observer o, DateTime rise, DateTime set)
        {
            // The top: the best sample, then the half-minute either side of it.
            DateTime best = rise;
            double bestEl = -90;
            for (DateTime t = rise; t <= set; t = t.AddSeconds(Step / 2))
            {
                double e = Elevation(sat, o, t);
                if (e > bestEl)
                {
                    bestEl = e;
                    best = t;
                }
            }
            DateTime a = (best.AddSeconds(-Step) < rise) ? rise : best.AddSeconds(-Step);
            DateTime b = (best.AddSeconds(Step) > set) ? set : best.AddSeconds(Step);
            DateTime top = Highest(sat, o, a, b);
            SkyPoint pr, pt, ps;
            Look(sat, o, rise, out pr);
            Look(sat, o, top, out pt);
            Look(sat, o, set, out ps);
            return new SatPass
            {
                Rise = rise,
                Top = top,
                Set = set,
                RiseAzimuth = pr.Azimuth,
                TopAzimuth = pt.Azimuth,
                SetAzimuth = ps.Azimuth,
                MaxElevation = Math.Max(0, pt.Elevation),
            };
        }

        private static SatPass Grazing(Sgp4 sat, Observer o, DateTime a, DateTime b)
        {
            DateTime top = Highest(sat, o, a, b);
            if (Elevation(sat, o, top) < 0)
            {
                return null;
            }
            return Whole(sat, o, Cross(sat, o, a, top, true), Cross(sat, o, top, b, false));
        }

        // The pass's path across the sky, for drawing: rise, set and the
        // moments between, about every ten seconds.
        public static List<SkyPoint> Track(Sgp4 sat, Observer o, SatPass pass)
        {
            var points = new List<SkyPoint>();
            double seconds = pass.Length.TotalSeconds;
            int n = Math.Max(2, Math.Min(200, (int)(seconds / 10.0)));
            for (int i = 0; i <= n; i++)
            {
                SkyPoint p;
                if (Look(sat, o, pass.Rise.AddSeconds(seconds * i / n), out p))
                {
                    points.Add(p);
                }
            }
            return points;
        }

        // Eight points of the compass.
        public static string Compass(double azimuth)
        {
            string[] words = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int i = (int)Math.Floor(((azimuth % 360.0) + 360.0 + 22.5) / 45.0) % 8;
            return words[i];
        }
    }

    // The Doppler shift: the satellite hears and is heard off its frequency
    // by its range rate over the speed of light. The receiver is moved by
    // minus the shift and the transmitter by plus it, so that the satellite
    // hears its own frequency (as OpenGD77's satellite screen does).
    public static class Doppler
    {
        public const double LightKmPerSecond = 299792.458;

        public static long Shift(long hz, double rangeRate)
        {
            return (long)Math.Round(hz * rangeRate / LightKmPerSecond);
        }

        public static long Receive(long nominalHz, double rangeRate)
        {
            return (nominalHz <= 0) ? 0 : nominalHz - Shift(nominalHz, rangeRate);
        }

        public static long Transmit(long nominalHz, double rangeRate)
        {
            return (nominalHz <= 0) ? 0 : nominalHz + Shift(nominalHz, rangeRate);
        }
    }
}
