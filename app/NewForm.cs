// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// New (the Channel page): a zone or a channel added to the radio's memory.
// First what to add, a channel or a zone. A zone is only a name. A channel is
// asked its mode next, FM or DMR, then what every channel has (a name, the
// zone it goes in, the frequency and the offset), then what its mode needs: on
// FM the tones and the width (wide, or narrow as the radio's FMN); on DMR the colour code, the time slot, a talk group and a TG list.
// Save hands it to the radio (NEWZONE, NEWCH) and waits for the radio's
// answer; a refusal shows here, in words, and the window stays open.
// The same window edits a channel the radio has (a double click on it in the
// list): filled in from the channel, without the choice of channel or zone
// and of the zone to put it in, and saved with EDITCH.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class NewForm : Form
    {
        private const int KindChannel = 0;
        private const int OffsetSimplex = 0, OffsetUp = 1, OffsetDown = 2;

        private readonly float scale;
        private readonly IList<RadioZone> zones;
        private readonly Func<string, string> sendZone;
        private readonly Func<NewChannel, string> sendChannel;
        private readonly Action askTgLists;
        private readonly RadioChannel editing;  // the channel edited; null for New

        private readonly Card card;
        private readonly TextLabel kindLegend, modeLegend, modeNote;
        private readonly Segmented kind, mode;
        private readonly TextLabel zoneNameLegend, zoneNameCount, zoneNote;
        private readonly InputBox zoneName;
        private readonly TextLabel nameLegend, nameCount, inZoneLegend, rxLegend, offsetLegend, freqNote;
        private readonly InputBox channelName, rxBox, offsetBox;
        private readonly ChoiceButton inZone;
        private readonly Segmented offset;
        private readonly TextLabel txToneLegend, rxToneLegend, toneNote, widthLegend;
        private readonly Segmented channelWidth;
        private readonly InputBox txTone, rxTone;
        private readonly TextLabel ccLegend, slotLegend, tgLegend, listLegend, dmrNote;
        private readonly ChoiceButton colourCode, tgList;
        private readonly Segmented slot;
        private readonly InputBox talkGroup;
        private readonly Notice notice;
        private readonly FlatButton saveKey, cancel;

        private List<RadioTgList> lists;      // the radio's TG lists; null until read
        private bool listsAsked;
        private bool listsFailed;
        private bool saving;                  // handed to the radio, its answer awaited
        private bool noticeShown;
        private bool arranging;

        // What was saved, for the page to say and to show: "zone" or "channel",
        // the name, and the name of the zone it is in.
        public string SavedKind { get; private set; }
        public string SavedName { get; private set; }
        public string SavedZone { get; private set; }

        // zones: the radio's, All Channels last. zonePicked: RadioZone.Number
        // of the zone picked on the page. rxHz and radioMode: what the radio
        // is on now, to start from. sendZone and sendChannel hand the request
        // to the radio: null when they did, or why not. askTgLists asks the
        // radio for its TG lists; SetTgLists brings them.
        public NewForm(float scale, IList<RadioZone> zones, int zonePicked, long rxHz, string radioMode,
                       Func<string, string> sendZone, Func<NewChannel, string> sendChannel, Action askTgLists,
                       RadioChannel editing = null)
        {
            this.editing = editing;
            this.scale = scale;
            this.zones = zones;
            this.sendZone = sendZone;
            this.sendChannel = sendChannel;
            this.askTgLists = askTgLists;
            Theme.Start(scale);
            Text = ((editing != null) ? "Edit " + editing.Name : "New") + " - " + Program.Name;
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Icon = Program.WindowIcon() ?? Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(660), S(500));

            card = new Card();

            kindLegend = Words.Legend("Add to the radio");
            kind = new Segmented { AccessibleName = "Add a channel or a zone" };
            kind.SetChoices(new[] { "Channel", "Zone" }, KindChannel);

            // A zone: its name.
            zoneNameLegend = Words.Legend("Zone name");
            zoneNameCount = Words.Legend("");
            zoneNameCount.AlignRight = true;
            zoneName = NameBox("Like Mesa Repeaters", "Zone name");
            zoneNote = Words.Line("The zone starts empty. Add channels to it with New, Channel.", Theme.Small, Theme.TextSoft);

            // A channel: its mode first.
            modeLegend = Words.Legend("Mode");
            mode = new Segmented { AccessibleName = "Mode" };
            mode.SetChoices(new[] { "FM", "DMR" }, (radioMode == "DMR") ? 1 : 0);
            modeNote = Words.Line("", Theme.Small, Theme.TextSoft);

            nameLegend = Words.Legend("Channel name");
            nameCount = Words.Legend("");
            nameCount.AlignRight = true;
            channelName = NameBox("Like Shaw Butte 2M", "Channel name");
            inZoneLegend = Words.Legend("Put it in zone");
            inZone = new ChoiceButton { AccessibleName = "Zone to put the channel in" };
            var zoneNames = new string[zones.Count];
            int zoneIndex = zones.Count - 1;
            for (int i = 0; i < zones.Count; i++)
            {
                bool all = i == zones.Count - 1;
                zoneNames[i] = all ? "All Channels only" : zones[i].Name;
                if (zones[i].Number == zonePicked)
                {
                    zoneIndex = i;
                }
            }
            inZone.SetChoices(zoneNames, zoneIndex);
            inZone.RuleAfter = zones.Count - 2;

            rxLegend = Words.Legend("Receive frequency (MHz)");
            rxBox = new InputBox { Cue = "446.150" };
            rxBox.Box.MaxLength = 18;
            rxBox.Box.AccessibleName = "Receive frequency in MHz";
            if (RadioSettings.CanTune(rxHz))
            {
                rxBox.Text = RadioSettings.FrequencyText(rxHz);
            }
            offsetLegend = Words.Legend("Transmit offset (MHz)");
            offset = new Segmented { AccessibleName = "Transmit offset" };
            offset.SetChoices(new[] { "Simplex", "+", "-" }, OffsetSimplex);
            offsetBox = new InputBox { Cue = "5.000" };
            offsetBox.Box.MaxLength = 10;
            offsetBox.Box.AccessibleName = "Offset in MHz";
            freqNote = Words.Line("", Theme.Small, Theme.TextSoft);

            // FM and FMN: the tones.
            txToneLegend = Words.Legend("Transmit tone");
            txTone = new InputBox { Cue = "None" };
            txTone.Box.MaxLength = 12;
            txTone.Box.AccessibleName = "Tone sent when transmitting";
            rxToneLegend = Words.Legend("Receive tone");
            rxTone = new InputBox { Cue = "None" };
            rxTone.Box.MaxLength = 12;
            rxTone.Box.AccessibleName = "Tone the speaker opens on";
            toneNote = Words.Line("Like 100.0 or D023. Leave empty for none.", Theme.Small, Theme.TextSoft);
            widthLegend = Words.Legend("Channel width");
            channelWidth = new Segmented { AccessibleName = "Channel width" };
            channelWidth.SetChoices(new[] { "Wide (25 kHz)", "Narrow (12.5 kHz)" }, (radioMode == "FMN") ? 1 : 0);

            // DMR: colour code, time slot, talk group, TG list.
            ccLegend = Words.Legend("Colour code");
            colourCode = new ChoiceButton { AccessibleName = "Colour code" };
            colourCode.SetChoices(Codes(), 1);
            slotLegend = Words.Legend("Time slot");
            slot = new Segmented { AccessibleName = "Time slot" };
            slot.SetChoices(new[] { "TS1", "TS2" }, 0);
            tgLegend = Words.Legend("Talk group");
            talkGroup = new InputBox { Cue = "Like 3100" };
            talkGroup.Box.MaxLength = 8;
            talkGroup.Box.AccessibleName = "Talk group number";
            listLegend = Words.Legend("TG list");
            tgList = new ChoiceButton { AccessibleName = "TG list" };
            tgList.SetChoices(new[] { "Reading the radio's lists..." }, 0);
            dmrNote = Words.Line("The talk group is the one it transmits to. Empty: the TG list's first.", Theme.Small, Theme.TextSoft);

            notice = new Notice { Tone = Tone.Amber, Visible = false };

            card.Controls.AddRange(new Control[]
            {
                kindLegend, kind,
                zoneNameLegend, zoneNameCount, zoneName, zoneNote,
                modeLegend, mode, modeNote,
                nameLegend, nameCount, channelName, inZoneLegend, inZone,
                rxLegend, rxBox, offsetLegend, offset, offsetBox, freqNote,
                txToneLegend, txTone, rxToneLegend, rxTone, toneNote, widthLegend, channelWidth,
                ccLegend, colourCode, slotLegend, slot, tgLegend, talkGroup, listLegend, tgList, dmrNote,
                notice,
            });

            cancel = new FlatButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            cancel.FitWidth();
            saveKey = new FlatButton { Text = "Save to radio", Kind = ButtonKind.Primary, Icon = Glyph.Check };
            saveKey.Width = Math.Max(saveKey.WidthFor(), S(140));
            saveKey.Click += (s, e) => Save();
            CancelButton = cancel;
            Controls.Add(card);
            Controls.Add(cancel);
            Controls.Add(saveKey);

            int tab = 0;
            foreach (Control c in new Control[] { kind, mode, zoneName, channelName, inZone, rxBox, offset, offsetBox, txTone, rxTone, channelWidth, colourCode, slot, talkGroup, tgList, saveKey, cancel })
            {
                c.TabIndex = tab++;
            }

            kind.SelectedIndexChanged += (s, e) => Changed();
            mode.SelectedIndexChanged += (s, e) => Changed();
            channelWidth.SelectedIndexChanged += (s, e) => Changed();
            offset.SelectedIndexChanged += (s, e) =>
            {
                long rx;
                if (offset.SelectedIndex != OffsetSimplex && offsetBox.Text.Trim().Length == 0 && RadioSettings.TryParseFrequency(rxBox.Text, out rx))
                {
                    long standard = NewChannel.StandardOffsetHz(rx);
                    if (standard > 0)
                    {
                        offsetBox.Text = RadioSettings.FrequencyText(standard);
                    }
                }
                Changed();
            };
            foreach (InputBox box in new[] { zoneName, channelName, rxBox, offsetBox, txTone, rxTone, talkGroup })
            {
                box.Box.TextChanged += (s, e) => Changed();
                box.Box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.SuppressKeyPress = true;
                        Save();
                    }
                };
            }
            if (editing != null)
            {
                FillFrom(editing);
            }
            Changed();
        }

        // The channel edited, as the radio has it.
        private void FillFrom(RadioChannel c)
        {
            kind.SelectedIndex = KindChannel;
            channelName.Text = c.Name;
            bool dmr = !c.IsFm;
            mode.SelectedIndex = dmr ? 1 : 0;
            channelWidth.SelectedIndex = (c.ModeText == "FMN") ? 1 : 0;
            rxBox.Text = RadioSettings.FrequencyText(c.RxHz);
            long tx = (c.TxHz > 0) ? c.TxHz : c.RxHz;
            offset.SelectedIndex = (tx == c.RxHz) ? OffsetSimplex : (tx > c.RxHz) ? OffsetUp : OffsetDown;
            offsetBox.Text = (tx == c.RxHz) ? "" : RadioSettings.FrequencyText(Math.Abs(tx - c.RxHz));
            txTone.Text = NewChannel.ToneText(c.TxTone);
            rxTone.Text = NewChannel.ToneText(c.RxTone);
            colourCode.SetChoices(Codes(), Math.Max(0, Math.Min(15, c.ColourCode)));
            slot.SelectedIndex = (c.Slot == 2) ? 1 : 0;
            talkGroup.Text = (c.TalkGroup > 0) ? c.TalkGroup.ToString(CultureInfo.InvariantCulture) : "";
        }

        private static string[] Codes()
        {
            var codes = new string[16];
            for (int i = 0; i < codes.Length; i++)
            {
                codes[i] = "CC " + i.ToString(CultureInfo.InvariantCulture);
            }
            return codes;
        }

        private int S(int pixels)
        {
            return (int)Math.Round(pixels * scale);
        }

        private static InputBox NameBox(string cue, string accessible)
        {
            var box = new InputBox { Cue = cue };
            box.Box.MaxLength = NewChannel.MaxName;
            box.Box.AccessibleName = accessible;
            return box;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.DarkTitleBar(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            channelName.Box.Focus();
        }

        private bool IsZone { get { return kind.SelectedIndex != KindChannel; } }

        // As the radio's link says it: FM, FMN (FM, narrow) or DMR.
        private string Mode { get { return (mode.SelectedIndex == 1) ? "DMR" : (channelWidth.SelectedIndex == 1) ? "FMN" : "FM"; } }

        // The radio's TG lists, or null when it could not send them.
        public void SetTgLists(List<RadioTgList> found)
        {
            lists = found;
            listsFailed = found == null;
            var names = new List<string> { "None" };
            if (found != null)
            {
                foreach (RadioTgList t in found)
                {
                    names.Add((t.Name.Length > 0) ? t.Name : "List " + t.Number.ToString(CultureInfo.InvariantCulture));
                }
            }
            else
            {
                names[0] = "None (the radio did not list them)";
            }
            int pick = 0;
            if (found != null && editing != null)
            {
                pick = found.FindIndex(t => t.Number == editing.TgList) + 1; // 0, None, when it is not among them
            }
            tgList.SetChoices(names.ToArray(), pick);
            Arrange();
        }

        // What the radio said to the request Save handed it.
        public void Finished(string what, string name, string result)
        {
            bool mine = (what == Connection.SetNewZone) == IsZone;
            if (!saving || !mine)
            {
                return;
            }
            saving = false;
            if (result == "ok")
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            Say(Refusal(result, name), Tone.Amber);
            Changed();
        }

        private string Refusal(string result, string name)
        {
            switch (result)
            {
                case "transmitting":
                    return "The radio is transmitting. Press Save again when it has finished.";
                case "menu open":
                    return "A menu is open on the radio. Close it on the radio, then press Save again.";
                case "typing":
                    return "Figures are half typed on the radio. Press Back on the radio, then press Save again.";
                case "name exists":
                    return "The radio has a zone called " + name + " already. Give this one another name.";
                case "no room":
                    return IsZone ? "The radio has no room for another zone." : "All 1024 of the radio's channels are in use.";
                case "zone full":
                    return "That zone is full. Put the channel in another zone.";
                case "no such zone":
                    return "The radio does not have that zone any more. Close this window and press New again.";
                case "no such channel":
                    return "The radio does not have this channel any more. Close this window: the list is read again.";
                case "no such TG list":
                    return "The radio does not have that TG list any more. Pick another.";
                case "contacts full":
                    return "The radio has no room for a contact for that talk group. Leave the talk group empty and pick a TG list.";
                case "out of band":
                    return "The radio cannot use that frequency.";
                case "write failed":
                    return "The radio could not write its memory. Press Save again.";
                case "no answer from the radio":
                    if (editing != null)
                    {
                        return "The radio did not answer. Press Save again.";
                    }
                    return "The radio did not answer. It may have saved it all the same: close this window and look at the zone's channels before trying again.";
                case "link lost":
                    return "The radio is not connected.";
                default:
                    return "The radio did not save it: " + result + ".";
            }
        }

        // Something was chosen or typed: what shows, what can be saved.
        private void Changed()
        {
            if (!IsZone && Mode == "DMR" && !listsAsked)
            {
                listsAsked = true;
                askTgLists();
            }
            int zoneLength = NewChannel.CleanName(zoneName.Text).Length;
            zoneNameCount.Text = zoneLength.ToString(CultureInfo.InvariantCulture) + " / 16";
            nameCount.Text = NewChannel.CleanName(channelName.Text).Length.ToString(CultureInfo.InvariantCulture) + " / 16";
            modeNote.Text = (Mode == "DMR") ? "Digital: a DMR repeater or hotspot." : "Analogue: repeaters, simplex, GMRS.";
            offsetBox.Enabled = offset.SelectedIndex != OffsetSimplex;

            long rx, tx;
            string problem;
            Frequencies(out rx, out tx, out problem);
            freqNote.Text = (problem == null) ? "Receives on " + RadioSettings.FrequencyText(rx) + " MHz, transmits on " + RadioSettings.FrequencyText(tx) + " MHz." : "";
            saveKey.Enabled = !saving;
            if (!saving && noticeShown && notice.Tone == Tone.Grey)
            {
                Say(null, Tone.None);
            }
            Arrange();
        }

        // The frequencies typed, or why they cannot be read.
        private void Frequencies(out long rx, out long tx, out string problem)
        {
            tx = 0;
            problem = null;
            if (!RadioSettings.TryParseFrequency(rxBox.Text, out rx))
            {
                problem = "Type the receive frequency in MHz, like 446.150.";
                return;
            }
            tx = rx;
            if (offset.SelectedIndex != OffsetSimplex)
            {
                long shift;
                if (!RadioSettings.TryParseFrequency(offsetBox.Text, out shift) || shift > 450000000) // up to a split from 2 m to 70 cm
                {
                    problem = "Type the offset in MHz, like 0.600 or 5.000.";
                    return;
                }
                tx = (offset.SelectedIndex == OffsetUp) ? rx + shift : rx - shift;
            }
        }

        private void Save()
        {
            if (saving)
            {
                return;
            }
            string problem;
            if (IsZone)
            {
                string name = NewChannel.CleanName(zoneName.Text);
                problem = (name.Length == 0) ? "Give the zone a name." : ZoneNameTaken(name) ? "The radio has a zone called " + name + " already. Give this one another name." : null;
                if (problem == null)
                {
                    problem = sendZone(name);
                    if (problem == null)
                    {
                        Handed("zone", name, null);
                        return;
                    }
                }
                Say(problem, Tone.Amber);
                return;
            }

            NewChannel c = Channel(out problem);
            if (c != null)
            {
                problem = c.Problem() ?? sendChannel(c);
                if (problem == null)
                {
                    Handed("channel", c.Name, c.Editing ? null : inZone.SelectedIndex < zones.Count - 1 ? zones[inZone.SelectedIndex].Name : "All Channels");
                    return;
                }
            }
            Say(problem, Tone.Amber);
        }

        private void Handed(string what, string name, string zone)
        {
            saving = true;
            SavedKind = what;
            SavedName = name;
            SavedZone = zone;
            saveKey.Enabled = false;
            Say("Saving " + name + " to the radio...", Tone.Grey);
        }

        private bool ZoneNameTaken(string name)
        {
            for (int i = 0; i < zones.Count - 1; i++)
            {
                if (zones[i].Name == name)
                {
                    return true;
                }
            }
            return false;
        }

        // The channel as typed; null, and why, when something cannot be read.
        private NewChannel Channel(out string problem)
        {
            var c = new NewChannel
            {
                Number = (editing != null) ? editing.Number : 0,
                Name = NewChannel.CleanName(channelName.Text),
                Zone = zones[Math.Max(0, inZone.SelectedIndex)].Number,
                Mode = Mode,
            };
            long rx, tx;
            Frequencies(out rx, out tx, out problem);
            if (problem != null)
            {
                return null;
            }
            c.RxHz = rx;
            c.TxHz = tx;
            if (c.Dmr)
            {
                c.ColourCode = colourCode.SelectedIndex;
                c.Slot = slot.SelectedIndex + 1;
                string tg = talkGroup.Text.Trim();
                int number = 0;
                if (tg.Length > 0 && (!int.TryParse(tg, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > NewChannel.MaxTalkGroup))
                {
                    problem = "A talk group is a number, like 3100. Leave it empty for the TG list's.";
                    return null;
                }
                c.TalkGroup = number;
                c.TgList = (lists != null && tgList.SelectedIndex > 0) ? lists[tgList.SelectedIndex - 1].Number : 0;
                if (lists == null && !listsFailed && editing != null && !editing.IsFm)
                {
                    c.TgList = editing.TgList; // the radio's lists not read yet: the channel keeps its own
                }
                if (c.TalkGroup == 0 && c.TgList == 0)
                {
                    problem = "Type the talk group to transmit to, or pick a TG list.";
                    return null;
                }
            }
            else
            {
                string tone;
                if (!NewChannel.TryParseTone(txTone.Text, out tone))
                {
                    problem = "The radio has no transmit tone " + txTone.Text.Trim() + ". Type one like 100.0 or D023, or leave it empty.";
                    return null;
                }
                c.TxTone = tone;
                if (!NewChannel.TryParseTone(rxTone.Text, out tone))
                {
                    problem = "The radio has no receive tone " + rxTone.Text.Trim() + ". Type one like 100.0 or D023, or leave it empty.";
                    return null;
                }
                c.RxTone = tone;
            }
            return c;
        }

        private void Say(string text, Tone tone)
        {
            if (text == null)
            {
                noticeShown = false;
                notice.Visible = false;
            }
            else
            {
                noticeShown = true;
                notice.Visible = true;
                notice.Say(text, tone);
            }
            Arrange();
        }

        // Top to bottom in the panel, two to a row; the keys under it; the
        // window as tall as that.
        private void Arrange()
        {
            if (arranging)
            {
                return;
            }
            arranging = true;
            try
            {
                Place();
            }
            finally
            {
                arranging = false;
            }
        }

        private void Place()
        {
            int outer = S(16);
            int pad = S(20);
            int cardWidth = ClientSize.Width - outer * 2;
            int width = cardWidth - pad * 2;
            int half = (width - S(20)) / 2;
            int right = pad + width - half;
            int countWidth = S(80);
            bool zone = IsZone, dmr = !zone && Mode == "DMR", fm = !zone && !dmr;
            card.SetBounds(outer, outer, cardWidth, 10);

            bool edit = editing != null;
            foreach (Control c in new Control[] { zoneNameLegend, zoneNameCount, zoneName, zoneNote })
            {
                c.Visible = zone;
            }
            foreach (Control c in new Control[] { modeLegend, mode, modeNote, nameLegend, nameCount, channelName, inZoneLegend, inZone,
                                                  rxLegend, rxBox, offsetLegend, offset, offsetBox, freqNote })
            {
                c.Visible = !zone;
            }
            foreach (Control c in new Control[] { txToneLegend, txTone, rxToneLegend, rxTone, toneNote, widthLegend, channelWidth })
            {
                c.Visible = fm;
            }
            foreach (Control c in new Control[] { ccLegend, colourCode, slotLegend, slot, tgLegend, talkGroup, listLegend, tgList, dmrNote })
            {
                c.Visible = dmr;
            }

            int y = S(16);
            kindLegend.Visible = kind.Visible = !edit;
            inZoneLegend.Visible = inZone.Visible = !zone && !edit;
            if (!edit)
            {
                kindLegend.SetBounds(pad, y, width, kindLegend.Height);
                y += kindLegend.Height + S(4);
                kind.Location = new Point(pad, y);
                y += kind.Height + S(18);
            }

            if (zone)
            {
                zoneNameLegend.SetBounds(pad, y, width - countWidth, zoneNameLegend.Height);
                zoneNameCount.SetBounds(pad + width - countWidth, y, countWidth, zoneNameCount.Height);
                y += zoneNameLegend.Height + S(4);
                zoneName.SetBounds(pad, y, width, zoneName.Height);
                y += zoneName.Height + S(6);
                zoneNote.SetBounds(pad, y, width, zoneNote.Height);
                y += zoneNote.Height + S(16);
            }
            else
            {
                modeLegend.SetBounds(pad, y, width, modeLegend.Height);
                y += modeLegend.Height + S(4);
                mode.Location = new Point(pad, y);
                modeNote.SetBounds(mode.Right + S(14), y, Math.Max(S(40), pad + width - mode.Right - S(14)), mode.Height);
                y += mode.Height + S(18);

                int nameWidth = edit ? width : half;
                nameLegend.SetBounds(pad, y, nameWidth - countWidth, nameLegend.Height);
                nameCount.SetBounds(pad + nameWidth - countWidth, y, countWidth, nameCount.Height);
                inZoneLegend.SetBounds(right, y, half, inZoneLegend.Height);
                y += nameLegend.Height + S(4);
                channelName.SetBounds(pad, y, nameWidth, channelName.Height);
                inZone.SetBounds(right, y, half, inZone.Height);
                y += channelName.Height + S(16);

                rxLegend.SetBounds(pad, y, half, rxLegend.Height);
                offsetLegend.SetBounds(right, y, half, offsetLegend.Height);
                y += rxLegend.Height + S(4);
                rxBox.SetBounds(pad, y, half, rxBox.Height);
                offset.Location = new Point(right, y);
                int boxLeft = offset.Right + S(8);
                offsetBox.SetBounds(boxLeft, y, Math.Max(S(60), pad + width - boxLeft), offset.Height);
                y += rxBox.Height + S(6);
                freqNote.SetBounds(pad, y, width, freqNote.Height);
                y += freqNote.Height + S(16);

                if (fm)
                {
                    txToneLegend.SetBounds(pad, y, half, txToneLegend.Height);
                    rxToneLegend.SetBounds(right, y, half, rxToneLegend.Height);
                    y += txToneLegend.Height + S(4);
                    txTone.SetBounds(pad, y, half, txTone.Height);
                    rxTone.SetBounds(right, y, half, rxTone.Height);
                    y += txTone.Height + S(6);
                    toneNote.SetBounds(pad, y, width, toneNote.Height);
                    y += toneNote.Height + S(16);
                    widthLegend.SetBounds(pad, y, width, widthLegend.Height);
                    y += widthLegend.Height + S(4);
                    channelWidth.Location = new Point(pad, y);
                    y += channelWidth.Height + S(16);
                }
                else
                {
                    ccLegend.SetBounds(pad, y, half, ccLegend.Height);
                    slotLegend.SetBounds(right, y, half, slotLegend.Height);
                    y += ccLegend.Height + S(4);
                    colourCode.SetBounds(pad, y, half, colourCode.Height);
                    slot.Location = new Point(right, y);
                    y += colourCode.Height + S(16);
                    tgLegend.SetBounds(pad, y, half, tgLegend.Height);
                    listLegend.SetBounds(right, y, half, listLegend.Height);
                    y += tgLegend.Height + S(4);
                    talkGroup.SetBounds(pad, y, half, talkGroup.Height);
                    tgList.SetBounds(right, y, half, tgList.Height);
                    tgList.Enabled = lists != null || listsFailed;
                    y += talkGroup.Height + S(6);
                    dmrNote.SetBounds(pad, y, width, dmrNote.Height);
                    y += dmrNote.Height + S(16);
                }
            }

            if (noticeShown)
            {
                notice.SetBounds(pad, y, width, notice.Height);
                notice.Fit();
                y += notice.Height + S(18);
            }
            card.Height = y;

            int keysTop = card.Bottom + S(14);
            saveKey.Location = new Point(ClientSize.Width - outer - saveKey.Width, keysTop);
            cancel.Location = new Point(saveKey.Left - S(10) - cancel.Width, keysTop);
            int height = keysTop + saveKey.Height + outer;
            if (ClientSize.Height != height)
            {
                ClientSize = new Size(ClientSize.Width, height);
            }
        }
    }
}
