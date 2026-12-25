// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Waterfall page: a band at a glance. The radio reads a range one
// frequency after another as fast as its receiver allows (core/Sweep.cs,
// link version 12), and each pass of the range draws a line (WaterfallView.cs):
// spikes over a scale in MHz, and the waterfall under it.
//
// The strip over it: Start (Stop while it scans); the range, picked from a
// list or typed in MHz; Wait, how long the radio stays on each frequency
// before it reads it; Keep listening; Hold peaks; Sensitivity, how strong a
// signal has to be for the bright colours; and how long a line takes, as
// timed.
//
// How fast: there is no rate to set. A line takes as long as its readings
// take, 12.5 kHz apart so that nothing between two of them is missed. Only
// Wait changes it: the shortest at which a steady signal still reads its
// full strength is the fastest this radio can go.
//
// While it scans its own band the radio hears nothing else, so:
//   - a key, the knob or the PTT at the radio ends the scan (the radio says
//     so, and the key here is let go);
//   - a packet going out (a beacon, a message, an acknowledgement) takes the
//     receiver back for as long as it needs: the scan then goes on by itself;
//   - leaving this page stops the scan.
// Keep listening asks for the receiver of the other band when the range is
// on the band the radio's channel is not: the radio then hears its channel
// as ever.
//
// A click on a signal stops the scan and puts the radio there: on the saved
// channel for that frequency when there is one, else on the VFO in FM. Back
// then returns the radio to where it was.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private sealed class WaterRange
        {
            public string Name;
            public long LoHz, HiHz;
            public bool Around;   // a MHz either side of where the radio is
            public bool Typed;    // as the two boxes say
        }

        private static readonly WaterRange[] WaterRanges =
        {
            new WaterRange { Name = "2 m band", LoHz = 144000000, HiHz = 148000000 },
            new WaterRange { Name = "70 cm band", LoHz = 420000000, HiHz = 450000000 },
            new WaterRange { Name = "70 cm repeaters", LoHz = 440000000, HiHz = 450000000 },
            new WaterRange { Name = "Marine and weather", LoHz = 156000000, HiHz = 162600000 },
            new WaterRange { Name = "GMRS and FRS", LoHz = 462500000, HiHz = 467750000 },
            new WaterRange { Name = "Around the radio", Around = true },
            new WaterRange { Name = "Typed", Typed = true },
        };

        private static readonly int[] WaterWaits = { 2, 3, 4, 5, 6, 8, 10, 15, 25 };
        private const long WaterAroundHz = 1000000;
        private const int WaterResumeMs = 1200;       // after a packet has gone out
        private const int WaterResumeTries = 25;
        private const int WaterNoteMs = 9000;         // a note that only says how things are

        private Panel waterPage, waterBar;
        private WaterfallView waterView;
        private FlatButton waterKey, waterBackKey;
        private ChoiceButton waterRange, waterWait;
        private InputBox waterFrom, waterTo;
        private TextLabel waterRangeLabel, waterToLabel, waterWaitLabel, waterReachLabel, waterLineLabel, waterLineText;
        private TickLabel waterListen, waterPeaks;
        private Slider waterReach;            // Sensitivity: to the right, fewer dB over the noise for red
        private ToolTip waterTips;
        private Timer waterTimer;
        private int waterRule = -1, waterRule2 = -1;
        private bool waterTwoRows;

        private SweepBoard waterBoard;
        private int waterId;
        private bool waterWanted;     // the key is down: a scan is wanted
        private bool waterAsking;     // the radio has been asked to start and has not answered
        private bool waterRunning;    // it said yes, and has not ended it since
        private long waterResumeAt;   // when to ask again after a packet; 0: not waiting
        private int waterResumes;
        private long waterNoteUntil;  // when the note at the foot goes; 0: it stays
        private List<RadioChannel> waterMarksOf;

        // A click on a signal, and Back.
        private RadioStatus waterBefore;      // where the radio was: Back goes there
        private bool waterAwaySeen;           // the radio has been seen somewhere else since
        private long waterTuneHz;             // the VFO was asked to go there; 0: not waiting
        private RadioChannel waterTuneChannel; // or the radio to that channel
        private int waterTuneZone;
        private bool waterGoingBack;

        private Panel BuildWaterfallPage()
        {
            waterPage = NewPage();
            waterPage.Padding = new Padding(S(10));
            var tips = waterTips = new ToolTip();

            waterBar = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            // As wide as the wider of its two faces: Stop with its lamp lit, Start with its arrow.
            waterKey = new FlatButton { Text = "Stop", Lit = true, Height = StripKey, Compact = true, AccessibleName = "Start or stop the scan" };
            int stopWide = waterKey.WidthFor();
            waterKey.Text = "Start";
            waterKey.Lit = false;
            waterKey.Icon = Glyph.Play;
            waterKey.Kind = ButtonKind.Primary;
            waterKey.Width = Math.Max(stopWide, waterKey.WidthFor());
            waterKey.Click += (s, e) =>
            {
                if (waterWanted)
                {
                    StopWater(null, Tone.None);
                }
                else
                {
                    StartWater(false);
                }
            };
            tips.SetToolTip(waterKey, "Scan the range, again and again, until Stop.\n" +
                                      "While it scans, the radio hears nothing else on that band.\n" +
                                      "Any key on the radio stops the scan.");

            waterRangeLabel = WaterLabel("Range");
            waterRange = new ChoiceButton { AccessibleName = "Range to scan", Compact = true, RuleAfter = WaterRanges.Length - 3 };
            waterRange.SetChoices(Array.ConvertAll(WaterRanges, r => r.Name), Math.Max(0, Math.Min(WaterRanges.Length - 1, settings.WaterRange)));
            waterRange.SelectedIndexChanged += (s, e) =>
            {
                settings.WaterRange = waterRange.SelectedIndex;
                SaveSettings();
                ShowWaterRange();
                WaterChanged();
            };
            waterFrom = new InputBox { Height = StripKey, Width = S(84), AccessibleName = "Range from, in MHz" };
            waterTo = new InputBox { Height = StripKey, Width = S(84), AccessibleName = "Range to, in MHz" };
            waterToLabel = WaterLabel("to");
            foreach (InputBox box in new[] { waterFrom, waterTo })
            {
                box.Box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        TakeWaterTyped(true);
                    }
                };
                box.Box.LostFocus += (s, e) => TakeWaterTyped(false);
            }
            tips.SetToolTip(waterRange, "The part of the band to scan. Typed: the two frequencies in the boxes.\nAround the radio: 1 MHz either side of where the radio is.");
            tips.SetToolTip(waterFrom, "Where the range starts, in MHz. Enter: use it.");
            tips.SetToolTip(waterTo, "Where the range ends, in MHz. Enter: use it.");

            waterWaitLabel = WaterLabel("Wait");
            waterWait = new ChoiceButton { AccessibleName = "Wait on each frequency", Compact = true };
            int waitAt = Array.IndexOf(WaterWaits, settings.WaterWaitMs);
            waterWait.SetChoices(Array.ConvertAll(WaterWaits, w => w.ToString(CultureInfo.InvariantCulture) + " ms"),
                                 (waitAt >= 0) ? waitAt : Array.IndexOf(WaterWaits, Settings.WaterWaitDefault));
            waterWait.SelectedIndexChanged += (s, e) =>
            {
                settings.WaterWaitMs = WaterWaits[Math.Max(0, waterWait.SelectedIndex)];
                SaveSettings();
                WaterChanged();
            };
            string waitTip = "How long the radio stays on each frequency before it reads the signal.\n" +
                             "Shorter is faster. Too short, and signals read weaker than they are:\n" +
                             "with a steady signal on the band, go shorter until its spike shrinks, then one back.";
            tips.SetToolTip(waterWaitLabel, waitTip);
            tips.SetToolTip(waterWait, waitTip);

            waterListen = new TickLabel { Text = "Keep listening", Checked = settings.WaterListen };
            waterListen.FitWidth();
            waterListen.CheckedChanged += (s, e) =>
            {
                settings.WaterListen = waterListen.Checked;
                SaveSettings();
                WaterChanged();
            };
            tips.SetToolTip(waterListen, "The radio has a receiver for each band. With this on, a range on the band\n" +
                                         "the radio's channel is not on is scanned by the other receiver,\n" +
                                         "and the radio goes on hearing its channel.");
            waterPeaks = new TickLabel { Text = "Hold peaks", Checked = settings.WaterPeaks };
            waterPeaks.FitWidth();
            waterPeaks.CheckedChanged += (s, e) =>
            {
                settings.WaterPeaks = waterPeaks.Checked;
                SaveSettings();
                waterView.ShowPeaks = waterPeaks.Checked;
                if (waterPeaks.Checked && waterBoard != null)
                {
                    waterBoard.ClearPeaks();   // from now
                }
                waterView.Invalidate();
            };
            tips.SetToolTip(waterPeaks, "A mark stays over each frequency where its strongest signal was.\nTurn it off and on to start the marks afresh.");

            // To the right is more sensitive: fewer dB over the noise for red.
            waterReachLabel = WaterLabel("Sensitivity");
            waterReach = new Slider { AccessibleName = "Sensitivity of the waterfall's colours" };
            waterReach.SetRange(0, Settings.WaterReachMost - Settings.WaterReachLeast);
            waterReach.Follow(Settings.WaterReachMost - settings.WaterReachDb);
            waterReach.ValueChanged += (s, e) =>
            {
                settings.WaterReachDb = Settings.WaterReachMost - waterReach.Value;
                SaveSettings();
                ShowWaterReach();
            };

            waterBackKey = new FlatButton { Text = "Back", Icon = Glyph.Back, Height = StripKey, Compact = true, Visible = false, AccessibleName = "Put the radio back where it was" };
            waterBackKey.FitWidth();
            waterBackKey.Click += (s, e) => WaterBack();
            waterLineLabel = WaterLabel("Each line");
            waterLineText = Words.Line("", Theme.Small, Theme.TextSoft);
            waterLineText.Width = Theme.Measure("about 00.0 s", Theme.Small).Width + S(6);
            string lineTip = "How long one pass of the range takes, as timed.\nIt is the number of readings, 12.5 kHz apart, times Wait.";
            tips.SetToolTip(waterLineLabel, lineTip);
            tips.SetToolTip(waterLineText, lineTip);

            waterBar.Resize += (s, e) => PlaceWaterBar();
            waterBar.Paint += (s, e) =>
            {
                foreach (int rule in new[] { waterRule, waterRule2 })
                {
                    if (rule >= 0)
                    {
                        Theme.Fill(e.Graphics, Theme.LineStrong, new Rectangle(rule, (StripHigh - StripKey) / 2, Theme.EdgeWidth, StripKey));
                    }
                }
                if (waterTwoRows)
                {
                    Theme.Hairline(e.Graphics, Theme.Line, 0, StripHigh, waterBar.Width);
                }
                Theme.Hairline(e.Graphics, Theme.LineStrong, 0, waterBar.Height - Theme.EdgeWidth, waterBar.Width);
            };
            foreach (Control c in new Control[] { waterKey, waterRangeLabel, waterRange, waterFrom, waterToLabel, waterTo, waterWaitLabel, waterWait,
                                                  waterListen, waterPeaks, waterReachLabel, waterReach, waterBackKey, waterLineLabel, waterLineText })
            {
                waterBar.Controls.Add(c);
            }
            TabOrder(waterKey, waterFrom, waterTo, waterListen, waterPeaks, waterReach, waterBackKey);

            Card card = FillCard();
            waterView = new WaterfallView { Dock = DockStyle.Fill, ShowPeaks = settings.WaterPeaks };
            waterView.Picked += OnWaterPicked;
            ShowWaterReach();
            card.Controls.Add(waterView);
            card.Controls.Add(waterBar);
            waterPage.Controls.Add(card);
            pageFocus[waterPage] = waterKey;

            waterTimer = new Timer { Interval = 200 };
            waterTimer.Tick += (s, e) => WaterTick();
            ShowWaterRange();
            WaterTick();
            return waterPage;
        }

        private TextLabel WaterLabel(string text)
        {
            TextLabel label = Words.Line(text, Theme.SmallBold, Theme.Text);
            label.Width = Theme.Measure(text, Theme.SmallBold).Width + S(4);
            return label;
        }

        // The picture in the colours the slider says, and the slider's tip in figures.
        private void ShowWaterReach()
        {
            waterView.ReachDb = settings.WaterReachDb;
            string tip = "How strong a signal has to be for the bright colours.\n" +
                         "To the right, weaker signals show brighter. Only the picture changes, not what the radio hears.\n" +
                         "Now: red is " + settings.WaterReachDb.ToString(CultureInfo.InvariantCulture) + " dB over the band's noise.";
            waterTips.SetToolTip(waterReachLabel, tip);
            waterTips.SetToolTip(waterReach, tip);
        }

        private void PlaceWaterBar()
        {
            if (waterBar == null || waterLineText == null)
            {
                return;   // not all built yet
            }
            int pad = StripPad, high = StripKey, gap = S(14), track = S(110);
            int range = waterRangeLabel.Width + S(8) + waterRange.Width + S(6) + waterFrom.Width + S(6) + waterToLabel.Width + S(6) + waterTo.Width;
            int rest = waterWaitLabel.Width + S(8) + waterWait.Width + gap + waterListen.Width + gap + waterPeaks.Width + gap + waterReachLabel.Width + S(6) + track;
            int line = waterLineLabel.Width + S(6) + waterLineText.Width;
            int back = waterBackKey.Visible ? waterBackKey.Width + gap : 0;
            bool twoRows = pad + waterKey.Width + gap * 2 + range + gap * 2 + rest + gap + back + line + pad > waterBar.Width;
            int want = StripHigh * (twoRows ? 2 : 1) + Theme.EdgeWidth;
            waterTwoRows = twoRows;
            if (waterBar.Height != want)
            {
                waterBar.Height = want;   // placed again by the Resize this raises
                return;
            }
            int y = (StripHigh - high) / 2;
            waterKey.Location = new Point(pad, y);
            waterRule = waterKey.Right + gap;
            int x = waterRule + gap;
            waterRangeLabel.SetBounds(x, y, waterRangeLabel.Width, high);
            waterRange.Location = new Point(waterRangeLabel.Right + S(8), y);
            waterFrom.SetBounds(waterRange.Right + S(6), y, waterFrom.Width, high);
            waterToLabel.SetBounds(waterFrom.Right + S(6), y, waterToLabel.Width, high);
            waterTo.SetBounds(waterToLabel.Right + S(6), y, waterTo.Width, high);
            int restY = y;
            if (twoRows)
            {
                waterRule2 = -1;
                x = pad;
                restY = StripHigh + y;
            }
            else
            {
                waterRule2 = waterTo.Right + gap;
                x = waterRule2 + gap;
            }
            waterWaitLabel.SetBounds(x, restY, waterWaitLabel.Width, high);
            waterWait.Location = new Point(waterWaitLabel.Right + S(8), restY);
            waterListen.SetBounds(waterWait.Right + gap, restY, waterListen.Width, high);
            waterPeaks.SetBounds(waterListen.Right + gap, restY, waterPeaks.Width, high);
            waterReachLabel.SetBounds(waterPeaks.Right + gap, restY, waterReachLabel.Width, high);
            waterReach.SetBounds(waterReachLabel.Right + S(6), restY - y + Theme.EdgeWidth, track, StripHigh - Theme.EdgeWidth);   // as high as its row, under the line over it
            // At the right end: how long a line takes; before it, Back.
            int lineY = twoRows ? restY : y;
            waterLineText.SetBounds(waterBar.Width - pad - waterLineText.Width, lineY, waterLineText.Width, high);
            waterLineLabel.SetBounds(waterLineText.Left - S(6) - waterLineLabel.Width, lineY, waterLineLabel.Width, high);
            bool lineFits = waterLineLabel.Left >= waterReach.Right + gap;
            waterLineLabel.Visible = waterLineText.Visible = lineFits;
            int backRight = twoRows ? waterBar.Width - pad : (lineFits ? waterLineLabel.Left - gap : waterBar.Width - pad);
            waterBackKey.Location = new Point(backRight - waterBackKey.Width, y);
            waterBar.Invalidate();
        }

        // ------------------------------------------------------------------
        // The range

        // The boxes show the range picked; only Typed leaves them as they are.
        private void ShowWaterRange()
        {
            WaterRange r = WaterRanges[Math.Max(0, Math.Min(WaterRanges.Length - 1, waterRange.SelectedIndex))];
            long lo = r.LoHz, hi = r.HiHz;
            if (r.Typed)
            {
                lo = settings.WaterFromHz;
                hi = settings.WaterToHz;
            }
            else if (r.Around)
            {
                RadioStatus radio = ConnectedRadio();
                if (radio == null || !WaterAround(radio.FrequencyHz, out lo, out hi))
                {
                    waterFrom.Text = waterTo.Text = "";
                    return;
                }
            }
            waterFrom.Text = RadioSettings.FrequencyText(lo);
            waterTo.Text = RadioSettings.FrequencyText(hi);
        }

        // A MHz either side of a frequency, kept inside the band it is on.
        private static bool WaterAround(long hz, out long lo, out long hi)
        {
            lo = hi = 0;
            bool vhf = SweepPlan.IsVhf(hz);
            if (!vhf && !SweepPlan.IsUhf(hz))
            {
                return false;
            }
            lo = Math.Max(vhf ? SweepPlan.VhfLoHz : SweepPlan.UhfLoHz, hz - WaterAroundHz);
            hi = Math.Min(vhf ? SweepPlan.VhfHiHz : SweepPlan.UhfHiHz, hz + WaterAroundHz);
            return true;
        }

        // Something was typed in a box: the range is now Typed. asked: Enter was pressed.
        private void TakeWaterTyped(bool asked)
        {
            long lo, hi;
            bool good = RadioSettings.TryParseFrequency(waterFrom.Text, out lo) & RadioSettings.TryParseFrequency(waterTo.Text, out hi);
            WaterRange shown = WaterRanges[waterRange.SelectedIndex];
            long shownLo = shown.LoHz, shownHi = shown.HiHz;
            if (shown.Typed)
            {
                shownLo = settings.WaterFromHz;
                shownHi = settings.WaterToHz;
            }
            else if (shown.Around)
            {
                RadioStatus radio = ConnectedRadio();
                if (radio == null || !WaterAround(radio.FrequencyHz, out shownLo, out shownHi))
                {
                    shownLo = shownHi = -1;
                }
            }
            if (good && lo == shownLo && hi == shownHi)
            {
                return;   // as it was
            }
            if (!good)
            {
                if (asked)
                {
                    SayWater("Type both ends of the range in MHz, like 144 and 148.", Tone.Amber, false);
                }
                return;
            }
            settings.WaterFromHz = lo;
            settings.WaterToHz = hi;
            settings.WaterRange = WaterRanges.Length - 1;
            waterRange.Choose(settings.WaterRange);
            SaveSettings();
            WaterChanged();
        }

        // The range to ask the radio for, its ends on the 12.5 kHz the
        // readings step by. False, with why, when it cannot be scanned.
        private bool WaterRangeNow(RadioStatus radio, out long lo, out long hi, out string problem)
        {
            WaterRange r = WaterRanges[Math.Max(0, Math.Min(WaterRanges.Length - 1, waterRange.SelectedIndex))];
            lo = r.LoHz;
            hi = r.HiHz;
            problem = null;
            if (r.Typed)
            {
                if (!RadioSettings.TryParseFrequency(waterFrom.Text, out lo) || !RadioSettings.TryParseFrequency(waterTo.Text, out hi))
                {
                    problem = "Type both ends of the range in MHz, like 144 and 148, then press Start.";
                    return false;
                }
                if (hi < lo)
                {
                    long swap = lo;
                    lo = hi;
                    hi = swap;
                }
            }
            else if (r.Around && !WaterAround(radio.FrequencyHz, out lo, out hi))
            {
                problem = "The radio is on a frequency it cannot scan around.";
                return false;
            }
            lo -= lo % SweepPlan.StepHz;
            hi += (SweepPlan.StepHz - hi % SweepPlan.StepHz) % SweepPlan.StepHz;
            problem = SweepPlan.Problem(lo, hi);
            return problem == null;
        }

        // ------------------------------------------------------------------
        // Start and Stop

        private void StartWater(bool again)
        {
            LinkSnapshot now = Fresh();
            if (now == null || worker == null)
            {
                StopWater("The radio is not connected.", Tone.Amber);
                return;
            }
            if (!now.Radio.KnowsSweep)
            {
                StopWater("The waterfall needs newer firmware on the radio: " + Connection.FirmwareForSweep + ".", Tone.Amber);
                return;
            }
            long lo, hi;
            string problem;
            if (!WaterRangeNow(now.Radio, out lo, out hi, out problem))
            {
                StopWater(problem, Tone.Amber);
                return;
            }
            waterId = waterId % 255 + 1;
            var plan = new SweepPlan { Id = waterId, LoHz = lo, HiHz = hi, WaitMs = WaterWaits[Math.Max(0, waterWait.SelectedIndex)] };
            plan.Listen = settings.WaterListen && plan.LeavesFree(now.Radio.FrequencyHz);
            if (waterBoard == null || !waterBoard.Resume(plan))
            {
                waterBoard = new SweepBoard(plan);
                waterView.Board = waterBoard;
            }
            if (!again)
            {
                waterResumes = 0;
                AddDetail("Asking the radio to scan " + RadioSettings.FrequencyText(lo) + " to " + RadioSettings.FrequencyText(hi) + " MHz for the waterfall: " +
                          plan.Looks.ToString(CultureInfo.InvariantCulture) + " readings a line, " + plan.WaitMs.ToString(CultureInfo.InvariantCulture) + " ms each" +
                          (plan.Listen ? ", with the receiver of the other band." : "."));
                SayWater(null, Tone.None, false);
            }
            waterWanted = true;
            waterAsking = true;
            waterRunning = false;
            waterResumeAt = 0;
            worker.Sweep(plan);
            ShowWaterKey();
        }

        // The key let go and the radio told. why: for the foot of the picture; null for nothing.
        private void StopWater(string why, Tone tone)
        {
            bool was = waterWanted || waterAsking || waterRunning;
            waterWanted = waterAsking = waterRunning = false;
            waterResumeAt = 0;
            if (was && worker != null)
            {
                worker.SweepStop();
            }
            SayWater(why, tone, false);
            ShowWaterKey();
        }

        // The range, the wait or Keep listening has changed: a scan that is
        // going goes on with it.
        private void WaterChanged()
        {
            if (waterWanted)
            {
                StartWater(false);
            }
        }

        private void ShowWaterKey()
        {
            bool on = waterWanted;
            string text = on ? "Stop" : "Start";
            if (waterKey.Text != text)
            {
                waterKey.Text = text;
                waterKey.Icon = on ? Glyph.None : Glyph.Play;
                waterKey.Kind = on ? ButtonKind.Secondary : ButtonKind.Primary;
                waterKey.Lit = on;
                waterKey.Invalidate();
            }
            waterView.Scanning = waterRunning;
        }

        private void SayWater(string text, Tone tone, bool passing)
        {
            ApiHears(text);
            waterView.Say(text, tone);
            waterNoteUntil = (passing && text != null) ? Clock.Now + WaterNoteMs : 0;
        }

        private void OnSweepFinished(string what, string result)
        {
            if (what != Connection.SweepStartWord || !waterAsking)
            {
                return;   // a stop, or a start that Stop has overtaken
            }
            waterAsking = false;
            if (!waterWanted)
            {
                return;
            }
            if (result == "ok")
            {
                waterRunning = true;
                ShowWaterKey();
                if (waterResumes == 0)
                {
                    LinkSnapshot now = Fresh();
                    bool free = waterBoard != null && waterBoard.Plan.Listen;
                    SayWater(free ? "The radio's other receiver is scanning: it goes on hearing " + ((now != null) ? now.Radio.WhereText : "its channel") + "."
                                  : "The radio hears nothing else while it scans. Any key on the radio stops it.", Tone.Grey, true);
                }
                else
                {
                    SayWater(null, Tone.None, false);
                }
                waterResumes = 0;
                return;
            }
            // After a packet the radio may still be at it: asked again shortly.
            if (waterResumes > 0 && waterResumes < WaterResumeTries && (result == "sending" || result == "transmitting"))
            {
                waterResumeAt = Clock.Now + WaterResumeMs;
                return;
            }
            waterWanted = false;
            ShowWaterKey();
            switch (result)
            {
                case "menu open":
                    SayWater("The radio has a menu open. Press Back on the radio until it shows the channel, then press Start.", Tone.Amber, false);
                    break;
                case "transmitting":
                    SayWater("The radio is transmitting. Press Start when it has finished.", Tone.Amber, false);
                    break;
                case "sending":
                    SayWater("The radio is sending a packet. Press Start in a moment.", Tone.Amber, false);
                    break;
                case "out of band":
                    SayWater("The radio receives 127 to 178 MHz and 380 to 564 MHz. A range has to be inside one of the two.", Tone.Amber, false);
                    break;
                case "too wide":
                    SayWater("That range is too wide to scan.", Tone.Amber, false);
                    break;
                case "link lost":
                    SayWater("The radio is not connected.", Tone.Amber, false);
                    break;
                case "no answer from the radio":
                    SayWater("The radio did not answer. Check the cable, then press Start.", Tone.Amber, false);
                    break;
                default:
                    SayWater(RadioSaidNo(result), Tone.Amber, false);
                    break;
            }
        }

        // The radio has ended the scan by itself.
        private void OnSweepEnded(string why)
        {
            if (!waterWanted)
            {
                return;
            }
            waterRunning = false;
            waterAsking = false;
            if (why == "packet")
            {
                // It needed its receiver for a packet: the scan goes on after it.
                waterResumes = 1;
                waterResumeAt = Clock.Now + WaterResumeMs;
                ShowWaterKey();
                SayWater("A packet is going out. The scan goes on after it.", Tone.Grey, false);
                return;
            }
            waterWanted = false;
            waterResumeAt = 0;
            ShowWaterKey();
            switch (why)
            {
                case "key":
                    SayWater("A key was pressed on the radio, so it stopped scanning. Press Start to scan again.", Tone.Amber, false);
                    break;
                case "tx":
                    SayWater("The radio transmitted, so it stopped scanning. Press Start to scan again.", Tone.Amber, false);
                    break;
                case "moved":
                    SayWater("The radio went to another channel, so it stopped scanning. Press Start to scan again.", Tone.Amber, false);
                    break;
                case "scanning":
                    SayWater("The radio began a scan of its own, so this one stopped.", Tone.Amber, false);
                    break;
                case "decoding":
                    SayWater("Decode Channel took the receiver, so it stopped scanning. Press Start to scan again.", Tone.Amber, false);
                    break;
                default:
                    SayWater("The radio stopped scanning: " + why + ".", Tone.Amber, false);
                    break;
            }
        }

        private void OnSweepReceived(SweepFrame frame, long when)
        {
            if (waterBoard != null && waterBoard.Add(frame, when) && currentPage == waterPage)
            {
                waterView.Changed();
            }
        }

        // Five times a second while the page shows or a scan is wanted.
        private void WaterTick()
        {
            if (waterView == null)
            {
                return;
            }
            LinkSnapshot now = Fresh();
            long clock = Clock.Now;
            if (now == null && (waterWanted || waterAsking || waterRunning))
            {
                waterWanted = waterAsking = waterRunning = false;
                waterResumeAt = 0;
                ShowWaterKey();
                SayWater("The radio is not connected: the scan has stopped.", Tone.Amber, false);
            }
            if (now == null)
            {
                ForgetWaterBack();
            }
            if (waterWanted && !waterAsking && !waterRunning && waterResumeAt != 0 && clock >= waterResumeAt)
            {
                waterResumes++;
                StartWater(true);
            }
            if (waterNoteUntil != 0 && clock >= waterNoteUntil)
            {
                SayWater(null, Tone.None, false);
            }

            // What the middle of an empty picture says.
            string hint, more;
            if (now == null)
            {
                hint = "The radio is not connected";
                more = "The waterfall starts when the radio is found: see the line at the top.";
            }
            else if (!now.Radio.KnowsSweep)
            {
                hint = "The waterfall needs newer firmware on the radio";
                more = Connection.FirmwareForSweep + ". The radio's own firmware version is on the Details page.";
            }
            else
            {
                hint = "Pick a range and press Start";
                more = "The radio reads the range one frequency after another, as fast as it can,\nand every pass draws a line. Click a signal to listen to it.";
            }
            if (waterView.Hint != hint || waterView.HintMore != more)
            {
                waterView.Hint = hint;
                waterView.HintMore = more;
                waterView.Invalidate();
            }

            // Around the radio follows the radio while nothing is being typed.
            if (now != null && WaterRanges[waterRange.SelectedIndex].Around && !waterFrom.Box.Focused && !waterTo.Box.Focused && !waterWanted)
            {
                long lo, hi;
                if (WaterAround(now.Radio.FrequencyHz, out lo, out hi) && waterFrom.Text != RadioSettings.FrequencyText(lo))
                {
                    ShowWaterRange();
                }
            }

            // How long a line takes: as timed, or until one has been, as planned.
            string line = "";
            if (waterBoard != null)
            {
                line = (waterBoard.LineMs > 0) ? WaterSeconds(waterBoard.LineMs) : "about " + WaterSeconds(waterBoard.Plan.LineMsPlanned);
            }
            if (waterLineText.Text != line)
            {
                waterLineText.Text = line;
            }
            if (waterLineLabel.ForeColor != ((line.Length > 0) ? Theme.Text : Theme.Legend))
            {
                waterLineLabel.ForeColor = (line.Length > 0) ? Theme.Text : Theme.Legend;   // no legend over nothing
                waterLineLabel.Invalidate();
            }

            // The saved channels, for the ticks on the scale and the pointer.
            List<RadioChannel> all = null;
            int allZone = AllChannelsZone();
            if (allZone != int.MinValue)
            {
                channelsOf.TryGetValue(allZone, out all);
            }
            if (all != waterMarksOf)
            {
                waterMarksOf = all;
                var marks = new List<WaterMark>();
                if (all != null)
                {
                    foreach (RadioChannel c in all)
                    {
                        marks.Add(new WaterMark { Hz = c.RxHz, Name = c.Name });
                    }
                }
                waterView.Marks = marks;
                waterView.Invalidate();
            }

            // Back: while there is somewhere to go back to.
            RadioStatus was = waterBefore;
            if (was != null && now != null && waterTuneHz == 0 && waterTuneChannel == null && !waterGoingBack)
            {
                bool there = now.Radio.IsVfo == was.IsVfo && now.Radio.FrequencyHz == was.FrequencyHz && now.Radio.Zone == was.Zone && now.Radio.Channel == was.Channel;
                if (!there)
                {
                    waterAwaySeen = true;
                }
                else if (waterAwaySeen)
                {
                    ForgetWaterBack();   // it has been put back by hand
                }
            }
            bool back = waterBefore != null;
            if (waterBackKey.Visible != back)
            {
                waterBackKey.Visible = back;
                if (back)
                {
                    waterTips.SetToolTip(waterBackKey, "Put the radio back where it was before you clicked a signal: " +
                                                       (waterBefore.IsVfo ? waterBefore.FrequencyText + ", on its VFO" : waterBefore.WhereText));
                }
                PlaceWaterBar();
            }
            waterBackKey.Enabled = back && !waterWanted && !waterGoingBack;

            if (currentPage == waterPage && waterBoard != null)
            {
                waterView.Invalidate();   // how long ago each line was
            }
            waterTimer.Enabled = currentPage == waterPage || waterWanted;
        }

        // "0.8 s", "12 s", "1 min 20 s".
        private static string WaterSeconds(int ms)
        {
            if (ms < 9950)
            {
                return (ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";
            }
            int s = (ms + 500) / 1000;
            return (s < 60) ? s.ToString(CultureInfo.InvariantCulture) + " s"
                 : (s / 60).ToString(CultureInfo.InvariantCulture) + " min " + (s % 60).ToString(CultureInfo.InvariantCulture) + " s";
        }

        // The page has been opened, or another one has.
        private void WaterShown(bool shown)
        {
            if (waterTimer == null)
            {
                return;
            }
            if (shown)
            {
                EnsureChannels();   // their names, for the scale
                waterTimer.Enabled = true;
                WaterTick();
            }
            else if (waterWanted)
            {
                // Nobody is looking, and on its own band the radio is deaf while it scans.
                StopWater("The scan stopped when you left this page. Press Start to scan again.", Tone.Grey);
                AddDetail("The band scan was stopped: another page was opened.");
            }
        }

        // ------------------------------------------------------------------
        // A click on a signal, and Back

        private void OnWaterPicked(long hz)
        {
            LinkSnapshot now = Fresh();
            if (now == null || worker == null)
            {
                SayWater("The radio is not connected.", Tone.Amber, false);
                return;
            }
            if (!now.Radio.KnowsSettings)
            {
                SayWater("Tuning the radio from this program needs newer firmware on the radio: " + Connection.FirmwareForRepeater + ".", Tone.Amber, false);
                return;
            }
            if (waterTuneHz != 0 || waterTuneChannel != null || waterGoingBack)
            {
                return;   // the radio has not answered the last one
            }
            // The saved channel on that frequency, in the zone the radio is on
            // when that zone has it, else in All Channels.
            RadioChannel saved = null;
            int zone = AllChannelsZone();
            List<RadioChannel> all, here;
            if (zone != int.MinValue && channelsOf.TryGetValue(zone, out all))
            {
                foreach (RadioChannel c in all)
                {
                    long off = Math.Abs(c.RxHz - hz);
                    if (off <= SweepPlan.StepHz / 2 && (saved == null || off < Math.Abs(saved.RxHz - hz)))
                    {
                        saved = c;
                    }
                }
                if (saved != null && !now.Radio.IsVfo && channelsOf.TryGetValue(now.Radio.Zone, out here) && here.Exists(x => x.Number == saved.Number))
                {
                    zone = now.Radio.Zone;
                }
            }
            if (waterBefore == null)
            {
                waterBefore = now.Radio;   // where Back goes
                waterAwaySeen = false;
            }
            StopWater(null, Tone.None);
            if (saved != null)
            {
                waterTuneChannel = saved;
                waterTuneZone = zone;
                AddDetail("Waterfall: asking the radio to switch to its channel " + saved.Name + " (zone " + zone.ToString(CultureInfo.InvariantCulture) +
                          ", channel " + saved.Number.ToString(CultureInfo.InvariantCulture) + ").");
                SayWater("Switching the radio to " + saved.Name + "...", Tone.Grey, false);
                worker.Select(zone, saved.Number);
            }
            else
            {
                waterTuneHz = hz;
                AddDetail("Waterfall: asking the radio to tune its VFO to " + RadioSettings.FrequencyText(hz) + " MHz, FM.");
                SayWater("Tuning the radio to " + RadioSettings.FrequencyText(hz) + " MHz...", Tone.Grey, false);
                worker.Tune(hz, RadioSettings.Modes[0], 0);
            }
        }

        private void WaterBack()
        {
            RadioStatus was = waterBefore;
            if (was == null || waterGoingBack || waterTuneHz != 0 || waterTuneChannel != null)
            {
                return;
            }
            if (Fresh() == null || worker == null)
            {
                SayWater("The radio is not connected.", Tone.Amber, false);
                return;
            }
            waterGoingBack = true;
            if (was.IsVfo)
            {
                SayWater("Taking the radio back to " + was.FrequencyText + "...", Tone.Grey, false);
                worker.TuneBack(was);
            }
            else
            {
                SayWater("Taking the radio back to " + was.WhereText + "...", Tone.Grey, false);
                worker.Select(was.Zone, was.Channel);
            }
        }

        private void ForgetWaterBack()
        {
            waterBefore = null;
            waterAwaySeen = false;
            waterGoingBack = false;
            waterTuneHz = 0;
            waterTuneChannel = null;
        }

        // The radio's answer to a change of channel this page asked for. True when it was.
        private bool WaterSelectFinished(int zone, int channel, string result)
        {
            RadioStatus was = waterBefore;
            if (waterGoingBack && was != null && !was.IsVfo && zone == was.Zone && channel == was.Channel)
            {
                WaterBackDone(was, result);
                return true;
            }
            RadioChannel c = waterTuneChannel;
            if (c == null || zone != waterTuneZone || channel != c.Number)
            {
                return false;
            }
            waterTuneChannel = null;
            AddDetail("Waterfall: switch to " + c.Name + ": " + result + ".");
            if (result == "ok")
            {
                SayWater("The radio is on its channel " + c.Name + ", " + RadioSettings.FrequencyText(c.RxHz) + " MHz. Back returns it to where it was.", Tone.Green, false);
            }
            else
            {
                if (!waterAwaySeen)
                {
                    waterBefore = null;   // it never left
                }
                SayWater(WhyNot(result, "The radio is not connected, so it could not be switched.", "The radio did not switch: "), Tone.Amber, false);
            }
            return true;
        }

        // The same for a tune of the VFO.
        private bool WaterTuneFinished(long hz, bool ok, string result)
        {
            RadioStatus was = waterBefore;
            if (waterGoingBack && was != null && was.IsVfo && hz == was.FrequencyHz)
            {
                WaterBackDone(was, result);
                return true;
            }
            if (waterTuneHz == 0 || hz != waterTuneHz)
            {
                return false;
            }
            waterTuneHz = 0;
            AddDetail("Waterfall: tune to " + RadioSettings.FrequencyText(hz) + " MHz: " + result + ".");
            if (ok)
            {
                SayWater("The radio is on " + RadioSettings.FrequencyText(hz) + " MHz " + RadioSettings.Modes[0] + ", on its VFO. Back returns it to where it was.", Tone.Green, false);
            }
            else
            {
                if (!waterAwaySeen)
                {
                    waterBefore = null;
                }
                SayWater(WhyNot(result, "The radio is not connected, so it could not be tuned.", "The radio did not tune: "), Tone.Amber, false);
            }
            return true;
        }

        private void WaterBackDone(RadioStatus was, string result)
        {
            waterGoingBack = false;
            if (result == "ok")
            {
                ForgetWaterBack();
                SayWater("The radio is back on " + (was.IsVfo ? was.FrequencyText + ", on its VFO." : was.WhereText + "."), Tone.Green, true);
            }
            else if (result == "no such zone" || result == "no such channel")
            {
                ForgetWaterBack();
                SayWater("The radio's channels have changed since: put it on its channel from the Channel page.", Tone.Amber, false);
            }
            else
            {
                SayWater(WhyNot(result, "The radio is not connected, so it could not go back.", "The radio did not go back: "), Tone.Amber, false);
            }
        }
    }
}
