// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Decode Channel, the key in the band across the top: what is being sent on
// the radio's channel, found out and decoded (core/Decode.cs), in a window of
// its own (DecodeForm.cs). Here: what the window says, and Keep.
//
// Keep leaves the radio on what was found. A DMR station: the time slot, the
// colour code and the talk group it was heard on, as the DMR page puts the
// radio on a call (MainForm.DmrPlace.cs). FM on a DMR channel: its frequency
// on the VFO, on FM. Closed without it, the radio is back as it was.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private const int DecodeMostLines = 2000;

        private DecodeForm decodeForm;                  // open now, or null
        private readonly List<DecodeItem> decodeItems = new List<DecodeItem>();
        private RadioStatus decodeBefore;               // the radio as it was
        private bool decodeScanning;
        private DecodeItem decodeKept;                  // Keep was pressed, for this
        private bool decodeLeft;                        // the radio has left it by itself
        private bool decodeTextOld;
        private Bitmap decodePicture;                   // the picture showing
        private int[] decodePixels;                     // what it was made from
        private string decodePictureWords = "";

        private bool Decoding { get { return decodeForm != null; } }

        // The key, as the radio stands: called with the lights.
        private void ShowDecodeKey(LinkSnapshot s, bool connected)
        {
            header.SetDecode(connected && s.Radio.KnowsDecode, !connected ? "Not connected."
                : !s.Radio.KnowsDecode ? "Decode Channel needs newer firmware on the radio."
                : "Finds out what is being sent on this channel, and decodes it.");
        }

        private void OnDecodeAsked()
        {
            LinkSnapshot now = Fresh();
            if (now == null || worker == null || Decoding)
            {
                return;
            }
            if (!now.Radio.KnowsDecode)
            {
                SayScan("Decode Channel needs " + Connection.FirmwareForDecode + " on the radio.");
                return;
            }
            if (now.Meter != null && now.Meter.Crossband != CrossbandState.Off)
            {
                SayScan("The crossband is running. Stop it on the Crossband page, then press Decode Channel.");
                return;
            }
            if (now.TalkHeld)
            {
                return;
            }

            decodeItems.Clear();
            decodeBefore = now.Radio;
            decodeScanning = now.Meter != null && now.Meter.Scanning;
            decodeKept = null;
            decodeLeft = false;
            decodeTextOld = false;
            using (var f = new DecodeForm(Theme.Scale))
            {
                decodeForm = f;
                f.MuteAsked += on => worker?.DecodeMute(on);
                f.ClearAsked += () =>
                {
                    decodeItems.Clear();
                    decodeTextOld = true;
                    decodePixels = null;
                    f.ShowPicture(null, "");
                    ShowDecode(worker?.Snapshot());
                };
                f.SaveAsked += SaveDecoded;
                f.StartAsked += () =>
                {
                    LinkSnapshot t = Fresh();
                    if (t != null)
                    {
                        decodeBefore = t.Radio;   // where it was left at the radio
                        decodeScanning = false;
                        worker.DecodeStart();
                    }
                };
                f.KeepAsked += () =>
                {
                    decodeKept = DecodeToKeep();
                    if (decodeKept != null)
                    {
                        f.Close();
                    }
                };
                AddDetail("Decode Channel on " + now.Radio.WhereText + " " + now.Radio.ModeText + ".");
                worker.DecodeMute(false);
                worker.DecodeStart();
                try
                {
                    ShowDecode(now);
                    f.ShowDialog(this);
                }
                finally
                {
                    decodeForm = null;
                    worker?.DecodeStop();
                }
            }
            if (decodePicture != null)
            {
                decodePicture.Dispose();
                decodePicture = null;
                decodePixels = null;
            }
            if (decodeKept != null)
            {
                KeepDecoded(decodeKept);
            }
            else if (decodeScanning && !decodeLeft && worker != null && Fresh() != null)
            {
                scanStartAsked = true;            // it was scanning: it goes on
                scanStartAskedAt = Clock.Now;
                worker.Scan(Connection.ScanStart);
            }
            decodeKept = null;
        }

        private void OnDecoded(DecodeItem item)
        {
            if (!Decoding)
            {
                return;
            }
            int at = (item.Call == null) ? -1 : decodeItems.FindIndex(i => i.Call != null && i.Call.Key == item.Call.Key);
            if (at >= 0)
            {
                decodeItems[at] = item;       // the same call: its name has come, or it has ended
            }
            else
            {
                // In the order they were sent: one from the sound kept can come later than one since.
                int to = decodeItems.Count;
                while (to > 0 && decodeItems[to - 1].WhenUtc > item.WhenUtc)
                {
                    to--;
                }
                decodeItems.Insert(to, item);
                if (decodeItems.Count > DecodeMostLines)
                {
                    decodeItems.RemoveAt(0);
                }
            }
            decodeTextOld = true;
        }

        // ------------------------------------------------------------------
        // What it says

        // With the radio's lights, many times a second.
        private void ShowDecode(LinkSnapshot s)
        {
            DecodeForm f = decodeForm;
            if (f == null || f.IsDisposed)
            {
                return;
            }
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            DecodeState d = (s != null) ? s.Decode : null;
            if (d == null || d.Status == DecodeStatus.Closed)
            {
                d = new DecodeState { Status = DecodeStatus.Opening };
            }
            DecodeItem last = (decodeItems.Count > 0) ? decodeItems[decodeItems.Count - 1] : null;
            decodeLeft = d.Status == DecodeStatus.Stopped;
            bool there = d.Status == DecodeStatus.Signal;
            bool unknown = there && d.Now == DecodeKind.None;
            var v = new DecodeGlassView
            {
                Status = !connected ? "NOT CONNECTED" : DecodeStatusText(d),
                Name = (there && d.Now != DecodeKind.None) ? DecodeName(d.Now, null) : unknown ? "SIGNAL" : (last != null) ? DecodeName(last.Kind, last) : "- - -",
                Note = d.BuzzMuted ? "DATA NOT PLAYED" : "",
                Lit = there,
                HasReading = connected && s.Meter != null,
                Dbm = (s != null && s.Meter != null) ? s.Meter.Dbm : 0,
            };
            // The facts are of what the display names: of the last thing decoded, unless something else is there now.
            DecodeItem of = (last != null && (!there || d.Now == last.Kind || (d.Now == DecodeKind.Dmr && last.Kind == DecodeKind.DmrData))) ? last : null;
            RadioStatus where = decodeBefore;
            string whyKeep;
            bool can = CanKeep(out whyKeep);
            f.ShowSignal(v, DecodeFacts(of, there ? d.Now : DecodeKind.None, where), can, whyKeep, d.Status == DecodeStatus.Stopped);

            if (decodeTextOld)
            {
                decodeTextOld = false;
                var all = new StringBuilder();
                foreach (DecodeItem i in decodeItems)
                {
                    if (all.Length > 0)
                    {
                        all.Append("\r\n");
                    }
                    all.Append(DecodeLine(i));
                }
                f.ShowText(all.ToString(), decodeItems.Count);
            }
            ShowDecodePicture(d, last);
        }

        private static string DecodeStatusText(DecodeState d)
        {
            switch (d.Status)
            {
                case DecodeStatus.Listening: return d.Dmr ? "LISTENING ON DMR" : "LISTENING";
                case DecodeStatus.Signal: return d.Dmr ? "SIGNAL, ON DMR" : "SIGNAL";
                case DecodeStatus.CheckingDmr: return "CHECKING FOR DMR";
                case DecodeStatus.Stopped:
                    return (d.Why == "radio") ? "STOPPED AT THE RADIO" : (d.Why == "moved") ? "STOPPED: THE RADIO WAS MOVED" : "STOPPED";
                default:
                    switch (d.Why)
                    {
                        case null: return "STARTING";
                        case "menu open": return "WAITING: MENU OPEN ON THE RADIO";
                        case "typing": return "WAITING: FREQUENCY BEING TYPED";
                        case "monitoring": return "WAITING: MONITOR IS ON";
                        case "crossband": return "WAITING: CROSSBAND IS ON";
                        case "sending":
                        case "transmitting": return "WAITING: THE RADIO IS SENDING";
                        default: return "WAITING FOR THE RADIO";
                    }
            }
        }

        // In the display's dots.
        private static string DecodeName(DecodeKind kind, DecodeItem of)
        {
            switch (kind)
            {
                case DecodeKind.Aprs: return "APRS";
                case DecodeKind.Packet: return "PACKET";
                case DecodeKind.Dtmf: return "DTMF";
                case DecodeKind.Morse: return "MORSE";
                case DecodeKind.Sstv: return "SSTV";
                case DecodeKind.Alert: return "ALERT";
                case DecodeKind.Dmr: return "DMR VOICE";
                case DecodeKind.DmrData: return (of != null && DecodeDmrText(of.Message) != null) ? "DMR TEXT" : "DMR DATA";
                case DecodeKind.Digital: return "DIGITAL";
                case DecodeKind.Voice: return "FM VOICE";
                default: return "- - -";
            }
        }

        private static string DecodeDmrText(DmrPacket p)
        {
            DmrTextRead r = (p != null && p.Header.Format != DmrFormat.Response) ? DmrText.Read(p) : null;
            return (r != null && p.Complete) ? r.Text : null;
        }

        private static string DecodeDigitalMayBe(DecodeItem i)
        {
            return i.Earlier ? "DMR, Fusion, P25, M17" : "Fusion, P25, M17";
        }

        private string DecodeDmrWho(int id, string radioName)
        {
            return DmrNaming.Caller(DmrFind(id), radioName, id);
        }

        private string DecodeDmrTo(DmrDataHeader h)
        {
            return h.Group ? DmrNaming.TalkGroup(h.To, DmrTgName(h.To)) : DecodeDmrWho(h.To, "");
        }

        private static string DecodeLength(int ms)
        {
            int s = Math.Max(1, (ms + 500) / 1000);
            return (s < 60) ? s.ToString(CultureInfo.InvariantCulture) + " s" : (s / 60).ToString(CultureInfo.InvariantCulture) + " min " + (s % 60).ToString(CultureInfo.InvariantCulture) + " s";
        }

        // One line of the text: the time, what it is, who, and what it says.
        private string DecodeLine(DecodeItem i)
        {
            string what, who = "", says = "";
            switch (i.Kind)
            {
                case DecodeKind.Aprs:
                {
                    what = "APRS";
                    AprsDecoded a = AprsDecoded.Parse(i.Frame);
                    who = i.Frame.Source.ToString();
                    says = HeardList.PacketText(a, settings.Metric, settings.WeatherCelsius);
                    string kind = (a != null) ? a.Kind : "";
                    if (says.Length == 0)
                    {
                        says = (kind.Length > 0) ? kind : PacketLog.Printable(i.Frame.InfoText);
                    }
                    break;
                }
                case DecodeKind.Packet:
                    what = "Packet";
                    who = i.Frame.Source.ToString();
                    says = "To " + i.Frame.Destination + ((i.Frame.Info.Length > 0) ? ": " + PacketLog.Printable(i.Frame.InfoText) : "");
                    break;
                case DecodeKind.Dtmf:
                case DecodeKind.Morse:
                    what = HeardCode.KindName(i.Code.Kind);
                    says = i.Code.Text;
                    break;
                case DecodeKind.Sstv:
                    what = "SSTV";
                    says = "Picture, " + i.Picture.Mode.Name + (i.Picture.Complete ? "" : ", part of it");
                    break;
                case DecodeKind.Alert:
                    what = "Alert";
                    who = i.Alert.From;
                    says = i.Alert.EventName + " until " + i.Alert.EndsUtc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) + ": " + i.Alert.AreasText + ((i.Alert.Heard == 1) ? " (heard once)" : "");
                    break;
                case DecodeKind.Dmr:
                    what = "DMR";
                    who = DecodeDmrWho(i.Call.Id, i.Call.RadioName);
                    says = "Voice, " + (i.Call.Private ? "private call" : DmrTalkGroupOf(i.Call)) + ((i.Call.Slot > 0) ? ", time slot " + i.Call.Slot.ToString(CultureInfo.InvariantCulture) : "") +
                           ((i.Call.ColourCode >= 0) ? ", colour code " + i.Call.ColourCode.ToString(CultureInfo.InvariantCulture) : "") + (i.Call.Going ? "" : ", " + DecodeLength(i.Call.Ms));
                    break;
                case DecodeKind.DmrData:
                {
                    DmrDataHeader h = i.Message.Header;
                    string words = DecodeDmrText(i.Message);
                    DmrTextRead read = (h.Format != DmrFormat.Response) ? DmrText.Read(i.Message) : null;
                    what = (words != null) ? "DMR text" : "DMR data";
                    who = DecodeDmrWho(h.From, "");
                    says = "To " + DecodeDmrTo(h) + ": " + ((words != null) ? words.Replace("\r", "").Replace("\n", " ") :
                           (h.Format == DmrFormat.Response) ? "receipt" : !i.Message.Complete ? "not all of it came" : (read != null && read.Other != null) ? read.Other : "not a text");
                    break;
                }
                case DecodeKind.Digital:
                    what = "Digital";
                    says = "May be " + DecodeDigitalMayBe(i);
                    break;
                default:
                    what = "";
                    break;
            }
            string line = i.WhenUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + what.PadRight(8) + "  ";
            return line + ((who.Length > 0) ? who.PadRight(14) + "  " : "") + says;
        }

        private List<KeyValuePair<string, string>> DecodeFacts(DecodeItem i, DecodeKind now, RadioStatus where)
        {
            var list = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (name, value) =>
            {
                if (!string.IsNullOrEmpty(value))
                {
                    list.Add(new KeyValuePair<string, string>(name, value));
                }
            };
            if (where != null)
            {
                add("Channel", where.IsVfo ? "VFO" : where.ChannelName);
                add("Frequency", where.FrequencyText);
            }
            if (i == null)
            {
                return list;
            }
            add(i.Earlier ? "Heard before" : "Heard", i.WhenUtc.ToLocalTime().ToString("T", CultureInfo.CurrentCulture));
            switch (i.Kind)
            {
                case DecodeKind.Aprs:
                {
                    add("Station", i.Frame.Source.ToString());
                    AprsDecoded a = AprsDecoded.Parse(i.Frame);
                    add("Kind", (a != null) ? a.Kind : "");
                    add("Heard via", (i.Frame.HeardVia != null) ? i.Frame.HeardVia.ToString() : "Direct");
                    break;
                }
                case DecodeKind.Packet:
                    add("Station", i.Frame.Source.ToString());
                    add("To", i.Frame.Destination.ToString());
                    break;
                case DecodeKind.Dtmf:
                    add("Digits", i.Code.Text);
                    break;
                case DecodeKind.Morse:
                    add("Text", i.Code.Text);
                    break;
                case DecodeKind.Sstv:
                    add("Mode", i.Picture.Mode.Name);
                    add("Size", i.Picture.Width.ToString(CultureInfo.InvariantCulture) + " x " + i.Picture.Height.ToString(CultureInfo.InvariantCulture));
                    break;
                case DecodeKind.Alert:
                    add("Event", i.Alert.EventName);
                    add("Area", i.Alert.AreasText);
                    add("Until", i.Alert.EndsUtc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture));
                    add("From", i.Alert.From);
                    break;
                case DecodeKind.Dmr:
                {
                    DmrIdRecord known = DmrFind(i.Call.Id);
                    string call = DmrNaming.Callsign(known, i.Call.RadioName);
                    add("Caller", (call.Length > 0) ? call : DmrNaming.IdText(i.Call.Id));
                    add("Name", DmrNaming.Name(known, i.Call.RadioName));
                    add("From", DmrNaming.From(known));
                    add("DMR ID", i.Call.Id.ToString(CultureInfo.InvariantCulture));
                    add("Talk group", i.Call.Private ? "Private call" : DmrTalkGroupOf(i.Call));
                    add("Time slot", (i.Call.Slot > 0) ? i.Call.Slot.ToString(CultureInfo.InvariantCulture) : "");
                    add("Colour code", (i.Call.ColourCode >= 0) ? i.Call.ColourCode.ToString(CultureInfo.InvariantCulture) : "");
                    add("Length", i.Call.Going ? "" : DecodeLength(i.Call.Ms));
                    break;
                }
                case DecodeKind.DmrData:
                    add("From", DecodeDmrWho(i.Message.Header.From, ""));
                    add("To", DecodeDmrTo(i.Message.Header));
                    add("Time slot", i.Message.Slot2 ? "2" : "1");
                    break;
                case DecodeKind.Digital:
                    add("May be", DecodeDigitalMayBe(i));
                    break;
            }
            if (i.Dbm.HasValue)
            {
                add("Strength", i.Dbm.Value.ToString(CultureInfo.InvariantCulture) + " dBm");
            }
            return list;
        }

        private void ShowDecodePicture(DecodeState d, DecodeItem last)
        {
            int[] pixels = null;
            int wide = 0, high = 0;
            string words = "";
            if (d.PictureMode != null && d.PicturePixels != null)
            {
                pixels = d.PicturePixels;
                wide = d.PictureMode.Width;
                high = d.PictureMode.Height;
                words = d.PictureMode.Name + ", " + (d.PictureRows * 100 / Math.Max(1, high)).ToString(CultureInfo.InvariantCulture) + "%";
            }
            else
            {
                DecodeItem i = decodeItems.FindLast(x => x.Picture != null);
                if (i != null)
                {
                    pixels = i.Picture.Pixels;
                    wide = i.Picture.Width;
                    high = i.Picture.Height;
                    words = i.Picture.Mode.Name + ", " + i.WhenUtc.ToLocalTime().ToString("T", CultureInfo.CurrentCulture);
                }
            }
            if (pixels == null)
            {
                if (decodePixels != null && d.PictureMode == null)
                {
                    decodePixels = null;              // it ended with too little to keep
                    decodeForm.ShowPicture(null, "");
                }
                return;
            }
            if (ReferenceEquals(pixels, decodePixels) && words == decodePictureWords)
            {
                return;
            }
            Bitmap was = decodePicture;
            if (!ReferenceEquals(pixels, decodePixels) || was == null)
            {
                decodePicture = ToBitmap(pixels, wide, high);
                decodePixels = pixels;
            }
            decodePictureWords = words;
            decodeForm.ShowPicture(decodePicture, words);
            if (was != null && !ReferenceEquals(was, decodePicture))
            {
                was.Dispose();
            }
        }

        private void SaveDecoded()
        {
            string all = decodeForm.DecodedText;
            string name = "Decoded " + ((decodeBefore != null) ? decodeBefore.WhereText : "") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".txt";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            using (var dialog = new SaveFileDialog
            {
                Title = "Save the decoded text",
                Filter = "Text file (*.txt)|*.txt",
                FileName = name,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                OverwritePrompt = true,
            })
            {
                if (dialog.ShowDialog(decodeForm) != DialogResult.OK)
                {
                    return;
                }
                try
                {
                    File.WriteAllText(dialog.FileName, all + "\r\n", new UTF8Encoding(true));
                    AddDetail("Saved " + dialog.FileName + ".");
                }
                catch (Exception e)
                {
                    MessageBox.Show(decodeForm, "It could not be saved: " + e.Message, "Not saved", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        // ------------------------------------------------------------------
        // Keep

        // The last thing found that the channel is not set for; null when
        // there is none.
        private DecodeItem DecodeToKeep()
        {
            RadioStatus b = decodeBefore;
            for (int n = decodeItems.Count - 1; n >= 0 && b != null; n--)
            {
                DecodeItem i = decodeItems[n];
                if (i.Kind == DecodeKind.DmrData || i.Kind == DecodeKind.Digital || i.Earlier)
                {
                    continue;
                }
                if (i.Call != null)
                {
                    int tg = DmrTalkGroupNumber(i.Call);
                    bool set = b.Mode == "DMR" && (i.Call.Slot == 0 || i.Call.Slot == b.Slot) && (i.Call.ColourCode < 0 || i.Call.ColourCode == b.ColourCode) && (tg == 0 || tg == b.TalkGroup);
                    if (!set)
                    {
                        return i;
                    }
                }
                else if (b.Mode == "DMR")
                {
                    return i;
                }
            }
            return null;
        }

        private bool CanKeep(out string tip)
        {
            DecodeItem i = DecodeToKeep();
            tip = (i == null) ? "Leaves the radio on what was found.\nNothing found yet that this channel is not set for."
                : (i.Call != null) ? "Close, and leave the radio on " + DmrPlaceText(i.Call, "DMR")
                : "Close, and leave the radio's VFO here on FM";
            return i != null;
        }

        private void KeepDecoded(DecodeItem i)
        {
            if (Fresh() == null || worker == null)
            {
                SayScan("The radio is not connected, so it could not be left there.");
                return;
            }
            if (i.Call != null)
            {
                PutRadioOnDmrCall(i.Call, false, null, decodeBefore, decodeScanning);
                return;
            }
            RadioStatus b = decodeBefore;
            AddDetail("Decode Channel: asking the radio for " + b.FrequencyText + " on its VFO, on FM.");
            worker.Tune(b.FrequencyHz, RadioSettings.Modes[0], 0, b.TxHz, "0", "0");
        }
    }
}
