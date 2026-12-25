// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Channel page. At the top, the radio set by hand: a frequency to tune
// its VFO to, the mode (FMW, FMN, DMR) and the squelch of whatever it is on
// (README 4.2: TUNE, MODE, SQUELCH). Under that the radio's zones on the left
// and the channels of the one picked on the right: one click on a channel
// puts the radio on it, as its knob would (ZONES, CHANNELS, SELECT). The
// lists are read from the radio when it connects, and kept.
//
// Over the zones, three keys, APRS, DMR and FM: a second way to the channels.
// A lit key shows every channel of that kind the radio has, whatever zone it
// is in (they are All Channels' own, the zone picked while a key is lit). The
// lit key clicked again goes back to the zone that was picked; so does a
// click on a zone, to that zone.
//
// The same page answers for the keys and flags on the radio's panel in the
// band: channel up and down go through the channels of the zone picked here,
// and a click on the mode or the power there goes to the next one round.
//
// New, between the mode and the squelch, adds a channel or a zone to the
// radio's memory (NewForm; NEWCH, NEWZONE).
// A channel is deleted with Delete channel in its Edit window, a right-click
// on its row, or the Delete key (DELCH); its Edit window also sets the zones
// it is in. A zone is renamed or deleted with a double click or a right-click
// on it, or the Delete key (ZONENAME, DELZONE). Each delete asks first.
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
        private readonly int[] tuneRules = { -1, -1, -1, -1 };   // where the lines between the bar's groups are; -1 for none
        private bool tuneTwoRows;
        private TextLabel frequencyCaption;
        private TextLabel mhzCaption;
        private TextLabel modeCaption;
        private FlatButton stepUp;
        private FlatButton stepDown;
        private InputBox tuneBox;
        private FlatButton tuneButton;
        private Segmented tuneMode;
        private FlatButton newButton;
        private FlatButton watchButton;               // Channel Watch: lit while the radio watches a channel
        private int watchScanSeen;                    // Channel Watch's tone scans wanted at the last look, on watchScanChannel
        private int watchScanChannel;
        private bool watchScanWasRunning;             // a tone scan ran on the watched channel at the last look
        private long watchScanSentAt;                 // WATCH sent from the window: a scan dropped then was unticked, not found
        private bool toneScanIsWatch;                 // the tone scan followed is one of Channel Watch's: FollowWatchScan says what it found
        private NewForm newForm;                      // open while a zone or a channel is being added
        private string zoneToPick;                    // the zone to show once the zones are read again: where something was just added
        private string newSaid;                       // what was added, said again once the lists have been read again (the reading says its own words meanwhile)
        private bool newSaidAmber;                    // those words are why the radio refused (a delete), not what it did
        private ToolTip tuneTips;
        private InputBox channelSearch;
        private TextLabel channelCount;
        private Notice channelNote;
        private Panel channelNoteGap;
        private LegendStrip zonesLabel;
        private DataList zoneList;
        private Panel kindStrip;                      // over the zones: the three kind keys
        private readonly FlatButton[] kindKeys = new FlatButton[3];
        private static readonly string[] KindNames = { "APRS", "DMR", "FM" };
        private int channelKind = -1;                 // the kind key lit, an index of KindNames; -1 for none: the zone picked is shown whole
        private int shownKind = -1;                   // the kind the rows were found with
        private int zoneBeforeKind = int.MinValue;    // the zone gone back to when the lit key is let out: the one picked before, or where the radio has gone since
        private DataList channelList;
        private Notice channelResult;

        private List<RadioZone> zones;                // null until the radio has listed them
        private readonly Dictionary<int, List<RadioChannel>> channelsOf = new Dictionary<int, List<RadioChannel>>();
        private List<RadioChannel> shownChannels = new List<RadioChannel>();   // the rows of the channel list
        private List<RadioChannel> shownSource;       // the zone's channels, of which the rows are those the search finds; null for none
        private string shownSearch = "";              // the search the rows were found with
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
        private readonly Asked<int> slotAsked = new Asked<int>(windowClock);
        private readonly Asked<int> colourAsked = new Asked<int>(windowClock);
        private bool slotFromBand;
        private readonly Asked<int> squelchAsked = new Asked<int>(windowClock);
        private readonly Asked<long> shiftAsked = new Asked<long>(windowClock);      // the VFO's shift, Hz
        private readonly Asked<string> toneAsked = new Asked<string>(windowClock);   // the VFO's tones, "1000 0": sent, then waited for
        private long shiftSent;                       // the shift and tones the last TUNE from this page asked for
        private string toneSent;
        private string tuneOkWords;                   // what to say when the radio has done it; null for the words of a plain tuning
        private bool toneScanWasOn;                   // the radio was scanning for a tone at the last look
        private string toneScanTried;                 // the tone it was trying then
        private string tonesBefore = "0 0";           // its send and wait tones at the last look before the scan
        private int toneScanChannel;                  // the channel it was scanning on (RadioChannel.Number), 0 on the VFO
        private bool toneScanDcs;                     // the radio's scan tries the DCS codes after the PL tones (link 12)
        private bool toneScanInput;                   // the scan listens on the repeater's input: it finds the transmit tone only
        private bool toneScanOutput;                  // the scan is of the output alone: it finds the receive tone only (the tone menu's, firmware of link 21)
        private bool toneWantIn, toneWantOut;         // the tone menu's Scan ticks: scans that run or wait their turn, on toneWantChannel
        private int toneWantChannel;                  // RadioChannel.Number, 0 for the VFO
        private int toneFoundSeen = -1;               // RadioStatus.ToneFound at the last look; -1 before the first
        private long toneStopAskedAt;                 // the tone menu's Set ended a scan to start another: that end is no find, and takes no tick with it
        private bool channelsStale;                   // a tone was saved in a channel while the Edit window was open: read the lists again when it closes
        private string deleteAsked;                   // the name of the channel or zone a delete was asked for from the lists, until the radio answers
        private RadioChannel menuChannel;             // the channel a right-click opened the menu on: the mark may follow the radio elsewhere while the menu is open
        private RadioZone menuZone;                   // and the zone
        private string shiftSavedWords;               // the panel's Set on a channel, written with EDITCH: what to say when the radio has it
        // Changes of channel the radio has not answered yet, by the place asked
        // for: for each time it was asked, in that order, whether it was with
        // the band's keys. The link answers once for each time asked.
        private readonly Dictionary<string, Queue<bool>> selectsOut = new Dictionary<string, Queue<bool>>();
        private bool modeFromBand;                    // the last change of mode was asked on the radio's panel, not on this page
        private bool tuneFromBand;                    // the last tuning was asked with the figures on the radio's display, not on this page
        private long figuresHz = -1;                  // the frequency the figures on the display were clicked to; -1 for none
        private long figuresAt;                       // when the last figure was clicked
        private bool figuresSent;                     // the radio has been asked to tune to figuresHz
        private long figuresSentAt;
        private bool figuresWarned;                   // the band has said that the radio cannot tune to figuresHz
        private bool tuneTyping;                      // the frequency box holds what is being typed, not what the radio says
        private bool settingTune;                     // this page is writing in the box
        private long tuneRadioHz = -1;                // the radio's frequency when the box was last looked at
        private long tuneAwaitHz = -1;                // a frequency the radio has just said it tuned to, until it shows it
        private long tuneOkAt;                        // when it said so

        private const string NoChannelsText = "This zone has no channels.";
        private const int SkipColumn = 6;                 // the channel list's Scan-skip boxes

        private Panel BuildChannelPage()
        {
            channelPage = NewPage();
            channelPage.Padding = new Padding(S(10));

            // The bar at the top: the radio set by hand (a frequency, the
            // mode, the squelch), then the search through the channels and
            // how many there are. A narrow window puts the search on a
            // second row.
            tuneCard = new Card { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth * 2, BackColor = Theme.Legend, Fill = Theme.Legend };
            frequencyCaption = Words.Line("Frequency", Theme.SmallBold, Theme.Text);
            stepUp = new FlatButton { Icon = Glyph.ChevronUp, Height = StripKey, Width = StripKey, Compact = true, TabStop = false, AccessibleName = "Frequency up 0.01 MHz; with Shift, 0.1 MHz" };
            stepDown = new FlatButton { Icon = Glyph.ChevronDown, Height = StripKey, Width = StripKey, Compact = true, TabStop = false, AccessibleName = "Frequency down 0.01 MHz; with Shift, 0.1 MHz" };
            tuneBox = new InputBox { TabIndex = 0, Height = StripKey };
            tuneBox.Cue = "449.545";
            tuneBox.Box.MaxLength = 18;
            tuneBox.Box.AccessibleName = "Frequency in MHz";
            tuneBox.Box.Font = Theme.BodyBold;
            mhzCaption = Words.Line("MHz", Theme.Small, Theme.TextSoft);
            tuneButton = new FlatButton { Text = "Tune", Kind = ButtonKind.Primary, Height = StripKey, Compact = true, TabIndex = 1, AccessibleName = "Tune the radio to this frequency" };
            tuneButton.FitWidth();

            modeCaption = Words.Line("Mode", Theme.SmallBold, Theme.Text);
            tuneMode = new Segmented { TabIndex = 2, AccessibleName = "Mode", Compact = true };
            tuneMode.SetChoices(RadioSettings.Modes, 0);
            tuneMode.Follow(-1);
            newButton = new FlatButton { Text = "New", Icon = Glyph.Plus, Height = StripKey, Compact = true, TabIndex = 3, AccessibleName = "Add a channel or a zone to the radio" };
            newButton.FitWidth();
            newButton.Click += (s, e) => OpenNew();
            // No squelch and no time slot here: the radio's panel in the band
            // has both (the SQL knob, the TS flag on its glass), and the bar
            // fits in one row without them (the user, 16 December 2026: "remove
            // the squelch slider bar from this page to free up some header
            // space").
            tuneTips = new ToolTip();
            tuneTips.SetToolTip(stepUp, "Up 0.01 MHz. Shift-click: up 0.1 MHz.");
            tuneTips.SetToolTip(stepDown, "Down 0.01 MHz. Shift-click: down 0.1 MHz.");
            tuneTips.SetToolTip(newButton, "Add a channel or a zone to the radio's memory.");
            watchButton = new FlatButton { Text = "Channel Watch", Height = StripKey, Compact = true, TabIndex = 5, AccessibleName = "Channel Watch: the channel the radio goes to when a signal comes up on it" };
            watchButton.Lit = true; // as wide as it is with its lamp
            watchButton.Width = watchButton.WidthFor() + S(6);
            watchButton.Lit = false;
            watchButton.Click += (s, e) => OpenWatch();
            tuneTips.SetToolTip(watchButton, "The channel the radio goes to when a signal comes up on it.");
            channelSearch = new InputBox { Icon = Glyph.Search, Cue = "Search channels", Height = StripKey, EscapeClears = true, TabIndex = 6 };
            channelSearch.Box.AccessibleName = "Search the channels of the zone picked, by name or frequency";
            channelSearch.Box.TextChanged += (s, e) => ShowChannelsOfSelectedZone();
            channelCount = Words.Line("", Theme.Small, Theme.TextSoft);
            foreach (TextLabel words in new[] { frequencyCaption, mhzCaption, modeCaption })
            {
                words.Width = Theme.Measure(words.Text, words.Font).Width + S(4);
            }
            tuneCard.Controls.AddRange(new Control[] { frequencyCaption, stepUp, stepDown, tuneBox, mhzCaption, tuneButton, modeCaption, tuneMode, newButton, watchButton, channelSearch, channelCount });
            tuneCard.Resize += (s, e) => PlaceTuneBar();
            tuneCard.Paint += (s, e) =>
            {
                int edge = Theme.EdgeWidth;
                foreach (int x in tuneRules)
                {
                    if (x >= 0)
                    {
                        Theme.Fill(e.Graphics, Theme.LineStrong, new Rectangle(x, edge + (StripHigh - StripKey) / 2, edge, StripKey));
                    }
                }
                if (tuneTwoRows)
                {
                    Theme.Hairline(e.Graphics, Theme.Line, edge, edge + StripHigh, tuneCard.Width - edge * 2);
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
            stepUp.Click += (s, e) => StepFrequency(1);
            stepDown.Click += (s, e) => StepFrequency(-1);
            tuneMode.SelectedIndexChanged += (s, e) =>
            {
                if (tuneMode.SelectedIndex >= 0)
                {
                    AskMode(RadioSettings.Modes[tuneMode.SelectedIndex], false);
                }
            };

            channelNote = new Notice { Dock = DockStyle.Top, Visible = false, Font = Theme.Body };
            channelNoteGap = Gap(DockStyle.Top, S(8));
            channelNoteGap.Visible = false;

            // Left: the zones, and how many.
            var left = new Card { Dock = DockStyle.Left, Width = S(250) };
            zonesLabel = new LegendStrip { Text = "Zones" };
            zoneList = new DataList
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                AccessibleName = "Zones",
                KeepSelection = true,   // a click under the last zone must not leave no zone picked
                RowHeight = S(34),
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
                    LetKindOut(); // a zone clicked: that zone, whole
                    ShowChannelsOfSelectedZone();
                }
            };
            zoneList.AccessibleDescription = "Click a zone to see its channels, double-click it to rename or delete it";
            zoneList.RowDoubleClicked += OpenZoneRow;
            zoneList.RowDelete += row => AskDeleteZone(ZoneAt(row));
            ContextMenuStrip zoneMenu = Menus.Make();
            Menus.Add(zoneMenu, "Rename this zone...", () => OpenZoneEdit(menuZone));
            Menus.Add(zoneMenu, "Delete this zone...", () => AskDeleteZone(menuZone));
            zoneMenu.Opening += (s, e) =>
            {
                // Not for All Channels: it is the radio's own list of every channel.
                menuZone = ZoneAt(zoneList.SelectedIndex);
                e.Cancel = menuZone == null || menuZone.Number == AllChannelsZone();
            };
            zoneList.ContextMenuStrip = zoneMenu;
            zoneList.RowClicked += row =>
            {
                // All Channels clicked while a kind key is lit: it is the zone
                // picked already, and is now shown whole.
                if (channelKind >= 0)
                {
                    LetKindOut();
                    ShowChannelsOfSelectedZone();
                }
            };

            // Over the zones, the kind keys: every channel of one kind,
            // whatever zone it is in (PickKind).
            kindStrip = new Panel { Dock = DockStyle.Top, Height = StripHigh, BackColor = Theme.Legend, TabIndex = 0 };
            for (int i = 0; i < kindKeys.Length; i++)
            {
                int kind = i;
                kindKeys[i] = new FlatButton { Text = KindNames[i], Height = StripKey, Compact = true, TabIndex = i, AccessibleName = "Show every " + KindNames[i] + " channel in the radio" };
                kindKeys[i].Click += (s, e) => PickKind(kind);
                tuneTips.SetToolTip(kindKeys[i], "Every " + KindNames[i] + " channel in the radio, whatever zone it is in.\nClick it again to go back to the zone.");
                kindStrip.Controls.Add(kindKeys[i]);
            }
            kindStrip.Resize += (s, e) =>
            {
                // Three of one width, across the strip.
                int pad = StripPad, gap = S(6);
                int w = (kindStrip.Width - pad * 2 - gap * 2) / 3;
                for (int i = 0; i < kindKeys.Length; i++)
                {
                    kindKeys[i].SetBounds(pad + i * (w + gap), (StripHigh - Theme.EdgeWidth - StripKey) / 2, w, StripKey);
                }
                kindStrip.Invalidate();
            };
            kindStrip.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, kindStrip.Height - Theme.EdgeWidth, kindStrip.Width);
            zoneList.TabIndex = 1;
            left.Controls.Add(zoneList);
            left.Controls.Add(zonesLabel);
            left.Controls.Add(kindStrip);

            // Right: the channels of the zone picked. One click on a channel
            // puts the radio on it; with the keyboard, the arrows and Enter.
            Card right = FillCard();
            channelList = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Channels",
                AccessibleDescription = "Click a channel to switch the radio to it, double-click it to edit it",
                EmptyGlyph = Glyph.Radio,
                OneClick = true,
                RowHeight = S(34),
            };
            channelList.Add("Name", S(250)).Keep = true;
            // The eight are 1,064 wide, a little over the list in a window of
            // the size the program opens at (1,300 wide since the Tone column
            // came), where all but the name and the boxes are made a little
            // narrower to fit. Each is as wide as its heading and its
            // tag need in a small window at 150%, where capitals take most room.
            channelList.Add("Frequency (MHz)", S(166), right: true);
            channelList.Add("Offset", S(100), right: true);
            ListColumn tone = channelList.Add("Tone", S(130));
            tone.Tip = "PL: the tone sent with your voice, which opens a repeater.\nRX: the tone this radio waits for before it lets a signal be heard.\nboth: the same tone is sent and waited for.";
            channelList.Add("Mode", S(80));
            channelList.Add("APRS", S(84));
            ListColumn skip = channelList.Add("Scan-skip", S(104));
            skip.Tick = skip.Keep = true;
            skip.Tip = "Tick to leave this channel out of the radio's scan,\nso it is not heard or recorded while scanning. Untick to scan it again.";
            skip.HeadTip = "Ticked channels are left out when the radio scans.\nThe radio keeps this in its channel memory, in every zone the channel is in.";
            ListColumn power = channelList.Add("Transmit power", S(150), fill: true);
            power.Tip = "The power this channel transmits at.\nMaster: the power set on the radio itself, with its power keys.\nDouble-click a channel to change it.";
            channelList.CellAt = ChannelCell;
            channelList.CellClicked += (row, column) =>
            {
                if (column == SkipColumn)
                {
                    ToggleSkip(row);
                }
            };
            channelList.LookAt = row => new RowLook { Tone = IsCurrentChannel(row) ? Tone.Lit : Tone.None };
            channelList.RowClicked += SwitchToRow;
            channelList.RowActivated += SwitchToRow;
            channelList.RowDoubleClicked += OpenEdit;   // the first click has put the radio on it
            channelList.RowDelete += row => AskDeleteChannel(ChannelAt(row));
            ContextMenuStrip channelMenu = Menus.Make();
            Menus.Add(channelMenu, "Edit this channel...", () => OpenEditOf(menuChannel, SelectedZone()));
            Menus.Add(channelMenu, "Delete this channel...", () => AskDeleteChannel(menuChannel));
            channelMenu.Opening += (s, e) =>
            {
                menuChannel = ChannelAt(channelList.SelectedIndex);
                e.Cancel = menuChannel == null;
            };
            channelList.ContextMenuStrip = channelMenu;
            right.Controls.Add(channelList);

            // Under the lists: what came of the last thing asked on this page.
            // Its room is always there, so that the rows above do not move
            // when it speaks; words that need more lines take them from the
            // lists' lower edge.
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = S(30), BackColor = Theme.Page };
            channelResult = new Notice { Plain = true, Tone = Tone.None };
            EventHandler place = (s, e) =>
            {
                channelResult.Width = Math.Max(S(80), bottom.Width - S(4));
                channelResult.Fit();
                channelResult.Location = new Point(S(2), S(6));
                int need = Math.Max(S(30), channelResult.Bottom + S(2));
                if (bottom.Height != need)
                {
                    bottom.Height = need;
                }
            };
            bottom.Resize += place;
            channelResult.TextChanged += place;
            bottom.Controls.Add(channelResult);

            channelPage.Controls.Add(right);
            channelPage.Controls.Add(Gap(DockStyle.Left, S(8)));
            channelPage.Controls.Add(left);
            channelPage.Controls.Add(bottom);
            channelPage.Controls.Add(Gap(DockStyle.Top, S(8)));
            channelPage.Controls.Add(channelNoteGap);
            channelPage.Controls.Add(channelNote);
            channelPage.Controls.Add(Gap(DockStyle.Top, S(8)));
            channelPage.Controls.Add(tuneCard);
            TabOrder(tuneCard, left, right);
            pageFocus[channelPage] = zoneList;
            return channelPage;
        }

        // The bar at the top, in one row when it all fits; else Channel
        // Watch, the search and the count go on a second row.
        private void PlaceTuneBar()
        {
            if (tuneCard == null)
            {
                return;
            }
            int edge = Theme.EdgeWidth, pad = StripPad, key = StripKey, gap = S(12);
            int countWidth = Theme.Measure("888 of 888 channels", Theme.Small).Width + S(4);
            int searchWidth = S(170);
            int x = edge + pad;
            int steps = StripKey * 2 + S(2) + S(6);
            int fixedPart = frequencyCaption.Width + S(6) + steps + S(96) + S(6) + mhzCaption.Width + S(6) + tuneButton.Width + gap * 2 +
                            modeCaption.Width + S(6) + tuneMode.Width + gap * 2 + newButton.Width;
            int searchPart = gap * 2 + watchButton.Width + S(8) + searchWidth + S(10) + countWidth;
            bool twoRows = x + fixedPart + searchPart + pad + edge > tuneCard.Width;
            int want = StripHigh * (twoRows ? 2 : 1) + edge * 2;
            tuneTwoRows = twoRows;
            if (tuneCard.Height != want)
            {
                tuneCard.Height = want; // placed again by the Resize this raises
                return;
            }
            int y = edge + (StripHigh - key) / 2;
            frequencyCaption.SetBounds(x, y, frequencyCaption.Width, key);
            stepUp.SetBounds(frequencyCaption.Right + S(6), y, key, key);
            stepDown.SetBounds(stepUp.Right + S(2), y, key, key);
            tuneBox.SetBounds(stepDown.Right + S(6), y, S(96), key);
            mhzCaption.SetBounds(tuneBox.Right + S(6), y, mhzCaption.Width, key);
            tuneButton.Location = new Point(mhzCaption.Right + S(6), y);
            tuneRules[0] = tuneButton.Right + gap;
            x = tuneRules[0] + gap;
            modeCaption.SetBounds(x, y, modeCaption.Width, key);
            tuneMode.Location = new Point(modeCaption.Right + S(6), y);
            tuneRules[1] = tuneMode.Right + gap;
            newButton.Location = new Point(tuneRules[1] + gap, y);
            tuneRules[2] = -1;
            int searchLeft, searchY;
            if (twoRows)
            {
                tuneRules[3] = -1;
                searchLeft = edge + pad;
                searchY = y + StripHigh;
            }
            else
            {
                tuneRules[3] = newButton.Right + gap;
                searchLeft = tuneRules[3] + gap;
                searchY = y;
            }
            watchButton.Location = new Point(searchLeft, searchY);
            channelSearch.SetBounds(watchButton.Right + S(8), searchY, searchWidth, key);
            channelCount.SetBounds(channelSearch.Right + S(10), searchY, countWidth, key);
            tuneCard.Invalidate();
        }

        // No channel is "on now" while the radio's scan moves: it is on
        // another one every moment.
        private bool IsCurrentChannel(int row)
        {
            RadioStatus radio = ConnectedRadio();
            RadioZone z = SelectedZone();
            return row >= 0 && row < shownChannels.Count && !ScanMoving() &&
                   RadioAmongRows(radio, z) && shownChannels[row].Number == radio.Channel;
        }

        // The radio is on one of the rows only when it is in the zone they
        // are of. Under a kind key the rows are channels of every zone, and a
        // channel has one number in all of them: the radio is on one of the
        // rows in whatever zone it is.
        private bool RadioAmongRows(RadioStatus radio, RadioZone z)
        {
            return radio != null && z != null && (z.Number == radio.Zone || (channelKind >= 0 && !radio.IsVfo));
        }

        private static bool IsOfKind(RadioChannel c, int kind)
        {
            return (kind == 0) ? c.HasAprs : (kind == 1) ? !c.IsFm : (kind == 2) ? c.IsFm : true;
        }

        // A kind key clicked. Not lit: it is lit in place of any other, and
        // All Channels is the zone picked, its rows the channels of that
        // kind; a click on one takes the radio there. Lit: let out, and the
        // zone picked before is shown again, or the one the radio has been
        // taken to since.
        private void PickKind(int kind)
        {
            RadioStatus radio = ConnectedRadio();
            bool on = kind != channelKind;
            if (on && channelKind < 0)
            {
                RadioZone was = SelectedZone();
                zoneBeforeKind = (was != null) ? was.Number : int.MinValue;
            }
            channelKind = on ? kind : -1;
            ShowKindKeys();
            if (zones == null || zones.Count == 0)
            {
                EnsureChannels(); // All Channels is picked when the zones are read (OnZonesListed)
                return;
            }
            int go = zones.Count - 1;
            if (!on)
            {
                go = zones.FindIndex(z => z.Number == zoneBeforeKind);
                if (go < 0 && radio != null)
                {
                    go = zones.FindIndex(z => z.Number == radio.Zone);
                }
                if (go < 0)
                {
                    go = zoneList.SelectedIndex;
                }
            }
            fillingZones = true;
            try
            {
                zoneList.SelectedIndex = go;
                zoneList.EnsureVisible(go);
            }
            finally
            {
                fillingZones = false;
            }
            ShowChannelsOfSelectedZone();
        }

        private void LetKindOut()
        {
            if (channelKind >= 0)
            {
                channelKind = -1;
                ShowKindKeys();
            }
        }

        private void ShowKindKeys()
        {
            for (int i = 0; i < kindKeys.Length; i++)
            {
                if (kindKeys[i] != null && kindKeys[i].Lit != (i == channelKind))
                {
                    kindKeys[i].Lit = i == channelKind;
                    kindKeys[i].Invalidate();
                }
            }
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
                    return new Cell { Text = c.ToneText, Soft = true };
                case 4:
                    return new Cell { Text = c.ModeText, Tag = c.IsFm ? Tone.Grey : Tone.Teal };
                case 5:
                    return c.HasAprs ? new Cell { Text = "APRS", Tag = Tone.Blue } : default(Cell);
                case SkipColumn:
                    return new Cell { Ticked = c.Skip };
                default:
                    if (c.RxOnly)
                    {
                        return new Cell { Text = "Receive only", Tag = Tone.Grey };
                    }
                    return c.HasPower ? new Cell { Text = c.PowerText, Soft = c.Power == "radio" } : default(Cell);
            }
        }

        // The words at the foot of the page, about the lists: being read,
        // not sent, empty. "" takes away whatever is said there.
        private void SayResult(string text, Tone tone = Tone.None)
        {
            ApiHears(text);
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
            ApiHears(text);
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
            LetKindOut();
            ForgetChannels();
            selectsOut.Clear();
            whereAsked.Clear();
            modeAsked.Clear();
            powerAsked.Clear();
            slotAsked.Clear();
            colourAsked.Clear();
            squelchAsked.Clear();
            radioZoneSeen = int.MinValue;
            tuneTyping = false;
            tuneAwaitHz = -1;
            deleteAsked = null;
            DmrGoForget();   // a radio put where a DMR station was heard, or back: the link that was asked is gone
            dmrBackTo = null;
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
            if (zoneToPick != null)
            {
                // Where a zone or a channel was just added: shown, whatever
                // zone the radio is on.
                int added = (zoneToPick == "All Channels") ? list.Count - 1 : list.FindLastIndex(z => z.Name == zoneToPick);
                pick = (added >= 0) ? added : pick;
                zoneToPick = null;
            }
            if (channelKind >= 0 && list.Count > 0)
            {
                pick = list.Count - 1; // a kind key is lit: its channels are All Channels' own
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
            UpdateChannelCounts();
            ShowChannelsOfSelectedZone();
        }

        private RadioZone SelectedZone()
        {
            int i = zoneList.SelectedIndex;
            return (zones != null && i >= 0 && i < zones.Count) ? zones[i] : null;
        }

        private void ClearChannelRows()
        {
            shownSource = null;
            shownChannels = new List<RadioChannel>();
            channelList.RowCount = 0;
            channelList.EmptyText = "";
            UpdateChannelCounts();
        }

        // A channel the search finds: its name has the words in it, or its
        // frequency starts with them ("146.82", "446").
        private static bool ChannelMatches(RadioChannel c, string search)
        {
            return c.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   c.RxText.StartsWith(search, StringComparison.Ordinal);
        }

        // How many zones, over the list of them; how many channels the zone
        // picked has and how many of them the search and the kind key lit
        // leave, beside the search.
        private void UpdateChannelCounts()
        {
            if (zonesLabel == null)
            {
                return;
            }
            zonesLabel.Count = (zones == null) ? "" : Count(zones.Count, "zone", "zones");
            string text = "";
            if (shownSource != null)
            {
                text = (shownSearch.Length == 0 && shownKind < 0) ? Count(shownSource.Count, "channel", "channels")
                     : shownChannels.Count.ToString("N0", CultureInfo.CurrentCulture) + " of " + Count(shownSource.Count, "channel", "channels");
            }
            if (channelCount.Text != text)
            {
                channelCount.Text = text;
            }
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
            if (newSaid != null && askingChannelsOf == int.MinValue)
            {
                SayOutcome(newSaid, newSaidAmber ? Tone.Amber : Tone.Green);
                newSaid = null;
                newSaidAmber = false;
            }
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
            bool sameList = ReferenceEquals(list, shownSource);
            int selected = (was != null && sameList) ? was.Number : -1;
            string search = (channelSearch != null) ? channelSearch.Text.Trim() : "";
            int kind = channelKind;
            bool sameRows = sameList && search == shownSearch && kind == shownKind;

            shownSource = list;
            shownSearch = search;
            shownKind = kind;
            if (sameRows)
            {
                // The same rows: the list is only drawn again.
            }
            else
            {
                shownChannels = (search.Length == 0 && kind < 0) ? list
                              : list.FindAll(c => IsOfKind(c, kind) && (search.Length == 0 || ChannelMatches(c, search)));
                channelList.ForgetPress(); // a button held down on a row that was there is not a click on the one there now
            }
            List<RadioChannel> rows = shownChannels;
            channelList.EmptyText = (list.Count > 0 && rows.Count == 0) ? NoMatchText(z, search) : "";
            channelList.RowCount = rows.Count;
            channelList.SelectedIndex = (selected >= 0) ? rows.FindIndex(c => c.Number == selected) : -1;
            channelList.Reload();
            if (selected == -1 && RadioAmongRows(radio, z) && !ScanMoving() && !PointerOnChannelList())
            {
                // Nothing picked: bring the channel the radio is on into view.
                channelList.EnsureVisible(rows.FindIndex(c => c.Number == radio.Channel));
            }
            if (list.Count == 0)
            {
                SayResult(NoChannelsText);
            }
            UpdateChannelCounts();
            UpdateChannelControls();
        }

        // In the empty list when the search finds nothing in the zone picked:
        // and how many it would find in All Channels, when that is not the
        // zone picked and its channels have been read.
        private string NoMatchText(RadioZone z, string search)
        {
            if (channelKind >= 0)
            {
                return (search.Length == 0) ? "The radio has no " + KindNames[channelKind] + " channels."
                                            : "No " + KindNames[channelKind] + " channel in the radio matches \"" + search + "\".";
            }
            string text = "No channel in " + ((z != null) ? z.Name : "this zone") + " matches \"" + search + "\".";
            List<RadioChannel> all;
            int allZone = AllChannelsZone();
            if (z != null && z.Number != allZone && channelsOf.TryGetValue(allZone, out all))
            {
                int found = all.FindAll(c => ChannelMatches(c, search)).Count;
                if (found > 0)
                {
                    text += " " + zones[zones.Count - 1].Name + " has " + Count(found, "that matches", "that match") + ": pick it in the list of zones.";
                }
            }
            return text;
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

        // The Scan key scans the zone picked on this page. That is the radio's
        // own unless another has been clicked here: then the radio is taken
        // to that zone's first channel before the scan is asked for, and from
        // its VFO as well. The user had clicked a zone, pressed Scan, and
        // seen the zone the radio was still in scanned. False when the scan
        // is not to be started now: a sentence says why.
        private bool GoToPickedZoneForScan(RadioStatus radio)
        {
            RadioZone z = SelectedZone();
            if (z == null || z.Number == radio.Zone || !radio.KnowsChannels)
            {
                return true; // the zone the radio is in
            }
            List<RadioChannel> list;
            if (!channelsOf.TryGetValue(z.Number, out list))
            {
                EnsureChannels();
                ShowChannelsOfSelectedZone();
                SayScan("The radio's channels are still being read. Press Scan again in a moment.");
                return false;
            }
            if (list.Count < 2)
            {
                SayScan("The zone " + z.Name + " has fewer than two channels to scan. Pick another zone on the Channel page.");
                return false;
            }
            SwitchTo(z, list[0], true);
            return true;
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
            // While the radio scans, the two keys are the way its scan goes:
            // upwards or downwards from here, and on from a channel it has
            // stopped on, which stays in the scan (what Continue did). Older
            // firmware knows no way: it goes on when stopped, as Continue.
            if (radio.KnowsScan && now.Meter != null && now.Meter.Scanning)
            {
                if (radio.KnowsScanWay)
                {
                    worker.Scan(up ? Connection.ScanUp : Connection.ScanDown);
                }
                else if (now.Meter.ScanStopped && !radio.IsVfo)
                {
                    worker.Scan(Connection.ScanContinue);
                }
                else
                {
                    SayScan("Setting which way the scan goes needs newer firmware on the radio: " + Connection.FirmwareForInput + ".");
                }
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
            if (channelKind >= 0)
            {
                // Under a kind key the two keys go through the channels of that kind.
                int kind = channelKind;
                list = list.FindAll(c => IsOfKind(c, kind));
                if (list.Count == 0)
                {
                    SayScan("The radio has no " + KindNames[kind] + " channels. Pick a zone on the Channel page.");
                    return;
                }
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
            else if (channelKind >= 0 && from.IndexOf('/') >= 0)
            {
                // In another zone: the channel has the same number there.
                int.TryParse(from.Substring(from.IndexOf('/') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out number);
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
            if (SatSelectFinished(zone, channel, result))
            {
                return;   // Back on the Satellites page: said there
            }
            if (WaterSelectFinished(zone, channel, result))
            {
                return;   // a click on the Waterfall page, or its Back: said there
            }
            if (MapBackFinished(0, zone, channel, result) || MapChannelFinished(zone, channel, result))
            {
                return;   // Back or Tune radio on the Maps page: said there
            }
            if (DmrSelectFinished(zone, channel, result))
            {
                return;   // the radio put where a DMR station was heard, or its Back: said under the band
            }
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
                    return "The radio is scanning. Stop the scan with the lit SCAN key at the top, then try again.";
                case "monitoring":
                    return "The radio's monitor button is held down. Let it go, then try again.";
                case "typing":
                    return "A number is being typed on the radio. Finish it there, or press Back on the radio, then try again.";
                case "no DMR":
                    return "This radio has no DMR: its firmware was loaded for FM only.";
                case "DMR":
                    return "A DMR channel has no squelch. The squelch is for FMW and FMN.";
                case "bad request":
                    return "The radio did not understand that. Its firmware may be older than this program: see the Details page.";
                case "crossband":
                    return RadioSaidNo(result);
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

        // A click on the time slot on the radio's display: the other one.
        private void OnSlotAsked()
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            if (now != null && CanSet(now, true, "the time slot") && now.Radio.Slot > 0)
            {
                AskSlot(3 - slotAsked.From(now.Radio.Slot), true);
            }
        }

        private void AskSlot(int slot, bool fromBand)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, fromBand, "the time slot") || now.Radio.Slot == 0)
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
            slotFromBand = fromBand;
            slotAsked.Set(slot);
            worker.Slot(slot);
            UpdateTuneCard();
        }

        // A click on the colour code on the radio's display: one up, or down
        // with Shift, 15 round to 0 and 0 round to 15.
        private void OnColourCodeAsked(bool down)
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            if (now == null || !CanSet(now, true, "the colour code") || now.Radio.ColourCode < 0)
            {
                return;
            }
            if (now.Meter != null && now.Meter.Scanning)
            {
                SayScan(WhyNot("scanning", "", ""));
                return;
            }
            int next = (colourAsked.From(now.Radio.ColourCode) + (down ? 15 : 1)) % 16;
            colourAsked.Set(next);
            worker.ColourCode(next);
        }

        // A figure of the frequency on the radio's display clicked: it counts
        // up one, or down with Shift, 9 round to 0 and 0 round to 9, without
        // carrying into the figure before it. The display shows the new
        // frequency at once; the radio is tuned to it when the clicks pause
        // (SettleFigures), which ends its scan and leaves it on its VFO.
        private const int FiguresPauseMs = 700;

        private void OnFigureAsked(long place, bool down)
        {
            LinkSnapshot now = Fresh();
            if (now == null || place <= 0 || !CanSet(now, true, "the frequency"))
            {
                return;
            }
            long hz = (figuresHz >= 0) ? figuresHz : now.Radio.FrequencyHz;
            int digit = (int)(hz / place % 10);
            int next = (digit + (down ? 9 : 1)) % 10;
            hz += (next - digit) * place;
            figuresHz = hz;
            figuresAt = Clock.Now;
            figuresSent = false;
            figuresWarned = false;
            header.ShowTyped(hz);
        }

        // 25 times a second: the radio tuned to the clicked figures once the
        // clicks have paused, and the display given back to the radio once
        // it is on them. A frequency the radio cannot tune to stays on the
        // display for more clicks, and is said why; after six seconds without
        // a click it goes.
        private void SettleFigures(LinkSnapshot s, bool connected)
        {
            if (figuresHz < 0)
            {
                return;
            }
            if (!connected)
            {
                ForgetFigures();
                return;
            }
            long quiet = Clock.Now - figuresAt;
            if (figuresSent)
            {
                if (s.Radio.FrequencyHz == figuresHz || Clock.Now - figuresSentAt >= 2000)
                {
                    ForgetFigures();
                }
                return;
            }
            if (quiet < FiguresPauseMs)
            {
                return;
            }
            if (!RadioSettings.CanTune(figuresHz))
            {
                if (!figuresWarned)
                {
                    figuresWarned = true;
                    SayScan("The radio cannot tune to " + RadioSettings.FrequencyText(figuresHz) + " MHz. It tunes from 127 to 178 MHz and from 380 to 564 MHz.");
                }
                if (quiet >= 6000)
                {
                    ForgetFigures();
                }
                return;
            }
            string mode = modeAsked.From(s.Radio.ModeText);
            if (!RadioSettings.IsMode(mode))
            {
                mode = RadioSettings.Modes[0];
            }
            int squelch = (mode != "DMR" && s.Radio.HasSquelch) ? s.Radio.Squelch : 0;
            figuresSent = true;
            figuresSentAt = Clock.Now;
            tuneFromBand = true;
            if (figuresWarned)
            {
                SayScan(null);
            }
            long txHz;
            string txTone, rxTone;
            VfoExtras(s.Radio, figuresHz, out txHz, out txTone, out rxTone);
            NoteVfoTune(s.Radio, figuresHz, txHz, txTone, rxTone);
            AddDetail("Asking the radio to tune its VFO to " + RadioSettings.FrequencyText(figuresHz) + " MHz, " + mode +
                      ((txHz != 0) ? ", transmitting on " + RadioSettings.FrequencyText(txHz) + " MHz" : "") + " (the figures on its display).");
            worker.Tune(figuresHz, mode, squelch, txHz, txTone, rxTone);
        }

        private void ForgetFigures()
        {
            figuresHz = -1;
            figuresSent = false;
            figuresWarned = false;
            header.ShowTyped(-1);
        }

        // The arrows before the frequency: 0.01 MHz up or down from what the
        // box shows, 0.1 MHz with Shift held, and the radio tuned to it at once.
        private void StepFrequency(int direction)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, false, "the frequency"))
            {
                return;
            }
            long hz;
            if (!RadioSettings.TryParseFrequency(tuneBox.Text, out hz) || hz <= 0)
            {
                hz = now.Radio.FrequencyHz;
            }
            long step = ((Control.ModifierKeys & Keys.Shift) != 0) ? 100000 : 10000;
            hz += direction * step;
            if (hz <= 0 || hz > int.MaxValue)
            {
                return;
            }
            settingTune = true;
            try
            {
                tuneBox.Text = RadioSettings.FrequencyText(hz);
            }
            finally
            {
                settingTune = false;
            }
            TuneToTyped();
        }

        private void AskSquelch(int squelch)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, false, "the squelch"))
            {
                UpdateTuneCard();
                return;
            }
            squelchAsked.Set(squelch);
            worker.Squelch(squelch);
        }

        // ------------------------------------------------------------------
        // The squelch on the radio's panel: the SQL key and the knob over it

        // What the SQL key closes the squelch to again: the last squelch
        // the radio had that was not open, and until one is seen the radio's
        // own usual 45%.
        private int squelchKept = 10;

        // The squelch is open because the SQL key opened it: the knob stays
        // where it was, dim, as the place the key goes back to. Open because
        // the knob was turned right down, or found open, the knob is at
        // nought.
        private bool squelchOpenedByKey;

        // Twenty-five times a second: the SQL key and its knob follow the radio.
        private void ShowSquelch(LinkSnapshot s, bool connected)
        {
            RadioStatus radio = connected ? s.Radio : null;
            bool known = radio != null && radio.KnowsSettings;
            bool can = known && radio.HasSquelch;
            int squelch = can ? squelchAsked.From(radio.Squelch) : 0;
            bool on = can && squelch > RadioSettings.SquelchMin;
            if (on)
            {
                squelchKept = squelch;
                squelchOpenedByKey = false;
            }
            int shown = on ? squelch : (squelchOpenedByKey || !can) ? squelchKept : RadioSettings.SquelchMin;
            header.SetSquelch(known, can, on, shown - RadioSettings.SquelchMin);
        }

        // The SQL key: the squelch opened, so that the radio hears
        // everything, or closed again to what it was. True when the press
        // went to the radio.
        private bool OnSquelchKeyAsked()
        {
            LinkSnapshot now = Fresh();
            RadioStatus radio = (now != null) ? now.Radio : null;
            if (radio == null)
            {
                return false;
            }
            if (!radio.KnowsSettings)
            {
                SayScan("Setting the squelch from this program needs newer firmware on the radio: " + Connection.FirmwareNeeded + ".");
                return false;
            }
            if (!radio.HasSquelch)
            {
                SayScan("A DMR channel has no squelch. The squelch is for FMW and FMN.");
                return false;
            }
            bool on = squelchAsked.From(radio.Squelch) > RadioSettings.SquelchMin;
            squelchOpenedByKey = on;
            AskSquelch(on ? RadioSettings.SquelchMin : squelchKept);
            return true;
        }

        // The squelch knob: 0 (open) to 20 (100%), 5% a step.
        private void OnSquelchTurned(int steps)
        {
            squelchOpenedByKey = false;
            AskSquelch(RadioSettings.SquelchMin + Math.Max(0, Math.Min(RadioSettings.SquelchMax - RadioSettings.SquelchMin, steps)));
        }

        // The offset and the tones on the radio's display, clicked: two
        // boxes to type them in (ShiftTonePanel), under the line clicked,
        // with a Scan key that has the radio find a repeater's tone. What is
        // set goes to the radio at once: on the VFO by tuning it again to the
        // frequency it is on with the offset and the tones together; on a
        // stored channel by writing the channel (EDITCH), everything else of
        // it as the radio has it. The display shows the change: as for the
        // mode, only a refusal is put in words.
        private bool VfoSettable(LinkSnapshot now)
        {
            return now != null && now.Radio.IsVfo && RadioDisplay.ShiftSettable(now.Radio);
        }

        // The stored channel the radio is on, with what EDITCH needs to write
        // it again; null on the VFO, or when it is not in the lists read.
        private RadioChannel ChannelSettable(LinkSnapshot now)
        {
            if (now == null || now.Radio.IsVfo || !RadioDisplay.ShiftSettable(now.Radio))
            {
                return null;
            }
            RadioChannel c = FindChannel(now.Radio.Channel);
            return (c != null && c.HasDetails) ? c : null;
        }

        private string ModeToTune(RadioStatus radio)
        {
            string mode = modeAsked.From(radio.ModeText);
            return RadioSettings.IsMode(mode) ? mode : RadioSettings.Modes[0];
        }

        private void OnOffsetAsked(Rectangle line)
        {
            OpenShiftTone(line, false);
        }

        private void OnToneAsked(Rectangle line)
        {
            OpenShiftTone(line, true);
        }

        private void OpenShiftTone(Rectangle line, bool toneFirst)
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            string what = toneFirst ? "the tone" : "the offset";
            if (!CanSet(now, true, what))
            {
                return;
            }
            RadioChannel channel = ChannelSettable(now);
            if (!VfoSettable(now) && channel == null)
            {
                SayVfoOnly(now);
                return;
            }
            // While a tone scan runs the radio reports the tone it is trying:
            // the boxes show the tones as they were before it, and the scan's
            // tick is on, with that of one still waiting its turn.
            RadioStatus radio = now.Radio;
            bool scanning = radio.ToneScanning;
            bool here = toneWantChannel == (radio.IsVfo ? 0 : radio.Channel);
            bool scanIn = scanning ? (radio.ToneSide == "in" || (radio.ToneSide.Length == 0 && toneScanInput) || (here && toneWantIn)) : false;
            bool scanOut = scanning ? (radio.ToneSide == "out" || (radio.ToneSide.Length == 0 && !toneScanInput) || (here && toneWantOut)) : false;
            string[] before = tonesBefore.Split(' ');
            Point at = new Point(line.Left, line.Bottom + S(4));
            if (channel != null)
            {
                // As the radio has the channel now: its screen's copy, which is the stored one.
                string tx = scanning ? before[0] : (radio.TxTone.Length > 0) ? radio.TxTone : "0";
                string rx = scanning ? before[1] : (radio.RxTone.Length > 0) ? radio.RxTone : "0";
                ShiftTonePanel.Open(header, at, channel.RxHz, radio.ShiftHz, tx, rx, channel.IsFm, radio.IsFm, scanIn, scanOut, radio.Talkaround, toneFirst,
                                    (shift, txTone, rxTone, wantIn, wantOut, talk) => ApplyTones(channel, shift, txTone, rxTone, wantIn, wantOut, talk));
                return;
            }
            string[] tones = scanning ? before : TonesNow(radio);
            bool fm = ModeToTune(radio) != "DMR";
            ShiftTonePanel.Open(header, at, radio.FrequencyHz, shiftAsked.From(radio.ShiftHz), tones[0], tones[1], fm, true, scanIn, scanOut, radio.Talkaround, toneFirst,
                                (shift, txTone, rxTone, wantIn, wantOut, talk) => ApplyTones(null, shift, txTone, rxTone, wantIn, wantOut, talk));
        }

        // The tone menu's Set, on a stored channel (c) or the VFO (null): the
        // offset and the two tones as typed, when they are not what the radio
        // has, and the scans ticked. A tone scan that runs is stopped first
        // when anything is to be written, or when it is not the one to run
        // now: of two ticked, the output's runs first, the input's when that
        // has found its tone (FollowToneScan). Unticked and Set, a scan is
        // dropped. Talk around is switched on the radio when its tick is not
        // as the radio has it, after the offset: on the VFO, tuning it again
        // ends talk around, so there it is asked for again. The requests go to
        // the radio one after the other.
        private void ApplyTones(RadioChannel c, long shift, string tx, string rx, bool wantIn, bool wantOut, bool talk)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, true, "the tones"))
            {
                return;
            }
            RadioStatus radio = now.Radio;
            if (c != null && (radio.IsVfo || radio.Channel != c.Number))
            {
                SayScan("The radio has moved off " + c.Name + ". Click the offset or the tone again.");
                return;
            }
            if (c == null && !VfoSettable(now))
            {
                SayVfoOnly(now);
                return;
            }
            bool fm = (c != null) ? c.IsFm : ModeToTune(radio) != "DMR";
            bool scanning = radio.ToneScanning;
            string[] had = scanning ? tonesBefore.Split(' ') : (c != null) ? new[] { radio.TxTone, radio.RxTone } : TonesNow(radio);
            long hadShift = (c != null) ? radio.ShiftHz : shiftAsked.From(radio.ShiftHz);
            bool changed = shift != hadShift || (fm && (tx != had[0] || rx != had[1]));
            bool runsIn = scanning && (radio.ToneSide == "in" || (radio.ToneSide.Length == 0 && toneScanInput));
            bool runsOut = scanning && !runsIn;
            bool first = wantOut ? runsOut : wantIn ? runsIn : false; // the scan to run now is the one running

            toneWantIn = fm && wantIn;
            toneWantOut = fm && wantOut;
            toneWantChannel = (c != null) ? c.Number : 0;
            if (scanning && (changed || !first))
            {
                AddDetail("Asking the radio to end its scan for a tone.");
                worker.Scan(Connection.ScanStop);
                scanning = false;
                toneStopAskedAt = Clock.Now; // ended from here: the ticks stay (FollowToneScan)
            }
            if (changed)
            {
                tonesBefore = tx + " " + rx;
                if (c != null)
                {
                    SaveChannelShiftAndTones(c, shift, tx, rx);
                }
                else
                {
                    AskShiftAndTones(shift, tx, rx);
                }
            }
            if (talk != radio.Talkaround || (talk && changed))
            {
                AskTalkaround(talk);
            }
            if (!scanning && (toneWantIn || toneWantOut))
            {
                StartSideScan(!toneWantOut);
            }
            else if (!scanning)
            {
                toneScanChannel = 0; // none runs, none is to start
                toneScanInput = false;
                toneScanOutput = false;
            }
        }

        // The panel's Talk around tick: the radio's own talkaround, on or off.
        // It transmits on the frequency it listens on, a repeater's output,
        // until it is switched off or the radio is on another channel. The
        // display says it (TALK AROUND, where the offset is); only a refusal
        // is put in words.
        private void AskTalkaround(bool on)
        {
            LinkSnapshot now = Fresh();
            if (now == null || now.Radio == null)
            {
                return;
            }
            if (!now.Radio.KnowsTalkaround)
            {
                if (on)
                {
                    SayScan("Talk around from this program needs newer firmware on the radio: " + Connection.FirmwareForTalkaround + ".");
                }
                return;
            }
            AddDetail("Asking the radio to switch talk around " + (on ? "on" : "off") + ".");
            worker.Talkaround(on);
        }

        private void OnTalkaroundFinished(string value, string result)
        {
            switch (result)
            {
                case "ok":
                    break;
                case "simplex":
                    SayScan("The radio listens and transmits on one frequency here. Talk around is for a channel with an offset, a repeater.");
                    break;
                case "out of band":
                    SayScan("The radio may not transmit on the frequency it listens on here, so it cannot talk around.");
                    break;
                case "menu open":
                    SayScan("The radio has a menu open. Press Back on the radio until it shows the channel, then try again.");
                    break;
                case "transmitting":
                    SayScan("The radio is transmitting. Try again when it has finished.");
                    break;
                case "link lost":
                    SayScan("The radio is not connected.");
                    break;
                default:
                    SayScan("The radio did not switch talk around: " + result + ".");
                    break;
            }
        }

        // One of the tone menu's scans: of the output, for the tone the
        // repeater sends, or of the input, for the tone stations send it.
        private void StartSideScan(bool input)
        {
            LinkSnapshot now = Fresh();
            if (now == null)
            {
                return;
            }
            RadioStatus radio = now.Radio;
            toneScanChannel = radio.IsVfo ? 0 : radio.Channel;
            toneScanDcs = radio.KnowsDcsScan;
            toneScanInput = input;
            toneScanOutput = !input && radio.KnowsToneSides;
            long inputHz = radio.FrequencyHz + ((toneWantChannel == 0) ? shiftAsked.From(radio.ShiftHz) : radio.ShiftHz);
            AddDetail("Asking the radio to scan the " + (input ? "input, " + RadioSettings.FrequencyText(inputHz) : "output, " + RadioSettings.FrequencyText(radio.FrequencyHz)) +
                      " MHz, for its tone" + (radio.IsVfo ? "" : " on " + radio.ChannelName) + ".");
            worker.ToneScanSide(input, inputHz);
        }

        // The API's offset and tone (docs/api.md), one tone with or without
        // tone squelch: the tone sent, and waited for as well with squelch.
        private void AskChannelShiftAndTone(RadioChannel c, long shift, string tone, bool squelch)
        {
            SaveChannelShiftAndTones(c, shift, tone, squelch ? tone : "0");
        }

        private void AskShiftAndTone(long shift, string tone, bool squelch)
        {
            AskShiftAndTones(shift, tone, squelch ? tone : "0");
        }

        // The panel's Set on a stored channel: the channel written again with
        // the offset and the tones typed, the rest of it as the radio has it.
        private void SaveChannelShiftAndTones(RadioChannel c, long shift, string tone, string rxTone)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, true, "the offset"))
            {
                return;
            }
            if (now.Radio.IsVfo || now.Radio.Channel != c.Number)
            {
                SayScan("The radio has moved off " + c.Name + ". Click the offset or the tone again.");
                return;
            }
            var ch = new NewChannel
            {
                Number = c.Number,
                Name = c.Name,
                RxHz = c.RxHz,
                TxHz = c.RxHz + shift,
                Mode = c.ModeText,
                TxTone = c.IsFm ? tone : "0",
                RxTone = c.IsFm ? rxTone : "0",
                ColourCode = c.ColourCode,
                Slot = c.Slot,
                TalkGroup = c.TalkGroup,
                TgList = c.TgList,
            };
            string problem = ch.Problem();
            if (problem != null)
            {
                SayScan(problem);
                return;
            }
            string offsetWords = (shift == 0) ? "simplex" : "offset " + RadioChannel.Offset(0, shift);
            string toneWords = !c.IsFm ? "" : ", " + TonesInWords(ch.TxTone, ch.RxTone);
            shiftSavedWords = c.Name + " is saved in the radio: " + offsetWords + toneWords + ".";
            AddDetail("Asking the radio to save " + c.Name + " with " + offsetWords + toneWords + ".");
            worker.EditChannel(ch);
        }

        // The radio's answer to the panel's Set on a channel.
        private void OnChannelShiftSaved(string result)
        {
            string words = shiftSavedWords;
            shiftSavedWords = null;
            if (result != "ok")
            {
                SayScan(ChannelWriteRefusal(result));
                return;
            }
            AddDetail(words);
            SayScan(words);
            ReadChannelsAgain(words);
        }

        private static string ChannelWriteRefusal(string result)
        {
            switch (result)
            {
                case "transmitting":
                    return "The radio is transmitting. Try again when it has finished.";
                case "menu open":
                    return "The radio has a menu open. Press Back on the radio until it shows the channel, then try again.";
                case "typing":
                    return "Figures are half typed on the radio. Press Back on the radio, then try again.";
                case "no such channel":
                    return "The radio does not have that channel any more.";
                case "out of band":
                    return "The radio cannot use that frequency.";
                case "write failed":
                    return "The radio could not write its memory. Try again.";
                case "link lost":
                    return "The radio is not connected.";
                default:
                    return "The radio did not save the channel: " + result + ".";
            }
        }

        // The channel list read again, to show what the radio now has; the
        // words said once it is read. While the Edit window is open, when it closes.
        private void ReadChannelsAgain(string words)
        {
            if (newForm != null)
            {
                channelsStale = true;
                return;
            }
            RadioZone z = SelectedZone();
            zoneToPick = (z != null) ? z.Name : null;
            ForgetChannels();
            EnsureChannels();
            if (words != null)
            {
                newSaid = words;
                SayOutcome(words, Tone.Green);
            }
        }

        private string[] TonesNow(RadioStatus radio)
        {
            string[] t = toneAsked.From(radio.TxTone + " " + radio.RxTone).Split(' ');
            return (t.Length == 2) ? t : new[] { t[0], "0" };
        }

        // The two tones as a sentence says them: each by name, or off.
        private static string TonesInWords(string tx, string rx)
        {
            return "input tone " + ((tx == "0") ? "off" : RadioChannel.ToneWords(tx, "0")) + ", output tone " + ((rx == "0") ? "off" : RadioChannel.ToneWords(rx, "0"));
        }

        private void AskShiftAndTones(long shift, string tone, string rx)
        {
            LinkSnapshot now = Fresh();
            if (!CanSet(now, true, "the offset") || !VfoSettable(now))
            {
                return;
            }
            RadioStatus radio = now.Radio;
            long hz = radio.FrequencyHz;
            long tx = hz + shift;
            if (!RadioSettings.CanTune(tx))
            {
                SayScan("The radio cannot transmit on " + RadioSettings.FrequencyText(tx) + " MHz. It tunes from 127 to 178 MHz and from 380 to 564 MHz.");
                return;
            }
            string mode = ModeToTune(radio);
            bool fm = mode != "DMR";
            shiftAsked.Set(shift);
            shiftSent = shift;
            toneSent = null;
            if (fm)
            {
                toneAsked.Set(tone + " " + rx);
                toneSent = tone + " " + rx;
            }
            tuneFromBand = true;
            tuneOkWords = null;
            AddDetail("Asking the radio to set its VFO's offset to " + ((shift == 0) ? "simplex" : RadioChannel.Offset(0, shift)) + " on " + RadioSettings.FrequencyText(hz) + " MHz" +
                      (fm ? ", " + TonesInWords(tone, rx) : "") + ".");
            worker.Tune(hz, mode, 0, (shift != 0) ? tx : 0, fm ? tone : null, fm ? rx : null);
            header.Invalidate();
        }

        // The panel's Scan, or the Edit window's (ToneScanAfterEdit): the radio
        // listens for each PL tone in turn, then each DCS code (firmware of
        // link 12 on), and stops on the one a signal it
        // hears sends, which it then sends and waits for; on a stored channel
        // it writes that tone into the channel. The display shows the tones
        // going by. Null when asked, or why not.
        private string AskToneScan(bool fromEdit, long inputHz = 0)
        {
            LinkSnapshot now = Fresh();
            if (now == null)
            {
                return "The radio is not connected.";
            }
            if (!fromEdit && !CanSet(now, true, "the tone"))
            {
                return null;
            }
            toneScanChannel = now.Radio.IsVfo ? 0 : now.Radio.Channel;
            toneScanDcs = now.Radio.KnowsDcsScan;
            toneScanInput = inputHz != 0;
            toneScanOutput = false;
            toneWantIn = toneWantOut = false; // not one of the tone menu's
            AddDetail("Asking the radio to scan for the tone on " + (now.Radio.IsVfo ? "" : now.Radio.ChannelName + ", ") +
                      (toneScanInput ? "its input, " + RadioSettings.FrequencyText(inputHz) : RadioSettings.FrequencyText(now.Radio.FrequencyHz)) + " MHz.");
            worker.ToneScan(inputHz);
            return null;
        }

        // Why the Edit window's Scan cannot run now, or null: the radio
        // must be on the channel edited, on FM, and not scanning for a tone.
        private string ToneScanProblem(RadioChannel c)
        {
            LinkSnapshot now = Fresh();
            if (now == null)
            {
                return "The radio is not connected.";
            }
            if (now.Radio.IsVfo || now.Radio.Channel != c.Number)
            {
                return "The radio is not on " + c.Name + ". Close this window, click " + c.Name + " in the list, and try again.";
            }
            if (!now.Radio.IsFm)
            {
                return "The radio is on DMR. A tone scan is for FM.";
            }
            if (now.Radio.ToneScanning)
            {
                return "The radio is scanning for a tone already. Press the lit SCAN key at the top to end it first.";
            }
            return null;
        }

        // The Edit window has closed for its Scan: the scan asked for, its
        // progress and what it finds told on this page.
        private void ToneScanAfterEdit(RadioChannel c, long inputHz)
        {
            string why = ToneScanProblem(c) ?? AskToneScan(true, inputHz);
            if (why != null)
            {
                SayScan(why);
            }
        }

        private void OnToneScanFinished(string result)
        {
            string words;
            switch (result)
            {
                case "ok" when toneScanOutput:
                    words = "Scanning the output for the tone the repeater sends" + (toneScanDcs ? ": every PL tone, then every DCS code" : "") +
                            ". The tones move on only while the repeater is on the air. The radio stops on the tone it hears and " +
                            ((toneScanChannel != 0) ? "saves it in the channel as the output tone" : "waits for it from then on") + "; the input tone stays as it is." +
                            (toneWantIn ? " Then it scans the input." : "") + " Press the lit SCAN key to end it.";
                    break;
                case "ok" when toneScanInput && toneScanChannel == 0:
                    words = "Scanning the input for the tone stations send" + (toneScanDcs ? ": every PL tone, then every DCS code" : "") +
                            ". The tones move on only while a station is on the air there. The radio stops on the tone it hears and sends it from then on; the output tone stays as it is. Press the lit SCAN key to end it.";
                    break;
                case "ok" when toneScanInput:
                    words = "Listening on the repeater's input for the tone stations send it" + (toneScanDcs ? ": every PL tone, then every DCS code" : "") +
                            ". The tones move on only while a station is on the air there. It stops on the tone it hears and saves it in the channel as the transmit tone. Press the lit SCAN key to end it.";
                    break;
                case "ok":
                    words = "Listening for the tone" + (toneScanDcs ? ": every PL tone, then every DCS code" : "") +
                            ". The radio tries the tones only while a station is on the air: have someone key up the repeater, or wait for a signal. It stops on the tone it hears" +
                            ((toneScanChannel != 0) ? " and saves it in the channel" : "") + ". Press SCAN to stop.";
                    break;
                case "bad request":
                    words = "Scanning for a tone from here needs newer firmware on the radio: " + Connection.FirmwareForToneScan + ".";
                    break;
                case "not FM":
                    words = "A tone scan is for FM. Click the mode on the radio's display to set FM first.";
                    break;
                case "not VFO":
                    words = "The firmware on the radio scans for a tone only on the VFO. Flash the newer build to scan on a stored channel.";
                    break;
                case "APRS channel":
                    words = "This is an APRS channel: the radio sends no tone on it. A tone scan is for voice channels.";
                    break;
                case "zone empty":
                    words = "The zone the radio is on has no channels.";
                    break;
                case "out of band":
                    words = "The radio cannot use this channel's frequency.";
                    break;
                case "input out of band":
                    words = "The radio cannot listen on the input frequency: it is outside the radio's bands.";
                    break;
                case "scanning":
                    words = "The radio is scanning. Press SCAN to stop it, then try again.";
                    break;
                case "typing":
                    words = "Figures are half typed on the radio. Press Back on the radio, then try again.";
                    break;
                case "menu open":
                    words = "The radio has a menu open. Press Back on the radio until it shows the frequency, then try again.";
                    break;
                case "transmitting":
                    words = "The radio is transmitting. Try again when it has finished.";
                    break;
                case "link lost":
                    words = "The radio is not connected.";
                    break;
                default:
                    words = "The radio did not scan for the tone: " + result + ".";
                    break;
            }
            if (result != "ok")
            {
                toneWantIn = toneWantOut = false; // refused: nothing runs, nothing waits
            }
            SayScan(words);
        }

        // What became of the tone scan: started, refused, ended. Called
        // with each look at the radio, so that the end is said once.
        private void FollowToneScan(RadioStatus radio)
        {
            bool scanning = radio != null && radio.ToneScanning;
            // Firmware of link 21 counts the tones its scans find: a scan
            // that has ended with the count moved found its tone, and one
            // that ended without was stopped. Older firmware is read from
            // the tones it is left with.
            bool counts = radio != null && radio.KnowsToneSides;
            bool counted = counts && toneFoundSeen >= 0 && radio.ToneFound != toneFoundSeen;
            if (radio != null)
            {
                toneFoundSeen = counts ? radio.ToneFound : -1;
            }
            if (radio != null && !scanning && !toneScanWasOn)
            {
                tonesBefore = radio.TxTone + " " + radio.RxTone;
            }
            if (scanning)
            {
                toneScanTried = radio.RxTone;
                if (radio.ToneSide.Length > 0)
                {
                    // The radio's own word for the scan that runs (link 21).
                    toneScanInput = radio.ToneSide == "in";
                    toneScanOutput = !toneScanInput;
                }
                if (!toneScanWasOn && toneScanChannel == 0 && !radio.IsVfo)
                {
                    toneScanChannel = radio.Channel; // started at the radio, or by Channel Watch
                    toneScanIsWatch = radio.WatchScan != 0 && radio.Channel == radio.WatchChannel;
                }
            }
            else if (toneScanWasOn && radio != null && toneScanIsWatch)
            {
                // One of Channel Watch's: FollowWatchScan says what it found.
                toneScanTried = null;
                toneScanChannel = 0;
                toneScanInput = false;
                toneScanOutput = false;
                toneScanIsWatch = false;
            }
            else if (toneScanWasOn && radio != null)
            {
                // Found: the radio stops on a tone and sends it too. The scan
                // steps faster than INFO comes (250 ms), so the tone found may
                // not be the last one seen tried; stopped first, the tones are
                // as before it.
                // On the input, the tone found is the one sent only; on the
                // output alone, the one waited for only.
                bool found = counts ? counted
                    : toneScanInput
                    ? radio.TxTone != "0" && (radio.TxTone != tonesBefore.Split(' ')[0] || radio.TxTone == toneScanTried)
                    : radio.RxTone != "0" && radio.RxTone == radio.TxTone &&
                      ((radio.TxTone + " " + radio.RxTone) != tonesBefore || radio.RxTone == toneScanTried);
                bool channel = toneScanChannel != 0 && !radio.IsVfo && radio.Channel == toneScanChannel;
                string foundTone = toneScanOutput ? radio.RxTone : radio.TxTone;
                string toneWords = found ? RadioChannel.ToneWords(foundTone, "0") : null;
                string sameAs = found ? VoiceChannel.DcsSameAs(foundTone) : "";
                if (sameAs.Length > 0)
                {
                    // A code found is named upright; a station may call it by its inverted name.
                    toneWords += " (on the air the same as " + RadioChannel.ToneWords(sameAs, "0") + ")";
                }
                // The tone menu's ticks: the scan that found its tone is done
                // and the other, if ticked, starts now. A scan ended any other
                // way (the SCAN key, a key at the radio, another channel) takes
                // both ticks with it, unless the menu's own Set ended it.
                bool menu = (toneWantIn || toneWantOut) && toneWantChannel == (radio.IsVfo ? 0 : radio.Channel);
                bool endedHere = toneStopAskedAt != 0 && Clock.Now - toneStopAskedAt < 3000;
                toneStopAskedAt = 0;
                if (found && menu)
                {
                    if (toneScanInput)
                    {
                        toneWantIn = false;
                    }
                    else
                    {
                        toneWantOut = false;
                    }
                }
                else if (!endedHere)
                {
                    toneWantIn = toneWantOut = false;
                }
                bool next = found && menu && (toneWantIn || toneWantOut);
                if (found)
                {
                    string name = (radio.ChannelName.Length > 0) ? radio.ChannelName : "the channel";
                    string saved = channel ? ", saved in " + name : "";
                    string words;
                    if (toneScanOutput)
                    {
                        words = "Found the output tone: " + toneWords + saved + ". The speaker opens only for signals that send it. The input tone is as it was" +
                                ((radio.TxTone == "0" && !next) ? ": off. If the repeater takes the same tone, click the tone and type it under Input." : ".");
                    }
                    else if (toneScanInput)
                    {
                        words = channel
                            ? "Found the tone on the input: " + toneWords + ", saved in " + name + " as the transmit tone. The radio sends it with your voice; the receive tone is as it was."
                            : "Found the input tone: " + toneWords + ". The radio now sends it with your voice; the output tone is as it was.";
                    }
                    else
                    {
                        words = channel
                            ? "Found the tone: " + toneWords + ", saved in " + name + ". The radio sends it with your voice, and its speaker opens only for signals that send it."
                            : "Found the tone: " + toneWords + ". The radio now sends it with your voice, and its speaker opens only for signals that send it.";
                    }
                    if (next)
                    {
                        words += " Now scanning the " + (toneWantOut ? "output." : "input.");
                    }
                    AddDetail("The radio found the tone " + toneWords + (toneScanInput ? " on the input" : toneScanOutput ? " on the output" : "") + (channel ? " and saved it in " + name : "") + ".");
                    SayScan(words);
                    if (channel)
                    {
                        ReadChannelsAgain(words);
                    }
                }
                toneScanTried = null;
                if (found || !endedHere)
                {
                    // Not after the menu's own stop: what it set for the scan it starts next stands.
                    toneScanChannel = 0;
                    toneScanInput = false;
                    toneScanOutput = false;
                }
                if (next)
                {
                    StartSideScan(!toneWantOut);
                }
            }
            toneScanWasOn = scanning;
        }

        // Channel Watch's tone scans, with each look at the radio: a scan no
        // longer wanted, dropped as a tone scan on the watched channel ended
        // and not by the window's Save, found its tone and wrote it to the
        // channel. Said, and the channel list read again to show it.
        private void FollowWatchScan(RadioStatus radio)
        {
            if (radio == null || !radio.KnowsWatch)
            {
                return;
            }
            bool onIt = !radio.IsVfo && radio.Channel == radio.WatchChannel && radio.WatchChannel != 0;
            int dropped = (radio.WatchChannel == watchScanChannel) ? (watchScanSeen & ~radio.WatchScan) : 0;
            if (dropped != 0 && onIt && watchScanWasRunning && Clock.Now - watchScanSentAt > 3000)
            {
                string name = (radio.ChannelName.Length > 0) ? radio.ChannelName : "the watched channel";
                // While the input's scan runs, the tones the radio reports are the ones it tries: the list, read again, has the one saved.
                bool told = !radio.ToneScanning;
                string words = ((dropped & 1) != 0)
                    ? "Channel Watch found the output tone of " + name + (told ? ": " + RadioChannel.ToneWords(radio.RxTone, "0") : "") + ", saved as its receive tone."
                    : "Channel Watch found the input tone of " + name + (told ? ": " + RadioChannel.ToneWords(radio.TxTone, "0") : "") + ", saved as its transmit tone.";
                if ((radio.WatchScan & 2) != 0)
                {
                    words += " Now scanning the input.";
                }
                AddDetail(words);
                SayScan(words);
                ReadChannelsAgain(words);
            }
            watchScanSeen = radio.WatchScan;
            watchScanChannel = radio.WatchChannel;
            watchScanWasRunning = onIt && radio.ToneScanning;
        }

        // A click on the offset or the tones while they cannot be set from here.
        private void SayVfoOnly(LinkSnapshot now)
        {
            if (now == null || !now.Radio.KnowsSettings)
            {
                return; // CanSet has said why
            }
            if (!now.Radio.KnowsVfoSettings || !now.Radio.KnowsRepeater)
            {
                SayScan("Setting the offset and the tone from here needs newer firmware on the radio: " + Connection.FirmwareForVfoSettings + ".");
            }
            else if (!now.Radio.IsVfo && !now.Radio.KnowsNew)
            {
                SayScan("Changing a stored channel from here needs newer firmware on the radio: " + Connection.FirmwareForNew + ".");
            }
            else if (!now.Radio.IsVfo)
            {
                // The lists have not been read yet, or the channel is not in them.
                string name = (now.Radio.ChannelName.Length > 0) ? now.Radio.ChannelName : "this channel";
                SayScan("The Channel page is still reading the radio's channels. Click the offset or the tone of " + name + " again in a moment.");
                EnsureChannels();
            }
        }

        // What goes with a frequency the VFO is tuned to from this page or
        // the display's figures: its offset while it stays on the band, and
        // its tones (left out: kept). From a channel, or to another band, the
        // VFO starts afresh: simplex, no tone. Firmware that does not say
        // them is sent neither, as before: simplex, its tones kept.
        private void VfoExtras(RadioStatus radio, long toHz, out long txHz, out string txTone, out string rxTone)
        {
            txHz = 0;
            txTone = null;
            rxTone = null;
            if (!radio.KnowsVfoSettings || !radio.KnowsRepeater)
            {
                return;
            }
            bool sameBand = (radio.FrequencyHz < 300000000) == (toHz < 300000000);
            if (!radio.IsVfo || !sameBand)
            {
                txTone = "0";
                rxTone = "0";
                return;
            }
            long shift = RadioSettings.KeptShift(radio.FrequencyHz, shiftAsked.From(radio.ShiftHz), toHz);
            txHz = (shift != 0) ? toHz + shift : 0;
        }

        // The VFO's settings once tuned so, as the radio will say them: for
        // the bar at once, and the words when it is done.
        private string NoteVfoTune(RadioStatus radio, long hz, long txHz, string txTone, string rxTone)
        {
            string mhz = RadioSettings.FrequencyText(hz) + " MHz";
            if (!radio.KnowsVfoSettings || !radio.KnowsRepeater)
            {
                return "The radio is now on " + mhz + ", on its VFO. It transmits on the same frequency.";
            }
            long shift = (txHz != 0) ? txHz - hz : 0;
            string tones = (txTone != null) ? txTone + " " + rxTone : toneAsked.From(radio.TxTone + " " + radio.RxTone);
            shiftAsked.Set(shift);
            shiftSent = shift;
            toneSent = null;
            if (txTone != null)
            {
                toneAsked.Set(tones);
                toneSent = tones;
            }
            string[] t = tones.Split(' ');
            string toneWords = RadioChannel.ToneWords(t[0], (t.Length > 1) ? t[1] : "0");
            string where = (shift == 0) ? "It transmits on the same frequency" : "It transmits on " + RadioSettings.FrequencyText(txHz) + " MHz (" + RadioChannel.Offset(0, shift) + ")";
            return "The radio is now on " + mhz + ", on its VFO. " + where + ((toneWords.Length > 0 && ModeToTune(radio) != "DMR") ? ", with " + toneWords + "." : ".");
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
            int squelch = SquelchForTune(now.Radio, mode);
            tuneTyping = true; // the box keeps what was typed until the radio has answered
            tuneFromBand = false;
            long txHz;
            string txTone, rxTone;
            VfoExtras(now.Radio, hz, out txHz, out txTone, out rxTone);
            tuneOkWords = NoteVfoTune(now.Radio, hz, txHz, txTone, rxTone);
            SayOutcome("Tuning the radio to " + RadioSettings.FrequencyText(hz) + " MHz...", Tone.Grey);
            AddDetail("Asking the radio to tune its VFO to " + RadioSettings.FrequencyText(hz) + " MHz, " + mode +
                      ((txHz != 0) ? ", transmitting on " + RadioSettings.FrequencyText(txHz) + " MHz" : "") + ".");
            worker.Tune(hz, mode, squelch, txHz, txTone, rxTone);
            UpdateTuneCard();
        }

        // The Scan-skip box of a channel's row: the channel left out of the
        // radio's scan, or put back. The box changes at once, and goes back
        // if the radio refuses. The radio writes it to its channel memory,
        // so it holds in every zone the channel is in, and after a restart.
        private void ToggleSkip(int row)
        {
            RadioChannel c = (row >= 0 && row < shownChannels.Count) ? shownChannels[row] : null;
            RadioStatus radio = ConnectedRadio();
            if (c == null)
            {
                return;
            }
            if (radio == null || worker == null)
            {
                SayOutcome("The radio is not connected.", Tone.Amber);
                return;
            }
            if (!radio.KnowsSkip)
            {
                SayOutcome("Scan-skip needs newer firmware on the radio: " + Connection.FirmwareForSkip + ".", Tone.Amber);
                return;
            }
            bool skip = !c.Skip;
            c.Skip = skip;
            MarkSkip(c.Number, skip);
            AddDetail("Asking the radio to " + (skip ? "leave " + c.Name + " out of its scan." : "scan " + c.Name + " again."));
            worker.Skip(c.Number, skip);
        }

        // Each list read from the radio has its own copy of a channel: the
        // zone picked, All Channels, any other zone it is in.
        private void MarkSkip(int number, bool skip)
        {
            foreach (List<RadioChannel> list in channelsOf.Values)
            {
                foreach (RadioChannel c in list)
                {
                    if (c.Number == number)
                    {
                        c.Skip = skip;
                    }
                }
            }
            channelList.Invalidate();
        }

        private RadioChannel FindChannel(int number)
        {
            foreach (List<RadioChannel> list in channelsOf.Values)
            {
                RadioChannel c = list.Find(x => x.Number == number);
                if (c != null)
                {
                    return c;
                }
            }
            return null;
        }

        private void OnSkipFinished(string value, string result)
        {
            string[] parts = value.Split(' ');
            int number;
            int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out number);
            bool asked = parts.Length > 1 && parts[1] == "on";
            RadioChannel c = FindChannel(number);
            string name = (c != null) ? c.Name : "The channel";
            if (result == "ok")
            {
                SayOutcome(name + (asked ? " is left out of the radio's scan." : " is back in the radio's scan."), Tone.Green);
                return;
            }
            if (c != null && c.Skip == asked)
            {
                MarkSkip(number, !asked); // as it was, unless it has been clicked again since
            }
            if (result == "no such channel")
            {
                SayOutcome("The radio does not have that channel any more. Pick the zone again to read its channels.", Tone.Amber);
            }
            else if (result == "write failed")
            {
                SayOutcome("The radio could not write its channel memory. Try again.", Tone.Amber);
            }
            else
            {
                SayOutcome(WhyNot(result, "The radio is not connected.", "The radio did not change Scan-skip: "), Tone.Amber);
            }
        }

        private void OnSetFinished(string what, string value, string result)
        {
            if (what == Connection.SetEditChannel && newForm == null && shiftSavedWords != null)
            {
                OnChannelShiftSaved(result);
                return;
            }
            if (what == Connection.SetNewZone || what == Connection.SetNewChannel || what == Connection.SetEditChannel || what == Connection.SetTgList || what == Connection.SetTgName ||
                what == Connection.SetWatch || what == Connection.SetZoneAdd || what == Connection.SetZoneDrop || what == Connection.SetZoneName)
            {
                newForm?.Finished(what, value, result);
                return;
            }
            if (what == Connection.SetDeleteChannel || what == Connection.SetDeleteZone)
            {
                if (newForm != null)
                {
                    newForm.Finished(what, value, result); // asked with the window's Delete key
                }
                else
                {
                    OnDeleteFinished(what == Connection.SetDeleteZone, result); // asked from the lists
                }
                return;
            }
            if (what == Connection.SetSkip)
            {
                OnSkipFinished(value, result);
                return;
            }
            if (what == Connection.SetSsid)
            {
                OnSsidFinished(value, result);
                return;
            }
            if (what == Connection.SetCallsign)
            {
                OnCallsignFinished(value, result);
                return;
            }
            if (what == Connection.SetDmrId)
            {
                OnDmrIdFinished(value, result);
                return;
            }
            if (what == Connection.SetDcOn)
            {
                OnDcOnFinished(value, result);
                return;
            }
            if (what == Connection.SetLatch || what == Connection.SetTimeOut)
            {
                OnTransmitSettingFinished(what, value, result);
                return;
            }
            if (what == Connection.SetInput)
            {
                OnInputFinished(value, result);
                return;
            }
            if (what == Connection.SetTalkaround)
            {
                OnTalkaroundFinished(value, result);
                return;
            }
            if (what == Connection.SetTrack)
            {
                SatTrackFinished(value, result == "ok", result);   // the Satellites page following a satellite's shift
                return;
            }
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

                case Connection.SetSlot:
                    if (ok)
                    {
                        slotAsked.Answered(number);
                    }
                    else
                    {
                        slotAsked.Refused(number);
                        SayFor(slotFromBand, (result == "FM") ? "The time slot is for DMR. This channel is not DMR."
                                                              : WhyNot(result, "The radio is not connected.", "The radio did not change the time slot: "));
                    }
                    break;

                case Connection.SetColourCode:
                    if (ok)
                    {
                        colourAsked.Answered(number);
                    }
                    else
                    {
                        colourAsked.Refused(number);
                        SayScan((result == "FM") ? "The colour code is for DMR. This channel is not DMR."
                                                 : WhyNot(result, "The radio is not connected.", "The radio did not change the colour code: "));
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
                    if (SatTuneFinished(hz, ok, result))
                    {
                        break;   // a click on a pass of the Satellites page, its following, or its Back: said there
                    }
                    if (WaterTuneFinished(hz, ok, result))
                    {
                        break;   // a click on the Waterfall page, or its Back: said there
                    }
                    if (MapTuneFinished(hz, ok, result) || MapBackFinished(hz, 0, 0, result))
                    {
                        break;   // Tune radio or Back on the Maps page: said there
                    }
                    if (DmrTuneFinished(hz, ok, result))
                    {
                        break;   // the radio put where a DMR station was heard, or its Back: said under the band
                    }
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
                        shiftAsked.Answered(shiftSent);
                        if (toneSent != null)
                        {
                            toneAsked.Answered(toneSent);
                        }
                        if (!tuneFromBand)
                        {
                            SayOutcome(tuneOkWords ?? "The radio is now on " + mhz + ", on its VFO. It transmits on the same frequency.", Tone.Green);
                        }
                    }
                    else
                    {
                        shiftAsked.Refused(shiftSent);
                        if (toneSent != null)
                        {
                            toneAsked.Refused(toneSent);
                        }
                        if (tuneFromBand && figuresSent)
                        {
                            ForgetFigures();
                        }
                        SayFor(tuneFromBand, (result == "out of band") ? "The radio cannot tune to " + mhz + ". It tunes from 127 to 178 MHz and from 380 to 564 MHz."
                                                                       : WhyNot(result, "The radio is not connected, so it could not be tuned.", "The radio did not tune: "));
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
                stepUp.Enabled = can;
                stepDown.Enabled = can;
            }

            bool watching = radio != null && radio.WatchOn;
            if (watchButton.Lit != watching)
            {
                watchButton.Lit = watching;
                watchButton.Invalidate();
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
                else if (!tuneButton.Focused && !stepUp.Focused && !stepDown.Focused)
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

            // A time slot or a squelch asked (from the panel's TS flag and
            // SQL knob) is forgotten when the radio has none to show.
            if (!(can && mode == "DMR" && radio.Slot > 0))
            {
                slotAsked.Clear();
            }
            if (!(can && radio.HasSquelch && mode != "DMR"))
            {
                squelchAsked.Clear();
            }
        }

        // The squelch a tune from this page or the API takes with it: the
        // radio's own, as the SQL knob shows it; 0 (the VFO's left as it is)
        // on DMR, or when the radio has none or does not say.
        private int SquelchForTune(RadioStatus radio, string mode)
        {
            if (radio == null || mode == "DMR" || !radio.HasSquelch)
            {
                return 0;
            }
            int squelch = squelchAsked.From(radio.Squelch);
            return (squelch >= RadioSettings.SquelchMin && squelch <= RadioSettings.SquelchMax) ? squelch : 0;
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
                if (at >= 0 && channelKind >= 0)
                {
                    zoneBeforeKind = radio.Zone; // the lit key let out goes back to where the radio is now
                }
                if (at >= 0 && at != zoneList.SelectedIndex && selectsOut.Count == 0)
                {
                    LetKindOut(); // the radio's own zone list took it elsewhere: that zone, whole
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
            bool inList = !scanMoving && RadioAmongRows(radio, z) && !radio.IsVfo;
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

        // New: the window that asks what to add, and hands it to the radio.
        // After it, the zones and channels are read again, and the zone where
        // something went is shown.
        private void OpenNew()
        {
            RadioStatus radio = ConnectedRadio();
            if (radio == null || worker == null)
            {
                SayOutcome("The radio is not connected.", Tone.Amber);
                return;
            }
            if (!radio.KnowsNew)
            {
                SayOutcome("Adding channels and zones needs newer firmware on the radio: " + Connection.FirmwareForNew + ".", Tone.Amber);
                return;
            }
            if (zones == null || zones.Count == 0)
            {
                EnsureChannels();
                SayOutcome("Reading the radio's zones first. Press New again in a moment.", Tone.Amber);
                return;
            }
            RadioZone picked = SelectedZone();
            bool handed = false;
            using (var form = new NewForm(scale, zones, (picked != null) ? picked.Number : -1, radio.FrequencyHz, radio.ModeText,
                                          name => { handed = true; worker.NewZone(name); return null; },
                                          c => { handed = true; worker.AddChannel(c); return null; },
                                          () => worker.RequestTgLists(), TalkGroupLink(radio, () => handed = true), now: radio))
            {
                newForm = form;
                DialogResult result;
                try
                {
                    result = form.ShowDialog(this);
                }
                finally
                {
                    newForm = null;
                }
                if (!handed)
                {
                    return;
                }
                // Read again whatever came of it: an answer that was lost may
                // still have added it.
                bool ok = result == DialogResult.OK;
                bool zone = form.SavedKind == "zone";
                zoneToPick = ok ? (zone ? form.SavedName : form.SavedZone) : null;
                ForgetChannels();
                EnsureChannels();
                newSaid = null;
                if (ok)
                {
                    AddDetail(zone ? "The radio added the zone " + form.SavedName + "." : "The radio added the channel " + form.SavedName + " to " + form.SavedZone + ".");
                    newSaid = zone ? "The zone " + form.SavedName + " is saved in the radio. Add channels to it with New." :
                                     form.SavedName + " is saved in the radio, in " + form.SavedZone + ".";
                    SayOutcome(newSaid, Tone.Green);
                }
            }
        }

        // A double click on a channel: the New window, filled in from it, to
        // change it in the radio's memory (EDITCH).
        private void OpenEdit(int row)
        {
            OpenEditOf((row >= 0 && row < shownChannels.Count) ? shownChannels[row] : null, SelectedZone());
        }

        // A click on the channel's number or name on the radio's display:
        // the same window, for the channel the radio is on, whatever page is
        // open. The lists are read when the radio connects; until they are,
        // the sentence under the band says to click again.
        private void OnNameAsked()
        {
            ForgetOutcome();
            LinkSnapshot now = Fresh();
            if (now == null || now.Radio.IsVfo || newForm != null)
            {
                return;
            }
            if (!now.Radio.KnowsNew)
            {
                SayScan("Editing channels needs newer firmware on the radio: " + Connection.FirmwareForNew + ".");
                return;
            }
            if (now.Meter != null && now.Meter.Scan == 1)
            {
                SayScan("The radio is scanning. Stop the scan on the channel first, then click its name.");
                return;
            }
            RadioChannel c = FindChannel(now.Radio.Channel);
            // The zone the Channel page shows stays the one shown after the
            // lists are read again; with none picked, the radio's own.
            RadioZone z = SelectedZone() ?? ((zones != null) ? zones.Find(zone => zone.Number == now.Radio.Zone) : null);
            if (c == null || z == null)
            {
                string name = (now.Radio.ChannelName.Length > 0) ? now.Radio.ChannelName : "this channel";
                SayScan("Still reading the radio's channels. Click " + name + " again in a moment.");
                EnsureChannels();
                return;
            }
            if (!c.HasDetails)
            {
                SayScan("Editing channels needs newer firmware on the radio: " + Connection.FirmwareForNew + ".");
                return;
            }
            OpenEditOf(c, z);
        }

        // Named apart from OpenEdit: the preview finds that one by its name.
        private void OpenEditOf(RadioChannel c, RadioZone z)
        {
            RadioStatus radio = ConnectedRadio();
            if (c == null || z == null || newForm != null)
            {
                return;
            }
            if (radio == null || worker == null)
            {
                SayOutcome("The radio is not connected.", Tone.Amber);
                return;
            }
            if (!radio.KnowsNew || !c.HasDetails)
            {
                SayOutcome("Editing channels needs newer firmware on the radio: " + Connection.FirmwareForNew + ".", Tone.Amber);
                return;
            }
            bool handed = false;
            channelsStale = false;
            NewForm.ToneScanner scanner = null;
            if (c.IsFm && radio.KnowsVfoSettings)
            {
                scanner = new NewForm.ToneScanner
                {
                    Check = ToneScanProblem,
                    OnInput = radio.KnowsInputScan,
                };
            }
            // The zones it is in, and Delete: dim with firmware that cannot.
            var keeper = new NewForm.Keeper
            {
                Knows = radio.KnowsZoneEdit,
                AskZones = () => worker.RequestZonesOf(c.Number),
                ZoneChannel = (zone, add) => { handed = true; worker.ZoneChannel(zone, c.Number, add); },
                CodeCount = kind => CodesOf(kind, c).Count,
                OpenCodes = kind => OpenCodeLog(kind, c),
                Delete = names =>
                {
                    if (!ConfirmDeleteChannel(c, names))
                    {
                        return false;
                    }
                    handed = true;
                    worker.DeleteChannel(c.Number);
                    return true;
                },
            };
            using (var form = new NewForm(scale, zones, z.Number, c.RxHz, c.ModeText, null,
                                          ch => { handed = true; worker.EditChannel(ch); return null; },
                                          () => worker.RequestTgLists(), TalkGroupLink(radio, () => handed = true), c, scanner, radio, keeper: keeper))
            {
                newForm = form;
                DialogResult result;
                try
                {
                    result = form.ShowDialog(this);
                }
                finally
                {
                    newForm = null;
                }
                if (!handed)
                {
                    if (channelsStale)
                    {
                        channelsStale = false;
                        ReadChannelsAgain(null);
                    }
                    if (form.ScanAsked)
                    {
                        ToneScanAfterEdit(c, form.ScanInputHz);
                    }
                    return;
                }
                channelsStale = false;
                // Read again: the list shows what the radio now has (a lost
                // answer may have been a write all the same).
                zoneToPick = z.Name;
                ForgetChannels();
                EnsureChannels();
                newSaid = null;
                if (form.Deleted)
                {
                    AddDetail("The radio deleted the channel " + c.Name + ".");
                    newSaid = c.Name + " is deleted from the radio.";
                    SayOutcome(newSaid, Tone.Green);
                }
                else if (result == DialogResult.OK)
                {
                    AddDetail("The radio saved the channel " + form.SavedName + (form.SavedName != c.Name ? " (was " + c.Name + ")." : ".") +
                              (form.ZonesChanged ? " Its zones were changed." : ""));
                    newSaid = form.SavedName + " is saved in the radio.";
                    SayOutcome(newSaid, Tone.Green);
                    if (form.ScanAsked)
                    {
                        ToneScanAfterEdit(c, form.ScanInputHz);
                    }
                }
            }
        }

        private RadioChannel ChannelAt(int row)
        {
            return (row >= 0 && row < shownChannels.Count) ? shownChannels[row] : null;
        }

        private RadioZone ZoneAt(int row)
        {
            return (zones != null && row >= 0 && row < zones.Count) ? zones[row] : null;
        }

        // Asks before a channel is deleted. names: the zones it is in, when
        // they are known (its Edit window has read them); null otherwise.
        private bool ConfirmDeleteChannel(RadioChannel c, IList<string> names)
        {
            RadioStatus radio = ConnectedRadio();
            string text = "Delete " + c.Name + " from the radio?\n\n";
            if (names == null)
            {
                text += "It is taken out of every zone it is in.\n";
            }
            else if (names.Count == 1)
            {
                text += "It is taken out of the zone " + names[0] + ".\n";
            }
            else if (names.Count > 1)
            {
                text += "It is taken out of its " + names.Count.ToString(CultureInfo.InvariantCulture) + " zones:\n";
                foreach (string name in names)
                {
                    text += "    " + name + "\n";
                }
            }
            if (radio != null && radio.WatchChannel == c.Number)
            {
                text += "Channel Watch keeps this channel: it will keep none.\n";
            }
            text += "\nIt cannot be brought back.";
            return MessageBox.Show((IWin32Window)newForm ?? this, text, "Delete channel", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                   MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private bool ConfirmDeleteZone(RadioZone z)
        {
            List<RadioChannel> held;
            string theirs = "Its channels stay";
            if (channelsOf.TryGetValue(z.Number, out held))
            {
                theirs = (held.Count == 0) ? null : (held.Count == 1) ? "Its channel stays" : "Its " + held.Count.ToString(CultureInfo.InvariantCulture) + " channels stay";
            }
            string text = "Delete the zone " + z.Name + " from the radio?\n\n" +
                          ((theirs != null) ? theirs + " in the radio, in All Channels and any other zone.\n\n" : "It has no channels.\n\n") +
                          "The zone cannot be brought back.";
            return MessageBox.Show((IWin32Window)newForm ?? this, text, "Delete zone", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                   MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        // Whether a channel or a zone can be deleted from the lists now; says why not.
        private bool CanDelete(bool zone)
        {
            ForgetOutcome();
            RadioStatus radio = ConnectedRadio();
            if (newForm != null || deleteAsked != null)
            {
                return false;
            }
            if (radio == null || worker == null)
            {
                SayOutcome("The radio is not connected.", Tone.Amber);
                return false;
            }
            if (!radio.KnowsZoneEdit)
            {
                SayOutcome((zone ? "Renaming and deleting zones needs" : "Deleting channels needs") + " newer firmware on the radio: " + Connection.FirmwareForZoneEdit + ".", Tone.Amber);
                return false;
            }
            return true;
        }

        // A right-click on a channel, or the Delete key: asked, then DELCH.
        // OnDeleteFinished says what came of it.
        private void AskDeleteChannel(RadioChannel c)
        {
            if (c == null || !CanDelete(false) || !ConfirmDeleteChannel(c, null))
            {
                return;
            }
            deleteAsked = c.Name;
            worker.DeleteChannel(c.Number);
            SayOutcome("Deleting " + c.Name + " from the radio...");
        }

        private void AskDeleteZone(RadioZone z)
        {
            if (z == null || !CanDelete(true))
            {
                return;
            }
            if (z.Number == AllChannelsZone())
            {
                SayOutcome("All Channels is the radio's own list of every channel. It cannot be deleted.");
                return;
            }
            if (!ConfirmDeleteZone(z))
            {
                return;
            }
            deleteAsked = z.Name;
            worker.DeleteZone(z.Number);
            SayOutcome("Deleting the zone " + z.Name + " from the radio...");
        }

        // The radio's answer to a delete asked from the lists. The lists are
        // read again whatever it was: an answer that was lost may have been
        // a delete all the same, and after a zone the others have new numbers.
        private void OnDeleteFinished(bool zone, string result)
        {
            string name = deleteAsked ?? (zone ? "The zone" : "The channel");
            deleteAsked = null;
            RadioZone shown = SelectedZone();
            zoneToPick = (shown != null && !(zone && result == "ok" && shown.Name == name)) ? shown.Name : null;
            ForgetChannels();
            EnsureChannels();
            newSaid = null;
            newSaidAmber = false;
            if (result == "ok")
            {
                AddDetail("The radio deleted the " + (zone ? "zone " : "channel ") + name + ".");
                newSaid = zone ? "The zone " + name + " is deleted from the radio. Its channels are in All Channels." : name + " is deleted from the radio.";
                SayOutcome(newSaid, Tone.Green);
                return;
            }
            switch (result)
            {
                case "last channel":
                    newSaid = name + " is the radio's only channel, and the radio keeps one. Add another with New first.";
                    break;
                case "no such channel":
                    newSaid = "The radio does not have " + name + " any more.";
                    break;
                case "no such zone":
                    newSaid = "The radio does not have the zone " + name + " any more.";
                    break;
                case "write failed":
                    newSaid = "The radio could not write its memory. Try again.";
                    break;
                default:
                    newSaid = WhyNot(result, "The radio is not connected.", "The radio did not delete " + name + ": ");
                    break;
            }
            newSaidAmber = true;
            SayOutcome(newSaid, Tone.Amber);
        }

        // Named apart from OpenZoneEdit: the preview finds this one by its name.
        private void OpenZoneRow(int row)
        {
            OpenZoneEdit(ZoneAt(row));
        }

        // A double click on a zone, or Rename in its menu: the window on the
        // zone alone, its name to change and Delete zone.
        private void OpenZoneEdit(RadioZone z)
        {
            if (z == null || zones == null || !CanDelete(true))
            {
                return;
            }
            if (z.Number == AllChannelsZone())
            {
                SayOutcome("All Channels is the radio's own list of every channel. It cannot be renamed or deleted.");
                return;
            }
            RadioStatus radio = ConnectedRadio();
            bool handed = false;
            var keeper = new NewForm.ZoneKeeper
            {
                Zone = z,
                Rename = name => { handed = true; worker.RenameZone(z.Number, name); },
                Delete = () =>
                {
                    if (!ConfirmDeleteZone(z))
                    {
                        return false;
                    }
                    handed = true;
                    worker.DeleteZone(z.Number);
                    return true;
                },
            };
            using (var form = new NewForm(scale, zones, z.Number, radio.FrequencyHz, radio.ModeText, null, null, () => { }, null, zoneKeeper: keeper))
            {
                newForm = form;
                DialogResult result;
                try
                {
                    result = form.ShowDialog(this);
                }
                finally
                {
                    newForm = null;
                }
                if (!handed)
                {
                    return;
                }
                // Read again whatever came of it: an answer that was lost may
                // still have been a write, and after a zone is deleted the
                // others have new numbers.
                bool ok = result == DialogResult.OK;
                RadioZone shown = SelectedZone();
                bool wasShown = shown != null && shown.Number == z.Number;
                zoneToPick = form.Deleted ? ((shown != null && !wasShown) ? shown.Name : null)
                           : (wasShown && ok) ? form.SavedName
                           : (shown != null) ? shown.Name : null;
                ForgetChannels();
                EnsureChannels();
                newSaid = null;
                if (form.Deleted)
                {
                    AddDetail("The radio deleted the zone " + z.Name + ".");
                    newSaid = "The zone " + z.Name + " is deleted from the radio. Its channels are in All Channels.";
                    SayOutcome(newSaid, Tone.Green);
                }
                else if (ok)
                {
                    AddDetail("The radio renamed the zone " + z.Name + " to " + form.SavedName + ".");
                    newSaid = "The zone " + z.Name + " is now called " + form.SavedName + ".";
                    SayOutcome(newSaid, Tone.Green);
                }
            }
        }

        // Channel Watch (the key left of the search): the New window for the
        // channel the radio watches, or with none kept the one it is on, with
        // the choice of channel and Active over the channel's settings.
        private void OpenWatch()
        {
            ForgetOutcome();
            RadioStatus radio = ConnectedRadio();
            if (newForm != null)
            {
                return;
            }
            if (radio == null || worker == null)
            {
                SayOutcome("The radio is not connected.", Tone.Amber);
                return;
            }
            if (!radio.KnowsWatch)
            {
                SayOutcome("Setting Channel Watch from here needs newer firmware on the radio: " + Connection.FirmwareForWatch + ".", Tone.Amber);
                return;
            }
            int all = AllChannelsZone();
            List<RadioChannel> channels;
            if (all == int.MinValue || !channelsOf.TryGetValue(all, out channels))
            {
                EnsureChannels();
                AskAllChannels();
                SayOutcome("Reading the radio's channels first. Press Channel Watch again in a moment.", Tone.Amber);
                return;
            }
            if (channels.Count == 0)
            {
                SayOutcome("The radio has no channels to watch. Add one with New.", Tone.Amber);
                return;
            }
            RadioChannel c = channels.Find(x => x.Number == radio.WatchChannel) ??
                             (radio.IsVfo ? null : channels.Find(x => x.Number == radio.Channel)) ?? channels[0];
            if (!c.HasDetails)
            {
                SayOutcome("Setting Channel Watch from here needs newer firmware on the radio: " + Connection.FirmwareForWatch + ".", Tone.Amber);
                return;
            }
            bool handed = false;
            channelsStale = false;
            NewForm.ToneScanner scanner = null; // no Scan key: the window's ticks ask for the scans
            var watcher = new NewForm.Watcher
            {
                Channels = channels,
                Kept = radio.WatchChannel,
                Active = radio.WatchOn,
                ScanOut = (radio.WatchScan & 1) != 0,
                ScanIn = (radio.WatchScan & 2) != 0,
                Why = radio.WatchScanWhy,
                Send = (number, on, scan) => { watchScanSentAt = Clock.Now; worker.Watch(number, on, scan); return null; },
            };
            RadioZone shownZone = SelectedZone();
            using (var form = new NewForm(scale, zones, all, c.RxHz, c.ModeText, null,
                                          ch => { handed = true; worker.EditChannel(ch); return null; },
                                          () => worker.RequestTgLists(), TalkGroupLink(radio, () => handed = true), c, scanner, radio, watcher))
            {
                newForm = form;
                try
                {
                    form.ShowDialog(this);
                }
                finally
                {
                    newForm = null;
                }
                RadioChannel picked = form.ShownChannel;
                if (handed || channelsStale)
                {
                    // Read again: the list shows what the radio now has (a lost
                    // answer may have been a write all the same).
                    channelsStale = false;
                    zoneToPick = (shownZone != null) ? shownZone.Name : null;
                    ForgetChannels();
                    EnsureChannels();
                }
                newSaid = null;
                string said = form.ChannelSaved ? form.SavedName + " is saved in the radio. " : "";
                if (form.ChannelSaved)
                {
                    AddDetail("The radio saved the channel " + form.SavedName + (form.SavedName != picked.Name ? " (was " + picked.Name + ")." : "."));
                }
                if (form.WatchSaved)
                {
                    bool on = form.WatchActive;
                    string name = form.ChannelSaved ? form.SavedName : picked.Name;
                    AddDetail("The radio set Channel Watch " + (on ? "on, " : "off, keeping ") + name + ".");
                    said += on ? "Channel Watch is on: the radio goes to " + name + " when a signal comes up on it."
                               : "Channel Watch is off. The radio keeps " + name + " for when it is turned on again.";
                    if (form.WatchScan > 0)
                    {
                        string which = (form.WatchScan == 3) ? "its output tone, then its input tone" : (form.WatchScan == 1) ? "its output tone" : "its input tone";
                        AddDetail("The radio set Channel Watch's tone scans on " + name + ": " + which + ".");
                        said += " When stations are heard on it the radio finds " + which + ", saves each, and unticks it.";
                    }
                    watchScanSeen = Math.Max(0, form.WatchScan);
                    watchScanChannel = picked.Number;
                }
                if (said.Length > 0)
                {
                    newSaid = said.TrimEnd();
                    SayOutcome(newSaid, Tone.Green);
                }
            }
        }

        // How the New window names talk groups and writes a channel's TG
        // list; null for firmware that cannot (before link version 11), which
        // gets the talk group box and the list choice.
        private NewForm.TalkGroupWriter TalkGroupLink(RadioStatus radio, Action handed)
        {
            if (!radio.KnowsTalkGroups)
            {
                return null;
            }
            return new NewForm.TalkGroupWriter
            {
                WriteList = (number, name, talkGroups) => { handed(); worker.SetTalkGroups(number, name, talkGroups); },
                Name = (talkGroup, name) => { handed(); worker.NameTalkGroup(talkGroup, name); },
            };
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
            foreach (FlatButton key in kindKeys)
            {
                if (key != null && key.Enabled != can)
                {
                    key.Enabled = can;
                }
            }
        }
    }
}
