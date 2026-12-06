// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The small parts the pages are built from, each drawn here in the window's
// own look (Theme.cs) instead of Windows' standard grey: a button, a box to
// type in, a switch, a choice of two or three, a choice from a list, a card
// to put things on, and the slim scroll bar the lists use. They keep what the
// standard ones give for free: the keyboard (Tab, Space, Enter, the arrows), a
// mark around the one the keyboard is on, and a name for screen readers.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    internal enum ButtonKind
    {
        Primary,    // the one thing this page is for: green
        Secondary,  // white, with a line round it
        Quiet,      // words only, until the pointer is on it
    }

    // A button. Height and width are the caller's; WidthFor() says how wide
    // its words need it.
    internal sealed class FlatButton : Button
    {
        private bool hover;
        private bool down;

        public ButtonKind Kind { get; set; } = ButtonKind.Secondary;
        public Glyph Icon { get; set; }
        public bool Chevron { get; set; }   // a small arrow at the right: it opens a list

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
            int w = Theme.Measure(Text, Font).Width + Theme.S(18) * 2;
            if (Icon != Glyph.None)
            {
                w += Theme.S(18) + Theme.S(8);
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
            float radius = Theme.S(8f);

            Color back, ink, line = Color.Empty;
            if (!Enabled)
            {
                back = (Kind == ButtonKind.Quiet) ? Color.Empty : Theme.GreySoft;
                ink = Theme.Disabled;
            }
            else if (Kind == ButtonKind.Primary)
            {
                back = down ? Theme.GreenDeep : (hover ? Theme.GreenBright : Theme.Green);
                ink = Theme.OnGreen;
            }
            else if (Kind == ButtonKind.Secondary)
            {
                back = down ? Theme.GreySoft : (hover ? Theme.Hover : Theme.Surface);
                ink = Theme.Text;
                line = hover ? Theme.TextMuted : Theme.LineStrong;
            }
            else
            {
                back = down ? Theme.GreySoft : (hover ? Theme.Hover : Color.Empty);
                ink = Theme.BlueInk;
            }

            if (!back.IsEmpty)
            {
                Theme.FillRound(g, back, r, radius);
            }
            if (!line.IsEmpty)
            {
                Theme.StrokeRound(g, line, r, radius);
            }
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Theme.Blue, r, radius, Theme.S(2f));
            }

            // The picture, the words, the arrow: together, in the middle.
            Size text = Theme.Measure(Text, Font);
            int icon = (Icon != Glyph.None) ? Theme.S(18) : 0;
            int chevron = Chevron ? Theme.S(14) : 0;
            int gap = Theme.S(8);
            int total = text.Width + ((icon > 0) ? icon + gap : 0) + ((chevron > 0) ? chevron + gap : 0);
            int room = Width - Theme.S(10) * 2;
            int textWidth = text.Width - Math.Max(0, total - room);
            total = Math.Min(total, room);
            int x = (Width - total) / 2;
            if (icon > 0)
            {
                Icons.Draw(g, Icon, new RectangleF(x, (Height - icon) / 2f, icon, icon), ink, 2f);
                x += icon + gap;
            }
            Theme.Draw(g, Text, Font, new Rectangle(x, 0, Math.Max(0, textWidth), Height - Theme.S(1)), ink);
            x += textWidth + gap;
            if (chevron > 0)
            {
                Icons.Draw(g, Glyph.ChevronDown, new RectangleF(x, (Height - chevron) / 2f, chevron, chevron), Enabled ? Theme.TextMuted : Theme.Disabled, 2.4f);
            }
        }
    }

    // A box to type one line in: Windows' own text box (so the keyboard, the
    // clipboard and other languages' ways of typing all work as ever), inside
    // a rounded frame that turns blue while it is being typed in.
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
                BackColor = Theme.Surface,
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
            Box.BackColor = Enabled ? Theme.Surface : Theme.Page;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Page);
            Theme.Smooth(g);
            var r = new RectangleF(0, 0, Width, Height);
            float radius = Theme.S(8f);
            Theme.FillRound(g, Enabled ? Theme.Surface : Theme.Page, r, radius);
            if (Box.Focused)
            {
                Theme.StrokeRound(g, Theme.Blue, r, radius, Theme.S(2f));
            }
            else
            {
                Theme.StrokeRound(g, Theme.LineStrong, r, radius);
            }
            if (Icon != Glyph.None)
            {
                int side = Theme.S(18);
                Icons.Draw(g, Icon, new RectangleF(Theme.S(12), (Height - side) / 2f, side, side), Theme.TextMuted, 2f);
            }
        }
    }

    // A switch with its words beside it: on (green, the knob at the right) or off.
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

        public void FitWidth()
        {
            Width = Theme.S(46) + Theme.S(12) + Theme.Measure(Text, Font).Width + Theme.S(6);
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
            float w = Theme.S(46f), h = Theme.S(26f);
            var track = new RectangleF(Theme.S(2f), (Height - h) / 2f, w, h);
            Color back = on ? (hover ? Theme.GreenDeep : Theme.Green) : (hover ? Theme.TextMuted : Theme.Disabled);
            Theme.FillRound(g, back, track, h / 2f);
            float knob = h - Theme.S(6f);
            float kx = on ? track.Right - knob - Theme.S(3f) : track.X + Theme.S(3f);
            Theme.FillCircle(g, Color.White, kx + knob / 2f, track.Y + h / 2f, knob / 2f);
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Theme.Blue, RectangleF.Inflate(track, Theme.S(2f), Theme.S(2f)), h / 2f + Theme.S(2f), Theme.S(2f));
            }
            int x = (int)(track.Right + Theme.S(12));
            Theme.Draw(g, Text, Font, new Rectangle(x, 0, Width - x, Height), Enabled ? Theme.Text : Theme.Disabled);
        }
    }

    // One of a few, side by side: the chosen one stands out as a white key on
    // a grey ground.
    internal sealed class Segmented : Control
    {
        private string[] choices = new string[0];
        private int selected;
        private int hover = -1;

        public event EventHandler SelectedIndexChanged;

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
            int w = Theme.S(4) * 2;
            foreach (string c in choices)
            {
                w += Theme.Measure(c, Font).Width + Theme.S(20) * 2;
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
            int x = Theme.S(4);
            for (int i = 0; i < choices.Length; i++)
            {
                int w = Theme.Measure(choices[i], Font).Width + Theme.S(20) * 2;
                if (i == index)
                {
                    return new Rectangle(x, Theme.S(4), w, Height - Theme.S(4) * 2);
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
            Theme.FillRound(g, Theme.GreySoft, all, Theme.S(10f));
            for (int i = 0; i < choices.Length; i++)
            {
                Rectangle key = Key(i);
                if (i == selected)
                {
                    Theme.FillRound(g, Theme.Surface, key, Theme.S(7f));
                    Theme.StrokeRound(g, Theme.LineStrong, key, Theme.S(7f));
                }
                Color ink = !Enabled ? Theme.Disabled : (i == selected) ? Theme.Text : ((i == hover) ? Theme.Text : Theme.TextSoft);
                Theme.DrawCentre(g, choices[i], Font, key, ink);
            }
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Theme.Blue, all, Theme.S(10f), Theme.S(2f));
            }
        }
    }

    // A knob on a track, for a whole number between two others: dragged, or
    // put where the track is clicked, or moved a step with the arrow keys.
    // Left is the least.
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
        // told. Not while the knob is being dragged.
        public void Follow(int shown)
        {
            shown = Math.Max(minimum, Math.Min(maximum, shown));
            if (!dragging && shown != value)
            {
                value = shown;
                Invalidate();
            }
        }

        private int Knob { get { return Theme.S(9); } }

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
            float middle = Height / 2f;
            float thick = Theme.S(6f);
            float left = Theme.S(2) + Knob, right = Width - Theme.S(2) - Knob;
            float at = KnobX(value);

            // The track, and the part of it up to the knob.
            Theme.FillRound(g, Theme.GreySoft, new RectangleF(left - thick / 2f, middle - thick / 2f, right - left + thick, thick), thick / 2f);
            if (live && at > left)
            {
                Theme.FillRound(g, Theme.Blue, new RectangleF(left - thick / 2f, middle - thick / 2f, at - left + thick, thick), thick / 2f);
            }

            // The knob: white, with an edge; larger under the hand.
            float r = Knob - ((dragging || (hover && live)) ? 0f : Theme.S(1f));
            if (live)
            {
                Theme.FillCircle(g, Color.FromArgb(28, Theme.Text), at, middle + Theme.S(1f), r + Theme.S(1f));
            }
            Theme.FillCircle(g, live ? Theme.Blue : Theme.LineStrong, at, middle, r);
            Theme.FillCircle(g, live ? Theme.Surface : Theme.Page, at, middle, r - Math.Max(2f, Theme.S(dragging ? 3f : 2.5f)));
            if (Focused && ShowFocusCues)
            {
                Theme.StrokeRound(g, Theme.Blue, new RectangleF(1, 1, Width - 2, Height - 2), Theme.S(8f), Theme.S(2f));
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
            button = new FlatButton { Dock = DockStyle.Fill, Chevron = true, Font = Theme.Body };
            button.Click += (s, e) => Open();
            Controls.Add(button);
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
            Width = widest + Theme.S(18) * 2 + Theme.S(14) + Theme.S(8);
            button.Text = (choices.Length > 0) ? choices[selected] : "";
        }

        public int SelectedIndex
        {
            get { return selected; }
        }

        private void Open()
        {
            ContextMenuStrip menu = Menus.Make();
            menu.Font = Theme.Body;
            menu.ShowCheckMargin = true;
            for (int i = 0; i < choices.Length; i++)
            {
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
            }
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(this, new Point(0, Height + Theme.S(2)));
        }
    }

    // A white card with rounded corners, on the page's grey: what a page puts
    // its lists and settings on. What goes inside is placed within Padding,
    // which keeps square things clear of the round corners.
    internal class Card : Panel
    {
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Padding = new Padding(Theme.S(6));
        }

        public Color Ground { get; set; } = Theme.Page;      // what shows outside the corners
        public Color Fill { get; set; } = Theme.Surface;
        public Color Edge { get; set; } = Theme.Line;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Ground);
            Theme.Smooth(g);
            var r = new RectangleF(0, 0, Width, Height);
            Theme.FillRound(g, Fill, r, Theme.S(12f));
            Theme.StrokeRound(g, Edge, r, Theme.S(12f));
        }
    }

    // The scroll bar of the lists: a slim rounded thumb that thickens under
    // the pointer. Value runs from 0 to Total - Page.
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
            Theme.Smooth(g);
            bool strong = hover || dragging;
            float thick = Theme.S(strong ? 10f : 6f);
            float start = ThumbStart + Theme.S(2f), length = ThumbLength - Theme.S(4f);
            RectangleF thumb = across
                ? new RectangleF(start, (Height - thick) / 2f, length, thick)
                : new RectangleF((Width - thick) / 2f, start, thick, length);
            Theme.FillRound(g, dragging ? Theme.TextMuted : (hover ? Theme.Disabled : Theme.LineStrong), thumb, thick / 2f);
        }
    }

    // Words on the page. Drawn as every other word in the window is
    // (Theme.Draw), so that they are measured and drawn alike everywhere.
    // One line, cut short with "..." when it does not fit; or wrapped
    // (Words.Wrapping), and then as tall as its words need and no wider than
    // Widest.
    internal sealed class TextLabel : Control
    {
        private readonly bool wrap;
        private int widest = int.MaxValue;
        private bool alignRight;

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
            // nothing moves sideways when one appears.
            int across = Math.Max(1, width - SlimScroll.Thickness);
            int need = (Arrange != null) ? Arrange(across) : Content.Height;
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
                    // Not the cards themselves: a card can be taller than the window.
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
