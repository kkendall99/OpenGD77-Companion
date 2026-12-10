// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Maps page's filters, as the Filters window sets them: which stations
// stay on the map. All of them at once: heard within a time; heard direct
// (and how strongly) or only through a digipeater; within a distance of this
// station; that sent one of the ticked kinds of packet; that are one of the
// ticked kinds of station (by their APRS symbol); that name a voice
// frequency. Kept in Settings. What is not ticked is kept, not what is, so
// that a kind of packet heard for the first time shows.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public sealed class MapFilter
    {
        public static readonly int[] AgeMinutes = { 0, 1, 5, 15, 30, 60, 120, 360, 720, 1440 };
        public static readonly string[] AgeText =
        {
            "Any time", "Last minute", "Last 5 minutes", "Last 15 minutes", "Last 30 minutes",
            "Last hour", "Last 2 hours", "Last 6 hours", "Last 12 hours", "Last 24 hours",
        };

        // Within: miles, or km when Settings is metric. 0: any distance.
        public static readonly int[] Distances = { 0, 10, 25, 50, 100, 250 };

        // The direct stations' signal: any, S9 and up (-93 dBm), below -100 dBm.
        public static readonly string[] SignalText = { "Any", "S9 and up", "Below -100 dBm" };

        // What a station is, from its symbol (StationLook), and its words.
        public static readonly string[] Looks = { "Car", "Home", "Person", "Plane", "Boat", "Weather", "Tower", "Other" };
        public static readonly string[] LookText =
        {
            "Cars and mobiles", "Homes", "People on foot", "Aircraft", "Boats", "Weather stations", "Digis and igates", "Other",
        };

        public int Minutes;              // heard within this many minutes; 0: any time
        public bool Direct = true;       // stations heard straight from them
        public bool Digi = true;         // stations heard only through a digipeater
        public int Signal;               // the direct ones: SignalText
        public int Within;               // this far from this station (Distances); 0: any distance
        public bool VoiceOnly;           // only the stations that name a voice frequency
        public readonly HashSet<string> HideKinds = new HashSet<string>(StringComparer.Ordinal);   // kinds of packet not ticked
        public readonly HashSet<string> HideLooks = new HashSet<string>(StringComparer.Ordinal);   // kinds of station not ticked

        public MapFilter Copy()
        {
            var f = new MapFilter
            {
                Minutes = Minutes, Direct = Direct, Digi = Digi, Signal = Signal, Within = Within, VoiceOnly = VoiceOnly,
            };
            f.HideKinds.UnionWith(HideKinds);
            f.HideLooks.UnionWith(HideLooks);
            return f;
        }

        // How many of the window's parts leave stations off: what the Filters key says.
        public int CountOn
        {
            get
            {
                int n = 0;
                n += (Minutes > 0) ? 1 : 0;
                n += (!Direct || !Digi || (Direct && Signal > 0)) ? 1 : 0;
                n += (Within > 0) ? 1 : 0;
                n += (HideKinds.Count > 0) ? 1 : 0;
                n += (HideLooks.Count > 0) ? 1 : 0;
                n += VoiceOnly ? 1 : 0;
                return n;
            }
        }

        public static string AgeName(int minutes)
        {
            int at = Array.IndexOf(AgeMinutes, minutes);
            return (at >= 0) ? AgeText[at] : "Last " + minutes.ToString(CultureInfo.InvariantCulture) + " minutes";
        }

        public static string DistanceName(int within, bool metric)
        {
            return (within <= 0) ? "Any distance" : "Within " + within.ToString(CultureInfo.InvariantCulture) + (metric ? " km" : " mi");
        }

        // A list in the settings file: names with a comma between.
        public static string ListText(IEnumerable<string> names)
        {
            var list = new List<string>(names);
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list);
        }

        public static void ReadList(string text, HashSet<string> into)
        {
            into.Clear();
            foreach (string part in (text ?? "").Split(','))
            {
                string name = part.Trim();
                if (name.Length > 0)
                {
                    into.Add(name);
                }
            }
        }
    }
}
