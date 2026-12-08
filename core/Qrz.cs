// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A station's page on qrz.com: the callsign without its SSID
// (KD7YCX-7 is https://www.qrz.com/db/KD7YCX).

using System;

namespace OpenGD77Companion.Core
{
    public static class Qrz
    {
        // The callsign to look up, upper case and without its -SSID; null
        // when the name is no callsign (an object's or a tactical name:
        // letters and digits, at least one of each, 3 to 10 long).
        public static string Callsign(string station)
        {
            if (string.IsNullOrWhiteSpace(station))
            {
                return null;
            }
            string bare = station.Trim().ToUpperInvariant();
            int dash = bare.IndexOf('-');
            if (dash >= 0)
            {
                bare = bare.Substring(0, dash);
            }
            if (bare.Length < 3 || bare.Length > 10)
            {
                return null;
            }
            bool letter = false, digit = false;
            foreach (char c in bare)
            {
                if (c >= 'A' && c <= 'Z')
                {
                    letter = true;
                }
                else if (c >= '0' && c <= '9')
                {
                    digit = true;
                }
                else
                {
                    return null;
                }
            }
            return (letter && digit) ? bare : null;
        }

        public static string PageFor(string callsign)
        {
            return "https://www.qrz.com/db/" + Uri.EscapeDataString(callsign);
        }
    }
}
