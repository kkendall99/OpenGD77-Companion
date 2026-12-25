// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The few choices a person makes on the Settings page, kept in settings.ini in
// the data folder as key=value lines. Never a serial port: the radio is found
// by itself (README section 3). A file that is missing or damaged gives the
// defaults; a line not understood is passed over.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class Settings
    {
        public const string FileName = "settings.ini";

        // Kilometres, km/h, metres, mm and hPa instead of miles, mph, feet,
        // inches and mb.
        public bool Metric { get; set; }

        // Degrees Celsius instead of Fahrenheit: in weather reports, and for
        // the radio's own temperature on the panel. Each on its own; a
        // settings file from before they were apart follows Metric.
        public bool WeatherCelsius { get; set; }
        public bool RadioCelsius { get; set; }

        // When a message for this station arrives.
        public bool SoundOnMessage { get; set; } = true;
        public bool FlashOnMessage { get; set; } = true;

        // What the radio is playing, played on this PC as well (the Listen key
        // on the radio's panel); how loud, 0 to 10; and whether FM is softened
        // (de-emphasis: the receiver's sound comes to the PC without it).
        public bool Listen { get; set; }
        public int Volume { get; set; } = SoundShaper.VolumeDefault;
        public bool SoftenFm { get; set; } = true;

        // The Audio page: each opening of the squelch kept as a recording;
        // short ones that were an APRS packet left out; ones shorter than
        // this many seconds not kept; and how loud the recordings play, 0 to 10
        // (the deck's knob, apart from the Listen key's volume).
        public bool Record { get; set; }
        public bool RecordSkipPackets { get; set; } = true;
        public int RecordShortestSeconds { get; set; } = 1;
        public bool PicturesReceive { get; set; }                  // SSTV pictures looked for in the radio's sound
        public string PictureMode { get; set; } = "Robot 36";      // the SSTV mode pictures are sent in
        public bool PictureCallsign { get; set; } = true;         // this station's callsign stamped on a picture sent
        public int PlaybackVolume { get; set; } = SoundShaper.VolumeDefault;
        public bool DownloadMp3 { get; set; }                     // Download offers MP3 first (the type last picked)

        // The PTT key on the radio's panel (core/Talk.cs): the microphone it
        // sends, by its name in Windows ("" for the one Windows uses); a sound
        // file sent instead, from its start ("" for none); and how loud it
        // goes on the air, 10 to 100 percent of the most the radio takes.
        public string TalkMicrophone { get; set; } = "";
        public string TalkFile { get; set; } = "";
        public int TalkLevel { get; set; } = TalkLevelDefault;
        public const int TalkLevelDefault = 50;
        public const int TalkLevelLeast = 10;
        public const int TalkLevelMost = 100;

        // Where this station is, for distances, when the radio does not say:
        // typed in by the person. NaN when not given.
        public double MyLatitude { get; set; } = double.NaN;
        public double MyLongitude { get; set; } = double.NaN;

        // The Send Beacon key (core/Beacon.cs): the picture this station shows
        // as on maps, by its name in Beacon.Symbols, and the last comment sent.
        public string BeaconSymbol { get; set; } = "";
        public string BeaconComment { get; set; } = "";
        public int BeaconEveryMinutes { get; set; }   // how often, as last chosen (Beacon.IntervalMinutes); 0 for once

        // The number of the next message identifier (MessageIds).
        public int NextMessageNumber { get; set; }

        // The Maps page as it was left: which map, where, how close.
        public int MapLayer { get; set; }
        public int MapOpacity { get; set; } = 100;   // how strongly the map's picture shows under the stations, in percent (MapOpacityLeast to 100)
        public const int MapOpacityLeast = 10;
        public int WaterRange { get; set; }                       // the Waterfall page's range: a place in its list, the last for the one typed
        public long WaterFromHz { get; set; } = 144000000;        // the range typed
        public long WaterToHz { get; set; } = 148000000;
        public int WaterWaitMs { get; set; } = WaterWaitDefault;  // on each frequency before it is read
        public const int WaterWaitDefault = 5;
        public bool WaterListen { get; set; }                     // with the other band's receiver when the range allows, so that the radio goes on hearing its channel
        public bool WaterPeaks { get; set; } = true;              // the strongest reading of each frequency stays marked
        public int WaterReachDb { get; set; } = WaterReachDefault; // Sensitivity: how many dB over the band's noise a signal is red; fewer is more sensitive
        public const int WaterReachLeast = 16, WaterReachMost = 60, WaterReachDefault = 32;
        public CrossbandPlan Crossband { get; set; } = new CrossbandPlan();   // the Crossband page as it was left
        public bool CrossbandRecord { get; set; } = true;                     // everybody who goes through it is recorded
        public double MapLatitude { get; set; } = double.NaN;
        public double MapLongitude { get; set; } = double.NaN;
        public int MapZoom { get; set; }
        public bool MapCentreOnNew { get; set; }        // the map moves to each station as it is heard
        public bool MapCentreOnSelected { get; set; }   // the map keeps the station whose card is open in its middle, and moves with it (not both on)
        public bool MapPlayLoop { get; set; }           // the station panel's Play starts again from the oldest place after the newest
        public bool MapPropagation { get; set; }        // the station panel's Propagation: a ring round the station, as far as it is reckoned to reach
        public int MapHistoryMinutes { get; set; } = Travel.HistoryAll;   // the station panel's choice under History: how far back its track goes (Travel.HistoryMinutes)
        public MapFilter MapFilter { get; set; } = new MapFilter();   // which stations the Maps page shows (the Filters window)

        // The API (ApiServer.cs, docs/api.md): off until ticked on the Settings
        // page; the password every request must carry; the port; and the
        // networks it answers, as typed ("192.168.115.*, 10.0.0.0/8"): "" for
        // the ones this PC is on (ApiNetworks.Detect).
        public bool ApiOn { get; set; }
        public string ApiPassword { get; set; } = "";
        public int ApiPort { get; set; } = ApiPortDefault;
        public const int ApiPortDefault = 8077;
        public string ApiNetworks { get; set; } = "";

        // DMR (core/DmrIds.cs): callers' names looked up in RadioID.net's
        // list, fetched by itself the first time and then once a week; and
        // when it was last looked for (UTC; MinValue: never).
        public bool DmrLookUpNames { get; set; } = true;
        public DateTime DmrIdsCheckedUtc { get; set; } = DateTime.MinValue;

        // The names list last pushed to the radio, in words; empty: none, or
        // the last push was not finished.
        public string DmrNamesPushed { get; set; } = "";

        // DMR text messages (core/DmrMessages.cs): the form for a station that
        // has never texted (0 Motorola and TYT, 1 DMR Standard, 2 short data),
        // receipts asked for; and which kind the Messages page shows.
        public int DmrTextForm { get; set; }
        public bool DmrAskReceipt { get; set; } = true;
        public bool DmrShowOtherTexts { get; set; }   // texts between other stations, under "Other stations"
        public bool MessagesDmr { get; set; }

        // Satellites (core/Satellites.cs, app/OrbitFetcher.cs): when the orbit
        // data was last fetched and last asked for (UTC; MinValue: never),
        // when CelesTrak last refused (a day's wait), whether it is fetched by
        // itself, and the lowest pass the list shows (degrees: 0, 5, 10, 20).
        public DateTime SatOrbitsFetchedUtc { get; set; } = DateTime.MinValue;
        public DateTime SatOrbitsAskedUtc { get; set; } = DateTime.MinValue;
        public DateTime SatOrbitsRefusedUtc { get; set; } = DateTime.MinValue;
        public bool SatFetchByItself { get; set; } = true;
        public int SatLowest { get; set; }
        public static readonly int[] SatLowestChoices = { 0, 5, 10, 20 };

        // Which of a satellite's frequency pairs a click on a pass puts the
        // radio on (SatRadio.Voice, Aprs, Other).
        public int SatPair { get; set; }

        // The squelch the radio was left on when it was last on a satellite,
        // 1 (open) to 21 as the radio counts it; 0: none yet, the VFO's own.
        // A satellite is weak beside a repeater, and its squelch is set once.
        public int SatSquelch { get; set; }

        // Track Live: the radio put on each pass of the list as its
        // satellite rises, and back after it (MainForm.Satellites.cs).
        public bool SatLive { get; set; }

        public bool HasMapView { get { return !double.IsNaN(MapLatitude) && !double.IsNaN(MapLongitude) && MapZoom > 0; } }

        public bool HasMyLocation { get { return !double.IsNaN(MyLatitude) && !double.IsNaN(MyLongitude); } }

        public static Settings Load(string folder)
        {
            var s = new Settings();
            string path = Path.Combine(folder, FileName);
            if (!File.Exists(path))
            {
                return s;
            }

            bool? weatherCelsius = null, radioCelsius = null;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                int n;
                double d;
                switch (key)
                {
                    case "Metric":
                        s.Metric = value == "1";
                        break;
                    case "WeatherCelsius":
                        weatherCelsius = value == "1";
                        break;
                    case "RadioCelsius":
                        radioCelsius = value == "1";
                        break;
                    case "ApiOn":
                        s.ApiOn = value == "1";
                        break;
                    case "ApiPassword":
                        s.ApiPassword = value;
                        break;
                    case "ApiPort":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0 && n < 65536)
                        {
                            s.ApiPort = n;
                        }
                        break;
                    case "ApiNetworks":
                        s.ApiNetworks = value;
                        break;
                    case "DmrLookUpNames":
                        s.DmrLookUpNames = value != "0";
                        break;
                    case "DmrNamesPushed":
                        s.DmrNamesPushed = value;
                        break;
                    case "DmrTextForm":
                        int form;
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out form) && form >= 0 && form <= 2)
                        {
                            s.DmrTextForm = form;
                        }
                        break;
                    case "DmrAskReceipt":
                        s.DmrAskReceipt = value != "0";
                        break;
                    case "DmrShowOtherTexts":
                        s.DmrShowOtherTexts = value == "1";
                        break;
                    case "MessagesDmr":
                        s.MessagesDmr = value == "1";
                        break;
                    case "SatOrbitsFetchedUtc":
                        s.SatOrbitsFetchedUtc = UtcOrNever(value);
                        break;
                    case "SatOrbitsAskedUtc":
                        s.SatOrbitsAskedUtc = UtcOrNever(value);
                        break;
                    case "SatOrbitsRefusedUtc":
                        s.SatOrbitsRefusedUtc = UtcOrNever(value);
                        break;
                    case "SatFetchByItself":
                        s.SatFetchByItself = value != "0";
                        break;
                    case "SatLowest":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && Array.IndexOf(SatLowestChoices, n) >= 0)
                        {
                            s.SatLowest = n;
                        }
                        break;
                    case "SatPair":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= SatRadio.Voice && n <= SatRadio.Other)
                        {
                            s.SatPair = n;
                        }
                        break;
                    case "SatLive":
                        s.SatLive = value == "1";
                        break;
                    case "SatSquelch":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= RadioSettings.SquelchMin && n <= RadioSettings.SquelchMax)
                        {
                            s.SatSquelch = n;
                        }
                        break;
                    case "DmrIdsCheckedUtc":
                        DateTime checkedUtc;
                        if (DateTime.TryParseExact(value, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
                                                   DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out checkedUtc))
                        {
                            s.DmrIdsCheckedUtc = checkedUtc;
                        }
                        break;
                    case "SoundOnMessage":
                        s.SoundOnMessage = value != "0";
                        break;
                    case "FlashOnMessage":
                        s.FlashOnMessage = value != "0";
                        break;
                    case "Listen":
                        s.Listen = value == "1";
                        break;
                    case "Record":
                        s.Record = value == "1";
                        break;
                    case "PicturesReceive":
                        s.PicturesReceive = value == "1";
                        break;
                    case "PictureMode":
                        if (SstvMode.ByName(value) != null)
                        {
                            s.PictureMode = value;
                        }
                        break;
                    case "PictureCallsign":
                        s.PictureCallsign = value != "0";
                        break;
                    case "RecordSkipPackets":
                        s.RecordSkipPackets = value != "0";
                        break;
                    case "DownloadMp3":
                        s.DownloadMp3 = value == "1";
                        break;
                    case "MapCentreOnNew":
                        s.MapCentreOnNew = value == "1";
                        break;
                    case "MapCentreOnSelected":
                        s.MapCentreOnSelected = value == "1";
                        break;
                    case "MapPlayLoop":
                        s.MapPlayLoop = value == "1";
                        break;
                    case "MapPropagation":
                        s.MapPropagation = value == "1";
                        break;
                    case "MapHistoryMinutes":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && Array.IndexOf(Travel.HistoryMinutes, n) >= 0)
                        {
                            s.MapHistoryMinutes = n;
                        }
                        break;
                    case "MapKind":
                        // Before the Filters window (1.13): one kind of packet, as the Type choice.
                        if (value.Length > 0)
                        {
                            s.MapFilter.HideKinds.UnionWith(Aprs.KindOrder);
                            s.MapFilter.HideKinds.Remove(value);
                        }
                        break;
                    case "MapSignal":
                        // The Signal choice, before the Filters window: 1 direct, 2 direct S9 and up, 3 direct and weak.
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 3)
                        {
                            s.MapFilter.Digi = false;
                            s.MapFilter.Signal = n - 1;
                        }
                        break;
                    case "MapAgeMinutes":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= 24 * 60)
                        {
                            s.MapFilter.Minutes = n;
                        }
                        break;
                    case "MapDirect":
                        s.MapFilter.Direct = value != "0";
                        break;
                    case "MapDigi":
                        s.MapFilter.Digi = value != "0";
                        break;
                    case "MapDirectSignal":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n < MapFilter.SignalText.Length)
                        {
                            s.MapFilter.Signal = n;
                        }
                        break;
                    case "MapWithin":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= 20000)
                        {
                            s.MapFilter.Within = n;
                        }
                        break;
                    case "MapVoiceOnly":
                        s.MapFilter.VoiceOnly = value == "1";
                        break;
                    case "MapHideKinds":
                        MapFilter.ReadList(value, s.MapFilter.HideKinds);
                        break;
                    case "MapHideLooks":
                        MapFilter.ReadList(value, s.MapFilter.HideLooks);
                        break;
                    case "RecordShortestSeconds":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= 3600)
                        {
                            s.RecordShortestSeconds = n;
                        }
                        break;
                    case "PlaybackVolume":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= SoundShaper.VolumeMax)
                        {
                            s.PlaybackVolume = n;
                        }
                        break;
                    case "Volume":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= SoundShaper.VolumeMax)
                        {
                            s.Volume = n;
                        }
                        break;
                    case "SoftenFm":
                        s.SoftenFm = value != "0";
                        break;
                    case "TalkMicrophone":
                        s.TalkMicrophone = value;
                        break;
                    case "TalkFile":
                        s.TalkFile = value;
                        break;
                    case "BeaconSymbol":
                        s.BeaconSymbol = value.Trim();
                        break;
                    case "BeaconComment":
                        s.BeaconComment = value;
                        break;
                    case "BeaconEveryMinutes":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && Array.IndexOf(Beacon.IntervalMinutes, n) >= 0)
                        {
                            s.BeaconEveryMinutes = n;
                        }
                        break;
                    case "TalkLevel":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= TalkLevelLeast && n <= TalkLevelMost)
                        {
                            s.TalkLevel = n;
                        }
                        break;
                    case "MyLatitude":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && Math.Abs(d) <= 90)
                        {
                            s.MyLatitude = d;
                        }
                        break;
                    case "MyLongitude":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && Math.Abs(d) <= 180)
                        {
                            s.MyLongitude = d;
                        }
                        break;
                    case "MapLayer":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n < 3)
                        {
                            s.MapLayer = n;
                        }
                        break;
                    case "WaterRange":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 0 && n < 100)
                        {
                            s.WaterRange = n;
                        }
                        break;
                    case "WaterFromHz":
                    case "WaterToHz":
                        {
                            long hz;
                            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out hz) && hz > 0 && hz < int.MaxValue)
                            {
                                if (key == "WaterFromHz") { s.WaterFromHz = hz; } else { s.WaterToHz = hz; }
                            }
                        }
                        break;
                    case "WaterWaitMs":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= SweepPlan.WaitLeastMs && n <= SweepPlan.WaitMostMs)
                        {
                            s.WaterWaitMs = n;
                        }
                        break;
                    case "WaterListen":
                        s.WaterListen = value == "1";
                        break;
                    case "WaterPeaks":
                        s.WaterPeaks = value != "0";
                        break;
                    case "Crossband":
                        s.Crossband = CrossbandPlan.FromSetting(value);
                        break;
                    case "CrossbandRecord":
                        s.CrossbandRecord = value != "0";
                        break;
                    case "WaterReachDb":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= WaterReachLeast && n <= WaterReachMost)
                        {
                            s.WaterReachDb = n;
                        }
                        break;
                    case "MapOpacity":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= MapOpacityLeast && n <= 100)
                        {
                            s.MapOpacity = n;
                        }
                        break;
                    case "MapLatitude":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && Math.Abs(d) <= 90)
                        {
                            s.MapLatitude = d;
                        }
                        break;
                    case "MapLongitude":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && Math.Abs(d) <= 180)
                        {
                            s.MapLongitude = d;
                        }
                        break;
                    case "MapZoom":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= 20)
                        {
                            s.MapZoom = n;
                        }
                        break;
                    case "NextMessageNumber":
                        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n))
                        {
                            s.NextMessageNumber = n % MessageIds.Count;
                        }
                        break;
                }
            }
            s.WeatherCelsius = weatherCelsius ?? s.Metric;
            s.RadioCelsius = radioCelsius ?? s.Metric;
            return s;
        }

        public void Save(string folder)
        {
            var lines = new List<string>
            {
                "# OpenGD77 Companion settings. Changed from the program's Settings page.",
                "Metric=" + (Metric ? "1" : "0"),
                "WeatherCelsius=" + (WeatherCelsius ? "1" : "0"),
                "RadioCelsius=" + (RadioCelsius ? "1" : "0"),
                "SoundOnMessage=" + (SoundOnMessage ? "1" : "0"),
                "FlashOnMessage=" + (FlashOnMessage ? "1" : "0"),
                "Listen=" + (Listen ? "1" : "0"),
                "Volume=" + Volume.ToString(CultureInfo.InvariantCulture),
                "SoftenFm=" + (SoftenFm ? "1" : "0"),
                "TalkMicrophone=" + OneLine(TalkMicrophone),
                "TalkFile=" + OneLine(TalkFile),
                "TalkLevel=" + TalkLevel.ToString(CultureInfo.InvariantCulture),
                "Record=" + (Record ? "1" : "0"),
                "RecordSkipPackets=" + (RecordSkipPackets ? "1" : "0"),
                "DownloadMp3=" + (DownloadMp3 ? "1" : "0"),
                "PicturesReceive=" + (PicturesReceive ? "1" : "0"),
                "PictureMode=" + OneLine(PictureMode),
                "PictureCallsign=" + (PictureCallsign ? "1" : "0"),
                "RecordShortestSeconds=" + RecordShortestSeconds.ToString(CultureInfo.InvariantCulture),
                "PlaybackVolume=" + PlaybackVolume.ToString(CultureInfo.InvariantCulture),
                "MyLatitude=" + (double.IsNaN(MyLatitude) ? "" : MyLatitude.ToString("0.000000", CultureInfo.InvariantCulture)),
                "MyLongitude=" + (double.IsNaN(MyLongitude) ? "" : MyLongitude.ToString("0.000000", CultureInfo.InvariantCulture)),
                "MapLayer=" + MapLayer.ToString(CultureInfo.InvariantCulture),
                "MapOpacity=" + MapOpacity.ToString(CultureInfo.InvariantCulture),
                "WaterRange=" + WaterRange.ToString(CultureInfo.InvariantCulture),
                "WaterFromHz=" + WaterFromHz.ToString(CultureInfo.InvariantCulture),
                "WaterToHz=" + WaterToHz.ToString(CultureInfo.InvariantCulture),
                "WaterWaitMs=" + WaterWaitMs.ToString(CultureInfo.InvariantCulture),
                "WaterListen=" + (WaterListen ? "1" : "0"),
                "WaterPeaks=" + (WaterPeaks ? "1" : "0"),
                "WaterReachDb=" + WaterReachDb.ToString(CultureInfo.InvariantCulture),
                "Crossband=" + Crossband.SettingText(),
                "CrossbandRecord=" + (CrossbandRecord ? "1" : "0"),
                "MapLatitude=" + (double.IsNaN(MapLatitude) ? "" : MapLatitude.ToString("0.000000", CultureInfo.InvariantCulture)),
                "MapLongitude=" + (double.IsNaN(MapLongitude) ? "" : MapLongitude.ToString("0.000000", CultureInfo.InvariantCulture)),
                "MapZoom=" + MapZoom.ToString(CultureInfo.InvariantCulture),
                "MapCentreOnNew=" + (MapCentreOnNew ? "1" : "0"),
                "MapCentreOnSelected=" + (MapCentreOnSelected ? "1" : "0"),
                "MapPlayLoop=" + (MapPlayLoop ? "1" : "0"),
                "MapPropagation=" + (MapPropagation ? "1" : "0"),
                "MapHistoryMinutes=" + MapHistoryMinutes.ToString(CultureInfo.InvariantCulture),
                "MapAgeMinutes=" + MapFilter.Minutes.ToString(CultureInfo.InvariantCulture),
                "MapDirect=" + (MapFilter.Direct ? "1" : "0"),
                "MapDigi=" + (MapFilter.Digi ? "1" : "0"),
                "MapDirectSignal=" + MapFilter.Signal.ToString(CultureInfo.InvariantCulture),
                "MapWithin=" + MapFilter.Within.ToString(CultureInfo.InvariantCulture),
                "MapVoiceOnly=" + (MapFilter.VoiceOnly ? "1" : "0"),
                "MapHideKinds=" + OneLine(MapFilter.ListText(MapFilter.HideKinds)),
                "MapHideLooks=" + OneLine(MapFilter.ListText(MapFilter.HideLooks)),
                "BeaconSymbol=" + OneLine(BeaconSymbol),
                "BeaconComment=" + OneLine(BeaconComment),
                "BeaconEveryMinutes=" + BeaconEveryMinutes.ToString(CultureInfo.InvariantCulture),
                "NextMessageNumber=" + NextMessageNumber.ToString(CultureInfo.InvariantCulture),
                "ApiOn=" + (ApiOn ? "1" : "0"),
                "ApiPassword=" + OneLine(ApiPassword),
                "ApiPort=" + ApiPort.ToString(CultureInfo.InvariantCulture),
                "ApiNetworks=" + OneLine(ApiNetworks),
                "DmrLookUpNames=" + (DmrLookUpNames ? "1" : "0"),
                "DmrNamesPushed=" + OneLine(DmrNamesPushed),
                "DmrTextForm=" + DmrTextForm.ToString(CultureInfo.InvariantCulture),
                "DmrAskReceipt=" + (DmrAskReceipt ? "1" : "0"),
                "DmrShowOtherTexts=" + (DmrShowOtherTexts ? "1" : "0"),
                "MessagesDmr=" + (MessagesDmr ? "1" : "0"),
                "DmrIdsCheckedUtc=" + ((DmrIdsCheckedUtc == DateTime.MinValue) ? "" : DmrIdsCheckedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                "SatOrbitsFetchedUtc=" + UtcText(SatOrbitsFetchedUtc),
                "SatOrbitsAskedUtc=" + UtcText(SatOrbitsAskedUtc),
                "SatOrbitsRefusedUtc=" + UtcText(SatOrbitsRefusedUtc),
                "SatFetchByItself=" + (SatFetchByItself ? "1" : "0"),
                "SatLowest=" + SatLowest.ToString(CultureInfo.InvariantCulture),
                "SatPair=" + SatPair.ToString(CultureInfo.InvariantCulture),
                "SatSquelch=" + SatSquelch.ToString(CultureInfo.InvariantCulture),
                "SatLive=" + (SatLive ? "1" : "0"),
            };
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, FileName), lines.ToArray(), Encoding.UTF8);
        }

        private static string UtcText(DateTime utc)
        {
            return (utc == DateTime.MinValue) ? "" : utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        private static DateTime UtcOrNever(string value)
        {
            DateTime utc;
            return DateTime.TryParseExact(value, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
                                          DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc) ? DateTime.SpecifyKind(utc, DateTimeKind.Utc) : DateTime.MinValue;
        }

        private static string OneLine(string text)
        {
            return (text ?? "").Replace("\r", " ").Replace("\n", " ");
        }

        // "33.4484, -112.074", "33.4484 N 112.074 W", "33.4484N, 112.074W". False
        // when it is not a latitude and a longitude.
        public static bool ParseLocation(string text, out double lat, out double lon)
        {
            lat = lon = double.NaN;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string t = text.ToUpperInvariant().Replace(",", " ").Replace("°", " ");
            foreach (char hemi in new[] { 'N', 'S', 'E', 'W' })
            {
                t = t.Replace(hemi.ToString(), " " + hemi + " ");
            }

            var numbers = new List<double>();
            var signs = new List<int>();
            foreach (string part in t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double d;
                if (part == "N" || part == "E")
                {
                    continue;
                }
                if (part == "S" || part == "W")
                {
                    if (signs.Count == 0)
                    {
                        return false;
                    }
                    signs[signs.Count - 1] = -1;
                    continue;
                }
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                {
                    return false;
                }
                numbers.Add(d);
                signs.Add(1);
            }

            if (numbers.Count != 2)
            {
                return false;
            }
            lat = numbers[0] * signs[0];
            lon = numbers[1] * signs[1];
            if (Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
            {
                lat = lon = double.NaN;
                return false;
            }
            return true;
        }
    }
}
