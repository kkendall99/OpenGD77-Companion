// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The offset and the tones on the radio's display, clicked: a small panel of
// ruled lines under a heading strip, as the pages' panels are, with boxes to
// type them in as a ham reads them off a repeater list.
//
//   [] OFFSET AND TONES            TX 147.840 MHz
//   ------------------------------------------------
//   OFFSET        [ +0.600 ]  MHz   [ ] Talk around
//   ------------------------------------------------
//   INPUT TONE    [ PL 162.2   v ]  [ ] Scan
//   ------------------------------------------------
//   OUTPUT TONE   [ None       v ]  [ ] Scan
//   ------------------------------------------------
//   (what is wrong with what was typed)      [ Set ]
//
// Any offset, typed in MHz (+5, -0.6) or kHz (600k); empty for simplex. The
// heading says the frequency that comes to, the one the radio transmits on.
// Talk around has the radio transmit on the frequency it listens on, the
// repeater's output, for when the repeater is down: a switch on the radio,
// not stored with the channel, that ends when the radio is on another one.
// Input is the tone sent, to the repeater's input; Output the tone waited
// for, which the repeater sends on its output (tone squelch). Each is picked
// from every tone the radio has (ToneBox.cs), shown in this panel's place. A Scan tick asks the radio to find that
// tone from a station on the air on that side: the output's first, then the
// input's. A tick stays on while its scan runs or waits its turn; taken off
// and Set, the scan is dropped. On DMR there are no tones, and only the
// offset's line. Enter or Set sends it all; Escape or a click elsewhere
// closes the panel, as a menu closes.

