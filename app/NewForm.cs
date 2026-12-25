// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// New (the Channel page): a zone or a channel added to the radio's memory.
// First what to add, a channel or a zone. A zone is only a name. A channel is
// asked its mode next, FM or DMR, then what every channel has (a name, the
// zone it goes in, the frequency and the offset), then what its mode needs: on
// FM the tones and the width (wide, or narrow as the radio's FMN); on DMR the
// colour code, the time slot and its talk groups. The talk groups are a list
// of rows, one of them clicked as the one the channel transmits on (its
// contact, which the radio starts on whenever it comes to the channel); the
// radio keeps the rest as a TG list for Left and Right, which this window looks after
// (link version 11): the channel's own list is written again, or one with the
// same talk groups is used, or a new one is made named after the channel; a
// list other channels use too is changed for all of them or left to them, as
// asked. One talk group alone needs no list. Older firmware: a talk group and
// a choice among the radio's lists, as before.
// Save hands it to the radio (NEWZONE, NEWCH) and waits for the radio's
// answer; a refusal shows here, in words, and the window stays open.
// The same window edits a channel the radio has (a double click on it in the
// list): filled in from the channel, without the choice of channel or zone
// and of the zone to put it in, and saved with EDITCH.
// And it is Channel Watch's window (the Channel page's key, link version 13):
// the channel the radio watches, picked from all its channels, and Active,
// whether it watches it, over that channel's own settings as Edit has them.
// Save writes the channel when something of it was changed (EDITCH), then
// Channel Watch when that was (WATCH).
// Edit also has the zones the channel is in (link version 23): a key beside
// the name that opens the radio's zones with a tick on each that holds the
// channel (ZONES ch=). Save puts it in those newly ticked, then takes it out
// of those unticked (ZONEADD, ZONEDROP), one at a time. And Delete channel,
// at the bottom left, which asks first (DELCH).
// A double click on a zone opens the window on that zone alone: its name to
// change (ZONENAME), and Delete zone (DELZONE).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class NewForm : Form
    {
        private const int KindChannel = 0;
        private const int OffsetSimplex = 0, OffsetUp = 1, OffsetDown = 2;

        // The Transmit power choices as the link says them (RadioChannel.Power):
        // Master, the radio's nine levels, +W-.
        private static readonly string[] PowerValues = { "radio", "100", "250", "500", "750", "1000", "5000", "10000", "25000", "40000", "+W-" };

        private readonly float scale;
        private readonly IList<RadioZone> zones;
        private readonly Func<string, string> sendZone;
        private readonly Func<NewChannel, string> sendChannel;
        private readonly Action askTgLists;
        private readonly TalkGroupWriter writer;
        private readonly bool writesLists;     // the radio writes TG lists (link version 11): the rows, not the list choice
        private RadioChannel editing;           // the channel edited; null for New. Channel Watch: the channel picked

        private readonly Card card;
        private readonly TextLabel kindLegend, modeLegend, modeNote;
        private readonly Segmented kind, mode;
        private readonly TextLabel zoneNameLegend, zoneNameCount, zoneNote;
        private readonly InputBox zoneName;
        private readonly TextLabel nameLegend, nameCount, inZoneLegend, rxLegend, offsetLegend, freqNote;
        private readonly InputBox channelName, rxBox, offsetBox;
        private readonly ChoiceButton inZone;
        private readonly Segmented offset;
        private readonly TextLabel txToneLegend, rxToneLegend, toneNote;
        private readonly ToneBox txTone, rxTone;
        private readonly FlatButton scanKey;  // the radio finds the tone (editing an FM channel the radio is on); null otherwise
        private readonly ToneScanner scanner;
        private readonly TickLabel inputTick; // Scan listens on the repeater's input, the transmit frequency; null when the radio cannot
        private long inputHz;                 // that frequency as typed now; 0 on a simplex channel (the tick then hidden)
        private string openedAs;              // the channel as the window opened with it (its EDITCH), to see whether Scan must save first
        private readonly TextLabel ccLegend, slotLegend, tgLegend, listLegend, dmrNote;
        private readonly TextLabel powerLegend, powerNote;
        private readonly ChoiceButton power;
        private readonly bool knowsPower;     // the radio says and sets a channel's power (link version 12): the Transmit power row
        private readonly TickLabel rxOnlyTick; // in that row: the radio never transmits on the channel; null without the row
        private readonly bool knowsRxOnly;    // the radio's firmware writes it (link version 22); otherwise the tick shows the channel's and is dim
        private readonly TextLabel rxOnlyNote; // under the row: why the tick is dim
        private readonly ChoiceButton colourCode, tgList;
        private readonly Segmented slot;
        private readonly InputBox talkGroup;
        private readonly TalkGroupRows tgRows;
        private readonly TextLabel shareNote;
        private readonly InputBox tgName;
        private readonly FlatButton addTg;
        private readonly ChoiceButton copyList;
        private readonly Segmented share;
        private readonly Notice notice;
        private readonly FlatButton saveKey, cancel;
        private readonly Watcher watch;       // Channel Watch's window; null for New and Edit
        private readonly TextLabel watchLegend, activeLegend, watchNote;
        private readonly ChoiceButton watchChoice;
        private readonly TickLabel activeTick;
        private readonly Panel watchRule;     // under Channel Watch's part, over the channel's
        private bool watchSent;               // WATCH handed to the radio, its answer awaited
        private readonly TickLabel outTick;   // Channel Watch: the radio finds the output's tone (the receive tone); null otherwise
        private readonly TickLabel inTick;    // and the input's (the transmit tone), for a channel with an offset
        private bool openedOut, openedIn;     // the ticks as the window showed them for the channel
        private long watchRxHz, watchTxHz;    // the frequencies typed, for the ticks' words
        private string sentAs;                // the channel as Save handed it (its EDITCH)
        private readonly Keeper keeper;       // Edit: the channel's zones and Delete; null for New and Channel Watch
        private readonly ZoneKeeper zoneKeeper; // a zone edited: its name and Delete; null otherwise
        private readonly TickChoice inZones;  // Edit: the zones the channel is in
        private readonly FlatButton deleteKey; // Delete channel, or Delete zone
        private readonly TextLabel logsLegend; // Edit: the channel's DTMF log and Morse log
        private readonly FlatButton dtmfLog, morseLog;
        private bool[] zonesAtRadio;          // whether each of zones (less All Channels, the last) holds the channel, as the radio has it; null until read
        private int zoneStep = -1;            // the zone whose ZONEADD or ZONEDROP is with the radio, an index of zones; -1 for none
        private bool zoneStepAdds;
        private bool deleting;                // DELCH or DELZONE handed to the radio, its answer awaited

        private List<RadioTgList> lists;      // the radio's TG lists; null until read
        private bool listsAsked;
        private bool listsFailed;
        private bool saving;                  // handed to the radio, its answer awaited
        private bool noticeShown;
        private bool arranging;
        private NewChannel pending;           // to be saved once the talk groups' names and list are written
        private readonly Queue<Action> steps = new Queue<Action>(); // what is still to go to the radio, in order, for Save
        private readonly Dictionary<int, string> startNames = new Dictionary<int, string>(); // names the rows were given from the radio
        private bool nameTyped;               // a name typed for the talk group to add: not filled in from its number
        private bool fillingName;
        private int listToWrite;              // what Channel() found to write first: the list's number, 0 for none,
        private string listToWriteName;       // and its name

        // What was saved, for the page to say and to show: "zone" or "channel",
        // the name, and the name of the zone it is in.
        public string SavedKind { get; private set; }
        public string SavedName { get; private set; }
        public string SavedZone { get; private set; }

        // Channel Watch's window: the channel written (EDITCH answered ok),
        // and Channel Watch set (WATCH answered ok).
        public bool ChannelSaved { get; private set; }
        public bool WatchSaved { get; private set; }
        public bool WatchActive { get; private set; }     // as WATCH set it: on, or off with the channel kept
        public int WatchScan { get; private set; } = -1;  // the tone scans WATCH set (1 output, 2 input, 3 both, 0 none); -1 not sent

        // The channel the window shows when it closes: Channel Watch's may have been changed.
        public RadioChannel ShownChannel { get { return editing; } }

        // The radio deleted the channel, or the zone.
        public bool Deleted { get; private set; }

        // The radio put the channel in a zone or took it out of one, at least once.
        public bool ZonesChanged { get; private set; }

        // Edit: the zones the channel is in, and Delete. Knows: the radio's
        // firmware has them (link version 23); without, the Zones key is dim
        // and Delete says what is needed.
        public sealed class Keeper
        {
            public bool Knows;
            public Action AskZones;                    // asks the radio which zones hold the channel; SetZonesOf brings them
            public Action<int, bool> ZoneChannel;      // a zone (RadioZone.Number), and put in or taken out: handed to the radio
            public Func<HeardCodeKind, int> CodeCount; // how many the channel's log of that kind holds
            public Action<HeardCodeKind> OpenCodes;    // shows that log
            public Func<IList<string>, bool> Delete;   // asks the person, told the names of the channel's zones (null when not known), then hands it to the radio; false when they said no
        }

        // A zone edited.
        public sealed class ZoneKeeper
        {
            public RadioZone Zone;
            public Action<string> Rename;   // the new name: handed to the radio
            public Func<bool> Delete;       // asks the person, then hands it to the radio; false when they said no
        }

        // Channel Watch: the radio's channels to pick from (All Channels), how
        // the radio has it now (Kept, the channel's number, 0 for none; Active),
        // and Send, which hands WATCH to the radio: null when it did, or why not.
        public sealed class Watcher
        {
            public List<RadioChannel> Channels;
            public int Kept;
            public bool Active;
            public bool ScanOut;                        // the radio is still to find Kept's output tone
            public bool ScanIn;                         // and its input tone
            public string Why;                          // why its last scan would not start; null when it did
            public Func<int, bool, int, string> Send;   // channel, on, the scans wanted (1 output, 2 input)
        }

        // A tone the radio found and saved in the channel while the window
        // was open, in words for the page; null when none.

        // The Scan key: Check says why the radio cannot scan this channel
        // for its tone now (null when it can). OnInput: its firmware can
        // listen on the repeater's input. The scan itself is asked for once
        // the window has closed (ScanAsked).
        public sealed class ToneScanner
        {
            public Func<RadioChannel, string> Check;
            public bool OnInput;
        }

        // Scan was pressed: the window closed (saved first when something
        // was changed) for the radio to scan for the tone, on the repeater's
        // input, ScanInputHz, when it is not 0.
        public bool ScanAsked { get; private set; }
        public long ScanInputHz { get; private set; }

        // zones: the radio's, All Channels last. zonePicked: RadioZone.Number
        // of the zone picked on the page. rxHz and radioMode: what the radio
        // is on now, to start from. sendZone and sendChannel hand the request
        // to the radio: null when they did, or why not. askTgLists asks the
        // radio for its TG lists; SetTgLists brings them. writer names talk
        // groups and writes TG lists; null when the radio's firmware cannot.
        // now: what the radio is on, for a new channel to start from its
        // offset, tones, colour code and time slot too (a VFO saved); for
        // Edit, only what its firmware can set (Receive only).
        public NewForm(float scale, IList<RadioZone> zones, int zonePicked, long rxHz, string radioMode,
                       Func<string, string> sendZone, Func<NewChannel, string> sendChannel, Action askTgLists,
                       TalkGroupWriter writer, RadioChannel editing = null, ToneScanner scanner = null, RadioStatus now = null, Watcher watch = null,
                       Keeper keeper = null, ZoneKeeper zoneKeeper = null)
        {
            this.writer = writer;
            this.watch = (editing != null) ? watch : null;
            this.keeper = (editing != null && watch == null) ? keeper : null;
            this.zoneKeeper = (editing == null) ? zoneKeeper : null;
            this.scanner = (editing != null) ? scanner : null;
            writesLists = writer != null;
            this.editing = editing;
            knowsPower = (editing != null) ? editing.HasPower : (now != null && now.KnowsChannelPower);
            this.scale = scale;
            this.zones = zones;
            this.sendZone = sendZone;
            this.sendChannel = sendChannel;
            this.askTgLists = askTgLists;
            Theme.Start(scale);
            Text = ((this.watch != null) ? "Channel Watch" : (editing != null) ? "Edit " + editing.Name : (this.zoneKeeper != null) ? "Zone " + this.zoneKeeper.Zone.Name : "New") + " - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(660), S(500));

            card = new Card();

            kindLegend = Words.Legend("Add to the radio");
            kind = new Segmented { AccessibleName = "Add a channel or a zone" };
            kind.SetChoices(new[] { "Channel", "Zone" }, (this.zoneKeeper != null) ? 1 : KindChannel);

            // A zone: its name.
            zoneNameLegend = Words.Legend("Zone name");
            zoneNameCount = Words.Legend("");
            zoneNameCount.AlignRight = true;
            zoneName = NameBox("Like Mesa Repeaters", "Zone name");
            zoneNote = Words.Line("The zone starts empty. Add channels to it with New, Channel.", Theme.Small, Theme.TextSoft);
            if (this.zoneKeeper != null)
            {
                zoneName.Text = this.zoneKeeper.Zone.Name;
                zoneNote.Text = "Put a channel in this zone, or take it out, in the channel's own window.";
            }

            // A channel: its mode first.
            modeLegend = Words.Legend("Mode");
            mode = new Segmented { AccessibleName = "Mode" };
            // FMW, FMN, DMR, as the radio's display names them: the width is
            // in the mode's name, not a choice of its own (the user, 16
            // December 2026: "FM by itself is ambigious").
            mode.SetChoices(RadioSettings.Modes, Math.Max(0, Array.IndexOf(RadioSettings.Modes, RadioSettings.ModeWord(radioMode))));
            modeNote = Words.Line("", Theme.Small, Theme.TextSoft);

            nameLegend = Words.Legend("Channel name");
            nameCount = Words.Legend("");
            nameCount.AlignRight = true;
            channelName = NameBox("Like Shaw Butte 2M", "Channel name");
            inZoneLegend = Words.Legend("Put it in zone");
            inZone = new ChoiceButton { AccessibleName = "Zone to put the channel in" };
            var zoneNames = new string[zones.Count];
            int zoneIndex = zones.Count - 1;
            for (int i = 0; i < zones.Count; i++)
            {
                bool all = i == zones.Count - 1;
                zoneNames[i] = all ? "All Channels only" : zones[i].Name;
                if (zones[i].Number == zonePicked)
                {
                    zoneIndex = i;
                }
            }
            inZone.SetChoices(zoneNames, zoneIndex);
            inZone.RuleAfter = zones.Count - 2;
            if (this.keeper != null)
            {
                // Edit: every zone the channel is in, in place of the one a new channel goes in.
                inZoneLegend.Text = "Zones";
                inZones = new TickChoice
                {
                    AccessibleName = "Zones this channel is in",
                    NoneText = "All Channels only",
                    CountWord = "zones",
                    Waiting = !this.keeper.Knows ? "Needs newer firmware" : (zones.Count < 2) ? "The radio has no zones" : "Reading the radio...",
                };
                inZones.TicksChanged += (s, e) => Changed();
            }

            rxLegend = Words.Legend("Receive frequency (MHz)");
            rxBox = new InputBox { Cue = "446.150" };
            rxBox.Box.MaxLength = 18;
            rxBox.Box.AccessibleName = "Receive frequency in MHz";
            if (RadioSettings.CanTune(rxHz))
            {
                rxBox.Text = RadioSettings.FrequencyText(rxHz);
            }
            offsetLegend = Words.Legend("Transmit offset (MHz)");
            offset = new Segmented { AccessibleName = "Transmit offset" };
            offset.SetChoices(new[] { "Simplex", "+", "-" }, OffsetSimplex);
            offsetBox = new InputBox { Cue = "5.000" };
            offsetBox.Box.MaxLength = 10;
            offsetBox.Box.AccessibleName = "Offset in MHz";
            freqNote = Words.Line("", Theme.Small, Theme.TextSoft);
            powerLegend = Words.Legend("Transmit power");
            power = new ChoiceButton { AccessibleName = "Transmit power" };
            power.SetChoices(PowerNames(), 0);
            power.RuleAfter = 0;
            powerNote = Words.Line("", Theme.Small, Theme.TextSoft);
            knowsRxOnly = now != null && now.KnowsChannelRxOnly;
            rxOnlyNote = Words.Line("To change Receive only, the radio needs newer firmware: " + Connection.FirmwareForRxOnly + ".", Theme.Small, Theme.TextSoft);
            if (knowsPower)
            {
                // Shown with older firmware too, dim, with the note saying why.
                rxOnlyTick = new TickLabel { Text = "Receive only", AccessibleName = "Receive only: the radio never transmits on this channel", Enabled = knowsRxOnly };
                rxOnlyTick.FitWidth();
                rxOnlyTick.CheckedChanged += (s, e) => Changed();
            }

            // FM and FMN: the tones.
            txToneLegend = Words.Legend("Transmit tone");
            txTone = new ToneBox { Heading = "Transmit tone" };
            rxToneLegend = Words.Legend("Receive tone");
            rxTone = new ToneBox { Heading = "Receive tone" };
            toneNote = Words.Line(ToneHint, Theme.Small, Theme.TextSoft);
            if (this.scanner != null)
            {
                scanKey = new FlatButton { Text = "Scan", AccessibleName = "Close this window and have the radio find the repeater's tone and save it in this channel" };
                scanKey.FitWidth();
                scanKey.Click += (s, e) => ScanClicked();
                if (this.scanner.OnInput)
                {
                    inputTick = new TickLabel { Text = "Scan on the input", AccessibleName = "Scan listens on the repeater's input and finds the tone to send it" };
                    inputTick.FitWidth();
                }
            }

            // DMR: colour code, time slot, talk group, TG list.
            ccLegend = Words.Legend("Colour code");
            colourCode = new ChoiceButton { AccessibleName = "Colour code" };
            colourCode.SetChoices(Codes(), 1);
            slotLegend = Words.Legend("Time slot");
            slot = new Segmented { AccessibleName = "Time slot" };
            slot.SetChoices(new[] { "TS1", "TS2" }, 0);
            tgLegend = Words.Legend("Talk group");
            talkGroup = new InputBox { Cue = "Like 3100" };
            talkGroup.Box.MaxLength = 8;
            talkGroup.Box.AccessibleName = "Talk group number";
            listLegend = Words.Legend("TG list");
            tgList = new ChoiceButton { AccessibleName = "TG list" };
            tgList.SetChoices(new[] { "Reading the radio's lists..." }, 0);
            dmrNote = Words.Line("The talk group is the one it transmits to. Empty: the TG list's first.", Theme.Small, Theme.TextSoft);

            // DMR on firmware that writes TG lists: the talk groups as rows.
            tgRows = new TalkGroupRows { AccessibleName = "Talk groups" };
            tgRows.Empty = (editing != null && !editing.IsFm) ? "Reading the radio's talk groups..." : "None yet. Type a talk group below and press Add.";
            tgRows.Changed += (s, e) =>
            {
                if (noticeShown && notice.Tone == Tone.Amber && !saving)
                {
                    Say(null, Tone.None); // a warning about the rows is out of date once they change
                }
                Changed();
            };
            tgRows.Problem += text => Say(text, Tone.Amber);
            tgName = NameBox("Name, like Arizona", "Name of the talk group to add");
            addTg = new FlatButton { Text = "Add", Icon = Glyph.Plus };
            addTg.FitWidth();
            addTg.Click += (s, e) => AddTalkGroup();
            copyList = new ChoiceButton { Compact = true, AccessibleName = "Copy the talk groups of one of the radio's TG lists" };
            copyList.SetChoices(new[] { "Reading the radio's lists..." }, 0);
            copyList.SelectedIndexChanged += (s, e) => CopyList();
            shareNote = Words.Line("", Theme.Small, Theme.TextSoft);
            share = new Segmented { AccessibleName = "Change the TG list for" };
            share.SetChoices(new[] { "All of them", "Only this channel" }, 1);
            share.SelectedIndexChanged += (s, e) => Changed();
            if (writesLists)
            {
                tgLegend.Text = "Talk groups";
                talkGroup.Cue = "Like 3104";
                talkGroup.Box.AccessibleName = "Talk group to add";
                dmrNote.Text = "Click the one it transmits on. The pencil changes a number or a name.";
            }

            notice = new Notice { Tone = Tone.Amber, Visible = false };

            // Channel Watch: which channel, and whether it is watched.
            if (this.watch != null)
            {
                watchLegend = Words.Legend("Watched channel");
                watchChoice = new ChoiceButton { AccessibleName = "Channel the radio watches" };
                var names = new string[this.watch.Channels.Count];
                int pick = 0;
                for (int i = 0; i < names.Length; i++)
                {
                    names[i] = this.watch.Channels[i].Name;
                    if (this.watch.Channels[i].Number == editing.Number)
                    {
                        pick = i;
                    }
                }
                watchChoice.SetChoices(names, pick);
                watchChoice.NoteAt = i => this.watch.Channels[i].RxText;
                watchChoice.SelectedIndexChanged += (s, e) => ShowChannel(this.watch.Channels[watchChoice.SelectedIndex]);
                activeLegend = Words.Legend("Channel Watch");
                activeTick = new TickLabel { Text = "Active", AccessibleName = "Channel Watch is on: the radio goes to this channel when a signal comes up on it" };
                activeTick.FitWidth();
                activeTick.Checked = this.watch.Active || this.watch.Kept == 0; // none kept: opened to set one up
                activeTick.CheckedChanged += (s, e) => Changed();
                watchNote = Words.Line("", Theme.Small, Theme.TextSoft);
                outTick = new TickLabel { Text = "Scan the output", AccessibleName = "The radio finds the repeater's tone, the receive tone, when a station is heard, saves it and unticks this" };
                inTick = new TickLabel { Text = "Scan the input", AccessibleName = "The radio finds the tone stations send the repeater, the transmit tone, when it hears one on the input, saves it and unticks this" };
                outTick.CheckedChanged += (s, e) => Changed();
                inTick.CheckedChanged += (s, e) => Changed();
                SetTicks(editing);
                watchRule = new Panel { BackColor = Theme.Line, Height = Theme.EdgeWidth };
                card.Controls.AddRange(new Control[] { watchLegend, watchChoice, activeLegend, activeTick, watchNote, watchRule, outTick, inTick });
            }

            card.Controls.AddRange(new Control[]
            {
                kindLegend, kind,
                zoneNameLegend, zoneNameCount, zoneName, zoneNote,
                modeLegend, mode, modeNote,
                nameLegend, nameCount, channelName, inZoneLegend, inZone,
                rxLegend, rxBox, offsetLegend, offset, offsetBox, freqNote, powerLegend, power, powerNote,
                txToneLegend, txTone, rxToneLegend, rxTone, toneNote,
                ccLegend, colourCode, slotLegend, slot, tgLegend, talkGroup, listLegend, tgList, dmrNote,
                tgRows, tgName, addTg, copyList, shareNote, share,
                notice,
            });

            cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            cancel.FitWidth();
            saveKey = new FlatButton { Text = "Save to radio", Kind = ButtonKind.Primary, Icon = Glyph.Check };
            saveKey.Width = Math.Max(saveKey.WidthFor(), S(140));
            saveKey.Click += (s, e) => Save();
            CancelButton = cancel;
            if (this.keeper != null || this.zoneKeeper != null)
            {
                deleteKey = new FlatButton { Text = (this.zoneKeeper != null) ? "Delete zone" : "Delete channel", Kind = ButtonKind.Quiet, Icon = Glyph.Trash };
                deleteKey.AccessibleName = (this.zoneKeeper != null) ? "Delete this zone from the radio" : "Delete this channel from the radio";
                deleteKey.FitWidth();
                deleteKey.Click += (s, e) => DeleteClicked();
                Controls.Add(deleteKey);
            }
            if (inZones != null)
            {
                card.Controls.Add(inZones);
            }
            if (this.keeper != null)
            {
                logsLegend = Words.Legend("Heard on this channel");
                dtmfLog = new FlatButton { AccessibleName = "DTMF log: the DTMF the radio decoded on this channel" };
                dtmfLog.Click += (s, e) => this.keeper.OpenCodes(HeardCodeKind.Dtmf);
                morseLog = new FlatButton { AccessibleName = "Morse log: the Morse the radio decoded on this channel" };
                morseLog.Click += (s, e) => this.keeper.OpenCodes(HeardCodeKind.Morse);
                ShowCodeCounts();
                card.Controls.AddRange(new Control[] { logsLegend, dtmfLog, morseLog });
            }
            if (scanKey != null)
            {
                card.Controls.Add(scanKey);
            }
            if (inputTick != null)
            {
                card.Controls.Add(inputTick);
            }
            if (rxOnlyTick != null)
            {
                card.Controls.Add(rxOnlyTick);
                card.Controls.Add(rxOnlyNote);
            }
            Controls.Add(card);
            Controls.Add(cancel);
            Controls.Add(saveKey);

            int tab = 0;
            foreach (Control c in new Control[] { watchChoice, activeTick, kind, mode, dtmfLog, morseLog, zoneName, channelName, inZone, inZones, rxBox, offset, offsetBox, power, rxOnlyTick, txTone, rxTone, scanKey, inTick, outTick, colourCode, slot, copyList, talkGroup, tgName, addTg, share, tgList, saveKey, cancel, deleteKey })
            {
                if (c != null)
                {
                    c.TabIndex = tab++;
                }
            }

            kind.SelectedIndexChanged += (s, e) => Changed();
            mode.SelectedIndexChanged += (s, e) => Changed();
            txTone.ToneChanged += (s, e) => Changed();
            rxTone.ToneChanged += (s, e) => Changed();
            power.SelectedIndexChanged += (s, e) => Changed();
            offset.SelectedIndexChanged += (s, e) =>
            {
                long rx;
                if (offset.SelectedIndex != OffsetSimplex && offsetBox.Text.Trim().Length == 0)
                {
                    long standard = RadioSettings.TryParseFrequency(rxBox.Text, out rx) ? NewChannel.StandardOffsetHz(rx) : 0;
                    if (standard > 0)
                    {
                        offsetBox.Text = RadioSettings.FrequencyText(standard);
                    }
                }
                Changed();
                if (offset.SelectedIndex != OffsetSimplex && offsetBox.Text.Trim().Length == 0)
                {
                    offsetBox.Box.Focus(); // no standard offset for this frequency: it is to be typed
                }
            };
            foreach (InputBox box in new[] { zoneName, channelName, rxBox, offsetBox, talkGroup })
            {
                box.Box.TextChanged += (s, e) => Changed();
                bool adds = writesLists && box == talkGroup; // Enter adds the talk group typed
                box.Box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.SuppressKeyPress = true;
                        if (adds)
                        {
                            AddTalkGroup();
                        }
                        else
                        {
                            Save();
                        }
                    }
                };
            }
            // The talk group to add: Enter in either box adds it; its name is
            // filled in from its number (the radio's contact, or the built-in
            // list) until one is typed.
            tgName.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    AddTalkGroup();
                }
            };
            tgName.Box.TextChanged += (s, e) =>
            {
                if (!fillingName)
                {
                    nameTyped = tgName.Text.Trim().Length > 0;
                }
            };
            talkGroup.Box.TextChanged += (s, e) =>
            {
                int number;
                if (!writesLists || nameTyped)
                {
                    return;
                }
                fillingName = true;
                tgName.Text = (int.TryParse(talkGroup.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0) ? NameFor(number) : "";
                fillingName = false;
            };
            if (editing != null)
            {
                FillFrom(editing);
            }
            else if (now != null && now.FrequencyHz == rxHz)
            {
                FillFromRadio(now);
            }
            Changed();
        }

        // How the window names talk groups and writes TG lists on the radio.
        // Each answers through Finished, with Connection.SetTgName or SetTgList.
        public sealed class TalkGroupWriter
        {
            public Action<int, string, List<int>> WriteList;  // number, name, talk groups
            public Action<int, string> Name;                  // talk group, name
        }

        // "Master", "100 mW" ... "40 W", "+W-".
        private static string[] PowerNames()
        {
            var names = new string[PowerValues.Length];
            for (int i = 0; i < PowerValues.Length; i++)
            {
                names[i] = RadioChannel.PowerWords(PowerValues[i]);
            }
            return names;
        }

        // The channel edited, as the radio has it.
        private void FillFrom(RadioChannel c)
        {
            kind.SelectedIndex = KindChannel;
            channelName.Text = c.Name;
            bool dmr = !c.IsFm;
            mode.SelectedIndex = Math.Max(0, Array.IndexOf(RadioSettings.Modes, c.ModeText));
            rxBox.Text = RadioSettings.FrequencyText(c.RxHz);
            long tx = (c.TxHz > 0) ? c.TxHz : c.RxHz;
            offset.SelectedIndex = (tx == c.RxHz) ? OffsetSimplex : (tx > c.RxHz) ? OffsetUp : OffsetDown;
            offsetBox.Text = (tx == c.RxHz) ? "" : RadioSettings.FrequencyText(Math.Abs(tx - c.RxHz));
            txTone.Tone = c.TxTone;
            rxTone.Tone = c.RxTone;
            colourCode.SetChoices(Codes(), Math.Max(0, Math.Min(15, c.ColourCode)));
            slot.SelectedIndex = (c.Slot == 2) ? 1 : 0;
            power.SetChoices(PowerNames(), Math.Max(0, Array.IndexOf(PowerValues, c.Power)));
            if (rxOnlyTick != null)
            {
                rxOnlyTick.Checked = c.RxOnly;
            }
            if (!writesLists)
            {
                talkGroup.Text = (c.TalkGroup > 0) ? c.TalkGroup.ToString(CultureInfo.InvariantCulture) : "";
            }
        }

        // A new channel from what the radio is on: the frequency, mode and
        // width are given already; the offset, the tones (not one a tone
        // scan is trying), the colour code and the time slot as well.
        private void FillFromRadio(RadioStatus r)
        {
            long tx = (r.TxHz > 0) ? r.TxHz : r.FrequencyHz;
            if (tx != r.FrequencyHz)
            {
                offset.SelectedIndex = (tx > r.FrequencyHz) ? OffsetUp : OffsetDown;
                offsetBox.Text = RadioSettings.FrequencyText(Math.Abs(tx - r.FrequencyHz));
            }
            if (r.IsFm && !r.ToneScanning)
            {
                txTone.Tone = r.TxTone;
                rxTone.Tone = r.RxTone;
            }
            if (!r.IsFm && r.ColourCode >= 0)
            {
                colourCode.SetChoices(Codes(), Math.Min(15, r.ColourCode));
            }
            if (!r.IsFm && r.Slot == 2)
            {
                slot.SelectedIndex = 1;
            }
        }

        private static string[] Codes()
        {
            var codes = new string[16];
            for (int i = 0; i < codes.Length; i++)
            {
                codes[i] = "CC " + i.ToString(CultureInfo.InvariantCulture);
            }
            return codes;
        }

        private int S(int pixels)
        {
            return (int)Math.Round(pixels * scale);
        }

        private static InputBox NameBox(string cue, string accessible)
        {
            var box = new InputBox { Cue = cue };
            box.Box.MaxLength = NewChannel.MaxName;
            box.Box.AccessibleName = accessible;
            return box;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.DarkTitleBar(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (zoneKeeper != null)
            {
                zoneName.Box.Focus();
            }
            else
            {
                channelName.Box.Focus();
            }
            if (editing != null)
            {
                openedAs = OpenedText();
            }
            if (keeper != null && keeper.Knows && zones.Count > 1)
            {
                keeper.AskZones();
            }
        }

        // The figures on the two log keys: also when a code comes while the
        // window is open, or some are deleted.
        public void ShowCodeCounts()
        {
            if (dtmfLog != null)
            {
                dtmfLog.Text = "DTMF log (" + keeper.CodeCount(HeardCodeKind.Dtmf).ToString(CultureInfo.InvariantCulture) + ")";
                morseLog.Text = "Morse log (" + keeper.CodeCount(HeardCodeKind.Morse).ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        // The zones that hold the channel edited, as the radio listed them;
        // null when it did not. The key then shows them ticked.
        public void SetZonesOf(int channel, List<RadioZone> found)
        {
            if (inZones == null || editing == null || channel != editing.Number || zonesAtRadio != null || !keeper.Knows)
            {
                return;
            }
            if (found == null)
            {
                inZones.Waiting = "The radio did not say";
                return;
            }
            var names = new string[zones.Count - 1];
            var holds = new bool[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int number = zones[i].Number;
                names[i] = zones[i].Name;
                holds[i] = found.Exists(z => z.Number == number);
            }
            zonesAtRadio = holds;
            inZones.SetChoices(names, holds);
            inZones.Waiting = null;
        }

        // A zone ticked that does not hold the channel, or one unticked that does.
        private bool ZoneTicksChanged
        {
            get
            {
                for (int i = 0; zonesAtRadio != null && i < zonesAtRadio.Length; i++)
                {
                    if (inZones.IsTicked(i) != zonesAtRadio[i])
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        // The next zone still to change, handed to the radio: those to put
        // the channel in first, then those to take it out of, so that a
        // refusal leaves it where it was. False when the radio has them all
        // as ticked.
        private bool NextZoneStep()
        {
            for (int pass = 0; zonesAtRadio != null && pass < 2; pass++)
            {
                bool add = pass == 0;
                for (int i = 0; i < zonesAtRadio.Length; i++)
                {
                    if (inZones.IsTicked(i) == add && zonesAtRadio[i] != add)
                    {
                        zoneStep = i;
                        zoneStepAdds = add;
                        saving = true;
                        saveKey.Enabled = false;
                        deleteKey.Enabled = false;
                        Say((add ? "Putting it in " : "Taking it out of ") + zones[i].Name + "...", Tone.Grey);
                        keeper.ZoneChannel(zones[i].Number, add);
                        return true;
                    }
                }
            }
            return false;
        }

        // Delete channel, or Delete zone: asked first, then the radio's answer awaited.
        private void DeleteClicked()
        {
            if (saving)
            {
                return;
            }
            bool sent;
            if (zoneKeeper != null)
            {
                sent = zoneKeeper.Delete();
            }
            else if (!keeper.Knows)
            {
                Say("Deleting a channel needs newer firmware on the radio: " + Connection.FirmwareForZoneEdit + ".", Tone.Amber);
                return;
            }
            else
            {
                List<string> names = null;
                if (zonesAtRadio != null)
                {
                    names = new List<string>();
                    for (int i = 0; i < zonesAtRadio.Length; i++)
                    {
                        if (zonesAtRadio[i])
                        {
                            names.Add(zones[i].Name);
                        }
                    }
                }
                sent = keeper.Delete(names);
            }
            if (!sent)
            {
                return;
            }
            deleting = true;
            saving = true;
            saveKey.Enabled = false;
            deleteKey.Enabled = false;
            Say("Deleting " + ((zoneKeeper != null) ? zoneKeeper.Zone.Name : editing.Name) + " from the radio...", Tone.Grey);
        }

        // The channel as the window shows it now, as EDITCH would say it: to
        // see later whether anything of it was changed. Null until it can be
        // read (a DMR channel before the radio's TG lists).
        private string OpenedText()
        {
            string problem;
            NewChannel c = Channel(out problem);
            return (c != null) ? c.RequestText() : null;
        }

        // Channel Watch: another channel picked. The window shows that one,
        // as the radio has it; what was typed for the one before is let go.
        private void ShowChannel(RadioChannel c)
        {
            if (saving || c == editing)
            {
                return;
            }
            editing = c;
            SetTicks(c);
            startNames.Clear();
            tgRows.Clear();
            tgRows.Empty = (!c.IsFm && lists == null && !listsFailed) ? "Reading the radio's talk groups..." : "None yet. Type a talk group below and press Add.";
            talkGroup.Text = "";
            FillFrom(c);
            if (lists != null || listsFailed)
            {
                SetTgLists(lists); // the rows from the channel's own TG list
            }
            Say(null, Tone.None);
            openedAs = OpenedText();
            Changed();
        }

        // Channel Watch is to be changed: another channel, Active, or a scan ticked or not.
        private bool WatchChanged
        {
            get { return watch != null && editing != null && (editing.Number != watch.Kept || activeTick.Checked != watch.Active || ScanBits != ((openedOut ? 1 : 0) | (openedIn ? 2 : 0))); }
        }

        // The ticks as the radio has them for the channel: Channel Watch's own channel, else none.
        private void SetTicks(RadioChannel c)
        {
            bool kept = c != null && c.Number == watch.Kept;
            openedOut = kept && watch.ScanOut;
            openedIn = kept && watch.ScanIn;
            outTick.Checked = openedOut;
            inTick.Checked = openedIn;
        }

        // The scans the window asks for: only those it shows (FM; the input with an offset).
        private int ScanBits
        {
            get
            {
                if (outTick == null || Mode == "DMR")
                {
                    return 0;
                }
                return (outTick.Checked ? 1 : 0) | ((inTick.Checked && watchTxHz != watchRxHz) ? 2 : 0);
            }
        }

        private void SendWatch()
        {
            WatchActive = activeTick.Checked;
            WatchScan = ScanBits;
            string why = watch.Send(editing.Number, WatchActive, WatchScan);
            if (why != null)
            {
                saving = false;
                WatchScan = -1;
                Say(why, Tone.Amber);
                Changed();
                return;
            }
            watchSent = true;
            saving = true;
            saveKey.Enabled = false;
            Say("Saving Channel Watch to the radio...", Tone.Grey);
        }

        private bool IsZone { get { return kind.SelectedIndex != KindChannel; } }

        // FMW, FMN or DMR (RadioSettings.Modes).
        private string Mode { get { return RadioSettings.Modes[Math.Max(0, mode.SelectedIndex)]; } }

        // The radio's TG lists, or null when it could not send them.
        public void SetTgLists(List<RadioTgList> found)
        {
            lists = found;
            listsFailed = found == null;
            var names = new List<string> { "None" };
            if (found != null)
            {
                foreach (RadioTgList t in found)
                {
                    names.Add((t.Name.Length > 0) ? t.Name : "List " + t.Number.ToString(CultureInfo.InvariantCulture));
                }
            }
            else
            {
                names[0] = "None (the radio did not list them)";
            }
            int pick = 0;
            if (found != null && editing != null)
            {
                pick = found.FindIndex(t => t.Number == editing.TgList) + 1; // 0, None, when it is not among them
            }
            tgList.SetChoices(names.ToArray(), pick);
            if (writesLists)
            {
                var copies = new List<string> { (found == null) ? "The radio did not list its TG lists" : (found.Count == 0) ? "The radio has no TG lists to copy" : "Copy a TG list..." };
                if (found != null)
                {
                    foreach (RadioTgList t in found)
                    {
                        copies.Add(ListTitle(t) + " (" + t.TalkGroups.Count.ToString(CultureInfo.InvariantCulture) + ")");
                    }
                }
                copyList.SetChoices(copies.ToArray(), 0);
                copyList.Enabled = found != null && found.Count > 0;
                RadioTgList own = OwnList();
                if (own != null && own.Used > 1)
                {
                    string count = own.Used.ToString(CultureInfo.InvariantCulture);
                    shareNote.Text = ListTitle(own) + " is the TG list of " + count + " channels. Change it for:";
                    share.SetChoices(new[] { "All " + count + " channels", "Only this channel" }, 1); // the others stay as they are unless asked
                }
                if (!tgRows.Touched && editing != null && !editing.IsFm)
                {
                    var start = new List<TalkGroup>();
                    if (own != null && own.TalkGroups.Count > 0)
                    {
                        own.TalkGroups.ForEach(t => start.Add(new TalkGroup { Number = t.Number, Name = t.Name }));
                    }
                    else if (editing.TalkGroup > 0)
                    {
                        start.Add(new TalkGroup { Number = editing.TalkGroup, Name = RadioName(editing.TalkGroup) ?? "" });
                    }
                    Remember(start);
                    tgRows.Set(start);
                    tgRows.Chosen = editing.TalkGroup; // its own; the first when the list does not hold it
                }
                tgRows.Empty = (found == null && editing != null && !editing.IsFm) ? "The radio did not list its talk groups." : "None yet. Type a talk group below and press Add.";
            }
            if (editing != null && openedAs == null && !tgRows.Touched)
            {
                openedAs = OpenedText(); // a DMR channel can be read now
            }
            Changed();
        }

        private static string ListTitle(RadioTgList t)
        {
            return (t.Name.Length > 0) ? t.Name : "List " + t.Number.ToString(CultureInfo.InvariantCulture);
        }

        // The TG list of the channel edited, as the radio listed it; null for
        // none, for a new channel, and before the lists are read.
        private RadioTgList OwnList()
        {
            if (editing == null || editing.IsFm || editing.TgList == 0 || lists == null)
            {
                return null;
            }
            return lists.Find(t => t.Number == editing.TgList);
        }

        // The name the radio's contact for a talk group has, as its TG lists
        // said it; null when no list holds that talk group.
        private string RadioName(int number)
        {
            if (lists != null)
            {
                foreach (RadioTgList t in lists)
                {
                    TalkGroup found = t.TalkGroups.Find(m => m.Number == number);
                    if (found != null)
                    {
                        return found.Name;
                    }
                }
            }
            return null;
        }

        // Rows given their names by the radio: what Save compares with, to
        // send only the names typed or changed here.
        private void Remember(IEnumerable<TalkGroup> rows)
        {
            foreach (TalkGroup t in rows)
            {
                startNames[t.Number] = t.Name;
            }
        }

        // A name to offer for a talk group being added: the radio's contact's,
        // unless it is only the "TG 3104" the radio makes up; then the
        // built-in table's.
        private string NameFor(int number)
        {
            string radio = "";
            if (lists != null)
            {
                foreach (RadioTgList t in lists)
                {
                    TalkGroup found = t.TalkGroups.Find(m => m.Number == number && m.Name.Length > 0);
                    if (found != null)
                    {
                        radio = found.Name;
                        break;
                    }
                }
            }
            if (radio.Length > 0 && radio != "TG " + number.ToString(CultureInfo.InvariantCulture))
            {
                return radio;
            }
            string table = TalkGroupNames.For(number);
            return (table.Length > 0) ? table : radio;
        }

        private void AddTalkGroup()
        {
            if (tgRows.Editing && !tgRows.Commit())
            {
                return;
            }
            string text = talkGroup.Text.Trim();
            int number;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > NewChannel.MaxTalkGroup)
            {
                Say((text.Length == 0) ? "Type the talk group's number, like 3104, then press Add." : "A talk group is a number, like 3104.", Tone.Amber);
                return;
            }
            if (tgRows.Has(number))
            {
                talkGroup.Text = "";
                Say(number.ToString(CultureInfo.InvariantCulture) + " is in the list already.", Tone.Amber);
                return;
            }
            if (tgRows.Count >= NewChannel.MaxTalkGroupsInList)
            {
                Say("The radio holds 32 talk groups for a channel at most. Take one out first.", Tone.Amber);
                return;
            }
            if (noticeShown && notice.Tone == Tone.Amber)
            {
                Say(null, Tone.None);
            }
            tgRows.Add(new TalkGroup { Number = number, Name = NewChannel.CleanName(tgName.Text) });
            talkGroup.Text = "";
            fillingName = true;
            tgName.Text = "";
            fillingName = false;
            nameTyped = false;
            talkGroup.Box.Focus();
        }

        // A list picked to copy: its talk groups replace the rows.
        private void CopyList()
        {
            int i = copyList.SelectedIndex - 1;
            if (lists == null || i < 0 || i >= lists.Count)
            {
                return;
            }
            var copy = new List<TalkGroup>();
            lists[i].TalkGroups.ForEach(t => copy.Add(new TalkGroup { Number = t.Number, Name = t.Name }));
            Remember(copy);
            int keep = tgRows.Chosen;
            tgRows.Set(copy);
            if (tgRows.Has(keep))
            {
                tgRows.Chosen = keep;
            }
            copyList.SetChoices(CopyChoices(), 0);
        }

        private string[] CopyChoices()
        {
            var copies = new List<string> { "Copy a TG list..." };
            lists.ForEach(t => copies.Add(ListTitle(t) + " (" + t.TalkGroups.Count.ToString(CultureInfo.InvariantCulture) + ")"));
            return copies.ToArray();
        }

        // Whether to ask if the channel's own list, which other channels use
        // too, is to change for all of them.
        private bool AsksShare()
        {
            RadioTgList own = OwnList();
            return writesLists && own != null && own.Used > 1 && tgRows.Count >= 2 && !own.Holds(tgRows.Numbers());
        }

        // A name for a new TG list: the channel's, made different from the
        // radio's other lists with a number when it must be.
        private string NewListName(string channel)
        {
            string name = channel;
            for (int k = 2; lists.Exists(t => t.Name == name); k++)
            {
                string tail = " " + k.ToString(CultureInfo.InvariantCulture);
                name = channel.Substring(0, Math.Min(channel.Length, NewChannel.MaxName - tail.Length)).TrimEnd() + tail;
            }
            return name;
        }

        private int FreeList()
        {
            for (int n = 1; n <= NewChannel.MaxTgLists; n++)
            {
                if (!lists.Exists(t => t.Number == n))
                {
                    return n;
                }
            }
            return 0;
        }

        // What the radio said to the request Save handed it.
        public void Finished(string what, string name, string result)
        {
            if (what == Connection.SetWatch)
            {
                if (!saving || !watchSent)
                {
                    return;
                }
                watchSent = false;
                saving = false;
                if (result == "ok")
                {
                    WatchSaved = true;
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
                ScanAsked = false;
                WatchScan = -1;
                Say(WatchRefusal(result, name), Tone.Amber);
                Changed();
                return;
            }
            if (what == Connection.SetZoneAdd || what == Connection.SetZoneDrop)
            {
                // The channel is in that zone now, or out of it: the next, or done.
                if (!saving || zoneStep < 0)
                {
                    return;
                }
                int index = zoneStep;
                zoneStep = -1;
                saving = false;
                if (result == "ok")
                {
                    zonesAtRadio[index] = zoneStepAdds;
                    ZonesChanged = true;
                    if (!NextZoneStep())
                    {
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                    return;
                }
                ScanAsked = false;
                Say(ZoneRefusal(result, zones[index].Name), Tone.Amber);
                Changed();
                return;
            }
            if (what == Connection.SetDeleteChannel || what == Connection.SetDeleteZone)
            {
                if (!deleting)
                {
                    return;
                }
                deleting = false;
                saving = false;
                if (result == "ok")
                {
                    Deleted = true;
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
                Say(DeleteRefusal(result), Tone.Amber);
                Changed();
                return;
            }
            if (what == Connection.SetZoneName)
            {
                if (!saving || zoneKeeper == null || deleting)
                {
                    return;
                }
                saving = false;
                if (result == "ok")
                {
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
                Say(Refusal(result, SavedName), Tone.Amber);
                Changed();
                return;
            }
            if (what == Connection.SetTgName || what == Connection.SetTgList)
            {
                // A name or the list is written: the next step, the channel last.
                if (!saving || pending == null)
                {
                    return;
                }
                if (result == "ok")
                {
                    NextStep();
                    return;
                }
                steps.Clear();
                pending = null;
                saving = false;
                ScanAsked = false;
                Say(Refusal(result, name), Tone.Amber);
                Changed();
                return;
            }
            bool mine = (what == Connection.SetNewZone) == IsZone;
            if (!saving || !mine)
            {
                return;
            }
            saving = false;
            pending = null;
            if (result == "ok")
            {
                ChannelSaved = true;
                if (watch != null)
                {
                    openedAs = sentAs; // saved: Save again sends only what is still to go
                    if (WatchChanged)
                    {
                        SendWatch();
                        return;
                    }
                }
                if (keeper != null)
                {
                    openedAs = sentAs; // saved: Save again sends only what is still to go
                    if (NextZoneStep())
                    {
                        return; // the zones ticked and unticked, one at a time
                    }
                }
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            ScanAsked = false;
            Say(Refusal(result, name), Tone.Amber);
            Changed();
        }

        // Why the radio did not put the channel in a zone, or take it out.
        private string ZoneRefusal(string result, string zone)
        {
            switch (result)
            {
                case "zone full":
                    return zone + " is full: the radio has no room in it for another channel. Untick it, or take a channel out of " + zone + " first.";
                case "no such zone":
                    return "The radio does not have the zone " + zone + " any more. Close this window: the zones are read again.";
                case "no answer from the radio":
                    return "The radio did not answer. Press Save again.";
                default:
                    return Refusal(result, zone);
            }
        }

        // Why the radio did not delete the channel, or the zone.
        private string DeleteRefusal(string result)
        {
            bool zone = zoneKeeper != null;
            switch (result)
            {
                case "transmitting":
                    return "The radio is transmitting. Press Delete again when it has finished.";
                case "menu open":
                    return "A menu is open on the radio. Close it on the radio, then press Delete again.";
                case "typing":
                    return "Figures are half typed on the radio. Press Back on the radio, then press Delete again.";
                case "sending":
                    return "The radio is sending a packet. Press Delete again in a moment.";
                case "last channel":
                    return "This is the radio's only channel, and the radio keeps one. Add another with New first.";
                case "no such channel":
                    return "The radio does not have this channel any more. Close this window: the list is read again.";
                case "no such zone":
                    return "The radio does not have this zone any more. Close this window: the zones are read again.";
                case "write failed":
                    return "The radio could not write its memory. Press Delete again.";
                case "no answer from the radio":
                    return "The radio did not answer. It may have deleted it all the same: close this window and look at the list before trying again.";
                case "link lost":
                    return "The radio is not connected.";
                case "bad request":
                    return "Deleting a " + (zone ? "zone" : "channel") + " needs newer firmware on the radio: " + Connection.FirmwareForZoneEdit + ".";
                default:
                    return "The radio did not delete it: " + result + ".";
            }
        }

        private string WatchRefusal(string result, string name)
        {
            switch (result)
            {
                case "out of band":
                    return "The radio cannot receive this channel's frequency, so it cannot watch it.";
                case "not FM":
                    return "A tone scan is for FM. This channel is DMR on the radio.";
                case "no input":
                    return "This channel is simplex on the radio: it has no input to scan.";
                case "input out of band":
                    return "The radio cannot listen on the input frequency: it is outside the radio's bands.";
                case "bad request":
                    return "Setting Channel Watch from here needs newer firmware on the radio: " + Connection.FirmwareForWatch + ".";
                case "no answer from the radio":
                    return "The radio did not answer. Press Save again.";
                default:
                    return Refusal(result, name);
            }
        }

        private string ToneHint
        {
            get
            {
                if (watch != null)
                {
                    if ((openedOut || openedIn) && watch.Why != null && ScanBits != 0)
                    {
                        return "The radio could not start the scan last time: " + watch.Why + ". It keeps trying.";
                    }
                    return (openedOut || openedIn) ? "Ticked: the radio is still looking. It saves each tone and unticks it."
                                                   : "A ticked scan finds the tone on the air.";
                }
                return (scanner != null) ? "Scan finds a repeater's tone and saves it." : "";
            }
        }

        private void SayTone(string text, Color ink)
        {
            toneNote.Text = text;
            toneNote.ForeColor = ink;
        }

        // Scan: the window closes and the radio scans, which can take a long
        // time; the Channel page tells how it goes and what it found, and
        // the display's lit SCAN key ends it. What was typed is saved first, if
        // anything was changed: the tone found is written into the channel
        // as the radio holds it.
        // (Channel Watch's window has no Scan key: its ticks ask the radio to
        // find the tones when stations are heard, and Save sends them.)
        private void ScanClicked()
        {
            if (saving)
            {
                return;
            }
            string why = scanner.Check(editing);
            if (why != null)
            {
                SayTone(why, Theme.AmberInk);
                return;
            }
            string problem;
            NewChannel c = Channel(out problem);
            if (c != null && problem == null)
            {
                problem = c.Problem();
            }
            if (problem != null)
            {
                Say(problem, Tone.Amber);
                return;
            }
            ScanAsked = true;
            ScanInputHz = (inputTick != null && inputTick.Checked && Mode != "DMR") ? inputHz : 0;
            if (c.RequestText() != openedAs || WatchChanged || ZoneTicksChanged)
            {
                Save(); // the scan is asked for once the radio has saved it and the window closed
                if (!saving)
                {
                    ScanAsked = false;
                }
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private string Refusal(string result, string name)
        {
            switch (result)
            {
                case "transmitting":
                    return "The radio is transmitting. Press Save again when it has finished.";
                case "menu open":
                    return "A menu is open on the radio. Close it on the radio, then press Save again.";
                case "typing":
                    return "Figures are half typed on the radio. Press Back on the radio, then press Save again.";
                case "sending":
                    return "The radio is sending a packet. Press Save again in a moment.";
                case "name exists":
                    return "The radio has a zone called " + name + " already. Give this one another name.";
                case "no room":
                    return IsZone ? "The radio has no room for another zone." : "All 1024 of the radio's channels are in use.";
                case "zone full":
                    return "That zone is full. Put the channel in another zone.";
                case "no such zone":
                    return (zoneKeeper != null) ? "The radio does not have this zone any more. Close this window: the zones are read again."
                                                : "The radio does not have that zone any more. Close this window and press New again.";
                case "no such channel":
                    return "The radio does not have this channel any more. Close this window: the list is read again.";
                case "no such TG list":
                    return "The radio does not have that TG list any more. Pick another.";
                case "contacts full":
                    if (writesLists)
                    {
                        return "The radio's 1024 contacts are all in use: it has no room for a contact for a new talk group. Take out the talk groups it has no contact for, or delete contacts with the CPS.";
                    }
                    return "The radio has no room for a contact for that talk group. Leave the talk group empty and pick a TG list.";
                case "out of band":
                    return "The radio cannot use that frequency.";
                case "write failed":
                    return "The radio could not write its memory. Press Save again.";
                case "no answer from the radio":
                    if (editing != null)
                    {
                        return "The radio did not answer. Press Save again.";
                    }
                    return "The radio did not answer. It may have saved it all the same: close this window and look at the zone's channels before trying again.";
                case "link lost":
                    return "The radio is not connected.";
                default:
                    return "The radio did not save it: " + result + ".";
            }
        }

        // Something was chosen or typed: what shows, what can be saved.
        private void Changed()
        {
            if (!IsZone && Mode == "DMR" && !listsAsked)
            {
                listsAsked = true;
                askTgLists();
            }
            int zoneLength = NewChannel.CleanName(zoneName.Text).Length;
            zoneNameCount.Text = zoneLength.ToString(CultureInfo.InvariantCulture) + " / 16";
            nameCount.Text = NewChannel.CleanName(channelName.Text).Length.ToString(CultureInfo.InvariantCulture) + " / 16";
            modeNote.Text = (Mode == "DMR") ? "Digital: a DMR repeater or hotspot."
                          : (Mode == "FMN") ? "Analogue, 12.5 kHz wide."
                          : "Analogue, 25 kHz wide.";
            if (watch != null)
            {
                watchNote.Text = activeTick.Checked ? "Jumps to it on a signal." : "Off. The channel is kept.";
                toneNote.Text = ToneHint;
            }
            offsetBox.Enabled = offset.SelectedIndex != OffsetSimplex;
            string pw = PowerValues[Math.Max(0, power.SelectedIndex)];
            bool rxOnly = rxOnlyTick != null && rxOnlyTick.Checked;
            power.Enabled = !rxOnly;
            powerNote.Text = rxOnly ? "The radio will not transmit on this channel."
                           : (pw == "radio") ? "The power set on the radio, with its power keys."
                           : (pw == "+W-") ? "The User Power set in the radio's Options."
                           : "Always this power on this channel.";

            long rx, tx;
            string problem;
            Frequencies(out rx, out tx, out problem);
            freqNote.Text = (problem != null) ? ""
                          : rxOnly ? "Receives on " + RadioSettings.FrequencyText(rx) + " MHz."
                          : "Receives on " + RadioSettings.FrequencyText(rx) + " MHz, transmits on " + RadioSettings.FrequencyText(tx) + " MHz.";
            if (outTick != null)
            {
                watchRxHz = (problem == null) ? rx : 0;
                watchTxHz = (problem == null) ? tx : 0;
                string outText = "Scan the output" + ((watchRxHz != 0) ? ", " + RadioSettings.FrequencyText(watchRxHz) + " MHz" : "");
                string inText = "Scan the input" + ((watchTxHz != 0) ? ", " + RadioSettings.FrequencyText(watchTxHz) + " MHz" : "");
                if (outTick.Text != outText || inTick.Text != inText)
                {
                    outTick.Text = outText;
                    inTick.Text = inText;
                    outTick.FitWidth();
                    inTick.FitWidth();
                }
            }
            if (inputTick != null)
            {
                // The input is where the channel transmits: a repeater's has one of its own.
                inputHz = (problem == null && tx != rx) ? tx : 0;
                if (inputHz != 0)
                {
                    inputTick.Text = "Scan on the input, " + RadioSettings.FrequencyText(inputHz) + " MHz";
                    inputTick.FitWidth();
                }
            }
            saveKey.Enabled = !saving;
            if (deleteKey != null)
            {
                deleteKey.Enabled = !saving;
            }
            if (!saving && noticeShown && notice.Tone == Tone.Grey)
            {
                Say(null, Tone.None);
            }
            Arrange();
        }

        // The frequencies typed, or why they cannot be read.
        private void Frequencies(out long rx, out long tx, out string problem)
        {
            tx = 0;
            problem = null;
            if (!RadioSettings.TryParseFrequency(rxBox.Text, out rx))
            {
                problem = "Type the receive frequency in MHz, like 446.150.";
                return;
            }
            tx = rx;
            if (offset.SelectedIndex != OffsetSimplex)
            {
                long shift;
                if (!RadioSettings.TryParseFrequency(offsetBox.Text, out shift) || shift > 450000000) // up to a split from 2 m to 70 cm
                {
                    problem = "Type the offset in MHz, like 0.600 or 5.000.";
                    return;
                }
                tx = (offset.SelectedIndex == OffsetUp) ? rx + shift : rx - shift;
            }
        }

        private void Save()
        {
            if (saving)
            {
                return;
            }
            string problem;
            if (zoneKeeper != null)
            {
                // A zone edited: its name, when it was changed.
                string name = NewChannel.CleanName(zoneName.Text);
                if (name == zoneKeeper.Zone.Name)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    return;
                }
                problem = (name.Length == 0) ? "Give the zone a name." : ZoneNameTaken(name) ? "The radio has a zone called " + name + " already. Give this one another name." : null;
                if (problem == null)
                {
                    zoneKeeper.Rename(name);
                    Handed("zone", name, null);
                    return;
                }
                Say(problem, Tone.Amber);
                return;
            }
            if (IsZone)
            {
                string name = NewChannel.CleanName(zoneName.Text);
                problem = (name.Length == 0) ? "Give the zone a name." : ZoneNameTaken(name) ? "The radio has a zone called " + name + " already. Give this one another name." : null;
                if (problem == null)
                {
                    problem = sendZone(name);
                    if (problem == null)
                    {
                        Handed("zone", name, null);
                        return;
                    }
                }
                Say(problem, Tone.Amber);
                return;
            }

            if (tgRows.Editing && !tgRows.Commit())
            {
                return;
            }
            NewChannel c = Channel(out problem);
            if (c != null)
            {
                problem = c.Problem();
                if (problem == null && watch != null && c.RequestText() == openedAs)
                {
                    // Nothing of the channel changed: Channel Watch alone, or nothing at all.
                    if (WatchChanged)
                    {
                        SendWatch();
                    }
                    else
                    {
                        DialogResult = DialogResult.Cancel;
                        Close();
                    }
                    return;
                }
                if (problem == null && keeper != null && openedAs != null && c.RequestText() == openedAs)
                {
                    // Nothing of the channel changed: its zones alone, or nothing at all.
                    SavedKind = "channel";
                    SavedName = c.Name;
                    SavedZone = null;
                    if (!NextZoneStep())
                    {
                        DialogResult = DialogResult.Cancel;
                        Close();
                    }
                    return;
                }
                sentAs = (problem == null) ? c.RequestText() : null;
                if (problem == null && writesLists && c.Dmr)
                {
                    // In order, each when the one before is answered (Finished):
                    // the names typed or changed, the TG list, the channel.
                    steps.Clear();
                    foreach (TalkGroup t in tgRows.Rows())
                    {
                        if (NameToSend(t))
                        {
                            int number = t.Number;
                            string name = t.Name;
                            steps.Enqueue(() => writer.Name(number, name));
                        }
                    }
                    if (listToWrite > 0)
                    {
                        int list = listToWrite;
                        string listName = listToWriteName;
                        List<int> numbers = tgRows.Numbers();
                        steps.Enqueue(() => writer.WriteList(list, listName, numbers));
                    }
                    pending = c;
                    steps.Enqueue(() => sendChannel(c));
                    Handed("channel", c.Name, c.Editing ? null : inZone.SelectedIndex < zones.Count - 1 ? zones[inZone.SelectedIndex].Name : "All Channels");
                    NextStep();
                    return;
                }
                else if (problem == null)
                {
                    problem = sendChannel(c);
                }
                if (problem == null)
                {
                    Handed("channel", c.Name, c.Editing ? null : inZone.SelectedIndex < zones.Count - 1 ? zones[inZone.SelectedIndex].Name : "All Channels");
                    return;
                }
            }
            Say(problem, Tone.Amber);
        }

        private void NextStep()
        {
            if (steps.Count > 0)
            {
                steps.Dequeue()();
            }
        }

        // Whether a row's name is to be written to the radio: typed or changed
        // here (an empty name is left to the radio, which calls a new contact
        // TG 3104).
        private bool NameToSend(TalkGroup t)
        {
            if (t.Name.Length == 0)
            {
                return false;
            }
            string radio = RadioName(t.Number);
            if (radio != null)
            {
                return radio != t.Name;
            }
            string start;
            return !startNames.TryGetValue(t.Number, out start) || start != t.Name;
        }

        private void Handed(string what, string name, string zone)
        {
            saving = true;
            SavedKind = what;
            SavedName = name;
            SavedZone = zone;
            saveKey.Enabled = false;
            if (deleteKey != null)
            {
                deleteKey.Enabled = false;
            }
            Say("Saving " + name + " to the radio...", Tone.Grey);
        }

        private bool ZoneNameTaken(string name)
        {
            for (int i = 0; i < zones.Count - 1; i++)
            {
                if (zones[i].Name == name)
                {
                    return true;
                }
            }
            return false;
        }

        // The channel as typed; null, and why, when something cannot be read.
        private NewChannel Channel(out string problem)
        {
            var c = new NewChannel
            {
                Number = (editing != null) ? editing.Number : 0,
                Name = NewChannel.CleanName(channelName.Text),
                Zone = zones[Math.Max(0, inZone.SelectedIndex)].Number,
                Mode = Mode,
                Power = knowsPower ? PowerValues[Math.Max(0, power.SelectedIndex)] : "",
                RxOnly = (rxOnlyTick != null && knowsRxOnly) ? rxOnlyTick.Checked : (bool?)null,
            };
            long rx, tx;
            Frequencies(out rx, out tx, out problem);
            if (problem != null)
            {
                return null;
            }
            c.RxHz = rx;
            c.TxHz = tx;
            if (c.Dmr)
            {
                c.ColourCode = colourCode.SelectedIndex;
                c.Slot = slot.SelectedIndex + 1;
                if (writesLists)
                {
                    return TalkGroupsOf(c, out problem);
                }
                string tg = talkGroup.Text.Trim();
                int number = 0;
                if (tg.Length > 0 && (!int.TryParse(tg, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > NewChannel.MaxTalkGroup))
                {
                    problem = "A talk group is a number, like 3100. Leave it empty for the TG list's.";
                    return null;
                }
                c.TalkGroup = number;
                c.TgList = (lists != null && tgList.SelectedIndex > 0) ? lists[tgList.SelectedIndex - 1].Number : 0;
                if (lists == null && !listsFailed && editing != null && !editing.IsFm)
                {
                    c.TgList = editing.TgList; // the radio's lists not read yet: the channel keeps its own
                }
                if (c.TalkGroup == 0 && c.TgList == 0)
                {
                    problem = "Type the talk group to transmit to, or pick a TG list.";
                    return null;
                }
            }
            else
            {
                c.TxTone = txTone.Tone;
                c.RxTone = rxTone.Tone;
            }
            return c;
        }

        // The channel's talk group (the row chosen), and the TG list that holds them all: its own
        // as it is, its own written again, one with just these talk groups,
        // or a new one (listToWrite says which to write first). One talk
        // group alone is the channel's contact, without a list.
        private NewChannel TalkGroupsOf(NewChannel c, out string problem)
        {
            problem = null;
            listToWrite = 0;
            listToWriteName = null;
            List<int> numbers = tgRows.Numbers();
            if (numbers.Count == 0)
            {
                problem = (talkGroup.Text.Trim().Length > 0) ? "Press Add to put the talk group you typed in the list." : "Add the talk groups it uses: type a number and press Add.";
                return null;
            }
            if (lists == null)
            {
                problem = listsFailed ? "The radio did not list its TG lists. Close this window and try again." : "Still reading the radio's TG lists. Press Save again in a moment.";
                return null;
            }
            c.TalkGroup = tgRows.Chosen;
            RadioTgList own = OwnList();
            RadioTgList same = lists.Find(t => t.Holds(numbers));
            if (own != null && own.Holds(numbers))
            {
                c.TgList = own.Number;
            }
            else if (numbers.Count == 1)
            {
                c.TgList = 0;
            }
            else if (own != null && (own.Used <= 1 || share.SelectedIndex == 0))
            {
                c.TgList = own.Number;
                listToWrite = own.Number;
                listToWriteName = ListTitle(own);
            }
            else if (same != null)
            {
                c.TgList = same.Number;
            }
            else
            {
                c.TgList = FreeList();
                if (c.TgList == 0)
                {
                    problem = "All 76 of the radio's TG lists are in use. Copy one that is close, or delete a list with the CPS.";
                    return null;
                }
                listToWrite = c.TgList;
                listToWriteName = NewListName(c.Name);
            }
            return c;
        }

        private void Say(string text, Tone tone)
        {
            if (text == null)
            {
                noticeShown = false;
                notice.Visible = false;
            }
            else
            {
                noticeShown = true;
                notice.Visible = true;
                notice.Say(text, tone);
            }
            Arrange();
        }

        // Top to bottom in the panel, two to a row; the keys under it; the
        // window as tall as that.
        private void Arrange()
        {
            if (arranging)
            {
                return;
            }
            arranging = true;
            try
            {
                Place();
            }
            finally
            {
                arranging = false;
            }
        }

        private void Place()
        {
            int outer = S(16);
            int pad = S(20);
            int cardWidth = ClientSize.Width - outer * 2;
            int width = cardWidth - pad * 2;
            int half = (width - S(20)) / 2;
            int right = pad + width - half;
            int countWidth = S(80);
            bool zone = IsZone, dmr = !zone && Mode == "DMR", fm = !zone && !dmr;
            card.SetBounds(outer, outer, cardWidth, 10);

            bool edit = editing != null;
            foreach (Control c in new Control[] { zoneNameLegend, zoneNameCount, zoneName, zoneNote })
            {
                c.Visible = zone;
            }
            foreach (Control c in new Control[] { modeLegend, mode, modeNote, nameLegend, nameCount, channelName, inZoneLegend, inZone,
                                                  rxLegend, rxBox, offsetLegend, offset, offsetBox, freqNote })
            {
                c.Visible = !zone;
            }
            foreach (Control c in new Control[] { powerLegend, power, powerNote, rxOnlyTick })
            {
                if (c != null)
                {
                    c.Visible = !zone && knowsPower;
                }
            }
            rxOnlyNote.Visible = !zone && rxOnlyTick != null && !knowsRxOnly;
            foreach (Control c in new Control[] { txToneLegend, txTone, rxToneLegend, rxTone, toneNote })
            {
                c.Visible = fm;
            }
            if (scanKey != null)
            {
                scanKey.Visible = fm;
            }
            if (inputTick != null)
            {
                inputTick.Visible = fm && inputHz != 0;
            }
            if (outTick != null)
            {
                outTick.Visible = fm;
                inTick.Visible = fm && watchTxHz != watchRxHz;
            }
            foreach (Control c in new Control[] { ccLegend, colourCode, slotLegend, slot, tgLegend, talkGroup, dmrNote })
            {
                c.Visible = dmr;
            }
            foreach (Control c in new Control[] { listLegend, tgList })
            {
                c.Visible = dmr && !writesLists;
            }
            foreach (Control c in new Control[] { tgRows, tgName, addTg, copyList })
            {
                c.Visible = dmr && writesLists;
            }
            bool asksShare = dmr && AsksShare();
            shareNote.Visible = share.Visible = asksShare;

            int y = S(16);
            if (watch != null)
            {
                watchLegend.SetBounds(pad, y, half, watchLegend.Height);
                activeLegend.SetBounds(right, y, half, activeLegend.Height);
                y += watchLegend.Height + S(4);
                watchChoice.SetBounds(pad, y, half, watchChoice.Height);
                activeTick.Location = new Point(right, y + (watchChoice.Height - activeTick.Height) / 2);
                int noteLeft = activeTick.Right + S(12);
                watchNote.SetBounds(noteLeft, y, Math.Max(S(40), pad + width - noteLeft), watchChoice.Height);
                y += watchChoice.Height + S(14);
                watchRule.SetBounds(pad, y, width, Theme.EdgeWidth);
                y += watchRule.Height + S(14);
            }
            bool inMany = edit && inZones != null; // Edit: the Zones key beside the name
            kindLegend.Visible = kind.Visible = !edit && zoneKeeper == null;
            inZone.Visible = !zone && !edit;
            inZoneLegend.Visible = !zone && (!edit || inMany);
            if (inZones != null)
            {
                inZones.Visible = inMany;
            }
            if (!edit && zoneKeeper == null)
            {
                kindLegend.SetBounds(pad, y, width, kindLegend.Height);
                y += kindLegend.Height + S(4);
                kind.Location = new Point(pad, y);
                y += kind.Height + S(18);
            }

            if (zone)
            {
                zoneNameLegend.SetBounds(pad, y, width - countWidth, zoneNameLegend.Height);
                zoneNameCount.SetBounds(pad + width - countWidth, y, countWidth, zoneNameCount.Height);
                y += zoneNameLegend.Height + S(4);
                zoneName.SetBounds(pad, y, width, zoneName.Height);
                y += zoneName.Height + S(6);
                zoneNote.SetBounds(pad, y, width, zoneNote.Height);
                y += zoneNote.Height + S(16);
            }
            else
            {
                modeLegend.SetBounds(pad, y, width, modeLegend.Height);
                if (logsLegend != null)
                {
                    // The two logs at the right, and the mode's note beside its
                    // legend to make room: the window grows no taller. FM only,
                    // as the radio's decoders are.
                    logsLegend.Visible = dtmfLog.Visible = morseLog.Visible = fm;
                    int top = y + modeLegend.Height + S(4), key = (half - S(8)) / 2;
                    modeLegend.Width = Theme.Measure(modeLegend.Text, modeLegend.Font).Width + S(24);
                    logsLegend.SetBounds(right, y, half, logsLegend.Height);
                    dtmfLog.SetBounds(right, top, key, mode.Height);
                    morseLog.SetBounds(right + half - key, top, key, mode.Height);
                }
                y += modeLegend.Height + S(4);
                mode.Location = new Point(pad, y);
                if (logsLegend != null)
                {
                    modeNote.SetBounds(modeLegend.Right, modeLegend.Top, right - S(8) - modeLegend.Right, modeLegend.Height);
                }
                else
                {
                    modeNote.SetBounds(mode.Right + S(14), y, Math.Max(S(40), pad + width - mode.Right - S(14)), mode.Height);
                }
                y += mode.Height + S(18);

                int nameWidth = (edit && !inMany) ? width : half;
                nameLegend.SetBounds(pad, y, nameWidth - countWidth, nameLegend.Height);
                nameCount.SetBounds(pad + nameWidth - countWidth, y, countWidth, nameCount.Height);
                inZoneLegend.SetBounds(right, y, half, inZoneLegend.Height);
                y += nameLegend.Height + S(4);
                channelName.SetBounds(pad, y, nameWidth, channelName.Height);
                inZone.SetBounds(right, y, half, inZone.Height);
                if (inMany)
                {
                    inZones.SetBounds(right, y, half, inZone.Height);
                }
                y += channelName.Height + S(16);

                rxLegend.SetBounds(pad, y, half, rxLegend.Height);
                offsetLegend.SetBounds(right, y, half, offsetLegend.Height);
                y += rxLegend.Height + S(4);
                rxBox.SetBounds(pad, y, half, rxBox.Height);
                offset.Location = new Point(right, y);
                int boxLeft = offset.Right + S(8);
                offsetBox.SetBounds(boxLeft, y, Math.Max(S(60), pad + width - boxLeft), offset.Height);
                y += rxBox.Height + S(6);
                freqNote.SetBounds(pad, y, width, freqNote.Height);
                y += freqNote.Height + S(16);

                if (knowsPower)
                {
                    powerLegend.SetBounds(pad, y, half, powerLegend.Height);
                    y += powerLegend.Height + S(4);
                    power.SetBounds(pad, y, half, power.Height);
                    if (rxOnlyTick != null)
                    {
                        // Receive only beside the power, the note under both.
                        rxOnlyTick.Location = new Point(right, y + (power.Height - rxOnlyTick.Height) / 2);
                        y += power.Height + S(6);
                        powerNote.SetBounds(pad, y, width, powerNote.Height);
                        y += powerNote.Height;
                        if (!knowsRxOnly)
                        {
                            rxOnlyNote.SetBounds(pad, y + S(2), width, rxOnlyNote.Height);
                            y += rxOnlyNote.Height + S(2);
                        }
                        y += S(16);
                    }
                    else
                    {
                        powerNote.SetBounds(right, y, half, power.Height);
                        y += power.Height + S(16);
                    }
                }

                if (fm)
                {
                    txToneLegend.SetBounds(pad, y, half, txToneLegend.Height);
                    rxToneLegend.SetBounds(right, y, half, rxToneLegend.Height);
                    y += txToneLegend.Height + S(4);
                    txTone.SetBounds(pad, y, half, txTone.Height);
                    if (scanKey != null)
                    {
                        scanKey.SetBounds(pad + width - scanKey.Width, y, scanKey.Width, rxTone.Height);
                        rxTone.SetBounds(right, y, Math.Max(S(60), scanKey.Left - S(8) - right), rxTone.Height);
                    }
                    else
                    {
                        rxTone.SetBounds(right, y, half, rxTone.Height);
                    }
                    y += txTone.Height + S(6);
                    if (inputTick != null && inputHz != 0) // not Visible: false until the window is shown
                    {
                        inputTick.Location = new Point(right, y);
                        y += inputTick.Height + S(2);
                    }
                    if (outTick != null)
                    {
                        // Each under the tone it finds: the input's is the transmit tone.
                        inTick.Location = new Point(pad, y);
                        outTick.Location = new Point(right, y);
                        y += outTick.Height + S(2);
                    }
                    toneNote.SetBounds(pad, y, width, toneNote.Height);
                    y += toneNote.Height + S(16);
                }
                else
                {
                    ccLegend.SetBounds(pad, y, half, ccLegend.Height);
                    slotLegend.SetBounds(right, y, half, slotLegend.Height);
                    y += ccLegend.Height + S(4);
                    colourCode.SetBounds(pad, y, half, colourCode.Height);
                    slot.Location = new Point(right, y);
                    y += colourCode.Height + S(16);
                }
                if (dmr && writesLists)
                {
                    // The legend and its count, with Copy a TG list at the right of that line.
                    tgLegend.Text = "Talk groups (" + tgRows.Count.ToString(CultureInfo.InvariantCulture) + " of 32)";
                    int line = Math.Max(tgLegend.Height, copyList.Height);
                    copyList.SetBounds(pad + width - copyList.Width, y, copyList.Width, copyList.Height);
                    tgLegend.SetBounds(pad, y + (line - tgLegend.Height) / 2, Math.Max(S(40), width - copyList.Width - S(8)), tgLegend.Height);
                    y += line + S(4);
                    tgRows.SetBounds(pad, y, width, TalkGroupRows.HeightFor(tgRows.Count));
                    y += tgRows.Height + S(8);
                    // A talk group to add: its number, its name, Add.
                    int numberWidth = S(130);
                    talkGroup.SetBounds(pad, y, numberWidth, talkGroup.Height);
                    addTg.SetBounds(pad + width - addTg.Width, y, addTg.Width, talkGroup.Height);
                    tgName.SetBounds(talkGroup.Right + S(8), y, Math.Max(S(60), addTg.Left - S(8) - talkGroup.Right - S(8)), talkGroup.Height);
                    y += talkGroup.Height + S(6);
                    dmrNote.SetBounds(pad, y, width, dmrNote.Height);
                    y += dmrNote.Height + S(16);
                    if (asksShare)
                    {
                        shareNote.SetBounds(pad, y, width, shareNote.Height);
                        y += shareNote.Height + S(4);
                        share.Location = new Point(pad, y);
                        y += share.Height + S(16);
                    }
                }
                else if (dmr)
                {
                    tgLegend.SetBounds(pad, y, half, tgLegend.Height);
                    listLegend.SetBounds(right, y, half, listLegend.Height);
                    y += tgLegend.Height + S(4);
                    talkGroup.SetBounds(pad, y, half, talkGroup.Height);
                    tgList.SetBounds(right, y, half, tgList.Height);
                    tgList.Enabled = lists != null || listsFailed;
                    y += talkGroup.Height + S(6);
                    dmrNote.SetBounds(pad, y, width, dmrNote.Height);
                    y += dmrNote.Height + S(16);
                }
            }

            if (noticeShown)
            {
                notice.SetBounds(pad, y, width, notice.Height);
                notice.Fit();
                y += notice.Height + S(18);
            }
            card.Height = y;

            int keysTop = card.Bottom + S(14);
            saveKey.Location = new Point(ClientSize.Width - outer - saveKey.Width, keysTop);
            cancel.Location = new Point(saveKey.Left - S(10) - cancel.Width, keysTop);
            if (deleteKey != null)
            {
                deleteKey.SetBounds(outer, keysTop, deleteKey.Width, saveKey.Height);
            }
            int height = keysTop + saveKey.Height + outer;
            if (ClientSize.Height != height)
            {
                ClientSize = new Size(ClientSize.Width, height);
            }
        }
    }
}
