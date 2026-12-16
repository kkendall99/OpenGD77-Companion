// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Pictures page: SSTV (core/Sstv.cs), pictures sent as sound on FM.
// One strip over the page: Receive (a tick box: the radio's sound is looked
// at for pictures), what is happening, the mode a picture is sent in, a tick
// box for this station's callsign on it, Send a picture, Stop, and the
// folder; a narrow window puts the sending on a second row. Under it the
// picture, as large as fits: the one coming in, the one going out, or the one
// picked in the list beside it, which holds every picture received, newest
// first. A picture received is saved as a PNG in Pictures\ in the data folder,
// its name saying when (UTC), the mode, the frequency and the channel; one
// that stopped part way is kept if an eighth of it came, and says "part".
//
// Sending goes through the same PTT as the band's key (core/Talk.cs): the
// picture, cut to the mode's shape, is made into sound and sent as a sound
// file is. The radio's time-out timer still applies: the mode's length is
// in its menu.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private enum PictureColumn { When, Mode, Channel, Frequency, Delete }

        internal const string PicturesFolderName = "Pictures";

        private sealed class SavedPicture
        {
            public string File;
            public DateTime WhenUtc;
            public string Mode = "";
            public long FrequencyHz;
            public string Channel = "";
            public bool Part;
        }

        private Panel picturesPage;
        private Panel picturesBar;
        private TickLabel receiveTick;
        private TextLabel pictureStatus;
        private TextLabel sendModeLabel;
        private ChoiceButton sendModeChoice;
        private TickLabel callsignTick;
        private FlatButton sendPictureKey;
        private FlatButton stopPictureKey;
        private FlatButton picturesFolderKey;
        private int picturesRule = -1;
        private bool picturesTwoRows;
        private PictureView pictureView;
        private DataList picturesList;
        private List<SavedPicture> pictureRows = new List<SavedPicture>();
        private string picturesFolder;
        private string pictureOpenFolder;    // where the last picture sent was chosen from

        // Sending.
        private bool pictureSending;
        private bool pictureSendSeenHeld;
        private int pictureSendPresses;
        private long pictureSendOnAirAt;
        private SstvMode pictureSendMode;
        private Bitmap pictureSent;

        // Receiving.
        private int[] pictureLivePixels;     // the array the live bitmap was made from
        private Bitmap pictureLive;
        private Bitmap pictureShown;         // the one picked in the list, read from its file
        private string pictureShownFile;

        private Panel BuildPicturesPage()
        {
            picturesPage = NewPage();
            picturesPage.Padding = new Padding(S(10));
            picturesFolder = Path.Combine(Program.DataFolder, PicturesFolderName);
            var tips = new ToolTip();

            picturesBar = new Panel { Dock = DockStyle.Top, Height = StripHigh, BackColor = Theme.Legend };
            receiveTick = new TickLabel { Text = "Receive", Checked = settings.PicturesReceive };
            receiveTick.FitWidth();
            receiveTick.CheckedChanged += (s, e) => OnReceivePicturesChanged();
            tips.SetToolTip(receiveTick, "Look for SSTV pictures in what the radio hears.\nThe radio's squelch must open for them: set it so that it does.");
            pictureStatus = Words.Line("", Theme.Small, Theme.TextSoft);

            sendModeLabel = Words.Line("Send in", Theme.SmallBold, Theme.Text);
            sendModeLabel.Width = Theme.Measure(sendModeLabel.Text, Theme.SmallBold).Width + S(4);
            sendModeChoice = new ChoiceButton { AccessibleName = "The SSTV mode a picture is sent in", Compact = true };
            var modeNames = new string[SstvMode.All.Length];
            int modeAt = 0;
            for (int i = 0; i < modeNames.Length; i++)
            {
                SstvMode m = SstvMode.All[i];
                modeNames[i] = m.Name + " (" + ((int)Math.Ceiling(m.Seconds)).ToString(CultureInfo.InvariantCulture) + " s)";
                if (m.Name == settings.PictureMode)
                {
                    modeAt = i;
                }
            }
            sendModeChoice.SetChoices(modeNames, modeAt);
            sendModeChoice.SelectedIndexChanged += (s, e) =>
            {
                settings.PictureMode = SstvMode.All[Math.Max(0, sendModeChoice.SelectedIndex)].Name;
                SaveSettings();
            };
            tips.SetToolTip(sendModeLabel, "The SSTV mode a picture is sent in, and how long it is on the air.\n" +
                                           "Robot 36 is the shortest and the most used on FM. The radio's time-out timer must be longer.");
            callsignTick = new TickLabel { Text = "Callsign", Checked = settings.PictureCallsign };
            callsignTick.FitWidth();
            callsignTick.CheckedChanged += (s, e) =>
            {
                settings.PictureCallsign = callsignTick.Checked;
                SaveSettings();
            };
            tips.SetToolTip(callsignTick, "Put this station's callsign, as the radio has it, in the top corner of a picture sent.");
            sendPictureKey = new FlatButton { Text = "Send a picture", Icon = Glyph.Send, Kind = ButtonKind.Primary, Height = StripKey, Compact = true };
            sendPictureKey.FitWidth();
            sendPictureKey.Click += (s, e) => OnSendPicturePressed();
            tips.SetToolTip(sendPictureKey, "Choose a picture and send it on the radio's channel, now.");
            stopPictureKey = new FlatButton { Text = "Stop", Icon = Glyph.Close, Height = StripKey, Compact = true, Enabled = false };
            stopPictureKey.FitWidth();
            stopPictureKey.Click += (s, e) => OnStopPicturePressed();
            tips.SetToolTip(stopPictureKey, "Stop the picture going out, or the one coming in (what has come is kept).");
            picturesFolderKey = new FlatButton { Text = "Open the folder", Icon = Glyph.Folder, Height = StripKey, Compact = true };
            picturesFolderKey.FitWidth();
            picturesFolderKey.Click += (s, e) => OpenPicturesFolder(null);

            picturesBar.Resize += (s, e) => PlacePicturesBar();
            picturesBar.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                if (picturesRule >= 0)
                {
                    Theme.Fill(g, Theme.LineStrong, new Rectangle(picturesRule, (StripHigh - StripKey) / 2, Theme.EdgeWidth, StripKey));
                }
                if (picturesTwoRows)
                {
                    Theme.Hairline(g, Theme.Line, 0, StripHigh, picturesBar.Width);
                }
                Theme.Hairline(g, Theme.LineStrong, 0, picturesBar.Height - Theme.EdgeWidth, picturesBar.Width);
            };
            picturesBar.Controls.Add(receiveTick);
            picturesBar.Controls.Add(pictureStatus);
            picturesBar.Controls.Add(sendModeLabel);
            picturesBar.Controls.Add(sendModeChoice);
            picturesBar.Controls.Add(callsignTick);
            picturesBar.Controls.Add(sendPictureKey);
            picturesBar.Controls.Add(stopPictureKey);
            picturesBar.Controls.Add(picturesFolderKey);

            picturesList = new DataList
            {
                Dock = DockStyle.Right,
                AccessibleName = "Pictures received",
                EmptyGlyph = Glyph.Picture,
                EmptyText = "No pictures yet. Tick Receive, and each SSTV picture the radio hears is kept here.",
                RowHeight = S(34),
            };
            picturesList.Add("When", S(150)).Keep = true;
            picturesList.Add("Mode", S(110));
            picturesList.Add("Channel", S(110), fill: true).Keep = true;
            picturesList.Add("Frequency", S(140));
            ListColumn delete = picturesList.Add("Delete", S(80));
            delete.Keep = delete.Button = true;
            delete.Tip = "Delete this picture";
            picturesList.CellAt = PictureCell;
            picturesList.CellClicked += (row, column) =>
            {
                if (column == (int)PictureColumn.Delete)
                {
                    DeletePicture(PictureAt(row));
                }
            };
            picturesList.SelectedIndexChanged += (s, e) => ShowPickedPicture();
            picturesList.RowActivated += row => OpenPicture(PictureAt(row));
            picturesList.RowDelete += row => DeletePicture(PictureAt(row));
            ContextMenuStrip menu = Menus.Make();
            Menus.Add(menu, "Open it", () => OpenPicture(PictureAt(picturesList.SelectedIndex)));
            Menus.Add(menu, "Show the file in its folder", () => OpenPicturesFolder(PictureAt(picturesList.SelectedIndex)));
            Menus.Add(menu, "Delete it", () => DeletePicture(PictureAt(picturesList.SelectedIndex)));
            menu.Opening += (s, e) => e.Cancel = PictureAt(picturesList.SelectedIndex) == null;
            picturesList.ContextMenuStrip = menu;

            pictureView = new PictureView { Dock = DockStyle.Fill };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
            body.Controls.Add(pictureView);
            body.Controls.Add(picturesList);
            body.Resize += (s, e) => picturesList.Width = Math.Max(S(420), Math.Min(S(680), body.Width / 2));

            Card card = FillCard();
            card.Controls.Add(body);
            card.Controls.Add(picturesBar);
            TabOrder(receiveTick, sendModeChoice, callsignTick, sendPictureKey, stopPictureKey, picturesFolderKey, picturesList);
            picturesPage.Controls.Add(card);
            pageFocus[picturesPage] = picturesList;

            LoadPictures(null);
            return picturesPage;
        }

        private void PlacePicturesBar()
        {
            if (picturesBar == null)
            {
                return;
            }
            int pad = StripPad, high = StripKey, gap = S(16);
            int sending = sendModeLabel.Width + S(6) + sendModeChoice.Width + gap + callsignTick.Width + gap
                        + sendPictureKey.Width + S(6) + stopPictureKey.Width;
            int left = receiveTick.Width;
            bool twoRows = pad + left + S(12) + S(240) + gap * 2 + sending + gap + picturesFolderKey.Width + pad > picturesBar.Width;
            int want = StripHigh * (twoRows ? 2 : 1) + Theme.EdgeWidth;
            picturesTwoRows = twoRows;
            if (picturesBar.Height != want)
            {
                picturesBar.Height = want; // placed again by the Resize this raises
                return;
            }
            int y = (StripHigh - high) / 2;
            receiveTick.SetBounds(pad, y, receiveTick.Width, high);
            picturesFolderKey.Location = new Point(picturesBar.Width - pad - picturesFolderKey.Width, y);
            int x, rowY;
            if (twoRows)
            {
                picturesRule = -1;
                x = pad;
                rowY = StripHigh + y;
                pictureStatus.SetBounds(receiveTick.Right + S(12), y, Math.Max(0, picturesFolderKey.Left - receiveTick.Right - S(24)), high);
            }
            else
            {
                picturesRule = picturesFolderKey.Left - gap;
                x = picturesRule - gap - sending;
                rowY = y;
                pictureStatus.SetBounds(receiveTick.Right + S(12), y, Math.Max(0, x - receiveTick.Right - S(12) - gap), high);
            }
            sendModeLabel.SetBounds(x, rowY, sendModeLabel.Width, high);
            sendModeChoice.Location = new Point(sendModeLabel.Right + S(6), rowY);
            callsignTick.SetBounds(sendModeChoice.Right + gap, rowY, callsignTick.Width, high);
            sendPictureKey.Location = new Point(callsignTick.Right + gap, rowY);
            stopPictureKey.Location = new Point(sendPictureKey.Right + S(6), rowY);
            picturesBar.Invalidate();
        }

        // ------------------------------------------------------------------
        // The list

        private SavedPicture PictureAt(int row)
        {
            return (row >= 0 && row < pictureRows.Count) ? pictureRows[row] : null;
        }

        private Cell PictureCell(int row, int column)
        {
            SavedPicture p = PictureAt(row);
            if (p == null)
            {
                return default(Cell);
            }
            switch ((PictureColumn)column)
            {
                case PictureColumn.When:
                    return new Cell { Text = WhenText(p.WhenUtc) };
                case PictureColumn.Mode:
                    return new Cell { Text = p.Mode + (p.Part ? " (part)" : ""), Soft = true };
                case PictureColumn.Channel:
                    return new Cell { Text = (p.Channel.Length > 0) ? p.Channel : "Unknown", Bold = true, Chip = Glyph.Picture, ChipTone = Tone.Grey, Bare = true };
                case PictureColumn.Frequency:
                    return new Cell { Text = (p.FrequencyHz > 0) ? Recording.FrequencyText(p.FrequencyHz) + " MHz" : "", Soft = true };
                case PictureColumn.Delete:
                    return new Cell { Chip = Glyph.Trash, Bare = true };
            }
            return default(Cell);
        }

        // The pictures in the folder, newest first; pick names the one to pick.
        private void LoadPictures(string pick)
        {
            var rows = new List<SavedPicture>();
            try
            {
                if (Directory.Exists(picturesFolder))
                {
                    foreach (string path in Directory.GetFiles(picturesFolder, "*.png"))
                    {
                        rows.Add(ParsePictureName(path));
                    }
                }
            }
            catch (Exception e)
            {
                AddDetail("The pictures could not be listed: " + e.Message);
            }
            rows.Sort((a, b) => b.WhenUtc.CompareTo(a.WhenUtc));
            pictureRows = rows;
            picturesList.RowCount = rows.Count;
            int at = (pick == null) ? (rows.Count > 0 ? 0 : -1) : rows.FindIndex(r => r.File == pick);
            picturesList.SelectedIndex = at;
            picturesList.Reload();
            ShowPickedPicture();
        }

        // "2026-12-08 16.30.12, Martin 1, 145500000, Simplex 1[, part].png"
        private static SavedPicture ParsePictureName(string path)
        {
            var p = new SavedPicture { File = Path.GetFileName(path) };
            string[] parts = Path.GetFileNameWithoutExtension(path).Split(new[] { ", " }, StringSplitOptions.None);
            DateTime when;
            if (parts.Length >= 4 && DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture,
                                                              DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when))
            {
                p.WhenUtc = when;
                p.Mode = parts[1];
                long hz;
                long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out hz);
                p.FrequencyHz = hz;
                p.Channel = parts[3];
                p.Part = parts.Length >= 5 && parts[4] == "part";
            }
            else
            {
                try
                {
                    p.WhenUtc = File.GetLastWriteTimeUtc(path);
                }
                catch (IOException)
                {
                    p.WhenUtc = DateTime.MinValue;
                }
            }
            return p;
        }

        private void ShowPickedPicture()
        {
            SavedPicture p = PictureAt(picturesList.SelectedIndex);
            string file = (p == null) ? null : p.File;
            if (file != pictureShownFile)
            {
                pictureShownFile = file;
                pictureShown?.Dispose();
                pictureShown = null;
                if (file != null)
                {
                    try
                    {
                        // Read whole and let go of, so that the file can be deleted while shown.
                        using (var stream = new MemoryStream(File.ReadAllBytes(Path.Combine(picturesFolder, file))))
                        using (var img = Image.FromStream(stream))
                        {
                            pictureShown = new Bitmap(img);
                        }
                    }
                    catch (Exception e)
                    {
                        AddDetail("The picture " + file + " could not be read: " + e.Message);
                    }
                }
            }
            ShowPictureNow();
        }

        // The picture view: what goes out, else what comes in, else what is picked.
        private void ShowPictureNow()
        {
            if (pictureView == null)
            {
                return;
            }
            if (pictureSending && pictureSent != null)
            {
                pictureView.Show(pictureSent, "Sending, " + pictureSendMode.Name);
            }
            else if (pictureLive != null)
            {
                pictureView.Show(pictureLive, null);
            }
            else
            {
                SavedPicture p = PictureAt(picturesList.SelectedIndex);
                pictureView.Show(pictureShown, null);
                pictureView.EmptyWords = (pictureRows.Count == 0) ? "Pictures received show here." : "Pick a picture in the list.";
                if (p == null)
                {
                    pictureView.Invalidate();
                }
            }
        }

        private void OpenPicture(SavedPicture p)
        {
            if (p == null)
            {
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(picturesFolder, p.File)) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "It could not be opened: " + ex.Message, "Not opened", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OpenPicturesFolder(SavedPicture p)
        {
            try
            {
                Directory.CreateDirectory(picturesFolder);
                if (p != null)
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + Path.Combine(picturesFolder, p.File) + "\"") { UseShellExecute = true });
                }
                else
                {
                    Process.Start(new ProcessStartInfo(picturesFolder) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "It could not be opened: " + ex.Message, "Not opened", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void DeletePicture(SavedPicture p)
        {
            if (p == null)
            {
                return;
            }
            string text = "Delete the picture of " + ((p.Channel.Length > 0) ? p.Channel : "the radio") + " from " + WhenText(p.WhenUtc).Trim() + "?";
            if (MessageBox.Show(this, text, "Delete picture", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            try
            {
                File.Delete(Path.Combine(picturesFolder, p.File));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "It could not be deleted: " + ex.Message, "Not deleted", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int at = pictureRows.IndexOf(p);
            LoadPictures(null);
            if (pictureRows.Count > 0)
            {
                picturesList.SelectedIndex = Math.Min(Math.Max(0, at), pictureRows.Count - 1);
            }
        }

        // ------------------------------------------------------------------
        // Receiving

        private void OnReceivePicturesChanged()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            if (receiveTick.Checked && connected && !s.Radio.KnowsSound)
            {
                SayScan("Receiving pictures needs newer firmware on the radio: " + Connection.FirmwareForSound + ".");
            }
            settings.PicturesReceive = receiveTick.Checked;
            SaveSettings();
            worker?.Pictures(settings.PicturesReceive);
            AddDetail(settings.PicturesReceive ? "Pictures: looking for SSTV pictures in what the radio hears." : "Pictures: no longer looking for SSTV pictures.");
        }

        private void OnPictureReceived(SstvPicture p, HeardOn on)
        {
            if (p.Rows < Math.Max(16, p.Height / 8))
            {
                AddDetail("Pictures: an SSTV picture began (" + p.Mode.Name + ") but too little of it came to keep.");
                return;
            }
            string channel = on.Known ? ((on.Channel.Length > 0) ? on.Channel : "VFO") : "";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                channel = channel.Replace(c, ' ');
            }
            channel = channel.Replace(',', ' ').Trim();
            string name = p.When.ToUniversalTime().ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ", " + p.Mode.Name + ", "
                        + on.FrequencyHz.ToString(CultureInfo.InvariantCulture) + ", " + channel + (p.Complete ? "" : ", part") + ".png";
            try
            {
                Directory.CreateDirectory(picturesFolder);
                using (Bitmap b = ToBitmap(p.Pixels, p.Width, p.Height))
                {
                    b.Save(Path.Combine(picturesFolder, name), ImageFormat.Png);
                }
            }
            catch (Exception e)
            {
                AddDetail("Pictures: a picture came (" + p.Mode.Name + ") but could not be saved: " + e.Message);
                return;
            }
            AddDetail("Pictures: " + p.Mode.Name + " received" + (p.Complete ? "" : ", " + p.Rows + " rows of " + p.Height) + ", saved as " + name + ".");
            pictureLive?.Dispose();
            pictureLive = null;
            pictureLivePixels = null;
            LoadPictures(name);
            ApiPictureSaved(name);
        }

        // Twenty-five times a second: the strip and the view follow the link.
        private void ShowPictures(LinkSnapshot s, bool connected)
        {
            if (picturesBar == null)
            {
                return;
            }

            // The picture coming in.
            if (s != null && s.PictureMode != null && s.PicturePixels != null)
            {
                if (!ReferenceEquals(s.PicturePixels, pictureLivePixels))
                {
                    pictureLivePixels = s.PicturePixels;
                    Bitmap was = pictureLive;
                    pictureLive = ToBitmap(s.PicturePixels, s.PictureMode.Width, s.PictureMode.Height);
                    ShowPictureNow();
                    was?.Dispose();
                }
            }
            else if (pictureLive != null && (s == null || s.PictureMode == null))
            {
                // Ended without a picture to keep (or kept: OnPictureReceived has already let it go).
                pictureLive.Dispose();
                pictureLive = null;
                pictureLivePixels = null;
                ShowPictureNow();
            }

            // The picture going out.
            if (pictureSending && s != null && s.TalkPresses >= pictureSendPresses)
            {
                if (s.TalkHeld)
                {
                    pictureSendSeenHeld = true;
                    if (s.TalkOnAir && pictureSendOnAirAt == 0)
                    {
                        pictureSendOnAirAt = Clock.Now;
                    }
                }
                else if (pictureSendSeenHeld || s.TalkProblem != null)
                {
                    pictureSending = false;
                    if (s.TalkProblem == null)
                    {
                        AddDetail("Pictures: sent in " + pictureSendMode.Name + ".");
                    }
                    ShowPictureNow();
                }
            }

            string text;
            Color color = Theme.TextSoft;
            if (pictureSending)
            {
                if (pictureSendOnAirAt != 0)
                {
                    int done = (int)((Clock.Now - pictureSendOnAirAt) / 1000);
                    int all = (int)Math.Ceiling(pictureSendMode.Seconds);
                    text = "Sending in " + pictureSendMode.Name + ": " + Math.Min(done, all) + " of " + all + " seconds";
                }
                else
                {
                    text = "Asking the radio to transmit...";
                }
                color = Theme.GreenInk;
            }
            else if (s != null && s.PictureMode != null)
            {
                text = "Receiving " + s.PictureMode.Name + ": row " + s.PictureRows + " of " + s.PictureMode.Height;
                color = Theme.GreenInk;
            }
            else if (!settings.PicturesReceive)
            {
                text = "Receive is off";
            }
            else if (!connected)
            {
                text = "Waiting for the radio";
            }
            else if (!s.Radio.KnowsSound)
            {
                text = "Needs newer firmware: " + Connection.FirmwareForSound;
                color = Theme.AmberInk;
            }
            else
            {
                text = "Waiting for a picture";
            }
            if (pictureStatus.Text != text || pictureStatus.ForeColor != color)
            {
                pictureStatus.Text = text;
                pictureStatus.ForeColor = color;
            }
            bool stop = pictureSending || (s != null && s.PictureMode != null);
            if (stopPictureKey.Enabled != stop)
            {
                stopPictureKey.Enabled = stop;
            }
            bool send = !pictureSending;
            if (sendPictureKey.Enabled != send)
            {
                sendPictureKey.Enabled = send;
            }
        }

        private void OnStopPicturePressed()
        {
            if (pictureSending)
            {
                worker?.TalkRelease();
                AddDetail("Pictures: the picture going out was stopped.");
            }
            else
            {
                worker?.StopPicture();
            }
        }

        // ------------------------------------------------------------------
        // Sending

        private void OnSendPicturePressed()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                SayScan("The radio is not connected.");
                return;
            }
            if (!s.Radio.KnowsPtt)
            {
                SayScan("Sending a picture needs newer firmware on the radio: " + Connection.FirmwareForPtt + ".");
                return;
            }
            string path;
            using (var dialog = new OpenFileDialog
            {
                Title = "Choose a picture to send",
                Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif|All files|*.*",
                InitialDirectory = pictureOpenFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                path = dialog.FileName;
            }
            pictureOpenFolder = Path.GetDirectoryName(path);
            SendPictureFile(path);
        }

        // The picture in that file, made ready and sent now.
        private void SendPictureFile(string path)
        {
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
                SayScan("That picture could not be read: " + e.Message);
                return;
            }
            string problem = SendPictureData(data, Path.GetFileName(path), SstvMode.All[Math.Max(0, sendModeChoice.SelectedIndex)]);
            if (problem != null)
            {
                SayScan(problem);
            }
        }

        // A picture's file as it is (JPEG, PNG, BMP, GIF), made ready and sent
        // now in that mode: null when it went to the radio, or why not. Also
        // the API's (MainForm.Api.cs).
        private string SendPictureData(byte[] data, string name, SstvMode mode)
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            if (s == null || s.Radio == null)
            {
                return "The radio is not connected.";
            }
            // The radio's own time-out timer would cut a longer picture off part way.
            if (s.Radio.KnowsTimeOut && s.Radio.TimeOutSeconds > 0 && mode.Seconds + 2 > s.Radio.TimeOutSeconds)
            {
                return mode.Name + " takes " + ((int)Math.Ceiling(mode.Seconds)).ToString(CultureInfo.InvariantCulture) + " seconds, and the radio's time-out timer ends a transmission after " +
                       TimeOutWord(s.Radio.TimeOutSeconds) + ". Pick a shorter mode, or a longer time-out on the Settings page.";
            }
            Bitmap prepared;
            try
            {
                using (var stream = new MemoryStream(data))
                using (var img = Image.FromStream(stream))
                {
                    prepared = PrepareToSend(img, mode, (settings.PictureCallsign && s.Radio.HasCall) ? s.Radio.Call.ToUpperInvariant() : null);
                }
            }
            catch (Exception e)
            {
                return "That picture could not be read: " + e.Message;
            }
            float[] sound = SstvEncoder.Encode(mode, FromBitmap(prepared));

            pictureSent?.Dispose();
            pictureSent = prepared;
            pictureSendMode = mode;
            pictureSending = true;
            pictureSendSeenHeld = false;
            pictureSendOnAirAt = 0;
            talkPressesAsked++;
            pictureSendPresses = talkPressesAsked;
            talkProblemSaid = null;
            worker.TalkPress(null, sound);
            AddDetail("Pictures: sending " + name + " in " + mode.Name + ", " + Math.Ceiling(mode.Seconds) + " seconds.");
            ShowPictureNow();
            return null;
        }

        // The picture cut to the mode's shape (filling it, the middle kept),
        // the callsign in its top left corner when there is one.
        private static Bitmap PrepareToSend(Image source, SstvMode mode, string call)
        {
            var b = new Bitmap(mode.Width, mode.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Black);
                float scale = Math.Max(mode.Width / (float)source.Width, mode.Height / (float)source.Height);
                float w = source.Width * scale, h = source.Height * scale;
                g.DrawImage(source, new RectangleF((mode.Width - w) / 2, (mode.Height - h) / 2, w, h));
                if (!string.IsNullOrEmpty(call))
                {
                    float size = mode.Height / 9f;
                    using (var family = new FontFamily(System.Drawing.Text.GenericFontFamilies.SansSerif))
                    using (var path = new GraphicsPath())
                    using (var outline = new Pen(Color.Black, size / 7f) { LineJoin = LineJoin.Round })
                    {
                        path.AddString(call, family, (int)FontStyle.Bold, size, new PointF(size / 4, size / 6), StringFormat.GenericTypographic);
                        g.DrawPath(outline, path);
                        g.FillPath(Brushes.White, path);
                    }
                }
            }
            return b;
        }

        private static int[] FromBitmap(Bitmap b)
        {
            var pixels = new int[b.Width * b.Height];
            BitmapData data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < b.Height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * b.Width, b.Width);
                }
            }
            finally
            {
                b.UnlockBits(data);
            }
            return pixels;
        }

        private static Bitmap ToBitmap(int[] pixels, int width, int height)
        {
            var b = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData data = b.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(pixels, y * width, data.Scan0 + y * data.Stride, width);
                }
            }
            finally
            {
                b.UnlockBits(data);
            }
            return b;
        }
    }

    // A picture, as large as fits with its shape kept, in a thin dark frame;
    // with words over its foot when given. Empty: a picture sign and a line.
    internal sealed class PictureView : Control
    {
        private Image image;
        private string caption;

        public string EmptyWords { get; set; } = "Pictures received show here.";

        public PictureView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
        }

        // The view keeps no copy: the caller keeps the image until it gives another.
        public void Show(Image picture, string words)
        {
            if (!ReferenceEquals(picture, image) || words != caption)
            {
                image = picture;
                caption = words;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Fill(g, Theme.Surface, ClientRectangle);
            int pad = Theme.S(10);
            Rectangle room = new Rectangle(pad, pad, Width - pad * 2 - Theme.EdgeWidth, Height - pad * 2);
            Theme.Fill(g, Theme.LineStrong, new Rectangle(Width - Theme.EdgeWidth, 0, Theme.EdgeWidth, Height)); // the rule beside the list
            if (room.Width < 20 || room.Height < 20)
            {
                return;
            }
            if (image == null)
            {
                int side = Theme.S(40);
                int textHigh = Theme.Measure("Ag", Theme.Body).Height;
                int top = room.Top + (room.Height - side - Theme.S(8) - textHigh) / 2;
                Icons.Draw(g, Glyph.Picture, new RectangleF(room.Left + (room.Width - side) / 2, top, side, side), Theme.Disabled);
                Theme.Draw(g, EmptyWords, Theme.Body, new Rectangle(room.Left, top + side + Theme.S(8), room.Width, textHigh), Theme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }
            float scale = Math.Min(room.Width / (float)image.Width, room.Height / (float)image.Height);
            int w = (int)(image.Width * scale), h = (int)(image.Height * scale);
            var at = new Rectangle(room.Left + (room.Width - w) / 2, room.Top + (room.Height - h) / 2, w, h);
            g.InterpolationMode = (scale >= 2) ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, at);
            using (var edge = new Pen(Theme.LineStrong, Theme.EdgeWidth))
            {
                g.DrawRectangle(edge, at.Left - 1, at.Top - 1, at.Width + 1, at.Height + 1);
            }
            if (!string.IsNullOrEmpty(caption))
            {
                int high = Theme.S(28);
                var strip = new Rectangle(at.Left, at.Bottom - high, at.Width, high);
                using (var shade = new SolidBrush(Color.FromArgb(170, Theme.Ink)))
                {
                    g.FillRectangle(shade, strip);
                }
                Theme.Draw(g, caption, Theme.SmallBold, new Rectangle(strip.Left + Theme.S(10), strip.Top, strip.Width - Theme.S(20), strip.Height), Theme.OnInk);
            }
        }
    }
}
