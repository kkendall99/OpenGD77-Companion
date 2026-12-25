// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Audio page: what the radio hears, recorded each time its squelch opens
// (core/Recordings.cs), and played back here. At the top the deck
// (AudioDeck.cs): REC switches recording on and off; Back, Play and Forward
// play the recordings, one after another in the order they were made; the
// knob sets how loud they play. Under it the list of recordings: over it a
// strip with the channel filter, how many it shows, the recorder's two
// choices (Skip APRS, Shortest), Download as, a key to download those ticked
// joined into one file (oldest first), a key to delete them and a key to
// open the folder; a narrow window puts the two choices on a second row; in it
// a tick box, when, the channel, on DMR the caller, the frequency, the mode
// and how long (each DMR caller a recording of their own), then a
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
// It follows the radio, whichever page is open: each time the radio goes to
// another channel (or DMR, VHF or UHF on its VFO), and each time its scan
// stops on a station that breaks the squelch, the filter goes there. While
// the scan moves on it stays on the last station heard. A choice made by hand
// stays until the radio goes somewhere else; while a recording plays the
// filter waits for it to end. Back, Forward and the playing on to the next
// keep to the recordings the filter shows.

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
        private enum RecordingColumn { Tick, When, Channel, Caller, Frequency, Mode, Length, Download, Delete }

        private static readonly int[] ShortestChoicesSeconds = { 1, 2, 3, 5, 10, 15, 20, 30 };
        private static readonly string[] ShortestChoicesText = { "1 second", "2 seconds", "3 seconds", "5 seconds", "10 seconds", "15 seconds", "20 seconds", "30 seconds" };

        // The strip over the list: how high inside its edge, how high its
        // keys, how far in from the ends.
        private static int StripHigh { get { return Theme.S(40); } }
        private static int StripKey { get { return Theme.S(28); } }
        private static int StripPad { get { return Theme.S(10); } }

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
        private string downloadFolder;       // where the last copy was saved, for the next
        private ToolTip deckTips;
        private readonly HashSet<string> ticked = new HashSet<string>(StringComparer.Ordinal);   // the files of the recordings ticked
        private string tickAnchor;           // the last box clicked, where a Shift+click's run starts
        private FlatButton deleteTicked;
        private FlatButton joinTicked;       // the recordings ticked, saved as one file

        private static readonly string[] FixedFilterText = { "All", "DMR", "VHF", "UHF" };   // in the order of RecordingFilterKind
        private Panel filterBar;
        private TextLabel filterLabel;
        private ChoiceButton recordingFilter;
        private FlatButton showAllKey;     // beside the filter: back to All in one click
        private TextLabel recordingCount;
        private FlatButton openFolder;
        private TickLabel skipPackets;
        private TextLabel shortestLabel;
        private ChoiceButton shortestChoice;
        private TextLabel downloadAsLabel;
        private ChoiceButton downloadAsChoice;   // WAV or MP3, for the Download keys
        private int filterRule = -1;   // the x of the rule before the two keys; -1 for none
        private bool filterTwoRows;
        private RecordingFilterKind filterKind = RecordingFilterKind.All;
        private string filterChannel = "";
        private List<string> savedChannelNames = new List<string>();   // the radio's All Channels as last listed; kept when it goes
        private List<string> filterChannels = new List<string>();      // the channels in the filter's menu, after the four fixed
        private bool filterChoicesSet;
        private string filterRadioPlace;      // where the radio was at the last look: "" while its scan moves, null not known
        private bool filterWanted;      // the radio has gone somewhere the filter has not yet followed
        private RecordingFilterKind wantedKind;
        private string wantedChannel = "";
        private readonly Dictionary<string, int> recordingsOfChannel = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly int[] recordingsOfKind = new int[FixedFilterText.Length];

        private Panel BuildAudioPage()
        {
            audioPage = NewPage();
            audioPage.Padding = new Padding(S(10));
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
            deck.SaveAsked += OnSaveTransmission;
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

            // Over the list: the filter, how many it shows, the folder.
            filterBar = new Panel { Dock = DockStyle.Top, Height = StripHigh, BackColor = Theme.Legend };
            filterLabel = Words.Line("Channel", Theme.SmallBold, Theme.Text);
            filterLabel.Width = Theme.Measure(filterLabel.Text, Theme.SmallBold).Width + S(4);
            recordingFilter = new ChoiceButton { AccessibleName = "Show the recordings of", RuleAfter = FixedFilterText.Length - 1, Compact = true };
            recordingFilter.NoteAt = FilterNote;
            recordingFilter.SelectedIndexChanged += (s, e) => OnFilterPicked();
            tips.SetToolTip(filterLabel, "Show the recordings of one channel. DMR, VHF and UHF: those made on the VFO.\n" +
                                         "Each time this page opens, it goes to where the radio is.");
            showAllKey = new FlatButton { Text = "All", Height = StripKey, Compact = true, Enabled = false };
            showAllKey.FitWidth();
            showAllKey.Click += (s, e) =>
            {
                recordingFilter.Choose(0);
                OnFilterPicked();
            };
            tips.SetToolTip(showAllKey, "Show the recordings of every channel");
            recordingCount = Words.Line("", Theme.Small, Theme.TextSoft);
            openFolder = new FlatButton { Text = "Open the folder", Icon = Glyph.Folder, Height = StripKey, Compact = true };
            openFolder.FitWidth();
            openFolder.Click += (s, e) => OpenRecordingsFolder(null);
            deleteTicked = new FlatButton { Text = "Delete selected", Icon = Glyph.Trash, Enabled = false, Height = StripKey, Compact = true };
            deleteTicked.FitWidth();
            deleteTicked.Click += (s, e) => DeleteTickedRecordings();
            tips.SetToolTip(deleteTicked, "Delete every recording ticked in the list below.\nTick the box in the heading to tick them all.");
            joinTicked = new FlatButton { Text = "Join selected", Icon = Glyph.Download, Enabled = false, Height = StripKey, Compact = true };
            joinTicked.FitWidth();
            joinTicked.Click += (s, e) => JoinTickedRecordings();
            tips.SetToolTip(joinTicked, "Download the recordings ticked below as one sound file, oldest first,\nwith half a second between them (WAV or MP3: Download as).");
            skipPackets = new TickLabel { Text = "Skip APRS", Checked = settings.RecordSkipPackets };
            skipPackets.FitWidth();
            skipPackets.CheckedChanged += (s, e) =>
            {
                settings.RecordSkipPackets = skipPackets.Checked;
                SaveSettings();
                TellRecorder();
            };
            tips.SetToolTip(skipPackets, "Skip APRS packets: a recording that was only an APRS packet is not kept.");
            shortestLabel = Words.Line("Shortest", Theme.SmallBold, Theme.Text);
            shortestLabel.Width = Theme.Measure(shortestLabel.Text, Theme.SmallBold).Width + S(4);
            shortestChoice = new ChoiceButton { AccessibleName = "Shortest recording to keep", Compact = true };
            int shortestAt = Array.IndexOf(ShortestChoicesSeconds, settings.RecordShortestSeconds);
            shortestChoice.SetChoices(ShortestChoicesText, (shortestAt >= 0) ? shortestAt : 0);
            shortestChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.RecordShortestSeconds = ShortestChoicesSeconds[Math.Max(0, shortestChoice.SelectedIndex)];
                SaveSettings();
                TellRecorder();
            };
            tips.SetToolTip(shortestLabel, "The shortest recording kept: when the squelch only opens for a moment, it is not kept.\nRecordings already made are not changed.");
            downloadAsLabel = Words.Line("Download as", Theme.SmallBold, Theme.Text);
            downloadAsLabel.Width = Theme.Measure(downloadAsLabel.Text, Theme.SmallBold).Width + S(4);
            downloadAsChoice = new ChoiceButton { AccessibleName = "Download recordings as", Compact = true };
            downloadAsChoice.SetChoices(new[] { "WAV", "MP3" }, settings.DownloadMp3 ? 1 : 0);
            downloadAsChoice.SelectedIndexChanged += (s, e) =>
            {
                bool mp3 = downloadAsChoice.SelectedIndex == 1;
                if (settings.DownloadMp3 != mp3)
                {
                    settings.DownloadMp3 = mp3;
                    SaveSettings();
                }
            };
            tips.SetToolTip(downloadAsLabel, "The kind of sound file the Download keys save.\nWAV: as recorded. MP3: about half the size, and plays almost anywhere.");
            tips.SetToolTip(downloadAsChoice, "The kind of sound file the Download keys save: WAV or MP3.");
            filterBar.Resize += (s, e) => PlaceFilterBar();
            filterBar.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                if (filterRule >= 0)
                {
                    Theme.Fill(g, Theme.LineStrong, new Rectangle(filterRule, (StripHigh - StripKey) / 2, Theme.EdgeWidth, StripKey));
                }
                if (filterTwoRows)
                {
                    Theme.Hairline(g, Theme.Line, 0, StripHigh, filterBar.Width);
                }
                Theme.Hairline(g, Theme.LineStrong, 0, filterBar.Height - Theme.EdgeWidth, filterBar.Width);
            };
            filterBar.Controls.Add(filterLabel);
            filterBar.Controls.Add(recordingFilter);
            filterBar.Controls.Add(showAllKey);
            filterBar.Controls.Add(recordingCount);
            filterBar.Controls.Add(skipPackets);
            filterBar.Controls.Add(shortestLabel);
            filterBar.Controls.Add(shortestChoice);
            filterBar.Controls.Add(downloadAsLabel);
            filterBar.Controls.Add(downloadAsChoice);
            filterBar.Controls.Add(openFolder);
            filterBar.Controls.Add(joinTicked);
            filterBar.Controls.Add(deleteTicked);

            Card card = FillCard();
            recordingsView = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Recordings",
                EmptyGlyph = Glyph.Speaker,
                RowHeight = S(34),
            };
            ListColumn tick = recordingsView.Add("", S(40));
            tick.Keep = tick.Tick = true;
            tick.Tip = "Tick to select it, then Join selected or Delete selected above.\nShift+click ticks every one from the last box clicked.";
            tick.HeadTip = "Select all: tick every recording in the list";
            recordingsView.HeadingTick = () => (ticked.Count == 0) ? CheckState.Unchecked
                                             : (ticked.Count >= recordingRows.Count) ? CheckState.Checked : CheckState.Indeterminate;
            recordingsView.Add("When", S(190), sortable: true).Keep = true;
            recordingsView.Add("Channel", S(230), sortable: true).Keep = true;
            recordingsView.Add("Caller", S(170), sortable: true);
            recordingsView.Add("Frequency", S(150), sortable: true);
            recordingsView.Add("Mode", S(110), sortable: true);
            recordingsView.Add("Length", S(110), fill: true, sortable: true);
            ListColumn download = recordingsView.Add("Download", S(116));
            download.Keep = download.Button = true;
            download.Tip = "Download a copy of this recording, to keep or send (WAV or MP3: Download as, above)";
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
            ToolStripItem joinAll = Menus.Add(menu, "Join the selected into one file...", JoinTickedRecordings);
            ToolStripItem deleteAll = Menus.Add(menu, "Delete the selected", DeleteTickedRecordings);
            menu.Opening += (s, e) =>
            {
                e.Cancel = SelectedRecording() == null;
                joinAll.Visible = ticked.Count > 1;
                joinAll.Text = "Join the " + Count(ticked.Count, "selected recording", "selected recordings") + " into one file...";
                deleteAll.Visible = ticked.Count > 0;
                deleteAll.Text = "Delete the " + Count(ticked.Count, "selected recording", "selected recordings");
            };
            recordingsView.ContextMenuStrip = menu;
            card.Controls.Add(recordingsView);
            card.Controls.Add(filterBar);
            TabOrder(filterBar, recordingsView);

            audioPage.Controls.Add(card);
            audioPage.Controls.Add(Gap(DockStyle.Top, S(8)));
            audioPage.Controls.Add(deck);
            TabOrder(deck, card);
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
                    return new Cell { Text = (r.Channel.Length > 0) ? r.Channel : "Unknown", Bold = true, Chip = playing ? Glyph.Play : Glyph.Speaker, ChipTone = playing ? Tone.Lit : Tone.Grey, Bare = true };
                case RecordingColumn.Caller:
                    return new Cell { Text = RecordingCaller(r) };
                case RecordingColumn.Frequency:
                    return new Cell { Text = (r.FrequencyHz > 0) ? Recording.FrequencyText(r.FrequencyHz) + " MHz" : "", Soft = !playing };
                case RecordingColumn.Mode:
                    return new Cell { Text = r.Mode, Tag = (r.Mode == "DMR") ? Tone.Teal : Tone.Blue };
                case RecordingColumn.Download:
                    return new Cell { Chip = Glyph.Download, ChipTone = Tone.Grey, Bare = true };
                case RecordingColumn.Delete:
                    return new Cell { Chip = Glyph.Trash, ChipTone = Tone.Grey, Bare = true };
                default:
                    return new Cell { Text = Recording.LengthText(r.Ms), Bold = playing };
            }
        }

        // "W7ABC Kevin" on a DMR recording whose caller the radio said; "" otherwise.
        private string RecordingCaller(Recording r)
        {
            return r.HasCaller ? DmrNaming.Caller(DmrFind(r.CallerId), r.CallerName, r.CallerId) : "";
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
                case RecordingColumn.Caller:
                    order = (a, b) => string.Compare(RecordingCaller(a), RecordingCaller(b), StringComparison.OrdinalIgnoreCase);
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
            RefreshCrossList();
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
            showAllKey.Enabled = filterKind != RecordingFilterKind.All;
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
            recordingFilter.Width = Math.Max(recordingFilter.Width, S(140));
            PlaceFilterBar();
        }

        private void PlaceFilterBar()
        {
            if (filterBar == null)
            {
                return;
            }
            int pad = StripPad, high = StripKey, gap = S(16);
            int choices = skipPackets.Width + gap + shortestLabel.Width + S(6) + shortestChoice.Width +
                          gap + downloadAsLabel.Width + S(6) + downloadAsChoice.Width;
            int keys = joinTicked.Width + S(6) + deleteTicked.Width + S(6) + openFolder.Width;
            int left = filterLabel.Width + S(8) + recordingFilter.Width + S(6) + showAllKey.Width;
            // One row while there is room for all of it and a short count;
            // in a narrow window the two choices go on a second row.
            bool twoRows = pad + left + S(12) + S(90) + gap + choices + gap * 2 + keys + pad > filterBar.Width;
            int want = StripHigh * (twoRows ? 2 : 1) + Theme.EdgeWidth;
            filterTwoRows = twoRows;
            if (filterBar.Height != want)
            {
                filterBar.Height = want; // placed again by the Resize this raises
                return;
            }
            int y = (StripHigh - high) / 2;
            filterLabel.SetBounds(pad, y, filterLabel.Width, high);
            recordingFilter.Location = new Point(filterLabel.Right + S(8), y);
            showAllKey.Location = new Point(recordingFilter.Right + S(6), y);
            openFolder.Location = new Point(filterBar.Width - pad - openFolder.Width, y);
            deleteTicked.Location = new Point(openFolder.Left - S(6) - deleteTicked.Width, y);
            joinTicked.Location = new Point(deleteTicked.Left - S(6) - joinTicked.Width, y);
            int x, choicesY;
            if (twoRows)
            {
                filterRule = -1;
                x = pad;
                choicesY = StripHigh + y;
                recordingCount.SetBounds(showAllKey.Right + S(12), y, Math.Max(0, joinTicked.Left - showAllKey.Right - S(24)), high);
            }
            else
            {
                filterRule = joinTicked.Left - gap;
                x = filterRule - gap - choices;
                choicesY = y;
                recordingCount.SetBounds(showAllKey.Right + S(12), y, Math.Max(0, x - showAllKey.Right - S(12) - gap), high);
            }
            skipPackets.SetBounds(x, choicesY, skipPackets.Width, high);
            shortestLabel.SetBounds(skipPackets.Right + gap, choicesY, shortestLabel.Width, high);
            shortestChoice.Location = new Point(shortestLabel.Right + S(6), choicesY);
            downloadAsLabel.SetBounds(shortestChoice.Right + gap, choicesY, downloadAsLabel.Width, high);
            downloadAsChoice.Location = new Point(downloadAsLabel.Right + S(6), choicesY);
            filterBar.Invalidate();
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
            showAllKey.Enabled = filterKind != RecordingFilterKind.All;
            RefreshRecordingsNow();
        }

        // At each word from the radio: when it has gone to another channel, or
        // its scan has stopped on a station, the filter follows. While its
        // scan moves on, nothing changes. While a recording plays the filter
        // waits, and follows when it ends.
        private void FollowRadio(LinkSnapshot s, bool connected)
        {
            if (recordingFilter == null)
            {
                return;
            }
            string place = null;
            RecordingFilterKind kind = RecordingFilterKind.All;
            string name = "";
            if (connected)
            {
                RadioStatus radio = s.Radio;
                if (s.Meter != null && s.Meter.Scan == 1)
                {
                    place = ""; // on its way through the channels: none of them in particular
                }
                else if (crossRunning)
                {
                    kind = RecordingFilterKind.Channel;
                    name = CrossbandPlan.RecordingName;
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
                if (place == null && (kind != RecordingFilterKind.All))
                {
                    place = (int)kind + "/" + name;
                }
            }
            if (!string.IsNullOrEmpty(place) && place != filterRadioPlace)
            {
                filterWanted = true;
                wantedKind = kind;
                wantedChannel = name;
            }
            filterRadioPlace = place;
            if (!filterWanted || s == null || s.ClipPlaying)
            {
                return;
            }
            filterWanted = false;
            if (wantedKind == filterKind && wantedChannel == filterChannel)
            {
                return;
            }
            filterKind = wantedKind;
            filterChannel = wantedChannel;
            RefreshRecordings();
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
            if (r.HasCaller)
            {
                RefreshDmr(); // its call's Play key
                RefreshCallerForm(r.CallerId);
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
        // keys that join and delete them. Joining takes two or more.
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
            string many = (ticked.Count > 0) ? ticked.Count.ToString(CultureInfo.InvariantCulture) + " selected" : "selected";
            if (deleteTicked.Text != "Delete " + many)
            {
                deleteTicked.Text = "Delete " + many;
                deleteTicked.FitWidth();
                joinTicked.Text = "Join " + many;
                joinTicked.FitWidth();
                PlaceFilterBar();
            }
            deleteTicked.Enabled = ticked.Count > 0;
            joinTicked.Enabled = ticked.Count > 1;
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
            SaveSoundCopy(new List<Recording> { r }, "Download a copy of the recording", System.IO.Path.GetFileNameWithoutExtension(r.File),
                          "A copy of the recording");
        }

        // The recordings ticked, oldest first, as one sound file: half a
        // second of silence between each two. Saved as Download saves one.
        private const int JoinGapMs = 500;
        private const int JoinLongestHours = 6;

        private void JoinTickedRecordings()
        {
            List<Recording> list = recordingRows.FindAll(r => ticked.Contains(r.File));
            if (list.Count < 2)
            {
                return;
            }
            list.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));
            long ms = 0;
            foreach (Recording r in list)
            {
                ms += r.Ms + JoinGapMs;
            }
            if (ms > JoinLongestHours * 3600000L)
            {
                MessageBox.Show(this, "Together they are more than " + JoinLongestHours.ToString(CultureInfo.InvariantCulture) +
                                " hours long, too long for one file. Select fewer.", "Too long to join", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string name = System.IO.Path.GetFileNameWithoutExtension(list[0].File) + " (" + list.Count.ToString(CultureInfo.InvariantCulture) + " joined)";
            SaveSoundCopy(list, "Download the " + list.Count.ToString(CultureInfo.InvariantCulture) + " selected recordings as one file", name,
                          "The " + list.Count.ToString(CultureInfo.InvariantCulture) + " selected recordings joined and");
        }

        // The recordings, one or several joined, saved where the person picks
        // as WAV or MP3 (Download as, or the type picked in the dialog). One
        // as WAV is its file copied as it is.
        private void SaveSoundCopy(List<Recording> list, string title, string name, string said)
        {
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
                Title = title,
                Filter = "WAV sound file (*.wav)|*.wav|MP3 sound file, smaller (*.mp3)|*.mp3",
                FilterIndex = settings.DownloadMp3 ? 2 : 1,
                FileName = name,
                AddExtension = true,
                DefaultExt = settings.DownloadMp3 ? "mp3" : "wav",
                InitialDirectory = start,
                OverwritePrompt = true,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                // The type picked, unless the name typed says otherwise.
                string ending = System.IO.Path.GetExtension(dialog.FileName).ToLowerInvariant();
                bool mp3 = (ending == ".mp3") || (ending != ".wav" && dialog.FilterIndex == 2);
                string to = System.IO.Path.GetFullPath(dialog.FileName);
                bool onItself = list.Exists(r => string.Equals(System.IO.Path.GetFullPath(recordings.PathOf(r)), to, StringComparison.OrdinalIgnoreCase));
                Cursor = Cursors.WaitCursor;
                try
                {
                    if (list.Count == 1 && !mp3)
                    {
                        if (!onItself)
                        {
                            System.IO.File.Copy(recordings.PathOf(list[0]), dialog.FileName, true);
                        }
                    }
                    else
                    {
                        if (onItself)
                        {
                            throw new System.IO.IOException("that is one of the recordings. Pick another name or folder");
                        }
                        var parts = new List<short[]>();
                        foreach (Recording r in list)
                        {
                            string problem;
                            short[] samples = Wav.Read(recordings.PathOf(r), out problem);
                            if (samples == null)
                            {
                                throw new System.IO.IOException((list.Count == 1) ? problem
                                    : "the recording from " + WhenText(r.StartUtc).Trim() + " could not be read (" + problem + ")");
                            }
                            parts.Add(samples);
                        }
                        short[] sound = (parts.Count == 1) ? parts[0] : Wav.Join(parts, JoinGapMs);
                        if (mp3)
                        {
                            string problem = Mp3File.Write(dialog.FileName, sound);
                            if (problem != null)
                            {
                                throw new System.IO.IOException(problem);
                            }
                        }
                        else
                        {
                            System.IO.File.Delete(dialog.FileName);   // replacing it was agreed to in the dialog
                            Wav.Write(dialog.FileName, sound, sound.Length);
                        }
                    }
                }
                catch (Exception e)
                {
                    Cursor = Cursors.Default;
                    MessageBox.Show(this, "It could not be saved: " + e.Message, "Not saved", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
                if (settings.DownloadMp3 != mp3)             // a type picked in the dialog: the bar follows it
                {
                    settings.DownloadMp3 = mp3;
                    downloadAsChoice.Choose(mp3 ? 1 : 0);
                    SaveSettings();
                }
                downloadFolder = System.IO.Path.GetDirectoryName(dialog.FileName);
                AddDetail(said + " saved as " + dialog.FileName + ".");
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
            bool fromCross = key == crossClip;   // played on the Crossband page: on through its own list
            Recording next = (ended != null) ? Beside(fromCross ? CrossInOrder() : ShownInOrder(), ended, 1) : null;
            crossClip = (fromCross && next != null) ? next.File : null;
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

        // SAVE TRANSMISSION on the deck: the transmission going now, or the
        // one just heard, kept whatever Shortest and Skip APRS say, with
        // recording off as well.
        private void OnSaveTransmission()
        {
            worker?.SaveTransmission();
            AddDetail("SAVE TRANSMISSION: the transmission is kept, whatever Shortest and Skip APRS say.");
        }

        // The recorder told the three settings it works by.
        private void TellRecorder()
        {
            // Through the crossband everybody is recorded, however short.
            bool cross = CrossRecording;
            worker?.Record(settings.Record || cross, settings.RecordSkipPackets && !cross, (cross ? ShortestChoicesSeconds[0] : settings.RecordShortestSeconds) * 1000);
        }

        private void ShowDeckKnobTip()
        {
            int v = deck.Knob.Value;
            string level = (v <= 0) ? "Off" : v.ToString(CultureInfo.InvariantCulture) + " of " + SoundShaper.VolumeMax.ToString(CultureInfo.InvariantCulture);
            deckTips.SetToolTip(deck.Knob, "Volume of the recordings played here: " + level + ".\nDrag up or down, or turn the mouse wheel over it.");
        }

        // Twenty-five times a second, from the clock of the lights: the deck,
        // the REC flag on the band's display, on the tab the REC badge while
        // recording and a red dot while recording is on and waiting for the
        // squelch to open, and a recording that would not play.
        private void ShowAudio(LinkSnapshot s, bool connected)
        {
            if (deck == null)
            {
                return;
            }
            bool armed = (settings.Record || CrossRecording) && connected && s.Radio.KnowsSound;
            header.SetRecordOn(armed);
            string badge = (connected && s.RecordingNow) ? "REC" : (armed ? HeaderTab.Dot : ""); // no count
            if (badge != audioBadge)
            {
                audioBadge = badge;
                SetBadge(audioPage, badge, (badge.Length > 0) ? Tone.Red : Tone.None);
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
                crossView?.Invalidate();
            }
            FollowRadio(s, connected);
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
                Save = connected ? s.Save : SaveState.None,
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
            else if (connected && s.HeldNow)
            {
                v.Live = true;
                v.Name = s.RecordingChannel;
                v.Hz = s.RecordingHz;
                v.Mode = s.Radio.ModeText;
                v.LengthMs = s.RecordingMs;
                v.LevelDb = s.RecordingLevelDb;
                v.PeakDb = s.RecordingPeakDb;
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
