// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// Section 8b: how a station moves, from its positions (core/Travel.cs). The
// drives are made up: 1 km is 0.53996 minutes of latitude (1 / 1.852), so a
// car going north 1 km a minute goes 60 km/h, 37.3 mph.

using System;
using System.Globalization;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static class TravelTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 9, 6, 0, 0, DateTimeKind.Utc);
        private const double HomeLat = 33.5, HomeLon = -112.0;

        public static void Run()
        {
            var heard = new HeardList();

            // A home station: the same place every 30 minutes for 4 h 30.
            for (int i = 0; i < 10; i++)
            {
                heard.Add(Pos("W7HOM", HomeLat, HomeLon, null), T0.AddMinutes(30 * i), "KK7TST");
            }
            // ... and its GPS wandering 150 m in the next half hour: still standing.
            heard.Add(Pos("W7HOM", HomeLat + 0.00135, HomeLon, null), T0.AddMinutes(300), "KK7TST");
            Travel home = heard.Find("W7HOM").Travel;
            Program.Check(home != null && !home.Moving && home.StillAllAlong && !home.HasTrip && home.TotalKm == 0,
                "a home station stands, all along, with no trip");
            Program.Check(home != null && home.Summary(false, T0.AddMinutes(301)) == "Stationary for 5 h", "the home station's card: " + home?.Summary(false, T0.AddMinutes(301)));
            Program.Check(home != null && double.IsNaN(home.HeadingNow(T0.AddMinutes(301))), "no arrow on a station that stands");

            // A car parked 2 h (every 30 min), then north 1 km a minute for 20 minutes.
            for (int i = 0; i <= 4; i++)
            {
                heard.Add(Pos("W7CAR-9", HomeLat, HomeLon, null), T0.AddMinutes(30 * i), "KK7TST");
            }
            DateTime left = T0.AddMinutes(120);
            for (int m = 1; m <= 20; m++)
            {
                heard.Add(Pos("W7CAR-9", HomeLat + m / 111.195, HomeLon, null), left.AddMinutes(m), "KK7TST");
            }
            DateTime now = left.AddMinutes(20.5);
            Travel car = heard.Find("W7CAR-9").Travel;
            Program.Check(car != null && car.Moving, "the car moves");
            Program.Check(car != null && Math.Abs(car.SpeedKmh - 60) < 1.5, "at 60 km/h: " + car?.SpeedKmh);
            Program.Check(car != null && (car.HeadingDeg < 1 || car.HeadingDeg > 359), "going north: " + car?.HeadingDeg);
            Program.Check(car != null && (car.HeadingNow(now) < 1 || car.HeadingNow(now) > 359), "its arrow points north");
            Program.Check(car != null && car.HasTrip && Math.Abs(car.TripKm - 20) < 0.3 && car.TripStartUtc == left, "the trip: 20 km since it left: " + car?.TripKm);
            Program.Check(car != null && car.Summary(false, now) == "Moving N at about 37 mph", "the car's card: " + car?.Summary(false, now));
            Program.Check(car != null && car.TripText(true) == "20 km in 20 min, average 60 km/h", "the trip in words: " + car?.TripText(true));
            Program.Check(car != null && car.Summary(false, now.AddHours(6)) == "Was moving N at about 37 mph, 6 h ago", "old news: " + car?.Summary(false, now.AddHours(6)));
            Program.Check(car != null && double.IsNaN(car.HeadingNow(now.AddHours(6))), "no arrow once its position is old");

            // It parks where its last position was: three more over 40 minutes.
            double there = HomeLat + 20 / 111.195;
            for (int i = 1; i <= 3; i++)
            {
                heard.Add(Pos("W7CAR-9", there, HomeLon, null), left.AddMinutes(20 + 20 * (i - 1) + 1), "KK7TST");
            }
            car = heard.Find("W7CAR-9").Travel;
            Program.Check(car != null && !car.Moving && !car.StillAllAlong && car.Summary(true, now) == "Stationary for 41 min", "parked: " + car?.Summary(true, now));
            Program.Check(car != null && car.HasTrip && Math.Abs(car.TripKm - 20) < 0.3, "the last trip is still the drive: " + car?.TripText(true));
            Program.Check(car != null && Math.Abs(car.TotalKm - 20) < 0.3 && car.AllText(true).StartsWith("28 over 3 h 1 min, 20 km traveled", StringComparison.Ordinal), "all of it: " + car?.AllText(true));

            // A balloon climbing 1000 ft a minute, 300 m east a minute.
            for (int m = 0; m <= 10; m++)
            {
                heard.Add(Pos("W7UP-11", HomeLat, HomeLon + m * 0.3 / 92.74, 5000 + 1000 * m), T0.AddMinutes(m), "KK7TST");
            }
            Travel up = heard.Find("W7UP-11").Travel;
            Program.Check(up != null && up.Moving && Math.Abs(up.HeadingDeg - 90) < 2, "the balloon goes east: " + up?.HeadingDeg);
            Program.Check(up != null && up.AltitudeText(false) == "15,000 ft MSL, climbing 1,000 ft/min", "climbing: " + up?.AltitudeText(false));

            // A gateway passing on a station in Turkey (third party), between its
            // own positions in Arizona: the Turkish places are not its own.
            for (int i = 0; i < 6; i++)
            {
                heard.Add(Pos("W7GATE-2", HomeLat, HomeLon, null), T0.AddMinutes(20 * i), "KK7TST");
                heard.Add(Ax25Frame.Build(Ax25Address.Parse("W7GATE-2"), "APRS", "WIDE2-1",
                                          "}TA7MK>APRS,TCPIP,W7GATE-2*:" + Pos("TA7MK", 40.55, 34.95, null).InfoText),
                          T0.AddMinutes(20 * i + 5), "KK7TST");
            }
            HeardStation gate = heard.Find("W7GATE-2");
            Program.Check(gate.Position != null && Math.Abs(gate.Position.Longitude - HomeLon) < 0.01, "a gateway stays where it is, not where its third-party packets are from");
            Program.Check(gate.Travel != null && !gate.Travel.Moving && gate.Travel.TotalKm < 0.2, "a gateway does not travel to Turkey: " + gate.Travel?.Summary(false, T0.AddHours(2)));

            // Two radios on one callsign, 400 km apart, taking turns: never a
            // speed no aircraft flies.
            for (int i = 0; i < 8; i++)
            {
                heard.Add(Pos("W7TWO", HomeLat + ((i % 2 == 0) ? 0 : 3.6), HomeLon, null), T0.AddMinutes(10 * i), "KK7TST");
            }
            Travel two = heard.Find("W7TWO").Travel;
            Program.Check(two == null || double.IsNaN(two.SpeedKmh) || two.SpeedKmh < 1200, "two radios on one call: no impossible speed: " + two?.Summary(true, T0.AddHours(2)));
            Program.Check(two == null || double.IsNaN(two.TripTopKmh) || two.TripTopKmh < 1200, "two radios on one call: no impossible top speed: " + two?.TripText(true));

            // One position, or none: nothing to say.
            heard.Add(Pos("W7ONE", HomeLat, HomeLon, null), T0, "KK7TST");
            Program.Check(heard.Find("W7ONE").Travel == null, "one position: no travel");

            Program.Check(Travel.SpanText(TimeSpan.FromHours(28)) == "1 day 4 h" && Travel.SpanText(TimeSpan.FromDays(3.2)) == "3 days" &&
                          Travel.SpanText(TimeSpan.FromSeconds(40)) == "under a minute", "spans in words");
            Program.Check(Travel.SpeedText(5.6, false) == "3.5 mph" && Travel.SpeedText(100, true) == "100 km/h", "speeds in words");
        }

        // A plain position packet: lat, lon in degrees; altitude in feet or none.
        private static Ax25Frame Pos(string call, double lat, double lon, int? feet)
        {
            string info = "!" + Dm(Math.Abs(lat), 2) + (lat < 0 ? "S" : "N") + "/" + Dm(Math.Abs(lon), 3) + (lon < 0 ? "W" : "E") + ">";
            if (feet.HasValue)
            {
                info += "/A=" + feet.Value.ToString("000000", CultureInfo.InvariantCulture);
            }
            return Ax25Frame.Build(Ax25Address.Parse(call), "APRS", "WIDE1-1", info);
        }

        // 33.5 -> "3330.00"
        private static string Dm(double deg, int digits)
        {
            int d = (int)deg;
            double min = Math.Round((deg - d) * 60, 2);
            if (min >= 60)
            {
                d++;
                min -= 60;
            }
            return d.ToString(new string('0', digits), CultureInfo.InvariantCulture) + min.ToString("00.00", CultureInfo.InvariantCulture);
        }
    }
}
