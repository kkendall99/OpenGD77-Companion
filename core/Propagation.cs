// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// How far a station reaches this one: a rough figure, for the ring the map
// draws round it (the station panel's Propagation tick box, 10 December
// 2026). It is read from the places the station was at, and from nothing a
// place does not show:
//
//   The farthest place it was heard straight from (DirectKm). A packet heard
//   direct shows it reaches that far, whatever else: no place it was heard
//   direct from is ever outside the ring.
//
//   A quarter farther than that (Stretch), so that the ring does not run
//   through the very place it was heard from. Less when its signal out there
//   was close to the weakest a packet is read at (the readings of its
//   farthest places, firmware 1.6): at that signal it reaches no farther.
//
//   Not past where it was lost: when a place clearly beyond the farthest
//   direct one came only through a digipeater, the ring stops half way to
//   the nearest such place.
//
// Two versions before this one, the same day, both shown wrong by the user's
// pictures. The first let positions that came only through a digipeater
// outvote direct ones and capped the range at the nearest of them: a station
// heard direct at S9 from 42 mi had a ring of 26 mi, this station outside
// it (on a busy channel most of those are collisions, so they may hold the
// ring back beyond the farthest direct place, never inside it). The second
// carried the signal readings out to where they would meet the weakest
// signal read, 40 dB for ten times as far: a car never more than 7 mi off
// had a ring of 47 mi, "not one of them would imply" it. A strong signal
// close by says little of how far it carries over a city; the stretch is
// kept short for that.
//
// The distances are from where this station is now; if it has moved, older
// ones are off.

using System;
using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    public sealed class Propagation
    {
        public const int FloorDbm = -113;       // about the weakest signal a packet is still read at: S4 on the radio's meter
        public const double Stretch = 1.25;     // the ring: this many times as far as the farthest place heard direct, at most
        private const double Falloff = 4.0;     // signal against distance over ground: 40 dB for ten times as far
        private const double FarPart = 0.8;     // its farthest places: from this part of the farthest on
        private const int RepeatSeconds = 30;   // a digipeater's repeat is the same packet (HeardList)
        private const double NearKm = 0.05;
        private const double BeyondPart = 1.03; // clearly beyond a place: 3% and half a km farther,
        private const double BeyondKm = 0.5;    // not a parked station's GPS wandering

        public double DirectKm { get; private set; }   // the farthest place it was heard direct from
        public double RangeKm { get; private set; }    // the ring

        private Propagation()
        {
        }

        private sealed class Sample
        {
            public DateTime T;
            public string Text;
            public double Km;
            public bool Direct;
            public int? Dbm;    // the strongest direct reading
        }

        // How far the station reaches; null when it was never heard direct
        // from a place it gave, or where this station is is not known.
        // fixes: the station's packets with a position of its own
        // (HeardStation.Fixes). myLat, myLon: where this station is.
        public static Propagation Of(IEnumerable<PacketRecord> fixes, double myLat, double myLon)
        {
            if (fixes == null || double.IsNaN(myLat) || double.IsNaN(myLon))
            {
                return null;
            }
            var packets = new List<PacketRecord>(fixes);
            packets.Sort((a, b) => a.WhenUtc.CompareTo(b.WhenUtc));

            // One sample a position sent: a digipeater's repeat of a packet
            // heard direct is the same packet, heard direct.
            var samples = new List<Sample>();
            Sample last = null;
            foreach (PacketRecord p in packets)
            {
                AprsPosition q = (p.Decoded != null) ? p.Decoded.Position : null;
                if (q == null || double.IsNaN(q.Latitude) || double.IsNaN(q.Longitude) || (q.Latitude == 0 && q.Longitude == 0))
                {
                    continue;
                }
                string text = p.Frame.InfoText;
                if (last == null || last.Text != text || (p.WhenUtc - last.T).TotalSeconds > RepeatSeconds)
                {
                    last = new Sample { T = p.WhenUtc, Text = text, Km = Math.Max(NearKm, Geo.DistanceKm(myLat, myLon, q.Latitude, q.Longitude)) };
                    samples.Add(last);
                }
                if (p.Direct)
                {
                    last.Direct = true;
                    if (p.On.Dbm.HasValue && (!last.Dbm.HasValue || p.On.Dbm.Value > last.Dbm.Value))
                    {
                        last.Dbm = p.On.Dbm;
                    }
                }
            }

            // The farthest place it was heard direct from.
            double near = double.NaN;
            foreach (Sample s in samples)
            {
                if (s.Direct && (double.IsNaN(near) || s.Km > near))
                {
                    near = s.Km;
                }
            }
            if (double.IsNaN(near))
            {
                return null;   // never heard direct
            }

            // A quarter farther; less when the strongest reading of its
            // farthest places was close to the weakest a packet is read at.
            double stretch = Stretch;
            int? strongest = null;
            foreach (Sample s in samples)
            {
                if (s.Direct && s.Dbm.HasValue && s.Km >= near * FarPart && (!strongest.HasValue || s.Dbm.Value > strongest.Value))
                {
                    strongest = s.Dbm;
                }
            }
            if (strongest.HasValue)
            {
                stretch = Math.Max(1.0, Math.Min(Stretch, Math.Pow(10, (strongest.Value - FloorDbm) / (10 * Falloff))));
            }
            double range = near * stretch;

            // Not past half way to the nearest place clearly beyond that
            // came only through a digipeater.
            double far = double.NaN;
            foreach (Sample s in samples)
            {
                if (!s.Direct && s.Km > near * BeyondPart + BeyondKm && (double.IsNaN(far) || s.Km < far))
                {
                    far = s.Km;
                }
            }
            if (!double.IsNaN(far))
            {
                range = Math.Min(range, (near + far) / 2);
            }
            return new Propagation { DirectKm = near, RangeKm = range };
        }
    }
}
