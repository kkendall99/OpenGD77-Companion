// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The small parts the pages are built from, each drawn here in the window's
// own look (Theme.cs) instead of Windows' standard grey: a key to press, a box
// to type in, a slide switch, a bank of keys of which one is in, a fader, a
// choice from a list, a panel to put things on with the strip that names it,
// and the scroll bar the lists use. They keep what the standard ones give for
// free: the keyboard (Tab, Space, Enter, the arrows), a mark around the one
// the keyboard is on, and a name for screen readers.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    internal enum ButtonKind
    {
        Primary,    // the one thing this page is for: a dark key
        Secondary,  // a light key
        Quiet,      // words only, until the pointer is on it
    }

    // A button, drawn as a key: a face lit from above inside an edge, that
    // goes in when pressed. Height and width are the caller's; WidthFor() says
    // how wide its words need it.
    internal sealed class FlatButton : Button
    {
        private bool hover;
        private bool down;

        public ButtonKind Kind { get; set; } = ButtonKind.Secondary;
        public Glyph Icon { get; set; }
        public bool Chevron { get; set; }   // a small arrow at the right: it opens a list
        public bool Spread { get; set; }    // the words at the left, the arrow at the right edge: a choice
        public bool Compact { get; set; }   // a small key, for a strip over a list: less room around, a smaller picture
        public bool Lit { get; set; }       // a light key that is on: drawn dark with its lamp lit, as a chosen Segmented key

        private int LampRoom { get { return (Lit && Kind == ButtonKind.Secondary) ? Theme.S(10) : 0; } }

        private int PadX { get { return Compact ? Theme.S(8) : Theme.S(18); } }
        private int IconSide { get { return Compact ? Theme.S(14) : Theme.S(18); } }

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = Theme.SmallBold;
            Height = Theme.S(40);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
        }

        public int WidthFor()
        {
            int w = Theme.Measure(Text, Font).Width + PadX * 2 + LampRoom;
            if (Icon != Glyph.None)
            {
                w += IconSide + Theme.S(Compact ? 6 : 8);
            }
            if (Chevron)
            {
                w += Theme.S(14) + Theme.S(8);
            }
            return w;
        }

        public void FitWidth()
        {
            Width = WidthFor();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { hover = false; down = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Page);
            Theme.Smooth(g);
            var r = new RectangleF(0, 0, Width, Height);
            bool pressed = down && Enabled;

            Color ink;
            if (!Enabled)
            {
                ink = Theme.Disabled;
                if (Kind != ButtonKind.Quiet)
                {
                    Theme.Key(g, r, Theme.GreySoft, Theme.GreySoft, Theme.Line, 0);
                }
            }
            else if (Kind == ButtonKind.Primary)
            {
                ink = Theme.OnInk;
                if (pressed)
                {
                    Theme.Key(g, r, Theme.OnKeyTop, Theme.MainKeyBottom, Theme.MainKeyEdge, 0);
                }
                else
                {
                    Theme.Key(g, r, hover ? Theme.MainKeyTopHover : Theme.MainKeyTop, hover ? Theme.MainKeyBottomHover : Theme.MainKeyBottom, Theme.MainKeyEdge, 60);
                }
            }
            else if (Kind == ButtonKind.Secondary && Lit)
            {
                ink = Theme.OnInk;
                Theme.Key(g, r, pressed ? Theme.OnKeyEdge : Theme.OnKeyTop, Theme.OnKeyBottom, Theme.OnKeyEdge, 0);
            }
            else if (Kind == ButtonKind.Secondary)
            {
                ink = Theme.Text;
                if (pressed)
                {
                    Theme.Key(g, r, Theme.KeyDown, Theme.KeyBottom, Theme.TextSoft, 0);
                }
                else
                {
                    Theme.Key(g, r, Theme.KeyTop, hover ? Theme.KeyBottomHover : Theme.KeyBottom, hover ? Theme.TextSoft : Theme.LineStrong, 255);
                }
            }
            else
            {
                ink = Theme.BlueInk;
                if (pressed || hover)
                {
                    Theme.FillRound(g, pressed ? Theme.KeyDown : Theme.Hover, r, Theme.Corner);
                    Theme.StrokeRound(g, Theme.Line, r, Theme.Corner, Theme.EdgeWidth);
                }
            }
            if (Focused && ShowFocusCues)
            {
                float ring = Theme.S(2f);
                Theme.StrokeRound(g, Theme.Blue, r, Theme.Corner, ring);
                if (Kind == ButtonKind.Primary && Enabled)
                {
                    // Blue on a dark blue key hardly shows: a light line inside it does.
                    Theme.StrokeRound(g, Theme.OnInk, new RectangleF(r.X + ring, r.Y + ring, r.Width - ring * 2f, r.Height - ring * 2f), 0f, Theme.EdgeWidth);
                }
            }

            // A key that is down sits a little lower.
            int drop = pressed ? Math.Max(1, Theme.S(1)) : 0;

            // The picture, the words, the arrow: together, in the middle.
            Size text = Theme.Measure(Text, Font);
            int icon = (Icon != Glyph.None) ? IconSide : 0;
            int chevron = Chevron ? Theme.S(Compact ? 12 : 14) : 0;
            int gap = Theme.S(Compact ? 6 : 8);
            int lamp = Enabled ? LampRoom : 0;
            int total = lamp + text.Width + ((icon > 0) ? icon + gap : 0) + ((chevron > 0) ? chevron + gap : 0);
            int edge = Theme.S(Compact ? 10 : 12);
            int room = Width - (Spread ? edge * 2 + Theme.S(8) : Compact ? PadX * 2 : Theme.S(10) * 2);
            int textWidth = text.Width - Math.Max(0, total - room);
            total = Math.Min(total, room);
            int x = Spread ? edge : (Width - total) / 2;
            if (lamp > 0)
            {
                Theme.Lamp(g, x + Theme.S(3f), Height / 2f + drop, Theme.S(3f), true);
                x += lamp;
            }
            if (icon > 0)
            {
                Icons.Draw(g, Icon, new RectangleF(x, (Height - icon) / 2f + drop, icon, icon), ink, 2f);
                x += icon + gap;
            }
            Theme.Draw(g, Text, Font, new Rectangle(x, drop, Math.Max(0, textWidth), Height - Theme.S(1)), ink);
            x = Spread ? Width - edge - chevron : x + textWidth + gap;
            if (chevron > 0)
            {
                Icons.Draw(g, Glyph.ChevronDown, new RectangleF(x, (Height - chevron) / 2f + drop, chevron, chevron), Enabled ? Theme.TextSoft : Theme.Disabled, 2.4f);
            }
        }
    }

    // A box to type one line in: Windows' own text box (so the keyboard, the
    // clipboard and other languages' ways of typing all work as ever), inside
    // a frame drawn here: white, set into the panel with a hard edge, which
    // turns blue while it is being typed in.
    internal sealed class InputBox : Control
    {
        public TextBox Box { get; }

        private Glyph icon;

        public Glyph Icon
        {
            get { return icon; }
            set
            {
                icon = value;
                Place();
                Invalidate();
            }
        }

        public InputBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Height = Theme.S(40);
            Cursor = Cursors.IBeam;
            Box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = Theme.Body,
                BackColor = Theme.Well,
                ForeColor = Theme.Text,
            };
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            // Enter and Escape in a one-line box make Windows' error sound
            // unless something takes them. Enter is the page's to act on (it
            // adds its own handler); Escape empties a search box.
            Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    if (EscapeClears)
                    {
                        Box.Clear();
                    }
                }
            };
            Controls.Add(Box);
            Place();
        }

        // Escape empties the box: for the search boxes.
        public bool EscapeClears { get; set; }

        // Grey words shown while the box is empty: what to type in it.
        public string Cue
        {
            set
            {
                string text = value;
                Box.HandleCreated += (s, e) => NativeMethods.SetCue(Box, text);
                if (Box.IsHandleCreated)
                {
                    NativeMethods.SetCue(Box, text);
                }
            }
        }

        public override string Text
        {
            get { return Box.Text; }
            set { Box.Text = value; }
        }

        private void Place()
        {
            if (Box == null)
            {
                return; // a size given before the box is made
            }
            int left = Theme.S(12) + ((Icon != Glyph.None) ? Theme.S(18) + Theme.S(8) : 0);
            int height = Box.PreferredHeight;
            Box.SetBounds(left, Math.Max(1, (Height - height) / 2), Math.Max(10, Width - left - Theme.S(12)), height);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Place();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Box.Focus();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Box.BackColor = Enabled ? Theme.Well : Theme.GreySoft;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Page);
            Theme.Smooth(g);
            var r = new RectangleF(0, 0, Width, Height);
            float radius = Theme.Corner;
            Theme.FillRound(g, Enabled ? Theme.Well : Theme.GreySoft, r, radius);
            if (Box.Focused)
            {
                Theme.StrokeRound(g, Theme.Blue, r, radius, Theme.S(2f));
            }
            else
            {
                // Set in: a shadow under its upper edge.
                int edge = Theme.EdgeWidth;
                Theme.Hairline(g, Theme.Mix(Enabled ? Theme.Well : Theme.GreySoft, Theme.LineStrong, 0.28f), edge, edge, Width - edge);
                Theme.StrokeRound(g, Enabled ? Theme.LineStrong : Theme.Line, r, radius, edge);
            }
            if (Icon != Glyph.None)
            {
                int side = Theme.S(18);
                Icons.Draw(g, Icon, new RectangleF(Theme.S(12), (Height - side) / 2f, side, side), Theme.TextMuted, 2f);
            }
        }
    }

    // A slide switch with its words beside it. On: the slide at the right, and
    // ON lit in the display's light where it was. Off: the slide at the left,
    // and OFF.
    // A choice that is on or off, small, for a strip over a list: a tick box
    // drawn as the lists' are (DataList.DrawTickBox), and its words. A click
    // anywhere on it, or Space, ticks it or not.
    internal sealed class TickLabel : Control
    {
        private bool on;
        private bool hover;

        public event EventHandler CheckedChanged;

        public TickLabel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Font = Theme.Small;
            Height = Theme.S(28);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on != value)
                {
                    on = value;
                    Invalidate();
                }
            }
        }

        private static int BoxRoom { get { return Theme.S(22); } }

        // A small picture before the words (what a kind of station looks like on the map); None for none.
        public Glyph Icon { get; set; }

        // Drawn as a radio button, a ring with a dot when on, in place of the tick box.
        public bool Round { get; set; }

        private int IconRoom { get { return (Icon != Glyph.None) ? Theme.S(16 + 5) : 0; } }

        public void FitWidth()
        {
            Width = BoxRoom + Theme.S(6) + IconRoom + Theme.Measure(Text, Font).Width + Theme.S(2);
        }

        private void Flip()
        {
            on = !on;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Flip();
            }
            base.OnMouseClick(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                Flip();
                e.Handled = true;
            }
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Page);
            var box = new Rectangle(0, 0, BoxRoom, Height);
            if (Round)
            {
                DrawRadio(g, box);
            }
            else
            {
                DataList.DrawTickBox(g, box, on ? CheckState.Checked : CheckState.Unchecked, hover, Enabled);
            }
            if (Focused && ShowFocusCues)
            {
                int side = Theme.S(18), w = Theme.S(2);
                var ring = new Rectangle((BoxRoom - side) / 2 - w, (Height - side) / 2 - w, side + w * 2, side + w * 2);
                SmoothingMode before = g.SmoothingMode;
                Theme.Smooth(g);
                Theme.StrokeRound(g, Theme.Blue, ring, Round ? side / 2f + w : Theme.S(3f) + w, w);
                g.SmoothingMode = before;
            }
            int x = BoxRoom + Theme.S(6);
            if (Icon != Glyph.None)
            {
                int side = Theme.S(16);
                Icons.Draw(g, Icon, new RectangleF(x, (Height - side) / 2f, side, side), Enabled ? Theme.TextSoft : Theme.Disabled, 2f);
                x += IconRoom;
            }
            Theme.Draw(g, Text, Font, new Rectangle(x, 0, Math.Max(0, Width - x), Height), Enabled ? Theme.Text : Theme.Disabled);
        }

        // The tick box's colours, round: a ring, and a dark dot in a lit face when on.
        private void DrawRadio(Graphics g, Rectangle where)
        {
            int side = Theme.S(18);
            var ring = new Rectangle(where.X + (where.Width - side) / 2, where.Y + (where.Height - side) / 2, side, side);
            Color face = !Enabled ? Theme.Surface : (on ? Theme.Lit : Color.White);
            Color edge = !Enabled ? Theme.Disabled : (on ? Theme.LitStrong : (hover ? Theme.Text : Theme.LineStrong));
            SmoothingMode before = g.SmoothingMode;
            Theme.Smooth(g);
            Theme.FillRound(g, edge, ring, side / 2f);
            int w = Theme.EdgeWidth * ((hover && Enabled) ? 2 : 1);
            Theme.FillRound(g, face, new Rectangle(ring.X + w, ring.Y + w, side - w * 2, side - w * 2), side / 2f - w);
            if (on)
            {
                int dot = Theme.S(8);
                Theme.FillRound(g, Enabled ? Theme.LitDark : Theme.Disabled, new Rectangle(ring.X + (side - dot) / 2, ring.Y + (side - dot) / 2, dot, dot), dot / 2f);
            }
            g.SmoothingMode = before;
        }
    }

    internal sealed class Toggle : Control
    {
        private bool on;
        private bool hover;

        public event EventHandler CheckedChanged;

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Font = Theme.Body;
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on != value)
                {
                    on = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        private static int SwitchWidth { get { return Theme.S(58); } }

        public void FitWidth()
        {
            Width = Theme.S(2) + SwitchWidth + Theme.S(12) + Theme.Measure(Text, Font).Width + Theme.S(6);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AccessibleName = Text;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                Checked = !Checked;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Surface);
            Theme.Smooth(g);
            int w = SwitchWidth, h = Theme.S(26);
            var track = new Rectangle(Theme.S(2), (Height - h) / 2, w, h);
            int slide = Theme.S(22), inset = Theme.S(3);
            var knob = new Rectangle(on ? track.Right - inset - slide : track.X + inset, track.Y + inset, slide, h - inset * 2);
            var word = on
                ? Rectangle.FromLTRB(track.X + inset, track.Y, knob.X, track.Bottom)
                : Rectangle.FromLTRB(knob.Right, track.Y, track.Right - inset, track.Bottom);
            if (on)
            {
                Theme.Key(g, track, Theme.OnKeyTop, Theme.OnKeyBottom, Theme.OnKeyEdge, 0);
                Theme.DrawLegend(g, "On", word, Enabled ? Theme.Lit : Theme.Disabled, 0);
            }
            else
            {
                Theme.Key(g, track, Theme.Slot, Theme.Mix(Theme.Slot, Theme.Surface, 0.35f), hover ? Theme.TextSoft : Theme.LineStrong, 0);
                Theme.DrawLegend(g, "Off", word, Enabled ? Theme.TextSoft : Theme.Disabled, 0);
            }
            // The slide: a small key, with two ridges for the finger.
            Theme.Key(g, knob, Theme.KeyTop, hover ? Theme.KeyBottomHover : Theme.KeyBottom, on ? Theme.OnKeyEdge : Theme.TextSoft, 255);
            int ridge = Theme.S(3), middle = knob.X + knob.Width / 2;
            Theme.Upright(g, Theme.LineStrong, middle - ridge, knob.Y + Theme.S(5), knob.Bottom - Theme.S(5));
            Theme.Upright(g, Theme.LineStrong, middle + ridge - Theme.EdgeWidth, knob.Y + Theme.S(5), knob.Bottom - Theme.S(5));
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Theme.Blue, RectangleF.Inflate(track, Theme.S(2f), Theme.S(2f)), Theme.Corner + Theme.S(2f), Theme.S(2f));
            }
            int x = (int)(track.Right + Theme.S(12));
            Theme.Draw(g, Text, Font, new Rectangle(x, 0, Width - x, Height), Enabled ? Theme.Text : Theme.Disabled);
        }
    }

    // One of a few, side by side: a bank of keys set in a slot. The chosen
    // one is in: dark, with its lamp lit.
    internal sealed class Segmented : Control
    {
        private string[] choices = new string[0];
        private int selected;
        private int hover = -1;

        public event EventHandler SelectedIndexChanged;

        // A small one, for a strip over a list: 28 high, less room around the
        // words. Set before SetChoices, which works out the width.
        public bool Compact
        {
            get { return compact; }
            set
            {
                compact = value;
                Height = Theme.S(value ? 28 : 40);
            }
        }

        private bool compact;
        private int Inset { get { return Theme.S(compact ? 2 : 4); } }
        private int PadX { get { return Theme.S(compact ? 14 : 20); } }

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Font = Theme.SmallBold;
            Height = Theme.S(40);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.Grouping;
        }

        public void SetChoices(string[] list, int chosen)
        {
            choices = list ?? new string[0];
            selected = Math.Max(0, Math.Min(choices.Length - 1, chosen));
            int w = Inset * 2;
            foreach (string c in choices)
            {
                w += Theme.Measure(c, Font).Width + PadX * 2;
            }
            Width = w;
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value >= 0 && value < choices.Length && value != selected)
                {
                    selected = value;
                    Invalidate();
                    SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        // Shows a choice that was made somewhere else (on the radio): nobody
        // is told, since nobody here chose it. -1 for none of them.
        public void Follow(int index)
        {
            index = (index >= 0 && index < choices.Length) ? index : -1;
            if (index != selected)
            {
                selected = index;
                Invalidate();
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        private Rectangle Key(int index)
        {
            int x = Inset;
            for (int i = 0; i < choices.Length; i++)
            {
                int w = Theme.Measure(choices[i], Font).Width + PadX * 2;
                if (i == index)
                {
                    return new Rectangle(x, Inset, w, Height - Inset * 2);
                }
                x += w;
            }
            return Rectangle.Empty;
        }

        private int At(Point p)
        {
            for (int i = 0; i < choices.Length; i++)
            {
                if (Key(i).Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left)
            {
                SelectedIndex = selected - 1;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                SelectedIndex = selected + 1;
                e.Handled = true;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int at = At(e.Location);
            if (e.Button == MouseButtons.Left && at >= 0)
            {
                SelectedIndex = at;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int at = At(e.Location);
            if (at != hover)
            {
                hover = at;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Surface);
            Theme.Smooth(g);
            var all = new RectangleF(0, 0, Width, Height);
            Theme.FillRound(g, Enabled ? Theme.Slot : Theme.GreySoft, all, Theme.Corner);
            Theme.StrokeRound(g, Enabled ? Theme.LineStrong : Theme.Line, all, Theme.Corner, Theme.EdgeWidth);
            int edge = Theme.EdgeWidth;
            // The chosen key last: each key shares its edge with the one
            // before it, and the dark key's edge is the one that shows.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < choices.Length; i++)
                {
                    bool chosen = i == selected;
                    if (chosen != (pass == 1))
                    {
                        continue;
                    }
                    Rectangle key = Key(i);
                    if (i > 0)
                    {
                        key = Rectangle.FromLTRB(key.X - edge, key.Y, key.Right, key.Bottom);
                    }
                    Color ink;
                    if (!Enabled)
                    {
                        Theme.Key(g, key, chosen ? Theme.Slot : Theme.GreySoft, chosen ? Theme.Slot : Theme.GreySoft, Theme.Line, 0);
                        ink = chosen ? Theme.TextMuted : Theme.Disabled;
                    }
                    else if (chosen)
                    {
                        Theme.Key(g, key, Theme.OnKeyTop, Theme.OnKeyBottom, Theme.OnKeyEdge, 0);
                        Theme.Lamp(g, key.X + Theme.S(compact ? 7f : 11f), key.Y + key.Height / 2f, Theme.S(3f), true);
                        ink = Theme.OnInk;
                    }
                    else
                    {
                        Theme.Key(g, key, Theme.KeyTop, (i == hover) ? Theme.KeyBottomHover : Theme.KeyBottom, Theme.LineStrong, 255);
                        ink = (i == hover) ? Theme.Text : Theme.TextSoft;
                    }
                    Theme.DrawCentre(g, choices[i], Font, Key(i), ink);
                }
            }
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Theme.Blue, all, Theme.Corner, Theme.S(2f));
            }
        }
    }

    // A fader, for a whole number between two others: a cap on a slot, over a
    // scale of ten parts. Dragged, or put where the slot is clicked, or moved
    // a step with the arrow keys. Left is the least.
    //
    // It is never disabled for what changes from moment to moment (the squelch
    // of a radio that is on a DMR channel now and an FM one the next): then it
    // is drawn dim (Ready is false), keeps the keyboard if it has it, and a
    // try to move it raises Refused, so that the page can say why not.
    internal sealed class Slider : Control
    {
        private int minimum;
        private int maximum = 10;
        private int value;
        private bool ready = true;
        private bool dragging;
        private bool hover;

        // Moved by the person at the PC.
        public event EventHandler ValueChanged;

        // A try to move it while it is not Ready.
        public event EventHandler Refused;

        public Slider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Height = Theme.S(40);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
        }

        public void SetRange(int least, int most)
        {
            minimum = least;
            maximum = Math.Max(least + 1, most);
            value = Math.Max(minimum, Math.Min(maximum, value));
            Invalidate();
        }

        public int Value { get { return value; } }

        public bool Dragging { get { return dragging; } }

        public bool Ready
        {
            get { return ready; }
            set
            {
                if (ready != value)
                {
                    ready = value;
                    Cursor = (value && Enabled) ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            }
        }

        // Shows a value that was set somewhere else (on the radio): nobody is
        // told. Not while the cap is being dragged.
        public void Follow(int shown)
        {
            shown = Math.Max(minimum, Math.Min(maximum, shown));
            if (!dragging && shown != value)
            {
                value = shown;
                Invalidate();
            }
        }

        private int Knob { get { return Theme.S(8); } }      // half the cap's width

        private float KnobX(int of)
        {
            float room = Math.Max(1, Width - Knob * 2 - Theme.S(2) * 2);
            return Theme.S(2) + Knob + room * (of - minimum) / (float)(maximum - minimum);
        }

        private int ValueAt(int x)
        {
            float room = Math.Max(1, Width - Knob * 2 - Theme.S(2) * 2);
            float part = (x - Theme.S(2) - Knob) / room;
            return Math.Max(minimum, Math.Min(maximum, minimum + (int)Math.Round(part * (maximum - minimum))));
        }

        private void Slide(int to)
        {
            if (!ready)
            {
                Refused?.Invoke(this, EventArgs.Empty);
                return;
            }
            to = Math.Max(minimum, Math.Min(maximum, to));
            if (to != value)
            {
                value = to;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int to = value;
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Down:
                    to = value - 1;
                    break;
                case Keys.Right:
                case Keys.Up:
                    to = value + 1;
                    break;
                case Keys.PageDown:
                    to = value - 4;
                    break;
                case Keys.PageUp:
                    to = value + 4;
                    break;
                case Keys.Home:
                    to = minimum;
                    break;
                case Keys.End:
                    to = maximum;
                    break;
                default:
                    return;
            }
            e.Handled = true;
            Slide(to);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (!ready)
            {
                Refused?.Invoke(this, EventArgs.Empty);
                return;
            }
            dragging = true;
            Invalidate();
            Slide(ValueAt(e.X));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && (e.Button & MouseButtons.Left) == 0)
            {
                dragging = false; // the button came up somewhere this was not told of
                Invalidate();
            }
            if (dragging)
            {
                Slide(ValueAt(e.X));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging)
            {
                dragging = false;
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && dragging)
            {
                dragging = false;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { dragging = false; Invalidate(); base.OnLostFocus(e); }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = (ready && Enabled) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Surface);
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            Theme.Smooth(g);
            bool live = ready && Enabled;
            int middle = Height / 2 - Theme.S(2);
            int thick = Theme.S(6);
            int left = Theme.S(2) + Knob, right = Width - Theme.S(2) - Knob;
            int at = (int)Math.Round(KnobX(value));

            // The slot, and the part of it up to the cap.
            var slot = new RectangleF(left - thick / 2f, middle - thick / 2f, right - left + thick, thick);
            Theme.FillRound(g, live ? Theme.Slot : Theme.GreySoft, slot, Theme.Corner);
            if (live && at > left)
            {
                Theme.FillRound(g, Theme.MainKeyBottom, new RectangleF(slot.X, slot.Y, at - slot.X, thick), Theme.Corner);
            }
            Theme.StrokeRound(g, live ? Theme.LineStrong : Theme.Line, slot, Theme.Corner, Theme.EdgeWidth);

            // The scale under it: ten parts, the ends and the middle longer.
            int scaleTop = middle + thick / 2 + Theme.S(5);
            for (int i = 0; i <= 10; i++)
            {
                int x = left + (int)Math.Round((right - left) * i / 10.0) - Theme.EdgeWidth / 2;
                Theme.Upright(g, live ? Theme.LineStrong : Theme.Line, x, scaleTop, scaleTop + Theme.S((i % 5 == 0) ? 6 : 3));
            }

            // The cap: a key standing across the slot, with a line where it points.
            bool held = dragging || (hover && live);
            var cap = new RectangleF(at - Knob, middle - Theme.S(13), Knob * 2, Theme.S(26));
            if (live)
            {
                Theme.Key(g, cap, Theme.KeyTop, held ? Theme.KeyBottomHover : Theme.KeyBottom, held ? Theme.Text : Theme.TextSoft, 255);
            }
            else
            {
                Theme.Key(g, cap, Theme.GreySoft, Theme.GreySoft, Theme.Disabled, 0);
            }
            Theme.Upright(g, live ? Theme.MainKeyBottom : Theme.Disabled, at - Theme.EdgeWidth / 2, (int)cap.Y + Theme.S(5), (int)cap.Bottom - Theme.S(5));
            if (Focused && ShowFocusCues)
            {
                int inset = Theme.EdgeWidth;
                Theme.StrokeRound(g, Theme.Blue, new RectangleF(inset, inset, Width - inset * 2, Height - inset * 2), Theme.Corner, Theme.S(2f));
            }
        }
    }

    // A level, shown and not set: the fader's slot without its cap, filled
    // from the left as far as the sound is loud, over the same scale of ten
    // parts. Each part is six dB here: 60 dB under the loudest there can be
    // at the left, the loudest at the right. A line stays at the loudest of
    // the last moments, and a mark over the slot says from where the sound
    // is loud enough. Drawn dim, and empty, while nothing is measured.
    internal sealed class LevelMeter : Control
    {
        public const float Least = -60f;    // dB at the left end; 0 at the right

        private float level = Least;
        private float held = Least;
        private float enough = float.NaN;
        private bool live;

        public LevelMeter()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Height = Theme.S(28);
            TabStop = false;
            AccessibleRole = AccessibleRole.ProgressBar;
        }

        // A share of full scale, 0 to 1, in dB: 0 for all of it, and never
        // under Least.
        public static float Db(float share)
        {
            return (share <= 0.001f) ? Least : Math.Min(0f, (float)(20.0 * Math.Log10(share)));
        }

        // Something is measured now.
        public bool Live
        {
            get { return live; }
            set
            {
                if (live != value)
                {
                    live = value;
                    Invalidate();
                }
            }
        }

        // From where the sound is loud enough, in dB; NaN for no mark.
        public float Enough
        {
            get { return enough; }
            set
            {
                if (!enough.Equals(value))
                {
                    enough = value;
                    Invalidate();
                }
            }
        }

        // The level now, and the loudest of the last moments, in dB.
        public void Set(float now, float loudest)
        {
            now = Math.Max(Least, Math.Min(0f, now));
            loudest = Math.Max(now, Math.Min(0f, loudest));
            if (X(now) != X(level) || X(loudest) != X(held))
            {
                Invalidate();
            }
            level = now;
            held = loudest;
        }

        private int Left0 { get { return Theme.S(2); } }
        private int Right0 { get { return Width - Theme.S(2); } }

        private int X(float db)
        {
            float share = (Math.Max(Least, Math.Min(0f, db)) - Least) / -Least;
            return Left0 + (int)Math.Round((Right0 - Left0) * share);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Surface);
            if (Width <= Theme.S(8) || Height <= 0)
            {
                return;
            }
            Theme.Smooth(g);
            int middle = Height / 2 - Theme.S(1);
            int thick = Theme.S(8);
            int top = middle - thick / 2;
            int left = Left0, right = Right0;

            // The slot, and the part of it the sound fills.
            var slot = new RectangleF(left, top, right - left, thick);
            Theme.FillRound(g, live ? Theme.Slot : Theme.GreySoft, slot, Theme.Corner);
            int at = X(level);
            if (live && at - left >= Theme.S(3))
            {
                Theme.FillRound(g, Theme.MainKeyBottom, new RectangleF(left, top, at - left, thick), Theme.Corner);
            }
            Theme.StrokeRound(g, live ? Theme.LineStrong : Theme.Line, slot, Theme.Corner, Theme.EdgeWidth);

            // The loudest of the last moments: a line across the slot.
            int most = X(held);
            if (live && most - left >= Theme.S(3))
            {
                int wide = Theme.S(2);
                Theme.Fill(g, Theme.Text, new Rectangle(Math.Min(most, right - wide) - wide / 2, top - Theme.S(2), wide, thick + Theme.S(4)));
            }

            // The scale under it, as the fader's.
            int scaleTop = top + thick + Theme.S(4);
            for (int i = 0; i <= 10; i++)
            {
                int x = left + (int)Math.Round((right - left) * i / 10.0) - Theme.EdgeWidth / 2;
                Theme.Upright(g, live ? Theme.LineStrong : Theme.Line, x, scaleTop, scaleTop + Theme.S((i % 5 == 0) ? 5 : 3));
            }

            // Loud enough from here: a mark over the slot, pointing down at it.
            if (!float.IsNaN(enough))
            {
                float x = X(enough), tip = top - Theme.S(1f), half = Theme.S(3.5f);
                using (var brush = new SolidBrush(live ? Theme.Text : Theme.Disabled))
                {
                    g.FillPolygon(brush, new[] { new PointF(x - half, tip - Theme.S(5f)), new PointF(x + half, tip - Theme.S(5f)), new PointF(x, tip) });
                }
            }
        }
    }

    // One of a longer list: a button showing the choice, which opens the list.
    internal sealed class ChoiceButton : Control
    {
        private readonly FlatButton button;
        private string[] choices = new string[0];
        private int selected;

        public event EventHandler SelectedIndexChanged;

        public ChoiceButton()
        {
            SetStyle(ControlStyles.Selectable, false);
            Height = Theme.S(40);
            button = new FlatButton { Dock = DockStyle.Fill, Chevron = true, Spread = true, Font = Theme.Body };
            button.Click += (s, e) => Open();
            Controls.Add(button);
        }

        // Small, for a strip over a list: smaller words, less room. Set before SetChoices.
        public bool Compact
        {
            get { return button.Compact; }
            set
            {
                button.Compact = value;
                button.Font = value ? Theme.Small : Theme.Body;
                Height = Theme.S(value ? 28 : 40);
            }
        }

        public void SetChoices(string[] list, int chosen)
        {
            choices = list ?? new string[0];
            selected = Math.Max(0, Math.Min(choices.Length - 1, chosen));
            int widest = 0;
            foreach (string c in choices)
            {
                widest = Math.Max(widest, Theme.Measure(c, button.Font).Width);
            }
            Width = Compact ? widest + Theme.S(10) * 2 + Theme.S(12) + Theme.S(16)
                            : widest + Theme.S(12) * 2 + Theme.S(14) + Theme.S(16);
            button.Text = (choices.Length > 0) ? choices[selected] : "";
        }

        public int SelectedIndex
        {
            get { return selected; }
        }

        public int Count { get { return choices.Length; } }

        public string TextAt(int index)
        {
            return (index >= 0 && index < choices.Length) ? choices[index] : "";
        }

        // A line in the menu under this choice; -1 for none.
        public int RuleAfter { get; set; } = -1;

        // Small words at the right of a choice in the menu (a count); null or "" for none.
        public Func<int, string> NoteAt { get; set; }

        // Picks a choice as the program's doing: SelectedIndexChanged is not raised.
        public void Choose(int index)
        {
            if (index >= 0 && index < choices.Length)
            {
                selected = index;
                button.Text = choices[index];
            }
        }

        private void Open()
        {
            ContextMenuStrip menu = Menus.Make();
            menu.Font = button.Font;
            menu.ShowCheckMargin = true;
            for (int i = 0; i < choices.Length; i++)
            {
                if (i == RuleAfter + 1 && i > 0)
                {
                    menu.Items.Add(new ToolStripSeparator());
                }
                int index = i;
                ToolStripMenuItem item = Menus.Add(menu, choices[i], () =>
                {
                    if (index != selected)
                    {
                        selected = index;
                        button.Text = choices[index];
                        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
                    }
                });
                item.Checked = i == selected;
                string note = (NoteAt != null) ? NoteAt(i) : null;
                if (!string.IsNullOrEmpty(note))
                {
                    item.ShortcutKeyDisplayString = note;
                }
            }
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(this, new Point(0, Height + Theme.S(2)));
        }
    }

    // Several of a list: a button saying which are ticked, which opens the
    // list with a tick on each. A click on one ticks it or unticks it, and
    // the list stays open for the next; a click anywhere else closes it.
    internal sealed class TickChoice : Control
    {
        private readonly FlatButton button;
        private string[] choices = new string[0];
        private bool[] ticked = new bool[0];
        private string waiting;
        private ContextMenuStrip shown;   // the list while it is open

        public event EventHandler TicksChanged;

        public TickChoice()
        {
            SetStyle(ControlStyles.Selectable, false);
            Height = Theme.S(40);
            button = new FlatButton { Dock = DockStyle.Fill, Chevron = true, Spread = true, Font = Theme.Body };
            button.Click += (s, e) => Open();
            Controls.Add(button);
        }

        // What the button says with none ticked.
        public string NoneText { get; set; } = "None";

        // What the things are called, for "3 zones" when their names do not fit the button.
        public string CountWord { get; set; } = "ticked";

        // Words in place of the ticks while they cannot be set (the list is
        // still being read, or cannot be): the button is dim. Null: the ticks.
        public string Waiting
        {
            get { return waiting; }
            set
            {
                waiting = value;
                ShowWords();
            }
        }

        public void SetChoices(string[] list, bool[] on)
        {
            choices = list ?? new string[0];
            ticked = new bool[choices.Length];
            for (int i = 0; on != null && i < choices.Length && i < on.Length; i++)
            {
                ticked[i] = on[i];
            }
            ShowWords();
        }

        public int Count { get { return choices.Length; } }

        public bool IsTicked(int index)
        {
            return index >= 0 && index < ticked.Length && ticked[index];
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ShowWords(); // names that did not fit may fit now
        }

        // The names of those ticked, while they fit the button; else how many.
        private void ShowWords()
        {
            if (button == null)
            {
                return; // sized before it is made
            }
            button.Enabled = waiting == null;
            if (waiting != null)
            {
                button.Text = waiting;
                return;
            }
            var names = new List<string>();
            for (int i = 0; i < choices.Length; i++)
            {
                if (ticked[i])
                {
                    names.Add(choices[i]);
                }
            }
            string words = (names.Count == 0) ? NoneText : string.Join(", ", names);
            int room = Width - Theme.S(12) * 2 - Theme.S(14) - Theme.S(16);
            if (names.Count > 1 && Theme.Measure(words, button.Font).Width > room)
            {
                words = names.Count.ToString(CultureInfo.InvariantCulture) + " " + CountWord;
            }
            button.Text = words;
            AccessibleDescription = (names.Count == 0) ? NoneText : string.Join(", ", names);
        }

        private void Open()
        {
            if (choices.Length == 0)
            {
                return;
            }
            ContextMenuStrip menu = Menus.Make();
            menu.Font = button.Font;
            menu.ShowCheckMargin = true;
            menu.MinimumSize = new Size(Width, 0);
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                ToolStripMenuItem item = null;
                item = Menus.Add(menu, choices[i], () =>
                {
                    ticked[index] = !ticked[index];
                    item.Checked = ticked[index];
                    ShowWords();
                    TicksChanged?.Invoke(this, EventArgs.Empty);
                });
                item.Checked = ticked[i];
            }
            // A click on a row ticks it; the list closes on a click elsewhere, or Escape.
            menu.Closing += (s, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked)
                {
                    e.Cancel = true;
                }
            };
            menu.Closed += (s, e) =>
            {
                shown = null;
                if (IsHandleCreated)
                {
                    BeginInvoke((Action)menu.Dispose);
                }
                else
                {
                    menu.Dispose(); // the window closed under it
                }
            };
            shown = menu;
            menu.Show(this, new Point(0, Height + Theme.S(2)));
        }

        // The list closed, if it is open: the window is closing, or was told to.
        public void CloseList()
        {
            if (shown != null)
            {
                shown.Close(ToolStripDropDownCloseReason.CloseCalled);
            }
        }
    }

    // A panel: a flat plate with a hard edge, lying on the case's grey. What a
    // page puts its lists and settings on. What goes inside is placed within
    // Padding, which is the edge's width unless the page says otherwise, so
    // that a list or a strip in it reaches the edge.
    internal class Card : Panel
    {
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Padding = new Padding(Theme.EdgeWidth);
        }

        public Color Ground { get; set; } = Theme.Page;      // what shows outside the corners
        public Color Fill { get; set; } = Theme.Surface;
        public Color Edge { get; set; } = Theme.LineStrong;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Ground);
            Theme.Smooth(g);
            var r = new RectangleF(0, 0, Width, Height);
            Theme.FillRound(g, Fill, r, Theme.PanelCorner);
            Theme.StrokeRound(g, Edge, r, Theme.PanelCorner, Theme.EdgeWidth);
        }

        // A list or a strip that reaches the edge is cut to the rounded
        // inside of the card, so that its corners do not stand out square.
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            ClipChildren();
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            e.Control.LocationChanged += (s, a) => ClipChildren();
            e.Control.SizeChanged += (s, a) => ClipChildren();
            e.Control.VisibleChanged += (s, a) => ClipChildren();
        }

        private void ClipChildren()
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            float w = Theme.EdgeWidth;
            float radius = Math.Max(0f, Theme.PanelCorner - w);
            var inner = new RectangleF(w, w, Width - w * 2f, Height - w * 2f);
            float reach = radius + w;
            using (GraphicsPath path = Theme.RoundPath(inner, radius))
            {
                foreach (Control c in Controls)
                {
                    Rectangle b = c.Bounds;
                    bool corner = (b.Left < reach || b.Right > Width - reach) && (b.Top < reach || b.Bottom > Height - reach);
                    Region old = c.Region;
                    if (!corner)
                    {
                        if (old != null)
                        {
                            c.Region = null;
                            old.Dispose();
                        }
                        continue;
                    }
                    var region = new Region(path);
                    region.Translate(-b.Left, -b.Top);
                    c.Region = region;
                    if (old != null)
                    {
                        old.Dispose();
                    }
                }
            }
        }
    }

    // The strip across the top of a panel that names it, in small capitals.
    internal sealed class LegendStrip : Control
    {
        public LegendStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = Theme.Legend;
            Dock = DockStyle.Top;
            Height = High;
            AccessibleRole = AccessibleRole.StaticText;
        }

        // As high as the strip of headings over a list (DataList), so that two
        // panels side by side line up.
        public static int High { get { return Theme.S(34); } }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AccessibleName = Text;
            Invalidate();
        }

        // Words at the right end, in small plain letters: how many there are.
        public string Count
        {
            get { return count; }
            set
            {
                if (value != count)
                {
                    count = value;
                    Invalidate();
                }
            }
        }

        private string count = "";

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int edge = Theme.EdgeWidth;
            // A small square before the words, as a section is marked on a panel.
            int mark = Theme.S(7), left = Theme.S(18);
            Theme.Fill(g, Theme.MainKeyBottom, new Rectangle(left, (Height - edge - mark) / 2, mark, mark));
            left += mark + Theme.S(9);
            int right = Width - Theme.S(14);
            if (!string.IsNullOrEmpty(count))
            {
                int w = Theme.Measure(count, Theme.Small).Width + Theme.S(2);
                Theme.DrawRight(g, count, Theme.Small, new Rectangle(right - w, 0, w, Height - edge), Theme.TextSoft);
                right -= w + Theme.S(10);
            }
            Theme.DrawLegend(g, Text, new Rectangle(left, 0, Math.Max(0, right - left), Height - edge), Theme.TextSoft);
            Theme.Hairline(g, Theme.LineStrong, 0, Height - edge, Width);
        }
    }

    // The scroll bar of the lists: a rounded thumb in a track of its own, that
    // darkens under the pointer. Value runs from 0 to Total - Page.
    internal sealed class SlimScroll : Control
    {
        private readonly bool across;
        private int total = 1, page = 1, value;
        private bool hover;
        private bool dragging;
        private int grabOffset;

        public event EventHandler ValueChanged;

        public SlimScroll(bool horizontal)
        {
            across = horizontal;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            if (across)
            {
                Height = Thickness;
            }
            else
            {
                Width = Thickness;
            }
        }

        public static int Thickness { get { return Theme.S(14); } }

        public bool Needed { get { return total > page; } }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(0, Math.Min(Math.Max(0, total - page), value));
                if (v != this.value)
                {
                    this.value = v;
                    Invalidate();
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        // total: the length of everything; page: how much of it shows.
        public void SetRange(int total, int page)
        {
            this.total = Math.Max(1, total);
            this.page = Math.Max(1, page);
            int v = Math.Max(0, Math.Min(Math.Max(0, this.total - this.page), value));
            if (v != value)
            {
                value = v;
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
            Invalidate();
        }

        private int Track { get { return across ? Width : Height; } }

        private int ThumbLength { get { return Math.Max(Theme.S(36), (int)((long)Track * page / total)); } }

        private int ThumbStart
        {
            get
            {
                int free = Track - ThumbLength;
                int range = total - page;
                return (range <= 0 || free <= 0) ? 0 : (int)((long)free * value / range);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Needed)
            {
                return;
            }
            int at = across ? e.X : e.Y;
            int start = ThumbStart;
            if (at >= start && at < start + ThumbLength)
            {
                dragging = true;
                grabOffset = at - start;
                Capture = true;
            }
            else
            {
                Value += (at < start) ? -page : page; // a page towards the click
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && (e.Button & MouseButtons.Left) == 0)
            {
                dragging = false; // the button came up somewhere this bar was not told of
                Invalidate();
            }
            if (!dragging)
            {
                return;
            }
            int free = Track - ThumbLength;
            if (free <= 0)
            {
                return;
            }
            int at = (across ? e.X : e.Y) - grabOffset;
            Value = (int)((long)(total - page) * Math.Max(0, Math.Min(free, at)) / free);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
            Invalidate();
        }

        // Another window took the mouse in the middle of a drag (Alt+Tab, a
        // message box): the drag is over.
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && dragging)
            {
                dragging = false;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Surface);
            if (!Needed)
            {
                return;
            }
            // The track, with a line along the side the list is on.
            Theme.Fill(g, Theme.Hover, ClientRectangle);
            if (across)
            {
                Theme.Hairline(g, Theme.Line, 0, 0, Width);
            }
            else
            {
                Theme.Upright(g, Theme.Line, 0, 0, Height);
            }
            int inset = Theme.S(3);
            int start = ThumbStart + inset, length = ThumbLength - inset * 2;
            Rectangle thumb = across
                ? new Rectangle(start, inset + Theme.EdgeWidth, length, Height - inset * 2 - Theme.EdgeWidth)
                : new Rectangle(inset + Theme.EdgeWidth, start, Width - inset * 2 - Theme.EdgeWidth, length);
            Theme.Smooth(g);
            float narrow = Math.Min(thumb.Width, thumb.Height);
            Theme.FillRound(g, dragging ? Theme.TextSoft : (hover ? Theme.LineStrong : Theme.Mix(Theme.LineStrong, Theme.Hover, 0.35f)), thumb, Math.Min(Theme.Corner, narrow / 2f));
        }
    }

    // Words on the page. Drawn as every other word in the window is
    // (Theme.Draw), so that they are measured and drawn alike everywhere.
    // One line, cut short with "..." when it does not fit; or wrapped
    // (Words.Wrapping), and then as tall as its words need and no wider than
    // Widest; or a legend (Words.Legend): small capitals, over the thing they
    // name.
    internal sealed class TextLabel : Control
    {
        private readonly bool wrap;
        private int widest = int.MaxValue;
        private bool alignRight;
        private bool legend;

        // One line, in small capitals (Theme.DrawLegend).
        public bool Legend
        {
            get { return legend; }
            set
            {
                legend = value;
                Invalidate();
            }
        }

        public TextLabel(bool wrap)
        {
            this.wrap = wrap;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
        }

        // Wrapped words: no wider than this.
        public int Widest
        {
            get { return widest; }
            set
            {
                int w = Math.Max(1, value);
                if (w != widest)
                {
                    widest = w;
                    Fit();
                }
            }
        }

        // One line: against the right edge.
        public bool AlignRight
        {
            get { return alignRight; }
            set
            {
                alignRight = value;
                Invalidate();
            }
        }

        private void Fit()
        {
            if (!wrap)
            {
                return;
            }
            Size need = Theme.MeasureWrappedSize(Text, Font, widest);
            // A pixel to spare: a word must never fall to a line there is no room for.
            need = new Size(Math.Min(widest, need.Width + 1), need.Height);
            if (Size != need)
            {
                Size = need;
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Fit();
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Fit();
            Invalidate();
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            Invalidate();
        }

        protected override void OnPaddingChanged(EventArgs e)
        {
            base.OnPaddingChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var card = Parent as Card;
            g.Clear((card != null) ? card.Fill : ((Parent != null) ? Parent.BackColor : Theme.Page));
            Color ink = Enabled ? ForeColor : Theme.Disabled;
            if (wrap)
            {
                Theme.Draw(g, Text, Font, ClientRectangle, ink, Theme.Wrapped);
                return;
            }
            var r = new Rectangle(Padding.Left, 0, Width - Padding.Left - Padding.Right, Height);
            if (legend)
            {
                Theme.DrawLegend(g, Text, r, ink, alignRight ? 1 : -1);
                return;
            }
            Theme.Draw(g, Text, Font, r, ink, alignRight ? (Theme.OneLine | TextFormatFlags.Right) : Theme.OneLine);
        }
    }

    internal static class Words
    {
        // One line, cut short with "..." when it does not fit.
        public static TextLabel Line(string text, Font font, Color color)
        {
            return new TextLabel(false)
            {
                Font = font,
                ForeColor = color,
                Text = text,
                Height = font.Height + Theme.S(6),
            };
        }

        // Small capitals over the thing they name.
        public static TextLabel Legend(string text)
        {
            return new TextLabel(false)
            {
                Legend = true,
                ForeColor = Theme.TextSoft,
                Text = text,
                Height = Theme.LegendHeight + Theme.S(6),
            };
        }

        // As many lines as the words need, no wider than width.
        public static TextLabel Wrapping(string text, Font font, Color color, int width)
        {
            return new TextLabel(true)
            {
                Font = font,
                ForeColor = color,
                Widest = width,
                Text = text,
            };
        }
    }

    // A page that can be taller than the window: what is in Content moves up
    // and down under the same slim scroll bar the lists have - by the wheel,
    // by the bar, and by itself when the keyboard goes to something out of
    // sight. Arrange places what is in Content for a width and says how tall
    // it came out.
    internal sealed class ScrollArea : Panel
    {
        private readonly SlimScroll bar = new SlimScroll(false);

        public Panel Content { get; }
        public Func<int, int> Arrange { get; set; }

        // What is in Content reaches the right edge while it all fits, and
        // gives the bar its room only when one is needed (a panel's strips
        // then reach the panel's edge).
        public bool FullWidthWhenItFits { get; set; }

        public ScrollArea()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Page;
            Content = new Panel { BackColor = Theme.Page };
            bar.ValueChanged += (s, e) => Content.Top = -bar.Value;
            Controls.Add(bar);
            Controls.Add(Content);
        }

        // Again after anything that changes how tall the content is.
        public void Relayout()
        {
            int width = ClientSize.Width, height = ClientSize.Height;
            if (width <= 0 || height <= 0 || Content == null)
            {
                return;
            }
            // The bar's width is kept free even when there is no bar, so that
            // nothing moves sideways when one appears (unless FullWidthWhenItFits).
            int across = Math.Max(1, width - SlimScroll.Thickness);
            int need;
            if (FullWidthWhenItFits && Arrange != null && (need = Arrange(width)) <= height)
            {
                across = width;
            }
            else
            {
                need = (Arrange != null) ? Arrange(across) : Content.Height;
            }
            bar.SetBounds(width - SlimScroll.Thickness, Theme.S(6), SlimScroll.Thickness, Math.Max(1, height - Theme.S(12)));
            bar.SetRange(need, height);
            bar.Visible = bar.Needed;
            Content.SetBounds(0, -bar.Value, across, need);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        // A touchpad sends many small steps: what is left over is kept for the next.
        private int wheelLeft;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            wheelLeft += e.Delta * Theme.S(90);
            int move = wheelLeft / 120;
            wheelLeft -= move * 120;
            bar.Value -= move;
        }

        // Brings a part of Content into sight whole, or from its top when it is
        // taller than the window.
        public void Bring(Rectangle part)
        {
            if (part.Bottom > bar.Value + ClientSize.Height)
            {
                bar.Value = part.Bottom - ClientSize.Height;
            }
            if (part.Top < bar.Value)
            {
                bar.Value = part.Top;
            }
        }

        // After Content is filled: whatever the keyboard goes to is brought into sight.
        public void FollowFocus()
        {
            Follow(Content);
        }

        private void Follow(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                Control one = c;
                if (!(one is Panel))
                {
                    // Not the panels themselves: a panel can be taller than the window.
                    one.Enter += (s, e) => Show(one);
                }
                Follow(one);
            }
        }

        private void Show(Control c)
        {
            // Only for the keyboard. A click gives the focus too, and a page
            // that moved under the pointer at that moment would take the
            // button away from the click.
            if (Control.MouseButtons != MouseButtons.None)
            {
                return;
            }
            if (!c.IsHandleCreated || !Content.IsHandleCreated)
            {
                return;
            }
            Rectangle r = Content.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
            int margin = Theme.S(16);
            if (r.Top - margin < bar.Value)
            {
                bar.Value = r.Top - margin;
            }
            else if (r.Bottom + margin > bar.Value + ClientSize.Height)
            {
                bar.Value = r.Bottom + margin - ClientSize.Height;
            }
        }
    }
}
