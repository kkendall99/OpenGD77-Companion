// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Conversations with other stations (docs/development.md, 7.3).
//
// A message for this station, addressed to exactly its callsign and SSID, is
// acknowledged every time a copy of it is heard, and shown once. A message
// sent from here goes again until it is acknowledged, at growing intervals,
// up to MaxTries times, unless it is stopped first (Stop). Its identifier
// starts with a letter, so that it can never be taken for one of the radio's
// own, which are numbers from 1 to 99. A whole conversation can be removed
// (Remove).
// Nothing here waits: Tick() is called every few tens of milliseconds, and the
// radio is reached through the Transmit function the program supplies
// (Connection.Send).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public enum MessageState
    {
        Received,
        Waiting,    // not on the air yet: queued, or the radio would not send it yet
        Sent,       // on the air, no acknowledgement yet
        Delivered,
        Rejected,
        Failed,
    }

    public sealed class ChatMessage
    {
        public string Peer { get; internal set; }       // the other station: W7ABC-9
        public bool Outgoing { get; internal set; }
        public string Text { get; internal set; }
        public string Id { get; internal set; }         // the APRS message identifier, "" for none
        public DateTime WhenUtc { get; internal set; }  // received, or written
        public MessageState State { get; internal set; }
        public int Tries { get; internal set; }         // times it went on the air
        public string Note { get; internal set; } = ""; // why it was not delivered, or why it is waiting

        // DMR (DmrMessages.cs): the conversation is with a DMR ID ("3104123") or
        // a talk group ("TG 3104"); in a talk group's, who sent each message.
        // "Other stations" holds the texts heard between two other stations.
        public bool IsDmr { get; internal set; }
        public int Sender { get; internal set; }
        public string Way { get; internal set; } = "";  // how it went or came: DmrWay's code
        public string Via { get; internal set; } = "";  // the channel it went out on, or was heard on
        public int To { get; internal set; }            // a text between two other stations ("Other stations"): who it was to

        internal long NextTryAt;
        internal DmrJob Job;           // DMR: handed to the radio, no answer yet
        internal long AnswerBy;        // DMR: a receipt is waited for until then
        internal int TryIndex;         // DMR: which of the ways is being tried
        internal int Resends;          // DMR: this try sent again for bursts the chip did not take
        internal Ax25Frame InFlight;   // handed to the radio, no answer yet
        internal int Refusals;         // the radio would not send it, in a row
        internal bool Stopped;         // given up by the person, not by the count of tries

        // Still going out: waiting for the radio, or for an answer before the
        // next try. Only such a message can be stopped.
        public bool GoingOut
        {
            get { return Outgoing && (State == MessageState.Waiting || (State == MessageState.Sent && (!IsDmr || AnswerBy > 0))); }
        }

        // A few words for the window: "Delivered", "Sent 2 times, waiting for an answer".
        public string StateText
        {
            get
            {
                if (IsDmr)
                {
                    return DmrMessages.StateText(this);
                }
                switch (State)
                {
                    case MessageState.Received:
                        return "Received";
                    case MessageState.Waiting:
                        return (Note.Length > 0) ? "Waiting: " + Note : "Waiting to be sent";
                    case MessageState.Sent:
                        return (Tries == 1 ? "Sent" : "Sent " + Tries.ToString(CultureInfo.InvariantCulture) + " times") + ", no answer yet";
                    case MessageState.Delivered:
                        return "Delivered";
                    case MessageState.Rejected:
                        return "Refused by " + Peer;
                    default:
                        return "Not delivered" + ((Note.Length > 0) ? ": " + Note : "");
                }
            }
        }
    }

    // What the Messages page asks of a messenger, APRS's or DMR's: the page's
    // two keys change which one it looks at, and nothing else.
    public interface IConversations
    {
        IList<ChatMessage> All { get; }
        List<string> Peers();
        List<ChatMessage> With(string peer);
        bool Stop(ChatMessage m);
        int Remove(string peer, ICollection<ChatMessage> only = null);
        event Action<ChatMessage> Changed;
        event Action<ChatMessage> Arrived;
    }

    public sealed class Messenger : IConversations
    {
        // After each time on the air, the wait for an acknowledgement before the
        // next: half a minute, then doubling. Five times in all, over about eight
        // minutes, then it is given up.
        public static readonly int[] WaitsMs = { 30000, 60000, 120000, 240000, 60000 };
        public const int MaxTries = 5;
        public const int MaxRefusals = 3;            // in a row; the radio said why, and that is shown
        public const int RefusalWaitMs = 20000;      // before asking the radio again after a refusal
        public const int NotConnectedWaitMs = 5000;
        public const int DuplicateWindowMs = 60 * 60 * 1000; // the same message from the same station within this is a copy
        public const int MaxKept = 2000;

        private readonly IClock clock;
        private readonly Func<Ax25Frame, bool, bool> transmit;
        private readonly Func<string> nextId;
        private readonly Action<Ax25Frame> withdraw;
        private readonly List<ChatMessage> all = new List<ChatMessage>();
        private readonly Dictionary<string, long> seenAt = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        // transmit(frame, first): queue a frame for the radio, at the front when
        // first; false when there is no radio to give it to. nextId: a new message
        // identifier, starting with a letter. withdraw(frame): take back a frame
        // given to transmit, if the radio does not have it yet (Connection.Withdraw).
        public Messenger(IClock clock, Func<Ax25Frame, bool, bool> transmit, Func<string> nextId, Action<Ax25Frame> withdraw = null)
        {
            this.clock = clock;
            this.transmit = transmit;
            this.nextId = nextId;
            this.withdraw = withdraw;
        }

        // This station, as the radio says (its callsign and SSID), and the path its
        // packets take. Messages go nowhere and none is recognised as ours until known.
        public Ax25Address Me { get; set; }
        public string Path { get; set; } = "WIDE1-1,WIDE2-1";

        public IList<ChatMessage> All { get { return all.AsReadOnly(); } }

        // A message new or changed: added, sent, acknowledged.
        public event Action<ChatMessage> Changed;

        // A message for this station, the first copy heard.
        public event Action<ChatMessage> Arrived;

        // An acknowledgement this station sent, for the Details page.
        public event Action<string> Detail;

        // The other stations, the most recent conversation first.
        public List<string> Peers()
        {
            var last = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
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
            var list = new List<ChatMessage>();
            foreach (ChatMessage m in all)
            {
                if (string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(m);
                }
            }
            return list;
        }

        // An addressee as APRS allows it: 1 to 9 letters, digits and dashes. Null
        // when it is not one; otherwise in capitals.
        public static string CleanAddressee(string text)
        {
            string s = (text ?? "").Trim().ToUpperInvariant();
            if (s.Length < 1 || s.Length > 9)
            {
                return null;
            }
            foreach (char c in s)
            {
                if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-'))
                {
                    return null;
                }
            }
            return s;
        }

        // Writes a message. Null and a reason when it cannot be.
        public ChatMessage Send(string to, string text, out string problem)
        {
            problem = null;
            string peer = CleanAddressee(to);
            string clean = Aprs.CleanText(text);
            if (Me == null)
            {
                problem = "The radio has no callsign, or is not connected: a message needs to say who it is from.";
                return null;
            }
            if (peer == null)
            {
                problem = "\"" + (to ?? "").Trim() + "\" is not a callsign. A callsign is up to six letters and digits, with an SSID after a dash if it has one: W7ABC or W7ABC-9.";
                return null;
            }
            if (clean.Length == 0)
            {
                problem = "There is nothing to send.";
                return null;
            }

            var m = new ChatMessage
            {
                Peer = peer,
                Outgoing = true,
                Text = clean,
                Id = nextId(),
                WhenUtc = DateTime.UtcNow,
                State = MessageState.Waiting,
                NextTryAt = clock.NowMs,
            };
            Add(m);
            Tick();
            return m;
        }

        // No more tries for a message still going out. It is then "Not
        // delivered: stopped after n tries". A copy still waiting its turn for
        // the radio is taken back; one the radio already has cannot be, and is
        // counted when the radio says it went. Until it is known which, the
        // note says the radio may still send that copy. An acknowledgement that
        // comes later still marks it delivered. False when there was nothing
        // to stop.
        public bool Stop(ChatMessage m)
        {
            if (m == null || !m.GoingOut || !all.Contains(m))
            {
                return false;
            }
            m.State = MessageState.Failed;
            m.Stopped = true;
            m.Note = StoppedNote(m.Tries, m.InFlight != null);
            if (m.InFlight != null && withdraw != null)
            {
                withdraw(m.InFlight); // its answer comes to OnSendFinished, perhaps before this returns
            }
            Changed?.Invoke(m);
            return true;
        }

        // copyOut: a copy is with the radio, or on its way there, and nobody
        // knows yet whether it will go.
        private static string StoppedNote(int tries, bool copyOut)
        {
            string note = (tries == 0)
                ? (copyOut ? "stopped" : "stopped before it was sent")
                : "stopped after " + tries.ToString(CultureInfo.InvariantCulture) + ((tries == 1) ? " try" : " tries");
            return copyOut ? note + "; the radio may still send the copy it has" : note;
        }

        // Takes a whole conversation away: every message to and from peer, or
        // of them only those in only (the ones a person was asked about: one
        // that arrived while the question was open is not deleted unseen).
        // Those still going out are stopped first. The number removed. What
        // was received stays remembered as seen, so that a copy of it heard
        // again is acknowledged and not shown as new.
        public int Remove(string peer, ICollection<ChatMessage> only = null)
        {
            int removed = 0;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                ChatMessage m = all[i];
                if (!string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase) || (only != null && !only.Contains(m)))
                {
                    continue;
                }
                if (m.InFlight != null && withdraw != null)
                {
                    withdraw(m.InFlight);
                }
                all.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        // Every packet the radio hears. A message an igate brought from the
        // internet comes inside a third-party packet, and is the inner sender's.
        public void OnPacket(Ax25Frame frame)
        {
            if (Me == null || frame == null || frame.Source == null)
            {
                return;
            }
            string info = frame.InfoText;
            Ax25Address from = frame.Source;
            AprsMessage msg = (info.Length > 0 && info[0] == '}') ? Aprs.ParseThirdPartyMessage(info, out from) : Aprs.ParseMessage(info);
            if (msg == null || from == null || !IsMe(msg.Addressee) || from.SameStation(Me))
            {
                return;
            }

            string peer = from.ToString().ToUpperInvariant();

            if (msg.IsAck || msg.IsRej)
            {
                Answered(peer, msg.Id, msg.IsAck);
                return; // an acknowledgement is never acknowledged
            }

            // A reply in the "{id}ackid" form acknowledges a message of ours as well.
            if (msg.AckedInPassing.Length > 0)
            {
                Answered(peer, msg.AckedInPassing, true);
            }

            // Every copy is acknowledged: the sender may not have heard the last one.
            if (msg.Id.Length > 0)
            {
                Ax25Frame ack = Ax25Frame.Build(Me, Aprs.ToCall, Path, Aprs.BuildAck(peer, msg.Id));
                Detail?.Invoke("Acknowledging message " + msg.Id + " from " + peer + ".");
                transmit(ack, true);
            }

            // Shown once. A message without an identifier is a copy if the same
            // text came from the same station within the window.
            long now = clock.NowMs;
            string key = peer + "\u0001" + msg.Id + "\u0001" + (msg.Id.Length > 0 ? "" : msg.Text);
            long when;
            if (seenAt.TryGetValue(key, out when) && now - when < DuplicateWindowMs)
            {
                return;
            }
            seenAt[key] = now;

            var received = new ChatMessage
            {
                Peer = peer,
                Outgoing = false,
                Text = msg.Text,
                Id = msg.Id,
                WhenUtc = DateTime.UtcNow,
                State = MessageState.Received,
            };
            Add(received);
            Arrived?.Invoke(received);
        }

        // An answer from peer to the message of ours with that id: delivered,
        // or rejected. The id as the other station wrote it back, capitals or not.
        private void Answered(string peer, string id, bool delivered)
        {
            foreach (ChatMessage m in all)
            {
                if (m.Outgoing && string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase) && string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase) &&
                    (m.State == MessageState.Sent || m.State == MessageState.Waiting || m.State == MessageState.Failed))
                {
                    m.State = delivered ? MessageState.Delivered : MessageState.Rejected;
                    if (m.InFlight != null && withdraw != null)
                    {
                        withdraw(m.InFlight); // answered: a copy still waiting its turn need not go
                    }
                    m.InFlight = null;
                    Changed?.Invoke(m);
                }
            }
        }

        // What the radio said about a frame handed to it: "ok", or why it was not sent.
        public void OnSendFinished(Ax25Frame frame, string result)
        {
            long now = clock.NowMs;
            foreach (ChatMessage m in all)
            {
                if (!ReferenceEquals(m.InFlight, frame))
                {
                    continue;
                }
                m.InFlight = null;
                if (m.State != MessageState.Waiting && m.State != MessageState.Sent)
                {
                    // Acknowledged or stopped while the radio was still busy with
                    // a copy. A stopped one says how often it really went: once
                    // more when the copy went, no more when it was taken back or
                    // the radio refused it. When the link was lost or the radio
                    // never answered (Connection's two words for that), nobody
                    // knows, and the note goes on saying so.
                    if (m.Stopped && m.State == MessageState.Failed && result != "link lost" && result != "no answer from the radio")
                    {
                        if (result == "ok")
                        {
                            m.Tries++;
                        }
                        m.Note = StoppedNote(m.Tries, false);
                        Changed?.Invoke(m);
                    }
                    return;
                }
                if (result == "withdrawn")
                {
                    return; // taken back before the radio had it: it goes when next due
                }

                if (result == "ok")
                {
                    m.Tries++;
                    m.Refusals = 0;
                    m.Note = "";
                    m.State = MessageState.Sent;
                    m.NextTryAt = now + WaitsMs[Math.Min(m.Tries - 1, WaitsMs.Length - 1)];
                }
                else if (result == "link lost")
                {
                    m.Note = "the radio is not connected";
                    m.NextTryAt = now + NotConnectedWaitMs;
                }
                else
                {
                    m.Refusals++;
                    m.Note = "the radio says " + RefusalText(result);
                    if (m.Refusals >= MaxRefusals)
                    {
                        m.State = MessageState.Failed;
                    }
                    m.NextTryAt = now + RefusalWaitMs;
                }
                Changed?.Invoke(m);
                return;
            }
        }

        // The radio's reasons for not sending (README 4.2), in words.
        public static string RefusalText(string result)
        {
            switch (result)
            {
                case "FM only": return "the channel is not FM";
                case "scanning": return "it is scanning";
                case "RX only": return "the channel is receive only";
                case "out of band": return "the channel is outside the amateur bands";
                case "radio busy": return "it is busy";
                case "chan. busy": return "the channel stayed busy";
                case "too long": return "the message is too long";
                case "bad frame": return "the packet was not valid";
                default: return result;
            }
        }

        public void Tick()
        {
            long now = clock.NowMs;
            foreach (ChatMessage m in all)
            {
                if (!m.Outgoing || m.InFlight != null || now < m.NextTryAt ||
                    (m.State != MessageState.Waiting && m.State != MessageState.Sent))
                {
                    continue;
                }

                if (m.Tries >= MaxTries)
                {
                    m.State = MessageState.Failed;
                    m.Note = "no answer after " + MaxTries.ToString(CultureInfo.InvariantCulture) + " tries";
                    Changed?.Invoke(m);
                    continue;
                }

                if (Me == null)
                {
                    m.NextTryAt = now + NotConnectedWaitMs;
                    continue;
                }

                Ax25Frame frame = Ax25Frame.Build(Me, Aprs.ToCall, Path, Aprs.BuildMessage(m.Peer, m.Text, m.Id));
                if (transmit(frame, false))
                {
                    m.InFlight = frame;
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

        // Messages read back from the file at start. One that was still going out
        // when the program closed was not delivered as far as anyone knows.
        public void Load(IEnumerable<ChatMessage> saved)
        {
            foreach (ChatMessage m in saved)
            {
                if (m.Outgoing && (m.State == MessageState.Waiting || m.State == MessageState.Sent))
                {
                    m.State = MessageState.Failed;
                    m.Note = "the program was closed before an answer came";
                }
                all.Add(m);
            }
            Trim();
        }

        private bool IsMe(string addressee)
        {
            Ax25Address a = Ax25Address.Parse(addressee);
            return a != null && a.SameStation(Me);
        }

        private void Add(ChatMessage m)
        {
            all.Add(m);
            Trim();
            Changed?.Invoke(m);
        }

        private void Trim()
        {
            if (all.Count > MaxKept)
            {
                all.RemoveRange(0, all.Count - MaxKept);
            }
        }
    }

    // The conversations on disk, so that they are still there next time:
    // messages.txt, one message to a line, written whole after every change.
    //   time <tab> in|out <tab> peer <tab> id <tab> state <tab> tries <tab> note <tab> text
    public sealed class MessageFile
    {
        public const string FileName = "messages.txt";
        private readonly string path;

        public MessageFile(string folder)
        {
            path = System.IO.Path.Combine(folder, FileName);
        }

        public string FilePath { get { return path; } }

        public void Save(IEnumerable<ChatMessage> messages)
        {
            var sb = new StringBuilder();
            foreach (ChatMessage m in messages)
            {
                sb.Append(m.WhenUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("Z\t")
                  .Append(m.Outgoing ? "out" : "in").Append('\t')
                  .Append(Clean(m.Peer)).Append('\t')
                  .Append(Clean(m.Id)).Append('\t')
                  .Append(m.State.ToString()).Append('\t')
                  .Append(m.Tries.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(Clean(m.Note)).Append('\t')
                  .Append(Clean(m.Text)).Append("\r\n");
            }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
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
                if (p.Length < 8 ||
                    !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when) ||
                    !Enum.TryParse(p[4], out state) ||
                    !int.TryParse(p[5], NumberStyles.None, CultureInfo.InvariantCulture, out tries))
                {
                    continue;
                }
                list.Add(new ChatMessage
                {
                    WhenUtc = when,
                    Outgoing = p[1] == "out",
                    Peer = p[2],
                    Id = p[3],
                    State = state,
                    Tries = tries,
                    Note = p[6],
                    Text = string.Join("\t", p, 7, p.Length - 7),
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

    // Identifiers for messages sent from here: A01 to A99, B01 ... Z99, then
    // round again. A letter first, so they never meet the radio's own 1 to 99.
    public static class MessageIds
    {
        public const int Count = 26 * 99;

        public static string ForNumber(int n)
        {
            n = ((n % Count) + Count) % Count;
            return ((char)('A' + n / 99)).ToString() + ((n % 99) + 1).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
