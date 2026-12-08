// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A conversation, set out the way a phone sets one out: what the other
// station said on the left, on a white slip; what was sent from here on the
// right, on a slip in the light of the radio's display; each slip square, with
// an edge and a bar along its outer side, its time under it and, for a message
// sent, what became of it. A message not yet seen is amber. The newest is at
// the bottom and the view stays there as messages arrive, unless it has been
// scrolled up to read. A message can have
// a small button under it ("Stop trying", while it is still going out): a
// real button, so that Tab reaches it and a click is Windows' own. What the
// Messages page's search found is marked in yellow, as with a highlighter:
// such a message is laid out here line by line, so that where each word is
// drawn is known; any other is wrapped by Windows.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class Bubble
    {
        public string Text = "";
        public bool Mine;
        public string Meta = "";   // under it: the time, and what became of it
        public Tone MetaTone;      // None: quiet grey
        public bool Fresh;         // not seen yet
        public string Day;         // a line of its own before it: "Today"; null for none
        public string Action;      // a button under it: "Stop trying"; null for none
        public string Find;        // what a search found in it, to mark; null for none
        public object Tag;

        internal Rectangle Box;    // where it is, counted from the top of the conversation
        internal Rectangle MetaBox;
        internal Rectangle ActionBox;
        internal Size ActionSize;
        internal int DayTop;
        internal List<TextLine> Lines; // laid out here, for the marks; null when Windows wraps it
    }

    // One line of a message laid out by ChatView: where it starts in the text, and how long it is.
    internal struct TextLine
    {
        public int Start;
        public int Length;
    }

    internal sealed class ChatView : Control
    {
        private readonly SlimScroll down = new SlimScroll(false);
        private List<Bubble> items = new List<Bubble>();
        private int contentHeight;
        private int laidOutWidth = -1;

        // The buttons under messages, each kept for as long as its message
        // has one: the conversation is set again at every change, and a button
        // made anew each time would lose the keyboard and the pointer.
        private readonly Dictionary<object, FlatButton> actions = new Dictionary<object, FlatButton>();

        // Which buttons are shown, and whether the scroll bar is: kept here
        // and not asked of the controls, because a control on a page that is
        // not showing says it is not visible whatever it was told.
        private readonly HashSet<FlatButton> shown = new HashSet<FlatButton>();
        private bool scrolls;

        public ChatView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Surface;
            TabStop = false;
            down.ValueChanged += (s, e) =>
            {
                PlaceActions();
                Invalidate();
            };
            Controls.Add(down);
        }

        // The button under a message was pressed.
        public event Action<Bubble> ActionClicked;

        public string EmptyText { get; set; } = "";
        public Glyph EmptyGlyph { get; set; }

        // The message under the pointer when the right button went down: what
        // the right-click menu is about.
        public Bubble Pointed { get; private set; }

        public void SetItems(List<Bubble> list)
        {
            bool atEnd = down.Value + ViewHeight >= contentHeight - Theme.S(24);
            bool grew = list != null && list.Count != items.Count;
            // The same conversation with a message more at the end: the view
            // stays where it was scrolled up to (a message the search found,
            // being read), unless the new message is one just sent from here.
            if (grew && !atEnd && Appended(list) && !list[list.Count - 1].Mine)
            {
                grew = false;
            }
            items = list ?? new List<Bubble>();
            Pointed = null;
            SyncActions();
            Arrange();
            if (atEnd || grew)
            {
                down.Value = int.MaxValue / 2;
            }
            PlaceActions();
            Invalidate();
        }

        // Whether list is the conversation shown with messages added at its end.
        private bool Appended(List<Bubble> list)
        {
            int n = items.Count;
            return n > 0 && list.Count > n && ReferenceEquals(list[0].Tag, items[0].Tag) && ReferenceEquals(list[n - 1].Tag, items[n - 1].Tag);
        }

        // The view at the newest message, at the bottom.
        public void ToEnd()
        {
            down.Value = int.MaxValue / 2;
            PlaceActions();
            Invalidate();
        }

        // The view moved so that b is in it, in the middle where it can be:
        // a message the search found.
        public void Reveal(Bubble b)
        {
            if (b == null || laidOutWidth < 0 || !items.Contains(b))
            {
                return;
            }
            down.Value = b.Box.Y - Math.Max(0, (ViewHeight - b.Box.Height) / 2);
            PlaceActions();
            Invalidate();
        }

        // How far along a line the text before a place goes: the width of
        // text when what follows it is drawn on the same line. Spaces at its
        // end count, which a measure of the text alone may leave out.
        public static int Advance(string text, Font font)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }
            return Math.Max(0, Theme.Measure(text + "|", font).Width - Theme.Measure("|", font).Width);
        }

        // Text wrapped to width at its spaces, as Windows would: a word wider
        // than the whole line is cut where it fills it. Spaces where a line
        // breaks are not drawn.
        internal static List<TextLine> Lay(string text, Font font, int width)
        {
            var lines = new List<TextLine>();
            int n = text.Length, start = 0;
            while (start < n)
            {
                int fit = -1, from = start;
                while (true)
                {
                    int space = text.IndexOf(' ', from);
                    int end = (space < 0) ? n : space;
                    if (end > start && Theme.Measure(text.Substring(start, end - start), font).Width > width)
                    {
                        break;
                    }
                    fit = end;
                    if (space < 0)
                    {
                        break;
                    }
                    from = space + 1;
                }
                if (fit <= start)
                {
                    // One word wider than the line: as many letters as fit, one at least.
                    fit = start + 1;
                    while (fit < n && text[fit] != ' ' && Theme.Measure(text.Substring(start, fit + 1 - start), font).Width <= width)
                    {
                        fit++;
                    }
                    if (fit < n && char.IsLowSurrogate(text[fit]))
                    {
                        fit++; // never half of a character that takes two
                    }
                }
                lines.Add(new TextLine { Start = start, Length = fit - start });
                start = fit;
                while (start < n && text[start] == ' ')
                {
                    start++;
                }
            }
            if (lines.Count == 0)
            {
                lines.Add(new TextLine());
            }
            return lines;
        }

        // A button for each message that has one, and none left over.
        private void SyncActions()
        {
            var wanted = new HashSet<object>();
            foreach (Bubble b in items)
            {
                if (string.IsNullOrEmpty(b.Action))
                {
                    b.ActionSize = Size.Empty;
                    continue;
                }
                object key = b.Tag ?? b;
                FlatButton button;
                if (!actions.TryGetValue(key, out button))
                {
                    button = new FlatButton { Kind = ButtonKind.Secondary, Icon = Glyph.Close, Height = Theme.S(34), Visible = false };
                    button.Click += (s, e) =>
                    {
                        // Acted on when the click itself is over: what follows
                        // takes this button away.
                        var pressed = ((Control)s).Tag as Bubble;
                        if (pressed != null && IsHandleCreated)
                        {
                            BeginInvoke((Action)(() => ActionClicked?.Invoke(pressed)));
                        }
                    };
                    // The right-click menu comes up to this control from the
                    // button: it is then about the button's own message, with
                    // the mouse or with the keyboard's menu key.
                    button.MouseDown += (s, e) =>
                    {
                        if (e.Button == MouseButtons.Right)
                        {
                            Pointed = ((Control)s).Tag as Bubble;
                        }
                    };
                    button.GotFocus += (s, e) => Pointed = ((Control)s).Tag as Bubble;
                    actions[key] = button;
                    Controls.Add(button);
                }
                if (button.Text != b.Action)
                {
                    button.Text = b.Action;
                }
                button.AccessibleName = b.Action + ": " + b.Text;
                button.Tag = b;
                button.FitWidth();
                b.ActionSize = button.Size;
                if (button.Focused)
                {
                    Pointed = b;
                }
                wanted.Add(key);
            }
            foreach (object key in new List<object>(actions.Keys))
            {
                if (!wanted.Contains(key))
                {
                    FlatButton gone = actions[key];
                    if (gone.ContainsFocus)
                    {
                        // The keyboard stays here, where Enter and Space do
                        // nothing, and does not land on whatever is first on
                        // the page. Tab goes on to the box to write in.
                        Focus();
                    }
                    actions.Remove(key);
                    shown.Remove(gone);
                    Controls.Remove(gone);
                    gone.Dispose();
                }
            }
        }

        // Each button where its message is now, as the conversation is scrolled.
        private void PlaceActions()
        {
            if (actions.Count == 0)
            {
                return;
            }
            int top = down.Value;
            foreach (Bubble b in items)
            {
                FlatButton button;
                if (b.ActionBox.IsEmpty || !actions.TryGetValue(b.Tag ?? b, out button))
                {
                    continue;
                }
                var at = new Point(b.ActionBox.X, b.ActionBox.Y - top);
                if (button.Location != at)
                {
                    button.Location = at;
                }
                bool seen = at.Y + button.Height > 0 && at.Y < ClientSize.Height;
                if (shown.Contains(button) != seen)
                {
                    button.Visible = seen;
                    if (seen)
                    {
                        shown.Add(button);
                    }
                    else
                    {
                        shown.Remove(button);
                    }
                }
            }
        }

        private int ViewWidth { get { return Math.Max(0, ClientSize.Width - (scrolls ? down.Width : 0)); } }
        private int ViewHeight { get { return ClientSize.Height; } }

        private void Arrange()
        {
            if (ClientSize.Width <= 0)
            {
                return;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                Measure(ViewWidth);
                bool need = contentHeight > ClientSize.Height;
                if (need == scrolls)
                {
                    break;
                }
                scrolls = need;
                down.Visible = need;
            }
            down.SetBounds(ClientSize.Width - down.Width, 0, down.Width, ClientSize.Height);
            down.SetRange(contentHeight, Math.Max(1, ClientSize.Height));
            if (!scrolls && down.Value != 0)
            {
                down.Value = 0;
            }
            PlaceActions();
        }

        private void Measure(int view)
        {
            laidOutWidth = view;
            int side = Theme.S(16), padX = Theme.S(14), padY = Theme.S(9);
            int widest = Math.Max(Theme.S(120), Math.Min(Theme.S(640), (int)(view * 0.76f)));
            int y = Theme.S(14);
            foreach (Bubble b in items)
            {
                b.DayTop = -1;
                if (b.Day != null)
                {
                    b.DayTop = y;
                    y += Theme.S(36);
                }
                Font font = b.Fresh ? Theme.BodyBold : Theme.Body;
                Size text;
                b.Lines = null;
                if (MessageSearch.Has(b.Text, b.Find))
                {
                    b.Lines = Lay(b.Text, font, widest - padX * 2);
                    int longest = 0;
                    foreach (TextLine line in b.Lines)
                    {
                        longest = Math.Max(longest, Theme.Measure(b.Text.Substring(line.Start, line.Length), font).Width);
                    }
                    text = new Size(longest, b.Lines.Count * font.Height);
                }
                else
                {
                    text = Theme.MeasureWrappedSize(b.Text.Length > 0 ? b.Text : " ", font, widest - padX * 2);
                }
                int w = Math.Max(Theme.S(56), Math.Min(widest, text.Width + padX * 2 + Theme.S(2)));
                int h = text.Height + padY * 2;
                b.Box = new Rectangle(b.Mine ? view - side - w : side, y, w, h);
                y += h + Theme.S(4);
                int metaHeight = Theme.MeasureWrapped(b.Meta, Theme.Small, widest);
                b.MetaBox = new Rectangle(b.Mine ? view - side - widest : side + Theme.S(4), y, widest - Theme.S(4), metaHeight);
                y += metaHeight;
                b.ActionBox = Rectangle.Empty;
                if (!b.ActionSize.IsEmpty)
                {
                    y += Theme.S(8);
                    b.ActionBox = new Rectangle(b.Mine ? view - side - b.ActionSize.Width : side, y, b.ActionSize.Width, b.ActionSize.Height);
                    y += b.ActionSize.Height;
                }
                y += Theme.S(12);
            }
            contentHeight = y + Theme.S(4);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            bool atEnd = down.Value + ViewHeight >= contentHeight - Theme.S(24);
            Arrange();
            if (atEnd)
            {
                down.Value = int.MaxValue / 2;
            }
        }

        private Bubble ItemAt(Point p)
        {
            p.Y += down.Value;
            foreach (Bubble b in items)
            {
                if (b.Box.Contains(p))
                {
                    return b;
                }
            }
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (CanFocus)
            {
                Focus();
            }
            // A right-click says which message the menu is about; any other
            // click, that it is about none.
            Pointed = (e.Button == MouseButtons.Right) ? ItemAt(e.Location) : null;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Wheel(e.Delta);
            var handled = e as HandledMouseEventArgs;
            if (handled != null)
            {
                handled.Handled = true; // not passed on to the page, which would scroll it again
            }
        }

        // The wheel turned by delta (120 a notch). A touchpad sends many small
        // steps: what is left over is kept for the next.
        public void Wheel(int delta)
        {
            wheelLeft += delta * Theme.S(72);
            int move = wheelLeft / 120;
            wheelLeft -= move * 120;
            down.Value -= move;
        }

        private int wheelLeft;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int view = ViewWidth;
            if (view != laidOutWidth)
            {
                Measure(view);
                PlaceActions();
            }
            if (items.Count == 0)
            {
                PaintEmpty(g, new Rectangle(0, 0, view, ClientSize.Height));
                return;
            }

            int padX = Theme.S(14), padY = Theme.S(9), top = down.Value, bottom = top + ClientSize.Height;
            foreach (Bubble b in items)
            {
                if (Math.Max(b.MetaBox.Bottom, b.ActionBox.Bottom) < top || ((b.DayTop >= 0) ? b.DayTop : b.Box.Y) > bottom)
                {
                    continue;
                }
                if (b.DayTop >= 0)
                {
                    PaintDay(g, b.Day, new Rectangle(0, b.DayTop - top, view, Theme.S(30)));
                }

                Rectangle box = b.Box;
                box.Y -= top;
                Color ground = b.Mine ? Theme.LitSoft : (b.Fresh ? Theme.AmberSoft : Theme.Well);
                Color edge = b.Mine ? Theme.LitEdge : (b.Fresh ? Theme.Mix(Theme.AmberSoft, Theme.AmberInk, 0.45f) : Theme.Mix(Theme.Line, Theme.LineStrong, 0.45f));
                Color bar = b.Mine ? Theme.LitStrong : (b.Fresh ? Theme.Amber : Theme.LineStrong);
                Theme.Smooth(g);
                Theme.FillRound(g, ground, box, Theme.PanelCorner);
                Theme.StrokeRound(g, edge, box, Theme.PanelCorner, Theme.EdgeWidth);
                Theme.Fill(g, bar, new Rectangle(b.Mine ? box.Right - Theme.S(4) : box.X, box.Y, Theme.S(4), box.Height));
                if (b.Lines != null)
                {
                    PaintMarked(g, b, new Rectangle(box.X + padX, box.Y + padY, box.Width - padX * 2 + Theme.S(2), box.Height - padY * 2));
                }
                else
                {
                    Theme.Draw(g, b.Text, b.Fresh ? Theme.BodyBold : Theme.Body,
                        new Rectangle(box.X + padX, box.Y + padY, box.Width - padX * 2 + Theme.S(2), box.Height - padY * 2), Theme.Text, Theme.Wrapped);
                }

                Rectangle meta = b.MetaBox;
                meta.Y -= top;
                Color ink = (b.MetaTone == Tone.None) ? Theme.TextMuted : Theme.InkOf(b.MetaTone);
                Theme.Draw(g, b.Meta, Theme.Small, meta, ink, b.Mine ? (Theme.Wrapped | TextFormatFlags.Right) : Theme.Wrapped);
            }
        }

        // A message laid out line by line, with a highlighter's mark behind
        // each place a word of the search is: a place that runs over the end
        // of a line is marked on both.
        private static void PaintMarked(Graphics g, Bubble b, Rectangle r)
        {
            Font font = b.Fresh ? Theme.BodyBold : Theme.Body;
            int lineHeight = font.Height, y = r.Y;
            List<TextMark> marks = MessageSearch.Marks(b.Text, b.Find);
            Theme.Smooth(g);
            foreach (TextLine line in b.Lines)
            {
                string text = b.Text.Substring(line.Start, line.Length);
                int end = line.Start + line.Length;
                foreach (TextMark m in marks)
                {
                    int from = Math.Max(m.Start, line.Start), to = Math.Min(m.End, end);
                    if (from >= to)
                    {
                        continue;
                    }
                    int x0 = r.X + Advance(b.Text.Substring(line.Start, from - line.Start), font);
                    int x1 = r.X + Advance(b.Text.Substring(line.Start, to - line.Start), font);
                    Theme.FillRound(g, Theme.Found, new RectangleF(x0 - Theme.S(2), y, x1 - x0 + Theme.S(4), lineHeight), Theme.S(1f));
                }
                Theme.Draw(g, text, font, new Rectangle(r.X, y, Math.Max(r.Width, Theme.Measure(text, font).Width + Theme.S(2)), lineHeight), Theme.Text, Theme.Plain | TextFormatFlags.SingleLine);
                y += lineHeight;
            }
        }

        // "Today", on a small plate in the middle of a line across.
        private void PaintDay(Graphics g, string day, Rectangle r)
        {
            int width = Theme.LegendWidth(day), padX = Theme.S(10), height = Theme.LegendHeight + Theme.S(8);
            int y = r.Y + r.Height / 2;
            Theme.Hairline(g, Theme.Line, r.X + Theme.S(16), y, r.Right - Theme.S(16));
            var plate = new Rectangle(r.X + (r.Width - width) / 2 - padX, y - height / 2, width + padX * 2, height);
            Theme.Smooth(g);
            Theme.FillRound(g, Theme.Legend, plate, Theme.Corner);
            Theme.StrokeRound(g, Theme.Line, plate, Theme.Corner, Theme.EdgeWidth);
            Theme.DrawLegend(g, day, plate, Theme.TextSoft, 0);
        }

        private void PaintEmpty(Graphics g, Rectangle r)
        {
            if (string.IsNullOrEmpty(EmptyText) || r.Height < Theme.S(60))
            {
                return;
            }
            int width = Math.Min(r.Width - Theme.S(40), Theme.S(480));
            if (width <= Theme.S(60))
            {
                return;
            }
            int textHeight = Theme.MeasureWrapped(EmptyText, Theme.Body, width);
            int icon = (EmptyGlyph != Glyph.None && r.Height > Theme.S(170)) ? Theme.S(56) : 0;
            int y = r.Y + Math.Max(Theme.S(10), (r.Height - textHeight - icon - ((icon > 0) ? Theme.S(14) : 0)) * 2 / 5);
            if (icon > 0)
            {
                Icons.DrawChip(g, EmptyGlyph, Tone.Grey, new RectangleF(r.X + (r.Width - icon) / 2f, y, icon, icon));
                y += icon + Theme.S(14);
            }
            Theme.Draw(g, EmptyText, Theme.Body, new Rectangle(r.X + (r.Width - width) / 2, y, width, textHeight + Theme.S(4)),
                Theme.TextMuted, Theme.Wrapped | TextFormatFlags.HorizontalCenter);
        }
    }
}
