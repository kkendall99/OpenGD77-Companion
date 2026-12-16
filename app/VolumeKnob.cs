// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The volume knob on the radio's panel in the band (RadioDisplay.cs), over
// the Listen key: the volume of the radio's sound on this PC, 0 (Off) to 10,
// the same setting as the fader on the Settings page. The radio's own volume
// knob is not this one: it is a part on the radio's board that the firmware
// can neither read nor turn.
//
// Drawn as a radio's knob seen from the front: a dark knob with ridges round
// its edge, which turn with it, a line on its face that points at the volume,
// and round it a ring of eleven dots, Off and the ten steps. The dots up to
// the volume are lit in the display's light while the sound is played (the
// Listen key is on), and only faintly while it is not, so that the volume can
// be read either way. They are the lamp that the Listen key had before.
//
// It is turned by dragging (up or to the right is louder: core/KnobTurn.cs),
// by the mouse wheel over it, and by the arrow keys when Tab has brought the
// keyboard to it. A click alone does nothing. While it is being turned, and a
// moment after, the display shows the volume where the signal meter is (the
// band does that: Touched). After a turn with the mouse it says so
// (PointerPressed), and the window hands the keyboard back to what had it, as
// for the panel's keys.
//
// The squelch knob beside it, over the SQL key, is the same knob with another
// range: twenty steps of 5%, a dot for every second one (Steps, DotEvery), and
// its dots lit while the squelch is on.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class VolumeKnob : Control
    {
        // The panel's colours (RadioDisplay.cs, RadioKey.cs).
        private static readonly Color PlateTop = RadioDisplay.PlateTop;
        private static readonly Color PlateBottom = RadioDisplay.PlateBottom;
        private static readonly Color Glow = RadioDisplay.Glow;
        private static readonly Color FocusRing = Color.FromArgb(0x7A, 0xA7, 0xFF);
        private static readonly Color Rim = RadioDisplay.Rim;

        // The knob: lit from above, as the keys are.
        private static readonly Color SkirtTop = Color.FromArgb(0x86, 0x8D, 0x94);
        private static readonly Color SkirtBottom = Color.FromArgb(0x26, 0x29, 0x2D);
        private static readonly Color FaceTop = Color.FromArgb(0x5A, 0x61, 0x68);
        private static readonly Color FaceBottom = Color.FromArgb(0x3A, 0x3F, 0x44);
        private static readonly Color PointerOff = Color.FromArgb(0xE1, 0xE5, 0xEA);
        private static readonly Color PointerDim = Color.FromArgb(0x99, 0xA1, 0xAA);

        // A dot that is not lit: the dark lens of the keys' lamps.
        private static readonly Color DotDark = Color.FromArgb(0x24, 0x33, 0x25);

        private readonly KnobTurn turn;
        private bool lit;          // the sound is being played: the dots are lit
        private bool ready = true; // the radio can send its sound: drawn bright
        private bool hover;
        private bool pressed;      // the left button went down on it and has not come up
        private Rectangle plate;

        // Drawn for a light panel, the Audio page's deck: a brushed light
        // knob, the volume's dots in dark grey, lit in the display's strong
        // green while the sound plays. Off, the band's dark knob.
        public bool Light { get; set; }

        // Turned by the person at the PC: the new volume.
        public event Action<int> Turned;

        // Handled in any way (grabbed, dragged, let go, the wheel, a key), at
        // an end or not: the band shows the volume on the display.
        public event Action Touched;

        // Let go after a turn with the mouse: the keyboard is not wanted here.
        public event Action PointerPressed;

        // A dot of the ring for every so many steps: 1 for the volume's
        // eleven, 2 for the squelch's twenty-one positions.
        public int DotEvery { get; set; } = 1;

        // Pixels of drag for one step, at 100%.
        public int PitchAt100 { get; set; } = 7;

        // What a value is called, for a screen reader; null for "Off" and
        // "3 of 10".
        public Func<int, string> ValueWords { get; set; }

        public VolumeKnob() : this(SoundShaper.VolumeMax)
        {
        }

        // A knob that goes from 0 to most.
        public VolumeKnob(int most)
        {
            turn = new KnobTurn(0, most);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Cursor = Cursors.SizeNS;
            AccessibleRole = AccessibleRole.Slider;
            AccessibleName = "Volume";
            Visible = false;
        }

        public int Value { get { return turn.Value; } }

        // The mouse's button is down on it.
        public bool Held { get { return turn.Held; } }

        // A volume set somewhere else (the Settings page): shown, nobody told.
        // Not while it is held: the hand on it decides.
        public void Follow(int volume)
        {
            int before = turn.Value;
            turn.Follow(volume);
            if (turn.Value != before)
            {
                Invalidate();
            }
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

        // False with firmware that cannot send the radio's sound: drawn dim.
        // It still turns: the volume is this PC's, and is kept for later.
        public bool Ready
        {
            get { return ready; }
            set
            {
                if (ready != value)
                {
                    ready = value;
                    Invalidate();
                }
            }
        }

        // The panel the knob is set in, in the band's coordinates (as for
        // RadioKey): drawn under it, so that its corners show the panel.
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

        // Pixels of drag for one step: a full turn, Off to 10, is 70 pixels at
        // 100%, which an unsteady hand can still stop on a step of, and which
        // fits between the knob and the top of the screen when the window is
        // maximised (the band is at the top, and the pointer stops at the
        // screen's edge).
        private int Pitch { get { return Math.Max(3, Theme.S(PitchAt100)); } }

        // Turned by whole steps: the keys and the wheel come through here, and
        // so does the preview.
        public void Step(int by)
        {
            Changed(turn.Step(by));
        }

        private void Changed(bool turned)
        {
            if (turned)
            {
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                Turned?.Invoke(turn.Value);
            }
            Touched?.Invoke();
        }

        // ------------------------------------------------------------------
        // The mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            pressed = true;
            turn.Grab(e.X, e.Y);
            Capture = true; // the drag goes on when the pointer leaves the knob
            Invalidate();
            Touched?.Invoke();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!turn.Held)
            {
                return;
            }
            if ((e.Button & MouseButtons.Left) == 0)
            {
                LetGo(); // the button came up somewhere this was not told of
                return;
            }
            Changed(turn.Drag(e.X, e.Y, Pitch));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            bool wasPressed = pressed;
            LetGo();
            if (wasPressed)
            {
                PointerPressed?.Invoke();
            }
        }

        // The other buttons are passed over while the knob is held: Windows
        // lets the mouse go when any button comes up, which would end the
        // drag with the left one still down.
        protected override void WndProc(ref Message m)
        {
            const int RightDown = 0x0204, MiddleDoubleClick = 0x0209, SideDown = 0x020B, SideDoubleClick = 0x020D;
            if (turn.Held && ((m.Msg >= RightDown && m.Msg <= MiddleDoubleClick) || (m.Msg >= SideDown && m.Msg <= SideDoubleClick)))
            {
                m.Result = (m.Msg >= SideDown) ? (IntPtr)1 : IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // The panel went away (the radio was lost) with the knob held.
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && turn.Held)
            {
                LetGo();
                Capture = false;
            }
        }

        // Another window took the mouse with the button down on the knob.
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                LetGo();
            }
        }

        private void LetGo()
        {
            pressed = false;
            if (!turn.Held)
            {
                return;
            }
            turn.LetGo();
            Invalidate();
            Touched?.Invoke();
        }

        // The wheel over the knob (Windows 10 and 11 send it to what is under
        // the pointer). Taken here, so that nothing under the knob scrolls.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Changed(turn.Wheel(e.Delta));
            var handled = e as HandledMouseEventArgs;
            if (handled != null)
            {
                handled.Handled = true;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        // ------------------------------------------------------------------
        // The keyboard

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if ((keyData & (Keys.Control | Keys.Alt)) == Keys.None && (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down))
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control || e.Alt)
            {
                return;
            }
            int by;
            switch (e.KeyCode)
            {
                case Keys.Up:
                case Keys.Right:
                    by = 1;
                    break;
                case Keys.Down:
                case Keys.Left:
                    by = -1;
                    break;
                case Keys.PageUp:
                    by = 3;
                    break;
                case Keys.PageDown:
                    by = -3;
                    break;
                case Keys.End:
                    by = turn.Most;
                    break;
                case Keys.Home:
                    by = -turn.Most;
                    break;
                default:
                    return;
            }
            e.Handled = true;
            Step(by);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new KnobAccessible(this);
        }

        private sealed class KnobAccessible : ControlAccessibleObject
        {
            private readonly VolumeKnob knob;

            public KnobAccessible(VolumeKnob knob) : base(knob)
            {
                this.knob = knob;
            }

            public override string Value
            {
                get { return (knob.ValueWords != null) ? knob.ValueWords(knob.Value) : (knob.Value <= 0) ? "Off" : knob.Value + " of " + knob.turn.Most; }
                set { }
            }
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

            // The panel under the knob.
            if (Light)
            {
                g.Clear(Theme.Surface);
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
            float side = Math.Min(Width, Height);
            float cx = Width / 2f, cy = Height / 2f;
            float dot = Math.Max(1.2f, side * 0.036f);
            float halo = Theme.S(1.3f);
            float ring = side / 2f - dot * 1.2f - halo - Math.Max(0.5f, Theme.S(0.4f));
            float knob = ring - dot * 1.2f - Theme.S(2.8f);
            if (knob < Theme.S(5f))
            {
                return;
            }
            int value = turn.Value;
            float angle = KnobTurn.Angle(value, turn.Least, turn.Most);
            bool live = hover || turn.Held;

            PaintDots(g, cx, cy, ring, dot, halo, value);
            PaintKnob(g, cx, cy, knob, angle, live);

            if (Focused && ShowFocusCues)
            {
                float r = knob + Theme.S(1.5f);
                using (var pen = new Pen(Light ? Theme.Blue : FocusRing, Math.Max(1f, Theme.S(1.5f))))
                {
                    g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                }
            }
        }

        // The ring: Off, a small dark dot at the lower left, then the ten
        // steps round to the lower right, each a little larger than the one
        // before, as the sound grows.
        private void PaintDots(Graphics g, float cx, float cy, float ring, float dot, float halo, int value)
        {
            int most = turn.Most;
            Color faint = Light ? (ready ? Theme.TextSoft : Theme.Disabled) : Theme.Mix(DotDark, Glow, ready ? 0.50f : 0.30f);
            Color unset = Light ? Theme.Slot : DotDark;
            Color glow = Light ? Theme.LitStrong : Glow;
            Color dotRim = Light ? Theme.Line : Rim;
            float rim = Math.Max(0.6f, Theme.S(0.7f));
            for (int i = 0; i <= most; i += Math.Max(1, DotEvery))
            {
                double a = KnobTurn.Angle(i, turn.Least, most) * Math.PI / 180.0;
                float x = cx + ring * (float)Math.Sin(a);
                float y = cy - ring * (float)Math.Cos(a);
                float r = (i == 0) ? dot * 0.7f : dot * (0.8f + 0.4f * i / most);
                bool set = i > 0 && i <= value;
                bool on = set && lit && ready;
                if (on)
                {
                    Theme.FillCircle(g, Color.FromArgb(Light ? 110 : 64, Glow), x, y, r + halo);
                }
                Theme.FillCircle(g, dotRim, x, y, r + rim);
                Theme.FillCircle(g, on ? glow : set ? faint : unset, x, y, r);
                if (on && r >= 1.6f && !Light)
                {
                    Theme.FillCircle(g, Color.FromArgb(200, Color.White), x - r * 0.2f, y - r * 0.25f, r * 0.35f);
                }
            }
        }

        // The knob: its shadow on the panel, the skirt with its ridges, the
        // face, and the line that points at the volume.
        private void PaintKnob(Graphics g, float cx, float cy, float knob, float angle, bool live)
        {
            Color skirtTop = Light ? Color.FromArgb(0xFA, 0xFB, 0xFC) : SkirtTop;
            Color skirtBottom = Light ? Color.FromArgb(0x9A, 0xA3, 0xAE) : SkirtBottom;
            Color faceTop = Light ? Color.FromArgb(0xE9, 0xEC, 0xEF) : FaceTop;
            Color faceBottom = Light ? Color.FromArgb(0xC4, 0xCA, 0xD2) : FaceBottom;
            Theme.FillCircle(g, Color.FromArgb(Light ? 55 : 150, 0, 0, 0), cx, cy + Theme.S(1.6f), knob + Theme.S(0.8f));
            Theme.FillCircle(g, Light ? Theme.LineStrong : Rim, cx, cy, knob + Math.Max(1f, Theme.S(0.9f)));

            Color top = live ? Theme.Mix(skirtTop, Color.White, 0.12f) : skirtTop;
            var box = new RectangleF(cx - knob, cy - knob, knob * 2f, knob * 2f);
            using (var skirt = new LinearGradientBrush(RectangleF.Inflate(box, 0f, 1f), top, skirtBottom, 90f))
            {
                g.FillEllipse(skirt, box);
            }

            // Light along the upper edge, where the knob catches it.
            using (var shine = new Pen(Color.FromArgb(live ? 120 : 90, 255, 255, 255), Math.Max(1f, Theme.S(1f))))
            {
                RectangleF edge = RectangleF.Inflate(box, -Theme.S(0.5f), -Theme.S(0.5f));
                g.DrawArc(shine, edge, 215f, 110f);
            }

            // The ridges round the edge, about four pixels apart, turning
            // with the knob.
            float face = knob - Theme.S(3.4f);
            int ridges = Math.Max(16, Math.Min(36, (int)Math.Round(2.0 * Math.PI * knob / Theme.S(4f))));
            float inner = face + Theme.S(0.6f), outer = knob - Theme.S(0.5f);
            using (var dark = new Pen(Color.FromArgb(Light ? 55 : 130, 0, 0, 0), Math.Max(1f, Theme.S(1.1f))))
            using (var light = new Pen(Color.FromArgb(Light ? 150 : 34, 255, 255, 255), Math.Max(0.8f, Theme.S(0.8f))))
            {
                for (int i = 0; i < ridges; i++)
                {
                    double a = (angle + 360.0 * i / ridges) * Math.PI / 180.0;
                    double b = (angle + 360.0 * (i + 0.5) / ridges) * Math.PI / 180.0;
                    g.DrawLine(dark, Polar(cx, cy, inner, a), Polar(cx, cy, outer, a));
                    g.DrawLine(light, Polar(cx, cy, inner, b), Polar(cx, cy, outer, b));
                }
            }

            // The face: flat, a little darker than the lit top of the skirt,
            // with a dark line round it and a glint along its upper left.
            var faceBox = new RectangleF(cx - face, cy - face, face * 2f, face * 2f);
            using (var fill = new LinearGradientBrush(RectangleF.Inflate(faceBox, 0f, 1f), live ? Theme.Mix(faceTop, Color.White, 0.08f) : faceTop, faceBottom, 90f))
            {
                g.FillEllipse(fill, faceBox);
            }
            using (var edge = new Pen(Color.FromArgb(Light ? 70 : 150, 0, 0, 0), Math.Max(1f, Theme.S(0.9f))))
            {
                g.DrawEllipse(edge, faceBox);
            }
            using (var glint = new Pen(Color.FromArgb(Light ? 200 : 70, 255, 255, 255), Math.Max(1f, Theme.S(1f))))
            {
                RectangleF arc = RectangleF.Inflate(faceBox, -Theme.S(1f), -Theme.S(1f));
                g.DrawArc(glint, arc, 195f, 100f);
            }

            // The pointer: from near the middle out across the edge of the
            // face, in the display's light while the sound is played.
            double p = angle * Math.PI / 180.0;
            PointF from = Polar(cx, cy, face * 0.30f, p), to = Polar(cx, cy, knob - Theme.S(1.4f), p);
            float width = Math.Max(1.6f, Theme.S(2.2f));
            bool on = lit && ready;
            if (on)
            {
                using (var glow = new Pen(Color.FromArgb(70, Glow), width + Theme.S(2.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(glow, from, to);
                }
            }
            Color ink = Light ? (on ? Theme.LitStrong : ready ? Theme.Text : Theme.Disabled) : on ? Glow : ready ? PointerOff : PointerDim;
            using (var pen = new Pen(ink, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, from, to);
            }
        }

        // A point at distance r from (cx, cy), at angle a (radians) clockwise
        // from straight up.
        private static PointF Polar(float cx, float cy, float r, double a)
        {
            return new PointF(cx + r * (float)Math.Sin(a), cy - r * (float)Math.Cos(a));
        }
    }
}
