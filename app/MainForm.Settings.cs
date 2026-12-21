// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Settings page. Every change counts at once and is saved at once, to
// settings.ini in the data folder (core/Settings.cs): there is no OK button
// to forget.
//
// One panel, as the other pages: a bar over it (where this program keeps
// what it hears, Open the folder, and Details, which opens the log in a
// window of its own), and under the bar the settings in groups, one to a
// line, ruled as the lists are; two columns in a wide window, one in a
// narrow one.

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
        private Panel settingsPage;
        private ScrollArea settingsArea;
        private ToolTip settingsTips;
        private TextLabel radioPlace;
        private InputBox typedPlace;
        private TickLabel listenSwitch;
        private Slider volumeSlider;      // the same volume as the knob over the Listen key
        private TextLabel volumeText;
        private Segmented unitChoice;      // these six are moved by the API too (MainForm.Api.cs)
        private Segmented weatherChoice;
        private Segmented radioHeatChoice;
        private TickLabel messageSoundTick;
        private TickLabel messageFlashTick;
        private TickLabel softenTick;

        // Places one line of a group at x, y in a column so wide; says how tall it came out.
        private delegate int SettingLine(int x, int y, int width);

        private sealed class SettingGroup
        {
            public LegendStrip Strip;
            public readonly List<SettingLine> Lines = new List<SettingLine>();
        }

        // The rules under the lines and between the columns, as placed last.
        private readonly List<KeyValuePair<Rectangle, Color>> settingsRules = new List<KeyValuePair<Rectangle, Color>>();

        private int SettingHigh { get { return S(34); } }     // a line, as a row of the lists
        private int SettingPad { get { return S(18); } }      // in from the column's edge, under the strip's mark
        private int SettingName { get { return S(104); } }    // the names, before the settings
        private int SettingWords { get { return SettingHigh - Theme.EdgeWidth; } }   // words on a line: down to the rule under it, not over it

        private Panel BuildSettingsPage()
        {
            settingsPage = NewPage();
            settingsPage.Padding = new Padding(S(10));
            settingsTips = new ToolTip();
            Card card = FillCard();
            settingsArea = new ScrollArea { Dock = DockStyle.Fill, BackColor = Theme.Surface, FullWidthWhenItFits = true };
            settingsArea.Content.BackColor = Theme.Surface;
            settingsArea.Content.Paint += (s, e) =>
            {
                foreach (KeyValuePair<Rectangle, Color> rule in settingsRules)
                {
                    Theme.Fill(e.Graphics, rule.Value, rule.Key);
                }
            };

            // The bar: the data folder, and the two keys.
            var bar = new Panel { Dock = DockStyle.Top, Height = StripHigh + Theme.EdgeWidth, BackColor = Theme.Legend };
            bar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, bar.Height - Theme.EdgeWidth, bar.Width);
            TextLabel folderName = Words.Line("Data folder", Theme.SmallBold, Theme.Text);
            folderName.Width = Theme.Measure(folderName.Text, Theme.SmallBold).Width + S(4);
            TextLabel folderPath = Words.Line(Program.DataFolder, Theme.Small, Theme.TextSoft);
            settingsTips.SetToolTip(folderPath, "Where this program keeps what it hears:\n" + Program.DataFolder);
            var open = new FlatButton { Text = "Open the folder", Icon = Glyph.Folder, Height = StripKey, Compact = true };
            open.FitWidth();
            open.Click += (s, e) => OpenDataFolder();
            var detailsKey = new FlatButton { Text = "Details", Icon = Glyph.Pulse, Height = StripKey, Compact = true };
            detailsKey.FitWidth();
            detailsKey.Click += (s, e) => OpenDetails();
            settingsTips.SetToolTip(detailsKey, "What this program and the radio have done, line by line,\nto copy into an e-mail when asking for help");
            bar.Resize += (s, e) =>
            {
                int pad = StripPad, y = (StripHigh - StripKey) / 2;
                detailsKey.Location = new Point(bar.Width - pad - detailsKey.Width, y);
                open.Location = new Point(detailsKey.Left - S(6) - open.Width, y);
                folderName.SetBounds(pad, y, folderName.Width, StripKey);
                folderPath.SetBounds(folderName.Right + S(8), y, Math.Max(0, open.Left - S(16) - folderName.Right - S(8)), StripKey);
            };
            bar.Controls.Add(folderName);
            bar.Controls.Add(folderPath);
            bar.Controls.Add(open);
            bar.Controls.Add(detailsKey);

            // Distance and temperature: three choices, each on its own
            SettingGroup units = SettingsGroup("Distance and temp");
            unitChoice = new Segmented { Compact = true, AccessibleName = "Distance" };
            unitChoice.SetChoices(new[] { "Miles, mph, feet", "Kilometres, km/h, metres" }, settings.Metric ? 1 : 0);
            unitChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.Metric = unitChoice.SelectedIndex == 1;
                SaveSettings();
                RefreshEverything();
            };
            weatherChoice = new Segmented { Compact = true, AccessibleName = "Weather temperature" };
            weatherChoice.SetChoices(new[] { "Fahrenheit, \u00B0F", "Celsius, \u00B0C" }, settings.WeatherCelsius ? 1 : 0);
            weatherChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.WeatherCelsius = weatherChoice.SelectedIndex == 1;
                SaveSettings();
                RefreshEverything();
            };
            radioHeatChoice = new Segmented { Compact = true, AccessibleName = "Radio temperature" };
            radioHeatChoice.SetChoices(new[] { "Fahrenheit, \u00B0F", "Celsius, \u00B0C" }, settings.RadioCelsius ? 1 : 0);
            radioHeatChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.RadioCelsius = radioHeatChoice.SelectedIndex == 1;
                SaveSettings();
                header.SetCelsius(settings.RadioCelsius);
            };
            AddSettings(unitChoice, weatherChoice, radioHeatChoice);
            units.Lines.Add(NamedLine("Distance", (x, y, right) => Middle(unitChoice, x, y)));
            units.Lines.Add(NamedLine("Weather", (x, y, right) => Middle(weatherChoice, x, y)));
            units.Lines.Add(NamedLine("Radio", (x, y, right) => Middle(radioHeatChoice, x, y)));
            units.Lines.Add(NoteLine("Weather: the temperature weather stations report. Radio: the radio's own temperature, at the right of the display above."));

            // This station's place
            SettingGroup place = SettingsGroup("Station location");
            radioPlace = Words.Line("", Theme.Body, Theme.Text);
            typedPlace = new InputBox
            {
                Cue = "33.4484, -112.0740",
                Text = settings.HasMyLocation ? Geo.FormatLatLon(settings.MyLatitude, settings.MyLongitude) : "",
                AccessibleName = "This station's latitude and longitude",
                Height = StripKey,
            };
            var usePlace = new FlatButton { Text = "Use this", Height = StripKey, Compact = true };
            usePlace.FitWidth();
            usePlace.Click += (s, e) => UseTypedPlace();
            var clearPlace = new FlatButton { Text = "Clear", Height = StripKey, Compact = true, AccessibleName = "Clear the place typed: the radio's own is used" };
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
            AddSettings(radioPlace, typedPlace, usePlace, clearPlace);
            place.Lines.Add(NamedLine("In use", (x, y, right) => radioPlace.SetBounds(x, y, Math.Max(0, right - x), SettingWords)));
            place.Lines.Add(NamedLine("Type it", (x, y, right) =>
            {
                int keys = S(8) + usePlace.Width + S(6) + clearPlace.Width;
                typedPlace.Width = Math.Max(S(120), Math.Min(S(240), right - x - keys));
                Middle(typedPlace, x, y);
                Middle(usePlace, typedPlace.Right + S(8), y);
                Middle(clearPlace, usePlace.Right + S(6), y);
            }));
            place.Lines.Add(NoteLine("For distances and directions. Latitude and longitude in degrees, for example 33.4484, -112.0740 or 33.4484 N 112.0740 W."));

            // This station: its callsign, SSID and DMR ID (MainForm.Station.cs)
            SettingGroup station = BuildStationGroup();

            // Messages
            SettingGroup alerts = SettingsGroup("When a message for you arrives");
            var sound = messageSoundTick = new TickLabel { Text = "Play a sound", Font = Theme.Body, Checked = settings.SoundOnMessage };
            sound.FitWidth();
            sound.CheckedChanged += (s, e) =>
            {
                settings.SoundOnMessage = sound.Checked;
                SaveSettings();
            };
            var flash = messageFlashTick = new TickLabel { Text = "Flash this program's button on the taskbar", Font = Theme.Body, Checked = settings.FlashOnMessage };
            flash.FitWidth();
            flash.CheckedChanged += (s, e) =>
            {
                settings.FlashOnMessage = flash.Checked;
                SaveSettings();
            };
            AddSettings(sound, flash);
            alerts.Lines.Add(TickLine(sound));
            alerts.Lines.Add(TickLine(flash));

            // The radio's sound
            SettingGroup listen = SettingsGroup("Volume");
            listenSwitch = new TickLabel { Text = "Play what the radio hears", Font = Theme.Body, Checked = settings.Listen };
            listenSwitch.FitWidth();
            listenSwitch.CheckedChanged += (s, e) =>
            {
                if (listenSwitch.Checked != settings.Listen)
                {
                    SetListening(listenSwitch.Checked);
                }
            };
            var volume = new Slider { AccessibleName = "Volume of the radio's sound", Height = StripKey };
            volumeSlider = volume;
            volume.SetRange(0, SoundShaper.VolumeMax);
            volume.Follow(settings.Volume);
            volume.ValueChanged += (s, e) => SetVolume(volume.Value);
            volumeText = Words.Line(VolumeWord(settings.Volume), Theme.BodyBold, Theme.Text);
            volumeText.Width = Theme.Measure("10", Theme.BodyBold).Width + S(8);
            var soften = softenTick = new TickLabel { Text = "Soften FM sound (takes the treble down)", Font = Theme.Body, Checked = settings.SoftenFm };
            soften.FitWidth();
            soften.CheckedChanged += (s, e) =>
            {
                settings.SoftenFm = soften.Checked;
                SoundChanged();
            };
            settingsTips.SetToolTip(soften, "If FM voices sound dull, take this tick off.");
            AddSettings(listenSwitch, volume, volumeText, soften);
            listen.Lines.Add(TickLine(listenSwitch));
            listen.Lines.Add(NamedLine("Volume", (x, y, right) =>
            {
                volume.Width = Math.Max(S(120), Math.Min(S(260), right - x - S(10) - volumeText.Width));
                Middle(volume, x, y);
                volumeText.SetBounds(volume.Right + S(10), y, volumeText.Width, SettingWords);
            }));
            listen.Lines.Add(TickLine(soften));
            listen.Lines.Add(NoteLine("The same as the Listen key beside the display and the knob over it. The radio's own speaker plays as before. " +
                                      "It needs firmware " + Connection.FirmwareForSound + "."));

            // Talking on the radio from this PC (MainForm.Talk.cs)
            SettingGroup talk = BuildTalkGroup();

            // The PTT latch and the radio's time-out timer (MainForm.Transmit.cs)
            SettingGroup transmit = BuildTransmitGroup();

            // Control from other programs (MainForm.Api.cs)
            SettingGroup api = BuildApiGroup();

            // DMR: the callers' names (MainForm.Dmr.cs)
            SettingGroup dmr = BuildDmrGroup();

            // The radio's power (MainForm.Power.cs)
            SettingGroup power = BuildPowerGroup();

            // Two columns in a wide window, one in a narrow one.
            var leftColumn = new List<SettingGroup> { station, place, units, power, alerts, dmr };
            var rightColumn = new List<SettingGroup> { listen, talk, transmit, api };
            var all = new List<SettingGroup>(leftColumn);
            all.AddRange(rightColumn);
            settingsArea.Arrange = width =>
            {
                settingsRules.Clear();
                int bottom;
                if (width >= S(900))
                {
                    int half = width / 2, edge = Theme.EdgeWidth;
                    bottom = Math.Max(StackGroups(leftColumn, 0, half), StackGroups(rightColumn, half + edge, width - half - edge));
                    bottom = Math.Max(bottom, settingsArea.ClientSize.Height);
                    settingsRules.Add(new KeyValuePair<Rectangle, Color>(new Rectangle(half, 0, edge, bottom), Theme.LineStrong));
                }
                else
                {
                    bottom = Math.Max(StackGroups(all, 0, width), settingsArea.ClientSize.Height);
                }
                settingsArea.Content.Invalidate();
                return bottom;
            };
            settingsArea.FollowFocus();
            card.Controls.Add(settingsArea);
            card.Controls.Add(bar);
            settingsPage.Controls.Add(card);
            return settingsPage;
        }

        private void OpenDataFolder()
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
        }

        // A group: the strip that names it, and its lines under it.
        private SettingGroup SettingsGroup(string title)
        {
            var group = new SettingGroup { Strip = new LegendStrip { Text = title, Dock = DockStyle.None } };
            settingsArea.Content.Controls.Add(group.Strip);
            return group;
        }

        private void AddSettings(params Control[] controls)
        {
            settingsArea.Content.Controls.AddRange(controls);
        }

        // One group under the other from the top, in a column; returns where the last ends.
        private int StackGroups(List<SettingGroup> groups, int x, int width)
        {
            int y = 0, edge = Theme.EdgeWidth;
            foreach (SettingGroup group in groups)
            {
                group.Strip.SetBounds(x, y, width, LegendStrip.High);
                y += LegendStrip.High;
                for (int i = 0; i < group.Lines.Count; i++)
                {
                    y += group.Lines[i](x, y, width);
                    // A light rule between lines; a dark one closes the group.
                    Color rule = (i == group.Lines.Count - 1) ? Theme.LineStrong : Theme.Line;
                    settingsRules.Add(new KeyValuePair<Rectangle, Color>(new Rectangle(x, y - edge, width, edge), rule));
                }
            }
            return y;
        }

        // Up and down, in the middle of a line.
        private void Middle(Control c, int x, int y)
        {
            c.Location = new Point(x, y + (SettingHigh - c.Height) / 2);
        }

        // A line with its name at the left; place puts the rest from x (where
        // the settings start) to right.
        private SettingLine NamedLine(string name, Action<int, int, int> place)
        {
            TextLabel label = Words.Line(name, Theme.Body, Theme.Text);
            settingsArea.Content.Controls.Add(label);
            return (x, y, width) =>
            {
                label.SetBounds(x + SettingPad, y, SettingName, SettingWords);
                place(x + SettingPad + SettingName + S(8), y, x + width - SettingPad);
                return SettingHigh;
            };
        }

        // A line that is a tick box and what it means.
        private SettingLine TickLine(TickLabel tick)
        {
            return (x, y, width) =>
            {
                Middle(tick, x + SettingPad, y);
                return SettingHigh;
            };
        }

        // Smaller, quieter words at the end of a group: what it means.
        private SettingLine NoteLine(string text)
        {
            TextLabel note = Words.Wrapping(text, Theme.Small, Theme.TextMuted, S(400));
            settingsArea.Content.Controls.Add(note);
            return (x, y, width) =>
            {
                note.Widest = Math.Max(S(100), width - SettingPad * 2);
                note.Location = new Point(x + SettingPad, y + S(8));
                return note.Height + S(16);
            };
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

        // Once a second, with the rest: the place in use, and where it comes from.
        private void UpdateSettingsPlace()
        {
            if (radioPlace == null)
            {
                return;
            }
            RadioStatus radio = ConnectedRadio();
            string text, tip = null;
            if (settings.HasMyLocation)
            {
                text = Geo.FormatLatLon(settings.MyLatitude, settings.MyLongitude) + ", typed below";
                if (radio != null && radio.HasLocation)
                {
                    tip = "The radio's own, " + Geo.FormatLatLon(radio.Latitude, radio.Longitude) + ", is not used. Clear goes back to it.";
                }
            }
            else if (radio != null && radio.HasLocation)
            {
                text = Geo.FormatLatLon(radio.Latitude, radio.Longitude) + ", from the radio";
            }
            else if (radio != null && radio.KnowsChannels)
            {
                text = "None: the radio does not know its location";
            }
            else if (radio != null)
            {
                text = "None: the radio's firmware is too old to say";
                tip = "KD7YCX Edition 1.2 or later says where the radio is.";
            }
            else
            {
                text = "The radio's, when it is connected and has one";
            }
            if (radioPlace.Text != text)
            {
                radioPlace.Text = text;
                settingsTips.SetToolTip(radioPlace, tip);
            }
        }

        // A unit or this station's place changed: every distance and every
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
