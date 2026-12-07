// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Channel page. At the top, the radio set by hand: a frequency to tune
// its VFO to, the mode (FM, FMN, DMR) and the squelch of whatever it is on
// (README 4.2: TUNE, MODE, SQUELCH). Under that the radio's zones on the left
// and the channels of the one picked on the right: one click on a channel
// puts the radio on it, as its knob would (ZONES, CHANNELS, SELECT). The
// lists are read from the radio when it connects, and kept.
//
// The same page answers for the keys and flags on the radio's panel in the
// band: channel up and down go through the channels of the zone picked here,
// and a click on the mode or the power there goes to the next one round.
//
// The radio says no while a menu is open on it, while it transmits, while it
// sends a packet and while it scans: the reason is shown in words, with what
// to do. For something asked on this page, at the foot of the page; for a key
// of the band, under the band.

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
        private Panel channelPage;
        private Card tuneCard;
        private readonly int[] tuneRules = new int[2];   // where the lines between the card's three groups are
        private InputBox tuneBox;
        private FlatButton tuneButton;
        private Segmented tuneMode;
        private Slider tuneSquelch;
        private TextLabel tuneSquelchText;
        private Notice channelNote;
        private Panel channelNoteGap;
        private DataList zoneList;
        private DataList channelList;
        private Notice channelResult;

        private List<RadioZone> zones;                // null until the radio has listed them
        private readonly Dictionary<int, List<RadioChannel>> channelsOf = new Dictionary<int, List<RadioChannel>>();
        private List<RadioChannel> shownChannels = new List<RadioChannel>();   // the rows of the channel list
        private bool askingZones;
        private int askingChannelsOf = int.MinValue;  // the zone asked for, or MinValue
        private long listRetryAt = Clock.LongAgo;     // a list the radio did not send is asked for again from then
        private string shownWhere = "";               // the radio's zone and channel when the lists were last drawn
        private int radioZoneSeen = int.MinValue;     // the zone the radio was last seen on: the zone picked follows a change of it
        private bool fillingZones;

        // The words at the foot of the page, when they say what came of
        // something asked of the radio: they go when the radio has moved on
        // from how that left it (its knob, a key of the band, a scan).
        private bool outcomeShown;
        private long outcomeAt;                       // when they were said
        private string outcomeSign;                   // how the radio stood once it had settled after that; null until then
        private const int OutcomeSettleMs = 1000;

        // What has been asked of the radio and does not show in what it says
        // yet (Asked, in the core): the next click goes on from there.
        private static readonly IClock windowClock = new WindowClock();
        private readonly Asked<string> whereAsked = new Asked<string>(windowClock);   // "zone/channel"
        private readonly Asked<string> modeAsked = new Asked<string>(windowClock);
        private readonly Asked<int> powerAsked = new Asked<int>(windowClock);
        private readonly Asked<int> squelchAsked = new Asked<int>(windowClock);
        // Changes of channel the radio has not answered yet, by the place asked
        // for: for each time it was asked, in that order, whether it was with
        // the band's keys. The link answers once for each time asked.
        private readonly Dictionary<string, Queue<bool>> selectsOut = new Dictionary<string, Queue<bool>>();
        private bool modeFromBand;                    // the last change of mode was asked on the radio's panel, not on this page
        private bool tuneTyping;                      // the frequency box holds what is being typed, not what the radio says
        private bool settingTune;                     // this page is writing in the box
        private long tuneRadioHz = -1;                // the radio's frequency when the box was last looked at
        private long tuneAwaitHz = -1;                // a frequency the radio has just said it tuned to, until it shows it
        private long tuneOkAt;                        // when it said so

        private const string NoChannelsText = "This zone has no channels.";
        private const string NoSquelchText = "FM only";   // beside the squelch, dim, on a DMR channel

        private Panel BuildChannelPage()
        {
            channelPage = NewPage();

            // The radio set by hand: a frequency, the mode, the squelch.
            tuneCard = new Card { Dock = DockStyle.Top, Height = S(92), Padding = new Padding(0) };
            TextLabel frequencyCaption = Words.Legend("Frequency");
            tuneBox = new InputBox { TabIndex = 0 };
            tuneBox.Cue = "449.545";
            tuneBox.Box.MaxLength = 18;
            tuneBox.Box.AccessibleName = "Frequency in MHz";
            tuneBox.Box.Font = Theme.BodyBold;
            TextLabel mhz = Words.Line("MHz", Theme.Body, Theme.TextSoft);
            tuneButton = new FlatButton { Text = "Tune", Kind = ButtonKind.Primary, Font = Theme.BodyBold, Height = S(40), TabIndex = 1, AccessibleName = "Tune the radio to this frequency" };
            tuneButton.FitWidth();
            TextLabel modeCaption = Words.Legend("Mode");
            tuneMode = new Segmented { TabIndex = 2, AccessibleName = "Mode" };
            tuneMode.SetChoices(RadioSettings.Modes, 0);
            tuneMode.Follow(-1);
            TextLabel squelchCaption = Words.Legend("Squelch");
            tuneSquelch = new Slider { TabIndex = 3, AccessibleName = "Squelch" };
            tuneSquelch.SetRange(RadioSettings.SquelchMin, RadioSettings.SquelchMax);
            tuneSquelchText = Words.Line("", Theme.BodyBold, Theme.Text);
            tuneCard.Controls.AddRange(new Control[] { frequencyCaption, tuneBox, mhz, tuneButton, modeCaption, tuneMode, squelchCaption, tuneSquelch, tuneSquelchText });
            tuneCard.Resize += (s, e) =>
            {
                // Three groups in a row, each under its legend, with a line
                // between each two as a front panel has between its sections.
                // In a narrow window they stand closer, and the squelch's
                // track is shorter.
                int gap = S((tuneCard.Width < S(860)) ? 20 : 36);
                int caption = S(13), row = S(37), high = S(40);
                int x = S(18);
                int boxWidth = S(124);
                int mhzWidth = Theme.Measure("MHz", Theme.Body).Width + S(4);
                frequencyCaption.SetBounds(x, caption, boxWidth + mhzWidth, S(20));
                tuneBox.SetBounds(x, row, boxWidth, high);
                mhz.SetBounds(tuneBox.Right + S(8), row, mhzWidth, high);
                tuneButton.Location = new Point(mhz.Right + S(8), row);
                tuneRules[0] = tuneButton.Right + gap / 2;
                x = tuneButton.Right + gap;
                modeCaption.SetBounds(x, caption, tuneMode.Width, S(20));
                tuneMode.Location = new Point(x, row);
                tuneRules[1] = tuneMode.Right + gap / 2;
                x = tuneMode.Right + gap;
                int figure = Math.Max(Theme.Measure("100%", Theme.BodyBold).Width, Theme.Measure(NoSquelchText, Theme.BodyBold).Width) + S(4);
                int track = Math.Max(S(70), Math.Min(S(300), tuneCard.Width - x - S(10) - figure - S(18)));
                squelchCaption.SetBounds(x, caption, track, S(20));
                tuneSquelch.SetBounds(x, row, track, high);
                tuneSquelchText.SetBounds(tuneSquelch.Right + S(10), row, figure, high);
            };
            tuneCard.Paint += (s, e) =>
            {
                foreach (int x in tuneRules)
                {
                    Theme.Upright(e.Graphics, Theme.Line, x, S(12), tuneCard.Height - S(12));
                }
            };
            tuneBox.Box.TextChanged += (s, e) =>
            {
                if (!settingTune)
                {
                    tuneTyping = true;
                    tuneAwaitHz = -1;
                }
            };
            tuneBox.Box.LostFocus += (s, e) =>
            {
                // Left with the radio's own frequency in it, however it was
                // typed: it is the radio's again, and follows it.
                LinkSnapshot now = Fresh();
                long typed;
                if (tuneTyping && now != null && RadioSettings.TryParseFrequency(tuneBox.Text, out typed) && typed == now.Radio.FrequencyHz)
                {
                    tuneTyping = false;
                }
                // What was typed gives way when the radio moves after the box
                // is left, not for a move made while it was typed: the box may
                // be left for the Tune button, which is to find it there.
                if (now != null)
                {
                    tuneRadioHz = now.Radio.FrequencyHz;
                }
                if (!tuneTyping)
                {
                    UpdateTuneCard(); // what is typed is left as it is: nothing to bring up to date
                }
            };
            tuneBox.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    TuneToTyped();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    tuneTyping = false; // back to what the radio is on
                    tuneAwaitHz = -1;
                    UpdateTuneCard();
                    tuneBox.Box.SelectAll();
                }
            };
            tuneButton.Click += (s, e) => TuneToTyped();
            tuneMode.SelectedIndexChanged += (s, e) =>
            {
                if (tuneMode.SelectedIndex >= 0)
                {
                    AskMode(RadioSettings.Modes[tuneMode.SelectedIndex], false);
                }
            };
            tuneSquelch.ValueChanged += (s, e) => AskSquelch(tuneSquelch.Value);
            tuneSquelch.Refused += (s, e) => SayOutcome("A DMR channel has no squelch. The squelch is for FM and FMN.");

            channelNote = new Notice { Dock = DockStyle.Top, Visible = false, Font = Theme.Body };
            channelNoteGap = Gap(DockStyle.Top, S(12));
            channelNoteGap.Visible = false;

            // Left: the zones.
            var left = new Card { Dock = DockStyle.Left, Width = S(270) };
            var zonesLabel = new LegendStrip { Text = "Zones" };
            zoneList = new DataList
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                AccessibleName = "Zones",
                KeepSelection = true,   // a click under the last zone must not leave no zone picked
            };
            zoneList.Add("Zone", S(100), fill: true);
            zoneList.CellAt = (row, column) =>
            {
                if (zones == null || row >= zones.Count)
                {
                    return default(Cell);
                }
                RadioStatus radio = ConnectedRadio();
                bool here = radio != null && zones[row].Number == radio.Zone;
                return new Cell { Text = zones[row].Name, Bold = here, After = here ? "now" : null, AfterTone = Tone.Lit };
            };
            zoneList.SelectedIndexChanged += (s, e) =>
            {
                if (!fillingZones)
                {
                    ShowChannelsOfSelectedZone();
                }
            };
            left.Controls.Add(zoneList);
            left.Controls.Add(zonesLabel);

            // Right: the channels of the zone picked. One click on a channel
            // puts the radio on it; with the keyboard, the arrows and Enter.
            Card right = FillCard();
            channelList = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Channels",
                AccessibleDescription = "Click a channel to switch the radio to it",
                EmptyGlyph = Glyph.Radio,
                OneClick = true,
            };
            channelList.Add("Name", S(250)).Keep = true;
            // The six are 830 wide, a little under the list in a window of the
            // size the program opens at. Each is as wide as its heading and its
            // tag need in a small window at 150%, where capitals take most room.
            channelList.Add("Frequency (MHz)", S(166), right: true);
            channelList.Add("Offset", S(100), right: true);
            channelList.Add("Mode", S(80));
            channelList.Add("APRS", S(84));
            channelList.Add("Transmit", S(150), fill: true);
            channelList.CellAt = ChannelCell;
            channelList.LookAt = row => new RowLook { Tone = IsCurrentChannel(row) ? Tone.Lit : Tone.None };
            channelList.RowClicked += SwitchToRow;
            channelList.RowActivated += SwitchToRow;
            right.Controls.Add(channelList);

            // Under the lists: what came of the last thing asked on this page.
            // Its room is always there, so that the rows above do not move
            // when it speaks; words that need more lines take them from the
            // lists' lower edge.
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = S(44), BackColor = Theme.Page };
            channelResult = new Notice { Plain = true, Tone = Tone.None };
            EventHandler place = (s, e) =>
            {
                channelResult.Width = Math.Max(S(80), bottom.Width - S(4));
                channelResult.Fit();
                channelResult.Location = new Point(S(2), S(12));
                int need = Math.Max(S(44), channelResult.Bottom + S(4));
                if (bottom.Height != need)
                {
                    bottom.Height = need;
                }
            };
            bottom.Resize += place;
            channelResult.TextChanged += place;
            bottom.Controls.Add(channelResult);

            channelPage.Controls.Add(right);
            channelPage.Controls.Add(Gap(DockStyle.Left, S(12)));
            channelPage.Controls.Add(left);
            channelPage.Controls.Add(bottom);
            channelPage.Controls.Add(Gap(DockStyle.Top, S(12)));
            channelPage.Controls.Add(channelNoteGap);
            channelPage.Controls.Add(channelNote);
            channelPage.Controls.Add(Gap(DockStyle.Top, S(12)));
            channelPage.Controls.Add(tuneCard);
            TabOrder(tuneCard, left, right);
            pageFocus[channelPage] = zoneList;
            return channelPage;
        }

        // No channel is "on now" while the radio's scan moves: it is on
        // another one every moment.
        private bool IsCurrentChannel(int row)
        {
            RadioStatus radio = ConnectedRadio();
            RadioZone z = SelectedZone();
            return radio != null && z != null && row >= 0 && row < shownChannels.Count && !ScanMoving() &&
                   z.Number == radio.Zone && shownChannels[row].Number == radio.Channel;
        }

        private bool ScanMoving()
        {
            LinkSnapshot s = snapshot;
            return s != null && s.State == LinkPhase.Connected && s.Meter != null && s.Meter.Scan == 1;
        }

        private Cell ChannelCell(int row, int column)
        {
            if (row >= shownChannels.Count)
            {
                return default(Cell);
            }
            RadioChannel c = shownChannels[row];
            bool now = IsCurrentChannel(row);
            switch (column)
            {
                case 0:
                    return new Cell { Text = c.Name, Bold = true, After = now ? "on now" : null, AfterTone = Tone.Lit };
                case 1:
                    return new Cell { Text = c.RxText, Bold = now };
                case 2:
                    return new Cell { Text = c.OffsetText, Soft = true };
                case 3:
                    return new Cell { Text = c.ModeText, Tag = c.IsFm ? Tone.Grey : Tone.Teal };
                case 4:
                    return c.HasAprs ? new Cell { Text = "APRS", Tag = Tone.Blue } : default(Cell);
                default:
                    return c.RxOnly ? new Cell { Text = "Receive only", Tag = Tone.Grey } : default(Cell);
            }
        }

        // The words at the foot of the page, about the lists: being read,
        // not sent, empty. "" takes away whatever is said there.
        private void SayResult(string text, Tone tone = Tone.None)
        {
            outcomeShown = false;
            channelResult.Say(text, tone);
        }

        // A list has been read: "Reading..." goes. What came of something
        // asked meanwhile stays.
        private void DoneReading()
        {
            if (!outcomeShown)
            {
                SayResult("");
            }
        }

        // The same place, for what came of something asked of the radio on
        // this page. It stays until something else is asked, or the radio
        // moves on (UpdateChannelHeader).
        private void SayOutcome(string text, Tone tone = Tone.None)
        {
            channelResult.Say(text, tone);
            outcomeShown = text.Length > 0;
            outcomeAt = Clock.Now;
            outcomeSign = null;
        }

        // Something is asked with a key or a flag of the band: what the page
        // said of the thing asked before is over.
        private void ForgetOutcome()
        {
            if (outcomeShown)
            {
                SayResult("");
            }
        }

        // How the radio stands, for telling that it has moved on: where it
        // is, its mode and its frequency; one word for a scan on the move.
        private static string RadioSign(RadioStatus radio, bool scanMoving)
        {
            if (radio == null)
            {
                return "";
            }
            if (scanMoving)
            {
                return "scan";
            }
            return WhereKey(radio) + " " + radio.ModeText + " " + radio.FrequencyHz.ToString(CultureInfo.InvariantCulture);
        }

        private RadioStatus ConnectedRadio()
        {
            LinkSnapshot s = snapshot;
            return (s != null && s.State == LinkPhase.Connected) ? s.Radio : null;
        }

        private void OnConnectedChanged(bool connected)
        {
            // Another radio, or the same one with its codeplug changed meanwhile.
            ForgetChannels();
            selectsOut.Clear();
            whereAsked.Clear();
            modeAsked.Clear();
            powerAsked.Clear();
            squelchAsked.Clear();
            radioZoneSeen = int.MinValue;
            tuneTyping = false;
            tuneAwaitHz = -1;
            if (connected)
            {
                // Whatever page is open: the channel keys on the radio's
                // panel go through these lists.
                EnsureChannels();
            }
            UpdateChannelHeader();
        }

        private void ForgetChannels()
        {
            zones = null;
            channelsOf.Clear();
            askingZones = false;
            askingChannelsOf = int.MinValue;
            fillingZones = true;
            try
            {
                zoneList.RowCount = 0;
            }
            finally
            {
                fillingZones = false;
            }
            ClearChannelRows();
            SayResult("");
            listRetryAt = Clock.LongAgo;
            UpdateChannelControls();
        }

        // Reads the zones from the radio, if they have not been yet.
        private void EnsureChannels()
        {
            RadioStatus radio = ConnectedRadio();
            if (radio == null || !radio.KnowsChannels || zones != null || askingZones)
            {
                return;
            }
            askingZones = true;
            SayResult("Reading the radio's zones...", Tone.Grey);
            worker.RequestZones();
            UpdateChannelControls();
        }

        private void OnZonesListed(List<RadioZone> list)
        {
            askingZones = false;
            if (list == null)
            {
                // Asked for again by itself, a few seconds on (UpdateChannelHeader).
                listRetryAt = Clock.Now + 5000;
                if (ConnectedRadio() != null)
                {
                    SayResult("The radio did not send its zones. Asking again in a moment...", Tone.Amber);
                }
                UpdateChannelControls();
                return;
            }
            zones = list;
            DoneReading();
            RadioStatus radio = ConnectedRadio();
            int pick = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (radio != null && list[i].Number == radio.Zone)
                {
                    pick = i;
                }
            }
            fillingZones = true;
            try
            {
                zoneList.RowCount = list.Count;
                zoneList.SelectedIndex = (list.Count > 0) ? pick : -1;
                zoneList.EnsureVisible(pick);
            }
            finally
            {
                fillingZones = false;
            }
            if (list.Count == 0)
            {
                SayResult("The radio has no zones.");
            }
            ShowChannelsOfSelectedZone();
        }

        private RadioZone SelectedZone()
        {
            int i = zoneList.SelectedIndex;
            return (zones != null && i >= 0 && i < zones.Count) ? zones[i] : null;
        }

        private void ClearChannelRows()
        {
            shownChannels = new List<RadioChannel>();
            channelList.RowCount = 0;
        }

        private void ShowChannelsOfSelectedZone()
        {
            RadioZone z = SelectedZone();
            if (z == null)
            {
                ClearChannelRows();
                UpdateChannelControls();
                return;
            }
            List<RadioChannel> list;
            if (channelsOf.TryGetValue(z.Number, out list))
            {
                if (channelResult.Text == NoChannelsText)
                {
                    SayResult(""); // said of the zone shown before
                }
                FillChannels(list);
                return;
            }
            ClearChannelRows();
            if (askingChannelsOf == z.Number)
            {
                return; // asked already
            }
            if (askingChannelsOf != int.MinValue)
            {
                return; // the radio answers one question at a time: asked when this one is answered
            }
            askingChannelsOf = z.Number;
            SayResult("Reading the channels of " + z.Name + "...", Tone.Grey);
            worker.RequestChannels(z.Number);
            UpdateChannelControls();
        }

        private void OnChannelsListed(int zone, List<RadioChannel> list)
        {
            askingChannelsOf = int.MinValue;
            if (list == null)
            {
                listRetryAt = Clock.Now + 5000;
                if (ConnectedRadio() != null)
                {
                    SayResult("The radio did not send the channels. Asking again in a moment...", Tone.Amber);
                }
                UpdateChannelControls();
                return;
            }
            channelsOf[zone] = list;
            if (zone == AllChannelsZone())
            {
                OnSavedChannelsListed(list);
            }
            DoneReading();
            // The zone picked may have changed while the radio answered.
            ShowChannelsOfSelectedZone();
        }

        // The number of the All Channels zone (the radio lists it last), or
        // MinValue before the zones are read.
        private int AllChannelsZone()
        {
            return (zones != null && zones.Count > 0) ? zones[zones.Count - 1].Number : int.MinValue;
        }

        // The channels of All Channels, for the Audio page's filter: asked for
        // by themselves once the zone picked here has been read.
        private void AskAllChannels()
        {
            int all = AllChannelsZone();
            if (all == int.MinValue || channelsOf.ContainsKey(all) || worker == null)
            {
                return;
            }
            askingChannelsOf = all;
            worker.RequestChannels(all);
        }

        private RadioChannel SelectedChannel()
        {
            int i = channelList.SelectedIndex;
            return (i >= 0 && i < shownChannels.Count) ? shownChannels[i] : null;
        }

        private void FillChannels(List<RadioChannel> list)
        {
            RadioStatus radio = ConnectedRadio();
            RadioZone z = SelectedZone();
            RadioChannel was = SelectedChannel();
            bool sameList = ReferenceEquals(list, shownChannels);
            int selected = (was != null && sameList) ? was.Number : -1;

            shownChannels = list;
            if (!sameList)
            {
                channelList.ForgetPress(); // a button held down on a row of the other zone's is not a click here
            }
            channelList.RowCount = list.Count;
            channelList.SelectedIndex = (selected >= 0) ? list.FindIndex(c => c.Number == selected) : -1;
            channelList.Reload();
            if (selected == -1 && radio != null && z != null && z.Number == radio.Zone && !ScanMoving() && !PointerOnChannelList())
            {
                // Nothing picked: bring the channel the radio is on into view.
                channelList.EnsureVisible(list.FindIndex(c => c.Number == radio.Channel));
            }
            if (list.Count == 0)
            {
                SayResult(NoChannelsText);
            }
            UpdateChannelControls();
        }

        private static string WhereKey(int zone, int channel)
        {
            return zone.ToString(CultureInfo.InvariantCulture) + "/" + channel.ToString(CultureInfo.InvariantCulture);
        }

        // Where the radio is, as WhereKey says it; "" in VFO mode, and for a
        // radio that does not say.
        private static string WhereKey(RadioStatus radio)
        {
            return (radio == null || radio.IsVfo || !radio.KnowsChannels) ? "" : WhereKey(radio.Zone, radio.Channel);
        }

        // The list is not moved while the pointer is on it: the row about to
        // be clicked would be another. A list on a page that is not showing
        // has no pointer on it, wherever the pointer is.
        private bool PointerOnChannelList()
        {
            return channelList.IsHandleCreated && channelList.Visible &&
                   channelList.ClientRectangle.Contains(channelList.PointToClient(Cursor.Position));
        }

        private void SwitchToSelectedChannel()
        {
            SwitchToRow(channelList.SelectedIndex);
        }

        // A click on a channel's row, or Enter on it: that row, whichever
        // row is marked by now (the mark follows the radio, and the radio may
        // have moved between the button going down and coming up).
        private void SwitchToRow(int row)
        {
            LinkSnapshot now = Fresh();
            RadioStatus radio = (now != null) ? now.Radio : null;
            RadioZone z = SelectedZone();
            RadioChannel c = (row >= 0 && row < shownChannels.Count) ? shownChannels[row] : null;
            if (radio == null || z == null || c == null)
            {
                return;
            }
            if (channelList.SelectedIndex != row)
            {
                channelList.SelectedIndex = row;
            }
            // While it scans the radio is on a channel only for a moment, or
            // until the signal ends: switching to that very channel is how the
            // scan is ended there, and is passed on.
            bool scanning = now.Meter != null && now.Meter.Scanning;
            string key = WhereKey(z.Number, c.Number);
            if (whereAsked.From(WhereKey(radio)) == key && !scanning)
            {
                if (!selectsOut.ContainsKey(key))
                {
                    SayOutcome("The radio is on " + c.Name + " already.");
                }
                return;
            }
            SwitchTo(z, c, false);
        }

        // Asks the radio to go to a channel. fromBand: with a key of the
        // radio's panel, which says what came of it under the band.
        private void SwitchTo(RadioZone z, RadioChannel c, bool fromBand)
        {
            string key = WhereKey(z.Number, c.Number);
            if (!fromBand)
            {
                SayOutcome("Asking the radio to switch to " + c.Name + "...", Tone.Grey);
            }
            Queue<bool> asked;
            if (!selectsOut.TryGetValue(key, out asked))
            {
                asked = new Queue<bool>();
                selectsOut[key] = asked;
            }
            asked.Enqueue(fromBand);
            whereAsked.Set(key);
            AddDetail("Asking the radio to switch to zone " + z.Number.ToString(CultureInfo.InvariantCulture) + " (" + z.Name + "), channel " +
                c.Number.ToString(CultureInfo.InvariantCulture) + " (" + c.Name + ").");
            worker.Select(z.Number, c.Number);
        }

        // The channel-up and channel-down keys on the radio's panel: the next
        // channel, or the one before, of the zone picked on this page, and
        // round from the last to the first. The zone picked is the radio's
        // own unless another has been clicked here: then the first press
        // takes the radio into that zone.
        private void OnStepAsked(bool up)
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            RadioStatus radio = (now != null) ? now.Radio : null;
            if (radio == null)
            {
                return;
            }
            if (!radio.KnowsChannels)
            {
                SayScan("Changing channel from this program needs newer firmware on the radio: " + Connection.FirmwareNeeded + ".");
                return;
            }
            RadioZone z = SelectedZone();
            if (z == null && zones != null && zones.Count > 0)
            {
                // No zone picked: the radio's own, or the first.
                int own = zones.FindIndex(x => x.Number == radio.Zone);
                zoneList.SelectedIndex = (own >= 0) ? own : 0;
                z = SelectedZone();
            }
            List<RadioChannel> list = null;
            if (z == null || !channelsOf.TryGetValue(z.Number, out list))
            {
                EnsureChannels();
                ShowChannelsOfSelectedZone();
                SayScan("The radio's channels are still being read. Press the key again in a moment.");
                return;
            }
            if (list.Count == 0)
            {
                SayScan("The zone " + z.Name + " has no channels. Pick another zone on the Channel page.");
                return;
            }

            // From the channel last asked for, if the radio has not got there
            // yet: three quick presses are three channels.
            string from = whereAsked.From(WhereKey(radio));
            int number = 0;
            string prefix = z.Number.ToString(CultureInfo.InvariantCulture) + "/";
            if (from.StartsWith(prefix, StringComparison.Ordinal))
            {
                int.TryParse(from.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out number);
            }
            RadioChannel next = RadioChannel.Neighbour(list, number, up);
            bool scanning = now.Meter != null && now.Meter.Scanning;
            if (next == null || (next.Number == number && !scanning))
            {
                return; // a zone of one channel, and the radio is on it
            }
            SwitchTo(z, next, true);
        }

        private void OnSelectFinished(int zone, int channel, string result)
        {
            string key = WhereKey(zone, channel);
            bool fromBand = false;
            Queue<bool> asked;
            if (selectsOut.TryGetValue(key, out asked))
            {
                fromBand = asked.Dequeue();
                if (asked.Count == 0)
                {
                    selectsOut.Remove(key);
                }
            }
            string name = ChannelName(zone, channel);
            AddDetail("Switch to " + name + ": " + result + ".");
            if (result == "ok")
            {
                whereAsked.Answered(key);
                if (!fromBand)
                {
                    SayOutcome("The radio is now on " + name + ".", Tone.Green);
                }
                else
                {
                    SayScan(null);
                }
                return;
            }

            whereAsked.Refused(key);
            string why;
            if (result == "no such zone" || result == "no such channel")
            {
                ForgetChannels();
                EnsureChannels();
                why = "The radio's channels have changed since the list was read. The list is being read again: pick the channel again.";
            }
            else
            {
                why = WhyNot(result, "The radio is not connected, so it could not be switched.", "The radio did not switch: ");
            }
            SayFor(fromBand, why);
            UpdateChannelHeader();
            // The row clicked is not where the radio is: the mark goes back.
            FollowRadioInList(ConnectedRadio(), ScanMoving());
        }

        // What the radio's refusal means, with what to do about it.
        private static string WhyNot(string result, string lost, string otherwise)
        {
            switch (result)
            {
                case "menu open":
                    return "The radio has a menu open. Press Back on the radio until it shows the channel, then try again.";
                case "transmitting":
                    return "The radio is transmitting. Try again when it has finished.";
                case "sending":
                    return "The radio is sending a packet. Try again in a moment.";
                case "scanning":
                    return "The radio is scanning. Stop the scan with the STOP key at the top, then try again.";
                case "monitoring":
                    return "The radio's monitor button is held down. Let it go, then try again.";
                case "typing":
                    return "A number is being typed on the radio. Finish it there, or press Back on the radio, then try again.";
                case "no DMR":
                    return "This radio has no DMR: its firmware was loaded for FM only.";
                case "DMR":
                    return "A DMR channel has no squelch. The squelch is for FM and FMN.";
                case "bad request":
                    return "The radio did not understand that. Its firmware may be older than this program: see the Details page.";
                case "link lost":
                    return lost;
                case "no answer from the radio":
                    return "The radio did not answer. Check the cable, then try again.";
                default:
                    return otherwise + result + ".";
            }
        }

        // Said where the thing was asked: under the band for one of its keys,
        // at the foot of this page for something on the page.
        private void SayFor(bool fromBand, string text)
        {
            if (fromBand)
            {
                SayScan(text);
            }
            else
            {
                SayOutcome(text, Tone.Amber);
            }
        }

        // The link as it stands now, not as it stood at the last second:
        // null when the radio is not connected.
        private LinkSnapshot Fresh()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            return (s != null && s.State == LinkPhase.Connected && s.Radio != null) ? s : null;
        }

        // ------------------------------------------------------------------
        // The mode, the power, the squelch, and a frequency typed in

        // What a refusal for want of newer firmware says. True when the
        // radio can be asked.
        private bool CanSet(LinkSnapshot now, bool fromBand, string what)
        {
            if (now == null)
            {
                if (!fromBand)
                {
                    SayOutcome("The radio is not connected.", Tone.Amber);
                }
                return false;
            }
            if (!now.Radio.KnowsSettings)
            {
                SayFor(fromBand, "Changing " + what + " from this program needs newer firmware on the radio: the one that came with version 1.6 of this program, or later.");
                return false;
            }
            return true;
        }

        // A click on the mode on the radio's display: the next one round.
        private void OnModeAsked()
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            if (now != null && CanSet(now, true, "the mode"))
            {
                AskMode(RadioSettings.NextMode(modeAsked.From(now.Radio.ModeText)), true);
            }
        }

        private void AskMode(string mode, bool fromBand)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, fromBand, "the mode"))
            {
                UpdateTuneCard();
                return;
            }
            if (now.Meter != null && now.Meter.Scanning)
            {
                SayFor(fromBand, WhyNot("scanning", "", ""));
                UpdateTuneCard();
                return;
            }
            modeFromBand = fromBand;
            modeAsked.Set(mode);
            worker.Mode(mode);
            UpdateTuneCard();
        }

        // A click on the power on the radio's display: the radio's next
        // setting up, and from 40 W round to the lowest.
        private void OnPowerAsked()
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            if (now == null || !CanSet(now, true, "the power") || now.Meter == null)
            {
                return;
            }
            if (now.Meter.Scanning)
            {
                SayScan(WhyNot("scanning", "", ""));
                return;
            }
            int next = RadioSettings.NextPower(powerAsked.From(now.Meter.PowerMilliwatts));
            powerAsked.Set(next);
            worker.Power(next);
        }

        private void AskSquelch(int squelch)
        {
            LinkSnapshot now = Fresh();
            tuneSquelchText.ForeColor = Theme.Text;
            tuneSquelchText.Text = RadioSettings.SquelchText(squelch);
            if (!CanSet(now, false, "the squelch"))
            {
                UpdateTuneCard();
                return;
            }
            squelchAsked.Set(squelch);
            worker.Squelch(squelch);
        }

        // Enter in the frequency box, or the Tune button.
        private void TuneToTyped()
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, false, "the frequency"))
            {
                return;
            }
            long hz;
            if (!RadioSettings.TryParseFrequency(tuneBox.Text, out hz) || hz > int.MaxValue)
            {
                SayOutcome("Type a frequency in MHz, like 449.545, then press Tune.", Tone.Amber);
                tuneBox.Box.Focus();
                tuneBox.Box.SelectAll();
                return;
            }
            // In the mode this page shows, and with the squelch it shows.
            string mode = modeAsked.From(now.Radio.ModeText);
            if (!RadioSettings.IsMode(mode))
            {
                mode = RadioSettings.Modes[0];
            }
            int squelch = (mode != "DMR" && now.Radio.HasSquelch) ? tuneSquelch.Value : 0;
            tuneTyping = true; // the box keeps what was typed until the radio has answered
            SayOutcome("Tuning the radio to " + RadioSettings.FrequencyText(hz) + " MHz...", Tone.Grey);
            AddDetail("Asking the radio to tune its VFO to " + RadioSettings.FrequencyText(hz) + " MHz, " + mode + ".");
            worker.Tune(hz, mode, squelch);
        }

        private void OnSetFinished(string what, string value, string result)
        {
            bool ok = result == "ok";
            int number;
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);
            switch (what)
            {
                case Connection.SetMode:
                    if (ok)
                    {
                        modeAsked.Answered(value);
                        if (!modeFromBand)
                        {
                            RadioStatus on = ConnectedRadio();
                            bool vfo = on != null && on.IsVfo;
                            SayOutcome("The mode is now " + value + "." + (vfo ? "" : " The channel stored in the radio stays as it was."), Tone.Green);
                        }
                    }
                    else
                    {
                        modeAsked.Refused(value);
                        SayFor(modeFromBand, WhyNot(result, "The radio is not connected.", "The radio did not change the mode: "));
                    }
                    break;

                case Connection.SetPower:
                    if (ok)
                    {
                        powerAsked.Answered(number);
                    }
                    else
                    {
                        powerAsked.Refused(number);
                        SayScan(WhyNot(result, "The radio is not connected.", "The radio did not change the power: "));
                    }
                    break;

                case Connection.SetSquelch:
                    if (!ok)
                    {
                        squelchAsked.Refused(number);
                        SayOutcome(WhyNot(result, "The radio is not connected.", "The radio did not change the squelch: "), Tone.Amber);
                    }
                    else
                    {
                        squelchAsked.Answered(number);
                        if (outcomeShown)
                        {
                            SayResult(""); // what was said of the thing asked before is over
                        }
                    }
                    break;

                case Connection.SetTune:
                    long hz;
                    long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out hz);
                    string mhz = RadioSettings.FrequencyText(hz) + " MHz";
                    if (ok)
                    {
                        // The box keeps what was typed until the radio's own
                        // account shows the frequency: put back at once, it
                        // would show the old one for a moment. Not when
                        // something else has been typed there meanwhile:
                        // that stays as typed.
                        long inBox;
                        if (RadioSettings.TryParseFrequency(tuneBox.Text, out inBox) && inBox == hz)
                        {
                            tuneAwaitHz = hz;
                            tuneOkAt = Clock.Now;
                        }
                        SayOutcome("The radio is now on " + mhz + ", on its VFO. It transmits on the same frequency.", Tone.Green);
                    }
                    else if (result == "out of band")
                    {
                        SayOutcome("The radio cannot tune to " + mhz + ". It tunes from 127 to 178 MHz and from 380 to 564 MHz.", Tone.Amber);
                    }
                    else
                    {
                        SayOutcome(WhyNot(result, "The radio is not connected, so it could not be tuned.", "The radio did not tune: "), Tone.Amber);
                    }
                    break;
            }
            UpdateTuneCard();
        }

        // The card at the top as the radio stands: its frequency in the box
        // unless something is being typed there, its mode, its squelch.
        private void UpdateTuneCard()
        {
            if (tuneCard == null)
            {
                return;
            }
            LinkSnapshot now = Fresh();
            RadioStatus radio = (now != null) ? now.Radio : null;
            bool can = radio != null && radio.KnowsSettings;
            if (tuneBox.Enabled != can)
            {
                tuneBox.Enabled = can;
                tuneButton.Enabled = can;
                tuneMode.Enabled = can;
                tuneSquelch.Enabled = can;
            }

            // The frequency. What is being typed stays while the box has the
            // keyboard, or the Tune button beside it has (pressed with the
            // mouse it takes the keyboard before it is clicked, and a radio
            // that scans moves several times a second); left behind, it gives
            // way when the radio moves.
            long hz = (radio != null) ? radio.FrequencyHz : -1;
            if (tuneAwaitHz >= 0 && (hz == tuneAwaitHz || Clock.Now - tuneOkAt >= 2000))
            {
                tuneAwaitHz = -1;   // the radio shows what it was tuned to: the box is the radio's again
                tuneTyping = false;
            }
            if (hz != tuneRadioHz)
            {
                if (tuneBox.Box.Focused)
                {
                    tuneRadioHz = hz;
                }
                else if (!tuneButton.Focused)
                {
                    tuneRadioHz = hz;
                    tuneTyping = false;
                }
                // With the keyboard on the Tune button the move is not
                // forgotten: it counts when the keyboard has gone elsewhere.
            }
            if (!tuneTyping)
            {
                string shown = (radio != null && hz > 0) ? RadioSettings.FrequencyText(hz) : "";
                if (tuneBox.Text != shown)
                {
                    settingTune = true;
                    try
                    {
                        tuneBox.Text = shown;
                        if (tuneBox.Box.Focused)
                        {
                            // Someone has clicked into the box and not typed
                            // yet, while the radio moves (a scan): all of it
                            // selected, so that what is typed takes its place
                            // and does not go in front of it.
                            tuneBox.Box.SelectAll();
                        }
                    }
                    finally
                    {
                        settingTune = false;
                    }
                }
            }

            string mode = (radio != null) ? modeAsked.From(radio.ModeText) : "";
            tuneMode.Follow(Array.IndexOf(RadioSettings.Modes, mode));

            // The squelch: on FM. Dim on DMR, and with firmware that does not say it.
            bool squelched = can && radio.HasSquelch && mode != "DMR";
            if (!squelched)
            {
                squelchAsked.Clear();
            }
            tuneSquelch.Ready = squelched;
            if (squelched)
            {
                tuneSquelch.Follow(squelchAsked.From(radio.Squelch));
            }
            string figure = squelched ? RadioSettings.SquelchText(tuneSquelch.Value) : (can && mode == "DMR") ? NoSquelchText : "";
            Color ink = squelched ? Theme.Text : Theme.TextMuted;
            if (tuneSquelchText.ForeColor != ink)
            {
                tuneSquelchText.ForeColor = ink;
            }
            if (tuneSquelchText.Text != figure)
            {
                tuneSquelchText.Text = figure;
            }
        }

        private string ChannelName(int zone, int channel)
        {
            List<RadioChannel> list;
            if (channelsOf.TryGetValue(zone, out list))
            {
                RadioChannel c = list.Find(x => x.Number == channel);
                if (c != null)
                {
                    return c.Name;
                }
            }
            return "channel " + channel.ToString(CultureInfo.InvariantCulture);
        }

        // Once a second, and whenever the radio says it is somewhere else:
        // the card at the top, the note for older firmware, and the lists
        // with the radio's zone and channel marked in them.
        private void UpdateChannelHeader()
        {
            if (tuneCard == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            bool scanMoving = ScanMoving();
            string note = null;
            if (radio != null && !radio.KnowsChannels)
            {
                note = "Changing channel from this program needs the radio's firmware to be the KD7YCX Edition version 1.2 or later. " +
                       "The radio has an older one: see the Details page.";
            }
            else if (radio != null && !radio.KnowsSettings)
            {
                note = "The radio's firmware is older than this program. Setting the frequency, the mode, the power and the squelch from here " +
                       "needs the firmware that came with version 1.6 of this program, or later. Changing channel works as before.";
            }
            channelNote.Say(note ?? "", Tone.Amber);
            if (channelNote.Visible != (note != null))
            {
                channelNote.Visible = note != null;
                channelNoteGap.Visible = note != null;
            }
            UpdateTuneCard();

            // A list the radio did not send is asked for again.
            if (radio != null && radio.KnowsChannels && Clock.Now >= listRetryAt && !askingZones && askingChannelsOf == int.MinValue)
            {
                if (zones == null)
                {
                    EnsureChannels();
                }
                else
                {
                    RadioZone picked = SelectedZone();
                    if (picked != null && !channelsOf.ContainsKey(picked.Number))
                    {
                        ShowChannelsOfSelectedZone();
                    }
                    else
                    {
                        AskAllChannels();
                    }
                }
            }

            // The radio has gone to another zone (its own zone list, or a
            // channel of another zone picked here): the zone picked follows
            // it, so that channel up and down go on from where the radio is.
            if (radio != null && zones != null && !radio.IsVfo && radio.Zone != radioZoneSeen)
            {
                radioZoneSeen = radio.Zone;
                int at = zones.FindIndex(x => x.Number == radio.Zone);
                if (at >= 0 && at != zoneList.SelectedIndex && selectsOut.Count == 0)
                {
                    fillingZones = true;
                    try
                    {
                        zoneList.SelectedIndex = at;
                        zoneList.EnsureVisible(at);
                    }
                    finally
                    {
                        fillingZones = false;
                    }
                    ShowChannelsOfSelectedZone();
                }
            }

            // The radio changed channel (its knob, or this page): show where it is now.
            // While its scan moves the channel is another one every moment: the
            // lists are drawn once without a channel marked, and again when the
            // scan stops on one or ends.
            string where = (radio == null) ? "" : radio.Zone.ToString(CultureInfo.InvariantCulture) + "/" +
                (scanMoving ? "scan" : radio.Channel.ToString(CultureInfo.InvariantCulture));
            if (where != shownWhere)
            {
                shownWhere = where;
                zoneList.Reload();
                ShowChannelsOfSelectedZone();
                FollowRadioInList(radio, scanMoving);
            }
            // What was said of the last thing asked goes when the radio has
            // moved on from how that left it. How it left it is read a
            // moment after the words were said: the radio's own account of
            // the change comes just behind its answer.
            if (outcomeShown)
            {
                string sign = RadioSign(radio, scanMoving);
                if (outcomeSign == null)
                {
                    if (Clock.Now - outcomeAt >= OutcomeSettleMs)
                    {
                        outcomeSign = sign;
                    }
                }
                else if (sign != outcomeSign)
                {
                    SayResult("");
                }
            }
            UpdateChannelControls();
        }

        // The radio is on another channel: the row marked in the list goes
        // with it, and comes into view. No row is marked when the radio is
        // on none of them (its VFO, another zone, a scan on the move). Not
        // while a click here is still on its way to the radio (the row
        // clicked stays the one marked), and the list is not moved under a
        // pointer that is over it.
        private void FollowRadioInList(RadioStatus radio, bool scanMoving)
        {
            if (selectsOut.Count > 0)
            {
                return;
            }
            RadioZone z = SelectedZone();
            bool inList = radio != null && z != null && !scanMoving && !radio.IsVfo && z.Number == radio.Zone;
            int at = inList ? shownChannels.FindIndex(c => c.Number == radio.Channel) : -1;
            if (channelList.SelectedIndex != at)
            {
                channelList.SelectedIndex = at;
            }
            if (at < 0)
            {
                return;
            }
            if (!PointerOnChannelList())
            {
                channelList.EnsureVisible(at);
            }
        }

        private void UpdateChannelControls()
        {
            if (zoneList == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            bool can = radio != null && radio.KnowsChannels;
            zoneList.Enabled = can;
            channelList.Enabled = can;
        }
    }
}
