// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Messages page on DMR (docs/DMR-SMS.md in the firmware's repository,
// section 2): two keys over New message, APRS and DMR, say which kind the page
// shows and sends, each with its count of messages not yet seen. On DMR a
// conversation is with a DMR ID, named from the names list the DMR page keeps,
// or with a talk group; To takes a callsign, a DMR ID or "TG 3104", and a
// callsign with several IDs opens a short list to pick from, the one heard
// here most recently first. The DMR messenger (core/DmrMessages.cs) does the
// work; the DMR page and the caller's window open the page with To filled in
// (Send text).
//
// With "Show texts between other stations" ticked in Settings there is one
// more conversation, "Other stations": every text heard that was for somebody
// else, each with who sent it and who to. It is read, not written in: To
// stays empty, and a right-click on a text starts one to its sender.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private bool dmrShown;                 // the Messages page shows DMR's conversations
        private FlatButton aprsKey;
        private FlatButton dmrKey;
        private TextLabel conversationSub;     // under the title: a DMR conversation's ID and town
        private string dmrTextOldFirmware;         // the page's line for firmware without DMR texts; null when not
        private int dmrHeardCount = -1;
        private readonly Dictionary<int, DmrCall> dmrLastCall = new Dictionary<int, DmrCall>();

        // The messenger the page looks at.
        private IConversations ShownMessages
        {
            get { return dmrShown ? (IConversations)dmrMessages : messenger; }
        }

        // The DMR IDs of a callsign, from the names list; null without one.
        private List<int> DmrIdsFor(string call)
        {
            return (settings.DmrLookUpNames && dmrIds != null && dmrIds.Count > 0) ? dmrIds.IdsFor(call) : null;
        }

        // What the DMR messenger needs to know of the radio, every pass of the clock.
        private void DmrMessagesTick(LinkSnapshot s, bool connected)
        {
            RadioStatus r = connected ? s.Radio : null;
            string why = null;
            if (r == null)
            {
                why = "the radio is not connected";
            }
            else if (!r.KnowsDmrText)
            {
                why = "the radio needs firmware " + Connection.FirmwareForDmrText;
            }
            else if (r.Mode != "DMR")
            {
                why = "the radio is on an FM channel";
            }
            else if (s.Meter != null && s.Meter.Scanning)
            {
                why = "the radio is scanning";
            }
            dmrMessages.RadioReady = why == null;
            if (why != null)
            {
                dmrMessages.NotReadyWhy = why;
            }
            if (r != null && r.MyDmrId != 0)
            {
                dmrMessages.MyId = r.MyDmrId; // said on DMR only; kept while the radio is on FM
            }
            if (r != null && r.Mode == "DMR")
            {
                dmrMessages.Channel = r.ChannelName + ((r.Slot > 0) ? " TS" + r.Slot.ToString(CultureInfo.InvariantCulture) : "");
            }
            dmrMessages.Tick();

            string old = (r != null && !r.KnowsDmrText) ? "DMR text messages need firmware " + Connection.FirmwareForDmrText + " on the radio." : null;
            if (old != dmrTextOldFirmware)
            {
                dmrTextOldFirmware = old;
                if (dmrShown && messagesPage != null)
                {
                    FillConversation();
                }
            }
        }

        // ------------------------------------------------------------------
        // The two keys

        private Panel BuildMessageKindKeys()
        {
            var keys = new Panel { Dock = DockStyle.Top, Height = S(28), BackColor = Theme.Legend };
            aprsKey = new FlatButton { Text = "APRS", Compact = true, Height = S(28) };
            dmrKey = new FlatButton { Text = "DMR", Compact = true, Height = S(28) };
            aprsKey.Click += (s, e) => SetMessagesKind(false);
            dmrKey.Click += (s, e) => SetMessagesKind(true);
            keys.Resize += (s, e) =>
            {
                int gap = S(8);
                int half = (keys.Width - gap) / 2;
                aprsKey.SetBounds(0, 0, half, S(28));
                dmrKey.SetBounds(half + gap, 0, keys.Width - half - gap, S(28));
            };
            keys.Controls.Add(aprsKey);
            keys.Controls.Add(dmrKey);
            dmrShown = settings.MessagesDmr;
            return keys;
        }

        private void SetMessagesKind(bool dmr)
        {
            if (dmr == dmrShown)
            {
                return;
            }
            dmrShown = dmr;
            settings.MessagesDmr = dmr;
            SaveSettings();
            currentPeer = null;
            messageTo.Text = "";
            ApplyMessageKind();
            RefreshConversations();
            FillConversation();
            MarkConversationRead();
        }

        // The boxes to write in, for the kind shown.
        private void ApplyMessageKind()
        {
            messageTo.Cue = dmrShown ? "Callsign, DMR ID, TG" : "Callsign";
            messageTo.Box.MaxLength = dmrShown ? 12 : 9;
            messageText.Box.MaxLength = dmrShown ? DmrText.MaxLetters : Aprs.MaxMessageText;
            PlaceMessageKeys();
            ShowCharactersLeft();
            UpdateKindKeys();
        }

        private int UnreadOfKind(bool dmr)
        {
            int n = 0;
            foreach (ChatMessage m in unread)
            {
                if (m.IsDmr == dmr)
                {
                    n++;
                }
            }
            return n;
        }

        private void UpdateKindKeys()
        {
            if (aprsKey == null)
            {
                return;
            }
            int a = UnreadOfKind(false), d = UnreadOfKind(true);
            string aprs = "APRS" + ((a > 0) ? "  " + a.ToString(CultureInfo.InvariantCulture) : "");
            string dmr = "DMR" + ((d > 0) ? "  " + d.ToString(CultureInfo.InvariantCulture) : "");
            if (aprsKey.Text != aprs)
            {
                aprsKey.Text = aprs;
            }
            if (dmrKey.Text != dmr)
            {
                dmrKey.Text = dmr;
            }
            if (aprsKey.Lit == dmrShown || dmrKey.Lit != dmrShown)
            {
                aprsKey.Lit = !dmrShown;
                dmrKey.Lit = dmrShown;
                aprsKey.Invalidate();
                dmrKey.Invalidate();
            }
        }

        // ------------------------------------------------------------------
        // Names

        // The newest call heard here from each ID (the DMR page's list), for a
        // name the radio gave and when it was last heard.
        private DmrCall DmrLastCall(int id)
        {
            if (dmrCalls == null)
            {
                return null;
            }
            if (dmrCalls.Count != dmrHeardCount)
            {
                dmrHeardCount = dmrCalls.Count;
                dmrLastCall.Clear();
                foreach (DmrCall c in dmrCalls.Items)
                {
                    DmrCall had;
                    if (!dmrLastCall.TryGetValue(c.Id, out had) || c.StartUtc > had.StartUtc)
                    {
                        dmrLastCall[c.Id] = c;
                    }
                }
            }
            DmrCall found;
            return dmrLastCall.TryGetValue(id, out found) ? found : null;
        }

        // "W7ABC Kevin", "ID 3104123", "TG 3104 Arizona".
        private string MessagePeerTitle(string peer)
        {
            if (!dmrShown)
            {
                return peer;
            }
            bool group;
            int n = DmrMessages.PeerNumber(peer, out group);
            if (n == 0)
            {
                return peer;
            }
            if (group)
            {
                string tg = "TG " + n.ToString(CultureInfo.InvariantCulture);
                string name = DmrNaming.TalkGroupName(n, DmrTgName(n));
                return (name == tg) ? tg : tg + " " + name;
            }
            DmrCall last = DmrLastCall(n);
            return DmrNaming.Caller(DmrFind(n), (last != null) ? last.RadioName : "", n);
        }

        // Under the title: "DMR ID 3104123 · Phoenix, Arizona".
        private string MessagePeerSub(string peer)
        {
            if (peer == DmrMessages.OtherPeer)
            {
                return "Texts heard between other stations  \u00B7  right-click one to write to its sender";
            }
            bool group;
            int n = DmrMessages.PeerNumber(peer, out group);
            if (n == 0)
            {
                return "";
            }
            if (group)
            {
                return "A talk group: every radio listening to it gets what is sent here";
            }
            string from = DmrNaming.From(DmrFind(n));
            return "DMR ID " + n.ToString(CultureInfo.InvariantCulture) + ((from.Length > 0) ? "  ·  " + from : "");
        }

        // A text heard between other stations, or sent to a talk group, by
        // somebody else: it has a sender who can be written to.
        private static bool DmrHasSender(ChatMessage m)
        {
            return m != null && m.IsDmr && !m.Outgoing && m.Sender != 0 &&
                   (m.Peer == DmrMessages.OtherPeer || m.Peer.StartsWith("TG ", StringComparison.Ordinal));
        }

        // Over a message: "N7XYZ" in a talk group, "W7ABC to N7XYZ" between
        // other stations; "" in a conversation with one station.
        private string DmrSaidBy(ChatMessage m)
        {
            if (!DmrHasSender(m))
            {
                return "";
            }
            return (m.Peer == DmrMessages.OtherPeer && m.To != 0) ? DmrSenderName(m.Sender) + " to " + DmrSenderName(m.To) : DmrSenderName(m.Sender);
        }

        // A talk group message's sender: "N7XYZ", or "ID 3104123".
        private string DmrSenderName(int id)
        {
            DmrCall last = DmrLastCall(id);
            string call = DmrNaming.Callsign(DmrFind(id), (last != null) ? last.RadioName : "");
            return (call.Length > 0) ? call : DmrNaming.IdText(id);
        }

        // What goes in To for a conversation: its callsign when that names it
        // alone, otherwise its number; "TG 3104".
        private string DmrToText(string peer)
        {
            if (peer == DmrMessages.OtherPeer)
            {
                return ""; // nobody to write to: To is left for the person
            }
            bool group;
            int n = DmrMessages.PeerNumber(peer, out group);
            if (n == 0 || group)
            {
                return peer;
            }
            DmrIdRecord known = DmrFind(n);
            if (known != null && known.Callsign.Length > 0)
            {
                List<int> ids = DmrIdsFor(known.Callsign);
                if (ids != null && ids.Count == 1 && ids[0] == n)
                {
                    return known.Callsign;
                }
            }
            return n.ToString(CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------
        // Writing

        // A callsign with several DMR IDs: a short list under To, one line
        // each, the one heard here most recently first. Picking one sends.
        private void DmrPickFrom(List<int> ids)
        {
            var sorted = new List<int>(ids);
            sorted.Sort((a, b) =>
            {
                DmrCall ca = DmrLastCall(a), cb = DmrLastCall(b);
                DateTime ta = (ca != null) ? ca.StartUtc : DateTime.MinValue, tb = (cb != null) ? cb.StartUtc : DateTime.MinValue;
                int c = tb.CompareTo(ta);
                return (c != 0) ? c : a.CompareTo(b);
            });
            ContextMenuStrip menu = Menus.Make();
            foreach (int id in sorted)
            {
                int pick = id;
                DmrCall last = DmrLastCall(id);
                string from = DmrNaming.From(DmrFind(id));
                string heard = (last != null) ? "heard here " + HeardWhen(last.StartUtc) : "not heard here";
                Menus.Add(menu, id.ToString(CultureInfo.InvariantCulture) + "    " + ((from.Length > 0) ? from + "    " : "") + heard, () =>
                {
                    messageTo.Text = pick.ToString(CultureInfo.InvariantCulture);
                    SendMessageNow();
                });
            }
            menu.Show(messageTo, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
        }

        private static string HeardWhen(DateTime utc)
        {
            DateTime local = utc.ToLocalTime();
            DateTime today = DateTime.Now.Date;
            if (local.Date == today)
            {
                return "today " + local.ToString("HH:mm", CultureInfo.CurrentCulture);
            }
            return (local.Date == today.AddDays(-1)) ? "yesterday" : local.ToString("MMM d", CultureInfo.CurrentCulture);
        }

        // Send text, from the DMR page or a caller's window: the Messages page
        // on DMR, To filled in, ready to write.
        private void StartDmrMessageTo(int id)
        {
            ShowPage(messagesPage);
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            messageSearch.Text = "";
            if (!dmrShown)
            {
                dmrShown = true;
                settings.MessagesDmr = true;
                SaveSettings();
                ApplyMessageKind();
            }
            currentPeer = id.ToString(CultureInfo.InvariantCulture);
            RefreshConversations();
            ShowConversation(currentPeer);
            messageText.Box.Focus();
        }

        // A DMR message's own action: Send again when it was not delivered.
        private void SendDmrAgain(ChatMessage m)
        {
            if (m != null && dmrMessages.SendAgain(m))
            {
                AddDetail("DMR text " + m.Id + " to " + m.Peer + ": sent again, from the first try.");
            }
        }
    }
}