using System;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class ShiftTonePanel : Control
    {
        private const string OffsetHelp = "Offset in MHz, like +5 or -0.6";
        private const string OffsetLegend = "Offset", InLegend = "Input tone", OutLegend = "Output tone";

        private readonly long rxHz;
        private readonly bool fm;
        private readonly bool canScan;
        private readonly InputBox offsetBox;
        private readonly ToneBox inBox, outBox;
        private TonePicker picker;              // every tone, in place of the lines; null: the lines
        private Size own;                       // the panel's size with its lines
        private readonly TickLabel talk, inScan, outScan;
        private readonly TextLabel trouble;
        private readonly FlatButton setKey;
        private string transmits = "";          // in the heading: the frequency the radio would transmit on, as typed and ticked

        // Set, with what was typed and ticked: the shift in Hz (0 simplex),
        // the tone sent and the tone waited for as the link says them ("0"
        // off, "1000", "D023"), whether the radio is to scan the input and
        // the output for them, and whether it is to talk around. The panel
        // closes.
        public event Action<long, string, string, bool, bool, bool> Applied;

        private ShiftTonePanel(long rxHz, long shiftHz, string txTone, string rxTone, bool fm, bool canScan, bool scanIn, bool scanOut, bool talkAround)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Font = Theme.Small;
            this.rxHz = rxHz;
            this.fm = fm;
            this.canScan = canScan;

            offsetBox = new InputBox { Height = BoxHigh, Cue = "simplex" };
            offsetBox.Box.Font = Theme.BodyBold;
            offsetBox.Box.MaxLength = 12;
            offsetBox.Box.AccessibleName = "Offset in MHz: plus or minus, empty for simplex";
            offsetBox.Text = RadioChannel.Offset(0, shiftHz);
            talk = new TickLabel { Text = "Talk around", Checked = talkAround && shiftHz != 0, AccessibleName = "Talk around: transmit on the frequency the radio listens on, the repeater's output" };
            talk.FitWidth();

            inBox = BoxFor(txTone, InLegend);
            inScan = ScanTick(scanIn, "Scan the input: the radio finds the tone from a station it hears there");
            outBox = BoxFor(rxTone, OutLegend);
            outScan = ScanTick(scanOut, "Scan the output: the radio finds the tone the repeater sends");

            trouble = Words.Line("", Theme.Small, Theme.TextSoft);
            setKey = new FlatButton { Text = "Set", Kind = ButtonKind.Primary, Compact = true, Height = BoxHigh, AccessibleName = "Set the offset, the tones and talk around on the radio, and start the scans ticked" };
            setKey.FitWidth();
            setKey.Width = Math.Max(setKey.Width, Theme.S(64));

            Controls.AddRange(new Control[] { offsetBox, talk, inBox, inScan, outBox, outScan, trouble, setKey });

            offsetBox.Box.TextChanged += (s, e) => Check(false);
            talk.CheckedChanged += (s, e) => Check(false);
            setKey.Click += (s, e) => TryApply();
            Check(false);

            // Wide enough for its columns, and for the longest thing the
            // bottom line says beside the Set key.
            int widest = 0;
            foreach (string words in new[] { OffsetHelp, "The radio cannot transmit on 000.000 MHz" })
            {
                widest = Math.Max(widest, Theme.Measure(words, Theme.Small).Width);
            }
            int boxes = Math.Max(Theme.S(92) + Theme.S(6) + UnitWide, fm ? inBox.WidthFor() : 0);
            int columns = Pad + LegendWide + Theme.S(10) + boxes + Theme.S(12) + TickWide + Pad;
            Width = Math.Max(columns, Pad + widest + Theme.S(12) + setKey.Width + Pad);
            Height = Head + Row * Rows + Foot;
        }

        private ToneBox BoxFor(string tone, string heading)
        {
            return new ToneBox { Compact = true, Heading = heading, Tone = tone, Visible = fm, Opener = ShowTones };
        }

        // Every tone, in place of the lines: a drop-down over this one, which
        // is one itself, would close it.
        private void ShowTones(ToneBox box, char typed)
        {
            own = Size;
            picker = new TonePicker(box.Heading, box.Tone, typed, true);
            picker.Picked += t => HideTones(box, t);
            picker.GoneBack += () => HideTones(box, box.Tone);
            foreach (Control c in Controls)
            {
                c.Visible = false;
            }
            Controls.Add(picker);
            Resized?.Invoke(picker.Size);
            picker.Focus();
        }

        private void HideTones(ToneBox box, string tone)
        {
            TonePicker old = picker;
            picker = null;
            box.Pick(tone);
            foreach (Control c in new Control[] { offsetBox, talk, trouble, setKey })
            {
                c.Visible = true;
            }
            foreach (Control c in new Control[] { inBox, inScan, outBox, outScan })
            {
                c.Visible = fm;
            }
            Resized?.Invoke(own);
            box.Key.Focus();
            Controls.Remove(old);
            BeginInvoke((Action)old.Dispose); // it is still in its own click
        }

        // The panel is to be this big from now on: the drop-down round it as well.
        private event Action<Size> Resized;

        private TickLabel ScanTick(bool on, string name)
        {
            var tick = new TickLabel { Text = "Scan", Checked = on && fm && canScan, AccessibleName = name, Visible = fm };
            tick.FitWidth();
            tick.Enabled = fm && canScan;
            return tick;
        }

        // The pages' measures: padding 10, lines of 34 with boxes and keys of
        // 28 in them, a bottom bar of 40. The heading strip is lower than a
        // list's, for a panel this small.
        private static int Pad { get { return Theme.S(10); } }
        private static int Head { get { return Theme.S(28); } }
        private static int Row { get { return Theme.S(34); } }
        private static int Foot { get { return Theme.S(40); } }
        private static int BoxHigh { get { return Theme.S(28); } }
        private int Rows { get { return fm ? 3 : 1; } }

        private int LegendWide
        {
            get
            {
                int wide = Theme.LegendWidth(OffsetLegend);
                if (fm)
                {
                    wide = Math.Max(wide, Math.Max(Theme.LegendWidth(InLegend), Theme.LegendWidth(OutLegend)));
                }
                return wide + Theme.S(4);
            }
        }

        private static int UnitWide { get { return Theme.Measure("MHz", Theme.Small).Width + Theme.S(4); } }

        private int TickWide { get { return fm ? Math.Max(talk.Width, Math.Max(inScan.Width, outScan.Width)) : talk.Width; } }

        // The columns: legends, boxes (which take what room is left), units, ticks.
        private int BoxLeft { get { return Pad + LegendWide + Theme.S(10); } }
        private int TickLeft { get { return Width - Pad - TickWide; } }
        private int UnitLeft { get { return TickLeft - Theme.S(12) - UnitWide; } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (setKey == null)
            {
                return; // the font set as it is made lays it out before there is anything in it
            }
            if (picker != null)
            {
                picker.Location = Point.Empty;
                return;
            }
            int boxWide = Math.Max(0, UnitLeft - Theme.S(6) - BoxLeft);
            int inset = (Row - BoxHigh) / 2;
            int y1 = Head + inset, y2 = y1 + Row, y3 = y2 + Row;
            offsetBox.SetBounds(BoxLeft, y1, boxWide, BoxHigh);
            talk.SetBounds(TickLeft, y1, talk.Width, BoxHigh);
            int toneWide = Math.Max(0, UnitLeft + UnitWide - BoxLeft);
            inBox.SetBounds(BoxLeft, y2, toneWide, BoxHigh);
            inScan.SetBounds(TickLeft, y2, inScan.Width, BoxHigh);
            outBox.SetBounds(BoxLeft, y3, toneWide, BoxHigh);
            outScan.SetBounds(TickLeft, y3, outScan.Width, BoxHigh);
            int foot = Head + Row * Rows;
            setKey.Location = new Point(Width - Pad - setKey.Width, foot + (Foot - setKey.Height) / 2);
            trouble.SetBounds(Pad, foot + (Foot - trouble.Height) / 2, Math.Max(0, setKey.Left - Theme.S(12) - Pad), trouble.Height);
        }

        // What is typed and ticked, read again as it changes: the frequency
        // it comes to in the heading, Talk around to be ticked only with an
        // offset, and in the bottom line what is wrong with the offset: in
        // amber with strict (Set), or when it cannot be on its way to
        // something right. False when it is wrong; otherwise the shift to send.
        private bool Check(bool strict)
        {
            long shift;
            return Check(strict, out shift);
        }

        private bool Check(bool strict, out long shift)
        {
            string says = "";
            bool amber = false;

            bool goes = RadioSettings.TryParseShift(offsetBox.Text, rxHz, out shift);
            if (!goes)
            {
                says = OffsetHelp;
                amber = strict;
            }
            else if (!RadioSettings.CanTune(rxHz + shift))
            {
                goes = false;
                says = "The radio cannot transmit on " + RadioSettings.FrequencyText(rxHz + shift) + " MHz";
                amber = true;
            }
            talk.Enabled = goes && shift != 0;
            transmits = goes ? RadioSettings.FrequencyText(TalksAround ? rxHz : rxHz + shift) + " MHz" : "";

            trouble.Text = says;
            trouble.ForeColor = amber ? Theme.AmberInk : Theme.TextSoft;
            Invalidate();
            return goes;
        }

        private bool TalksAround { get { return talk.Enabled && talk.Checked; } }

        private void TryApply()
        {
            long shift;
            if (!Check(true, out shift))
            {
                offsetBox.Box.Focus();
                offsetBox.Box.SelectAll();
                return;
            }
            Applied?.Invoke(shift, fm ? inBox.Tone : "0", fm ? outBox.Tone : "0", fm && inScan.Enabled && inScan.Checked, fm && outScan.Enabled && outScan.Checked, TalksAround);
        }

        // Enter sets; Tab goes round the panel's own boxes and keys, not the
        // drop-down's items. Escape is left to the drop-down, which closes.
        protected override bool ProcessDialogKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (picker != null)
            {
                return base.ProcessDialogKey(keyData);
            }
            if (key == Keys.Enter && (inBox.Key.Focused || outBox.Key.Focused))
            {
                return false; // it opens the tones
            }
            if (key == Keys.Enter && (keyData & (Keys.Control | Keys.Alt)) == 0)
            {
                TryApply();
                return true;
            }
            if (key == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0)
            {
                Control[] order = { offsetBox.Box, talk, inBox.Key, inScan, outBox.Key, outScan, setKey };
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
            if (picker != null)
            {
                return;
            }
            int edge = Theme.EdgeWidth;

            // The heading strip, as a page's panel has one: a small square,
            // what the panel is in capitals, and at its right end the one
            // fact worked out here, the frequency the radio transmits on.
            int strip = Head - edge;
            Theme.Fill(g, Theme.Legend, new Rectangle(0, 0, Width, strip));
            int mark = Theme.S(7), left = Pad, right = Width - Pad;
            Theme.Fill(g, Theme.MainKeyBottom, new Rectangle(left, (strip - mark) / 2, mark, mark));
            left += mark + Theme.S(8);
            if (transmits.Length > 0)
            {
                int w = Theme.Measure(transmits, Theme.SmallBold).Width + Theme.S(2);
                Theme.DrawRight(g, transmits, Theme.SmallBold, new Rectangle(right - w, 0, w, strip), Theme.Text);
                right -= w + Theme.S(5);
                int lw = Theme.LegendWidth("TX") + Theme.S(2);
                Theme.DrawLegend(g, "TX", new Rectangle(right - lw, 0, lw, strip), Theme.TextSoft, 1);
                right -= lw + Theme.S(10);
            }
            Theme.DrawLegend(g, fm ? "Offset and tones" : "Offset", new Rectangle(left, 0, Math.Max(0, right - left), strip), Theme.TextSoft);
            Theme.Hairline(g, Theme.LineStrong, 0, strip, Width);

            // The lines: a legend, the box, its unit, its tick; ruled off.
            PaintRow(g, 0, OffsetLegend, "MHz");
            if (fm)
            {
                PaintRow(g, 1, InLegend, "");
                PaintRow(g, 2, OutLegend, "");
            }
        }

        private void PaintRow(Graphics g, int row, string legend, string unit)
        {
            int top = Head + Row * row;
            Theme.DrawLegend(g, legend, new Rectangle(Pad, top, LegendWide, Row), Theme.TextSoft);
            if (unit.Length > 0)
            {
                Theme.Draw(g, unit, Theme.Small, new Rectangle(UnitLeft, top, UnitWide, Row), Theme.TextSoft);
            }
            Theme.Hairline(g, Theme.Line, 0, top + Row - Theme.EdgeWidth, Width);
        }

        // Opens the panel at a point of owner, for a channel or VFO that
        // receives on rxHz, transmits shiftHz away, sends txTone and waits
        // for rxTone ("0", "1000", "D023"); the keyboard on the input tone's
        // key when toneFirst. fm: tones can be set. canScan: the firmware
        // scans for one. scanIn, scanOut: that scan runs now, or waits its
        // turn, and its tick is on. talkAround: the radio talks around now.
        public static void Open(Control owner, Point at, long rxHz, long shiftHz, string txTone, string rxTone, bool fm, bool canScan, bool scanIn, bool scanOut,
                                bool talkAround, bool toneFirst, Action<long, string, string, bool, bool, bool> applied)
        {
            var panel = new ShiftTonePanel(rxHz, shiftHz, txTone, rxTone, fm, canScan, scanIn, scanOut, talkAround);
            var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = panel.Size };
            var drop = new ToolStripDropDown
            {
                Padding = new Padding(Theme.EdgeWidth),
                Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false },
                BackColor = Theme.Surface,
                AutoSize = true,
            };
            drop.Items.Add(host);
            panel.Resized += size =>
            {
                host.Size = size;
                drop.PerformLayout();
                Rectangle screen = Screen.FromControl(owner).WorkingArea;
                int x = Math.Max(screen.Left, Math.Min(drop.Left, screen.Right - drop.Width));
                int y = Math.Max(screen.Top, Math.Min(drop.Top, screen.Bottom - drop.Height));
                if (x != drop.Left || y != drop.Top)
                {
                    drop.Location = new Point(x, y);
                }
            };
            panel.Applied += (shift, tx, rx, wantIn, wantOut, talk) =>
            {
                drop.Close();
                applied(shift, tx, rx, wantIn, wantOut, talk);
            };
            drop.Closed += (s, e) => owner.BeginInvoke((Action)drop.Dispose);
            drop.Show(owner, at);
            if (toneFirst && fm)
            {
                panel.inBox.Key.Focus();
                return;
            }
            panel.offsetBox.Box.Focus();
            panel.offsetBox.Box.SelectAll();
        }
    }
}
