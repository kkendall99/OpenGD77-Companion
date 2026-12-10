// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The parts of APRS the companion reads and writes: messages and their
// acknowledgements, and a one-word description of everything else.

using System;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class AprsMessage
    {
        public string Addressee { get; set; } // trimmed
        public string Text { get; set; }      // without the identifier
        public string Id { get; set; }        // "" when the sender asked for no acknowledgement
        public bool IsAck { get; set; }
        public bool IsRej { get; set; }
        public string AckedInPassing { get; set; } // "" or, in a "{id}ackid" message, the id of ours it acknowledges
    }

    public static class Aprs
    {
        public const int MaxMessageText = 67;
        public const string ToCall = "APOG77"; // what the radio puts in the destination of its own packets

        // ":ADDRESSEE:text{id", the addressee padded to nine characters. Also the
        // newer "{id}ackid" form (the reply-ack of APRS 1.1), where the part after
        // } acknowledges a message of ours in passing (AckedInPassing). Some radios
        // end the text with a carriage return or a line feed, or with spaces:
        // those are not part of the text or the identifier. Null when it is not
        // a message.
        public static AprsMessage ParseMessage(string info)
        {
            if (info == null || info.Length < 11 || info[0] != ':' || info[10] != ':')
            {
                return null;
            }

            var m = new AprsMessage { Addressee = info.Substring(1, 9).Trim(), Id = "", AckedInPassing = "" };
            string text = TrimEnd(info.Substring(11));

            if (text.StartsWith("ack", StringComparison.Ordinal) || text.StartsWith("rej", StringComparison.Ordinal))
            {
                string id = text.Substring(3);
                int brace = id.IndexOf('}');
                if (brace >= 0)
                {
                    id = id.Substring(0, brace);
                }
                id = id.Trim();
                if (id.Length >= 1 && id.Length <= 5 && IsIdText(id))
                {
                    m.IsAck = text[0] == 'a';
                    m.IsRej = text[0] == 'r';
                    m.Id = id;
                    m.Text = "";
                    return m;
                }
            }

            int open = text.LastIndexOf('{');
            if (open >= 0)
            {
                string id = text.Substring(open + 1);
                string acked = "";
                int close = id.IndexOf('}');
                if (close >= 0)
                {
                    acked = id.Substring(close + 1).Trim();
                    id = id.Substring(0, close);
                }
                id = id.Trim();
                if (id.Length >= 1 && id.Length <= 5 && IsIdText(id))
                {
                    m.Id = id;
                    if (acked.Length >= 1 && acked.Length <= 5 && IsIdText(acked))
                    {
                        m.AckedInPassing = acked;
                    }
                    text = text.Substring(0, open);
                }
            }

            m.Text = text;
            return m;
        }

        // A message inside a third-party packet, "}W7ABC-9>APDR16,TCPIP,IGATE*::KD7YCX   :ackA01":
        // one an igate brought from the internet onto the air. The station that
        // sent it is the one inside (from). Null when info is not a third-party
        // packet with a message in it.
        public static AprsMessage ParseThirdPartyMessage(string info, out Ax25Address from)
        {
            from = null;
            for (int level = 0; level < 3 && info != null && info.Length > 0 && info[0] == '}'; level++)
            {
                int gt = info.IndexOf('>');
                int colon = (gt > 1) ? info.IndexOf(':', gt) : -1;
                if (colon < 0)
                {
                    return null;
                }
                from = Ax25Address.Parse(info.Substring(1, gt - 1));
                info = info.Substring(colon + 1);
            }
            if (from == null)
            {
                return null;
            }
            return ParseMessage(info);
        }

        // The end of a message's text without the line ends, other control
        // characters and spaces some senders leave there.
        private static string TrimEnd(string text)
        {
            int end = text.Length;
            while (end > 0 && (text[end - 1] <= ' ' || text[end - 1] == '\u007F'))
            {
                end--;
            }
            return text.Substring(0, end);
        }

        public static string BuildMessage(string addressee, string text, string id)
        {
            return ":" + addressee.ToUpperInvariant().PadRight(9) + ":" + CleanText(text) + (string.IsNullOrEmpty(id) ? "" : "{" + id);
        }

        public static string BuildAck(string addressee, string id)
        {
            return ":" + addressee.ToUpperInvariant().PadRight(9) + ":ack" + id;
        }

        // Message text as APRS allows it: no |, ~ or {, which mean something to
        // receivers, and no more than 67 characters.
        public static string CleanText(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in text ?? "")
            {
                if (c == '|' || c == '~' || c == '{' || c < ' ')
                {
                    continue;
                }
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            return (s.Length > MaxMessageText) ? s.Substring(0, MaxMessageText) : s;
        }

        private static bool IsIdText(string id)
        {
            foreach (char c in id)
            {
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')))
                {
                    return false;
                }
            }
            return true;
        }

        // The kinds of packet the Maps page can show the stations of, in the
        // order its Type menu lists them. A kind not here goes after them.
        public static readonly string[] KindOrder =
        {
            "Position", "Weather", "Telemetry", "Status", "Message", "Ack", "Reject",
            "Bulletin", "Object", "Item", "Third party", "Other", "Empty",
        };

        // A third-party packet: another station's packet passed on by a gateway,
        // }FROM>TO,PATH:... Decoded, it is the packet inside, of the station inside.
        public static bool IsThirdParty(string info)
        {
            return !string.IsNullOrEmpty(info) && info[0] == '}';
        }

        // Describe's words without whom a message was for: "Message to W7ABC"
        // and "Message for you" are both Message, "Ack to W7ABC" is Ack.
        public static string KindOf(string described)
        {
            if (string.IsNullOrEmpty(described))
            {
                return "Empty";
            }
            if (described.StartsWith("Message ", StringComparison.Ordinal))
            {
                return "Message";
            }
            if (described.StartsWith("Ack ", StringComparison.Ordinal))
            {
                return "Ack";
            }
            if (described.StartsWith("Reject ", StringComparison.Ordinal))
            {
                return "Reject";
            }
            return described;
        }

        // A word or two for the Heard list: what kind of packet this was.
        public static string Describe(string info, string myCall)
        {
            if (string.IsNullOrEmpty(info))
            {
                return "Empty";
            }

            switch (info[0])
            {
                case '!':
                case '=':
                case '/':
                case '@':
                    {
                        // A weather station is a position whose symbol is _. The
                        // symbol is 18 characters after the start of an ordinary
                        // position, 9 after a compressed one (whose first
                        // character is never a digit); / and @ have a 7-character
                        // time before the position.
                        int start = (info[0] == '/' || info[0] == '@') ? 8 : 1;
                        int symbol = start + ((info.Length > start && info[start] >= '0' && info[start] <= '9') ? 18 : 9);
                        return (symbol < info.Length && info[symbol] == '_') ? "Weather" : "Position";
                    }
                case '`':
                case '\'':
                case (char)0x1C:
                case (char)0x1D:
                    return "Position";
                case '>':
                    return "Status";
                case ';':
                    return "Object";
                case ')':
                    return "Item";
                case '_':
                    return "Weather";
                case 'T':
                    return "Telemetry";
                case '}':
                    return "Third party";
                case ':':
                    {
                        AprsMessage m = ParseMessage(info);
                        if (m == null)
                        {
                            return "Message";
                        }
                        bool forMe = myCall != null && string.Equals(m.Addressee, myCall, StringComparison.OrdinalIgnoreCase);
                        if (m.IsAck || m.IsRej)
                        {
                            return (m.IsAck ? "Ack" : "Reject") + " to " + m.Addressee;
                        }
                        if (m.Addressee.StartsWith("BLN", StringComparison.Ordinal))
                        {
                            return "Bulletin";
                        }
                        return forMe ? "Message for you" : "Message to " + m.Addressee;
                    }
                default:
                    return "Other";
            }
        }
    }
}
