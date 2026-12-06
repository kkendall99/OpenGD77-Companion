// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The dark band across the top of the window. It says how things stand with
// the radio, in large type: connected (green; the callsign, and beside it the
// radio's front panel: two lights and a display with the channel, the
// frequency and the signal meter, RadioDisplay.cs, and beside the display
// two keys for channel up and down and three that work the radio's scan,
// RadioKey.cs; the mode and the power on the display are clicked to change
// them), looking for the radio
// (grey-blue, its mark sweeping), or something to put right (amber, with the
// sentence that says what). The mark at its left beats once for every packet
// the radio hears, and at the right a strip of bars shows how many packets
// came in each of the last thirty minutes. Under that, the pages' tabs.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal enum BandState { Looking, Connected, Attention }

    internal sealed class HeaderTab
    {
        public string Text = "";
        public Glyph Icon;
        public string Badge = "";       // "52", "2 new"; "" for none
        public Tone BadgeTone;          // Amber stands out; anything else is quiet
        internal Rectangle Bounds;
    }

    internal sealed class HeaderBar : Control
    {
        public const int Minutes = 30;

        private readonly List<HeaderTab> tabs = new List<HeaderTab>();
        private readonly Timer beat = new Timer();
        private readonly ToolTip tip = new ToolTip { InitialDelay = 150, ReshowDelay = 50, AutoPopDelay = 20000 };
        private int selected;
        private int hoverTab = -1;
        private string status = "";
        private BandState state = BandState.Looking;
        private bool onDmr;                                // what needs attention is that the radio is on a DMR channel
        private RadioStatus radio;
        private readonly RadioDisplay display = new RadioDisplay();
        private Rectangle displayBox;                      // where the radio's panel is drawn; empty when it is not
        private bool hoverDisplay;
        private readonly RadioKey[] keys = new RadioKey[RadioDisplay.Keys];   // Scan, Nuisance, Continue, channel up and down: on the panel, beside its glass
        private bool keysShown;
        private string keysState;                          // what the keys were last drawn for; null before the first time
        private readonly long[] keyActedAt = { Clock.LongAgo, Clock.LongAgo, Clock.LongAgo }; // when each scan key's press last went to the radio
        private int hoverFlag;                             // the flag on the glass the pointer is over: RadioDisplay.FlagMode, FlagPower or none
        private int pressedFlag;                           // and the one the mouse's button went down on
        private long keyTurnedAt = Clock.LongAgo;          // when the Scan key last changed between SCAN and STOP
        private int[] perMinute = new int[Minutes];
        private DateTime lastMinute = DateTime.MinValue;   // the minute the last bar stands for, local time
        private int hoverBar = -1;
        private Rectangle barsBox;
        private long pulseAt = Clock.LongAgo;
        private int sweep;
        private bool tabsHaveIcons = true;
        private bool showVersion = true;
        private int tabPad;

        public event Action<int> TabSelected;

        // A key on the radio's panel was pressed: Connection.ScanStart or
        // ScanStop (the Scan key, by whether the radio is scanning),
        // ScanNuisance, ScanContinue. Raised for a dim key as well: the window
        // then says why it does nothing. The answer is true when the press went
        // to the radio, false when it only raised a sentence.
        public event Func<string, bool> ScanAsked;

        // The channel-up key (true) or the channel-down key was pressed.
        public event Action<bool> StepAsked;

        // The mode on the glass, or the power beside it, was clicked: the
        // next one round is wanted.
        public event Action ModeAsked;
        public event Action PowerAsked;

        // The keys are leaving the band while one of them has the keyboard:
        // the window says where the keyboard goes instead.
        public event Action KeyboardLeaving;

        public string Version { get; set; } = "";

        public HeaderBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Ink;
            Dock = DockStyle.Top;
            Height = Theme.S(148);
            beat.Tick += (s, e) => OnBeat();
            for (int i = 0; i < keys.Length; i++)
            {
                int which = i;
                bool step = i >= RadioDisplay.ScanKeys;
                keys[i] = new RadioKey
                {
                    Text = RadioDisplay.KeyWords[i],
                    AccessibleName = RadioDisplay.KeyNames[i],
                    HasLamp = i == 0,
                    Arrow = (i == RadioDisplay.KeyUp) ? 1 : (i == RadioDisplay.KeyDown) ? -1 : 0,
                    EveryClick = step,
                    // Tab goes through them as they stand, left to right.
                    TabIndex = step ? i - RadioDisplay.ScanKeys : i + (RadioDisplay.Keys - RadioDisplay.ScanKeys),
                };
                keys[i].Click += (s, e) => OnKey(which);
                keys[i].PointerPressed += () => KeyboardLeaving?.Invoke();
                Controls.Add(keys[i]);
            }
            SetTimer();
        }

        // A press of a key. A double-click is two presses to Windows, and the
        // second would find the Scan key reading STOP and undo the first, or
        // take a second channel out of the scan. The key itself drops the
        // press Windows calls the second of a double-click (RadioKey.OnClick).
        // Windows does not call it one when the pointer moved a few pixels
        // between the two, as an unsteady hand moves it: so for a little
        // longer than a double-click lasts after a press that went to the
        // radio, another press of that same key is passed over. Not of the
        // other keys, and not after a press that only raised a sentence:
        // Nuisance a moment too early, then again when the scan has stopped,
        // is two presses that were both meant. A press of the Scan key in the
        // moment after its word has changed under the finger (the scan ended
        // by itself) is passed over too: it was meant for the word that was
        // there.
        //
        // The two channel keys are the other way about: every press is a
        // channel, two quick ones are two.
        private void OnKey(int which)
        {
            if (which >= RadioDisplay.ScanKeys)
            {
                StepAsked?.Invoke(which == RadioDisplay.KeyUp);
                return;
            }
            long now = Clock.Now;
            if (now - keyActedAt[which] < SystemInformation.DoubleClickTime + Theme.KeyRestMs)
            {
                return;
            }
            if (which == 0 && now - keyTurnedAt < Theme.KeyTurnMs)
            {
                return;
            }
            string what = (which == 1) ? Connection.ScanNuisance
                        : (which == 2) ? Connection.ScanContinue
                        : display.Scanning ? Connection.ScanStop : Connection.ScanStart;
            Func<string, bool> asked = ScanAsked;
            if (asked != null && asked(what))
            {
                keyActedAt[which] = now;
            }
        }

        // ------------------------------------------------------------------
        // What it is told

        public HeaderTab AddTab(string text, Glyph icon)
        {
            var t = new HeaderTab { Text = text, Icon = icon };
            tabs.Add(t);
            Invalidate();
            return t;
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value >= 0 && value < tabs.Count && value != selected)
                {
                    selected = value;
                    Invalidate();
                    TabSelected?.Invoke(selected);
                }
            }
        }

        public void SetBadge(int tab, string badge, Tone tone)
        {
            if (tab < 0 || tab >= tabs.Count)
            {
                return;
            }
            badge = badge ?? "";
            if (tabs[tab].Badge != badge || tabs[tab].BadgeTone != tone)
            {
                tabs[tab].Badge = badge;
                tabs[tab].BadgeTone = tone;
                Invalidate();
            }
        }

        public string StatusText { get { return status; } }

        // dmr: the radio is connected and on a DMR channel, which is all that
        // needs attention. Said with the status, not read from the radio's
        // last INFO: the two reach the window a moment apart, and the panel
        // and its keys must not go and come back in that moment (a key with
        // the keyboard would lose it).
        public void SetStatus(string text, BandState how, bool dmr = false)
        {
            status = text ?? "";
            state = how;
            onDmr = dmr && how == BandState.Attention;
            SetTimer();
            Fit();
            Invalidate();
        }

        // Which radio is connected, TYT MD-9600, said over the callsign in
        // place of the word CONNECTED; null when not known.
        public void SetModel(string name)
        {
            string word = string.IsNullOrEmpty(name) ? null : name.ToUpperInvariant();
            if (word != model)
            {
                model = word;
                Fit();
                Invalidate();
            }
        }

        private string model;

        // The radio as it last described itself; null when not connected.
        public void SetRadio(RadioStatus r)
        {
            string before = Described(radio), after = Described(r);
            bool sameCall = radio != null && r != null && radio.CallWithSsid == r.CallWithSsid;
            radio = r;
            display.SetRadio(r);
            if (before != after)
            {
                bool shown = PanelShown;
                Rectangle box = displayBox;
                Fit();
                if (sameCall && shown && PanelShown && box == displayBox)
                {
                    // Another channel, as when the radio scans: only what the
                    // glass shows has changed.
                    Invalidate(displayBox);
                }
                else
                {
                    Invalidate();
                }
            }
            ShowKeys();
        }

        // The radio's lights and signal meter as it last reported them; null
        // when it has not, or cannot. Called many times a second: nothing is
        // drawn unless the picture changes.
        public void SetMeter(RadioMeter m)
        {
            if (radio == null)
            {
                m = null;
            }
            if (display.SetMeter(m, Environment.TickCount) && PanelShown)
            {
                Invalidate(displayBox);
            }
            ShowKeys();
            SetTimer();
        }

        // The keys as the radio's scan stands: Scan lit, and reading STOP,
        // while it scans; Nuisance and Continue bright while the scan is
        // stopped on a channel. With firmware that does not scan for the PC
        // all three are dim.
        private void ShowKeys()
        {
            bool knows = radio != null && radio.KnowsScan;
            bool scanning = knows && display.Scanning;
            bool stopped = knows && display.ScanStopped && !radio.IsVfo;
            bool steps = radio != null && radio.KnowsChannels;
            string state = (radio == null) ? "none" : "radio" + (knows ? "k" : "") + (scanning ? "s" : "") + (stopped ? "p" : "") + (radio.IsVfo ? "v" : "") + (steps ? "c" : "");
            if (state == keysState)
            {
                return;
            }
            keysState = state;
            Invalidate(); // the word over the callsign says SCANNING while it does

            string word = scanning ? RadioDisplay.KeyWordScanning : RadioDisplay.KeyWords[0];
            if (keys[0].Text != word)
            {
                keyTurnedAt = Clock.Now;
            }
            keys[0].Ready = knows;
            keys[0].Lit = scanning;
            keys[0].Text = word;
            keys[0].AccessibleName = scanning ? "Stop the scan" : "Scan";
            keys[1].Ready = stopped;
            keys[2].Ready = stopped;
            keys[RadioDisplay.KeyUp].Ready = steps;
            keys[RadioDisplay.KeyDown].Ready = steps;
            const string olderStep = "Changing channel from this program needs newer firmware on the radio.";
            tip.SetToolTip(keys[RadioDisplay.KeyUp], steps ? "Channel up: the next channel of the zone picked on the Channel page." : olderStep);
            tip.SetToolTip(keys[RadioDisplay.KeyDown], steps ? "Channel down: the channel before, in the zone picked on the Channel page." : olderStep);

            const string older = "Scanning from this program needs newer firmware on the radio.";
            string whenStopped = (radio != null && radio.IsVfo)
                ? "The radio is in VFO mode: this works on a scan of channels."
                : "It works while the scan is stopped on a channel.";
            tip.SetToolTip(keys[0], !knows ? older
                : scanning ? "Stop the scan. The radio stays on the channel it is on."
                : "Scan: the radio goes through the channels of the zone it is on, and stops where it hears something.");
            tip.SetToolTip(keys[1], !knows ? older
                : stopped ? "Nuisance: leave this channel out of the scan, and go on.\nIt is back in the scan the next time one is started."
                : "Nuisance: leaves a channel out of the scan.\n" + whenStopped);
            tip.SetToolTip(keys[2], !knows ? older
                : stopped ? "Continue: go on with the scan. This channel stays in it."
                : "Continue: goes on with the scan, and keeps the channel in it.\n" + whenStopped);
        }

        // The keys where the panel has room for them, and out of the way when
        // the panel is not in the band.
        private void PlaceKeys()
        {
            if (keys[keys.Length - 1] == null)
            {
                return; // the band is still being made: a size has come before the keys have
            }
            bool show = PanelShown;
            if (show)
            {
                Rectangle[] boxes = display.KeyBoxes(displayBox, compact);
                Font font = RadioDisplay.KeyFont(compact);
                for (int i = 0; i < keys.Length; i++)
                {
                    if (!ReferenceEquals(keys[i].Font, font))
                    {
                        keys[i].Font = font;
                    }
                    if (keys[i].Bounds != boxes[i])
                    {
                        keys[i].Bounds = boxes[i];
                    }
                    keys[i].Plate = displayBox;
                }
            }
            if (show == keysShown)
            {
                return;
            }
            keysShown = show;
            if (!show)
            {
                // A key that goes away with the keyboard would hand it to
                // whatever comes first: the window says where it goes.
                foreach (RadioKey key in keys)
                {
                    if (key.Focused)
                    {
                        KeyboardLeaving?.Invoke();
                        break;
                    }
                }
            }
            foreach (RadioKey key in keys)
            {
                key.Visible = show;
            }
        }

        // Where the panel and its keys are, worked out whenever something
        // that decides it has changed, so that the keys are in their places
        // before the band is drawn.
        private void Arrange()
        {
            if (ShowsRadio)
            {
                int callWidth;
                PlaceRadio(out callWidth);
            }
            else
            {
                displayBox = Rectangle.Empty;
            }
            PlaceKeys();
        }

        // Whether the radio's panel is in the band now. When it is not (a DMR
        // channel, no callsign, a window too narrow) its rectangle is empty,
        // and an empty rectangle handed to Invalidate means the whole band.
        private bool PanelShown { get { return ShowsRadio && !displayBox.IsEmpty; } }

        private static string Described(RadioStatus r)
        {
            return (r == null) ? "" : r.CallWithSsid + "|" + r.ChannelName + "|" + r.FrequencyText + "|" + r.ModeText + "|" + (r.KnowsScan ? "s" : "") + (r.IsVfo ? "v" : "");
        }

        // counts: packets in each of the last Minutes minutes, the newest last;
        // newest: the minute the last one stands for.
        public void SetActivity(int[] counts, DateTime newestLocal)
        {
            bool same = lastMinute == newestLocal && counts.Length == perMinute.Length;
            for (int i = 0; same && i < counts.Length; i++)
            {
                same = counts[i] == perMinute[i];
            }
            if (!same)
            {
                perMinute = (int[])counts.Clone();
                lastMinute = newestLocal;
                Invalidate();
            }
        }

        // A packet has just been heard: the mark beats.
        public void Pulse()
        {
            pulseAt = Clock.Now;
            SetTimer();
            Invalidate(MarkArea);
        }

        // ------------------------------------------------------------------
        // Movement: the beat after a packet, the sweep while looking

        private bool Pulsing { get { return Clock.Now - pulseAt < 900; } }

        private void SetTimer()
        {
            if (Pulsing || (PanelShown && display.Moving))
            {
                beat.Interval = 33;
                beat.Enabled = true;
            }
            else if (state == BandState.Looking)
            {
                beat.Interval = 420;
                beat.Enabled = true;
            }
            else
            {
                beat.Enabled = false;
            }
        }

        private void OnBeat()
        {
            // The radio's meter falling back, its marker, its figures.
            if (display.Step(Environment.TickCount) && PanelShown)
            {
                Invalidate(displayBox);
            }

            bool wasPulsing = pulseAt != Clock.LongAgo;
            if (!Pulsing)
            {
                pulseAt = Clock.LongAgo;
                if (state == BandState.Looking)
                {
                    sweep = (sweep + 1) % 4;
                }
                SetTimer();
            }
            if (wasPulsing || state == BandState.Looking)
            {
                Invalidate(MarkArea);
            }
        }

        // The mark and the ring that grows out of it: all that a beat changes.
        private Rectangle MarkArea
        {
            get { return new Rectangle(0, 0, TextLeft - Theme.S(2), StatusHeight); }
        }

        // ------------------------------------------------------------------
        // Where things are

        private int TabsHeight { get { return Theme.S(48); } }

        private int StatusHeight { get { return Math.Max(0, Height - TabsHeight); } }

        // The radio's panel is in the band whenever a radio with a callsign
        // is connected: also on a DMR channel, where the word over the
        // callsign says that there is no APRS. The panel's keys are how a scan
        // that was stopped on a DMR channel is started again.
        private bool ShowsRadio
        {
            get { return radio != null && radio.HasCall && (state == BandState.Connected || OnDmr); }
        }

        private bool OnDmr
        {
            get { return state == BandState.Attention && onDmr && radio != null && radio.HasCall; }
        }

        // The word over the callsign, and its colour.
        private string StateWord(out Color color)
        {
            switch (state)
            {
                case BandState.Connected:
                    // Which radio, in green: the dot says it is connected.
                    // While the radio scans the word says so, in the light of
                    // the SCAN flag on its glass and the lamp of its Scan key.
                    bool scanning = radio != null && display.Scanning;
                    color = scanning ? RadioDisplay.Glow : Theme.GreenBright;
                    return scanning ? "SCANNING" : (model ?? "CONNECTED");
                case BandState.Attention:
                    color = Theme.Amber;
                    return OnDmr ? "NO APRS ON DMR" : "NEEDS ATTENTION";
                default:
                    color = Theme.OnInkMuted;
                    return "NOT CONNECTED";
            }
        }

        private bool ShowsActivity
        {
            get { return Width >= Theme.S(900) && (!ShowsRadio || activityFits); }
        }

        private int ActivityWidth { get { return Theme.S(300); } }

        // Set by PlaceRadio: with the radio's panel in the band, the strip of
        // bars is shown only when there is room for both.
        private bool activityFits = true;

        // In a short window the band is lower, and leaves its room to the page.
        private bool compact;

        public bool Compact
        {
            get { return compact; }
            set
            {
                if (compact != value)
                {
                    compact = value;
                    Fit();
                    Invalidate();
                }
            }
        }

        private int MarkSide { get { return Theme.S(compact ? 46 : 54); } }

        private int TextLeft { get { return Theme.S(22) + MarkSide + Theme.S(18); } }

        private int TextWidth
        {
            get { return Math.Max(Theme.S(120), Width - TextLeft - Theme.S(24) - (ShowsActivity ? ActivityWidth + Theme.S(24) : 0)); }
        }

        // The sentence is large when it fits on one line; a long one (what to
        // do about a fault) is smaller, so that the band does not grow tall.
        private Font SentenceFont
        {
            get { return (Theme.Measure(status, Theme.Title).Width <= TextWidth) ? Theme.Title : Theme.Heading; }
        }

        // As tall as its words need: the longest sentences take two or three
        // lines in a narrow window.
        public void Fit()
        {
            if (Width <= 0)
            {
                return;
            }
            int need = Theme.S(compact ? 78 : 100);
            if (!ShowsRadio)
            {
                int words = Theme.MeasureWrapped(status, SentenceFont, TextWidth);
                need = Math.Max(need, Theme.S(22) + Theme.Caps.Height + Theme.S(4) + words + Theme.S(20));
            }
            int height = need + TabsHeight;
            if (Height != height)
            {
                Height = height;
            }
            Arrange();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Fit();
        }

        private void PlaceTabs()
        {
            int versionWidth = Theme.Measure(Version, Theme.Small).Width + Theme.S(24);
            // Narrower window: first without the program's name, then without pictures, then closer together.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                showVersion = attempt == 0 && Version.Length > 0;
                tabsHaveIcons = attempt < 2;
                tabPad = Theme.S((attempt < 3) ? 16 : 9);
                int x = Theme.S(12);
                int top = Height - TabsHeight;
                foreach (HeaderTab t in tabs)
                {
                    int w = tabPad * 2 + Theme.Measure(t.Text, Theme.BodyBold).Width;
                    if (tabsHaveIcons)
                    {
                        w += Theme.S(19) + Theme.S(8);
                    }
                    if (t.Badge.Length > 0)
                    {
                        w += Theme.S(8) + Theme.TagWidth(t.Badge);
                    }
                    t.Bounds = new Rectangle(x, top, w, TabsHeight);
                    x += w + Theme.S(2);
                }
                if (x <= Width - Theme.S(12) - (showVersion ? versionWidth : 0))
                {
                    return;
                }
            }
        }

        private int TabAt(Point p)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i].Bounds.Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }

        // ------------------------------------------------------------------
        // The mouse

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int tab = TabAt(e.Location);
            bool onDisplay = PanelShown && displayBox.Contains(e.Location);
            int flag = onDisplay ? display.FlagAt(e.Location) : RadioDisplay.FlagNone;
            Cursor = (tab >= 0 || flag != RadioDisplay.FlagNone) ? Cursors.Hand : Cursors.Default;
            if (tab != hoverTab)
            {
                hoverTab = tab;
                Invalidate();
            }

            if (onDisplay != hoverDisplay || flag != hoverFlag)
            {
                hoverDisplay = onDisplay;
                tip.SetToolTip(this, (flag == RadioDisplay.FlagMode) ? ModeTip : (flag == RadioDisplay.FlagPower) ? PowerTip : onDisplay ? DisplayTip : null);
                SetHoverFlag(flag);
            }
            if (onDisplay)
            {
                return;
            }

            int bar = -1;
            if (ShowsActivity && barsBox.Contains(e.Location) && barsBox.Width > 0)
            {
                bar = Math.Max(0, Math.Min(Minutes - 1, (e.X - barsBox.X) * Minutes / barsBox.Width));
            }
            if (bar != hoverBar)
            {
                hoverBar = bar;
                string text = null;
                if (bar >= 0 && lastMinute != DateTime.MinValue)
                {
                    DateTime minute = lastMinute.AddMinutes(bar - (Minutes - 1));
                    int n = perMinute[bar];
                    text = minute.ToString("t", CultureInfo.CurrentCulture) + ": " + ((n == 0) ? "nothing heard" : (n == 1) ? "1 packet" : n.ToString(CultureInfo.CurrentCulture) + " packets");
                }
                tip.SetToolTip(this, text);
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHoverFlag(RadioDisplay.FlagNone);
            if (hoverTab != -1 || hoverBar != -1 || hoverDisplay)
            {
                hoverTab = -1;
                hoverBar = -1;
                hoverDisplay = false;
                tip.SetToolTip(this, null);
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        // What the radio's panel is, for someone who lets the pointer rest on it.
        private string DisplayTip
        {
            get
            {
                if (!display.HasMeter)
                {
                    return (radio != null && !radio.KnowsMeter)
                        ? "The radio's channel and frequency.\nThe lights and the signal meter need firmware " + Connection.FirmwareNeeded + "."
                        : "The radio's channel and frequency.";
                }
                return (OnDmr ? "The radio is on a DMR channel. APRS needs an FM channel: nothing is heard or sent here.\n" : "") +
                       "The radio's channel and frequency, and its signal meter (S) with the strength in dBm.\n" +
                       "RX is lit while the radio receives, TX while it transmits.\n" +
                       "While it transmits the meter and the figure show the power the radio is set to.\n" +
                       "SCAN blinks while the radio scans, and is steady when the scan has stopped on a channel.\n" +
                       "Click the mode or the power at the top right of the display to change it.";
            }
        }

        // The flag under the pointer is drawn darker: it is there to be clicked.
        private void SetHoverFlag(int flag)
        {
            if (flag == hoverFlag)
            {
                return;
            }
            hoverFlag = flag;
            display.HotFlag = flag;
            display.FlagDown = flag != RadioDisplay.FlagNone && flag == pressedFlag;
            if (PanelShown)
            {
                Invalidate(displayBox);
            }
        }

        private string ModeTip
        {
            get
            {
                return (radio != null && !radio.KnowsSettings)
                    ? "The mode of the radio's channel.\nChanging it from this program needs newer firmware on the radio."
                    : "Click to change the mode: FM, FMN (narrow FM), DMR, and round again.\nThe channel stored in the radio is not changed.";
            }
        }

        private string PowerTip
        {
            get
            {
                return (radio != null && !radio.KnowsSettings)
                    ? "The power the radio is set to.\nChanging it from this program needs newer firmware on the radio."
                    : "Click for the radio's next power setting, up to 40 W and round again.";
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int tab = TabAt(e.Location);
            if (e.Button == MouseButtons.Left && tab >= 0)
            {
                SelectedIndex = tab;
            }
            else if (e.Button == MouseButtons.Left && PanelShown)
            {
                // A flag on the glass: it acts when the button comes up on it,
                // as a key does.
                pressedFlag = display.FlagAt(e.Location);
                if (pressedFlag != RadioDisplay.FlagNone)
                {
                    display.FlagDown = pressedFlag == hoverFlag;
                    Invalidate(displayBox);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int flag = pressedFlag;
            pressedFlag = RadioDisplay.FlagNone;
            if (flag == RadioDisplay.FlagNone)
            {
                return;
            }
            display.FlagDown = false;
            if (PanelShown)
            {
                Invalidate(displayBox);
            }
            if (e.Button != MouseButtons.Left || !PanelShown || display.FlagAt(e.Location) != flag)
            {
                return; // let go somewhere else: not a click
            }
            if (flag == RadioDisplay.FlagMode)
            {
                ModeAsked?.Invoke();
            }
            else
            {
                PowerAsked?.Invoke();
            }
        }

        // Another window took the mouse with the button down on a flag.
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && pressedFlag != RadioDisplay.FlagNone)
            {
                pressedFlag = RadioDisplay.FlagNone;
                display.FlagDown = false;
                if (PanelShown)
                {
                    Invalidate(displayBox);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                beat.Dispose();
                tip.Dispose();
            }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------
        // Drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            using (var ground = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Theme.Ink, Theme.InkFar, 0f))
            {
                g.FillRectangle(ground, 0, 0, Width, Height);
            }

            int h = StatusHeight;
            if (PanelShown && displayBox.Contains(e.ClipRectangle))
            {
                display.Paint(g, displayBox, compact);
                return; // the radio's meter moving: nothing else has changed
            }
            PaintMark(g, new RectangleF(Theme.S(22), (h - MarkSide) / 2f, MarkSide, MarkSide));
            if (MarkArea.Contains(e.ClipRectangle))
            {
                return; // a beat: thirty times a second, and nothing else has changed
            }
            if (ShowsRadio)
            {
                PaintRadio(g, h);
            }
            else
            {
                displayBox = Rectangle.Empty;
                PlaceKeys();
                PaintSentence(g, h);
            }

            // The mark and the panel often change in the same moment, and are
            // then handed over as one rectangle around both: the strip of bars
            // and the tabs lie outside it and are left alone.
            var strip = new Rectangle(Width - Theme.S(24) - ActivityWidth, 0, ActivityWidth, h);
            if (ShowsActivity && e.ClipRectangle.IntersectsWith(strip))
            {
                PaintActivity(g, strip);
            }
            if (e.ClipRectangle.Bottom > h)
            {
                PaintTabs(g);
            }
        }

        // The program's mark: a point sending out waves, on a rounded square.
        private void PaintMark(Graphics g, RectangleF box)
        {
            Theme.Smooth(g);
            Color ink;
            float radius = box.Width * 15f / 54f;
            if (state == BandState.Connected)
            {
                // The beat: a ring that grows out of the mark and fades.
                if (Pulsing)
                {
                    float t = Math.Max(0f, Math.Min(1f, (Clock.Now - pulseAt) / 900f));
                    float grow = Theme.S(13f) * (1f - (1f - t) * (1f - t));
                    using (var pen = new Pen(Color.FromArgb((int)(200 * (1f - t)), Theme.GreenBright), Theme.S(2.5f)))
                    using (GraphicsPath ring = Theme.RoundPath(RectangleF.Inflate(box, grow, grow), radius + grow))
                    {
                        g.DrawPath(pen, ring);
                    }
                }
                using (var fill = new LinearGradientBrush(box, Theme.GreenBright, Theme.GreenDeep, 55f))
                using (GraphicsPath path = Theme.RoundPath(box, radius))
                {
                    g.FillPath(fill, path);
                }
                ink = Theme.OnGreen;
            }
            else if (state == BandState.Attention)
            {
                Theme.FillRound(g, Theme.Amber, box, radius);
                ink = Theme.OnAmber;
            }
            else
            {
                Theme.FillRound(g, Theme.InkRaised, box, radius);
                Theme.StrokeRound(g, Theme.InkLine, box, radius, Theme.S(1.5f));
                ink = Theme.OnInkSoft;
            }

            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f, u = box.Width / 24f;
            Theme.FillCircle(g, ink, cx, cy, 2.3f * u);
            using (var pen = new Pen(ink, 1.9f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                // While looking, the waves go out one after the other.
                bool inner = state != BandState.Looking || sweep >= 1;
                bool outer = state != BandState.Looking || sweep >= 2;
                if (inner)
                {
                    g.DrawArc(pen, cx - 5.2f * u, cy - 5.2f * u, 10.4f * u, 10.4f * u, -40, 80);
                    g.DrawArc(pen, cx - 5.2f * u, cy - 5.2f * u, 10.4f * u, 10.4f * u, 140, 80);
                }
                if (outer)
                {
                    g.DrawArc(pen, cx - 8.6f * u, cy - 8.6f * u, 17.2f * u, 17.2f * u, -38, 76);
                    g.DrawArc(pen, cx - 8.6f * u, cy - 8.6f * u, 17.2f * u, 17.2f * u, 142, 76);
                }
            }
        }

        // The word over the main line: a dot and small capitals.
        private int PaintStateWord(Graphics g, int x, int y)
        {
            Color color;
            string word = StateWord(out color);
            int h = Theme.Caps.Height;
            Theme.Smooth(g);
            Theme.FillCircle(g, color, x + Theme.S(4.5f), y + h / 2f + Theme.S(0.5f), Theme.S(4f));
            Theme.Draw(g, word, Theme.Caps, new Rectangle(x + Theme.S(15), y, TextWidth - Theme.S(15), h), color);
            return h;
        }

        private void PaintSentence(Graphics g, int h)
        {
            int x = TextLeft, width = TextWidth;
            Font font = SentenceFont;
            int words = Theme.MeasureWrapped(status, font, width);
            int block = Theme.Caps.Height + Theme.S(4) + words;
            int y = Math.Max(Theme.S(12), (h - block) / 2);
            y += PaintStateWord(g, x, y) + Theme.S(4);
            Theme.Draw(g, status, font, new Rectangle(x, y, width, words + Theme.S(2)), Theme.OnInk, Theme.Wrapped);
        }

        // Connected: where the callsign and the radio's panel go. The panel is
        // drawn at its own size when there is room, a little narrower when
        // there is not, and when even that does not fit the channel and the
        // frequency are written out instead. The strip of bars at the right
        // gives way to it.
        private void PlaceRadio(out int callWidth)
        {
            int x = TextLeft;
            string call = radio.CallWithSsid;
            int h = StatusHeight;
            Size natural = display.Natural(compact);
            int gap = Theme.S(26);
            int rightEdge = Width - Theme.S(24);

            callWidth = Theme.Measure(call, Theme.Big).Width;
            // The panel starts clear of the word over the callsign as well:
            // with a short callsign the word is the wider of the two.
            // The widest of the words it may be, so that the panel does not
            // move when the word changes.
            int wordWidth = 0;
            foreach (string word in new[] { model ?? "CONNECTED", "SCANNING", "NO APRS ON DMR" })
            {
                wordWidth = Math.Max(wordWidth, Theme.Measure(word, Theme.Caps).Width);
            }
            int left = x + Math.Max(callWidth, Theme.S(15) + wordWidth) + gap;
            int withStrip = rightEdge - ActivityWidth - Theme.S(24) - left;
            int alone = rightEdge - left;

            activityFits = withStrip >= natural.Width;
            int room = (Width >= Theme.S(900) && activityFits) ? withStrip : alone;
            if (room >= display.Narrowest(compact) && h >= natural.Height + Theme.S(8))
            {
                displayBox = new Rectangle(left, (h - natural.Height) / 2, Math.Min(natural.Width, room), natural.Height);
            }
            else
            {
                displayBox = Rectangle.Empty;
                activityFits = true;
                callWidth = Math.Min(callWidth, TextWidth);
            }
        }

        // Connected: the callsign large, then the radio's panel.
        private void PaintRadio(Graphics g, int h)
        {
            int x = TextLeft;
            int callWidth;
            PlaceRadio(out callWidth);
            PlaceKeys();

            int block = Theme.Caps.Height + Theme.S(2) + Theme.Big.Height;
            int y = Math.Max(Theme.S(10), (h - block) / 2);
            y += PaintStateWord(g, x, y) + Theme.S(2);

            string call = radio.CallWithSsid;
            var line = new Rectangle(x, y, callWidth, Theme.Big.Height);
            Theme.Draw(g, call, Theme.Big, line, Theme.OnInk);

            if (!displayBox.IsEmpty)
            {
                display.Paint(g, displayBox, compact);
                return;
            }

            // No room for the panel: the channel over its frequency, in words.
            int width = TextWidth;
            int rest = x + callWidth + Theme.S(20);
            if (rest + Theme.S(80) > x + width)
            {
                return;
            }
            using (var pen = new Pen(Theme.InkLine, Theme.S(1.5f)))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.DrawLine(pen, rest, y + Theme.S(6), rest, y + line.Height - Theme.S(5));
            }
            rest += Theme.S(20);
            int restWidth = x + width - rest;
            string top = (radio.ChannelName.Length > 0) ? radio.ChannelName : radio.FrequencyText;
            string under = (radio.ChannelName.Length > 0) ? radio.FrequencyText : "";
            if (radio.ModeText.Length > 0)
            {
                under += ((under.Length > 0) ? "  \u00B7  " : "") + radio.ModeText;
            }
            int topHeight = Theme.BodyBold.Height, underHeight = Theme.Small.Height;
            int ty = y + (line.Height - topHeight - underHeight) / 2 + Theme.S(1);
            Theme.Draw(g, top, Theme.BodyBold, new Rectangle(rest, ty, restWidth, topHeight), Theme.OnInk);
            Theme.Draw(g, under, Theme.Small, new Rectangle(rest, ty + topHeight, restWidth, underHeight), Theme.OnInkMuted);
        }

        // How many packets came in each of the last thirty minutes: one quiet
        // bar a minute, this minute's in green, and the total beside them.
        private void PaintActivity(Graphics g, Rectangle r)
        {
            int total = 0, most = 4;
            foreach (int n in perMinute)
            {
                total += n;
                most = Math.Max(most, n);
            }

            int caption = Theme.Small.Height, figure = Theme.Title.Height;
            int block = caption + Theme.S(6) + Theme.S(34);
            int y = Math.Max(Theme.S(10), (r.Height - block) / 2);
            Theme.DrawRight(g, "Packets heard, last 30 minutes", Theme.Small, new Rectangle(r.X, y, r.Width, caption), Theme.OnInkMuted);
            y += caption + Theme.S(6);

            string count = total.ToString("N0", CultureInfo.CurrentCulture);
            int countWidth = Math.Max(Theme.S(34), Theme.Measure(count, Theme.Title).Width);
            int barsHeight = Theme.S(34);
            Theme.DrawRight(g, count, Theme.Title, new Rectangle(r.Right - countWidth, y + barsHeight - figure + Theme.S(4), countWidth, figure), Theme.OnInk);

            float step = Theme.S(7f), barWidth = Theme.S(5f);
            float right = r.Right - countWidth - Theme.S(14);
            float left = right - step * Minutes + (step - barWidth);
            barsBox = Rectangle.FromLTRB((int)left, y - Theme.S(4), (int)right, y + barsHeight + Theme.S(4));
            float baseline = y + barsHeight;
            using (var pen = new Pen(Theme.InkLine))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.DrawLine(pen, left, baseline, right, baseline);
            }
            Theme.Smooth(g);
            for (int i = 0; i < Minutes; i++)
            {
                int n = perMinute[i];
                if (n <= 0)
                {
                    continue;
                }
                float height = Math.Max(Theme.S(4f), (barsHeight - Theme.S(2f)) * n / most);
                float x = left + step * i;
                Color color = (i == hoverBar) ? Theme.OnInkSoft : ((i == Minutes - 1) ? Theme.Green : Theme.InkBar);
                // Round at the top, square on the line it stands on.
                Theme.FillRound(g, color, new RectangleF(x, baseline - height, barWidth, height), Theme.S(2f));
                using (var brush = new SolidBrush(color))
                {
                    g.FillRectangle(brush, x, baseline - height / 2f, barWidth, height / 2f);
                }
            }
        }

        private void PaintTabs(Graphics g)
        {
            PlaceTabs();
            for (int i = 0; i < tabs.Count; i++)
            {
                HeaderTab t = tabs[i];
                Rectangle r = t.Bounds;
                bool on = i == selected, under = i == hoverTab;
                Theme.Smooth(g);
                if (under && !on)
                {
                    Theme.FillRound(g, Theme.InkRaised, new RectangleF(r.X + Theme.S(2), r.Y + Theme.S(5), r.Width - Theme.S(4), r.Height - Theme.S(13)), Theme.S(8f));
                }
                Color ink = on ? Theme.OnInk : (under ? Theme.OnInkSoft : Theme.OnInkMuted);
                int x = r.X + tabPad;
                int mid = r.Y + (r.Height - Theme.S(4)) / 2;
                if (tabsHaveIcons)
                {
                    int side = Theme.S(19);
                    Icons.Draw(g, t.Icon, new RectangleF(x, mid - side / 2f, side, side), on ? Theme.GreenBright : ink, 1.9f);
                    x += side + Theme.S(8);
                }
                int words = Theme.Measure(t.Text, Theme.BodyBold).Width;
                Theme.Draw(g, t.Text, Theme.BodyBold, new Rectangle(x, r.Y, words + Theme.S(2), r.Height - Theme.S(4)), ink);
                x += words + Theme.S(8);
                if (t.Badge.Length > 0)
                {
                    Theme.Smooth(g);
                    var tag = new Rectangle(x, r.Y, Theme.TagWidth(t.Badge) + 1, r.Height - Theme.S(4));
                    if (t.BadgeTone == Tone.Amber)
                    {
                        Theme.Tag(g, t.Badge, tag, Theme.Amber, Theme.OnAmber);
                    }
                    else
                    {
                        Theme.Tag(g, t.Badge, tag, on ? Theme.InkLine : Theme.InkRaised, on ? Theme.OnInk : Theme.OnInkMuted);
                    }
                }
                if (on)
                {
                    Theme.Smooth(g);
                    Theme.FillRound(g, Theme.Green, new RectangleF(r.X + Theme.S(8), r.Bottom - Theme.S(4), r.Width - Theme.S(16), Theme.S(4f)), Theme.S(2f));
                }
            }
            if (showVersion)
            {
                Theme.DrawRight(g, Version, Theme.Small, new Rectangle(Width / 2, Height - TabsHeight, Width / 2 - Theme.S(24), TabsHeight - Theme.S(4)), Theme.OnInkMuted);
            }
        }
    }
}
