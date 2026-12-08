// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Maps page: the stations of the APRS page that have said where they
// are, on a map (MapView.cs), and this station. One 40 px tool bar over it:
// a search box, zoom out and in, back to this station, all the stations in
// view, the filters, how many there are, and at the right end which map
// (Street, Topo, Dark). The search keeps on the map, as each letter is typed,
// the stations whose callsign, description, path or details have the words in
// them (as the APRS page's search); Enter fits the map to them. A click on a station opens its
// card, with Message (its conversation, on the Messages page), Details
// (its window) and QRZ (its page on qrz.com, in the browser, the callsign
// without its -SSID). The map is left where it was: the next start opens there.
// Center on new (ticked): the map glides to each station as it is heard;
// not while a station's card is open, so the card stays where it is read.
// Two filters: Type, the stations that sent a kind of packet (the menu lists
// the kinds heard so far and grows as new ones come in), and Heard, how long
// ago (the last minute up to the last 24 hours, or any time). Together: the
// stations that sent that kind within that time.
// A station that names a voice frequency in its packets (a repeater, or
// where it listens) shows it beside its callsign; its card's Tune radio key
// puts it in the radio's VFO, with the repeater's shift and tone.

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
        private const int MapOldMinutes = 30;   // a station not heard for this long is drawn grey
        private const int MapCloseZoom = 10;    // a city and the country round it

        private Panel mapPage;
        private Panel mapBar;
        private MapView map;
        private MapCard mapCard;
        private Segmented mapLayerChoice;
        private InputBox mapSearch;
        private FlatButton mapZoomOut, mapZoomIn, mapMe, mapAll;
        private TickLabel mapFollow;
        private TextLabel mapKindLabel, mapAgeLabel;
        private ChoiceButton mapKindChoice, mapAgeChoice;
        private List<string> mapKinds = new List<string>();   // the kinds in the Type menu, after "All types"
        private bool mapKindsSet;
        private int mapRule2 = -1;                            // the rule before the filters
        private long mapAgedAt;                               // when the map was last drawn again for the Heard filter
        private static readonly int[] MapAgeMinutes = { 0, 1, 5, 15, 30, 60, 120, 360, 720, 1440 };
        private static readonly string[] MapAgeText =
        {
            "Any time", "Last minute", "Last 5 minutes", "Last 15 minutes", "Last 30 minutes",
            "Last hour", "Last 2 hours", "Last 6 hours", "Last 12 hours", "Last 24 hours",
        };
        private TextLabel mapCount;
        private Timer mapSave;
        private int mapRule = -1;
        private bool mapStale = true;    // stations changed while the page was not showing
        private bool mapPlaced;          // the map has been put somewhere sensible
        private string mapPicked;        // the station whose card is open; null for none
        private string mapCountText = "";
        private string mapSaying;        // a sentence in place of the count for a while (no place for this station)
        private long mapSayingAt;
        private bool mapSayingGood;      // said in green: done; otherwise amber
        private VoiceChannel mapTuning;  // asked of the radio by Tune radio, not answered yet

        private Panel BuildMapPage()
        {
            mapPage = NewPage();
            mapPage.Padding = new Padding(S(10));
            var tips = new ToolTip();

            mapBar = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            mapLayerChoice = new Segmented { Compact = true, AccessibleName = "Kind of map" };
            string[] names = Array.ConvertAll(MapLayers.All, l => l.Name);
            mapLayerChoice.SetChoices(names, MapLayers.At(settings.MapLayer).Index);
            mapLayerChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.MapLayer = mapLayerChoice.SelectedIndex;
                map.Layer = MapLayers.At(settings.MapLayer);
                SaveSettings();
            };
            tips.SetToolTip(mapLayerChoice, "Street: OpenStreetMap. Topo: hills and contour lines. Dark: a dark map.");
            mapSearch = new InputBox { Icon = Glyph.Search, Cue = "Search the map", Width = S(220), Height = StripKey, EscapeClears = true };
            mapSearch.Box.AccessibleName = "Show only the stations whose callsign, description or details have these words";
            mapSearch.Box.TextChanged += (s, e) => RefreshMapNow();
            mapSearch.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    FitMapToStations();
                }
            };
            tips.SetToolTip(mapSearch, "Type part of a callsign, a word of its description or details:\n" +
                                       "only the stations that have it stay on the map. Enter: show them all. Escape: clear.");
            mapZoomOut = new FlatButton { Icon = Glyph.Minus, Compact = true, Width = StripKey, Height = StripKey, AccessibleName = "Zoom out" };
            mapZoomOut.Click += (s, e) => map.ZoomBy(-1);
            tips.SetToolTip(mapZoomOut, "Zoom out (or the mouse wheel, or the - key)");
            mapZoomIn = new FlatButton { Icon = Glyph.Plus, Compact = true, Width = StripKey, Height = StripKey, AccessibleName = "Zoom in" };
            mapZoomIn.Click += (s, e) => map.ZoomBy(1);
            tips.SetToolTip(mapZoomIn, "Zoom in (or the mouse wheel, or the + key, or a double-click on the map)");
            mapMe = new FlatButton { Text = "Center on me", Icon = Glyph.Radio, Compact = true, Height = StripKey };
            mapMe.FitWidth();
            mapMe.Click += (s, e) => CentreMapOnMe();
            tips.SetToolTip(mapMe, "Move the map to this station: the place typed on the Settings page, or the radio's position");
            mapAll = new FlatButton { Text = "All stations", Icon = Glyph.Tower, Compact = true, Height = StripKey };
            mapAll.FitWidth();
            mapAll.Click += (s, e) => FitMapToStations();
            tips.SetToolTip(mapAll, "Zoom to show every station on the map");
            mapFollow = new TickLabel { Text = "Center on new", Checked = settings.MapCentreOnNew };
            mapFollow.FitWidth();
            mapFollow.CheckedChanged += (s, e) =>
            {
                settings.MapCentreOnNew = mapFollow.Checked;
                SaveSettings();
                if (mapFollow.Checked && !MapCardOpen)
                {
                    BringMapToLatest();
                }
            };
            tips.SetToolTip(mapFollow, "When a packet comes in, the map moves to the station that sent it\n(and halfway to the station it was for, when both fit). Zoom stays as it is.\n" +
                                  "Paused while a station's card is open.");

            mapKindLabel = Words.Line("Type", Theme.SmallBold, Theme.Text);
            mapKindLabel.Width = Theme.Measure(mapKindLabel.Text, Theme.SmallBold).Width + S(4);
            mapKindChoice = new ChoiceButton { AccessibleName = "Show the stations that sent", RuleAfter = 0, Compact = true };
            mapKindChoice.NoteAt = MapKindNote;
            mapKindChoice.SelectedIndexChanged += (s, e) =>
            {
                int i = mapKindChoice.SelectedIndex;
                settings.MapKind = (i > 0 && i <= mapKinds.Count) ? mapKinds[i - 1] : "";
                SaveSettings();
                RefreshMapNow();
            };
            SetMapKinds();
            tips.SetToolTip(mapKindLabel, "Show only the stations that sent this kind of packet.\n" +
                                          "The list grows as new kinds are heard. The number beside each: how many stations.");
            mapAgeLabel = Words.Line("Heard", Theme.SmallBold, Theme.Text);
            mapAgeLabel.Width = Theme.Measure(mapAgeLabel.Text, Theme.SmallBold).Width + S(4);
            mapAgeChoice = new ChoiceButton { AccessibleName = "Show the stations heard in", RuleAfter = 0, Compact = true };
            int ageAt = Array.IndexOf(MapAgeMinutes, settings.MapAgeMinutes);
            mapAgeChoice.SetChoices(MapAgeText, (ageAt >= 0) ? ageAt : 0);
            mapAgeChoice.NoteAt = MapAgeNote;
            mapAgeChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.MapAgeMinutes = MapAgeMinutes[Math.Max(0, mapAgeChoice.SelectedIndex)];
                SaveSettings();
                RefreshMapNow();
            };
            tips.SetToolTip(mapAgeLabel, "Show only the stations heard in this time; a station drops off as it gets older.\n" +
                                         "With a Type chosen: the stations that sent that kind of packet in this time.");
            mapCount = Words.Line("", Theme.Small, Theme.TextSoft);
            mapBar.Resize += (s, e) => PlaceMapBar();
            mapBar.Paint += (s, e) =>
            {
                foreach (int rule in new[] { mapRule, mapRule2 })
                {
                    if (rule >= 0)
                    {
                        Theme.Fill(e.Graphics, Theme.LineStrong, new Rectangle(rule, (StripHigh - StripKey) / 2, Theme.EdgeWidth, StripKey));
                    }
                }
                Theme.Hairline(e.Graphics, Theme.LineStrong, 0, mapBar.Height - Theme.EdgeWidth, mapBar.Width);
            };
            mapBar.Controls.Add(mapSearch);
            mapBar.Controls.Add(mapLayerChoice);
            mapBar.Controls.Add(mapZoomOut);
            mapBar.Controls.Add(mapZoomIn);
            mapBar.Controls.Add(mapMe);
            mapBar.Controls.Add(mapAll);
            mapBar.Controls.Add(mapFollow);
            mapBar.Controls.Add(mapKindLabel);
            mapBar.Controls.Add(mapKindChoice);
            mapBar.Controls.Add(mapAgeLabel);
            mapBar.Controls.Add(mapAgeChoice);
            mapBar.Controls.Add(mapCount);
            TabOrder(mapSearch, mapZoomOut, mapZoomIn, mapMe, mapAll, mapFollow, mapKindChoice, mapAgeChoice, mapLayerChoice);

            Card card = FillCard();
            map = new MapView(Program.DataFolder)
            {
                Dock = DockStyle.Fill,
                Layer = MapLayers.At(settings.MapLayer),
                Metric = settings.Metric,
            };
            map.MarkClicked += PickOnMap;
            map.MarkOpened += ShowStation;
            map.ViewChanged += OnMapMoved;
            map.LatestClicked += GoToLatest;
            map.Resize += (s, e) => PlaceMapCard();

            mapCard = new MapCard { Visible = false };
            mapCard.MessageKey.Click += (s, e) => StartMessageTo(mapPicked);
            mapCard.DetailsKey.Click += (s, e) => ShowStation(mapPicked);
            mapCard.QrzKey.Click += (s, e) => OpenQrz(mapPicked);
            tips.SetToolTip(mapCard.QrzKey, "Look this callsign up on qrz.com, in the browser");
            mapCard.TuneKey.Click += (s, e) => TuneToStation(mapPicked);
            tips.SetToolTip(mapCard.TuneKey, "Put the frequency this station names into the radio's VFO, with the repeater's shift and tone.\n" +
                                             "The radio leaves the APRS frequency: packets are not heard until it goes back.");
            mapCard.CloseKey.Click += (s, e) => PickOnMap(null);
            map.Controls.Add(mapCard);

            card.Controls.Add(map);
            card.Controls.Add(mapBar);
            TabOrder(mapBar, card);
            mapPage.Controls.Add(card);
            pageFocus[mapPage] = map;

            // Saved a moment after the map stops moving, not at every step of a drag.
            mapSave = new Timer { Interval = 1500 };
            mapSave.Tick += (s, e) => SaveMapView();
            return mapPage;
        }

        private void PlaceMapBar()
        {
            if (mapBar == null || mapCount == null)
            {
                return;   // not all built yet
            }
            int pad = StripPad, y = (StripHigh - StripKey) / 2, gap = S(14);
            // Street, Topo, Dark always at the right end. On a narrow window the
            // search box gives up width first (down to 140 px), then what still
            // runs under the map choice is hidden, the filters first.
            int layerAt = mapBar.Width - pad - mapLayerChoice.Width;
            int rest = mapZoomOut.Width + S(6) + mapZoomIn.Width + mapMe.Width + S(6) + mapAll.Width + mapFollow.Width
                     + mapKindLabel.Width + S(4) + mapKindChoice.Width + mapAgeLabel.Width + S(4) + mapAgeChoice.Width + gap * 9;
            int searchWidth = Math.Max(S(140), Math.Min(S(220), layerAt - pad - rest));
            mapSearch.SetBounds(pad, y, searchWidth, StripKey);
            mapRule = mapSearch.Right + gap;
            mapZoomOut.Location = new Point(mapRule + gap, y);
            mapZoomIn.Location = new Point(mapZoomOut.Right + S(6), y);
            mapMe.Location = new Point(mapZoomIn.Right + gap, y);
            mapAll.Location = new Point(mapMe.Right + S(6), y);
            mapFollow.SetBounds(mapAll.Right + gap, y, mapFollow.Width, StripKey);
            mapRule2 = mapFollow.Right + gap;
            mapKindLabel.SetBounds(mapRule2 + gap, y, mapKindLabel.Width, StripKey);
            mapKindChoice.Location = new Point(mapKindLabel.Right + S(4), y);
            mapAgeLabel.SetBounds(mapKindChoice.Right + gap, y, mapAgeLabel.Width, StripKey);
            mapAgeChoice.Location = new Point(mapAgeLabel.Right + S(4), y);
            int x = mapAgeChoice.Right + gap;
            mapLayerChoice.Location = new Point(Math.Max(mapZoomIn.Right + gap, layerAt), y);
            bool kindFits = mapKindChoice.Right + gap <= mapLayerChoice.Left;
            mapKindLabel.Visible = mapKindChoice.Visible = kindFits;
            mapAgeLabel.Visible = mapAgeChoice.Visible = mapAgeChoice.Right + gap <= mapLayerChoice.Left;
            mapFollow.Visible = mapFollow.Right + gap <= mapLayerChoice.Left;
            mapAll.Visible = mapAll.Right + gap <= mapLayerChoice.Left;
            mapMe.Visible = mapMe.Right + gap <= mapLayerChoice.Left;
            if (!kindFits)
            {
                mapRule2 = -1;
            }
            mapCount.Visible = x + S(40) < mapLayerChoice.Left - gap;
            mapCount.SetBounds(x, y, Math.Max(0, mapLayerChoice.Left - gap - x), StripKey);
            mapBar.Invalidate();
        }

        // The first time the page shows: where it was left, else this
        // station, else all the stations, else the whole country.
        private void PlaceMapFirst()
        {
            mapPlaced = true;
            if (settings.HasMapView)
            {
                map.CentreOn(settings.MapLatitude, settings.MapLongitude, settings.MapZoom);
                return;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            if (!double.IsNaN(lat))
            {
                map.CentreOn(lat, lon, MapCloseZoom);
            }
            else
            {
                FitMapToStations();
            }
        }

        // A packet just in (not one read back from the history file): the map
        // marks its station, and goes to it when Center on new is ticked.
        private void MapHeard(HeardStation s)
        {
            if (map == null || s == null)
            {
                return;
            }
            string to = (s.LastDecoded != null) ? s.LastDecoded.Addressee : null;
            map.ShowLatest(s.Call, to, s.What, s.LastHeardUtc.ToLocalTime());
            if (settings.MapCentreOnNew && !MapCardOpen)
            {
                BringMapToLatest();
            }
        }

        // A station's card is on the map (it shows while its station is in view).
        private bool MapCardOpen
        {
            get
            {
                Rectangle at;
                return map != null && mapPicked != null && map.AreaOf(mapPicked, out at);
            }
        }

        // The station's page on qrz.com: KD7YCX-7 is looked up as KD7YCX.
        private void OpenQrz(string call)
        {
            string bare = Qrz.Callsign(call);
            if (bare == null)
            {
                return;
            }
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Qrz.PageFor(bare)) { UseShellExecute = true });
            }
            catch (Exception)
            {
                // No browser to open it in.
            }
        }

        private void BringMapToLatest()
        {
            if (mapStale)
            {
                RefreshMapNow();   // the new station may not be among the marks yet
            }
            if (map.BringLatest())
            {
                mapPlaced = true;
            }
        }

        // The plate naming the last station heard, clicked: the map goes to it
        // and opens its card; a station that sent no position opens its window.
        private void GoToLatest(string call)
        {
            if (call == null)
            {
                return;
            }
            if (!map.BringLatest())
            {
                ShowStation(call);
                return;
            }
            mapPlaced = true;
            if (myCall == null || !string.Equals(call, myCall, StringComparison.OrdinalIgnoreCase))
            {
                PickOnMap(call);
            }
        }

        private void CentreMapOnMe()
        {
            double lat, lon;
            MyLocation(out lat, out lon);
            if (double.IsNaN(lat))
            {
                SayOnMapBar("This station's place is not known: the radio has not said it, and none is typed on the Settings page.");
                return;
            }
            map.CentreOn(lat, lon, Math.Max(map.Zoom, MapCloseZoom));
        }

        private void FitMapToStations()
        {
            var places = new List<PointF>();
            foreach (MapMark m in MapMarks())
            {
                places.Add(new PointF((float)m.Latitude, (float)m.Longitude));
            }
            if (places.Count == 0)
            {
                SayOnMapBar("No station has said where it is yet.");
                return;
            }
            map.Fit(places, 13);
        }

        // For twelve seconds in place of the count.
        private void SayOnMapBar(string text, bool good = false)
        {
            mapSaying = text;
            mapSayingAt = Clock.Now;
            mapSayingGood = good;
            UpdateMapCount();
        }

        // Tune radio on a station's card: the radio's VFO to the frequency it
        // names, with the shift and tone when the firmware can set them.
        private void TuneToStation(string call)
        {
            HeardStation s = stations.Find(call);
            VoiceChannel v = (s != null) ? s.Voice : null;
            if (v == null)
            {
                return;
            }
            LinkSnapshot now = Fresh();
            if (now == null || worker == null)
            {
                SayOnMapBar("The radio is not connected.");
                return;
            }
            if (!now.Radio.KnowsSettings)
            {
                SayOnMapBar("Tuning the radio from this program needs newer firmware on the radio: " + Connection.FirmwareForRepeater + ".");
                return;
            }
            mapTuning = v;
            AddDetail("Asking the radio to tune its VFO to " + s.Call + "'s " + v.Text +
                      (now.Radio.KnowsRepeater ? "." : ": the frequency alone, as its firmware cannot set a shift or a tone."));
            SayOnMapBar("Tuning the radio to " + v.FrequencyText + " MHz...", true);
            worker.TuneTo(v);
        }

        // The radio's answer to Tune radio. True when it was for it.
        private bool MapTuneFinished(long hz, bool ok, string result)
        {
            VoiceChannel v = mapTuning;
            if (v == null || v.RxHz != hz)
            {
                return false;
            }
            mapTuning = null;
            LinkSnapshot now = Fresh();
            if (!ok)
            {
                SayOnMapBar(WhyNot(result, "The radio is not connected, so it could not be tuned.", "The radio did not tune: "));
            }
            else if (now != null && !now.Radio.KnowsRepeater && (v.ShiftHz != 0 || (!v.Dmr && v.TxTone != "0") || (v.Dmr && v.DmrText.Length > 0)))
            {
                SayOnMapBar("The radio is on " + v.FrequencyText + " MHz " + v.Mode + ", simplex. Set " + v.SettingsText.Replace(" (standard)", "") +
                            " on the radio: setting them from here needs " + Connection.FirmwareForRepeater + ".");
            }
            else
            {
                SayOnMapBar("The radio is on " + v.Text + ", on its VFO.", true);
            }
            return true;
        }

        private void UpdateMapCount()
        {
            if (mapCount == null)
            {
                return;
            }
            if (mapSaying != null && Clock.Now - mapSayingAt > 12000)
            {
                mapSaying = null;
            }
            string text = mapSaying ?? mapCountText;
            if (mapCount.Text != text)
            {
                mapCount.Text = text;
                mapCount.ForeColor = (mapSaying == null) ? Theme.TextSoft : mapSayingGood ? Theme.GreenInk : Theme.AmberInk;
            }
        }

        private void OnMapMoved()
        {
            PlaceMapCard();
            if (mapSave != null && mapPlaced)
            {
                mapSave.Stop();
                mapSave.Start();
            }
        }

        private void SaveMapView()
        {
            if (mapSave == null)
            {
                return;
            }
            mapSave.Stop();
            if (!mapPlaced)
            {
                return;
            }
            settings.MapLatitude = Math.Round(map.Latitude, 6);
            settings.MapLongitude = Math.Round(map.Longitude, 6);
            settings.MapZoom = map.Zoom;
            SaveSettings();
        }

        // The stations as the APRS page lists them (the same "not heard for"
        // rule from Settings) that have said where they are, but this station.
        private List<HeardStation> MapCandidates(DateTime now)
        {
            var list = new List<HeardStation>();
            foreach (HeardStation s in stations.Stations())
            {
                if (s.Position == null || (settings.HideAfterHours > 0 && (now - s.LastHeardUtc).TotalHours > settings.HideAfterHours))
                {
                    continue;
                }
                if (myCall != null && string.Equals(s.Call, myCall, StringComparison.OrdinalIgnoreCase))
                {
                    continue;   // this station is drawn as itself
                }
                list.Add(s);
            }
            return list;
        }

        // Through the filters: it has the words searched for, and it sent this
        // kind of packet ("" for any) within this many minutes (0 for any time).
        private bool MapPasses(HeardStation s, DateTime now, string kind, int minutes)
        {
            string find = MapFind;
            if (find.Length > 0 && !Has(s.Call, find) && !Has(s.What, find) && !Has(s.Via, find) &&
                !Has(HeardList.DetailsText(s.LastDecoded, settings.Metric), find))
            {
                return false;
            }
            DateTime t = string.IsNullOrEmpty(kind) ? s.LastHeardUtc : s.SentUtc(kind);
            if (t == DateTime.MinValue)
            {
                return false;
            }
            return minutes <= 0 || (now - t).TotalMinutes <= minutes;
        }

        private string MapFind
        {
            get { return (mapSearch != null) ? mapSearch.Text.Trim() : ""; }
        }

        private bool MapFiltered
        {
            get { return !string.IsNullOrEmpty(settings.MapKind) || settings.MapAgeMinutes > 0 || MapFind.Length > 0; }
        }

        // The stations through the filters, oldest first; and this station last.
        private List<MapMark> MapMarks()
        {
            DateTime now = DateTime.UtcNow;
            List<HeardStation> list = new List<HeardStation>();
            var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (HeardStation s in MapCandidates(now))
            {
                if (MapPasses(s, now, settings.MapKind, settings.MapAgeMinutes))
                {
                    list.Add(s);
                }
                else
                {
                    hidden.Add(s.Call);
                }
            }
            if (map != null)
            {
                map.Hidden = hidden;
            }
            list.Sort((a, b) => a.LastHeardUtc.CompareTo(b.LastHeardUtc));
            var marks = new List<MapMark>();
            foreach (HeardStation s in list)
            {
                Tone tone;
                Glyph picture = StationLook.Picture(s, out tone);
                marks.Add(new MapMark
                {
                    Call = s.Call,
                    Latitude = s.Position.Latitude,
                    Longitude = s.Position.Longitude,
                    Picture = picture,
                    Tone = tone,
                    Old = (now - s.LastHeardUtc).TotalMinutes > MapOldMinutes,
                    Frequency = (s.Voice != null) ? s.Voice.TabText : null,
                });
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            if (!double.IsNaN(lat))
            {
                marks.Add(new MapMark { Call = myCall ?? "This station", Latitude = lat, Longitude = lon, Me = true });
            }
            return marks;
        }

        private void RefreshMap()
        {
            if (map == null)
            {
                return;
            }
            if (currentPage != mapPage)
            {
                mapStale = true;
                return;
            }
            RefreshMapNow();
        }

        private void RefreshMapNow()
        {
            if (map == null)
            {
                return;
            }
            mapStale = false;
            mapAgedAt = Clock.Now;
            SetMapKinds();
            List<MapMark> marks = MapMarks();
            map.Metric = settings.Metric;
            map.SetMarks(marks);

            int shown = marks.FindAll(m => !m.Me).Count;
            int without = 0;
            DateTime now = DateTime.UtcNow;
            foreach (HeardStation s in stations.Stations())
            {
                if (s.Position == null && !(settings.HideAfterHours > 0 && (now - s.LastHeardUtc).TotalHours > settings.HideAfterHours))
                {
                    without++;
                }
            }
            if (MapFiltered)
            {
                int all = MapCandidates(now).Count;
                mapCountText = shown.ToString("N0", CultureInfo.CurrentCulture) + " of " + Count(all, "station", "stations") + " shown";
            }
            else
            {
                mapCountText = Count(shown, "station", "stations") + " on the map";
            }
            if (without > 0 && !MapFiltered)
            {
                mapCountText += ", " + without.ToString("N0", CultureInfo.CurrentCulture) + " more sent no position";
            }
            UpdateMapCount();

            if (mapPicked != null)
            {
                if (marks.Exists(m => m.Call == mapPicked))
                {
                    FillMapCard();
                    PlaceMapCard();
                }
                else
                {
                    PickOnMap(null);
                }
            }
        }

        // The Type menu: the kinds of packet the stations on the map have sent,
        // in Aprs.KindOrder, and the one chosen even when none has sent it yet.
        private void SetMapKinds()
        {
            if (mapKindChoice == null)
            {
                return;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (HeardStation s in MapCandidates(DateTime.UtcNow))
            {
                seen.UnionWith(s.Kinds);
            }
            if (!string.IsNullOrEmpty(settings.MapKind))
            {
                seen.Add(settings.MapKind);
            }
            var list = new List<string>(seen);
            list.Sort((a, b) =>
            {
                int ia = Array.IndexOf(Aprs.KindOrder, a), ib = Array.IndexOf(Aprs.KindOrder, b);
                ia = (ia < 0) ? int.MaxValue : ia;
                ib = (ib < 0) ? int.MaxValue : ib;
                return (ia != ib) ? ia.CompareTo(ib) : string.CompareOrdinal(a, b);
            });
            if (mapKindsSet && list.Count == mapKinds.Count && list.TrueForAll(k => mapKinds.Contains(k)))
            {
                return;
            }
            mapKindsSet = true;
            mapKinds = list;
            var choices = new List<string> { "All types" };
            choices.AddRange(list);
            mapKindChoice.SetChoices(choices.ToArray(), list.IndexOf(settings.MapKind ?? "") + 1);
            PlaceMapBar();
        }

        // How many stations each choice would show, with the other filter as it is.
        private string MapKindNote(int index)
        {
            string kind = (index > 0 && index <= mapKinds.Count) ? mapKinds[index - 1] : "";
            return MapNote(kind, settings.MapAgeMinutes);
        }

        private string MapAgeNote(int index)
        {
            return MapNote(settings.MapKind, MapAgeMinutes[Math.Max(0, Math.Min(MapAgeMinutes.Length - 1, index))]);
        }

        private string MapNote(string kind, int minutes)
        {
            DateTime now = DateTime.UtcNow;
            int n = MapCandidates(now).FindAll(s => MapPasses(s, now, kind, minutes)).Count;
            return n.ToString("N0", CultureInfo.CurrentCulture);
        }

        // Stations drop off as they get older than the Heard filter: the map
        // is drawn again every few seconds while it is on.
        private void AgeMap()
        {
            if (map != null && settings.MapAgeMinutes > 0 && Clock.Now - mapAgedAt > 5000)
            {
                mapAgedAt = Clock.Now;
                RefreshMap();
            }
        }

        // A station clicked on the map: its card. null: the card goes.
        private void PickOnMap(string call)
        {
            mapPicked = call;
            map.Selected = call;
            if (call == null)
            {
                // Say where the keyboard goes before the card that has it goes (trap 29).
                if (mapCard.ContainsFocus)
                {
                    map.Focus();
                }
                mapCard.Visible = false;
                return;
            }
            FillMapCard();
            PlaceMapCard();
        }

        private void FillMapCard()
        {
            HeardStation s = stations.Find(mapPicked);
            if (s == null)
            {
                return;
            }
            Tone tone;
            Glyph picture = StationLook.Picture(s, out tone);
            double lat, lon;
            MyLocation(out lat, out lon);
            double km = Km(s, lat, lon);
            double bearing = Bearing(s, lat, lon);
            string far = double.IsNaN(km) ? "" : Geo.DistanceText(km, settings.Metric) + " " + Geo.Compass(bearing) + " of you";
            string heardAgo = "heard " + HeardList.AgoText(DateTime.UtcNow - s.LastHeardUtc);
            string where = s.LastOn.Known ? "Heard on " + s.LastOn.Text : "";
            mapCard.Fill(s.Call, picture, tone, s.What, heardAgo, far, bearing, HeardList.DetailsText(s.LastDecoded, settings.Metric), where,
                         (s.Voice != null) ? s.Voice.Text : "", Qrz.Callsign(s.Call) != null);
        }

        // Beside the station, inside the map; hidden while the station is off it.
        private void PlaceMapCard()
        {
            if (mapCard == null || mapPicked == null)
            {
                return;
            }
            Rectangle at;
            if (!map.AreaOf(mapPicked, out at))
            {
                if (mapCard.ContainsFocus)
                {
                    map.Focus();
                }
                mapCard.Visible = false;
                return;
            }
            // To the right of its callsign, else to the left of its picture:
            // the station stays in sight beside its card.
            int margin = S(8), beside = S(10);
            int x = at.Right + beside;
            if (x + mapCard.Width > map.Width - margin)
            {
                x = at.Left - beside - mapCard.Width;
            }
            x = Math.Max(margin, Math.Min(x, map.Width - margin - mapCard.Width));
            int y = Math.Max(margin, Math.Min(at.Top - S(8), map.Height - margin - mapCard.Height));
            mapCard.Location = new Point(x, y);
            mapCard.Visible = true;
        }
    }
}
