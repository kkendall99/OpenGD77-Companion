// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Decode Channel window: at the left what the signal is, on a display like
// the radio's, and under it what is known of it, one fact a line; at the right
// what was decoded, as text that can be selected, and a picture when one comes.
// It stays open for the next signal until it is closed. What it shows is worked
// out in MainForm.Decode.cs; the listening is core/Decode.cs.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class DecodeForm : Form
    {
        private readonly float scale;
        private readonly DecodeGlass glass;
        private readonly FactRows facts;
        private readonly TextBox text;
        private readonly LegendStrip textStrip;
        private readonly PictureView picture;
        private readonly Panel textSide, pictureRule;
        private readonly FlatButton mute, keep, save, clear, again;
        private readonly ToolTip tips = new ToolTip();
        private string keepTip;
        private bool muted;
        private string shown = "";
        private int lines;

        public event Action<bool> MuteAsked;
        public event Action KeepAsked;
        public event Action SaveAsked;
        public event Action ClearAsked;
        public event Action StartAsked;

        public DecodeForm(float scale)
        {
            this.scale = scale;
            Theme.Start(scale);
            Text = "Decode Channel - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(1360), screen.Width - S(80)), Math.Min(S(800), screen.Height - S(100)));
            MinimumSize = new Size(Math.Min(S(820), screen.Width), Math.Min(S(480), screen.Height));
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            // The strip of keys over both panels.
            var bar = new Panel { Dock = DockStyle.Top, Height = S(40) + Theme.EdgeWidth, BackColor = Theme.Legend };
            bar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, bar.Height - Theme.EdgeWidth, bar.Width);
            mute = Key("Mute", Glyph.Speaker, "Stop playing the sound here. Decoding goes on.");
            mute.Click += (s, e) =>
            {
                muted = !muted;
                mute.Lit = muted;
                mute.Text = muted ? "Muted" : "Mute";
                mute.Invalidate();
                MuteAsked?.Invoke(muted);
            };
            int widest = mute.Width;
            mute.Text = "Muted";
            mute.FitWidth();
            mute.Width = Math.Max(widest, mute.Width);
            mute.Text = "Mute";
            keep = Key("Keep", Glyph.Check, "");
            keep.Click += (s, e) => KeepAsked?.Invoke();
            again = Key("Listen again", Glyph.Refresh, "Open the radio up again on the channel it is on");
            again.Click += (s, e) => StartAsked?.Invoke();
            again.Visible = false;
            save = Key("Save text", Glyph.Download, "Save the decoded text as a file");
            save.Click += (s, e) => SaveAsked?.Invoke();
            clear = Key("Clear", Glyph.Trash, "Empty the decoded text");
            clear.Click += (s, e) => ClearAsked?.Invoke();
            Action place = () =>
            {
                int y = (bar.Height - Theme.EdgeWidth - S(28)) / 2, x = S(6);
                foreach (FlatButton b in new[] { mute, keep, again })
                {
                    b.Location = new Point(x, y);
                    x += b.Width + S(6);
                }
                clear.Location = new Point(bar.Width - S(6) - clear.Width, y);
                save.Location = new Point(clear.Left - S(6) - save.Width, y);
            };
            bar.Resize += (s, e) => place();
            foreach (FlatButton b in new[] { mute, keep, again, save, clear })
            {
                bar.Controls.Add(b);
            }

            glass = new DecodeGlass { Dock = DockStyle.Top, Height = S(148) };
            facts = new FactRows { Dock = DockStyle.Fill };
            var signalSide = new Panel { Dock = DockStyle.Left, Width = S(400), BackColor = Theme.Surface };
            signalSide.Controls.Add(facts);
            signalSide.Controls.Add(glass);
            signalSide.Controls.Add(new LegendStrip { Text = "Signal" });
            var rule = new Panel { Dock = DockStyle.Left, Width = Theme.EdgeWidth, BackColor = Theme.LineStrong };

            text = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Well,
                ForeColor = Theme.Text,
                Font = Theme.Mono,
                AccessibleName = "Decoded text",
                HideSelection = false,
            };
            var textRoom = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Well, Padding = new Padding(S(12), S(10), 0, S(8)), Cursor = Cursors.IBeam };
            textRoom.Controls.Add(text);
            textStrip = new LegendStrip { Text = "Decoded text" };
            picture = new PictureView { Dock = DockStyle.Bottom, Visible = false };
            textSide = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
            textSide.Controls.Add(textRoom);
            pictureRule = new Panel { Dock = DockStyle.Bottom, Height = Theme.EdgeWidth, BackColor = Theme.LineStrong, Visible = false };
            textSide.Controls.Add(pictureRule);
            textSide.Controls.Add(picture);
            textSide.Controls.Add(textStrip);
            textSide.Resize += (s, e) => PlacePicture();

            var card = new Card { Dock = DockStyle.Fill };
            card.Controls.Add(textSide);
            card.Controls.Add(rule);
            card.Controls.Add(signalSide);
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
            Shown += (s, e) => close.Focus();
        }

        private FlatButton Key(string words, Glyph icon, string tip)
        {
            var b = new FlatButton { Text = words, Icon = icon, Height = S(28), Compact = true };
            b.FitWidth();
            tips.SetToolTip(b, tip);
            return b;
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tips.Dispose();
            }
            base.Dispose(disposing);
        }

        public bool TextShown { get { return shown.Length > 0; } }

        public string DecodedText { get { return shown; } }

        // Many times a second: nothing is drawn unless it changes.
        public void ShowSignal(DecodeGlassView view, List<KeyValuePair<string, string>> list, bool canKeep, string whyKeep, bool stopped)
        {
            glass.Show(view);
            facts.Set(list);
            if (keep.Enabled != canKeep)
            {
                keep.Enabled = canKeep;
            }
            if (whyKeep != keepTip)
            {
                keepTip = whyKeep;
                tips.SetToolTip(keep, whyKeep);
            }
            if (again.Visible != stopped)
            {
                again.Visible = stopped;
            }
            bool any = shown.Length > 0;
            if (save.Enabled != any)
            {
                save.Enabled = clear.Enabled = any;
            }
        }

        // All of the text. Only what is new is put in when the rest is as it
        // was, so that a selection and the place scrolled to are kept.
        public void ShowText(string all, int count)
        {
            if (all == shown)
            {
                return;
            }
            if (shown.Length > 0 && all.StartsWith(shown, StringComparison.Ordinal))
            {
                int start = text.SelectionStart, length = text.SelectionLength;
                text.AppendText(all.Substring(shown.Length));
                if (length > 0)
                {
                    text.Select(start, length);
                }
            }
            else
            {
                text.Text = all;
                text.Select(text.TextLength, 0);
                text.ScrollToCaret();
            }
            shown = all;
            lines = count;
            textStrip.Count = (lines == 0) ? "" : (lines == 1) ? "1 line" : lines + " lines";
        }

        // A picture as it comes, or done. The caller keeps the image.
        public void ShowPicture(Image image, string words)
        {
            picture.Show(image, words);
            if (picture.Visible != (image != null))
            {
                picture.Visible = pictureRule.Visible = image != null;
                PlacePicture();
            }
        }

        private void PlacePicture()
        {
            int high = Math.Max(S(120), (textSide.Height - LegendStrip.High) * 58 / 100);
            if (picture.Height != high)
            {
                picture.Height = high;
            }
        }
    }

    // What the display at the left shows.
    internal sealed class DecodeGlassView
    {
        public string Status = "";     // LISTENING
        public string Name = "";       // DMR VOICE
        public string Note = "";       // under it: MUTED
        public bool Lit;               // a signal is there
        public bool HasReading;
        public int Dbm;

        public string Signature()
        {
            return Status + "|" + Name + "|" + Note + "|" + Lit + "|" + HasReading + "|" + Dbm;
        }
    }

    // The display: the radio's own glass, with the name of the signal in its
    // dots and its strength in bars.
    internal sealed class DecodeGlass : Control
    {
        private const int Bars = 40;
        private DecodeGlassView view = new DecodeGlassView();

        public DecodeGlass()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
            TabStop = false;
        }

        public void Show(DecodeGlassView v)
        {
            if (v.Signature() == view.Signature())
            {
                return;
            }
            view = v;
            AccessibleName = v.Status + ". " + v.Name;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            var glass = new Rectangle(Theme.S(12), Theme.S(12), Width - Theme.S(24), Height - Theme.S(24));
            if (glass.Width < Theme.S(80) || glass.Height < Theme.S(60))
            {
                return;
            }
            RadioDisplay.PaintGlass(g, glass);
            var inner = new Rectangle(glass.X + Theme.S(12), glass.Y + Theme.S(9), glass.Width - Theme.S(24), glass.Height - Theme.S(18));
            int words = Theme.Caps.Height;
            using (var ink = new SolidBrush(Color.FromArgb(238, RadioDisplay.Dark)))
            using (var ghost = new SolidBrush(Color.FromArgb(26, RadioDisplay.Dark)))
            {
                Theme.Draw(g, view.Status, Theme.Caps, new Rectangle(inner.X, inner.Y, inner.Width, words), RadioDisplay.Dark);
                if (view.Note.Length > 0)
                {
                    Theme.DrawRight(g, view.Note, Theme.Caps, new Rectangle(inner.X, inner.Y, inner.Width, words), RadioDisplay.Dark);
                }

                // The name as large as fits, in whole pixels to a dot.
                int barsHigh = Theme.S(12);
                int room = inner.Height - words - barsHigh - Theme.S(14);
                int letters = Math.Max(1, view.Name.Length);
                int pitch = Math.Max(1, Math.Min(Math.Min(Theme.S(5), room / LcdFont.Rows), inner.Width / (letters * LcdFont.Columns)));
                RadioDisplay.PaintDots(g, ink, view.Name, inner.X, inner.Y + words + Theme.S(6) + (room - LcdFont.Rows * pitch) / 2, letters, pitch);

                string reading = view.HasReading ? view.Dbm + " dBm" : "";
                int readingWide = Theme.Measure("-120 dBm", Theme.Caps).Width + Theme.S(4);
                Theme.DrawRight(g, reading, Theme.Caps, new Rectangle(inner.Right - readingWide, inner.Bottom - words + Theme.S(2), readingWide, words), RadioDisplay.Dark);
                float wide = inner.Width - readingWide - Theme.S(8), step = wide / Bars;
                int lit = !view.HasReading ? 0 : (int)Math.Round((view.Dbm - RadioMeter.S0Dbm) * Bars / (double)(RadioMeter.TopDbm - RadioMeter.S0Dbm));
                Theme.Smooth(g);
                for (int i = 0; i < Bars; i++)
                {
                    g.FillRectangle(i < lit ? ink : ghost, inner.X + i * step, inner.Bottom - barsHigh, Math.Max(1f, step - Math.Max(1.5f, Theme.S(1.8f))), barsHigh);
                }
            }
        }
    }

    // Facts in rows, one a line with a rule under each: its name in small
    // capitals at the left, the fact beside it.
    internal sealed class FactRows : Control
    {
        private List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
        private string shown = "";
        private readonly ToolTip tip = new ToolTip();
        private int tipRow = -1;

        public FactRows()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Surface;
            TabStop = false;
        }

        private static int RowHigh { get { return Theme.S(32); } }

        private int NameWide
        {
            get
            {
                int w = Theme.S(84);
                foreach (var r in rows)
                {
                    w = Math.Max(w, Theme.LegendWidth(r.Key));
                }
                return w + Theme.S(16);
            }
        }

        public void Set(List<KeyValuePair<string, string>> list)
        {
            var key = new StringBuilder();
            foreach (var r in list)
            {
                key.Append(r.Key).Append('\n').Append(r.Value).Append('\n');
            }
            if (key.ToString() == shown)
            {
                return;
            }
            shown = key.ToString();
            rows = list;
            tipRow = -1;
            Invalidate();
        }

        // A fact too long for its line says itself whole under the pointer.
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row = e.Y / RowHigh;
            if (row != tipRow)
            {
                tipRow = row;
                bool cut = row < rows.Count && Theme.Measure(rows[row].Value, Theme.BodyBold).Width > Width - Theme.S(28) - NameWide;
                tip.SetToolTip(this, cut ? rows[row].Value : "");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tip.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            Theme.Hairline(g, Theme.LineStrong, 0, 0, Width);
            int x = Theme.S(14), name = NameWide, y = 0;
            foreach (var r in rows)
            {
                Theme.DrawLegend(g, r.Key, new Rectangle(x, y, name, RowHigh), Theme.TextMuted);
                Theme.Draw(g, r.Value, Theme.BodyBold, new Rectangle(x + name, y, Width - x * 2 - name, RowHigh), Theme.Text);
                y += RowHigh;
                Theme.Hairline(g, Theme.Line, x, y - Theme.EdgeWidth, Width - x);
            }
        }
    }
}
