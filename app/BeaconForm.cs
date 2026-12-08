// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Send Beacon (the APRS page): this station's place sent now, and again at
// the interval chosen if one is, with the picture it shows as on maps and a
// comment. While it goes again by itself, Stop beaconing ends that. What is sent and from where is
// set out first; when it cannot go (no radio, not on an APRS frequency, no
// place known...) the reason shows and Send waits. Looked at again twice a
// second while open: the radio may be moved meanwhile.

using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // What the window shows, as the main window knows it now.
    internal sealed class BeaconFacts
    {
        public string Station = "";   // "KD7YCX-9"; "" before the radio has said
        public string Place = "";     // "33.0512 N, 112.0412 W"; "" when not known
        public string Source = "";    // where the place comes from, in words
        public string Blocker;        // why it cannot go now; null when it can
    }

    internal sealed class BeaconForm : Form
    {
        private readonly float scale;
        private readonly Func<BeaconFacts> facts;
        private readonly Func<int, string, int, string> send;
        private readonly Card card;
        private readonly TextLabel sentAs, station, source, shownAs, howOften, commentLegend, count;
        private readonly ChoiceButton symbol, every;
        private readonly InputBox comment;
        private readonly Notice notice;
        private readonly FlatButton sendKey, cancel, stopKey;
        private readonly Timer poll;
        private string sendProblem;   // what the last Send was told, when it could not hand the beacon over
        private bool noticeShown;     // (a control's Visible reads false until the window is on the screen)

        // send(symbol, comment, minutes): hands the beacon to the radio and
        // goes on every so many minutes (0 for once); null when it did, or why
        // not. repeating: beacons go by themselves now, and stop ends them.
        public BeaconForm(float scale, int symbolIndex, string lastComment, int everyMinutes, bool repeating,
                          Func<BeaconFacts> facts, Func<int, string, int, string> send, Action stop)
        {
            this.scale = scale;
            this.facts = facts;
            this.send = send;
            Theme.Start(scale);
            Text = "Send Beacon - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(520), S(400));

            card = new Card();
            sentAs = Words.Legend("Sent as");
            station = Words.Line("", Theme.BodyBold, Theme.Text);
            source = Words.Line("", Theme.Small, Theme.TextSoft);
            shownAs = Words.Legend("Shown on maps as");
            symbol = new ChoiceButton { AccessibleName = "Shown on maps as" };
            var names = new string[Beacon.Symbols.Length];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = Beacon.Symbols[i].Name;
            }
            symbol.SetChoices(names, symbolIndex);
            howOften = Words.Legend("How often");
            every = new ChoiceButton { AccessibleName = "How often" };
            var often = new string[Beacon.IntervalMinutes.Length];
            for (int i = 0; i < often.Length; i++)
            {
                often[i] = Beacon.IntervalText(Beacon.IntervalMinutes[i]);
            }
            every.SetChoices(often, Beacon.IntervalIndex(everyMinutes));
            commentLegend = Words.Legend("Comment (optional)");
            count = Words.Legend("");
            count.AlignRight = true;
            comment = new InputBox { Cue = "A few words sent with your place" };
            comment.Box.MaxLength = Beacon.MaxComment;
            comment.Box.AccessibleName = "Comment";
            comment.Text = Beacon.CleanComment(lastComment);
            comment.Box.TextChanged += (s, e) => ShowCount();
            comment.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    TrySend();
                }
            };
            notice = new Notice { Tone = Tone.Amber, Visible = false };

            card.Controls.Add(sentAs);
            card.Controls.Add(station);
            card.Controls.Add(source);
            card.Controls.Add(shownAs);
            card.Controls.Add(symbol);
            card.Controls.Add(howOften);
            card.Controls.Add(every);
            card.Controls.Add(commentLegend);
            card.Controls.Add(count);
            card.Controls.Add(comment);
            card.Controls.Add(notice);

            cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            cancel.FitWidth();
            sendKey = new FlatButton { Text = "Send", Kind = ButtonKind.Primary, Icon = Glyph.Send };
            sendKey.Width = Math.Max(sendKey.WidthFor(), S(110));
            sendKey.Click += (s, e) => TrySend();
            CancelButton = cancel;
            stopKey = new FlatButton { Text = "Stop beaconing", Icon = Glyph.Close, Visible = repeating };
            stopKey.FitWidth();
            stopKey.Click += (s, e) =>
            {
                stop();
                DialogResult = DialogResult.OK;
                Close();
            };

            Controls.Add(card);
            Controls.Add(cancel);
            Controls.Add(sendKey);
            Controls.Add(stopKey);
            comment.TabIndex = 0;
            symbol.TabIndex = 1;
            every.TabIndex = 2;
            sendKey.TabIndex = 3;
            cancel.TabIndex = 4;
            stopKey.TabIndex = 5;

            poll = new Timer { Interval = 500 };
            poll.Tick += (s, e) => Look();
            poll.Start();
            ShowCount();
            Look();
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
            comment.Box.Focus();
            comment.Box.SelectAll();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            poll.Stop();
            poll.Dispose();
            base.OnFormClosed(e);
        }

        private void ShowCount()
        {
            int n = Beacon.CleanComment(comment.Text).Length;
            count.Text = n.ToString(CultureInfo.InvariantCulture) + " / " + Beacon.MaxComment.ToString(CultureInfo.InvariantCulture);
            count.ForeColor = (n >= Beacon.MaxComment) ? Theme.AmberInk : Theme.TextSoft;
        }

        // What is known now, set out; Send only when it can go.
        private void Look()
        {
            BeaconFacts f = facts();
            string who = (f.Station.Length > 0) ? f.Station : "Your callsign";
            string where = (f.Place.Length > 0) ? f.Place : "a place not known yet";
            station.Text = who + "  at  " + where;
            source.Text = f.Source;
            string problem = f.Blocker ?? sendProblem;
            sendKey.Enabled = f.Blocker == null;
            if (problem == null)
            {
                if (noticeShown)
                {
                    noticeShown = false;
                    notice.Visible = false;
                    Arrange();
                }
            }
            else if (!noticeShown || notice.Text != problem)
            {
                noticeShown = true;
                notice.Visible = true;
                notice.Say(problem, Tone.Amber);
                Arrange();
            }
            if (!IsHandleCreated)
            {
                Arrange();
            }
        }

        private void TrySend()
        {
            BeaconFacts f = facts();
            if (f.Blocker != null)
            {
                Look();
                return;
            }
            string problem = send(symbol.SelectedIndex, comment.Text, Beacon.IntervalMinutes[Math.Max(0, every.SelectedIndex)]);
            if (problem == null)
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            sendProblem = problem;
            Look();
        }

        // Top to bottom in the panel; the keys under it; the window as tall as that.
        private void Arrange()
        {
            int outer = S(16);
            int pad = S(20);
            int cardWidth = ClientSize.Width - outer * 2;
            int width = cardWidth - pad * 2;
            card.SetBounds(outer, outer, cardWidth, 10);

            int y = S(16);
            sentAs.SetBounds(pad, y, width, sentAs.Height);
            y += sentAs.Height + S(2);
            station.SetBounds(pad, y, width, station.Height);
            y += station.Height;
            source.SetBounds(pad, y, width, source.Height);
            y += source.Height + S(16);

            // The picture and how often, side by side.
            int half = (width - S(20)) / 2;
            int right = pad + width - half;
            shownAs.SetBounds(pad, y, half, shownAs.Height);
            howOften.SetBounds(right, y, half, howOften.Height);
            y += shownAs.Height + S(4);
            symbol.SetBounds(pad, y, half, symbol.Height);
            every.SetBounds(right, y, half, every.Height);
            y += symbol.Height + S(16);

            int countWidth = S(80);
            commentLegend.SetBounds(pad, y, width - countWidth, commentLegend.Height);
            count.SetBounds(pad + width - countWidth, y, countWidth, count.Height);
            y += commentLegend.Height + S(4);
            comment.SetBounds(pad, y, width, comment.Height);
            y += comment.Height + S(18);

            if (noticeShown)
            {
                notice.SetBounds(pad, y, width, notice.Height);
                notice.Fit();
                y += notice.Height + S(18);
            }
            card.Height = y;

            int keysTop = card.Bottom + S(14);
            sendKey.Location = new Point(ClientSize.Width - outer - sendKey.Width, keysTop);
            cancel.Location = new Point(sendKey.Left - S(10) - cancel.Width, keysTop);
            stopKey.Location = new Point(outer, keysTop);
            int height = keysTop + sendKey.Height + outer;
            if (ClientSize.Height != height)
            {
                ClientSize = new Size(ClientSize.Width, height);
            }
        }
    }
}
