// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Heard page: every station heard, one row each, the most recent first.
// A click on a column's heading sorts by it; the search box keeps the rows
// that mention what is typed; a double-click shows everything the station
// sent. Stations not heard for the time chosen on the Settings page are left
// out of the list, not out of the file.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private enum HeardColumn { Station, Heard, What, Distance, Direction, Through, Details }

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

            // Above the list: the search box, how many there are; at the right
            // how the last beacon went, Send Beacon, the save button.
            var top = new Panel { Dock = DockStyle.Top, Height = S(52), BackColor = Theme.Page };
            heardTop = top;
            heardSearch = new InputBox { Icon = Glyph.Search, Cue = "Search the stations", Width = S(300), EscapeClears = true };
            heardSearch.Box.TextChanged += (s, e) => RefreshHeardNow();
            heardCount = Words.Line("", Theme.Small, Theme.TextSoft);
            beaconLine = Words.Line("", Theme.Small, Theme.TextSoft);
            beaconLine.AlignRight = true;
            beaconNextLine = Words.Line("", Theme.Small, Theme.TextSoft);
            beaconNextLine.AlignRight = true;
            beaconKey = new FlatButton { Text = "Send Beacon", Icon = Glyph.Pin };
            beaconKey.FitWidth();
            beaconKey.Click += (s, e) => OpenBeacon();
            heardSave = new FlatButton { Text = "Save as CSV...", Icon = Glyph.Download };
            heardSave.FitWidth();
            heardSave.Click += (s, e) => SaveHeardCsv();
            top.Resize += (s, e) => ArrangeHeardTop();
            top.Controls.Add(heardSearch);
            top.Controls.Add(heardCount);
            top.Controls.Add(beaconLine);
            top.Controls.Add(beaconNextLine);
            top.Controls.Add(beaconKey);
            top.Controls.Add(heardSave);

            Card card = FillCard();
            heard = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Stations heard",
                EmptyGlyph = Glyph.Tower,
                EmptyText = "No stations heard yet. Each one appears here as the radio hears it.",
            };
            heard.Add("Station", S(170), sortable: true).Keep = true;
            heard.Add("Heard", S(130), sortable: true);
            heard.Add("What it sent", S(186), sortable: true);   // wide enough for MESSAGE FOR YOU in a small window, where columns narrow
            heard.Add("Distance", S(124), right: true, sortable: true);   // these two: the heading and the arrow of the sort,
            heard.Add("Direction", S(130), sortable: true);               // in a small window at 150%
            heard.Add("Through", S(120), sortable: true);
            heard.Add("Details", S(240), fill: true, sortable: true);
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

            heardPage.Controls.Add(card);
            heardPage.Controls.Add(top);
            TabOrder(top, card);
            pageFocus[heardPage] = heard;
            return heardPage;
        }

        private Panel heardTop;
        private FlatButton heardSave;

        private void ArrangeHeardTop()
        {
            if (heardTop == null)
            {
                return;
            }
            heardSearch.Location = new System.Drawing.Point(0, 0);
            heardSave.Location = new System.Drawing.Point(heardTop.Width - heardSave.Width, 0);
            beaconKey.Location = new System.Drawing.Point(heardSave.Left - S(10) - beaconKey.Width, 0);
            int countLeft = heardSearch.Right + S(16);
            // How the last beacon went; under it, while they are timed, when the next goes.
            int line = Math.Max(Measured(beaconLine), Measured(beaconNextLine));
            line = Math.Min(line, Math.Max(0, beaconKey.Left - S(16) - countLeft - S(110)));   // the count keeps some room
            int lineLeft = beaconKey.Left - S(16) - line;
            if (beaconNextLine.Text.Length == 0)
            {
                beaconLine.SetBounds(lineLeft, 0, line, S(40));
                beaconNextLine.SetBounds(lineLeft, S(40), line, 0);
            }
            else
            {
                beaconLine.SetBounds(lineLeft, 0, line, S(21));
                beaconNextLine.SetBounds(lineLeft, S(19), line, S(21));
            }
            heardCount.SetBounds(countLeft, 0, Math.Max(0, lineLeft - countLeft - S(16)), S(40));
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
                    return new Cell { Text = HeardList.DetailsText(s.LastDecoded, settings.Metric), Bold = forYou };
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
            DateTime now = DateTime.UtcNow;
            string find = heardSearch.Text.Trim();
            bool metric = settings.Metric;
            var rows = new List<HeardStation>();
            foreach (HeardStation s in stations.Stations())
            {
                if (settings.HideAfterHours > 0 && (now - s.LastHeardUtc).TotalHours > settings.HideAfterHours)
                {
                    continue;
                }
                if (find.Length > 0 && !Has(s.Call, find) && !Has(s.What, find) && !Has(s.Via, find) &&
                    !Has(HeardList.DetailsText(s.LastDecoded, metric), find))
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
                    order = (a, b) => string.Compare(HeardList.DetailsText(a.LastDecoded, metric), HeardList.DetailsText(b.LastDecoded, metric), StringComparison.OrdinalIgnoreCase);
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
            SaveCsv("APRS heard", "the " + Count(rows.Count, "station", "stations") + " shown in the list", () => Csv.Heard(rows, lat, lon, settings.Metric));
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
