// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A station picked on the map: a panel that slides in over the map from its
// right edge, as tall as the map, and slides out again when closed. It
// replaced the small card beside the station (up to 1.14), which had to cut
// lines short. At the top, fixed: the strip that names the station (on the
// display's green when it was heard straight from it, with DIRECT or DIGI and
// the signal) and the keys (Message, Details, QRZ, Tune radio). Under them,
// how far and which way, how it moves, the voice frequency it names, what
// it said, its facts, and its last packets. The facts are in groups under
// heading strips (StationFacts.ForPanel: Reception, Position, This trip or
// Last trip, History), ruled as a ledger is, one figure to a line: a legend
// at the left and the figure beside it in one column all the way down. When
// all that is taller than the map, the wheel and the slim scroll bar move it.
//
// Between the keys and the body, fixed too, the time row: the History key
// at its left (10 December 2026, in place of the kind of packet it sent
// last, which said little: lit, the map shows this station alone with the
// line of where it has been, as Play does; lit too while back in time or
// playing, and pressed then it goes back to now), when it was heard (the
// live edge, place 0), with an arrow up and an
// arrow down at its right when it has been in more than one place
// (Travel.Places), and left of them the place shown ("Pos 3 of 22", 0 being
// now). Down steps back one place, up one forward; the wheel over
// the row does the same. Back in time the row says, in bold, when it was at
// the place shown and how long ago that is; the distance and movement
// lines say the same of that place (which way and how fast it came, how long
// it stood there), and the Position group is of that place too. While
// History is lit, a row under it with one choice under the History key
// (HistorySpan, 10 December 2026): how far back the track goes, from the last
// 10 minutes to the last week (Travel.Within); the arrows, Play, the count
// and the track keep to it. Under that, the play row: Play (one place a second, forward
// to now; from the oldest when at now), the Loop tick box (again from the
// oldest after now; the arrows go round too), the Propagation tick box (a
// ring on the map round the station, as far as it is reckoned to reach:
// Propagation.Of; there only for a station heard direct from a place it gave) and
// Live (straight back to now).
//
// In its last packets, each packet's kind is a key too: it steps to the place
// the station was at when it sent that packet, as the arrows would. Several
// packets can share one place; back in time, the packets sent from the place
// shown are marked as the picked row of a list is (Theme.Selected).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // One of a station's last packets, as the panel lists it.
    internal sealed class MapPanelPacket
    {
        public string When = "";
        public string Kind = "";
        public string Via = "";    // "direct", or the digipeater it came through
        public string Text = "";
        public int Place = -1;     // how many places back it was sent from (0: now); -1: not known, and not a key
    }

    // What the panel says of a station.
    internal sealed class MapPanelInfo
    {
        public string Call = "";
        public Glyph Picture = Glyph.Pin;
        public Tone Tone = Tone.Blue;
        public string Ago = "";                 // "heard 4 min ago"; back in time, when it was at the place shown
        public string Far = "";                 // "3.1 mi SW of you"; "" while this station's place is not known
        public double Bearing = double.NaN;
        public string Travel = "";              // Travel.Summary; "" for nothing known
        public double TravelWay = double.NaN;   // moving: the way it goes, for the arrow; NaN: standing
        public string Said = "";
        public string Voice = "";               // VoiceChannel.Text; "" for none, and then no Tune radio key
        public bool LookUp;                     // a callsign qrz.com can look up: the QRZ key
        public bool? Direct;                    // heard straight from it (true), only through a digipeater (false), null: not known
        public int? Dbm;                        // the strongest direct reading, else the digipeater's
        public List<FactGroup> Groups = new List<FactGroup>();   // StationFacts.ForPanel
        public List<MapPanelPacket> Packets = new List<MapPanelPacket>();   // the newest first
        public int PacketCount;                 // all kept, of which Packets are the newest

        // Its places (Travel.Places) and where in them the panel is.
        public bool HasHistory;                 // in more than one place in all that is kept: the arrows and the play row
        public int Places;                      // how many in the time chosen under History; under 2 the arrows and Play are dim
        public int Back;                        // how many places back from now the panel shows: 0, the live edge
        public bool Past;                       // back in time, playing or History: the map shows this station alone, with its track
        public bool Playing;
        public bool Loop;
        public string Count = "";               // "Pos 5 of 10"
        public bool Reach;                      // how far it reaches can be worked out: the Propagation tick box
        public bool ShowReach;                  // ... and it is ticked
        public string AgoShort = "";            // Ago in fewer words, for a narrow row
        public string Stood = "";               // back in time: how long it stood at the place shown
    }

    internal sealed class MapPanel : Control
    {
        private const int SlideMs = 160;
        private const int SaidLines = 12;      // a very long comment stops here, with "..."
        private const int PacketLines = 3;

        public readonly FlatButton MessageKey;
        public readonly FlatButton DetailsKey;
        public readonly FlatButton QrzKey;
        public readonly FlatButton TuneKey;
        public readonly FlatButton CloseKey;
        public readonly FlatButton HistoryKey;
        public readonly ChoiceButton HistorySpan;   // under History while it is lit: how far back
        public readonly FlatButton EarlierKey;
        public readonly FlatButton LaterKey;
        public readonly FlatButton LiveKey;
        public readonly FlatButton PlayKey;
        public readonly TickLabel LoopTick;
        public readonly TickLabel ReachTick;    // Propagation

        // The wheel over the time row: +1 a place later, -1 earlier.
        public event Action<int> Stepped;

        // A packet's kind clicked: the place it was sent from, as places back.
        public event Action<int> PlacePicked;

        // Escape: the page goes back to now first, and closes the panel then.
        public event Action EscapePressed;

        private readonly SlimScroll bar = new SlimScroll(false);
        private readonly Timer slide = new Timer { Interval = 15 };
        private MapPanelInfo info = new MapPanelInfo();
        private long slideAt;
        private int slideFrom;
        private int contentHigh;
        private int wheelLeft;

        // The packets' kinds that are keys, from the top of the body (not
        // scrolled); Rectangle.Empty for one that is not. The one under the mouse.
        private readonly List<Rectangle> kindKeys = new List<Rectangle>();
        private int kindHover = -1;

        // How tall each packet's words are, at one width: a long list is not
        // measured again on every refresh.
        private readonly Dictionary<string, int> wordsHigh = new Dictionary<string, int>();
        private int wordsWide;

        public MapPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Surface;
            Width = Theme.S(400);
            Visible = false;
            int key = Theme.S(28);
            CloseKey = new FlatButton { Icon = Glyph.Close, Compact = true, Width = key, Height = key, AccessibleName = "Close the station's panel" };
            MessageKey = new FlatButton { Text = "Message", Icon = Glyph.Chat, Kind = ButtonKind.Primary, Compact = true, Height = key };
            MessageKey.FitWidth();
            DetailsKey = new FlatButton { Text = "Details", Icon = Glyph.Stack, Compact = true, Height = key };
            DetailsKey.FitWidth();
            QrzKey = new FlatButton { Text = "QRZ", Compact = true, Height = key, AccessibleName = "Look up on qrz.com" };
            QrzKey.FitWidth();
            TuneKey = new FlatButton { Text = "Tune radio", Icon = Glyph.Radio, Compact = true, Height = key, Visible = false };
            TuneKey.FitWidth();
            HistoryKey = new FlatButton { Text = "History", Compact = true, Height = key, Visible = false, Lit = true, AccessibleName = "Its track on the map" };
            HistoryKey.FitWidth();   // as wide as when lit: it does not change size
            HistoryKey.Lit = false;
            HistorySpan = new ChoiceButton { Compact = true, Visible = false, AccessibleName = "How far back its track goes" };
            EarlierKey = new FlatButton { Icon = Glyph.ChevronDown, Compact = true, Width = key, Height = key, Visible = false, AccessibleName = "Earlier position" };
            LaterKey = new FlatButton { Icon = Glyph.ChevronUp, Compact = true, Width = key, Height = key, Visible = false, AccessibleName = "Later position" };
            LiveKey = new FlatButton { Text = "Live", Compact = true, Height = key, Visible = false, AccessibleName = "Back to its position now" };
            LiveKey.FitWidth();
            PlayKey = new FlatButton { Text = "Pause", Icon = Glyph.Pause, Compact = true, Height = key, Visible = false };
            PlayKey.FitWidth();   // as wide as its longer word: it does not move
            PlayKey.Text = "Play";
            PlayKey.Icon = Glyph.Play;
            LoopTick = new TickLabel { Text = "Loop", Height = key, Visible = false };
            LoopTick.FitWidth();
            ReachTick = new TickLabel { Text = "Propagation", Height = key, Visible = false };
            ReachTick.FitWidth();
            Controls.Add(CloseKey);
            Controls.Add(HistoryKey);
            Controls.Add(HistorySpan);
            Controls.Add(EarlierKey);
            Controls.Add(LaterKey);
            Controls.Add(LiveKey);
            Controls.Add(PlayKey);
            Controls.Add(LoopTick);
            Controls.Add(ReachTick);
            Controls.Add(MessageKey);
            Controls.Add(DetailsKey);
            Controls.Add(QrzKey);
            Controls.Add(TuneKey);
            Controls.Add(bar);
            MessageKey.TabIndex = 0;
            DetailsKey.TabIndex = 1;
            QrzKey.TabIndex = 2;
            TuneKey.TabIndex = 3;
            CloseKey.TabIndex = 12;
            HistoryKey.TabIndex = 4;
            LaterKey.TabIndex = 5;
            EarlierKey.TabIndex = 6;
            HistorySpan.TabIndex = 7;
            PlayKey.TabIndex = 8;
            LoopTick.TabIndex = 9;
            ReachTick.TabIndex = 10;
            LiveKey.TabIndex = 11;
            bar.Visible = false;
            bar.ValueChanged += (s, e) => Invalidate();
            slide.Tick += (s, e) => Slide();
        }

        // Open, or sliding in; false while sliding out and when gone.
        public bool Open { get; private set; }

        public string Call { get { return info.Call; } }

        private int Pad { get { return Theme.S(12); } }
        private int HeadHigh { get { return Theme.S(48); } }
        private int KeysHigh { get { return Theme.S(44); } }
        private int TimeTop { get { return HeadHigh + KeysHigh; } }
        private int TimeHigh { get { return Theme.S(40); } }
        private bool Steps { get { return info.HasHistory; } }   // more than one place: the arrows and the play row
        private int SpanHigh { get { return (Steps && info.Past) ? Theme.S(40) : 0; } }   // History lit: the row of how far back
        private int PlayHigh { get { return Steps ? Theme.S(40) : 0; } }
        private int BodyTop { get { return TimeTop + TimeHigh + SpanHigh + PlayHigh; } }

        // ------------------------------------------------------------------
        // Sliding in and out, at the right edge of the map.

        public void SlideIn()
        {
            if (Open || Parent == null)
            {
                return;
            }
            Open = true;
            if (!Visible)
            {
                SetBounds(Parent.ClientSize.Width, 0, Width, Parent.ClientSize.Height);
                Visible = true;
                BringToFront();
            }
            StartSlide();
        }

        public void SlideOut()
        {
            if (!Open)
            {
                return;
            }
            Open = false;
            StartSlide();
        }

        private void StartSlide()
        {
            slideFrom = Left;
            slideAt = Clock.Now;
            slide.Start();
        }

        private int Target
        {
            get
            {
                int edge = (Parent != null) ? Parent.ClientSize.Width : Right;
                return Open ? edge - Width : edge;
            }
        }

        private void Slide()
        {
            double t = Math.Min(1.0, (Clock.Now - slideAt) / (double)SlideMs);
            double ease = 1 - Math.Pow(1 - t, 3);
            Left = slideFrom + (int)Math.Round((Target - slideFrom) * ease);
            if (t >= 1.0)
            {
                slide.Stop();
                if (!Open)
                {
                    Visible = false;
                }
            }
        }

        // Again when the map changes size: as tall as it, against its right edge.
        public void Place()
        {
            if (Parent == null || !Visible)
            {
                return;
            }
            if (Height != Parent.ClientSize.Height)
            {
                Height = Parent.ClientSize.Height;
            }
            Top = 0;
            if (!slide.Enabled)
            {
                Left = Target;
            }
        }

        // ------------------------------------------------------------------
        // What it says.

        public void Fill(MapPanelInfo station)
        {
            bool other = station == null || !string.Equals(station.Call, info.Call, StringComparison.OrdinalIgnoreCase);
            info = station ?? new MapPanelInfo();
            TuneKey.Visible = info.Voice.Length > 0;
            QrzKey.Visible = info.LookUp;
            foreach (Control c in new Control[] { HistoryKey, EarlierKey, LaterKey, LiveKey, PlayKey, LoopTick })
            {
                c.Visible = Steps;
            }
            HistorySpan.Visible = Steps && info.Past;
            bool round = info.Loop && info.Places >= 2;   // Loop: the arrows go round
            EarlierKey.Enabled = round || info.Back < info.Places - 1;
            LaterKey.Enabled = round || info.Back > 0;
            PlayKey.Enabled = info.Playing || info.Places >= 2;
            LiveKey.Enabled = info.Past;
            if (HistoryKey.Lit != info.Past)
            {
                HistoryKey.Lit = info.Past;
                HistoryKey.Invalidate();
            }
            PlayKey.Text = info.Playing ? "Pause" : "Play";
            PlayKey.Icon = info.Playing ? Glyph.Pause : Glyph.Play;
            PlayKey.Invalidate();
            if (LoopTick.Checked != info.Loop)
            {
                LoopTick.Checked = info.Loop;
            }
            ReachTick.Visible = Steps && info.Reach;
            if (ReachTick.Checked != info.ShowReach)
            {
                ReachTick.Checked = info.ShowReach;
            }
            if (other)
            {
                bar.Value = 0;   // a new station: from its top
                kindHover = -1;
            }
            Lay();
            Invalidate();
        }

        // Tune radio, or Back once the radio has been tuned to this station:
        // Back puts it where it was before.
        public bool TuneIsBack { get; private set; }

        public void ShowTuneBack(bool back)
        {
            if (TuneIsBack == back)
            {
                return;
            }
            TuneIsBack = back;
            TuneKey.Text = back ? "Back" : "Tune radio";
            TuneKey.Icon = back ? Glyph.Back : Glyph.Radio;
            TuneKey.FitWidth();
            TuneKey.Invalidate();
            Lay();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (MessageKey != null)   // not while the constructor sets the width
            {
                Lay();
            }
        }

        private void Lay()
        {
            int x = Pad, y = HeadHigh + (KeysHigh - MessageKey.Height) / 2;
            foreach (FlatButton k in new[] { MessageKey, DetailsKey, QrzKey, TuneKey })
            {
                if (k.Visible)
                {
                    k.Location = new Point(x, y);
                    x += k.Width + Theme.S(6);
                }
            }
            CloseKey.Location = new Point(Width - Theme.S(10) - CloseKey.Width, (HeadHigh - CloseKey.Height) / 2);

            // The time row: History at its left, the arrows at its right. While
            // History is lit, how far back under it. The play row: Play, Loop
            // and Propagation at the left, Live at the right, under the arrows.
            int right = Width - Pad;
            y = TimeTop + (TimeHigh - EarlierKey.Height) / 2;
            HistoryKey.Location = new Point(Pad, y);
            EarlierKey.Location = new Point(right - EarlierKey.Width, y);
            LaterKey.Location = new Point(EarlierKey.Left - Theme.S(4) - LaterKey.Width, y);
            HistorySpan.Location = new Point(Pad, TimeTop + TimeHigh + (Theme.S(40) - HistorySpan.Height) / 2);
            y = TimeTop + TimeHigh + SpanHigh + (PlayHigh - Theme.EdgeWidth - PlayKey.Height) / 2;
            PlayKey.Location = new Point(Pad, y);
            LoopTick.Location = new Point(PlayKey.Right + Theme.S(12), y);
            ReachTick.Location = new Point(LoopTick.Right + Theme.S(12), y);
            LiveKey.Location = new Point(right - LiveKey.Width, y);

            // The body: first across all of it; when it is taller than the
            // room, again beside the scroll bar.
            int room = Math.Max(1, Height - BodyTop);
            contentHigh = Body(null, ContentWidth(false), 0);
            bool scrolls = contentHigh > room;
            if (scrolls)
            {
                contentHigh = Body(null, ContentWidth(true), 0);
            }
            bar.SetBounds(Width - SlimScroll.Thickness - Theme.S(2), BodyTop + Theme.S(4), SlimScroll.Thickness, Math.Max(1, room - Theme.S(8)));
            bar.SetRange(contentHigh, room);
            bar.Visible = scrolls;
        }

        private int ContentWidth(bool scrolls)
        {
            return Width - Theme.EdgeWidth - (scrolls ? SlimScroll.Thickness + Theme.S(2) : 0);
        }

        // The wheel moves the panel, never the map under it.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var handled = e as HandledMouseEventArgs;
            if (handled != null)
            {
                handled.Handled = true;
            }
            if (Steps && e.Y >= TimeTop && e.Y < TimeTop + TimeHigh)
            {
                Stepped?.Invoke(e.Delta > 0 ? 1 : -1);   // up: toward now, as the arrow up
                return;
            }
            if (!bar.Visible)
            {
                return;
            }
            wheelLeft += e.Delta * Theme.S(90);
            int move = wheelLeft / 120;
            wheelLeft -= move * 120;
            bar.Value -= move;
            HoverKind(KindAt(e.Location));
        }

        // ------------------------------------------------------------------
        // A packet's kind as a key.

        // The packet whose kind is under the point; -1 for none.
        private int KindAt(Point at)
        {
            if (at.Y < BodyTop || at.Y >= Height)
            {
                return -1;
            }
            var inBody = new Point(at.X, at.Y - BodyTop + bar.Value);
            for (int i = 0; i < kindKeys.Count; i++)
            {
                if (kindKeys[i].Contains(inBody))
                {
                    return i;
                }
            }
            return -1;
        }

        private void HoverKind(int i)
        {
            if (i != kindHover)
            {
                kindHover = i;
                Cursor = (i >= 0) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverKind(KindAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            HoverKind(-1);
        }

        // To the place it was sent from. The packet stays under the mouse,
        // though the lines over the list change with the place.
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = (e.Button == MouseButtons.Left) ? KindAt(e.Location) : -1;
            if (i < 0 || i >= info.Packets.Count)
            {
                return;
            }
            int wasAt = kindKeys[i].Y - bar.Value;
            PlacePicked?.Invoke(info.Packets[i].Place);
            if (i < kindKeys.Count && !kindKeys[i].IsEmpty)
            {
                bar.Value = kindKeys[i].Y - wasAt;
            }
            HoverKind(KindAt(e.Location));
            Invalidate();
        }

        // ------------------------------------------------------------------
        // Drawing.

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            int edge = Theme.EdgeWidth;
            int wide = ContentWidth(bar.Visible);

            // The body first, under the fixed top: what scrolls up goes under it.
            g.SetClip(new Rectangle(0, BodyTop, Width, Math.Max(0, Height - BodyTop)));
            Body(g, wide, BodyTop - bar.Value);
            g.ResetClip();

            PaintHead(g);
            Theme.Fill(g, Theme.Surface, new Rectangle(0, HeadHigh, Width, BodyTop - HeadHigh));
            Theme.Hairline(g, Theme.LineStrong, 0, TimeTop - edge, Width);
            PaintTime(g);
            Theme.Hairline(g, Theme.LineStrong, 0, BodyTop - edge, Width);

            // The edge against the map.
            Theme.Fill(g, Theme.LineStrong, new Rectangle(0, 0, edge, Height));
        }

        // The strip that names it: on the display's green when it was heard
        // straight from it. At its right, DIRECT or DIGI and the signal.
        private void PaintHead(Graphics g)
        {
            int edge = Theme.EdgeWidth;
            bool lit = info.Direct == true;
            Theme.Fill(g, lit ? Theme.Lit : Theme.Legend, new Rectangle(0, 0, Width, HeadHigh));
            Theme.Hairline(g, lit ? Theme.LitEdge : Theme.LineStrong, 0, HeadHigh - edge, Width);
            float chip = Theme.S(30);
            Icons.DrawChip(g, info.Picture, info.Tone, new RectangleF(Pad, (HeadHigh - chip) / 2f, chip, chip));
            int textX = Pad + (int)chip + Theme.S(10);
            int right = CloseKey.Left - Theme.S(10);
            if (info.Direct.HasValue)
            {
                // No reading: heard before the radio sent them (firmware 1.6).
                string reading = info.Dbm.HasValue ? RadioMeter.SignalText(info.Dbm.Value) : "No reading";
                int w = Theme.Measure(reading, Theme.Small).Width;
                Theme.Draw(g, reading, Theme.Small, new Rectangle(right - w, 0, w + Theme.S(2), HeadHigh), lit ? Theme.LitDark : Theme.TextSoft);
                right -= w + Theme.S(8);
                string word = lit ? "Direct" : "Digi";
                int tagWide = Theme.TagWidth(word);
                Theme.Tag(g, word, new Rectangle(right - tagWide, 0, tagWide, HeadHigh), lit ? Tone.Lit : Tone.Grey);
                right -= tagWide + Theme.S(10);
            }
            Theme.Draw(g, info.Call, Theme.Heading, new Rectangle(textX, 0, Math.Max(0, right - textX), HeadHigh), lit ? Theme.LitDark : Theme.Text);
        }

        // The time row: after the History key, when it was heard, at the live
        // edge; back in time, in bold, when it was at the place shown and how
        // long ago that is. Before the arrows, the place shown.
        private void PaintTime(Graphics g)
        {
            int edge = Theme.EdgeWidth;
            var row = new Rectangle(0, TimeTop, Width, TimeHigh - edge);
            int x = edge + Pad;
            int right = (Steps ? LaterKey.Left : Width - Pad) - Theme.S(10);
            if (Steps && info.Count.Length > 0)
            {
                int w = Theme.Measure(info.Count, Theme.SmallBold).Width + Theme.S(2);
                Theme.DrawRight(g, info.Count, Theme.SmallBold, new Rectangle(right - w, row.Y, w, row.Height), info.Past ? Theme.Text : Theme.TextSoft);
                right -= w + Theme.S(10);
            }
            int tagHigh = Theme.LegendHeight + Theme.S(6);
            var line = new Rectangle(x, row.Y + (row.Height - tagHigh) / 2, Math.Max(0, right - x), tagHigh);
            if (Steps)
            {
                x = HistoryKey.Right + Theme.S(10);
            }
            // The whole of when, or in fewer words, as there is room.
            Font font = info.Past ? Theme.SmallBold : Theme.Small;
            string when = info.Ago;
            if (Theme.Measure(when, font).Width > right - x && info.AgoShort.Length > 0)
            {
                when = info.AgoShort;
            }
            Theme.Draw(g, when, font, new Rectangle(x, row.Y, Math.Max(0, right - x), row.Height),
                       info.Past ? Theme.Text : Theme.TextSoft, Theme.OneLine | TextFormatFlags.EndEllipsis);
        }

        // Draws the body from top when g is given; returns how tall it is.
        private int Body(Graphics g, int wide, int top)
        {
            int edge = Theme.EdgeWidth;
            int left = edge + Pad;
            int text = wide - edge - Pad * 2;   // the width of a line of words
            int y = top + Theme.S(12);

            // How far and which way; how it moves (back in time: how it came
            // to the place shown, and how long it stood there).
            if (info.Far.Length > 0)
            {
                y = Pointed(g, info.Far, left, y, text, info.Bearing, Theme.TextSoft, false) + Theme.S(6);
            }
            if (info.Travel.Length > 0)
            {
                y = Pointed(g, info.Travel, left, y, text, info.TravelWay, Theme.Blue, double.IsNaN(info.TravelWay)) + Theme.S(6);
            }
            if (info.Stood.Length > 0)
            {
                y = Pointed(g, info.Stood, left, y, text, double.NaN, Theme.Blue, true) + Theme.S(6);
            }

            // What Tune radio sets, on the display's green.
            if (info.Voice.Length > 0)
            {
                y += Theme.S(2);
                string words = "Talk on " + info.Voice;
                int inside = text - Theme.S(20);
                int high = Theme.MeasureWrapped(words, Theme.SmallBold, inside) + Theme.S(12);
                if (g != null)
                {
                    var plate = new Rectangle(left, y, text, high);
                    Theme.FillRound(g, Theme.Lit, plate, Theme.Corner);
                    Theme.StrokeRound(g, Theme.LitEdge, plate, Theme.Corner, edge);
                    Theme.Draw(g, words, Theme.SmallBold, new Rectangle(left + Theme.S(10), y + Theme.S(6), inside, high - Theme.S(12)), Theme.LitDark, Theme.Wrapped);
                }
                y += high + Theme.S(6);
            }
            y += Theme.S(6);

            // What it said, whole.
            if (info.Said.Length > 0)
            {
                y = Section(g, "Last said", null, y, wide);
                int most = Theme.Body.Height * SaidLines;
                int high = Math.Min(most, Theme.MeasureWrapped(info.Said, Theme.Body, text));
                if (g != null)
                {
                    Theme.Draw(g, info.Said, Theme.Body, new Rectangle(left, y, text, high), Theme.Text,
                               Theme.Wrapped | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);
                }
                y += high + Theme.S(14);
            }

            // Its facts in groups, each under a heading strip and ruled as a
            // ledger is: a legend at the left, the figure beside it, one to a
            // line. The figures stand in one column all the way down, as wide
            // as the longest legend needs.
            int nameWide = Math.Max(Theme.S(104), Theme.LegendWidth("Farthest direct") + Theme.S(18));   // the same for every station
            foreach (FactGroup group in info.Groups)
            {
                foreach (KeyValuePair<string, string> f in group.Rows)
                {
                    nameWide = Math.Max(nameWide, Theme.LegendWidth(f.Key) + Theme.S(18));
                }
            }
            nameWide = Math.Min(nameWide, text / 2);
            int valueWide = Math.Max(Theme.S(40), text - nameWide);
            int factHigh = Theme.S(28);
            int lead = (factHigh - Theme.BodyBold.Height) / 2;
            foreach (FactGroup group in info.Groups)
            {
                if (group.Rows.Count == 0)
                {
                    continue;
                }
                y = Section(g, group.Name, group.Note, y, wide) - Theme.S(10);   // the rows start at the strip
                for (int i = 0; i < group.Rows.Count; i++)
                {
                    KeyValuePair<string, string> f = group.Rows[i];
                    // One line; a figure too long for it (a long channel name) goes on whole.
                    bool fits = Theme.Measure(f.Value, Theme.BodyBold).Width <= valueWide;
                    int high = fits ? factHigh : Theme.MeasureWrapped(f.Value, Theme.BodyBold, valueWide) + lead * 2;
                    if (g != null)
                    {
                        Theme.DrawLegend(g, f.Key, new Rectangle(left, y, nameWide - Theme.S(8), factHigh), Theme.TextMuted);
                        if (fits)
                        {
                            Theme.Draw(g, f.Value, Theme.BodyBold, new Rectangle(left + nameWide, y, valueWide, factHigh), Theme.Text);
                        }
                        else
                        {
                            Theme.Draw(g, f.Value, Theme.BodyBold, new Rectangle(left + nameWide, y + lead, valueWide, high - lead * 2), Theme.Text, Theme.Wrapped);
                        }
                        if (i < group.Rows.Count - 1)
                        {
                            Theme.Hairline(g, Theme.Line, left, y + high - edge, left + text);
                        }
                    }
                    y += high;
                }
            }

            // Its last packets, the newest first.
            if (info.Packets.Count > 0)
            {
                string count = (info.PacketCount > info.Packets.Count)
                    ? "last " + info.Packets.Count + " of " + info.PacketCount.ToString("N0")
                    : info.PacketCount + ((info.PacketCount == 1) ? " packet" : " packets");
                y = Section(g, "Packets", count, y, wide) - Theme.S(8);   // a row has its own air above
                int tagHigh = Theme.LegendHeight + Theme.S(6);
                if (wordsWide != text)
                {
                    wordsHigh.Clear();
                    wordsWide = text;
                }
                kindKeys.Clear();
                Rectangle seen = (g != null) ? Rectangle.Round(g.ClipBounds) : Rectangle.Empty;
                for (int i = 0; i < info.Packets.Count; i++)
                {
                    MapPanelPacket p = info.Packets[i];
                    int high = 0;
                    if (p.Text.Length > 0 && !wordsHigh.TryGetValue(p.Text, out high))
                    {
                        high = Math.Min(Theme.Body.Height * PacketLines, Theme.MeasureWrapped(p.Text, Theme.Body, text));
                        wordsHigh[p.Text] = high;
                    }
                    int rowTop = y;
                    int rowHigh = Theme.S(6) + tagHigh + Theme.S(3) + high + Theme.S(7);
                    y += Theme.S(6);
                    int whenWide = Theme.Measure(p.When, Theme.Small).Width;
                    string via = (p.Via == "direct" || p.Via.Length == 0) ? p.Via : "via " + p.Via;
                    int viaWide = Theme.Measure(via, Theme.Small).Width;
                    int kindX = left + whenWide + Theme.S(10);
                    var kindBox = new Rectangle(kindX, y, Math.Max(0, left + text - kindX - viaWide - Theme.S(8)), tagHigh);
                    int kindWide = (p.Kind.Length > 0) ? Math.Min(kindBox.Width, Theme.TagWidth(p.Kind)) : 0;
                    bool key = p.Place >= 0 && kindWide > 0;
                    kindKeys.Add(key ? new Rectangle(kindX, y - top, kindWide, tagHigh) : Rectangle.Empty);
                    if (g != null && rowTop < seen.Bottom && rowTop + rowHigh > seen.Top)
                    {
                        // Sent from the place shown, back in time: as the
                        // picked row of a list is.
                        if (info.Past && info.Back > 0 && p.Place == info.Back)
                        {
                            Theme.Fill(g, Theme.Selected, new Rectangle(edge, rowTop, wide - edge, rowHigh - edge));
                        }
                        Theme.Draw(g, p.When, Theme.Small, new Rectangle(left, y, whenWide + Theme.S(2), tagHigh), Theme.TextSoft);
                        int lineX = kindX;
                        if (p.Kind.Length > 0)
                        {
                            Tone tone = StationLook.KindTone(p.Kind);
                            if (key && i == kindHover)
                            {
                                Color ink = Theme.InkOf(tone);
                                lineX += Theme.Tag(g, p.Kind, kindBox, Theme.Mix(Theme.Soft(tone), ink, 0.18f), ink) + Theme.S(8);
                            }
                            else
                            {
                                lineX += Theme.Tag(g, p.Kind, kindBox, tone) + Theme.S(8);
                            }
                        }
                        Theme.DrawRight(g, via, Theme.Small, new Rectangle(lineX, y, Math.Max(0, left + text - lineX), tagHigh), Theme.TextSoft);
                        if (high > 0)
                        {
                            Theme.Draw(g, p.Text, Theme.Body, new Rectangle(left, y + tagHigh + Theme.S(3), text, high), Theme.Text,
                                       Theme.Wrapped | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);
                        }
                        Theme.Hairline(g, Theme.Line, left, rowTop + rowHigh - edge, left + text);
                    }
                    y = rowTop + rowHigh;
                }
                y += Theme.S(6);
            }
            return y - top + Theme.S(6);
        }

        // A line of words after a small arrow (or a ring, standing): wrapped
        // whole. Returns the y under it.
        private int Pointed(Graphics g, string words, int left, int y, int text, double way, Color arrowColour, bool ring)
        {
            int arrow = Theme.S(16), gap = Theme.S(8);
            int wordsWide = text - arrow - gap;
            int high = Math.Max(Theme.Body.Height, Theme.MeasureWrapped(words, Theme.Body, wordsWide));
            if (g != null)
            {
                var box = new RectangleF(left, y + (Theme.Body.Height - arrow) / 2f, arrow, arrow);
                if (ring)
                {
                    Theme.Smooth(g);
                    using (var pen = new Pen(Theme.TextSoft, Theme.S(2f)))
                    {
                        g.DrawEllipse(pen, RectangleF.Inflate(box, -Theme.S(3f), -Theme.S(3f)));
                    }
                }
                else if (!double.IsNaN(way))
                {
                    Icons.DrawBearing(g, way, box, arrowColour);
                }
                Theme.Draw(g, words, Theme.Body, new Rectangle(left + arrow + gap, y, wordsWide, high), Theme.Text, Theme.Wrapped);
            }
            return y + high;
        }

        // A heading strip across the panel, as over a list: a small square,
        // the name in capitals, a count at the right. Returns the y under it.
        private int Section(Graphics g, string name, string count, int y, int wide)
        {
            int high = Theme.S(30), edge = Theme.EdgeWidth;
            if (g != null)
            {
                var strip = new Rectangle(edge, y, wide - edge, high);
                Theme.Fill(g, Theme.Legend, strip);
                Theme.Hairline(g, Theme.LineStrong, edge, y, wide);
                Theme.Hairline(g, Theme.LineStrong, edge, y + high - edge, wide);
                int mark = Theme.S(7), left = edge + Pad;
                Theme.Fill(g, Theme.MainKeyBottom, new Rectangle(left, y + (high - mark) / 2, mark, mark));
                left += mark + Theme.S(9);
                int right = wide - Pad;
                if (!string.IsNullOrEmpty(count))
                {
                    int w = Theme.Measure(count, Theme.Small).Width + Theme.S(2);
                    Theme.DrawRight(g, count, Theme.Small, new Rectangle(right - w, y, w, high), Theme.TextSoft);
                    right -= w + Theme.S(10);
                }
                Theme.DrawLegend(g, name, new Rectangle(left, y, Math.Max(0, right - left), high), Theme.TextSoft);
            }
            return y + high + Theme.S(10);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (EscapePressed != null)
                {
                    EscapePressed();
                }
                else
                {
                    CloseKey.PerformClick();
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                slide.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
