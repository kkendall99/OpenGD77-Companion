// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What is inside a DMR text (docs/DMR-SMS.md in the firmware's repository,
// section 3.2). The standard says how the bursts are made and leaves the text
// to the makers; three forms are in use:
//
//   Motorola's (TMS): an internet packet, IPv4 and UDP to port 4007, from
//     12.(ID) to 12.(ID), or to 225.(ID) for a talk group; a few bytes of
//     Motorola's header, then the text, two bytes a letter, low byte first.
//     Motorola, TYT's factory firmware, Anytone on M-SMS, BrandMeister. It has
//     a receipt of its own: a second small packet back, a few seconds later.
//   "DMR Standard": the same packet to port 5016, 00 0D 00 0A, then the text,
//     low byte first. Anytone on DMR Standard, other Chinese-made radios.
//   Short data: no packet; a header of kind 13 names the letters' encoding,
//     and the text follows, high byte first. Hytera; BrandMeister when its
//     SelfCare says ETSI.
//
// Written from KY4YI's specification (rev 1.0) and checked against captures
// of real texts: TYT's, published by md380tools; BrandMeister's, published by
// pyopower/opengd77-sms. test/DmrTextTests.cs has them.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    public enum DmrTextForm
    {
        Motorola,
        Standard,
        ShortData,
    }

    // A text read from a message, or what else the message was.
    public sealed class DmrTextRead
    {
        public DmrTextForm Form;
        public string Text;          // null when the message is not a text that could be read
        public int From;
        public int To;
        public bool Group;
        public bool MotorolaReceipt;   // this is Motorola's receipt, not a text
        public bool MotorolaReceiptWanted; // a text whose sender asks for Motorola's receipt
        public int MotorolaSequence;   // the number that receipt carries
        public int PacketId;         // the internet packet's own number; 0 for short data
        public string Other;         // what the message is when it is not a text: "port 4001", ...
    }

    public static class DmrText
    {
        public const int PortMotorola = 4007;
        public const int PortStandard = 5016;
        public const int MaxLetters = 140; // section 3.6

        // The encoding short data says for the letters that BrandMeister uses:
        // its texts in this form are UTF-16, high byte first.
        public const int ShortFormatUtf16 = 0x14;

        public static string FormName(DmrTextForm form)
        {
            switch (form)
            {
                case DmrTextForm.Standard: return "DMR Standard";
                case DmrTextForm.ShortData: return "short data";
                default: return "Motorola";
            }
        }

        // A message put together (DmrAssembler): the text in it, in whichever
        // form. Null when it is not data that this program reads at all (a
        // receipt of the layer below).
        public static DmrTextRead Read(DmrPacket p)
        {
            DmrDataHeader h = p.Header;
            if (h.Format == DmrFormat.Response)
            {
                return null;
            }
            byte[] payload = p.Payload;
            var r = new DmrTextRead { From = h.From, To = h.To, Group = h.Group };

            if (h.Format == DmrFormat.ShortData || h.Format == DmrFormat.RawShortData)
            {
                r.Form = DmrTextForm.ShortData;
                r.Text = Clean(Letters(payload, 0, payload.Length, h.ShortFormat));
                if (r.Text.Length == 0)
                {
                    r.Text = null;
                    r.Other = "short data with no letters";
                }
                return r;
            }

            // An internet packet: IPv4, UDP.
            if (payload.Length < 28 || payload[0] != 0x45 || payload[9] != 0x11)
            {
                r.Other = (payload.Length > 0 && (payload[0] >> 4) == 4) ? "an internet packet not UDP" : "not an internet packet";
                return r;
            }
            int total = Math.Min(payload.Length, (payload[2] << 8) | payload[3]);
            r.PacketId = (payload[4] << 8) | payload[5];
            int src = (payload[13] << 16) | (payload[14] << 8) | payload[15];
            int dst = (payload[17] << 16) | (payload[18] << 8) | payload[19];
            if (src != 0)
            {
                r.From = src;
            }
            if (dst != 0)
            {
                r.To = dst;
                r.Group = payload[16] == 225;
            }
            int port = (payload[22] << 8) | payload[23];
            int udpEnd = Math.Min(total, 20 + ((payload[24] << 8) | payload[25]));
            int at = 28;

            if (port == PortStandard)
            {
                r.Form = DmrTextForm.Standard;
                int start = (udpEnd - at >= 4 && payload[at] == 0x00 && payload[at + 1] == 0x0D && payload[at + 2] == 0x00 && payload[at + 3] == 0x0A) ? at + 4 : at;
                r.Text = Clean(Utf16(payload, start, udpEnd - start, false));
                return r;
            }
            if (port != PortMotorola)
            {
                r.Other = "port " + port.ToString(CultureInfo.InvariantCulture) + Port(port);
                return r;
            }

            r.Form = DmrTextForm.Motorola;
            if (udpEnd - at < 5)
            {
                r.Other = "a Motorola packet too short to read";
                return r;
            }
            int kind = payload[at + 2];
            int addressLength = payload[at + 3];
            int i = at + 4 + addressLength;
            if ((kind & 0x1F) == 0x1F)
            {
                // The receipt: 00 03 BF 00 n.
                r.MotorolaReceipt = true;
                r.MotorolaSequence = (i < udpEnd) ? (payload[i] & 0x1F) : -1;
                return r;
            }
            if ((kind & 0x1F) != 0)
            {
                r.Other = "a Motorola packet of kind " + (kind & 0x1F).ToString(CultureInfo.InvariantCulture);
                return r;
            }
            r.MotorolaReceiptWanted = (kind & 0x40) != 0;
            // The header's further bytes: each with bit 7 set has another after it.
            if ((kind & 0x80) != 0 && i < udpEnd)
            {
                r.MotorolaSequence = payload[i] & 0x1F;
                while (i < udpEnd && (payload[i] & 0x80) != 0)
                {
                    i++;
                }
                i++;
            }
            r.Text = Clean(Utf16(payload, i, udpEnd - i, false));
            return r;
        }

        private static string Port(int port)
        {
            switch (port)
            {
                case 4001: return " (a position)";
                case 4005: return " (a radio announcing itself to the network)";
                case 4008: return " (telemetry)";
                default: return "";
            }
        }

        // Short data's letters, by the encoding its header names. For the
        // encodings with two bytes a letter, the order is told from the
        // bytes themselves as well, since BrandMeister's number for UTF-16
        // (20) is not the standard's.
        private static string Letters(byte[] b, int at, int count, int format)
        {
            if (format >= 0x10 && format != 0x10)
            {
                return Utf16(b, at, count, LooksHighFirst(b, at, count));
            }
            if (format == 0x10)
            {
                return Encoding.UTF8.GetString(b, at, count);
            }
            return Encoding.GetEncoding(28591).GetString(b, at, count); // ISO 8859-1
        }

        private static bool LooksHighFirst(byte[] b, int at, int count)
        {
            int zeroFirst = 0;
            int zeroSecond = 0;
            for (int i = at; i + 1 < at + count; i += 2)
            {
                if (b[i] == 0 && b[i + 1] != 0) zeroFirst++;
                if (b[i + 1] == 0 && b[i] != 0) zeroSecond++;
            }
            return zeroFirst >= zeroSecond;
        }

        private static string Utf16(byte[] b, int at, int count, bool highFirst)
        {
            if (count <= 0 || at < 0 || at >= b.Length)
            {
                return "";
            }
            count = Math.Min(count, b.Length - at) & ~1;
            return (highFirst ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(b, at, count);
        }

        // Without the line break Motorola puts in front, the zeros after, and
        // control characters other than line breaks.
        private static string Clean(string s)
        {
            int end = s.Length;
            while (end > 0 && s[end - 1] == '\0')
            {
                end--;
            }
            s = s.Substring(0, end);
            if (s.StartsWith("\r\n", StringComparison.Ordinal))
            {
                s = s.Substring(2);
            }
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\r')
                {
                    if (i + 1 < s.Length && s[i + 1] == '\n')
                    {
                        continue;
                    }
                    c = '\n';
                }
                if (c == '\n' || c >= ' ')
                {
                    sb.Append(c);
                }
            }
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // Writing

        // A text's payload in a form: the internet packet, or the letters of
        // short data. number: a count of the texts sent from here, for the
        // packet's own number and Motorola's.
        public static byte[] Write(DmrTextForm form, int from, int to, bool group, string text, int number, bool motorolaReceipt)
        {
            if (form == DmrTextForm.ShortData)
            {
                return Encoding.BigEndianUnicode.GetBytes(text);
            }
            var udp = new List<byte>();
            if (form == DmrTextForm.Standard)
            {
                udp.AddRange(new byte[] { 0x00, 0x0D, 0x00, 0x0A });
                udp.AddRange(Encoding.Unicode.GetBytes(text));
            }
            else
            {
                byte[] letters = Encoding.Unicode.GetBytes("\r\n" + text);
                int inner = 4 + letters.Length; // the header's bytes after the length, and the text
                udp.Add((byte)(inner >> 8));
                udp.Add((byte)inner);
                udp.Add((byte)(motorolaReceipt ? 0xE0 : 0xA0));
                udp.Add(0x00);
                udp.Add((byte)(0x80 | (number & 0x1F)));
                udp.Add(0x04);
                udp.AddRange(letters);
            }
            return Packet(from, to, group, (form == DmrTextForm.Standard) ? PortStandard : PortMotorola, number, udp.ToArray());
        }

        // Motorola's receipt for a text that asked for it: 00 03 BF 00 n.
        public static byte[] WriteMotorolaReceipt(int from, int to, int sequence, int number)
        {
            return Packet(from, to, false, PortMotorola, number, new byte[] { 0x00, 0x03, 0xBF, 0x00, (byte)(sequence & 0x1F) });
        }

        // IPv4 and UDP around a payload, with both checksums (RFC 791, 768).
        public static byte[] Packet(int from, int to, bool group, int port, int number, byte[] data)
        {
            int udpLength = 8 + data.Length;
            int total = 20 + udpLength;
            var p = new byte[total];
            p[0] = 0x45;
            p[2] = (byte)(total >> 8); p[3] = (byte)total;
            p[4] = (byte)(number >> 8); p[5] = (byte)number;
            p[8] = 0x40;   // time to live, as TYT's radio sends
            p[9] = 0x11;   // UDP
            p[12] = 12; p[13] = (byte)(from >> 16); p[14] = (byte)(from >> 8); p[15] = (byte)from;
            p[16] = (byte)(group ? 225 : 12); p[17] = (byte)(to >> 16); p[18] = (byte)(to >> 8); p[19] = (byte)to;
            int ip = InternetChecksum(p, 0, 20, 0);
            p[10] = (byte)(ip >> 8); p[11] = (byte)ip;
            p[20] = (byte)(port >> 8); p[21] = (byte)port;
            p[22] = (byte)(port >> 8); p[23] = (byte)port;
            p[24] = (byte)(udpLength >> 8); p[25] = (byte)udpLength;
            Array.Copy(data, 0, p, 28, data.Length);
            p[26] = 0; p[27] = 0;
            int pseudo = Sum(p, 12, 8) + 0x11 + udpLength;
            int udp = InternetChecksum(p, 20, udpLength, pseudo);
            p[26] = (byte)(udp >> 8); p[27] = (byte)udp;
            return p;
        }

        private static int Sum(byte[] b, int at, int count)
        {
            int sum = 0;
            for (int i = 0; i < count; i += 2)
            {
                sum += (b[at + i] << 8) | ((i + 1 < count) ? b[at + i + 1] : 0);
            }
            return sum;
        }

        public static int InternetChecksum(byte[] b, int at, int count, int add)
        {
            long sum = (long)Sum(b, at, count) + add;
            while ((sum >> 16) != 0)
            {
                sum = (sum & 0xFFFF) + (sum >> 16);
            }
            return (int)(~sum & 0xFFFF);
        }

        // The letters a text may have: what the person wrote, without control
        // characters other than line breaks, and no more than MaxLetters.
        public static string CleanToSend(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in (text ?? "").Replace("\r\n", "\n").Trim())
            {
                if (c >= ' ' || c == '\n')
                {
                    sb.Append(c);
                }
            }
            string s = sb.ToString();
            return (s.Length > MaxLetters) ? s.Substring(0, MaxLetters) : s;
        }
    }
}
