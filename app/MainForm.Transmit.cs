// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Transmitting, on the Settings page: the PTT latch and the time-out timer.
// Both live on the radio, in its settings (Connection.PttLatch and TimeOut),
// and what is shown is what the radio says (RadioStatus.PttLatch and
// TimeOutSeconds), not a setting of this program's.
//
// The latch: one press of the PTT starts a transmission and the next ends
// it, on the radio's own microphone and on the PTT key here alike
// (MainForm.Talk.cs). The time-out timer is what makes that safe: the radio
// ends every transmission at it, whoever started it and however, and it has
// no off. One to five minutes. Five is longer than the longest thing this
// program sends by itself (an SSTV picture in Scottie DX, 4 min 29 s), most
// repeaters cut a transmission off at three, and a mobile radio at full
// power is not built to send for much longer in one go.

using System;
using System.Globalization;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private TickLabel latchTick;
        private Segmented timeOutChoice;
        private TextLabel transmitState;
        private readonly Asked<bool> latchAsked = new Asked<bool>(windowClock);
        private readonly Asked<int> timeOutAsked = new Asked<int>(windowClock);
        private string transmitProblem;    // why the radio refused the last one asked; null when it did not

        private SettingGroup BuildTransmitGroup()
        {
            SettingGroup group = SettingsGroup("Transmitting");
            latchTick = new TickLabel { Text = "Latch the PTT: press once to talk, once more to stop", Font = Theme.Body, Enabled = false };
            latchTick.FitWidth();
            latchTick.CheckedChanged += (s, e) => AskLatch(latchTick.Checked);
            transmitState = Words.Line("", Theme.Body, Theme.TextSoft);

            timeOutChoice = new Segmented { Compact = true, AccessibleName = "Time-out timer", Enabled = false };
            var names = new string[Connection.TimeOutChoices.Length];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = TimeOutWord(Connection.TimeOutChoices[i]);
            }
            timeOutChoice.SetChoices(names, 0);
            timeOutChoice.Follow(-1);
            timeOutChoice.SelectedIndexChanged += (s, e) => AskTimeOut(timeOutChoice.SelectedIndex);
            settingsTips.SetToolTip(timeOutChoice, "The longest the radio transmits in one go.\nA channel's own time-out counts when it is shorter.");

            AddSettings(latchTick, transmitState, timeOutChoice);
            group.Lines.Add((x, y, width) =>
            {
                Middle(latchTick, x + SettingPad, y);
                int left = latchTick.Right + S(12);
                transmitState.SetBounds(left, y, Math.Max(0, x + width - SettingPad - left), SettingWords);
                return SettingHigh;
            });
            group.Lines.Add(NamedLine("Time-out", (x, y, right) => Middle(timeOutChoice, x, y)));
            group.Lines.Add(NoteLine("Kept on the radio, for its own microphone as well as the PTT key here. The time-out ends every transmission and " +
                                     "cannot be switched off, so that a PTT left on does not overheat the radio. A channel's own time-out counts when it " +
                                     "is shorter. Needs firmware " + Connection.FirmwareForTimeOut + "."));
            UpdateSettingsTransmit();
            return group;
        }

        // 180 seconds as "3 min".
        private static string TimeOutWord(int seconds)
        {
            return (seconds / 60).ToString(CultureInfo.InvariantCulture) + " min";
        }

        // Whether the PTT key here latches: the radio says its latch is on.
        private bool PttLatches()
        {
            RadioStatus radio = ConnectedRadio();
            return radio != null && radio.KnowsTimeOut && radio.PttLatch;
        }

        private void AskLatch(bool on)
        {
            RadioStatus radio = ConnectedRadio();
            transmitProblem = null;
            if (radio == null || !radio.KnowsTimeOut || worker == null)
            {
                UpdateSettingsTransmit();
                return;
            }
            latchAsked.Set(on);
            worker.PttLatch(on);
            UpdateSettingsTransmit();
        }

        private void AskTimeOut(int choice)
        {
            RadioStatus radio = ConnectedRadio();
            transmitProblem = null;
            if (radio == null || !radio.KnowsTimeOut || worker == null || choice < 0 || choice >= Connection.TimeOutChoices.Length)
            {
                UpdateSettingsTransmit();
                return;
            }
            timeOutAsked.Set(Connection.TimeOutChoices[choice]);
            worker.TimeOut(Connection.TimeOutChoices[choice]);
            UpdateSettingsTransmit();
        }

        private void OnTransmitSettingFinished(string what, string value, string result)
        {
            bool ok = result == "ok";
            if (what == Connection.SetLatch)
            {
                if (ok)
                {
                    latchAsked.Answered(value == "on");
                }
                else
                {
                    latchAsked.Refused(value == "on");
                }
            }
            else
            {
                int seconds;
                int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds);
                if (ok)
                {
                    timeOutAsked.Answered(seconds);
                }
                else
                {
                    timeOutAsked.Refused(seconds);
                }
            }
            if (!ok)
            {
                transmitProblem = WhyNot(result, "The radio is not connected.", "The radio did not change it: ");
            }
            UpdateSettingsTransmit();
        }

        // Once a second, with the rest, and after each change: the tick and
        // the time show what the radio says, or what was just asked of it.
        private void UpdateSettingsTransmit()
        {
            if (latchTick == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            bool can = radio != null && radio.KnowsTimeOut;
            string text;
            if (radio == null)
            {
                latchAsked.Clear();
                timeOutAsked.Clear();
                transmitProblem = null;
                text = "Not connected";
            }
            else if (!radio.KnowsTimeOut)
            {
                text = "Needs newer firmware";
            }
            else
            {
                bool latch = latchAsked.From(radio.PttLatch);
                if (latchTick.Checked != latch)
                {
                    latchTick.Checked = latch;
                }
                timeOutChoice.Follow(Array.IndexOf(Connection.TimeOutChoices, timeOutAsked.From(radio.TimeOutSeconds)));
                text = (latchAsked.Waiting || timeOutAsked.Waiting) ? "Writing to the radio…" : (transmitProblem ?? "");
            }
            if (!can)
            {
                if (latchTick.Checked)
                {
                    latchTick.Checked = false;
                }
                timeOutChoice.Follow(-1);
            }
            if (latchTick.Enabled != can)
            {
                latchTick.Enabled = can;
                latchTick.Invalidate();
                timeOutChoice.Enabled = can;
            }
            if (transmitState.Text != text)
            {
                transmitState.Text = text;
                settingsTips.SetToolTip(transmitState, (text.Length > 24) ? text : null);   // in case it is cut short
            }
        }
    }
}
