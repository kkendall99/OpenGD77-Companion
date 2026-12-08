// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Settings page. Every change counts at once and is saved at once, to
// settings.ini in the data folder (core/Settings.cs): there is no OK button
// to forget.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private static readonly int[] HideChoicesHours = { 0, 1, 2, 6, 12, 24, 48, 168 };
        private static readonly string[] HideChoicesText = { "Never", "1 hour", "2 hours", "6 hours", "12 hours", "1 day", "2 days", "1 week" };

        private Panel settingsPage;
        private ScrollArea settingsArea;
        private TextLabel radioPlace;
        private InputBox typedPlace;
        private Toggle listenSwitch;
        private Slider volumeSlider;      // the same volume as the knob over the Listen key
        private TextLabel volumeText;

        // Each card says, for a width, where its things go and how tall it is.
        private readonly Dictionary<Card, Func<int, int>> settingsLayouts = new Dictionary<Card, Func<int, int>>();

        private Panel BuildSettingsPage()
        {
            settingsPage = NewPage();
            settingsPage.Padding = new Padding(0);
            settingsArea = new ScrollArea { Dock = DockStyle.Fill };
            int left = S(22), first = LegendStrip.High + S(20), foot = S(22);

            // Units
            Card units = SettingsCard("Distances and weather");
            var unitChoice = new Segmented { Location = new Point(left, first), AccessibleName = "Units" };
            unitChoice.SetChoices(new[] { "Miles, mph, \u00B0F", "Kilometres, km/h, \u00B0C" }, settings.Metric ? 1 : 0);
            unitChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.Metric = unitChoice.SelectedIndex == 1;
                SaveSettings();
                RefreshEverything();
            };
            units.Controls.Add(unitChoice);
            settingsLayouts[units] = width => unitChoice.Bottom + foot;

            // Old stations
            Card old = SettingsCard("The APRS list");
            TextLabel hideLabel = Words.Line("Leave out stations not heard for", Theme.Body, Theme.Text);
            hideLabel.SetBounds(left, first, Theme.Measure(hideLabel.Text, Theme.Body).Width + S(8), S(40));
            var hide = new ChoiceButton { Location = new Point(hideLabel.Right + S(8), first) };
            int hideAt = Array.IndexOf(HideChoicesHours, settings.HideAfterHours);
            hide.SetChoices(HideChoicesText, (hideAt >= 0) ? hideAt : 0);
            hide.SelectedIndexChanged += (s, e) =>
            {
                settings.HideAfterHours = HideChoicesHours[Math.Max(0, hide.SelectedIndex)];
                SaveSettings();
                RefreshHeard();
            };
            TextLabel hideNote = Note("They stay in the history file, and come back when heard again.");
            old.Controls.Add(hideLabel);
            old.Controls.Add(hide);
            old.Controls.Add(hideNote);
            settingsLayouts[old] = width =>
            {
                hideNote.Widest = width - left * 2;
                hideNote.Location = new Point(left, hide.Bottom + S(10));
                return hideNote.Bottom + foot;
            };

            // Messages
            Card alerts = SettingsCard("When a message for you arrives");
            var sound = new Toggle { Text = "Play a sound", Checked = settings.SoundOnMessage, Location = new Point(left, first) };
            sound.FitWidth();
            sound.CheckedChanged += (s, e) =>
            {
                settings.SoundOnMessage = sound.Checked;
                SaveSettings();
            };
            var flash = new Toggle { Text = "Flash this program's button on the taskbar", Checked = settings.FlashOnMessage, Location = new Point(left, first + S(42)) };
            flash.FitWidth();
            flash.CheckedChanged += (s, e) =>
            {
                settings.FlashOnMessage = flash.Checked;
                SaveSettings();
            };
            alerts.Controls.Add(sound);
            alerts.Controls.Add(flash);
            settingsLayouts[alerts] = width => flash.Bottom + foot;

            // The radio's sound
            Card listen = SettingsCard("The radio's sound on this PC");
            listenSwitch = new Toggle { Text = "Play what the radio hears", Checked = settings.Listen, Location = new Point(left, first) };
            listenSwitch.FitWidth();
            listenSwitch.CheckedChanged += (s, e) =>
            {
                if (listenSwitch.Checked != settings.Listen)
                {
                    SetListening(listenSwitch.Checked);
                }
            };
            TextLabel volumeLabel = Words.Line("Volume", Theme.Body, Theme.Text);
            volumeLabel.Width = Theme.Measure(volumeLabel.Text, Theme.Body).Width + S(8);
            var volume = new Slider { AccessibleName = "Volume of the radio's sound" };
            volumeSlider = volume;
            volume.SetRange(0, SoundShaper.VolumeMax);
            volume.Follow(settings.Volume);
            volumeText = Words.Line(VolumeWord(settings.Volume), Theme.BodyBold, Theme.Text);
            volumeText.Width = Theme.Measure("10", Theme.BodyBold).Width + S(8);
            var soften = new Toggle { Text = "Soften FM sound (takes the treble down)", Checked = settings.SoftenFm };
            soften.FitWidth();
            volume.ValueChanged += (s, e) => SetVolume(volume.Value);
            soften.CheckedChanged += (s, e) =>
            {
                settings.SoftenFm = soften.Checked;
                SoundChanged();
            };
            TextLabel listenNote = Note("The same switch as the Listen key beside the display, and the same volume as the knob over it. FM and DMR, on the speakers or headphones Windows uses. It needs firmware " + Connection.FirmwareForSound +
                                        " on the radio. The radio's own speaker plays as before: turn the radio's volume down if the two are in one room. " +
                                        "If FM voices sound dull, switch Soften off.");
            listen.Controls.Add(listenSwitch);
            listen.Controls.Add(volumeLabel);
            listen.Controls.Add(volume);
            listen.Controls.Add(volumeText);
            listen.Controls.Add(soften);
            listen.Controls.Add(listenNote);
            settingsLayouts[listen] = width =>
            {
                int y = listenSwitch.Bottom + S(12);
                volumeLabel.SetBounds(left, y, volumeLabel.Width, S(40));
                int track = Math.Max(S(120), Math.Min(S(260), width - left * 2 - volumeLabel.Width - S(8) - S(10) - volumeText.Width));
                volume.SetBounds(volumeLabel.Right + S(8), y, track, S(40));
                volumeText.SetBounds(volume.Right + S(10), y, volumeText.Width, S(40));
                soften.Location = new Point(left, volume.Bottom + S(12));
                listenNote.Widest = width - left * 2;
                listenNote.Location = new Point(left, soften.Bottom + S(10));
                return listenNote.Bottom + foot;
            };

            // This station's place
            Card place = SettingsCard("Where this station is, for distances and directions");
            radioPlace = Words.Wrapping("", Theme.Body, Theme.TextSoft, S(400));
            TextLabel useLabel = Words.Line("Or type it", Theme.Body, Theme.Text);
            useLabel.Width = Theme.Measure(useLabel.Text, Theme.Body).Width + S(8);
            typedPlace = new InputBox
            {
                Cue = "33.4484, -112.0740",
                Text = settings.HasMyLocation ? Geo.FormatLatLon(settings.MyLatitude, settings.MyLongitude) : "",
                AccessibleName = "This station's latitude and longitude",
            };
            var usePlace = new FlatButton { Text = "Use this" };
            usePlace.FitWidth();
            usePlace.Click += (s, e) => UseTypedPlace();
            var clearPlace = new FlatButton { Text = "Clear", Kind = ButtonKind.Quiet };
            clearPlace.FitWidth();
            clearPlace.Click += (s, e) =>
            {
                typedPlace.Text = "";
                settings.MyLatitude = settings.MyLongitude = double.NaN;
                SaveSettings();
                RefreshEverything();
            };
            typedPlace.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    UseTypedPlace();
                }
            };
            TextLabel placeNote = Note("Latitude and longitude in degrees, for example 33.4484, -112.0740 or 33.4484 N 112.0740 W.");
            place.Controls.Add(radioPlace);
            place.Controls.Add(useLabel);
            place.Controls.Add(typedPlace);
            place.Controls.Add(usePlace);
            place.Controls.Add(clearPlace);
            place.Controls.Add(placeNote);
            radioPlace.SizeChanged += (s, e) => settingsArea.Relayout();
            settingsLayouts[place] = width =>
            {
                radioPlace.Widest = width - left * 2;
                radioPlace.Location = new Point(left, first - S(2));
                int y = radioPlace.Bottom + S(14);
                // The box takes the room the words and the buttons leave; in a
                // narrow card it goes under the words, with the buttons.
                int beside = width - left * 2 - useLabel.Width - S(8) - S(10) - usePlace.Width - S(6) - clearPlace.Width;
                int x = left;
                if (beside >= S(190))
                {
                    useLabel.SetBounds(left, y, useLabel.Width, S(40));
                    x = useLabel.Right + S(8);
                }
                else
                {
                    useLabel.SetBounds(left, y, useLabel.Width, S(30));
                    y = useLabel.Bottom + S(4);
                    beside = width - left * 2 - S(10) - usePlace.Width - S(6) - clearPlace.Width;
                }
                typedPlace.SetBounds(x, y, Math.Max(S(120), Math.Min(S(290), beside)), S(40));
                usePlace.Location = new Point(typedPlace.Right + S(10), y);
                clearPlace.Location = new Point(usePlace.Right + S(6), y);
                placeNote.Widest = width - left * 2;
                placeNote.Location = new Point(left, typedPlace.Bottom + S(12));
                return placeNote.Bottom + foot;
            };

            // This station's SSID
            Card station = BuildSsidCard(left, first, foot);

            // Data folder
            Card folder = SettingsCard("Where this program keeps what it hears");
            TextLabel path = Words.Wrapping(Program.DataFolder, Theme.Body, Theme.TextSoft, S(400));
            var open = new FlatButton { Text = "Open the folder", Icon = Glyph.Folder };
            open.FitWidth();
            open.Click += (s, e) =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(Program.DataFolder);
                    Process.Start(new ProcessStartInfo(Program.DataFolder) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "It could not be opened: " + ex.Message, "Not opened", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            folder.Controls.Add(path);
            folder.Controls.Add(open);
            settingsLayouts[folder] = width =>
            {
                path.Widest = width - left * 2;
                path.Location = new Point(left, first - S(2));
                open.Location = new Point(left, path.Bottom + S(14));
                return open.Bottom + foot;
            };

            // Talking on the radio from this PC (MainForm.Talk.cs)
            Card talk = BuildTalkCard(left, first, foot);

            // Two columns in a wide window, one in a narrow one.
            Card[] all = { units, old, alerts, listen, talk, station, place, folder };
            Card[] leftColumn = { units, old, alerts, talk }, rightColumn = { listen, station, place, folder };
            foreach (Card card in all)
            {
                settingsArea.Content.Controls.Add(card);
            }
            settingsArea.Arrange = width =>
            {
                int margin = S(18), gap = S(14);
                int room = Math.Min(width - margin - S(4), S(1240));
                if (room >= S(860))
                {
                    int column = (room - gap) / 2;
                    int bottom = Math.Max(
                        StackCards(leftColumn, margin, S(16), column, gap),
                        StackCards(rightColumn, margin + column + gap, S(16), room - column - gap, gap));
                    return bottom + S(18);
                }
                return StackCards(all, margin, S(16), Math.Max(S(300), room), gap) + S(18);
            };
            settingsArea.FollowFocus();
            settingsPage.Controls.Add(settingsArea);
            return settingsPage;
        }

        // One under the other from y; returns where the last one ends.
        private int StackCards(Card[] cards, int x, int y, int width, int gap)
        {
            foreach (Card card in cards)
            {
                card.SetBounds(x, y, width, settingsLayouts[card](width));
                y = card.Bottom + gap;
            }
            return y - gap;
        }

        // A panel named by the strip across its top, for the things under
        // one heading.
        private Card SettingsCard(string title)
        {
            var card = new Card();
            card.Controls.Add(new LegendStrip { Text = title });
            return card;
        }

        // The volume, from the fader here or the knob in the band: kept, given
        // to the sound, and shown on both.
        private void SetVolume(int volume)
        {
            volume = Math.Max(0, Math.Min(SoundShaper.VolumeMax, volume));
            settings.Volume = volume;
            if (volumeSlider != null)
            {
                volumeSlider.Follow(volume);
                volumeText.Text = VolumeWord(volume);
            }
            header.SetVolume(volume);
            SoundChanged();
        }

        private void SoundChanged()
        {
            SaveSettings();
            if (worker != null)
            {
                worker.SetSound(settings.Volume, settings.SoftenFm);
            }
        }

        private static string VolumeWord(int volume)
        {
            return (volume <= 0) ? "Off" : volume.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // Smaller, quieter words under a setting: what it means.
        private static TextLabel Note(string text)
        {
            return Words.Wrapping(text, Theme.Small, Theme.TextMuted, Theme.S(400));
        }

        private void UseTypedPlace()
        {
            double lat, lon;
            if (!Settings.ParseLocation(typedPlace.Text, out lat, out lon))
            {
                MessageBox.Show(this, "That is not a latitude and a longitude. Type them in degrees, for example 33.4484, -112.0740.",
                    "Not a place", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            settings.MyLatitude = lat;
            settings.MyLongitude = lon;
            typedPlace.Text = Geo.FormatLatLon(lat, lon);
            SaveSettings();
            RefreshEverything();
        }

        // Once a second, with the rest: what the radio says about its place.
        private void UpdateSettingsPlace()
        {
            if (radioPlace == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            string text;
            if (settings.HasMyLocation)
            {
                text = "The place typed below is used: " + Geo.FormatLatLon(settings.MyLatitude, settings.MyLongitude) + "."
                    + ((radio != null && radio.HasLocation) ? " The radio's own, " + Geo.FormatLatLon(radio.Latitude, radio.Longitude) + ", is not; Clear goes back to it." : "");
            }
            else if (radio != null && radio.HasLocation)
            {
                text = "The radio's location is used: " + Geo.FormatLatLon(radio.Latitude, radio.Longitude) + ". A place typed below is used instead.";
            }
            else if (radio != null && radio.KnowsChannels)
            {
                text = "The radio does not know its location.";
            }
            else if (radio != null)
            {
                text = "The radio's firmware is too old to say where it is (KD7YCX Edition 1.2 or later does).";
            }
            else
            {
                text = "The radio's location is used when it is connected and has one.";
            }
            if (radioPlace.Text != text)
            {
                radioPlace.Text = text;
            }
        }

        // Units or this station's place changed: every distance and every
        // weather report is shown again.
        private void RefreshEverything()
        {
            RefreshHeard();
            RefreshPackets();
            foreach (StationForm f in stationForms.Values)
            {
                if (!f.IsDisposed)
                {
                    FillStationForm(f);
                }
            }
        }
    }
}
