// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A channel's DTMF log or Morse log: what the radio decoded on it, the newest
// first, each with when it began and its signal. Opened from the channel's
// Edit window (NewForm); codes that come while it is open are added at the top.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class CodeLogForm : Form
    {
        private const int TickColumn = 0;

        private readonly float scale;
        private readonly Func<List<HeardCode>> read;
        private readonly Panel bar;
        private readonly TextLabel count;
        private readonly FlatButton save, delete;
        private readonly DataList list;
        private readonly ToolTip tips = new ToolTip();
        private readonly HashSet<HeardCode> ticked = new HashSet<HeardCode>();
        private List<HeardCode> rows = new List<HeardCode>();
        private HeardCode anchor;    // the last box clicked, for Shift+click

        public event Action<List<HeardCode>> SaveAsked;
        public event Action<List<HeardCode>> DeleteAsked;

        // read: the channel's codes of this kind, the newest first. needs: the
        // firmware the radio would need to send any; null when it has it.
        public CodeLogForm(HeardCodeKind kind, string channel, Func<List<HeardCode>> read, string needs, float scale)
        {
            this.read = read;
            this.scale = scale;
            Theme.Start(scale);
            string what = HeardCode.KindName(kind);
            Text = what + " log, " + channel + " - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(920), screen.Width - S(60)), Math.Min(S(480), screen.Height - S(100)));
            MinimumSize = new Size(Math.Min(S(560), screen.Width), Math.Min(S(300), screen.Height));
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            bar = new Panel { Dock = DockStyle.Top, Height = S(40) + Theme.EdgeWidth, BackColor = Theme.Legend };
            bar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, bar.Height - Theme.EdgeWidth, bar.Width);
            count = Words.Line("", Theme.Small, Theme.TextSoft);
            save = new FlatButton { Text = "Save List", Icon = Glyph.Download, Height = S(28), Compact = true, AccessibleName = "Save the list as a CSV file" };
            save.FitWidth();
            save.Click += (s, e) => SaveAsked?.Invoke(rows);
            tips.SetToolTip(save, "Save this log as a CSV file, for Excel");
            delete = new FlatButton { Text = "Delete selected", Icon = Glyph.Trash, Height = S(28), Compact = true };
            delete.FitWidth();
            delete.Click += (s, e) => AskDelete();
            tips.SetToolTip(delete, "Delete every entry ticked in the list below.\nTick the box in the heading to tick them all.");
            bar.Resize += (s, e) => PlaceBar();
            bar.Controls.Add(count);
            bar.Controls.Add(save);
            bar.Controls.Add(delete);

            list = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = what + " heard on " + channel,
                EmptyGlyph = Glyph.Wave,
                EmptyText = (needs != null) ? "Needs firmware " + needs + "." : "No " + what + " heard on this channel yet.",
                RowHeight = S(34),
            };
            ListColumn tick = list.Add("", S(40));
            tick.Keep = tick.Tick = true;
            tick.Tip = "Tick to select it, then Delete selected above.\nShift+click ticks every one from the last box clicked.";
            tick.HeadTip = "Select all: tick every entry in the list";
            list.HeadingTick = () => (ticked.Count == 0) ? CheckState.Unchecked : (ticked.Count >= rows.Count) ? CheckState.Checked : CheckState.Indeterminate;
            list.Add("Time", S(150)).Keep = true;
            list.Add(what, S(200), fill: true).Keep = true;
            list.Add("Signal", S(140));
            list.CellAt = CellAt;
            list.TipAt = row => (row < rows.Count) ? rows[row].Text : null;
            list.CellClicked += (row, column) =>
            {
                if (column == TickColumn && row < rows.Count)
                {
                    TickRow(row, (ModifierKeys & Keys.Shift) != 0);
                }
            };
            list.HeadingClicked += column =>
            {
                if (column == TickColumn)
                {
                    TickAll();
                }
            };
            list.RowDelete += row =>
            {
                if (ticked.Count == 0 && row < rows.Count)
                {
                    ticked.Add(rows[row]);
                    ShowTicked();
                }
                AskDelete();
            };
            list.RowCopy += Copy;

            var card = new Card { Dock = DockStyle.Fill };
            card.Controls.Add(list);
            card.Controls.Add(bar);
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(S(10)) };
            body.Controls.Add(card);

            var close = new FlatButton { Text = "Close", DialogResult = DialogResult.Cancel };
            close.FitWidth();
            var keys = new Panel { Dock = DockStyle.Bottom, Height = close.Height + S(10), BackColor = Theme.Page };
            keys.Resize += (s, e) => close.Location = new Point(keys.Width - S(10) - close.Width, 0);
            keys.Controls.Add(close);
            CancelButton = close;

            Controls.Add(body);
            Controls.Add(keys);
            Reload();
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
            list.Focus();
        }

        private void PlaceBar()
        {
            int pad = S(10), y = S(6);
            delete.Location = new Point(bar.Width - pad - delete.Width, y);
            save.Location = new Point(delete.Left - S(6) - save.Width, y);
            count.SetBounds(pad, y, Math.Max(0, save.Left - S(16) - pad), S(28));
            bar.Invalidate();
        }

        // Read again: a code has come, or some were deleted.
        public void Reload()
        {
            HeardCode picked = (list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count) ? rows[list.SelectedIndex] : null;
            rows = read();
            ticked.IntersectWith(rows);
            list.RowCount = rows.Count;
            list.SelectedIndex = (picked != null) ? rows.IndexOf(picked) : -1;
            list.Reload();
            ShowTicked();
        }

        private Cell CellAt(int row, int column)
        {
            if (row >= rows.Count)
            {
                return default(Cell);
            }
            HeardCode c = rows[row];
            switch (column)
            {
                case TickColumn:
                    return new Cell { Ticked = ticked.Contains(c) };
                case 1:
                    return new Cell { Text = MainForm.WhenText(c.StartUtc), Soft = true };
                case 2:
                    return new Cell { Text = c.Text, Bold = true };
                default:
                    return new Cell { Text = RadioMeter.SText(c.Dbm) + "  " + c.Dbm.ToString(CultureInfo.InvariantCulture) + " dBm", Soft = true };
            }
        }

        private void TickRow(int row, bool run)
        {
            bool on = !ticked.Contains(rows[row]);
            int from = (run && anchor != null) ? rows.IndexOf(anchor) : -1;
            if (from < 0)
            {
                from = row;
            }
            for (int i = Math.Min(from, row); i <= Math.Max(from, row); i++)
            {
                if (on)
                {
                    ticked.Add(rows[i]);
                }
                else
                {
                    ticked.Remove(rows[i]);
                }
            }
            anchor = rows[row];
            ShowTicked();
        }

        private void TickAll()
        {
            if (ticked.Count >= rows.Count)
            {
                ticked.Clear();
            }
            else
            {
                ticked.UnionWith(rows);
            }
            anchor = null;
            ShowTicked();
        }

        private void ShowTicked()
        {
            count.Text = rows.Count.ToString(CultureInfo.InvariantCulture) + ((rows.Count == 1) ? " entry" : " entries");
            string text = "Delete " + ((ticked.Count > 0) ? ticked.Count.ToString(CultureInfo.InvariantCulture) + " selected" : "selected");
            if (delete.Text != text)
            {
                delete.Text = text;
                delete.FitWidth();
                PlaceBar();
            }
            delete.Enabled = ticked.Count > 0;
            save.Enabled = rows.Count > 0;
            list.Invalidate();
        }

        private void AskDelete()
        {
            List<HeardCode> gone = rows.FindAll(ticked.Contains);
            if (gone.Count == 0)
            {
                return;
            }
            string text = (gone.Count == 1) ? "Delete the selected entry from this log?" : "Delete the " + gone.Count.ToString(CultureInfo.InvariantCulture) + " selected entries from this log?";
            if (MessageBox.Show(this, text + "\n\nThis cannot be undone.", "Delete entries", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                DeleteAsked?.Invoke(gone);
            }
        }

        private void Copy(int row)
        {
            if (row < 0 || row >= rows.Count)
            {
                return;
            }
            try
            {
                Clipboard.SetText(rows[row].Text);
            }
            catch (Exception)
            {
                // The clipboard is in use by another program; nothing lost.
            }
        }
    }
}
