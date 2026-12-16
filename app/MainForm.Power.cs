// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The radio's power, on the Settings page: whether the radio starts by
// itself when its DC supply is connected. The MD-9600's power key does not
// cut its power, it puts the radio to sleep, and a radio put to sleep stays
// asleep when the supply goes and comes back. With this ticked it starts
// instead. It lives on the radio, in its settings (Connection.DcOn), and the
// tick shows what the radio says (RadioStatus.DcOn), not a setting of this
// program's.

using System;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private TickLabel dcOnTick;
        private TextLabel dcOnState;
        private readonly Asked<bool> dcOnAsked = new Asked<bool>(windowClock);
        private string dcOnProblem;    // why the radio refused the last one asked; null when it did not

        private SettingGroup BuildPowerGroup()
        {
            SettingGroup group = SettingsGroup("Radio power");
            dcOnTick = new TickLabel { Text = "Turn the radio on when DC power is connected", Font = Theme.Body, Enabled = false };
            dcOnTick.FitWidth();
            dcOnTick.CheckedChanged += (s, e) => AskDcOn(dcOnTick.Checked);
            dcOnState = Words.Line("", Theme.Body, Theme.TextSoft);
            AddSettings(dcOnTick, dcOnState);
            group.Lines.Add((x, y, width) =>
            {
                Middle(dcOnTick, x + SettingPad, y);
                int left = dcOnTick.Right + S(12);
                dcOnState.SetBounds(left, y, Math.Max(0, x + width - SettingPad - left), SettingWords);
                return SettingHigh;
            });
            group.Lines.Add(NoteLine("Kept on the radio. Ticked, the radio starts by itself whenever its DC supply comes back, even if it was " +
                                     "switched off with its power key before the supply was cut. Needs firmware " + Connection.FirmwareForDcOn + "."));
            UpdateSettingsPower();
            return group;
        }

        private void AskDcOn(bool on)
        {
            RadioStatus radio = ConnectedRadio();
            dcOnProblem = null;
            if (radio == null || !radio.KnowsDcOn || worker == null)
            {
                UpdateSettingsPower();
                return;
            }
            dcOnAsked.Set(on);
            worker.DcOn(on);
            UpdateSettingsPower();
        }

        private void OnDcOnFinished(string value, string result)
        {
            bool on = value == "on";
            if (result == "ok")
            {
                dcOnAsked.Answered(on);
            }
            else
            {
                dcOnAsked.Refused(on);
                dcOnProblem = WhyNot(result, "The radio is not connected.", "The radio did not change it: ");
            }
            UpdateSettingsPower();
        }

        // Once a second, with the rest, and after each change: the tick shows
        // what the radio says, or what was just asked of it.
        private void UpdateSettingsPower()
        {
            if (dcOnTick == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            bool can = radio != null && radio.KnowsDcOn;
            string text;
            if (radio == null)
            {
                dcOnAsked.Clear();
                dcOnProblem = null;
                text = "Not connected";
            }
            else if (!radio.KnowsDcOn)
            {
                text = "Needs newer firmware";
            }
            else
            {
                bool shown = dcOnAsked.From(radio.DcOn);
                if (dcOnTick.Checked != shown)
                {
                    dcOnTick.Checked = shown;
                }
                text = dcOnAsked.Waiting ? "Writing to the radio…" : (dcOnProblem ?? "");
            }
            if (!can && dcOnTick.Checked)
            {
                dcOnTick.Checked = false;
            }
            if (dcOnTick.Enabled != can)
            {
                dcOnTick.Enabled = can;
                dcOnTick.Invalidate();
            }
            if (dcOnState.Text != text)
            {
                dcOnState.Text = text;
                settingsTips.SetToolTip(dcOnState, (text.Length > 24) ? text : null);   // in case it is cut short
            }
        }
    }
}
