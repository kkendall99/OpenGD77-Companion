// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Filters (the Maps page's tool bar): which stations stay on the map, all in
// one window. How each was heard: direct (straight from the station, with
// its signal: any, S9 and up, below -100 dBm) and through a digipeater; how
// long ago; how far from this station; whether it names a voice frequency;
// the kinds of packet it sent and what kind of station it is (from its APRS
// symbol, the picture the map shows). Beside each choice: how many stations
// it would show with the rest as they are. The map behind follows each
// change as it is made; Done keeps them, Cancel (or Escape, or closing the
// window) puts back what there was. Clear all shows every station.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class MapFilterForm : Form
    {
        private readonly float scale;
        private readonly MapFilter start;
        private readonly MapFilter filter;
        private readonly Func<MapFilter, int> count;    // how many stations a filter leaves on the map
        private readonly Func<int> total;               // how many there are with a place
        private readonly bool metric;
        private readonly List<string> kinds;
        private bool quiet;                             // the window is setting its own controls

        private readonly Card card;
        private readonly TextLabel howLegend, ageLegend, withinLegend, voiceLegend, kindLegend, lookLegend;
        private readonly TickLabel direct, digi, voice;
        private readonly TextLabel directCount, digiCount, voiceCount, signalLabel;
        private readonly Segmented signal;
        private readonly ChoiceButton age, within;
        private readonly FlatButton kindAll, kindNone, lookAll, lookNone;
        private readonly List<TickLabel> kindTicks = new List<TickLabel>();
        private readonly List<TextLabel> kindCounts = new List<TextLabel>();
        private readonly List<TickLabel> lookTicks = new List<TickLabel>();
        private readonly List<TextLabel> lookCounts = new List<TextLabel>();
        private readonly TextLabel shown;
        private readonly FlatButton clear, cancel, done;

        // The filters as they are now: the map follows them.
        public event Action<MapFilter> Changed;

        public MapFilterForm(MapFilter now, IList<string> kindsHeard, bool metric, bool located,
                             Func<MapFilter, int> count, Func<int> total, float scale)
        {
            this.scale = scale;
            this.metric = metric;
            this.count = count;
            this.total = total;
            start = now.Copy();
            filter = now.Copy();
            kinds = new List<string>(kindsHeard);
            Theme.Start(scale);
            Text = "Map filters - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;   // placed by the main window, under the Filters key
            ClientSize = new Size(S(740), S(480));
            var tips = new ToolTip();

            card = new Card();

            howLegend = Words.Legend("How it was heard");
            direct = Tick("Direct, no digipeater", filter.Direct);
            directCount = CountLabel();
            tips.SetToolTip(direct, "Stations your radio heard straight from them, with no digipeater between.\n" +
                                    "Their callsigns have signal bars on the map.\n" +
                                    "A station counts as direct when any of its packets in the Heard time came direct.");
            signalLabel = Words.Line("Signal", Theme.SmallBold, Theme.Text);
            signalLabel.Width = Theme.Measure(signalLabel.Text, Theme.SmallBold).Width + S(4);
            signal = new Segmented { Compact = true, AccessibleName = "The direct stations' signal" };
            signal.SetChoices(MapFilter.SignalText, filter.Signal);
            tips.SetToolTip(signal, "The direct stations, by their strongest packet:\n" +
                                    "S9 and up: -93 dBm or stronger. Below -100 dBm: weak, about S7 or less.");
            digi = Tick("Through a digipeater", filter.Digi);
            digiCount = CountLabel();
            tips.SetToolTip(digi, "Stations heard only through a digipeater (or an igate) in the Heard time.");

            ageLegend = Words.Legend("Heard");
            age = new ChoiceButton { Compact = true, AccessibleName = "Show the stations heard in" };
            int ageAt = Array.IndexOf(MapFilter.AgeMinutes, filter.Minutes);
            age.SetChoices(MapFilter.AgeText, (ageAt >= 0) ? ageAt : 0);
            age.NoteAt = i => Note(f => f.Minutes = MapFilter.AgeMinutes[Math.Max(0, Math.Min(MapFilter.AgeMinutes.Length - 1, i))]);
            tips.SetToolTip(age, "Show only the stations heard in this time; a station drops off as it gets older.\n" +
                                 "With packet types unticked: the stations that sent a ticked type in this time.");

            withinLegend = Words.Legend("Distance from you");
            within = new ChoiceButton { Compact = true, AccessibleName = "Show the stations within" };
            if (located)
            {
                string[] names = Array.ConvertAll(MapFilter.Distances, d => MapFilter.DistanceName(d, metric));
                int at = Array.IndexOf(MapFilter.Distances, filter.Within);
                within.SetChoices(names, (at >= 0) ? at : 0);
                within.NoteAt = i => Note(f => f.Within = MapFilter.Distances[Math.Max(0, Math.Min(MapFilter.Distances.Length - 1, i))]);
                tips.SetToolTip(within, "Show only the stations this close to you, as the crow flies.");
            }
            else
            {
                within.SetChoices(new[] { "Needs your location" }, 0);
                within.Enabled = false;
                tips.SetToolTip(withinLegend, "Type where this station is on the Settings page, or let the radio send its GPS position.");
            }

            voiceLegend = Words.Legend("Voice frequency");
            voice = Tick("Only stations with one", filter.VoiceOnly);
            voiceCount = CountLabel();
            tips.SetToolTip(voice, "Only the stations that name a voice frequency in their packets: repeaters,\n" +
                                   "and stations that say where they listen. Their cards have Tune radio.");

            kindLegend = Words.Legend("Packet type");
            kindAll = Quiet("All", "Tick every packet type");
            kindNone = Quiet("None", "Untick every packet type");
            foreach (string k in kinds)
            {
                kindTicks.Add(Tick(k, !filter.HideKinds.Contains(k)));
                kindCounts.Add(CountLabel());
            }
            lookLegend = Words.Legend("What the station is");
            lookAll = Quiet("All", "Tick every kind of station");
            lookNone = Quiet("None", "Untick every kind of station");
            for (int i = 0; i < MapFilter.Looks.Length; i++)
            {
                TickLabel t = Tick(MapFilter.LookText[i], !filter.HideLooks.Contains(MapFilter.Looks[i]));
                t.Icon = StationLook.LookPicture(MapFilter.Looks[i]);
                t.FitWidth();
                lookTicks.Add(t);
                lookCounts.Add(CountLabel());
            }
            tips.SetToolTip(lookLegend, "What each station is, from the symbol it sends: the picture it has on the map.");

            card.Controls.AddRange(new Control[]
            {
                howLegend, direct, directCount, signalLabel, signal, digi, digiCount,
                ageLegend, age, withinLegend, within, voiceLegend, voice, voiceCount,
                kindLegend, kindAll, kindNone, lookLegend, lookAll, lookNone,
            });
            card.Controls.AddRange(kindTicks.ToArray());
            card.Controls.AddRange(kindCounts.ToArray());
            card.Controls.AddRange(lookTicks.ToArray());
            card.Controls.AddRange(lookCounts.ToArray());

            clear = new FlatButton { Text = "Clear all", Icon = Glyph.Refresh, Compact = true, Height = S(30) };
            clear.FitWidth();
            tips.SetToolTip(clear, "Show every station: every box ticked, any time, any distance, any signal");
            shown = Words.Line("", Theme.Small, Theme.TextSoft);
            cancel = new FlatButton { Text = "Cancel", Compact = true, Height = S(30), DialogResult = DialogResult.Cancel };
            cancel.Width = Math.Max(cancel.WidthFor(), S(90));
            done = new FlatButton { Text = "Done", Kind = ButtonKind.Primary, Icon = Glyph.Check, Compact = true, Height = S(30), DialogResult = DialogResult.OK };
            done.Width = Math.Max(done.WidthFor(), S(100));
            AcceptButton = done;
            CancelButton = cancel;
            Controls.Add(card);
            Controls.Add(clear);
            Controls.Add(shown);
            Controls.Add(cancel);
            Controls.Add(done);

            var order = new List<Control> { direct, signal, digi, age, within, voice, kindAll, kindNone };
            order.AddRange(kindTicks);
            order.Add(lookAll);
            order.Add(lookNone);
            order.AddRange(lookTicks);
            order.AddRange(new Control[] { clear, cancel, done });
            for (int i = 0; i < order.Count; i++)
            {
                order[i].TabIndex = i;
            }

            direct.CheckedChanged += (s, e) => Set(f => f.Direct = direct.Checked);
            digi.CheckedChanged += (s, e) => Set(f => f.Digi = digi.Checked);
            voice.CheckedChanged += (s, e) => Set(f => f.VoiceOnly = voice.Checked);
            signal.SelectedIndexChanged += (s, e) => Set(f => f.Signal = Math.Max(0, signal.SelectedIndex));
            age.SelectedIndexChanged += (s, e) => Set(f => f.Minutes = MapFilter.AgeMinutes[Math.Max(0, age.SelectedIndex)]);
            within.SelectedIndexChanged += (s, e) => Set(f => f.Within = located ? MapFilter.Distances[Math.Max(0, within.SelectedIndex)] : 0);
            for (int i = 0; i < kindTicks.Count; i++)
            {
                string k = kinds[i];
                TickLabel t = kindTicks[i];
                t.CheckedChanged += (s, e) => Set(f => Show(f.HideKinds, k, t.Checked));
            }
            for (int i = 0; i < lookTicks.Count; i++)
            {
                string l = MapFilter.Looks[i];
                TickLabel t = lookTicks[i];
                t.CheckedChanged += (s, e) => Set(f => Show(f.HideLooks, l, t.Checked));
            }
            kindAll.Click += (s, e) => Set(f => f.HideKinds.Clear());
            kindNone.Click += (s, e) => Set(f => f.HideKinds.UnionWith(kinds));
            lookAll.Click += (s, e) => Set(f => f.HideLooks.Clear());
            lookNone.Click += (s, e) => Set(f => f.HideLooks.UnionWith(MapFilter.Looks));
            clear.Click += (s, e) => Set(f =>
            {
                f.Minutes = 0;
                f.Direct = f.Digi = true;
                f.Signal = 0;
                f.Within = 0;
                f.VoiceOnly = false;
                f.HideKinds.Clear();
                f.HideLooks.Clear();
            });
            FormClosed += (s, e) =>
            {
                if (DialogResult != DialogResult.OK)
                {
                    Changed?.Invoke(start.Copy());   // back as it was
                }
            };

            Place();
            Recount();
        }

        // The filters as they are in the window.
        public MapFilter Filter { get { return filter.Copy(); } }

        private int S(int v) { return (int)Math.Round(v * scale); }

        private static TickLabel Tick(string text, bool on)
        {
            var t = new TickLabel { Text = text, Checked = on };
            t.FitWidth();
            return t;
        }

        private TextLabel CountLabel()
        {
            TextLabel c = Words.Line("", Theme.Small, Theme.TextSoft);
            c.AlignRight = true;
            c.Width = S(30);
            return c;
        }

        private static FlatButton Quiet(string text, string name)
        {
            var b = new FlatButton { Text = text, Kind = ButtonKind.Quiet, Compact = true, Height = Theme.S(24), AccessibleName = name };
            b.FitWidth();
            return b;
        }

        private static void Show(HashSet<string> hidden, string name, bool on)
        {
            if (on)
            {
                hidden.Remove(name);
            }
            else
            {
                hidden.Add(name);
            }
        }

        // A change made in the window: to the filters, to the map, to the counts.
        private void Set(Action<MapFilter> change)
        {
            if (quiet)
            {
                return;
            }
            change(filter);
            ShowFilter();
            Recount();
            Changed?.Invoke(filter.Copy());
        }

        // The controls as the filters say (after All, None, Clear all).
        private void ShowFilter()
        {
            quiet = true;
            try
            {
                direct.Checked = filter.Direct;
                digi.Checked = filter.Digi;
                voice.Checked = filter.VoiceOnly;
                signal.SelectedIndex = filter.Signal;
                signal.Enabled = filter.Direct;
                int at = Array.IndexOf(MapFilter.AgeMinutes, filter.Minutes);
                age.Choose((at >= 0) ? at : 0);
                if (within.Enabled)
                {
                    at = Array.IndexOf(MapFilter.Distances, filter.Within);
                    within.Choose((at >= 0) ? at : 0);
                }
                for (int i = 0; i < kindTicks.Count; i++)
                {
                    kindTicks[i].Checked = !filter.HideKinds.Contains(kinds[i]);
                }
                for (int i = 0; i < lookTicks.Count; i++)
                {
                    lookTicks[i].Checked = !filter.HideLooks.Contains(MapFilter.Looks[i]);
                }
            }
            finally
            {
                quiet = false;
            }
        }

        // How many stations the filters would leave with this one change.
        private string Note(Action<MapFilter> change)
        {
            MapFilter f = filter.Copy();
            change(f);
            return count(f).ToString("N0", CultureInfo.CurrentCulture);
        }

        private void ShowCount(TextLabel label, Action<MapFilter> change)
        {
            MapFilter f = filter.Copy();
            change(f);
            int n = count(f);
            label.Text = n.ToString("N0", CultureInfo.CurrentCulture);
            label.ForeColor = (n > 0) ? Theme.TextSoft : Theme.Disabled;
        }

        // The numbers beside the choices, and how many are shown: again as
        // stations come in, and after each change.
        public void Recount()
        {
            signal.Enabled = filter.Direct;
            ShowCount(directCount, f => { f.Direct = true; f.Digi = false; });
            ShowCount(digiCount, f => { f.Direct = false; f.Digi = true; });
            ShowCount(voiceCount, f => f.VoiceOnly = true);
            for (int i = 0; i < kinds.Count; i++)
            {
                string k = kinds[i];
                ShowCount(kindCounts[i], f => { f.HideKinds.UnionWith(kinds); f.HideKinds.Remove(k); });
            }
            for (int i = 0; i < MapFilter.Looks.Length; i++)
            {
                string l = MapFilter.Looks[i];
                ShowCount(lookCounts[i], f => { f.HideLooks.UnionWith(MapFilter.Looks); f.HideLooks.Remove(l); });
            }
            int n = count(filter), all = total();
            shown.Text = (n == all) ? "All " + all.ToString("N0", CultureInfo.CurrentCulture) + " stations shown"
                                    : n.ToString("N0", CultureInfo.CurrentCulture) + " of " + all.ToString("N0", CultureInfo.CurrentCulture) + " stations shown";
            shown.ForeColor = (n == 0) ? Theme.AmberInk : Theme.TextSoft;
        }

        private void Place()
        {
            int outer = S(12), pad = S(16), gap = S(16);
            int cardWidth = ClientSize.Width - outer * 2;
            int width = cardWidth - pad * 2;
            int col = (width - gap * 2) / 3;
            int row = S(28);
            card.SetBounds(outer, outer, cardWidth, 10);
            int y = S(12);

            // How it was heard: Direct and its signal on one line, then Through a digipeater.
            howLegend.SetBounds(pad, y, width, howLegend.Height);
            y += howLegend.Height + S(2);
            Cell(direct, directCount, pad, y, col);
            signalLabel.SetBounds(pad + col + gap, y, signalLabel.Width, row);
            signal.Location = new Point(signalLabel.Right + S(6), y);
            y += row + S(2);
            Cell(digi, digiCount, pad, y, col);
            y += row + S(14);

            // Heard, Distance from you, Voice frequency: three columns.
            ageLegend.SetBounds(pad, y, col, ageLegend.Height);
            withinLegend.SetBounds(pad + col + gap, y, col, withinLegend.Height);
            voiceLegend.SetBounds(pad + (col + gap) * 2, y, col, voiceLegend.Height);
            y += ageLegend.Height + S(2);
            age.SetBounds(pad, y, col, row);
            within.SetBounds(pad + col + gap, y, col, row);
            Cell(voice, voiceCount, pad + (col + gap) * 2, y, col);
            y += row + S(14);

            y = Grid(kindLegend, kindAll, kindNone, kindTicks, kindCounts, pad, y, width, col, gap);
            y += S(14);
            y = Grid(lookLegend, lookAll, lookNone, lookTicks, lookCounts, pad, y, width, col, gap);
            card.Height = y + S(12);

            int keysTop = card.Bottom + S(12);
            done.Location = new Point(ClientSize.Width - outer - done.Width, keysTop);
            cancel.Location = new Point(done.Left - S(8) - cancel.Width, keysTop);
            clear.Location = new Point(outer, keysTop);
            shown.SetBounds(clear.Right + S(12), keysTop, Math.Max(0, cancel.Left - S(12) - clear.Right - S(12)), done.Height);
            ClientSize = new Size(ClientSize.Width, keysTop + done.Height + outer);
        }

        // A tick box with its count at the right of its cell.
        private void Cell(TickLabel tick, TextLabel number, int x, int y, int width)
        {
            int countWidth = S(30);
            tick.SetBounds(x, y, Math.Min(tick.Width, width - countWidth - S(4)), S(28));
            number.SetBounds(x + width - countWidth, y, countWidth, S(28));
        }

        // A legend with All and None at its right, over tick boxes in three columns.
        private int Grid(TextLabel legend, FlatButton all, FlatButton none, List<TickLabel> ticks, List<TextLabel> counts,
                         int x, int y, int width, int col, int gap)
        {
            int keyHigh = all.Height;
            int high = Math.Max(legend.Height, keyHigh);
            none.Location = new Point(x + width - none.Width, y + (high - keyHigh) / 2);
            all.Location = new Point(none.Left - S(4) - all.Width, none.Top);
            legend.SetBounds(x, y + (high - legend.Height) / 2, all.Left - x - S(8), legend.Height);
            y += high + S(2);
            for (int i = 0; i < ticks.Count; i++)
            {
                Cell(ticks[i], counts[i], x + (i % 3) * (col + gap), y + (i / 3) * S(30), col);
            }
            int rows = (ticks.Count + 2) / 3;
            return y + rows * S(30) - S(2);
        }
    }
}
