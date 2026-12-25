// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Common Services (the Messages page, over New message): the services on APRS
// that answer a message, for somebody who has not met them. A line each, that
// opens to what it is for and messages to send it (core/AprsServices.cs); one
// open at a time. Use beside an example closes the window with it Picked, and
// the page fills in To and Message; nothing is sent from here.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class ServicesForm : Form
    {
        private readonly float scale;
        private readonly ScrollArea scroll;
        private readonly List<ServiceHead> heads = new List<ServiceHead>();
        private readonly List<ServiceBody> bodies = new List<ServiceBody>();
        private int open;

        // The example whose Use was pressed; null when the window was only closed.
        public ServiceExample Picked { get; private set; }

        public ServicesForm(List<ServiceTopic> topics, float scale)
        {
            this.scale = scale;
            Theme.Start(scale);
            Text = "Common Services - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(780), screen.Width - S(60)), Math.Min(S(800), screen.Height - S(80)));
            MinimumSize = new Size(Math.Min(S(560), screen.Width), Math.Min(S(400), screen.Height));
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            scroll = new ScrollArea { Dock = DockStyle.Fill, BackColor = Theme.Surface, FullWidthWhenItFits = true, Arrange = ArrangeTopics };
            scroll.Content.BackColor = Theme.Surface;
            for (int i = 0; i < topics.Count; i++)
            {
                int n = i;
                var head = new ServiceHead(topics[i]) { TabIndex = i * 2, Open = i == 0 };
                head.Pressed += () => OpenTopic((open == n) ? -1 : n);
                head.Step += by => heads[Math.Max(0, Math.Min(heads.Count - 1, n + by))].Focus();
                var body = new ServiceBody(topics[i]) { TabIndex = i * 2 + 1, Visible = i == 0 };
                body.Use += example =>
                {
                    Picked = example;
                    DialogResult = DialogResult.OK;
                    Close();
                };
                heads.Add(head);
                bodies.Add(body);
                scroll.Content.Controls.Add(head);
                scroll.Content.Controls.Add(body);
            }
            scroll.FollowFocus();

            var card = new Card { Dock = DockStyle.Fill };
            card.Controls.Add(scroll);
            card.Controls.Add(new LegendStrip { Text = "APRS services that answer a message" });
            var inside = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(S(10)) };
            inside.Controls.Add(card);

            var close = new FlatButton { Text = "Close", DialogResult = DialogResult.Cancel };
            close.FitWidth();
            var keys = new Panel { Dock = DockStyle.Bottom, Height = close.Height + S(10), BackColor = Theme.Page };
            keys.Resize += (s, e) => close.Location = new Point(keys.Width - S(10) - close.Width, 0);
            keys.Controls.Add(close);
            CancelButton = close;

            Controls.Add(inside);
            Controls.Add(keys);
        }

        private int S(int pixels)
        {
            return (int)Math.Round(pixels * scale);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.DarkTitleBar(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            heads[0].Focus();
        }

        // One open at a time; -1 closes the one that is.
        private void OpenTopic(int n)
        {
            open = n;
            for (int i = 0; i < heads.Count; i++)
            {
                heads[i].Open = i == n;
                bodies[i].Visible = i == n;
            }
            scroll.Relayout();
            if (n >= 0)
            {
                scroll.Bring(Rectangle.Union(heads[n].Bounds, bodies[n].Bounds));
            }
        }

        private int ArrangeTopics(int width)
        {
            int y = 0;
            for (int i = 0; i < heads.Count; i++)
            {
                heads[i].SetBounds(0, y, width, S(40));
                y += S(40);
                if (i == open)
                {
                    int height = bodies[i].Arrange(width);
                    bodies[i].SetBounds(0, y, width, height);
                    y += height;
                }
            }
            return y;
        }
    }

    // The line of one service: its name, what it is for, and an arrow. A click,
    // Space or Enter opens and closes it; the up and down keys go to the next.
    internal sealed class ServiceHead : Control
    {
        private readonly ServiceTopic topic;
        private bool open, hover;

        public event Action Pressed;
        public event Action<int> Step;

        public ServiceHead(ServiceTopic topic)
        {
            this.topic = topic;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);   // two quick clicks open it and close it
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            Name0();
        }

        public bool Open
        {
            get { return open; }
            set
            {
                if (open != value)
                {
                    open = value;
                    Name0();
                    Invalidate();
                }
            }
        }

        private void Name0()
        {
            AccessibleName = ((topic.Name.Length > 0) ? topic.Name + ", " : "") + topic.Title + (open ? ", open" : ", closed");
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
            }
        }

        // On the click and not on the press: the line may move as it opens.
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left)
            {
                Pressed?.Invoke();
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                Pressed?.Invoke();
            }
            else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                Step?.Invoke((e.KeyCode == Keys.Up) ? -1 : 1);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(open ? Theme.Selected : hover ? Theme.Hover : Theme.Surface);
            int line = Height - Theme.EdgeWidth, side = Theme.S(16), pad = Theme.S(18);
            if (open)
            {
                Theme.Fill(g, Theme.MainKeyBottom, new Rectangle(0, 0, Theme.S(4), Height));
            }
            int right = Width - Theme.S(16) - side;
            Icons.Draw(g, open ? Glyph.ChevronUp : Glyph.ChevronDown, new RectangleF(right, (line - side) / 2f, side, side), Theme.TextSoft, 2.4f);
            right -= Theme.S(10);
            int x = pad;
            if (topic.Name.Length > 0)
            {
                Theme.Draw(g, topic.Name, Theme.BodyBold, new Rectangle(x, 0, Theme.S(104), line), Theme.Text);
                x += Theme.S(108);
                Theme.Draw(g, topic.Title, Theme.Body, new Rectangle(x, 0, Math.Max(0, right - x), line), Theme.TextSoft);
            }
            else
            {
                Theme.Draw(g, topic.Title, Theme.BodyBold, new Rectangle(x, 0, Math.Max(0, right - x), line), Theme.Text);
            }
            Theme.Hairline(g, Theme.Line, 0, line, Width);
            if (Focused && ShowFocusCues)
            {
                Theme.Smooth(g);
                Theme.StrokeRound(g, Theme.Blue, new RectangleF(1, 1, Width - 2, line - 2), Theme.Corner, Theme.S(2f));
            }
        }
    }

    // What opens under a service's line: what it is for, its examples as a
    // ruled table with a Use key each, and what else there is to know.
    internal sealed class ServiceBody : Panel
    {
        private readonly ServiceTopic topic;
        private readonly List<TextLabel> says = new List<TextLabel>();
        private readonly List<TextLabel> notes = new List<TextLabel>();
        private readonly List<TextLabel> gives = new List<TextLabel>();
        private readonly List<FlatButton> uses = new List<FlatButton>();
        private readonly List<Rectangle> plates = new List<Rectangle>();   // what each message is drawn on
        private readonly List<int> rules = new List<int>();                // the lines over, between and under the rows
        private readonly TextLabel sendLegend, givesLegend;
        private int sendWidth;

        public event Action<ServiceExample> Use;

        public ServiceBody(ServiceTopic topic)
        {
            this.topic = topic;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            foreach (string s in topic.Says)
            {
                says.Add(Words.Wrapping(s, Theme.Body, Theme.Text, Theme.S(600)));
            }
            foreach (string s in topic.Notes)
            {
                notes.Add(Words.Wrapping(s, Theme.Small, Theme.TextSoft, Theme.S(600)));
            }
            if (topic.Examples.Count > 0)
            {
                sendLegend = Words.Legend("Message to send");
                givesLegend = Words.Legend("What you get");
                Controls.Add(sendLegend);
                Controls.Add(givesLegend);
            }
            foreach (ServiceExample x in topic.Examples)
            {
                ServiceExample one = x;
                gives.Add(Words.Wrapping(x.Gives, Theme.Body, Theme.TextSoft, Theme.S(300)));
                var use = new FlatButton { Text = "Use", Compact = true, Height = Theme.S(28), TabIndex = uses.Count, AccessibleName = "Use " + x.Text + " to " + x.To };
                use.Width = Math.Max(use.WidthFor(), Theme.S(56));
                use.Click += (s, e) => Use?.Invoke(one);
                uses.Add(use);
                Controls.Add(use);
                sendWidth = Math.Max(sendWidth, Theme.Measure(x.Text, Theme.BodyBold).Width);
            }
            foreach (List<TextLabel> some in new[] { says, notes, gives })
            {
                foreach (TextLabel t in some)
                {
                    Controls.Add(t);
                }
            }
        }

        // Places everything for a width; how tall it came out.
        public int Arrange(int width)
        {
            int pad = Theme.S(18), room = Math.Max(Theme.S(100), width - pad * 2);
            int y = Theme.S(12);
            foreach (TextLabel t in says)
            {
                t.Widest = room;
                t.Location = new Point(pad, y);
                y += t.Height + Theme.S(8);
            }
            plates.Clear();
            rules.Clear();
            if (uses.Count > 0)
            {
                y += Theme.S(4);
                // The message in its plate, what it brings, and the key.
                int inset = Theme.S(10), gap = Theme.S(14);
                int keyWidth = uses[0].Width;
                int plate = Math.Min(sendWidth + inset * 2 + Theme.S(2), Math.Max(Theme.S(120), (room - keyWidth - gap * 2) * 3 / 5));
                plate = Math.Max(plate, Theme.S(150));
                int givesAt = pad + plate + gap, keyAt = pad + room - keyWidth;
                int givesRoom = Math.Max(Theme.S(60), keyAt - gap - givesAt);
                sendLegend.SetBounds(pad, y, plate, sendLegend.Height);
                givesLegend.SetBounds(givesAt, y, givesRoom, givesLegend.Height);
                y += sendLegend.Height + Theme.S(2);
                rules.Add(y);
                for (int i = 0; i < uses.Count; i++)
                {
                    gives[i].Widest = givesRoom;
                    int high = Math.Max(Theme.S(38), gives[i].Height + Theme.S(12));
                    int keyTop = y + (high - uses[i].Height) / 2;
                    plates.Add(new Rectangle(pad, keyTop, plate, uses[i].Height));
                    gives[i].Location = new Point(givesAt, y + (high - gives[i].Height) / 2);
                    uses[i].Location = new Point(keyAt, keyTop);
                    y += high;
                    rules.Add(y);
                }
                y += Theme.S(10);
            }
            foreach (TextLabel t in notes)
            {
                t.Widest = room;
                t.Location = new Point(pad, y);
                y += t.Height + Theme.S(6);
            }
            Invalidate();
            return y + Theme.S(8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(18);
            foreach (int y in rules)
            {
                Theme.Hairline(g, Theme.Line, pad, y, Width - pad);
            }
            Theme.Smooth(g);
            for (int i = 0; i < plates.Count; i++)
            {
                Rectangle r = plates[i];
                Theme.FillRound(g, Theme.Well, r, Theme.Corner);
                Theme.StrokeRound(g, Theme.Line, r, Theme.Corner, Theme.EdgeWidth);
                Theme.Draw(g, topic.Examples[i].Text, Theme.BodyBold, new Rectangle(r.X + Theme.S(10), r.Y, r.Width - Theme.S(20), r.Height), Theme.Text);
            }
            Theme.Hairline(g, Theme.Line, 0, Height - Theme.EdgeWidth, Width);
        }
    }
}
