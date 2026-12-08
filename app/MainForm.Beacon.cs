// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Send Beacon, on the APRS page: this station's place sent from the window
// BeaconForm opens, once or again every so many minutes until stopped there
// or the program closes. The packet is built here (core/Beacon.cs) and goes
// to the radio as a message does; a timed one is built afresh each time, so a
// radio with GPS that moves sends where it is. One due while the radio cannot
// send (off the APRS channel, scanning, away) waits until it can. Beside the
// key, a line says how the last one went: going out, sent and how long ago,
// or why not; when a digipeater sends it on and the radio hears that, which
// one; and when the next is due.

using System;
using System.Collections.Generic;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private FlatButton beaconKey;
        private TextLabel beaconLine;
        private TextLabel beaconNextLine;   // under it, while beacons are timed: how often, when the next
        private Ax25Frame beaconInFlight;                   // handed to the radio, no answer yet
        private string beaconInfo;                          // what the last one said, to know it when it is repeated
        private DateTime beaconSentUtc = DateTime.MinValue; // when the last one went on the air
        private string beaconProblem;                       // why the last one did not go; null when it did
        private readonly List<string> beaconRepeaters = new List<string>();
        private int beaconEvery;                            // minutes between timed beacons; 0 when they are off
        private DateTime beaconNextUtc = DateTime.MinValue; // when the next timed one is due; MinValue until the first has gone
        private string beaconWaiting;                       // why a timed one that is due has not gone, briefly; null when it is not waiting

        private void OpenBeacon()
        {
            using (var form = new BeaconForm(scale, Beacon.SymbolIndex(settings.BeaconSymbol), settings.BeaconComment, settings.BeaconEveryMinutes,
                                             beaconEvery > 0, BeaconFactsNow, SendBeacon, StopBeaconing))
            {
                form.ShowDialog(this);
            }
        }

        private BeaconFacts BeaconFactsNow()
        {
            LinkSnapshot s = snapshot;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            double lat, lon;
            MyLocation(out lat, out lon);
            var f = new BeaconFacts
            {
                Station = (connected && s.Radio.HasCall) ? s.Radio.CallWithSsid.ToUpperInvariant() : "",
                Place = double.IsNaN(lat) ? "" : Geo.FormatLatLon(lat, lon),
                Source = settings.HasMyLocation ? "The place typed on the Settings page."
                       : !double.IsNaN(lat) ? "The radio's place: from its GPS, or the place set in it."
                       : "",
                Blocker = BeaconBlocker(),
            };
            return f;
        }

        // Why a beacon cannot go now, in words; null when it can.
        private string BeaconBlocker()
        {
            string brief;
            return BeaconBlocker(out brief);
        }

        // brief: the same in a few words, for the line beside the key.
        private string BeaconBlocker(out string brief)
        {
            LinkSnapshot s = snapshot;
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                brief = "the radio is not connected";
                return "The radio is not connected.";
            }
            RadioStatus r = s.Radio;
            if (!r.HasCall)
            {
                brief = "the radio has no callsign";
                return "The radio has no callsign. Set it on the radio (Radio Setup > Callsign) or in the CPS.";
            }
            if (s.Meter != null && s.Meter.Scanning)
            {
                brief = "the radio is scanning";
                return "The radio is scanning. Stop the scan on the APRS channel first.";
            }
            if (!r.IsFm)
            {
                brief = "the radio is on DMR";
                return "The radio is on DMR. Beacons go out on FM: choose the APRS channel first.";
            }
            if (!Beacon.IsAprsFrequency(r.FrequencyHz))
            {
                brief = "the radio is on " + Beacon.FrequencyText(r.FrequencyHz);
                return "The radio is on " + Beacon.FrequencyText(r.FrequencyHz) + ", which is not an APRS frequency (144.390 MHz in North America, 144.800 MHz in Europe). Choose the APRS channel first.";
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            if (double.IsNaN(lat))
            {
                brief = "this station's place is not known";
                return "This station's place is not known. Type it on the Settings page, or let the radio's GPS find it.";
            }
            brief = "the last one is still going out";
            if (beaconInFlight != null)
            {
                return "The last beacon is still going out.";
            }
            int since = (int)(DateTime.UtcNow - beaconSentUtc).TotalSeconds;
            if (beaconSentUtc != DateTime.MinValue && since >= 0 && since < Beacon.WaitSeconds)
            {
                brief = "one went out " + Count(since, "second", "seconds") + " ago";
                return "A beacon went out " + Count(since, "second", "seconds") + " ago. Another can go in " +
                       Count(Beacon.WaitSeconds - since, "second", "seconds") + ".";
            }
            brief = null;
            return null;
        }

        // From the window's Send: null when the radio has it, or why not. It
        // goes again every so many minutes from now on; 0 ends that.
        private string SendBeacon(int symbolIndex, string comment, int everyMinutes)
        {
            BeaconSymbol symbol = Beacon.Symbols[Math.Max(0, Math.Min(Beacon.Symbols.Length - 1, symbolIndex))];
            string problem = BeaconNow(symbol, comment);
            if (problem != null)
            {
                return problem;
            }
            settings.BeaconSymbol = symbol.Name;
            settings.BeaconComment = Beacon.CleanComment(comment);
            settings.BeaconEveryMinutes = everyMinutes;
            SaveSettings();
            if (everyMinutes != beaconEvery)
            {
                AddDetail((everyMinutes > 0) ? "Beacons " + Beacon.IntervalText(everyMinutes).ToLowerInvariant() + ", while this program is open." : "Timed beacons stopped.");
            }
            beaconEvery = everyMinutes;
            beaconNextUtc = DateTime.MinValue;   // counted from when this one goes
            beaconWaiting = null;
            UpdateBeaconLine();
            return null;
        }

        private void StopBeaconing()
        {
            if (beaconEvery > 0)
            {
                AddDetail("Timed beacons stopped.");
            }
            beaconEvery = 0;
            beaconNextUtc = DateTime.MinValue;
            beaconWaiting = null;
            settings.BeaconEveryMinutes = 0;
            SaveSettings();
            UpdateBeaconLine();
        }

        // Built and handed to the radio now: null when the radio has it, or why not.
        private string BeaconNow(BeaconSymbol symbol, string comment)
        {
            string blocker = BeaconBlocker();
            if (blocker != null)
            {
                return blocker;
            }
            RadioStatus r = snapshot.Radio;
            double lat, lon;
            MyLocation(out lat, out lon);
            string info = Beacon.BuildPosition(lat, lon, symbol, comment);
            Ax25Frame frame = Ax25Frame.Build(r.Address, Aprs.ToCall, r.Path, info);
            if (worker == null || !worker.Send(frame, false))
            {
                return "The radio is not connected.";
            }

            beaconInFlight = frame;
            beaconInfo = info;
            beaconProblem = null;
            beaconSentUtc = DateTime.MinValue;
            beaconRepeaters.Clear();
            AddDetail("Beacon handed to the radio: " + PacketLog.Printable(frame.ToString()));
            return null;
        }

        // Each tick: a timed beacon that is due goes, or waits for the radio.
        private void BeaconTick()
        {
            if (beaconEvery <= 0 || beaconInFlight != null || beaconNextUtc == DateTime.MinValue || DateTime.UtcNow < beaconNextUtc)
            {
                if (beaconWaiting != null && beaconEvery <= 0)
                {
                    beaconWaiting = null;
                }
                return;
            }
            string brief;
            if (BeaconBlocker(out brief) != null)
            {
                if (beaconWaiting != brief)
                {
                    beaconWaiting = brief;
                    AddDetail("Timed beacon waiting: " + brief + ".");
                }
                return;
            }
            beaconWaiting = null;
            BeaconSymbol symbol = Beacon.Symbols[Beacon.SymbolIndex(settings.BeaconSymbol)];
            if (BeaconNow(symbol, settings.BeaconComment) != null)
            {
                beaconNextUtc = DateTime.UtcNow.AddSeconds(Beacon.RetrySeconds);
            }
        }

        // What the radio said about a frame of ours: only the beacon's counts here.
        private void OnBeaconFinished(Ax25Frame frame, string result)
        {
            if (beaconInFlight == null || !ReferenceEquals(frame, beaconInFlight))
            {
                return;
            }
            beaconInFlight = null;
            if (result == "ok")
            {
                beaconSentUtc = DateTime.UtcNow;
                AddDetail("Beacon sent.");
                if (beaconEvery > 0)
                {
                    beaconNextUtc = beaconSentUtc.AddMinutes(beaconEvery);
                }
            }
            else
            {
                if (beaconEvery > 0)
                {
                    beaconNextUtc = DateTime.UtcNow.AddSeconds(Beacon.RetrySeconds);
                }
                beaconInfo = null;
                beaconProblem = (result == "link lost") ? "the radio was not connected"
                              : (result == "no answer from the radio") ? "the radio did not answer"
                              : "the radio says " + Messenger.RefusalText(result);
                AddDetail("Beacon not sent: " + beaconProblem + ".");
            }
            UpdateBeaconLine();
        }

        // A packet heard: the last beacon, sent on by a digipeater?
        private void OnBeaconHeard(Ax25Frame frame)
        {
            if (beaconInfo == null || beaconSentUtc == DateTime.MinValue ||
                (DateTime.UtcNow - beaconSentUtc).TotalMinutes > Beacon.RepeatWindowMinutes)
            {
                return;
            }
            Ax25Address me = messenger.Me;
            if (me == null || frame.Source == null || !frame.Source.SameStation(me) || frame.InfoText != beaconInfo)
            {
                return;
            }
            Ax25Address via = frame.HeardVia;
            if (via == null)
            {
                return;
            }
            // A digipeater that does not put its own callsign in the path leaves only the alias.
            string call = via.Call;
            string name = (call.StartsWith("WIDE", StringComparison.Ordinal) || call == "RELAY" || call == "TRACE") ? "a digipeater" : via.ToString();
            if (!beaconRepeaters.Contains(name))
            {
                beaconRepeaters.Add(name);
                AddDetail("Beacon repeated by " + name + ".");
                UpdateBeaconLine();
            }
        }

        // The line beside the key; once a second as well, for "2 min ago".
        private void UpdateBeaconLine()
        {
            if (beaconLine == null)
            {
                return;
            }
            string text;
            System.Drawing.Color ink = Theme.TextSoft;
            if (beaconInFlight != null)
            {
                text = "Beacon going out...";
            }
            else if (beaconProblem != null)
            {
                text = "Beacon not sent: " + beaconProblem;
                ink = Theme.RedInk;
            }
            else if (beaconSentUtc != DateTime.MinValue)
            {
                text = "Beacon sent " + HeardList.AgoText(DateTime.UtcNow - beaconSentUtc);
                if (beaconRepeaters.Count > 0)
                {
                    text += ", repeated by " + string.Join(", ", beaconRepeaters);
                    ink = Theme.GreenInk;
                }
            }
            else
            {
                text = "";
            }
            string next = "";
            System.Drawing.Color nextInk = Theme.TextSoft;
            if (beaconEvery > 0)
            {
                string often = char.ToUpperInvariant(Beacon.IntervalShort(beaconEvery)[0]) + Beacon.IntervalShort(beaconEvery).Substring(1);
                if (beaconWaiting != null)
                {
                    next = often + ", next waiting: " + beaconWaiting;
                    nextInk = Theme.AmberInk;
                }
                else if (beaconNextUtc != DateTime.MinValue && beaconInFlight == null)
                {
                    int minutes = Math.Max(1, (int)Math.Ceiling((beaconNextUtc - DateTime.UtcNow).TotalMinutes));
                    next = often + ", next in " + minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " min";
                }
                else
                {
                    next = often;
                }
            }
            if (beaconLine.Text != text || beaconLine.ForeColor != ink || beaconNextLine.Text != next || beaconNextLine.ForeColor != nextInk)
            {
                beaconLine.Text = text;
                beaconLine.ForeColor = ink;
                beaconNextLine.Text = next;
                beaconNextLine.ForeColor = nextInk;
                ArrangeHeardTop();
            }
        }
    }
}
