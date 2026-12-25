// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Crossband page: the radio as a crossband repeater. What it hears on the
// input goes out on the output, on the other band, at the same moment; both
// ways when Both ways is ticked. The radio does it by itself once started
// (core/Crossband.cs, link version 28).
//
// At the top a bar: Start (Stop while it runs), One way or Both ways, and what
// it is doing, in words. Under it three panels across the page:
//
//   INPUT                            OUTPUT                           SETTINGS
//   [channel            ][width]     [channel            ][width]     [squelch][hang]
//   [frequency          ][power] ->  [frequency          ][power]     [audio level  ]
//   [tone needed][tone sent    ] <-  [tone needed][tone sent    ]     [x] Record everybody
//
// every box with its name over it. There are two frequencies and no more: what
// is heard on the input goes out on the output and, both ways, what is heard
// on the output goes out on the input. Each is the other's offset. With One way
// the input only listens and the output only transmits, and what they do not
// use is grey. A frequency typed is listened to and transmitted on, always. A
// saved channel fills in its side, and one that is a repeater's is used as it
// is saved, heard on its output and sent on its input: then, and whenever else
// a side would transmit on another frequency than its box says, the panel says
// TRANSMITS ON and where. The radio never transmits on a frequency the page
// does not show. An arrow is red while the radio relays that way. A narrow window has the settings in a
// row under the two.
//
// Under that, the recordings made through it: everybody who uses it, each
// time they do, while Record is ticked. They are recordings like any other
// (the Audio page has them too, under Crossband).
//
// A change while it runs is taken as soon as nobody is going through: the
// radio is stopped and started with it. Leaving the page does not stop it;
// a key at the radio, a change of channel or the end of the link does.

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
        private enum CrossColumn { Play, When, Frequency, Length, Download, Delete }

        private static readonly int[] CrossHangs = { 0, 500, 1000, 2000, 3000, 5000 };
        private static readonly string[] CrossHangText = { "None", "0.5 s", "1 s", "2 s", "3 s", "5 s" };
        private static readonly string[] CrossWidths = { "FMW", "FMN" };
        private const string CrossTyped = "Typed below";
        private const int CrossRestartMs = 700;       // after the last change
        private const int CrossRetryMs = 300;         // the radio is still on its way back from the last
        private const int CrossRetries = 12;

        private Panel crossPage;
        private ScrollArea crossArea;
        private Card crossBar, crossInCard, crossOutCard, crossSetCard, crossListCard;
        private LegendStrip crossInStrip, crossOutStrip, crossSetStrip;
        private TextLabel crossInSends, crossOutSends;   // where a side transmits, when not on the frequency in its box
        private bool crossInTyped, crossOutTyped;        // its frequency has been typed since the box was filled
        private FlatButton crossKey;
        private Segmented crossWays;       // One way, Both ways
        private ChoiceButton crossSquelch, crossHang;
        private Slider crossLevel;
        private TickLabel crossRecord;
        private readonly Dictionary<Control, TextLabel> crossNames = new Dictionary<Control, TextLabel>();   // the name over each box
        private Rectangle crossGo, crossBack;   // where the two arrows are drawn
        private ChoiceButton crossInPick, crossOutPick, crossInWidth, crossOutWidth, crossPower, crossBackPower;
        private InputBox crossIn, crossOut;
        private ToneBox crossInTone, crossOutTone, crossBackOutTone, crossBackInTone;
        private DataList crossView;
        private List<Recording> crossRows = new List<Recording>();       // newest first
        private List<RadioChannel> crossChannels = new List<RadioChannel>();   // in the two lists, after Typed
        private List<RadioChannel> crossChannelsOf;
        private string crossClip;          // the recording last played from this page

        private bool crossWanted;          // the key is down
        private bool crossAsking;          // the radio has been asked and has not answered
        private bool crossRunning;         // it said yes, and has not ended it since
        private bool crossFilling;         // the boxes are being filled by the program
        private int crossTries;
        private long crossAskAt;           // when to ask (again); 0: not waiting
        private string crossNote;          // what the line says while it does not run; null: the usual
        private Tone crossNoteTone;
        private string crossLine = "";     // the line as it stands
        private Tone crossLineTone;
        private CrossbandState crossState;
        private string crossBadge = "";

        private bool CrossRecording { get { return crossRunning && settings.CrossbandRecord; } }

        private bool CrossBothWays { get { return crossWays.SelectedIndex == 1; } }

        private Panel BuildCrossbandPage()
        {
            CrossbandPlan plan = settings.Crossband;
            crossPage = NewPage();
            crossPage.Padding = new Padding(S(10));
            var tips = new ToolTip();

            crossBar = new Card { Height = StripHigh + Theme.EdgeWidth * 2, BackColor = Theme.Legend, Fill = Theme.Legend };
            crossKey = new FlatButton { Text = "Stop", Lit = true, Height = StripKey, Compact = true, AccessibleName = "Start or stop the crossband" };
            int stopWide = crossKey.WidthFor();
            crossKey.Text = "Start";
            crossKey.Lit = false;
            crossKey.Icon = Glyph.Play;
            crossKey.Kind = ButtonKind.Primary;
            crossKey.Width = Math.Max(stopWide, crossKey.WidthFor());
            crossKey.Click += (s, e) =>
            {
                if (crossWanted)
                {
                    StopCross(null, Tone.None);
                }
                else
                {
                    StartCross();
                }
            };
            tips.SetToolTip(crossKey, "Start: the radio repeats what it hears on the input out on the output.\nStop: it goes back to the channel it was on.\nAny key on the radio stops it too.");

            crossWays = new Segmented { AccessibleName = "One way or both ways", Compact = true };
            crossWays.SetChoices(new[] { "One way", "Both ways" }, plan.Both ? 1 : 0);
            crossWays.SelectedIndexChanged += (s, e) =>
            {
                ShowCrossBack();
                TakeCross(false);
            };
            tips.SetToolTip(crossWays, "One way: what is heard on the input goes out on the output.\nBoth ways: what is heard on the output goes out on the input too.");
            crossBar.Controls.AddRange(new Control[] { crossKey, crossWays });
            TabOrder(crossKey, crossWays);
            crossBar.Paint += (s, e) => PaintCrossBar(e.Graphics);

            crossInPick = CrossChoice("Input from a saved channel", new[] { CrossTyped }, 0, () => OnCrossPicked(true));
            crossOutPick = CrossChoice("Output from a saved channel", new[] { CrossTyped }, 0, () => OnCrossPicked(false));
            crossInPick.RuleAfter = crossOutPick.RuleAfter = 0;
            crossIn = CrossBox("Input frequency in MHz", "");
            crossInTone = CrossTone("Tone needed on the input");
            crossOut = CrossBox("Output frequency in MHz", "");
            crossOutTone = CrossTone("Tone sent on the output");
            crossBackOutTone = CrossTone("Tone sent on the input");
            crossBackInTone = CrossTone("Tone needed on the output");
            crossIn.Box.TextChanged += (s, e) => CrossTypedIn(crossInPick, ref crossInTyped);
            crossOut.Box.TextChanged += (s, e) => CrossTypedIn(crossOutPick, ref crossOutTyped);
            crossInWidth = CrossChoice("Input width", CrossWidths, 0, () => TakeCross(false));
            crossOutWidth = CrossChoice("Output width", CrossWidths, 0, () => TakeCross(false));
            string[] powers = Array.ConvertAll(RadioSettings.PowerLevels, RadioSettings.PowerText);
            crossPower = CrossChoice("Output power", powers, 0, () => TakeCross(false));
            crossBackPower = CrossChoice("Input power", powers, 0, () => TakeCross(false));

            const string neededTip = "Only a station that sends this tone goes through.\nNone: every station does.";
            const string sentTip = "The tone the radio sends when it transmits here.";
            const string widthTip = "FMW: 25 kHz. FMN: 12.5 kHz.";
            const string sendsTip = "The radio transmits here, not on the frequency in the box:\nthe saved channel is a repeater's. Type the frequency again to transmit on it.";
            crossInCard = new Card();
            crossInCard.Controls.Add(crossInStrip = CrossStrip("Input"));
            CrossField(crossInCard, tips, "Saved channel", crossInPick, "Fill in the input from one of the radio's channels");
            CrossField(crossInCard, tips, "Width", crossInWidth, widthTip);
            CrossField(crossInCard, tips, "Frequency MHz", crossIn, "The input's frequency, in MHz");
            CrossField(crossInCard, tips, "Power", crossBackPower, "The power the radio transmits with on the input's side");
            CrossField(crossInCard, tips, "Tone needed", crossInTone, neededTip);
            CrossField(crossInCard, tips, "Tone sent", crossBackOutTone, sentTip);
            CrossField(crossInCard, tips, "Transmits on", crossInSends = Words.Line("", Theme.SmallBold, Theme.Text), sendsTip);
            TabOrder(crossInPick, crossInWidth, crossIn, crossBackPower, crossInTone, crossBackOutTone);

            crossOutCard = new Card();
            crossOutCard.Controls.Add(crossOutStrip = CrossStrip("Output"));
            CrossField(crossOutCard, tips, "Saved channel", crossOutPick, "Fill in the output from one of the radio's channels");
            CrossField(crossOutCard, tips, "Width", crossOutWidth, widthTip);
            CrossField(crossOutCard, tips, "Frequency MHz", crossOut, "The output's frequency, in MHz, on the other band");
            CrossField(crossOutCard, tips, "Power", crossPower, "The power the radio transmits with on the output's side");
            CrossField(crossOutCard, tips, "Tone needed", crossBackInTone, neededTip);
            CrossField(crossOutCard, tips, "Tone sent", crossOutTone, sentTip);
            CrossField(crossOutCard, tips, "Transmits on", crossOutSends = Words.Line("", Theme.SmallBold, Theme.Text), sendsTip);
            TabOrder(crossOutPick, crossOutWidth, crossOut, crossPower, crossBackInTone, crossOutTone);

            crossSquelch = CrossChoice("Squelch", new string[0], 0, () => TakeCross(false));
            var levels = new List<string>();
            for (int q = CrossbandPlan.SquelchLeast; q <= RadioSettings.SquelchMax; q++)
            {
                levels.Add(RadioSettings.SquelchText(q));
            }
            crossSquelch.SetChoices(levels.ToArray(), plan.Squelch - CrossbandPlan.SquelchLeast);
            crossHang = CrossChoice("Hang time", CrossHangText, Math.Max(0, Array.IndexOf(CrossHangs, plan.HangMs)), () => TakeCross(false));
            crossLevel = new Slider { AccessibleName = "Audio level sent out" };
            crossLevel.SetRange(CrossbandPlan.LevelLeast, CrossbandPlan.LevelMost);
            crossLevel.Follow(plan.Level);
            crossLevel.ValueChanged += (s, e) => TakeCross(false);
            crossRecord = new TickLabel { Text = "Record everybody", Checked = settings.CrossbandRecord };
            crossRecord.FitWidth();
            crossRecord.CheckedChanged += (s, e) =>
            {
                settings.CrossbandRecord = crossRecord.Checked;
                SaveSettings();
                TellRecorder();
                RefreshCrossList();
            };
            tips.SetToolTip(crossRecord, "Record everybody who uses the crossband, each time they do.\nThe recordings are listed below, and on the Audio page.");
            crossSetCard = new Card();
            crossSetCard.Controls.Add(crossSetStrip = CrossStrip("Settings"));
            CrossField(crossSetCard, tips, "Squelch", crossSquelch, "How strong a signal has to be to go through. Higher keeps noise out.");
            CrossField(crossSetCard, tips, "Hang time", crossHang, "How long the radio goes on transmitting after a station stops,\nso that a short fade does not cut it off.");
            CrossField(crossSetCard, tips, "Audio level", crossLevel, "How loud the stations are sent out.");
            crossSetCard.Controls.Add(crossRecord);
            TabOrder(crossSquelch, crossHang, crossLevel, crossRecord);

            crossListCard = new Card();
            crossView = new DataList { Dock = DockStyle.Fill, AccessibleName = "Recordings of the crossband", EmptyGlyph = Glyph.Speaker, RowHeight = S(34) };
            ListColumn play = crossView.Add("Play", S(70));
            play.Keep = play.Button = true;
            play.Tip = "Play or pause";
            crossView.Add("Recorded", S(200)).Keep = true;
            crossView.Add("Heard on", S(170));
            crossView.Add("Length", S(110), fill: true);
            ListColumn download = crossView.Add("Download", S(116));
            download.Keep = download.Button = true;
            download.Tip = "Download a copy of this recording, to keep or send";
            ListColumn delete = crossView.Add("Delete", S(96));
            delete.Keep = delete.Button = true;
            delete.Tip = "Delete this recording";
            crossView.CellAt = CrossCell;
            crossView.LookAt = row => new RowLook { Tone = (row < crossRows.Count && crossRows[row].File == playingKey) ? Tone.Lit : Tone.None };
            crossView.CellClicked += (row, column) =>
            {
                Recording r = CrossAt(row);
                if (column == (int)CrossColumn.Play)
                {
                    PlayCross(r);
                }
                else if (column == (int)CrossColumn.Download)
                {
                    DownloadRecording(r);
                }
                else if (column == (int)CrossColumn.Delete)
                {
                    DeleteRecording(r);
                }
            };
            crossView.RowActivated += row => PlayCross(CrossAt(row));
            crossView.RowDelete += row => DeleteRecording(CrossAt(row));
            crossListCard.Controls.Add(crossView);

            crossArea = new ScrollArea { Dock = DockStyle.Fill, FullWidthWhenItFits = true };
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(crossArea.Content, true, null);
            crossArea.Content.Controls.AddRange(new Control[] { crossBar, crossInCard, crossOutCard, crossSetCard, crossListCard });
            crossArea.Content.Paint += (s, e) =>
            {
                CrossArrow(e.Graphics, crossGo, true, crossRunning && crossState == CrossbandState.Out);
                CrossArrow(e.Graphics, crossBack, false, crossRunning && crossState == CrossbandState.Back);
            };
            TabOrder(crossBar, crossInCard, crossOutCard, crossSetCard, crossListCard);
            crossArea.FollowFocus();
            crossPage.Controls.Add(crossArea);
            pageFocus[crossPage] = crossKey;

            FillCross();
            RefreshCrossList();
            ShowCrossLine(null, false);
            crossArea.Arrange = PlaceCross;
            crossArea.Relayout();
            return crossPage;
        }

        // The strip that names a panel; at its right what the radio does there (ShowCrossBack).
        private static LegendStrip CrossStrip(string name)
        {
            return new LegendStrip { Dock = DockStyle.None, Text = name };
        }

        // A box or a choice in its panel, with its name over it (PlaceCrossField).
        private void CrossField(Card card, ToolTip tips, string name, Control box, string tip)
        {
            TextLabel label = Words.Legend(name);
            label.Padding = new Padding(S(2), 0, 0, 0);   // a round letter reaches a little to the left
            crossNames[box] = label;
            tips.SetToolTip(label, tip);
            tips.SetToolTip((box is InputBox) ? ((InputBox)box).Box : (box is ToneBox) ? ((ToneBox)box).Key : box, tip);
            card.Controls.Add(label);
            card.Controls.Add(box);
        }

        private ToneBox CrossTone(string heading)
        {
            var box = new ToneBox { Compact = true, Heading = heading };
            box.ToneChanged += (s, e) => TakeCross(false);
            return box;
        }

        private InputBox CrossBox(string name, string cue)
        {
            var box = new InputBox { Height = StripKey, Cue = cue };
            box.Box.Font = Theme.Small;   // as the choices beside it: 446.01250 fits
            box.Box.MaxLength = 14;
            box.Box.AccessibleName = name;
            box.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    TakeCross(true);
                }
            };
            box.Box.LostFocus += (s, e) => TakeCross(false);
            return box;
        }

        // A frequency typed: it is no longer the channel picked, and the side
        // will listen and transmit on it (TakeCrossSide).
        private void CrossTypedIn(ChoiceButton pick, ref bool typed)
        {
            if (!crossFilling)
            {
                typed = true;
                pick.Choose(0);
            }
        }

        private static ChoiceButton CrossChoice(string name, string[] choices, int at, Action picked)
        {
            var c = new ChoiceButton { AccessibleName = name, Compact = true };
            c.SetChoices(choices, at);
            c.SelectedIndexChanged += (s, e) => picked();
            return c;
        }

        private static int CrossNameHigh { get { return Theme.LegendHeight + Theme.S(6); } }

        private void PlaceCrossField(Control box, int x, int y, int wide)
        {
            crossNames[box].SetBounds(x - S(2), y, wide + S(2), CrossNameHigh);
            int more = (box is Slider) ? S(2) : 0;   // its cap is a little higher than a key
            box.SetBounds(x, y + CrossNameHigh - more, wide, StripKey + more * 2);
        }

        // Everything on the page, for this width; how high it came out. The
        // list has what is left, and never less than a few rows: a window too
        // short for that scrolls.
        private int PlaceCross(int width)
        {
            int edge = Theme.EdgeWidth, gap = S(8), pad = S(18), between = S(12), foot = S(12);
            int strip = LegendStrip.High, line = CrossNameHigh + StripKey, inset = edge + (StripHigh - StripKey) / 2;
            bool wide = width >= S(1080);

            crossBar.SetBounds(0, 0, width, StripHigh + edge * 2);
            crossKey.Location = new Point(edge + StripPad, inset);
            crossWays.Location = new Point(crossKey.Right + S(14), inset);
            int top = crossBar.Bottom + gap;

            int arrow = S(wide ? 64 : 44);
            int setWide = wide ? Math.Max(S(290), Math.Min(S(440), width * 23 / 100)) : 0;
            int side = (width - arrow - (wide ? setWide + gap : 0)) / 2;
            int y1 = edge + strip + gap, y2 = y1 + line + gap, y3 = y2 + line + gap;
            int high = y3 + line + foot + edge;

            // The two sides: the same three columns in every line.
            int column = (side - pad * 2 - between * 2) / 3;
            int x1 = pad, x2 = x1 + column + between, x3 = x2 + column + between;
            crossInCard.SetBounds(0, top, side, high);
            crossOutCard.SetBounds(side + arrow, top, side, high);
            crossInStrip.SetBounds(edge, edge, side - edge * 2, strip);
            crossOutStrip.SetBounds(edge, edge, side - edge * 2, strip);
            PlaceCrossField(crossInPick, x1, y1, x2 + column - x1);
            PlaceCrossField(crossOutPick, x1, y1, x2 + column - x1);
            PlaceCrossField(crossInWidth, x3, y1, column);
            PlaceCrossField(crossOutWidth, x3, y1, column);
            PlaceCrossField(crossIn, x1, y2, x2 + column - x1);
            PlaceCrossField(crossOut, x1, y2, x2 + column - x1);
            PlaceCrossField(crossBackPower, x3, y2, column);
            PlaceCrossField(crossPower, x3, y2, column);
            PlaceCrossField(crossInTone, x1, y3, column);
            PlaceCrossField(crossBackInTone, x1, y3, column);
            PlaceCrossField(crossBackOutTone, x2, y3, column);
            PlaceCrossField(crossOutTone, x2, y3, column);
            PlaceCrossField(crossInSends, x3, y3, column);
            PlaceCrossField(crossOutSends, x3, y3, column);
            // The arrows, half way down: one, or the way back under it.
            int middle = top + (edge + strip + high) / 2, apart = CrossBothWays ? S(15) : 0;
            crossGo = new Rectangle(side, middle - apart - StripKey / 2, arrow, StripKey);
            crossBack = CrossBothWays ? new Rectangle(side, middle + apart - StripKey / 2, arrow, StripKey) : Rectangle.Empty;

            // The settings: the third panel, or a row under the two.
            crossSetStrip.Visible = wide;
            int y;
            if (wide)
            {
                crossSetCard.SetBounds(width - setWide, top, setWide, high);
                crossSetStrip.SetBounds(edge, edge, setWide - edge * 2, strip);
                int half = (setWide - pad * 2 - between) / 2;
                PlaceCrossField(crossSquelch, pad, y1, half);
                PlaceCrossField(crossHang, pad + half + between, y1, half);
                PlaceCrossField(crossLevel, pad, y2, setWide - pad * 2);
                crossRecord.Location = new Point(pad, y3 + CrossNameHigh);
                y = top + high + gap;
            }
            else
            {
                int quarter = (width - pad * 2 - between * 3) / 4, step = quarter + between;
                crossSetCard.SetBounds(0, top + high + gap, width, edge * 2 + gap + line + foot);
                PlaceCrossField(crossSquelch, pad, edge + gap, quarter);
                PlaceCrossField(crossHang, pad + step, edge + gap, quarter);
                PlaceCrossField(crossLevel, pad + step * 2, edge + gap, quarter);
                crossRecord.Location = new Point(pad + step * 3, edge + gap + CrossNameHigh);
                y = crossSetCard.Bottom + gap;
            }

            int all = Math.Max(crossArea.ClientSize.Height, y + S(150));
            crossListCard.SetBounds(0, y, width, all - y);
            crossArea.Content.Invalidate();
            return all;
        }

        // The bar's words: what it is doing. On two lines when one is too short.
        private void PaintCrossBar(Graphics g)
        {
            int left = crossWays.Right + S(18);
            Theme.Smooth(g);
            Theme.Lamp(g, left + S(6), crossBar.Height / 2f, Theme.S(4f), crossRunning);
            left += S(20);
            Font font = crossRunning ? Theme.SmallBold : Theme.Small;
            Color ink = (crossLineTone == Tone.None) ? Theme.Text : Theme.InkOf(crossLineTone);
            int room = Math.Max(1, crossBar.Width - StripPad - left);
            if (Theme.Measure(crossLine, font).Width <= room)
            {
                Theme.Draw(g, crossLine, font, new Rectangle(left, 0, room, crossBar.Height), ink);
                return;
            }
            int need = Theme.MeasureWrapped(crossLine, font, room);
            Theme.Draw(g, crossLine, font, new Rectangle(left, Math.Max(0, (crossBar.Height - need) / 2), room, need), ink, Theme.Wrapped);
        }

        // An arrow between the two panels. Red: the radio transmits that way.
        private static void CrossArrow(Graphics g, Rectangle r, bool right, bool lit)
        {
            if (r.Width <= 0)
            {
                return;
            }
            float x1 = r.Left + Theme.S(9f), x2 = r.Right - Theme.S(9f), y = r.Top + r.Height / 2f;
            float head = Theme.S(12f), half = Theme.S(9f), shaft = Theme.S(3f);
            float tip = right ? x2 : x1, tail = right ? x1 : x2, neck = right ? tip - head : tip + head;
            Theme.Smooth(g);
            using (var brush = new SolidBrush(lit ? Theme.Red : Theme.LineStrong))
            {
                g.FillPolygon(brush, new[]
                {
                    new PointF(tail, y - shaft), new PointF(neck, y - shaft), new PointF(neck, y - half), new PointF(tip, y),
                    new PointF(neck, y + half), new PointF(neck, y + shaft), new PointF(tail, y + shaft),
                });
            }
        }

        // The words and the arrows again: what it is doing has changed.
        private void DrawCrossAgain()
        {
            crossBar.Invalidate();
            crossArea.Content.Invalidate(crossGo);
            crossArea.Content.Invalidate(crossBack);
        }

        // ------------------------------------------------------------------
        // The settings

        // The boxes from the settings.
        private void FillCross()
        {
            CrossbandPlan p = settings.Crossband;
            p.Pair();
            crossFilling = true;
            CrossText(crossIn, CrossHz(p.InHz));
            CrossText(crossOut, CrossHz(p.BackInHz));
            crossInTyped = crossOutTyped = false;
            ShowCrossPicks();
            crossInTone.Tone = p.InTone;
            crossOutTone.Tone = p.OutTone;
            crossBackInTone.Tone = p.BackInTone;
            crossBackOutTone.Tone = p.BackOutTone;
            crossFilling = false;
            crossInWidth.Choose(Array.IndexOf(CrossWidths, p.InMode));
            crossOutWidth.Choose(Array.IndexOf(CrossWidths, p.OutMode));
            crossPower.Choose(Array.IndexOf(RadioSettings.PowerLevels, p.PowerMw));
            crossBackPower.Choose(Array.IndexOf(RadioSettings.PowerLevels, p.BackPowerMw));
            crossSquelch.Choose(p.Squelch - CrossbandPlan.SquelchLeast);
            crossHang.Choose(Math.Max(0, Array.IndexOf(CrossHangs, p.HangMs)));
            crossLevel.Follow(p.Level);
            crossWays.Follow(p.Both ? 1 : 0);
            ShowCrossBack();
        }

        // The channel picked on each side, while its frequencies are still the
        // side's. A repeater's channel is found again after a restart, so that
        // the page always shows why the radio transmits on another frequency.
        private void ShowCrossPicks()
        {
            CrossbandPlan p = settings.Crossband;
            ShowCrossPick(crossInPick, p.InHz, p.BackOutHz);
            ShowCrossPick(crossOutPick, p.BackInHz, p.OutHz);
        }

        private void ShowCrossPick(ChoiceButton pick, long rxHz, long txHz)
        {
            Predicate<RadioChannel> its = c => c.RxHz == rxHz && CrossSends(c) == txHz;
            int at = pick.SelectedIndex - 1;
            if (at < 0 || at >= crossChannels.Count || !its(crossChannels[at]))
            {
                pick.Choose((rxHz != txHz) ? crossChannels.FindIndex(its) + 1 : 0);
            }
        }

        private static long CrossSends(RadioChannel c)
        {
            return (c.TxHz > 0) ? c.TxHz : c.RxHz;
        }

        private static void CrossText(InputBox box, string text)
        {
            if (box.Text != text)
            {
                box.Text = text;
            }
        }

        private static string CrossHz(long hz)
        {
            return (hz > 0) ? RadioSettings.FrequencyText(hz) : "";
        }

        // What goes with One way or Both ways: the boxes in use, what each side
        // does, and where a side transmits when that is not the frequency in its box.
        private void ShowCrossBack()
        {
            CrossbandPlan p = settings.Crossband;
            bool both = CrossBothWays;
            ShowCrossSends(crossInSends, both && p.InHz > 0 && p.BackOutHz != p.InHz, p.BackOutHz);
            ShowCrossSends(crossOutSends, p.OutHz > 0 && p.BackInHz != p.OutHz, p.OutHz);
            foreach (Control c in new Control[] { crossBackPower, crossBackOutTone, crossBackInTone })
            {
                c.Enabled = crossNames[c].Enabled = both;
            }
            crossInStrip.Count = both ? "Radio listens and transmits" : "Radio listens";
            crossOutStrip.Count = both ? "Radio listens and transmits" : "Radio transmits";
            crossArea.Relayout();
        }

        private void ShowCrossSends(TextLabel fact, bool there, long hz)
        {
            fact.Text = CrossHz(hz) + " MHz";
            fact.Visible = crossNames[fact].Visible = there;
        }

        // The boxes into the settings. False, said on the line when asked (or
        // while it runs), when one of them cannot be read; the rest is taken.
        private bool TakeCross(bool asked)
        {
            if (crossFilling || crossBackPower == null)
            {
                return false;
            }
            CrossbandPlan p = settings.Crossband;
            string was = p.SettingText(), problem = null;
            TakeCrossSide(crossIn, "input", ref crossInTyped, ref p.InHz, ref p.BackOutHz, ref problem);
            p.InTone = crossInTone.Tone;
            TakeCrossSide(crossOut, "output", ref crossOutTyped, ref p.BackInHz, ref p.OutHz, ref problem);
            p.OutTone = crossOutTone.Tone;
            p.BackInTone = crossBackInTone.Tone;
            p.BackOutTone = crossBackOutTone.Tone;
            p.InMode = CrossWidths[crossInWidth.SelectedIndex];
            p.OutMode = CrossWidths[crossOutWidth.SelectedIndex];
            p.PowerMw = RadioSettings.PowerLevels[crossPower.SelectedIndex];
            p.BackPowerMw = RadioSettings.PowerLevels[crossBackPower.SelectedIndex];
            p.Squelch = CrossbandPlan.SquelchLeast + crossSquelch.SelectedIndex;
            p.HangMs = CrossHangs[crossHang.SelectedIndex];
            p.Level = crossLevel.Value;
            p.Both = CrossBothWays;
            if (problem != null)
            {
                if (asked || crossWanted)
                {
                    SayCross(problem, Tone.Amber);
                }
                return false;
            }
            FillCross();   // as the program writes them
            if (p.SettingText() != was)
            {
                CrossChanged();
            }
            else if (asked && !crossWanted)
            {
                SayCross(null, Tone.None);
            }
            return true;
        }

        // One side's frequency. Typed, the radio listens and transmits on it,
        // whatever it was before. Left as the program wrote it, it stays as it
        // is: a repeater's channel transmits on the repeater's input.
        private static void TakeCrossSide(InputBox box, string name, ref bool retyped, ref long rxHz, ref long txHz, ref string problem)
        {
            long typed;
            if (box.Text.Trim().Length == 0)
            {
                rxHz = txHz = 0;
            }
            else if (!RadioSettings.TryParseFrequency(box.Text, out typed) || !RadioSettings.CanTune(typed))
            {
                problem = problem ?? "The " + name + " frequency: 127 to 178 MHz, or 380 to 564 MHz.";
                return;   // still typed, for when it can be read
            }
            else if (retyped || typed != rxHz)
            {
                rxHz = txHz = typed;
            }
            retyped = false;
        }

        // Kept, and taken by a crossband that runs as soon as nobody is going
        // through (ShowCross).
        private void CrossChanged()
        {
            SaveSettings();
            SayCross(null, Tone.None);
            if (crossWanted)
            {
                string problem = settings.Crossband.Problem();
                if (problem != null)
                {
                    SayCross(problem, Tone.Amber);
                    crossAskAt = 0;
                    return;
                }
                crossTries = 0;
                crossAskAt = Clock.Now + CrossRestartMs;
            }
        }

        // The radio's FM channels, in the two lists.
        private void CrossListChannels()
        {
            List<RadioChannel> all = null;
            int zone = AllChannelsZone();
            if (zone != int.MinValue)
            {
                channelsOf.TryGetValue(zone, out all);
            }
            if (all == crossChannelsOf)
            {
                return;
            }
            crossChannelsOf = all;
            crossChannels = (all != null) ? all.FindAll(c => c.IsFm && c.HasDetails) : new List<RadioChannel>();
            var names = new List<string> { CrossTyped };
            names.AddRange(crossChannels.ConvertAll(c => c.Name));
            crossInPick.SetChoices(names.ToArray(), 0);
            crossOutPick.SetChoices(names.ToArray(), 0);
            ShowCrossPicks();
            crossArea.Relayout();
        }

        private void OnCrossPicked(bool input)
        {
            int at = (input ? crossInPick : crossOutPick).SelectedIndex - 1;
            CrossbandPlan p = settings.Crossband;
            if (at < 0 || at >= crossChannels.Count)
            {
                // Typed below: the frequency in the box, and no other.
                p.BackOutHz = input ? p.InHz : p.BackOutHz;
                p.OutHz = input ? p.OutHz : p.BackInHz;
                FillCross();
                CrossChanged();
                return;
            }
            RadioChannel c = crossChannels[at];
            string mode = (c.Width == "12.5") ? "FMN" : "FMW";
            if (input)
            {
                p.InHz = c.RxHz;
                p.InTone = c.RxTone;
                p.InMode = mode;
                p.BackOutHz = CrossSends(c);
                p.BackOutTone = c.TxTone;
            }
            else
            {
                p.OutHz = CrossSends(c);
                p.OutTone = c.TxTone;
                p.OutMode = mode;
                p.BackInHz = c.RxHz;
                p.BackInTone = c.RxTone;
            }
            FillCross();
            CrossChanged();
        }

        // ------------------------------------------------------------------
        // Start and Stop

        private void StartCross()
        {
            if (!TakeCross(true))
            {
                return;
            }
            LinkSnapshot now = Fresh();
            CrossbandPlan p = settings.Crossband;
            string problem = (now == null || worker == null) ? "The radio is not connected."
                : !now.Radio.KnowsCrossband ? "The crossband needs newer firmware on the radio: " + Connection.FirmwareForCrossband + "."
                : (p.InHz == 0) ? "Type the input frequency in MHz, like 446.000."
                : (p.OutHz == 0) ? "Type the output frequency in MHz, like 146.520."
                : p.Problem();
            if (problem != null)
            {
                SayCross(problem, Tone.Amber);
                return;
            }
            SayCross(null, Tone.None);
            crossWanted = true;
            crossTries = 0;
            AskCross();
        }

        private void AskCross()
        {
            CrossbandPlan p = settings.Crossband;
            crossAskAt = 0;
            crossAsking = true;
            if (crossTries++ == 0)
            {
                AddDetail("Asking the radio to repeat " + RadioSettings.FrequencyText(p.InHz) + " on " + RadioSettings.FrequencyText(p.OutHz) + " MHz" + (p.Both ? ", both ways." : "."));
            }
            worker.Crossband(p);
            ShowCrossKey();
        }

        // The key let go and the radio told. why: for the line; null for nothing.
        private void StopCross(string why, Tone tone)
        {
            if ((crossWanted || crossAsking || crossRunning) && worker != null)
            {
                worker.CrossbandStop();
            }
            CrossOff(why, tone);
        }

        private void CrossOff(string why, Tone tone)
        {
            crossWanted = crossAsking = false;
            crossAskAt = 0;
            SetCrossRunning(false);
            SayCross(why, tone);
            ShowCrossKey();
        }

        // The recorder is told with it: whose name, and whether to keep.
        private void SetCrossRunning(bool on)
        {
            if (crossRunning == on)
            {
                return;
            }
            crossRunning = on;
            SatRadioChanged();   // the VFO's name for the recorder
            TellRecorder();
            header.SetRadio(SatNamed(bandRadio));
            DrawCrossAgain();
        }

        private void ShowCrossKey()
        {
            string text = crossWanted ? "Stop" : "Start";
            if (crossKey.Text != text)
            {
                crossKey.Text = text;
                crossKey.Icon = crossWanted ? Glyph.None : Glyph.Play;
                crossKey.Kind = crossWanted ? ButtonKind.Secondary : ButtonKind.Primary;
                crossKey.Lit = crossWanted;
                crossKey.Invalidate();
            }
        }

        private void SayCross(string text, Tone tone)
        {
            ApiHears(text);
            crossNote = text;
            crossNoteTone = tone;
        }

        private void OnCrossbandFinished(string what, string result)
        {
            if (what != Connection.CrossbandStartWord || !crossAsking)
            {
                return;   // a stop, or a start that Stop has overtaken
            }
            crossAsking = false;
            if (result == "ok")
            {
                SetCrossRunning(true);
                return;
            }
            if (result == "crossband" && crossTries < CrossRetries)
            {
                crossAskAt = Clock.Now + CrossRetryMs;   // not yet back from the last one
                return;
            }
            CrossOff(CrossbandPlan.Refusal(result), Tone.Amber);
        }

        private void OnCrossbandEnded(string why)
        {
            if (crossWanted)
            {
                CrossOff(CrossbandPlan.Ending(why), Tone.Amber);
            }
        }

        // Another request refused because the crossband runs, or for a reason
        // this program has no words for.
        private static string RadioSaidNo(string result)
        {
            return (result == "crossband") ? "The radio is running the crossband. Press Stop on the Crossband page first." : "The radio said no: " + result + ".";
        }

        // Twenty-five times a second, from the clock of the lights.
        private void ShowCross(LinkSnapshot s, bool connected)
        {
            if (crossView == null)
            {
                return;
            }
            if (!connected && crossWanted)
            {
                CrossOff("The link to the radio was lost: the crossband has stopped.", Tone.Amber);
            }
            if (currentPage == crossPage)
            {
                CrossListChannels();
            }
            CrossbandState state = (connected && s.Meter != null) ? s.Meter.Crossband : CrossbandState.Off;
            if (state != crossState)
            {
                crossState = state;
                DrawCrossAgain();
            }
            if (crossWanted && crossAskAt != 0 && Clock.Now >= crossAskAt && !crossAsking && state != CrossbandState.Out && state != CrossbandState.Back)
            {
                if (crossRunning && crossTries == 0)
                {
                    worker.CrossbandStop();   // with the settings as they were
                }
                AskCross();
            }
            ShowCrossLine(connected ? s.Radio : null, connected);
            string badge = crossRunning ? "ON" : "";
            if (badge != crossBadge)
            {
                crossBadge = badge;
                SetBadge(crossPage, badge, crossRunning ? Tone.Green : Tone.None);
            }
        }

        // What it is doing, in words.
        private void ShowCrossLine(RadioStatus radio, bool connected)
        {
            CrossbandPlan p = settings.Crossband;
            string text = crossNote;
            Tone tone = (crossNote != null) ? crossNoteTone : Tone.None;
            if (text != null)
            {
                // said until something changes
            }
            else if (crossRunning)
            {
                switch (crossState)
                {
                    case CrossbandState.Out:
                        text = "Relaying " + RadioSettings.FrequencyText(p.InHz) + " to " + RadioSettings.FrequencyText(p.OutHz) + " MHz";
                        tone = Tone.Red;
                        break;
                    case CrossbandState.Back:
                        text = "Relaying " + RadioSettings.FrequencyText(p.BackInHz) + " to " + RadioSettings.FrequencyText(p.BackOutHz) + " MHz";
                        tone = Tone.Red;
                        break;
                    case CrossbandState.TimedOut:
                        text = "Timed out" + ((radio != null && radio.TimeOutSeconds > 0) ? " after " + radio.TimeOutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds" : "") +
                               ": waiting for that station to stop";
                        tone = Tone.Amber;
                        break;
                    default:
                        text = "Listening on " + RadioSettings.FrequencyText(p.InHz) + (p.Both ? " and " + RadioSettings.FrequencyText(p.BackInHz) : "") + " MHz";
                        break;
                }
            }
            else if (crossWanted)
            {
                text = "Starting";
            }
            else if (!connected)
            {
                text = "The radio is not connected";
                tone = Tone.Grey;
            }
            else if (radio != null && !radio.KnowsCrossband)
            {
                text = "The crossband needs newer firmware on the radio: " + Connection.FirmwareForCrossband;
                tone = Tone.Amber;
            }
            else
            {
                text = (p.InHz == 0 || p.OutHz == 0) ? "Type the input and the output, one on VHF and one on UHF" : "Off";
                tone = Tone.Grey;
            }
            if (text != crossLine || tone != crossLineTone)
            {
                crossLine = text;
                crossLineTone = tone;
                DrawCrossAgain();
            }
        }

        // ------------------------------------------------------------------
        // The recordings

        private Recording CrossAt(int row)
        {
            return (row >= 0 && row < crossRows.Count) ? crossRows[row] : null;
        }

        private Cell CrossCell(int row, int column)
        {
            Recording r = CrossAt(row);
            if (r == null)
            {
                return default(Cell);
            }
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            bool playing = r.File == playingKey;
            switch ((CrossColumn)column)
            {
                case CrossColumn.Play:
                    return new Cell { Chip = (playing && s != null && s.ClipPlaying) ? Glyph.Pause : Glyph.Play, ChipTone = playing ? Tone.Lit : Tone.Grey, Bare = true };
                case CrossColumn.When:
                    return new Cell { Text = WhenText(r.StartUtc), Bold = true };
                case CrossColumn.Frequency:
                    return new Cell { Text = (r.FrequencyHz > 0) ? Recording.FrequencyText(r.FrequencyHz) + " MHz" : "" };
                case CrossColumn.Download:
                    return new Cell { Chip = Glyph.Download, ChipTone = Tone.Grey, Bare = true };
                case CrossColumn.Delete:
                    return new Cell { Chip = Glyph.Trash, ChipTone = Tone.Grey, Bare = true };
                default:
                    return new Cell { Text = Recording.LengthText(r.Ms) };
            }
        }

        private List<Recording> CrossInOrder()
        {
            return recordings.Items.FindAll(r => r.Channel == CrossbandPlan.RecordingName);
        }

        private void PlayCross(Recording r)
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (r == null || s == null)
            {
                return;
            }
            if (s.ClipKey == r.File)
            {
                if (s.ClipPlaying)
                {
                    worker.PauseClip();
                }
                else
                {
                    worker.ResumeClip();
                }
            }
            else
            {
                crossClip = r.File;
                PlayRecording(r, 0);
            }
            crossView.Invalidate();
        }

        private void RefreshCrossList()
        {
            if (crossView == null)
            {
                return;
            }
            Recording picked = CrossAt(crossView.SelectedIndex);
            crossRows = CrossInOrder();
            crossRows.Sort((a, b) => b.StartUtc.CompareTo(a.StartUtc));
            crossView.EmptyText = settings.CrossbandRecord ? "No recordings yet. Everybody who uses the crossband is recorded here." : "Recording is off.";
            crossView.RowCount = crossRows.Count;
            crossView.SelectedIndex = (picked == null) ? -1 : crossRows.FindIndex(r => r.File == picked.File);
            crossView.Reload();
        }
    }
}
