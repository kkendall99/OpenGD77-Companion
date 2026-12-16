// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Heard page: every station heard, one row each, the most recent first.
// A click on a column's heading sorts by it; the search box keeps the rows
// that mention what is typed; a double-click shows everything the station
// sent. Stations not heard for the time chosen on the Settings page are left
// out of the list, not out of the file. A click on a station's Type shows it
// on the map. Save List saves the list as it is shown; Export Callsigns saves
// the callsigns in it, without their SSIDs, each once.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private enum HeardColumn { Station, Packets, Heard, What, Distance, Direction, Through, Details }

        private Panel heardPage;
        private DataList heard;
        private InputBox heardSearch;
        private TextLabel heardCount;
        private List<HeardStation> heardRows = new List<HeardStation>();   // as shown
        private HeardColumn heardSort = HeardColumn.Heard;
        private bool heardSortDown = true;   // the newest, the nearest, A first...
        private bool heardStale;             // changed while held still (Holding)

        private Panel BuildHeardPage()
        {
            heardPage = NewPage();
            heardPage.Padding = new Padding(S(10));

            // The bar over the list: the search box, how many there are; at the
            // right how the last beacon went, Packets (every packet, in a window
            // of its own), Send Beacon and the two to save.
            var top = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            heardTop = top;
            top.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, top.Height - Theme.EdgeWidth, top.Width);
            heardSearch = new InputBox { Icon = Glyph.Search, Cue = "Search the stations", Width = S(240), Height = StripKey, EscapeClears = true };
            heardSearch.Box.TextChanged += (s, e) => RefreshHeardNow();
            heardCount = Words.Line("", Theme.Small, Theme.TextSoft);
            beaconLine = Words.Line("", Theme.Small, Theme.TextSoft);
            beaconLine.AlignRight = true;
            beaconNextLine = Words.Line("", Theme.Small, Theme.TextSoft);
            beaconNextLine.AlignRight = true;
            packetsKey = new FlatButton { Text = "Packets", Icon = Glyph.Stack, Height = StripKey, Compact = true, AccessibleName = "Every packet heard, in a window of its own" };
            packetsKey.FitWidth();
            packetsKey.Click += (s, e) => OpenPackets();
            beaconKey = new FlatButton { Text = "Send Beacon", Icon = Glyph.Pin, Height = StripKey, Compact = true };
            beaconKey.FitWidth();
            beaconKey.Click += (s, e) => OpenBeacon();
            heardCalls = new FlatButton { Text = "Export Callsigns", Icon = Glyph.Person, Height = StripKey, Compact = true, AccessibleName = "Export the callsigns in the list, without their SSIDs, as a CSV file" };
            heardCalls.FitWidth();
            heardCalls.Click += (s, e) => ExportHeardCallsigns();
            heardSave = new FlatButton { Text = "Save List", Icon = Glyph.Download, Height = StripKey, Compact = true, AccessibleName = "Save the list as a CSV file" };
            heardSave.FitWidth();
            heardSave.Click += (s, e) => SaveHeardCsv();
            top.Resize += (s, e) => ArrangeHeardTop();
            top.Controls.Add(heardSearch);
            top.Controls.Add(heardCount);
            top.Controls.Add(beaconLine);
            top.Controls.Add(beaconNextLine);
            top.Controls.Add(packetsKey);
            top.Controls.Add(beaconKey);
            top.Controls.Add(heardCalls);
            top.Controls.Add(heardSave);
            TabOrder(heardSearch, packetsKey, beaconKey, heardCalls, heardSave);

            Card card = FillCard();
            heard = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Stations heard",
                EmptyGlyph = Glyph.Tower,
                EmptyText = "No stations heard yet. Each one appears here as the radio hears it.",
                RowHeight = S(34),
            };
            heard.Add("Station", S(170), sortable: true).Keep = true;
            heard.Add("Packets", S(112), right: true, sortable: true);
            heard.Add("Heard", S(130), sortable: true);
            ListColumn type = heard.Add("Type", S(186), sortable: true);   // wide enough for MESSAGE FOR YOU in a small window, where columns narrow
            type.Button = true;
            type.Tip = "Show it on the map";
            heard.Add("Distance", S(124), right: true, sortable: true);   // these two: the heading and the arrow of the sort,
            heard.Add("Direction", S(130), sortable: true);               // in a small window at 150%
            heard.Add("Through", S(120), sortable: true);
            heard.Add("Last", S(240), fill: true, sortable: true);
            heard.CellClicked += (row, column) =>
            {
                if (column == (int)HeardColumn.What && row < heardRows.Count)
                {
                    ShowHeardOnMap(heardRows[row].Call);
                }
            };
            heard.CellAt = HeardCell;
            heard.LookAt = row =>
            {
                HeardStation s = (row < heardRows.Count) ? heardRows[row] : null;
                return (s == null) ? default(RowLook) : new RowLook { Tone = (s.What == "Message for you") ? Tone.Amber : Tone.None, Flash = FlashOf(s.LastHeardUtc) };
            };
            heard.TipAt = row => (row < heardRows.Count) ? PacketLog.Printable(heardRows[row].LastText ?? "") : null;
            heard.HeadingClicked += column =>
            {
                var c = (HeardColumn)column;
                if (c == heardSort)
                {
                    heardSortDown = !heardSortDown;
                }
                else
                {
                    heardSort = c;
                    heardSortDown = true;
                }
                RefreshHeardNow();
            };
            heard.MouseLeave += (s, e) =>
            {
                if (heardStale)
                {
                    RefreshHeardNow();
                }
            };
            heard.RowActivated += row => ShowStation(SelectedHeardCall());

            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Show everything it sent", () => ShowStation(SelectedHeardCall()));
            Menus.Add(menu, "Send it a message", () => StartMessageTo(SelectedHeardCall()));
            Menus.Add(menu, "Copy its callsign", () => CopyText(SelectedHeardCall()));
            menu.Opening += (s, e) => e.Cancel = SelectedHeardCall() == null;
            heard.ContextMenuStrip = menu;
            card.Controls.Add(heard);
            card.Controls.Add(top);
            TabOrder(top, heard);

            heardPage.Controls.Add(card);
            pageFocus[heardPage] = heard;
            return heardPage;
        }

        private Panel heardTop;
        private FlatButton heardSave, heardCalls, packetsKey;

        private void ArrangeHeardTop()
        {
            if (heardTop == null)
            {
                return;
            }
            int pad = StripPad, y = (StripHigh - StripKey) / 2, high = StripHigh;
            heardSave.Location = new System.Drawing.Point(heardTop.Width - pad - heardSave.Width, y);
            heardCalls.Location = new System.Drawing.Point(heardSave.Left - S(6) - heardCalls.Width, y);
            beaconKey.Location = new System.Drawing.Point(heardCalls.Left - S(6) - beaconKey.Width, y);
            packetsKey.Location = new System.Drawing.Point(beaconKey.Left - S(6) - packetsKey.Width, y);
            // The search box gives up width in a narrow window, down to 140 px.
            int search = Math.Max(S(140), Math.Min(S(240), packetsKey.Left - pad - S(16) * 2 - S(110)));
            heardSearch.SetBounds(pad, y, search, StripKey);
            int countLeft = heardSearch.Right + S(16);
            // How the last beacon went; under it, while they are timed, when the next goes.
            int line = Math.Max(Measured(beaconLine), Measured(beaconNextLine));
            line = Math.Min(line, Math.Max(0, packetsKey.Left - S(16) - countLeft - S(110)));   // the count keeps some room
            int lineLeft = packetsKey.Left - S(16) - line;
            if (beaconNextLine.Text.Length == 0)
            {
                beaconLine.SetBounds(lineLeft, 0, line, high);
                beaconNextLine.SetBounds(lineLeft, high, line, 0);
            }
            else
            {
                beaconLine.SetBounds(lineLeft, 0, line, S(21));
                beaconNextLine.SetBounds(lineLeft, S(19), line, S(21));
            }
            heardCount.SetBounds(countLeft, 0, Math.Max(0, lineLeft - countLeft - S(16)), high);
        }

        private int Measured(TextLabel label)
        {
            return (label.Text.Length == 0) ? 0 : Theme.Measure(label.Text, label.Font).Width + S(4);
        }

        // One cell of the list: the station with its picture, the kind of
        // packet as a tag, the direction with an arrow that points that way.
        private Cell HeardCell(int row, int column)
        {
            if (row >= heardRows.Count)
            {
                return default(Cell);
            }
            HeardStation s = heardRows[row];
            double lat, lon;
            MyLocation(out lat, out lon);
            double km = Km(s, lat, lon);
            bool forYou = s.What == "Message for you";
            switch ((HeardColumn)column)
            {
                case HeardColumn.Station:
                    {
                        Tone tone;
                        Glyph picture = StationLook.Picture(s, out tone);
                        return new Cell { Text = s.Call, Bold = true, Chip = picture, ChipTone = tone };
                    }
                case HeardColumn.Packets:
                    return new Cell { Text = s.Count.ToString("N0", CultureInfo.CurrentCulture), Bold = forYou };
                case HeardColumn.Heard:
                    return new Cell { Text = HeardList.AgoText(DateTime.UtcNow - s.LastHeardUtc), Soft = !forYou, Bold = forYou };
                case HeardColumn.What:
                    return new Cell { Text = s.What, Tag = StationLook.KindTone(s.What) };
                case HeardColumn.Distance:
                    // "?": the station says where it is, but this station's own place is not known.
                    return new Cell { Text = !double.IsNaN(km) ? Geo.DistanceText(km, settings.Metric) : ((s.Position != null) ? "?" : ""), Bold = forYou };
                case HeardColumn.Direction:
                    if (double.IsNaN(km))
                    {
                        return default(Cell);
                    }
                    else
                    {
                        double bearing = Bearing(s, lat, lon);
                        return new Cell { Text = Geo.Compass(bearing), Bearing = bearing, Bold = forYou };
                    }
                case HeardColumn.Through:
                    return new Cell { Text = s.Via, Soft = !forYou, Bold = forYou };
                default:
                    return new Cell { Text = HeardList.DetailsText(s.LastDecoded, settings.Metric, settings.WeatherCelsius), Bold = forYou };
            }
        }

        private string SelectedHeardCall()
        {
            int row = heard.SelectedIndex;
            return (row >= 0 && row < heardRows.Count) ? heardRows[row].Call : null;
        }

        // The stations to show, in the order chosen.
        private List<HeardStation> HeardRows()
        {
            string find = heardSearch.Text.Trim();
            bool metric = settings.Metric;
            var rows = new List<HeardStation>();
            foreach (HeardStation s in stations.Stations())
            {
                if (find.Length > 0 && !Has(s.Call, find) && !Has(s.What, find) && !Has(s.Via, find) &&
                    !Has(HeardList.DetailsText(s.LastDecoded, metric, settings.WeatherCelsius), find))
                {
                    continue;
                }
                rows.Add(s);
            }

            double lat, lon;
            MyLocation(out lat, out lon);
            Comparison<HeardStation> order;
            switch (heardSort)
            {
                case HeardColumn.Station:
                    order = (a, b) => string.Compare(a.Call, b.Call, StringComparison.OrdinalIgnoreCase);
                    break;
                case HeardColumn.Packets:
                    order = (a, b) => b.Count.CompareTo(a.Count);   // the most first
                    break;
                case HeardColumn.What:
                    order = (a, b) => string.Compare(a.What, b.What, StringComparison.OrdinalIgnoreCase);
                    break;
                case HeardColumn.Distance:
                    order = (a, b) => Unknown(Km(a, lat, lon)).CompareTo(Unknown(Km(b, lat, lon)));
                    break;
                case HeardColumn.Direction:
                    order = (a, b) => Unknown(Bearing(a, lat, lon)).CompareTo(Unknown(Bearing(b, lat, lon)));
                    break;
                case HeardColumn.Through:
                    order = (a, b) => string.Compare(a.Via, b.Via, StringComparison.OrdinalIgnoreCase);
                    break;
                case HeardColumn.Details:
                    order = (a, b) => string.Compare(HeardList.DetailsText(a.LastDecoded, metric, settings.WeatherCelsius), HeardList.DetailsText(b.LastDecoded, metric, settings.WeatherCelsius), StringComparison.OrdinalIgnoreCase);
                    break;
                default:
                    order = (a, b) => b.LastHeardUtc.CompareTo(a.LastHeardUtc);
                    break;
            }
            bool down = heardSortDown;
            rows.Sort((a, b) =>
            {
                int c = order(a, b);
                if (!down)
                {
                    c = -c;
                }
                // Unknown distances stay at the bottom whichever way; ties by name.
                return (c != 0) ? c : string.Compare(a.Call, b.Call, StringComparison.OrdinalIgnoreCase);
            });
            if (!down && (heardSort == HeardColumn.Distance || heardSort == HeardColumn.Direction))
            {
                // The reverse order put the stations with no position first: back to the end.
                var known = rows.FindAll(s => !double.IsNaN(Km(s, lat, lon)));
                var unknown = rows.FindAll(s => double.IsNaN(Km(s, lat, lon)));
                rows = known;
                rows.AddRange(unknown);
            }
            return rows;
        }

        private static double Km(HeardStation s, double lat, double lon)
        {
            if (s.Position == null || double.IsNaN(lat))
            {
                return double.NaN;
            }
            return Geo.DistanceKm(lat, lon, s.Position.Latitude, s.Position.Longitude);
        }

        private static double Bearing(HeardStation s, double lat, double lon)
        {
            if (s.Position == null || double.IsNaN(lat))
            {
                return double.NaN;
            }
            return Geo.BearingDeg(lat, lon, s.Position.Latitude, s.Position.Longitude);
        }

        private static double Unknown(double d)
        {
            return double.IsNaN(d) ? double.MaxValue : d;
        }

        private void RefreshHeard()
        {
            if (heard == null)
            {
                return;
            }
            if (Holding(heard))
            {
                heardStale = true;
                RefreshMap();   // the map does not hold still: it has no rows to move
                return;
            }
            RefreshHeardNow();
        }

        private void RefreshHeardNow()
        {
            if (heard == null)
            {
                return;
            }
            heardStale = false;
            RefreshMap();
            double lat, lon;
            MyLocation(out lat, out lon);
            string selected = SelectedHeardCall();
            List<HeardStation> rows = HeardRows();

            // The same station stays picked, wherever the new order puts it.
            heardRows = rows;
            heard.SortColumn = (int)heardSort;
            heard.SortDown = heardSortDown;
            heard.RowCount = rows.Count;
            heard.SelectedIndex = (selected == null) ? -1 : rows.FindIndex(s => s.Call == selected);
            heard.Reload();
            heard.EmptyText = (stations.Count == 0)
                ? "No stations heard yet. Each one appears here as the radio hears it."
                : "No station matches. Clear the search box, or see Settings for stations not heard for a while.";

            int hidden = stations.Count - rows.Count;
            heardCountText = rows.Count.ToString(CultureInfo.InvariantCulture) + ((rows.Count == 1) ? " station" : " stations");
            if (hidden > 0)
            {
                heardCountText += ", " + hidden.ToString(CultureInfo.InvariantCulture) + " not shown";
            }
            UpdateHeardCount();
            if (heardSearch.Text.Trim().Length == 0)
            {
                // The number on the tab: the list as it is with nothing searched for.
                SetBadge(heardPage, rows.Count.ToString(CultureInfo.InvariantCulture), Tone.None);
            }
        }

        // The words beside the search box. Once a second too: the rows show
        // distances as soon as this station's place is known, and these words
        // must not go on saying that it is not.
        private void UpdateHeardCount()
        {
            if (heardCount == null)
            {
                return;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            List<HeardStation> rows = heardRows;
            string count = heardCountText;
            if (double.IsNaN(lat) && rows.Exists(s => s.Position != null))
            {
                count += ". Distances need this station's place: see Settings.";
            }
            if (heardCount.Text != count)
            {
                heardCount.Text = count;
            }
        }

        // "12 stations, 3 not shown": as the list was when last filled. (Worked
        // out then and not each second: while the list holds still under the
        // pointer, a station heard meanwhile is not "not shown", only not yet.)
        private string heardCountText = "";

        private void SaveHeardCsv()
        {
            double lat, lon;
            MyLocation(out lat, out lon);
            List<HeardStation> rows = HeardRows();
            SaveCsv("APRS heard", "the " + Count(rows.Count, "station", "stations") + " shown in the list", () => Csv.Heard(rows, lat, lon, settings.Metric, settings.WeatherCelsius));
        }

        // Export Callsigns: the callsigns of the stations shown, in the list's
        // order, without their SSIDs and each once (W7ABC-7 and W7ABC-9 are
        // one W7ABC). Names that are no callsign (an object's, a tactical
        // name) are left out.
        private void ExportHeardCallsigns()
        {
            List<string> calls = Csv.BareCallsigns(HeardRows());
            if (calls.Count == 0)
            {
                MessageBox.Show(this, "There is no callsign in the list to export.", "Nothing to export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveCsv("APRS callsigns", Count(calls.Count, "callsign", "callsigns") + ", from the stations shown in the list, without their SSIDs",
                    () => Csv.Callsigns(calls));
        }

        // A station's Type clicked: the map, with the station's panel open
        // and the station in the middle of the rest. A station that has sent no
        // position has no place on the map: its window, as the map's own
        // plate of the last station heard does.
        private void ShowHeardOnMap(string call)
        {
            HeardStation s = stations.Find(call);
            if (s == null)
            {
                return;
            }
            bool me = myCall != null && string.Equals(call, myCall, StringComparison.OrdinalIgnoreCase);
            if (s.Position == null && !me)
            {
                ShowStation(call);
                return;
            }
            ShowPage(mapPage);
            if (me)
            {
                CentreMapOnMe();   // drawn as itself, with no panel
                return;
            }
            PickOnMap(call);
            map.Bring(call);   // in the middle of what the panel leaves
            mapPlaced = true;
            if (map.Hidden.Contains(call))
            {
                SayOnMapBar(call + " is not on the map now: the filters or the search leave it out.");
            }
        }

        private void CopyText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception e)
            {
                AddDetail("Could not copy: " + e.Message);
            }
        }
    }
}
