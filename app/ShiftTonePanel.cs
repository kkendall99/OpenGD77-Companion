// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The offset and the tone on the radio's display, clicked on the VFO: two
// boxes to type them in, as a ham reads them off a repeater list.
//
//   Offset  [ -0.600 ]  MHz          transmits on 146.280 MHz
//   Tone    [ 100.0  ]  [ Scan ]     PL like 100.0, DCS like D023
//   [ ] Tone squelch: the speaker opens only for this tone   [ Set ]
//
// Any offset, typed in MHz (+5, -0.6) or kHz (600k); empty for simplex. Any
// tone the radio has; empty for none. Scan asks the radio to find the PL
// tone of a signal it hears (the VFO quick menu's Tone scan). Enter or Set
// sends both; Escape or a click elsewhere closes it, as a menu closes.

using System;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class ShiftTonePanel : Control
    {
        private readonly long rxHz;
        private readonly bool fm;
        private readonly bool canScan;
        private readonly TextLabel offsetLegend, offsetUnit, offsetNote, toneLegend, toneNote;
        private readonly InputBox offsetBox, toneBox;
        private readonly FlatButton scanKey, setKey;
        private readonly TickLabel squelch;
        private readonly int squelchWidth;

        // Set, with what was typed: the shift in Hz (0 simplex), the tone as
        // the link says it ("0" none, "1000", "D023") and whether the radio
        // is to wait for it too. The panel closes.
        public event Action<long, string, bool> Applied;

        // Scan pressed: the radio is to find the tone. The panel closes.
        public event Action ScanAsked;

        private ShiftTonePanel(long rxHz, long shiftHz, string txTone, bool squelchOn, bool fm, bool canScan)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Font = Theme.Small;
            this.rxHz = rxHz;
            this.fm = fm;
            this.canScan = canScan;

            offsetLegend = Words.Line("Offset", Theme.SmallBold, Theme.Text);
            offsetBox = new InputBox { Height = Theme.S(28), Cue = "simplex" };
            offsetBox.Box.Font = Theme.BodyBold;
            offsetBox.Box.MaxLength = 12;
            offsetBox.Box.AccessibleName = "Offset in MHz: plus or minus, empty for simplex";
            offsetBox.Text = RadioChannel.Offset(0, shiftHz);
            offsetUnit = Words.Line("MHz", Theme.Small, Theme.TextSoft);
            offsetNote = Words.Line("", Theme.Small, Theme.TextSoft);

            toneLegend = Words.Line("Tone", Theme.SmallBold, Theme.Text);
            toneBox = new InputBox { Height = Theme.S(28), Cue = "none" };
            toneBox.Box.Font = Theme.BodyBold;
            toneBox.Box.MaxLength = 12;
            toneBox.Box.AccessibleName = "Tone sent with your voice: a PL tone like 100.0, or a DCS code like D023; empty for none";
            toneBox.Text = NewChannel.ToneText(txTone);
            scanKey = new FlatButton { Text = "Scan", Compact = true, Height = Theme.S(28), AccessibleName = "Find the tone of a signal the radio hears" };
            scanKey.FitWidth();
            toneNote = Words.Line("", Theme.Small, Theme.TextSoft);

            squelch = new TickLabel { Text = "Tone squelch: the speaker opens only for this tone", Checked = squelchOn };
            squelch.FitWidth();
            squelchWidth = squelch.Width;
            setKey = new FlatButton { Text = "Set", Kind = ButtonKind.Primary, Compact = true, Height = Theme.S(28), AccessibleName = "Set the offset and the tone on the radio" };
            setKey.FitWidth();
            setKey.Width = Math.Max(setKey.Width, Theme.S(64));

            Controls.AddRange(new Control[] { offsetLegend, offsetBox, offsetUnit, offsetNote, toneLegend, toneBox, scanKey, toneNote, squelch, setKey });

            if (!fm)
            {
                toneBox.Enabled = false;
                squelch.Enabled = false;
            }
            scanKey.Enabled = fm && canScan;

            offsetBox.Box.TextChanged += (s, e) => ShowOffset(false);
            toneBox.Box.TextChanged += (s, e) => ShowTone(false);
            scanKey.Click += (s, e) => ScanAsked?.Invoke();
            setKey.Click += (s, e) => TryApply();
            ShowOffset(false);
            ShowTone(false);

            Width = Pad + LegendWide + Theme.S(8) + BoxWide + Theme.S(8) + KeyWide + Theme.S(12) + Theme.S(270) + Pad;
            Height = Pad + Row * 3 + Gap * 2 + Pad;
        }

        private static int Pad { get { return Theme.S(10); } }
        private static int Gap { get { return Theme.S(8); } }
        private static int Row { get { return Theme.S(28); } }
        private static int BoxWide { get { return Theme.S(100); } }
        private int LegendWide { get { return Math.Max(Theme.Measure("Offset", Theme.SmallBold).Width, Theme.Measure("Tone", Theme.SmallBold).Width) + Theme.S(4); } }
        private int KeyWide { get { return Math.Max(scanKey.Width, Theme.Measure("MHz", Theme.Small).Width + Theme.S(4)); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (setKey == null)
            {
                return; // the font set as it is made lays it out before there is anything in it
            }
            int boxLeft = Pad + LegendWide + Theme.S(8);
            int keyLeft = boxLeft + BoxWide + Theme.S(8);
            int noteLeft = keyLeft + KeyWide + Theme.S(12);
            int noteWide = Math.Max(0, Width - Pad - noteLeft);
            int y1 = Pad, y2 = Pad + Row + Gap, y3 = y2 + Row + Gap;
            Place(offsetLegend, Pad, y1, LegendWide);
            offsetBox.SetBounds(boxLeft, y1, BoxWide, Row);
            Place(offsetUnit, keyLeft, y1, KeyWide);
            Place(offsetNote, noteLeft, y1, noteWide);
            Place(toneLegend, Pad, y2, LegendWide);
            toneBox.SetBounds(boxLeft, y2, BoxWide, Row);
            scanKey.Location = new Point(keyLeft, y2);
            Place(toneNote, noteLeft, y2, noteWide);
            setKey.Location = new Point(Width - Pad - setKey.Width, y3);
            squelch.SetBounds(Pad, y3, Math.Max(0, Math.Min(squelchWidth, setKey.Left - Theme.S(12) - Pad)), Row);
        }

        // A line of words in the middle of a row.
        private static void Place(Control words, int x, int rowTop, int width)
        {
            words.SetBounds(x, rowTop + (Row - words.Height) / 2, width, words.Height);
        }

        private static void Say(TextLabel note, string text, bool trouble)
        {
            note.Text = text;
            note.ForeColor = trouble ? Theme.AmberInk : Theme.TextSoft;
        }

        // What the offset typed comes to, beside it as it is typed; with
        // strict (Set), what is wrong in amber. The shift when it can go.
        private long? ShowOffset(bool strict)
        {
            long shift;
            if (!RadioSettings.TryParseShift(offsetBox.Text, rxHz, out shift))
            {
                Say(offsetNote, "In MHz, like +5 or -0.6; empty for simplex", strict);
                return null;
            }
            long tx = rxHz + shift;
            if (!RadioSettings.CanTune(tx))
            {
                Say(offsetNote, "The radio cannot transmit on " + RadioSettings.FrequencyText(tx) + " MHz.", true);
                return null;
            }
            Say(offsetNote, ((shift == 0) ? "Simplex: transmits on " : "Transmits on ") + RadioSettings.FrequencyText(tx) + " MHz", false);
            return shift;
        }

        // The same for the tone: the tone as the link says it, when it can go.
        private string ShowTone(bool strict)
        {
            if (!fm)
            {
                Say(toneNote, "Tones are for FM", false);
                return "0";
            }
            string tone;
            if (!NewChannel.TryParseTone(toneBox.Text, out tone))
            {
                // While typing, "10" on its way to 100.0 is not wrong yet.
                string nearest = NewChannel.NearestTones(toneBox.Text);
                if (nearest != null && (strict || toneBox.Text.Contains(".")))
                {
                    Say(toneNote, "No such PL tone. Nearest: " + nearest, true);
                }
                else
                {
                    Say(toneNote, "PL like 100.0, DCS like D023; empty for none", strict);
                }
                return null;
            }
            if (tone == "0")
            {
                Say(toneNote, canScan ? "No tone. Scan finds a repeater's tone" : "No tone sent", false);
            }
            else
            {
                Say(toneNote, "Sent with your voice to open a repeater", false);
            }
            return tone;
        }

        private void TryApply()
        {
            long? shift = ShowOffset(true);
            string tone = ShowTone(true);
            if (shift == null)
            {
                offsetBox.Box.Focus();
                offsetBox.Box.SelectAll();
                return;
            }
            if (tone == null)
            {
                toneBox.Box.Focus();
                toneBox.Box.SelectAll();
                return;
            }
            Applied?.Invoke(shift.Value, tone, fm && squelch.Checked && tone != "0");
        }

        // Enter sets; Tab goes round the panel's own boxes and keys, not the
        // drop-down's items. Escape is left to the drop-down, which closes.
        protected override bool ProcessDialogKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Enter && (keyData & (Keys.Control | Keys.Alt)) == 0)
            {
                TryApply();
                return true;
            }
            if (key == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0)
            {
                Control[] order = { offsetBox.Box, toneBox.Box, scanKey, squelch, setKey };
                int at = Array.FindIndex(order, c => c.Focused);
                int step = ((keyData & Keys.Shift) != 0) ? -1 : 1;
                for (int i = 1; i <= order.Length; i++)
                {
                    Control next = order[((at < 0 ? 0 : at) + step * i + order.Length * 2) % order.Length];
                    if (next.Enabled && next.Visible)
                    {
                        next.Focus();
                        if (next is TextBox)
                        {
                            ((TextBox)next).SelectAll();
                        }
                        break;
                    }
                }
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int ruleY = Pad + Row * 2 + Gap + Gap / 2;
            Theme.Hairline(g, Theme.Line, Pad, ruleY, Width - Pad);
        }

        // Opens the panel at a point of owner, for a VFO on rxHz that
        // transmits shiftHz away and sends txTone ("0", "1000", "D023"), with
        // squelchOn waiting for it too; the cursor in the tone's box when
        // toneFirst. fm: tones can be set. canScan: the firmware scans for one.
        public static void Open(Control owner, Point at, long rxHz, long shiftHz, string txTone, bool squelchOn, bool fm, bool canScan, bool toneFirst,
                                Action<long, string, bool> applied, Action scan)
        {
            var panel = new ShiftTonePanel(rxHz, shiftHz, txTone, squelchOn, fm, canScan);
            var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = panel.Size };
            var drop = new ToolStripDropDown
            {
                Padding = new Padding(Theme.EdgeWidth),
                Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false },
                BackColor = Theme.Surface,
                AutoSize = true,
            };
            drop.Items.Add(host);
            panel.Applied += (shift, tone, squelch) =>
            {
                drop.Close();
                applied(shift, tone, squelch);
            };
            panel.ScanAsked += () =>
            {
                drop.Close();
                scan();
            };
            drop.Closed += (s, e) => owner.BeginInvoke((Action)drop.Dispose);
            drop.Show(owner, at);
            TextBox first = (toneFirst && fm) ? panel.toneBox.Box : panel.offsetBox.Box;
            first.Focus();
            first.SelectAll();
        }
    }
}
