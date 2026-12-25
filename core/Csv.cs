// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Heard list, the packets and the messages as CSV files, for a spreadsheet.
// Excel is the reader to please: the file starts with the UTF-8 mark so that
// it reads letters beyond ASCII correctly, times are local and written as
// Excel recognises them, and numbers carry no unit.
//
// Text from the air is anybody's. A spreadsheet takes a cell that starts with
// = + - or @ for a formula, and a formula can do harm (open a link, run a
// command in old versions): such text is written with an apostrophe in front,
// which Excel shows as plain text. Numbers are ours and are written as they are.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public static class Csv
    {
        // A text cell: quoted when it holds a comma, a quote or a line break.
        public static string Text(string s)
        {
            s = s ?? "";
            if (s.Length > 0 && "=+-@\t\r".IndexOf(s[0]) >= 0)
            {
                s = "'" + s;
            }
            s = s.Replace("\r", " ").Replace("\n", " ");
            if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf(';') >= 0)
            {
                s = "\"" + s.Replace("\"", "\"\"") + "\"";
            }
            return s;
        }

        public static string Number(double d, string format)
        {
            return double.IsNaN(d) ? "" : d.ToString(format, CultureInfo.InvariantCulture);
        }

        public static string Time(DateTime utc)
        {
            return utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        private static void Line(StringBuilder sb, params string[] cells)
        {
            sb.Append(string.Join(",", cells)).Append("\r\n");
        }

        // Distance and direction from (myLat, myLon), NaN when this station's
        // place is not known, to a position; empty cells when either is missing.
        private static void Where(AprsPosition p, double myLat, double myLon, bool metric, out string lat, out string lon, out string dist, out string dir)
        {
            lat = lon = dist = dir = "";
            if (p == null)
            {
                return;
            }
            lat = Number(p.Latitude, "0.00000");
            lon = Number(p.Longitude, "0.00000");
            if (double.IsNaN(myLat) || double.IsNaN(myLon))
            {
                return;
            }
            double km = Geo.DistanceKm(myLat, myLon, p.Latitude, p.Longitude);
            dist = Number(metric ? km : km / 1.609344, "0.0");
            dir = Geo.Compass(Geo.BearingDeg(myLat, myLon, p.Latitude, p.Longitude));
        }

        public static string Heard(IEnumerable<HeardStation> stations, double myLat, double myLon, bool metric, bool? celsius = null)
        {
            var sb = new StringBuilder();
            Line(sb, "Station", "Last heard", "Packets", "What it sent", "Latitude", "Longitude",
                 metric ? "Distance (km)" : "Distance (miles)", "Direction", "Through", "Details", "Last packet");
            foreach (HeardStation s in stations)
            {
                string lat, lon, dist, dir;
                Where(s.Position, myLat, myLon, metric, out lat, out lon, out dist, out dir);
                Line(sb, Text(s.Call), Time(s.LastHeardUtc), s.Count.ToString(CultureInfo.InvariantCulture), Text(s.What),
                     lat, lon, dist, dir, Text(s.Via), Text(HeardList.DetailsText(s.LastDecoded, metric, celsius)), Text(PacketLog.Printable(s.LastText ?? "")));
            }
            return sb.ToString();
        }

        // The callsigns of these stations without their SSIDs, upper case,
        // each once, in the order given: W7ABC-7 and W7ABC-9 are one W7ABC.
        // Names that are no callsign (an object's, a tactical name) are left out.
        public static List<string> BareCallsigns(IEnumerable<HeardStation> stations)
        {
            var calls = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (HeardStation s in stations)
            {
                string bare = Qrz.Callsign(s.Call);
                if (bare != null && seen.Add(bare))
                {
                    calls.Add(bare);
                }
            }
            return calls;
        }

        public static string Callsigns(IEnumerable<string> calls)
        {
            var sb = new StringBuilder();
            Line(sb, "Callsign");
            foreach (string c in calls)
            {
                Line(sb, Text(c));
            }
            return sb.ToString();
        }

        public static string Packets(IEnumerable<PacketRecord> packets, double myLat, double myLon, bool metric, bool? celsius = null)
        {
            var sb = new StringBuilder();
            // "Destination" is the AX.25 one (APRS, APOG77...), not whom a
            // message is for: that is in Details, "To W7ABC: ...".
            Line(sb, "Time", "From", "Destination", "Path", "Through", "Kind", "Latitude", "Longitude",
                 metric ? "Distance (km)" : "Distance (miles)", "Direction", "Details", "Packet", "Frequency (MHz)", "Channel", "Signal (dBm)");
            foreach (PacketRecord p in packets)
            {
                string lat, lon, dist, dir;
                Where((p.Decoded != null) ? p.Decoded.Position : null, myLat, myLon, metric, out lat, out lon, out dist, out dir);
                Line(sb, Time(p.WhenUtc), Text(p.From), Text(p.Frame.Destination.ToString()), Text(p.PathText), Text(p.Via),
                     Text((p.Decoded != null) ? p.Decoded.Kind : ""), lat, lon, dist, dir,
                     Text(HeardList.PacketText(p.Decoded, metric, celsius)), Text(PacketLog.Printable(p.Frame.InfoText)),
                     p.On.Known ? (p.On.FrequencyHz / 1000000m).ToString("0.000##", CultureInfo.InvariantCulture) : "",
                     Text(p.On.ChannelText), p.On.Dbm.HasValue ? p.On.Dbm.Value.ToString(CultureInfo.InvariantCulture) : "");
            }
            return sb.ToString();
        }

        // dmr: DMR's texts, with two more columns: the DMR ID that sent a
        // text to a talk group or to another station, and for a text between
        // other stations the DMR ID it was for.
        public static string Messages(IEnumerable<ChatMessage> messages, bool dmr = false)
        {
            var sb = new StringBuilder();
            if (dmr)
            {
                Line(sb, "Time", "Station", "Direction", "Message", "Identifier", "State", "From DMR ID", "To DMR ID");
            }
            else
            {
                Line(sb, "Time", "Station", "Direction", "Message", "Identifier", "State");
            }
            foreach (ChatMessage m in messages)
            {
                if (dmr)
                {
                    Line(sb, Time(m.WhenUtc), Text(m.Peer), m.Outgoing ? "Sent" : (m.Peer == DmrMessages.OtherPeer) ? "Heard" : "Received", Text(m.Text), Text(m.Id), Text(m.StateText),
                         (m.Sender != 0) ? m.Sender.ToString(CultureInfo.InvariantCulture) : "", (m.To != 0) ? m.To.ToString(CultureInfo.InvariantCulture) : "");
                }
                else
                {
                    Line(sb, Time(m.WhenUtc), Text(m.Peer), m.Outgoing ? "Sent" : "Received", Text(m.Text), Text(m.Id), Text(m.StateText));
                }
            }
            return sb.ToString();
        }

        // The DMR page's list as it is shown (Save List, and the API's
        // export): names from the names list when it has them (find: null
        // when it has none), talk groups by the radio's name for them
        // (tgName: "" when it has none).
        public static string DmrCalls(IEnumerable<DmrCall> calls, Func<int, DmrIdRecord> find, Func<int, string> tgName)
        {
            var sb = new StringBuilder();
            Line(sb, "Time", "Callsign", "Name", "From", "DMR ID", "Talk group", "Called", "Channel", "Frequency (MHz)", "Time slot", "Colour code",
                 "Length (s)", "Signal (dBm)");
            foreach (DmrCall c in calls)
            {
                DmrIdRecord known = (find != null) ? find(c.Id) : null;
                Line(sb, Time(c.StartUtc), Text(DmrNaming.Callsign(known, c.RadioName)), Text(DmrNaming.Name(known, c.RadioName)), Text(DmrNaming.From(known)),
                     c.Id.ToString(CultureInfo.InvariantCulture), Text(DmrNaming.CallTalkGroup(c, (tgName != null) ? tgName(c.To) : "")),
                     c.To.ToString(CultureInfo.InvariantCulture), Text(c.Channel),
                     (c.FrequencyHz > 0) ? (c.FrequencyHz / 1e6).ToString("0.00000", CultureInfo.InvariantCulture) : "",
                     (c.Slot > 0) ? c.Slot.ToString(CultureInfo.InvariantCulture) : "", (c.ColourCode >= 0) ? c.ColourCode.ToString(CultureInfo.InvariantCulture) : "",
                     ((Math.Max(0, c.Ms) + 500) / 1000).ToString(CultureInfo.InvariantCulture), c.HasSignal ? c.Dbm.ToString(CultureInfo.InvariantCulture) : "");
            }
            return sb.ToString();
        }

        // A channel's DTMF log or Morse log. A DTMF code is written as Excel's
        // ="0123": as a bare number it would lose its zeros in front, and a
        // long one its last digits.
        public static string HeardCodes(IEnumerable<HeardCode> codes)
        {
            var sb = new StringBuilder();
            Line(sb, "Time", "Channel", "Frequency (MHz)", "Kind", "Text", "Signal (dBm)");
            foreach (HeardCode c in codes)
            {
                Line(sb, Time(c.StartUtc), Text(c.Channel), (c.FrequencyHz / 1e6).ToString("0.00000", CultureInfo.InvariantCulture), HeardCode.KindName(c.Kind),
                     (c.Kind == HeardCodeKind.Dtmf) ? "\"=\"\"" + c.Text.Replace("\"", "") + "\"\"\"" : Text(c.Text), c.Dbm.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static void Write(string path, string csv)
        {
            File.WriteAllText(path, csv, new UTF8Encoding(true));
        }
    }
}
