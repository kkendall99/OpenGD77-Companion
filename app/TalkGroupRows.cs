// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The talk groups of a DMR channel, in the New window: one row each, the
// number and its name. A click on a row makes it the channel's talk group,
// the one it transmits on (a lit dot, the row picked out, "Transmits on");
// the others are what Left and Right on the radio switch to. The pencil, or a
// double click, opens the row for changing: a box for the number and one for
// the name, Enter (or the tick) keeps them, Escape (or the cross) leaves the
// row as it was. Otherwise the cross takes the row out. Up to VisibleRows
// show; the wheel goes through the rest.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class TalkGroupRows : Control
    {
        public const int VisibleRows = 5;

        private const int PartRow = 0, PartPencil = 1, PartCross = 2;

        private readonly List<TalkGroup> rows = new List<TalkGroup>();
        private readonly EditBox numberBox, nameBox;
        private int top;            // the first row shown
        private int hoverRow = -1;
        private int hoverPart = PartRow;
        private int chosen;         // the channel's talk group's number; 0 for none
        private int editRow = -1;   // the row open for changing; -1 for none
        private string empty = "";

        public event EventHandler Changed;
        public event Action<string> Problem;   // why a row being changed cannot be kept

        // A box that keeps Enter and Escape for itself: without this Escape
        // would close the window (its Cancel key).
        private sealed class EditBox : TextBox
        {
            protected override bool IsInputKey(Keys keyData)
            {
                Keys key = keyData & Keys.KeyCode;
                return key == Keys.Enter || key == Keys.Escape || base.IsInputKey(keyData);
            }
        }

        public TalkGroupRows()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            numberBox = Box("Talk group number", 8);
            nameBox = Box("Talk group name", NewChannel.MaxName);
            Height = HeightFor(0);
        }

        private EditBox Box(string accessible, int length)
        {
            var box = new EditBox
            {
                BorderStyle = BorderStyle.None,
                Font = Theme.Body,
                BackColor = Theme.Well,
                ForeColor = Theme.Text,
                MaxLength = length,
                Visible = false,
                AccessibleName = accessible,
            };
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    Commit();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    EndEdit();
                }
            };
            Controls.Add(box);
            return box;
        }

        private static int RowHeight { get { return Theme.S(34); } }
        private static int Key { get { return Theme.S(28); } }
        private static int Pad { get { return Theme.S(12); } }
        private static int DotWidth { get { return Theme.S(22); } }
        private static int NumberWidth { get { return Theme.S(96); } }

        public int Count { get { return rows.Count; } }

        public bool Editing { get { return editRow >= 0; } }

        // The channel's talk group: one of the rows, or 0 when there are none.
        public int Chosen
        {
            get { return chosen; }
            set
            {
                chosen = value;
                Done(false);
            }
        }

        // What shows while there is no row: reading, or how to add one.
        public string Empty
        {
            set
            {
                empty = value ?? "";
                Invalidate();
            }
        }

        // Whether a row was added, changed, chosen or taken out by hand (Set is not).
        public bool Touched { get; private set; }

        public List<int> Numbers()
        {
            return rows.ConvertAll(t => t.Number);
        }

        // Copies of the rows, in order.
        public List<TalkGroup> Rows()
        {
            return rows.ConvertAll(t => new TalkGroup { Number = t.Number, Name = t.Name });
        }

        public bool Has(int number)
        {
            return rows.Exists(t => t.Number == number);
        }

        public void Set(IEnumerable<TalkGroup> talkGroups)
        {
            EndEdit();
            rows.Clear();
            foreach (TalkGroup t in talkGroups)
            {
                if (!Has(t.Number))
                {
                    rows.Add(new TalkGroup { Number = t.Number, Name = t.Name });
                }
            }
            top = 0;
            Done(false);
        }

        // No rows, and none touched: for another channel shown in the same window.
        public void Clear()
        {
            Set(new TalkGroup[0]);
            Touched = false;
        }

        public void Add(TalkGroup t)
        {
            if (Editing && !Commit())
            {
                return;
            }
            rows.Add(t);
            top = Math.Max(0, rows.Count - VisibleRows); // the new one in view
            Done(true);
        }

        // As tall as the rows, from one to VisibleRows.
        public static int HeightFor(int count)
        {
            return Math.Max(1, Math.Min(VisibleRows, count)) * RowHeight + Theme.S(2);
        }

        private void Done(bool byHand)
        {
            top = Math.Max(0, Math.Min(top, rows.Count - VisibleRows));
            if (!Has(chosen))
            {
                chosen = (rows.Count > 0) ? rows[0].Number : 0; // the first, when the one chosen went
            }
            Touched = Touched || byHand;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        // ------------------------------------------------------------------
        // Changing a row

        public void BeginEdit(int row)
        {
            if (row < 0 || row >= rows.Count || (Editing && !Commit()))
            {
                return;
            }
            editRow = row;
            if (row < top)
            {
                top = row;
            }
            else if (row >= top + VisibleRows)
            {
                top = row - VisibleRows + 1;
            }
            numberBox.Text = rows[row].Number.ToString(CultureInfo.InvariantCulture);
            nameBox.Text = rows[row].Name;
            PlaceEditors();
            numberBox.Visible = nameBox.Visible = true;
            nameBox.Focus();
            nameBox.SelectAll();
            Invalidate();
        }

        // Keeps what the boxes hold, when it can be kept; false, and Problem
        // says why, when it cannot.
        public bool Commit()
        {
            if (!Editing)
            {
                return true;
            }
            int number;
            string typed = numberBox.Text.Trim();
            if (!int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > NewChannel.MaxTalkGroup)
            {
                Problem?.Invoke("A talk group is a number, like 3104.");
                numberBox.Focus();
                numberBox.SelectAll();
                return false;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                if (i != editRow && rows[i].Number == number)
                {
                    Problem?.Invoke(typed + " is in the list already.");
                    numberBox.Focus();
                    numberBox.SelectAll();
                    return false;
                }
            }
            TalkGroup was = rows[editRow];
            if (chosen == was.Number)
            {
                chosen = number; // still the one it transmits on
            }
            rows[editRow] = new TalkGroup { Number = number, Name = NewChannel.CleanName(nameBox.Text) };
            EndEdit();
            Done(true);
            return true;
        }

        public void EndEdit()
        {
            if (!Editing)
            {
                return;
            }
            editRow = -1;
            numberBox.Visible = nameBox.Visible = false;
            Invalidate();
        }

        private Rectangle RowBox(int shown)
        {
            return new Rectangle(0, Theme.S(1) + shown * RowHeight, Width, RowHeight);
        }

        private Rectangle KeyBox(int shown, int part)
        {
            Rectangle r = RowBox(shown);
            int right = Width - Theme.S(6) - (rows.Count > VisibleRows ? Theme.S(6) : 0);
            int x = (part == PartCross) ? right - Key : right - Key * 2 - Theme.S(2);
            return new Rectangle(x, r.Y + (RowHeight - Key) / 2, Key, Key);
        }

        // The wells the two boxes sit in, on the row being changed.
        private Rectangle NumberWell(int shown)
        {
            Rectangle r = RowBox(shown);
            return new Rectangle(Pad + DotWidth - Theme.S(8), r.Y + Theme.S(3), NumberWidth - Theme.S(4), RowHeight - Theme.S(6));
        }

        private Rectangle NameWell(int shown)
        {
            Rectangle number = NumberWell(shown);
            int left = number.Right + Theme.S(8);
            return new Rectangle(left, number.Y, Math.Max(Theme.S(40), KeyBox(shown, PartPencil).Left - Theme.S(8) - left), number.Height);
        }

        private void PlaceEditors()
        {
            if (!Editing)
            {
                return;
            }
            int shown = editRow - top;
            Place(numberBox, NumberWell(shown));
            Place(nameBox, NameWell(shown));
        }

        private static void Place(TextBox box, Rectangle well)
        {
            int h = box.PreferredHeight;
            box.SetBounds(well.X + Theme.S(8), well.Y + Math.Max(0, (well.Height - h) / 2), Math.Max(10, well.Width - Theme.S(16)), h);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlaceEditors();
        }

        // ------------------------------------------------------------------
        // The mouse

        private void HitTest(Point p, out int row, out int part)
        {
            row = -1;
            part = PartRow;
            int shown = (p.Y - Theme.S(1)) / RowHeight;
            if (p.Y < Theme.S(1) || shown < 0 || shown >= VisibleRows || top + shown >= rows.Count)
            {
                return;
            }
            row = top + shown;
            if (KeyBox(shown, PartCross).Contains(p))
            {
                part = PartCross;
            }
            else if (KeyBox(shown, PartPencil).Contains(p))
            {
                part = PartPencil;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row, part;
            HitTest(e.Location, out row, out part);
            if (row != hoverRow || part != hoverPart)
            {
                hoverRow = row;
                hoverPart = part;
                Cursor = (row >= 0) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverRow = -1;
            hoverPart = PartRow;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int row, part;
            HitTest(e.Location, out row, out part);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (Editing)
            {
                // On the row being changed: the tick keeps it, the cross leaves
                // it. Anywhere else keeps it first.
                if (row == editRow && part == PartPencil)
                {
                    Commit();
                    return;
                }
                if (row == editRow && part == PartCross)
                {
                    EndEdit();
                    return;
                }
                if (row == editRow || !Commit())
                {
                    return;
                }
            }
            if (row < 0)
            {
                return;
            }
            if (part == PartPencil)
            {
                BeginEdit(row);
                return;
            }
            if (part == PartCross)
            {
                rows.RemoveAt(row);
            }
            else
            {
                chosen = rows[row].Number;
            }
            Done(true);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int row, part;
            HitTest(e.Location, out row, out part);
            if (e.Button == MouseButtons.Left && row >= 0 && part == PartRow && !Editing)
            {
                BeginEdit(row);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Editing)
            {
                return; // the boxes stay over their row
            }
            int was = top;
            top -= Math.Sign(e.Delta);
            top = Math.Max(0, Math.Min(top, rows.Count - VisibleRows));
            if (top != was)
            {
                hoverRow = -1;
                Invalidate();
            }
        }

        // ------------------------------------------------------------------
        // Drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear((Parent != null) ? Parent.BackColor : Theme.Surface);
            Theme.Smooth(g);
            var all = new RectangleF(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Enabled ? Theme.Well : Theme.GreySoft, all, Theme.Corner);
            Theme.StrokeRound(g, Theme.LineStrong, all, Theme.Corner);

            if (rows.Count == 0)
            {
                Theme.Draw(g, empty, Theme.Body, new Rectangle(Pad, Theme.S(1), Width - Pad * 2, RowHeight), Theme.TextMuted);
                return;
            }

            for (int shown = 0; shown < VisibleRows && top + shown < rows.Count; shown++)
            {
                int row = top + shown;
                TalkGroup t = rows[row];
                Rectangle r = RowBox(shown);
                bool mine = t.Number == chosen;
                bool editing = row == editRow;
                if (shown > 0)
                {
                    Theme.Hairline(g, Theme.Line, Pad, r.Y, Width - Pad);
                }
                if (mine || editing || row == hoverRow)
                {
                    Theme.Fill(g, (mine || editing) ? Theme.Selected : Theme.Hover, new Rectangle(Theme.S(2), r.Y + 1, Width - Theme.S(4), RowHeight - 2));
                }
                Theme.Lamp(g, Pad + Theme.S(6), r.Y + RowHeight / 2f, Theme.S(4f), mine);

                Rectangle pencil = KeyBox(shown, PartPencil);
                Rectangle cross = KeyBox(shown, PartCross);
                if (editing)
                {
                    foreach (Rectangle well in new[] { NumberWell(shown), NameWell(shown) })
                    {
                        Theme.FillRound(g, Theme.Well, well, Theme.Corner);
                        Theme.StrokeRound(g, Theme.Blue, well, Theme.Corner, Theme.S(1.5f));
                    }
                }
                else
                {
                    Theme.Draw(g, t.Number.ToString(CultureInfo.InvariantCulture), mine ? Theme.BodyBold : Theme.Body,
                               new Rectangle(Pad + DotWidth, r.Y, NumberWidth, RowHeight), Theme.Text);
                    string tag = mine ? "Transmits on" : "";
                    int tagWidth = mine ? Theme.Measure(tag, Theme.Small).Width + Theme.S(12) : 0;
                    int nameLeft = Pad + DotWidth + NumberWidth;
                    Theme.Draw(g, (t.Name.Length > 0) ? t.Name : "No name", mine ? Theme.BodyBold : Theme.Body,
                               new Rectangle(nameLeft, r.Y, Math.Max(10, pencil.Left - nameLeft - tagWidth - Theme.S(4)), RowHeight),
                               (t.Name.Length > 0) ? Theme.Text : Theme.TextMuted);
                    if (mine)
                    {
                        Theme.Draw(g, tag, Theme.Small, new Rectangle(pencil.Left - tagWidth, r.Y, tagWidth, RowHeight), Theme.BlueInk);
                    }
                }

                // The keys: a pencil and a cross; a tick and a cross on the row being changed.
                for (int part = PartPencil; part <= PartCross; part++)
                {
                    Rectangle box = (part == PartPencil) ? pencil : cross;
                    if (row == hoverRow && part == hoverPart)
                    {
                        Theme.FillRound(g, Theme.KeyDown, box, Theme.Corner);
                    }
                    int inset = Theme.S(6);
                    Glyph glyph = (part == PartCross) ? Glyph.Close : editing ? Glyph.Check : Glyph.Pencil;
                    Icons.Draw(g, glyph, new RectangleF(box.X + inset, box.Y + inset, box.Width - inset * 2, box.Height - inset * 2),
                               (row == hoverRow || editing) ? Theme.Text : Theme.TextMuted);
                }
            }

            // More than will show: where the ones shown are among them.
            if (rows.Count > VisibleRows)
            {
                float track = Height - Theme.S(8);
                float thumb = track * VisibleRows / rows.Count;
                float at = Theme.S(4) + (track - thumb) * top / (rows.Count - VisibleRows);
                Theme.FillRound(g, Theme.InkLine, new RectangleF(Width - Theme.S(7), at, Theme.S(3), thumb), Theme.S(1.5f));
            }
        }
    }
}
