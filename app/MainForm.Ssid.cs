// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// This station's SSID, on the Settings page: the number after the callsign
// (KD7YCX-7), which says what kind of station it is. It lives on the radio,
// in the APRS settings its own menu edits (Radio Setup > APRS Settings), so
// the choice here is written there (Connection.Ssid) and shows what the
// radio says (RadioStatus.Ssid), not a setting of this program's.

using System;
using System.Globalization;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        // The usual meanings (Bob Bruninga WB4APR, aprs.org/aprs11/SSIDs.txt).
        // Nothing on the air checks them.
        private static readonly string[] SsidChoices =
        {
            "None: home station, fixed",
            "-1: additional station, digi, mobile",
            "-2: additional station, digi, mobile",
            "-3: additional station, digi, mobile",
            "-4: additional station, digi, mobile",
            "-5: phone, app, D-STAR",
            "-6: special activity, satellite, camping",
            "-7: handheld (HT)",
            "-8: boat, RV, second mobile",
            "-9: main mobile",
            "-10: IGate, Winlink, EchoLink",
            "-11: balloon, aircraft, spacecraft",
            "-12: one-way tracker, APRStt, DTMF",
            "-13: weather station",
            "-14: trucker, full-time driver",
            "-15: additional station, digi, mobile",
        };

        private ChoiceButton ssidChoice;
        private TextLabel ssidState;
        private readonly Asked<int> ssidAsked = new Asked<int>(windowClock);
        private string ssidProblem;    // why the radio refused the last one asked; null when it did not

        private SettingGroup BuildSsidGroup()
        {
            SettingGroup group = SettingsGroup("This station's SSID");
            ssidChoice = new ChoiceButton { AccessibleName = "SSID", Compact = true };
            ssidChoice.SetChoices(SsidChoices, 0);
            ssidChoice.Enabled = false;
            ssidChoice.SelectedIndexChanged += (s, e) => AskSsid(ssidChoice.SelectedIndex);
            ssidState = Words.Line("", Theme.Body, Theme.Text);
            AddSettings(ssidChoice, ssidState);
            group.Lines.Add(NamedLine("SSID", (x, y, right) => Middle(ssidChoice, x, y)));
            group.Lines.Add(NamedLine("Sends as", (x, y, right) => ssidState.SetBounds(x, y, Math.Max(0, right - x), SettingWords)));
            group.Lines.Add(NoteLine("Tells other stations what kind of station this is. Kept on the radio (Radio Setup > APRS Settings), " +
                                     "so its own beacons use it too. Changing it here needs firmware " + Connection.FirmwareForSsid + "."));
            UpdateSettingsSsid();
            return group;
        }

        private void AskSsid(int ssid)
        {
            RadioStatus radio = ConnectedRadio();
            ssidProblem = null;
            if (radio == null || !radio.KnowsSsid || worker == null)
            {
                UpdateSettingsSsid();
                return;
            }
            ssidAsked.Set(ssid);
            worker.Ssid(ssid);
            UpdateSettingsSsid();
        }

        private void OnSsidFinished(string value, string result)
        {
            int ssid;
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ssid);
            if (result == "ok")
            {
                ssidAsked.Answered(ssid);
            }
            else
            {
                ssidAsked.Refused(ssid);
                ssidProblem = (result == "write failed") ? "The radio could not write its APRS settings. Try again."
                                                         : WhyNot(result, "The radio is not connected.", "The radio did not change the SSID: ");
            }
            UpdateSettingsSsid();
        }

        // Once a second, with the rest, and after each change: the choice
        // shows what the radio says, or what was just asked of it.
        private void UpdateSettingsSsid()
        {
            if (ssidChoice == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            string text;
            bool can = radio != null && radio.HasCall && radio.KnowsSsid;
            if (radio == null || !radio.HasCall)
            {
                ssidAsked.Clear();
                ssidProblem = null;
                text = "Not connected: connect the radio to see or change it";
            }
            else
            {
                int shown = ssidAsked.From(radio.Ssid);
                if (shown >= 0 && shown < SsidChoices.Length && shown != ssidChoice.SelectedIndex)
                {
                    ssidChoice.Choose(shown);
                }
                string call = radio.Call.ToUpperInvariant() + ((shown == 0) ? "" : "-" + shown.ToString(CultureInfo.InvariantCulture));
                if (ssidAsked.Waiting)
                {
                    text = "Writing " + call + " to the radio…";
                }
                else if (ssidProblem != null)
                {
                    text = ssidProblem;
                }
                else if (!radio.KnowsSsid)
                {
                    text = call + " (change it on the radio: its firmware is too old for this)";
                }
                else
                {
                    text = call;
                }
            }
            if (ssidChoice.Enabled != can)
            {
                ssidChoice.Enabled = can;
            }
            if (ssidState.Text != text)
            {
                ssidState.Text = text;
                settingsTips.SetToolTip(ssidState, (text.Length > 40) ? text : null);   // in case it is cut short
            }
        }
    }
}
