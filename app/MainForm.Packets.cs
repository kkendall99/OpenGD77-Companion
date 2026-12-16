// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Packets window, opened by the Packets key on the APRS page: every
// packet kept (the newest HeardList.MaxPackets), the newest at the top, one
// row each. The list asks for a row only when it is scrolled to, so twenty
// thousand cost nothing. It is brought up to date only while it is showing.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private Panel packetsPage;
        private DataList packetList;
        private InputBox packetSearch;
        private TextLabel packetCount;
        private List<PacketRecord> packetRows = new List<PacketRecord>();   // as shown: the newest first
        private bool packetsStale;                                          // changed while held still (Holding)

        private Panel BuildPacketsPage()
        {
            packetsPage = NewPage();
            packetsPage.Padding = new Padding(S(10));

            // The bar over the list: the search box, how many there are, and Save List.
            var top = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            top.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, top.Height - Theme.EdgeWidth, top.Width);
            packetSearch = new InputBox { Icon = Glyph.Search, Cue = "Search the packets", Width = S(240), Height = StripKey, EscapeClears = true };
            packetSearch.Box.TextChanged += (s, e) => RefreshPacketsNow();
            packetCount = Words.Line("", Theme.Small, Theme.TextSoft);
            var save = new FlatButton { Text = "Save List", Icon = Glyph.Download, Height = StripKey, Compact = true, AccessibleName = "Save the list as a CSV file" };
            save.FitWidth();
            save.Click += (s, e) => SavePacketsCsv();
            top.Resize += (s, e) =>
            {
                int pad = StripPad, y = (StripHigh - StripKey) / 2;
                save.Location = new System.Drawing.Point(top.Width - pad - save.Width, y);
                packetSearch.SetBounds(pad, y, Math.Max(S(140), Math.Min(S(240), save.Left - pad - S(16) * 2 - S(110))), StripKey);
                packetCount.SetBounds(packetSearch.Right + S(16), 0, Math.Max(0, save.Left - packetSearch.Right - S(32)), StripHigh);
            };
            top.Controls.Add(packetSearch);
            top.Controls.Add(packetCount);
            top.Controls.Add(save);

            Card card = FillCard();
            packetList = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Packets",
                EmptyGlyph = Glyph.Stack,
                EmptyText = "No packets yet. Every packet the radio hears is listed here, the newest at the top.",
                RowHeight = S(34),
            };
            packetList.Add("Time", S(160));
            packetList.Add("From", S(130)).Keep = true;
            packetList.Add("Through", S(120));
            packetList.Add("Signal", S(118));    // S9+20 -61 dBm
            packetList.Add("Kind", S(146));      // THIRD PARTY, in a small window
            packetList.Add("Where", S(150));
            packetList.Add("Details", S(260), fill: true);
            packetList.CellAt = PacketCell;
            packetList.LookAt = row => (row < packetRows.Count) ? new RowLook { Flash = FlashOf(packetRows[row].WhenUtc) } : default(RowLook);
            packetList.TipAt = row => (row < packetRows.Count) ? PacketLog.Printable(packetRows[row].Frame.ToString()) : null;
            packetList.MouseLeave += (s, e) =>
            {
                if (packetsStale)
                {
                    RefreshPacketsNow();
                }
            };
            packetList.RowActivated += row =>
            {
                PacketRecord p = SelectedPacket();
                if (p != null)
                {
                    ShowStation(p.From);
                }
            };

            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Show everything this station sent", () =>
            {
                PacketRecord p = SelectedPacket();
                if (p != null)
                {
                    ShowStation(p.From);
                }
            });
            Menus.Add(menu, "Copy the packet", () =>
            {
                PacketRecord p = SelectedPacket();
                if (p != null)
                {
                    CopyText(PacketLog.Printable(p.Frame.ToString()));
                }
            });
            menu.Opening += (s, e) => e.Cancel = SelectedPacket() == null;
            packetList.ContextMenuStrip = menu;
            card.Controls.Add(packetList);
            card.Controls.Add(top);
            TabOrder(top, packetList);

            packetsPage.Controls.Add(card);
            return packetsPage;
        }

        private PacketRecord SelectedPacket()
        {
            int i = packetList.SelectedIndex;
            return (i >= 0 && i < packetRows.Count) ? packetRows[i] : null;
        }

        private Cell PacketCell(int row, int column)
        {
            if (row < 0 || row >= packetRows.Count)
            {
                return default(Cell);
            }
            PacketRecord p = packetRows[row];
            switch (column)
            {
                case 0:
                    return new Cell { Text = WhenText(p.WhenUtc), Soft = true };
                case 1:
                    return new Cell { Text = p.From, Bold = true };
                case 2:
                    return new Cell { Text = p.Via, Soft = true };
                case 3:
                    // The radio's meter while it was on the air: the station's own
                    // signal when direct, the digipeater's otherwise.
                    return new Cell { Text = p.On.Dbm.HasValue ? RadioMeter.SignalText(p.On.Dbm.Value) : "", Soft = !p.Direct };
                case 4:
                    {
                        string kind = (p.Decoded != null) ? p.Decoded.Kind : "";
                        return new Cell { Text = kind, Tag = (kind.Length > 0) ? StationLook.KindTone(kind) : Tone.None };
                    }
                case 5:
                    {
                        double lat, lon;
                        MyLocation(out lat, out lon);
                        return new Cell { Text = WhereText((p.Decoded != null) ? p.Decoded.Position : null, lat, lon, settings.Metric) };
                    }
                default:
                    return new Cell { Text = PacketDetails(p.Decoded, settings.Metric, settings.WeatherCelsius) };
            }
        }

        // "12.3 mi NNE", or the latitude and longitude when this station's own
        // place is not known; "" with no position.
        // When a packet came: the time, and the day before it unless it was today.
        internal static string WhenText(DateTime utc)
        {
            DateTime local = utc.ToLocalTime();
            return local.ToString((local.Date == DateTime.Now.Date) ? "HH:mm:ss" : "MMM d  HH:mm:ss", CultureInfo.CurrentCulture);
        }

        internal static string WhereText(AprsPosition pos, double myLat, double myLon, bool metric)
        {
            if (pos == null)
            {
                return "";
            }
            if (double.IsNaN(myLat) || double.IsNaN(myLon))
            {
                return Geo.FormatLatLon(pos.Latitude, pos.Longitude);
            }
            double km = Geo.DistanceKm(myLat, myLon, pos.Latitude, pos.Longitude);
            return Geo.DistanceText(km, metric) + " " + Geo.Compass(Geo.BearingDeg(myLat, myLon, pos.Latitude, pos.Longitude));
        }

        // What a packet says; a message says whom it is for.
        internal static string PacketDetails(AprsDecoded d, bool metric, bool celsius)
        {
            return HeardList.PacketText(d, metric, celsius);
        }

        private void OnPacketAdded()
        {
            if (PacketsShowing)
            {
                RefreshPackets();
            }
        }

        private void RefreshPackets()
        {
            if (packetList != null && Holding(packetList))
            {
                packetsStale = true;
                return;
            }
            RefreshPacketsNow();
        }

        private void RefreshPacketsNow()
        {
            if (packetList == null || !PacketsShowing)
            {
                return; // done when the window is next shown
            }
            packetsStale = false;
            PacketRecord selected = SelectedPacket();
            string find = packetSearch.Text.Trim();
            bool metric = settings.Metric;
            IList<PacketRecord> all = stations.Packets;
            var rows = new List<PacketRecord>(all.Count);
            for (int i = all.Count - 1; i >= 0; i--)
            {
                PacketRecord p = all[i];
                if (find.Length > 0 && !Has(p.From, find) && !Has(p.Via, find) &&
                    !Has((p.Decoded != null) ? p.Decoded.Kind : "", find) && !Has(PacketDetails(p.Decoded, metric, settings.WeatherCelsius), find) &&
                    !Has(p.Frame.InfoText, find))
                {
                    continue;
                }
                rows.Add(p);
            }

            // The same packet stays picked, wherever it now is in the list.
            packetRows = rows;
            packetList.RowCount = rows.Count;
            packetList.SelectedIndex = (selected != null) ? rows.IndexOf(selected) : -1;
            packetList.Reload();
            packetList.EmptyText = (all.Count == 0)
                ? "No packets yet. Every packet the radio hears is listed here, the newest at the top."
                : "No packet matches what is in the search box.";

            string count = rows.Count.ToString("N0", CultureInfo.CurrentCulture) + ((rows.Count == 1) ? " packet" : " packets");
            if (rows.Count != all.Count)
            {
                count += " of " + all.Count.ToString("N0", CultureInfo.CurrentCulture);
            }
            if (all.Count >= HeardList.MaxPackets)
            {
                count += " (the newest are kept)";
            }
            packetCount.Text = count;
        }

        private void SavePacketsCsv()
        {
            RefreshPacketsNow();
            double lat, lon;
            MyLocation(out lat, out lon);
            var list = new List<PacketRecord>(packetRows);
            list.Reverse(); // oldest first, as a log is read
            SaveCsv("APRS packets", "the " + Count(list.Count, "packet", "packets") + " shown in the list", () => Csv.Packets(list, lat, lon, settings.Metric, settings.WeatherCelsius));
        }
    }
}
