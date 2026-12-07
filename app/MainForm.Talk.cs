// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Talking on the radio from this PC: the PTT key at the far right of the
// radio's panel in the band, held to talk, and the Settings card that says
// where the sound comes from. The microphone is chosen by name ("The one
// Windows uses" unless another is picked), and a sound file, MP3 or WAV,
// takes its place when one is chosen: PTT then plays the file from its start
// and the radio stops at its end, or when PTT is let go. The level is the
// loudest the sound may be on the air.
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
        private Slider talkLevelSlider;
        private TextLabel talkLevelText;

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

        private Card BuildTalkCard(int left, int first, int foot)
        {
            Card card = SettingsCard("Talking on the radio from this PC");

            TextLabel micLabel = Words.Line("Microphone", Theme.Body, Theme.Text);
            micLabel.Width = Theme.Measure(micLabel.Text, Theme.Body).Width + S(8);
            talkMicChoice = new ChoiceButton { AccessibleName = "Microphone for PTT" };
            FillMicChoices();
            talkMicChoice.SelectedIndexChanged += (s, e) =>
            {
                int i = talkMicChoice.SelectedIndex;
                if (i >= 0 && i < talkMicNames.Count && talkMicNames[i] != settings.TalkMicrophone)
                {
                    settings.TalkMicrophone = talkMicNames[i];
                    SaveSettings();
                }
            };

            TextLabel fileLabel = Words.Line("Sound file", Theme.Body, Theme.Text);
            fileLabel.Width = Theme.Measure(fileLabel.Text, Theme.Body).Width + S(8);
            talkFileText = Words.Wrapping("", Theme.Body, Theme.TextSoft, S(400));
            var choose = new FlatButton { Text = "Choose a file", Icon = Glyph.Folder };
            choose.FitWidth();
            choose.Click += (s, e) => ChooseTalkFile();
            talkFileClear = new FlatButton { Text = "Clear", Kind = ButtonKind.Quiet };
            talkFileClear.FitWidth();
            talkFileClear.Click += (s, e) => SetTalkFile("");

            TextLabel levelLabel = Words.Line("Level", Theme.Body, Theme.Text);
            levelLabel.Width = Math.Max(micLabel.Width, fileLabel.Width);
            talkLevelSlider = new Slider { AccessibleName = "Level on the air" };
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
            };
            micLabel.Width = fileLabel.Width = levelLabel.Width;

            TextLabel note = Note("Hold PTT, at the far right of the radio's panel, to talk: the radio transmits what the microphone hears until it is let go. " +
                                  "With a sound file chosen, PTT plays the file instead, from its start, and the radio stops at its end. " +
                                  "FM channels only. A key pressed on the radio ends it at once, and so does the channel's time-out timer. " +
                                  "Turn the level down if stations say the sound is loud or harsh. It needs firmware " + Connection.FirmwareForPtt + " on the radio.");

            card.Controls.Add(micLabel);
            card.Controls.Add(talkMicChoice);
            card.Controls.Add(fileLabel);
            card.Controls.Add(talkFileText);
            card.Controls.Add(choose);
            card.Controls.Add(talkFileClear);
            card.Controls.Add(levelLabel);
            card.Controls.Add(talkLevelSlider);
            card.Controls.Add(talkLevelText);
            card.Controls.Add(note);
            talkFileText.SizeChanged += (s, e) => settingsArea.Relayout();
            ShowTalkFile();

            settingsLayouts[card] = width =>
            {
                int x = left + levelLabel.Width + S(8);
                micLabel.SetBounds(left, first, micLabel.Width, S(40));
                talkMicChoice.Location = new Point(x, first);
                talkMicChoice.Width = Math.Max(S(160), Math.Min(S(340), width - x - left));

                int y = talkMicChoice.Bottom + S(12);
                fileLabel.SetBounds(left, y, fileLabel.Width, S(40));
                talkFileText.Widest = Math.Max(S(120), width - x - left);
                talkFileText.Location = new Point(x, y + (S(40) - Theme.Measure("Ag", Theme.Body).Height) / 2);
                y = Math.Max(y + S(40), talkFileText.Bottom) + S(8);
                choose.Location = new Point(x, y);
                talkFileClear.Location = new Point(choose.Right + S(6), y);

                y = choose.Bottom + S(12);
                levelLabel.SetBounds(left, y, levelLabel.Width, S(40));
                int track = Math.Max(S(120), Math.Min(S(260), width - x - left - S(10) - talkLevelText.Width));
                talkLevelSlider.SetBounds(x, y, track, S(40));
                talkLevelText.SetBounds(talkLevelSlider.Right + S(10), y, talkLevelText.Width, S(40));

                note.Widest = width - left * 2;
                note.Location = new Point(left, talkLevelSlider.Bottom + S(10));
                return note.Bottom + foot;
            };

            // A microphone plugged in since: the list is read again each time
            // the page is shown.
            settingsPage.VisibleChanged += (s, e) =>
            {
                if (settingsPage.Visible)
                {
                    FillMicChoices();
                }
            };
            return card;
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
                text = "None: PTT sends the microphone.";
            }
            else if (talkFileReading)
            {
                text = Path.GetFileName(path) + ": being read…";
            }
            else if (talkSamples != null)
            {
                text = Path.GetFileName(path) + ", " + Seconds(talkSamples.Length) + ". PTT plays it in place of the microphone.";
                color = Theme.Text;
            }
            else
            {
                text = Path.GetFileName(path) + " cannot be played: " + (talkFileProblem ?? "it could not be read") + ".";
                color = Theme.AmberInk;
            }
            talkFileText.Text = text;
            talkFileText.ForeColor = color;
            talkFileClear.Visible = !string.IsNullOrEmpty(path);
        }

        // ------------------------------------------------------------------
        // The key

        private void OnPttPressed()
        {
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
            worker.TalkPress(settings.TalkMicrophone, file);
        }

        private void OnPttReleased()
        {
            if (!talkPressedHere)
            {
                return;
            }
            talkPressedHere = false;
            worker?.TalkRelease();
        }

        // Twenty-five times a second: the key follows the link, and why a
        // press did not go out, or ended early, is said once.
        private void ShowTalk(LinkSnapshot s, bool connected)
        {
            bool can = connected && s.Radio.KnowsPtt;
            string from = !string.IsNullOrEmpty(settings.TalkFile) ? "the sound file " + Path.GetFileName(settings.TalkFile)
                        : string.IsNullOrEmpty(settings.TalkMicrophone) ? "the microphone Windows uses"
                        : "the microphone " + settings.TalkMicrophone;
            header.SetTalk(can, connected && s.TalkOnAir, from);
            if (s != null && s.TalkPresses == talkPressesAsked && s.TalkProblem != null && s.TalkProblem != talkProblemSaid)
            {
                talkProblemSaid = s.TalkProblem;
                SayScan(s.TalkProblem);
                AddDetail("PTT: " + s.TalkProblem);
            }
        }
    }
}
