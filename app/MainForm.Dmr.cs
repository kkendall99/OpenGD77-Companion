// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Who is talking on DMR (docs/DMR-whos-talking.md; firmware v1.9, link 14).
// The DMR page: one row for each time a station talked (each press of their
// PTT), the newest at the top; the station talking now is the top row,
// marked TALKING, its length counting. Over it a strip with the search (each
// word typed looked for in the callsign, name, place, talk group, channel
// and ID), the talk group shown, how many there are, Save List and Delete
// selected. Play on a row whose call was recorded plays the recording, QRZ
// opens the caller's page on qrz.com, a heading sorts, a double-click opens
// the caller's window (CallerForm.cs). The calls are kept in dmr.log by the
// link's thread (core/DmrCalls.cs); names are looked up in RadioID.net's list
// each time a row is shown (core/DmrIds.cs, app/DmrIdFetcher.cs), so a list
// fetched later names the old rows too.
//
// Also here: the caller on the radio's display (RadioDisplay.Caller), and
// the Settings page's DMR group.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private enum DmrColumn { Tick, Time, Callsign, Name, From, TalkGroup, Channel, Slot, Length, Signal, Play, Text, Qrz }

        private const string DmrAllTalkGroups = "All";
        private const string DmrPrivateCalls = "Private calls";

        private Panel dmrPage;
        private Panel dmrBar;
        private DataList dmrView;
        private DmrCallList dmrCalls;
        private DmrIds dmrIds;
        private Segmented dmrTextForm;
        private TickLabel dmrReceiptTick;
        private TickLabel dmrOthersTick;
        private DmrIdFetcher dmrFetcher;
        private InputBox dmrSearch;
        private TextLabel dmrTalkGroupLabel;
        private ChoiceButton dmrTalkGroup;
        private TextLabel dmrCount;
        private FlatButton dmrSave;
        private FlatButton dmrDelete;
        private List<DmrCall> dmrRows = new List<DmrCall>();     // as shown
        private DmrCall dmrTalking;                                // the call going now, as the link last said; null for none
        private long dmrTalkingShownAt;
        private DmrColumn dmrSort = DmrColumn.Time;
        private bool dmrSortDown = true;
        private bool dmrStale;
        private bool dmrOldFirmware;                               // connected to firmware that does not say who is talking
        private readonly HashSet<string> dmrTicked = new HashSet<string>(StringComparer.Ordinal);   // the keys of the calls ticked
        private string dmrTickAnchor;
        private List<string> dmrTalkGroupKeys = new List<string>();  // the filter's choices after All: "tg:3104", "pc"
        private string dmrTalkGroupWanted = "";                    // the choice made: "" for All
        private readonly Dictionary<string, Recording> dmrRecordingOf = new Dictionary<string, Recording>(StringComparer.Ordinal);   // a call's key: its recording
        private List<RadioTgList> dmrTgLists;                      // the radio's TG lists as last listed, for talk groups' names
        private bool dmrTgListsAsked;
        private string dmrShownKey;                                // the call the display was last told of, and its name
        private readonly Dictionary<int, CallerForm> callerForms = new Dictionary<int, CallerForm>();
        private TickLabel dmrLookUpTick;
        private TextLabel dmrListState;
        private FlatButton dmrFetchNow;

        private Panel BuildDmrPage()
        {
            dmrPage = NewPage();
            dmrPage.Padding = new Padding(S(10));
            dmrCalls = new DmrCallList(Program.DataFolder);
            dmrIds = new DmrIds(Program.DataFolder);
            var tips = new ToolTip();

            // The strip over the list.
            dmrBar = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            dmrBar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, dmrBar.Height - Theme.EdgeWidth, dmrBar.Width);
            dmrSearch = new InputBox { Icon = Glyph.Search, Cue = "Search the calls", Width = S(240), Height = StripKey, EscapeClears = true };
            dmrSearch.Box.TextChanged += (s, e) => RefreshDmrNow();
            tips.SetToolTip(dmrSearch.Box, "Each word typed is looked for in the callsign, name, place, talk group, channel and DMR ID");
            dmrTalkGroupLabel = Words.Line("Talk group", Theme.SmallBold, Theme.Text);
            dmrTalkGroupLabel.Width = Theme.Measure(dmrTalkGroupLabel.Text, Theme.SmallBold).Width + S(4);
            dmrTalkGroup = new ChoiceButton { AccessibleName = "Show the calls on the talk group", Compact = true, RuleAfter = 0 };
            dmrTalkGroup.SetChoices(new[] { DmrAllTalkGroups }, 0);
            dmrTalkGroup.Width = Math.Max(dmrTalkGroup.Width, S(160));
            dmrTalkGroup.SelectedIndexChanged += (s, e) =>
            {
                int i = dmrTalkGroup.SelectedIndex;
                dmrTalkGroupWanted = (i > 0 && i - 1 < dmrTalkGroupKeys.Count) ? dmrTalkGroupKeys[i - 1] : "";
                RefreshDmrNow();
            };
            tips.SetToolTip(dmrTalkGroupLabel, "Show the calls on one talk group only. All shows them all again.");
            dmrCount = Words.Line("", Theme.Small, Theme.TextSoft);
            dmrSave = new FlatButton { Text = "Save List", Icon = Glyph.Download, Height = StripKey, Compact = true, AccessibleName = "Save the list as a CSV file" };
            dmrSave.FitWidth();
            dmrSave.Click += (s, e) => SaveDmrCsv();
            tips.SetToolTip(dmrSave, "Save the calls shown as a CSV file, for Excel");
            dmrDelete = new FlatButton { Text = "Delete selected", Icon = Glyph.Trash, Enabled = false, Height = StripKey, Compact = true };
            dmrDelete.FitWidth();
            dmrDelete.Click += (s, e) => DeleteTickedDmrCalls();
            tips.SetToolTip(dmrDelete, "Delete every call ticked in the list below.\nTick the box in the heading to tick them all.");
            dmrBar.Resize += (s, e) => PlaceDmrBar();
            dmrBar.Controls.Add(dmrSearch);
            dmrBar.Controls.Add(dmrTalkGroupLabel);
            dmrBar.Controls.Add(dmrTalkGroup);
            dmrBar.Controls.Add(dmrCount);
            dmrBar.Controls.Add(dmrSave);
            dmrBar.Controls.Add(dmrDelete);
            TabOrder(dmrSearch, dmrTalkGroup, dmrSave, dmrDelete);

            Card card = FillCard();
            dmrView = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "DMR calls heard",
                EmptyGlyph = Glyph.Person,
                RowHeight = S(34),
            };
            ListColumn tick = dmrView.Add("", S(40));
            tick.Keep = tick.Tick = true;
            tick.Tip = "Tick to select it, then Delete selected above.\nShift+click ticks every one from the last box clicked.";
            tick.HeadTip = "Select all: tick every call in the list";
            dmrView.HeadingTick = () => (dmrTicked.Count == 0) ? CheckState.Unchecked
                                      : (dmrTicked.Count >= dmrRows.Count) ? CheckState.Checked : CheckState.Indeterminate;
            dmrView.Add("Time", S(110), sortable: true).Keep = true;
            dmrView.Add("Callsign", S(110), sortable: true).Keep = true;
            dmrView.Add("Name", S(120), sortable: true);
            dmrView.Add("From", S(200), sortable: true);
            dmrView.Add("Talk group", S(150), sortable: true);
            dmrView.Add("Channel", S(140), fill: true, sortable: true);
            dmrView.Add("TS", S(50), sortable: true);
            dmrView.Add("Length", S(80), right: true, sortable: true);
            dmrView.Add("Signal", S(150), sortable: true);
            ListColumn play = dmrView.Add("Play", S(60));
            play.Keep = play.Button = true;
            play.Tip = "Play the recording of this call";
            ListColumn text = dmrView.Add("Text", S(60));
            text.Keep = text.Button = true;
            text.Tip = "Send the caller a text message";
            ListColumn qrz = dmrView.Add("QRZ", S(64));
            qrz.Keep = qrz.Button = true;
            qrz.Tip = "Open the caller's page on qrz.com";
            dmrView.CellAt = DmrCell;
            dmrView.LookAt = row =>
            {
                DmrCall c = DmrCallAt(row);
                return new RowLook { Tone = (c != null && c.Going) ? Tone.Green : Tone.None };
            };
            dmrView.CellClicked += (row, column) =>
            {
                DmrCall c = DmrCallAt(row);
                if (column == (int)DmrColumn.Tick)
                {
                    TickDmrCall(row, (ModifierKeys & Keys.Shift) != 0);
                }
                else if (column == (int)DmrColumn.Play)
                {
                    PlayDmrCall(c);
                }
                else if (column == (int)DmrColumn.Text && c != null)
                {
                    StartDmrMessageTo(c.Id);
                }
                else if (column == (int)DmrColumn.Qrz)
                {
                    OpenDmrQrz(c);
                }
            };
            dmrView.HeadingClicked += column =>
            {
                var c = (DmrColumn)column;
                if (c == DmrColumn.Tick)
                {
                    TickAllDmrCalls();
                    return;
                }
                if (c == dmrSort)
                {
                    dmrSortDown = !dmrSortDown;
                }
                else
                {
                    dmrSort = c;
                    dmrSortDown = true;
                }
                RefreshDmrNow();
            };
            dmrView.MouseLeave += (s, e) =>
            {
                if (dmrStale)
                {
                    RefreshDmrNow();
                }
            };
            dmrView.RowActivated += row => ShowCaller(DmrCallAt(row));
            dmrView.RowDelete += row =>
            {
                if (dmrTicked.Count == 0)
                {
                    DmrCall c = DmrCallAt(row);
                    if (c != null && !c.Going)
                    {
                        dmrTicked.Add(c.Key);
                    }
                }
                DeleteTickedDmrCalls();
            };

            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Show everything known of the caller", () => ShowCaller(SelectedDmrCall()));
            ToolStripItem playIt = Menus.Add(menu, "Play the recording", () => PlayDmrCall(SelectedDmrCall()));
            Menus.Add(menu, "Send the caller a text message", () =>
            {
                DmrCall c = SelectedDmrCall();
                if (c != null)
                {
                    StartDmrMessageTo(c.Id);
                }
            });
            ToolStripItem tuneIt = Menus.Add(menu, "Tune the radio to this call", () => PutRadioOnDmrCall(SelectedDmrCall(), false, null));
            ToolStripItem tuneTextIt = Menus.Add(menu, "Tune the radio to this call, then send the caller a text message", () => PutRadioOnDmrCall(SelectedDmrCall(), true, null));
            ToolStripItem qrzIt = Menus.Add(menu, "Open the caller's page on qrz.com", () => OpenDmrQrz(SelectedDmrCall()));
            Menus.Add(menu, "Copy the caller's DMR ID", () =>
            {
                DmrCall c = SelectedDmrCall();
                if (c != null)
                {
                    CopyText(c.Id.ToString(CultureInfo.InvariantCulture));
                }
            });
            ToolStripItem deleteAll = Menus.Add(menu, "Delete the selected", DeleteTickedDmrCalls);
            menu.Opening += (s, e) =>
            {
                DmrCall c = SelectedDmrCall();
                e.Cancel = c == null;
                if (c != null)
                {
                    playIt.Visible = RecordingOfCall(c) != null;
                    qrzIt.Visible = DmrQrzCallsign(c) != null;
                    // Where the radio would go: its channel, time slot and talk group.
                    string where = ((c.Channel.Length > 0) ? c.Channel : RadioSettings.FrequencyText(c.FrequencyHz) + " MHz") +
                                   ((c.Slot > 0) ? ", TS " + c.Slot.ToString(CultureInfo.InvariantCulture) : "") + (c.Private ? "" : ", " + DmrTalkGroupOf(c));
                    tuneIt.Text = "Tune the radio to this call: " + where;
                    tuneIt.Visible = tuneTextIt.Visible = c.FrequencyHz > 0;
                }
                deleteAll.Visible = dmrTicked.Count > 0;
                deleteAll.Text = "Delete the " + Count(dmrTicked.Count, "selected call", "selected calls");
            };
            dmrView.ContextMenuStrip = menu;
            card.Controls.Add(dmrView);
            card.Controls.Add(dmrBar);
            TabOrder(dmrBar, dmrView);
            dmrPage.Controls.Add(card);
            pageFocus[dmrPage] = dmrView;

            string problem = dmrCalls.Load();
            if (problem != null)
            {
                AddDetail("The list of DMR calls could not be read: " + problem);
            }
            dmrFetcher = new DmrIdFetcher(dmrIds, this, settings.DmrLookUpNames, settings.DmrIdsCheckedUtc);
            dmrFetcher.Loaded += () =>
            {
                ShowDmrListState();
                RefreshDmr();
                dmrShownKey = null; // the display names the caller again
            };
            dmrFetcher.Fetched += OnDmrIdsFetched;
            RefreshDmrNow();
            return dmrPage;
        }

        // From Begin, once the window can be posted to.
        private void StartDmr()
        {
            dmrFetcher.Start();
            worker.NamesFinished += OnNamesFinished;
            worker.DmrCallBegan += OnDmrCallBegan;
            worker.DmrCallChanged += OnDmrCallChanged;
            worker.DmrCallEnded += OnDmrCallEnded;
            worker.TgListsListed += list =>
            {
                if (list != null)
                {
                    dmrTgLists = list;
                    RefreshDmr();
                    dmrShownKey = null;
                }
            };
        }

        private void EndDmr()
        {
            dmrFetcher?.Dispose();
            foreach (CallerForm f in new List<CallerForm>(callerForms.Values))
            {
                f.Close();
            }
        }

        private void PlaceDmrBar()
        {
            if (dmrBar == null)
            {
                return;
            }
            int pad = StripPad, y = (StripHigh - StripKey) / 2;
            dmrDelete.Location = new Point(dmrBar.Width - pad - dmrDelete.Width, y);
            dmrSave.Location = new Point(dmrDelete.Left - S(6) - dmrSave.Width, y);
            int search = Math.Max(S(140), Math.Min(S(240), dmrSave.Left - pad - S(16) * 3 - dmrTalkGroupLabel.Width - S(8) - dmrTalkGroup.Width - S(110)));
            dmrSearch.SetBounds(pad, y, search, StripKey);
            dmrTalkGroupLabel.SetBounds(dmrSearch.Right + S(16), y, dmrTalkGroupLabel.Width, StripKey);
            dmrTalkGroup.Location = new Point(dmrTalkGroupLabel.Right + S(8), y);
            int countLeft = dmrTalkGroup.Right + S(16);
            dmrCount.SetBounds(countLeft, y, Math.Max(0, dmrSave.Left - S(16) - countLeft), StripKey);
        }

        // ------------------------------------------------------------------
        // Names

        // What the names list says of an ID; null when it says nothing, or
        // the person has turned the looking up off.
        private DmrIdRecord DmrFind(int id)
        {
            return (settings.DmrLookUpNames && dmrIds != null) ? dmrIds.Find(id) : null;
        }

        // The radio's own name for a talk group, from its TG lists as last
        // listed; "" when it has none.
        private string DmrTgName(int number)
        {
            if (dmrTgLists != null)
            {
                foreach (RadioTgList t in dmrTgLists)
                {
                    TalkGroup found = t.TalkGroups.Find(m => m.Number == number && m.Name.Length > 0);
                    if (found != null)
                    {
                        return found.Name;
                    }
                }
            }
            return "";
        }

        private string DmrTalkGroupOf(DmrCall c)
        {
            return DmrNaming.CallTalkGroup(c, c.Private ? "" : DmrTgName(c.To));
        }

        // ------------------------------------------------------------------
        // The list

        private Cell DmrCell(int row, int column)
        {
            DmrCall c = DmrCallAt(row);
            if (c == null)
            {
                return default(Cell);
            }
            DmrIdRecord known = DmrFind(c.Id);
            switch ((DmrColumn)column)
            {
                case DmrColumn.Tick:
                    return c.Going ? default(Cell) : new Cell { Ticked = dmrTicked.Contains(c.Key) };
                case DmrColumn.Time:
                    return c.Going ? new Cell { Text = "TALKING", Tag = Tone.Green } : new Cell { Text = WhenText(c.StartUtc), Soft = true };
                case DmrColumn.Callsign:
                    {
                        string call = DmrNaming.Callsign(known, c.RadioName);
                        return new Cell { Text = (call.Length > 0) ? call : DmrNaming.IdText(c.Id), Bold = true };
                    }
                case DmrColumn.Name:
                    return new Cell { Text = DmrNaming.Name(known, c.RadioName) };
                case DmrColumn.From:
                    return new Cell { Text = DmrNaming.From(known), Soft = true };
                case DmrColumn.TalkGroup:
                    return new Cell { Text = DmrTalkGroupOf(c), Tag = c.Private ? Tone.Amber : Tone.Teal };
                case DmrColumn.Channel:
                    return new Cell { Text = c.Channel, Soft = true };
                case DmrColumn.Slot:
                    return new Cell { Text = (c.Slot > 0) ? c.Slot.ToString(CultureInfo.InvariantCulture) : "", Soft = true };
                case DmrColumn.Length:
                    return new Cell { Text = Recording.LengthText(c.Ms), Bold = c.Going };
                case DmrColumn.Signal:
                    return new Cell { Text = c.HasSignal ? RadioMeter.SText(c.Dbm) + "  " + c.Dbm.ToString(CultureInfo.InvariantCulture) + " dBm" : "", Soft = true };
                case DmrColumn.Play:
                    {
                        Recording r = c.Going ? null : RecordingOfCall(c);
                        if (r == null)
                        {
                            return default(Cell);
                        }
                        bool playing = playingKey == r.File && worker != null && worker.Snapshot() != null && worker.Snapshot().ClipPlaying;
                        return new Cell { Chip = playing ? Glyph.Pause : Glyph.Play, ChipTone = playing ? Tone.Lit : Tone.Grey, Bare = true };
                    }
                case DmrColumn.Text:
                    return new Cell { Chip = Glyph.Chat, ChipTone = Tone.Grey, Bare = true };
                default:
                    return (DmrQrzCallsign(c) != null) ? new Cell { Text = "QRZ", Tag = Tone.Blue } : default(Cell);
            }
        }

        private DmrCall DmrCallAt(int row)
        {
            return (row >= 0 && row < dmrRows.Count) ? dmrRows[row] : null;
        }

        private DmrCall SelectedDmrCall()
        {
            return (dmrView == null) ? null : DmrCallAt(dmrView.SelectedIndex);
        }

        private void RefreshDmr()
        {
            if (dmrView == null)
            {
                return;
            }
            if (Holding(dmrView))
            {
                dmrStale = true;
                return;
            }
            RefreshDmrNow();
        }

        private void RefreshDmrNow()
        {
            if (dmrView == null)
            {
                return;
            }
            dmrStale = false;
            DmrCall picked = SelectedDmrCall();
            List<DmrCall> all = dmrCalls.Items;
            if (dmrTalking != null)
            {
                all.Insert(0, dmrTalking);
            }
            RefreshDmrTalkGroups(all);
            string typed = dmrSearch.Text.Trim();
            var rows = new List<DmrCall>();
            foreach (DmrCall c in all)
            {
                if (DmrFilterShows(c) && (typed.Length == 0 || DmrNaming.Matches(DmrNaming.SearchText(c, DmrFind(c.Id), c.Private ? "" : DmrTgName(c.To)), typed)))
                {
                    rows.Add(c);
                }
            }
            Comparison<DmrCall> order;
            switch (dmrSort)
            {
                case DmrColumn.Callsign:
                    order = (a, b) => string.Compare(DmrSortName(a), DmrSortName(b), StringComparison.OrdinalIgnoreCase);
                    break;
                case DmrColumn.Name:
                    order = (a, b) => string.Compare(DmrNaming.Name(DmrFind(a.Id), a.RadioName), DmrNaming.Name(DmrFind(b.Id), b.RadioName), StringComparison.OrdinalIgnoreCase);
                    break;
                case DmrColumn.From:
                    order = (a, b) => string.Compare(DmrNaming.From(DmrFind(a.Id)), DmrNaming.From(DmrFind(b.Id)), StringComparison.OrdinalIgnoreCase);
                    break;
                case DmrColumn.TalkGroup:
                    order = (a, b) => string.Compare(DmrTalkGroupOf(a), DmrTalkGroupOf(b), StringComparison.OrdinalIgnoreCase);
                    break;
                case DmrColumn.Channel:
                    order = (a, b) => string.Compare(a.Channel, b.Channel, StringComparison.OrdinalIgnoreCase);
                    break;
                case DmrColumn.Slot:
                    order = (a, b) => a.Slot.CompareTo(b.Slot);
                    break;
                case DmrColumn.Length:
                    order = (a, b) => b.Ms.CompareTo(a.Ms);
                    break;
                case DmrColumn.Signal:
                    order = (a, b) => b.Dbm.CompareTo(a.Dbm);
                    break;
                default:
                    order = (a, b) => b.StartUtc.CompareTo(a.StartUtc);
                    break;
            }
            bool down = dmrSortDown;
            rows.Sort((a, b) =>
            {
                int c = order(a, b);
                if (!down)
                {
                    c = -c;
                }
                return (c != 0) ? c : b.StartUtc.CompareTo(a.StartUtc);
            });
            dmrRows = rows;

            // Only what is shown stays ticked: nothing out of sight is deleted.
            var shown = new HashSet<string>(StringComparer.Ordinal);
            foreach (DmrCall c in rows)
            {
                if (!c.Going)
                {
                    shown.Add(c.Key);
                }
            }
            dmrTicked.IntersectWith(shown);
            MatchDmrRecordings(rows);

            dmrView.SortColumn = (int)dmrSort;
            dmrView.SortDown = dmrSortDown;
            dmrView.RowCount = rows.Count;
            dmrView.SelectedIndex = (picked == null) ? -1 : rows.FindIndex(c => c.Key == picked.Key);
            dmrView.Reload();
            if (all.Count > 0 && rows.Count == 0)
            {
                dmrView.EmptyText = "No calls match. Clear the search, or pick All talk groups, to see all " + Count(all.Count, "call", "calls") + ".";
            }
            else if (dmrOldFirmware)
            {
                dmrView.EmptyText = "Showing who is talking needs newer firmware on the radio: " + Connection.FirmwareForCalls + ".";
            }
            else
            {
                dmrView.EmptyText = "No DMR calls heard yet. Each time a station talks on a DMR channel the radio is on, a row appears here.";
            }
            ShowDmrTicked();
        }

        private string DmrSortName(DmrCall c)
        {
            string call = DmrNaming.Callsign(DmrFind(c.Id), c.RadioName);
            return (call.Length > 0) ? call : "~" + c.Id.ToString("D8", CultureInfo.InvariantCulture); // the IDs after the callsigns
        }

        private static string DmrTalkGroupKey(DmrCall c)
        {
            return c.Private ? "pc" : "tg:" + c.To.ToString(CultureInfo.InvariantCulture);
        }

        private bool DmrFilterShows(DmrCall c)
        {
            return dmrTalkGroupWanted.Length == 0 || DmrTalkGroupKey(c) == dmrTalkGroupWanted;
        }

        // The filter's menu: All, the talk groups in the calls A to Z, then
        // Private calls when there are any.
        private void RefreshDmrTalkGroups(List<DmrCall> all)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            bool privates = false;
            foreach (DmrCall c in all)
            {
                if (c.Private)
                {
                    privates = true;
                }
                else if (!names.ContainsKey(DmrTalkGroupKey(c)))
                {
                    names[DmrTalkGroupKey(c)] = DmrNaming.TalkGroup(c.To, DmrTgName(c.To));
                }
            }
            var keys = new List<string>(names.Keys);
            keys.Sort((a, b) => string.Compare(names[a], names[b], StringComparison.OrdinalIgnoreCase));
            if (privates)
            {
                keys.Add("pc");
                names["pc"] = DmrPrivateCalls;
            }
            if (dmrTalkGroupWanted.Length > 0 && !keys.Contains(dmrTalkGroupWanted))
            {
                dmrTalkGroupWanted = ""; // its calls are all deleted
            }
            int at = (dmrTalkGroupWanted.Length == 0) ? 0 : keys.IndexOf(dmrTalkGroupWanted) + 1;
            var text = new List<string> { DmrAllTalkGroups };
            foreach (string k in keys)
            {
                text.Add(names[k]);
            }
            bool same = keys.Count == dmrTalkGroupKeys.Count && dmrTalkGroup.Count == text.Count;
            for (int i = 0; same && i < keys.Count; i++)
            {
                same = keys[i] == dmrTalkGroupKeys[i] && dmrTalkGroup.TextAt(i + 1) == text[i + 1];
            }
            if (same)
            {
                dmrTalkGroup.Choose(at);
                return;
            }
            dmrTalkGroupKeys = keys;
            dmrTalkGroup.SetChoices(text.ToArray(), at);
            dmrTalkGroup.Width = Math.Max(dmrTalkGroup.Width, S(160));
            PlaceDmrBar();
        }

        // How many there are and how many are ticked, and the key that deletes them.
        private void ShowDmrTicked()
        {
            int all = dmrCalls.Count + ((dmrTalking != null) ? 1 : 0);
            int shown = dmrRows.Count;
            string text = (shown == all) ? Count(all, "call", "calls") : shown.ToString(CultureInfo.InvariantCulture) + " of " + Count(all, "call", "calls");
            if (dmrTicked.Count > 0)
            {
                text += ", " + dmrTicked.Count.ToString(CultureInfo.InvariantCulture) + " selected";
            }
            if (dmrOldFirmware)
            {
                text = "Needs firmware " + Connection.FirmwareForCalls;
            }
            dmrCount.Text = text;
            string many = (dmrTicked.Count > 0) ? dmrTicked.Count.ToString(CultureInfo.InvariantCulture) + " selected" : "selected";
            if (dmrDelete.Text != "Delete " + many)
            {
                dmrDelete.Text = "Delete " + many;
                dmrDelete.FitWidth();
                PlaceDmrBar();
            }
            dmrDelete.Enabled = dmrTicked.Count > 0;
            dmrSave.Enabled = shown > 0;
        }

        // ------------------------------------------------------------------
        // Ticking and deleting

        private void TickDmrCall(int row, bool run)
        {
            DmrCall c = DmrCallAt(row);
            if (c == null || c.Going)
            {
                return;
            }
            bool on = !dmrTicked.Contains(c.Key);
            int from = (run && dmrTickAnchor != null) ? dmrRows.FindIndex(x => x.Key == dmrTickAnchor) : -1;
            if (from < 0)
            {
                from = row;
            }
            for (int i = Math.Min(from, row); i <= Math.Max(from, row); i++)
            {
                if (dmrRows[i].Going)
                {
                    continue;
                }
                if (on)
                {
                    dmrTicked.Add(dmrRows[i].Key);
                }
                else
                {
                    dmrTicked.Remove(dmrRows[i].Key);
                }
            }
            dmrTickAnchor = c.Key;
            dmrView.Invalidate();
            ShowDmrTicked();
        }

        private void TickAllDmrCalls()
        {
            int can = dmrRows.FindAll(c => !c.Going).Count;
            if (can == 0)
            {
                return;
            }
            if (dmrTicked.Count >= can)
            {
                dmrTicked.Clear();
            }
            else
            {
                foreach (DmrCall c in dmrRows)
                {
                    if (!c.Going)
                    {
                        dmrTicked.Add(c.Key);
                    }
                }
            }
            dmrTickAnchor = null;
            dmrView.Invalidate();
            ShowDmrTicked();
        }

        private void DeleteTickedDmrCalls()
        {
            List<DmrCall> list = dmrRows.FindAll(c => !c.Going && dmrTicked.Contains(c.Key));
            if (list.Count == 0)
            {
                return;
            }
            string text = (list.Count == 1) ? "Delete the selected call from the list?" : "Delete the " + list.Count.ToString(CultureInfo.InvariantCulture) + " selected calls from the list?";
            if (MessageBox.Show(this, text + "\n\nThey cannot be brought back. Their recordings are kept.", "Delete calls", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            string problem;
            dmrCalls.Delete(list, out problem);
            if (problem != null)
            {
                MessageBox.Show(this, "The list could not be written: " + problem, "Not deleted", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            dmrTicked.Clear();
            dmrTickAnchor = null;
            RefreshDmrNow();
            RefreshCallerForms();
        }

        private void SaveDmrCsv()
        {
            List<DmrCall> rows = dmrRows.FindAll(c => !c.Going);
            SaveCsv("DMR calls", "the " + Count(rows.Count, "call", "calls") + " shown in the list", () => Csv.DmrCalls(rows, DmrFind, DmrTgName));
        }

        // ------------------------------------------------------------------
        // Recordings, QRZ

        // A call's recording: one of the same caller that overlaps it. The
        // recorder labels each DMR recording with the caller (core/Recordings.cs).
        private void MatchDmrRecordings(List<DmrCall> rows)
        {
            dmrRecordingOf.Clear();
            if (recordings == null || rows.Count == 0)
            {
                return;
            }
            var byCaller = new Dictionary<int, List<Recording>>();
            foreach (Recording r in recordings.Items)
            {
                if (r.HasCaller)
                {
                    List<Recording> list;
                    if (!byCaller.TryGetValue(r.CallerId, out list))
                    {
                        byCaller[r.CallerId] = list = new List<Recording>();
                    }
                    list.Add(r);
                }
            }
            foreach (DmrCall c in rows)
            {
                List<Recording> list;
                if (c.Going || !byCaller.TryGetValue(c.Id, out list))
                {
                    continue;
                }
                Recording best = null;
                double most = 0;
                DateTime from = c.StartUtc.AddSeconds(-2), to = c.EndUtc.AddSeconds(2);
                foreach (Recording r in list)
                {
                    DateTime rEnd = r.StartUtc.AddMilliseconds(r.Ms);
                    double overlap = (Min(rEnd, to) - Max(r.StartUtc, from)).TotalMilliseconds;
                    if (overlap > most)
                    {
                        most = overlap;
                        best = r;
                    }
                }
                if (best != null)
                {
                    dmrRecordingOf[c.Key] = best;
                }
            }
        }

        private static DateTime Min(DateTime a, DateTime b)
        {
            return (a < b) ? a : b;
        }

        private static DateTime Max(DateTime a, DateTime b)
        {
            return (a > b) ? a : b;
        }

        private Recording RecordingOfCall(DmrCall c)
        {
            Recording r;
            return (c != null && dmrRecordingOf.TryGetValue(c.Key, out r)) ? r : null;
        }

        // Play, or pause the call's recording when it is the one playing.
        private void PlayDmrCall(DmrCall c)
        {
            Recording r = RecordingOfCall(c);
            if (r == null || worker == null)
            {
                return;
            }
            LinkSnapshot s = worker.Snapshot();
            if (s != null && s.ClipKey == r.File && s.ClipPlaying)
            {
                worker.PauseClip();
            }
            else
            {
                PlayRecording(r, 0);
            }
            dmrView.Invalidate();
        }

        private string DmrQrzCallsign(DmrCall c)
        {
            if (c == null)
            {
                return null;
            }
            string call = DmrNaming.Callsign(DmrFind(c.Id), c.RadioName);
            return (call.Length > 0) ? Qrz.Callsign(call) : null;
        }

        private void OpenDmrQrz(DmrCall c)
        {
            string call = DmrQrzCallsign(c);
            if (call != null)
            {
                OpenQrz(call);
            }
        }

        // ------------------------------------------------------------------
        // Calls as the link tells them

        private void OnDmrCallBegan(DmrCall c)
        {
            dmrTalking = c;
            dmrTalkingShownAt = Clock.Now;
            AskDmrTgLists();
            RefreshDmr();
            RefreshCallerForm(c.Id);
        }

        private void OnDmrCallChanged(DmrCall c)
        {
            dmrTalking = c;
            RefreshDmr();
            RefreshCallerForm(c.Id);
        }

        private void OnDmrCallEnded(DmrCall c)
        {
            if (dmrTalking != null && dmrTalking.Key == c.Key)
            {
                dmrTalking = null;
            }
            string problem = dmrCalls.Add(c);
            if (problem != null)
            {
                AddDetail("The oldest DMR calls could not be let go from " + DmrCallList.FileName + ": " + problem);
            }
            RefreshDmr();
            RefreshCallerForm(c.Id);
        }

        // The radio's names for its talk groups, asked for once a connection,
        // when the first call comes: the talk group's name the radio itself
        // shows is the one a ham knows it by.
        private void AskDmrTgLists()
        {
            if (!dmrTgListsAsked && worker != null && snapshot != null && snapshot.Radio != null && snapshot.Radio.KnowsNew)
            {
                dmrTgListsAsked = true;
                worker.RequestTgLists();
            }
        }

        // From the lights' timer: the call going on the display and the top
        // row, its length counting; older firmware said on the page.
        private void ShowDmr(LinkSnapshot s, bool connected)
        {
            if (!connected)
            {
                dmrTgListsAsked = false;
            }
            bool old = connected && !s.Radio.KnowsCalls;
            if (old != dmrOldFirmware)
            {
                dmrOldFirmware = old;
                RefreshDmrNow();
            }
            ShowRadioTalkGroup(connected ? s.Radio : null);
            DmrCall going = connected ? s.DmrCall : null;
            if (going == null)
            {
                if (dmrShownKey != null)
                {
                    dmrShownKey = null;
                    header.SetCaller(null);
                }
                return;
            }
            string key = going.Key + "|" + going.RadioName;
            if (key != dmrShownKey)
            {
                dmrShownKey = key;
                header.SetCaller(CallerShown(going));
            }
            if (dmrTalking != null && dmrTalking.Key == going.Key && Clock.Now - dmrTalkingShownAt >= 500)
            {
                dmrTalkingShownAt = Clock.Now;
                dmrTalking = going;
                int row = dmrRows.FindIndex(c => c.Going);
                if (row >= 0 && currentPage == dmrPage)
                {
                    dmrRows[row] = going;
                    dmrView.InvalidateRow(row);
                }
            }
        }

        // What the display shows of the caller.
        private DisplayCaller CallerShown(DmrCall c)
        {
            DmrIdRecord known = DmrFind(c.Id);
            var d = new DisplayCaller { Name = DmrNaming.Caller(known, c.RadioName, c.Id) };
            if (c.Private)
            {
                d.TalkGroup = d.TalkGroupShort = "PRIVATE CALL";
            }
            else
            {
                string name = DmrNaming.TalkGroupName(c.To, DmrTgName(c.To));
                string number = "TG " + c.To.ToString(CultureInfo.InvariantCulture);
                d.TalkGroup = name.StartsWith("TG ", StringComparison.Ordinal) ? name : "TG " + name;
                d.TalkGroupShort = number;
            }
            string from = DmrNaming.From(known);
            if (from.Length > 0)
            {
                d.From = "FROM " + from;
                d.FromShort = (known.City.Length > 0) ? "FROM " + known.City : d.From;
            }
            return d;
        }

        // ------------------------------------------------------------------
        // The caller's window

        private void ShowCaller(DmrCall c)
        {
            if (c == null)
            {
                return;
            }
            CallerForm f;
            if (!callerForms.TryGetValue(c.Id, out f) || f.IsDisposed)
            {
                f = new CallerForm(c.Id, scale);
                f.PlayAsked += PlayDmrCall;
                f.QrzAsked += call => OpenQrz(call);
                f.TextAsked += StartDmrMessageTo;
                CallerForm asker = f;
                f.TuneTextAsked += last => PutRadioOnDmrCall(last, true, asker);
                int id = c.Id;
                f.FormClosed += (s, e) => callerForms.Remove(id);
                callerForms[id] = f;
                FillCallerForm(f);
                Rectangle area = Screen.FromControl(this).WorkingArea;
                int step = S(30) * (callerForms.Count - 1) % S(240);
                int x = Left + (Width - f.Width) / 2 + step;
                int y = Top + (Height - f.Height) / 2 + step;
                f.Location = new Point(Math.Max(area.Left, Math.Min(x, area.Right - f.Width)), Math.Max(area.Top, Math.Min(y, area.Bottom - f.Height)));
                f.Show(this);
            }
            else
            {
                FillCallerForm(f);
                if (f.WindowState == FormWindowState.Minimized)
                {
                    f.WindowState = FormWindowState.Normal;
                }
                f.Activate();
            }
        }

        private void RefreshCallerForm(int id)
        {
            CallerForm f;
            if (callerForms.TryGetValue(id, out f) && !f.IsDisposed)
            {
                FillCallerForm(f);
            }
        }

        private void RefreshCallerForms()
        {
            foreach (CallerForm f in new List<CallerForm>(callerForms.Values))
            {
                if (!f.IsDisposed)
                {
                    FillCallerForm(f);
                }
            }
        }

        private void FillCallerForm(CallerForm f)
        {
            List<DmrCall> calls = dmrCalls.Items.FindAll(c => c.Id == f.Id);
            if (dmrTalking != null && dmrTalking.Id == f.Id)
            {
                calls.Insert(0, dmrTalking);
            }
            MatchDmrRecordingsFor(calls);
            var rows = new List<CallerForm.Row>();
            foreach (DmrCall c in calls)
            {
                rows.Add(new CallerForm.Row { Call = c, TalkGroup = DmrTalkGroupOf(c), Recorded = RecordingOfCall(c) != null });
            }
            DmrIdRecord known = DmrFind(f.Id);
            string radioName = "";
            foreach (DmrCall c in calls)
            {
                if (c.RadioName.Length > 0)
                {
                    radioName = c.RadioName;
                    break;
                }
            }
            f.Fill(known, radioName, rows);
        }

        // The recordings of a caller's calls, for their window, added to
        // those of the rows shown.
        private void MatchDmrRecordingsFor(List<DmrCall> calls)
        {
            var missing = calls.FindAll(c => !dmrRecordingOf.ContainsKey(c.Key));
            if (missing.Count == 0)
            {
                return;
            }
            var kept = new Dictionary<string, Recording>(dmrRecordingOf, StringComparer.Ordinal);
            MatchDmrRecordings(missing);
            foreach (KeyValuePair<string, Recording> k in kept)
            {
                dmrRecordingOf[k.Key] = k.Value;
            }
        }

        // ------------------------------------------------------------------
        // Settings: the names list

        private SettingGroup BuildDmrGroup()
        {
            SettingGroup group = SettingsGroup("DMR");
            dmrLookUpTick = new TickLabel { Text = "Look up callers' names", Font = Theme.Body, Checked = settings.DmrLookUpNames };
            dmrLookUpTick.FitWidth();
            dmrLookUpTick.CheckedChanged += (s, e) => SetDmrLookUp(dmrLookUpTick.Checked);
            settingsTips.SetToolTip(dmrLookUpTick, "Callsigns, names and towns from RadioID.net's list of DMR IDs, kept on this PC");
            dmrListState = Words.Line("", Theme.Body, Theme.Text);
            dmrFetchNow = new FlatButton { Text = "Fetch now", Icon = Glyph.Refresh, Height = StripKey, Compact = true };
            dmrFetchNow.FitWidth();
            dmrFetchNow.Click += (s, e) =>
            {
                dmrFetcher.Fetch();
                ShowDmrListState();
            };
            settingsTips.SetToolTip(dmrFetchNow, "Look for a newer list on RadioID.net now");
            BuildPushKey();
            settingsTips.SetToolTip(dmrPushKey, "Write this list into the radio, for its own display");
            AddSettings(dmrLookUpTick, dmrListState, dmrFetchNow, dmrPushKey, dmrPushState);
            group.Lines.Add(TickLine(dmrLookUpTick));
            group.Lines.Add(NamedLine("Names list", (x, y, right) =>
            {
                Middle(dmrPushKey, right - dmrPushKey.Width, y);
                Middle(dmrFetchNow, dmrPushKey.Left - S(6) - dmrFetchNow.Width, y);
                dmrListState.SetBounds(x, y, Math.Max(0, dmrFetchNow.Left - S(10) - x), SettingWords);
            }));
            group.Lines.Add(NamedLine("In the radio", (x, y, right) => dmrPushState.SetBounds(x, y, Math.Max(0, right - x), SettingWords)));
            group.Lines.Add(NoteLine("Names come from RadioID.net's list of DMR IDs, fetched by itself the first time and then once a week, " +
                                     "and looked up on this PC: no ID is sent anywhere. Without it, callers show as the radio names them. " +
                                     "Push to radio writes the list into the radio, for its own display: several minutes, and the radio restarts. " +
                                     "Showing who is talking needs firmware " + Connection.FirmwareForCalls + "."));

            // Text messages (MainForm.DmrMessages.cs)
            dmrTextForm = new Segmented { Compact = true, AccessibleName = "The form of a text to a station that has never texted" };
            dmrTextForm.SetChoices(new[] { "Motorola and TYT", "DMR Standard", "Short data" }, Math.Max(0, Math.Min(2, settings.DmrTextForm)));
            dmrTextForm.SelectedIndexChanged += (s, e) =>
            {
                settings.DmrTextForm = dmrTextForm.SelectedIndex;
                dmrMessages.NewForm = (DmrTextForm)settings.DmrTextForm;
                SaveSettings();
            };
            settingsTips.SetToolTip(dmrTextForm, "A station that has texted this radio is written to the way it wrote");
            dmrReceiptTick = new TickLabel { Text = "Ask for a receipt", Font = Theme.Body, Checked = settings.DmrAskReceipt };
            dmrReceiptTick.FitWidth();
            dmrReceiptTick.CheckedChanged += (s, e) =>
            {
                settings.DmrAskReceipt = dmrReceiptTick.Checked;
                dmrMessages.AskReceipt = settings.DmrAskReceipt;
                SaveSettings();
            };
            settingsTips.SetToolTip(dmrReceiptTick, "The other radio answers that it has the text, and the message says Delivered");
            dmrOthersTick = new TickLabel { Text = "Show texts between other stations", Font = Theme.Body, Checked = settings.DmrShowOtherTexts };
            dmrOthersTick.FitWidth();
            dmrOthersTick.CheckedChanged += (s, e) =>
            {
                settings.DmrShowOtherTexts = dmrOthersTick.Checked;
                dmrMessages.ShowOthers = settings.DmrShowOtherTexts;
                SaveSettings();
            };
            settingsTips.SetToolTip(dmrOthersTick, "Texts heard on the radio's channel and time slot that are for somebody else, under Other stations on the Messages page");
            AddSettings(dmrTextForm, dmrReceiptTick, dmrOthersTick);
            group.Lines.Add(NamedLine("Text form", (x, y, right) => Middle(dmrTextForm, x, y)));
            group.Lines.Add(TickLine(dmrReceiptTick));
            group.Lines.Add(TickLine(dmrOthersTick));
            group.Lines.Add(NoteLine("The form a text takes to a station that has never texted this radio. Most factory radios read Motorola's. " +
                                     "Texts from other radios are answered with a receipt when they ask, whatever is set here. " +
                                     "Texts between other stations are listed without a sound, and nothing is ever sent in answer to them. " +
                                     "DMR text messages need firmware " + Connection.FirmwareForDmrText + "."));
            ShowDmrListState();
            return group;
        }

        // Look up callers' names, ticked or not (Settings, or the API).
        private void SetDmrLookUp(bool on)
        {
            if (settings.DmrLookUpNames == on)
            {
                return;
            }
            settings.DmrLookUpNames = on;
            SaveSettings();
            dmrFetcher.LookUp = on;
            dmrShownKey = null;
            RefreshDmrNow();
            RefreshCallerForms();
            ShowDmrListState();
        }

        private void ShowDmrListState()
        {
            if (dmrListState == null || dmrIds == null)
            {
                return;
            }
            string text = dmrFetcher.Busy ? "Fetching the list..." : (dmrFetcher.Problem ?? dmrIds.ShortText);
            if (dmrFetcher.Problem != null && !dmrFetcher.Busy && dmrIds.Count > 0)
            {
                text = dmrIds.ShortText + ". " + dmrFetcher.Problem;
            }
            bool wrong = dmrFetcher.Problem != null && !dmrFetcher.Busy;
            dmrListState.Text = text;
            dmrListState.ForeColor = wrong ? Theme.AmberInk : Theme.Text;
            settingsTips.SetToolTip(dmrListState, text);
            dmrPushState.Text = NamesPushText();
            dmrPushState.ForeColor = (namesFailed && !PushingNames) ? Theme.AmberInk : Theme.Text;
            settingsTips.SetToolTip(dmrPushState, dmrPushState.Text);
            dmrFetchNow.Enabled = !dmrFetcher.Busy && !PushingNames;
            string key = PushingNames ? "Stop" : "Push to radio";
            if (dmrPushKey.Text != key)
            {
                dmrPushKey.Icon = PushingNames ? Glyph.Close : Glyph.Radio;
                dmrPushKey.Text = key; // as wide as before
            }
        }

        // ------------------------------------------------------------------
        // The API (docs/api.md)

        private JsonObject ApiDmrCall(DmrCall c)
        {
            Recording r = c.Going ? null : RecordingOfCall(c);
            if (r == null && !c.Going)
            {
                MatchDmrRecordingsFor(new List<DmrCall> { c });
                r = RecordingOfCall(c);
            }
            return DmrJson.Call(c, DmrFind(c.Id), c.Private ? "" : DmrTgName(c.To), (r != null) ? r.File : null);
        }

        // The calls, newest first, the station talking now first: ?limit=,
        // ?before= (those that began before a time), ?search= (as the page's).
        private ApiResponse ApiDmrCalls(ApiRequest r, ApiCall call)
        {
            DateTime before = DateTime.MaxValue;
            string b = r.QueryValue("before");
            if (!string.IsNullOrEmpty(b) &&
                !DateTime.TryParse(b, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out before))
            {
                return ApiResponse.Error(400, "before must be a time like 2026-12-12T15:04:05Z.");
            }
            string search = (r.QueryValue("search") ?? "").Trim();
            int limit = ApiLimit(r, 1000, DmrCallList.MostKept + 1);
            List<DmrCall> all = dmrCalls.Items;
            if (dmrTalking != null)
            {
                all.Insert(0, dmrTalking);
            }
            var list = new List<object>();
            foreach (DmrCall c in all)
            {
                if (list.Count >= limit)
                {
                    break;
                }
                if (c.StartUtc >= before ||
                    (search.Length > 0 && !DmrNaming.Matches(DmrNaming.SearchText(c, DmrFind(c.Id), c.Private ? "" : DmrTgName(c.To)), search)))
                {
                    continue;
                }
                list.Add(ApiDmrCall(c));
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiDeleteDmrCalls(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            var keys = b["keys"] as List<object>;
            if (keys == null || keys.Count == 0)
            {
                return ApiBad("{\"keys\": [\"...\", \"...\"]}, as GET /api/dmr/calls names them.");
            }
            var list = new List<DmrCall>();
            foreach (object k in keys)
            {
                DmrCall c = dmrCalls.Find(k as string);
                if (c == null)
                {
                    return ApiResponse.Error(404, "There is no call " + Convert.ToString(k, CultureInfo.InvariantCulture) + " in the list" +
                                                  ((dmrTalking != null && dmrTalking.Key == (k as string)) ? " yet: it is going on now." : "."));
                }
                if (!list.Contains(c))
                {
                    list.Add(c);
                }
            }
            string problem;
            int gone = dmrCalls.Delete(list, out problem);
            foreach (DmrCall c in list)
            {
                dmrTicked.Remove(c.Key);
            }
            AddDetail("API: " + Count(gone, "DMR call", "DMR calls") + " deleted.");
            RefreshDmrNow();
            RefreshCallerForms();
            return (problem != null) ? ApiResponse.Error(500, "The list could not be written: " + problem) : ApiOk(new JsonObject { { "deleted", gone } });
        }

        private ApiResponse ApiDmrCaller(ApiRequest r, ApiCall call)
        {
            int id;
            if (!int.TryParse(r.Param("id"), NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0 || id > DmrTalker.MaxId)
            {
                return ApiBad("A DMR ID is a number from 1 to 16777215.");
            }
            JsonObject o = DmrJson.Caller(id, DmrFind(id));
            var calls = new List<object>();
            foreach (DmrCall c in dmrCalls.Items)
            {
                if (c.Id == id)
                {
                    calls.Add(c.Key);
                }
            }
            o.Add("talking", dmrTalking != null && dmrTalking.Id == id);
            o.Add("calls", calls);
            return ApiResponse.Json(o);
        }

        private ApiResponse ApiDmrNames(ApiRequest r, ApiCall call)
        {
            return ApiResponse.Json(ApiDmrNamesState());
        }

        private JsonObject ApiDmrNamesState()
        {
            return new JsonObject
            {
                { "lookUp", settings.DmrLookUpNames },
                { "names", dmrIds.Count },
                { "listDate", dmrIds.ListUtc },
                { "text", dmrIds.StateText },
                { "fetching", dmrFetcher.Busy },
                { "problem", dmrFetcher.Problem },
                { "pushing", PushingNames },
                { "pushPercent", namesWriting ? (object)namesPercent : null },
                { "pushSecondsLeft", (namesWriting && namesSecondsLeft >= 0) ? (object)namesSecondsLeft : null },
                { "pushText", NamesPushText() },
                { "lastLookedUtc", (settings.DmrIdsCheckedUtc == DateTime.MinValue) ? null : (object)settings.DmrIdsCheckedUtc },
            };
        }

        private ApiResponse ApiDmrFetch(ApiRequest r, ApiCall call)
        {
            if (PushingNames)
            {
                return ApiResponse.Error(409, "The list is being written into the radio.");
            }
            dmrFetcher.Fetch();
            ShowDmrListState();
            AddDetail("API: a newer DMR names list looked for.");
            return ApiOk(ApiDmrNamesState());
        }

        private void OnDmrIdsFetched(string problem, bool answered)
        {
            if (answered)
            {
                settings.DmrIdsCheckedUtc = DateTime.UtcNow;
                SaveSettings();
            }
            if (problem == null)
            {
                AddDetail("DMR names: " + dmrIds.StateText + ".");
            }
            else
            {
                AddDetail("DMR names: the list could not be fetched: " + problem + ".");
            }
            ShowDmrListState();
            dmrShownKey = null;
            RefreshDmr();
            RefreshCallerForms();
        }
    }
}
