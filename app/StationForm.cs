// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// One station: where it last was, and every packet of it kept, the newest
// first. Opened by a double-click on the Heard or Packets page; kept up to
// date while open. One window per station. It has the main window's look: a
// dark band with the callsign, then panels.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed class StationForm : Form
    {
        private readonly float scale;
        private readonly Panel band;
        private readonly Card aboutCard;
        private readonly Facts about;
        private readonly DataList list;
        private List<PacketRecord> rows = new List<PacketRecord>();
        private double myLat = double.NaN, myLon = double.NaN;
        private bool metric;
        private Glyph picture = Glyph.Wave;
        private Tone pictureTone = Tone.Grey;
        private string heardText = "";

        public string Call { get; private set; }

        public event Action<string> SendMessage;
        public event Action SaveCsv;

        public StationForm(string call, float scale)
        {
            Call = call;
            this.scale = scale;
            Theme.Start(scale);
            Text = call + " - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(940), screen.Width - S(60)), Math.Min(S(600), screen.Height - S(100)));
            // Never larger than the screen: a small screen set to large text.
            MinimumSize = new Size(Math.Min(S(600), screen.Width), Math.Min(S(400), screen.Height));
            StartPosition = FormStartPosition.Manual; // placed by the main window, over itself
            ShowInTaskbar = false;

            // The band: what the station is, its callsign, when it was last heard.
            band = new BandPanel { Dock = DockStyle.Top, Height = S(84) };
            band.Paint += (s, e) => PaintBand(e.Graphics);

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(S(16), S(14), S(16), S(4)) };

            // What is known of it, each figure under its name.
            aboutCard = new Card { Dock = DockStyle.Top, Height = S(76) };
            about = new Facts { Dock = DockStyle.Top };
            about.HeightNeeded += (s, e) => aboutCard.Height = about.Height + aboutCard.Padding.Vertical;
            aboutCard.Controls.Add(about);

            var buttons = new Panel { Dock = DockStyle.Bottom, Height = S(68), BackColor = Theme.Page };
            var close = new FlatButton { Text = "Close" };
            close.FitWidth();
            close.Click += (s, e) => Close();
            var save = new FlatButton { Text = "Save as CSV...", Icon = Glyph.Download };
            save.FitWidth();
            save.Click += (s, e) => SaveCsv?.Invoke();
            var send = new FlatButton { Text = "Send it a message", Kind = ButtonKind.Primary, Icon = Glyph.Chat };
            send.FitWidth();
            send.Click += (s, e) => SendMessage?.Invoke(Call);
            buttons.Resize += (s, e) =>
            {
                int y = S(12);
                close.Location = new Point(buttons.Width - S(16) - close.Width, y);
                save.Location = new Point(close.Left - S(10) - save.Width, y);
                send.Location = new Point(save.Left - S(10) - send.Width, y);
            };
            buttons.Controls.Add(send);
            buttons.Controls.Add(save);
            buttons.Controls.Add(close);
            CancelButton = close;

            var card = new Card { Dock = DockStyle.Fill };
            list = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Packets from " + call,
                EmptyGlyph = Glyph.Stack,
                EmptyText = "Nothing from this station is kept.",
            };
            list.Add("Time", S(160));
            list.Add("Kind", S(146));      // THIRD PARTY, in a small window
            list.Add("Heard on", S(170));  // 146.520 MHz, CH 12
            list.Add("Where", S(130));
            list.Add("Through", S(110));
            list.Add("Details", S(200), fill: true);
            list.CellAt = CellAt;
            list.TipAt = row => (row < rows.Count) ? PacketLog.Printable(rows[row].Frame.ToString()) : null;
            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Copy the packet", () =>
            {
                int row = list.SelectedIndex;
                if (row >= 0 && row < rows.Count)
                {
                    try
                    {
                        Clipboard.SetText(PacketLog.Printable(rows[row].Frame.ToString()));
                    }
                    catch (Exception)
                    {
                        // The clipboard is in use by another program; nothing lost.
                    }
                }
            });
            menu.Opening += (s, e) => e.Cancel = list.SelectedIndex < 0;
            list.ContextMenuStrip = menu;
            Disposed += (s, e) => menu.Dispose(); // a menu is not the window's child: it goes when told to
            card.Controls.Add(list);

            body.Controls.Add(card);
            body.Controls.Add(new Panel { Dock = DockStyle.Top, Height = S(12), BackColor = Theme.Page });
            body.Controls.Add(aboutCard);

            Controls.Add(body);
            Controls.Add(buttons);
            Controls.Add(band);
        }

        // A panel that redraws all of itself when its size changes, without flicker.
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
            Icons.DrawChip(g, picture, pictureTone, new RectangleF(S(20), (band.Height - side) / 2f, side, side));
            int x = S(20) + side + S(16);
            int callWidth = Math.Min(Theme.Measure(Call, Theme.Big).Width, band.Width - x - S(20));
            Theme.Draw(g, Call, Theme.Big, new Rectangle(x, 0, Math.Max(0, callWidth), band.Height - S(2)), Theme.OnInk);
            int rest = x + callWidth + S(22);
            Theme.DrawRight(g, heardText, Theme.Small, new Rectangle(rest, 0, Math.Max(0, band.Width - rest - S(22)), band.Height), Theme.OnInkMuted);
        }

        private Cell CellAt(int row, int column)
        {
            if (row >= rows.Count)
            {
                return default(Cell);
            }
            PacketRecord r = rows[row];
            switch (column)
            {
                case 0:
                    return new Cell { Text = MainForm.WhenText(r.WhenUtc), Soft = true };
                case 1:
                    {
                        string kind = (r.Decoded != null) ? r.Decoded.Kind : "";
                        return new Cell { Text = kind, Tag = (kind.Length > 0) ? StationLook.KindTone(kind) : Tone.None };
                    }
                case 2:
                    return new Cell { Text = r.On.ShortText };
                case 3:
                    return new Cell { Text = MainForm.WhereText((r.Decoded != null) ? r.Decoded.Position : null, myLat, myLon, metric) };
                case 4:
                    return new Cell { Text = r.Via, Soft = true };
                default:
                    return new Cell { Text = MainForm.PacketDetails(r.Decoded, metric) };
            }
        }

        // s: the station's row, null if none is kept; packets: the newest first.
        public void Fill(HeardStation s, List<PacketRecord> packets, double myLat, double myLon, bool metric)
        {
            this.myLat = myLat;
            this.myLon = myLon;
            this.metric = metric;

            var facts = new List<KeyValuePair<string, string>>();
            if (s == null)
            {
                heardText = "";
                facts.Add(new KeyValuePair<string, string>("This station", "Nothing from it is kept"));
            }
            else
            {
                string ago = HeardList.AgoText(DateTime.UtcNow - s.LastHeardUtc);
                heardText = "Last heard " + ago;
                facts.Add(new KeyValuePair<string, string>("Last heard",
                    ago + " (" + s.LastHeardUtc.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.CurrentCulture) + ")"));
                facts.Add(new KeyValuePair<string, string>("Heard on", s.LastOn.Known ? s.LastOn.Text : "Not recorded"));
                facts.Add(new KeyValuePair<string, string>("Came", (s.Via == "direct") ? "directly" : "through " + s.Via));
                facts.Add(new KeyValuePair<string, string>("Packets kept", s.Count.ToString(CultureInfo.InvariantCulture)));
                AprsPosition p = s.Position;
                if (p != null)
                {
                    facts.Add(new KeyValuePair<string, string>(
                        "Position at " + s.PositionUtc.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture),
                        Geo.FormatLatLon(p.Latitude, p.Longitude)));
                    if (!double.IsNaN(myLat) && !double.IsNaN(myLon))
                    {
                        double km = Geo.DistanceKm(myLat, myLon, p.Latitude, p.Longitude);
                        facts.Add(new KeyValuePair<string, string>("From here",
                            Geo.DistanceText(km, metric) + " " + Geo.Compass(Geo.BearingDeg(myLat, myLon, p.Latitude, p.Longitude))));
                    }
                    string moving = Moving(p, metric);
                    if (moving.Length > 0)
                    {
                        facts.Add(new KeyValuePair<string, string>("Moving", moving));
                    }
                }
                else
                {
                    facts.Add(new KeyValuePair<string, string>("Position", "It has not sent one"));
                }
                string details = MainForm.PacketDetails(s.LastDecoded, metric);
                if (details.Length > 0)
                {
                    facts.Add(new KeyValuePair<string, string>("Last said", details));
                }
            }
            about.Set(facts);
            picture = StationLook.Picture(s, out pictureTone);
            band.Invalidate();

            // The same packet stays picked when a new one moves every row down.
            int picked = list.SelectedIndex;
            PacketRecord was = (picked >= 0 && picked < rows.Count) ? rows[picked] : null;
            rows = packets ?? new List<PacketRecord>();
            list.RowCount = rows.Count;
            list.SelectedIndex = (was != null) ? rows.IndexOf(was) : -1;
            list.Reload();
        }

        // "46 km/h, heading W (251°), 395 m up", or "" when it says none of it.
        private static string Moving(AprsPosition p, bool metric)
        {
            var parts = new List<string>();
            if (p.SpeedKmh.HasValue && p.SpeedKmh.Value > 0)
            {
                double v = metric ? p.SpeedKmh.Value : p.SpeedKmh.Value / 1.609344;
                parts.Add(Math.Round(v).ToString("0", CultureInfo.InvariantCulture) + (metric ? " km/h" : " mph"));
            }
            if (p.CourseDeg.HasValue)
            {
                parts.Add("heading " + Geo.Compass(p.CourseDeg.Value) + " (" + p.CourseDeg.Value.ToString(CultureInfo.InvariantCulture) + "°)");
            }
            if (p.AltitudeM.HasValue)
            {
                double a = metric ? p.AltitudeM.Value : p.AltitudeM.Value / 0.3048;
                parts.Add(Math.Round(a).ToString("0", CultureInfo.InvariantCulture) + (metric ? " m" : " ft") + " up");
            }
            if (parts.Count == 0)
            {
                return "";
            }
            return string.Join(", ", parts.ToArray());
        }
    }
}
