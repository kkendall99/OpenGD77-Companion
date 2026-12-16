// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The list every page uses: rows and columns drawn here, in place of Windows'
// own list. Ruled like a ledger: a strip of headings in small capitals with a
// line between each two, and a line under every row. It asks for a row only
// when that row is on screen, so twenty thousand packets cost no more than
// twenty. A row can be
// picked with the mouse or the arrow keys; a double-click or Enter "opens" it;
// a click on a heading sorts (the page does the sorting); the line between two
// headings can be dragged to make a column wider.
//
// A cell is words, and optionally a small picture before them, a compass
// arrow before them, or the words as a tag. A row may carry a tone (amber: for
// you; the display's light: where the radio is now) and a flash that fades,
// for a station just heard.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    internal sealed class ListColumn
    {
        public string Title = "";
        public int Width;        // in pixels on this screen
        public bool Fill;        // takes whatever width the others leave, never less than Width
        public bool Right;       // numbers: against the right edge
        public bool Sortable;
        public bool Keep;        // never made narrower to fit a small window: the callsign, the name
        public bool Button;      // its cells are keys: the pointer is a hand over them, and a click raises CellClicked
        public string Tip;       // a Button column's tip: what its key does
        public bool Tick;        // its cells are tick boxes (Cell.Ticked), its heading a box that ticks them all (DataList.HeadingTick); a click on either raises CellClicked or HeadingClicked
        public string HeadTip;   // the tip over its heading
        public bool PlainHead;   // a Tick column whose heading is its title, not a box that ticks them all
    }

    internal struct Cell
    {
        public string Text;
        public bool Bold;
        public bool Soft;         // quieter than the row's main words
        public Color Color;       // Empty: the usual
        public Tone Tag;          // not None: the words are drawn as a tag
        public Glyph Chip;        // a picture on a small plate before the words
        public Tone ChipTone;
        public bool Bare;         // the picture alone, small, with no plate: a key in a row
        public double? Bearing;   // a compass arrow before the words
        public string After;      // a tag after the words: "on now"
        public Tone AfterTone;
        public bool Ticked;       // in a Tick column: the box is ticked

        public static Cell Of(string text)
        {
            return new Cell { Text = text };
        }
    }

    internal struct RowLook
    {
        public Tone Tone;         // the whole row tinted, with a bar at its left
        public float Flash;       // 0 to 1: lit as the radio's display is, and the page fades it out
    }

    internal sealed class DataList : Control
    {
        private readonly List<ListColumn> columns = new List<ListColumn>();
        private readonly SlimScroll down = new SlimScroll(false);
        private readonly SlimScroll across = new SlimScroll(true);
        private readonly ToolTip tip = new ToolTip { InitialDelay = 600, ReshowDelay = 200, AutoPopDelay = 20000 };
        private int[] lefts = new int[0];
        private int[] widths = new int[0];
        private int rowCount;
        private int selected = -1;
        private int hoverRow = -1;
        private int hoverColumn = -1;
        private int hoverHeading = -1;
        private int resizing = -1;       // the column whose right edge is being dragged
        private int pressedRow = -1;     // the row the left button went down on, until it comes up
        private int resizeFrom;
        private int resizeWidth;
        private int pressedHeading = -1;
        private string tipShown;
        private bool sized;              // the user has dragged a column: the widths are theirs
        private float squeeze = 1f;      // columns drawn this much narrower, to fit a small window
        private int wheelLeft;           // what a touchpad's small steps have not yet added up to

        public DataList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
            BackColor = Theme.Surface;
            Font = Theme.Body;
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            RowHeight = Theme.S(40);
            HeaderHeight = LegendStrip.High;
            down.ValueChanged += (s, e) => { Invalidate(); UpdateHover(); };
            across.ValueChanged += (s, e) => Invalidate();
            Controls.Add(down);
            Controls.Add(across);
        }

        // What the list shows. Row and column count from 0.
        public Func<int, int, Cell> CellAt { get; set; }
        public Func<int, RowLook> LookAt { get; set; }
        public Func<int, string> TipAt { get; set; }
        public Func<CheckState> HeadingTick { get; set; }   // the box in a Tick column's heading: none, some or all ticked

        // In place of cells: the page draws the whole row itself.
        // (the list, where, which row, picked, under the pointer)
        public Action<Graphics, Rectangle, int, bool, bool> PaintRow { get; set; }

        public int RowHeight { get; set; }
        public int HeaderHeight { get; set; }
        public bool ShowHeader { get; set; } = true;
        public int SortColumn { get; set; } = -1;
        public bool SortDown { get; set; } = true;
        public string EmptyText { get; set; } = "";
        public Glyph EmptyGlyph { get; set; }
        public bool Lines { get; set; } = true;      // a line under each row

        public event EventHandler SelectedIndexChanged;
        public event Action<int> RowActivated;       // double-click, or Enter
        public event Action<int> RowClicked;         // one click: the left button pressed and let go on the same row
        public event Action<int> RowDoubleClicked;   // a double click on a row, outside its Button and Tick columns, OneClick or not
        public event Action<int, int> CellClicked;   // one click in a Button or Tick column (or Space, in a Tick column): the row and the column

        // A list whose rows act on one click (RowClicked): the pointer is a
        // hand over them, and a double-click is a click and no more. Enter
        // still raises RowActivated.
        public bool OneClick { get; set; }

        // A list that always has a row picked once it has had one: a click
        // under its last row leaves the row picked as it is.
        public bool KeepSelection { get; set; }

        // The rows have become others while the button was down: letting it
        // go is not a click on whatever is under the pointer now.
        public void ForgetPress()
        {
            pressedRow = -1;
        }
        public event Action<int> HeadingClicked;
        public event Action<int> RowCopy;            // Ctrl+C on a row
        public event Action<int> RowDelete;          // the Delete key on a row

        public ListColumn Add(string title, int width, bool right = false, bool fill = false, bool sortable = false)
        {
            var c = new ListColumn { Title = title, Width = width, Right = right, Fill = fill, Sortable = sortable };
            columns.Add(c);
            Arrange();
            return c;
        }

        public IList<ListColumn> Columns { get { return columns; } }

        // When the pointer last moved or pressed on the list (Clock.Now).
        public long PointerActiveAt { get; private set; } = Clock.LongAgo;

        public int RowCount
        {
            get { return rowCount; }
            set
            {
                rowCount = Math.Max(0, value);
                if (selected >= rowCount)
                {
                    Pick(-1, false);
                }
                Arrange();
                Invalidate();
                UpdateHover();
            }
        }

        // The data changed; the number of rows did not.
        public void Reload()
        {
            Invalidate();
            tipShown = null;
        }

        public int SelectedIndex
        {
            get { return selected; }
            set { Pick((value >= 0 && value < rowCount) ? value : -1, false); }
        }

        private void Pick(int row, bool show)
        {
            if (row != selected)
            {
                selected = row;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
            if (show && row >= 0)
            {
                EnsureVisible(row);
            }
        }

        public void EnsureVisible(int row)
        {
            if (row < 0 || row >= rowCount)
            {
                return;
            }
            int top = row * RowHeight, body = BodyHeight;
            if (top < down.Value)
            {
                down.Value = top;
            }
            else if (top + RowHeight > down.Value + body)
            {
                down.Value = top + RowHeight - body;
            }
        }

        // A list that has no size yet (its page has never been shown) goes to
        // its end when it gets one.
        private bool endWanted;

        public void ScrollToEnd()
        {
            if (ClientSize.Height <= 0)
            {
                endWanted = true;
                return;
            }
            down.Value = int.MaxValue / 2;
        }

        // True when the last row is in view: a list that grows at its end
        // follows it. A list never yet shown counts as at its end.
        public bool AtEnd
        {
            get { return ClientSize.Height <= 0 || endWanted || down.Value + BodyHeight >= rowCount * RowHeight - RowHeight; }
        }

        // The first rows were taken away (the oldest lines of a long list):
        // what is in view and what is picked stay the lines they were.
        public void RemovedFromStart(int rows)
        {
            if (rows <= 0)
            {
                return;
            }
            if (selected >= 0)
            {
                selected = (selected >= rows) ? selected - rows : -1;
            }
            rowCount = Math.Max(0, rowCount - rows);
            int value = Math.Max(0, down.Value - rows * RowHeight);
            Arrange();
            down.Value = value;
            Invalidate();
        }

        // ------------------------------------------------------------------
        // Where things are

        private int Top0 { get { return ShowHeader ? HeaderHeight : 0; } }

        private int ViewWidth { get { return Math.Max(0, ClientSize.Width - (down.Visible ? down.Width : 0)); } }

        private int BodyHeight { get { return Math.Max(0, ClientSize.Height - Top0 - (across.Visible ? across.Height : 0)); } }

        private void Arrange()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }

            // Whether each scroll bar is needed depends on the other: twice round settles it.
            for (int pass = 0; pass < 2; pass++)
            {
                int view = ViewWidth;
                int fixedWidth = 0, fills = 0, fillMin = 0;
                foreach (ListColumn c in columns)
                {
                    if (c.Fill)
                    {
                        fills++;
                        fillMin += c.Width;
                    }
                    else
                    {
                        fixedWidth += c.Width;
                    }
                }
                // In a window too small for the columns they are all made a
                // little narrower, before a bar to scroll sideways is needed:
                // a small screen set to large text. Not once the user has
                // set a width by hand.
                squeeze = 1f;
                int kept = 0;
                foreach (ListColumn c in columns)
                {
                    kept += c.Keep ? c.Width : 0;
                }
                int loose = fixedWidth + fillMin - kept;
                if (!sized && view > 0 && loose > 0 && kept + loose > view)
                {
                    // No further than words like "Distance" and "16 min ago" still fit.
                    squeeze = Math.Max(0.88f, (view - kept) / (float)loose);
                }
                int taken = 0;
                foreach (ListColumn c in columns)
                {
                    taken += Drawn(c);
                }
                int spare = Math.Max(0, view - taken);
                lefts = new int[columns.Count];
                widths = new int[columns.Count];
                int x = 0;
                for (int i = 0; i < columns.Count; i++)
                {
                    int w = Drawn(columns[i]);
                    if (columns[i].Fill)
                    {
                        w += spare / fills;
                    }
                    lefts[i] = x;
                    widths[i] = w;
                    x += w;
                }
                int total = (columns.Count > 0) ? x : view;
                bool needAcross = total > view + 1;
                bool needDown = rowCount * RowHeight > ClientSize.Height - Top0 - (needAcross ? across.Height : 0);
                bool changed = needAcross != across.Visible || needDown != down.Visible;
                across.Visible = needAcross;
                down.Visible = needDown;
                across.SetRange(total, Math.Max(1, ViewWidth));
                down.SetRange(rowCount * RowHeight, Math.Max(1, BodyHeight));
                if (!changed)
                {
                    break;
                }
            }
            down.SetBounds(ClientSize.Width - down.Width, Top0, down.Width, Math.Max(0, ClientSize.Height - Top0 - (across.Visible ? across.Height : 0)));
            across.SetBounds(0, ClientSize.Height - across.Height, Math.Max(0, ClientSize.Width - (down.Visible ? down.Width : 0)), across.Height);
            if (endWanted)
            {
                endWanted = false;
                down.Value = int.MaxValue / 2;
            }
            if (!down.Visible && down.Value != 0)
            {
                down.Value = 0;
            }
            if (!across.Visible && across.Value != 0)
            {
                across.Value = 0;
            }
        }

        // A column's width as drawn: its own, or a little less in a small window.
        private int Drawn(ListColumn c)
        {
            return c.Keep ? c.Width : (int)(c.Width * squeeze);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrange();
        }

        private int RowAtY(int y)
        {
            if (y < Top0 || y >= Top0 + BodyHeight)
            {
                return -1;
            }
            int row = (y - Top0 + down.Value) / RowHeight;
            return (row >= 0 && row < rowCount) ? row : -1;
        }

        private int ColumnAtX(int x)
        {
            if (x >= ViewWidth)
            {
                return -1;
            }
            int at = x + across.Value;
            for (int i = 0; i < columns.Count; i++)
            {
                if (at >= lefts[i] && at < lefts[i] + widths[i])
                {
                    return i;
                }
            }
            return -1;
        }

        // The column whose right edge is at x, for dragging: -1 if none there.
        private int EdgeAtX(int x)
        {
            int at = x + across.Value, reach = Theme.S(5);
            for (int i = columns.Count - 1; i >= 0; i--)
            {
                if (!columns[i].Fill && Math.Abs(at - (lefts[i] + widths[i])) <= reach)
                {
                    return i;
                }
            }
            return -1;
        }

        // ------------------------------------------------------------------
        // The mouse and the keyboard

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointerActiveAt = Clock.Now;
            Focus();
            if (ShowHeader && e.Y < HeaderHeight)
            {
                if (e.Button == MouseButtons.Left)
                {
                    int edge = EdgeAtX(e.X);
                    if (edge >= 0)
                    {
                        if (!sized)
                        {
                            // From here the widths are the user's: each column
                            // keeps the width it is drawn at now.
                            sized = true;
                            foreach (ListColumn c in columns)
                            {
                                c.Width = Math.Max(Theme.S(48), Drawn(c));
                            }
                            Arrange();
                        }
                        resizing = edge;
                        resizeFrom = e.X;
                        resizeWidth = columns[edge].Width;
                        Capture = true;
                    }
                    else
                    {
                        pressedHeading = ColumnAtX(e.X);
                    }
                }
                return;
            }
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)
            {
                int row = RowAtY(e.Y);
                if (row >= 0 || !KeepSelection)
                {
                    Pick(row, true);
                }
                // The second press of a double-click is not another click;
                // in a tick box it is: a box ticked and unticked quickly.
                int column = ColumnAtX(e.X);
                bool tick = column >= 0 && columns[column].Tick;
                pressedRow = (e.Button == MouseButtons.Left && (e.Clicks == 1 || tick)) ? row : -1;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointerActiveAt = Clock.Now;
            if (resizing >= 0 && (e.Button & MouseButtons.Left) == 0)
            {
                resizing = -1; // the button came up somewhere this list was not told of
            }
            if (resizing >= 0)
            {
                columns[resizing].Width = Math.Max(Theme.S(48), resizeWidth + e.X - resizeFrom);
                Arrange();
                Invalidate();
                return;
            }
            bool onHeader = ShowHeader && e.Y < HeaderHeight;
            int heading = onHeader ? ColumnAtX(e.X) : -1;
            bool sorts = Clickable(heading);
            bool onRow = !onHeader && Enabled && RowAtY(e.Y) >= 0;
            int column = onRow ? ColumnAtX(e.X) : -1;
            bool key = column >= 0 && (columns[column].Button || columns[column].Tick);
            Cursor = (onHeader && EdgeAtX(e.X) >= 0) ? Cursors.VSplit
                   : (sorts || key || (OneClick && onRow)) ? Cursors.Hand : Cursors.Default;
            if (heading != hoverHeading)
            {
                hoverHeading = heading;
                Invalidate();
            }
            UpdateHover(e.Location);
        }

        private bool Clickable(int heading)
        {
            return heading >= 0 && heading < columns.Count && (columns[heading].Sortable || HeadingBox(heading));
        }

        // A Tick column's heading is a box that ticks them all when the page
        // says how it stands (HeadingTick); otherwise it is the column's title.
        private bool HeadingBox(int column)
        {
            return columns[column].Tick && HeadingTick != null && !columns[column].PlainHead;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (resizing >= 0)
            {
                resizing = -1;
                Capture = false;
                return;
            }
            if (pressedHeading >= 0 && ShowHeader && e.Y < HeaderHeight && ColumnAtX(e.X) == pressedHeading && Clickable(pressedHeading))
            {
                HeadingClicked?.Invoke(pressedHeading);
            }
            pressedHeading = -1;

            int row = pressedRow;
            pressedRow = -1;
            if (row >= 0 && e.Button == MouseButtons.Left && !(ShowHeader && e.Y < HeaderHeight) && RowAtY(e.Y) == row)
            {
                int column = ColumnAtX(e.X);
                if (column >= 0 && (columns[column].Button || columns[column].Tick))
                {
                    CellClicked?.Invoke(row, column);
                    return;
                }
                RowClicked?.Invoke(row);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverHeading = -1;
            SetHover(-1, -1);
        }

        // Another window took the mouse in the middle of a drag (Alt+Tab, a
        // message box): the drag is over.
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                resizing = -1;
                pressedHeading = -1;
                pressedRow = -1;
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int row = RowAtY(e.Y);
            int column = ColumnAtX(e.X);
            if (e.Button == MouseButtons.Left && row >= 0 && !(ShowHeader && e.Y < HeaderHeight) && !(column >= 0 && (columns[column].Button || columns[column].Tick)))
            {
                RowDoubleClicked?.Invoke(row);
                if (!OneClick)
                {
                    RowActivated?.Invoke(row);
                }
            }
        }

        // Three rows a notch. Shift and the wheel move sideways. A touchpad
        // sends many small steps: what is left over is kept for the next.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointerActiveAt = Clock.Now;
            wheelLeft += e.Delta * 3 * RowHeight;
            int move = wheelLeft / 120;
            wheelLeft -= move * 120;
            if ((ModifierKeys & Keys.Shift) != 0 && across.Visible)
            {
                across.Value -= move;
            }
            else
            {
                down.Value -= move;
            }
            var handled = e as HandledMouseEventArgs;
            if (handled != null)
            {
                handled.Handled = true; // not passed on to the page around the list
            }
        }

        private void UpdateHover()
        {
            if (IsHandleCreated && Visible)
            {
                UpdateHover(PointToClient(Cursor.Position));
            }
        }

        private void UpdateHover(Point p)
        {
            bool inside = ClientRectangle.Contains(p) && p.X < ViewWidth;
            bool onHeader = inside && ShowHeader && p.Y < HeaderHeight;
            SetHover(inside ? RowAtY(p.Y) : -1, inside ? ColumnAtX(p.X) : -1, onHeader);
        }

        private void SetHover(int row, int column, bool onHeader = false)
        {
            if (row != hoverRow)
            {
                hoverRow = row;
                Invalidate();
            }
            else if (column != hoverColumn && row >= 0 && (IsTick(column) || IsTick(hoverColumn)))
            {
                InvalidateRow(row); // the tick box's edge darkens under the pointer
            }
            hoverColumn = column;

            // The tip: what the page says about the row, else the cell's own
            // words when they did not fit.
            string text = null;
            if (onHeader && column >= 0)
            {
                text = columns[column].HeadTip;
            }
            else if (row >= 0 && column >= 0 && columns[column].Button)
            {
                text = columns[column].Tip;
            }
            else if (row >= 0)
            {
                text = (TipAt != null) ? TipAt(row) : null;
                if (string.IsNullOrEmpty(text) && column >= 0 && CellAt != null && PaintRow == null)
                {
                    Cell c = CellAt(row, column);
                    // A tag is as wide as its capitals and its plate, not as its words.
                    int needs = string.IsNullOrEmpty(c.Text) ? 0
                              : (c.Tag != Tone.None) ? Theme.TagWidth(c.Text) : Theme.Measure(c.Text, FontOf(c)).Width;
                    if (needs > widths[column] - Theme.S(12) * 2 - ((column == 0) ? FirstInset : 0))
                    {
                        text = c.Text;
                    }
                }
            }
            if (text != tipShown)
            {
                tipShown = text;
                tip.SetToolTip(this, string.IsNullOrEmpty(text) ? null : Shorten(text));
            }
        }

        // An & would be taken for a shortcut mark, and a very long line would run off the screen.
        private static string Shorten(string text)
        {
            text = text.Replace("&", "&&");
            return (text.Length > 300) ? text.Substring(0, 300) + "..." : text;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Left:
                case Keys.Right:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                case Keys.Enter:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled)
            {
                return;
            }
            // Sideways, when the columns do not all fit.
            if ((e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) && across.Visible)
            {
                across.Value += ((e.KeyCode == Keys.Left) ? -1 : 1) * Theme.S(80);
                e.Handled = true;
                return;
            }
            if (rowCount == 0)
            {
                return;
            }
            int pageRows = Math.Max(1, BodyHeight / RowHeight - 1);
            int to = selected;
            switch (e.KeyCode)
            {
                case Keys.Up: to = (selected < 0) ? 0 : selected - 1; break;
                case Keys.Down: to = selected + 1; break;
                case Keys.PageUp: to = selected - pageRows; break;
                case Keys.PageDown: to = selected + pageRows; break;
                case Keys.Home: to = 0; break;
                case Keys.End: to = rowCount - 1; break;
                case Keys.Enter:
                    if (selected >= 0)
                    {
                        RowActivated?.Invoke(selected);
                    }
                    e.Handled = true;
                    return;
                case Keys.C:
                    if (e.Control && selected >= 0)
                    {
                        RowCopy?.Invoke(selected);
                        e.Handled = true;
                    }
                    return;
                case Keys.Space:
                    int box = (selected >= 0) ? TickColumn : -1;
                    if (box >= 0)
                    {
                        CellClicked?.Invoke(selected, box);
                        e.Handled = true;
                    }
                    return;
                case Keys.Delete:
                    if (selected >= 0 && RowDelete != null)
                    {
                        RowDelete(selected);
                        e.Handled = true;
                    }
                    return;
                default:
                    return;
            }
            Pick(Math.Max(0, Math.Min(rowCount - 1, to)), true);
            e.Handled = true;
        }

        private bool IsTick(int column)
        {
            return column >= 0 && column < columns.Count && columns[column].Tick;
        }

        // The first Tick column: -1 if none.
        private int TickColumn
        {
            get { return columns.FindIndex(c => c.Tick); }
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tip.Dispose();
            }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------
        // Drawing

        private Font FontOf(Cell c)
        {
            return c.Bold ? Theme.BodyBold : Font;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int view = ViewWidth, top = Top0, body = BodyHeight;

            // Only what needs drawing again is drawn: when one row fades, one row.
            Rectangle dirty = e.ClipRectangle;
            var bodyArea = new Rectangle(0, top, view, body);
            if (rowCount == 0)
            {
                PaintEmpty(g, bodyArea);
            }
            else if (dirty.IntersectsWith(bodyArea))
            {
                g.SetClip(Rectangle.Intersect(bodyArea, dirty));
                int first = down.Value / RowHeight;
                int last = Math.Min(rowCount - 1, (down.Value + body) / RowHeight);
                for (int row = first; row <= last; row++)
                {
                    var r = new Rectangle(0, top + row * RowHeight - down.Value, view, RowHeight);
                    if (r.IntersectsWith(dirty))
                    {
                        PaintOneRow(g, row, r);
                    }
                }
                g.ResetClip();
            }

            if (ShowHeader && dirty.Top < HeaderHeight)
            {
                PaintHeader(g, view);
            }
            if (across.Visible && down.Visible)
            {
                // The square where the two bars meet is track too.
                Theme.Fill(g, Theme.Hover, new Rectangle(down.Left, across.Top, down.Width, across.Height));
            }

            // Where the keyboard is, once the keyboard is being used.
            if (Focused && ShowFocusCues && body > Theme.S(8) && view > Theme.S(8))
            {
                Theme.Smooth(g);
                float line = Theme.S(2f);
                Theme.StrokeRound(g, Theme.Blue, new RectangleF(0, top, view, body), 0f, line);
            }
        }

        // One row needs drawing again, and nothing else.
        public void InvalidateRow(int row)
        {
            var r = new Rectangle(0, Top0 + row * RowHeight - down.Value, ViewWidth, RowHeight);
            r.Intersect(new Rectangle(0, Top0, ViewWidth, BodyHeight));
            if (r.Width > 0 && r.Height > 0)
            {
                Invalidate(r);
            }
        }

        private void PaintEmpty(Graphics g, Rectangle r)
        {
            if (string.IsNullOrEmpty(EmptyText) || r.Height < Theme.S(60))
            {
                return;
            }
            int width = Math.Min(r.Width - Theme.S(40), Theme.S(520));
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

        private void PaintOneRow(Graphics g, int row, Rectangle r)
        {
            bool picked = row == selected;
            bool under = row == hoverRow && Enabled;
            RowLook look = (LookAt != null) ? LookAt(row) : default(RowLook);

            // The ground of the row, from edge to edge, the line under it, and
            // at its left a bar that marks it.
            Color ground = Color.Empty;
            if (look.Tone != Tone.None)
            {
                ground = Theme.Soft(look.Tone);
            }
            if (picked)
            {
                ground = (look.Tone != Tone.None) ? Theme.Mix(Theme.Soft(look.Tone), Theme.Selected, 0.55f) : Theme.Selected;
            }
            else if (under)
            {
                ground = (look.Tone != Tone.None) ? Theme.Mix(Theme.Soft(look.Tone), Theme.TextMuted, 0.10f) : Theme.Hover;
            }
            if (look.Flash > 0.01f)
            {
                ground = Theme.Mix(ground.IsEmpty ? BackColor : ground, Theme.LitSoft, Math.Min(1f, look.Flash));
            }
            int rule = Lines ? Theme.EdgeWidth : 0;
            if (!ground.IsEmpty)
            {
                Theme.Fill(g, ground, new Rectangle(r.X, r.Y, r.Width, r.Height - rule));
            }
            if (Lines)
            {
                Theme.Hairline(g, Theme.Line, r.X, r.Bottom - rule, r.Right);
            }
            if (picked || look.Tone != Tone.None)
            {
                Color mark = (look.Tone != Tone.None) ? Theme.Strong(look.Tone) : Theme.MainKeyBottom;
                Theme.Fill(g, mark, new Rectangle(r.X, r.Y, Theme.S(4), r.Height - rule));
            }

            if (PaintRow != null)
            {
                PaintRow(g, r, row, picked, under);
                return;
            }
            if (CellAt == null)
            {
                return;
            }
            rowTone = look.Tone;
            for (int i = 0; i < columns.Count; i++)
            {
                var cell = new Rectangle(r.X + lefts[i] - across.Value, r.Y, widths[i], r.Height);
                if (cell.Right < 0 || cell.X > r.Right)
                {
                    continue;
                }
                if (i == 0)
                {
                    // Clear of the bar that marks the row.
                    cell = new Rectangle(cell.X + FirstInset, cell.Y, cell.Width - FirstInset, cell.Height);
                }
                Cell c = CellAt(row, i);
                if (columns[i].Tick)
                {
                    DrawTickBox(g, cell, c.Ticked ? CheckState.Checked : CheckState.Unchecked, under && i == hoverColumn, Enabled);
                    continue;
                }
                PaintCell(g, c, cell, columns[i].Right);
            }
        }

        // The first column starts this much further in than its edge.
        private static int FirstInset
        {
            get { return Theme.S(6); }
        }

        private Tone rowTone; // of the row being drawn

        private void PaintCell(Graphics g, Cell c, Rectangle cell, bool right)
        {
            int pad = Theme.S(12);
            var r = new Rectangle(cell.X + pad, cell.Y, cell.Width - pad * 2, cell.Height);
            if (r.Width <= 0)
            {
                return;
            }
            if (c.Chip != Glyph.None && c.Bare)
            {
                int side = Theme.S(16);
                Icons.Draw(g, c.Chip, new RectangleF(r.X, r.Y + (r.Height - side) / 2f, side, side), Enabled ? Theme.InkOf(c.ChipTone) : Theme.Disabled, 1.8f);
                r = new Rectangle(r.X + side + Theme.S(8), r.Y, r.Width - side - Theme.S(8), r.Height);
            }
            else if (c.Chip != Glyph.None)
            {
                int side = Math.Min(Theme.S(28), r.Height - Theme.S(8));
                Icons.DrawChip(g, c.Chip, Enabled ? c.ChipTone : Tone.Grey, new RectangleF(r.X, r.Y + (r.Height - side) / 2f, side, side));
                r = new Rectangle(r.X + side + Theme.S(10), r.Y, r.Width - side - Theme.S(10), r.Height);
            }
            if (c.Bearing.HasValue)
            {
                int side = Theme.S(16);
                Icons.DrawBearing(g, c.Bearing.Value, new RectangleF(r.X, r.Y + (r.Height - side) / 2f, side, side), Enabled ? Theme.BlueInk : Theme.Disabled);
                r = new Rectangle(r.X + side + Theme.S(7), r.Y, r.Width - side - Theme.S(7), r.Height);
            }
            if (r.Width <= 0 || string.IsNullOrEmpty(c.Text))
            {
                return;
            }
            if (c.Tag != Tone.None)
            {
                Theme.Smooth(g);
                if (Enabled && c.Tag == Tone.Amber && rowTone == Tone.Amber)
                {
                    // On a row of its own colour a soft tag would not show.
                    Theme.Tag(g, c.Text, r, Theme.Amber, Theme.OnAmber);
                }
                else
                {
                    Theme.Tag(g, c.Text, r, Enabled ? c.Tag : Tone.Grey);
                }
                return;
            }

            Font font = FontOf(c);
            Color ink = !Enabled ? Theme.Disabled : (!c.Color.IsEmpty ? c.Color : (c.Soft ? Theme.TextSoft : Theme.Text));
            if (!string.IsNullOrEmpty(c.After))
            {
                int tag = Theme.TagWidth(c.After);
                int words = Math.Min(Theme.Measure(c.Text, font).Width, Math.Max(0, r.Width - tag - Theme.S(10)));
                Theme.Draw(g, c.Text, font, new Rectangle(r.X, r.Y, words, r.Height), ink);
                Theme.Smooth(g);
                Theme.Tag(g, c.After, new Rectangle(r.X + words + Theme.S(10), r.Y, r.Width - words - Theme.S(10), r.Height), Enabled ? c.AfterTone : Tone.Grey);
                return;
            }
            Theme.Draw(g, c.Text, font, r, ink, right ? (Theme.OneLine | TextFormatFlags.Right) : Theme.OneLine);
        }

        // A box with softly rounded corners, in the middle of where: empty, or lit
        // as the radio's display is with a tick (all) or a bar (some) in it.
        public static void DrawTickBox(Graphics g, Rectangle where, CheckState state, bool hover, bool enabled)
        {
            int side = Math.Min(Theme.S(18), Math.Min(where.Width, where.Height) - Theme.S(4));
            if (side <= Theme.S(6))
            {
                return;
            }
            var box = new Rectangle(where.X + (where.Width - side) / 2, where.Y + (where.Height - side) / 2, side, side);
            bool on = state != CheckState.Unchecked;
            Color face = !enabled ? Theme.Surface : (on ? Theme.Lit : Color.White);
            Color edge = !enabled ? Theme.Disabled : (on ? Theme.LitStrong : (hover ? Theme.Text : Theme.LineStrong));
            SmoothingMode before = g.SmoothingMode;
            Theme.Smooth(g);
            float radius = Theme.S(3f);
            Theme.FillRound(g, edge, box, radius);
            int w = Theme.EdgeWidth * ((hover && enabled) ? 2 : 1);
            Theme.FillRound(g, face, new Rectangle(box.X + w, box.Y + w, box.Width - w * 2, box.Height - w * 2), Math.Max(0f, radius - w));
            g.SmoothingMode = before;
            Color ink = enabled ? Theme.LitDark : Theme.Disabled;
            if (state == CheckState.Checked)
            {
                Icons.Draw(g, Glyph.Check, new RectangleF(box.X, box.Y, box.Width, box.Height), ink, 3.2f);
            }
            else if (state == CheckState.Indeterminate)
            {
                int bar = Math.Max(2, Theme.S(3));
                Theme.Fill(g, ink, new Rectangle(box.X + side / 4, box.Y + (side - bar) / 2, side - side / 2, bar));
            }
        }

        // The strip of headings: small capitals, a line between each two, a
        // hard line under all of it.
        private void PaintHeader(Graphics g, int view)
        {
            int edge = Theme.EdgeWidth;
            Theme.Fill(g, Theme.Legend, new Rectangle(0, 0, ClientSize.Width, HeaderHeight));
            g.SetClip(new Rectangle(0, 0, view, HeaderHeight));
            int pad = Theme.S(12);
            for (int i = 0; i < columns.Count; i++)
            {
                ListColumn c = columns[i];
                int left = lefts[i] - across.Value;
                bool lifted = Enabled && Clickable(i) && i == hoverHeading;
                if (lifted)
                {
                    // A heading that sorts lifts under the pointer, as a key does.
                    Theme.Fill(g, Theme.Surface, new Rectangle(left, 0, widths[i], HeaderHeight - edge));
                }
                if (i > 0)
                {
                    Theme.Upright(g, Theme.Mix(Theme.Legend, Theme.LineStrong, 0.55f), left, Theme.S(8), HeaderHeight - edge - Theme.S(8));
                }
                int inset = (i == 0) ? FirstInset : 0;
                if (HeadingBox(i))
                {
                    DrawTickBox(g, new Rectangle(left + inset, 0, widths[i] - inset, HeaderHeight - edge),
                        (HeadingTick != null) ? HeadingTick() : CheckState.Unchecked, lifted, Enabled && rowCount > 0);
                    continue;
                }
                var r = new Rectangle(left + pad + inset, 0, widths[i] - pad * 2 - inset, HeaderHeight - edge);
                if (r.Width <= 0)
                {
                    continue;
                }
                bool sorted = i == SortColumn;
                Color ink = !Enabled ? Theme.Disabled : ((sorted || lifted) ? Theme.Text : Theme.TextSoft);
                int arrow = sorted ? Theme.S(9) + Theme.S(6) : 0;
                int words = Math.Min(Theme.LegendWidth(c.Title), Math.Max(0, r.Width - arrow));
                int x = c.Right ? r.Right - words - arrow : (c.Tick ? r.X + (r.Width - words) / 2 : r.X); // a title over tick boxes is in the middle, as they are
                Theme.DrawLegend(g, c.Title, new Rectangle(x, r.Y, words, r.Height), ink);
                if (sorted)
                {
                    // A small solid triangle: point down, the newest (or A) first.
                    Theme.Smooth(g);
                    float ax = x + words + Theme.S(6), ay = r.Y + r.Height / 2f, s = Theme.S(4.5f);
                    PointF[] tri = SortDown
                        ? new[] { new PointF(ax, ay - s * 0.55f), new PointF(ax + s * 2, ay - s * 0.55f), new PointF(ax + s, ay + s * 0.75f) }
                        : new[] { new PointF(ax, ay + s * 0.55f), new PointF(ax + s * 2, ay + s * 0.55f), new PointF(ax + s, ay - s * 0.75f) };
                    using (var brush = new SolidBrush(Enabled ? Theme.Text : Theme.Disabled))
                    {
                        g.FillPolygon(brush, tri);
                    }
                }
            }
            g.ResetClip();
            Theme.Hairline(g, Theme.LineStrong, 0, HeaderHeight - edge, ClientSize.Width);
        }
    }
}
