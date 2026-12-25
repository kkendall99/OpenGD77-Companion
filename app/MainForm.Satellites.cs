// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Satellites page (docs/satellites.md section 4): OpenGD77's satellite
// screen on the PC. Every pass of the satellites shown in the next 48 hours,
// soonest first, a satellite that is up now at the top; for the pass picked,
// the sky as the radio draws it and the facts one to a line: when it rises,
// how high it gets, where it goes, the Doppler-corrected frequencies.
//
// Worked out here (core/Orbit.cs, core/SatPasses.cs) from orbit data fetched
// from CelesTrak once a day (OrbitFetcher.cs) or read from a file, the
// place typed on Settings or else the radio's, and this PC's clock. The
// passes need no radio.
//
// A click on a pass puts the radio on that satellite, as a click on the
// Channel page puts it on a channel: its VFO, FM, the Doppler-corrected
// receive and transmit frequencies, the satellite's tone. The Companion then
// keeps it there through the pass, setting it again each time the shift has
// moved a step (core/SatRadio.cs), and puts it back where it was 30 seconds
// after the satellite has set, or when Back is pressed. The first setting is
// a TUNE, which every firmware since link version 9 has. The following is
// TRACK with firmware that has it (link version 17): 500 Hz steps, a menu
// open on the radio or a packet waiting no longer in the way, and one at
// least every 5 seconds so that the radio's Channel Watch stands down. Older
// firmware is followed with TUNE in 2.5 kHz steps.
//
// On the voice pair of a satellite that has to be armed (SO-50), Arm sends
// its arm tone for two seconds without sound. On the APRS pair everything
// the Companion sends takes the satellite's path (ARISS), Send beacon sends
// this station's place once, the stations heard through the satellite are
// counted, and a packet of ours that comes back from it is said. A satellite
// ticked for it in My satellites is told of a minute before it rises, and
// the radio put on it then when that is ticked too.
//
// Track Live, a key in the bar that stays lit while it is on, does for every
// pass of the list what a click does for one: as each satellite rises the
// radio is put on it, kept on it through the pass and put back where it was
// after it. A radio on a satellite that is up stays on it until that one
// sets (a pass clicked by hand too); then it goes straight to another that
// is up, the higher pass first. A pass the radio was moved off, or Back pressed on, is
// left alone. Kept in settings.ini, so it is on again at the next start.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private const double SatHours = 48;
        private static readonly string[] SatLowestText = { "Every pass", "Over 5°", "Over 10°", "Over 20°" };

        private Panel satPage;
        private Panel satBar;
        private TextLabel satLowestLabel, satCountLabel, satOrbitLabel;
        private ChoiceButton satLowestChoice;
        private FlatButton satUpdateKey, satMineKey;
        private Panel satNoteHost;
        private Notice satNote;
        private FlatButton satNoteKey;
        private DataList satView;
        private LegendStrip satPanelTitle;
        private SkyView satSky;
        private FactLines satFacts;
        private ToolTip satTips;

        private SatelliteList satList;
        private OrbitStore satOrbits;
        private OrbitFetcher satFetcher;
        private string satFetchProblem;

        private TextLabel satPairLabel;
        private ChoiceButton satPairChoice;
        private FlatButton satBackKey, satArmKey, satBeaconKey, satLiveKey;

        private List<SatellitePass> satRows = new List<SatellitePass>();
        private SatellitePass satPicked;

        // The radio on a satellite.
        private SatellitePass satOn;        // the pass a click put the radio on, or is putting it on; null: none
        private int satOnPair;              // which of its frequency pairs
        private long satSetRx, satSetTx;    // what the radio was last set to; 0: it has not answered the first yet
        private double satSetFor;           // the range rate that was for
        private long satSetAt;              // when it answered
        private bool satSeen;               // the radio has since said it is there
        private long satAskedRx, satAskedTx; // a TUNE or a TRACK on its way; 0: none
        private double satAskedFor;
        private bool satAskedTrack;         // it is a TRACK
        private long satTrackAt;            // when the radio last obeyed a TRACK: one goes at least every SatRadio.RepeatMs
        private bool satWasTransmitting;    // at the last look at the lights
        private int satArm;                 // arming: 0 not, 1 the arm tone asked for, 2 keyed with it, 3 the access tone asked for
        private long satArmAt;
        private int satArmPresses;          // the link's count of PTT presses before the arming one
        private bool satAtOnce;             // the radio was told to send a waiting packet in the first free slot
        private Ax25Frame satBeaconInFlight;                    // Send beacon's packet, handed to the radio, no answer yet
        private string satBeaconInfo;                           // what it said, to know it when it comes back
        private DateTime satBeaconSentUtc = DateTime.MinValue;  // when it went on the air
        private string satBeaconSaid;                           // how the last one went, for the panel; null: none yet
        private readonly List<string> satThrough = new List<string>();   // the stations heard through the satellite this pass
        private DateTime satOwnHeardUtc = DateTime.MinValue;    // the satellite's own packet last heard this pass
        private readonly HashSet<string> satTold = new HashSet<string>();   // the passes told of a minute before
        private readonly List<SatellitePass> satLetGo = new List<SatellitePass>();   // passes Back was pressed on or left for another by a click (or, Track Live off, moved off): Track Live leaves them
        private long satLiveTryAt;          // Track Live's next look at whether the radio is on the satellite that is up
        private string satLiveTaking;       // what Track Live says once the radio has answered that it is on the satellite; null: nothing waiting
        private RadioStatus satBefore;      // where Back goes
        private bool satBeforeScanning;
        private bool satGoingBack, satBackByItself;
        private long satTryAt;              // not before this, after a refusal
        private string satSaying;           // a sentence over the page about the radio
        private Tone satSayingTone;
        private long satSayingUntil;        // when it goes; 0: it stays
        private List<SkyPoint> satTrack;
        private string satWorkedKey = "";
        private DateTime satWorkedAt = DateTime.MinValue;
        private Observer satHere;

        // The moment the page works from: this PC's clock, or the one the
        // preview names.
        private Func<DateTime> satClock = () => DateTime.UtcNow;

        private Panel BuildSatellitesPage()
        {
            satPage = NewPage();
            satPage.Padding = new Padding(S(10));
            satTips = new ToolTip();
            satList = new SatelliteList(Program.DataFolder);
            satList.Load();
            satOrbits = new OrbitStore(Program.DataFolder);
            satOrbits.Load();
            if (satList.TakeNumbers(satOrbits))
            {
                SaveSatList();
            }

            // The bar over the list: the lowest pass shown, how many, the orbit data.
            satBar = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            satLowestLabel = Words.Line("Show", Theme.SmallBold, Theme.Text);
            satLowestLabel.Width = Theme.Measure(satLowestLabel.Text, Theme.SmallBold).Width + S(4);
            satLowestChoice = new ChoiceButton { AccessibleName = "Show the passes", Compact = true };
            int lowestAt = Array.IndexOf(Settings.SatLowestChoices, settings.SatLowest);
            satLowestChoice.SetChoices(SatLowestText, (lowestAt >= 0) ? lowestAt : 0);
            satLowestChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.SatLowest = Settings.SatLowestChoices[Math.Max(0, satLowestChoice.SelectedIndex)];
                SaveSettings();
                SatWorkOut(true);
            };
            satTips.SetToolTip(satLowestChoice, "Leave out the passes that never get higher than this.\nLow passes are short, and trees and houses are in the way.");
            satPairLabel = Words.Line("Radio on", Theme.SmallBold, Theme.Text);
            satPairLabel.Width = Theme.Measure(satPairLabel.Text, Theme.SmallBold).Width + S(4);
            satPairChoice = new ChoiceButton { AccessibleName = "The frequencies a click puts the radio on", Compact = true };
            satPairChoice.SetChoices(SatRadio.PairNames, settings.SatPair);
            satPairChoice.SelectedIndexChanged += (s, e) => SatPairChosen();
            satTips.SetToolTip(satPairChoice, "A click on a pass puts the radio on that satellite, corrected for the Doppler shift,\n" +
                                              "and keeps it there until the satellite has set.\n" +
                                              "Voice: its FM repeater. APRS: its packet digipeater. Other: its third frequency (pictures).\n" +
                                              "A satellite without the one chosen gets the first it has.");
            satBackKey = new FlatButton { Text = "Back", Icon = Glyph.Back, Height = StripKey, Compact = true, Enabled = false, AccessibleName = "Put the radio back where it was" };
            satBackKey.FitWidth();
            satBackKey.Click += (s, e) => SatBack(false);
            satTips.SetToolTip(satBackKey, SatBackTip);
            satLiveKey = new FlatButton { Text = "Track Live", Height = StripKey, Compact = true, AccessibleName = "Track Live: the radio put on each satellite as it rises" };
            satLiveKey.Lit = true;   // as wide as it is with its lamp
            satLiveKey.FitWidth();
            satLiveKey.Lit = settings.SatLive;
            satLiveKey.Click += (s, e) => SatSetLive(!settings.SatLive);
            satTips.SetToolTip(satLiveKey, "While lit, the radio goes to each satellite in the list as it rises, on Radio on's frequencies,\n" +
                                           "follows its Doppler shift, and goes back where it was when the satellite has set.\n" +
                                           "With two up at once it stays on the one it is on, then goes to the other.\n" +
                                           "Every 15 seconds it checks that the radio is still on the satellite, and puts it back if not.\n" +
                                           "A pass you press Back on, or leave by clicking another, is left alone.");
            satArmKey = new FlatButton { Text = "Arm", Icon = Glyph.Wave, Height = StripKey, Compact = true, Visible = false, AccessibleName = "Arm the satellite" };
            satArmKey.FitWidth();
            satArmKey.Click += (s, e) => SatArm();
            satTips.SetToolTip(satArmKey, "This satellite's repeater has to be switched on before it is used:\nkeys the radio for two seconds with the satellite's arm tone, without sound,\nthen puts its access tone back.");
            satBeaconKey = new FlatButton { Text = "Send beacon", Icon = Glyph.Send, Height = StripKey, Compact = true, Visible = false, AccessibleName = "Send a beacon through the satellite" };
            satBeaconKey.FitWidth();
            satBeaconKey.Click += (s, e) => SatSendBeacon();
            satTips.SetToolTip(satBeaconKey, "Sends this station's place through the satellite once,\nwith the picture and comment of the APRS page's beacon.\nThe panel says when the satellite has repeated it.");
            satCountLabel = Words.Line("", Theme.Small, Theme.TextSoft);
            satOrbitLabel = Words.Line("", Theme.Small, Theme.TextSoft);
            satTips.SetToolTip(satOrbitLabel, "Where the satellites are comes from their orbit data, which CelesTrak publishes.\n" +
                                              "It is fetched by itself once a day; times drift as it grows old.");
            satUpdateKey = new FlatButton { Text = "Update", Icon = Glyph.Refresh, Height = StripKey, Compact = true };
            satUpdateKey.FitWidth();
            satUpdateKey.Click += (s, e) => SatFetchNow();
            satMineKey = new FlatButton { Text = "My satellites", Icon = Glyph.Satellite, Height = StripKey, Compact = true };
            satMineKey.FitWidth();
            satMineKey.Click += (s, e) => OpenMySatellites();
            satTips.SetToolTip(satMineKey, "Choose the satellites whose passes are shown; add, change or remove satellites;\nread orbit data from a file.");
            satBar.Resize += (s, e) => PlaceSatBar();
            satBar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, satBar.Height - Theme.EdgeWidth, satBar.Width);
            satBar.Controls.Add(satLowestLabel);
            satBar.Controls.Add(satLowestChoice);
            satBar.Controls.Add(satPairLabel);
            satBar.Controls.Add(satPairChoice);
            satBar.Controls.Add(satLiveKey);
            satBar.Controls.Add(satBackKey);
            satBar.Controls.Add(satArmKey);
            satBar.Controls.Add(satBeaconKey);
            satBar.Controls.Add(satCountLabel);
            satBar.Controls.Add(satOrbitLabel);
            satBar.Controls.Add(satUpdateKey);
            satBar.Controls.Add(satMineKey);

            // The list of passes.
            Card list = FillCard();
            satView = new DataList
            {
                Dock = DockStyle.Fill,
                AccessibleName = "Passes",
                EmptyGlyph = Glyph.Satellite,
                RowHeight = S(34),
                KeepSelection = true,
                OneClick = true,
            };
            satView.Add("Satellite", S(150)).Keep = true;
            satView.Add("Rises", S(130));
            satView.Add("In", S(130));
            satView.Add("Highest", S(100), right: true);
            satView.Add("Lasts", S(90), right: true);
            satView.Add("Path", S(120));
            satView.Add("Use", S(110), fill: true);
            satView.CellAt = SatCell;
            satView.LookAt = row =>
            {
                SatellitePass p = SatRow(row);
                return new RowLook { Tone = (p != null && p.Pass.IsUp(satClock())) ? Tone.Lit : Tone.None };
            };
            satView.TipAt = row =>
            {
                SatellitePass p = SatRow(row);
                return (p == null || p.Satellite.Note.Length == 0) ? null : p.Satellite.Note;
            };
            satView.SelectedIndexChanged += (s, e) =>
            {
                SatellitePass p = SatRow(satView.SelectedIndex);
                if (p != null && p != satPicked)
                {
                    satPicked = p;
                    satTrack = null;
                    SatShowPanel();
                }
            };
            satView.RowClicked += SatRowClicked;
            satView.RowActivated += SatRowClicked;
            satView.RowDoubleClicked += SatRowDoubleClicked;   // the first click has put the radio on it
            list.Controls.Add(satView);
            list.Controls.Add(satBar);
            TabOrder(satBar, satView);

            // The panel at the right: the sky, then the facts.
            var panel = new Card { Dock = DockStyle.Right, Width = S(360) };
            satPanelTitle = new LegendStrip { Text = "The sky" };
            satSky = new SkyView { Dock = DockStyle.Top, Height = S(320) };
            satFacts = new FactLines { Dock = DockStyle.Fill };
            panel.Controls.Add(satFacts);
            panel.Controls.Add(satSky);
            panel.Controls.Add(satPanelTitle);
            panel.Resize += (s, e) => SatFitPanel();

            // A note over everything, when something is missing.
            satNote = new Notice { Dock = DockStyle.Fill };
            satNoteKey = new FlatButton { Text = "Settings", Height = StripKey, Compact = true, Dock = DockStyle.Right, Visible = false };
            satNoteKey.FitWidth();
            satNoteKey.Click += (s, e) => ShowPage(settingsPage);
            satNoteHost = new Panel { Dock = DockStyle.Top, Height = S(52), BackColor = Theme.Page, Padding = new Padding(0, 0, 0, S(8)), Visible = false };
            satNoteHost.Controls.Add(satNote);
            satNoteHost.Controls.Add(satNoteKey);

            satPage.Controls.Add(list);
            satPage.Controls.Add(Gap(DockStyle.Right, S(10)));
            satPage.Controls.Add(panel);
            satPage.Controls.Add(satNoteHost);
            pageFocus[satPage] = satView;

            satFetcher = new OrbitFetcher(this, settings.SatFetchByItself, settings.SatOrbitsFetchedUtc, settings.SatOrbitsAskedUtc, settings.SatOrbitsRefusedUtc);
            satFetcher.Asking += () =>
            {
                settings.SatOrbitsAskedUtc = DateTime.UtcNow;
                SaveSettings();
                SatShowBar();
            };
            satFetcher.Fetched += OnOrbitsFetched;
            satFetcher.Wanted = SatWanted();
            return satPage;
        }

        // From Begin, once the window can be posted to.
        private void StartSatellites()
        {
            satFetcher.Start();
            SatWorkOut(true);
        }

        private void EndSatellites()
        {
            if (satFetcher != null)
            {
                satFetcher.Dispose();
            }
        }

        private int[] SatWanted()
        {
            return satList.Items.Where(i => i.Show && i.Catalogue > 0).Select(i => i.Catalogue).ToArray();
        }

        private void SaveSatList()
        {
            try
            {
                satList.Save();
            }
            catch (Exception e)
            {
                AddDetail("The list of satellites could not be kept: " + e.Message);
            }
        }

        private void SatFetchNow()
        {
            if (!satFetcher.Fetch())
            {
                SatShowBar();
            }
            SatShowBar();
        }

        private void OnOrbitsFetched(List<OrbitElements> got, string why, bool refused)
        {
            if (refused)
            {
                settings.SatOrbitsRefusedUtc = DateTime.UtcNow;
            }
            if (why == null)
            {
                settings.SatOrbitsFetchedUtc = DateTime.UtcNow;
            }
            SaveSettings();
            satFetchProblem = why;
            if (got.Count > 0)
            {
                try
                {
                    int changed = satOrbits.Merge(got);
                    AddDetail("Orbit data fetched from CelesTrak: " + got.Count + " satellites, " + changed + " with newer elements.");
                }
                catch (Exception e)
                {
                    AddDetail("The orbit data fetched could not be kept: " + e.Message);
                }
                if (satList.TakeNumbers(satOrbits))
                {
                    SaveSatList();
                }
            }
            if (why != null)
            {
                AddDetail("Orbit data: " + why + ".");
            }
            SatWorkOut(true);
        }

        // ------------------------------------------------------------------
        // Working the passes out

        // Once a second, from the window's clock.
        private void SatTick()
        {
            if (satView == null)
            {
                return;
            }
            SatWorkOut(false);
            SatTell();
            SatLive();
            SatFollow();
            SatArmTick();
            if (currentPage == satPage)
            {
                satView.Invalidate();   // "in 12 min", and the row of a satellite that has just risen
                SatShowPanel();
                SatShowBar();
            }
        }

        // Again when the place, the orbit data, the list or the lowest pass
        // has changed, every ten minutes, and when the first pass has set.
        private void SatWorkOut(bool now)
        {
            DateTime utc = satClock();
            double lat, lon;
            MyLocation(out lat, out lon);
            string key = double.IsNaN(lat) ? "" : lat.ToString("0.0000", CultureInfo.InvariantCulture) + "," + lon.ToString("0.0000", CultureInfo.InvariantCulture);
            key += "|" + satOrbits.Count + "|" + settings.SatLowest + "|" + string.Join(",", satList.Items.Where(i => i.Show).Select(i => i.Catalogue));
            bool ended = satRows.Count > 0 && satRows[0].Pass.Set <= utc;
            if (!now && key == satWorkedKey && !ended && (utc - satWorkedAt).TotalMinutes < 10 && utc >= satWorkedAt)
            {
                return;
            }
            satWorkedKey = key;
            satWorkedAt = utc;
            satHere = double.IsNaN(lat) ? null : new Observer(lat, lon);
            SatellitePass was = satPicked;
            satRows = (satHere == null) ? new List<SatellitePass>() : satList.Passes(satOrbits, satHere, utc, SatHours, settings.SatLowest);
            satView.RowCount = satRows.Count;
            satView.EmptyText = SatEmptyText();
            // The same pass picked again when it is still there; else the first.
            int at = (was == null) ? -1 : satRows.FindIndex(p => p.Satellite == was.Satellite && Math.Abs((p.Pass.Rise - was.Pass.Rise).TotalMinutes) < 2);
            if (at < 0 && satRows.Count > 0)
            {
                at = 0;
            }
            satPicked = (at >= 0) ? satRows[at] : null;
            if (satPicked != was)
            {
                satTrack = null;
            }
            if (at >= 0)
            {
                satView.SelectedIndex = at;
            }
            satView.Reload();
            SatShowBar();
            SatShowNote();
            SatShowPanel();
        }

        private string SatEmptyText()
        {
            if (satHere == null)
            {
                return "Passes need to know where you are.";
            }
            if (satOrbits.Count == 0)
            {
                return "No orbit data yet.";
            }
            if (!satList.Items.Any(i => i.Show))
            {
                return "No satellite is ticked in My satellites.";
            }
            return "No pass in the next 48 hours" + ((settings.SatLowest > 0) ? " over " + settings.SatLowest + "°." : ".");
        }

        private SatellitePass SatRow(int row)
        {
            return (row >= 0 && row < satRows.Count) ? satRows[row] : null;
        }

        private Cell SatCell(int row, int column)
        {
            SatellitePass p = SatRow(row);
            if (p == null)
            {
                return Cell.Of("");
            }
            DateTime now = satClock();
            SatPass pass = p.Pass;
            switch (column)
            {
                case 0:
                    return new Cell { Text = p.Satellite.Name, Bold = true, After = SatRadioIsOn(p) ? "radio" : null, AfterTone = Tone.Lit };
                case 1:
                    return Cell.Of(SatClock(pass.Rise, now));
                case 2:
                    if (pass.IsUp(now))
                    {
                        return new Cell { Text = "Up now", Tag = Tone.Lit };
                    }
                    return new Cell { Text = SatIn(pass.Rise - now), Soft = true };
                case 3:
                    return Cell.Of(Math.Round(pass.MaxElevation).ToString(CultureInfo.InvariantCulture) + "°");
                case 4:
                    return Cell.Of(SatLength(pass.Length));
                case 5:
                    return Cell.Of(Sky.Compass(pass.RiseAzimuth) + " to " + Sky.Compass(pass.SetAzimuth));
                default:
                    return Cell.Of(p.Satellite.Uses);
            }
        }

        // ------------------------------------------------------------------
        // What the page says

        private void PlaceSatBar()
        {
            int pad = StripPad, high = StripKey, y = (StripHigh - high) / 2;
            satLowestLabel.SetBounds(pad, y, satLowestLabel.Width, high);
            satLowestChoice.Location = new Point(satLowestLabel.Right + S(6), y);
            satPairLabel.SetBounds(satLowestChoice.Right + S(14), y, satPairLabel.Width, high);
            satPairChoice.Location = new Point(satPairLabel.Right + S(6), y);
            satLiveKey.Location = new Point(satPairChoice.Right + S(6), y);
            satBackKey.Location = new Point(satLiveKey.Right + S(6), y);
            int left = satBackKey.Right;
            foreach (FlatButton key in new[] { satArmKey, satBeaconKey })
            {
                if (key.Visible)
                {
                    key.Location = new Point(left + S(6), y);
                    left = key.Right;
                }
            }
            satMineKey.Location = new Point(satBar.Width - pad - satMineKey.Width, y);
            satUpdateKey.Location = new Point(satMineKey.Left - S(6) - satUpdateKey.Width, y);
            // In a narrow window the count gives way first, then the orbit
            // data's age (the panel says it too): each is shown whole or not at all.
            int room = Math.Max(0, satUpdateKey.Left - S(12) - left - S(14));
            int orbitWidth = Theme.Measure(satOrbitLabel.Text, Theme.Small).Width + S(4);
            if (orbitWidth > room)
            {
                orbitWidth = 0;
            }
            satOrbitLabel.SetBounds(satUpdateKey.Left - S(12) - orbitWidth, y, orbitWidth, high);
            int countWidth = Theme.Measure(satCountLabel.Text, Theme.Small).Width + S(4);
            satCountLabel.SetBounds(left + S(14), y, (countWidth <= room - orbitWidth - S(12)) ? countWidth : 0, high);
        }

        private void SatShowBar()
        {
            if (satBar == null)
            {
                return;
            }
            DateTime now = satClock();
            int up = satRows.Count(p => p.Pass.IsUp(now));
            string count = (satRows.Count == 0) ? "" : Count(satRows.Count, "pass", "passes") + " in 48 hours" + ((up > 0) ? ", " + up + " up now" : "");
            string orbit;
            if (satFetcher != null && satFetcher.Busy)
            {
                orbit = "Fetching orbit data...";
            }
            else if (satOrbits.Count == 0)
            {
                orbit = "No orbit data yet";
            }
            else if (settings.SatOrbitsFetchedUtc != DateTime.MinValue)
            {
                orbit = "Orbit data fetched " + SatWhen(settings.SatOrbitsFetchedUtc, DateTime.UtcNow);
            }
            else
            {
                orbit = "Orbit data read from a file";
            }
            bool changed = satCountLabel.Text != count || satOrbitLabel.Text != orbit;
            satCountLabel.Text = count;
            satOrbitLabel.Text = orbit;
            DateTime free = OrbitFetcher.FreeAt(settings.SatOrbitsAskedUtc, settings.SatOrbitsRefusedUtc);
            bool may = (satFetcher == null || !satFetcher.Busy) && DateTime.UtcNow >= free;
            satUpdateKey.Enabled = may;
            satTips.SetToolTip(satUpdateKey, may ? "Fetch the orbit data from CelesTrak now" :
                (satFetcher != null && satFetcher.Busy) ? "Fetching now" :
                "CelesTrak asks for no more than one fetch in two hours (a day after a refusal).\nUpdate is free again at " + free.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture) + ".");
            if (changed)
            {
                PlaceSatBar();
            }
        }

        // A sentence over the page when something stops it working out passes,
        // or when the orbit data has grown old.
        private void SatShowNote()
        {
            string say = null;
            Tone tone = Tone.Amber;
            bool settingsKey = false;
            DateTime now = satClock();
            if (satSaying != null)
            {
                say = satSaying;
                tone = satSayingTone;
            }
            else if (SatSquelchOpen())
            {
                say = "The radio's squelch is fully open, so it never finds a quiet moment and no packet will be sent. Close it a step or two, to where the satellite opens it and the noise does not.";
            }
            else if (satHere == null)
            {
                say = "Passes need to know where you are: type your location on the Settings page, or connect a radio that has its location set.";
                settingsKey = true;
            }
            else if (satOrbits.Count == 0)
            {
                say = "No orbit data yet. It is fetched from CelesTrak by itself when the internet is there, or it can be read from a file in My satellites." +
                      ((satFetchProblem != null) ? " (" + satFetchProblem + ".)" : "");
            }
            else
            {
                var shown = satList.Items.Where(i => i.Show).Select(i => new { Sat = i, Elements = satOrbits.Find(i.Catalogue) }).ToList();
                var old = shown.Where(x => x.Elements != null && x.Elements.AgeDays(now) > SatelliteList.TooOldDays).Select(x => x.Sat.Name).ToList();
                var stale = shown.Where(x => x.Elements != null && x.Elements.AgeDays(now) > SatelliteList.StaleDays && x.Elements.AgeDays(now) <= SatelliteList.TooOldDays)
                                 .Select(x => x.Sat.Name).ToList();
                if (old.Count > 0)
                {
                    say = "The orbit data for " + Joined(old) + " is more than 30 days old, so its passes are not shown. Press Update, or read newer data from a file.";
                }
                else if (stale.Count > 0)
                {
                    say = "The orbit data for " + Joined(stale) + " is more than a week old: its times may be off by minutes. Press Update.";
                    tone = Tone.Blue;
                }
            }
            satNoteKey.Visible = settingsKey;
            if (say == null)
            {
                satNoteHost.Visible = false;
                return;
            }
            satNote.Say(say, tone);
            satNoteHost.Height = Math.Max(S(52), satNote.Height + S(8));
            satNoteHost.Visible = true;
        }

        private static string Joined(List<string> names)
        {
            if (names.Count == 1)
            {
                return names[0];
            }
            return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
        }

        // The sky gives its room to the facts when there are many (a pass
        // on the APRS pair has fourteen), down to a small sky; under that
        // the lines themselves draw closer.
        private void SatFitPanel()
        {
            Control panel = satSky.Parent;
            int lines = Math.Max(11, satFacts.Count);
            int high = Math.Min(panel.Width, Math.Max(S(160), panel.Height - LegendStrip.High - FactLines.LineHigh * lines - S(8)));
            if (lines > 11 && high == S(160))
            {
                // No room for all at a full line each: the sky goes down to
                // 144, and the lines to 26.
                high = Math.Min(S(160), Math.Max(S(144), panel.Height - LegendStrip.High - S(26) * lines - S(8)));
            }
            if (satSky.Height != high)
            {
                satSky.Height = high;
            }
        }

        // The panel: the sky and the facts of the pass picked.
        private void SatShowPanel()
        {
            if (satSky == null)
            {
                return;
            }
            SatellitePass p = satPicked;
            DateTime now = satClock();
            if (p == null || satHere == null)
            {
                satPanelTitle.Text = "The sky";
                satSky.Show(null, null, (satHere == null) ? "Where are you?" : "No pass to show");
                satFacts.Set(new List<KeyValuePair<string, string>>());
                return;
            }
            if (satTrack == null)
            {
                satTrack = Sky.Track(p.Model, satHere, p.Pass);
            }
            SatPass pass = p.Pass;
            SatelliteEntry s = p.Satellite;
            bool up = pass.IsUp(now);
            SkyPoint at;
            bool placed = Sky.Look(p.Model, satHere, up ? now : pass.Rise, out at);
            satPanelTitle.Text = s.Name + (up ? ", up now" : ", next pass");
            satSky.Show(satTrack, (up && placed) ? at : (SkyPoint?)null, "");

            bool on = SatRadioIsOn(p);
            int pair = on ? satOnPair : SatRadio.PairFor(s, settings.SatPair);
            long down, upHz;
            int tone;
            SatRadio.Nominal(s, pair, out down, out upHz, out tone);
            var facts = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (k, v) => facts.Add(new KeyValuePair<string, string>(k, v));
            if (up)
            {
                add("Azimuth", Math.Round(at.Azimuth).ToString(CultureInfo.InvariantCulture) + "°  " + Sky.Compass(at.Azimuth));
                add("Elevation", Math.Round(at.Elevation).ToString(CultureInfo.InvariantCulture) + "°");
                add("Sets in", SatCountdown(pass.Set - now));
            }
            else
            {
                add("Rises", SatClock(pass.Rise, now) + "  in " + SatCountdown(pass.Rise - now));
                add("Highest", Math.Round(pass.MaxElevation).ToString(CultureInfo.InvariantCulture) + "° at " + pass.Top.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture));
                add("Lasts", SatLength(pass.Length));
            }
            add("Path", Sky.Compass(pass.RiseAzimuth) + " to " + Sky.Compass(pass.SetAzimuth));
            if (pair >= 0 && (s.HasVoice ? 1 : 0) + (s.HasAprs ? 1 : 0) + (s.HasOther ? 1 : 0) > 1)
            {
                add("Use", SatRadio.PairNames[pair]);
            }
            if (down > 0)
            {
                long hz = Doppler.Receive(down, at.RangeRate);
                add("Receive", SatMhz(hz) + "  " + SatShift(hz - down));
            }
            if (upHz > 0)
            {
                long hz = Doppler.Transmit(upHz, at.RangeRate);
                add("Transmit", SatMhz(hz) + "  " + SatShift(hz - upHz));
            }
            if (tone > 0)
            {
                add("Tone", "PL " + (tone / 10.0).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (s.ArmTone > 0 && pair == SatRadio.Voice)
            {
                add("Arm tone", (s.ArmTone / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " Hz");
            }
            if (pair >= 0)
            {
                add("Mode", s.Mode);
            }
            if (on)
            {
                add("Radio", (satSetRx == 0) ? "Tuning..." : (satArm != 0) ? "Arming the satellite..." : up ? "On it, following the shift" : (now < pass.Rise) ? "On it, waiting for the rise" : "On it");
                if (satOnPair == SatRadio.Aprs && satSetRx != 0)
                {
                    add("Packets go via", SatRadio.Path(s));
                    add("Heard through it", (satThrough.Count == 0) ? "Nobody yet" : Count(satThrough.Count, "station", "stations"));
                    if (satOwnHeardUtc != DateTime.MinValue)
                    {
                        add("Its own packet", "Heard " + satOwnHeardUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture));
                    }
                    if (satBeaconSaid != null)
                    {
                        add("Beacon", satBeaconSaid);
                    }
                }
                if (satBefore != null)
                {
                    add("Then back to", satBefore.IsVfo ? satBefore.FrequencyText + ", VFO" : satBefore.WhereText);
                }
            }
            else
            {
                add("Radio", (satOn != null) ? "On " + satOn.Satellite.Name : (Fresh() == null) ? "Not connected" : SatLiveSays(p, now));
            }
            add("Orbit data", SatAge(p.Elements.AgeDays(now)));
            satFacts.Set(facts);
            SatFitPanel();
        }

        // ------------------------------------------------------------------
        // The radio on a satellite

        private const string SatBackTip = "After a click on a pass has put the radio on a satellite:\nputs it back where it was before.";

        private static bool SatSamePass(SatellitePass a, SatellitePass b)
        {
            return a != null && b != null && a.Satellite == b.Satellite && Math.Abs((a.Pass.Rise - b.Pass.Rise).TotalMinutes) < 2;
        }

        // The radio is on this pass, or on its way there.
        private bool SatRadioIsOn(SatellitePass p)
        {
            return satOn != null && SatSamePass(satOn, p);
        }

        // A sentence over the page about the radio; null takes it away.
        // passing: it goes by itself after 12 seconds.
        private void SaySat(string text, Tone tone, bool passing = true)
        {
            ApiHears(text);
            satSaying = string.IsNullOrEmpty(text) ? null : text;
            satSayingTone = tone;
            satSayingUntil = (satSaying != null && passing) ? Clock.Now + 12000 : 0;
            if (satNote != null)
            {
                SatShowNote();
            }
        }

        // What the radio is to be set to for a pass at this moment: before
        // the pass, what it rises on.
        private bool SatWanted(SatellitePass p, int pair, out long down, out long up, out int tone, out double rangeRate)
        {
            SatRadio.Nominal(p.Satellite, pair, out down, out up, out tone);
            rangeRate = 0;
            SkyPoint at;
            if (satHere == null || !Sky.Look(p.Model, satHere, SatRadio.Moment(p.Pass, satClock()), out at))
            {
                return false;
            }
            rangeRate = at.RangeRate;
            return true;
        }

        // A click on a pass, or Enter on it: the pass is shown, and the radio
        // is put on its satellite.
        private void SatRowClicked(int row)
        {
            SatellitePass p = SatRow(row);
            if (p == null)
            {
                return;
            }
            if (satView.SelectedIndex != row)
            {
                satView.SelectedIndex = row;
            }
            if (satOn != null && !SatSamePass(satOn, p) && satOn.Pass.IsUp(satClock()))
            {
                SatLetGo(satOn);   // left for another by hand: Track Live does not go back to it
            }
            SatPutRadioOn(p);
        }

        // A double click on a pass: My satellites, open on that satellite's
        // change (its mode, frequencies, tones), as a double click on the
        // Channel page opens the channel's.
        private void SatRowDoubleClicked(int row)
        {
            SatellitePass p = SatRow(row);
            if (p != null)
            {
                OpenMySatellites(p.Satellite);
            }
        }

        private void SatPutRadioOn(SatellitePass p)
        {
            string name = p.Satellite.Name;
            LinkSnapshot now = Fresh();
            if (now == null || worker == null)
            {
                return;   // the pass is shown; the panel's Radio line says "Not connected"
            }
            if (!now.Radio.KnowsRepeater)
            {
                SaySat("Putting the radio on a satellite needs newer firmware on the radio: " + Connection.FirmwareForRepeater + ".", Tone.Amber);
                return;
            }
            if (satGoingBack || satAskedRx != 0)
            {
                return;   // the radio has not answered the last one
            }
            int pair = SatRadio.PairFor(p.Satellite, settings.SatPair);
            if (pair < 0)
            {
                SaySat(name + " has no frequencies: give it some in My satellites.", Tone.Amber);
                return;
            }
            if (SatRadioIsOn(p) && satOnPair == pair && satSetRx != 0)
            {
                return;   // on it already
            }
            long down, up, rx, tx;
            int tone;
            double rate;
            if (!SatWanted(p, pair, out down, out up, out tone, out rate))
            {
                SaySat("Where " + name + " is could not be worked out, so the radio was not moved.", Tone.Amber);
                return;
            }
            SatRadio.Frequencies(down, up, rate, out rx, out tx);
            if (!RadioSettings.CanTune(rx) || !RadioSettings.CanTune(tx))
            {
                SaySat("The radio cannot tune to " + name + "'s " + SatRadio.PairNames[pair].ToLowerInvariant() + " frequencies (" + SatMhz(rx) + ", " + SatMhz(tx) +
                       "). It tunes from 127 to 178 MHz and from 380 to 564 MHz.", Tone.Amber);
                return;
            }
            if (satOn == null || satBefore == null)
            {
                satBefore = now.Radio;   // where Back goes
                satBeforeScanning = now.Meter != null && now.Meter.Scanning;
            }
            StopWater(null, Tone.None);   // a band scan of the Waterfall page's would hold the receiver
            if (!SatSamePass(satOn, p))
            {
                satThrough.Clear();
                satOwnHeardUtc = DateTime.MinValue;
                satBeaconSaid = null;
                satBeaconInfo = null;
            }
            satOn = p;
            satOnPair = pair;
            satSetRx = satSetTx = 0;
            satSeen = false;
            satTryAt = 0;
            satArm = 0;
            SaySat(null, Tone.None);
            AddDetail("Satellites: asking the radio to tune its VFO to " + name + " (" + SatRadio.PairNames[pair] + "): receive " + SatMhz(rx) + ", transmit " + SatMhz(tx) +
                      ((tone > 0) ? ", PL " + (tone / 10.0).ToString("0.0", CultureInfo.InvariantCulture) : ", no tone") + ", " + p.Satellite.Mode + ".");
            SatSend(rx, tx, tone, rate);
            SatRadioChanged();
        }

        // With TUNE: the first setting, and every setting of firmware that
        // has no TRACK. The squelch is the one the radio was left on when it
        // was last on a satellite, the first time; after that it stays as it
        // is, so that a squelch set during the pass is not undone.
        private void SatSend(long rx, long tx, int tone, double setFor)
        {
            satAskedRx = rx;
            satAskedTx = tx;
            satAskedFor = setFor;
            satAskedTrack = false;
            worker.Tune(rx, (satOn != null) ? satOn.Satellite.Mode : RadioSettings.Modes[0], (satSetRx == 0) ? settings.SatSquelch : 0, tx, SatRadio.ToneText(tone), "0");
        }

        // With TRACK: the two frequencies and nothing else; tone, when not
        // null, the tone to send from now on.
        private void SatSendTrack(long rx, long tx, string tone, double setFor)
        {
            satAskedRx = rx;
            satAskedTx = tx;
            satAskedFor = setFor;
            satAskedTrack = true;
            worker.Track(rx, tx, tone);
        }

        // Voice, APRS or Other chosen in the bar: kept, and a radio that is
        // on a satellite goes to that pair of it.
        private void SatPairChosen()
        {
            settings.SatPair = Math.Max(SatRadio.Voice, Math.Min(SatRadio.Other, satPairChoice.SelectedIndex));
            SaveSettings();
            SatellitePass p = satOn;
            if (p != null && SatRadio.PairFor(p.Satellite, settings.SatPair) != satOnPair)
            {
                SatPutRadioOn(p);
            }
            SatShowPanel();
        }

        // The list's tag, the panel's lines and the Back key, after a change.
        private void SatRadioChanged()
        {
            bool back = satOn != null && satBefore != null;
            satBackKey.Enabled = back && !satGoingBack && satAskedRx == 0;
            satTips.SetToolTip(satBackKey, !back ? SatBackTip
                : "Put the radio back where it was before the click: " + (satBefore.IsVfo ? satBefore.FrequencyText + ", on its VFO" : satBefore.WhereText) +
                  (satBeforeScanning ? ", scanning" : "") + ".\nIt goes back by itself 30 seconds after the satellite has set.");
            bool there = satOn != null && satSetRx != 0;
            bool arm = there && satOnPair == SatRadio.Voice && satOn.Satellite.ArmTone > 0;
            bool beacon = there && satOnPair == SatRadio.Aprs;
            if (satArmKey.Visible != arm || satBeaconKey.Visible != beacon)
            {
                satArmKey.Visible = arm;
                satBeaconKey.Visible = beacon;
                PlaceSatBar();
            }
            satArmKey.Enabled = arm && satArm == 0;
            satBeaconKey.Enabled = beacon && satBeaconInFlight == null;

            // The satellite's name where the display and a recording would
            // say VFO A; a waiting packet in the first free slot while the
            // radio is on a satellite's digipeater.
            worker?.NameVfo(crossRunning ? CrossbandPlan.RecordingName : there ? satOn.Satellite.Name : null);
            if (beacon != satAtOnce && worker != null)
            {
                satAtOnce = beacon;
                worker.Persistence(beacon);
            }
            satView.Invalidate();
            SatShowNote();
            SatShowPanel();
            ApiSatelliteChanged();
        }

        private void SatForget()
        {
            satOn = null;
            satBefore = null;
            satSetRx = satSetTx = satAskedRx = satAskedTx = 0;
            satAskedTrack = false;
            satSeen = false;
            satGoingBack = false;
            satTryAt = 0;
            satArm = 0;
            satBeaconInFlight = null;
            satLiveTaking = null;
            SatRadioChanged();
        }

        // The satellite's name for the radio's display in the band, while
        // the radio's VFO is kept on it.
        private RadioStatus SatNamed(RadioStatus r)
        {
            if (crossRunning && r != null && r.IsVfo)
            {
                return r.Named(CrossbandPlan.RecordingName);
            }
            return (r != null && satOn != null && satSetRx != 0 && r.IsVfo) ? r.Named(satOn.Satellite.Name) : r;
        }

        // The path of what the Companion sends now: the satellite's while the
        // radio is on its APRS pair; null for the radio's own.
        private string SatPathNow()
        {
            return (satOn != null && satSetRx != 0 && satOnPair == SatRadio.Aprs) ? SatRadio.Path(satOn.Satellite) : null;
        }

        // On a satellite's APRS pair with the squelch fully open: the radio
        // counts the channel as busy while its squelch is open, so it would
        // never send.
        private bool SatSquelchOpen()
        {
            LinkSnapshot now = Fresh();
            return satOn != null && satSetRx != 0 && satOnPair == SatRadio.Aprs && now != null && now.Radio.IsFm && now.Radio.Squelch == RadioSettings.SquelchMin;
        }

        // Once a second: the radio kept on the satellite. It is set again
        // when the Doppler shift has moved a step (SatRadio.IsOff), never
        // while it transmits (a transmission ends on the frequency it began
        // on, as on the radio's own satellite screen), and put back where it
        // was 30 seconds after the satellite has set. A radio moved some
        // other way (a channel clicked, the knob) is left where it is.
        private void SatFollow()
        {
            if (satSaying != null && satSayingUntil != 0 && Clock.Now >= satSayingUntil)
            {
                SaySat(null, Tone.None);
            }
            SatellitePass p = satOn;
            if (p == null)
            {
                return;
            }
            string name = p.Satellite.Name;
            LinkSnapshot now = Fresh();
            if (now == null)
            {
                SatForget();
                SaySat("The link to the radio was lost, so it is no longer kept on " + name + "." +
                       (settings.SatLive ? " Track Live puts it back on once the radio is connected." : " Click the pass again once it is connected."), Tone.Amber, false);
                return;
            }
            if (satAskedRx != 0 || satGoingBack || satSetRx == 0 || Decoding)
            {
                return;   // waiting for the radio's answer, or for Decode Channel to be closed
            }
            if (now.Radio.IsVfo && now.Radio.FrequencyHz == satSetRx)
            {
                satSeen = true;
            }
            else if (satSeen || Clock.Now - satSetAt > 5000)
            {
                SatMovedOff(p, "The radio was moved off " + name);
                return;
            }
            if (Clock.Now < satTryAt)
            {
                return;
            }
            if ((satClock() - p.Pass.Set).TotalSeconds >= SatRadio.BackAfterSeconds)
            {
                SatBack(true);
                return;
            }
            if (satArm != 0 || (now.Meter != null && now.Meter.Transmitting))
            {
                return;   // a transmission ends on the frequency it began on
            }
            bool fine = now.Radio.KnowsTrack;
            long step = SatRadio.Step(fine);
            long down, up, rx, tx;
            int tone;
            double rate;
            if (!SatWanted(p, satOnPair, out down, out up, out tone, out rate))
            {
                return;
            }
            double setFor = satSetFor;
            rx = satSetRx;
            tx = satSetTx;
            if (SatRadio.IsOff(down, up, satSetFor, rate, step))
            {
                setFor = SatRadio.Next(down, up, satSetFor, rate, step);
                SatRadio.Frequencies(down, up, setFor, out rx, out tx);
            }
            if (rx == satSetRx && tx == satSetTx)
            {
                satSetFor = setFor;
                if (fine && Clock.Now - satTrackAt >= SatRadio.RepeatMs)
                {
                    SatSendTrack(rx, tx, null, setFor);   // the same figures: the radio is still kept on the satellite
                }
                return;
            }
            if (fine)
            {
                SatSendTrack(rx, tx, null, setFor);
            }
            else
            {
                SatSend(rx, tx, tone, setFor);
            }
        }

        // With every look at the radio's lights: the moment the red light
        // goes out the radio is set to where the satellite has got to, not
        // at the next second.
        private void SatLights(LinkSnapshot s)
        {
            bool transmitting = s != null && s.Meter != null && s.Meter.Transmitting;
            if (satWasTransmitting && !transmitting && satOn != null)
            {
                satWasTransmitting = false;
                SatFollow();
            }
            satWasTransmitting = transmitting;
        }

        // The radio's answer to a TRACK of this page's: a step of the
        // following, the one that keeps the radio counted as followed, or a
        // change of the tone sent. True when it was one of them.
        private bool SatTrackFinished(string value, bool ok, string result)
        {
            if (!satAskedTrack || satAskedRx == 0 || value != Connection.TrackValue(satAskedRx, satAskedTx))
            {
                return false;
            }
            long rx = satAskedRx, tx = satAskedTx;
            satAskedRx = satAskedTx = 0;
            satAskedTrack = false;
            SatellitePass p = satOn;
            if (p == null)
            {
                return true;
            }
            string name = p.Satellite.Name;
            if (ok)
            {
                if (rx != satSetRx || tx != satSetTx)
                {
                    satSetAt = Clock.Now;
                    satSeen = false;
                }
                satSetRx = rx;
                satSetTx = tx;
                satSetFor = satAskedFor;
                satTrackAt = Clock.Now;
                SatArmAnswered(true, result);
                return true;
            }
            if (satArm != 0)
            {
                SatArmAnswered(false, result);
                return true;
            }
            AddDetail("Satellites: following " + name + ": " + result + ".");
            switch (result)
            {
                case "not VFO":
                    SatMovedOff(p, "The radio was moved off " + name);
                    break;
                case "not FM":
                    SatMovedOff(p, "The radio was put on DMR");
                    break;
                case "transmitting":
                    satTryAt = Clock.Now + 300;   // set again the moment it stops
                    break;
                case "scanning":
                    satTryAt = Clock.Now + 3000;
                    SaySat("The radio is scanning on its VFO, so it is not following " + name + "'s shift. Stop the scan at the radio.", Tone.Amber);
                    break;
                default:
                    satTryAt = Clock.Now + 2000;
                    break;
            }
            return true;
        }

        // The radio's answer to a TUNE of this page's: the click's, a step of
        // the following, or Back to a VFO. True when it was one of them.
        private bool SatTuneFinished(long hz, bool ok, string result)
        {
            RadioStatus was = satBefore;
            if (satGoingBack && was != null && was.IsVfo && hz == was.FrequencyHz)
            {
                SatBackDone(was, result);
                return true;
            }
            if (satAskedRx == 0 || hz != satAskedRx)
            {
                return false;
            }
            long rx = satAskedRx, tx = satAskedTx;
            satAskedRx = satAskedTx = 0;
            SatellitePass p = satOn;
            if (p == null)
            {
                return true;
            }
            bool first = satSetRx == 0;
            string name = p.Satellite.Name;
            if (ok)
            {
                satSetRx = rx;
                satSetTx = tx;
                satSetFor = satAskedFor;
                satSetAt = Clock.Now;
                satSeen = false;
                satTrackAt = 0;   // with TRACK, one follows at once: the radio counts as followed from then
                if (satArm == 0)
                {
                    AddDetail("Satellites: the radio is on " + name + ", receive " + SatMhz(rx) + ", transmit " + SatMhz(tx) + (first ? "." : " (the shift has moved)."));
                }
                if (first && satLiveTaking != null)
                {
                    AddDetail("Satellites: " + satLiveTaking);
                    SatellitePass taken = p;
                    SayScan(satLiveTaking, "Back", () => { SatLetGo(taken); SatBack(false); }, 20000);   // left alone even if the radio is between two takes
                    satLiveTaking = null;
                }
                if (satArm != 0)
                {
                    SatArmAnswered(true, result);
                }
            }
            else if (satArm != 0)
            {
                SatArmAnswered(false, result);
            }
            else if (first)
            {
                AddDetail("Satellites: tune to " + name + ": " + result + ".");
                SatForget();   // it never left: nothing to follow, nowhere to go back to
                SaySat((result == "out of band") ? "The radio cannot tune to " + SatMhz(rx) + ". It tunes from 127 to 178 MHz and from 380 to 564 MHz."
                                                 : WhyNot(result, "The radio is not connected, so it was not put on " + name + ".", "The radio did not tune: "), Tone.Amber);
                return true;
            }
            else
            {
                // A step refused (a menu open on the radio, a packet going
                // out): the radio stays where it was set, and is asked again.
                AddDetail("Satellites: following " + name + ": " + result + ". Asked again in 3 seconds.");
                satTryAt = Clock.Now + 3000;
                SaySat("The radio is not following " + name + "'s shift for now. " + WhyNot(result, "The radio is not connected.", "The radio did not tune: "), Tone.Amber);
            }
            SatRadioChanged();
            return true;
        }

        // Back, or 30 seconds after the satellite has set: the radio where
        // it was before the click.
        private void SatBack(bool byItself)
        {
            RadioStatus was = satBefore;
            if (satGoingBack || satAskedRx != 0)
            {
                return;
            }
            if (!byItself)
            {
                SatLetGo(satOn);   // Back pressed: Track Live does not take this pass again
            }
            if (was == null)
            {
                SatForget();
                return;
            }
            if (Fresh() == null || worker == null)
            {
                SaySat("The radio is not connected.", Tone.Amber);
                return;
            }
            LinkSnapshot left = Fresh();
            if (left != null && left.Radio.IsVfo && left.Radio.IsFm && left.Radio.HasSquelch && satSetRx != 0 && left.Radio.Squelch != settings.SatSquelch)
            {
                settings.SatSquelch = left.Radio.Squelch;   // as the radio was left: the next satellite begins with it
                SaveSettings();
            }
            satGoingBack = true;
            satBackByItself = byItself;
            satArm = 0;
            if (was.IsVfo)
            {
                AddDetail("Satellites: asking the radio to go back to its VFO as it was: " + was.FrequencyText + " " + was.ModeText + ".");
                worker.TuneBack(was);
            }
            else
            {
                AddDetail("Satellites: asking the radio to go back to " + was.WhereText + " (zone " + was.Zone.ToString(CultureInfo.InvariantCulture) +
                          ", channel " + was.Channel.ToString(CultureInfo.InvariantCulture) + ")" + (satBeforeScanning ? ", and to scan again." : "."));
                worker.Select(was.Zone, was.Channel);
            }
            SatRadioChanged();
        }

        // The radio's answer to Back's change of channel. True when it was for it.
        private bool SatSelectFinished(int zone, int channel, string result)
        {
            RadioStatus was = satBefore;
            if (!satGoingBack || was == null || was.IsVfo || zone != was.Zone || channel != was.Channel)
            {
                return false;
            }
            SatBackDone(was, result);
            return true;
        }

        private void SatBackDone(RadioStatus was, string result)
        {
            satGoingBack = false;
            string name = (satOn != null) ? satOn.Satellite.Name : "the satellite";
            if (result == "ok")
            {
                bool scan = !was.IsVfo && satBeforeScanning;
                bool byItself = satBackByItself;
                SatForget();
                if (scan)
                {
                    scanStartAsked = true;
                    scanStartAskedAt = Clock.Now;
                    worker.Scan(Connection.ScanStart);
                }
                string said = (byItself ? name + " has set. " : "") + "The radio is back on " + (was.IsVfo ? was.FrequencyText + ", on its VFO" : was.WhereText) + (scan ? ", scanning." : ".");
                SaySat(said, Tone.Green);
                if (byItself && settings.SatLive)
                {
                    SayScan("Track Live: " + said);   // it was moved by itself: said on whichever page is open
                }
                return;
            }
            AddDetail("Satellites: back: " + result + ".");
            if (result == "no such zone" || result == "no such channel")
            {
                SatForget();
                SaySat("The radio's channels have changed since: put it on its channel from the Channel page.", Tone.Amber);
                return;
            }
            satTryAt = Clock.Now + 5000;   // gone by itself, it is asked again
            SaySat(WhyNot(result, "The radio is not connected, so it could not go back.", "The radio did not go back: "), Tone.Amber);
            SatRadioChanged();
        }

        // ------------------------------------------------------------------
        // Arming a satellite

        // Arm: the satellite's arm tone in place of its access tone, the
        // radio keyed for two and a half seconds without sound, and the
        // access tone back. SO-50's repeater is switched on that way, for
        // ten minutes. The tone is the radio's own, so nothing but the
        // setting and the keying is asked of it.
        private void SatArm()
        {
            SatellitePass p = satOn;
            LinkSnapshot now = Fresh();
            if (p == null || now == null || worker == null || satSetRx == 0 || satArm != 0 || satGoingBack || satOnPair != SatRadio.Voice || p.Satellite.ArmTone <= 0)
            {
                return;
            }
            string name = p.Satellite.Name;
            if (!now.Radio.KnowsPtt)
            {
                SaySat("Arming " + name + " from this PC needs newer firmware on the radio: " + Connection.FirmwareForPtt + ".", Tone.Amber);
                return;
            }
            if (satAskedRx != 0 || (now.Meter != null && now.Meter.Transmitting) || now.TalkHeld)
            {
                SaySat("The radio is busy: press Arm again when it has stopped transmitting.", Tone.Amber);
                return;
            }
            satArm = 1;
            satArmAt = Clock.Now;
            satArmFailed = null;
            SaySat(null, Tone.None);
            AddDetail("Satellites: arming " + name + ": asking the radio to send " + SatHz(p.Satellite.ArmTone) + " in place of its access tone.");
            SatSendTone(p.Satellite.ArmTone);
            SatRadioChanged();
        }

        private string satArmFailed;   // why the arming transmission did not go out; null: it did

        // The tone the radio sends from now on, with the frequencies as they are.
        private void SatSendTone(int tone)
        {
            LinkSnapshot now = Fresh();
            string text = SatRadio.ToneText(tone);
            if (now != null && now.Radio.KnowsTrack)
            {
                SatSendTrack(satSetRx, satSetTx, text, satSetFor);
                return;
            }
            satAskedRx = satSetRx;
            satAskedTx = satSetTx;
            satAskedFor = satSetFor;
            satAskedTrack = false;
            worker.Tune(satSetRx, RadioSettings.Modes[0], 0, satSetTx, text, "0");
        }

        // The radio's answer while arming: to the arm tone, or to the access
        // tone put back.
        private void SatArmAnswered(bool ok, string result)
        {
            SatellitePass p = satOn;
            if (satArm == 0 || p == null)
            {
                return;
            }
            string name = p.Satellite.Name;
            if (satArm == 1)
            {
                if (!ok)
                {
                    satArm = 0;
                    AddDetail("Satellites: arming " + name + ": " + result + ".");
                    SaySat(name + " was not armed. " + WhyNot(result, "The radio is not connected.", "The radio did not take its arm tone: "), Tone.Amber);
                    SatRadioChanged();
                    return;
                }
                LinkSnapshot s = Fresh();
                satArmPresses = (s != null) ? s.TalkPresses : 0;
                satArm = 2;
                satArmAt = Clock.Now;
                talkPressesAsked++;
                talkProblemSaid = null;
                worker.TalkPress("", new float[8 * SatRadio.ArmMs]);   // silence: the tone goes out with it
                AddDetail("Satellites: arming " + name + ": the radio is keyed for " + (SatRadio.ArmMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " seconds with " + SatHz(p.Satellite.ArmTone) + ", without sound.");
                SatRadioChanged();
            }
            else if (satArm == 3)
            {
                if (!ok)
                {
                    satArmAt = Clock.Now + 1000;   // asked again: the radio must not be left sending the arm tone
                    AddDetail("Satellites: " + name + "'s access tone back: " + result + ". Asked again.");
                    return;
                }
                satArm = 0;
                if (satArmFailed != null)
                {
                    SaySat(name + " was not armed: " + satArmFailed, Tone.Amber);
                }
                else
                {
                    AddDetail("Satellites: " + name + " armed; the radio sends " + SatHz(p.Satellite.Tone) + " again.");
                    SaySat(name + " was sent its arm tone, " + SatHz(p.Satellite.ArmTone) + ". Its repeater stays on for about ten minutes; the radio sends " +
                           ((p.Satellite.Tone > 0) ? SatHz(p.Satellite.Tone) : "no tone") + " again.", Tone.Green);
                }
                SatRadioChanged();
            }
        }

        // With every look at the radio's lights: the arming transmission
        // over, the access tone is put back, and asked for again until the
        // radio has taken it.
        private void SatArmTick()
        {
            if (satArm == 0)
            {
                return;
            }
            SatellitePass p = satOn;
            LinkSnapshot s = Fresh();
            if (p == null)
            {
                satArm = 0;
                return;
            }
            if (s == null)
            {
                return;   // the following says that the link was lost
            }
            if (satArm == 1 && satAskedRx == 0 && Clock.Now - satArmAt > 8000)
            {
                satArm = 0;   // its answer never came
                SatRadioChanged();
            }
            if (satArm == 2)
            {
                bool pressed = s.TalkPresses > satArmPresses;
                if ((pressed && !s.TalkHeld && !s.TalkOnAir) || Clock.Now - satArmAt > SatRadio.ArmMs + 8000)
                {
                    satArmFailed = !pressed ? "the radio did not key." : (s.TalkProblem != null) ? s.TalkProblem : null;
                    satArm = 3;
                    satArmAt = Clock.Now;
                }
            }
            if (satArm == 3 && satAskedRx == 0 && Clock.Now >= satArmAt && !(s.Meter != null && s.Meter.Transmitting))
            {
                satArmAt = Clock.Now + 1000;
                SatSendTone(p.Satellite.Tone);
            }
        }

        private static string SatHz(int tenths)
        {
            return (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " Hz";
        }

        // ------------------------------------------------------------------
        // APRS through a satellite

        // Send beacon: this station's place, once, by the satellite's path,
        // with the picture and comment of the APRS page's beacon. It waits
        // for a quiet moment as every packet from the PC does.
        private void SatSendBeacon()
        {
            SatellitePass p = satOn;
            LinkSnapshot now = Fresh();
            if (p == null || satSetRx == 0 || satOnPair != SatRadio.Aprs || now == null || worker == null)
            {
                return;
            }
            string name = p.Satellite.Name;
            RadioStatus radio = now.Radio;
            double lat, lon;
            MyLocation(out lat, out lon);
            int since = (int)(DateTime.UtcNow - satBeaconSentUtc).TotalSeconds;
            string why = null;
            if (!radio.HasCall)
            {
                why = "The radio has no callsign. " + radio.WhereToSetCall;
            }
            else if (!radio.IsFm || !radio.IsVfo)
            {
                why = "The radio is no longer on " + name + ".";
            }
            else if (double.IsNaN(lat))
            {
                why = "This station's place is not known. Type it on the Settings page, or let the radio's GPS find it.";
            }
            else if (satBeaconInFlight != null)
            {
                why = "The last beacon is still going out.";
            }
            else if (satBeaconSentUtc != DateTime.MinValue && since >= 0 && since < Beacon.WaitSeconds)
            {
                why = "A beacon went out " + Count(since, "second", "seconds") + " ago. Another can go in " + Count(Beacon.WaitSeconds - since, "second", "seconds") + ".";
            }
            if (why != null)
            {
                SaySat(why, Tone.Amber);
                return;
            }
            BeaconSymbol symbol = Beacon.Symbols[Beacon.SymbolIndex(settings.BeaconSymbol)];
            string info = Beacon.BuildPosition(lat, lon, symbol, settings.BeaconComment);
            Ax25Frame frame = Ax25Frame.Build(radio.Address, Aprs.ToCall, SatRadio.Path(p.Satellite), info);
            if (!worker.Send(frame, false))
            {
                SaySat("The radio is not connected.", Tone.Amber);
                return;
            }
            satBeaconInFlight = frame;
            satBeaconInfo = info;
            satBeaconSentUtc = DateTime.MinValue;
            satBeaconSaid = "Going out...";
            SaySat(null, Tone.None);
            AddDetail("Satellites: beacon for " + name + " handed to the radio: " + PacketLog.Printable(frame.ToString()));
            SatRadioChanged();
        }

        // What the radio said about a frame of ours: only Send beacon's counts here.
        private void SatSendFinished(Ax25Frame frame, string result)
        {
            if (satBeaconInFlight == null || !ReferenceEquals(frame, satBeaconInFlight))
            {
                return;
            }
            satBeaconInFlight = null;
            if (result == "ok")
            {
                satBeaconSentUtc = DateTime.UtcNow;
                satBeaconSaid = "Sent " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
                AddDetail("Satellites: beacon sent.");
            }
            else
            {
                satBeaconInfo = null;
                string why = (result == "link lost") ? "the radio was not connected"
                           : (result == "no answer from the radio") ? "the radio did not answer"
                           : "the radio says " + Messenger.RefusalText(result);
                satBeaconSaid = "Not sent";
                AddDetail("Satellites: beacon not sent: " + why + ".");
                SaySat("The beacon was not sent: " + why + ".", Tone.Amber);
            }
            SatRadioChanged();
        }

        // A packet heard while the radio is on a satellite's APRS pair: one
        // that came through the satellite counts its sender among the
        // stations heard through it; one of ours coming back is the proof of
        // having got through, and is said.
        private void SatHeard(Ax25Frame frame)
        {
            SatellitePass p = satOn;
            if (p == null || satSetRx == 0 || satOnPair != SatRadio.Aprs || frame == null || frame.Source == null)
            {
                return;
            }
            SatelliteEntry sat = p.Satellite;
            bool changed = false;
            if (SatRadio.IsFrom(frame, sat))
            {
                satOwnHeardUtc = DateTime.UtcNow;
                changed = true;
            }
            string via = SatRadio.Through(frame, sat);
            if (via != null)
            {
                Ax25Address me = messenger.Me;
                string call = frame.Source.ToString().ToUpperInvariant();
                if (me != null && frame.Source.SameStation(me))
                {
                    string when = DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
                    bool beacon = satBeaconInfo != null && frame.InfoText == satBeaconInfo;
                    if (beacon)
                    {
                        satBeaconSaid = "Came back " + when;
                    }
                    string said = (beacon ? "Your beacon" : "Your packet") + " came back from " + sat.Name + ": repeated by " + via + ", " + when + ".";
                    AddDetail("Satellites: " + said);
                    SaySat(said, Tone.Green);
                    ApiSatelliteEvent("repeated", p, via);
                    changed = true;
                }
                else if (!satThrough.Contains(call))
                {
                    satThrough.Add(call);
                    changed = true;
                }
            }
            if (changed)
            {
                SatShowPanel();
                ApiSatelliteChanged();
            }
        }

        // ------------------------------------------------------------------
        // Track Live

        // A pass with less than this left is not gone to.
        private const int SatLiveLeastSeconds = 60;

        // How often Track Live looks whether the radio is on the satellite
        // that is up, and puts it there when it is not.
        private const int SatLiveCheckMs = 15000;

        // The key, or the API: Track Live on or off, kept. Turned on, the
        // passes left before are taken again, and one up now at once. Turned
        // off, a radio on a satellite stays on it until it has set.
        private void SatSetLive(bool on)
        {
            if (settings.SatLive != on)
            {
                settings.SatLive = on;
                SaveSettings();
                AddDetail("Satellites: Track Live " + (on ? "on." : "off."));
            }
            satLiveKey.Lit = on;
            satLiveKey.Invalidate();
            satLiveTryAt = 0;
            LinkSnapshot now = Fresh();
            if (on)
            {
                satLetGo.Clear();
                if (now != null && !now.Radio.KnowsRepeater)
                {
                    SaySat("Track Live needs newer firmware on the radio: " + Connection.FirmwareForRepeater + ".", Tone.Amber);
                }
                else
                {
                    SaySat("Track Live is on: the radio goes to each satellite in the list as it rises, and back to where it was after the pass." +
                           ((now == null) ? " It starts once the radio is connected." : ""), Tone.Green);
                    SatLive();
                }
            }
            else
            {
                SaySat("Track Live is off." + ((satOn != null) ? " The radio stays on " + satOn.Satellite.Name + " until it has set; Back puts it back now." : ""), Tone.Grey);
            }
            SatShowPanel();
            ApiSatelliteChanged();
        }

        private void SatLetGo(SatellitePass p)
        {
            if (p != null && !satLetGo.Any(t => SatSamePass(t, p)))
            {
                satLetGo.Add(p);
            }
        }

        // The radio can be put on this pass's satellite: it has the
        // frequencies Radio on asks for, or others, in the radio's bands.
        private bool SatLiveCan(SatellitePass p)
        {
            int pair = SatRadio.PairFor(p.Satellite, settings.SatPair);
            if (pair < 0)
            {
                return false;
            }
            long down, up;
            int tone;
            SatRadio.Nominal(p.Satellite, pair, out down, out up, out tone);
            return RadioSettings.CanTune(down) && RadioSettings.CanTune(up);
        }

        // The pass Track Live goes to now: of those listed that are up with a
        // minute left at least, not left alone and in the radio's bands, the
        // highest; null: none.
        private SatellitePass SatLiveNext(DateTime now)
        {
            SatellitePass best = null;
            foreach (SatellitePass p in satRows)
            {
                if (!p.Pass.IsUp(now) || (p.Pass.Set - now).TotalSeconds < SatLiveLeastSeconds || SatRadioIsOn(p) || satLetGo.Any(t => SatSamePass(t, p)) || !SatLiveCan(p))
                {
                    continue;
                }
                if (best == null || p.Pass.MaxElevation > best.Pass.MaxElevation)
                {
                    best = p;
                }
            }
            return best;
        }

        // Once a second, before the following: with Track Live on, the radio
        // put on a satellite that is up, when it is on none, when the one it
        // is on has set, or when it waits for a later rise (a pass clicked
        // ahead is taken at its rise all the same). Never while it transmits:
        // at the end of the transmission. A refusal is tried again 15
        // seconds later.
        private void SatLive()
        {
            DateTime now = satClock();
            satLetGo.RemoveAll(t => t.Pass.Set < now);
            if (!settings.SatLive || satHere == null || worker == null || satGoingBack || satAskedRx != 0 || Clock.Now < satLiveTryAt)
            {
                return;
            }
            if (satOn != null && now >= satOn.Pass.Rise && now < satOn.Pass.Set)
            {
                return;   // on a satellite that is up until it sets, one clicked by hand as well
            }
            LinkSnapshot link = Fresh();
            if (link == null || !link.Radio.KnowsRepeater || (link.Meter != null && link.Meter.Transmitting) || link.TalkHeld)
            {
                return;
            }
            SatellitePass p = SatLiveNext(now);
            if (p == null)
            {
                return;
            }
            satLiveTryAt = Clock.Now + SatLiveCheckMs;
            string from = (satOn != null && satOn.Satellite != p.Satellite) ? satOn.Satellite.Name : null;
            SatPutRadioOn(p);
            if (!SatRadioIsOn(p))
            {
                return;
            }
            int row = satRows.IndexOf(p);
            if (row >= 0)
            {
                satView.SelectedIndex = row;   // the panel shows the pass the radio is on
            }
            AddDetail("Satellites: Track Live: " + p.Satellite.Name + " is up; asking the radio to go to it.");
            satLiveTaking = "Track Live: " + ((from != null) ? from + " has set and " : "") + p.Satellite.Name + " is up. The radio is on it until " +
                            p.Pass.Set.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture) + ", highest " +
                            Math.Round(p.Pass.MaxElevation).ToString(CultureInfo.InvariantCulture) + "\u00B0.";
        }

        // The radio found off the satellite it was kept on (another channel,
        // the knob, DMR, or a report of the radio that did not come). With
        // Track Live on that is not taken as a wish: the radio is put back
        // at Track Live's next look, 15 seconds on. With it off, the pass is
        // left, as before.
        private void SatMovedOff(SatellitePass p, string what)
        {
            string name = p.Satellite.Name;
            bool live = settings.SatLive && p.Pass.IsUp(satClock());
            if (!live)
            {
                SatLetGo(p);
            }
            SatForget();
            satLiveTryAt = Clock.Now + SatLiveCheckMs;
            AddDetail("Satellites: " + what + (live ? "; Track Live puts it back in 15 seconds." : "; no longer followed."));
            SaySat(what + (live ? ". Track Live puts it back on " + name + " in 15 seconds." : ", so " + name + " is no longer followed."), live ? Tone.Amber : Tone.Grey);
        }

        // The panel's Radio line for a pass the radio is not on.
        private string SatLiveSays(SatellitePass p, DateTime now)
        {
            if (!settings.SatLive)
            {
                return "Not on a satellite";
            }
            if (satLetGo.Any(t => SatSamePass(t, p)))
            {
                return "Left alone by Track Live";
            }
            if (now < p.Pass.Rise && SatLiveCan(p))
            {
                return "Track Live, at the rise";
            }
            if (p.Pass.IsUp(now) && (p.Pass.Set - now).TotalSeconds >= SatLiveLeastSeconds && SatLiveCan(p))
            {
                return "Track Live, within 15 s";
            }
            return "Not on a satellite";
        }

        // ------------------------------------------------------------------
        // Being told before a pass

        private readonly List<SatellitePass> satToldPasses = new List<SatellitePass>();

        // Once a second: a satellite ticked for it in My satellites is told
        // of a minute before it rises, with a sound, a sentence under the
        // band on whichever page is open, and the taskbar's flash when the
        // window is not in front. With its second tick the radio is put on
        // it then, unless it is on another satellite or transmitting.
        private void SatTell()
        {
            DateTime now = satClock();
            satToldPasses.RemoveAll(t => t.Pass.Set < now);
            foreach (SatellitePass p in satRows)
            {
                double ahead = (p.Pass.Rise - now).TotalSeconds;
                if (!p.Satellite.Alarm || ahead <= 0 || ahead > SatRadio.TellSeconds || satToldPasses.Any(t => SatSamePass(t, p)))
                {
                    continue;
                }
                satToldPasses.Add(p);
                SatTellOf(p, (int)Math.Ceiling(ahead));
            }
        }

        private void SatTellOf(SatellitePass p, int seconds)
        {
            string name = p.Satellite.Name;
            string text = name + " rises in " + ((seconds >= 55) ? "1 minute" : Count(seconds, "second", "seconds")) + ": highest " +
                          Math.Round(p.Pass.MaxElevation).ToString(CultureInfo.InvariantCulture) + "\u00B0, " + Sky.Compass(p.Pass.RiseAzimuth) + " to " + Sky.Compass(p.Pass.SetAzimuth) + ".";
            LinkSnapshot now = Fresh();
            bool busy = now != null && ((now.Meter != null && now.Meter.Transmitting) || now.TalkHeld);
            string keyText = null;
            Action key = null;
            if (SatRadioIsOn(p))
            {
                text += " The radio is on it.";
            }
            else if (p.Satellite.Go && now != null && satOn == null && !busy)
            {
                SatPutRadioOn(p);
                if (SatRadioIsOn(p))
                {
                    text += " The radio is going to it.";
                    keyText = "Back";
                    key = () => SatBack(false);
                }
            }
            else if (now != null)
            {
                keyText = "Radio on it";
                key = () => SatPutRadioOn(p);
            }
            AddDetail("Satellites: " + text);
            SystemSounds.Asterisk.Play();
            if (Form.ActiveForm != this)
            {
                NativeMethods.Flash(this);
            }
            SayScan(text, keyText, key, SatRadio.TellSeconds * 1000);
            ApiSatelliteEvent("rises", p, null);
        }

        // ------------------------------------------------------------------
        // Other programs (docs/api.md, Satellites)

        private JsonObject ApiSatellite(SatelliteEntry e, DateTime now)
        {
            OrbitElements el = satOrbits.Find(e.Catalogue);
            Func<long, object> hz = v => (v > 0) ? (object)v : null;
            Func<int, object> tone = t => (t > 0) ? (object)(t / 10.0) : null;
            var o = new JsonObject
            {
                { "name", e.Name },
                { "catalogue", (e.Catalogue > 0) ? (object)e.Catalogue : null },
                { "show", e.Show },
                { "tell", e.Alarm },
                { "go", e.Alarm && e.Go },
                { "uses", e.Uses },
                { "mode", e.Mode },
                { "voice", e.HasVoice ? new JsonObject { { "downHz", hz(e.VoiceDown) }, { "upHz", hz(e.VoiceUp) }, { "tone", tone(e.Tone) }, { "armTone", tone(e.ArmTone) } } : null },
                { "aprs", e.HasAprs ? new JsonObject { { "downHz", hz(e.AprsDown) }, { "upHz", hz(e.AprsUp) }, { "path", SatRadio.Path(e) }, { "callsigns", e.AprsCalls } } : null },
                { "other", e.HasOther ? new JsonObject { { "downHz", hz(e.OtherDown) }, { "upHz", hz(e.OtherUp) }, { "use", e.OtherUse } } : null },
                { "note", e.Note },
                { "builtIn", e.BuiltIn },
                { "orbitDataDays", (el == null) ? null : (object)Math.Round(el.AgeDays(now), 2) },
                { "orbit", (el == null) ? "none" : el.DeepSpace ? "high orbit: not worked out" : (el.AgeDays(now) > SatelliteList.TooOldDays) ? "too old" : "ok" },
            };
            return o;
        }

        private JsonObject ApiSatPass(SatellitePass p, DateTime now)
        {
            SatPass pass = p.Pass;
            return new JsonObject
            {
                { "satellite", p.Satellite.Name },
                { "catalogue", p.Satellite.Catalogue },
                { "rise", pass.Rise },
                { "top", pass.Top },
                { "set", pass.Set },
                { "seconds", (int)Math.Round(pass.Length.TotalSeconds) },
                { "highest", Math.Round(pass.MaxElevation, 1) },
                { "riseAzimuth", Math.Round(pass.RiseAzimuth, 1) },
                { "topAzimuth", Math.Round(pass.TopAzimuth, 1) },
                { "setAzimuth", Math.Round(pass.SetAzimuth, 1) },
                { "path", Sky.Compass(pass.RiseAzimuth) + " to " + Sky.Compass(pass.SetAzimuth) },
                { "up", pass.IsUp(now) },
                { "uses", p.Satellite.Uses },
                { "radio", SatRadioIsOn(p) },
            };
        }

        private ApiResponse ApiSatellites(ApiRequest r, ApiCall call)
        {
            DateTime now = satClock();
            var list = new List<object>();
            foreach (SatelliteEntry e in satList.Items)
            {
                list.Add(ApiSatellite(e, now));
            }
            return ApiResponse.Json(new JsonObject { { "satellites", list } });
        }

        // ?satellite= a name or catalogue number; ?limit=.
        private ApiResponse ApiSatPasses(ApiRequest r, ApiCall call)
        {
            DateTime now = satClock();
            string which = (r.QueryValue("satellite") ?? "").Trim();
            int limit;
            if (!int.TryParse(r.QueryValue("limit") ?? "", NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1)
            {
                limit = 1000;
            }
            var list = new List<object>();
            foreach (SatellitePass p in satRows)
            {
                if (which.Length > 0 && !string.Equals(p.Satellite.Name, which, StringComparison.OrdinalIgnoreCase) && p.Satellite.Catalogue.ToString(CultureInfo.InvariantCulture) != which)
                {
                    continue;
                }
                if (list.Count >= limit)
                {
                    break;
                }
                list.Add(ApiSatPass(p, now));
            }
            return ApiResponse.Json(new JsonObject
            {
                { "hours", SatHours },
                { "lowest", settings.SatLowest },
                { "location", (satHere == null) ? null : new JsonObject { { "latitude", satHere.Latitude }, { "longitude", satHere.Longitude } } },
                { "problem", (satRows.Count == 0) ? SatEmptyText() : null },
                { "passes", list },
            });
        }

        // Where each satellite shown is now, and what the radio would be
        // set to for its first pair of frequencies.
        private ApiResponse ApiSatNow(ApiRequest r, ApiCall call)
        {
            DateTime now = satClock();
            var list = new List<object>();
            if (satHere != null)
            {
                foreach (SatelliteEntry e in satList.Items.Where(i => i.Show))
                {
                    OrbitElements el = satOrbits.Find(e.Catalogue);
                    SkyPoint at;
                    if (el == null || el.DeepSpace || Math.Abs(el.AgeDays(now)) > SatelliteList.TooOldDays || !Sky.Look(new Sgp4(el), satHere, now, out at))
                    {
                        continue;
                    }
                    int pair = SatRadio.PairFor(e, settings.SatPair);
                    long down = 0, up = 0, rx = 0, tx = 0;
                    int tone = 0;
                    if (pair >= 0)
                    {
                        SatRadio.Nominal(e, pair, out down, out up, out tone);
                        SatRadio.Frequencies(down, up, at.RangeRate, out rx, out tx);
                    }
                    list.Add(new JsonObject
                    {
                        { "satellite", e.Name },
                        { "catalogue", e.Catalogue },
                        { "up", at.Elevation > 0 },
                        { "azimuth", Math.Round(at.Azimuth, 1) },
                        { "elevation", Math.Round(at.Elevation, 1) },
                        { "rangeKm", Math.Round(at.RangeKm, 1) },
                        { "rangeRateKmS", Math.Round(at.RangeRate, 4) },
                        { "use", (pair >= 0) ? SatRadio.PairNames[pair].ToLowerInvariant() : null },
                        { "receiveHz", (rx > 0) ? (object)rx : null },
                        { "transmitHz", (tx > 0) ? (object)tx : null },
                    });
                }
            }
            return ApiResponse.Json(new JsonObject { { "time", now }, { "satellites", list } });
        }

        // The satellite the radio is kept on.
        private JsonObject ApiSatTrackState()
        {
            DateTime now = satClock();
            SatellitePass p = satOn;
            LinkSnapshot link = Fresh();
            if (p == null)
            {
                return new JsonObject { { "on", false }, { "use", SatRadio.PairNames[settings.SatPair].ToLowerInvariant() }, { "live", settings.SatLive } };
            }
            return new JsonObject
            {
                { "on", true },
                { "tuned", satSetRx != 0 },
                { "satellite", p.Satellite.Name },
                { "use", SatRadio.PairNames[satOnPair].ToLowerInvariant() },
                { "pass", ApiSatPass(p, now) },
                { "receiveHz", (satSetRx != 0) ? (object)satSetRx : null },
                { "transmitHz", (satSetTx != 0) ? (object)satSetTx : null },
                { "fine", link != null && link.Radio.KnowsTrack },
                { "stepHz", SatRadio.Step(link != null && link.Radio.KnowsTrack) },
                { "arming", satArm != 0 },
                { "canArm", satOnPair == SatRadio.Voice && p.Satellite.ArmTone > 0 },
                { "path", (satOnPair == SatRadio.Aprs) ? SatRadio.Path(p.Satellite) : null },
                { "heardThrough", new List<object>(satThrough) },
                { "beacon", satBeaconSaid },
                { "backTo", (satBefore == null) ? null : satBefore.IsVfo ? satBefore.FrequencyText + ", VFO" : satBefore.WhereText },
                { "live", settings.SatLive },
            };
        }

        // Track Live on (POST) or off (DELETE), as its key.
        private ApiResponse ApiSatLive(bool on)
        {
            SatSetLive(on);
            return ApiOk(ApiSatTrackState());
        }

        private static int ApiSatPair(string use)
        {
            return Array.FindIndex(SatRadio.PairNames, n => string.Equals(n, (use ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        }

        // {"satellite": a name or catalogue number, "use": "voice", "aprs" or
        // "other"}: the radio on that satellite's pass under way or next, as
        // a click on it. "use" left out: as the page's Radio on has it.
        private ApiResponse ApiSatTrack(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            object asked = b.Has("satellite") ? b["satellite"] : null;
            string which = asked as string ?? ((asked != null) ? Convert.ToString(asked, CultureInfo.InvariantCulture) : null);
            string use = b.Has("use") ? b.Text("use") : null;
            if (string.IsNullOrWhiteSpace(which))
            {
                return ApiBad("{\"satellite\": a name or catalogue number of My satellites, \"use\": \"voice\", \"aprs\" or \"other\"}.");
            }
            if (b.Has("use") && ApiSatPair(use) < 0)
            {
                return ApiBad("\"use\" is \"voice\", \"aprs\" or \"other\".");
            }
            which = which.Trim();
            SatellitePass p = satRows.FirstOrDefault(x => string.Equals(x.Satellite.Name, which, StringComparison.OrdinalIgnoreCase) || x.Satellite.Catalogue.ToString(CultureInfo.InvariantCulture) == which);
            if (p == null)
            {
                return ApiResponse.Error(404, "No pass of " + which + " in the next 48 hours: it is not ticked in My satellites, has no orbit data, or does not pass over you.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (use != null && ApiSatPair(use) != settings.SatPair)
            {
                settings.SatPair = ApiSatPair(use);   // kept, as when it is chosen on the page
                SaveSettings();
                satPairChoice.SetChoices(SatRadio.PairNames, settings.SatPair);
            }
            if (SatRadioIsOn(p) && satSetRx != 0 && satOnPair == SatRadio.PairFor(p.Satellite, settings.SatPair))
            {
                return ApiOk(ApiSatTrackState());
            }
            int row = satRows.IndexOf(p);
            if (row >= 0)
            {
                satView.SelectedIndex = row;
            }
            SatPutRadioOn(p);
            AddDetail("API: the radio put on " + p.Satellite.Name + ".");
            return ApiAsked(call, "SET:" + Connection.SetTune);
        }

        private ApiResponse ApiSatUntrack(ApiRequest r, ApiCall call)
        {
            if (satOn == null)
            {
                return ApiOk(ApiSatTrackState());
            }
            RadioStatus was = satBefore;
            SatBack(false);
            return ApiAsked(call, (was != null && !was.IsVfo) ? "SELECT" : "SET:" + Connection.SetTune);
        }

        private ApiResponse ApiSatArm(ApiRequest r, ApiCall call)
        {
            SatellitePass p = satOn;
            if (p == null || satSetRx == 0)
            {
                return ApiResponse.Error(409, "The radio is not on a satellite.");
            }
            if (satOnPair != SatRadio.Voice || p.Satellite.ArmTone <= 0)
            {
                return ApiResponse.Error(409, p.Satellite.Name + " has no arm tone on the frequencies the radio is on.");
            }
            if (satArm != 0)
            {
                return ApiResponse.Error(409, "It is being armed now.");
            }
            SatArm();
            return (satArm != 0) ? ApiOk(ApiSatTrackState(), 202) : ApiResponse.Error(409, ApiSaid());
        }

        private ApiResponse ApiSatBeacon(ApiRequest r, ApiCall call)
        {
            SatellitePass p = satOn;
            if (p == null || satSetRx == 0 || satOnPair != SatRadio.Aprs)
            {
                return ApiResponse.Error(409, "The radio is not on a satellite's APRS frequencies.");
            }
            SatSendBeacon();
            return (satBeaconInFlight != null) ? ApiOk(ApiSatTrackState(), 202) : ApiResponse.Error(409, ApiSaid());
        }

        private JsonObject ApiSatOrbitsState()
        {
            DateTime free = OrbitFetcher.FreeAt(settings.SatOrbitsAskedUtc, settings.SatOrbitsRefusedUtc);
            return new JsonObject
            {
                { "satellites", satOrbits.Count },
                { "fetchedUtc", (settings.SatOrbitsFetchedUtc == DateTime.MinValue) ? null : (object)settings.SatOrbitsFetchedUtc },
                { "fetching", satFetcher != null && satFetcher.Busy },
                { "problem", satFetchProblem },
                { "fetchByItself", settings.SatFetchByItself },
                { "mayFetch", (satFetcher == null || !satFetcher.Busy) && DateTime.UtcNow >= free },
                { "mayFetchAtUtc", free },
            };
        }

        private ApiResponse ApiSatOrbits(ApiRequest r, ApiCall call)
        {
            return ApiResponse.Json(ApiSatOrbitsState());
        }

        // CelesTrak asks for no more than one fetch in two hours.
        private ApiResponse ApiSatFetch(ApiRequest r, ApiCall call)
        {
            DateTime free = OrbitFetcher.FreeAt(settings.SatOrbitsAskedUtc, settings.SatOrbitsRefusedUtc);
            if (satFetcher.Busy)
            {
                return ApiOk(ApiSatOrbitsState(), 202);
            }
            if (DateTime.UtcNow < free)
            {
                return ApiResponse.Error(409, "CelesTrak asks for no more than one fetch in two hours (a day after a refusal). The next may be made at " +
                                              free.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) + ".");
            }
            SatFetchNow();
            AddDetail("API: orbit data asked for.");
            return ApiOk(ApiSatOrbitsState(), 202);
        }

        // Event "satellite": the radio put on a satellite, moved off it or
        // back; a pass about to rise; a packet of ours come back.
        private void ApiSatelliteChanged()
        {
            ApiEvent("satellite", () => new JsonObject { { "happened", "radio" }, { "track", ApiSatTrackState() } });
        }

        private void ApiSatelliteEvent(string happened, SatellitePass p, string via)
        {
            ApiEvent("satellite", () => new JsonObject { { "happened", happened }, { "pass", ApiSatPass(p, satClock()) }, { "via", via }, { "track", ApiSatTrackState() } });
        }

        // ------------------------------------------------------------------
        // Words for times and frequencies

        // 18:42, or "Thu 06:12" when it is not today.
        private static string SatClock(DateTime utc, DateTime nowUtc)
        {
            DateTime local = utc.ToLocalTime();
            bool today = local.Date == nowUtc.ToLocalTime().Date;
            return today ? local.ToString("HH:mm", CultureInfo.CurrentCulture) : local.ToString("ddd HH:mm", CultureInfo.CurrentCulture);
        }

        // "12 min", "1 h 49 min".
        private static string SatIn(TimeSpan t)
        {
            if (t.TotalMinutes < 1)
            {
                return "under 1 min";
            }
            int minutes = (int)Math.Round(t.TotalMinutes);
            if (minutes < 60)
            {
                return minutes + " min";
            }
            return (minutes / 60) + " h " + (minutes % 60).ToString("00", CultureInfo.InvariantCulture) + " min";
        }

        // "04:12" under an hour, then as SatIn.
        private static string SatCountdown(TimeSpan t)
        {
            if (t.TotalHours >= 1)
            {
                return SatIn(t);
            }
            int seconds = Math.Max(0, (int)Math.Ceiling(t.TotalSeconds));
            return (seconds / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        // "10:40".
        private static string SatLength(TimeSpan t)
        {
            int seconds = (int)Math.Round(t.TotalSeconds);
            return (seconds / 60) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        private static string SatMhz(long hz)
        {
            return (hz / 1e6).ToString("0.00000", CultureInfo.InvariantCulture) + " MHz";
        }

        private static string SatShift(long hz)
        {
            if (Math.Abs(hz) < 50)
            {
                return "";
            }
            return ((hz > 0) ? "+" : "-") + (Math.Abs(hz) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " kHz";
        }

        private static string SatAge(double days)
        {
            if (days < 1.0 / 24)
            {
                return "under an hour old";
            }
            if (days < 1)
            {
                int h = (int)Math.Floor(days * 24);
                return h + ((h == 1) ? " hour old" : " hours old");
            }
            int d = (int)Math.Floor(days);
            return d + ((d == 1) ? " day old" : " days old") + ((days > SatelliteList.StaleDays) ? ": times may be off" : "");
        }

        // "today 09:14", "yesterday 21:03", "12 Dec 09:14".
        private static string SatWhen(DateTime utc, DateTime nowUtc)
        {
            DateTime local = utc.ToLocalTime(), today = nowUtc.ToLocalTime().Date;
            string time = local.ToString("HH:mm", CultureInfo.CurrentCulture);
            if (local.Date == today)
            {
                return "today " + time;
            }
            if (local.Date == today.AddDays(-1))
            {
                return "yesterday " + time;
            }
            return local.ToString("d MMM", CultureInfo.CurrentCulture) + " " + time;
        }

        // ------------------------------------------------------------------
        // My satellites

        // change: a satellite to open on, changing it (a double click on a pass).
        private void OpenMySatellites(SatelliteEntry change = null)
        {
            DateTime now = satClock();
            string modeWas = (satOn != null) ? satOn.Satellite.Mode : null;
            using (var f = new SatelliteForm(satList, satOrbits, satHere, now, scale, change))
            {
                f.ReadFile += got =>
                {
                    int changed = satOrbits.Merge(got);
                    AddDetail("Orbit data read from a file: " + got.Count + " satellites, " + changed + " new or newer.");
                    if (satList.TakeNumbers(satOrbits))
                    {
                        SaveSatList();
                    }
                    return changed;
                };
                f.ShowDialog(this);
                if (f.Changed)
                {
                    SaveSatList();
                }
            }
            satFetcher.Wanted = SatWanted();
            SatWorkOut(true);
            // The mode of the satellite the radio is on, changed: the radio
            // changes with it, as with a click on the mode on its display.
            if (satOn != null && modeWas != null && satOn.Satellite.Mode != modeWas && satSetRx != 0 && !satGoingBack)
            {
                LinkSnapshot live = Fresh();
                if (live != null && live.Radio.ModeText != satOn.Satellite.Mode)
                {
                    AddDetail("Satellites: " + satOn.Satellite.Name + "'s mode changed to " + satOn.Satellite.Mode + ": asking the radio for it.");
                    AskMode(satOn.Satellite.Mode, true);
                }
            }
        }
    }
}
