// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The radio put where a DMR station was heard (firmware link 24): on the
// channel, the time slot, the colour code and the talk group of one of their
// calls, with one request, and then, when asked, the Messages page opened to
// write to them. Asked with Tune radio and text in the caller's window (their
// last call) and from the DMR page's right-click menu (the call of that row).
// Send text is the other way to write to them: it leaves the radio alone.
//
// The channel is the radio's own channel for the call: a DMR channel on the
// call's frequency, the one of the same name and number before any other.
// It is asked for in the zone the radio is in when that zone has it, else in
// the zone the call was heard in, else in All Channels. With no such channel
// (the call was heard on the VFO, or the channel is gone) the VFO is tuned.
// A private call heard has no talk group: the channel's own is left.
//
// What came of it is said under the band, with a Back key that puts the
// radio where it was: its channel with the time slot, colour code and talk
// group it had, scanning again if it was, or its VFO.

using System;
using System.Collections.Generic;
using System.Globalization;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private DmrCall dmrGoCall;           // the call the radio is being put on; null when none is asked
        private int dmrGoTextTo;             // the caller whose conversation opens once the radio is there; 0 for none
        private CallerForm dmrGoForm;        // the caller's window that asked: closed once the radio is there; null from the DMR page
        private RadioChannel dmrGoChannel;   // the channel asked for; null when the VFO is
        private int dmrGoZone;
        private bool dmrGoAllTried;          // it has been asked for in All Channels
        private RadioStatus dmrGoBefore;     // where the radio was when it was asked
        private bool dmrGoBeforeScanning;
        private RadioStatus dmrBackTo;       // where Back is taking the radio; null when it is not
        private bool dmrBackScan;
        private bool dmrGoAlready;           // the last asked found the radio there already: nothing was asked of it
        private RadioStatus dmrTalkGroupShownFor;            // what the display's talk group line was last worked out from
        private List<RadioTgList> dmrTalkGroupShownLists;

        // The talk group a call was heard on; 0 for a private call.
        private static int DmrTalkGroupNumber(DmrCall c)
        {
            return c.Private ? 0 : c.To;
        }

        // "Sun City DMR, time slot 2, colour code 1, talk group USA 3100".
        private string DmrPlaceText(DmrCall c, string where)
        {
            return where + ((c.Slot > 0) ? ", time slot " + c.Slot.ToString(CultureInfo.InvariantCulture) : "") +
                   ((c.ColourCode >= 0) ? ", colour code " + c.ColourCode.ToString(CultureInfo.InvariantCulture) : "") +
                   (c.Private ? "" : ", talk group " + DmrTalkGroupOf(c));
        }

        // Said to whoever asked: in the caller's window when it did, else
        // under the band.
        private void DmrGoSay(CallerForm asker, string why)
        {
            AddDetail("DMR: " + why);
            if (asker != null && !asker.IsDisposed)
            {
                ApiHears(why);
                asker.Say(why);
            }
            else
            {
                SayScan(why);
            }
        }

        // The radio's channel for a call, and the zone to ask for it in; null
        // when it has none. listed: the radio's channels have been read.
        private RadioChannel DmrChannelOf(DmrCall c, RadioStatus radio, out int zone, out bool listed)
        {
            zone = AllChannelsZone();
            List<RadioChannel> all;
            listed = channelsOf.TryGetValue(zone, out all); // never when there is no such zone yet
            if (!listed)
            {
                return null;
            }
            RadioChannel best = null;
            int bestFit = 0;
            foreach (RadioChannel ch in all)
            {
                if (ch.IsFm || ch.RxHz != c.FrequencyHz)
                {
                    continue;
                }
                int fit = 1 + ((ch.Name == c.Channel) ? 4 : 0) + ((ch.Number == c.ChannelNumber) ? 2 : 0) + ((c.TxHz > 0 && ch.TxHz == c.TxHz) ? 1 : 0);
                if (fit > bestFit)
                {
                    best = ch;
                    bestFit = fit;
                }
            }
            if (best == null)
            {
                return null;
            }
            int number = best.Number;
            List<RadioChannel> list;
            if (!radio.IsVfo && radio.Zone >= 0 && (radio.Channel == number || (channelsOf.TryGetValue(radio.Zone, out list) && list.Exists(x => x.Number == number))))
            {
                zone = radio.Zone;
            }
            else if (c.Zone >= 0 && c.ChannelNumber == number && zones != null && zones.Exists(z => z.Number == c.Zone) &&
                     (!channelsOf.TryGetValue(c.Zone, out list) || list.Exists(x => x.Number == number)))
            {
                zone = c.Zone;
            }
            return best;
        }

        // Tune radio and text, and the DMR page's menu. text: the Messages
        // page then opens to write to the caller. asker: the caller's window
        // the key is in.
        // standing: the radio as it was before Decode Channel, whose Keep this
        // is; what the radio says of itself is then not yet of its channel.
        private void PutRadioOnDmrCall(DmrCall c, bool text, CallerForm asker, RadioStatus standing = null, bool stoodScanning = false)
        {
            dmrGoAlready = false;
            if (c == null || dmrGoCall != null || dmrBackTo != null)
            {
                return; // the radio has not answered the last yet
            }
            LinkSnapshot now = Fresh();
            if (now == null || worker == null)
            {
                DmrGoSay(asker, "The radio is not connected, so it cannot be put on " + ((c.Channel.Length > 0) ? c.Channel : "that frequency") + ".");
                return;
            }
            RadioStatus radio = standing ?? now.Radio;
            if (!radio.KnowsDmrPlace)
            {
                DmrGoSay(asker, "Putting the radio where a station was heard needs " + Connection.FirmwareForDmrPlace + " on the radio. Send text writes to them from where the radio is.");
                return;
            }
            if (c.FrequencyHz <= 0)
            {
                DmrGoSay(asker, "The frequency of this call was not kept, so the radio cannot be put there.");
                return;
            }
            int zone;
            bool listed;
            RadioChannel saved = DmrChannelOf(c, radio, out zone, out listed);
            if (!listed && standing == null)
            {
                EnsureChannels();
                AskAllChannels();
                DmrGoSay(asker, "The radio's channels are still being read. Try again in a moment.");
                return;
            }
            bool scanning = (standing != null) ? stoodScanning : now.Meter != null && now.Meter.Scanning;
            int talkGroup = DmrTalkGroupNumber(c);
            bool onIt = (saved != null) ? !radio.IsVfo && radio.Channel == saved.Number
                                        : radio.IsVfo && radio.FrequencyHz == c.FrequencyHz && (c.TxHz == 0 || ((radio.TxHz > 0) ? radio.TxHz : radio.FrequencyHz) == c.TxHz);
            if (onIt && !scanning && radio.Mode == "DMR" && (c.Slot == 0 || radio.Slot == c.Slot) && (c.ColourCode < 0 || radio.ColourCode == c.ColourCode) &&
                (talkGroup == 0 || radio.TalkGroup == talkGroup))
            {
                dmrGoAlready = true;
                DmrGoArrived(c, text ? c.Id : 0, asker, "The radio is already on " + DmrPlaceText(c, (saved != null) ? saved.Name : radio.FrequencyText + " on its VFO") + ".", null, false);
                return;
            }

            dmrGoCall = c;
            dmrGoTextTo = text ? c.Id : 0;
            dmrGoForm = asker;
            dmrGoChannel = saved;
            dmrGoZone = zone;
            dmrGoAllTried = zone == AllChannelsZone();
            dmrGoBefore = radio;
            dmrGoBeforeScanning = scanning;
            if (saved != null)
            {
                AddDetail("DMR: asking the radio to switch to " + DmrPlaceText(c, saved.Name) + " (zone " + zone.ToString(CultureInfo.InvariantCulture) +
                          ", channel " + saved.Number.ToString(CultureInfo.InvariantCulture) + "), where " + DmrNaming.IdText(c.Id) + " was heard.");
                worker.Select(zone, saved.Number, c.Slot, c.ColourCode, talkGroup);
            }
            else
            {
                AddDetail("DMR: the radio has no DMR channel on " + RadioSettings.FrequencyText(c.FrequencyHz) + " MHz. Asking it to tune its VFO to " +
                          DmrPlaceText(c, RadioSettings.FrequencyText(c.FrequencyHz) + " MHz") + ", where " + DmrNaming.IdText(c.Id) + " was heard.");
                worker.TuneDmr(c.FrequencyHz, c.TxHz, c.Slot, c.ColourCode, talkGroup);
            }
        }

        // The radio is there: the window that asked closes, the Messages page
        // opens when a text was asked for, and the band says where the radio
        // is, with Back when it was somewhere else.
        private void DmrGoArrived(DmrCall c, int textTo, CallerForm asker, string said, RadioStatus before, bool beforeScanning)
        {
            AddDetail("DMR: " + said);
            if (asker != null && !asker.IsDisposed)
            {
                asker.Close();
            }
            if (textTo != 0)
            {
                StartDmrMessageTo(textTo);
            }
            if (before != null)
            {
                SayScan(said, "Back", () => DmrGoBack(before, beforeScanning), 20000, Tone.Green);
            }
            else
            {
                SayScan(said, null, null, 12000, Tone.Green);
            }
        }

        private void DmrGoForget()
        {
            dmrGoCall = null;
            dmrGoForm = null;
            dmrGoChannel = null;
            dmrGoBefore = null;
        }

        // The radio's answer to a change of channel. True when it was to this
        // page's request, or to its Back.
        private bool DmrSelectFinished(int zone, int channel, string result)
        {
            if (dmrBackTo != null && !dmrBackTo.IsVfo && zone == dmrBackTo.Zone && channel == dmrBackTo.Channel)
            {
                DmrBackDone(result);
                return true;
            }
            DmrCall c = dmrGoCall;
            RadioChannel ch = dmrGoChannel;
            if (c == null || ch == null || zone != dmrGoZone || channel != ch.Number)
            {
                return false;
            }
            CallerForm asker = dmrGoForm;
            if (result == "ok")
            {
                int textTo = dmrGoTextTo;
                RadioStatus before = dmrGoBefore;
                bool beforeScanning = dmrGoBeforeScanning;
                DmrGoForget();
                DmrGoArrived(c, textTo, asker, "The radio is on " + DmrPlaceText(c, ch.Name) + ".", before, beforeScanning);
                return true;
            }
            bool gone = result == "no such zone" || result == "no such channel";
            int all = AllChannelsZone();
            if (gone && !dmrGoAllTried && all != int.MinValue && worker != null)
            {
                // Not in that zone any more: All Channels has every channel.
                dmrGoAllTried = true;
                dmrGoZone = all;
                AddDetail("DMR: " + ch.Name + " is not in zone " + zone.ToString(CultureInfo.InvariantCulture) + " (" + result + "). Asking for it in All Channels.");
                worker.Select(all, ch.Number, c.Slot, c.ColourCode, DmrTalkGroupNumber(c));
                return true;
            }
            DmrGoForget();
            string why;
            if (gone)
            {
                ForgetChannels();
                EnsureChannels();
                why = "The radio's channels have changed since the list was read. The list is being read again: try again in a moment.";
            }
            else if (result == "FM")
            {
                why = ch.Name + " is an FM channel on the radio now, so it was not switched.";
            }
            else
            {
                why = WhyNot(result, "The radio is not connected, so it could not be switched.", "The radio did not switch: ");
            }
            DmrGoSay(asker, why);
            return true;
        }

        // The radio's answer to a tune of its VFO. True when it was to this
        // page's request, or to its Back.
        private bool DmrTuneFinished(long hz, bool ok, string result)
        {
            if (dmrBackTo != null && dmrBackTo.IsVfo && hz == dmrBackTo.FrequencyHz)
            {
                DmrBackDone(result);
                return true;
            }
            DmrCall c = dmrGoCall;
            if (c == null || dmrGoChannel != null || hz != c.FrequencyHz)
            {
                return false;
            }
            CallerForm asker = dmrGoForm;
            int textTo = dmrGoTextTo;
            RadioStatus before = dmrGoBefore;
            bool beforeScanning = dmrGoBeforeScanning;
            DmrGoForget();
            if (ok)
            {
                DmrGoArrived(c, textTo, asker, "The radio has no channel for it: its VFO is on " + DmrPlaceText(c, RadioSettings.FrequencyText(hz) + " MHz") +
                             ((c.TxHz == 0) ? ". The repeater's offset was not kept with this call: set it on the radio's display." : "."), before, beforeScanning);
            }
            else
            {
                DmrGoSay(asker, WhyNot(result, "The radio is not connected, so it could not be tuned.", "The radio did not tune: "));
            }
            return true;
        }

        // Back, under the band: the radio where it was before.
        private void DmrGoBack(RadioStatus was, bool wasScanning)
        {
            if (was == null || dmrGoCall != null || dmrBackTo != null)
            {
                return;
            }
            if (Fresh() == null || worker == null)
            {
                SayScan("The radio is not connected.");
                return;
            }
            dmrBackTo = was;
            dmrBackScan = wasScanning && !was.IsVfo;
            if (was.IsVfo)
            {
                AddDetail("DMR: asking the radio to go back to its VFO as it was: " + was.FrequencyText + " " + was.ModeText + ".");
                if (was.Mode == "DMR" && was.KnowsDmrPlace)
                {
                    worker.TuneDmr(was.FrequencyHz, was.TxHz, was.Slot, was.ColourCode, was.TalkGroup);
                }
                else
                {
                    worker.TuneBack(was);
                }
            }
            else
            {
                AddDetail("DMR: asking the radio to go back to " + was.WhereText + " (zone " + was.Zone.ToString(CultureInfo.InvariantCulture) +
                          ", channel " + was.Channel.ToString(CultureInfo.InvariantCulture) + ")" + (dmrBackScan ? ", and to scan again." : "."));
                // A scanning radio was on that channel for a moment only: the
                // channel as it is saved. Else as it was left, talk group and all.
                bool asLeft = was.Mode == "DMR" && !wasScanning;
                worker.Select(was.Zone, was.Channel, asLeft ? was.Slot : 0, asLeft ? was.ColourCode : -1, asLeft ? was.TalkGroup : 0);
            }
        }

        private void DmrBackDone(string result)
        {
            RadioStatus was = dmrBackTo;
            bool scan = dmrBackScan;
            dmrBackTo = null;
            if (result != "ok")
            {
                AddDetail("DMR: back: " + result + ".");
                SayScan((result == "no such zone" || result == "no such channel")
                    ? "The radio's channels have changed since: put it on its channel from the Channel page."
                    : WhyNot(result, "The radio is not connected, so it could not go back.", "The radio did not go back: "));
                return;
            }
            if (scan && worker != null)
            {
                scanStartAsked = true;
                scanStartAskedAt = Clock.Now;
                worker.Scan(Connection.ScanStart);
            }
            string said = "The radio is back on " + (was.IsVfo ? was.FrequencyText + ", on its VFO" : was.WhereText) + (scan ? ", scanning." : ".");
            AddDetail("DMR: " + said);
            SayScan(said, null, null, 12000, Tone.Green);
        }

        // POST /api/dmr/calls/tune: the DMR page's "Tune the radio to this
        // call", for a call named by its key.
        private ApiResponse ApiDmrTune(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string key = b["key"] as string;
            if (key == null)
            {
                return ApiBad("{\"key\": \"...\"}, as GET /api/dmr/calls names the call.");
            }
            DmrCall c = dmrCalls.Find(key) ?? ((dmrTalking != null && dmrTalking.Key == key) ? dmrTalking : null);
            if (c == null)
            {
                return ApiResponse.Error(404, "There is no call " + key + " in the list.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsDmrPlace)
            {
                return ApiNeedsFirmware(Connection.FirmwareForDmrPlace);
            }
            PutRadioOnDmrCall(c, false, null);
            if (dmrGoAlready)
            {
                return ApiOk(new JsonObject { { "already", true } });
            }
            return ApiAsked(call, (dmrGoChannel != null) ? "SELECT" : "SET:" + Connection.SetTune);
        }

        // The talk group the radio is on, for the display: "TG USA 3100" and
        // "TG 3100"; a private call picked on the radio "PRIVATE 3186234".
        private void ShowRadioTalkGroup(RadioStatus radio)
        {
            // Asked with every look at the radio's lights: worked out again
            // only when the talk group changes, or the radio's names for
            // talk groups have been read.
            if (ReferenceEquals(radio, dmrTalkGroupShownFor) && ReferenceEquals(dmrTgLists, dmrTalkGroupShownLists))
            {
                return;
            }
            dmrTalkGroupShownFor = radio;
            dmrTalkGroupShownLists = dmrTgLists;
            if (radio == null || radio.Mode != "DMR" || (radio.TalkGroup == 0 && radio.PrivateTo == 0))
            {
                header.SetTalkGroup("", "");
                return;
            }
            if (radio.TalkGroup == 0)
            {
                string to = "PRIVATE " + radio.PrivateTo.ToString(CultureInfo.InvariantCulture);
                header.SetTalkGroup(to, to);
                return;
            }
            string name = DmrNaming.TalkGroupName(radio.TalkGroup, DmrTgName(radio.TalkGroup));
            header.SetTalkGroup(name.StartsWith("TG ", StringComparison.Ordinal) ? name : "TG " + name,
                                "TG " + radio.TalkGroup.ToString(CultureInfo.InvariantCulture));
        }
    }
}
