// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What is known of a station, in words: for its window (StationForm), each
// figure under its name; and for the map's station panel (MapPanel), in
// named groups, one figure to a line: how it was received, its position and
// what it says of itself there, its trip, and all its positions together.
//
// A station's height is what APRS carries: above mean sea level (MSL), the
// GPS's figure. It is called its elevation, and its altitude for what flies.
// Its height above the ground is not known here.

using System;
using System.Collections.Generic;
using System.Globalization;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // A group of facts under one heading of the station panel.
    internal sealed class FactGroup
    {
        public string Name = "";
        public string Note = "";   // at the right of the heading: "as of 13:02"; "" for none
        public readonly List<KeyValuePair<string, string>> Rows = new List<KeyValuePair<string, string>>();

        public void Add(string name, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                Rows.Add(new KeyValuePair<string, string>(name, value));
            }
        }
    }

    internal static class StationFacts
    {
        // For the map's station panel. path: how its packets came ("Direct",
        // "Via W7MOT-3"); lastPacket: how the last one came when that is
        // another way, else null. at: the place the panel shows when it is
        // back in time (the Position group is then of that place), null at
        // the live edge. farthestDirect, propagation: the farthest place it
        // was heard direct from ("6.6 mi") and how far it is reckoned to reach
        // ("About 8.3 mi"), from Propagation.Of; null when not known. The distance, the travel line and what it said are
        // above these in the panel, and its packets under them with their
        // count, so none of that is here.
        public static List<FactGroup> ForPanel(HeardStation s, bool metric, string path, string lastPacket, TravelPlace at = null, string farthestDirect = null, string propagation = null)
        {
            var groups = new List<FactGroup>();
            if (s == null)
            {
                return groups;
            }

            var heard = new FactGroup { Name = "Reception" };
            heard.Add("Type", s.What);   // of its last packet: Position, Weather, Message to ...
            heard.Add("Last heard", s.LastHeardUtc.ToLocalTime().ToString("MMM d, HH:mm:ss", CultureInfo.CurrentCulture));
            heard.Add("Heard on", s.LastOn.Known ? s.LastOn.Text : "Not recorded");
            heard.Add("Path", path);
            heard.Add("Last packet", lastPacket);
            heard.Add("Farthest direct", farthestDirect);
            heard.Add("Propagation", propagation);
            groups.Add(heard);

            AprsPosition p = s.Position;
            var position = new FactGroup { Name = "Position" };
            groups.Add(position);
            if (p == null)
            {
                position.Add("Coordinates", "None sent");
                return groups;
            }
            bool flies = Flies(s);
            Travel t = s.Travel;
            if (at != null)
            {
                // Back in time: where it was then, and what it said of itself there.
                AprsPosition then = (at.Packet != null && at.Packet.Decoded != null) ? at.Packet.Decoded.Position : null;
                position.Note = "as of " + ClockText(at.FirstUtc);
                position.Add("Coordinates", Geo.FormatLatLon(at.Latitude, at.Longitude));
                if (then != null)
                {
                    position.Add("Speed", SpeedText(then, metric));
                    position.Add("Course", CourseText(then));
                    if (then.AltitudeM.HasValue)
                    {
                        position.Add(flies ? "Altitude" : "Elevation", Travel.HeightText(then.AltitudeM.Value, metric));
                    }
                }
            }
            else
            {
                position.Note = "as of " + ClockText(s.PositionUtc);
                position.Add("Coordinates", Geo.FormatLatLon(p.Latitude, p.Longitude));
                position.Add("Speed", SpeedText(p, metric));
                position.Add("Course", CourseText(p));
                if (p.AltitudeM.HasValue)
                {
                    position.Add(flies ? "Altitude" : "Elevation", Travel.HeightText(p.AltitudeM.Value, metric));
                    if (t != null && t.Climbs)
                    {
                        position.Add((t.ClimbMPerMin > 0) ? "Climb rate" : "Descent rate", t.ClimbRateText(metric));
                    }
                    if (t != null && t.BelowHighest)
                    {
                        position.Add(flies ? "Max altitude" : "Max elevation", Travel.HeightText(t.HighestM, metric));
                    }
                }
            }
            if (t == null)
            {
                return groups;
            }

            // Its trip, from the positions it sent.
            if (t.HasTrip)
            {
                var trip = new FactGroup
                {
                    Name = t.Moving ? "This trip" : "Last trip",
                    Note = (t.Moving ? "since " : "ended ") + ClockText(t.Moving ? t.TripStartUtc : t.TripEndUtc),
                };
                TimeSpan took = t.TripEndUtc - t.TripStartUtc;
                double average = t.TripAverageKmh;
                trip.Add("Distance", Geo.DistanceText(t.TripKm, metric));
                trip.Add("Duration", Travel.SpanText(took));
                if (!double.IsNaN(average) && took.TotalMinutes >= 1)
                {
                    trip.Add("Average speed", Travel.SpeedText(average, metric));
                }
                if (!double.IsNaN(t.TripTopKmh) && (double.IsNaN(average) || t.TripTopKmh > average * 1.05))
                {
                    trip.Add("Top speed", Travel.SpeedText(t.TripTopKmh, metric));
                }
                groups.Add(trip);
            }

            // All the positions kept.
            if (t.Positions >= 2)
            {
                var all = new FactGroup { Name = "History" };
                all.Add("Positions", t.Positions.ToString("N0", CultureInfo.InvariantCulture));
                all.Add("Time span", Travel.SpanText(t.LastUtc - t.FirstUtc));
                if (t.TotalKm >= 0.05)
                {
                    all.Add("Total distance", Geo.DistanceText(t.TotalKm, metric));
                }
                groups.Add(all);
            }
            return groups;
        }

        // For the station's window: each figure under its name. s: null when
        // nothing from the station is kept.
        public static List<KeyValuePair<string, string>> ForWindow(HeardStation s, double myLat, double myLon, bool metric, bool celsius)
        {
            var facts = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (name, value) =>
            {
                if (!string.IsNullOrEmpty(value))
                {
                    facts.Add(new KeyValuePair<string, string>(name, value));
                }
            };
            if (s == null)
            {
                add("This station", "Nothing from it is kept");
                return facts;
            }
            add("Last heard", HeardList.AgoText(DateTime.UtcNow - s.LastHeardUtc) +
                " (" + s.LastHeardUtc.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.CurrentCulture) + ")");
            add("Heard on", s.LastOn.Known ? s.LastOn.Text : "Not recorded");
            add("Path", (s.Via == "direct") ? "Direct" : "Via " + s.Via);
            add("Packets", s.Count.ToString("N0", CultureInfo.InvariantCulture));
            AprsPosition p = s.Position;
            if (p == null)
            {
                add("Position", "None sent");
            }
            else
            {
                add("Position at " + s.PositionUtc.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture),
                    Geo.FormatLatLon(p.Latitude, p.Longitude));
                if (!double.IsNaN(myLat) && !double.IsNaN(myLon))
                {
                    double km = Geo.DistanceKm(myLat, myLon, p.Latitude, p.Longitude);
                    add("From here", Geo.DistanceText(km, metric) + " " + Geo.Compass(Geo.BearingDeg(myLat, myLon, p.Latitude, p.Longitude)));
                }
                // How it has moved, from the positions it sent.
                Travel t = s.Travel;
                string climb = "";
                if (t != null)
                {
                    add("Travel", t.NowText(metric, DateTime.UtcNow));
                    add(t.Moving ? "This trip" : "Last trip", t.TripText(metric));
                    climb = t.AltitudeText(metric);
                    add("Positions", t.AllText(metric));
                }
                // What it says of itself in its position.
                add("Speed", SpeedText(p, metric));
                add("Course", CourseText(p));
                bool flies = Flies(s);
                if (climb.Length > 0)
                {
                    add(flies ? "Altitude" : "Elevation", climb);
                }
                else if (p.AltitudeM.HasValue)
                {
                    add(flies ? "Altitude" : "Elevation", Travel.HeightText(p.AltitudeM.Value, metric));
                }
            }
            add("Last said", MainForm.PacketDetails(s.LastDecoded, metric, celsius));
            return facts;
        }

        // "66 mph", the speed it reports ("0 mph" from one that says it
        // stands); "" when it reports none.
        private static string SpeedText(AprsPosition p, bool metric)
        {
            return (p.SpeedKmh.HasValue && p.SpeedKmh.Value >= 0) ? Travel.SpeedText(p.SpeedKmh.Value, metric) : "";
        }

        // "E 90°", the course it reports; "" when it reports none.
        private static string CourseText(AprsPosition p)
        {
            return p.CourseDeg.HasValue
                ? Geo.Compass(p.CourseDeg.Value) + " " + p.CourseDeg.Value.ToString(CultureInfo.InvariantCulture) + "°"
                : "";
        }

        // An aircraft, a balloon, a helicopter, a glider: its height is an altitude.
        private static bool Flies(HeardStation s)
        {
            Tone tone;
            return StationLook.Picture(s, out tone) == Glyph.Plane;
        }

        // "13:02"; with the day when that is not today: "Dec 9, 13:02".
        private static string ClockText(DateTime utc)
        {
            DateTime local = utc.ToLocalTime();
            return local.ToString((local.Date == DateTime.Now.Date) ? "HH:mm" : "MMM d, HH:mm", CultureInfo.CurrentCulture);
        }
    }
}
