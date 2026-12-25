// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The window: a dark band saying how things stand with the radio, with the
// pages' tabs in it, then a page each for the stations heard, messages, every
// packet, the radio's channels, the radio's sound recorded, the settings,
// and the details for when something does not work. Written in code, without the designer, and drawn
// with the program's own parts instead of Windows' standard ones
// (docs/development.md, 7.2 and 7.5: Theme.cs is the look). One file
// per page: MainForm.Heard.cs, .Map.cs, .Messages.cs, .Packets.cs, .Channel.cs,
// .Audio.cs, .Settings.cs.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm : Form
    {
        private const int MaxDetailLines = 3000;
        private const int HistoryPackets = HeardList.MaxPackets;
        private const double FlashSeconds = 2.5;   // how long a row stays lit after its station is heard
        private const int HoldMilliseconds = 5000; // how long a list holds still under a pointer that has stopped moving

        private readonly float scale;
        private readonly HeaderBar header;
        private readonly Panel pageHost;
        private readonly List<Panel> pages = new List<Panel>();
        private Panel currentPage;
        private readonly Timer clock;
        private readonly Timer fade;
        private readonly Timer lights;
        private readonly Panel scanNoteHost;   // under the band: why a key on the radio's panel did nothing
        private readonly FlatButton scanNoteKey;   // at its right, when the sentence offers something
        private readonly Panel scanNoteKeyHost;    // holds it at a key's height, in the middle of the strip
        private Action scanNoteAction;
        private string scanNotePendingKey;
        private Action scanNotePendingAction;
        private int scanNotePendingMs = 12000;
        private Tone scanNotePendingTone = Tone.Amber;
        private readonly Notice scanNote;
        private readonly Timer scanNoteTimer;
        private RadioStatus bandRadio;         // what the band was last told the radio is on
        private string scanNotePending;        // a sentence for the strip, not yet shown; null when none
        private long scanNotePendingSince;
        private bool scanNoteGoing;            // the strip is to go when the page may move
        private bool scanStartAsked;           // Scan was pressed and the radio has not answered yet
        private long scanStartAskedAt;
        private Point pointerAt;               // where the pointer was last seen, and when it last moved
        private long pointerMovedAt;
        private long lastPacketTick = Clock.LongAgo;
        private Control keyboardWas;                        // what had the keyboard before a key on the panel took it

        private readonly HeardList stations = new HeardList();
        private readonly PacketLog log = new PacketLog(Program.DataFolder);
        private readonly Settings settings;
        private readonly Messenger messenger;
        private readonly MessageFile messageFile = new MessageFile(Program.DataFolder);
        private readonly DmrMessages dmrMessages;
        private readonly DmrMessageFile dmrMessageFile = new DmrMessageFile(Program.DataFolder);
        private readonly StopwatchClock uiClock = new StopwatchClock();
        private readonly Dictionary<string, StationForm> stationForms = new Dictionary<string, StationForm>(StringComparer.OrdinalIgnoreCase);

        private LinkWorker worker;
        private LinkSnapshot snapshot;    // the link as it was at the last tick of the clock
        private bool wasConnected;
        private string shownPlace = "";  // this station's place when the distances on show were worked out
        private string myCall;            // the callsign a message must be addressed to, to be for this station

        // Details
        private Panel detailsPage;
        private Facts summary;
        private string summaryText = "";
        private DataList details;
        private readonly List<string> detailLines = new List<string>();
        private int detailLongest;

        public MainForm()
        {
            // The screen's scale, read without creating this window yet: a window
            // created before its size and position are set is not centred.
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                scale = (Theme.PretendScale > 0f) ? Theme.PretendScale : g.DpiX / 96f;
            }
            Theme.Start(scale);

            settings = LoadSettings();
            messenger = new Messenger(uiClock, (frame, first) => worker != null && worker.Send(frame, first), NextMessageId,
                frame =>
                {
                    if (worker != null)
                    {
                        worker.Withdraw(frame);
                    }
                });
            dmrMessages = new DmrMessages(uiClock, (job, first) => worker != null && worker.DmrSend(job, first),
                job =>
                {
                    if (worker != null)
                    {
                        worker.DmrWithdraw(job);
                    }
                })
            {
                AskReceipt = settings.DmrAskReceipt,
                ShowOthers = settings.DmrShowOtherTexts,
                NewForm = (DmrTextForm)settings.DmrTextForm,
                IdsForCall = DmrIdsFor,
            };

            Text = Program.Name + " " + Program.Version;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(S(1300), screen.Width - S(40)), Math.Min(S(760), screen.Height - S(80)));
            // Never larger than the screen: a small screen set to large text.
            MinimumSize = new Size(Math.Min(S(780), screen.Width), Math.Min(S(540), screen.Height));
            StartPosition = FormStartPosition.CenterScreen;

            header = new HeaderBar { Version = Program.Name + " " + Program.Version };
            pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page };
            AddPage(BuildHeardPage(), "APRS", Glyph.Tower);
            AddPage(BuildMapPage(), "Maps", Glyph.Map);
            AddPage(BuildMessagesPage(), "Messages", Glyph.Chat);
            AddPage(BuildChannelPage(), "Channel", Glyph.Radio);
            AddPage(BuildDmrPage(), "DMR", Glyph.Person);
            AddPage(BuildAudioPage(), "Audio", Glyph.Speaker);
            AddPage(BuildPicturesPage(), "SSTV", Glyph.Picture);
            AddPage(BuildWaterfallPage(), "Waterfall", Glyph.Bars);
            AddPage(BuildCrossbandPage(), "Crossband", Glyph.Crossband);
            AddPage(BuildSatellitesPage(), "Satellites", Glyph.Satellite);
            AddPage(BuildSettingsPage(), "Settings", Glyph.Sliders);
            // Packets (a key on the APRS page) and Details (a key on Settings)
            // open in windows of their own.
            BuildPacketsPage();
            BuildDetailsPage();
            header.TabSelected += i => ShowPage(pages[i]);
            header.ScanAsked += OnScanAsked;
            header.DecodeAsked += OnDecodeAsked;
            header.StepAsked += OnStepAsked;
            header.ListenAsked += OnListenAsked;
            header.VolumeTurned += SetVolume;
            header.InputAsked += OnInputAsked;
            header.SquelchKeyAsked += OnSquelchKeyAsked;
            header.SquelchTurned += OnSquelchTurned;
            header.SetVolume(settings.Volume);
            header.ModeAsked += OnModeAsked;
            header.PowerAsked += OnPowerAsked;
            header.SlotAsked += OnSlotAsked;
            header.ColourCodeAsked += OnColourCodeAsked;
            header.FigureAsked += OnFigureAsked;
            header.OffsetAsked += OnOffsetAsked;
            header.ToneAsked += OnToneAsked;
            header.NameAsked += OnNameAsked;
            header.KeyboardLeaving += GiveKeyboardBack;
            WireTalk();

            // What the radio answered when a key on its panel could not be
            // obeyed: a sentence under the band, on whichever page is open,
            // that goes away by itself.
            scanNote = new Notice { Dock = DockStyle.Top };
            scanNoteHost = new Panel { Dock = DockStyle.Top, BackColor = Theme.Page, Padding = new Padding(S(18), S(14), S(18), 0), Height = S(58), Visible = false };
            scanNoteHost.Controls.Add(scanNote);
            // A key at its right, for a sentence that offers something (a
            // satellite about to rise: the radio put on it).
            scanNoteKey = new FlatButton { Text = "", Height = S(28), Compact = true };
            scanNoteKeyHost = new Panel { Dock = DockStyle.Right, BackColor = Theme.Page, Width = S(8), Visible = false };
            scanNoteKeyHost.Controls.Add(scanNoteKey);
            scanNoteKeyHost.Resize += (s, e) => scanNoteKey.Location = new Point(S(8), Math.Max(0, (scanNoteKeyHost.Height - scanNoteKey.Height) / 2));
            scanNoteKey.Click += (s, e) =>
            {
                Action act = scanNoteAction;
                scanNoteAction = null;
                SayScan(null);
                act?.Invoke();
            };
            scanNoteHost.Controls.Add(scanNoteKeyHost);
            Resize += (s, e) => FitScanNote();
            scanNoteTimer = new Timer { Interval = 12000 };
            scanNoteTimer.Tick += (s, e) => SayScan(null);
            pointerMovedAt = Clock.Now;

            Controls.Add(pageHost);
            Controls.Add(scanNoteHost);
            Controls.Add(header);
            // In a short window the band is lower: the room goes to the page.
            EventHandler fitBand = (s, e) => header.Compact = ClientSize.Height < S(680);
            ClientSizeChanged += fitBand;
            fitBand(this, EventArgs.Empty);
            ShowPage(heardPage);
            ShowStatus(Connection.LookingText);

            // Once a second: the counters on Details, this station's callsign and
            // place, messages to send again; every so often, the "how long ago"
            // column.
            clock = new Timer { Interval = 1000 };
            int ticks = 0;
            clock.Tick += (s, e) =>
            {
                OnClock();
                if (++ticks % 20 == 0)
                {
                    RefreshHeard();
                    // "Last heard 5 min ago" in a station's window, too.
                    foreach (StationForm f in new List<StationForm>(stationForms.Values))
                    {
                        if (!f.IsDisposed)
                        {
                            FillStationForm(f);
                        }
                    }
                }
            };

            // While the row of a station just heard is still lit: it fades.
            fade = new Timer { Interval = 80 };
            fade.Tick += (s, e) => OnFade();

            // The radio's lights and signal meter: looked at twenty-five times
            // a second, in what the link last heard. The band draws only when
            // what they show has changed.
            lights = new Timer { Interval = 40 };
            lights.Tick += (s, e) => OnLights();

            Program.WindowProblem += e => AddDetail("Something went wrong in this program: " + e.Message + " (the details are in " +
                System.IO.Path.Combine(Program.DataFolder, "problems.log") + ").");

            Load += (s, e) => Begin();
            Shown += (s, e) => FocusPage();
            // Windows asks every program before it shuts down, and the shutdown
            // can still be called off: the messages are saved when asked, the
            // link and the clocks are stopped only when the window has closed.
            FormClosing += (s, e) =>
            {
                SaveMessages();
                if (mapSave.Enabled)
                {
                    SaveMapView();
                }
            };
            FormClosed += (s, e) => End();
            Activated += (s, e) => OnActivated();
        }

        private int S(int pixels)
        {
            return (int)Math.Round(pixels * scale);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.DarkTitleBar(this);
        }

        // ------------------------------------------------------------------
        // The pages

        private Panel NewPage()
        {
            return new Panel { BackColor = Theme.Page, Padding = new Padding(S(18), S(16), S(18), S(18)) };
        }

        private void AddPage(Panel page, string title, Glyph icon)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            pages.Add(page);
            header.AddTab(title, icon);
            pageHost.Controls.Add(page);
        }

        private void ShowPage(Panel page)
        {
            if (page == currentPage || !pages.Contains(page))
            {
                return;
            }
            currentPage = page;
            pageHost.SuspendLayout();
            foreach (Panel p in pages)
            {
                p.Visible = p == page;
            }
            pageHost.ResumeLayout();
            header.SelectedIndex = pages.IndexOf(page);
            FocusPage();
            OnTabChanged();
        }

        // The keyboard goes to the main thing on the page shown (its list),
        // so that the arrow keys and Tab start from somewhere sensible.
        private readonly Dictionary<Panel, Control> pageFocus = new Dictionary<Panel, Control>();

        private void FocusPage()
        {
            Control first;
            if (currentPage == null)
            {
                return;
            }
            if (pageFocus.TryGetValue(currentPage, out first) && first.CanSelect)
            {
                first.Select();
            }
            else
            {
                currentPage.SelectNextControl(null, true, true, true, false);
            }
        }

        // What has the keyboard now, down to the control itself.
        private Control KeyboardOn()
        {
            Control c = ActiveControl;
            ContainerControl inner;
            while ((inner = c as ContainerControl) != null && inner.ActiveControl != null)
            {
                c = inner.ActiveControl;
            }
            return c;
        }

        // A key on the radio's panel was clicked and has done its work, or is
        // leaving the band: the keyboard goes back to what had it before, so
        // that someone half way through writing a message clicks the Scan key and
        // types on. To the page's main thing when that has gone.
        private void GiveKeyboardBack()
        {
            Control was = keyboardWas;
            if (was != null && !was.IsDisposed && currentPage != null && currentPage.Contains(was) && was.CanSelect)
            {
                // A box to write in selects all its text when it is given the
                // keyboard, unless a selection has been made in it since its
                // text was last set: the next letter would then wipe half a
                // message. Making the selection it already has counts.
                var box = was as TextBoxBase;
                if (box != null)
                {
                    box.Select(box.SelectionStart, box.SelectionLength);
                }
                was.Select();
            }
            else
            {
                FocusPage();
            }
        }

        // Tab goes through these in the order given: the order on the page,
        // not the order the code happened to add them in.
        private static void TabOrder(params Control[] inOrder)
        {
            for (int i = 0; i < inOrder.Length; i++)
            {
                inOrder[i].TabIndex = i;
            }
        }

        private void SetBadge(Panel page, string badge, Tone tone)
        {
            header.SetBadge(pages.IndexOf(page), badge, tone);
        }

        // Ctrl+Tab goes to the next page, Ctrl+Shift+Tab to the one before,
        // Ctrl+1 to Ctrl+6 straight to one: the tabs without the mouse.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if ((keyData & Keys.Control) != 0 && (keyData & Keys.Alt) == 0 && pages.Count > 0)
            {
                int at = pages.IndexOf(currentPage);
                if (key == Keys.Tab)
                {
                    int step = ((keyData & Keys.Shift) != 0) ? pages.Count - 1 : 1;
                    ShowPage(pages[(at + step) % pages.Count]);
                    return true;
                }
                if (key >= Keys.D1 && key < Keys.D1 + pages.Count)
                {
                    ShowPage(pages[key - Keys.D1]);
                    return true;
                }
                // Ctrl+F: the search box of the page, where it has one.
                if (key == Keys.F && (keyData & Keys.Shift) == 0)
                {
                    InputBox search = (currentPage == heardPage) ? heardSearch
                        : (currentPage == messagesPage) ? messageSearch
                        : (currentPage == mapPage) ? mapSearch : null;
                    if (search != null)
                    {
                        search.Box.Focus();
                        search.Box.SelectAll();
                        return true;
                    }
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // A panel that fills what is left of a page.
        private static Card FillCard()
        {
            return new Card { Dock = DockStyle.Fill };
        }

        // The case's grey showing between two panels.
        private static Panel Gap(DockStyle edge, int size)
        {
            return new Panel { Dock = edge, Width = size, Height = size, BackColor = Theme.Page };
        }

        private void Begin()
        {
            AddDetail(Program.Name + " " + Program.Version + " started. Windows " + Environment.OSVersion.Version + ", .NET " + Environment.Version + ".");
            if (Program.DataFolderNote != null)
            {
                AddDetail(Program.DataFolderNote);
            }
            AddDetail("Looking for a serial port whose device name contains \"" + PortRules.NameMark + "\", in capitals or not.");
            LoadHistory();
            LoadMessages();
            messenger.Changed += OnMessageChanged;
            messenger.Arrived += OnMessageArrived;
            messenger.Detail += AddDetail;
            dmrMessages.Changed += OnMessageChanged;
            dmrMessages.Arrived += OnMessageArrived;
            dmrMessages.Detail += AddDetail;

            worker = new LinkWorker(this);
            worker.StatusChanged += ShowStatus;
            worker.Detail += AddDetail;
            worker.PacketReceived += OnPacket;
            worker.SendFinished += (frame, result) =>
            {
                messenger.OnSendFinished(frame, result);
                OnBeaconFinished(frame, result);
                SatSendFinished(frame, result);
            };
            worker.DmrPacketReceived += dmrMessages.OnPacket;
            worker.DmrSendFinished += dmrMessages.OnSendFinished;
            worker.ZonesListed += OnZonesListed;
            worker.ChannelsListed += OnChannelsListed;
            worker.TgListsListed += list => newForm?.SetTgLists(list);
            worker.ZonesOfListed += (channel, list) => newForm?.SetZonesOf(channel, list);
            worker.SelectFinished += OnSelectFinished;
            worker.ScanFinished += OnScanFinished;
            worker.SetFinished += OnSetFinished;
            worker.SweepFinished += OnSweepFinished;
            worker.SweepEnded += OnSweepEnded;
            worker.SweepReceived += OnSweepReceived;
            worker.CrossbandFinished += OnCrossbandFinished;
            worker.CrossbandEnded += OnCrossbandEnded;
            worker.Decoded += OnDecoded;
            worker.SetSound(settings.Volume, settings.SoftenFm);
            worker.SetClipVolume(settings.PlaybackVolume);
            worker.Listen(settings.Listen); // as it was left: the radio is asked when it is found
            worker.SetTalkLevel(settings.TalkLevel);
            ReadTalkFile();
            worker.RecordingMade += OnRecordingMade;
            worker.ClipEnded += OnClipEnded;
            worker.PictureReceived += OnPictureReceived;
            worker.Pictures(settings.PicturesReceive);
            TellRecorder();
            StartDmr();
            StartCodes();
            StartSatellites();
            worker.Start();
            ApiBegin();
            clock.Start();
            lights.Start();
            OnClock();
        }

        private void OnLights()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            ApiTick(s);

            // While the radio scans it says where it is four times a second:
            // the band follows at that pace, not at the clock's once a second.
            // Only once the band has been told of this connection by the clock.
            if (connected && bandRadio != null && !ReferenceEquals(s.Radio, bandRadio))
            {
                bandRadio = s.Radio;
                header.SetRadio(SatNamed(s.Radio));
                // The Channel page follows at once as well: a channel clicked
                // there is marked as the one the radio is on when the radio
                // says so, not at the next second.
                snapshot = s;
                UpdateChannelHeader();
            }
            header.SetCelsius(settings.RadioCelsius);
            header.SetMeter(connected ? s.Meter : null);
            SatLights(connected ? s : null);
            SatArmTick();
            ShowListen(s, connected);
            ShowSquelch(s, connected);
            ShowAudio(s, connected);
            ShowDmr(s, connected);
            ShowNames(s);
            ShowTalk(s, connected);
            ShowPictures(s, connected);
            ShowCross(s, connected);
            ShowDecodeKey(s, connected);
            ShowDecode(s);
            SettleFigures(s, connected);
            FollowToneScan(connected ? s.Radio : null);
            FollowWatchScan(connected ? s.Radio : null);

            // Scan pressed while a packet of ours still waits for a clear
            // channel: the radio is asked when the packet has gone, which can
            // be half a minute. After a second and a half of nothing, say so.
            if (scanStartAsked && Clock.Now - scanStartAskedAt >= 1500)
            {
                scanStartAsked = false;
                if (connected && s.Waiting > 0 && (s.Meter == null || !s.Meter.Scanning))
                {
                    SayScan("The radio still has a packet from this program to send. The scan will start when it has gone.");
                }
            }

            // Where the keyboard is, for when a click on one of the panel's
            // keys takes it (GiveKeyboardBack).
            Control has = KeyboardOn();
            if (has != null && !(has is RadioKey) && !(has is VolumeKnob))
            {
                keyboardWas = has;
            }

            Point pointer = Cursor.Position;
            if (pointer != pointerAt)
            {
                pointerAt = pointer;
                pointerMovedAt = Clock.Now;
            }
            SettleScanNote();
        }

        // ------------------------------------------------------------------
        // The keys on the radio's panel: Scan, Skip (which the link calls
        // nuisance), Input

        // True when the press went to the radio; false when all it did was
        // raise a sentence (the band then does not count it as a press that
        // a second one could undo).
        private bool OnScanAsked(string what)
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                return false;
            }
            bool moveOn = what == Connection.ScanNuisance || what == Connection.ScanContinue;
            if (!s.Radio.KnowsScan)
            {
                SayScan("Scanning from this program needs newer firmware on the radio: " + Connection.FirmwareNeeded + ".");
            }
            else if (moveOn && s.Radio.IsVfo)
            {
                SayScan("The radio is in VFO mode. Skip works on a scan of channels.");
            }
            else if (moveOn && (s.Meter == null || !s.Meter.Scanning))
            {
                SayScan("The radio is not scanning. Press Scan first: Skip is for when the scan has stopped on a channel.");
            }
            else if (moveOn && !s.Meter.ScanStopped)
            {
                SayScan("The scan is moving. Skip is for when it has stopped on a channel.");
            }
            else
            {
                if (what == Connection.ScanStart)
                {
                    // The zone scanned is the one picked on the Channel page.
                    if (!GoToPickedZoneForScan(s.Radio))
                    {
                        return false;
                    }
                    scanStartAsked = true;
                    scanStartAskedAt = Clock.Now;
                }
                worker.Scan(what);
                return true;
            }
            return false;
        }

        // The Input key: the radio's own reverse repeater, on or off again.
        // It listens on the frequency it transmits on, the repeater's input,
        // and transmits on the one it listened on. True when the press went
        // to the radio.
        private bool OnInputAsked()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                return false;
            }
            if (!s.Radio.KnowsInput)
            {
                SayScan("Listening on a repeater's input from this program needs newer firmware on the radio: " + Connection.FirmwareForInput + ".");
                return false;
            }
            if (!s.Radio.Reversed && s.Radio.ShiftHz == 0)
            {
                SayScan("The radio listens and transmits on one frequency here. Input is for a channel with an offset, a repeater.");
                return false;
            }
            worker.Input(!s.Radio.Reversed);
            return true;
        }

        private void OnInputFinished(string value, string result)
        {
            switch (result)
            {
                case "ok":
                    SayScan(null);
                    break;
                case "simplex":
                    SayScan("The radio listens and transmits on one frequency here. Input is for a channel with an offset, a repeater.");
                    break;
                case "menu open":
                    SayScan("The radio has a menu open. Press Back on the radio until it shows the channel, then try again.");
                    break;
                case "transmitting":
                    SayScan("The radio is transmitting. Try again when it has finished.");
                    break;
                case "link lost":
                    SayScan("The radio is not connected.");
                    break;
                default:
                    SayScan(RadioSaidNo(result));
                    break;
            }
        }

        // ------------------------------------------------------------------
        // The Listen key: what the radio hears, played on this PC

        private string soundTroubleSaid;   // the reason last put in a sentence, so that it is said once
        private string soundTroubleLast;   // the same, kept when the trouble is over,
        private long soundTroubleLastAt;   // with when it was said

        // True when the press switched the sound; false when all it did was
        // raise a sentence.
        private bool OnListenAsked()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                return false;
            }
            if (!s.Radio.KnowsSound)
            {
                SayScan("Listening to the radio on this PC needs newer firmware on the radio: " + Connection.FirmwareForSound + ".");
                return false;
            }
            SetListening(!settings.Listen);
            return true;
        }

        // The Listen key and the switch on the Settings page are the same
        // setting: kept, so that the program listens again the next time it
        // is started.
        private void SetListening(bool on)
        {
            settings.Listen = on;
            SaveSettings();
            soundTroubleSaid = null;
            soundTroubleLast = null; // pressed again: whatever is wrong is news again
            worker.Listen(on);
            if (listenSwitch != null && listenSwitch.Checked != on)
            {
                listenSwitch.Checked = on;
            }
            if (!on)
            {
                SayScan(null);
            }
            AddDetail(on ? "Listen is on: what the radio hears is played on this PC." : "Listen is off.");
        }

        // Twenty-five times a second: the Listen key follows what the link
        // says, and a reason the sound cannot be heard is said once.
        private void ShowListen(LinkSnapshot s, bool connected)
        {
            bool can = connected && s.Radio.KnowsSound;
            string trouble = !can || !settings.Listen ? null
                           : (s.SoundProblem != null) ? s.SoundProblem
                           : (s.ListenRefusal != null) ? "the radio would not send it (" + s.ListenRefusal + ")"
                           : null;
            header.SetListen(can, settings.Listen, connected && s.SoundFlowing, trouble);
            // Said once, and the same thing not again within a minute: a
            // sound output that works for a few seconds at a time would
            // otherwise put the sentence up over and over.
            long nowMs = uiClock.NowMs;
            if (trouble != null && trouble != soundTroubleSaid && !(trouble == soundTroubleLast && nowMs - soundTroubleLastAt < 60000))
            {
                soundTroubleSaid = trouble;
                soundTroubleLast = trouble;
                soundTroubleLastAt = nowMs;
                SayScan("The radio's sound cannot be played on this PC: " + trouble + ".");
            }
            else if (trouble == null && soundTroubleSaid != null && can && settings.Listen && s.SoundFlowing)
            {
                soundTroubleSaid = null; // it plays again: the next fault is news
            }
        }

        private void OnScanFinished(string what, string result)
        {
            if (what == Connection.ScanTone)
            {
                OnToneScanFinished(result);
                return;
            }
            bool start = what == Connection.ScanStart;
            if (start)
            {
                scanStartAsked = false;
            }
            switch (result)
            {
                case "ok":
                    SayScan(null);
                    break;
                case "menu open":
                    SayScan("The radio has a menu open. Press Back on the radio until it shows the channel, then try again.");
                    break;
                case "transmitting":
                    SayScan("The radio is transmitting. Try again when it has finished.");
                    break;
                case "sending":
                    SayScan("The radio is sending a packet. Try again in a moment.");
                    break;
                case "VFO mode":
                    SayScan(start
                        ? "The radio is in VFO mode, and this program scans channels. Put the radio on a channel (the Channel page does it), then press Scan again."
                        : "The radio is in VFO mode. Skip works on a scan of channels.");
                    break;
                case "too few channels":
                    SayScan("The zone the radio is on has fewer than two channels to scan. Channels set to skip in the CPS do not count. " +
                            "Pick a channel in another zone on the Channel page, then press Scan again.");
                    break;
                case "not scanning":
                    SayScan("The radio is not scanning any more.");
                    break;
                case "not stopped":
                    SayScan("The scan had already moved on.");
                    break;
                case "no direction":
                    SayScan("This scan of the VFO's has no way to go: the dual watch and the sweep run as they are.");
                    break;
                case "link lost":
                    SayScan("The radio is not connected.");
                    break;
                case "no answer from the radio":
                    SayScan("The radio did not answer. Check the cable, then try again.");
                    break;
                default:
                    SayScan(RadioSaidNo(result));
                    break;
            }
        }

        // The sentence under the band; null takes it away. It goes by itself
        // after twelve seconds.
        //
        // The strip pushes the page down when it comes and lets it up when it
        // goes, and a row that moves in the moment of a click is the wrong row
        // clicked (on the Channel page: the wrong channel). So the strip comes
        // and goes only when the page may move (PageMayMove): at once when
        // the pointer is elsewhere, as it is after a click on a key, and
        // otherwise when the pointer has rested. A sentence does not wait for
        // that longer than two and a half seconds.
        //
        // keyText and keyAction: a key at the sentence's right and what it
        // does; the sentence goes when it is pressed. forMs: how long the
        // sentence stays. tone: amber for why something was not done, green
        // for something asked from another window that was.
        private void SayScan(string text, string keyText = null, Action keyAction = null, int forMs = 12000, Tone tone = Tone.Amber)
        {
            ApiHears(text);
            if (string.IsNullOrEmpty(text))
            {
                scanNotePending = null;
                scanNoteTimer.Stop();
                scanNoteGoing = scanNoteHost.Visible;
            }
            else
            {
                // The sentence showing may have little of its time left: its
                // timer must not take these words away with it while they
                // wait. It starts again when they are shown.
                scanNoteTimer.Stop();
                scanNotePending = text;
                scanNotePendingKey = (keyAction != null) ? keyText : null;
                scanNotePendingAction = keyAction;
                scanNotePendingMs = Math.Max(1000, forMs);
                scanNotePendingTone = tone;
                scanNotePendingSince = Clock.Now;
                scanNoteGoing = false;
            }
            SettleScanNote();
        }

        // Called with every look at the radio's lights, 25 times a second.
        private void SettleScanNote()
        {
            if (scanNotePending != null)
            {
                // New words in a strip that is already there move nothing,
                // when they take as many lines as the old ones.
                bool still = scanNoteHost.Visible && scanNote.HeightFor(scanNotePending) == scanNote.Height;
                if (still || PageMayMove(800) || Clock.Now - scanNotePendingSince >= 2500)
                {
                    scanNoteAction = scanNotePendingAction;
                    if (scanNotePendingKey != null)
                    {
                        scanNoteKey.Text = scanNotePendingKey;
                        scanNoteKey.FitWidth();
                        scanNoteKeyHost.Width = scanNoteKey.Width + S(8);
                    }
                    scanNoteKeyHost.Visible = scanNotePendingKey != null;
                    scanNote.Say(scanNotePending, scanNotePendingTone);
                    scanNotePending = null;
                    scanNoteTimer.Stop();
                    scanNoteTimer.Interval = scanNotePendingMs;
                    scanNoteTimer.Start();
                    if (!scanNoteHost.Visible)
                    {
                        scanNoteHost.Visible = true;
                    }
                    FitScanNote();
                }
            }
            else if (scanNoteGoing && PageMayMove(3000))
            {
                scanNoteGoing = false;
                scanNoteHost.Visible = false;
            }
        }

        // Whether what is on the page may be moved up or down now without
        // moving it under a click: no mouse button is down, and the pointer
        // is not over the page, or has lain still there for restMs.
        private bool PageMayMove(int restMs)
        {
            if (MouseButtons != MouseButtons.None)
            {
                return false;
            }
            if (!pageHost.IsHandleCreated || ActiveForm != this)
            {
                return true;
            }
            if (!pageHost.ClientRectangle.Contains(pageHost.PointToClient(Cursor.Position)))
            {
                return true;
            }
            return Clock.Now - pointerMovedAt >= restMs;
        }

        // The sentence's strip is as high as its words need at the window's
        // width. Worked out here, when the window has finished laying itself
        // out, and not from inside that: the sentence is measured at the
        // width it has, and a strip that is hidden has none worth measuring.
        private void FitScanNote()
        {
            if (scanNoteHost == null || !scanNoteHost.Visible)
            {
                return;
            }
            scanNote.Fit();
            int height = scanNote.Height + scanNoteHost.Padding.Vertical;
            if (scanNoteHost.Height != height)
            {
                scanNoteHost.Height = height;
            }
        }

        private void End()
        {
            ApiEnd();
            clock.Stop();
            fade.Stop();
            lights.Stop();
            scanNoteTimer.Stop();
            if (talkTest != null)
            {
                talkTest.Stop();    // its thread lets the microphone go
                talkTest = null;
            }
            EndDmr();
            EndSatellites();
            if (worker != null)
            {
                worker.Dispose();
                worker = null;
            }
        }

        private void OnClock()
        {
            if (worker == null)
            {
                return;
            }

            snapshot = worker.Snapshot();
            LinkSnapshot s = snapshot;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;

            // This station, as the radio says. Kept while the radio is away, so
            // that a message written meanwhile waits for it.
            if (connected)
            {
                messenger.Me = s.Radio.Address;
                messenger.Path = SatPathNow() ?? s.Radio.Path;   // through a satellite while the radio is on its digipeater
                string call = s.Radio.HasCall ? s.Radio.CallWithSsid.ToUpperInvariant() : null;
                if (call != myCall)
                {
                    // Packets read from the history file, or heard before this,
                    // were described without it: "Message for you" needs it.
                    myCall = call;
                    stations.Redescribe(myCall);
                    RefreshHeard();
                }
            }
            if (connected != wasConnected)
            {
                wasConnected = connected;
                OnConnectedChanged(connected);
            }

            // This station's place has become known, moved or been lost: the
            // distances and directions on show were worked out without it.
            double lat, lon;
            MyLocation(out lat, out lon);
            string place = double.IsNaN(lat) ? "" : lat.ToString("0.0000", CultureInfo.InvariantCulture) + "," + lon.ToString("0.0000", CultureInfo.InvariantCulture);
            if (place != shownPlace)
            {
                shownPlace = place;
                RefreshHeard();
                RefreshPackets();
            }

            bandRadio = connected ? s.Radio : null;
            header.SetModel((connected && s.Identity != null) ? s.Identity.ModelName : null);
            header.SetRadio(SatNamed(bandRadio));
            OnLights();
            messenger.Tick();
            DmrMessagesTick(s, connected);
            CatchUpLists();
            UpdateActivity();
            UpdateSummary();
            UpdateHeardCount();
            BeaconTick();
            UpdateBeaconLine();
            UpdateMapCount();
            UpdateTuneBack();
            AgeMap();
            UpdateChannelHeader();
            UpdateMessagesHeader();
            UpdateSettingsPlace();
            UpdateSettingsStation();
            UpdateSettingsPower();
            UpdateSettingsTransmit();
            SatTick();
        }

        private void OnTabChanged()
        {
            WaterShown(currentPage == waterPage);
            if (currentPage == crossPage)
            {
                EnsureChannels();   // for its two lists of channels
            }
            if (currentPage == satPage)
            {
                SatTick();
            }
            if (currentPage == messagesPage)
            {
                MarkConversationRead();
            }
            else if (currentPage == channelPage)
            {
                EnsureChannels();
            }
            else if (currentPage == heardPage && heardStale && !Holding(heard))
            {
                RefreshHeardNow();
            }
            else if (currentPage == mapPage)
            {
                if (mapStale)
                {
                    RefreshMapNow();
                }
                if (!mapPlaced)
                {
                    PlaceMapFirst();
                }
            }
            else if (currentPage == audioPage)
            {
                if (recordingsStale && !Holding(recordingsView))
                {
                    RefreshRecordingsNow();
                }
            }
            else if (currentPage == dmrPage)
            {
                if (dmrStale && !Holding(dmrView))
                {
                    RefreshDmrNow();
                }
            }
        }

        private void OnActivated()
        {
            if (currentPage == messagesPage)
            {
                MarkConversationRead();
            }
        }

        // Where this station is, for distances: the place typed on the Settings
        // page, else the radio's location. NaN when neither is known. A place
        // typed by hand is a choice, and wins over what the radio says.
        private void MyLocation(out double lat, out double lon)
        {
            LinkSnapshot s = snapshot;
            if (settings.HasMyLocation)
            {
                lat = settings.MyLatitude;
                lon = settings.MyLongitude;
            }
            else if (s != null && s.Radio != null && s.Radio.HasLocation)
            {
                lat = s.Radio.Latitude;
                lon = s.Radio.Longitude;
            }
            else
            {
                lat = lon = double.NaN;
            }
        }

        // ------------------------------------------------------------------
        // The band at the top

        private void ShowStatus(string text)
        {
            BandState how;
            if (text.StartsWith("Connected:", StringComparison.Ordinal))
            {
                how = BandState.Connected;
            }
            else if (text == Connection.LookingText || text == Connection.WritingNamesText)
            {
                how = BandState.Looking;
            }
            else
            {
                how = BandState.Attention;
            }
            header.SetStatus(text, how, text == Connection.OnDmrText);
            AddDetail("Status: " + text);

            // The radio's callsign and channel are set out in the band from
            // what the link last heard from it: fetched now, not at the next
            // tick of the clock, so that the band changes once.
            OnClock();
        }

        // How many packets came in each of the last thirty minutes, for the
        // strip of bars in the band.
        private void UpdateActivity()
        {
            DateTime now = DateTime.UtcNow;
            var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Utc);
            DateTime end = minute.AddMinutes(1);
            var counts = new int[HeaderBar.Minutes];
            IList<PacketRecord> all = stations.Packets;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                double ago = (end - all[i].WhenUtc).TotalMinutes;
                int bar = HeaderBar.Minutes - 1 - (int)Math.Max(0, Math.Floor(ago));
                if (bar < 0)
                {
                    break; // the list is in the order they came: the rest are older
                }
                counts[bar]++;
            }
            header.SetActivity(counts, minute.ToLocalTime());
        }

        // 1 for a station heard this instant, falling to 0 over FlashSeconds.
        private static float FlashOf(DateTime heardUtc)
        {
            double age = (DateTime.UtcNow - heardUtc).TotalSeconds;
            return (age < 0 || age >= FlashSeconds) ? 0f : (float)(1.0 - age / FlashSeconds);
        }

        // Only the rows still lit are drawn again, not the whole list: on a
        // busy channel this runs most of the time.
        private void OnFade()
        {
            // By the PC's running time, not its clock: a clock put right in
            // the meantime must not leave this going, or stop it early.
            bool done = Clock.Now - lastPacketTick > (int)(FlashSeconds * 1000) + 300;
            if (done)
            {
                fade.Stop();
            }
            bool heardShown = currentPage == heardPage, packetsShown = PacketsShowing;
            if (done)
            {
                // Once, all of it: nothing stays lit.
                if (heardShown)
                {
                    heard.Invalidate();
                }
                if (packetsShown)
                {
                    packetList.Invalidate();
                }
                return;
            }
            DateTime now = DateTime.UtcNow;
            if (heardShown)
            {
                for (int row = 0; row < heardRows.Count; row++)
                {
                    if (StillLit(heardRows[row].LastHeardUtc, now))
                    {
                        heard.InvalidateRow(row);
                    }
                }
            }
            if (packetsShown)
            {
                // The newest are first; the lit ones are among them.
                for (int row = 0; row < packetRows.Count && row < 200; row++)
                {
                    if (StillLit(packetRows[row].WhenUtc, now))
                    {
                        packetList.InvalidateRow(row);
                    }
                }
            }
        }

        private static bool StillLit(DateTime heardUtc, DateTime now)
        {
            double age = (now - heardUtc).TotalSeconds;
            return age > -1 && age < FlashSeconds + 0.5;
        }

        // ------------------------------------------------------------------
        // Packets in

        private void OnPacket(Ax25Frame frame, byte[] bytes, DateTime whenUtc, HeardOn on)
        {
            AddDetail(PacketLog.Printable(frame.ToString()), whenUtc.ToLocalTime());
            HeardStation heardNow = stations.Add(frame, whenUtc, myCall, on);
            try
            {
                log.Append(whenUtc, bytes, frame, on);
            }
            catch (Exception e)
            {
                AddDetail("Could not save it to " + log.FilePath + ": " + e.Message);
            }
            messenger.OnPacket(frame);
            OnBeaconHeard(frame);
            SatHeard(frame);
            lastPacketTick = Clock.Now;
            header.Pulse();
            fade.Start();
            UpdateActivity();
            RefreshHeard();
            MapHeard(heardNow);
            OnPacketAdded();
            RefreshStationForm(frame.Source.ToString());
        }

        private void LoadHistory()
        {
            try
            {
                var old = log.Load(HistoryPackets);
                foreach (LoggedPacket p in old)
                {
                    stations.Add(p.Frame, p.WhenUtc, null, p.On);
                }
                AddDetail("History: " + old.Count + " packets from " + log.FilePath + ".");
            }
            catch (Exception e)
            {
                AddDetail("History could not be read from " + log.FilePath + ": " + e.Message);
            }
            RefreshHeard();
            UpdateActivity();
        }

        // ------------------------------------------------------------------
        // Settings and saved messages

        private Settings LoadSettings()
        {
            try
            {
                return Settings.Load(Program.DataFolder);
            }
            catch (Exception e)
            {
                Program.Problem(e);
                return new Settings();
            }
        }

        private void SaveSettings()
        {
            try
            {
                settings.Save(Program.DataFolder);
            }
            catch (Exception e)
            {
                AddDetail("The settings could not be saved: " + e.Message);
            }
        }

        private string NextMessageId()
        {
            string id = MessageIds.ForNumber(settings.NextMessageNumber);
            settings.NextMessageNumber = (settings.NextMessageNumber + 1) % MessageIds.Count;
            SaveSettings();
            return id;
        }

        private void LoadMessages()
        {
            try
            {
                messenger.Load(messageFile.Load());
            }
            catch (Exception e)
            {
                AddDetail("Messages could not be read from " + messageFile.FilePath + ": " + e.Message);
            }
            try
            {
                dmrMessages.Load(dmrMessageFile.Load());
            }
            catch (Exception e)
            {
                AddDetail("DMR messages could not be read from " + dmrMessageFile.FilePath + ": " + e.Message);
            }
            RefreshConversations();
        }

        private void SaveMessages()
        {
            try
            {
                messageFile.Save(messenger.All);
            }
            catch (Exception e)
            {
                AddDetail("Messages could not be saved to " + messageFile.FilePath + ": " + e.Message);
            }
            try
            {
                dmrMessageFile.Save(dmrMessages.All);
            }
            catch (Exception e)
            {
                AddDetail("DMR messages could not be saved to " + dmrMessageFile.FilePath + ": " + e.Message);
            }
        }

        // ------------------------------------------------------------------
        // Saving a CSV file

        // Asks where, writes, and offers to open it. name: "APRS heard"; holds:
        // what the file holds, in words, "the 12 stations shown in the list".
        private void SaveCsv(string name, string holds, Func<string> make, IWin32Window over = null)
        {
            // A callsign is part of some names, and comes from the air: no
            // character Windows refuses in a file's name.
            foreach (char c in System.IO.Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            using (var dialog = new SaveFileDialog
            {
                Title = "Save as a CSV file, for a spreadsheet",
                Filter = "CSV file (*.csv)|*.csv",
                FileName = name + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".csv",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                OverwritePrompt = true,
            })
            {
                if (dialog.ShowDialog(over ?? this) != DialogResult.OK)
                {
                    return;
                }
                try
                {
                    Csv.Write(dialog.FileName, make());
                }
                catch (Exception e)
                {
                    MessageBox.Show(over ?? this, "It could not be saved: " + e.Message, "Not saved", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                AddDetail("Saved " + dialog.FileName + ".");
                if (MessageBox.Show(over ?? this, "Saved as " + dialog.FileName + ".\r\nIt holds " + holds + ".\r\n\r\nOpen it now?", "Saved",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
                    }
                    catch (Exception e)
                    {
                        MessageBox.Show(over ?? this, "It could not be opened: " + e.Message + "\r\nNo program on this PC opens CSV files.", "Not opened",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // A station's history

        private void ShowStation(string call)
        {
            if (string.IsNullOrEmpty(call))
            {
                return;
            }
            StationForm f;
            if (!stationForms.TryGetValue(call, out f) || f.IsDisposed)
            {
                f = new StationForm(call, scale);
                f.SendMessage += to =>
                {
                    // It would stay in front of this window, over the box to write in.
                    f.Close();
                    StartMessageTo(to);
                };
                f.SaveCsv += () => SaveStationCsv(call);
                f.FormClosed += (s, e) => stationForms.Remove(call);
                stationForms[call] = f;
                FillStationForm(f);
                // Over this window, a little lower for each one open, on the screen.
                Rectangle area = Screen.FromControl(this).WorkingArea;
                int step = S(30) * (stationForms.Count - 1) % S(240);
                int x = Left + (Width - f.Width) / 2 + step;
                int y = Top + (Height - f.Height) / 2 + step;
                f.Location = new Point(Math.Max(area.Left, Math.Min(x, area.Right - f.Width)), Math.Max(area.Top, Math.Min(y, area.Bottom - f.Height)));
                f.Show(this);
            }
            else
            {
                FillStationForm(f);
                if (f.WindowState == FormWindowState.Minimized)
                {
                    f.WindowState = FormWindowState.Normal;
                }
                f.Activate();
            }
        }

        private void RefreshStationForm(string call)
        {
            StationForm f;
            if (stationForms.TryGetValue(call, out f) && !f.IsDisposed)
            {
                FillStationForm(f);
            }
        }

        private void FillStationForm(StationForm f)
        {
            double lat, lon;
            MyLocation(out lat, out lon);
            f.Fill(stations.Find(f.Call), stations.PacketsFrom(f.Call), lat, lon, settings.Metric, settings.WeatherCelsius);
        }

        private void SaveStationCsv(string call)
        {
            double lat, lon;
            MyLocation(out lat, out lon);
            List<PacketRecord> list = stations.PacketsFrom(call);
            list.Reverse(); // oldest first, as a log is read
            SaveCsv("APRS " + call, Count(list.Count, "packet", "packets") + " from " + call, () => Csv.Packets(list, lat, lon, settings.Metric, settings.WeatherCelsius));
        }

        // ------------------------------------------------------------------
        // Packets and Details, each in a window of its own: Packets opened by
        // its key on the APRS page, Details by its key on Settings. Made the
        // first time, and only hidden when closed, so that opened again it is
        // as it was left.

        private Form packetsWindow, detailsWindow;

        private void OpenPackets()
        {
            if (packetsWindow == null)
            {
                packetsWindow = PageWindow(packetsPage, "Packets", packetList, packetSearch, new Size(S(1140), S(660)));
                // Brought up to date when it shows again, or comes back from the taskbar.
                EventHandler shown = (s, e) =>
                {
                    if (PacketsShowing)
                    {
                        RefreshPackets();
                    }
                };
                packetsWindow.VisibleChanged += shown;
                packetsWindow.Resize += shown;
            }
            ShowPageWindow(packetsWindow);
            RefreshPacketsNow();
        }

        private void OpenDetails()
        {
            if (detailsWindow == null)
            {
                detailsWindow = PageWindow(detailsPage, "Details", details, null, new Size(S(980), S(620)));
            }
            ShowPageWindow(detailsWindow);
        }

        // While the Packets window is open, and not down on the taskbar.
        private bool PacketsShowing
        {
            get { return packetsWindow != null && packetsWindow.Visible && packetsWindow.WindowState != FormWindowState.Minimized; }
        }

        private Form PageWindow(Panel page, string title, Control first, InputBox search, Size size)
        {
            var window = new Form
            {
                Text = title + " - " + Program.Name,
                Font = Theme.Body,
                BackColor = Theme.Page,
                ForeColor = Theme.Text,
                Icon = Icon,
                StartPosition = FormStartPosition.Manual,
                KeyPreview = search != null,
            };
            Rectangle area = Screen.FromControl(this).WorkingArea;
            window.ClientSize = new Size(Math.Min(size.Width, area.Width - S(60)), Math.Min(size.Height, area.Height - S(100)));
            window.MinimumSize = new Size(Math.Min(S(620), area.Width), Math.Min(S(380), area.Height));
            // Over this window, in its middle, on the screen.
            int x = Left + (Width - window.Width) / 2, y = Top + (Height - window.Height) / 2;
            window.Location = new Point(Math.Max(area.Left, Math.Min(x, area.Right - window.Width)), Math.Max(area.Top, Math.Min(y, area.Bottom - window.Height)));
            page.Dock = DockStyle.Fill;
            page.Visible = true;
            window.Controls.Add(page);
            window.HandleCreated += (s, e) => NativeMethods.DarkTitleBar(window);
            window.Shown += (s, e) => first.Select();
            window.FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    window.Hide();
                }
            };
            // Ctrl+F: the search box, as on the pages.
            if (search != null)
            {
                window.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.F && e.Modifiers == Keys.Control)
                    {
                        search.Box.Focus();
                        search.Box.SelectAll();
                        e.Handled = e.SuppressKeyPress = true;
                    }
                };
            }
            return window;
        }

        private void ShowPageWindow(Form window)
        {
            if (!window.Visible)
            {
                window.Show(this);
            }
            if (window.WindowState == FormWindowState.Minimized)
            {
                window.WindowState = FormWindowState.Normal;
            }
            window.Activate();
        }

        // ------------------------------------------------------------------
        // Details

        private Panel BuildDetailsPage()
        {
            detailsPage = NewPage();
            detailsPage.Padding = new Padding(S(10));

            // The figures, with the button that copies everything.
            var top = new Card { Dock = DockStyle.Top, Height = S(84), Padding = new Padding(0) };
            summary = new Facts();
            var copy = new FlatButton { Text = "Copy everything", Icon = Glyph.Copy, Height = StripKey, Compact = true };
            copy.FitWidth();
            copy.Click += (s, e) => CopyDetails();
            EventHandler place = (s, e) =>
            {
                copy.Location = new Point(top.Width - copy.Width - S(16), S(16));
                summary.SetBounds(S(8), S(8), Math.Max(S(120), top.Width - copy.Width - S(16) - S(8) - S(20)), summary.Height);
                int need = Math.Max(S(74), summary.Height + S(16));
                if (top.Height != need)
                {
                    top.Height = need;
                }
            };
            top.Resize += place;
            summary.HeightNeeded += place;
            top.Controls.Add(summary);
            top.Controls.Add(copy);

            // Everything that happened, a line each, the newest at the bottom.
            Card card = FillCard();
            details = new DataList
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                Lines = false,
                Font = Theme.Mono,
                RowHeight = S(25),
                AccessibleName = "What happened",
            };
            details.Add("Time", Theme.Measure("00:00:00", Theme.Mono).Width + S(36)).Keep = true;
            details.Add("What happened", S(200), fill: true);
            details.CellAt = (row, column) =>
            {
                string line = (row < detailLines.Count) ? detailLines[row] : "";
                if (column == 0)
                {
                    return new Cell { Text = (line.Length >= 8) ? line.Substring(0, 8) : line, Soft = true };
                }
                return new Cell { Text = (line.Length > 10) ? line.Substring(10) : "" };
            };
            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Copy this line", () => CopyDetailLine(details.SelectedIndex));
            menu.Opening += (s, e) => e.Cancel = details.SelectedIndex < 0;
            details.ContextMenuStrip = menu;
            details.RowCopy += CopyDetailLine;
            card.Controls.Add(details);

            detailsPage.Controls.Add(card);
            detailsPage.Controls.Add(Gap(DockStyle.Top, S(10)));
            detailsPage.Controls.Add(top);
            TabOrder(top, card);
            return detailsPage;
        }

        private void UpdateSummary()
        {
            LinkSnapshot s = snapshot;
            if (s == null)
            {
                return; // the link has not made its first pass yet
            }

            // Twice: as words, for "Copy everything", and as figures, for the page.
            var sb = new StringBuilder();
            var facts = new List<KeyValuePair<string, string>>();
            if (s.State == LinkPhase.Connected)
            {
                sb.Append("Port: ").Append(s.PortName);
                facts.Add(new KeyValuePair<string, string>("Port", s.PortName));
                if (s.Identity != null)
                {
                    sb.Append("     Model: ").Append(s.Identity.ModelName);
                    facts.Add(new KeyValuePair<string, string>("Model", s.Identity.ModelName));
                    sb.Append("     Radio firmware: ").Append(s.Identity.Commit).Append(", built ").Append(s.Identity.BuildDateText);
                    facts.Add(new KeyValuePair<string, string>("Radio firmware", s.Identity.Commit + ", built " + s.Identity.BuildDateText));
                }
                sb.AppendLine();
                if (s.Radio != null)
                {
                    string call = s.Radio.HasCall ? s.Radio.CallWithSsid : "(no callsign)";
                    string path = (s.Radio.Path.Length > 0) ? s.Radio.Path : "(none)";
                    sb.Append("Radio: ").Append(call).Append(" on ").Append(s.Radio.WhereText).Append(' ').Append(s.Radio.ModeText)
                      .Append(", path ").Append(path).AppendLine();
                    sb.Append("The radio counts: ").Append(s.Radio.Heard).Append(" heard, ")
                      .Append(s.Radio.Good).Append(" decoded, ").Append(s.Radio.Lost).Append(" lost on the way to this PC").AppendLine();
                    facts.Add(new KeyValuePair<string, string>("Radio", call + " on " + s.Radio.WhereText + " " + s.Radio.ModeText));
                    facts.Add(new KeyValuePair<string, string>("Path", path));
                    facts.Add(new KeyValuePair<string, string>("The radio heard", Number(s.Radio.Heard)));
                    facts.Add(new KeyValuePair<string, string>("It decoded", Number(s.Radio.Good)));
                    facts.Add(new KeyValuePair<string, string>("Lost on the way to this PC", Number(s.Radio.Lost)));
                }
            }
            else
            {
                sb.AppendLine("Not connected to the radio.");
                facts.Add(new KeyValuePair<string, string>("Radio", "Not connected"));
            }
            sb.Append("This program: ").Append(s.PacketsReceived).Append(" packets received, ").Append(s.FramesSent).Append(" sent.");
            facts.Add(new KeyValuePair<string, string>("This program received", Number(s.PacketsReceived)));
            facts.Add(new KeyValuePair<string, string>("It sent", Number(s.FramesSent)));
            summaryText = sb.ToString();
            summary.Set(facts);
        }

        private static string Number(long n)
        {
            return n.ToString("N0", CultureInfo.CurrentCulture);
        }

        private void AddDetail(string text)
        {
            AddDetail(text, DateTime.Now);
        }

        private void AddDetail(string text, DateTime whenLocal)
        {
            // One line each, whatever it says.
            text = (text ?? "").Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
            string line = whenLocal.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text;
            detailLines.Add(line);
            ApiDetail(text, whenLocal);
            if (detailLines.Count > MaxDetailLines + 500)
            {
                int gone = detailLines.Count - MaxDetailLines;
                detailLines.RemoveRange(0, gone);
                if (details != null)
                {
                    details.RemovedFromStart(gone); // the line just added is counted in below
                }
            }
            if (details == null)
            {
                return;
            }

            // The column is as wide as the longest line, so that the bar under
            // the list reaches the end of it. The letters are all one width.
            if (text.Length > detailLongest)
            {
                detailLongest = text.Length;
                int letter = Math.Max(1, Theme.Measure("0000000000", Theme.Mono).Width / 10);
                details.Columns[1].Width = Math.Min(S(12000), detailLongest * letter + S(40));
            }
            bool follow = details.AtEnd;
            details.RowCount = detailLines.Count;
            if (follow)
            {
                details.ScrollToEnd();
            }
        }

        private void CopyDetailLine(int row)
        {
            if (row >= 0 && row < detailLines.Count)
            {
                CopyText(detailLines[row]);
            }
        }

        private void CopyDetails()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Program.Name + " " + Program.Version + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine("Status: " + header.StatusText);
            sb.AppendLine(summaryText);
            sb.AppendLine();
            foreach (string line in detailLines)
            {
                sb.AppendLine(line);
            }
            try
            {
                Clipboard.SetText(sb.ToString());
                MessageBox.Show(detailsWindow ?? (IWin32Window)this, "Everything in this window is now copied. It can be pasted into an e-mail.", "Copied",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                MessageBox.Show(detailsWindow ?? (IWin32Window)this, "It could not be copied: " + e.Message, "Not copied", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // "1 packet", "12 packets"
        private static string Count(int n, string one, string many)
        {
            return n.ToString("N0", CultureInfo.CurrentCulture) + " " + ((n == 1) ? one : many);
        }

        // A list that new rows push down holds still while the pointer is on it,
        // so that the row under the pointer does not change between the two
        // clicks of a double-click, or before a right-click. It catches up when
        // the pointer leaves, or has not moved for a few seconds.
        private bool Holding(DataList list)
        {
            if (Form.ActiveForm != this || !list.Visible)
            {
                return false;
            }
            if (list.ContextMenuStrip != null && list.ContextMenuStrip.Visible)
            {
                return true;
            }
            // Under the pointer, and the pointer in use: one left resting on
            // the list must not stop it for good, as if nothing were heard.
            return list.ClientRectangle.Contains(list.PointToClient(Cursor.Position))
                && Clock.Now - list.PointerActiveAt < HoldMilliseconds;
        }

        private void CatchUpLists()
        {
            if (heardStale && !Holding(heard))
            {
                RefreshHeardNow();
            }
            if (packetsStale && !Holding(packetList))
            {
                RefreshPacketsNow();
            }
            if (recordingsStale && !Holding(recordingsView))
            {
                RefreshRecordingsNow();
            }
        }

        private static bool Has(string text, string find)
        {
            return text != null && text.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
