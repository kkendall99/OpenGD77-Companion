// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Station group, first on the Settings page: who this station is. Its
// callsign and SSID (MainForm.Ssid.cs), which APRS sends, and its DMR ID,
// which DMR sends. All three live on the radio, not in this program: each is
// written there (Connection.Callsign, DmrId, Ssid), and the boxes show what
// the radio says (RadioStatus.Call, DmrId), or what is being typed.
//
// Under the DMR ID, who it is registered to, from the names list this PC keeps
// (core/DmrIds.cs), so that a wrong digit shows before it is set. Look up
// goes the other way: the ID registered to the callsign, put in the box.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private InputBox callBox;
        private FlatButton callSet;
        private TextLabel callState;
        private readonly Asked<string> callAsked = new Asked<string>(windowClock);
        private string callProblem;      // what is wrong with what was typed, or why the radio refused it
        private string callFollowed = "";    // what the radio said when the box last took it: another text in the box is the person's

        private InputBox dmrIdBox;
        private FlatButton dmrIdSet;
        private FlatButton dmrIdFind;
        private TextLabel dmrIdState;
        private TextLabel dmrIdOwner;
        private readonly Asked<int> dmrIdAsked = new Asked<int>(windowClock);
        private string dmrIdProblem;
        private string dmrIdFollowed = "";

        private bool stationFilling;     // the boxes are being given their text from here

        private SettingGroup BuildStationGroup()
        {
            SettingGroup group = SettingsGroup("Station");

            callBox = new InputBox { AccessibleName = "Callsign", Height = StripKey, Width = S(120) };
            callBox.Box.CharacterCasing = CharacterCasing.Upper;
            callBox.Box.MaxLength = 12;
            callSet = new FlatButton { Text = "Set", Height = StripKey, Compact = true, AccessibleName = "Write the callsign to the radio" };
            callSet.FitWidth();
            callState = Words.Line("", Theme.Body, Theme.TextSoft);
            WireStationBox(callBox, callSet, SetTypedCallsign, () => callProblem = null);

            dmrIdBox = new InputBox { AccessibleName = "DMR ID", Height = StripKey, Width = S(120) };
            dmrIdBox.Box.MaxLength = 9;
            dmrIdSet = new FlatButton { Text = "Set", Height = StripKey, Compact = true, AccessibleName = "Write the DMR ID to the radio" };
            dmrIdSet.FitWidth();
            dmrIdFind = new FlatButton { Text = "Look up", Height = StripKey, Compact = true, AccessibleName = "Look up the DMR ID of the callsign" };
            dmrIdFind.FitWidth();
            dmrIdFind.Click += (s, e) => LookUpDmrId();
            settingsTips.SetToolTip(dmrIdFind, "Finds the DMR ID registered to the callsign, in the names list on this PC");
            dmrIdState = Words.Line("", Theme.Body, Theme.TextSoft);
            dmrIdOwner = Words.Line("", Theme.Body, Theme.Text);
            WireStationBox(dmrIdBox, dmrIdSet, SetTypedDmrId, () => dmrIdProblem = null);

            AddSettings(callBox, callSet, callState);
            group.Lines.Add(NamedLine("Callsign", (x, y, right) =>
            {
                Middle(callBox, x, y);
                Middle(callSet, callBox.Right + S(8), y);
                int left = callSet.Right + S(12);
                callState.SetBounds(left, y, Math.Max(0, right - left), SettingWords);
            }));
            AddSsidLines(group);
            AddSettings(dmrIdBox, dmrIdSet, dmrIdFind, dmrIdState, dmrIdOwner);
            group.Lines.Add(NamedLine("DMR ID", (x, y, right) =>
            {
                Middle(dmrIdBox, x, y);
                Middle(dmrIdSet, dmrIdBox.Right + S(8), y);
                Middle(dmrIdFind, dmrIdSet.Right + S(6), y);
                int left = dmrIdFind.Right + S(12);
                dmrIdState.SetBounds(left, y, Math.Max(0, right - left), SettingWords);
            }));
            group.Lines.Add(NamedLine("Registered to", (x, y, right) => dmrIdOwner.SetBounds(x, y, Math.Max(0, right - x), SettingWords)));
            group.Lines.Add(NoteLine("Kept on the radio, for what it sends by itself too. APRS sends the callsign and SSID, DMR sends the DMR ID. " +
                                     "A DMR ID is free from RadioID.net. Setting the callsign and the DMR ID here needs firmware " + Connection.FirmwareForOwnIds +
                                     "; the SSID, " + Connection.FirmwareForSsid + "."));
            UpdateSettingsStation();
            return group;
        }

        // Enter in the box is its Set key; typing takes back what was said
        // about the text before.
        private void WireStationBox(InputBox box, FlatButton set, Action send, Action forget)
        {
            set.Click += (s, e) => send();
            box.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && set.Enabled)
                {
                    send();
                }
            };
            box.Box.TextChanged += (s, e) =>
            {
                if (!stationFilling)
                {
                    forget();
                    UpdateSettingsStation();
                }
            };
        }

        private void SetTypedCallsign()
        {
            string call = RadioStatus.CleanCallsign(callBox.Text, out callProblem);
            if (call != null)
            {
                AskCallsign(call);
            }
            UpdateSettingsStation();
        }

        private void AskCallsign(string call)
        {
            RadioStatus radio = ConnectedRadio();
            callProblem = null;
            if (radio != null && radio.KnowsOwnIds && worker != null)
            {
                callAsked.Set(call);
                worker.Callsign(call);
            }
            UpdateSettingsStation();
        }

        private void OnCallsignFinished(string value, string result)
        {
            if (result == "ok")
            {
                callAsked.Answered(value);
            }
            else
            {
                callAsked.Refused(value);
                callProblem = WhyNotStation(result, "callsign");
            }
            UpdateSettingsStation();
        }

        private void SetTypedDmrId()
        {
            int id = RadioStatus.CleanDmrId(dmrIdBox.Text, out dmrIdProblem);
            if (id != 0)
            {
                AskDmrId(id);
            }
            UpdateSettingsStation();
        }

        private void AskDmrId(int id)
        {
            RadioStatus radio = ConnectedRadio();
            dmrIdProblem = null;
            if (radio != null && radio.KnowsOwnIds && worker != null)
            {
                dmrIdAsked.Set(id);
                worker.DmrId(id);
            }
            UpdateSettingsStation();
        }

        private void OnDmrIdFinished(string value, string result)
        {
            int id;
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id);
            if (result == "ok")
            {
                dmrIdAsked.Answered(id);
            }
            else
            {
                dmrIdAsked.Refused(id);
                dmrIdProblem = WhyNotStation(result, "DMR ID");
            }
            UpdateSettingsStation();
        }

        private static string WhyNotStation(string result, string what)
        {
            return (result == "write failed") ? "The radio could not write its " + what + ". Try again."
                                              : WhyNot(result, "The radio is not connected.", "The radio did not change the " + what + ": ");
        }

        // The ID registered to the callsign put in the box, for Set to send.
        // A callsign with several: the next of them at each press.
        private void LookUpDmrId()
        {
            string call = callBox.Text.Trim().ToUpperInvariant();
            List<int> ids = DmrIdsFor(call);
            if (ids == null || ids.Count == 0)
            {
                dmrIdProblem = (call.Length == 0) ? "Type the callsign first" : call + " is not in the names list";
            }
            else
            {
                int now;
                int.TryParse(dmrIdBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out now);
                dmrIdBox.Text = ids[(ids.IndexOf(now) + 1) % ids.Count].ToString(CultureInfo.InvariantCulture);
            }
            UpdateSettingsStation();
        }

        // Once a second, with the rest, and after each change.
        private void UpdateSettingsStation()
        {
            UpdateSettingsSsid();
            if (dmrIdOwner == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            bool can = radio != null && radio.KnowsOwnIds;
            string none = (radio == null) ? "Not connected" : "Needs newer firmware";

            // The callsign.
            string call = (radio == null) ? "" : radio.Call.ToUpperInvariant();
            if (radio == null)
            {
                callAsked.Clear();
                callProblem = null;
            }
            else
            {
                callAsked.From(call);
            }
            FollowRadio(callBox, ref callFollowed, call);
            Allow(callBox, can);
            Allow(callSet, can && !callAsked.Waiting && callBox.Text.Trim() != call);
            StationSays(callState, !can ? none : callAsked.Waiting ? "Writing to the radio…" : (callProblem ?? (call.Length == 0 ? "The radio has none" : "")),
                        can && !callAsked.Waiting && (callProblem != null || call.Length == 0));

            // The DMR ID. Older firmware says it on a DMR channel only.
            int id = (radio == null) ? 0 : (radio.DmrId != 0 || can) ? radio.DmrId : radio.MyDmrId;
            if (radio == null)
            {
                dmrIdAsked.Clear();
                dmrIdProblem = null;
            }
            else
            {
                dmrIdAsked.From(id);
            }
            string idText = (id == 0) ? "" : id.ToString(CultureInfo.InvariantCulture);
            FollowRadio(dmrIdBox, ref dmrIdFollowed, idText);
            Allow(dmrIdBox, can);
            Allow(dmrIdSet, can && !dmrIdAsked.Waiting && dmrIdBox.Text.Trim() != idText);
            Allow(dmrIdFind, can && settings.DmrLookUpNames && dmrIds != null && dmrIds.Count > 0);
            bool another = can && radio.MyDmrId != 0 && radio.MyDmrId != id && !dmrIdAsked.Waiting;
            StationSays(dmrIdState, !can ? none : dmrIdAsked.Waiting ? "Writing to the radio…"
                                  : dmrIdProblem ?? (id == 0 ? "The radio has none"
                                  : another ? "In use now: " + radio.MyDmrId.ToString(CultureInfo.InvariantCulture) + ", this channel's own" : ""),
                        can && !dmrIdAsked.Waiting && (dmrIdProblem != null || id == 0));

            // Who has the ID in the box, set or still being typed.
            string ignored;
            int typed = RadioStatus.CleanDmrId(dmrIdBox.Text, out ignored);
            DmrIdRecord known = (typed != 0) ? DmrFind(typed) : null;
            string owner = "";
            bool wrong = false;
            if (known != null)
            {
                string from = DmrNaming.From(known);
                owner = DmrNaming.Caller(known, null, typed) + ((from.Length > 0) ? ", " + from : "");
                string mine = RadioStatus.CleanCallsign(callBox.Text, out ignored) ?? call;
                wrong = mine.Length > 0 && !string.Equals(known.Callsign, mine, StringComparison.OrdinalIgnoreCase);
                owner += wrong ? " (not " + mine + ")" : "";
            }
            else if (typed != 0)
            {
                owner = !settings.DmrLookUpNames ? "Not looked up: names are off, under DMR below"
                      : (dmrIds == null || dmrIds.Count == 0) ? "Not known: no names list yet" : "Nobody in the names list";
            }
            StationSays(dmrIdOwner, owner, wrong);
        }

        // A box shows what the radio says until something else is typed in it,
        // and again once the radio says the same.
        private void FollowRadio(InputBox box, ref string followed, string said)
        {
            string text = box.Text.Trim();
            if (text != followed && text != said)
            {
                return;
            }
            followed = said;
            if (text != said)
            {
                stationFilling = true;
                box.Text = said;
                stationFilling = false;
            }
        }

        private static void Allow(Control c, bool can)
        {
            if (c.Enabled != can)
            {
                c.Enabled = can;
                c.Invalidate();
            }
        }

        private void StationSays(TextLabel label, string text, bool wrong)
        {
            label.ForeColor = wrong ? Theme.AmberInk : (label == dmrIdOwner) ? Theme.Text : Theme.TextSoft;
            if (label.Text != text)
            {
                label.Text = text;
                settingsTips.SetToolTip(label, (text.Length > 24) ? text : null);   // in case it is cut short
            }
        }
    }
}
