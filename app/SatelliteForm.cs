// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// My satellites (docs/satellites.md 4.8): the satellites the Companion knows,
// each with a tick for whether its passes are shown. Here they are added
// (from the orbit data, by name or number), changed (the pencil: name,
// mode, frequencies, tones, the APRS path, a note), removed, and the
// built-in list put back; and orbit data is read from a file, for a PC
// without the internet. Changes are made to the list as they are done; the
// page keeps the list when the window closes. A double click on a pass of
// the Satellites page opens it on that satellite's change.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class SatelliteForm : Form
    {
        private enum Column { Show, Tell, Go, Name, Number, Use, Orbit, Edit, Remove }

        private readonly float scale;
        private readonly SatelliteList list;
        private readonly OrbitStore orbits;
        private readonly Observer here;
        private readonly DateTime now;
        private readonly ToolTip tips = new ToolTip();

        private readonly DataList view;
        private readonly FlatButton addKey, fileKey, backKey, doneKey;
        private readonly TextLabel said;

        // At the right: adding, or changing one.
        private readonly Card side;
        private readonly LegendStrip sideTitle;
        private readonly Panel addPanel, editPanel;
        private readonly InputBox search;
        private readonly DataList found;
        private List<OrbitElements> foundRows = new List<OrbitElements>();
        private readonly FlatButton addThis;
        private readonly Dictionary<string, InputBox> boxes = new Dictionary<string, InputBox>();
        private readonly Segmented modeChoice;   // FMW, FMN
        private readonly List<EditRow> editRows = new List<EditRow>();
        private readonly FlatButton saveKey, cancelKey;
        private SatelliteEntry editing;
        private SatelliteEntry openOn;   // shown changing when the window opens

        public bool Changed { get; private set; }

        // Orbit data read from a file, for the page to merge: how many were new or newer.
        public event Func<List<OrbitElements>, int> ReadFile;

        public SatelliteForm(SatelliteList list, OrbitStore orbits, Observer here, DateTime nowUtc, float scale, SatelliteEntry change = null)
        {
            openOn = change;
            this.scale = scale;
            this.list = list;
            this.orbits = orbits;
            this.here = here;
            now = nowUtc;
            Theme.Start(scale);
            Text = "My satellites - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(1120), screen.Width - S(40)), Math.Min(S(640), screen.Height - S(60)));
            Padding = new Padding(S(10));

            // The bar over the list.
            var bar = new Panel { Dock = DockStyle.Top, Height = S(40) + Theme.EdgeWidth, BackColor = Theme.Legend };
            addKey = Key("Add a satellite", Glyph.Plus, "Find a satellite in the orbit data, by name or number, and add it");
            addKey.Click += (s, e) => ShowAdd();
            fileKey = Key("Read orbit data from a file", Glyph.Folder, "For a PC without the internet: CelesTrak's CSV, or the two- or three-line text\n" +
                                                                         "AMSAT and others publish. Newer elements replace older ones.");
            fileKey.Click += (s, e) => ReadFromFile();
            backKey = Key("Put back the built-in list", Glyph.Refresh, "The satellites the program came with, as they came.\nSatellites you added are kept.");
            backKey.Click += (s, e) => PutBack();
            bar.Controls.Add(addKey);
            bar.Controls.Add(fileKey);
            bar.Controls.Add(backKey);
            bar.Resize += (s, e) =>
            {
                int y = (S(40) - S(28)) / 2, pad = S(10);
                addKey.Location = new Point(pad, y);
                fileKey.Location = new Point(addKey.Right + S(6), y);
                backKey.Location = new Point(bar.Width - pad - backKey.Width, y);
            };
            bar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, bar.Height - Theme.EdgeWidth, bar.Width);

            view = new DataList { Dock = DockStyle.Fill, AccessibleName = "My satellites", RowHeight = S(34), EmptyGlyph = Glyph.Satellite, EmptyText = "No satellites." };
            ListColumn tick = view.Add("", S(40));
            tick.Keep = tick.Tick = true;
            tick.Tip = "Ticked: its passes are shown on the Satellites page";
            tick.HeadTip = "Show the passes of every satellite";
            view.HeadingTick = () => list.Items.All(i => i.Show) ? CheckState.Checked : (list.Items.Any(i => i.Show) ? CheckState.Indeterminate : CheckState.Unchecked);
            ListColumn tell = view.Add("Tell me", S(78));
            tell.Keep = tell.Tick = tell.PlainHead = true;
            tell.Tip = "Ticked: a sound and a line under the band a minute before it rises";
            tell.HeadTip = "Be told a minute before a satellite rises:\na sound, a line under the band, and the taskbar's flash.\nOnly for passes the Satellites page lists.";
            ListColumn go = view.Add("Go to it", S(78));
            go.Keep = go.Tick = go.PlainHead = true;
            go.Tip = "Ticked: the radio is put on it by itself a minute before it rises";
            go.HeadTip = "Put the radio on the satellite by itself a minute before it rises,\nand back where it was when it has set.\nNot while the radio transmits or is on another satellite.";
            view.Add("Satellite", S(120)).Keep = true;
            view.Add("Number", S(76), right: true);
            view.Add("Use", S(90));
            view.Add("Orbit data", S(170), fill: true);
            ListColumn edit = view.Add("Change", S(70));
            edit.Keep = edit.Button = true;
            edit.Tip = "Change its name, frequencies, tones and note";
            ListColumn remove = view.Add("Remove", S(70));
            remove.Keep = remove.Button = true;
            remove.Tip = "Take it out of the list";
            view.CellAt = MineCell;
            view.TipAt = row => (row >= 0 && row < list.Items.Count && list.Items[row].Note.Length > 0) ? list.Items[row].Note : null;
            view.CellClicked += (row, column) =>
            {
                if (row < 0 || row >= list.Items.Count)
                {
                    return;
                }
                SatelliteEntry s = list.Items[row];
                switch ((Column)column)
                {
                    case Column.Show:
                        s.Show = !s.Show;
                        Changed = true;
                        view.Invalidate();
                        break;
                    case Column.Tell:
                        s.Alarm = !s.Alarm;
                        s.Go = s.Go && s.Alarm;   // it cannot go to one it is not told of
                        Changed = true;
                        view.Invalidate();
                        break;
                    case Column.Go:
                        s.Go = !s.Go;
                        s.Alarm = s.Alarm || s.Go;
                        Changed = true;
                        view.Invalidate();
                        break;
                    case Column.Edit:
                        ShowEdit(s);
                        break;
                    case Column.Remove:
                        Remove(s);
                        break;
                }
            };
            view.HeadingClicked += column =>
            {
                if (column == (int)Column.Show)
                {
                    bool all = !list.Items.All(i => i.Show);
                    foreach (SatelliteEntry s in list.Items)
                    {
                        s.Show = all;
                    }
                    Changed = true;
                    view.Invalidate();
                }
            };
            view.RowActivated += row =>
            {
                if (row >= 0 && row < list.Items.Count)
                {
                    ShowEdit(list.Items[row]);
                }
            };
            view.RowCount = list.Items.Count;

            var left = new Card { Dock = DockStyle.Fill };
            left.Controls.Add(view);
            left.Controls.Add(bar);

            // Adding: a search of the orbit data.
            side = new Card { Dock = DockStyle.Right, Width = S(420), Visible = false };
            sideTitle = new LegendStrip { Text = "Add a satellite" };
            addPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(S(12)) };
            search = new InputBox { Dock = DockStyle.Top, Height = S(36), Icon = Glyph.Search, Cue = "Name or catalogue number" };
            search.EscapeClears = true;
            search.Box.TextChanged += (s, e) => Search();
            found = new DataList { Dock = DockStyle.Fill, AccessibleName = "Satellites in the orbit data", RowHeight = S(30), EmptyGlyph = Glyph.Search };
            found.Add("In the orbit data", S(220), fill: true).Keep = true;
            found.Add("Number", S(90), right: true);
            found.CellAt = (row, column) =>
            {
                if (row < 0 || row >= foundRows.Count)
                {
                    return Cell.Of("");
                }
                OrbitElements e = foundRows[row];
                if (column == 1)
                {
                    return Cell.Of(e.Catalogue.ToString(CultureInfo.InvariantCulture));
                }
                return new Cell { Text = e.Name, After = (list.Find(e.Catalogue) != null) ? "in the list" : null, AfterTone = Tone.Grey };
            };
            found.RowActivated += row => AddFound();
            found.SelectedIndexChanged += (s, e) => addThis.Enabled = found.SelectedIndex >= 0;
            addThis = new FlatButton { Text = "Add it", Kind = ButtonKind.Primary, Height = S(34), Dock = DockStyle.Bottom, Enabled = false };
            addThis.Click += (s, e) => AddFound();
            addPanel.Controls.Add(found);
            addPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = S(8), BackColor = Theme.Surface });
            addPanel.Controls.Add(search);
            addPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = S(8), BackColor = Theme.Surface });
            addPanel.Controls.Add(addThis);

            // Changing one: its name and note, then its frequencies in three
            // groups, receive beside transmit.
            editPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Visible = false };
            Field("Name", "name", "The name shown in the list of passes");
            Field("Note", "note", "Anything to remember about it");
            modeChoice = new Segmented { AccessibleName = "Mode", Compact = true };
            modeChoice.SetChoices(new[] { "FMW", "FMN" }, 0);
            Field("Mode", modeChoice, "The mode the radio is put on it in. FMW (25 kHz) for amateur FM satellites,\n" +
                                      "which send 5 kHz deviation; FMN (12.5 kHz) if one sounds better that way.");
            Group("Voice");
            Field("Receive, MHz", "vDown", "What the radio listens on: the satellite's downlink");
            Field("Transmit, MHz", "vUp", "What the radio sends on: the satellite's uplink", true);
            Field("Tone, Hz", "tone", "The PL (CTCSS) tone the satellite needs to hear, or empty");
            Field("Arm tone, Hz", "arm", "A tone that switches the repeater on first (SO-50: 74.4), or empty", true);
            Group("APRS");
            Field("Receive, MHz", "aDown", "The digipeater's frequency, as the radio listens");
            Field("Transmit, MHz", "aUp", "The digipeater's frequency, as the radio sends", true);
            Field("Path", "path", "What a packet through it carries in its path: ARISS for the ISS");
            Field("Callsigns", "calls", "The callsigns it repeats under, a space between: RS0ISS NA1SS");
            Group("Other");
            Field("Receive, MHz", "oDown", "A third frequency: pictures (SSTV), telemetry...");
            Field("Transmit, MHz", "oUp", "Its uplink, when it has one", true);
            Field("What it is for", "use", "A few words: Pictures (SSTV)");
            saveKey = new FlatButton { Text = "Keep the change", Kind = ButtonKind.Primary, Height = S(34) };
            saveKey.FitWidth();
            saveKey.Click += (s, e) => SaveEdit();
            cancelKey = new FlatButton { Text = "Cancel", Height = S(34) };
            cancelKey.FitWidth();
            cancelKey.Click += (s, e) => CloseSide();
            editPanel.Controls.Add(saveKey);
            editPanel.Controls.Add(cancelKey);
            editPanel.Resize += (s, e) => PlaceEdit();

            side.Controls.Add(addPanel);
            side.Controls.Add(editPanel);
            side.Controls.Add(sideTitle);

            // Under it all: what was done, and Done.
            var foot = new Panel { Dock = DockStyle.Bottom, Height = S(52), BackColor = Theme.Page, Padding = new Padding(0, S(10), 0, 0) };
            said = Words.Line("", Theme.Small, Theme.TextSoft);
            said.Dock = DockStyle.Fill;
            doneKey = new FlatButton { Text = "Done", Kind = ButtonKind.Primary, Height = S(34), Dock = DockStyle.Right };
            doneKey.FitWidth();
            doneKey.Click += (s, e) => Close();
            foot.Controls.Add(said);
            foot.Controls.Add(doneKey);
            AcceptButton = null;
            CancelButton = null;
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    if (side.Visible)
                    {
                        CloseSide();
                    }
                    else
                    {
                        Close();
                    }
                }
            };

            Controls.Add(left);
            Controls.Add(new Panel { Dock = DockStyle.Right, Width = S(10), BackColor = Theme.Page });
            Controls.Add(side);
            Controls.Add(foot);
            Say(orbits.Count == 0 ? "No orbit data yet: it is fetched by itself, or read it from a file." :
                "Orbit data for " + orbits.Count.ToString(CultureInfo.CurrentCulture) + " satellites.");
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
            int at = (openOn == null) ? -1 : list.Items.IndexOf(openOn);
            if (at >= 0)
            {
                view.SelectedIndex = at;
                ShowEdit(openOn);
            }
            openOn = null;
        }

        private FlatButton Key(string text, Glyph icon, string tip)
        {
            var k = new FlatButton { Text = text, Icon = icon, Height = S(28), Compact = true };
            k.FitWidth();
            tips.SetToolTip(k, tip);
            return k;
        }

        private void Say(string text)
        {
            said.Text = text ?? "";
        }

        // ------------------------------------------------------------------
        // The list

        private Cell MineCell(int row, int column)
        {
            if (row < 0 || row >= list.Items.Count)
            {
                return Cell.Of("");
            }
            SatelliteEntry s = list.Items[row];
            switch ((Column)column)
            {
                case Column.Show:
                    return new Cell { Ticked = s.Show };
                case Column.Tell:
                    return new Cell { Ticked = s.Alarm };
                case Column.Go:
                    return new Cell { Ticked = s.Alarm && s.Go };
                case Column.Name:
                    return new Cell { Text = s.Name, Bold = true };
                case Column.Number:
                    return Cell.Of((s.Catalogue > 0) ? s.Catalogue.ToString(CultureInfo.InvariantCulture) : "");
                case Column.Use:
                    return Cell.Of(s.Uses);
                case Column.Orbit:
                    return OrbitCell(s);
                case Column.Edit:
                    return new Cell { Chip = Glyph.Pencil, ChipTone = Tone.Grey, Bare = true };
                default:
                    return new Cell { Chip = Glyph.Trash, ChipTone = Tone.Grey, Bare = true };
            }
        }

        private Cell OrbitCell(SatelliteEntry s)
        {
            OrbitElements e = orbits.Find(s.Catalogue);
            if (e == null)
            {
                return new Cell { Text = (orbits.Count == 0) ? "None yet" : "Not in the orbit data", Soft = true };
            }
            if (e.DeepSpace)
            {
                return new Cell { Text = "High orbit: not worked out", Soft = true };
            }
            double days = e.AgeDays(now);
            if (days > SatelliteList.TooOldDays)
            {
                return new Cell { Text = "Over 30 days old", Color = Theme.RedInk };
            }
            if (here != null && s.Show && NeverOverhead(e))
            {
                return new Cell { Text = "Does not pass over you", Soft = true };
            }
            string age = (days < 1) ? "Under a day old" : ((int)Math.Floor(days)).ToString(CultureInfo.CurrentCulture) + ((Math.Floor(days) == 1) ? " day old" : " days old");
            return new Cell { Text = age, Color = (days > SatelliteList.StaleDays) ? Theme.AmberInk : Color.Empty };
        }

        // No pass at all in two days: a satellite that keeps near the equator,
        // seen from far north, and the like.
        private bool NeverOverhead(OrbitElements e)
        {
            return Sky.Passes(new Sgp4(e), here, now, now.AddDays(2)).Count == 0;
        }

        private void Remove(SatelliteEntry s)
        {
            list.Items.Remove(s);
            Changed = true;
            if (editing == s)
            {
                CloseSide();
            }
            view.RowCount = list.Items.Count;
            view.Reload();
            Say(s.Name + " removed." + (s.BuiltIn ? " Put back the built-in list to have it again." : ""));
        }

        private void PutBack()
        {
            list.PutBackBuiltIn();
            Changed = true;
            CloseSide();
            view.RowCount = list.Items.Count;
            view.Reload();
            Say("The built-in satellites are as the program came with them; those you added are kept.");
        }

        private void ReadFromFile()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Read orbit data",
                Filter = "Orbit data (*.csv;*.txt;*.tle)|*.csv;*.txt;*.tle|All files (*.*)|*.*",
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                List<OrbitElements> got;
                try
                {
                    got = OrbitFile.Read(File.ReadAllText(dialog.FileName));
                }
                catch (Exception e)
                {
                    Say("The file could not be read: " + e.Message);
                    return;
                }
                if (got.Count == 0)
                {
                    Say("No orbit data found in " + Path.GetFileName(dialog.FileName) + ": it should be CelesTrak's CSV, or two- or three-line elements.");
                    return;
                }
                int changed = (ReadFile != null) ? ReadFile(got) : 0;
                view.Reload();
                Say("Read " + got.Count + " satellites from " + Path.GetFileName(dialog.FileName) + "; " + changed + " new or newer than the data kept.");
            }
        }

        // ------------------------------------------------------------------
        // Adding

        private void ShowAdd()
        {
            editing = null;
            sideTitle.Text = "Add a satellite";
            editPanel.Visible = false;
            addPanel.Visible = true;
            side.Visible = true;
            Search();
            search.Box.Focus();
        }

        private void Search()
        {
            string words = search.Text.Trim();
            IEnumerable<OrbitElements> all = orbits.All;
            if (words.Length > 0)
            {
                all = all.Where(e => e.Name.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     e.Catalogue.ToString(CultureInfo.InvariantCulture).StartsWith(words, StringComparison.Ordinal));
            }
            foundRows = all.ToList();
            found.EmptyText = (orbits.Count == 0) ? "No orbit data yet." : "Nothing by that name or number.";
            found.RowCount = foundRows.Count;
            found.SelectedIndex = (foundRows.Count > 0) ? 0 : -1;
            found.Reload();
            addThis.Enabled = found.SelectedIndex >= 0;
        }

        private void AddFound()
        {
            int i = found.SelectedIndex;
            if (i < 0 || i >= foundRows.Count)
            {
                return;
            }
            OrbitElements e = foundRows[i];
            bool had = list.Find(e.Catalogue) != null;
            SatelliteEntry s = list.Add(e);
            Changed = true;
            view.RowCount = list.Items.Count;
            view.Reload();
            view.SelectedIndex = list.Items.IndexOf(s);
            found.Reload();
            Say(had ? s.Name + " was in the list already; its passes are shown." :
                s.Name + " added. Press its pencil to give it its frequencies.");
        }

        // ------------------------------------------------------------------
        // Changing one

        // A row of the change panel: a group's legend, or one or two fields.
        private sealed class EditRow
        {
            public TextLabel Group;
            public readonly List<TextLabel> Labels = new List<TextLabel>();
            public readonly List<Control> Boxes = new List<Control>();
        }

        private void Group(string title)
        {
            TextLabel t = Words.Legend(title);
            editRows.Add(new EditRow { Group = t });
            editPanel.Controls.Add(t);
        }

        // A field on a row of its own, or beside the one before it.
        private void Field(string label, string key, string tip, bool beside = false)
        {
            var box = new InputBox { Height = S(30) };
            tips.SetToolTip(box.Box, tip);
            box.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    SaveEdit();
                }
            };
            boxes[key] = box;
            Field(label, box, tip, beside);
        }

        // A control of its own on the row: kept at its own width.
        private void Field(string label, Control box, string tip, bool beside = false)
        {
            TextLabel l = Words.Line(label, Theme.Small, Theme.TextSoft);
            tips.SetToolTip(l, tip);
            if (!(box is InputBox))
            {
                tips.SetToolTip(box, tip);
            }
            EditRow row = (beside && editRows.Count > 0) ? editRows[editRows.Count - 1] : null;
            if (row == null || row.Group != null)
            {
                row = new EditRow();
                editRows.Add(row);
            }
            row.Labels.Add(l);
            row.Boxes.Add(box);
            editPanel.Controls.Add(l);
            editPanel.Controls.Add(box);
        }

        private void PlaceEdit()
        {
            int pad = S(12), labelWidth = S(104), y = S(8), rowHigh = S(34), gap = S(14);
            int inner = editPanel.Width - pad * 2;
            foreach (EditRow r in editRows)
            {
                if (r.Group != null)
                {
                    y += S(4);
                    r.Group.SetBounds(pad, y, inner, S(22));
                    y += S(22);
                    continue;
                }
                Control first = r.Boxes[0];
                int boxY = y + (rowHigh - first.Height) / 2;
                r.Labels[0].SetBounds(pad, y, labelWidth - S(8), rowHigh);
                if (!(first is InputBox))
                {
                    first.Location = new Point(pad + labelWidth, boxY);
                }
                else if (r.Boxes.Count == 1)
                {
                    first.SetBounds(pad + labelWidth, boxY, Math.Max(S(80), inner - labelWidth), first.Height);
                }
                else
                {
                    // Two: the second label as wide as its words.
                    TextLabel l2 = r.Labels[1];
                    int second = Theme.Measure(l2.Text, l2.Font).Width + S(8);
                    int width = Math.Max(S(60), (inner - labelWidth - gap - second) / 2);
                    first.SetBounds(pad + labelWidth, boxY, width, first.Height);
                    l2.SetBounds(first.Right + gap, y, second, rowHigh);
                    r.Boxes[1].SetBounds(l2.Right, boxY, width, first.Height);
                }
                y += rowHigh;
            }
            int keysY = Math.Max(y + S(10), editPanel.Height - pad - saveKey.Height);
            saveKey.Location = new Point(editPanel.Width - pad - saveKey.Width, keysY);
            cancelKey.Location = new Point(saveKey.Left - S(8) - cancelKey.Width, keysY);
        }

        private void ShowEdit(SatelliteEntry s)
        {
            editing = s;
            sideTitle.Text = "Change " + s.Name;
            boxes["name"].Text = s.Name;
            boxes["vDown"].Text = Mhz(s.VoiceDown);
            boxes["vUp"].Text = Mhz(s.VoiceUp);
            boxes["tone"].Text = ToneText(s.Tone);
            boxes["arm"].Text = ToneText(s.ArmTone);
            boxes["aDown"].Text = Mhz(s.AprsDown);
            boxes["aUp"].Text = Mhz(s.AprsUp);
            boxes["path"].Text = s.AprsPath;
            boxes["calls"].Text = s.AprsCalls;
            boxes["oDown"].Text = Mhz(s.OtherDown);
            boxes["oUp"].Text = Mhz(s.OtherUp);
            boxes["use"].Text = s.OtherUse;
            boxes["note"].Text = s.Note;
            modeChoice.SelectedIndex = s.Narrow ? 1 : 0;
            addPanel.Visible = false;
            editPanel.Visible = true;
            side.Visible = true;
            PlaceEdit();
            boxes["name"].Box.Focus();
            Say("");
        }

        private void SaveEdit()
        {
            if (editing == null)
            {
                return;
            }
            SatelliteEntry n = editing.Copy();
            string problem = null;
            n.Name = boxes["name"].Text.Trim();
            if (n.Name.Length == 0)
            {
                problem = "It needs a name.";
            }
            n.VoiceDown = ReadMhz("vDown", ref problem);
            n.VoiceUp = ReadMhz("vUp", ref problem);
            n.Tone = ReadTone("tone", ref problem);
            n.ArmTone = ReadTone("arm", ref problem);
            n.AprsDown = ReadMhz("aDown", ref problem);
            n.AprsUp = ReadMhz("aUp", ref problem);
            n.AprsPath = boxes["path"].Text.Trim().ToUpperInvariant();
            n.AprsCalls = string.Join(" ", boxes["calls"].Text.ToUpperInvariant().Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries));
            n.OtherDown = ReadMhz("oDown", ref problem);
            n.OtherUp = ReadMhz("oUp", ref problem);
            n.OtherUse = boxes["use"].Text.Trim();
            n.Note = boxes["note"].Text.Trim();
            n.Narrow = modeChoice.SelectedIndex == 1;
            if (problem != null)
            {
                Say(problem);
                return;
            }
            // Changed where it is, not replaced: the Satellites page may have
            // the radio on it, and knows it as this entry.
            SatelliteEntry e = editing;
            e.Name = n.Name;
            e.VoiceDown = n.VoiceDown;
            e.VoiceUp = n.VoiceUp;
            e.Tone = n.Tone;
            e.ArmTone = n.ArmTone;
            e.AprsDown = n.AprsDown;
            e.AprsUp = n.AprsUp;
            e.AprsPath = n.AprsPath;
            e.AprsCalls = n.AprsCalls;
            e.OtherDown = n.OtherDown;
            e.OtherUp = n.OtherUp;
            e.OtherUse = n.OtherUse;
            e.Note = n.Note;
            e.Narrow = n.Narrow;
            Changed = true;
            CloseSide();
            view.Reload();
            Say(e.Name + " changed.");
        }

        private void CloseSide()
        {
            editing = null;
            side.Visible = false;
            view.Focus();
        }

        private static string Mhz(long hz)
        {
            return (hz <= 0) ? "" : (hz / 1e6).ToString("0.000###", CultureInfo.InvariantCulture);
        }

        private static string ToneText(int tenths)
        {
            return (tenths <= 0) ? "" : (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
        }

        // A frequency typed in MHz, on the bands this radio has; empty is none.
        private long ReadMhz(string key, ref string problem)
        {
            string t = boxes[key].Text.Trim().Replace(',', '.');
            if (t.Length == 0)
            {
                return 0;
            }
            double mhz;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out mhz) || mhz < 130 || mhz > 530)
            {
                problem = problem ?? "\"" + t + "\" is not a frequency this radio has: type it in MHz, 136 to 174 or 400 to 480.";
                return 0;
            }
            return (long)Math.Round(mhz * 1e6 / 10.0) * 10;
        }

        // A tone in hertz, to the radio's nearest; empty is none.
        private int ReadTone(string key, ref string problem)
        {
            string t = boxes[key].Text.Trim().Replace(',', '.');
            if (t.Length == 0)
            {
                return 0;
            }
            double hz;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out hz) || hz < 60 || hz > 260)
            {
                problem = problem ?? "\"" + t + "\" is not a PL tone: type it in hertz, like 67.0.";
                return 0;
            }
            return (int)Math.Round(hz * 10);
        }
    }
}
