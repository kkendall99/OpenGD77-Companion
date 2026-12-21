// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Talking on the radio from this PC: the PTT key at the far right of the
// radio's panel in the band, held to talk, and the Settings card that says
// where the sound comes from. With the radio's PTT latch on (the Transmitting
// group, MainForm.Transmit.cs) the key is pressed once to talk and once more
// to stop, as the radio's own PTT then is: letting go of it, or the window
// going behind another, ends nothing, and the transmission lasts until the
// next press, the end of the sound file, a key on the radio, or the radio's
// time-out timer. The microphone is chosen by name ("The one
// Windows uses" unless another is picked), and a sound file, MP3 or WAV,
// takes its place when one is chosen: PTT then plays the file from its start
// and the radio stops at its end, or when PTT is let go. The level is the
// loudest the sound may be on the air.
//
// The Test line listens to the microphone chosen without asking the radio for
// anything (MicTest.cs), and shows how loud it is: a bar, a line at the
// loudest of the last two seconds, a mark from where it is loud enough to be
// brought up to the level, and a word for it. It ends when its key is pressed
// again, when PTT is pressed, when the page is left, and by itself after
// three minutes, so that the microphone is not held for ever.
//
// The file is read when it is chosen (and when the program starts), on a
// thread of its own, and kept ready: PTT starts it at once. The sound itself
// goes to the radio from the link's thread (LinkWorker.TalkPress).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private ChoiceButton talkMicChoice;
        private List<string> talkMicNames = new List<string>();   // the choices' names, in order: WindowsDefault first
        private TextLabel talkFileText;
        private FlatButton talkFileClear;
        private bool talkFileClearShown = true;   // (Visible reads false while the page is hidden)
        private Slider talkLevelSlider;
        private TextLabel talkLevelText;

        // The microphone's test.
        private const int TalkTestTicksMost = 25 * 180;     // three minutes of the window's 25 a second
        private const float TalkTestFall = 0.8f;            // the bar falls this many dB a tick: 20 dB a second
        private const float TalkTestNothing = 0.0001f;      // quieter than this for two seconds (-80 dB) is no sound at all
        private const float TalkTestCut = 0.95f;            // this loud is the microphone cut off at its loudest
        private FlatButton talkTestKey;
        private LevelMeter talkTestMeter;
        private TextLabel talkTestText;
        private int talkTestRoom;                           // how wide the words beside the bar may be
        private MicTest talkTest;                           // listening now; null when not
        private string talkTestOf;                          // the microphone it listens to, as shown
        private int talkTestTicks;                          // since it began
        private int talkTestHeardTicks;                     // since the microphone gave its first sound
        private readonly float[] talkTestLast = new float[50];   // the loudest of each of the last 50 ticks: two seconds
        private float talkTestShown = LevelMeter.Least;     // the bar, in dB
        private float talkTestMost;                         // the loudest of the whole test
        private string talkTestWord = "";                   // the word shown, the short one

        // The sound file, read and made ready (TalkFile.Prepare); for the
        // path talkSamplesFor. Null while it is read, or when it cannot be.
        private float[] talkSamples;
        private string talkSamplesFor;
        private string talkFileProblem;
        private int talkFileReads;          // the last reading asked for: an older one that ends later is dropped
        private bool talkFileReading;

        private int talkPressesAsked;       // presses of PTT sent to the link
        private string talkProblemSaid;     // the problem last said, for the press it belongs to
        private bool talkPressedHere;       // PTT is down and its press went to the link
        private bool talkLatched;           // that press latched: it lasts until the next press, or until the transmission ends by itself

        // The header's PTT key, and the window letting go when it goes behind
        // another.
        private void WireTalk()
        {
            header.PttPressed += OnPttPressed;
            header.PttReleased += OnPttReleased;
            Deactivate += (s, e) => OnPttReleased();
        }

        // ------------------------------------------------------------------
        // The Settings card

        private SettingGroup BuildTalkGroup()
        {
            SettingGroup group = SettingsGroup("Microphone");

            talkMicChoice = new ChoiceButton { AccessibleName = "Microphone for PTT", Compact = true };
            FillMicChoices();
            talkMicChoice.SelectedIndexChanged += (s, e) =>
            {
                int i = talkMicChoice.SelectedIndex;
                if (i >= 0 && i < talkMicNames.Count && talkMicNames[i] != settings.TalkMicrophone)
                {
                    settings.TalkMicrophone = talkMicNames[i];
                    SaveSettings();
                    if (talkTest != null)
                    {
                        // The test goes on, with the microphone just chosen.
                        StopMicTest();
                        StartMicTest();
                    }
                }
            };

            // As wide as the wider of its two faces: Stop with its lamp lit, Start with its arrow.
            talkTestKey = new FlatButton { Text = "Stop", Lit = true, Height = StripKey, Compact = true, AccessibleName = "Start or stop the microphone's test: nothing goes on the air" };
            int stopWide = talkTestKey.WidthFor();
            talkTestKey.Text = "Start";
            talkTestKey.Lit = false;
            talkTestKey.Icon = Glyph.Play;
            talkTestKey.Width = Math.Max(stopWide, talkTestKey.WidthFor());
            talkTestKey.Click += (s, e) =>
            {
                if (talkTest != null)
                {
                    StopMicTest();
                }
                else
                {
                    StartMicTest();
                }
            };
            talkTestMeter = new LevelMeter { Height = StripKey, AccessibleName = "How loud the microphone is" };
            talkTestMeter.Enough = LevelMeter.Db(TalkLevel.HeardEnough(settings.TalkLevel / 100f));
            talkTestText = Words.Line("", Theme.BodyBold, Theme.Text);
            settingsTips.SetToolTip(talkTestKey, "Listens to the microphone and shows how loud it is.\nNothing goes on the air.");
            settingsTips.SetToolTip(talkTestMeter, "How loud the microphone is. The line is the loudest of the last two seconds.\n" +
                                                   "From the mark over the bar up, it is loud enough to be brought up to the level set below.");

            talkFileText = Words.Line("", Theme.Body, Theme.TextSoft);
            var choose = new FlatButton { Text = "Choose a file", Icon = Glyph.Folder, Height = StripKey, Compact = true };
            choose.FitWidth();
            choose.Click += (s, e) => ChooseTalkFile();
            talkFileClear = new FlatButton { Text = "Clear", Height = StripKey, Compact = true, AccessibleName = "Clear the sound file: PTT sends the microphone" };
            talkFileClear.FitWidth();
            talkFileClear.Click += (s, e) => SetTalkFile("");

            talkLevelSlider = new Slider { AccessibleName = "Level on the air", Height = StripKey };
            talkLevelSlider.SetRange(Settings.TalkLevelLeast, Settings.TalkLevelMost);
            talkLevelSlider.Follow(settings.TalkLevel);
            talkLevelText = Words.Line(LevelWord(settings.TalkLevel), Theme.BodyBold, Theme.Text);
            talkLevelText.Width = Theme.Measure("100%", Theme.BodyBold).Width + S(8);
            talkLevelSlider.ValueChanged += (s, e) =>
            {
                settings.TalkLevel = talkLevelSlider.Value;
                talkLevelText.Text = LevelWord(settings.TalkLevel);
                SaveSettings();
                worker?.SetTalkLevel(settings.TalkLevel);
                talkTestMeter.Enough = LevelMeter.Db(TalkLevel.HeardEnough(settings.TalkLevel / 100f));
            };
            settingsTips.SetToolTip(talkLevelSlider, "The loudest the sound may be on the air.\nTurn it down if stations say the sound is loud or harsh.");

            AddSettings(talkMicChoice, talkTestKey, talkTestMeter, talkTestText, talkFileText, choose, talkFileClear, talkLevelSlider, talkLevelText);
            ShowTalkFile();

            group.Lines.Add(NamedLine("Microphone", (x, y, right) =>
            {
                talkMicChoice.Width = Math.Max(S(160), Math.Min(Math.Max(talkMicChoice.Width, S(240)), right - x));
                Middle(talkMicChoice, x, y);
            }));
            // The key, the bar, and a word for what the bar shows: a sentence
            // where there is room for one.
            group.Lines.Add(NamedLine("Test", (x, y, right) =>
            {
                // The bar ends where the Level fader's slot ends, two lines
                // down, and the words start where its figure does.
                Middle(talkTestKey, x, y);
                int from = talkTestKey.Right + S(8);
                int fader = Math.Max(S(120), Math.Min(S(260), right - x - S(10) - talkLevelText.Width));
                talkTestMeter.Width = Math.Max(S(80), x + fader - S(8) - from);
                Middle(talkTestMeter, from, y);
                int words = Math.Max(talkTestMeter.Right + S(10), x + fader + S(10));
                talkTestRoom = Math.Max(0, right - words);
                talkTestText.SetBounds(words, y, talkTestRoom, SettingWords);
                SayMicTest(talkTestWord);
            }));
            // The file's name, then the keys at the right; the name is cut short
            // when it does not fit, and shown whole when pointed at.
            group.Lines.Add(NamedLine("Sound file", (x, y, right) =>
            {
                Middle(talkFileClear, right - talkFileClear.Width, y);
                int keys = talkFileClearShown ? talkFileClear.Left - S(6) : right;
                Middle(choose, keys - choose.Width, y);
                talkFileText.SetBounds(x, y, Math.Max(0, choose.Left - S(12) - x), SettingWords);
            }));
            group.Lines.Add(NamedLine("Level", (x, y, right) =>
            {
                talkLevelSlider.Width = Math.Max(S(120), Math.Min(S(260), right - x - S(10) - talkLevelText.Width));
                Middle(talkLevelSlider, x, y);
                talkLevelText.SetBounds(talkLevelSlider.Right + S(10), y, talkLevelText.Width, SettingWords);
            }));
            group.Lines.Add(NoteLine("Hold PTT, at the far right of the radio's panel, to talk, or to play the sound file; with the PTT latched " +
                                     "(Transmitting, below), press it once and once more to stop. FM channels only; " +
                                     "a key pressed on the radio ends it. It needs firmware " + Connection.FirmwareForPtt + ". " +
                                     "Test shows how loud the microphone is, and puts nothing on the air."));

            // A microphone plugged in since: the list is read again each time
            // the page is shown. The test ends when the page is left.
            settingsPage.VisibleChanged += (s, e) =>
            {
                if (settingsPage.Visible)
                {
                    FillMicChoices();
                }
                else
                {
                    StopMicTest();
                }
            };
            return group;
        }

        private static string LevelWord(int percent)
        {
            return percent.ToString(CultureInfo.InvariantCulture) + "%";
        }

        // The microphones Windows has now, and the one chosen even when it is
        // not plugged in, so that the choice is not lost with the plug.
        private void FillMicChoices()
        {
            var names = new List<string> { MicIn.WindowsDefault };
            names.AddRange(MicIn.Names());
            string chosen = settings.TalkMicrophone ?? MicIn.WindowsDefault;
            bool missing = names.IndexOf(chosen) < 0;
            if (missing)
            {
                names.Add(chosen);
            }
            var shown = new string[names.Count];
            for (int i = 0; i < names.Count; i++)
            {
                shown[i] = (names[i] == MicIn.WindowsDefault) ? MicIn.WindowsDefaultName
                         : (missing && i == names.Count - 1) ? names[i] + " (not plugged in)"
                         : names[i];
            }
            int at = names.IndexOf(chosen);
            if (talkMicChoice.SelectedIndex == at && SameNames(names, talkMicNames))
            {
                return;
            }
            talkMicNames = names;
            talkMicChoice.SetChoices(shown, at);
        }

        private static bool SameNames(List<string> a, List<string> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------
        // The microphone's test

        private void StartMicTest()
        {
            if (talkTest != null)
            {
                return;
            }
            string name = settings.TalkMicrophone ?? MicIn.WindowsDefault;
            talkTestOf = (name == MicIn.WindowsDefault) ? "the microphone Windows uses" : name;
            talkTestTicks = 0;
            talkTestHeardTicks = 0;
            talkTestMost = 0f;
            talkTestShown = LevelMeter.Least;
            Array.Clear(talkTestLast, 0, talkTestLast.Length);
            talkTest = new MicTest(name);
            talkTest.Start();
            talkTestKey.Text = "Stop";
            talkTestKey.Icon = Glyph.None;
            talkTestKey.Lit = true;
            talkTestKey.Invalidate();
            talkTestMeter.Set(LevelMeter.Least, LevelMeter.Least);
            talkTestMeter.Live = true;
            SayMicTest("");
        }

        private void StopMicTest()
        {
            if (talkTest == null)
            {
                return;
            }
            talkTest.Stop();
            talkTest = null;
            if (talkTestHeardTicks > 0)
            {
                AddDetail("Microphone test, " + talkTestOf + ": " + ((talkTestMost < TalkTestNothing) ? "no sound came from it."
                    : "at its loudest " + Math.Round(20.0 * Math.Log10(talkTestMost)).ToString("0", CultureInfo.InvariantCulture) + " dB (0 dB is the loudest there can be)."));
            }
            talkTestKey.Text = "Start";
            talkTestKey.Icon = Glyph.Play;
            talkTestKey.Lit = false;
            talkTestKey.Invalidate();
            talkTestMeter.Live = false;
            talkTestMeter.Set(LevelMeter.Least, LevelMeter.Least);
            SayMicTest("");
        }

        // Twenty-five times a second while it listens: the bar, the line at
        // the loudest of the last two seconds, and the word for it.
        private void ShowMicTest()
        {
            if (talkTest == null)
            {
                return;
            }
            float peak;
            int frames = talkTest.Take(out peak);
            string problem = talkTest.Problem;
            if (problem != null || talkTest.Ended)
            {
                string of = talkTestOf;
                StopMicTest();
                if (problem != null)
                {
                    SayScan(problem);
                    AddDetail("Microphone test, " + of + ": " + problem);
                }
                return;
            }
            if (++talkTestTicks > TalkTestTicksMost)
            {
                StopMicTest();
                return;
            }
            if (frames == 0 && talkTestHeardTicks == 0)
            {
                // Windows is still opening it.
                SayMicTest((talkTestTicks > 12) ? "Opening" : "");
                return;
            }
            talkTestHeardTicks++;
            talkTestLast[talkTestTicks % talkTestLast.Length] = peak;
            talkTestMost = Math.Max(talkTestMost, peak);
            float most = 0f;
            foreach (float p in talkTestLast)
            {
                most = Math.Max(most, p);
            }
            talkTestShown = Math.Max(LevelMeter.Db(peak), talkTestShown - TalkTestFall);
            talkTestMeter.Set(talkTestShown, LevelMeter.Db(most));

            SayMicTest((most >= TalkTestCut) ? "Too loud"
                     : (most >= TalkLevel.HeardEnough(settings.TalkLevel / 100f)) ? "Good"
                     : (most >= TalkTestNothing) ? "Quiet"
                     : (talkTestHeardTicks >= 25) ? "No sound"    // a second of it, before that is said
                     : "");
        }

        // The word beside the bar; said in a sentence where there is room.
        private void SayMicTest(string word)
        {
            talkTestWord = word;
            string whole = word, tip = null;
            Color color = Theme.Text;
            switch (word)
            {
                case "Opening":
                    whole = "Opening the microphone\u2026";
                    word = "Opening\u2026";
                    color = Theme.TextSoft;
                    break;
                case "No sound":
                    whole = "No sound from this microphone";
                    color = Theme.AmberInk;
                    tip = "Windows gives no sound at all from this microphone.\nIt may be muted or turned down in Windows' Sound settings.\n" +
                          "A \"Stereo Mix\" is silent while nothing plays through its own sound card.";
                    break;
                case "Quiet":
                    whole = "Quiet: talk, or turn it up in Windows";
                    color = Theme.TextSoft;
                    tip = "Talk: the line should pass the mark over the bar.\nIf it does not, come closer, or turn the microphone up in Windows' Sound settings.";
                    break;
                case "Good":
                    color = Theme.GreenInk;
                    tip = "Loud enough: on the air it is brought up to the level set below.";
                    break;
                case "Too loud":
                    whole = "Too loud: turn it down in Windows";
                    color = Theme.AmberInk;
                    tip = "The microphone's sound is cut off at its loudest, and will sound harsh.\nTurn the microphone down in Windows' Sound settings.";
                    break;
            }
            string text = (Theme.Measure(whole, Theme.BodyBold).Width + S(4) <= talkTestRoom) ? whole : word;
            if (talkTestText.Text != text)
            {
                talkTestText.Text = text;
                talkTestText.ForeColor = color;
                settingsTips.SetToolTip(talkTestText, tip);
            }
        }

        private void ChooseTalkFile()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "A sound file for PTT",
                Filter = "Sound files (*.mp3; *.wav)|*.mp3;*.wav|All files (*.*)|*.*",
                CheckFileExists = true,
            })
            {
                if (!string.IsNullOrEmpty(settings.TalkFile))
                {
                    try
                    {
                        dialog.InitialDirectory = Path.GetDirectoryName(settings.TalkFile);
                    }
                    catch (ArgumentException)
                    {
                    }
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    SetTalkFile(dialog.FileName);
                }
            }
        }

        private void SetTalkFile(string path)
        {
            settings.TalkFile = path ?? "";
            SaveSettings();
            ReadTalkFile();
        }

        // The file in settings read again, on a thread of its own.
        private void ReadTalkFile()
        {
            string path = settings.TalkFile;
            int reading = ++talkFileReads;
            talkSamples = null;
            talkSamplesFor = null;
            talkFileProblem = null;
            talkFileReading = !string.IsNullOrEmpty(path);
            ShowTalkFile();
            if (!talkFileReading)
            {
                return;
            }
            var thread = new Thread(() =>
            {
                string problem;
                float[] samples;
                try
                {
                    samples = SoundFileReader.Read(path, out problem);
                }
                catch (Exception e)
                {
                    Program.Problem(e);
                    samples = null;
                    problem = "it could not be read (" + e.GetType().Name + ")";
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (reading != talkFileReads)
                        {
                            return; // another file was chosen meanwhile
                        }
                        talkFileReading = false;
                        talkSamples = samples;
                        talkSamplesFor = (samples != null) ? path : null;
                        talkFileProblem = (samples == null) ? (problem ?? "it could not be read") : null;
                        ShowTalkFile();
                        AddDetail((samples != null)
                            ? "The sound file for PTT is ready: " + path + ", " + Seconds(samples.Length) + "."
                            : "The sound file for PTT cannot be played: " + path + ": " + talkFileProblem + ".");
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The window is closing.
                }
            }) { IsBackground = true, Name = "Sound file" };
            thread.Start();
        }

        private static string Seconds(int samples)
        {
            int all = (samples + Resampler.OutRate / 2) / Resampler.OutRate;
            return (all < 60) ? all.ToString(CultureInfo.InvariantCulture) + " seconds"
                 : (all / 60).ToString(CultureInfo.InvariantCulture) + " min " + (all % 60).ToString("00", CultureInfo.InvariantCulture) + " s";
        }

        private void ShowTalkFile()
        {
            if (talkFileText == null)
            {
                return;
            }
            string path = settings.TalkFile;
            string text;
            Color color = Theme.TextSoft;
            if (string.IsNullOrEmpty(path))
            {
                text = "None: PTT sends the microphone";
            }
            else if (talkFileReading)
            {
                text = Path.GetFileName(path) + ": being read…";
            }
            else if (talkSamples != null)
            {
                text = Path.GetFileName(path) + ", " + Seconds(talkSamples.Length) + ": PTT plays it in place of the microphone";
                color = Theme.Text;
            }
            else
            {
                text = Path.GetFileName(path) + " cannot be played: " + (talkFileProblem ?? "it could not be read");
                color = Theme.AmberInk;
            }
            talkFileText.Text = text;
            talkFileText.ForeColor = color;
            settingsTips.SetToolTip(talkFileText, string.IsNullOrEmpty(path) ? null : path + "\n" + text);
            bool clear = !string.IsNullOrEmpty(path);
            if (talkFileClearShown != clear)
            {
                talkFileClearShown = clear;
                talkFileClear.Visible = clear;
                settingsArea.Relayout();
            }
        }

        // ------------------------------------------------------------------
        // The key

        private void OnPttPressed()
        {
            if (talkLatched)
            {
                // The second press of a latched PTT: it stops.
                talkLatched = false;
                talkPressedHere = false;
                worker?.TalkRelease();
                return;
            }
            StopMicTest();   // the microphone goes on the air now
            talkPressedHere = false;
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                SayScan("The radio is not connected.");
                return;
            }
            if (!s.Radio.KnowsPtt)
            {
                SayScan("Talking on the radio from this PC needs newer firmware on the radio: " + Connection.FirmwareForPtt + ".");
                return;
            }
            string whyNot = TalkWhyNot(s);
            if (whyNot != null)
            {
                SayScan(whyNot);
                return;
            }
            float[] file = null;
            if (!string.IsNullOrEmpty(settings.TalkFile))
            {
                if (talkFileReading)
                {
                    SayScan("The sound file is still being read. Try again in a moment.");
                    return;
                }
                if (talkSamples == null || talkSamplesFor != settings.TalkFile)
                {
                    SayScan("The sound file chosen in Settings cannot be played: " + (talkFileProblem ?? "it could not be read") + ". Choose another, or clear it to use the microphone.");
                    return;
                }
                file = talkSamples;
            }
            talkPressesAsked++;
            talkProblemSaid = null;
            talkPressedHere = true;
            talkLatched = PttLatches();
            worker.TalkPress(settings.TalkMicrophone, file);
        }

        private void OnPttReleased()
        {
            if (!talkPressedHere || talkLatched)
            {
                return;
            }
            talkPressedHere = false;
            worker?.TalkRelease();
        }

        // Why the radio cannot transmit now, in the words the PTT key's tip
        // and a press of it say; null when it can, or when it is not known.
        // The radio itself does not transmit while it scans: its own PTT only
        // stops the scan, and the link refuses this PC's (pcTx.c). Scan is
        // the channel scan, stopped or moving, the VFO's, the sweep and the
        // scan for a tone, Channel Watch's tone scans among them.
        private string TalkWhyNot(LinkSnapshot s)
        {
            if (s == null || s.Radio == null)
            {
                return null;
            }
            if (s.Radio.ToneScanning)
            {
                return "The radio is scanning for a tone. Stop the tone scan to talk.";
            }
            if (s.Meter != null && s.Meter.Scanning)
            {
                return "The radio is scanning. Stop the scan to talk.";
            }
            if (!s.Radio.IsVfo && s.Radio.Channel > 0)
            {
                RadioChannel c = FindChannel(s.Radio.Channel);
                if (c != null && c.RxOnly)
                {
                    return "This channel is receive only: the radio does not transmit on it.";
                }
            }
            return null;
        }

        // Twenty-five times a second: the key follows the link, and why a
        // press did not go out, or ended early, is said once.
        private void ShowTalk(LinkSnapshot s, bool connected)
        {
            ShowMicTest();
            // A latched press is over when its transmission is: let go by the
            // radio (its time-out timer, a key on it), at the sound file's
            // end, or never taken.
            if (talkLatched && (s == null || (s.TalkPresses >= talkPressesAsked && !s.TalkHeld)))
            {
                talkLatched = false;
                talkPressedHere = false;
            }
            bool can = connected && s.Radio.KnowsPtt;
            string from = !string.IsNullOrEmpty(settings.TalkFile) ? "the sound file " + Path.GetFileName(settings.TalkFile)
                        : string.IsNullOrEmpty(settings.TalkMicrophone) ? "the microphone Windows uses"
                        : "the microphone " + settings.TalkMicrophone;
            // Not while the radio cannot transmit; a press already going on
            // keeps its key bright, so that it can be let go or pressed again.
            string whyNot = (can && !talkLatched && !talkPressedHere && !s.TalkHeld) ? TalkWhyNot(s) : null;
            header.SetTalk(can, connected && s.TalkOnAir, from, connected && (talkLatched || (!talkPressedHere && PttLatches())), whyNot);
            if (s != null && s.TalkPresses == talkPressesAsked && s.TalkProblem != null && s.TalkProblem != talkProblemSaid)
            {
                talkProblemSaid = s.TalkProblem;
                SayScan(s.TalkProblem);
                AddDetail("PTT: " + s.TalkProblem);
            }
        }
    }
}
