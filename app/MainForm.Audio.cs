// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Audio page: what the radio hears, recorded each time its squelch opens
// (core/Recordings.cs), and played back here. At the top the deck
// (AudioDeck.cs): REC switches recording on and off; Back, Play and Forward
// play the recordings, one after another in the order they were made; the
// knob sets how loud they play. Under it the recorder's three choices, then
// the list of recordings: over it a strip with the channel filter, how many
// it shows, a key to delete those ticked and a key to open the folder; in it
// a tick box, when, the channel, the frequency, the mode and how long, then a
// key to download a copy and a key to delete it (after asking). The box in
// the heading ticks every recording the filter shows; Shift+click ticks a run
// of them; Space ticks the one picked. A double-click plays one; the Delete
// key deletes those ticked, or else the one picked. Only what the filter
// shows stays ticked. The files are plain WAV, in Recordings\ in the data
// folder.
//
// The filter: All, DMR, VHF and UHF (recordings made on the VFO, in DMR or
// in FM on that band), then the radio's saved channels (its All Channels
// zone, read when it connects), then any other channel a recording names.
// Each time the page is opened it goes to where the radio is: the channel it
// is on, or DMR, VHF or UHF on its VFO; All while it scans. Back, Forward and
// the playing on to the next keep to the recordings the filter shows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private enum RecordingColumn { Tick, When, Channel, Frequency, Mode, Length, Download, Delete }

        private static readonly int[] KeepChoicesDays = { 7, 30, 90, 0 };
        private static readonly string[] KeepChoicesText = { "1 week", "1 month", "3 months", "Always" };
        private static readonly int[] ShortestChoicesSeconds = { 1, 2, 3, 5, 10, 30 };
        private static readonly string[] ShortestChoicesText = { "1 second", "2 seconds", "3 seconds", "5 seconds", "10 seconds", "30 seconds" };

        private Panel audioPage;
        private AudioDeck deck;
        private DataList recordingsView;
        private RecordingList recordings;
        private List<Recording> recordingRows = new List<Recording>();   // as shown
        private RecordingColumn recordingSort = RecordingColumn.When;
        private bool recordingSortDown = true;
        private bool recordingsStale;
        private string audioBadge;
        private string playingKey;           // the file of the recording playing or paused, as the link last said
        private string clipProblemSaid;
        private long lastPruneAt = Clock.LongAgo;
        private string downloadFolder;       // where the last copy was saved, for the next
        private ToolTip deckTips;
        private readonly HashSet<string> ticked = new HashSet<string>(StringComparer.Ordinal);   // the files of the recordings ticked
        private string tickAnchor;           // the last box clicked, where a Shift+click's run starts
        private FlatButton deleteTicked;

        private static readonly string[] FixedFilterText = { "All", "DMR", "VHF", "UHF" };   // in the order of RecordingFilterKind
        private Panel filterBar;
        private TextLabel filterLabel;
        private ChoiceButton recordingFilter;
        private TextLabel recordingCount;
        private FlatButton openFolder;
        private RecordingFilterKind filterKind = RecordingFilterKind.All;
        private string filterChannel = "";
        private List<string> savedChannelNames = new List<string>();   // the radio's All Channels as last listed; kept when it goes
        private List<string> filterChannels = new List<string>();      // the channels in the filter's menu, after the four fixed
        private bool filterChoicesSet;
        private readonly Dictionary<string, int> recordingsOfChannel = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly int[] recordingsOfKind = new int[FixedFilterText.Length];

        private Panel BuildAudioPage()
        {
            audioPage = NewPage();
            recordings = new RecordingList(Program.DataFolder);

            deck = new AudioDeck { Dock = DockStyle.Top };
            var tips = deckTips = new ToolTip();
            tips.SetToolTip(deck.BackKey, "Play the recording before");
            tips.SetToolTip(deck.PlayKey, "Play or pause");
            tips.SetToolTip(deck.ForwardKey, "Play the recording after");
            tips.SetToolTip(deck.RecordKey, "Record what the radio hears, each time its squelch opens");
            deck.BackKey.Click += (s, e) => PlayNext(-1);
            deck.ForwardKey.Click += (s, e) => PlayNext(1);
            deck.PlayKey.Click += (s, e) => OnPlayPressed();
            deck.RecordKey.Click += (s, e) => OnRecordPressed();
            deck.SeekAsked += OnSeekAsked;
            deck.Knob.Follow(settings.PlaybackVolume);
            deck.Knob.Turned += v =>
            {
                settings.PlaybackVolume = v;
                SaveSettings();
                worker?.SetClipVolume(v);
                ShowDeckKnobTip();
            };
            deck.Knob.PointerPressed += GiveKeyboardBack;
            ShowDeckKnobTip();

            // Under the deck: the three choices, and the folder.
            var top = new Panel { Dock = DockStyle.Top, Height = S(64), BackColor = Theme.Page };
            var skip = new Toggle { Text = "Leave out APRS packets", Checked = settings.RecordSkipPackets };
            skip.FitWidth();
            skip.CheckedChanged += (s, e) =>
            {
                settings.RecordSkipPackets = skip.Checked;
                SaveSettings();
                TellRecorder();
            };
            TextLabel shortestLabel = Words.Line("Shortest to keep", Theme.Body, Theme.Text);
            shortestLabel.Width = Theme.Measure(shortestLabel.Text, Theme.Body).Width + S(8);
            var shortest = new ChoiceButton { AccessibleName = "Shortest recording to keep" };
            int shortestAt = Array.IndexOf(ShortestChoicesSeconds, settings.RecordShortestSeconds);
            shortest.SetChoices(ShortestChoicesText, (shortestAt >= 0) ? shortestAt : 0);
            shortest.SelectedIndexChanged += (s, e) =>
            {
                settings.RecordShortestSeconds = ShortestChoicesSeconds[Math.Max(0, shortest.SelectedIndex)];
                SaveSettings();
                TellRecorder();
            };
            tips.SetToolTip(shortestLabel, "A recording shorter than this is not kept: the squelch only opened for a moment.\nRecordings already made are not changed.");
            TextLabel keepLabel = Words.Line("Keep recordings for", Theme.Body, Theme.Text);
            keepLabel.Width = Theme.Measure(keepLabel.Text, Theme.Body).Width + S(8);
            var keep = new ChoiceButton { AccessibleName = "Keep recordings for" };
            int keepAt = Array.IndexOf(KeepChoicesDays, settings.KeepRecordingsDays);
            keep.SetChoices(KeepChoicesText, (keepAt >= 0) ? keepAt : 1);
            keep.SelectedIndexChanged += (s, e) =>
            {
                settings.KeepRecordingsDays = KeepChoicesDays[Math.Max(0, keep.SelectedIndex)];
                SaveSettings();
                PruneRecordings();
            };
            top.Resize += (s, e) =>
            {
                int y = S(12), row = shortest.Height;
                skip.Location = new Point(0, y + (row - skip.Height) / 2);
                shortestLabel.SetBounds(skip.Right + S(28), y, shortestLabel.Width, row);
                shortest.Location = new Point(shortestLabel.Right + S(4), y);
                int x = shortest.Right + S(28);
                if (x + keepLabel.Width + S(4) + keep.Width > top.Width)
                {
                    x = 0; // a narrow window: on a second line
                    y += row + S(10);
                }
                keepLabel.SetBounds(x, y, keepLabel.Width, row);
                keep.Location = new Point(keepLabel.Right + S(4), y);
                int high = y + row + S(12);
                if (top.Height != high)
                {
                    top.Height = high;
                }
            };
            top.Controls.Add(skip);
            top.Controls.Add(shortestLabel);
            top.Controls.Add(shortest);
            top.Controls.Add(keepLabel);
            top.Controls.Add(keep);

            // Over the list: the filter, how many it shows, the folder.
            filterBar = new Panel { Dock = DockStyle.Top, Height = S(58), BackColor = Theme.Legend };
            filterLabel = Words.Line("Channel", Theme.BodyBold, Theme.Text);
            filterLabel.Width = Theme.Measure(filterLabel.Text, Theme.BodyBold).Width + S(6);
            recordingFilter = new ChoiceButton { AccessibleName = "Show the recordings of", RuleAfter = FixedFilterText.Length - 1 };
            recordingFilter.NoteAt = FilterNote;
            recordingFilter.SelectedIndexChanged += (s, e) => OnFilterPicked();
            tips.SetToolTip(filterLabel, "Show the recordings of one channel. DMR, VHF and UHF: those made on the VFO.\n" +
                                         "Each time this page opens, it goes to where the radio is.");
            recordingCount = Words.Line("", Theme.Small, Theme.TextSoft);
            openFolder = new FlatButton { Text = "Open the folder", Icon = Glyph.Folder };
            openFolder.FitWidth();
            openFolder.Click += (s, e) => OpenRecordingsFolder(null);
            deleteTicked = new FlatButton { Text = "Delete selected", Icon = Glyph.Trash, Enabled = false };
            deleteTicked.FitWidth();
            deleteTicked.Click += (s, e) => DeleteTickedRecordings();
            tips.SetToolTip(deleteTicked, "Delete every recording ticked in the list below.\nTick the box in the heading to tick them all.");
            filterBar.Resize += (s, e) => PlaceFilterBar();
            filterBar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, filterBar.Height - Theme.EdgeWidth, filterBar.Width);
            filterBar.Controls.Add(filterLabel);
            filterBar.Controls.Add(recordingFilter);
            filterBar.Controls.Add(recordingCount);
            filterBar.Controls.Add(openFolder);
            filterBar.Controls.Add(deleteTicked);

            Card card = FillCard();
            recordingsView = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Recordings",
                EmptyGlyph = Glyph.Speaker,
            };
            ListColumn tick = recordingsView.Add("", S(56));
            tick.Keep = tick.Tick = true;
            tick.Tip = "Tick to select it, then Delete selected above.\nShift+click ticks every one from the last box clicked.";
            tick.HeadTip = "Select all: tick every recording in the list";
            recordingsView.HeadingTick = () => (ticked.Count == 0) ? CheckState.Unchecked
                                             : (ticked.Count >= recordingRows.Count) ? CheckState.Checked : CheckState.Indeterminate;
            recordingsView.Add("When", S(190), sortable: true).Keep = true;
            recordingsView.Add("Channel", S(230), sortable: true).Keep = true;
            recordingsView.Add("Frequency", S(150), sortable: true);
            recordingsView.Add("Mode", S(110), sortable: true);
            recordingsView.Add("Length", S(110), fill: true, sortable: true);
            ListColumn download = recordingsView.Add("Download", S(116));
            download.Keep = download.Button = true;
            download.Tip = "Download a copy of this recording, to keep or send";
            ListColumn delete = recordingsView.Add("Delete", S(96));
            delete.Keep = delete.Button = true;
            delete.Tip = "Delete this recording";
            recordingsView.CellClicked += (row, column) =>
            {
                if (column == (int)RecordingColumn.Tick)
                {
                    TickRecording(row, (ModifierKeys & Keys.Shift) != 0);
                }
                else if (column == (int)RecordingColumn.Download)
                {
                    DownloadRecording(RecordingAt(row));
                }
                else if (column == (int)RecordingColumn.Delete)
                {
                    DeleteRecording(RecordingAt(row));
                }
            };
            recordingsView.CellAt = RecordingCell;
            recordingsView.LookAt = row =>
            {
                Recording r = RecordingAt(row);
                return new RowLook { Tone = (r != null && r.File == playingKey) ? Tone.Lit : Tone.None };
            };
            recordingsView.HeadingClicked += column =>
            {
                var c = (RecordingColumn)column;
                if (c == RecordingColumn.Tick)
                {
                    TickAll();
                    return;
                }
                if (c == recordingSort)
                {
                    recordingSortDown = !recordingSortDown;
                }
                else
                {
                    recordingSort = c;
                    recordingSortDown = true;
                }
                RefreshRecordingsNow();
            };
            recordingsView.MouseLeave += (s, e) =>
            {
                if (recordingsStale)
                {
                    RefreshRecordingsNow();
                }
            };
            recordingsView.RowActivated += row => PlayRecording(RecordingAt(row), 0);
            recordingsView.RowDelete += row =>
            {
                if (ticked.Count > 0)
                {
                    DeleteTickedRecordings();
                }
                else
                {
                    DeleteRecording(RecordingAt(row));
                }
            };
            recordingsView.SelectedIndexChanged += (s, e) => ShowDeck();

            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Play it", () => PlayRecording(SelectedRecording(), 0));
            Menus.Add(menu, "Download a copy...", () => DownloadRecording(SelectedRecording()));
            Menus.Add(menu, "Show the file in its folder", () => OpenRecordingsFolder(SelectedRecording()));
            Menus.Add(menu, "Delete it", () => DeleteRecording(SelectedRecording()));
            ToolStripItem deleteAll = Menus.Add(menu, "Delete the selected", DeleteTickedRecordings);
            menu.Opening += (s, e) =>
            {
                e.Cancel = SelectedRecording() == null;
                deleteAll.Visible = ticked.Count > 0;
                deleteAll.Text = "Delete the " + Count(ticked.Count, "selected recording", "selected recordings");
            };
            recordingsView.ContextMenuStrip = menu;
            card.Controls.Add(recordingsView);
            card.Controls.Add(filterBar);
            TabOrder(filterBar, recordingsView);

            audioPage.Controls.Add(card);
            audioPage.Controls.Add(top);
            audioPage.Controls.Add(deck);
            TabOrder(deck, top, card);
            pageFocus[audioPage] = recordingsView;

            string problem = recordings.Load();
            if (problem != null)
            {
                AddDetail("The list of recordings could not be read: " + problem);
            }
            RefreshRecordingsNow();
            return audioPage;
        }

        // ------------------------------------------------------------------
        // The list

        private Cell RecordingCell(int row, int column)
        {
            Recording r = RecordingAt(row);
            if (r == null)
            {
                return default(Cell);
            }
            bool playing = r.File == playingKey;
            switch ((RecordingColumn)column)
            {
                case RecordingColumn.Tick:
                    return new Cell { Ticked = ticked.Contains(r.File) };
                case RecordingColumn.When:
                    return new Cell { Text = WhenText(r.StartUtc), Bold = playing };
                case RecordingColumn.Channel:
                    return new Cell { Text = (r.Channel.Length > 0) ? r.Channel : "Unknown", Bold = true, Chip = playing ? Glyph.Play : Glyph.Speaker, ChipTone = playing ? Tone.Lit : Tone.Grey };
                case RecordingColumn.Frequency:
                    return new Cell { Text = (r.FrequencyHz > 0) ? Recording.FrequencyText(r.FrequencyHz) + " MHz" : "", Soft = !playing };
                case RecordingColumn.Mode:
                    return new Cell { Text = r.Mode, Tag = (r.Mode == "DMR") ? Tone.Teal : Tone.Blue };
                case RecordingColumn.Download:
                    return new Cell { Chip = Glyph.Download, ChipTone = Tone.Grey };
                case RecordingColumn.Delete:
                    return new Cell { Chip = Glyph.Trash, ChipTone = Tone.Grey };
                default:
                    return new Cell { Text = Recording.LengthText(r.Ms), Bold = playing };
            }
        }

        private Recording RecordingAt(int row)
        {
            return (row >= 0 && row < recordingRows.Count) ? recordingRows[row] : null;
        }

        private Recording SelectedRecording()
        {
            return (recordingsView == null) ? null : RecordingAt(recordingsView.SelectedIndex);
        }

        private Recording FindRecording(string file)
        {
            return (file == null || recordings == null) ? null : recordings.Items.Find(r => r.File == file);
        }

        private void RefreshRecordings()
        {
            if (recordingsView == null)
            {
                return;
            }
            if (Holding(recordingsView))
            {
                recordingsStale = true;
                return;
            }
            RefreshRecordingsNow();
        }

        private void RefreshRecordingsNow()
        {
            if (recordingsView == null)
            {
                return;
            }
            recordingsStale = false;
            Recording picked = SelectedRecording();
            List<Recording> all = recordings.Items;
            CountRecordings(all);
            List<Recording> rows = all.FindAll(FilterShows);
            Comparison<Recording> order;
            switch (recordingSort)
            {
                case RecordingColumn.Channel:
                    order = (a, b) => string.Compare(a.Channel, b.Channel, StringComparison.OrdinalIgnoreCase);
                    break;
                case RecordingColumn.Frequency:
                    order = (a, b) => a.FrequencyHz.CompareTo(b.FrequencyHz);
                    break;
                case RecordingColumn.Mode:
                    order = (a, b) => string.Compare(a.Mode, b.Mode, StringComparison.Ordinal);
                    break;
                case RecordingColumn.Length:
                    order = (a, b) => b.Ms.CompareTo(a.Ms);
                    break;
                default:
                    order = (a, b) => b.StartUtc.CompareTo(a.StartUtc);
                    break;
            }
            bool down = recordingSortDown;
            rows.Sort((a, b) =>
            {
                int c = order(a, b);
                if (!down)
                {
                    c = -c;
                }
                return (c != 0) ? c : b.StartUtc.CompareTo(a.StartUtc);
            });
            recordingRows = rows;
            // Only what is shown stays ticked: nothing out of sight is deleted.
            var shown = new HashSet<string>(StringComparer.Ordinal);
            foreach (Recording r in rows)
            {
                shown.Add(r.File);
            }
            ticked.IntersectWith(shown);
            recordingsView.SortColumn = (int)recordingSort;
            recordingsView.SortDown = recordingSortDown;
            recordingsView.RowCount = rows.Count;
            recordingsView.SelectedIndex = (picked == null) ? -1 : rows.FindIndex(r => r.File == picked.File);
            recordingsView.Reload();
            if (all.Count > 0 && rows.Count == 0)
            {
                recordingsView.EmptyText = "No recordings of " + FilterWords() + ". Pick All above to see all " + Count(all.Count, "recording", "recordings") + ".";
            }
            else
            {
                recordingsView.EmptyText = settings.Record
                    ? "No recordings yet. Each time the radio's squelch opens, what it hears is recorded here."
                    : "No recordings. Press REC above to record what the radio hears each time its squelch opens.";
            }
            RefreshFilterChoices();
            ShowTicked();
            audioBadge = null; // said again at the next tick
            ShowDeck();
        }

        // ------------------------------------------------------------------
        // The filter

        private bool FilterShows(Recording r)
        {
            return RecordingFilter.Matches(filterKind, filterChannel, r);
        }

        // The recordings the filter shows, oldest first: what Back, Forward
        // and the playing on go through.
        private List<Recording> ShownInOrder()
        {
            return recordings.Items.FindAll(FilterShows);
        }

        // "Sun City NY7SR", or "DMR on the VFO".
        private string FilterWords()
        {
            return (filterKind == RecordingFilterKind.Channel) ? filterChannel : FixedFilterText[(int)filterKind] + " on the VFO";
        }

        // How many of each, for the counts in the filter's menu.
        private void CountRecordings(List<Recording> all)
        {
            recordingsOfChannel.Clear();
            Array.Clear(recordingsOfKind, 0, recordingsOfKind.Length);
            recordingsOfKind[(int)RecordingFilterKind.All] = all.Count;
            foreach (Recording r in all)
            {
                if (RecordingFilter.IsVfo(r.Channel))
                {
                    recordingsOfKind[(int)RecordingFilter.ForVfo(r.Mode == "DMR", r.FrequencyHz)]++;
                }
                else
                {
                    int n;
                    recordingsOfChannel.TryGetValue(r.Channel, out n);
                    recordingsOfChannel[r.Channel] = n + 1;
                }
            }
        }

        private string FilterNote(int index)
        {
            int n = 0;
            if (index < FixedFilterText.Length)
            {
                n = recordingsOfKind[index];
            }
            else if (index - FixedFilterText.Length < filterChannels.Count)
            {
                recordingsOfChannel.TryGetValue(filterChannels[index - FixedFilterText.Length], out n);
            }
            return (n > 0) ? n.ToString(CultureInfo.InvariantCulture) : null;
        }

        // The menu: the four fixed, the radio's saved channels in its order,
        // then any other channel a recording names, A to Z.
        private void RefreshFilterChoices()
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string n in savedChannelNames)
            {
                if (n.Length > 0 && !RecordingFilter.IsVfo(n) && seen.Add(n))
                {
                    names.Add(n);
                }
            }
            var others = new List<string>();
            foreach (string n in recordingsOfChannel.Keys)
            {
                if (n.Length > 0 && seen.Add(n))
                {
                    others.Add(n);
                }
            }
            if (filterKind == RecordingFilterKind.Channel && seen.Add(filterChannel))
            {
                others.Add(filterChannel);
            }
            others.Sort(StringComparer.OrdinalIgnoreCase);
            names.AddRange(others);

            int at = (filterKind == RecordingFilterKind.Channel) ? FixedFilterText.Length + names.IndexOf(filterChannel) : (int)filterKind;
            bool same = filterChoicesSet && names.Count == filterChannels.Count;
            for (int i = 0; same && i < names.Count; i++)
            {
                same = names[i] == filterChannels[i];
            }
            if (same)
            {
                recordingFilter.Choose(at);
                return;
            }
            filterChannels = names;
            filterChoicesSet = true;
            var text = new List<string>(FixedFilterText);
            text.AddRange(names);
            recordingFilter.SetChoices(text.ToArray(), at);
            recordingFilter.Width = Math.Max(recordingFilter.Width, S(240));
            PlaceFilterBar();
        }

        private void PlaceFilterBar()
        {
            if (filterBar == null)
            {
                return;
            }
            int pad = S(16), high = recordingFilter.Height;
            int y = (filterBar.Height - Theme.EdgeWidth - high) / 2;
            filterLabel.SetBounds(pad, y, filterLabel.Width, high);
            recordingFilter.Location = new Point(filterLabel.Right + S(8), y);
            openFolder.Location = new Point(filterBar.Width - pad - openFolder.Width, y + (high - openFolder.Height) / 2);
            deleteTicked.Location = new Point(openFolder.Left - S(10) - deleteTicked.Width, openFolder.Top);
            recordingCount.SetBounds(recordingFilter.Right + S(16), y, Math.Max(0, deleteTicked.Left - recordingFilter.Right - S(32)), high);
        }

        private void OnFilterPicked()
        {
            int i = recordingFilter.SelectedIndex;
            if (i < FixedFilterText.Length)
            {
                filterKind = (RecordingFilterKind)i;
                filterChannel = "";
            }
            else
            {
                filterKind = RecordingFilterKind.Channel;
                filterChannel = filterChannels[i - FixedFilterText.Length];
            }
            RefreshRecordingsNow();
        }

        // The page has been opened: the filter goes to where the radio is.
        // True when it changed. Not connected, it stays as it was.
        private bool PointFilterAtRadio()
        {
            RadioStatus radio = ConnectedRadio();
            if (radio == null || recordingFilter == null)
            {
                return false;
            }
            RecordingFilterKind kind = RecordingFilterKind.All;
            string name = "";
            if (ScanMoving())
            {
                // On its way through the channels: none of them in particular.
            }
            else if (radio.IsVfo || RecordingFilter.IsVfo(radio.ChannelName))
            {
                kind = RecordingFilter.ForVfo(radio.Mode == "DMR", radio.FrequencyHz);
            }
            else if (radio.ChannelName.Length > 0)
            {
                kind = RecordingFilterKind.Channel;
                name = radio.ChannelName;
            }
            if (kind == filterKind && name == filterChannel)
            {
                return false;
            }
            filterKind = kind;
            filterChannel = name;
            return true;
        }

        // The radio has listed its All Channels zone.
        private void OnSavedChannelsListed(List<RadioChannel> list)
        {
            savedChannelNames = list.ConvertAll(c => c.Name);
            if (recordingFilter != null)
            {
                RefreshFilterChoices();
            }
        }

        // A recording the recorder has finished.
        private void OnRecordingMade(Recording r)
        {
            recordings.Add(r);
            RefreshRecordings();
        }

        private void PruneRecordings()
        {
            lastPruneAt = Clock.Now;
            if (settings.KeepRecordingsDays <= 0 || recordings == null)
            {
                return;
            }
            DateTime before = DateTime.UtcNow.AddDays(-settings.KeepRecordingsDays);
            Recording kept = FindRecording(playingKey);
            if (kept != null && kept.StartUtc < before)
            {
                worker?.StopClip();
            }
            int gone = recordings.DeleteOlderThan(before);
            if (gone > 0)
            {
                AddDetail(Count(gone, "recording", "recordings") + " older than " + KeepChoicesText[Math.Max(0, Array.IndexOf(KeepChoicesDays, settings.KeepRecordingsDays))] + " deleted.");
                RefreshRecordingsNow();
            }
        }

        // ------------------------------------------------------------------
        // Ticking, and deleting many at once

        // A box clicked (or Space): that recording ticked or not. With Shift,
        // every one from the last box clicked to this one goes as this one
        // goes.
        private void TickRecording(int row, bool run)
        {
            Recording r = RecordingAt(row);
            if (r == null)
            {
                return;
            }
            bool on = !ticked.Contains(r.File);
            int from = (run && tickAnchor != null) ? recordingRows.FindIndex(x => x.File == tickAnchor) : -1;
            if (from < 0)
            {
                from = row;
            }
            for (int i = Math.Min(from, row); i <= Math.Max(from, row); i++)
            {
                if (on)
                {
                    ticked.Add(recordingRows[i].File);
                }
                else
                {
                    ticked.Remove(recordingRows[i].File);
                }
            }
            tickAnchor = r.File;
            recordingsView.Invalidate();
            ShowTicked();
        }

        // The box in the heading: all ticked, or (when all are) none.
        private void TickAll()
        {
            if (recordingRows.Count == 0)
            {
                return;
            }
            if (ticked.Count >= recordingRows.Count)
            {
                ticked.Clear();
            }
            else
            {
                foreach (Recording r in recordingRows)
                {
                    ticked.Add(r.File);
                }
            }
            tickAnchor = null;
            recordingsView.Invalidate();
            ShowTicked();
        }

        // How many there are and how many are ticked, over the list, and the
        // key that deletes them.
        private void ShowTicked()
        {
            int all = recordings.Count;
            string text = (filterKind == RecordingFilterKind.All || all == 0)
                ? Count(all, "recording", "recordings")
                : recordingRows.Count.ToString(CultureInfo.InvariantCulture) + " of " + Count(all, "recording", "recordings");
            if (ticked.Count > 0)
            {
                text += ", " + ticked.Count.ToString(CultureInfo.InvariantCulture) + " selected";
            }
            recordingCount.Text = text;
            string key = (ticked.Count > 0) ? "Delete " + ticked.Count.ToString(CultureInfo.InvariantCulture) + " selected" : "Delete selected";
            if (deleteTicked.Text != key)
            {
                deleteTicked.Text = key;
                deleteTicked.FitWidth();
                PlaceFilterBar();
            }
            deleteTicked.Enabled = ticked.Count > 0;
        }

        private void DeleteTickedRecordings()
        {
            List<Recording> list = recordingRows.FindAll(r => ticked.Contains(r.File));
            if (list.Count == 0)
            {
                return;
            }
            string text = (list.Count == 1)
                ? "Delete the selected recording?"
                : "Delete the " + list.Count.ToString(CultureInfo.InvariantCulture) + " selected recordings?";
            if (MessageBox.Show(this, text + "\n\nThey cannot be brought back.", "Delete recordings", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            if (playingKey != null && ticked.Contains(playingKey))
            {
                worker?.StopClip();
            }
            Cursor = Cursors.WaitCursor;
            string problem;
            int gone;
            try
            {
                gone = recordings.Delete(list, out problem);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            ticked.Clear();
            tickAnchor = null;
            AddDetail(Count(gone, "recording", "recordings") + " deleted.");
            if (problem != null)
            {
                string what = (gone < list.Count) ? Count(list.Count - gone, "recording", "recordings") + " could not be deleted: " : "The list of recordings could not be written: ";
                MessageBox.Show(this, what + problem, "Not all deleted", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            RefreshRecordingsNow();
        }

        private void DeleteRecording(Recording r)
        {
            if (r == null)
            {
                return;
            }
            string text = "Delete the recording of " + ((r.Channel.Length > 0) ? r.Channel : "the radio") + " from " + WhenText(r.StartUtc).Trim() +
                          " (" + Recording.LengthText(r.Ms) + ")?";
            if (MessageBox.Show(this, text, "Delete recording", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            if (playingKey == r.File)
            {
                worker?.StopClip();
            }
            string problem = recordings.Delete(r);
            if (problem != null)
            {
                MessageBox.Show(this, "It could not be deleted: " + problem, "Not deleted", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            RefreshRecordingsNow();
        }

        // A copy of its file where the person picks: Downloads the first time,
        // then wherever the last copy went.
        private void DownloadRecording(Recording r)
        {
            if (r == null)
            {
                return;
            }
            string from = recordings.PathOf(r);
            string start = downloadFolder;
            if (start == null || !System.IO.Directory.Exists(start))
            {
                start = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (!System.IO.Directory.Exists(start))
                {
                    start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                }
            }
            using (var dialog = new SaveFileDialog
            {
                Title = "Download a copy of the recording",
                Filter = "Sound file (*.wav)|*.wav",
                FileName = r.File,
                InitialDirectory = start,
                OverwritePrompt = true,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                try
                {
                    if (!string.Equals(System.IO.Path.GetFullPath(dialog.FileName), System.IO.Path.GetFullPath(from), StringComparison.OrdinalIgnoreCase))
                    {
                        System.IO.File.Copy(from, dialog.FileName, true);
                    }
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, "It could not be saved: " + e.Message, "Not saved", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                downloadFolder = System.IO.Path.GetDirectoryName(dialog.FileName);
                AddDetail("A copy of the recording saved as " + dialog.FileName + ".");
                SayScan("Saved: " + dialog.FileName);
            }
        }

        // The folder, or the folder with that recording's file picked in it.
        private void OpenRecordingsFolder(Recording r)
        {
            try
            {
                System.IO.Directory.CreateDirectory(recordings.Folder);
                if (r != null)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + recordings.PathOf(r) + "\"") { UseShellExecute = true });
                }
                else
                {
                    Process.Start(new ProcessStartInfo(recordings.Folder) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "It could not be opened: " + ex.Message, "Not opened", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ------------------------------------------------------------------
        // Playing

        private void PlayRecording(Recording r, int fromMs)
        {
            if (r == null || worker == null)
            {
                return;
            }
            string problem;
            short[] samples = Wav.Read(recordings.PathOf(r), out problem);
            if (samples == null)
            {
                SayScan("That recording cannot be played: " + problem + ".");
                return;
            }
            worker.PlayClip(r.File, samples, fromMs);
            int row = recordingRows.FindIndex(x => x.File == r.File);
            if (row >= 0)
            {
                recordingsView.SelectedIndex = row;
                recordingsView.EnsureVisible(row);
            }
        }

        // Play pauses what plays, and goes on with what is paused; with
        // nothing playing, it plays the recording picked in the list, or the
        // newest.
        private void OnPlayPressed()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            Recording picked = SelectedRecording();
            if (s != null && s.ClipKey != null && FindRecording(s.ClipKey) != null)
            {
                if (s.ClipPlaying)
                {
                    worker.PauseClip();
                    return;
                }
                if (picked == null || picked.File == s.ClipKey)
                {
                    worker.ResumeClip();
                    return;
                }
            }
            PlayRecording(picked ?? Newest(), 0);
        }

        // -1: the recording made before the one playing (or picked); 1: the
        // one made after it. In the order they were made, whatever the list's,
        // among those the filter shows.
        private void PlayNext(int way)
        {
            List<Recording> all = ShownInOrder();   // oldest first
            if (all.Count == 0)
            {
                return;
            }
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            Recording now = FindRecording((s != null) ? s.ClipKey : null) ?? SelectedRecording();
            if (now == null)
            {
                PlayRecording(Newest(), 0);
                return;
            }
            Recording next = Beside(all, now, way);
            if (next != null)
            {
                PlayRecording(next, 0);
            }
            else if (way < 0 && all.Exists(r => r.File == now.File))
            {
                PlayRecording(now, 0); // the first one: from its start again
            }
        }

        // The one before or after r among those listed (oldest first); r
        // need not be among them, when the filter has changed since it began.
        private static Recording Beside(List<Recording> list, Recording r, int way)
        {
            int at = list.FindIndex(x => x.File == r.File);
            if (at >= 0)
            {
                at += way;
                return (at >= 0 && at < list.Count) ? list[at] : null;
            }
            return (way > 0) ? list.Find(x => x.StartUtc > r.StartUtc) : list.FindLast(x => x.StartUtc < r.StartUtc);
        }

        private Recording Newest()
        {
            List<Recording> all = ShownInOrder();
            return (all.Count > 0) ? all[all.Count - 1] : null;
        }

        // It has played to its end: the one made after it follows.
        private void OnClipEnded(string key)
        {
            Recording ended = FindRecording(key);
            Recording next = (ended != null) ? Beside(ShownInOrder(), ended, 1) : null;
            if (next != null)
            {
                PlayRecording(next, 0);
            }
        }

        private void OnSeekAsked(double at)
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            Recording r = FindRecording((s != null) ? s.ClipKey : null);
            if (r != null)
            {
                worker.SeekClip((int)(at * s.ClipLengthMs));
                return;
            }
            r = SelectedRecording();
            if (r != null)
            {
                PlayRecording(r, (int)(at * r.Ms));
            }
        }

        // ------------------------------------------------------------------
        // Recording

        private void OnRecordPressed()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            if (connected && !s.Radio.KnowsSound && !settings.Record)
            {
                SayScan("Recording what the radio hears needs newer firmware on the radio: " + Connection.FirmwareForSound + ".");
                return;
            }
            settings.Record = !settings.Record;
            SaveSettings();
            TellRecorder();
            AddDetail(settings.Record ? "Recording is on: each time the radio's squelch opens, what it hears is saved." : "Recording is off.");
            RefreshRecordingsNow();
        }

        // The recorder told the three settings it works by.
        private void TellRecorder()
        {
            worker?.Record(settings.Record, settings.RecordSkipPackets, settings.RecordShortestSeconds * 1000);
        }

        private void ShowDeckKnobTip()
        {
            int v = deck.Knob.Value;
            string level = (v <= 0) ? "Off" : v.ToString(CultureInfo.InvariantCulture) + " of " + SoundShaper.VolumeMax.ToString(CultureInfo.InvariantCulture);
            deckTips.SetToolTip(deck.Knob, "Volume of the recordings played here: " + level + ".\nDrag up or down, or turn the mouse wheel over it.");
        }

        // Twenty-five times a second, from the clock of the lights: the deck,
        // the REC flag on the band's display and the REC badge on the tab, and
        // a recording that would not play.
        private void ShowAudio(LinkSnapshot s, bool connected)
        {
            if (deck == null)
            {
                return;
            }
            header.SetRecordOn(settings.Record && connected && s.Radio.KnowsSound);
            string badge = (connected && s.RecordingNow) ? "REC" : recordings.Count.ToString(CultureInfo.InvariantCulture);
            if (badge != audioBadge)
            {
                audioBadge = badge;
                SetBadge(audioPage, badge, (badge == "REC") ? Tone.Red : Tone.None);
            }
            string problem = (s != null) ? s.ClipProblem : null;
            if (problem != null && problem != clipProblemSaid)
            {
                SayScan("The recording cannot be played on this PC: " + problem + ".");
            }
            clipProblemSaid = problem;
            string key = (s != null) ? s.ClipKey : null;
            if (key != playingKey)
            {
                playingKey = key;
                recordingsView.Invalidate(); // the row playing is lit
            }
            if (Clock.Now - lastPruneAt > 3600000)
            {
                PruneRecordings();
            }
            if (currentPage == audioPage)
            {
                ShowDeck();
            }
        }

        private void ShowDeck()
        {
            if (deck == null)
            {
                return;
            }
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            bool canRecord = !connected || s.Radio.KnowsSound;
            deck.RecordKey.Lit = settings.Record;
            deck.RecordKey.Ready = canRecord || settings.Record;

            var v = new DeckView
            {
                RecordOn = settings.Record && canRecord,
                Recording = connected && s.RecordingNow,
                Playing = s != null && s.ClipPlaying,
                Blink = (Clock.Now / 500) % 2 == 1,
            };
            Recording clip = FindRecording((s != null) ? s.ClipKey : null);
            Recording picked = SelectedRecording();
            if (clip != null)
            {
                Describe(v, clip);
                v.Loaded = true;
                v.Paused = !v.Playing;
                v.PositionMs = s.ClipPositionMs;
                v.LengthMs = (s.ClipLengthMs > 0) ? s.ClipLengthMs : clip.Ms;
            }
            else if (v.Recording)
            {
                v.Live = true;
                v.Name = s.RecordingChannel;
                v.Hz = s.RecordingHz;
                v.Mode = s.Radio.ModeText;
                v.LengthMs = s.RecordingMs;
                v.When = DeckTime(DateTime.UtcNow.AddMilliseconds(-s.RecordingMs));
            }
            else if (picked != null)
            {
                Describe(v, picked);
                v.Loaded = true;
                v.LengthMs = picked.Ms;
            }
            else
            {
                v.Name = connected ? s.Radio.ChannelName : "";
                v.Note = !settings.Record ? "PRESS REC TO RECORD"
                       : !connected ? "WAITING FOR THE RADIO"
                       : !s.Radio.KnowsSound ? "NEEDS NEWER FIRMWARE"
                       : "WAITING FOR A SIGNAL";
            }
            deck.Show(v);
        }

        private static void Describe(DeckView v, Recording r)
        {
            v.Name = r.Channel;
            v.Hz = r.FrequencyHz;
            v.Mode = r.Mode;
            v.When = DeckTime(r.StartUtc);
        }

        // "DEC 06 18:42:07", as a radio's display would put it.
        private static string DeckTime(DateTime utc)
        {
            return utc.ToLocalTime().ToString("MMM dd HH:mm:ss", CultureInfo.InvariantCulture).ToUpperInvariant();
        }
    }
}
