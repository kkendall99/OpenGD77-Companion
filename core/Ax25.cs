// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// AX.25 frames as they cross the USB link: addresses, control byte, protocol
// byte, information field. The checksum is the radio's business.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class Ax25Address
    {
        public Ax25Address(string call, int ssid, bool repeated = false)
        {
            Call = call;
            Ssid = ssid;
            Repeated = repeated;
        }

        public string Call { get; }
        public int Ssid { get; }
        public bool Repeated { get; } // the has-been-repeated bit of a digipeater address

        // A path's alias rather than a station: WIDE2, RELAY, TRACE, TEMP1, GATE,
        // ECHO. Not a name without a figure: a digipeater may go by one (SHAWBT).
        public bool IsAlias
        {
            get
            {
                string c = Call ?? "";
                foreach (string alias in new[] { "WIDE", "TRACE", "TEMP", "RELAY", "GATE", "ECHO" })
                {
                    if (c.StartsWith(alias, StringComparison.Ordinal) &&
                        (c.Length == alias.Length || (c.Length == alias.Length + 1 && char.IsDigit(c[alias.Length]))))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        public override string ToString()
        {
            return (Ssid == 0) ? Call : (Call + "-" + Ssid.ToString(CultureInfo.InvariantCulture));
        }

        // "W7ABC", "W7ABC-9", "WIDE1-1". Null when it is not a valid address.
        public static Ax25Address Parse(string text)
        {
            if (text == null)
            {
                return null;
            }

            text = text.Trim().ToUpperInvariant();
            bool repeated = text.EndsWith("*", StringComparison.Ordinal);
            if (repeated)
            {
                text = text.Substring(0, text.Length - 1);
            }

            string call = text;
            int ssid = 0;
            int dash = text.IndexOf('-');
            if (dash >= 0)
            {
                call = text.Substring(0, dash);
                if (!int.TryParse(text.Substring(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out ssid) || ssid > 15)
                {
                    return null;
                }
            }

            if (call.Length < 1 || call.Length > 6)
            {
                return null;
            }
            foreach (char c in call)
            {
                if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
                {
                    return null;
                }
            }
            return new Ax25Address(call, ssid, repeated);
        }

        internal static Ax25Address Decode(byte[] frame, int offset, out bool last)
        {
            var call = new StringBuilder(6);
            for (int i = 0; i < 6; i++)
            {
                char c = (char)(frame[offset + i] >> 1);
                if (c != ' ')
                {
                    call.Append(c);
                }
            }
            byte ssidByte = frame[offset + 6];
            last = (ssidByte & 0x01) != 0;
            return new Ax25Address(call.ToString(), (ssidByte >> 1) & 0x0F, (ssidByte & 0x80) != 0);
        }

        // As the radio's own encoder writes an address (enqueueHeader() in aprs.c):
        // the reserved bits set, the command/response bit clear.
        internal void Encode(List<byte> output, bool last, bool markRepeated)
        {
            string padded = Call.PadRight(6);
            for (int i = 0; i < 6; i++)
            {
                output.Add((byte)(padded[i] << 1));
            }
            output.Add((byte)(0x60 | (Ssid << 1) | (last ? 0x01 : 0x00) | ((markRepeated && Repeated) ? 0x80 : 0x00)));
        }

        public bool SameStation(Ax25Address other)
        {
            return other != null && Ssid == other.Ssid && string.Equals(Call, other.Call, StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class Ax25Frame
    {
        public Ax25Frame(Ax25Address destination, Ax25Address source, IList<Ax25Address> path, byte[] info)
        {
            Destination = destination;
            Source = source;
            Path = new List<Ax25Address>(path ?? new Ax25Address[0]);
            Info = info ?? new byte[0];
            Control = 0x03;
            Pid = 0xF0;
        }

        public Ax25Address Destination { get; }
        public Ax25Address Source { get; }
        public List<Ax25Address> Path { get; }
        public byte Control { get; private set; }
        public byte Pid { get; private set; }
        public byte[] Info { get; }

        public bool IsUi { get { return Control == 0x03 && Pid == 0xF0; } }

        // The information field as text. APRS is ASCII, with UTF-8 used in messages
        // in practice; anything else shows as the replacement character.
        public string InfoText { get { return Encoding.UTF8.GetString(Info); } }

        // The last digipeater that has repeated it: the station actually heard. Null
        // when it was heard straight from the sender. A digipeater that puts its
        // callsign in the path marks it, and on the last hop the used-up alias
        // after it as well ("W7MOT-3*,WIDE2*"): the callsign is the one heard.
        // A digipeater that does not leaves only the alias, which is returned.
        public Ax25Address HeardVia
        {
            get
            {
                int last = -1;
                for (int i = 0; i < Path.Count; i++)
                {
                    if (Path[i].Repeated)
                    {
                        last = i;
                    }
                }
                if (last < 0)
                {
                    return null;
                }
                if (last > 0 && Path[last].IsAlias && Path[last - 1].Repeated && !Path[last - 1].IsAlias)
                {
                    return Path[last - 1];
                }
                return Path[last];
            }
        }

        // Null when the bytes are not an AX.25 frame.
        public static Ax25Frame Decode(byte[] frame)
        {
            if (frame == null || frame.Length < 16)
            {
                return null;
            }

            var addresses = new List<Ax25Address>();
            int offset = 0;
            bool last = false;
            while (!last)
            {
                if (offset + 7 > frame.Length || addresses.Count >= 10)
                {
                    return null;
                }
                addresses.Add(Ax25Address.Decode(frame, offset, out last));
                offset += 7;
            }

            if (addresses.Count < 2 || offset + 1 > frame.Length)
            {
                return null;
            }

            byte control = frame[offset++];
            byte pid = 0;
            bool hasPid = (control & 0x01) == 0 || control == 0x03; // I frames and UI frames carry one
            if (hasPid)
            {
                if (offset >= frame.Length)
                {
                    return null;
                }
                pid = frame[offset++];
            }

            byte[] info = new byte[frame.Length - offset];
            Array.Copy(frame, offset, info, 0, info.Length);

            var result = new Ax25Frame(addresses[0], addresses[1], addresses.GetRange(2, addresses.Count - 2), info);
            result.Control = control;
            result.Pid = pid;
            return result;
        }

        public byte[] Encode()
        {
            var output = new List<byte>(32 + Info.Length);
            Destination.Encode(output, false, false);
            Source.Encode(output, Path.Count == 0, false);
            for (int i = 0; i < Path.Count; i++)
            {
                Path[i].Encode(output, i == Path.Count - 1, true);
            }
            output.Add(Control);
            output.Add(Pid);
            output.AddRange(Info);
            return output.ToArray();
        }

        // TNC2 form, as APRS programs print a packet: W7ABC-9>APRS,WIDE1-1*:info
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(Source).Append('>').Append(Destination);
            foreach (Ax25Address a in Path)
            {
                sb.Append(',').Append(a);
                if (a.Repeated)
                {
                    sb.Append('*');
                }
            }
            sb.Append(':').Append(InfoText);
            return sb.ToString();
        }

        // A UI frame to send, from text: "W7ABC-9", "APOG77", "WIDE1-1,WIDE2-1".
        public static Ax25Frame Build(Ax25Address source, string destination, string path, string info)
        {
            var hops = new List<Ax25Address>();
            if (!string.IsNullOrEmpty(path))
            {
                foreach (string hop in path.Split(','))
                {
                    Ax25Address a = Ax25Address.Parse(hop);
                    if (a != null)
                    {
                        hops.Add(new Ax25Address(a.Call, a.Ssid, false));
                    }
                }
            }
            return new Ax25Frame(Ax25Address.Parse(destination), source, hops, Encoding.UTF8.GetBytes(info));
        }
    }
}
