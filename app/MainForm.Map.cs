// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Maps page: the stations of the APRS page that have said where they
// are, on a map (MapView.cs), and this station. One 40 px tool bar over it:
// a search box, zoom out and in, back to this station, all the stations in
// view, the filters, how many there are, how strongly the map shows under
// the stations (Opacity: below 100% the map is washed toward its ground
// colour, so callsigns stand out on a busy map), and at the right end which
// map (Street, Topo, Dark). The search keeps on the map, as each letter is typed,
// the stations whose callsign, description, path or details have the words in
// them (as the APRS page's search); Enter fits the map to them. A click on a station opens its
// panel, which slides in over the right of the map (MapPanel.cs): all that
// is known of it, its last packets, and Message (its conversation, on the
// Messages page), Details (its window) and QRZ (its page on qrz.com, in the
// browser, the callsign without its -SSID). A station under the panel is
// brought out beside it; Escape or the cross closes it. The map is left where it was: the next start opens there.
// Center on new and Center on selected, two radio buttons, one or neither
// on (a click on the one that is on turns it off). New: the map glides to each
// station as it is heard; not while a station's panel is open, so the map
// stays where it is read. Selected: the map keeps the station whose panel is
// open in the middle of the map left of the panel, and glides after it each time it sends a new position,
// so a moving station is followed as it goes.
// Back in time: the panel's arrows (and the wheel over its time row) step
// through the places the station has been (Travel.Places), the newest, where
// it is now, being place 0; a packet's kind in the panel's list goes to the
// place it was sent from (10 December 2026); Play steps forward one place a second, from the
// oldest when it is at now, and Loop starts it again from the oldest after
// now (and makes the arrows go round: up from now to the oldest, down from
// the oldest to now). While back in time or playing, the map shows that station alone (and
// this one), at the place stepped to, with its track and a plate that
// lists the place; Live, Escape or closing the panel go back to now.
// History, a key at the left of the panel's time row (10 December 2026, in
// place of the kind of packet it sent last): on, the map shows the station
// alone with its track at now too, as Play does, and stays so until it is
// pressed again (or Live, Escape, another station); it is lit whenever the
// track is shown, so pressed while back in time or playing it goes to now.
// While it is lit, a choice under it (10 December 2026, the user's design):
// how far back the history goes, the last 10 minutes to the last week
// (Travel.HistoryMinutes, kept in settings.ini). The track, the arrows, Play
// and the count keep to the places it was at in that time (Travel.Within);
// where it is now is always kept. The rows and Propagation go by every place kept.
// The step holds to its place by time, so a new position coming in does not
// move it. Other stations are not shown where they were then: the filters
// (how long ago, direct or through a digipeater, signal) would all need
// working out for that moment, and the user's rule was to hide them unless
// that came easily (9 December 2026).
// Propagation, a tick box beside Loop (10 December 2026): a ring on the map
// round the picked station, about as far as it reaches this one direct
// (Propagation.cs: the farthest place it was heard direct from and a quarter
// more, less when its signal there was weak or it was lost nearer than
// that). The tick box is there only for a station heard direct from a place
// it gave; the two figures are in the panel's Reception group.
// Filters: a key that opens the Filters window (MapFilterForm.cs), where
// which stations stay on the map is chosen, all together: how each was heard
// (direct, and how strongly, or through a digipeater), how long ago, how far
// away, whether it names a voice frequency, the kinds of packet it sent (the
// kinds heard so far, growing as new ones come in) and what kind of station
// it is. The key is lit, with how many filters are on, while any is.
// A station that names a voice frequency in its packets (a repeater, or
// where it listens) shows it beside its callsign; its panel's Tune radio key
// puts it in the radio's VFO, with the repeater's shift and tone.
// Back (10 December 2026, the user: "if I reach out to a station and say
// hi, I can just click the back button to go back to whatever the radio was
// doing"): once the radio is on a station's frequency, that station's Tune
// radio key reads Back and puts the radio where it was before the first
// Tune radio: its channel, and its scan of the zone again when one was
// going; or its VFO's frequency, mode, squelch, offset and tones. Tuning a
// second station meanwhile keeps the first place to go back to. When the
// radio is moved off the tuned frequency some other way (its knob, the
// Channel page), there is nothing to go back to and the key is Tune radio again.
// A saved channel first (10 December 2026, the user: so that recordings are
// not spread across the VFO and a channel): when one of the radio's channels
// (All Channels, as read when the radio is found) is on the station's
// frequency in its mode and can transmit, Tune radio switches the radio to it,
// in the zone it is on when that zone has it, else in All Channels. Of several,
// the one whose offset and tone agree with the packet. The channel's own
// offset and tone are used; where the packet names others, the bar says so.
// With none, the VFO as before.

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
        private const int MapPanelPackets = 200; // the last packets a station's panel lists: hours back, to click one
        private const int MapPlayMs = 1000;     // Play: one place a second

        private Panel mapPage;
        private Panel mapBar;
        private MapView map;
        private MapPanel mapPanel;
        private Segmented mapLayerChoice;
        private TextLabel mapOpacityCaption, mapOpacityText;
        private Slider mapOpacity;                 // how strongly the map's picture shows under the stations
        private int mapRule3 = -1;                 // the rule before Opacity
        private InputBox mapSearch;
        private FlatButton mapZoomOut, mapZoomIn, mapMe, mapAll;
        private TickLabel mapFollow, mapFollowPicked;   // Center on new, Center on selected: one or neither
        private FlatButton mapFilterKey;
        private ToolTip mapTips;
        private MapFilterForm mapFilterForm;                  // the Filters window, while it is open
        private Dictionary<string, Reception> mapReceptions;   // how each station was heard in the Heard filter's time, as last drawn
        private int mapRule2 = -1;                            // the rule before the filters
        private long mapAgedAt;                               // when the map was last drawn again for the Heard filter
        private TextLabel mapCount;
        private Timer mapSave;
        private int mapRule = -1;
        private bool mapStale = true;    // stations changed while the page was not showing
        private bool mapPlaced;          // the map has been put somewhere sensible
        private string mapPicked;        // the station whose panel is open; null for none
        private double mapFollowedLat = double.NaN, mapFollowedLon = double.NaN;   // where Center on selected last took the map to it
        private string mapCountText = "";
        private string mapSaying;        // a sentence in place of the count for a while (no place for this station)
        private long mapSayingAt;
        private bool mapSayingGood;      // said in green: done; otherwise amber
        private VoiceChannel mapTuning;  // asked of the radio by Tune radio, not answered yet
        private RadioChannel mapTuningChannel;   // the saved channel Tune radio asked the radio for, not answered yet
        private int mapTuningZone;       // and the zone asked with it
        private string mapTuningCall;    // and the station's callsign
        private int mapTunedChannel;     // the saved channel Tune radio put it on; 0: its VFO
        private RadioStatus mapBefore;   // the radio before the first Tune radio, for Back; null: nothing to go back to
        private bool mapBeforeScanning;  // and its scan was going
        private long mapTunedHz;         // where Tune radio put it; 0 until the radio has said yes
        private bool mapTunedSeen;       // the radio has been seen there since: leaving it ends Back
        private bool mapGoingBack;       // Back asked, not answered
        private DateTime mapStepUtc = DateTime.MinValue;   // back in time: the place shown, by its first position's time; MinValue: now
        private bool mapPlaying;         // Play: a place a second
        private bool mapHistory;         // History: the picked station alone with its track, at now too
        private Timer mapPlay;

        private Panel BuildMapPage()
        {
            mapPage = NewPage();
            mapPage.Padding = new Padding(S(10));
            var tips = new ToolTip();
            mapTips = tips;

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
            mapOpacityCaption = Words.Line("Opacity", Theme.SmallBold, Theme.Text);
            mapOpacityCaption.Width = Theme.Measure(mapOpacityCaption.Text, mapOpacityCaption.Font).Width + S(4);
            mapOpacity = new Slider { AccessibleName = "Map opacity" };
            mapOpacity.SetRange(Settings.MapOpacityLeast, 100);
            mapOpacity.Follow(settings.MapOpacity);
            mapOpacityText = Words.Line("", Theme.SmallBold, Theme.Text);
            mapOpacityText.Width = Theme.Measure("100%", Theme.SmallBold).Width + S(4);
            ShowMapOpacity();
            mapOpacity.ValueChanged += (s, e) =>
            {
                settings.MapOpacity = mapOpacity.Value;
                map.Opacity = mapOpacity.Value;
                ShowMapOpacity();
                SaveSettings();
            };
            foreach (Control c in new Control[] { mapOpacityCaption, mapOpacity, mapOpacityText })
            {
                tips.SetToolTip(c, "How strongly the map shows under the stations.\nSlide it left to fade a busy map, so the callsigns stand out.");
            }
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
            if (settings.MapCentreOnNew && settings.MapCentreOnSelected)
            {
                settings.MapCentreOnNew = false;   // one or neither
            }
            mapFollow = new TickLabel { Text = "Center on new", Round = true, Checked = settings.MapCentreOnNew };
            mapFollow.FitWidth();
            mapFollowPicked = new TickLabel { Text = "Center on selected", Round = true, Checked = settings.MapCentreOnSelected };
            mapFollowPicked.FitWidth();
            // A click on the one that is off turns it on and the other off; on the one that is on, it goes off.
            mapFollow.CheckedChanged += (s, e) =>
            {
                settings.MapCentreOnNew = mapFollow.Checked;
                if (mapFollow.Checked)
                {
                    settings.MapCentreOnSelected = mapFollowPicked.Checked = false;
                }
                SaveSettings();
                if (mapFollow.Checked)
                {
                    FollowNew(map.Latest);
                }
            };
            mapFollowPicked.CheckedChanged += (s, e) =>
            {
                settings.MapCentreOnSelected = mapFollowPicked.Checked;
                if (mapFollowPicked.Checked)
                {
                    settings.MapCentreOnNew = mapFollow.Checked = false;
                }
                SaveSettings();
                FollowPicked();
            };
            tips.SetToolTip(mapFollow, "When a packet comes in, the map moves to the station that sent it\n(and halfway to the station it was for, when both fit). Zoom stays as it is.\n" +
                                  "With a station's panel open, the panel shows the new station too\n" +
                                  "(not while you step back in time on a station). Click it again to turn it off.");
            tips.SetToolTip(mapFollowPicked, "Keeps the station you clicked in the middle of the map, and moves with it\n" +
                                  "each time it sends a new position. Zoom stays as it is. Click it again to turn it off.");

            mapFilterKey = new FlatButton { Text = "Filters", Icon = Glyph.Filter, Compact = true, Height = StripKey, AccessibleName = "Filters" };
            mapFilterKey.FitWidth();
            mapFilterKey.Click += (s, e) => OpenMapFilters();
            ShowMapFilterKey();
            mapCount = Words.Line("", Theme.Small, Theme.TextSoft);
            mapBar.Resize += (s, e) => PlaceMapBar();
            mapBar.Paint += (s, e) =>
            {
                foreach (int rule in new[] { mapRule, mapRule2, mapRule3 })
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
            mapBar.Controls.Add(mapFollowPicked);
            mapBar.Controls.Add(mapFilterKey);
            mapBar.Controls.Add(mapCount);
            mapBar.Controls.Add(mapOpacityCaption);
            mapBar.Controls.Add(mapOpacity);
            mapBar.Controls.Add(mapOpacityText);
            TabOrder(mapSearch, mapZoomOut, mapZoomIn, mapMe, mapAll, mapFollow, mapFollowPicked, mapFilterKey, mapOpacity, mapLayerChoice);

            Card card = FillCard();
            map = new MapView(Program.DataFolder)
            {
                Dock = DockStyle.Fill,
                Layer = MapLayers.At(settings.MapLayer),
                Opacity = settings.MapOpacity,
                Metric = settings.Metric,
            };
            map.MarkClicked += PickOnMap;
            map.MarkOpened += ShowStation;
            map.ViewChanged += OnMapMoved;
            map.Held = () => settings.MapCentreOnSelected ? mapPicked : null;   // a zoom keeps it in the middle
            map.LatestClicked += GoToLatest;
            map.Resize += (s, e) => mapPanel?.Place();

            mapPanel = new MapPanel();
            mapPanel.MessageKey.Click += (s, e) => StartMessageTo(mapPicked);
            mapPanel.DetailsKey.Click += (s, e) => ShowStation(mapPicked);
            tips.SetToolTip(mapPanel.DetailsKey, "Open the station's window: every packet kept from it, and Save as CSV");
            mapPanel.QrzKey.Click += (s, e) => OpenQrz(mapPicked);
            tips.SetToolTip(mapPanel.QrzKey, "Look this callsign up on qrz.com, in the browser");
            mapPanel.TuneKey.Click += (s, e) =>
            {
                if (mapPanel.TuneIsBack)
                {
                    TuneBack();
                }
                else
                {
                    TuneToStation(mapPicked);
                }
            };
            tips.SetToolTip(mapPanel.TuneKey, TuneKeyTip(false));
            mapPanel.CloseKey.Click += (s, e) => PickOnMap(null);
            tips.SetToolTip(mapPanel.CloseKey, "Close (Escape)");
            mapPanel.EarlierKey.Click += (s, e) => StepMap(-1);
            tips.SetToolTip(mapPanel.EarlierKey, "Its position before this one, back in time\n(or turn the mouse wheel over this row)");
            mapPanel.LaterKey.Click += (s, e) => StepMap(1);
            tips.SetToolTip(mapPanel.LaterKey, "Its position after this one, toward now\n(or turn the mouse wheel over this row)");
            mapPanel.Stepped += StepMap;
            mapPanel.PlacePicked += back =>
            {
                StopMapPlay();
                ShowMapPlace(MapPlaces(), back);
            };
            mapPanel.HistoryKey.Click += (s, e) => ToggleMapHistory();
            tips.SetToolTip(mapPanel.HistoryKey, "Show where this station has been: a line on the map, with this station alone.\n" +
                                                 "Press again to bring the other stations back (Escape)");
            int spanAt = Array.IndexOf(Travel.HistoryMinutes, settings.MapHistoryMinutes);
            mapPanel.HistorySpan.SetChoices(Travel.HistoryText, (spanAt >= 0) ? spanAt : Travel.HistoryMinutes.Length - 1);
            mapPanel.HistorySpan.SelectedIndexChanged += (s, e) => SetMapHistorySpan(Travel.HistoryMinutes[Math.Max(0, mapPanel.HistorySpan.SelectedIndex)]);
            tips.SetToolTip(mapPanel.HistorySpan, "How far back its line on the map goes: only the positions it was at in this time.\n" +
                                                  "Play and the arrows keep to them too.");
            mapPanel.LiveKey.Click += (s, e) => MapToLive();
            tips.SetToolTip(mapPanel.LiveKey, "Back to where it is now: the other stations come back (Escape)");
            mapPanel.PlayKey.Click += (s, e) => PlayMap();
            tips.SetToolTip(mapPanel.PlayKey, "Go through its positions one a second, up to now\n(from the oldest when it is at now)");
            mapPanel.LoopTick.CheckedChanged += (s, e) =>
            {
                if (settings.MapPlayLoop != mapPanel.LoopTick.Checked)
                {
                    settings.MapPlayLoop = mapPanel.LoopTick.Checked;
                    SaveSettings();
                    RefreshMapNow();   // the arrows: at the ends too with Loop
                }
            };
            tips.SetToolTip(mapPanel.LoopTick, "When Play reaches now, start again from the oldest position;\nthe arrows go round the same way");
            mapPanel.ReachTick.CheckedChanged += (s, e) =>
            {
                if (settings.MapPropagation != mapPanel.ReachTick.Checked)
                {
                    settings.MapPropagation = mapPanel.ReachTick.Checked;
                    SaveSettings();
                    RefreshMapNow();   // the ring on, or off
                }
            };
            tips.SetToolTip(mapPanel.ReachTick, "A ring on the map round this station: about how far it reaches this one direct.\n" +
                                               "A rough figure: the farthest place it was heard direct from and a quarter more,\n" +
                                               "less when its signal out there was weak or it was lost nearer than that.");
            mapPanel.EscapePressed += MapEscape;
            map.EscapePressed += MapEscape;
            map.TrackClicked += i =>
            {
                StopMapPlay();
                List<TravelPlace> places = MapPlaces();
                ShowMapPlace(places, places.Count - 1 - i);
            };
            mapPlay = new Timer { Interval = MapPlayMs };
            mapPlay.Tick += (s, e) => MapPlayTick();
            map.Controls.Add(mapPanel);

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
            if (mapBar == null || mapCount == null || mapOpacityText == null)
            {
                return;   // not all built yet
            }
            int pad = StripPad, y = (StripHigh - StripKey) / 2, gap = S(14);
            // Street, Topo, Dark always at the right end. On a narrow window the
            // search box gives up width first (down to 140 px), then Center on me
            // and All stations their words (the pictures and tips stay), then
            // Center on new and selected go, then Opacity, so that Filters stays; past that,
            // what still runs under the map choice is hidden, Filters first.
            // Opacity sits just before the map choice.
            int layerAt = mapBar.Width - pad - mapLayerChoice.Width;
            int track = S(110);
            int opacityWidth = mapOpacityCaption.Width + S(6) + track + S(8) + mapOpacityText.Width;
            bool opacityOn = true;
            Func<int> end = () => opacityOn ? layerAt - gap * 2 - opacityWidth : layerAt;
            MapKeyWords(true);
            mapFollow.Visible = true;
            int followWidth = mapFollow.Width + S(10) + mapFollowPicked.Width;
            Func<int> rest = () => mapZoomOut.Width + S(6) + mapZoomIn.Width + mapMe.Width + S(6) + mapAll.Width
                     + (mapFollow.Visible ? followWidth + gap : 0)
                     + mapFilterKey.Width + S(160) + gap * 6;
            if (end() - pad - rest() < S(140))
            {
                MapKeyWords(false);
            }
            if (end() - pad - rest() < S(140))
            {
                mapFollow.Visible = false;
            }
            if (end() - pad - rest() < S(140))
            {
                opacityOn = false;
            }
            int searchWidth = Math.Max(S(140), Math.Min(S(220), end() - pad - rest()));
            mapSearch.SetBounds(pad, y, searchWidth, StripKey);
            mapRule = mapSearch.Right + gap;
            mapZoomOut.Location = new Point(mapRule + gap, y);
            mapZoomIn.Location = new Point(mapZoomOut.Right + S(6), y);
            mapMe.Location = new Point(mapZoomIn.Right + gap, y);
            mapAll.Location = new Point(mapMe.Right + S(6), y);
            mapFollow.SetBounds(mapAll.Right + gap, y, mapFollow.Width, StripKey);
            mapFollowPicked.SetBounds(mapFollow.Right + S(10), y, mapFollowPicked.Width, StripKey);
            mapRule2 = (mapFollow.Visible ? mapFollowPicked.Right : mapAll.Right) + gap;
            mapFilterKey.Location = new Point(mapRule2 + gap, y);
            int x = mapFilterKey.Right + gap;
            mapLayerChoice.Location = new Point(Math.Max(mapZoomIn.Right + gap, layerAt), y);
            int stop = mapLayerChoice.Left;
            if (opacityOn)
            {
                int ox = mapLayerChoice.Left - gap - opacityWidth;
                mapRule3 = ox - gap;
                stop = mapRule3;
                mapOpacityCaption.SetBounds(ox, y, mapOpacityCaption.Width, StripKey);
                mapOpacity.SetBounds(mapOpacityCaption.Right + S(6), 0, track, StripHigh);
                mapOpacityText.SetBounds(mapOpacity.Right + S(8), y, mapOpacityText.Width, StripKey);
            }
            else
            {
                mapRule3 = -1;
            }
            mapOpacityCaption.Visible = mapOpacity.Visible = mapOpacityText.Visible = opacityOn;
            bool filterFits = mapFilterKey.Right + gap <= stop;
            mapFilterKey.Visible = filterFits;
            mapFollow.Visible = mapFollow.Visible && mapFollowPicked.Right + gap <= stop;
            mapFollowPicked.Visible = mapFollow.Visible;
            mapAll.Visible = mapAll.Right + gap <= stop;
            mapMe.Visible = mapMe.Right + gap <= stop;
            if (!filterFits)
            {
                mapRule2 = -1;
            }
            mapCount.Visible = x + S(40) < stop - gap;
            mapCount.SetBounds(x, y, Math.Max(0, stop - gap - x), StripKey);
            mapBar.Invalidate();
        }

        // The opacity in figures, beside its slider.
        private void ShowMapOpacity()
        {
            mapOpacityText.Text = mapOpacity.Value.ToString(CultureInfo.CurrentCulture) + "%";
        }

        // Center on me and All stations with their words, or as pictures alone.
        private void MapKeyWords(bool words)
        {
            string me = words ? "Center on me" : "", all = words ? "All stations" : "";
            if (mapMe.Text != me)
            {
                mapMe.Text = me;
                mapAll.Text = all;
                mapMe.AccessibleName = "Center on me";
                mapAll.AccessibleName = "All stations";
                if (words)
                {
                    mapMe.FitWidth();
                    mapAll.FitWidth();
                }
                else
                {
                    mapMe.Width = mapAll.Width = StripKey;
                }
            }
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
        // marks its station, and goes to it when Center on new is on.
        private void MapHeard(HeardStation s)
        {
            if (map == null || s == null)
            {
                return;
            }
            string to = (s.LastDecoded != null) ? s.LastDecoded.Addressee : null;
            map.ShowLatest(s.Call, to, s.What, s.LastHeardUtc.ToLocalTime());
            if (settings.MapCentreOnNew)
            {
                FollowNew(s.Call);
            }
        }

        // Center on new: the map goes to the station heard last, and an open
        // panel turns to it. Not while back in time on the picked station; a
        // station not on the map (no position, or filtered out), or this one,
        // leaves the panel as it is.
        private void FollowNew(string call)
        {
            if (map == null || MapPast)
            {
                return;
            }
            if (MapPanelOpen && call != null && !string.Equals(call, mapPicked, StringComparison.OrdinalIgnoreCase)
                && (myCall == null || !string.Equals(call, myCall, StringComparison.OrdinalIgnoreCase)))
            {
                if (mapStale)
                {
                    RefreshMapNow();   // the new station may not be among the marks yet
                }
                if (map.Bring(call) != null)
                {
                    PickOnMap(call);
                }
            }
            BringMapToLatest();
        }

        // A station's panel is open over the map.
        private bool MapPanelOpen
        {
            get { return mapPanel != null && mapPanel.Open; }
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

        // Center on selected: the map glides to the station whose panel is open,
        // in the middle of what the panel leaves of the map.
        private void FollowPicked()
        {
            if (map == null || mapPicked == null || !settings.MapCentreOnSelected)
            {
                return;
            }
            MapMark m = map.Bring(mapPicked);
            if (m != null)
            {
                mapFollowedLat = m.Latitude;
                mapFollowedLon = m.Longitude;
                mapPlaced = true;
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

        // The plate naming the last station heard, clicked: the map goes to it
        // and opens its panel; a station that sent no position opens its window.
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
            ApiHears(text);
            mapSaying = text;
            mapSayingAt = Clock.Now;
            mapSayingGood = good;
            UpdateMapCount();
        }

        // Tune radio on a station's panel: the radio's VFO to the frequency it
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
            if (mapGoingBack)
            {
                return;   // Back is on its way
            }
            if (mapBefore == null)
            {
                mapBefore = now.Radio;   // where Back goes
                mapBeforeScanning = now.Meter != null && now.Meter.Scanning;
            }
            if (mapTuning != null || mapTuningChannel != null)
            {
                return;   // the radio has not answered the last one
            }
            int zone;
            RadioChannel saved = SavedChannelFor(v, now.Radio, out zone);
            bool scanning = now.Meter != null && now.Meter.Scanning;
            if (saved != null && !now.Radio.IsVfo && now.Radio.Channel == saved.Number && !scanning)
            {
                SayOnMapBar("The radio is already on " + saved.Name + ", " + v.FrequencyText + " MHz.", true);
                return;
            }
            if (mapBefore == null)
            {
                mapBefore = now.Radio;   // where Back goes
                mapBeforeScanning = scanning;
            }
            if (saved != null)
            {
                mapTuningChannel = saved;
                mapTuningZone = zone;
                mapTuningCall = s.Call;
                mapTuning = v;   // kept for a VFO tune, should the channel be gone
                AddDetail("Asking the radio to switch to its channel " + saved.Name + " (zone " + zone.ToString(CultureInfo.InvariantCulture) +
                          ", channel " + saved.Number.ToString(CultureInfo.InvariantCulture) + "), on " + s.Call + "'s " + v.FrequencyText + " MHz.");
                SayOnMapBar("Switching the radio to " + saved.Name + "...", true);
                worker.Select(zone, saved.Number);
                return;
            }
            TuneVfoToStation(s.Call, v, now.Radio);
        }

        private void TuneVfoToStation(string call, VoiceChannel v, RadioStatus radio)
        {
            mapTuning = v;
            AddDetail("Asking the radio to tune its VFO to " + call + "'s " + v.Text +
                      (radio.KnowsRepeater ? "." : ": the frequency alone, as its firmware cannot set a shift or a tone."));
            SayOnMapBar("Tuning the radio to " + v.FrequencyText + " MHz...", true);
            worker.TuneTo(v);
        }

        // The radio's saved channel for a station's frequency (VoiceChannel.Fits),
        // and the zone to ask for it in: the one the radio is on when that
        // has it, else All Channels. Null when none fits, or the radio's
        // channels have not been read yet.
        private RadioChannel SavedChannelFor(VoiceChannel v, RadioStatus radio, out int zone)
        {
            zone = AllChannelsZone();
            List<RadioChannel> all, here = null;
            if (zone == int.MinValue || !channelsOf.TryGetValue(zone, out all))
            {
                return null;
            }
            if (!radio.IsVfo)
            {
                channelsOf.TryGetValue(radio.Zone, out here);
            }
            RadioChannel best = null;
            int bestFit = -1;
            bool bestHere = false;
            foreach (RadioChannel c in all)
            {
                int fit = v.Fits(c);
                bool inHere = here != null && here.Exists(x => x.Number == c.Number);
                if (fit > bestFit || (fit == bestFit && fit >= 0 && inHere && !bestHere))
                {
                    best = c;
                    bestFit = fit;
                    bestHere = inHere;
                }
            }
            if (best != null && bestHere)
            {
                zone = radio.Zone;
            }
            return best;
        }

        // The radio's answer to Tune radio's switch to a saved channel. True
        // when it was for it. A channel gone from the radio since its list was
        // read: the lists are read again and the VFO is tuned instead.
        private bool MapChannelFinished(int zone, int channel, string result)
        {
            RadioChannel c = mapTuningChannel;
            VoiceChannel v = mapTuning;
            if (c == null || zone != mapTuningZone || channel != c.Number)
            {
                return false;
            }
            mapTuningChannel = null;
            mapTuning = null;
            AddDetail("Switch to " + c.Name + ": " + result + ".");
            LinkSnapshot now = Fresh();
            if (result == "ok")
            {
                mapTunedHz = v.RxHz;
                mapTunedChannel = c.Number;
                mapTunedSeen = false;
                UpdateTuneBack();
                var differs = v.Differences(c);
                var what = new List<string>();
                foreach (KeyValuePair<string, string> d in differs)
                {
                    AddDetail(c.Name + " is used as it is saved: its " + d.Key + " differs from the packet's (" + d.Value + ").");
                    what.Add(d.Key);
                }
                SayOnMapBar("The radio is on its channel " + c.Name + ", " + v.FrequencyText + " MHz" +
                            ((what.Count > 0) ? ". The station names another " + string.Join(" and ", what) + ": see Details." : "."), true);
                return true;
            }
            if ((result == "no such zone" || result == "no such channel") && now != null)
            {
                ForgetChannels();
                EnsureChannels();
                TuneVfoToStation(mapTuningCall, v, now.Radio);
                return true;
            }
            if (mapTunedHz == 0)
            {
                mapBefore = null;   // it never left: nothing to go back to
            }
            SayOnMapBar(WhyNot(result, "The radio is not connected, so it could not be switched.", "The radio did not switch: "));
            return true;
        }

        // The radio's answer to Tune radio. True when it was for it.
        private bool MapTuneFinished(long hz, bool ok, string result)
        {
            VoiceChannel v = mapTuning;
            if (v == null || v.RxHz != hz || mapTuningChannel != null)
            {
                return false;
            }
            mapTuning = null;
            LinkSnapshot now = Fresh();
            if (ok)
            {
                mapTunedHz = v.RxHz;
                mapTunedChannel = 0;
                mapTunedSeen = false;
                UpdateTuneBack();
            }
            else if (mapTunedHz == 0)
            {
                mapBefore = null;   // it never left: nothing to go back to
            }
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

        private static string TuneKeyTip(bool back)
        {
            return back ? "Put the radio back where it was before Tune radio: its channel (and its scan, if one was going), or its VFO as it was"
                        : "Put the radio on your saved channel for the frequency this station names; with none saved,\n" +
                          "put the frequency into the radio's VFO, with the repeater's shift and tone.\n" +
                          "The radio leaves the APRS frequency: packets are not heard until it goes back. Back then returns it.";
        }

        // Back on a station's panel: the radio where it was before Tune radio.
        private void TuneBack()
        {
            RadioStatus was = mapBefore;
            if (was == null || mapGoingBack || mapTuning != null || mapTuningChannel != null)
            {
                return;
            }
            LinkSnapshot now = Fresh();
            if (now == null || worker == null)
            {
                SayOnMapBar("The radio is not connected.");
                return;
            }
            mapGoingBack = true;
            if (was.IsVfo)
            {
                AddDetail("Asking the radio to go back to its VFO as it was: " + was.FrequencyText + " " + was.ModeText +
                          ((was.OffsetText.Length > 0) ? ", " + was.OffsetText + " MHz" : "") + ((was.ToneText.Length > 0) ? ", " + was.ToneText : "") + ".");
                SayOnMapBar("Taking the radio back to " + was.FrequencyText + "...", true);
                worker.TuneBack(was);
            }
            else
            {
                AddDetail("Asking the radio to go back to " + was.WhereText + " (zone " + was.Zone.ToString(CultureInfo.InvariantCulture) +
                          ", channel " + was.Channel.ToString(CultureInfo.InvariantCulture) + ")" + (mapBeforeScanning ? ", and to scan again." : "."));
                SayOnMapBar("Taking the radio back to " + was.WhereText + "...", true);
                worker.Select(was.Zone, was.Channel);
            }
        }

        // The radio's answer to Back's TUNE (hz) or SELECT (zone and
        // channel). True when it was for it.
        private bool MapBackFinished(long hz, int zone, int channel, string result)
        {
            RadioStatus was = mapBefore;
            if (!mapGoingBack || was == null || (was.IsVfo ? hz != was.FrequencyHz : (hz != 0 || zone != was.Zone || channel != was.Channel)))
            {
                return false;
            }
            mapGoingBack = false;
            if (result != "ok")
            {
                AddDetail("Back: " + result + ".");
                if (result == "no such zone" || result == "no such channel")
                {
                    ForgetTuneBack();
                    SayOnMapBar("The radio's channels have changed since: put it on its channel from the Channel page.");
                }
                else
                {
                    SayOnMapBar(WhyNot(result, "The radio is not connected, so it could not go back.", "The radio did not go back: "));
                }
                return true;
            }
            bool scan = !was.IsVfo && mapBeforeScanning;
            ForgetTuneBack();
            if (scan)
            {
                scanStartAsked = true;
                scanStartAskedAt = Clock.Now;
                worker.Scan(Connection.ScanStart);
            }
            SayOnMapBar("The radio is back on " + (was.IsVfo ? was.FrequencyText + ", on its VFO" : was.WhereText) + (scan ? ", scanning." : "."), true);
            return true;
        }

        private void ForgetTuneBack()
        {
            mapBefore = null;
            mapTunedHz = 0;
            mapTunedChannel = 0;
            mapTunedSeen = false;
            mapGoingBack = false;
            UpdateTuneBack();
        }

        // Several times a second: whether there is still somewhere to go back
        // to, and whether the open panel's key is Tune radio or Back.
        private void UpdateTuneBack()
        {
            if (mapPanel == null)
            {
                return;
            }
            LinkSnapshot now = Fresh();
            if (mapBefore != null && mapTunedHz > 0 && mapTuning == null && !mapGoingBack && now != null)
            {
                bool there = (mapTunedChannel > 0) ? !now.Radio.IsVfo && now.Radio.Channel == mapTunedChannel
                                                   : now.Radio.IsVfo && now.Radio.FrequencyHz == mapTunedHz;
                if (there)
                {
                    mapTunedSeen = true;
                }
                else if (mapTunedSeen)
                {
                    mapBefore = null;   // moved off it some other way: nothing to go back to
                    mapTunedHz = 0;
                    mapTunedChannel = 0;
                    mapTunedSeen = false;
                }
            }
            HeardStation s = (mapPicked != null) ? stations.Find(mapPicked) : null;
            bool back = mapBefore != null && mapTunedHz > 0 && s != null && s.Voice != null && s.Voice.RxHz == mapTunedHz;
            if (back != mapPanel.TuneIsBack)
            {
                mapPanel.ShowTuneBack(back);
                mapTips.SetToolTip(mapPanel.TuneKey, TuneKeyTip(back));
            }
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

        // The stations the APRS page lists that have said where they are, but
        // this station.
        private List<HeardStation> MapCandidates(DateTime now)
        {
            var list = new List<HeardStation>();
            foreach (HeardStation s in stations.Stations())
            {
                if (s.Position == null)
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

        // Through the filters (MapFilter) and the search: it has the words
        // searched for; it sent a ticked kind of packet (any packet, when all
        // are ticked) within the time; it was heard as asked in that time, as
        // `heard` (MapReceptions for the filter's time) says, direct winning;
        // it is a ticked kind of station; it is within the distance of this
        // station (at lat, lon; any distance while this station's place is not
        // known); it names a voice frequency, when asked.
        private bool MapPasses(HeardStation s, DateTime now, MapFilter f, Dictionary<string, Reception> heard, double lat, double lon)
        {
            Reception r = null;
            if (heard != null)
            {
                heard.TryGetValue(s.Call, out r);
            }
            if (r != null && r.Direct)
            {
                if (!f.Direct)
                {
                    return false;
                }
                if (f.Signal > 0)
                {
                    if (!r.BestDirectDbm.HasValue ||
                        ((f.Signal == 1) ? r.BestDirectDbm.Value < RadioMeter.S9Dbm : r.BestDirectDbm.Value >= RadioMeter.WeakDbm))
                    {
                        return false;
                    }
                }
            }
            else if (!f.Digi)
            {
                return false;
            }
            if (f.VoiceOnly && s.Voice == null)
            {
                return false;
            }
            if (f.HideLooks.Count > 0 && f.HideLooks.Contains(StationLook.LookOf(s)))
            {
                return false;
            }
            if (f.Within > 0 && !double.IsNaN(lat))
            {
                double km = Km(s, lat, lon);
                if (double.IsNaN(km) || km > f.Within * (settings.Metric ? 1.0 : 1.609344))
                {
                    return false;
                }
            }
            string find = MapFind;
            if (find.Length > 0 && !Has(s.Call, find) && !Has(s.What, find) && !Has(s.Via, find) &&
                !Has(HeardList.DetailsText(s.LastDecoded, settings.Metric, settings.WeatherCelsius), find))
            {
                return false;
            }
            if (f.HideKinds.Count == 0)
            {
                return f.Minutes <= 0 || (now - s.LastHeardUtc).TotalMinutes <= f.Minutes;
            }
            foreach (string kind in s.Kinds)
            {
                if (f.HideKinds.Contains(kind))
                {
                    continue;
                }
                DateTime t = s.SentUtc(kind);
                if (t != DateTime.MinValue && (f.Minutes <= 0 || (now - t).TotalMinutes <= f.Minutes))
                {
                    return true;
                }
            }
            return false;
        }

        private string MapFind
        {
            get { return (mapSearch != null) ? mapSearch.Text.Trim() : ""; }
        }

        private bool MapFiltered
        {
            get { return settings.MapFilter.CountOn > 0 || MapFind.Length > 0; }
        }

        // How each station was heard in the last `minutes` (0: in every packet kept).
        private Dictionary<string, Reception> MapReceptions(DateTime now, int minutes)
        {
            return stations.Receptions((minutes > 0) ? now.AddMinutes(-minutes) : DateTime.MinValue);
        }

        // The digipeater a packet came through, as the panel says it: its callsign,
        // or "a digipeater" when it left only an alias (WIDE2) in the path. Null: direct.
        private static string ViaName(PacketRecord p)
        {
            Ax25Address via = (p != null) ? p.Frame.HeardVia : null;
            return (via == null) ? null : via.IsAlias ? "a digipeater" : via.ToString();
        }

        // The stations through the filters, oldest first; and this station last.
        private List<MapMark> MapMarks()
        {
            if (MapPast)
            {
                List<MapMark> past = PastMarks();
                if (past != null)
                {
                    return past;
                }
            }
            DateTime now = DateTime.UtcNow;
            List<HeardStation> list = new List<HeardStation>();
            var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            MapFilter f = settings.MapFilter;
            Dictionary<string, Reception> heard = MapReceptions(now, f.Minutes);
            mapReceptions = heard;
            double myLat, myLon;
            MyLocation(out myLat, out myLon);
            foreach (HeardStation s in MapCandidates(now))
            {
                if (MapPasses(s, now, f, heard, myLat, myLon))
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
                Reception r;
                heard.TryGetValue(s.Call, out r);
                bool direct = r != null && r.Direct;
                Ax25Address via = (r != null && !direct) ? r.Last.Frame.HeardVia : null;
                marks.Add(new MapMark
                {
                    Direct = direct,
                    Bars = (direct && r.BestDirectDbm.HasValue) ? RadioMeter.Bars(r.BestDirectDbm.Value) : 0,
                    Via = (via != null && !via.IsAlias) ? via.ToString() : null,
                    Call = s.Call,
                    Latitude = s.Position.Latitude,
                    Longitude = s.Position.Longitude,
                    Picture = picture,
                    Tone = tone,
                    Old = (now - s.LastHeardUtc).TotalMinutes > MapOldMinutes,
                    Frequency = (s.Voice != null) ? s.Voice.TabText : null,
                    Heading = (s.Travel != null) ? s.Travel.HeadingNow(now) : double.NaN,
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

        // ------------------------------------------------------------------
        // Back in time: the picked station's places.

        // Back in time, playing or History: the map shows the picked station
        // alone, with its track.
        private bool MapPast
        {
            get { return mapPicked != null && (mapStepUtc != DateTime.MinValue || mapPlaying || mapHistory); }
        }

        // History: its track on, where it is now; off (lit, by History or
        // back in time or playing), back to now with the other stations.
        private void ToggleMapHistory()
        {
            if (MapPast)
            {
                MapToLive();
                return;
            }
            mapHistory = true;
            ShowMapPlace(MapPlaces(), 0);
        }

        // The picked station's places, the newest (where it is now) first, in
        // the time chosen under History.
        private List<TravelPlace> MapPlaces()
        {
            HeardStation s = (mapPicked != null) ? stations.Find(mapPicked) : null;
            return (s != null) ? Travel.Within(Travel.Places(s.Fixes), settings.MapHistoryMinutes, DateTime.UtcNow) : new List<TravelPlace>();
        }

        // The choice under History: how far back. Play goes on, within it.
        private void SetMapHistorySpan(int minutes)
        {
            if (settings.MapHistoryMinutes == minutes)
            {
                return;
            }
            settings.MapHistoryMinutes = minutes;
            int at = Array.IndexOf(Travel.HistoryMinutes, minutes);
            if (at >= 0 && mapPanel.HistorySpan.SelectedIndex != at)
            {
                mapPanel.HistorySpan.Choose(at);
            }
            SaveSettings();
            RefreshMapNow();
        }

        // How many places back the panel shows: 0 for now. Held by time, so
        // a place added at the new end leaves it on the same place.
        private int MapBack(List<TravelPlace> places)
        {
            if (mapStepUtc == DateTime.MinValue || places.Count < 2)
            {
                return 0;
            }
            for (int i = 0; i < places.Count; i++)
            {
                if (places[i].FirstUtc <= mapStepUtc)
                {
                    return i;
                }
            }
            return places.Count - 1;
        }

        // The arrows and the wheel: +1 a place toward now, -1 back. Stops Play.
        // With Loop they go round as Play does: after now the oldest, and
        // before the oldest now.
        private void StepMap(int later)
        {
            StopMapPlay();
            List<TravelPlace> places = MapPlaces();
            int back = MapBack(places) - later;
            if (settings.MapPlayLoop && places.Count >= 2)
            {
                back = (back + places.Count) % places.Count;
            }
            ShowMapPlace(places, back);
        }

        // The panel and the map at the place `back` places back (0: now).
        private void ShowMapPlace(List<TravelPlace> places, int back)
        {
            back = Math.Max(0, Math.Min(places.Count - 1, back));
            mapStepUtc = (back <= 0) ? DateTime.MinValue : places[back].FirstUtc;
            RefreshMapNow();
            if (mapPicked != null && !settings.MapCentreOnSelected)
            {
                map.ShowMark(mapPicked);   // (Center on selected has glided to it)
            }
        }

        private void MapToLive()
        {
            StopMapPlay();
            mapHistory = false;
            ShowMapPlace(MapPlaces(), 0);
        }

        private void MapEscape()
        {
            if (MapPast)
            {
                MapToLive();
            }
            else
            {
                PickOnMap(null);
            }
        }

        // Play, or Pause while playing (where it is: back in time, or at now
        // with the other stations back).
        private void PlayMap()
        {
            if (mapPlaying)
            {
                StopMapPlay();
                RefreshMapNow();
                return;
            }
            List<TravelPlace> places = MapPlaces();
            if (places.Count < 2)
            {
                return;
            }
            mapPlaying = true;
            int back = MapBack(places);
            ShowMapPlace(places, (back == 0) ? places.Count - 1 : back);
            mapPlay.Stop();
            mapPlay.Start();
        }

        // A place forward each second. At now: again from the oldest with
        // Loop; without, it stops there and the other stations come back.
        private void MapPlayTick()
        {
            if (!mapPlaying || mapPicked == null)
            {
                StopMapPlay();
                return;
            }
            List<TravelPlace> places = MapPlaces();
            int back = MapBack(places);
            if (back > 0)
            {
                ShowMapPlace(places, back - 1);
            }
            else if (settings.MapPlayLoop && places.Count >= 2)
            {
                ShowMapPlace(places, places.Count - 1);
            }
            else
            {
                StopMapPlay();
                ShowMapPlace(places, 0);
            }
        }

        private void StopMapPlay()
        {
            mapPlaying = false;
            if (mapPlay != null)
            {
                mapPlay.Stop();
            }
        }

        // Back in time: the picked station at the place shown, and this
        // station. Null when the picked one is gone or has no place.
        private List<MapMark> PastMarks()
        {
            HeardStation s = stations.Find(mapPicked);
            List<TravelPlace> places = MapPlaces();
            if (s == null || s.Position == null || places.Count == 0)
            {
                return null;
            }
            DateTime now = DateTime.UtcNow;
            int back = MapBack(places);
            Tone tone;
            Glyph picture = StationLook.Picture(s, out tone);
            var mark = new MapMark { Call = s.Call, Picture = picture, Tone = tone };
            if (back == 0)
            {
                // Now (playing): where it is, as heard in the Heard filter's time.
                Reception r = null;
                if (mapReceptions != null)
                {
                    mapReceptions.TryGetValue(s.Call, out r);
                }
                mark.Latitude = s.Position.Latitude;
                mark.Longitude = s.Position.Longitude;
                mark.Direct = r != null && r.Direct;
                mark.Bars = (mark.Direct && r.BestDirectDbm.HasValue) ? RadioMeter.Bars(r.BestDirectDbm.Value) : 0;
                mark.Heading = (s.Travel != null) ? s.Travel.HeadingNow(now) : double.NaN;
                mark.Frequency = (s.Voice != null) ? s.Voice.TabText : null;
            }
            else
            {
                // Then: its first position at that place, as that packet was heard;
                // the arrow the way it came, when it came moving and did not stand.
                TravelPlace at = places[back];
                Reception heard = HeardAt(s.Call, at);
                mark.Latitude = at.Latitude;
                mark.Longitude = at.Longitude;
                mark.Direct = heard != null && heard.Direct;
                mark.Bars = (mark.Direct && heard.BestDirectDbm.HasValue) ? RadioMeter.Bars(heard.BestDirectDbm.Value) : 0;
                mark.Heading = (!double.IsNaN(at.SpeedKmh) && at.StoodText().Length == 0) ? at.HeadingDeg : double.NaN;
            }
            var marks = new List<MapMark> { mark };
            double lat, lon;
            MyLocation(out lat, out lon);
            if (!double.IsNaN(lat))
            {
                marks.Insert(0, new MapMark { Call = myCall ?? "This station", Latitude = lat, Longitude = lon, Me = true });
            }
            return marks;
        }

        // How a station was heard while at a place, by the live view's rules
        // over its time there: any packet direct wins, with the strongest
        // direct reading. The first position's packet when none is kept.
        private Reception HeardAt(string call, TravelPlace at)
        {
            Reception r = stations.ReceptionOf(call, at.FirstUtc, at.LastUtc);
            PacketRecord p = at.Packet;
            if (r == null && p != null)
            {
                r = new Reception { Last = p, LastDirect = p.Direct, Direct = p.Direct, BestDirectDbm = p.Direct ? p.On.Dbm : null };
            }
            return r;
        }

        // The map's plate and track back in time; none at now.
        private void ShowMapPast()
        {
            if (!MapPast)
            {
                map.History = null;
                map.Track = null;
                return;
            }
            List<TravelPlace> places = MapPlaces();
            int back = MapBack(places);
            var track = new List<PointF>(places.Count);
            for (int i = places.Count - 1; i >= 0; i--)
            {
                track.Add(new PointF((float)places[i].Longitude, (float)places[i].Latitude));
            }
            map.Track = track;
            map.History = PlaceText(places, back);
        }

        // The plate on the map back in time, a line each: Time 10:07:18,
        // Position 19 of 23, At position 26 min (or "< 1 minute", the user's
        // words), Heading NE 42°, Avg speed
        // 42 mph. Heading and speed are left out where they are not known
        // (the oldest place kept; a gap too long to say how fast it went).
        private List<KeyValuePair<string, string>> PlaceText(List<TravelPlace> places, int back)
        {
            TravelPlace at = places[back];
            var lines = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("Time", WhenText(at.FirstUtc)),
                new KeyValuePair<string, string>("Position", back.ToString("N0", CultureInfo.CurrentCulture) + " of " + (places.Count - 1).ToString("N0", CultureInfo.CurrentCulture)),
                new KeyValuePair<string, string>("At position", ((at.LastUtc - at.FirstUtc).TotalMinutes < 1) ? "< 1 minute" : Travel.SpanText(at.LastUtc - at.FirstUtc)),
            };
            if (!double.IsNaN(at.HeadingDeg))
            {
                lines.Add(new KeyValuePair<string, string>("Heading", Geo.Compass(at.HeadingDeg) + " " + Math.Round(at.HeadingDeg).ToString("0", CultureInfo.InvariantCulture) + "°"));
            }
            if (!double.IsNaN(at.SpeedKmh))
            {
                lines.Add(new KeyValuePair<string, string>("Avg speed", Travel.SpeedText(at.SpeedKmh, settings.Metric)));
            }
            return lines;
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
            List<MapMark> marks = MapMarks();
            map.Metric = settings.Metric;
            map.SetMarks(marks);

            int shown = marks.FindAll(m => !m.Me).Count;
            int without = 0;
            DateTime now = DateTime.UtcNow;
            foreach (HeardStation s in stations.Stations())
            {
                if (s.Position == null)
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
            ShowMapPast();
            if (MapPast)
            {
                mapCountText = mapPicked + (mapPlaying ? ", playing its positions" : (mapStepUtc != DateTime.MinValue) ? ", back in time" : ", its history") + ": other stations hidden";
            }
            UpdateMapCount();
            if (mapFilterForm != null)
            {
                mapFilterForm.Recount();
            }

            if (mapPicked != null)
            {
                MapMark picked = marks.Find(m => m.Call == mapPicked);
                if (picked != null)
                {
                    FillMapPanel();
                    if (picked.Latitude != mapFollowedLat || picked.Longitude != mapFollowedLon)
                    {
                        FollowPicked();   // it has moved: after it
                    }
                }
                else
                {
                    PickOnMap(null);
                }
            }
        }

        // The kinds of packet in the Filters window: those the stations with a
        // place have sent, in Aprs.KindOrder, and those unticked even when no
        // station has sent one.
        private List<string> MapKindList()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (HeardStation s in MapCandidates(DateTime.UtcNow))
            {
                seen.UnionWith(s.Kinds);
            }
            seen.UnionWith(settings.MapFilter.HideKinds);
            var list = new List<string>(seen);
            list.Sort((a, b) =>
            {
                int ia = Array.IndexOf(Aprs.KindOrder, a), ib = Array.IndexOf(Aprs.KindOrder, b);
                ia = (ia < 0) ? int.MaxValue : ia;
                ib = (ib < 0) ? int.MaxValue : ib;
                return (ia != ib) ? ia.CompareTo(ib) : string.CompareOrdinal(a, b);
            });
            return list;
        }

        // How many stations a filter leaves on the map, for the Filters
        // window's numbers. How each was heard is worked out once for each time.
        private int MapCount(MapFilter f, Dictionary<int, Dictionary<string, Reception>> byTime, List<HeardStation> candidates)
        {
            DateTime now = DateTime.UtcNow;
            Dictionary<string, Reception> heard;
            if (!byTime.TryGetValue(f.Minutes, out heard))
            {
                heard = MapReceptions(now, f.Minutes);
                byTime[f.Minutes] = heard;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            int n = 0;
            foreach (HeardStation s in candidates)
            {
                if (MapPasses(s, now, f, heard, lat, lon))
                {
                    n++;
                }
            }
            return n;
        }

        // The Filters window, under its key. The map follows each change made
        // in it; Done saves them, Cancel puts back what there was.
        private void OpenMapFilters()
        {
            if (mapFilterForm != null)
            {
                mapFilterForm.Activate();
                return;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            // Worked out again when the stations change (Recount, from RefreshMapNow).
            var byTime = new Dictionary<int, Dictionary<string, Reception>>();
            List<HeardStation> candidates = null;
            int countedAt = -1;
            Func<List<HeardStation>> current = () =>
            {
                if (candidates == null || countedAt != stations.Packets.Count)
                {
                    byTime.Clear();
                    candidates = MapCandidates(DateTime.UtcNow);
                    countedAt = stations.Packets.Count;
                }
                return candidates;
            };
            using (var form = new MapFilterForm(settings.MapFilter, MapKindList(), settings.Metric, !double.IsNaN(lat),
                                                f => MapCount(f, byTime, current()), () => current().Count, scale))
            {
                Point at = mapFilterKey.PointToScreen(new Point(0, mapFilterKey.Height + S(6)));
                Rectangle screen = Screen.FromControl(this).WorkingArea;
                form.Location = new Point(Math.Max(screen.Left, Math.Min(at.X, screen.Right - form.Width)),
                                          Math.Max(screen.Top, Math.Min(at.Y, screen.Bottom - form.Height)));
                form.Changed += f =>
                {
                    settings.MapFilter = f;
                    ShowMapFilterKey();
                    RefreshMapNow();
                };
                mapFilterForm = form;
                try
                {
                    if (form.ShowDialog(this) == DialogResult.OK)
                    {
                        settings.MapFilter = form.Filter;
                        SaveSettings();
                    }
                }
                finally
                {
                    mapFilterForm = null;
                }
            }
            ShowMapFilterKey();
            RefreshMapNow();
        }

        // The Filters key: lit, with how many are on, while any is; its tip says which.
        private void ShowMapFilterKey()
        {
            if (mapFilterKey == null)
            {
                return;
            }
            MapFilter f = settings.MapFilter;
            int on = f.CountOn;
            string text = (on > 0) ? "Filters (" + on.ToString(CultureInfo.CurrentCulture) + ")" : "Filters";
            if (mapFilterKey.Text != text || mapFilterKey.Lit != (on > 0))
            {
                mapFilterKey.Text = text;
                mapFilterKey.Lit = on > 0;
                mapFilterKey.FitWidth();
                mapFilterKey.Invalidate();
                PlaceMapBar();
            }
            var lines = new List<string>();
            if (!f.Direct || !f.Digi || f.Signal > 0)
            {
                string how = (f.Direct && f.Digi) ? "Direct and through a digipeater"
                           : f.Direct ? "Direct only" : f.Digi ? "Through a digipeater only" : "Neither direct nor through a digipeater";
                if (f.Direct && f.Signal > 0)
                {
                    how += ", direct " + MapFilter.SignalText[f.Signal];
                }
                lines.Add(how);
            }
            if (f.Minutes > 0)
            {
                lines.Add("Heard: " + MapFilter.AgeName(f.Minutes));
            }
            if (f.Within > 0)
            {
                lines.Add(MapFilter.DistanceName(f.Within, settings.Metric) + " of you");
            }
            if (f.VoiceOnly)
            {
                lines.Add("Only stations that name a voice frequency");
            }
            if (f.HideKinds.Count > 0)
            {
                lines.Add("Packet types left off: " + string.Join(", ", new List<string>(f.HideKinds).ToArray()));
            }
            if (f.HideLooks.Count > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < MapFilter.Looks.Length; i++)
                {
                    if (f.HideLooks.Contains(MapFilter.Looks[i]))
                    {
                        names.Add(MapFilter.LookText[i]);
                    }
                }
                lines.Add("Left off: " + string.Join(", ", names.ToArray()));
            }
            mapTips.SetToolTip(mapFilterKey, (lines.Count == 0)
                ? "Choose which stations the map shows: how they were heard, when, how far, what they are"
                : "Filters on:\n" + string.Join("\n", lines.ToArray()));
        }

        // Stations drop off as they get older than the Heard filter: the map
        // is drawn again every few seconds while it is on.
        private void AgeMap()
        {
            if (map != null && settings.MapFilter.Minutes > 0 && Clock.Now - mapAgedAt > 5000)
            {
                mapAgedAt = Clock.Now;
                RefreshMap();
            }
        }

        // A station clicked on the map: its panel. null: the panel goes.
        private void PickOnMap(string call)
        {
            bool wasPast = MapPast;
            if (!string.Equals(call, mapPicked, StringComparison.OrdinalIgnoreCase))
            {
                StopMapPlay();
                mapHistory = false;
                mapStepUtc = DateTime.MinValue;   // another station, or none: now
            }
            mapPicked = call;
            map.Selected = call;
            if (wasPast && !MapPast)
            {
                RefreshMapNow();   // the other stations back
            }
            if (call == null)
            {
                // Say where the keyboard goes before the panel that has it goes (trap 29).
                if (mapPanel.ContainsFocus)
                {
                    map.Focus();
                }
                mapPanel.SlideOut();
                map.CoverRight = 0;
                map.RangeKm = double.NaN;
                return;
            }
            FillMapPanel();
            mapPanel.SlideIn();
            map.CoverRight = mapPanel.Width;
            if (settings.MapCentreOnSelected)
            {
                FollowPicked();
            }
            else
            {
                map.KeepClear(call);   // out from under the panel
            }
        }

        private void FillMapPanel()
        {
            HeardStation s = stations.Find(mapPicked);
            if (s == null)
            {
                map.RangeKm = double.NaN;
                return;
            }
            bool metric = settings.Metric;
            DateTime now = DateTime.UtcNow;
            var info = new MapPanelInfo { Call = s.Call };
            Tone tone;
            info.Picture = StationLook.Picture(s, out tone);
            info.Tone = tone;
            double lat, lon;
            MyLocation(out lat, out lon);
            double km = Km(s, lat, lon);
            info.Bearing = Bearing(s, lat, lon);
            info.Far = double.IsNaN(km) ? "" : Geo.DistanceText(km, metric) + " " + Geo.Compass(info.Bearing) + " of you";
            info.AgoShort = HeardList.AgoText(now - s.LastHeardUtc);
            info.Ago = "heard " + info.AgoShort;
            Travel t = s.Travel;
            if (t != null)
            {
                info.Travel = t.Summary(metric, now);
                info.TravelWay = t.Moving ? t.HeadingDeg : double.NaN;
            }

            // Its places, and the one stepped back to: when, how far from
            // here, which way and how fast it came, how long it stood.
            List<TravelPlace> all = Travel.Places(s.Fixes);
            List<TravelPlace> places = Travel.Within(all, settings.MapHistoryMinutes, now);
            int back = MapBack(places);
            info.HasHistory = all.Count >= 2;
            info.Places = places.Count;
            info.Back = back;
            info.Past = MapPast;
            info.Playing = mapPlaying;
            info.Loop = settings.MapPlayLoop;
            if (back > 0)
            {
                TravelPlace at = places[back];
                info.AgoShort = WhenText(at.FirstUtc);
                info.Ago = info.AgoShort + ", " + HeardList.AgoText(now - at.FirstUtc);
                if (!double.IsNaN(lat))
                {
                    double atKm = Geo.DistanceKm(lat, lon, at.Latitude, at.Longitude);
                    info.Bearing = Geo.BearingDeg(lat, lon, at.Latitude, at.Longitude);
                    info.Far = Geo.DistanceText(atKm, metric) + " " + Geo.Compass(info.Bearing) + " of you";
                }
                string way = at.CameText(metric);
                info.Travel = (way.Length > 0) ? way : "The oldest position kept";
                info.TravelWay = (way.Length > 0) ? at.HeadingDeg : double.NaN;
                info.Stood = at.StoodText();
            }
            if (info.HasHistory)
            {
                info.Count = "Pos " + back.ToString("N0", CultureInfo.CurrentCulture) + " of " + (places.Count - 1).ToString("N0", CultureInfo.CurrentCulture);
            }

            // Propagation: about how far it reaches this station, when that can
            // be worked out; ticked, a ring that far round it on the map. The
            // tick box is on the play row, so for a station with places to play.
            Propagation reach = Propagation.Of(s.Fixes, lat, lon);
            info.Reach = reach != null;
            info.ShowReach = settings.MapPropagation;
            map.RangeKm = (reach != null && info.HasHistory && settings.MapPropagation) ? reach.RangeKm : double.NaN;
            info.Said = HeardList.DetailsText(s.LastDecoded, metric, settings.WeatherCelsius).Trim();
            info.Voice = (s.Voice != null) ? s.Voice.Text : "";
            info.LookUp = Qrz.Callsign(s.Call) != null;

            // How it was heard in the Heard filter's time: direct wins.
            Reception r = null;
            if (mapReceptions == null || !mapReceptions.TryGetValue(s.Call, out r))
            {
                MapReceptions(now, settings.MapFilter.Minutes).TryGetValue(s.Call, out r);
            }
            // Its path: direct wins; when its last packet came only through a
            // digipeater, that is said on a line of its own.
            string path = (s.Via == "direct") ? "Direct" : "Via " + s.Via;
            string lastPacket = null;
            if (r != null)
            {
                info.Direct = r.Direct;
                info.Dbm = r.Dbm;
                // A repeat of a packet heard direct is the same packet, not a later one.
                string lastVia = ViaName(r.Last);
                path = (lastVia == null) ? "Direct"
                     : r.LastDirect ? "Direct, also via " + lastVia
                     : r.Direct ? "Direct"
                     : "Via " + lastVia;
                if (lastVia != null && r.Direct && !r.LastDirect)
                {
                    lastPacket = "Via " + lastVia;
                }
            }
            info.Groups = StationFacts.ForPanel(s, metric, path, lastPacket, (back > 0) ? places[back] : null,
                                                (reach != null) ? Geo.DistanceText(reach.DirectKm, metric) : null,
                                                (reach != null) ? "About " + Geo.DistanceText(reach.RangeKm, metric) : null);

            // Back in time, the head says how it was heard while at the place
            // shown, as its marker does: direct when it was in range then.
            Reception there = (back > 0) ? HeardAt(s.Call, places[back]) : null;
            if (there != null)
            {
                info.Direct = there.Direct;
                info.Dbm = there.Dbm;
            }

            // Its last packets: the panel has room for them. Each with the
            // place it was sent from (the last it was at by then).
            List<PacketRecord> packets = stations.PacketsFrom(s.Call);
            info.PacketCount = packets.Count;
            int from = 0;
            for (int i = 0; i < packets.Count && i < MapPanelPackets; i++)
            {
                PacketRecord p = packets[i];
                while (from < places.Count && places[from].FirstUtc > p.WhenUtc)
                {
                    from++;   // the packets and the places are both the newest first
                }
                string text = PacketDetails(p.Decoded, metric, settings.WeatherCelsius);
                info.Packets.Add(new MapPanelPacket
                {
                    When = WhenText(p.WhenUtc),
                    Kind = (p.Decoded != null) ? p.Decoded.Kind ?? "" : "",
                    Via = p.Via ?? "",
                    Text = (text.Length > 0) ? text : PacketLog.Printable(p.Frame.ToString()),
                    Place = (places.Count >= 2 && from < places.Count) ? from : -1,
                });
            }
            mapPanel.Fill(info);
            UpdateTuneBack();
        }
    }
}
