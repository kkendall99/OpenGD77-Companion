// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Push to radio on the Settings page, beside Fetch now: the names list
// written into the radio (core/RadioNames.cs, core/ConnectionNames.cs), so
// that it names the DMR stations it hears by itself. The line under them, In
// the radio, says how far it is, and which list was pushed last; the key is
// Stop while it is written.

using System;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private FlatButton dmrPushKey;
        private TextLabel dmrPushState;
        private bool namesMaking;        // the list is being made ready for the radio
        private bool namesWriting;       // the link is writing it
        private int namesPercent, namesSecondsLeft = -1;
        private string namesSays;        // why the last push did not end well; null: it did, or there was none
        private bool namesFailed;

        private bool PushingNames { get { return namesMaking || namesWriting; } }

        private FlatButton BuildPushKey()
        {
            dmrPushState = Words.Line("", Theme.Body, Theme.Text);
            dmrPushKey = new FlatButton { Text = "Push to radio", Icon = Glyph.Radio, Height = StripKey, Compact = true };
            dmrPushKey.FitWidth();
            dmrPushKey.Click += (s, e) =>
            {
                if (PushingNames)
                {
                    StopNames();
                }
                else if (AskPushNames())
                {
                    PushNames();
                }
            };
            return dmrPushKey;
        }

        private bool AskPushNames()
        {
            return MessageBox.Show(this, "Write " + dmrIds.Count.ToString("#,0", CultureInfo.InvariantCulture) + " names into the radio?\n\n" +
                                         "It takes several minutes. The radio cannot be used meanwhile, and restarts when it is done.\n\n" +
                                         "They take the place of the DMR names in the radio now.",
                                   "Push to radio", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        // Null when it has begun; otherwise why it cannot.
        private string WhyNoPush()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            return PushingNames ? "It is being written now"
                 : dmrFetcher.Busy ? "The list is being fetched"
                 : (dmrIds.Count == 0) ? "There is no list yet"
                 : (s == null || s.State != LinkPhase.Connected || s.Radio == null) ? "The radio is not connected"
                 : (s.Meter != null && s.Meter.Transmitting) ? "The radio is transmitting"
                 : crossWanted ? "The crossband is running"
                 : null;
        }

        private string PushNames()
        {
            string why = WhyNoPush();
            if (why != null)
            {
                NamesOver(why + ".", true);
                return why;
            }
            namesMaking = true;
            namesSays = null;
            namesFailed = false;
            ShowDmrListState();
            ThreadPool.QueueUserWorkItem(o =>
            {
                string problem;
                RadioNames list = dmrIds.ForRadio(out problem);
                try
                {
                    BeginInvoke((Action)(() => NamesMade(list, problem)));
                }
                catch (InvalidOperationException)
                {
                    // The window has closed.
                }
            });
            return null;
        }

        private void NamesMade(RadioNames list, string problem)
        {
            if (!namesMaking || worker == null)
            {
                return; // stopped
            }
            namesMaking = false;
            if (list == null)
            {
                NamesOver("The list could not be read: " + problem, true);
                return;
            }
            namesWriting = true;
            namesPercent = 0;
            namesSecondsLeft = -1;
            worker.PushNames(list);
            ShowDmrListState();
        }

        private void StopNames()
        {
            if (namesMaking)
            {
                namesMaking = false;
                ShowDmrListState();
            }
            else if (namesWriting)
            {
                worker.StopNames();
            }
        }

        private void OnNamesFinished(string result, bool begun)
        {
            namesWriting = false;
            if (begun)
            {
                settings.DmrNamesPushed = (result == Connection.NamesOk)
                    ? dmrIds.Count.ToString("#,0", CultureInfo.InvariantCulture) + " names, pushed " + DateTime.Now.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "";
                SaveSettings();
            }
            if (result == Connection.NamesOk)
            {
                NamesOver(null, false);
            }
            else
            {
                NamesOver((result == Connection.NamesStopped) ? "No names: stopped. Push the list again."
                                                              : (begun ? "No names: " : "Not pushed: ") + result + ". Push it again.", true);
            }
        }

        private void NamesOver(string says, bool failed)
        {
            namesSays = says;
            namesFailed = failed;
            ShowDmrListState();
        }

        // With the lights, many times a second.
        private void ShowNames(LinkSnapshot s)
        {
            if (dmrPushKey == null)
            {
                return;
            }
            if (namesWriting && s != null && s.WritingNames && (s.NamesPercent != namesPercent || (s.NamesSecondsLeft + 59) / 60 != (namesSecondsLeft + 59) / 60))
            {
                namesPercent = s.NamesPercent;
                namesSecondsLeft = s.NamesSecondsLeft;
                ShowDmrListState();
            }
            bool can = PushingNames || WhyNoPush() == null;
            if (dmrPushKey.Enabled != can)
            {
                dmrPushKey.Enabled = can;
            }
        }

        // For the line In the radio.
        private string NamesPushText()
        {
            if (namesMaking)
            {
                return "Making the list ready...";
            }
            if (!namesWriting)
            {
                return namesSays ?? ((settings.DmrNamesPushed.Length > 0) ? settings.DmrNamesPushed : "No list pushed from this PC yet");
            }
            int minutes = (namesSecondsLeft + 59) / 60;
            return "Writing: " + namesPercent.ToString(CultureInfo.InvariantCulture) + "%" +
                   ((namesSecondsLeft < 0) ? "" : (minutes <= 1) ? ", less than a minute left"
                                                                 : ", about " + minutes.ToString(CultureInfo.InvariantCulture) + " minutes left");
        }

        private ApiResponse ApiDmrPush(ApiRequest r, ApiCall call)
        {
            string why = PushNames();
            if (why != null)
            {
                return ApiResponse.Error(409, why + ".");
            }
            AddDetail("API: the names list pushed to the radio.");
            return ApiOk(ApiDmrNamesState());
        }

        private ApiResponse ApiDmrPushStop(ApiRequest r, ApiCall call)
        {
            StopNames();
            return ApiOk(ApiDmrNamesState());
        }
    }
}
