// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// DMR text messages: the conversations, the tries, the receipts, the file
// (docs/DMR-SMS.md in the firmware's repository, sections 2 and 3.3).
//
// One conversation for each DMR ID, and one for each talk group ("TG 3104").
// A text for this radio's own ID, or for a talk group, heard on the channel
// the radio is on, joins its conversation. The receipt of the layer below is
// sent by the link itself (ConnectionDmr.cs); Motorola's own receipt, a second
// small packet, is sent from here.
//
// Texts between two other stations are not kept, unless Settings asks for
// them (ShowOthers). They then go to one conversation, "Other stations", each
// with who sent it and who it was to, quietly: no sound, nothing counted as
// new, and never an answer of any kind, since a receipt is only for a text to
// this radio's own ID. The radio hears them as it hears any text: on the
// channel and time slot it is on. They have a limit of their own, so that a
// busy channel cannot push the person's own conversations out of the file.
//
// A text to a station goes up to three times, each a different way, until a
// receipt comes:
//   1. the way that station itself last sent, or last answered to, if known;
//   2. then the ways for the form chosen in Settings, in turn. For Motorola's
//      form: half-rate blocks without the link's receipt, asking Motorola's
//      own (the plainest form a factory capture shows); then three-quarter
//      rate asking both; then half rate asking both.
// A text to a talk group, or with receipts turned off, goes once, and is then
// "Sent". While the radio cannot send (on FM, scanning, the slot busy) the
// text waits, and goes by itself when it can; Stop takes it back.
// Nothing here waits: Tick() is called every few tens of milliseconds.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    // How a text goes or came: its form, the blocks' rate, and the receipts asked.
    public sealed class DmrWay
    {
        public DmrTextForm Form;
        public int Rate = DmrKind.HalfRate;
        public bool Link;      // the layer below's receipt (data with receipt)
        public bool Motorola;  // Motorola's own receipt

        public bool WantsAnswer { get { return Link || Motorola; } }

        public string Code
        {
            get
            {
                string f = (Form == DmrTextForm.Standard) ? "S" : (Form == DmrTextForm.ShortData) ? "D" : "M";
                string r = (Rate == DmrKind.ThreeQuarter) ? "3" : (Rate == DmrKind.FullRate) ? "1" : "2";
                return f + r + (Link ? "L" : "") + (Motorola ? "R" : "");
            }
        }

        public static DmrWay Parse(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length < 2)
            {
                return null;
            }
            var w = new DmrWay
            {
                Form = (code[0] == 'S') ? DmrTextForm.Standard : (code[0] == 'D') ? DmrTextForm.ShortData : DmrTextForm.Motorola,
                Rate = (code[1] == '3') ? DmrKind.ThreeQuarter : (code[1] == '1') ? DmrKind.FullRate : DmrKind.HalfRate,
                Link = code.IndexOf('L') >= 2,
                Motorola = code.IndexOf('R') >= 2,
            };
            return w;
        }

        public bool Same(DmrWay o)
        {
            return o != null && o.Code == Code;
        }

        // "Motorola, half rate, Motorola's receipt asked".
        public string Describe()
        {
            string receipt = (Link && Motorola) ? "both receipts asked" : Link ? "with receipt" : Motorola ? "Motorola's receipt asked" : "without receipt";
            return DmrText.FormName(Form) + ", " + DmrKind.Rate(Rate) + ", " + receipt;
        }

        // The tries for a station that has never texted, in the form chosen.
        public static List<DmrWay> Defaults(DmrTextForm form)
        {
            switch (form)
            {
                case DmrTextForm.Standard:
                    return new List<DmrWay>
                    {
                        new DmrWay { Form = form, Rate = DmrKind.HalfRate, Link = true },
                        new DmrWay { Form = form, Rate = DmrKind.ThreeQuarter, Link = true },
                        new DmrWay { Form = form, Rate = DmrKind.HalfRate, Link = false },
                    };
                case DmrTextForm.ShortData:
                    return new List<DmrWay>
                    {
                        new DmrWay { Form = form, Rate = DmrKind.ThreeQuarter, Link = true },
                        new DmrWay { Form = form, Rate = DmrKind.HalfRate, Link = true },
                        new DmrWay { Form = form, Rate = DmrKind.ThreeQuarter, Link = false },
                    };
                default:
                    return new List<DmrWay>
                    {
                        new DmrWay { Form = form, Rate = DmrKind.HalfRate, Link = false, Motorola = true },
                        new DmrWay { Form = form, Rate = DmrKind.ThreeQuarter, Link = true, Motorola = true },
                        new DmrWay { Form = form, Rate = DmrKind.HalfRate, Link = true, Motorola = true },
                    };
            }
        }
    }

    public sealed class DmrMessages : IConversations
    {
        public const int MaxTries = 3;
        public const int LinkWaitMs = 5000;        // for the receipt of the layer below: it comes within a second
        public const int MotorolaWaitMs = 15000;   // for Motorola's: it comes a few seconds later
        public const int RefusalWaitMs = 10000;    // before the radio is asked again after it said it could not
        public const int NotConnectedWaitMs = 3000;
        public const int MaxResends = 2;           // a try sent again at once for bursts the chip did not take
        public const int CopyWindowMs = 10 * 60 * 1000; // the same text from the same station within this is a copy
        public const int UnreadableWindowMs = 30000;
        public const int MaxKept = 2000;
        public const int MaxOthersKept = 500;      // of the texts between other stations
        public const string OtherPeer = "Other stations"; // their conversation
        public const string Unreadable = "A text arrived that could not be read";

        private readonly IClock clock;
        private readonly Func<DmrJob, bool, bool> transmit;
        private readonly Action<DmrJob> withdraw;
        private readonly List<ChatMessage> all = new List<ChatMessage>();
        private readonly Dictionary<string, long> seenAt = new Dictionary<string, long>();
        private readonly Dictionary<int, DmrWay> stations = new Dictionary<int, DmrWay>();
        private int number;

        // transmit(job, first): hand a transmission to the radio, at the front
        // when first; false when there is no radio to give it to.
        // withdraw(job): take back a job not yet with the radio.
        public DmrMessages(IClock clock, Func<DmrJob, bool, bool> transmit, Action<DmrJob> withdraw = null)
        {
            this.clock = clock;
            this.transmit = transmit;
            this.withdraw = withdraw;
            number = new Random().Next(1, 0x7FFF);
        }

        // This radio's DMR ID (INFO's myid=); 0 when the radio has not said it.
        public int MyId { get; set; }

        // The radio is connected, on a DMR channel, with firmware that sends DMR data.
        public bool RadioReady { get; set; }

        // Why it is not, in a few words: "the radio is on an FM channel".
        public string NotReadyWhy { get; set; } = "the radio is not connected";

        // The channel the radio is on, for "Delivered, on ...".
        public string Channel { get; set; } = "";

        // Settings: ask for receipts; the form for a station that has never texted.
        public bool AskReceipt { get; set; } = true;
        public DmrTextForm NewForm { get; set; } = DmrTextForm.Motorola;

        // Settings: texts between two other stations are kept, under OtherPeer.
        public bool ShowOthers { get; set; }

        // The DMR IDs registered to a callsign (DmrIds.IdsFor); null when there is no list.
        public Func<string, List<int>> IdsForCall { get; set; }

        public IList<ChatMessage> All { get { return all.AsReadOnly(); } }

        public event Action<ChatMessage> Changed;
        public event Action<ChatMessage> Arrived;
        public event Action<string> Detail;

        // ------------------------------------------------------------------
        // The conversations

        public static string TalkGroupPeer(int tg)
        {
            return "TG " + tg.ToString(CultureInfo.InvariantCulture);
        }

        // "TG 3104" → 3104, true; "3104123" → 3104123, false; 0 when neither.
        public static int PeerNumber(string peer, out bool group)
        {
            group = false;
            string s = (peer ?? "").Trim();
            if (s.StartsWith("TG", StringComparison.OrdinalIgnoreCase))
            {
                group = true;
                s = s.Substring(2).Trim();
            }
            int n;
            if (s.Length == 0 || s.Length > 8 || !int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > DmrTalker.MaxId)
            {
                return 0;
            }
            return n;
        }

        public List<string> Peers()
        {
            var last = new Dictionary<string, DateTime>();
            foreach (ChatMessage m in all)
            {
                DateTime t;
                if (!last.TryGetValue(m.Peer, out t) || m.WhenUtc > t)
                {
                    last[m.Peer] = m.WhenUtc;
                }
            }
            var peers = new List<string>(last.Keys);
            peers.Sort((a, b) =>
            {
                int c = last[b].CompareTo(last[a]);
                return (c != 0) ? c : string.CompareOrdinal(a, b);
            });
            return peers;
        }

        public List<ChatMessage> With(string peer)
        {
            return all.FindAll(m => m.Peer == peer);
        }

        // What To says, as the peer a text goes to: an ID, "TG n", or a
        // callsign with one ID in the names list. Null and why not otherwise;
        // ids: a callsign's IDs when it has several, for a list to pick from.
        public string ResolveTo(string to, out string problem, out List<int> ids)
        {
            problem = null;
            ids = null;
            string s = (to ?? "").Trim();
            bool group;
            int n = PeerNumber(s, out group);
            if (n > 0)
            {
                return group ? TalkGroupPeer(n) : n.ToString(CultureInfo.InvariantCulture);
            }
            if (s.Length == 0)
            {
                problem = "Write who it is to: a callsign, a DMR ID, or TG and a talk group.";
                return null;
            }
            List<int> found = (IdsForCall != null) ? IdsForCall(s) : null;
            if (found == null)
            {
                problem = "\"" + s + "\" is not a DMR ID. Without the DMR names list, To takes IDs only (Settings, DMR).";
                return null;
            }
            if (found.Count == 1)
            {
                return found[0].ToString(CultureInfo.InvariantCulture);
            }
            if (found.Count > 1)
            {
                ids = found;
                problem = s.ToUpperInvariant() + " has " + found.Count.ToString(CultureInfo.InvariantCulture) + " DMR IDs: pick the one to write to.";
                return null;
            }
            problem = "\"" + s.ToUpperInvariant() + "\" is not in the DMR names list. Write its DMR ID instead.";
            return null;
        }

        // Writes a text. Null and a reason when it cannot be.
        public ChatMessage Send(string to, string text, out string problem)
        {
            List<int> ids;
            string peer = ResolveTo(to, out problem, out ids);
            if (peer == null)
            {
                return null;
            }
            string clean = DmrText.CleanToSend(text);
            if (clean.Length == 0)
            {
                problem = "There is nothing to send.";
                return null;
            }
            number = (number % 0x7FFF) + 1;
            var m = new ChatMessage
            {
                IsDmr = true,
                Peer = peer,
                Outgoing = true,
                Text = clean,
                Id = number.ToString(CultureInfo.InvariantCulture),
                WhenUtc = DateTime.UtcNow,
                State = MessageState.Waiting,
                NextTryAt = clock.NowMs,
            };
            Add(m);
            Tick();
            return m;
        }

        // No more tries for a text still going out: "Not delivered: stopped".
        // A copy with the radio already cannot be taken back.
        public bool Stop(ChatMessage m)
        {
            if (m == null || !m.GoingOut || !all.Contains(m))
            {
                return false;
            }
            m.State = MessageState.Failed;
            m.AnswerBy = 0;
            m.Note = (m.Tries == 0) ? "stopped before it was sent" : "stopped after " + Tries(m.Tries);
            if (m.Job != null && withdraw != null)
            {
                withdraw(m.Job);
            }
            Changed?.Invoke(m);
            return true;
        }

        // A text not delivered, from the start again.
        public bool SendAgain(ChatMessage m)
        {
            if (m == null || !m.Outgoing || m.State != MessageState.Failed || !all.Contains(m))
            {
                return false;
            }
            m.State = MessageState.Waiting;
            m.Tries = 0;
            m.TryIndex = 0;
            m.Resends = 0;
            m.Note = "";
            m.NextTryAt = clock.NowMs;
            Changed?.Invoke(m);
            Tick();
            return true;
        }

        public int Remove(string peer, ICollection<ChatMessage> only = null)
        {
            int removed = 0;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                ChatMessage m = all[i];
                if (m.Peer != peer || (only != null && !only.Contains(m)))
                {
                    continue;
                }
                if (m.Job != null && withdraw != null)
                {
                    withdraw(m.Job);
                }
                all.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        // The ways a text is tried, in order.
        private List<DmrWay> Ways(ChatMessage m)
        {
            bool group;
            int n = PeerNumber(m.Peer, out group);
            DmrWay known = null;
            if (!group)
            {
                stations.TryGetValue(n, out known);
            }
            if (group || !AskReceipt)
            {
                return new List<DmrWay> { new DmrWay { Form = (known != null) ? known.Form : NewForm, Rate = (known != null) ? known.Rate : DmrKind.HalfRate } };
            }
            var ways = new List<DmrWay>();
            if (known != null)
            {
                var first = new DmrWay { Form = known.Form, Rate = known.Rate, Link = known.Link, Motorola = known.Form == DmrTextForm.Motorola };
                ways.Add(first);
            }
            foreach (DmrWay w in DmrWay.Defaults((known != null) ? known.Form : NewForm))
            {
                if (ways.Count < MaxTries && !ways.Exists(x => x.Same(w)))
                {
                    ways.Add(w);
                }
            }
            return ways;
        }

        // The way a station's texts last went or came, if known.
        public DmrWay KnownWay(int id)
        {
            DmrWay w;
            return stations.TryGetValue(id, out w) ? w : null;
        }

        // ------------------------------------------------------------------
        // Going out

        public void Tick()
        {
            long now = clock.NowMs;
            foreach (ChatMessage m in all)
            {
                if (!m.IsDmr || !m.Outgoing || m.Job != null)
                {
                    continue;
                }

                // No answer to the last try in time: the next way, or given up.
                if (m.State == MessageState.Sent && m.AnswerBy > 0 && now >= m.AnswerBy)
                {
                    m.AnswerBy = 0;
                    m.TryIndex++;
                    if (m.TryIndex >= Ways(m).Count)
                    {
                        m.State = MessageState.Failed;
                        m.Note = "no answer after " + Tries(m.Tries);
                        Detail?.Invoke("DMR text " + m.Id + " to " + m.Peer + ": no answer after " + Tries(m.Tries) + ".");
                        Changed?.Invoke(m);
                        continue;
                    }
                    m.State = MessageState.Waiting;
                    m.Note = "";
                    m.NextTryAt = now;
                    Changed?.Invoke(m);
                }

                if (m.State != MessageState.Waiting || now < m.NextTryAt)
                {
                    continue;
                }

                if (!RadioReady || MyId == 0)
                {
                    string why = RadioReady ? "the radio has not said its DMR ID" : NotReadyWhy;
                    if (m.Note != why)
                    {
                        m.Note = why;
                        Changed?.Invoke(m);
                    }
                    m.NextTryAt = now + NotConnectedWaitMs;
                    continue;
                }

                List<DmrWay> ways = Ways(m);
                DmrWay way = ways[Math.Min(m.TryIndex, ways.Count - 1)];
                DmrJob job = Job(m, way);
                if (transmit(job, false))
                {
                    m.Job = job;
                    m.Way = way.Code;
                    m.Note = "";
                    Changed?.Invoke(m);
                }
                else
                {
                    if (m.Note != "the radio is not connected")
                    {
                        m.Note = "the radio is not connected";
                        Changed?.Invoke(m);
                    }
                    m.NextTryAt = now + NotConnectedWaitMs;
                }
            }
        }

        private DmrJob Job(ChatMessage m, DmrWay way)
        {
            bool group;
            int to = PeerNumber(m.Peer, out group);
            int n = int.Parse(m.Id, NumberStyles.None, CultureInfo.InvariantCulture);
            byte[] payload = DmrText.Write(way.Form, MyId, to, group, m.Text, n, way.Motorola);
            var h = new DmrDataHeader
            {
                Group = group,
                To = to,
                From = MyId,
                Sap = (way.Form == DmrTextForm.ShortData) ? DmrData.SapShortData : DmrData.SapPacket,
                Resync = true,
                Sequence = n & 7,
                Fragment = way.Link ? 8 : 0,
            };
            if (way.Form == DmrTextForm.ShortData)
            {
                h.Format = DmrFormat.ShortData;
                h.ReceiptWanted = way.Link;
                h.ShortFormat = DmrText.ShortFormatUtf16;
            }
            else
            {
                h.Format = way.Link ? DmrFormat.Confirmed : DmrFormat.Unconfirmed;
                h.ReceiptWanted = way.Link;
            }
            return new DmrJob
            {
                Bursts = DmrData.Bursts(h, payload, way.Rate, DmrData.LeadIn),
                Label = "text " + m.Id + " to " + m.Peer + ", try " + (m.TryIndex + 1).ToString(CultureInfo.InvariantCulture) + " (" + way.Describe() + ")",
            };
        }

        // What the radio said about a job: "ok", or why not.
        public void OnSendFinished(DmrJob job, string result)
        {
            long now = clock.NowMs;
            ChatMessage m = all.Find(x => ReferenceEquals(x.Job, job));
            if (m == null)
            {
                return; // a receipt of ours
            }
            m.Job = null;
            if (m.State != MessageState.Waiting)
            {
                return; // stopped, or answered, while the radio had it
            }
            if (result == "withdrawn")
            {
                return;
            }
            if (result == "ok")
            {
                if (job.Spi > 0 && m.Resends < MaxResends)
                {
                    m.Resends++;
                    m.NextTryAt = now;
                    Detail?.Invoke("DMR text " + m.Id + ": the chip did not take " + job.Spi.ToString(CultureInfo.InvariantCulture) + " of its bursts; sent again.");
                    return;
                }
                m.Resends = 0;
                m.Tries++;
                m.Via = Channel;
                DmrWay way = DmrWay.Parse(m.Way);
                m.State = MessageState.Sent;
                m.AnswerBy = (way != null && way.WantsAnswer) ? now + (way.Motorola ? MotorolaWaitMs : LinkWaitMs) : 0;
                Changed?.Invoke(m);
                return;
            }
            switch (result)
            {
                case "link lost":
                case "no answer from the radio":
                    m.Note = "the radio is not connected";
                    m.NextTryAt = now + NotConnectedWaitMs;
                    break;
                case "no repeater":
                    m.Tries++;
                    m.TryIndex++;
                    m.Note = "the repeater did not answer";
                    if (m.TryIndex >= Ways(m).Count)
                    {
                        m.State = MessageState.Failed;
                    }
                    m.NextTryAt = now + RefusalWaitMs;
                    break;
                case "not my id":
                case "too long":
                case "bad frame":
                    m.State = MessageState.Failed;
                    m.Note = "the radio says " + RefusalText(result);
                    break;
                default:
                    m.Note = RefusalText(result);
                    m.NextTryAt = now + RefusalWaitMs;
                    break;
            }
            Changed?.Invoke(m);
        }

        // The radio's reasons (DMRTX no), in words.
        public static string RefusalText(string result)
        {
            switch (result)
            {
                case "FM": return "the radio is on an FM channel";
                case "scanning": return "the radio is scanning";
                case "RX only": return "the channel is receive only";
                case "out of band": return "the channel is outside the amateur bands";
                case "radio busy": return "the radio is busy";
                case "chan. busy": return "the channel is busy";
                case "sending": return "the radio is sending something else";
                case "no repeater": return "the repeater did not answer";
                case "not my id": return "the text did not carry the radio's own DMR ID";
                case "too long": return "the text is too long";
                case "bad frame": return "the bursts were not valid";
                default: return result;
            }
        }

        private static string Tries(int n)
        {
            return n.ToString(CultureInfo.InvariantCulture) + ((n == 1) ? " try" : " tries");
        }

        // ------------------------------------------------------------------
        // Coming in

        // A message the link put together, and whether it sent the receipt.
        public void OnPacket(DmrPacket p, bool receiptSent)
        {
            DmrDataHeader h = p.Header;
            long now = clock.NowMs;

            if (h.Format == DmrFormat.Response)
            {
                Detail?.Invoke("DMR " + h.Describe() + ".");
                if (MyId != 0 && h.To == MyId && h.ResponseClass == 0)
                {
                    Answered(h.From, w => w.Link, "the receipt");
                }
                return;
            }

            DmrTextRead r = DmrText.Read(p);
            if (r == null)
            {
                return;
            }
            bool forGroup = h.Group;
            bool forMe = !h.Group && MyId != 0 && h.To == MyId;
            bool other = !forMe && !forGroup; // between two other stations
            string line = "DMR " + (r.MotorolaReceipt ? "Motorola receipt" : (r.Text != null) ? "text" : "data") +
                          " from " + h.From.ToString(CultureInfo.InvariantCulture) + " to " + (h.Group ? "TG " : "") + h.To.ToString(CultureInfo.InvariantCulture) + ": " +
                          DmrText.FormName(r.Form) + ", " + (p.Rate != 0 ? DmrKind.Rate(p.Rate) : "no blocks") + ", " +
                          (h.Format == DmrFormat.Confirmed || h.ReceiptWanted ? "with receipt" + (receiptSent ? " (sent)" : (forMe ? " (not sent: " + (p.Complete && p.CrcOk ? "the radio could not take it" : "not whole") + ")" : "")) : "without receipt") +
                          (r.MotorolaReceiptWanted ? ", Motorola's receipt asked" : "") +
                          ", lead-in " + p.LeadIn.ToString(CultureInfo.InvariantCulture) +
                          ", " + (p.Complete ? "put together" : p.BlocksMissing.ToString(CultureInfo.InvariantCulture) + " blocks missing") +
                          (p.CrcOk ? "" : ", checksum wrong") +
                          (p.BlockChecksBad > 0 ? ", " + p.BlockChecksBad.ToString(CultureInfo.InvariantCulture) + " block checksums wrong" : "") +
                          (r.Other != null ? ", " + r.Other : "") + ".";
            Detail?.Invoke(line);

            if ((other && !ShowOthers) || h.From == MyId)
            {
                return; // between other stations and not asked for, or this radio's own coming back
            }

            if (r.MotorolaReceipt)
            {
                if (forMe)
                {
                    Answered(h.From, w => w.Motorola, "Motorola's receipt");
                }
                return;
            }

            string peer = other ? OtherPeer : forGroup ? TalkGroupPeer(h.To) : h.From.ToString(CultureInfo.InvariantCulture);
            int to = other ? h.To : 0;
            string pair = h.From.ToString(CultureInfo.InvariantCulture) + "\u0001" + h.To.ToString(CultureInfo.InvariantCulture);

            if (r.Text == null || !p.Complete)
            {
                if (r.Other != null && r.Text == null && p.Complete && p.CrcOk)
                {
                    return; // whole, and not a text: a position, a registration
                }
                Detail?.Invoke("Its bytes: header " + DmrData.Hex(p.HeaderBytes, 0, p.HeaderBytes.Length) +
                               ((p.Data != null && p.Data.Length > 0) ? "; data " + DmrData.Hex(p.Data, 0, p.Data.Length) : "") + ".");
                string ukey = peer + "\u0002" + (other ? pair : "");
                long uwhen;
                if (seenAt.TryGetValue(ukey, out uwhen) && now - uwhen < UnreadableWindowMs)
                {
                    return;
                }
                seenAt[ukey] = now;
                AddReceived(peer, Unreadable, h.From, to, "", p);
                return;
            }

            // Motorola's receipt, every copy: the sender may have missed the last.
            if (forMe && r.MotorolaReceiptWanted)
            {
                number = (number % 0x7FFF) + 1;
                byte[] receipt = DmrText.WriteMotorolaReceipt(MyId, h.From, r.MotorolaSequence, number);
                var rh = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = DmrData.SapPacket, To = h.From, From = MyId };
                var job = new DmrJob
                {
                    Bursts = DmrData.Bursts(rh, receipt, DmrKind.HalfRate, DmrData.LeadIn),
                    Label = "Motorola's receipt to " + h.From.ToString(CultureInfo.InvariantCulture) + " for number " + r.MotorolaSequence.ToString(CultureInfo.InvariantCulture),
                };
                transmit(job, true);
            }

            // How it came. What a station sent to this radio is how it is
            // written to; what it sent to somebody else changes nothing.
            var came = new DmrWay
            {
                Form = r.Form,
                Rate = (p.Rate != 0) ? p.Rate : DmrKind.HalfRate,
                Link = h.Format == DmrFormat.Confirmed || h.ReceiptWanted,
                Motorola = r.MotorolaReceiptWanted,
            };
            if (forMe)
            {
                stations[h.From] = came;
            }

            // Shown once.
            string key = peer + "\u0001" + pair + "\u0001" + r.PacketId.ToString(CultureInfo.InvariantCulture) + "\u0001" + r.Text;
            long when;
            if (seenAt.TryGetValue(key, out when) && now - when < CopyWindowMs)
            {
                Detail?.Invoke("A copy of a text already shown.");
                return;
            }
            seenAt[key] = now;
            ChatMessage got = AddReceived(peer, r.Text, h.From, to, forGroup ? "" : came.Code, p);
            if (other)
            {
                // Quietly: on the page and in the file, and not announced.
                Detail?.Invoke("Its text, between other stations: " + r.Text);
                return;
            }
            Arrived?.Invoke(got);
        }

        private ChatMessage AddReceived(string peer, string text, int from, int to, string way, DmrPacket p)
        {
            var m = new ChatMessage
            {
                IsDmr = true,
                Peer = peer,
                Outgoing = false,
                Text = text,
                Id = "",
                Sender = from,
                To = to,
                Way = way,
                Via = Channel,
                WhenUtc = DateTime.UtcNow,
                State = MessageState.Received,
            };
            Add(m);
            return m;
        }

        // A receipt from a station: the oldest text to it still waiting for
        // one of that kind is delivered.
        private void Answered(int from, Predicate<DmrWay> kind, string what)
        {
            string peer = from.ToString(CultureInfo.InvariantCulture);
            foreach (ChatMessage m in all)
            {
                if (!m.Outgoing || m.Peer != peer || !(m.State == MessageState.Sent && m.AnswerBy > 0 || m.State == MessageState.Waiting && m.Tries > 0))
                {
                    continue;
                }
                DmrWay way = DmrWay.Parse(m.Way);
                if (way == null || !kind(way))
                {
                    continue;
                }
                m.State = MessageState.Delivered;
                m.AnswerBy = 0;
                m.Note = "";
                if (m.Job != null && withdraw != null)
                {
                    withdraw(m.Job);
                }
                stations[from] = way;
                Detail?.Invoke("DMR text " + m.Id + " to " + peer + " delivered: " + what + " came, for " + way.Describe() + ".");
                Changed?.Invoke(m);
                return;
            }
        }

        // ------------------------------------------------------------------
        // The words under a message

        public static string StateText(ChatMessage m)
        {
            string via = (m.Via.Length > 0) ? ", on " + m.Via : "";
            switch (m.State)
            {
                case MessageState.Received:
                    return ((m.Peer == OtherPeer) ? "Heard" : "Received") + via;
                case MessageState.Waiting:
                    if (m.Job != null)
                    {
                        return (m.Tries > 0) ? "Sending, try " + (m.Tries + 1).ToString(CultureInfo.InvariantCulture) + " of " + MaxTries.ToString(CultureInfo.InvariantCulture) : "Sending";
                    }
                    return (m.Note.Length > 0) ? "Waiting: " + m.Note : "Waiting to be sent";
                case MessageState.Sent:
                    if (m.AnswerBy > 0)
                    {
                        return (m.Tries > 1) ? "Sending, try " + m.Tries.ToString(CultureInfo.InvariantCulture) + " of " + MaxTries.ToString(CultureInfo.InvariantCulture) : "Sending";
                    }
                    return "Sent" + via;
                case MessageState.Delivered:
                    return "Delivered" + via;
                default:
                    return "Not delivered" + ((m.Note.Length > 0) ? ": " + m.Note : "");
            }
        }

        // ------------------------------------------------------------------
        // Kept

        // Texts read back from the file at start. One still going out when the
        // program closed was not delivered as far as anyone knows. What each
        // station sent and answered to is remembered from them.
        public void Load(IEnumerable<ChatMessage> saved)
        {
            foreach (ChatMessage m in saved)
            {
                m.IsDmr = true;
                if (m.Outgoing && m.State == MessageState.Waiting)
                {
                    m.State = MessageState.Failed;
                    m.Note = (m.Tries > 0) ? "the program was closed before an answer came" : "the program was closed before it was sent";
                }
                all.Add(m);
                bool group;
                int n = PeerNumber(m.Peer, out group);
                DmrWay way = DmrWay.Parse(m.Way);
                if (!group && n > 0 && way != null && (m.State == MessageState.Received || m.State == MessageState.Delivered))
                {
                    stations[n] = way;
                }
                int id;
                if (m.Outgoing && int.TryParse(m.Id, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > number)
                {
                    number = id % 0x7FFF;
                }
            }
            Trim();
        }

        private void Add(ChatMessage m)
        {
            all.Add(m);
            Trim();
            Changed?.Invoke(m);
        }

        private void Trim()
        {
            // The texts between other stations first, the oldest of them, to
            // their own limit.
            int others = 0;
            foreach (ChatMessage m in all)
            {
                if (m.Peer == OtherPeer)
                {
                    others++;
                }
            }
            for (int i = 0; others > MaxOthersKept && i < all.Count;)
            {
                if (all[i].Peer == OtherPeer)
                {
                    all.RemoveAt(i);
                    others--;
                }
                else
                {
                    i++;
                }
            }
            if (all.Count > MaxKept)
            {
                all.RemoveRange(0, all.Count - MaxKept);
            }
        }
    }

    // DMR conversations on disk: dmr-messages.txt, one message to a line, in
    // the shape of messages.txt, written whole after every change.
    //   time <tab> in|out <tab> peer <tab> number <tab> state <tab> tries <tab> note <tab> sender <tab> way <tab> channel <tab> to <tab> text
    // A text still waiting for an answer is written as waiting. "to" is the
    // DMR ID a text between other stations was for, 0 for every other; a line
    // written before there was one (11 columns) is read without it.
    public sealed class DmrMessageFile
    {
        public const string FileName = "dmr-messages.txt";
        private readonly string path;

        public DmrMessageFile(string folder)
        {
            path = Path.Combine(folder, FileName);
        }

        public string FilePath { get { return path; } }

        public void Save(IEnumerable<ChatMessage> messages)
        {
            var sb = new StringBuilder();
            foreach (ChatMessage m in messages)
            {
                MessageState state = (m.State == MessageState.Sent && m.AnswerBy > 0) ? MessageState.Waiting : m.State;
                sb.Append(m.WhenUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("Z\t")
                  .Append(m.Outgoing ? "out" : "in").Append('\t')
                  .Append(Clean(m.Peer)).Append('\t')
                  .Append(Clean(m.Id)).Append('\t')
                  .Append(state.ToString()).Append('\t')
                  .Append(m.Tries.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(Clean(m.Note)).Append('\t')
                  .Append(m.Sender.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(Clean(m.Way)).Append('\t')
                  .Append(Clean(m.Via)).Append('\t')
                  .Append(m.To.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(Clean(m.Text.Replace("\n", "\u2028"))).Append("\r\n");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".new";
            File.WriteAllText(temp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            File.Move(temp, path);
        }

        public List<ChatMessage> Load()
        {
            var list = new List<ChatMessage>();
            if (!File.Exists(path))
            {
                return list;
            }
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                DateTime when;
                MessageState state;
                int tries;
                int sender;
                if (p.Length < 11 ||
                    !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when) ||
                    !Enum.TryParse(p[4], out state) ||
                    !int.TryParse(p[5], NumberStyles.None, CultureInfo.InvariantCulture, out tries))
                {
                    continue;
                }
                int.TryParse(p[7], NumberStyles.None, CultureInfo.InvariantCulture, out sender);
                // Clean() leaves no tab in a text: twelve columns or more is a line with "to".
                int textAt = (p.Length >= 12) ? 11 : 10;
                int to = 0;
                if (textAt == 11)
                {
                    int.TryParse(p[10], NumberStyles.None, CultureInfo.InvariantCulture, out to);
                }
                list.Add(new ChatMessage
                {
                    IsDmr = true,
                    WhenUtc = when,
                    Outgoing = p[1] == "out",
                    Peer = p[2],
                    Id = p[3],
                    State = state,
                    Tries = tries,
                    Note = p[6],
                    Sender = sender,
                    Way = p[8],
                    Via = p[9],
                    To = to,
                    Text = string.Join("\t", p, textAt, p.Length - textAt).Replace("\u2028", "\n"),
                });
            }
            return list;
        }

        private static string Clean(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "")
            {
                sb.Append((c < ' ') ? ' ' : c);
            }
            return sb.ToString();
        }
    }
}
