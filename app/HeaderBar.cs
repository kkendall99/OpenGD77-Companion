// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The dark band across the top of the window. It says how things stand with
// the radio, in large type: connected (green; the callsign, and beside it the
// radio's front panel: two lights and a display with the channel, the
// frequency and the signal meter, RadioDisplay.cs, and beside the display
// two keys for channel up and down (while the radio scans, the way its scan
// goes), Scan, Skip and Input, one, Listen, that plays what the radio hears on
// this PC, RadioKey.cs, with the volume knob for that sound over it,
// VolumeKnob.cs, SQL with the squelch knob over it, and at the far right
// PTT, held to talk on the radio from this PC; the
// mode and the power on the display are clicked to change them), looking for
// the radio
// (grey-blue, its mark sweeping), or something to put right (amber, with the
// sentence that says what). The mark at its left beats once for every packet
// the radio hears, and at the right a strip of bars shows how many packets
// came in each of the last thirty minutes. Under that, the pages' tabs: the
// one chosen is a plate of the page's own grey, lit along its upper edge in
// the display's light, that breaks through the dark line the band ends in.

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
        public Tone BadgeTone;          // Amber and Red stand out; anything else is quiet
        public const string Dot = "\u25CF"; // as Badge: a red dot, no words (the Audio page waiting to record)
        internal Rectangle Bounds;
    }

    internal sealed class HeaderBar : Control
    {
        public const int Minutes = 30;

        private readonly List<HeaderTab> tabs = new List<HeaderTab>();
        private readonly Timer beat = new Timer();
        private readonly ToolTip tip = new ToolTip { InitialDelay = 150, ReshowDelay = 50, AutoPopDelay = 20000 };   // the bars of the last half hour

        // What the panel's keys and the things clicked on its glass say of
        // themselves: one short line once the pointer has rested, shown under
        // the panel. A tip of Windows' own opens under the pointer, over the
        // display and the keys it is about.
        private readonly ToolTip panelTip = new ToolTip();   // shown and taken away by hand
        private readonly Timer tipWait = new Timer();
        private readonly Dictionary<Control, string> keyTips = new Dictionary<Control, string>();
        private Control tipOn;                             // what the pointer rests on: a key, the knob, or the band for its glass; null for nothing
        private string tipText;                            // and what that says
        private bool tipShown;
        private long tipGoneAt = Clock.LongAgo;            // when a tip was last taken away: the next one waits less
        private const int TipWaitMs = 600, TipNextMs = 150, TipStaysMs = 8000;
        private int selected;
        private int hoverTab = -1;
        private string status = "";
        private BandState state = BandState.Looking;
        private bool onDmr;                                // what needs attention is that the radio is on a DMR channel
        private RadioStatus radio;
        private readonly RadioDisplay display = new RadioDisplay();
        private Rectangle displayBox;                      // where the radio's panel is drawn; empty when it is not
        private bool hoverDisplay;
        private bool hoverHeat;                            // the pointer is on the glass's temperature
        private readonly RadioKey[] keys = new RadioKey[RadioDisplay.Keys];   // Scan, Skip, Input, channel up and down, Listen, PTT, SQL: on the panel, beside its glass
        private readonly RadioKey decodeKey = new RadioKey { Text = "DECODE", Under = "CHANNEL", AccessibleName = "Decode Channel", TabIndex = 10 };
        private bool keysShown;
        private string keysState;                          // what the keys were last drawn for; null before the first time
        private readonly long[] keyActedAt = { Clock.LongAgo, Clock.LongAgo, Clock.LongAgo }; // when each scan key's press last went to the radio
        private int hoverFlag;                             // what is clicked on the glass that the pointer is over: RadioDisplay.FlagMode, FlagPower, FlagName..., or none
        private int pressedFlag;                           // and the one the mouse's button went down on
        private long hoverFigure;                          // the figure of the frequency the pointer is over, by what it counts in Hz; 0 for none
        private long keyTurnedAt = Clock.LongAgo;          // when the Scan key last went lit or dark
        private long listenActedAt = Clock.LongAgo;        // when a press of the Listen key last switched the sound
        private string listenState;                        // what the Listen key was last drawn for; null before the first time
        private readonly VolumeKnob knob = new VolumeKnob(); // the volume of the radio's sound on this PC, over the Listen key
        private bool listenCan, listenOn;                  // as SetListen last said, for the knob's words
        private string talkState;                          // what SetTalk last showed
        private string knobTip;                            // what the knob's tip last said
        private long volumeUntil = Clock.LongAgo;          // the display shows the volume until then, and while the knob is held
        private readonly VolumeKnob squelchKnob = new VolumeKnob(RadioDisplay.SquelchSteps)   // the radio's squelch, over the SQL key: 0 open, 20 steps of 5%
        {
            DotEvery = 2,
            PitchAt100 = 4,
            AccessibleName = "Squelch",
            ValueWords = v => (v <= 0) ? "Open" : (v * 5).ToString(CultureInfo.InvariantCulture) + "%",
        };
        private long squelchUntil = Clock.LongAgo;         // the display shows the squelch until then, and while its knob is held
        private string squelchState;                       // what SetSquelch last showed
        private long squelchActedAt = Clock.LongAgo;       // when a press of the SQL key last went to the radio
        public const int VolumeShownMs = 1500;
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
        // ScanStop (the Scan key, by whether the radio is scanning), or
        // ScanNuisance (the Skip key). Raised for a dim key as well: the window
        // then says why it does nothing. The answer is true when the press went
        // to the radio, false when it only raised a sentence.
        public event Func<string, bool> ScanAsked;

        // Decode Channel, the key at the right of the radio's panel, was
        // pressed (also while it is dim: the window says why not).
        public event Action DecodeAsked;

        // The channel-up key (true) or the channel-down key was pressed:
        // while the radio scans, the way its scan is to go.
        public event Action<bool> StepAsked;

        // The Input key was pressed: reverse repeater on, or off again.
        // Raised for a dim key as well. True when the press went to the radio.
        public event Func<bool> InputAsked;

        // The SQL key was pressed: the squelch opened, or closed again.
        // Raised for a dim key as well. True when the press went to the radio.
        public event Func<bool> SquelchKeyAsked;

        // The squelch knob was turned: 0 (open) to 20 (100%), 5% a step.
        public event Action<int> SquelchTurned;

        // The Listen key was pressed. Raised for a dim key as well. The
        // answer is true when the press switched the sound on or off.
        public event Func<bool> ListenAsked;

        // The PTT key went down, and was let go (or lost the mouse or the
        // keyboard, or went away with the panel). Raised for a dim key as
        // well: the window then says why nothing goes out.
        public event Action PttPressed;
        public event Action PttReleased;

        // The volume knob was turned: the new volume, 0 to 10.
        public event Action<int> VolumeTurned;

        // The mode on the glass, or the power beside it, was clicked: the
        // next one round is wanted.
        public event Action ModeAsked;
        public event Action PowerAsked;
        public event Action SlotAsked;

        // The colour code on the glass was clicked: one up, or down with
        // Shift held.
        public event Action<bool> ColourCodeAsked;

        // A figure of the frequency on the glass was clicked: the one that
        // counts in that many Hz (1000000 for the MHz), up, or down with
        // Shift held.
        public event Action<long, bool> FigureAsked;

        // The offset or the tones beside MHz were clicked: where that line
        // is in the band, for what opens under it.
        public event Action<Rectangle> OffsetAsked;
        public event Action<Rectangle> ToneAsked;

        // The channel's number or name on the glass was clicked: the channel
        // is to be opened, to change it.
        public event Action NameAsked;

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
            tipWait.Tick += (s, e) => ShowTip();
            for (int i = 0; i < keys.Length; i++)
            {
                int which = i;
                bool step = i == RadioDisplay.KeyUp || i == RadioDisplay.KeyDown;
                bool listen = i == RadioDisplay.KeyListen;
                bool ptt = i == RadioDisplay.KeyPtt;
                bool squelch = i == RadioDisplay.KeySquelch;
                keys[i] = new RadioKey
                {
                    Text = RadioDisplay.KeyWords[i],
                    AccessibleName = RadioDisplay.KeyNames[i],
                    HasLamp = ptt,
                    RedLamp = ptt,
                    LampAbove = ptt,
                    HoldToUse = ptt,
                    Speaker = listen,
                    Arrow = (i == RadioDisplay.KeyUp) ? 1 : (i == RadioDisplay.KeyDown) ? -1 : 0,
                    EveryClick = step,
                    // Tab goes through them as they stand, left to right:
                    // the two channel keys, Scan, Skip and Input, Listen and
                    // its knob, SQL and its knob, PTT.
                    TabIndex = step ? i - RadioDisplay.KeyUp : listen ? 5 : squelch ? 7 : ptt ? 9 : i + 2,
                };
                if (ptt)
                {
                    keys[i].HoldStarted += () => PttPressed?.Invoke();
                    keys[i].HoldEnded += () => PttReleased?.Invoke();
                }
                else
                {
                    keys[i].Click += (s, e) => OnKey(which);
                }
                keys[i].PointerPressed += () => KeyboardLeaving?.Invoke();
                HasTip(keys[i]);
                Controls.Add(keys[i]);
            }
            decodeKey.Click += (s, e) => DecodeAsked?.Invoke();
            decodeKey.PointerPressed += () => KeyboardLeaving?.Invoke();
            HasTip(decodeKey);
            Controls.Add(decodeKey);
            knob.TabIndex = 6; // after Listen, before SQL
            knob.Turned += v =>
            {
                ShowKnobTip();
                VolumeTurned?.Invoke(v);
            };
            knob.Touched += () =>
            {
                volumeUntil = Clock.Now + VolumeShownMs;
                squelchUntil = Clock.LongAgo; // the knob handled last has the display's row
                ShowVolume();
            };
            knob.PointerPressed += () => KeyboardLeaving?.Invoke();
            HasTip(knob);
            Controls.Add(knob);
            squelchKnob.TabIndex = 8; // after SQL, before PTT
            squelchKnob.Turned += v => SquelchTurned?.Invoke(v);
            squelchKnob.Touched += () =>
            {
                squelchUntil = Clock.Now + VolumeShownMs;
                volumeUntil = Clock.LongAgo;
                ShowVolume();
            };
            squelchKnob.PointerPressed += () => KeyboardLeaving?.Invoke();
            HasTip(squelchKnob);
            Controls.Add(squelchKnob);
            ShowKnobTip();
            SetTimer();
        }

        // A press of a key. A double-click is two presses to Windows, and the
        // second would find the Scan key lit and undo the first, or
        // take a second channel out of the scan. The key itself drops the
        // press Windows calls the second of a double-click (RadioKey.OnClick).
        // Windows does not call it one when the pointer moved a few pixels
        // between the two, as an unsteady hand moves it: so for a little
        // longer than a double-click lasts after a press that went to the
        // radio, another press of that same key is passed over. Not of the
        // other keys, and not after a press that only raised a sentence:
        // Skip a moment too early, then again when the scan has stopped,
        // is two presses that were both meant. A press of the Scan key in the
        // moment after it went lit or dark under the finger (the scan ended
        // by itself) is passed over too: it was meant for the key as it was.
        //
        // The two channel keys are the other way about: every press is a
        // channel, two quick ones are two.
        private void OnKey(int which)
        {
            long now = Clock.Now;
            if (which == RadioDisplay.KeyListen)
            {
                // On and off again by a double-click with an unsteady hand
                // would be nothing done, as with the Scan key.
                if (now - listenActedAt >= SystemInformation.DoubleClickTime + Theme.KeyRestMs)
                {
                    Func<bool> wanted = ListenAsked;
                    if (wanted != null && wanted())
                    {
                        listenActedAt = now;
                    }
                }
                return;
            }
            if (which == RadioDisplay.KeySquelch)
            {
                // Open and closed again by a double-click would be nothing done.
                if (now - squelchActedAt >= SystemInformation.DoubleClickTime + Theme.KeyRestMs)
                {
                    Func<bool> wanted = SquelchKeyAsked;
                    if (wanted != null && wanted())
                    {
                        squelchActedAt = now;
                    }
                }
                return;
            }
            if (which >= RadioDisplay.ScanKeys)
            {
                StepAsked?.Invoke(which == RadioDisplay.KeyUp);
                return;
            }
            if (now - keyActedAt[which] < SystemInformation.DoubleClickTime + Theme.KeyRestMs)
            {
                return;
            }
            if (which == RadioDisplay.KeyInput)
            {
                Func<bool> wanted = InputAsked;
                if (wanted != null && wanted())
                {
                    keyActedAt[which] = now;
                }
                return;
            }
            if (which == 0 && now - keyTurnedAt < Theme.KeyTurnMs)
            {
                return;
            }
            string what = (which == RadioDisplay.KeySkip) ? Connection.ScanNuisance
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

        // Recording is switched on, and the radio can be recorded: the REC
        // flag on the display.
        public void SetRecordOn(bool on)
        {
            if (display.RecordOn != on)
            {
                display.RecordOn = on;
                if (PanelShown)
                {
                    Invalidate(displayBox);
                }
            }
        }

        // The DMR station talking, on the display (RadioDisplay.Caller); null
        // for nobody.
        public void SetCaller(DisplayCaller caller)
        {
            if ((caller == null) ? display.Caller == null : caller.Same(display.Caller))
            {
                return;
            }
            display.Caller = caller;
            if (PanelShown)
            {
                Invalidate(displayBox);
            }
        }

        // The talk group the radio is on, for the display with nobody talking
        // (RadioDisplay.TalkGroup): in full and as its number; "" for none.
        public void SetTalkGroup(string full, string brief)
        {
            full = full ?? "";
            brief = brief ?? "";
            if (display.TalkGroup == full && display.TalkGroupShort == brief)
            {
                return;
            }
            display.TalkGroup = full;
            display.TalkGroupShort = brief;
            if (PanelShown)
            {
                Invalidate(displayBox);
            }
        }

        // The radio as it last described itself; null when not connected.
        // The frequency the figures on the glass were clicked to, shown until
        // the radio is on it; -1 for the radio's own.
        public void ShowTyped(long hz)
        {
            if (display.TypedHz != hz)
            {
                display.TypedHz = hz;
                if (PanelShown)
                {
                    Invalidate(displayBox);
                }
            }
        }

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

        // The temperature's units: degrees Celsius, or Fahrenheit.
        public void SetCelsius(bool celsius)
        {
            if (display.Celsius != celsius)
            {
                display.Celsius = celsius;
                if (PanelShown)
                {
                    Invalidate(displayBox);
                }
            }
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

        // The keys as the radio stands: Scan lit while it scans (it reads
        // SCAN throughout: the user, 16 December 2026); Skip bright while the scan is stopped on a channel; the two
        // channel keys, while it scans, the way the scan goes, the one it
        // goes lit; Input bright on a channel or VFO with an offset, and lit
        // while the radio listens on the input. With firmware that does not
        // scan for the PC the scan's keys are dim.
        private void ShowKeys()
        {
            bool knows = radio != null && radio.KnowsScan;
            bool scanning = knows && display.Scanning;
            bool stopped = knows && display.ScanStopped && !radio.IsVfo;
            bool steps = radio != null && radio.KnowsChannels;
            bool ways = scanning && radio.KnowsScanWay;
            bool down = ways && display.ScanDown;
            bool input = radio != null && radio.KnowsInput;
            bool reversed = input && radio.Reversed;
            bool shifted = radio != null && radio.ShiftHz != 0;
            string state = (radio == null) ? "none" : "radio" + (knows ? "k" : "") + (scanning ? "s" : "") + (stopped ? "p" : "") + (radio.IsVfo ? "v" : "") + (steps ? "c" : "")
                         + (ways ? "w" : "") + (down ? "d" : "") + (input ? "i" : "") + (reversed ? "r" : "") + (shifted ? "o" : "");
            if (state == keysState)
            {
                return;
            }
            keysState = state;
            Invalidate(); // the word over the callsign says SCANNING while it does

            if (keys[0].Lit != scanning)
            {
                keyTurnedAt = Clock.Now;
            }
            keys[0].Ready = knows;
            keys[0].Lit = scanning;
            keys[0].AccessibleName = scanning ? "Stop the scan" : "Scan";
            keys[RadioDisplay.KeySkip].Ready = stopped;
            keys[RadioDisplay.KeyInput].Ready = input && (shifted || reversed);
            keys[RadioDisplay.KeyInput].Lit = reversed;
            keys[RadioDisplay.KeyInput].AccessibleName = reversed ? "Input: listening on the repeater's input. Go back" : "Input";
            keys[RadioDisplay.KeyUp].Ready = steps || scanning;
            keys[RadioDisplay.KeyDown].Ready = steps || scanning;
            keys[RadioDisplay.KeyUp].Lit = ways && !down;
            keys[RadioDisplay.KeyDown].Lit = ways && down;
            keys[RadioDisplay.KeyUp].AccessibleName = scanning ? "Scan upwards" : "Channel up";
            keys[RadioDisplay.KeyDown].AccessibleName = scanning ? "Scan downwards" : "Channel down";
            // One short line each: they are shown under the panel (PointAt).
            const string olderStep = "Changing channel from here needs newer firmware on the radio.";
            const string olderWay = "Goes on with the scan when it has stopped. Its way needs newer firmware.";
            SetKeyTip(keys[RadioDisplay.KeyUp], ways ? "Scan upwards. Stopped on a channel, the scan goes on from it."
                : scanning ? olderWay
                : steps ? "Channel up, in the zone picked on the Channel page." : olderStep);
            SetKeyTip(keys[RadioDisplay.KeyDown], ways ? "Scan downwards. Stopped on a channel, the scan goes on from it."
                : scanning ? olderWay
                : steps ? "Channel down, in the zone picked on the Channel page." : olderStep);

            const string older = "Scanning from here needs newer firmware on the radio.";
            bool vfo = radio != null && radio.IsVfo;
            SetKeyTip(keys[0], !knows ? older
                : scanning ? "Stop the scan and stay on this channel."
                : "Scan the zone picked on the Channel page. It stops where it hears something.");
            SetKeyTip(keys[RadioDisplay.KeySkip], !knows ? older
                : stopped ? "Leave this channel out of this scan, and go on."
                : vfo ? "Works on a scan of channels, not on the VFO."
                : "Leaves a channel out of the scan, once the scan has stopped on it.");
            SetKeyTip(keys[RadioDisplay.KeyInput], !input ? "Listening on a repeater's input from here needs newer firmware on the radio."
                : reversed ? "Listening on the repeater's input, transmitting on its output. Press to go back."
                : shifted ? "Listen on the repeater's input. Press again to go back."
                : "For a channel with an offset: listens on the repeater's input.");
        }

        // The squelch as the radio has it. known: its firmware sets it for
        // the PC; can: it has one now (FM); on: it is not open; steps: where
        // the knob stands, 0 to 20, 5% a step (while the squelch is open, the
        // place it goes back to). Called many times a second: nothing is
        // drawn unless it changes.
        public void SetSquelch(bool known, bool can, bool on, int steps)
        {
            string state = (known ? "k" : "") + (can ? "c" : "") + (on ? "o" : "") + steps.ToString(CultureInfo.InvariantCulture);
            squelchKnob.Follow(steps); // not while it is held: the hand on it decides
            if (state == squelchState)
            {
                return;
            }
            squelchState = state;
            RadioKey key = keys[RadioDisplay.KeySquelch];
            key.Ready = can;
            key.Lit = can && on;
            key.AccessibleName = !can ? "Squelch" : on ? "Squelch: on. Open it" : "Squelch: open. Close it";
            const string older = "Setting the squelch from here needs newer firmware on the radio.";
            const string dmr = "A DMR channel has no squelch. The squelch is for FMW and FMN.";
            SetKeyTip(key, !known ? older : !can ? dmr
                : on ? "Squelch on. Press to open it and hear everything."
                : "Squelch open. Press to close it again.");
            squelchKnob.Ready = can;
            squelchKnob.Lit = can && on;
            SetKeyTip(squelchKnob, !known ? older : !can ? dmr
                : "Squelch: " + ((steps <= 0) ? "open" : (steps * 5).ToString(CultureInfo.InvariantCulture) + "%") + ". Drag it, or turn the mouse wheel.");
            ShowVolume();
        }

        // The volume as set on the Settings page, or at the start: the knob
        // shows it, and nobody is told.
        public void SetVolume(int volume)
        {
            knob.Follow(volume);
            ShowKnobTip();
            ShowVolume();
        }

        // The display shows the volume, or the squelch, while its knob is
        // held and for a moment after it was last handled.
        private void ShowVolume()
        {
            long now = Clock.Now;
            bool squelchShown = squelchKnob.Held || now < squelchUntil;
            bool changed = squelchShown ? display.ShowSquelch(squelchKnob.Value, true)
                                        : display.ShowVolume(knob.Value, knob.Held || now < volumeUntil);
            if (changed && PanelShown)
            {
                Invalidate(displayBox);
            }
            SetTimer();
        }

        private void ShowKnobTip()
        {
            string level = (knob.Value <= 0) ? "Off" : knob.Value.ToString(CultureInfo.InvariantCulture) + " of " + SoundShaper.VolumeMax.ToString(CultureInfo.InvariantCulture);
            string text = !listenCan ? "Listening on this PC needs newer firmware on the radio."
                        : "Volume on this PC: " + level + ". Drag it, or turn the mouse wheel.";
            if (text != knobTip)
            {
                knobTip = text;
                SetKeyTip(knob, text);
            }
        }

        // The Listen key as things stand: can the radio's firmware send its
        // sound (dim when not), is it wanted (the knob's dots), is sound arriving
        // now (the loudspeaker's waves), and why this PC cannot play it or the
        // radio will not send it (a cross; null when nothing is wrong).
        // Called many times a second: nothing is drawn unless it changes.
        public void SetListen(bool can, bool on, bool flowing, string problem)
        {
            string state = (can ? "c" : "") + (on ? "o" : "") + (flowing ? "f" : "") + "|" + (problem ?? "");
            if (state == listenState)
            {
                return;
            }
            listenState = state;
            RadioKey key = keys[RadioDisplay.KeyListen];
            key.Ready = can;
            key.Lit = can && on;
            key.Sounding = can && on && flowing && problem == null;
            key.Trouble = can && on && problem != null;
            key.AccessibleName = (can && on) ? "Stop listening" : "Listen";
            SetKeyTip(key, !can ? "Listening on this PC needs newer firmware on the radio."
                : !on ? "Play what the radio hears on this PC's speakers."
                : (problem != null) ? "The radio's sound cannot be played: " + problem + "."
                : "Playing what the radio hears on this PC. Press to stop.");
            listenCan = can;
            listenOn = on;
            knob.Ready = can;
            knob.Lit = can && on;
            ShowKnobTip();
        }

        // The PTT key as things stand: can the radio's firmware take this PC's
        // sound (dim when not), is it on the air (the key lit red), and where
        // the sound comes from, for its tip. Called many times a second:
        // nothing is drawn unless it changes. latched: the radio's PTT latch is
        // on, so one press starts it and the next stops it. whyNot: why the
        // radio cannot transmit now (it is scanning, the channel is receive
        // only): the key is dim, and its tip says why; null when it can.
        public void SetTalk(bool can, bool onAir, string from, bool latched = false, string whyNot = null)
        {
            string state = (can ? "c" : "") + (onAir ? "o" : "") + (latched ? "l" : "") + "|" + (from ?? "") + "|" + (whyNot ?? "");
            if (state == talkState)
            {
                return;
            }
            talkState = state;
            RadioKey key = keys[RadioDisplay.KeyPtt];
            key.Ready = can && whyNot == null;
            key.Lit = can && onAir;
            key.AccessibleName = (can && onAir) ? (latched ? "PTT: on the air, press to stop" : "PTT: on the air, let go to stop")
                               : latched ? "PTT: press to talk, press again to stop" : "PTT: hold to talk";
            SetKeyTip(key, !can ? "Talking from this PC needs newer firmware on the radio."
                : whyNot != null ? whyNot
                : onAir ? "On the air with " + from + (latched ? ". Press again to stop." : ". Let go to stop.")
                : latched ? "Press to talk, and once more to stop. The radio sends " + from + "."
                : "Hold to talk. The radio sends " + from + ".");
        }

        // True while PTT is held down.
        public bool PttHeld { get { return keys[RadioDisplay.KeyPtt] != null && keys[RadioDisplay.KeyPtt].Holding; } }

        // Whether the radio can be asked for Decode Channel, and what the key's tip says.
        public void SetDecode(bool can, string tip)
        {
            decodeKey.Ready = can;
            SetKeyTip(decodeKey, tip);
        }

        private int DecodeKeyWidth { get { return Math.Max(Theme.Measure(decodeKey.Text, RadioDisplay.KeyFont(compact)).Width, Theme.Measure(decodeKey.Under, RadioDisplay.KeyFont(compact)).Width) + Theme.S(24); } }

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
                Rectangle knobBox = display.KnobBox(displayBox, compact);
                if (knob.Bounds != knobBox)
                {
                    knob.Bounds = knobBox;
                }
                knob.Plate = displayBox;
                Rectangle squelchBox = display.SquelchKnobBox(displayBox, compact);
                if (squelchKnob.Bounds != squelchBox)
                {
                    squelchKnob.Bounds = squelchBox;
                }
                squelchKnob.Plate = displayBox;
                Rectangle ptt = boxes[RadioDisplay.KeyPtt];
                var decodeBox = new Rectangle(displayBox.Right + DecodeGap, ptt.Y, DecodeKeyWidth, ptt.Height);
                if (!ReferenceEquals(decodeKey.Font, font))
                {
                    decodeKey.Font = font;
                }
                if (decodeKey.Bounds != decodeBox)
                {
                    decodeKey.Bounds = decodeBox;
                    decodeKey.Ground = Theme.Mix(Theme.Ink, Theme.InkFar, (decodeBox.X + decodeBox.Width / 2f) / Math.Max(1, Width));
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
                bool focused = knob.Focused || squelchKnob.Focused || decodeKey.Focused;
                foreach (RadioKey key in keys)
                {
                    focused |= key.Focused;
                }
                if (focused)
                {
                    KeyboardLeaving?.Invoke();
                }
            }
            foreach (RadioKey key in keys)
            {
                key.Visible = show;
            }
            knob.Visible = show;
            decodeKey.Visible = show;
            squelchKnob.Visible = show;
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
            if (displayBox.IsEmpty)
            {
                PointAt(null, null); // the panel has gone, and its line with it
            }
        }

        // Whether the radio's panel is in the band now. When it is not (a DMR
        // channel, no callsign, a window too narrow) its rectangle is empty,
        // and an empty rectangle handed to Invalidate means the whole band.
        private bool PanelShown { get { return ShowsRadio && !displayBox.IsEmpty; } }

        private static string Described(RadioStatus r)
        {
            return (r == null) ? "" : r.CallWithSsid + "|" + r.ChannelName + "|" + r.FrequencyText + "|" + r.ModeText + "|" + r.Slot + "|" + r.ColourCode + "|" + r.ChannelShown + "|" + r.OffsetText + "|" + r.ToneText + "|" + (r.ToneScanning ? r.RxTone : "") + "|" + (r.KnowsScan ? "s" : "") + (r.IsVfo ? "v" : "") + (r.Reversed ? "r" : "") + (r.Talkaround ? "t" : "");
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
            if (Pulsing || (PanelShown && (display.Moving || display.VolumeShown)))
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
            if (display.VolumeShown)
            {
                ShowVolume(); // the volume gives the row back to the meter a moment after the knob was let go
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

        private int TabsHeight { get { return Theme.S(36); } }

        // The tabs' words: as the keys of the strips over the lists.
        private static Font TabFont { get { return Theme.SmallBold; } }
        private static int TabIcon { get { return Theme.S(16); } }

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
                    // the SCAN flag on its glass and of its lit Scan key.
                    bool scanning = radio != null && display.Scanning;
                    color = scanning ? RadioDisplay.Glow : Theme.GreenBright;
                    return scanning ? "SCANNING" : (model ?? "CONNECTED");
                case BandState.Attention:
                    color = Theme.Amber;
                    return OnDmr ? "NO APRS ON DMR" : "NEEDS ATTENTION";
                default:
                    color = Theme.OnInkMuted;
                    return (status == Connection.WritingNamesText) ? "WRITING NAMES" : "NOT CONNECTED";
            }
        }

        private bool ShowsActivity
        {
            get { return Width >= Theme.S(900) && (!ShowsRadio || activityFits); }
        }

        private int ActivityWidth { get { return Theme.S(300); } }

        private static int DecodeGap { get { return Theme.S(12); } }   // between the radio's panel and the Decode Channel key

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

        // The red dot on a tab (HeaderTab.Dot), across.
        private static int DotSide
        {
            get { return Theme.S(9); }
        }

        private void PlaceTabs()
        {
            int versionWidth = Theme.Measure(Version, Theme.Small).Width + Theme.S(24);
            // Narrower window: first without the program's name, then without pictures, then closer together.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                showVersion = attempt == 0 && Version.Length > 0;
                tabsHaveIcons = attempt < 2;
                tabPad = Theme.S((attempt < 3) ? 12 : 7);
                int x = Theme.S(12);
                int top = Height - TabsHeight;
                foreach (HeaderTab t in tabs)
                {
                    int w = tabPad * 2 + Theme.Measure(t.Text, TabFont).Width;
                    if (tabsHaveIcons)
                    {
                        w += TabIcon + Theme.S(6);
                    }
                    if (t.Badge == HeaderTab.Dot)
                    {
                        w += Theme.S(8) + DotSide;
                    }
                    else if (t.Badge.Length > 0)
                    {
                        w += Theme.S(8) + Theme.PillWidth(t.Badge);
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
            long figure = (onDisplay && flag == RadioDisplay.FlagNone && radio != null && radio.KnowsSettings) ? display.FigureAt(e.Location) : 0;
            bool heat = onDisplay && flag == RadioDisplay.FlagNone && figure == 0 && display.HeatAt(e.Location);
            Cursor = (tab >= 0 || flag != RadioDisplay.FlagNone || figure != 0) ? Cursors.Hand : Cursors.Default;
            if (tab != hoverTab)
            {
                hoverTab = tab;
                Invalidate();
            }

            if (onDisplay != hoverDisplay || flag != hoverFlag || (figure != 0) != (hoverFigure != 0) || heat != hoverHeat)
            {
                hoverDisplay = onDisplay;
                hoverHeat = heat;
                PointAt(this, (flag == RadioDisplay.FlagMode) ? ModeTip : (flag == RadioDisplay.FlagPower) ? PowerTip : (flag == RadioDisplay.FlagSlot) ? SlotTip : (flag == RadioDisplay.FlagColour) ? ColourTip
                              : (flag == RadioDisplay.FlagOffset) ? OffsetTip : (flag == RadioDisplay.FlagTone) ? ToneTip : (flag == RadioDisplay.FlagName) ? NameTip
                              : (figure != 0) ? FigureTip : heat ? HeatTip : onDisplay ? DisplayTip : null);
                SetHoverFlag(flag);
            }
            SetHoverFigure(figure);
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
            if (tipOn == this)
            {
                PointAt(null, null);
            }
            SetHoverFlag(RadioDisplay.FlagNone);
            SetHoverFigure(0);
            if (hoverTab != -1 || hoverBar != -1 || hoverDisplay)
            {
                hoverTab = -1;
                hoverBar = -1;
                hoverDisplay = false;
                hoverHeat = false;
                tip.SetToolTip(this, null);
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        // The glass says nothing of itself where nothing is clicked: a tip
        // there would stand over the display whenever the pointer crossed it.
        // Only what older firmware leaves dark is explained.
        private string DisplayTip
        {
            get
            {
                return (radio != null && !display.HasMeter && !radio.KnowsMeter)
                    ? "The lights and the signal meter need firmware " + Connection.FirmwareNeeded + "."
                    : null;
            }
        }

        // The temperature is not clicked, but a glass gone red has to say why.
        private string HeatTip
        {
            get
            {
                string limit = RadioHeat.LimitText(display.Celsius);
                return display.Hot ? "The radio is hot: over " + limit + ". The display is red until it has cooled."
                                   : "The radio's temperature. The display turns red over " + limit + ".";
            }
        }

        // ------------------------------------------------------------------
        // The line under the panel

        // The pointer is on this, which says this of itself (null: nothing).
        private void PointAt(Control on, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                on = null;
                text = null;
            }
            if (on == tipOn && text == tipText)
            {
                return;
            }
            DropTip();
            tipOn = on;
            tipText = text;
            if (text != null)
            {
                // From one thing to the next the wait is short, as Windows has it.
                tipWait.Interval = (Clock.Now - tipGoneAt < 500) ? TipNextMs : TipWaitMs;
                tipWait.Start();
            }
        }

        // A click, or the pointer gone: the line goes, and does not come
        // back for the same thing until the pointer has been elsewhere.
        private void DropTip()
        {
            tipWait.Stop();
            if (tipShown)
            {
                tipShown = false;
                tipGoneAt = Clock.Now;
                panelTip.Hide(this);
            }
        }

        private void ShowTip()
        {
            tipWait.Stop();
            if (tipText == null || tipOn == null || !PanelShown || !IsHandleCreated || MouseButtons != MouseButtons.None)
            {
                return;
            }
            // In the gap between the panel and the tabs, from just right of
            // the pointer (whose arrow hangs down into that gap from the
            // panel's lowest keys), and kept inside the window.
            int width = TextRenderer.MeasureText(tipText, SystemFonts.StatusFont).Width + Theme.S(16);
            int x = PointToClient(Cursor.Position).X + Theme.S(14);
            x = Math.Max(Theme.S(4), Math.Min(x, Width - width - Theme.S(4)));
            panelTip.Show(tipText, this, new Point(x, displayBox.Bottom + Theme.S(1)), TipStaysMs);
            tipShown = true;
        }

        // A key or the knob: it says its line while the pointer rests on it.
        private void HasTip(Control key)
        {
            key.MouseEnter += (s, e) =>
            {
                string text;
                keyTips.TryGetValue(key, out text);
                PointAt(key, text);
            };
            key.MouseLeave += (s, e) =>
            {
                if (tipOn == key)
                {
                    PointAt(null, null);
                }
            };
            key.MouseDown += (s, e) => DropTip();
        }

        private void SetKeyTip(Control key, string text)
        {
            string was;
            if (keyTips.TryGetValue(key, out was) && was == text)
            {
                return;
            }
            keyTips[key] = text;
            if (tipOn == key)
            {
                // The key changed under the pointer (Scan lit or dark): what is
                // showing is no longer true, what was waiting says the new.
                bool waiting = tipWait.Enabled;
                DropTip();
                tipText = text;
                if (waiting && !string.IsNullOrEmpty(text))
                {
                    tipWait.Start();
                }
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

        private void SetHoverFigure(long figure)
        {
            if (figure == hoverFigure)
            {
                return;
            }
            hoverFigure = figure;
            display.HotFigure = figure;
            display.FigureDown = false;
            if (PanelShown)
            {
                Invalidate(displayBox);
            }
        }

        private const string FigureTip = "Click to count up, Shift+click to count down. Tunes the VFO.";

        private string ModeTip
        {
            get
            {
                return (radio != null && !radio.KnowsSettings)
                    ? "Changing the mode from here needs newer firmware on the radio."
                    : "Click to change the mode. The stored channel is not changed.";
            }
        }

        private string PowerTip
        {
            get
            {
                return (radio != null && !radio.KnowsSettings)
                    ? "Changing the power from here needs newer firmware on the radio."
                    : "Click for the next power setting, up to 40 W.";
            }
        }

        private bool ShiftSettable { get { return RadioDisplay.ShiftSettable(radio); } }
        private bool OnChannel { get { return radio != null && !radio.IsVfo; } }

        private bool NameOpens { get { return RadioDisplay.NameOpens(radio); } }

        private string OffsetTip
        {
            get
            {
                return ShiftSettable ? (OnChannel ? "Click to set the offset. It is saved in the channel." : "Click to set the offset.")
                     : NameOpens ? "The channel's offset. Click the channel's name to change it."
                     : "The channel's offset.";
            }
        }

        private string ToneTip
        {
            get
            {
                return ShiftSettable ? (OnChannel ? "Click to set the tone or scan for it. It is saved in the channel." : "Click to set the tone, or to have the radio scan for it.")
                     : NameOpens ? "The channel's tones. Click the channel's name to change them."
                     : "PL is the tone sent, RX the tone waited for.";
            }
        }

        private const string NameTip = "Click to edit this channel.";
        private const string SlotTip = "Click to change the time slot. The stored channel is not changed.";
        private const string ColourTip = "Click for the next colour code, Shift+click for the one before.";

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            DropTip();
            int tab = TabAt(e.Location);
            if (e.Button == MouseButtons.Left && tab >= 0)
            {
                SelectedIndex = tab;
            }
            else if (e.Button == MouseButtons.Left && PanelShown && hoverFigure != 0 && display.FigureAt(e.Location) == hoverFigure)
            {
                // A figure of the frequency counts as the button goes down,
                // so that quick clicks are as many steps.
                display.FigureDown = true;
                Invalidate(displayBox);
                FigureAsked?.Invoke(hoverFigure, (ModifierKeys & Keys.Shift) != 0);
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
            if (display.FigureDown)
            {
                display.FigureDown = false;
                if (PanelShown)
                {
                    Invalidate(displayBox);
                }
            }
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
            else if (flag == RadioDisplay.FlagSlot)
            {
                SlotAsked?.Invoke();
            }
            else if (flag == RadioDisplay.FlagColour)
            {
                ColourCodeAsked?.Invoke((ModifierKeys & Keys.Shift) != 0);
            }
            else if (flag == RadioDisplay.FlagOffset || flag == RadioDisplay.FlagTone)
            {
                Action<Rectangle> asked = (flag == RadioDisplay.FlagOffset) ? OffsetAsked : ToneAsked;
                asked?.Invoke(display.LineOf(flag));
            }
            else if (flag == RadioDisplay.FlagName)
            {
                NameAsked?.Invoke();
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
                tipWait.Dispose();
                panelTip.Dispose();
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

        // The program's mark: a point sending out waves, on a square lamp of
        // the kind a control panel has, lit green while the radio is connected.
        private void PaintMark(Graphics g, RectangleF box)
        {
            Theme.Smooth(g);
            Color ink;
            float radius = Theme.S(4f);
            float line = Math.Max(1f, Theme.S(1f));
            if (state == BandState.Connected)
            {
                // The beat: a ring that grows out of the mark and fades.
                if (Pulsing)
                {
                    float t = Math.Max(0f, Math.Min(1f, (Clock.Now - pulseAt) / 900f));
                    float grow = Theme.S(13f) * (1f - (1f - t) * (1f - t));
                    using (var pen = new Pen(Color.FromArgb((int)(200 * (1f - t)), Theme.GreenBright), Theme.S(2.5f)))
                    using (GraphicsPath ring = Theme.RoundPath(RectangleF.Inflate(box, grow, grow), radius + grow / 2f))
                    {
                        g.DrawPath(pen, ring);
                    }
                }
                using (var fill = new LinearGradientBrush(box, Theme.GreenBright, Theme.GreenDeep, 55f))
                using (GraphicsPath path = Theme.RoundPath(box, radius))
                {
                    g.FillPath(fill, path);
                }
                using (var light = new SolidBrush(Color.FromArgb(110, Color.White)))
                {
                    g.FillRectangle(light, box.X + radius, box.Y + line, box.Width - radius * 2f, line);
                }
                Theme.StrokeRound(g, Color.FromArgb(0x08, 0x4F, 0x33), box, radius, line);
                ink = Theme.OnGreen;
            }
            else if (state == BandState.Attention)
            {
                Theme.FillRound(g, Theme.Amber, box, radius);
                Theme.StrokeRound(g, Color.FromArgb(0x7A, 0x4C, 0x00), box, radius, line);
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
            Theme.DrawLegend(g, word, new Rectangle(x + Theme.S(15), y, TextWidth - Theme.S(15), h), color);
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
                wordWidth = Math.Max(wordWidth, Theme.LegendWidth(word));
            }
            int left = x + Math.Max(callWidth, Theme.S(15) + wordWidth) + gap;
            int beside = DecodeGap + DecodeKeyWidth;
            int withStrip = rightEdge - ActivityWidth - Theme.S(24) - left - beside;
            int alone = rightEdge - left - beside;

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

        // How many packets came in each of the last thirty minutes: one quiet,
        // square bar a minute, this minute's in green, and the total beside them.
        private void PaintActivity(Graphics g, Rectangle r)
        {
            int total = 0, most = 4;
            foreach (int n in perMinute)
            {
                total += n;
                most = Math.Max(most, n);
            }

            int caption = Theme.LegendHeight + Theme.S(2), figure = Theme.Title.Height;
            int block = caption + Theme.S(6) + Theme.S(34);
            int y = Math.Max(Theme.S(10), (r.Height - block) / 2);
            Theme.DrawLegend(g, "APRS packets heard, last 30 minutes", new Rectangle(r.X, y, r.Width, caption), Theme.OnInkMuted, 1);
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
                Color color = (i == hoverBar) ? Theme.OnInkSoft : ((i == Minutes - 1) ? Theme.GreenBright : Theme.InkBar);
                using (var brush = new SolidBrush(color))
                {
                    g.FillRectangle(brush, x, baseline - height, barWidth, height);
                }
            }
        }

        private void PaintTabs(Graphics g)
        {
            PlaceTabs();
            int edge = Theme.EdgeWidth, lit = Theme.S(3);
            // The band ends in a dark line. The chosen tab breaks through it:
            // it is part of the page under it.
            Theme.Fill(g, Theme.InkEdge, new Rectangle(0, Height - edge, Width, edge));
            int plateTop = Height - TabsHeight + Theme.S(4);
            for (int i = 0; i < tabs.Count; i++)
            {
                HeaderTab t = tabs[i];
                Rectangle r = t.Bounds;
                bool on = i == selected, under = i == hoverTab;
                var plate = Rectangle.FromLTRB(r.X, plateTop, r.Right, r.Bottom);
                float round = Theme.Corner;
                if (on)
                {
                    Theme.Smooth(g);
                    Theme.FillTopRound(g, Theme.Lit, plate, round);
                    Theme.Fill(g, Theme.Page, Rectangle.FromLTRB(plate.X, plate.Y + lit, plate.Right, plate.Bottom));
                }
                else if (under)
                {
                    Theme.Smooth(g);
                    var raised = Rectangle.FromLTRB(plate.X, plate.Y, plate.Right, plate.Bottom - edge);
                    Theme.FillTopRound(g, Theme.InkLine, raised, round);
                    Theme.FillTopRound(g, Theme.InkRaised, Rectangle.FromLTRB(raised.X + edge, raised.Y + edge, raised.Right - edge, raised.Bottom), Math.Max(0f, round - edge));
                }
                var inside = Rectangle.FromLTRB(plate.X, plate.Y + lit, plate.Right, plate.Bottom - edge);
                Color ink = on ? Theme.Text : (under ? Theme.OnInk : Theme.OnInkMuted);
                int x = r.X + tabPad;
                int mid = inside.Y + inside.Height / 2;
                if (tabsHaveIcons)
                {
                    int side = TabIcon;
                    Icons.Draw(g, t.Icon, new RectangleF(x, mid - side / 2f, side, side), on ? Theme.MainKeyBottom : ink, 1.7f);
                    x += side + Theme.S(6);
                }
                int words = Theme.Measure(t.Text, TabFont).Width;
                Theme.Draw(g, t.Text, TabFont, new Rectangle(x, inside.Y, words + Theme.S(2), inside.Height), ink);
                x += words + Theme.S(8);
                if (t.Badge == HeaderTab.Dot)
                {
                    int d = DotSide;
                    Theme.Smooth(g);
                    using (var red = new SolidBrush(Theme.Red))
                    {
                        g.FillEllipse(red, x, mid - d / 2f, d, d);
                    }
                }
                else if (t.Badge.Length > 0)
                {
                    var pill = new Rectangle(x, inside.Y, Theme.PillWidth(t.Badge), inside.Height);
                    if (t.BadgeTone == Tone.Amber)
                    {
                        Theme.Pill(g, t.Badge, pill, Theme.Amber, Theme.OnAmber);
                    }
                    else if (t.BadgeTone == Tone.Red)
                    {
                        Theme.Pill(g, t.Badge, pill, Theme.Red, Color.White); // the Audio page recording now
                    }
                    else if (on)
                    {
                        Theme.Pill(g, t.Badge, pill, Theme.MainKeyBottom, Theme.OnInk); // the navy of the open tab's picture
                    }
                    else
                    {
                        Theme.Pill(g, t.Badge, pill, Theme.InkRaised, Theme.OnInk);
                    }
                }
            }
            if (showVersion)
            {
                Theme.DrawRight(g, Version, Theme.Small, new Rectangle(Width / 2, plateTop + lit, Width / 2 - Theme.S(24), Height - edge - plateTop - lit), Theme.OnInkMuted);
            }
        }
    }
}
