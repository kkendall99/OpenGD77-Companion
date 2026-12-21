// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// One DMR caller: everything known of the ham, one fact to each name
// (callsign, name, town, state, country, DMR ID, how often heard and how long
// they talked, first and last heard, the talk groups they were heard on), and
// under it their calls, the newest first, with Play where a call was
// recorded. Opened by a double-click on the DMR page; kept up to date while
// open. One window per DMR ID. The look of the station window (StationForm).
//
// Two keys write to them. Send text opens the Messages page with To filled
// in and leaves the radio where it is. Tune radio and text first puts the
// radio where they were last heard (the list's top row: its channel, time
// slot, colour code and talk group), then does the same; the window closes
// once the radio is there, and says here why when the radio would not go.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed class CallerForm : Form
    {
        // A call of theirs, as the DMR page names it.
        public sealed class Row
        {
            public DmrCall Call;
            public string TalkGroup = "";
            public bool Recorded;
        }

        private readonly float scale;
        private readonly Panel band;
        private readonly Facts about;
        private readonly DataList list;
        private readonly FlatButton qrz;
        private readonly FlatButton tune;
        private readonly Panel saidHost;
        private readonly Notice said;
        private readonly ToolTip tips = new ToolTip();
        private List<Row> rows = new List<Row>();
        private string title = "";
        private string heardText = "";
        private string callsign;

        public int Id { get; private set; }

        public event Action<DmrCall> PlayAsked;
        public event Action<string> QrzAsked;
        public event Action<int> TextAsked;   // Send text: the Messages page on DMR, to this caller
        public event Action<DmrCall> TuneTextAsked;   // Tune radio and text: the radio where this call of theirs, the last, was heard; then as Send text

        public CallerForm(int id, float scale)
        {
            Id = id;
            this.scale = scale;
            Theme.Start(scale);
            title = DmrNaming.IdText(id);
            Text = title + " - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(900), screen.Width - S(60)), Math.Min(S(600), screen.Height - S(100)));
            MinimumSize = new Size(Math.Min(S(740), screen.Width), Math.Min(S(400), screen.Height)); // the four keys side by side
            StartPosition = FormStartPosition.Manual; // placed by the main window, over itself
            ShowInTaskbar = false;

            band = new BandPanel { Dock = DockStyle.Top, Height = S(84) };
            band.Paint += (s, e) => PaintBand(e.Graphics);

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(S(16), S(14), S(16), S(4)) };
            var aboutCard = new Card { Dock = DockStyle.Top, Height = S(76) };
            about = new Facts { Dock = DockStyle.Top };
            about.HeightNeeded += (s, e) => aboutCard.Height = about.Height + aboutCard.Padding.Vertical;
            aboutCard.Controls.Add(about);

            var buttons = new Panel { Dock = DockStyle.Bottom, Height = S(68), BackColor = Theme.Page };
            var close = new FlatButton { Text = "Close" };
            close.FitWidth();
            close.Click += (s, e) => Close();
            qrz = new FlatButton { Text = "Open on qrz.com", Icon = Glyph.Person, Visible = false };
            qrz.FitWidth();
            qrz.Click += (s, e) =>
            {
                if (callsign != null)
                {
                    QrzAsked?.Invoke(callsign);
                }
            };
            var text = new FlatButton { Text = "Send text", Icon = Glyph.Chat };
            text.FitWidth();
            text.Click += (s, e) =>
            {
                int id = Id;
                Close(); // the message is written on the Messages page: this window has done its part
                TextAsked?.Invoke(id);
            };
            tips.SetToolTip(text, "Write to them from the channel the radio is on now.\nThe radio is not moved.");
            tune = new FlatButton { Text = "Tune radio and text", Icon = Glyph.Radio };
            tune.FitWidth();
            tune.Click += (s, e) =>
            {
                if (rows.Count == 0)
                {
                    Say("No call of this caller is kept, so where they were heard is not known.");
                    return;
                }
                Say("");
                TuneTextAsked?.Invoke(rows[0].Call);
            };
            buttons.Resize += (s, e) =>
            {
                int y = S(12);
                close.Location = new Point(buttons.Width - S(16) - close.Width, y);
                qrz.Location = new Point(close.Left - S(10) - qrz.Width, y);
                text.Location = new Point(S(16), y); // at the left: QRZ comes and goes
                tune.Location = new Point(text.Right + S(10), y);
            };
            buttons.Controls.Add(text);
            buttons.Controls.Add(tune);
            buttons.Controls.Add(qrz);
            buttons.Controls.Add(close);
            CancelButton = close;

            var card = new Card { Dock = DockStyle.Fill };
            list = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Calls of " + title,
                EmptyGlyph = Glyph.Person,
                EmptyText = "No call of this caller is kept.",
                RowHeight = S(34),
            };
            list.Add("Time", S(140));
            list.Add("Talk group", S(170));
            list.Add("Channel", S(150), fill: true);
            list.Add("TS", S(50));
            list.Add("CC", S(50)).HeadTip = "The colour code the call was heard with";
            list.Add("Length", S(80), right: true);
            list.Add("Signal", S(150));
            ListColumn play = list.Add("Play", S(70));
            play.Keep = play.Button = true;
            play.Tip = "Play the recording of this call";
            list.CellAt = CellAt;
            list.LookAt = row => new RowLook { Tone = (row < rows.Count && rows[row].Call.Going) ? Tone.Green : Tone.None };
            list.CellClicked += (row, column) =>
            {
                if (column == 7 && row < rows.Count && rows[row].Recorded)
                {
                    PlayAsked?.Invoke(rows[row].Call);
                }
            };
            list.RowActivated += row =>
            {
                if (row < rows.Count && rows[row].Recorded)
                {
                    PlayAsked?.Invoke(rows[row].Call);
                }
            };
            card.Controls.Add(list);

            body.Controls.Add(card);
            body.Controls.Add(new Panel { Dock = DockStyle.Top, Height = S(12), BackColor = Theme.Page });
            body.Controls.Add(aboutCard);

            // Over the keys: why the radio would not go where Tune radio and
            // text sends it. No room is kept for it: it is seldom said.
            saidHost = new Panel { Dock = DockStyle.Bottom, Height = 0, BackColor = Theme.Page, Visible = false };
            said = new Notice { Plain = true, Tone = Tone.Amber, Location = new Point(S(16), S(4)) };
            saidHost.Controls.Add(said);
            saidHost.Resize += (s, e) => PlaceSaid();

            Controls.Add(body);
            Controls.Add(saidHost);
            Controls.Add(buttons);
            Controls.Add(band);
        }

        // Said over the keys, in amber; "" takes it away.
        public void Say(string text)
        {
            text = text ?? "";
            said.Say(text, Tone.Amber);
            saidHost.Visible = text.Length > 0;
            PlaceSaid();
        }

        private void PlaceSaid()
        {
            if (!saidHost.Visible)
            {
                return;
            }
            said.Width = Math.Max(S(80), saidHost.Width - S(32));
            said.Fit();
            int need = said.Height + S(6);
            if (saidHost.Height != need)
            {
                saidHost.Height = need;
            }
        }

        private sealed class BandPanel : Panel
        {
            public BandPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Ink;
            }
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

        private void PaintBand(Graphics g)
        {
            if (band.Width <= 0 || band.Height <= 0)
            {
                return;
            }
            using (var ground = new LinearGradientBrush(new Rectangle(0, 0, band.Width, band.Height), Theme.Ink, Theme.InkFar, 0f))
            {
                g.FillRectangle(ground, 0, 0, band.Width, band.Height);
            }
            Theme.Fill(g, Theme.InkEdge, new Rectangle(0, band.Height - Theme.EdgeWidth, band.Width, Theme.EdgeWidth));
            int side = S(48);
            bool talking = rows.Count > 0 && rows[0].Call.Going;
            Icons.DrawChip(g, Glyph.Person, talking ? Tone.Green : Tone.Teal, new RectangleF(S(20), (band.Height - side) / 2f, side, side));
            int x = S(20) + side + S(16);
            int titleWidth = Math.Min(Theme.Measure(title, Theme.Big).Width, band.Width - x - S(20));
            Theme.Draw(g, title, Theme.Big, new Rectangle(x, 0, Math.Max(0, titleWidth), band.Height - S(2)), Theme.OnInk);
            int rest = x + titleWidth + S(22);
            Theme.DrawRight(g, heardText, Theme.Small, new Rectangle(rest, 0, Math.Max(0, band.Width - rest - S(22)), band.Height), Theme.OnInkMuted);
        }

        private Cell CellAt(int row, int column)
        {
            if (row >= rows.Count)
            {
                return default(Cell);
            }
            Row r = rows[row];
            DmrCall c = r.Call;
            switch (column)
            {
                case 0:
                    return c.Going ? new Cell { Text = "TALKING", Tag = Tone.Green } : new Cell { Text = MainForm.WhenText(c.StartUtc), Soft = true };
                case 1:
                    return new Cell { Text = r.TalkGroup, Tag = c.Private ? Tone.Amber : Tone.Teal };
                case 2:
                    return new Cell { Text = c.Channel, Soft = true };
                case 3:
                    return new Cell { Text = (c.Slot > 0) ? c.Slot.ToString(CultureInfo.InvariantCulture) : "", Soft = true };
                case 4:
                    return new Cell { Text = (c.ColourCode >= 0) ? c.ColourCode.ToString(CultureInfo.InvariantCulture) : "", Soft = true };
                case 5:
                    return new Cell { Text = Recording.LengthText(c.Ms), Bold = c.Going };
                case 6:
                    return new Cell { Text = c.HasSignal ? RadioMeter.SText(c.Dbm) + "  " + c.Dbm.ToString(CultureInfo.InvariantCulture) + " dBm" : "", Soft = true };
                default:
                    return r.Recorded ? new Cell { Chip = Glyph.Play, ChipTone = Tone.Grey, Bare = true } : default(Cell);
            }
        }

        // known: what the names list says of them, null when nothing;
        // radioName: the radio's latest name for them; calls: the newest first.
        public void Fill(DmrIdRecord known, string radioName, List<Row> calls)
        {
            rows = calls ?? new List<Row>();
            string call = DmrNaming.Callsign(known, radioName);
            string name = (known != null) ? (known.FirstName + " " + known.LastName).Trim() : DmrNaming.Name(null, radioName);
            title = (call.Length > 0) ? call : DmrNaming.IdText(Id);
            Text = title + ((name.Length > 0) ? " " + name : "") + " - " + Program.Name;
            callsign = (call.Length > 0) ? Qrz.Callsign(call) : null;
            qrz.Visible = callsign != null;

            int heard = 0;
            long ms = 0;
            DateTime first = DateTime.MaxValue, last = DateTime.MinValue;
            var groups = new List<string>();
            var times = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Row r in rows)
            {
                heard++;
                ms += r.Call.Ms;
                if (r.Call.StartUtc < first)
                {
                    first = r.Call.StartUtc;
                }
                if (r.Call.StartUtc > last)
                {
                    last = r.Call.StartUtc;
                }
                int n;
                if (!times.TryGetValue(r.TalkGroup, out n))
                {
                    groups.Add(r.TalkGroup);
                }
                times[r.TalkGroup] = n + 1;
            }
            bool talking = rows.Count > 0 && rows[0].Call.Going;
            heardText = talking ? "Talking now" : (heard > 0) ? "Last heard " + HeardList.AgoText(DateTime.UtcNow - last) : "";

            var facts = new List<KeyValuePair<string, string>>();
            Add(facts, "Callsign", call);
            Add(facts, "Name", name);
            if (known != null)
            {
                Add(facts, "Town", known.City);
                Add(facts, "State", known.State);
                Add(facts, "Country", known.Country);
            }
            Add(facts, "DMR ID", Id.ToString(CultureInfo.InvariantCulture));
            if (heard > 0)
            {
                Add(facts, "Heard", (heard == 1) ? "Once" : heard.ToString("N0", CultureInfo.CurrentCulture) + " times");
                Add(facts, "Talked", Recording.LengthText((int)Math.Min(int.MaxValue, ms)));
                Add(facts, "First heard", MainForm.WhenText(first));
                Add(facts, "Last heard", MainForm.WhenText(last));
                foreach (string g in groups)
                {
                    Add(facts, "Talk group", g + "  (" + ((times[g] == 1) ? "once" : times[g].ToString(CultureInfo.CurrentCulture) + " times") + ")");
                }
            }
            about.Set(facts);
            band.Invalidate();
            tips.SetToolTip(tune, TuneTip());

            int picked = list.SelectedIndex;
            string was = (picked >= 0 && picked < rows.Count) ? rows[picked].Call.Key : null;
            list.RowCount = rows.Count;
            list.SelectedIndex = (was != null) ? rows.FindIndex(r => r.Call.Key == was) : -1;
            list.Reload();
        }

        // What Tune radio and text will do, one fact to a line: where the
        // top row says they were last heard.
        private string TuneTip()
        {
            if (rows.Count == 0)
            {
                return "Puts the radio where they were last heard, then opens Messages to write to them.";
            }
            Row r = rows[0];
            DmrCall c = r.Call;
            var lines = new List<string>
            {
                "Puts the radio where " + title + " was last heard,",
                "then opens Messages to write to them:",
                "",
                "Channel    " + ((c.Channel.Length > 0) ? c.Channel : RadioSettings.FrequencyText(c.FrequencyHz) + " MHz"),
            };
            if (c.Slot > 0)
            {
                lines.Add("Time slot    " + c.Slot.ToString(CultureInfo.InvariantCulture));
            }
            if (c.ColourCode >= 0)
            {
                lines.Add("Colour code    " + c.ColourCode.ToString(CultureInfo.InvariantCulture));
            }
            if (!c.Private)
            {
                lines.Add("Talk group    " + r.TalkGroup);
            }
            return string.Join("\n", lines);
        }

        private static void Add(List<KeyValuePair<string, string>> facts, string name, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                facts.Add(new KeyValuePair<string, string>(name, value));
            }
        }
    }
}
