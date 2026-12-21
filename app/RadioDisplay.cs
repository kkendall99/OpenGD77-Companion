// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The radio's front panel, as the band shows it while connected: two lights
// and a display of the kind radios had. The green light is on while the radio
// receives and the red one while it transmits, as the radio's own two lights
// are. The display has the channel's name in the dots of the radio's own font,
// the frequency in seven-segment figures, and under them the signal meter: a
// row of bars that jumps up with a signal and falls back, with a marker left
// for a moment at the highest it reached, and the reading in dBm beside the
// frequency. While the radio transmits the same row shows the power it is set
// to, and the reading is that power in watts. While the radio scans, a SCAN
// flag stands where the power setting was: blinking while the scan moves
// through the channels, steady when it has stopped on one.
//
// At the right of the panel, beside the glass, is room for five columns of
// keys (RadioKey.cs): channel up and channel down (while the radio scans, the
// way the scan goes), then Scan, Skip and Input, then the volume knob
// (VolumeKnob.cs) as tall as the first two of those, over Listen, a key with a
// loudspeaker on it, beside Input, then the squelch knob over the SQL key in
// the same way, and at the far right PTT, as tall as all three, held to talk
// on the radio from this PC. The keys and the knobs are controls of the
// band's; this only says where they go. (Skip was called Nuisance, and Input's
// place held Continue, until the user asked for these.)
//
// While a knob is turned, and a moment after, the row of the signal meter
// shows its setting instead: VOL or SQL, a wedge of bars that grows to the
// right, and the number, as a radio's display does while a knob is turned.
//
// While the radio's reverse repeater is on (the Input key), the frequency is
// the one it listens on, the repeater's input, and the offset's line reads ON
// INPUT.
//
// While the radio transmits, the frequency is the one it transmits on, as on
// any radio: a repeater's input, the offset away from the one it listens on.
// (With reverse repeater on that is the output, and the line reads ON OUTPUT.)
//
// At the right end of the meter's row stands the radio's temperature
// (firmware with link version 20 says it), in the units of the Settings page.
// While the radio is hot (RadioHeat: over the firmware's own limit) the
// glass's light is red instead of yellow-green, and the temperature stands in
// a dark block, as a flag does.
//
// The two flags on the glass, the mode and the power, are there to be clicked:
// each click goes to the next mode (FMW, FMN, DMR) or the radio's next power
// setting. This says where they were last drawn (FlagAt) and draws the one
// under the pointer darker; the band has the mouse.
//
// It is not a control: the band draws it in a rectangle of its own and asks
// for that rectangle to be drawn again when Step or SetMeter says the picture
// has changed. Everything is drawn from lines and dots; there is no image.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class RadioDisplay
    {
        private const int Bars = MeterMotion.Bars;
        private const int BarsToS9 = MeterMotion.BarsToS9;

        // The glass, lit from behind, and what is dark on it.
        internal static readonly Color Lit = Color.FromArgb(0xC3, 0xD9, 0x6C);
        public static readonly Color Glow = Color.FromArgb(0xC3, 0xD9, 0x6C);   // the glass's light, for what is lit beside it: a key's lamp, the word SCANNING
        private static readonly Color LitTop = Color.FromArgb(0xD2, 0xE4, 0x84);
        private static readonly Color LitBottom = Color.FromArgb(0xB2, 0xCB, 0x58);
        internal static readonly Color Dark = Color.FromArgb(0x18, 0x26, 0x10);
        // The glass's light while the radio is hot: red.
        private static readonly Color HotLit = Color.FromArgb(0xF2, 0x70, 0x52);
        private static readonly Color HotTop = Color.FromArgb(0xF6, 0x7E, 0x5E);
        private static readonly Color HotBottom = Color.FromArgb(0xE6, 0x58, 0x3C);
        // The Audio page's deck: a plain silver glass with black figures, as
        // an older tape deck or scanner has.
        private static readonly Color SilverTop = Color.FromArgb(0xDA, 0xDD, 0xD9);
        private static readonly Color SilverBottom = Color.FromArgb(0xB6, 0xBA, 0xB6);
        internal static readonly Color SilverLit = Color.FromArgb(0xD0, 0xD3, 0xCF);
        internal static readonly Color SilverInk = Color.FromArgb(0x12, 0x13, 0x15);
        // The panel the glass, keys and knob are set in (RadioKey.cs and
        // VolumeKnob.cs take these too): a grey lighter than the band it sits
        // in, so that it stands out from it, with the band's own slight
        // coolness and no more, edged as the band ends. It was navy until the
        // user asked for grey.
        internal static readonly Color PlateTop = Color.FromArgb(0x4D, 0x53, 0x59);
        internal static readonly Color PlateBottom = Color.FromArgb(0x45, 0x4B, 0x51);
        private static readonly Color PlateEdge = Theme.InkEdge;
        internal static readonly Color Rim = Color.FromArgb(0x13, 0x15, 0x18);
        internal static readonly Color GreenOn = Color.FromArgb(0x3D, 0xF0, 0x9A);
        internal static readonly Color GreenOff = Color.FromArgb(0x16, 0x3A, 0x2C);
        internal static readonly Color RedOn = Color.FromArgb(0xFF, 0x4B, 0x52);
        internal static readonly Color RedOff = Color.FromArgb(0x46, 0x1E, 0x24);

        private RadioStatus radio;

        // How the bars, the marker and the figure move: in the core, where it
        // is tested.
        private readonly MeterMotion motion = new MeterMotion();

        private RadioMeter meter { get { return motion.Meter; } }     // null: the radio has not said, or its firmware does not

        private int LitBars { get { return motion.LitBars; } }

        private int peak { get { return motion.Peak; } }               // the marker's bar, counted from 1; 0 for none

        private int reading { get { return motion.Reading; } }         // the figure shown: dBm

        private bool readingSet { get { return motion.HasReading; } }

        // The radio's temperature, steadied, and whether it is hot: in the
        // core, where it is tested. Celsius: degrees Celsius, as the Settings
        // page's Radio choice says; else Fahrenheit.
        private readonly RadioHeat heat = new RadioHeat();
        public bool Celsius;

        public bool Hot { get { return heat.Hot; } }

        // The glass's light now, and its upper and lower edge.
        private Color GlassLit { get { return heat.Hot ? HotLit : Lit; } }
        private Color GlassTop { get { return heat.Hot ? HotTop : LitTop; } }
        private Color GlassBottom { get { return heat.Hot ? HotBottom : LitBottom; } }

        // The SCAN flag while the scan moves: on and off, this long each.
        private const int BlinkMs = 450;
        private int blinkSince;
        private bool blinkOn = true;

        private bool ScanMoving { get { return meter != null && meter.Scan == 1; } }

        // Recording is switched on in the Audio page: a REC flag, left of the
        // others, so that it is plain from every page.
        public bool RecordOn;

        // On DMR while a station talks (firmware v1.9, link 14): the caller
        // in the channel's name's place, as on the radio's own screen, the
        // channel's number staying in front; the talk group and where they
        // are from on the two small lines that read OFFSET and PL on FM.
        // Null: nobody is talking, and the channel's own.
        public DisplayCaller Caller;

        // On DMR with nobody talking (link 24): the talk group the radio is
        // on, on the small line under OFFSET, where PL stands on FM: "TG USA
        // 3100", and for a narrow window "TG 3100". "" when the radio does
        // not say.
        public string TalkGroup = "";
        public string TalkGroupShort = "";

        // A knob's setting, shown in the meter's row while the knob is
        // turned: the volume's (VOL) or the squelch's (SQL).
        private int volume;
        private bool volumeShown;
        private string levelWord = "VOL";
        private int levelMost = SoundShaper.VolumeMax;
        private string levelNumber = "";

        // ------------------------------------------------------------------
        // What it is told

        public void SetRadio(RadioStatus r)
        {
            radio = r;
            if (r == null)
            {
                motion.Set(null, 0);
                heat.Forget();
            }
        }

        // True when the picture has changed.
        public bool SetMeter(RadioMeter m, int tick)
        {
            bool wasMoving = ScanMoving;
            bool changed = motion.Set(m, tick);
            if (ScanMoving && !wasMoving)
            {
                blinkSince = tick; // the flag comes on with the scan
            }
            bool warmer = (m != null && m.HasTemperature) ? heat.Note(m.Tenths, tick) : heat.Forget();
            return Blink(tick) || changed || warmer;
        }

        public bool HasMeter { get { return meter != null; } }

        // The volume knob's value, and whether the meter's row shows it now.
        // True when the picture has changed.
        public bool ShowVolume(int value, bool shown)
        {
            return ShowLevel("VOL", value, SoundShaper.VolumeMax, (value <= 0) ? "OFF" : value.ToString(CultureInfo.InvariantCulture), shown);
        }

        // The same for the squelch knob: steps of 5%, none of them OPEN.
        public bool ShowSquelch(int steps, bool shown)
        {
            return ShowLevel("SQL", steps, SquelchSteps, (steps <= 0) ? "OPEN" : (steps * 5).ToString(CultureInfo.InvariantCulture) + "%", shown);
        }

        public const int SquelchSteps = RadioSettings.SquelchMax - RadioSettings.SquelchMin;   // the knob's: 0 is open, 20 is 100%

        private bool ShowLevel(string word, int value, int most, string number, bool shown)
        {
            bool changed = shown != volumeShown || (shown && (value != volume || word != levelWord));
            volume = value;
            volumeShown = shown;
            if (shown)
            {
                levelWord = word;
                levelMost = most;
                levelNumber = number;
            }
            return changed;
        }

        public bool VolumeShown { get { return volumeShown; } }

        // What the radio's scan is doing, for the keys beside the glass.
        public bool Scanning { get { return meter != null && meter.Scanning; } }

        public bool ScanStopped { get { return meter != null && meter.ScanStopped; } }

        // The scan goes downwards (firmware with link version 18 says so).
        public bool ScanDown { get { return meter != null && meter.Scanning && meter.ScanDown; } }

        // True while the picture is still moving and Step is to be called again.
        public bool Moving { get { return motion.Moving || ScanMoving; } }

        // Moves the picture on to the time tick (Environment.TickCount). True
        // when it has changed and is to be drawn again.
        public bool Step(int tick)
        {
            bool changed = motion.Step(tick);
            return Blink(tick) || changed;
        }

        // The SCAN flag's turn to be on or off. True when it has changed.
        private bool Blink(int tick)
        {
            bool on = !ScanMoving || (unchecked((uint)(tick - blinkSince)) / BlinkMs) % 2 == 0;
            if (on == blinkOn)
            {
                return false;
            }
            blinkOn = on;
            return true;
        }

        // ------------------------------------------------------------------
        // Measures

        // The side of one dot of the channel's name: two pixels at 100%, a
        // whole number always, so that the dots are sharp. In a short window
        // a half is rounded down: at 125% three pixels a dot would make the
        // name taller than the frequency under it.
        internal static int Dot(bool compact)
        {
            return Math.Max(2, (int)(2f * Theme.Scale + (compact ? 0.01f : 0.5f)));
        }

        private static int NameWidth(int characters, bool compact)
        {
            return characters * LcdFont.Columns * Dot(compact);
        }

        private static int LampsWidth { get { return Theme.S(11) + Theme.S(6) + Theme.Measure("RX", Theme.Caps).Width; } }

        // The keys beside the glass. Three in a column, one over the other
        // (Scan, Skip, Input), all as wide as the longest word on them needs;
        // at their left two for the channel, up over down; at their right the
        // volume knob, as tall as two of them, over the Listen key, in a
        // column as wide as the knob is tall, and the squelch knob over the
        // SQL key in another; and at the far right PTT, as tall as all three.
        public const int Keys = 8;
        public const int ScanKeys = 3;
        public const int KeySkip = 1;
        public const int KeyInput = 2;
        public const int KeyUp = 3;
        public const int KeyDown = 4;
        public const int KeyListen = 5;
        public const int KeyPtt = 6;
        public const int KeySquelch = 7;
        public static readonly string[] KeyWords = { "SCAN", "SKIP", "INPUT", "", "", "", "PTT", "SQL" };
        public static readonly string[] KeyNames = { "Scan", "Skip", "Input", "Channel up", "Channel down", "Listen", "PTT: hold to talk", "Squelch" };

        // The keys' words: as large as three keys one over the other allow.
        public static Font KeyFont(bool compact)
        {
            return compact ? Theme.Caps : Theme.Label;
        }

        private static int KeysWidth(bool compact)
        {
            Font font = KeyFont(compact);
            int widest = 0;
            foreach (string word in KeyWords)
            {
                widest = Math.Max(widest, Theme.Measure(word, font).Width);
            }
            return widest + Theme.S(compact ? 10 : 12) * 2;
        }

        // The PTT key: its word, and room either side for a thumb.
        private static int PttWidth(bool compact)
        {
            return Math.Max(StepKeysWidth(compact) + Theme.S(8), Theme.Measure(KeyWords[KeyPtt], KeyFont(compact)).Width + Theme.S(compact ? 12 : 14) * 2);
        }

        // The two channel keys: as wide as a triangle needs, and a finger.
        private static int StepKeysWidth(bool compact)
        {
            return Theme.S(compact ? 32 : 36);
        }

        private static int PanelHeight(bool compact)
        {
            return Theme.S(compact ? 66 : 84);
        }

        private static int KeyGap(bool compact)
        {
            return Theme.S(compact ? 3 : 4);
        }

        // One scan key's height in a panel this tall.
        private static int KeyHeight(int panelHeight, bool compact)
        {
            return (panelHeight - Theme.S(compact ? 4 : 5) * 2 - KeyGap(compact) * (ScanKeys - 1)) / ScanKeys;
        }

        // The knob's column: as wide as the knob is tall, which is two scan
        // keys and the gap between them.
        private static int KnobSide(int panelHeight, bool compact)
        {
            return KeyHeight(panelHeight, compact) * 2 + KeyGap(compact);
        }

        // From the glass to the panel's right edge: a gap, the channel keys, a
        // gap, the scan keys, a gap, the knob over Listen, a gap, the knob
        // over SQL, a gap, PTT, a margin.
        private static int RightOfGlass(bool compact)
        {
            return Theme.S(10) + StepKeysWidth(compact) + Theme.S(6) + KeysWidth(compact) + Theme.S(6) + KnobSide(PanelHeight(compact), compact)
                 + Theme.S(6) + KnobSide(PanelHeight(compact), compact) + Theme.S(8) + PttWidth(compact) + Theme.S(9);
        }

        // The right edge of the squelch knob's column, left of PTT, and of
        // the volume knob's, left of that.
        private static int SquelchColumnRight(Rectangle box, bool compact)
        {
            return box.Right - Theme.S(9) - PttWidth(compact) - Theme.S(8);
        }

        private static int KnobColumnRight(Rectangle box, bool compact)
        {
            return SquelchColumnRight(box, compact) - KnobSide(box.Height, compact) - Theme.S(6);
        }

        // Where the squelch knob goes: over the SQL key.
        public Rectangle SquelchKnobBox(Rectangle box, bool compact)
        {
            Rectangle volumeBox = KnobBox(box, compact);
            return new Rectangle(SquelchColumnRight(box, compact) - volumeBox.Width, volumeBox.Y, volumeBox.Width, volumeBox.Height);
        }

        // Where the volume knob goes in a panel drawn in box: over the Listen key.
        public Rectangle KnobBox(Rectangle box, bool compact)
        {
            int side = KnobSide(box.Height, compact);
            int all = KeyHeight(box.Height, compact) * ScanKeys + KeyGap(compact) * (ScanKeys - 1);
            int top = box.Y + (box.Height - all) / 2;
            return new Rectangle(KnobColumnRight(box, compact) - side, top, side, side);
        }

        // Where the keys go in a panel drawn in box: the three scan keys
        // first, then channel up and channel down, then Listen under the knob,
        // then PTT at the far right, then SQL under the squelch knob.
        public Rectangle[] KeyBoxes(Rectangle box, bool compact)
        {
            int gap = KeyGap(compact);
            int height = KeyHeight(box.Height, compact);
            int width = KeysWidth(compact);
            int listenWidth = KnobSide(box.Height, compact);
            int listenLeft = KnobColumnRight(box, compact) - listenWidth;
            int left = listenLeft - Theme.S(6) - width;
            int all = height * ScanKeys + gap * (ScanKeys - 1);
            int top = box.Y + (box.Height - all) / 2;
            var boxes = new Rectangle[Keys];
            for (int i = 0; i < ScanKeys; i++)
            {
                boxes[i] = new Rectangle(left, top + i * (height + gap), width, height);
            }

            // Two keys in the height of the three, at their left.
            int stepWidth = StepKeysWidth(compact);
            int stepLeft = left - Theme.S(6) - stepWidth;
            int upper = (all - gap) / 2;
            boxes[KeyUp] = new Rectangle(stepLeft, top, stepWidth, upper);
            boxes[KeyDown] = new Rectangle(stepLeft, top + upper + gap, stepWidth, all - upper - gap);
            boxes[KeyListen] = new Rectangle(listenLeft, top + (height + gap) * (ScanKeys - 1), listenWidth, all - (height + gap) * (ScanKeys - 1));
            int pttWidth = PttWidth(compact);
            boxes[KeyPtt] = new Rectangle(box.Right - Theme.S(9) - pttWidth, top, pttWidth, all);
            boxes[KeySquelch] = new Rectangle(SquelchColumnRight(box, compact) - listenWidth, boxes[KeyListen].Y, listenWidth, boxes[KeyListen].Height);
            return boxes;
        }

        // ------------------------------------------------------------------
        // The flags that are clicked: the power, the mode and, on DMR, the
        // time slot and the colour code

        public const int FlagNone = 0;
        public const int FlagPower = 1;
        public const int FlagMode = 2;
        public const int FlagSlot = 3;
        public const int FlagColour = 4;
        public const int FlagOffset = 5;   // the offset and the tone, beside MHz: on the VFO they are set with a click
        public const int FlagTone = 6;
        public const int FlagName = 7;     // the channel's number and name: a click opens the channel, to change it

        private Rectangle powerFlag;   // where each was last drawn, in the band; empty when it was not
        private Rectangle modeFlag;
        private Rectangle slotFlag;
        private Rectangle colourFlag;
        private Rectangle offsetLine;
        private Rectangle toneLine;
        private Rectangle nameBox;
        private Rectangle heatBox;     // the temperature: not clicked, but it says of itself what it is

        // The pointer is on the temperature.
        public bool HeatAt(Point p)
        {
            return !heatBox.IsEmpty && Rectangle.Inflate(heatBox, Theme.S(4), Theme.S(4)).Contains(p);
        }

        // Where the offset or the tones were last drawn, in the band; empty
        // when they were not.
        public Rectangle LineOf(int flag)
        {
            return (flag == FlagOffset) ? offsetLine : (flag == FlagTone) ? toneLine : Rectangle.Empty;
        }

        // The flag under the pointer, drawn darker, and whether the mouse's
        // button is down on it. The band sets them and draws again.
        public int HotFlag { get; set; }
        public bool FlagDown { get; set; }

        // The flag at a point of the band: a little more than its own shape,
        // which is small for an unsteady hand.
        public int FlagAt(Point p)
        {
            int dx = Theme.S(2), dy = Theme.S(5);
            if (!modeFlag.IsEmpty && Rectangle.Inflate(modeFlag, dx, dy).Contains(p))
            {
                return FlagMode;
            }
            if (!powerFlag.IsEmpty && Rectangle.Inflate(powerFlag, dx, dy).Contains(p))
            {
                return FlagPower;
            }
            if (!slotFlag.IsEmpty && Rectangle.Inflate(slotFlag, dx, dy).Contains(p))
            {
                return FlagSlot;
            }
            if (!colourFlag.IsEmpty && Rectangle.Inflate(colourFlag, dx, dy).Contains(p))
            {
                return FlagColour;
            }
            // The two lines are closer than the flags: no more than their gap.
            int ly = Theme.S(2);
            if (!offsetLine.IsEmpty && Rectangle.Inflate(offsetLine, dx, ly).Contains(p))
            {
                return FlagOffset;
            }
            if (!toneLine.IsEmpty && Rectangle.Inflate(toneLine, dx, ly).Contains(p))
            {
                return FlagTone;
            }
            if (!nameBox.IsEmpty && Rectangle.Inflate(nameBox, Theme.S(3), ly).Contains(p))
            {
                return FlagName;
            }
            return FlagNone;
        }

        // The two flags have each one size, the widest word it ever holds, as
        // this machine's font measures it: the power's from 100mW to 40W, +W-
        // and SCAN, the mode's FMW, FMN and DMR. A flag as wide as its word
        // would move its neighbour when the word changed, and put the mode
        // under a pointer that had just clicked the power.
        private static readonly string[] PowerWords = { "100mW", "250mW", "500mW", "750mW", "+W-", "SCAN" };
        private static readonly string[] ModeWords = { "FMW", "FMN", "DMR" };
        private static readonly string[] SlotWords = { "TS1", "TS2" };
        private static readonly string[] ColourWords = { "CC0", "CC8", "CC10", "CC15" };
        private static int powerFlagWidth, modeFlagWidth, slotFlagWidth, colourFlagWidth;

        private static int FlagWidth(int which)
        {
            if (powerFlagWidth == 0)
            {
                powerFlagWidth = WidestWord(PowerWords) + Theme.S(5) * 2;
                modeFlagWidth = WidestWord(ModeWords) + Theme.S(5) * 2;
                slotFlagWidth = WidestWord(SlotWords) + Theme.S(5) * 2;
                colourFlagWidth = WidestWord(ColourWords) + Theme.S(5) * 2;
            }
            return (which == FlagPower) ? powerFlagWidth : (which == FlagSlot) ? slotFlagWidth : (which == FlagColour) ? colourFlagWidth : modeFlagWidth;
        }

        private static int WidestWord(string[] words)
        {
            int widest = 0;
            foreach (string word in words)
            {
                widest = Math.Max(widest, Theme.Measure(word, Theme.Caps).Width);
            }
            return widest;
        }

        // The channel's number before its name, as the radio's own screen
        // gives it (Ch:14): CH in the glass's small capitals, as MHz and dBm
        // are, the number in dots, and a space.
        private static int ChannelNumberWidth(int digits, bool compact)
        {
            return Theme.Measure("CH", Theme.Caps).Width + Theme.S(3) + NameWidth(digits + 1, compact);
        }

        // ------------------------------------------------------------------
        // The figures of the frequency, each clicked to count it up or down

        // The frequency the figures were clicked to, shown in place of the
        // radio's until the radio is on it; -1 for the radio's own.
        public long TypedHz = -1;

        // The figure under the pointer, by what it counts in Hz (1000000 for
        // the MHz), drawn on a faint block; 0 for none. FigureDown: the
        // mouse's button is down on it.
        public long HotFigure { get; set; }
        public bool FigureDown { get; set; }

        private readonly RectangleF[] figureBoxes = new RectangleF[8];   // where each figure was last drawn; empty when it was not
        private readonly long[] figurePlaces = new long[8];

        private void PlaceFigures(string text, float x, float y, float h, long place, ref int at)
        {
            foreach (char c in text)
            {
                if (c == '.')
                {
                    x += PointStep(h);
                    continue;
                }
                if (at < figureBoxes.Length)
                {
                    figureBoxes[at] = (c == ' ') ? RectangleF.Empty : new RectangleF(x, y, FigureWidth(h), h);
                    figurePlaces[at] = place;
                    at++;
                }
                place /= 10;
                x += FigureStep(h);
            }
        }

        // The figure at a point of the band, by what it counts in Hz; 0 for
        // none. Each takes the gaps beside it, half each, and a little above
        // and below.
        public long FigureAt(Point p)
        {
            for (int i = 0; i < figureBoxes.Length; i++)
            {
                RectangleF box = figureBoxes[i];
                if (!box.IsEmpty && RectangleF.Inflate(box, box.Height * 0.10f + Theme.S(1), Theme.S(3)).Contains(p))
                {
                    return figurePlaces[i];
                }
            }
            return 0;
        }

        // The size it is drawn at when there is room.
        public Size Natural(bool compact)
        {
            // The glass holds a channel's number to 999 and a name of sixteen
            // characters beside the four flags DMR has.
            int flags = FlagWidth(FlagPower) + FlagWidth(FlagSlot) + FlagWidth(FlagColour) + FlagWidth(FlagMode) + Theme.S(4) * 4;
            int glass = Theme.S(9) * 2 + ChannelNumberWidth(3, compact) + NameWidth(16, compact) + Theme.S(6) + Math.Max(Theme.S(82), flags);
            return new Size(Theme.S(13) + LampsWidth + Theme.S(12) + glass + RightOfGlass(compact), PanelHeight(compact));
        }

        // The narrowest it is still worth drawing at: the name cut to ten characters.
        public int Narrowest(bool compact)
        {
            return Natural(compact).Width - NameWidth(6, compact);
        }

        // ------------------------------------------------------------------
        // Drawing

        public void Paint(Graphics g, Rectangle box, bool compact)
        {
            if (radio == null || box.Width <= 0 || box.Height <= 0)
            {
                return;
            }
            GraphicsState before = g.Save();
            powerFlag = Rectangle.Empty;
            modeFlag = Rectangle.Empty;
            slotFlag = Rectangle.Empty;
            colourFlag = Rectangle.Empty;
            offsetLine = Rectangle.Empty;
            toneLine = Rectangle.Empty;
            nameBox = Rectangle.Empty;
            heatBox = Rectangle.Empty;
            Array.Clear(figureBoxes, 0, figureBoxes.Length);
            try
            {
                PaintPlate(g, box);
                int lampsLeft = box.X + Theme.S(13);
                PaintLamps(g, lampsLeft, box);
                int glassLeft = lampsLeft + LampsWidth + Theme.S(12);
                var glass = new Rectangle(glassLeft, box.Y + Theme.S(6), box.Right - RightOfGlass(compact) - glassLeft, box.Height - Theme.S(12));
                if (glass.Width > Theme.S(60))
                {
                    PaintGlass(g, glass, GlassTop, GlassBottom, Dark);
                    PaintWhatItShows(g, glass, compact);
                }
            }
            finally
            {
                g.Restore(before);
            }
        }

        // The panel the lights and the glass are set in: a little darker than
        // the band, its corners rounded inside a hard dark edge as the page's
        // panels and keys are, with a line of light under its upper edge.
        internal static void PaintPlate(Graphics g, Rectangle box)
        {
            Theme.Smooth(g);
            float radius = Theme.PanelCorner;
            float w = Math.Max(1f, Theme.S(1f));
            using (var fill = new LinearGradientBrush(new Rectangle(box.X, box.Y - 1, box.Width, box.Height + 2), PlateTop, PlateBottom, 90f))
            using (GraphicsPath path = Theme.RoundPath(box, radius))
            {
                g.FillPath(fill, path);
            }
            using (var light = new SolidBrush(Color.FromArgb(34, Color.White)))
            {
                g.FillRectangle(light, box.X + w + radius, box.Y + w, box.Width - (w + radius) * 2f, w);
            }
            Theme.StrokeRound(g, PlateEdge, box, radius, w);
        }

        private void PaintLamps(Graphics g, int x, Rectangle box)
        {
            float r = Theme.S(5.5f);
            int words = Theme.Caps.Height;
            int step = Math.Max(words + Theme.S(6), box.Height / 3);
            float middle = box.Y + box.Height / 2f;
            bool rx = meter != null && meter.Receiving && !meter.Transmitting;
            bool tx = meter != null && meter.Transmitting;
            PaintLamp(g, x + r, middle - step / 2f, r, rx, GreenOn, GreenOff, "RX");
            PaintLamp(g, x + r, middle + step / 2f, r, tx, RedOn, RedOff, "TX");
        }

        // The REC flag, on this glass and on the Audio deck's: the display's
        // dark, a round dot and REC in its light, as a recorder's display has.
        internal static int RecFlagWidth
        {
            get { return Theme.S(7) + Theme.S(4) + Theme.Measure("REC", Theme.Caps).Width + Theme.S(6) * 2; }
        }

        internal static void PaintRecFlag(Graphics g, Rectangle box)
        {
            PaintRecFlag(g, box, Dark, Lit);
        }

        internal static void PaintRecFlag(Graphics g, Rectangle box, Color dark, Color lit)
        {
            Theme.Smooth(g);
            using (GraphicsPath path = Theme.RoundPath(box, Theme.S(3f)))
            using (var full = new SolidBrush(dark))
            {
                g.FillPath(full, path);
            }
            float d = Theme.S(7f);
            int word = Theme.Measure("REC", Theme.Caps).Width;
            float x = box.X + (box.Width - (d + Theme.S(4) + word)) / 2f;
            Theme.FillCircle(g, lit, x + d / 2f, box.Y + box.Height / 2f, d / 2f);
            int left = (int)Math.Round(x + d + Theme.S(4));
            Theme.Draw(g, "REC", Theme.Caps, new Rectangle(left, box.Y, word + Theme.S(2), box.Height), lit);
        }

        // One light: a dark lens when off; lit, bright in the middle with a
        // glow around it.
        internal static void PaintLamp(Graphics g, float cx, float cy, float r, bool on, Color lit, Color unlit, string word)
        {
            PaintLamp(g, cx, cy, r, on, lit, unlit, word, Rim, Theme.OnInk, Theme.OnInkMuted);
        }

        // The same light with its own rim and word colours: on the Audio
        // deck's light panel, a grey rim and dark words.
        internal static void PaintLamp(Graphics g, float cx, float cy, float r, bool on, Color lit, Color unlit, string word, Color rim, Color wordOn, Color wordOff)
        {
            Theme.Smooth(g);
            if (on)
            {
                for (int ring = 3; ring >= 1; ring--)
                {
                    Theme.FillCircle(g, Color.FromArgb(22 + (3 - ring) * 16, lit), cx, cy, r + ring * Theme.S(2.2f));
                }
            }
            Theme.FillCircle(g, rim, cx, cy, r + Theme.S(1.2f));
            Theme.FillCircle(g, on ? lit : unlit, cx, cy, r);
            if (on)
            {
                Theme.FillCircle(g, Theme.Mix(lit, Color.White, 0.55f), cx, cy, r * 0.62f);
                Theme.FillCircle(g, Color.FromArgb(235, Color.White), cx - r * 0.18f, cy - r * 0.22f, r * 0.30f);
            }
            else
            {
                Theme.FillCircle(g, Color.FromArgb(40, Color.White), cx - r * 0.25f, cy - r * 0.30f, r * 0.30f);
            }

            int h = Theme.Caps.Height;
            int left = (int)Math.Round(cx + r + Theme.S(6));
            Theme.Draw(g, word, Theme.Caps, new Rectangle(left, (int)Math.Round(cy - h / 2f), Theme.Measure(word, Theme.Caps).Width + Theme.S(2), h), on ? wordOn : wordOff);
        }

        // The glass: lit evenly from behind, a little shadow under its upper
        // and left edges, where it sits lower than the panel.
        internal static void PaintGlass(Graphics g, Rectangle glass)
        {
            PaintGlass(g, glass, LitTop, LitBottom, Dark);
        }

        // The Audio page's deck: the same glass in silver, set in the page's
        // light panel with a grey rim, as the page's boxes are edged.
        internal static void PaintSilverGlass(Graphics g, Rectangle glass)
        {
            PaintGlass(g, glass, SilverTop, SilverBottom, SilverInk, Theme.LineStrong, Theme.Corner);
        }

        private static void PaintGlass(Graphics g, Rectangle glass, Color top, Color bottom, Color dark)
        {
            PaintGlass(g, glass, top, bottom, dark, Rim, Theme.Corner);
        }

        private static void PaintGlass(Graphics g, Rectangle glass, Color top, Color bottom, Color dark, Color rim, float radius)
        {
            Theme.Smooth(g);
            Theme.FillRound(g, rim, RectangleF.Inflate(glass, Theme.S(1.5f), Theme.S(1.5f)), radius + Theme.S(1.5f));
            using (GraphicsPath path = Theme.RoundPath(glass, radius))
            {
                using (var fill = new LinearGradientBrush(new Rectangle(glass.X, glass.Y - 1, glass.Width, glass.Height + 2), top, bottom, 90f))
                {
                    g.FillPath(fill, path);
                }
                GraphicsState inside = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                int deep = Theme.S(6);
                using (var shade = new LinearGradientBrush(new Rectangle(glass.X, glass.Y - 1, glass.Width, deep + 1), Color.FromArgb(70, dark), Color.FromArgb(0, dark), 90f))
                {
                    g.FillRectangle(shade, glass.X, glass.Y, glass.Width, deep);
                }
                using (var shade = new LinearGradientBrush(new Rectangle(glass.X - 1, glass.Y, deep + 1, glass.Height), Color.FromArgb(45, dark), Color.FromArgb(0, dark), 0f))
                {
                    g.FillRectangle(shade, glass.X, glass.Y, deep, glass.Height);
                }
                g.Restore(inside);
            }
        }

        private void PaintWhatItShows(Graphics g, Rectangle glass, bool compact)
        {
            int padX = Theme.S(9), padY = Theme.S(compact ? 4 : 6);
            var inner = new Rectangle(glass.X + padX, glass.Y + padY, glass.Width - padX * 2, glass.Height - padY * 2);
            int nameHeight = LcdFont.Rows * Dot(compact);
            int barsHeight = Theme.S(compact ? 9 : 11);
            int gapOver = Theme.S(compact ? 1 : 3), gapUnder = Theme.S(compact ? 2 : 4);
            int figuresHeight = inner.Height - nameHeight - barsHeight - gapOver - gapUnder;
            if (figuresHeight < Theme.S(10))
            {
                return;
            }

            using (var ink = new SolidBrush(Color.FromArgb(238, Dark)))
            using (var ghost = new SolidBrush(Color.FromArgb(20, Dark)))
            {
                PaintNameRow(g, ink, ghost, new Rectangle(inner.X, inner.Y, inner.Width, nameHeight), compact);
                PaintFigures(g, ink, ghost, new Rectangle(inner.X, inner.Y + nameHeight + gapOver, inner.Width, figuresHeight));
                PaintBars(g, ink, ghost, new Rectangle(inner.X, inner.Bottom - barsHeight, inner.Width, barsHeight), compact);
            }
        }

        // The channel's number and name in dots, and at the right the small
        // flags a display has: the mode as the radio's own screen names it
        // (FMW, FMN for a narrow channel, DMR), on DMR the colour code (CC1)
        // and the time slot (TS1, TS2), and the power the radio is set to.
        // While the radio scans, SCAN stands in the power's place: a scanning
        // radio does not transmit. It blinks while the scan moves, and its
        // off turn is the faint shape a display's unlit flag has.
        private void PaintNameRow(Graphics g, Brush ink, Brush ghost, Rectangle row, bool compact)
        {
            int right = row.Right;
            bool scanning = meter != null && meter.Scanning;
            string power = (meter != null) ? (meter.HasPower ? meter.PowerNumber + meter.PowerUnit : "+W-") : "";
            string slot = (radio.Slot > 0) ? "TS" + radio.Slot.ToString(CultureInfo.InvariantCulture) : "";
            string colour = (radio.ColourCode >= 0 && radio.Slot > 0) ? "CC" + radio.ColourCode.ToString(CultureInfo.InvariantCulture) : "";
            string[] flags = { scanning ? "SCAN" : power, slot, colour, radio.ModeText, RecordOn ? "REC" : "" };
            int[] kinds = { FlagPower, FlagSlot, FlagColour, FlagMode, FlagNone };
            int number = radio.ChannelShown;
            int numberWidth = (number > 0) ? ChannelNumberWidth(number.ToString(CultureInfo.InvariantCulture).Length, compact) : 0;
            for (int i = 0; i < flags.Length; i++)
            {
                string flag = flags[i];
                if (flag.Length == 0)
                {
                    continue;
                }
                bool rec = i == 4;
                bool unlit = i == 0 && scanning && !blinkOn;
                int width = rec ? RecFlagWidth : Math.Max(FlagWidth(kinds[i]), Theme.Measure(flag, Theme.Caps).Width + Theme.S(5) * 2);
                int height = Math.Min(row.Height, Theme.Caps.Height + Theme.S(2));
                var box = new Rectangle(right - width, row.Y + (row.Height - height) / 2, width, height);
                if (box.X < row.X + numberWidth + NameWidth(6, compact))
                {
                    break;
                }
                if (rec)
                {
                    PaintRecFlag(g, box, Dark, GlassLit);
                    right = box.X - Theme.S(4);
                    continue;
                }

                // The two that are clicked: where they are, and the one under
                // the pointer in the full dark of the display, a pixel larger
                // all round; pressed, a pixel lower. SCAN is not one of them.
                int which = (i == 0 && scanning) ? FlagNone : kinds[i];
                if (which == FlagMode)
                {
                    modeFlag = box;
                }
                else if (which == FlagSlot)
                {
                    slotFlag = box;
                }
                else if (which == FlagColour)
                {
                    colourFlag = box;
                }
                else if (which == FlagPower)
                {
                    powerFlag = box;
                }
                bool hot = which != FlagNone && which == HotFlag;
                Rectangle shape = hot ? Rectangle.Inflate(box, 1, 1) : box;
                if (hot && FlagDown)
                {
                    shape.Offset(0, 1);
                }

                Theme.Smooth(g);
                using (GraphicsPath path = Theme.RoundPath(shape, Theme.S(3f)))
                {
                    if (hot)
                    {
                        using (var full = new SolidBrush(Dark))
                        {
                            g.FillPath(full, path);
                        }
                    }
                    else
                    {
                        g.FillPath(unlit ? ghost : ink, path);
                    }
                }
                if (!unlit)
                {
                    Theme.DrawCentre(g, flag, Theme.Caps, shape, hot ? GlassTop : GlassLit);
                }
                right = box.X - Theme.S(4);
            }

            int left = row.X;
            string name = (radio.ChannelName.Length > 0) ? radio.ChannelName : (radio.IsVfo ? "VFO" : "");
            if (Caller != null && Caller.Name.Length > 0)
            {
                name = DisplayCaller.Plain(Caller.Name);
            }
            int room = Math.Max(0, (right - Theme.S(6) - left - numberWidth) / (LcdFont.Columns * Dot(compact)));
            int shown = Math.Min(name.Length, Math.Min(16, room));

            // A stored channel's number and name are clicked to change the
            // channel (where the firmware can write one): under the pointer
            // on a faint block, as the offset and the tone are.
            nameBox = Rectangle.Empty;
            if (NameOpens(radio) && numberWidth + shown > 0 && Caller == null)
            {
                nameBox = new Rectangle(left, row.Y, numberWidth + shown * LcdFont.Columns * Dot(compact), row.Height);
                if (HotFlag == FlagName)
                {
                    Theme.Smooth(g);
                    Theme.FillRound(g, Color.FromArgb(FlagDown ? 70 : 38, Dark), Rectangle.Inflate(nameBox, Theme.S(3), Theme.S(2)), Theme.S(2f));
                }
            }
            if (number > 0)
            {
                string digits = number.ToString(CultureInfo.InvariantCulture);
                int ch = Theme.Measure("CH", Theme.Caps).Width;
                int glyph = (LcdFont.Rows - 1) * Dot(compact); // the letters' height in dots, without the row under them
                Theme.Draw(g, "CH", Theme.Caps, new Rectangle(left, row.Y + glyph - Theme.Caps.Height + Theme.S(1), ch + Theme.S(2), Theme.Caps.Height), Dark);
                PaintDots(g, ink, digits, left + ch + Theme.S(3), row.Y, digits.Length, Dot(compact));
                left += numberWidth;
            }
            PaintDots(g, ink, name, left, row.Y, Math.Min(16, room), Dot(compact));
        }

        // A click on the channel's name opens the channel to change it: on a
        // stored channel, with firmware that writes one (EDITCH).
        public static bool NameOpens(RadioStatus radio)
        {
            return radio != null && !radio.IsVfo && radio.KnowsNew;
        }

        internal static void PaintDots(Graphics g, Brush ink, string text, int x, int y, int characters, int pitch)
        {
            int side = (pitch >= 3) ? pitch - 1 : pitch; // a gap between the dots once there is a pixel to spare
            SmoothingMode smoothing = g.SmoothingMode;
            PixelOffsetMode offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            for (int i = 0; i < text.Length && i < characters; i++)
            {
                for (int column = 0; column < LcdFont.Columns; column++)
                {
                    byte dots = LcdFont.Column(text[i], column);
                    for (int rowOf = 0; dots != 0; rowOf++, dots >>= 1)
                    {
                        if ((dots & 1) != 0)
                        {
                            g.FillRectangle(ink, x + (i * LcdFont.Columns + column) * pitch, y + rowOf * pitch, side, side);
                        }
                    }
                }
            }
            g.SmoothingMode = smoothing;
            g.PixelOffsetMode = offset;
        }

        // The frequency at the left, the reading at the right: seven-segment
        // figures, each with the faint shape of the segments that are not lit.
        private void PaintFigures(Graphics g, Brush ink, Brush ghost, Rectangle row)
        {
            Theme.Smooth(g);
            float h = row.Height;
            bool sending = meter != null && meter.Transmitting;
            long hz = Math.Max(0, (TypedHz >= 0) ? TypedHz : sending ? radio.TransmitHz : radio.ListenHz);
            string mhz = (hz / 1000000).ToString(CultureInfo.InvariantCulture).PadLeft(3);
            string khz = (hz / 1000 % 1000).ToString("000", CultureInfo.InvariantCulture);
            string rest = (hz / 10 % 100).ToString("00", CultureInfo.InvariantCulture);

            int words = Theme.Caps.Height;
            Rectangle unit;
            if (NameInFigures())
            {
                unit = PaintChannelName(g, ink, row, h);
            }
            else
            {
                // Where each figure stands, for a click on it, and the one under
                // the pointer on a faint block, as a radio's cursor is.
                float small = (float)Math.Round(h * 0.62f);
                float smallLeft = row.X + NumberWidth(mhz + "." + khz, h) + (FigureStep(h) - FigureWidth(h)) + h * 0.10f;
                // Not on a repeater's input, listening or transmitting: the
                // figures there are not the channel's own, and a click counts
                // from those.
                int at = 0;
                if (!radio.Reversed && (!sending || hz == radio.FrequencyHz))
                {
                    PlaceFigures(mhz + "." + khz, row.X, row.Y, h, 100000000L, ref at);
                    PlaceFigures(rest, smallLeft, row.Bottom - small, small, 100L, ref at);
                }
                for (int i = 0; i < figureBoxes.Length; i++)
                {
                    if (HotFigure != 0 && figurePlaces[i] == HotFigure && !figureBoxes[i].IsEmpty)
                    {
                        Theme.FillRound(g, Color.FromArgb(FigureDown ? 70 : 38, Dark), RectangleF.Inflate(figureBoxes[i], Theme.S(1.5f), Theme.S(1.5f)), Theme.S(2f));
                    }
                }

                float x = row.X;
                x = PaintNumber(g, ink, ghost, mhz + "." + khz, x, row.Y, h);
                x = PaintNumber(g, ink, ghost, rest, x + h * 0.10f, row.Bottom - small, small);
                int unitWidth = Theme.Measure("MHz", Theme.Caps).Width;
                unit = new Rectangle((int)Math.Ceiling(x + h * 0.12f), row.Bottom - words + Theme.S(1), unitWidth + Theme.S(2), words);
                Theme.Draw(g, "MHz", Theme.Caps, unit, Dark);
            }
            float taken = unit.Right;
            PaintShiftAndTone(g, row, unit, h);

            if (meter == null)
            {
                return;
            }

            // The reading: dBm while it listens, the power while it transmits.
            string number, word;
            if (meter.Transmitting)
            {
                number = meter.PowerNumber;
                word = meter.HasPower ? meter.PowerUnit : "+W-";
            }
            else
            {
                number = readingSet ? reading.ToString(CultureInfo.InvariantCulture) : "";
                word = "dBm";
            }
            float tall = (float)Math.Round(h * 0.80f);
            int wordWidth = Theme.Measure(word, Theme.Caps).Width;
            float numberWidth = NumberWidth(number, tall);
            float left = row.Right - wordWidth - ((number.Length > 0) ? tall * 0.14f + numberWidth : 0f);
            if (left < taken + Theme.S(8))
            {
                return; // no room beside the frequency: the bars still say it
            }
            Theme.Smooth(g);
            PaintNumber(g, ink, ghost, number, left, row.Bottom - tall, tall);
            Theme.Draw(g, word, Theme.Caps, new Rectangle(row.Right - wordWidth, row.Bottom - words + Theme.S(1), wordWidth + Theme.S(2), words), Dark);
        }

        // On a stored channel while a DMR station talks, the caller has the
        // name's place above, so the channel's name stands in the
        // frequency's (nothing being typed there).
        private bool NameInFigures()
        {
            return Caller != null && Caller.Name.Length > 0 && !radio.IsVfo && radio.ChannelName.Length > 0 && TypedHz < 0;
        }

        // The channel's name in the name's dots, as large as the row allows
        // with the caller's short lines beside it; smaller, or cut short,
        // when not. What it returns stands for MHz: the caller's lines go
        // to its right.
        private Rectangle PaintChannelName(Graphics g, Brush ink, Rectangle row, float h)
        {
            string name = radio.ChannelName;
            int length = Math.Min(16, name.Length);
            float tall = (float)Math.Round(h * 0.80f);
            float readingLeft = row.Right - Theme.Measure("dBm", Theme.Caps).Width - tall * 0.14f - NumberWidth("-120", tall);
            int room = (int)readingLeft - Theme.S(12) - row.X;
            int lines = Math.Max(Theme.Measure((Caller.TalkGroupShort ?? "").ToUpperInvariant(), Theme.Caps).Width,
                                 Theme.Measure((Caller.FromShort ?? "").ToUpperInvariant(), Theme.Caps).Width);
            int least = Dot(true);
            int pitch = Math.Max(least, (int)(h / LcdFont.Rows));
            while (pitch > least && length * LcdFont.Columns * pitch + Theme.S(16) + lines > room)
            {
                pitch--;
            }
            int shown = Math.Max(0, Math.Min(length, room / (LcdFont.Columns * pitch)));
            PaintDots(g, ink, name, row.X, row.Bottom - LcdFont.Rows * pitch, shown, pitch);
            int words = Theme.Caps.Height;
            return new Rectangle(row.X + shown * LcdFont.Columns * pitch, row.Bottom - words + Theme.S(1), 0, words);
        }

        // Between MHz and the reading, in the same small capitals: the
        // repeater's offset over the tones, OFFSET -0.600 over PL 100.0, as
        // the channel list gives them; on a channel a line with nothing to
        // say is left out. With firmware that sets them (on the VFO, and on
        // a channel, which is saved), both are always there, SIMPLEX and NO
        // TONE when so, since a click on one sets it (the tone on FM only).
        // Where the row is too low for two
        // lines (a short window), they stand on one. Nothing when the
        // reading's widest would be crowded: the channel list still says them.
        // The offset and the tone can be set from the glass: on the VFO by
        // tuning it again, on a channel by writing it (EDITCH, link 10).
        public static bool ShiftSettable(RadioStatus radio)
        {
            return radio != null && radio.KnowsVfoSettings && radio.KnowsRepeater && (radio.IsVfo || radio.KnowsNew);
        }

        private void PaintShiftAndTone(Graphics g, Rectangle row, Rectangle unit, float h)
        {
            if (Caller != null)
            {
                PaintCallerLines(g, row, unit, h);
                return;
            }
            bool settable = ShiftSettable(radio);
            string offset = radio.OffsetText;
            // A tone scan tries its tones only while a station is on the air:
            // SCAN and the tone it is trying while one is, WAIT and the tone
            // it has reached while the radio waits for the next.
            bool waits = radio.ToneScanning && meter != null && !meter.Receiving;
            string tone = !radio.IsFm ? "" : radio.ToneScanning ? (waits ? "WAIT " : "SCAN ") + RadioChannel.ToneWords(radio.RxTone, "0") : radio.ToneText;
            var lines = new System.Collections.Generic.List<string>();
            var flags = new System.Collections.Generic.List<int>();
            if (radio.Reversed && offset.Length > 0)
            {
                // Reverse repeater: the frequency shown is the repeater's
                // input, or its output while the radio transmits. Not clicked:
                // the offset is set from the channel's own.
                lines.Add((meter != null && meter.Transmitting) ? "ON OUTPUT" : "ON INPUT");
                flags.Add(FlagNone);
            }
            else if (radio.Talkaround && offset.Length > 0)
            {
                // Talk around: the radio transmits on the frequency shown, not
                // the offset away. Clicked as the offset is, for its panel,
                // where the tick is.
                lines.Add("TALK AROUND");
                flags.Add(settable ? FlagOffset : FlagNone);
            }
            else if (offset.Length > 0 || settable)
            {
                lines.Add((offset.Length > 0) ? "OFFSET " + offset : "SIMPLEX");
                flags.Add(FlagOffset);
            }
            if (tone.Length > 0 || (settable && radio.IsFm))
            {
                lines.Add((tone.Length > 0) ? tone : "NO TONE");
                flags.Add(FlagTone);
            }
            if (!radio.IsFm && TalkGroup.Length > 0)
            {
                // The talk group it is on: in full where there is room for
                // it beside the reading, else its number.
                float high = (float)Math.Round(h * 0.80f);
                float reading = row.Right - Theme.Measure("dBm", Theme.Caps).Width - high * 0.14f - NumberWidth("-120", high);
                string group = Fit(TalkGroup, TalkGroupShort, (int)reading - Theme.S(12) - (unit.Right + Theme.S(16)));
                if (group.Length > 0)
                {
                    lines.Add(group);
                    flags.Add(FlagNone);
                }
            }
            if (lines.Count == 0)
            {
                return;
            }

            int words = Theme.Caps.Height;
            int pitch = Theme.S(13);   // the capitals are about 9 of it: a gap of 4 between the lines
            bool stacked = lines.Count == 1 || h >= Theme.S(24);
            int space = Theme.Measure("   ", Theme.Caps).Width;
            int width = 0;
            foreach (string line in lines)
            {
                int w = Theme.Measure(line, Theme.Caps).Width;
                width = stacked ? Math.Max(width, w) : width + w;
            }
            if (!stacked)
            {
                width += space;
            }

            float tall = (float)Math.Round(h * 0.80f);
            float readingLeft = row.Right - Theme.Measure("dBm", Theme.Caps).Width - tall * 0.14f - NumberWidth("-120", tall);
            int left = unit.Right + Theme.S(16);
            if (left + width > readingLeft - Theme.S(12))
            {
                return;
            }
            int bottom = unit.Y; // the last line on MHz's line
            int x = left;
            for (int i = 0; i < lines.Count; i++)
            {
                int w = Theme.Measure(lines[i], Theme.Caps).Width;
                int y = stacked ? bottom - (lines.Count - 1 - i) * pitch : bottom;
                var r = new Rectangle(stacked ? left : x, y, w + Theme.S(2), words);
                // To be clicked: under the pointer on a faint block, as a
                // figure is.
                if (settable && flags[i] != FlagNone && HotFlag == flags[i])
                {
                    Theme.FillRound(g, Color.FromArgb(FlagDown ? 70 : 38, Dark), Rectangle.Inflate(r, Theme.S(3), Theme.S(1)), Theme.S(2f));
                }
                if (flags[i] == FlagOffset)
                {
                    offsetLine = r;
                }
                else if (flags[i] == FlagTone)
                {
                    toneLine = r;
                }
                Theme.Draw(g, lines[i], Theme.Caps, r, Dark);
                x += w + space;
            }
        }

        // The caller's two small lines, where OFFSET and PL stand: the talk
        // group over where they are from. Each line has a shorter form for a
        // narrow window (the number alone, the town alone); a line that still
        // does not fit is left out, the talk group's last.
        private void PaintCallerLines(Graphics g, Rectangle row, Rectangle unit, float h)
        {
            float tall = (float)Math.Round(h * 0.80f);
            float readingLeft = row.Right - Theme.Measure("dBm", Theme.Caps).Width - tall * 0.14f - NumberWidth("-120", tall);
            int left = unit.Right + Theme.S(16);
            int room = (int)readingLeft - Theme.S(12) - left;
            string top = Fit(Caller.TalkGroup, Caller.TalkGroupShort, room);
            string under = Fit(Caller.From, Caller.FromShort, room);
            if (top.Length == 0)
            {
                return;
            }
            int words = Theme.Caps.Height;
            int pitch = Theme.S(13);
            bool two = under.Length > 0 && h >= Theme.S(24);
            int y = unit.Y - (two ? pitch : 0);
            Theme.Draw(g, top, Theme.Caps, new Rectangle(left, y, Theme.Measure(top, Theme.Caps).Width + Theme.S(2), words), Dark);
            if (two)
            {
                Theme.Draw(g, under, Theme.Caps, new Rectangle(left, unit.Y, Theme.Measure(under, Theme.Caps).Width + Theme.S(2), words), Dark);
            }
        }

        private static string Fit(string full, string brief, int room)
        {
            foreach (string s in new[] { full, brief })
            {
                string up = (s ?? "").ToUpperInvariant();
                if (up.Length > 0 && Theme.Measure(up, Theme.Caps).Width <= room)
                {
                    return up;
                }
            }
            return "";
        }

        // Seven-segment figures: which segments each lights. Bit 0 the top
        // one, then clockwise (upper right, lower right, bottom, lower left,
        // upper left), bit 6 the middle.
        private static int Segments(char c)
        {
            switch (c)
            {
                case '0': return 0x3F;
                case '1': return 0x06;
                case '2': return 0x5B;
                case '3': return 0x4F;
                case '4': return 0x66;
                case '5': return 0x6D;
                case '6': return 0x7D;
                case '7': return 0x07;
                case '8': return 0x7F;
                case '9': return 0x6F;
                case '-': return 0x40;
                default: return 0;
            }
        }

        private static float FigureWidth(float h) { return h * 0.50f; }

        private static float FigureStep(float h) { return h * 0.66f; }

        private static float PointStep(float h) { return h * 0.26f; }

        internal static float NumberWidth(string text, float h)
        {
            float w = 0f;
            foreach (char c in text)
            {
                w += (c == '.' || c == ':') ? PointStep(h) : FigureStep(h);
            }
            return (text.Length > 0) ? w - (FigureStep(h) - FigureWidth(h)) : 0f;
        }

        // Returns where the next figure would start.
        internal static float PaintNumber(Graphics g, Brush ink, Brush ghost, string text, float x, float y, float h)
        {
            foreach (char c in text)
            {
                if (c == '.')
                {
                    float side = h * 0.13f;
                    g.FillRectangle(ink, x - h * 0.03f, y + h - side, side, side);
                    x += PointStep(h);
                }
                else if (c == ':')
                {
                    // Two dots, a third of the way down and two thirds.
                    float side = h * 0.13f;
                    g.FillRectangle(ink, x - h * 0.03f, y + h * 0.30f - side / 2f, side, side);
                    g.FillRectangle(ink, x - h * 0.03f, y + h * 0.70f - side / 2f, side, side);
                    x += PointStep(h);
                }
                else
                {
                    PaintFigure(g, ink, ghost, Segments(c), x, y, FigureWidth(h), h);
                    x += FigureStep(h);
                }
            }
            return x;
        }

        private static void PaintFigure(Graphics g, Brush ink, Brush ghost, int segments, float x, float y, float w, float h)
        {
            float t = Math.Max(1.6f, h * 0.125f);   // how thick a segment is
            float x0 = x + t / 2f, x1 = x + w - t / 2f;
            float y0 = y + t / 2f, ym = y + h / 2f, y1 = y + h - t / 2f;
            var ends = new[]
            {
                new[] { x0, y0, x1, y0 }, // top
                new[] { x1, y0, x1, ym }, // upper right
                new[] { x1, ym, x1, y1 }, // lower right
                new[] { x0, y1, x1, y1 }, // bottom
                new[] { x0, ym, x0, y1 }, // lower left
                new[] { x0, y0, x0, ym }, // upper left
                new[] { x0, ym, x1, ym }, // middle
            };
            for (int i = 0; i < 7; i++)
            {
                bool on = (segments & (1 << i)) != 0;
                PaintSegment(g, on ? ink : ghost, ends[i][0], ends[i][1], ends[i][2], ends[i][3], t, ym, h);
            }
        }

        // One segment from (ax, ay) to (bx, by): six-sided, pointed at both
        // ends, a hair short of its neighbours, and leaning as figures on a
        // display do.
        private static void PaintSegment(Graphics g, Brush brush, float ax, float ay, float bx, float by, float t, float middle, float h)
        {
            float gap = t * 0.16f, half = t / 2f;
            bool level = Math.Abs(ay - by) < 0.01f;
            PointF[] p;
            if (level)
            {
                ax += gap;
                bx -= gap;
                p = new[]
                {
                    new PointF(ax, ay), new PointF(ax + half, ay - half), new PointF(bx - half, ay - half),
                    new PointF(bx, ay), new PointF(bx - half, ay + half), new PointF(ax + half, ay + half),
                };
            }
            else
            {
                ay += gap;
                by -= gap;
                p = new[]
                {
                    new PointF(ax, ay), new PointF(ax + half, ay + half), new PointF(ax + half, by - half),
                    new PointF(ax, by), new PointF(ax - half, by - half), new PointF(ax - half, ay + half),
                };
            }
            const float lean = 0.09f;
            for (int i = 0; i < p.Length; i++)
            {
                p[i].X += (middle - p[i].Y) * lean + h * lean * 0.5f;
            }
            g.FillPolygon(brush, p);
        }

        // The signal meter: S while it listens, PO (power out) while it
        // transmits, the bars, and the strength in S units as the radio's own
        // meter counts them.
        private void PaintBars(Graphics g, Brush ink, Brush ghost, Rectangle row, bool compact)
        {
            bool tx = meter != null && meter.Transmitting;
            int words = Theme.Caps.Height;
            int wordTop = row.Bottom - words + Theme.S(2);
            // The temperature has the row's right end, whatever the rest of
            // the row shows; the meter, or a knob's setting, what is left.
            row.Width -= PaintHeat(g, row, wordTop, compact);
            if (volumeShown)
            {
                PaintVolume(g, ink, ghost, row, wordTop);
                return;
            }
            if (!radio.KnowsMeter)
            {
                // Firmware from before the lights and the meter. Said here, where
                // the meter would be: two lights that never come on, and nothing
                // to say why, look like a fault.
                Theme.Draw(g, "Lights and meter need newer firmware", Theme.Caps, new Rectangle(row.X, wordTop, row.Width, words), Theme.Mix(Dark, Lit, 0.30f));
                return;
            }
            int labelWidth = Math.Max(Theme.Measure("PO", Theme.Caps).Width, Theme.Measure("S", Theme.Caps).Width);
            Theme.Draw(g, tx ? "PO" : "S", Theme.Caps, new Rectangle(row.X, wordTop, labelWidth + Theme.S(2), words), Dark);

            int readingWidth = Theme.Measure("S9+60", Theme.Caps).Width;
            if (meter != null && !tx && readingSet)
            {
                Theme.DrawRight(g, RadioMeter.SText(reading), Theme.Caps, new Rectangle(row.Right - readingWidth - Theme.S(2), wordTop, readingWidth + Theme.S(2), words), Dark);
            }

            float left = row.X + labelWidth + Theme.S(6);
            float right = row.Right - readingWidth - Theme.S(7);
            float step = (right - left) / Bars;
            if (step < Theme.S(3f))
            {
                return;
            }
            float width = Math.Max(Theme.S(1.5f), step - Math.Max(1.5f, Theme.S(1.8f)));
            int bars = LitBars;
            SmoothingMode smoothing = g.SmoothingMode;
            Theme.Smooth(g);
            for (int i = 0; i < Bars; i++)
            {
                float height = (i < BarsToS9) ? row.Height * 0.58f : row.Height;
                bool on = meter != null && (i < bars || (peak > bars && i == peak - 1));
                g.FillRectangle(on ? ink : ghost, left + i * step, row.Bottom - height, width, height);
            }
            g.SmoothingMode = smoothing;
        }

        // The radio's temperature at the right end of the meter's row, under
        // dBm: "88°F", in the glass's small capitals. While the radio is hot,
        // in a dark block with the glass's light for its figures, as a flag
        // is. Its place is as wide as the widest it ever is, so that the
        // meter beside it does not move with the figure. Returns the width
        // of the row it took, 0 when the radio does not say its temperature.
        private static readonly string[] HeatWords = { "-40°F", "188°F", "-40°C", "100°C" };
        private static int heatWidth;

        private int PaintHeat(Graphics g, Rectangle row, int wordTop, bool compact)
        {
            if (!heat.Known || radio == null || !radio.KnowsMeter)
            {
                return 0;
            }
            if (heatWidth == 0)
            {
                heatWidth = WidestWord(HeatWords);
            }
            int words = Theme.Caps.Height;
            int pad = Theme.S(5);
            string text = heat.Text(Celsius);
            int width = Theme.Measure(text, Theme.Caps).Width;
            if (heat.Hot)
            {
                // Lower in a short window, where dBm stands close over it.
                int trimTop = Theme.S(compact ? 3 : 1), trimBottom = Theme.S(compact ? 2 : 1);
                var block = new Rectangle(row.Right - width - pad * 2, wordTop + trimTop, width + pad * 2, words - trimTop - trimBottom);
                Theme.Smooth(g);
                Theme.FillRound(g, Dark, block, Theme.S(3f));
                Theme.DrawCentre(g, text, Theme.Caps, new Rectangle(block.X, wordTop, block.Width, words), GlassLit);
                heatBox = block;
            }
            else
            {
                heatBox = new Rectangle(row.Right - width - Theme.S(2), wordTop, width + Theme.S(2), words);
                Theme.DrawRight(g, text, Theme.Caps, new Rectangle(row.Right - heatWidth - Theme.S(2), wordTop, heatWidth + Theme.S(2), words), Dark);
            }
            return heatWidth + pad * 2 + Theme.S(6);
        }

        // A knob's setting in the meter's row, while the knob is turned: VOL
        // or SQL, the same thirty bars rising from short at the left to full
        // at the right, lit as far as the knob is turned, and the number (OFF
        // at no volume, OPEN at no squelch, else the squelch in percent).
        private void PaintVolume(Graphics g, Brush ink, Brush ghost, Rectangle row, int wordTop)
        {
            int words = Theme.Caps.Height;
            int labelWidth = Math.Max(Theme.Measure("VOL", Theme.Caps).Width, Theme.Measure("SQL", Theme.Caps).Width);
            Theme.Draw(g, levelWord, Theme.Caps, new Rectangle(row.X, wordTop, labelWidth + Theme.S(2), words), Dark);

            int most = Math.Max(1, levelMost);
            int numberWidth = (levelWord == "SQL") ? Math.Max(Theme.Measure("OPEN", Theme.Caps).Width, Theme.Measure("100%", Theme.Caps).Width) : Theme.Measure("OFF", Theme.Caps).Width;
            string number = levelNumber;
            Theme.DrawRight(g, number, Theme.Caps, new Rectangle(row.Right - numberWidth - Theme.S(2), wordTop, numberWidth + Theme.S(2), words), Dark);

            float left = row.X + labelWidth + Theme.S(6);
            float right = row.Right - numberWidth - Theme.S(7);
            float step = (right - left) / Bars;
            if (step < Theme.S(3f))
            {
                return;
            }
            float width = Math.Max(Theme.S(1.5f), step - Math.Max(1.5f, Theme.S(1.8f)));
            int bars = (int)Math.Round((double)Bars * Math.Max(0, Math.Min(most, volume)) / most);
            SmoothingMode smoothing = g.SmoothingMode;
            Theme.Smooth(g);
            for (int i = 0; i < Bars; i++)
            {
                float height = row.Height * (0.25f + 0.75f * i / (Bars - 1));
                g.FillRectangle(i < bars ? ink : ghost, left + i * step, row.Bottom - height, width, height);
            }
            g.SmoothingMode = smoothing;
        }
    }

    // What the display shows of the DMR station talking (RadioDisplay.Caller).
    internal sealed class DisplayCaller
    {
        public string Name = "";            // "W7ABC Kevin", the radio's name for them, or "ID 3104123"
        public string TalkGroup = "";       // "TG ARIZONA", "PRIVATE CALL"
        public string TalkGroupShort = "";  // "TG 3104", for a narrow window
        public string From = "";            // "FROM PHOENIX, ARIZONA"; "" when not known
        public string FromShort = "";       // "FROM PHOENIX"

        public bool Same(DisplayCaller other)
        {
            return other != null && Name == other.Name && TalkGroup == other.TalkGroup && TalkGroupShort == other.TalkGroupShort &&
                   From == other.From && FromShort == other.FromShort;
        }

        // The radio's dots have no accents: "Müller" is drawn "Muller".
        public static string Plain(string text)
        {
            string apart = (text ?? "").Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(apart.Length);
            foreach (char c in apart)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }
                sb.Append((c >= ' ' && c <= '~') ? c : '?');
            }
            return sb.ToString();
        }
    }
}
