// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// One of the keys on the radio's front panel in the band (RadioDisplay.cs):
// channel up and channel down, each with a triangle on it, and Scan, Nuisance
// and Continue. A dark key with its word in small capitals, as the keys beside
// a radio's display are. A key that is on is lit all over in the display's
// own green, its word in the display's dark, as the glass beside it is: Scan
// while the radio scans (it has a lamp as well), Input while the radio listens
// on a repeater's input, SQL while the squelch is on, a channel key while the
// scan goes its way. The Listen key, under the volume knob (VolumeKnob.cs),
// has a loudspeaker on it: lit while the radio's sound is played on this PC,
// its waves dark while sound is arriving and faint while none is. The knob's
// ring of dots is its lamp. (Until the user found a key that was on hard to
// tell from one that was off, only its word and its edge were lit.)
//
// Unlike the panel it is a control of its own, so that a click is Windows'
// own, Tab reaches it and Space or Enter presses it: once for each press of
// the key, when the key is let go, however long it is held (a key that
// repeats would start a scan and stop it again thirty times a second). A
// double-click is one press: the press that Windows calls the second of one
// is dropped. Not on the two channel keys (EveryClick): there two quick
// clicks are two channels up, as on the radio. After a click with the mouse
// it says so (PointerPressed), and
// the window hands the keyboard back to what had it: a Space typed next is
// not another press of this key.
//
// It is never disabled: a key that cannot do anything now is drawn dim
// (Ready is false) and still tells the window it was pressed, so that the
// window can say why nothing happened. A disabled control would hand the
// keyboard to another one the moment the scan moved on, and the next Enter
// would press that.
//
// The PTT key is held, not pressed (HoldToUse): it says when the left
// button or Space or Enter goes down on it (HoldStarted) and when it is let
// go (HoldEnded), and it is let go as well when the key loses the mouse or
// the keyboard or is hidden: a transmitter is never left keyed by a window
// that went behind another. It raises no Click. Its lamp is over its word.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    // The pictures a key of the Audio page's deck has (AudioDeck.cs), as a
    // player's keys have them.
    internal enum KeyPicture { None, Back, Play, Pause, Forward }

    internal sealed class RadioKey : Button
    {
        // The panel's colours (RadioDisplay.cs).
        private static readonly Color PlateTop = RadioDisplay.PlateTop;
        private static readonly Color PlateBottom = RadioDisplay.PlateBottom;
        private static readonly Color Glow = RadioDisplay.Glow;
        private static readonly Color FocusRing = Color.FromArgb(0x7A, 0xA7, 0xFF);

        private bool hover;
        private bool down;
        private bool ready;
        private bool lit;
        private bool hasLamp;
        private bool keyHeld;      // Space or Enter is down on it
        private bool again;        // the mouse press now going on is the second of a double-click
        private Rectangle plate;
        private int arrow;
        private bool speaker;
        private bool sounding;
        private bool trouble;
        private KeyPicture picture;
        private bool redLamp;
        private bool holding;      // HoldToUse: held now, HoldStarted raised and HoldEnded not yet
        private bool litFace;      // as last drawn: on, and lit all over in the display's green

        // Drawn as the page's own keys are (Theme.Key), on a light panel: the
        // Audio page's deck. Off, the key is the band's dark key.
        public bool Light { get; set; }

        // Not on the panel but on the band beside it: the band's colour there.
        public Color Ground { get; set; }

        // A second word, under the first.
        public string Under { get; set; }

        // Pressed with the mouse, and the press has been reported: the
        // keyboard, which the click gave it, is not wanted here.
        public event Action PointerPressed;

        // HoldToUse: the key went down, and was let go.
        public event Action HoldStarted;
        public event Action HoldEnded;

        public RadioKey()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = Theme.Caps;
            UseMnemonic = false;
            Visible = false;
        }

        // It can do something now: drawn bright. False: dim, and a press only
        // asks the window to say why not.
        public bool Ready
        {
            get { return ready; }
            set
            {
                if (ready != value)
                {
                    ready = value;
                    Cursor = value ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            }
        }

        // A triangle in place of a word: 1 points up, -1 down, 0 for none.
        public int Arrow
        {
            get { return arrow; }
            set { arrow = value; Invalidate(); }
        }

        // A key that is held: HoldStarted and HoldEnded in place of Click.
        public bool HoldToUse { get; set; }

        // The lamp over the word, for a key taller than it is wide.
        public bool LampAbove
        {
            get { return lampAbove; }
            set { lampAbove = value; Invalidate(); }
        }
        private bool lampAbove;

        public bool Holding { get { return holding; } }

        private void StartHold()
        {
            if (!holding)
            {
                holding = true;
                HoldStarted?.Invoke();
            }
        }

        // Let go, from wherever: the button, the key, the mouse or the
        // keyboard taken away. Once only.
        private void EndHold()
        {
            down = false;
            keyHeld = false;
            Invalidate();
            if (holding)
            {
                holding = false;
                HoldEnded?.Invoke();
            }
        }

        // The second press of a double-click counts as a press of its own.
        public bool EveryClick { get; set; }

        // A loudspeaker in place of a word.
        public bool Speaker
        {
            get { return speaker; }
            set { speaker = value; Invalidate(); }
        }

        // Sound is coming out of the loudspeaker now: its waves are lit.
        public bool Sounding
        {
            get { return sounding; }
            set
            {
                if (sounding != value)
                {
                    sounding = value;
                    Invalidate();
                }
            }
        }

        // The loudspeaker cannot play: a cross where its waves would be.
        public bool Trouble
        {
            get { return trouble; }
            set
            {
                if (trouble != value)
                {
                    trouble = value;
                    Invalidate();
                }
            }
        }

        // A player's picture in place of a word.
        public KeyPicture Picture
        {
            get { return picture; }
            set { picture = value; Invalidate(); }
        }

        // The lamp is red, as a recorder's is: the deck's REC key.
        public bool RedLamp
        {
            get { return redLamp; }
            set { redLamp = value; Invalidate(); }
        }

        // A key with a lamp at its left, and whether the lamp is on.
        public bool HasLamp
        {
            get { return hasLamp; }
            set { hasLamp = value; Invalidate(); }
        }

        public bool Lit
        {
            get { return lit; }
            set
            {
                if (lit != value)
                {
                    lit = value;
                    Invalidate();
                }
            }
        }

        // The panel the key is set in, in the band's coordinates: the key
        // draws the part of it that it covers, so that its corners show the
        // panel and not a square of another colour.
        public Rectangle Plate
        {
            get { return plate; }
            set
            {
                if (plate != value)
                {
                    plate = value;
                    Invalidate();
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            down = holding; // a held key stays down with the pointer off it: it has the mouse until the button is let go
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (HoldToUse)
            {
                if (e.Button == MouseButtons.Left && !keyHeld)
                {
                    down = true;
                    Invalidate();
                    StartHold();
                }
                base.OnMouseDown(e);
                return;
            }
            down = e.Button == MouseButtons.Left;
            again = e.Clicks > 1 && !EveryClick; // Windows' own count, by its own time and distance
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (HoldToUse && e.Button == MouseButtons.Left && !keyHeld)
            {
                EndHold();
            }
            down = false;
            Invalidate();
            base.OnMouseUp(e); // the click, when the button is let go over the key
            again = false;
            if (e.Button == MouseButtons.Left)
            {
                PointerPressed?.Invoke();
            }
        }

        // Every press comes through here: the mouse's, the keyboard's and
        // PerformClick's. The second press of a double-click stops here.
        protected override void OnClick(EventArgs e)
        {
            if (again || HoldToUse)
            {
                return;
            }
            base.OnClick(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e)
        {
            if (HoldToUse && holding && !keyHeld && Capture)
            {
                base.OnLostFocus(e); // held with the mouse, which it still has: the window handed the keyboard on
                return;
            }
            EndHold();
            again = false;
            base.OnLostFocus(e);
        }

        // The mouse was taken away while the button was down on a held key:
        // another window, a message box, a press elsewhere.
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (HoldToUse && holding && !keyHeld && !Capture)
            {
                EndHold();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible)
            {
                EndHold();
            }
            base.OnVisibleChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                EndHold();
            }
            base.Dispose(disposing);
        }

        private static bool Presses(Keys code)
        {
            return code == Keys.Return || code == Keys.Space;
        }

        // Enter is this key's own, like Space, with Shift held or not: the
        // window does not press it for us on the way down, and again for
        // every repeat.
        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Return && (keyData & (Keys.Control | Keys.Alt)) == Keys.None)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Presses(e.KeyCode) && !e.Control && !e.Alt)
            {
                if (!keyHeld && !(HoldToUse && holding))
                {
                    keyHeld = true;
                    down = true;
                    Invalidate();
                    if (HoldToUse)
                    {
                        StartHold();
                    }
                }
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        // Let go, whatever else has been pressed since it went down (Shift
        // going down in between must not leave the key drawn pressed).
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (Presses(e.KeyCode))
            {
                bool pressed = keyHeld;
                if (HoldToUse)
                {
                    e.Handled = true;
                    if (pressed)
                    {
                        EndHold();
                    }
                    return;
                }
                keyHeld = false;
                down = false;
                Invalidate();
                e.Handled = true;
                if (pressed)
                {
                    again = false;
                    OnClick(EventArgs.Empty);
                }
                return;
            }
            base.OnKeyUp(e);
        }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            // The panel under the key.
            if (Light)
            {
                g.Clear(Theme.Surface);
            }
            else if (!Ground.IsEmpty)
            {
                g.Clear(Ground);
            }
            else if (plate.Height > 0)
            {
                using (var ground = new LinearGradientBrush(new Rectangle(0, plate.Y - Top - 1, Width, plate.Height + 2), PlateTop, PlateBottom, 90f))
                {
                    g.FillRectangle(ground, 0, 0, Width, Height);
                }
            }
            else
            {
                g.Clear(PlateBottom);
            }

            Theme.Smooth(g);
            bool pressed = down && ready;
            float inset = Math.Max(1f, Theme.S(1f));
            var body = new RectangleF(inset / 2f, inset / 2f, Width - inset, Height - inset);
            float radius = Math.Min(Theme.Corner, body.Height / 2f);

            Color top, bottom, edge, ink;
            if (Light)
            {
                LightColours(pressed, out top, out bottom, out edge, out ink);
            }
            else if (!ready)
            {
                top = Color.FromArgb(0x50, 0x56, 0x5C);
                bottom = Color.FromArgb(0x4A, 0x50, 0x56);
                edge = Color.FromArgb(0x33, 0x37, 0x3C);
                ink = Color.FromArgb(0x99, 0xA1, 0xAA);
            }
            else if (pressed)
            {
                top = Color.FromArgb(0x41, 0x46, 0x4C);
                bottom = Color.FromArgb(0x4D, 0x53, 0x59);
                edge = Color.FromArgb(0x15, 0x18, 0x1B);
                ink = Theme.OnInk;
            }
            else if (hover)
            {
                top = Color.FromArgb(0x7A, 0x82, 0x8B);
                bottom = Color.FromArgb(0x60, 0x67, 0x6E);
                edge = Color.FromArgb(0x15, 0x18, 0x1B);
                ink = Theme.OnInk;
            }
            else
            {
                top = Color.FromArgb(0x6E, 0x75, 0x7D);
                bottom = Color.FromArgb(0x57, 0x5D, 0x64);
                edge = Theme.InkEdge;
                ink = Theme.OnInkSoft;
            }
            if (lit && redLamp && ready)
            {
                // Recording is on: the whole key is lit red, as a recorder's
                // REC key is, so that it is plain from across the room.
                top = pressed ? Color.FromArgb(0x7A, 0x16, 0x1E) : hover ? Color.FromArgb(0xC8, 0x34, 0x3C) : Color.FromArgb(0xB4, 0x26, 0x2F);
                bottom = pressed ? Color.FromArgb(0x96, 0x20, 0x28) : hover ? Color.FromArgb(0x8E, 0x1A, 0x22) : Color.FromArgb(0x7E, 0x14, 0x1C);
                edge = Color.FromArgb(0xFF, 0x6B, 0x70);
                ink = Color.White;
            }
            else if (lit && redLamp)
            {
                edge = Theme.Mix(edge, RadioDisplay.RedOn, 0.60f);
                ink = Theme.OnInk;
            }
            else if (Light)
            {
            }
            else if (lit && ready)
            {
                // The key is on: lit all over in the display's light, with a
                // dark edge and its word in the display's dark, so that on
                // and off are plain from across the room.
                top = pressed ? Color.FromArgb(0x9C, 0xB6, 0x48) : hover ? Color.FromArgb(0xDA, 0xEB, 0x92) : Color.FromArgb(0xCC, 0xE0, 0x7A);
                bottom = pressed ? Color.FromArgb(0xB4, 0xCC, 0x5E) : hover ? Color.FromArgb(0xB2, 0xCB, 0x58) : Color.FromArgb(0xA4, 0xBE, 0x4C);
                edge = RadioDisplay.Rim;
                ink = RadioDisplay.Dark;
            }
            else if (lit)
            {
                edge = Theme.Mix(edge, Glow, 0.55f);
                ink = Glow;
            }
            litFace = lit && ready && !redLamp && !Light;

            using (GraphicsPath path = Theme.RoundPath(body, radius))
            {
                using (var fill = new LinearGradientBrush(new RectangleF(0, -1, Width, Height + 2), top, bottom, 90f))
                {
                    g.FillPath(fill, path);
                }
                if (ready && !pressed)
                {
                    // Light from above, along the key's upper edge.
                    GraphicsState inside = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    using (var shine = new SolidBrush(Color.FromArgb(Light ? 255 : 46, Color.White)))
                    {
                        g.FillRectangle(shine, 0, 0, Width, Math.Max(1f, Theme.S(1.2f)) + inset / 2f);
                    }
                    g.Restore(inside);
                }
            }
            Theme.StrokeRound(g, edge, body, radius, inset);
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Light ? Theme.Blue : FocusRing, body, radius, Theme.S(2f));
            }

            // The lamp and the word, together in the middle; a pressed key sits lower.
            int drop = pressed ? Math.Max(1, Theme.S(1)) : 0;
            if (arrow != 0)
            {
                // A triangle, a little wider than it is high.
                float half = Math.Min(Width * 0.24f, Height * 0.30f);
                float tall = half * 1.25f;
                float cx = Width / 2f, cy = Height / 2f + drop;
                float tip = cy - arrow * tall / 2f, foot = cy + arrow * tall / 2f;
                using (var fill = new SolidBrush(ink))
                {
                    g.FillPolygon(fill, new[] { new PointF(cx, tip), new PointF(cx - half, foot), new PointF(cx + half, foot) });
                }
                return;
            }
            if (speaker)
            {
                PaintSpeaker(g, ink, drop);
                return;
            }
            if (picture != KeyPicture.None)
            {
                PaintPicture(g, ink, drop);
                return;
            }
            if (hasLamp && lampAbove)
            {
                // The lamp, a gap, and the word under it, together in the middle.
                float bulb = Theme.S(3.5f);
                int line = Theme.Measure(Text, Font).Height;
                float gap = Theme.S(7f);
                float block = bulb * 2f + gap + line;
                float upper = (Height - block) / 2f + drop;
                PaintLamp(g, Width / 2f, upper + bulb, bulb);
                Theme.DrawCentre(g, Text, Font, new Rectangle(0, (int)Math.Round(upper + bulb * 2f + gap), Width, line), ink);
                return;
            }
            if (!hasLamp && !string.IsNullOrEmpty(Under))
            {
                int line = Theme.Measure(Text, Font).Height;
                int top2 = (Height - line * 2) / 2 + drop;
                Theme.DrawCentre(g, Text, Font, new Rectangle(0, top2, Width, line), ink);
                Theme.DrawCentre(g, Under, Font, new Rectangle(0, top2 + line, Width, line), ink);
                return;
            }
            if (!hasLamp)
            {
                // The word alone: Windows centres it, by the measure it draws
                // with. Placed by Theme.Measure it stood to the left on the
                // user's PC (SQL, 16 December 2026).
                Theme.DrawCentre(g, Text, Font, new Rectangle(0, drop, Width, Height), ink);
                return;
            }
            int words = Theme.Measure(Text, Font).Width;
            float lamp = hasLamp ? Theme.S(3f) : 0f;
            int lampRoom = hasLamp ? (int)Math.Ceiling(lamp * 2f) + Theme.S(6) : 0;
            int x = Math.Max(Theme.S(3), (Width - words - lampRoom) / 2);
            if (hasLamp)
            {
                PaintLamp(g, x + lamp, Height / 2f + drop, lamp);
                x += lampRoom;
            }
            Theme.Draw(g, Text, Font, new Rectangle(x, drop, Math.Max(1, Width - x - Theme.S(2)), Height), ink);
        }

        // The light key's colours, as the page's keys have them (FlatButton);
        // REC, while recording is on, red all over as on the dark key.
        private void LightColours(bool pressed, out Color top, out Color bottom, out Color edge, out Color ink)
        {
            if (lit && redLamp && ready)
            {
                top = pressed ? Color.FromArgb(0xA8, 0x24, 0x2B) : hover ? Color.FromArgb(0xE0, 0x48, 0x4D) : Theme.Red;
                bottom = pressed ? Color.FromArgb(0xC0, 0x2E, 0x34) : hover ? Color.FromArgb(0xB8, 0x2C, 0x32) : Color.FromArgb(0xAE, 0x26, 0x2C);
                edge = Theme.RedInk;
                ink = Color.White;
            }
            else if (!ready)
            {
                top = bottom = Theme.GreySoft;
                edge = Theme.Line;
                ink = Theme.Disabled;
            }
            else if (pressed)
            {
                top = Theme.KeyDown;
                bottom = Theme.KeyBottom;
                edge = Theme.TextSoft;
                ink = Theme.Text;
            }
            else
            {
                top = Theme.KeyTop;
                bottom = hover ? Theme.KeyBottomHover : Theme.KeyBottom;
                edge = hover ? Theme.TextSoft : Theme.LineStrong;
                ink = Theme.Text;
            }
        }

        private void PaintLamp(Graphics g, float cx, float cy, float lamp)
        {
            if (Light && !lit)
            {
                // A dark lens set in the light key, not as black as on the band.
                Theme.FillCircle(g, Theme.TextMuted, cx, cy, lamp + Theme.S(1f));
                Theme.FillCircle(g, redLamp ? Color.FromArgb(0x8A, 0x4A, 0x4F) : Color.FromArgb(0x5E, 0x6E, 0x4A), cx, cy, lamp);
                return;
            }
            // On the red face of a lit REC key, the lamp burns nearly white.
            // And on the green face of a key that is on, nearly white as well.
            Color light = !redLamp ? (litFace ? Color.FromArgb(0xF8, 0xFF, 0xE0) : Glow) : lit ? Color.FromArgb(0xFF, 0xD8, 0xDA) : RadioDisplay.RedOn;
            if (lit)
            {
                Theme.FillCircle(g, Color.FromArgb(46, light), cx, cy, lamp + Theme.S(3f));
                Theme.FillCircle(g, Color.FromArgb(80, light), cx, cy, lamp + Theme.S(1.5f));
            }
            Theme.FillCircle(g, RadioDisplay.Rim, cx, cy, lamp + Theme.S(1f));
            Theme.FillCircle(g, lit ? light : (redLamp ? RadioDisplay.RedOff : Color.FromArgb(0x24, 0x33, 0x25)), cx, cy, lamp);
            if (lit)
            {
                Theme.FillCircle(g, Color.FromArgb(230, Color.White), cx - lamp * 0.2f, cy - lamp * 0.25f, lamp * 0.38f);
            }
        }

        // A player's key: a triangle to play, two bars to pause, a triangle
        // to a bar for the recording before or after.
        private void PaintPicture(Graphics g, Color ink, int drop)
        {
            float side = Math.Max(Theme.S(8f), Math.Min(Math.Min(Width * 0.5f, Height * 0.46f), Theme.S(18f)));
            float cx = Width / 2f, cy = Height / 2f + drop;
            float half = side / 2f;
            using (var fill = new SolidBrush(ink))
            {
                switch (picture)
                {
                    case KeyPicture.Play:
                        g.FillPolygon(fill, new[] { new PointF(cx - half * 0.70f, cy - half), new PointF(cx + half * 0.90f, cy), new PointF(cx - half * 0.70f, cy + half) });
                        break;
                    case KeyPicture.Pause:
                        g.FillRectangle(fill, cx - half * 0.78f, cy - half, half * 0.56f, side);
                        g.FillRectangle(fill, cx + half * 0.22f, cy - half, half * 0.56f, side);
                        break;
                    case KeyPicture.Back:
                        g.FillRectangle(fill, cx - half * 0.95f, cy - half * 0.85f, half * 0.30f, half * 1.70f);
                        g.FillPolygon(fill, new[] { new PointF(cx + half * 0.95f, cy - half * 0.85f), new PointF(cx - half * 0.55f, cy), new PointF(cx + half * 0.95f, cy + half * 0.85f) });
                        break;
                    case KeyPicture.Forward:
                        g.FillRectangle(fill, cx + half * 0.65f, cy - half * 0.85f, half * 0.30f, half * 1.70f);
                        g.FillPolygon(fill, new[] { new PointF(cx - half * 0.95f, cy - half * 0.85f), new PointF(cx + half * 0.55f, cy), new PointF(cx - half * 0.95f, cy + half * 0.85f) });
                        break;
                }
            }
        }

        // The Listen key: a loudspeaker seen from the side, with the two
        // waves it sends out. The waves are lit while sound arrives, faint
        // while none does, and give way to a cross when this PC cannot play it.
        private void PaintSpeaker(Graphics g, Color ink, int drop)
        {
            // Drawn in a square of 20 units, as large as the key allows, in
            // its middle.
            float side = Math.Max(Theme.S(8f), Math.Min(Math.Min(Width - Theme.S(8f), Height - Theme.S(3f)), Theme.S(20f)));
            float u = side / 20f;
            float left = (Width - side) / 2f;
            float top = (Height - side) / 2f + drop;
            Func<float, float, PointF> at = (x, y) => new PointF(left + x * u, top + y * u);
            using (var fill = new SolidBrush(ink))
            {
                g.FillPolygon(fill, new[] { at(1f, 7.5f), at(4.5f, 7.5f), at(9.5f, 3.5f), at(9.5f, 16.5f), at(4.5f, 12.5f), at(1f, 12.5f) });
            }
            if (trouble)
            {
                using (var pen = new Pen(litFace ? Color.FromArgb(0x9A, 0x12, 0x1A) : Theme.Amber, Math.Max(1.4f, 1.8f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, at(12.5f, 7.5f), at(17.5f, 12.5f));
                    g.DrawLine(pen, at(17.5f, 7.5f), at(12.5f, 12.5f));
                }
                return;
            }
            Color waves = litFace ? (sounding ? ink : Color.FromArgb(70, ink)) : sounding ? Glow : Color.FromArgb(lit ? 70 : 150, ink);
            using (var pen = new Pen(waves, Math.Max(1.2f, 1.6f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                PointF c = at(9.5f, 10f);
                float near = 3.6f * u, far = 7f * u;
                g.DrawArc(pen, c.X - near, c.Y - near, near * 2f, near * 2f, -42, 84);
                g.DrawArc(pen, c.X - far, c.Y - far, far * 2f, far * 2f, -42, 84);
            }
        }
    }
}
