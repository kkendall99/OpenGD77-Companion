// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A tone, picked: a key that says the one chosen (None, PL 100.0, DCS 023,
// DCS 023 inverted) and opens every tone the radio has, each a click away.
//
//   [] TRANSMIT TONE
//   ------------------------------------------------------
//   [ None ]  [ PL (CTCSS) | DCS | DCS inverted ]
//   ------------------------------------------------------
//   |  67.0 |  69.3 |  71.9 |  74.4 |  77.0 |  79.7 | ...
//
// The keyboard does it too: the figures as they are read off a repeater list
// go to that tone (1 0 0 to PL 100.0; D 0 2 3 to DCS 023, and an I after it
// to its inverted), the arrows move, Enter picks, Delete is None, Escape leaves
// it as it was.
// The same keys on the closed key open it.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class ToneBox : Control
    {
        private string tone = "0";

        // The key itself, for a tip.
        public FlatButton Key { get; }

        // What the tone is for, over the tones: "Transmit tone".
        public string Heading
        {
            get { return heading; }
            set
            {
                heading = value;
                Say();
            }
        }

        private string heading = "Tone";

        // Shows the tones somewhere else than under the key; null: under it.
        public Action<ToneBox, char> Opener { get; set; }

        // One was picked, by the person.
        public event EventHandler ToneChanged;

        public ToneBox()
        {
            SetStyle(ControlStyles.Selectable, false);
            Height = Theme.S(40);
            Key = new FlatButton { Dock = DockStyle.Fill, Chevron = true, Spread = true, Font = Theme.Body };
            Key.Click += (s, e) => Open('\0');
            Key.KeyPress += (s, e) =>
            {
                if (char.IsDigit(e.KeyChar) || char.ToUpperInvariant(e.KeyChar) == 'D')
                {
                    e.Handled = true;
                    Open(e.KeyChar);
                }
            };
            Controls.Add(Key);
            Say();
        }

        // Small, for a strip or a panel of small boxes.
        public bool Compact
        {
            get { return Key.Compact; }
            set
            {
                Key.Compact = value;
                Key.Font = value ? Theme.Small : Theme.Body;
                Height = Theme.S(value ? 28 : 40);
            }
        }

        // As the link says it: "0" none, "1000", "D023", "D023I". Set by the
        // program, ToneChanged is not raised.
        public string Tone
        {
            get { return tone; }
            set
            {
                tone = string.IsNullOrEmpty(value) ? "0" : value;
                Say();
            }
        }

        // Wide enough for the longest it says.
        public int WidthFor()
        {
            return WidthOf(NewChannel.ToneName("D023I"));
        }

        private int WidthOf(string name)
        {
            return Theme.Measure(name, Key.Font).Width + Theme.S(Compact ? 48 : 54);
        }

        public void Pick(string picked)
        {
            if (picked != tone)
            {
                Tone = picked;
                ToneChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Key.Focus();
        }

        private void Say()
        {
            string name = NewChannel.ToneName(tone);
            Key.Text = (WidthOf(name) > Width) ? name.Replace("inverted", "inv.") : name;
            Key.AccessibleName = heading + ": " + name;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Key != null)
            {
                Say();
            }
        }

        private void Open(char typed)
        {
            if (Opener != null)
            {
                Opener(this, typed);
                return;
            }
            var picker = new TonePicker(Heading, tone, typed);
            var host = new ToolStripControlHost(picker) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = picker.Size };
            var drop = new ToolStripDropDown
            {
                Padding = new Padding(Theme.EdgeWidth),
                Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false },
                BackColor = Theme.Surface,
                AutoSize = true,
            };
            drop.Items.Add(host);
            picker.Picked += t =>
            {
                drop.Close();
                Pick(t);
            };
            drop.Closed += (s, e) =>
            {
                if (e.CloseReason != ToolStripDropDownCloseReason.AppClicked && e.CloseReason != ToolStripDropDownCloseReason.AppFocusChange && Key.CanFocus)
                {
                    Key.Focus();
                }
                if (IsHandleCreated)
                {
                    BeginInvoke((Action)drop.Dispose);
                }
                else
                {
                    drop.Dispose(); // the window closed under it
                }
            };
            drop.Show(this, new Point(0, Height + Theme.S(2)));
            picker.Focus();
        }
    }

    // Every tone, to pick one from.
    internal sealed class TonePicker : Control
    {
        private const int KindPl = 0, KindDcs = 1, KindInverted = 2;
        private const int Rows = 7;

        private readonly string heading, tone;
        private readonly FlatButton none, back;
        private readonly Segmented kind;
        private int at = -1;         // where the keyboard is, in the tones shown; -1: not used yet
        private int hover = -1;
        private string typed = "";

        // "0" for None, or the tone.
        public event Action<string> Picked;

        // Escape, or the Back key, where it is shown in place of something else.
        public event Action GoneBack;

        // inPlace: with a Back key, and Escape taken here.
        public TonePicker(string heading, string tone, char first, bool inPlace = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            this.heading = heading;
            this.tone = tone;
            BackColor = Theme.Surface;
            Font = Theme.Small;
            AccessibleName = heading;
            none = new FlatButton { Text = "None", Compact = true, Height = Theme.S(28), Lit = tone == "0", AccessibleName = "No tone" };
            none.FitWidth();
            none.Click += (s, e) => Picked?.Invoke("0");
            kind = new Segmented { Compact = true, AccessibleName = "PL tones, DCS codes, or DCS codes inverted" };
            kind.SetChoices(new[] { "PL (CTCSS)", "DCS", "DCS inverted" }, !tone.StartsWith("D", StringComparison.Ordinal) ? KindPl : tone.EndsWith("I", StringComparison.Ordinal) ? KindInverted : KindDcs);
            kind.SelectedIndexChanged += (s, e) =>
            {
                typed = "";
                at = -1;
                hover = -1;
                Invalidate();
            };
            Controls.AddRange(new Control[] { none, kind });
            if (inPlace)
            {
                back = new FlatButton { Text = "Back", Icon = Glyph.Back, Compact = true, Height = Theme.S(28), AccessibleName = "Back, the tone left as it was" };
                back.FitWidth();
                back.Click += (s, e) => GoneBack?.Invoke();
                Controls.Add(back);
            }
            Size = new Size(Edge * 2 + CellWide * 12, Top0 + CellHigh * Rows + Edge);
            if (first != '\0')
            {
                Typed(char.ToUpperInvariant(first));
            }
        }

        private static int Edge { get { return Theme.S(10); } }
        private static int Head { get { return Theme.S(28); } }
        private static int Bar { get { return Theme.S(44); } }
        private static int Top0 { get { return Head + Bar + Theme.S(10); } }
        private static int CellWide { get { return Theme.S(40); } }    // of a DCS code: twelve to a row; a PL tone has room for one and a half
        private static int CellHigh { get { return Theme.S(28); } }

        private bool Pl { get { return kind.SelectedIndex == KindPl; } }
        private int Columns { get { return Pl ? 8 : 12; } }
        private int Count { get { return Pl ? VoiceChannel.CtcssTenths.Count : VoiceChannel.DcsCodes.Count; } }

        // The one in a cell, as the link says it.
        private string ToneAt(int i)
        {
            return Pl ? VoiceChannel.CtcssTenths[i].ToString(CultureInfo.InvariantCulture)
                      : "D" + VoiceChannel.DcsCodes[i] + ((kind.SelectedIndex == KindInverted) ? "I" : "");
        }

        private Rectangle Cell(int i)
        {
            int wide = CellWide * 12 / Columns;
            return new Rectangle(Edge + (i % Columns) * wide, Top0 + (i / Columns) * CellHigh, wide, CellHigh);
        }

        private int CellAt(Point p)
        {
            for (int i = 0; i < Count; i++)
            {
                if (Cell(i).Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (kind == null)
            {
                return;
            }
            int y = Head + (Bar - kind.Height) / 2;
            none.Location = new Point(Edge, y);
            kind.Location = new Point(none.Right + Theme.S(8), y);
            if (back != null)
            {
                back.Location = new Point(Width - Edge - back.Width, y);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int over = CellAt(e.Location);
            if (over != hover)
            {
                hover = over;
                Cursor = (over >= 0) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int over = CellAt(e.Location);
            if (e.Button == MouseButtons.Left && over >= 0)
            {
                Picked?.Invoke(ToneAt(over));
            }
        }

        // Before the keys inside and the drop-down around it see them.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return TakeKey(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private bool TakeKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if ((keyData & (Keys.Control | Keys.Alt)) != 0)
            {
                return false;
            }
            if (key >= Keys.D0 && key <= Keys.D9)
            {
                return Typed((char)('0' + (key - Keys.D0)));
            }
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return Typed((char)('0' + (key - Keys.NumPad0)));
            }
            switch (key)
            {
                case Keys.D:
                case Keys.I:
                case Keys.N:
                case Keys.P:
                    return Typed((char)key);
                case Keys.OemPeriod:
                case Keys.Decimal:
                    return true;    // the point of 100.0: the figures do without
                case Keys.Left:
                    return Step(-1);
                case Keys.Right:
                    return Step(1);
                case Keys.Up:
                    return Step(-Columns);
                case Keys.Down:
                    return Step(Columns);
                case Keys.Tab:
                    kind.SelectedIndex = (kind.SelectedIndex + (((keyData & Keys.Shift) != 0) ? 2 : 1)) % 3;
                    return true;
                case Keys.Delete:
                case Keys.Back:
                    Picked?.Invoke("0");
                    return true;
                case Keys.Enter:
                    if (at >= 0)
                    {
                        Picked?.Invoke(ToneAt(at));
                        return true;
                    }
                    return false;
                case Keys.Escape:
                    if (back != null)
                    {
                        GoneBack?.Invoke();
                        return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        private bool Step(int by)
        {
            int from = (at >= 0) ? at : Math.Max(0, Chosen());
            int to = (at >= 0 || Chosen() >= 0) ? from + by : 0;
            at = (to >= 0 && to < Count) ? to : from;
            typed = "";
            Invalidate();
            return true;
        }

        // The place of the tone as it is, among those shown; -1 when it is not there.
        private int Chosen()
        {
            for (int i = 0; i < Count; i++)
            {
                if (ToneAt(i) == tone)
                {
                    return i;
                }
            }
            return -1;
        }

        private bool Typed(char c)
        {
            if (c == 'P' || c == 'D')
            {
                kind.SelectedIndex = (c == 'P') ? KindPl : KindDcs;
                typed = "";
                return true;
            }
            if (c == 'I' || c == 'N')
            {
                int keep = Pl ? -1 : at;   // the same code, the other way up
                kind.SelectedIndex = (c == 'I') ? KindInverted : KindDcs;
                at = keep;
                Invalidate();
                return true;
            }
            // The first tone that begins with the figures typed; a figure that
            // leads to none begins again.
            foreach (string figures in new[] { typed + c, c.ToString() })
            {
                for (int i = 0; i < Count; i++)
                {
                    if (ToneAt(i).TrimStart('D').StartsWith(figures, StringComparison.Ordinal))
                    {
                        typed = figures;
                        at = i;
                        Invalidate();
                        return true;
                    }
                }
            }
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int edge = Theme.EdgeWidth, strip = Head - edge, mark = Theme.S(7);
            Theme.Fill(g, Theme.Legend, new Rectangle(0, 0, Width, strip));
            Theme.Fill(g, Theme.MainKeyBottom, new Rectangle(Edge, (strip - mark) / 2, mark, mark));
            Theme.DrawLegend(g, heading, new Rectangle(Edge + mark + Theme.S(8), 0, Width - Edge * 2 - mark, strip), Theme.TextSoft);
            Theme.Hairline(g, Theme.LineStrong, 0, strip, Width);
            Theme.Hairline(g, Theme.Line, 0, Head + Bar - edge, Width);

            Theme.Smooth(g);
            int chosen = Chosen();
            for (int i = 0; i < Count; i++)
            {
                Rectangle r = Cell(i);
                var key = new RectangleF(r.X + Theme.S(1), r.Y + Theme.S(1), r.Width - Theme.S(2), r.Height - Theme.S(2));
                Color ink = Theme.Text;
                if (i == chosen)
                {
                    Theme.Key(g, key, Theme.OnKeyTop, Theme.OnKeyBottom, Theme.OnKeyEdge, 0);
                    ink = Theme.OnInk;
                }
                else
                {
                    Theme.FillRound(g, (i == hover) ? Theme.Selected : Theme.Well, key, Theme.Corner);
                    Theme.StrokeRound(g, (i == hover) ? Theme.LineStrong : Theme.Line, key, Theme.Corner, edge);
                }
                if (i == at)
                {
                    Theme.StrokeRound(g, Theme.Blue, key, Theme.Corner, Theme.S(2f));
                }
                Theme.DrawCentre(g, NewChannel.ToneText(ToneAt(i)).TrimStart('D').TrimEnd('I', ' '), Font, r, ink);
            }
        }
    }
}
