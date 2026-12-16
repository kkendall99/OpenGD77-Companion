// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// DMR data, the layer under a text message (docs/DMR-SMS.md in the firmware's
// repository, section 3.1; ETSI TS 102 361-1, 9.2 and annex B). The radio
// hands over every data burst it hears (command 0A) and sends the bursts it
// is given (command 0B); everything that makes them a message is here:
//
//   - the bursts as the radio says them (DmrBurst),
//   - headers: who to, who from, how many blocks, a receipt wanted or not, the
//     kind; and the receipt itself, a header of kind 1 (DmrDataHeader),
//   - the lead-in, control blocks that count down to the header,
//   - the checksums: the header's (CRC-CCITT), the whole message's (CRC-32),
//     each block's when a receipt is wanted (CRC-9),
//   - a message put together from its bursts, with a time limit (DmrAssembler),
//   - a message made into bursts (DmrData.Bursts).
//
// Written from the standard. The checksums were checked against published
// captures of real texts: a TYT radio's (md380tools), BrandMeister's
// (pyopower/opengd77-sms); test/DmrTextTests.cs has them.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    // A burst's kind, as the chip names it (register 0x51).
    public static class DmrKind
    {
        public const int Terminator = 2;
        public const int Control = 3;     // a CSBK: the lead-in is made of them
        public const int Header = 6;
        public const int HalfRate = 7;    // a block of 12 bytes
        public const int ThreeQuarter = 8; // 18 bytes
        public const int FullRate = 10;   // 24 bytes

        public static int Length(int kind)
        {
            switch (kind)
            {
                case Terminator:
                case Control:
                case Header:
                case HalfRate:
                    return 12;
                case ThreeQuarter:
                    return 18;
                case FullRate:
                    return 24;
                default:
                    return 0;
            }
        }

        public static bool IsBlock(int kind)
        {
            return kind == HalfRate || kind == ThreeQuarter || kind == FullRate;
        }

        // The value for register 0x50 that sends a burst of this kind (0B).
        public static byte Register(int kind)
        {
            switch (kind)
            {
                case Terminator: return 0x20;
                case Control: return 0x30;
                case Header: return 0x60;
                case HalfRate: return 0x70;
                case ThreeQuarter: return 0x80;
                default: return 0xA0;
            }
        }

        public static string Rate(int kind)
        {
            return (kind == ThreeQuarter) ? "three-quarter rate" : (kind == FullRate) ? "full rate" : "half rate";
        }
    }

    // One burst the radio heard (command 0A).
    public sealed class DmrBurst
    {
        public int Number;      // one more for each burst the radio hands over, 255 then 0
        public int Kind;
        public bool Slot2;
        public bool ChecksumBad; // the chip's flag
        public bool Repeater;    // a repeater's signal
        public int SlotCount;   // the radio's count of 30ms time slots, low byte
        public byte[] Bytes;

        // Every burst in a 0A frame; what does not add up ends the list.
        public static List<DmrBurst> ParseFrame(byte[] data)
        {
            var list = new List<DmrBurst>();
            int at = 0;
            while (data != null && at + 3 <= data.Length)
            {
                int kind = data[at + 1] >> 4;
                int len = DmrKind.Length(kind);
                if (len == 0 || at + 3 + len > data.Length)
                {
                    break;
                }
                var b = new DmrBurst
                {
                    Number = data[at],
                    Kind = kind,
                    Slot2 = (data[at + 1] & 0x01) != 0,
                    ChecksumBad = (data[at + 1] & 0x02) != 0,
                    Repeater = (data[at + 1] & 0x04) != 0,
                    SlotCount = data[at + 2],
                    Bytes = new byte[len],
                };
                Array.Copy(data, at + 3, b.Bytes, 0, len);
                list.Add(b);
                at += 3 + len;
            }
            return list;
        }

        // The burst as one line of the Details page.
        public override string ToString()
        {
            return "#" + Number.ToString(CultureInfo.InvariantCulture) + " kind " + Kind.ToString(CultureInfo.InvariantCulture) +
                   (Slot2 ? " TS2" : " TS1") + (ChecksumBad ? " bad" : "") + (Repeater ? " rpt" : "") +
                   " slot " + SlotCount.ToString(CultureInfo.InvariantCulture) + ": " + DmrData.Hex(Bytes, 0, Bytes.Length);
        }
    }

    // A burst to send (command 0B): the register value, and the bytes.
    public sealed class DmrOutBurst
    {
        public int Kind;
        public byte[] Bytes;
    }

    // What a header says it is (byte 0, the low four bits).
    public static class DmrFormat
    {
        public const int Response = 1;
        public const int Unconfirmed = 2;
        public const int Confirmed = 3;
        public const int ShortData = 13;
        public const int RawShortData = 14;
    }

    // A data header (ETSI TS 102 361-1, 9.2.1 to 9.2.12): 10 bytes and the
    // checksum.
    public sealed class DmrDataHeader
    {
        public bool Group;
        public bool ReceiptWanted;  // A
        public int Format;          // DmrFormat
        public int Sap;             // what is inside: 4 an internet packet, 10 short data
        public int PadOctets;       // of the message's last block (unconfirmed and confirmed data)
        public int To;
        public int From;
        public bool Whole = true;   // F: this is the whole message
        public int Blocks;          // blocks to follow
        public bool Resync;         // S (confirmed data)
        public int Sequence;        // N(S), 0 to 7 (confirmed data)
        public int Fragment;        // FSN
        // A receipt (Format Response):
        public int ResponseClass;   // 0 ACK, 1 NACK, 2 selective ACK
        public int ResponseType;
        public int ResponseStatus;  // for an ACK, the N(S) it answers
        // Short data (Format ShortData, RawShortData):
        public int ShortFormat;     // the letters' encoding (DD format)
        public int BitPadding;

        public bool IsReceiptFor(int sequence)
        {
            return Format == DmrFormat.Response && ResponseClass == 0 && ResponseType == 1 && ResponseStatus == (sequence & 7);
        }

        public static DmrDataHeader Parse(byte[] b)
        {
            if (b == null || b.Length < 10)
            {
                return null;
            }
            var h = new DmrDataHeader
            {
                Group = (b[0] & 0x80) != 0,
                ReceiptWanted = (b[0] & 0x40) != 0,
                Format = b[0] & 0x0F,
                Sap = b[1] >> 4,
                To = (b[2] << 16) | (b[3] << 8) | b[4],
                From = (b[5] << 16) | (b[6] << 8) | b[7],
            };
            switch (h.Format)
            {
                case DmrFormat.Response:
                    h.Blocks = b[8] & 0x7F;
                    h.ResponseClass = (b[9] >> 6) & 3;
                    h.ResponseType = (b[9] >> 3) & 7;
                    h.ResponseStatus = b[9] & 7;
                    break;
                case DmrFormat.ShortData:
                case DmrFormat.RawShortData:
                    h.Blocks = (b[0] & 0x30) | (b[1] & 0x0F);
                    h.ShortFormat = b[8] >> 2;
                    h.Resync = (b[8] & 0x02) != 0;
                    h.Whole = (b[8] & 0x01) != 0;
                    h.BitPadding = b[9];
                    break;
                default:
                    h.PadOctets = (b[1] & 0x0F) | (b[0] & 0x10);
                    h.Whole = (b[8] & 0x80) != 0;
                    h.Blocks = b[8] & 0x7F;
                    h.Resync = (b[9] & 0x80) != 0;
                    h.Sequence = (b[9] >> 4) & 7;
                    h.Fragment = b[9] & 0x0F;
                    break;
            }
            return h;
        }

        // The 12 bytes, the checksum made here.
        public byte[] ToBytes()
        {
            var b = new byte[12];
            b[0] = (byte)((Group ? 0x80 : 0) | (ReceiptWanted ? 0x40 : 0) | (Format & 0x0F));
            b[2] = (byte)(To >> 16); b[3] = (byte)(To >> 8); b[4] = (byte)To;
            b[5] = (byte)(From >> 16); b[6] = (byte)(From >> 8); b[7] = (byte)From;
            switch (Format)
            {
                case DmrFormat.Response:
                    b[1] = (byte)(Sap << 4);
                    b[8] = (byte)(Blocks & 0x7F);
                    b[9] = (byte)(((ResponseClass & 3) << 6) | ((ResponseType & 7) << 3) | (ResponseStatus & 7));
                    break;
                case DmrFormat.ShortData:
                case DmrFormat.RawShortData:
                    b[0] |= (byte)(Blocks & 0x30);
                    b[1] = (byte)((Sap << 4) | (Blocks & 0x0F));
                    b[8] = (byte)((ShortFormat << 2) | (Resync ? 0x02 : 0) | (Whole ? 0x01 : 0));
                    b[9] = (byte)BitPadding;
                    break;
                default:
                    b[0] |= (byte)(PadOctets & 0x10);
                    b[1] = (byte)((Sap << 4) | (PadOctets & 0x0F));
                    b[8] = (byte)((Whole ? 0x80 : 0) | (Blocks & 0x7F));
                    b[9] = (Format == DmrFormat.Confirmed) ? (byte)((Resync ? 0x80 : 0) | ((Sequence & 7) << 4) | (Fragment & 0x0F)) : (byte)(Fragment & 0x0F);
                    break;
            }
            DmrData.SetHeaderChecksum(b, DmrData.MaskDataHeader);
            return b;
        }

        // "kind 3 (with receipt), 9 blocks, from 3104123 to 3104124": for the Details page.
        public string Describe()
        {
            string what;
            switch (Format)
            {
                case DmrFormat.Response: what = "a receipt" + (ResponseClass == 0 && ResponseType == 1 ? " (got number " + ResponseStatus.ToString(CultureInfo.InvariantCulture) + ")" : " (class " + ResponseClass.ToString(CultureInfo.InvariantCulture) + ", type " + ResponseType.ToString(CultureInfo.InvariantCulture) + ")"); break;
                case DmrFormat.Unconfirmed: what = "data without receipt"; break;
                case DmrFormat.Confirmed: what = "data with receipt, number " + Sequence.ToString(CultureInfo.InvariantCulture); break;
                case DmrFormat.ShortData: what = "short data" + (ReceiptWanted ? " with receipt" : ""); break;
                case DmrFormat.RawShortData: what = "raw short data"; break;
                default: what = "kind " + Format.ToString(CultureInfo.InvariantCulture); break;
            }
            return what + ", " + Blocks.ToString(CultureInfo.InvariantCulture) + " blocks, from " + From.ToString(CultureInfo.InvariantCulture) +
                   " to " + (Group ? "TG " : "") + To.ToString(CultureInfo.InvariantCulture);
        }
    }

    // A message put together from its bursts.
    public sealed class DmrPacket
    {
        public DmrDataHeader Header;
        public byte[] HeaderBytes;
        public int Rate;            // the blocks' kind: DmrKind.HalfRate, ThreeQuarter, FullRate; 0 for a receipt
        public byte[] Data;         // the blocks' user data, in order: the message, its padding and the CRC-32
        public int BlocksMissing;
        public int LeadIn;          // control blocks heard before the header
        public bool Slot2;
        public bool Repeater;
        public bool CrcOk;          // the whole message's CRC-32
        public int BlockChecksBad;  // blocks whose CRC-9 was wrong (data with receipt)

        // The message without its padding and CRC-32.
        public byte[] Payload
        {
            get
            {
                if (Data == null)
                {
                    return new byte[0];
                }
                int n = Data.Length;
                if (Header.Format == DmrFormat.ShortData || Header.Format == DmrFormat.RawShortData)
                {
                    n -= (CrcOk ? 4 : 0) + Header.BitPadding / 8;
                }
                else
                {
                    n -= 4 + Header.PadOctets;
                }
                n = Math.Max(0, Math.Min(n, Data.Length));
                var p = new byte[n];
                Array.Copy(Data, p, n);
                return p;
            }
        }

        public bool Complete { get { return BlocksMissing == 0; } }
    }

    public static class DmrData
    {
        public const int MaskDataHeader = 0xCCCC;
        public const int MaskControl = 0xA5A5;
        public const int Crc9MaskHalf = 0x0F0;
        public const int Crc9MaskThreeQuarter = 0x1FF;
        public const int Crc9MaskFull = 0x10F;

        // Lead-in blocks before a text, as TYT's firmware sends (section 3.3).
        public const int LeadIn = 16;

        public const int SapPacket = 4;
        public const int SapShortData = 10;

        public static string Hex(byte[] b, int offset, int count)
        {
            var sb = new StringBuilder(count * 3);
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }
                sb.Append(b[offset + i].ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        // CRC-CCITT (x^16 + x^12 + x^5 + 1), from 0, most significant bit first.
        public static int CrcCcitt(byte[] data, int offset, int count)
        {
            int crc = 0;
            for (int i = 0; i < count; i++)
            {
                crc ^= data[offset + i] << 8;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = ((crc & 0x8000) != 0) ? ((crc << 1) ^ 0x1021) : (crc << 1);
                    crc &= 0xFFFF;
                }
            }
            return crc;
        }

        // A header's or control block's checksum: over its first 10 bytes,
        // inverted, then the kind's mask (B.3.12).
        public static int HeaderChecksum(byte[] b, int mask)
        {
            return (~CrcCcitt(b, 0, 10) & 0xFFFF) ^ mask;
        }

        public static void SetHeaderChecksum(byte[] b, int mask)
        {
            int c = HeaderChecksum(b, mask);
            b[10] = (byte)(c >> 8);
            b[11] = (byte)c;
        }

        public static bool HeaderChecksumOk(byte[] b, int mask)
        {
            return b != null && b.Length >= 12 && HeaderChecksum(b, mask) == ((b[10] << 8) | b[11]);
        }

        // The whole message's CRC-32 (B.3.9): x^32 + x^26 + x^23 + x^22 + x^16
        // + x^12 + x^11 + x^10 + x^8 + x^7 + x^5 + x^4 + x^2 + x + 1, from 0,
        // over the bytes taken two at a time, the second of each pair first;
        // stored low byte first.
        public static uint Crc32(byte[] data, int count)
        {
            uint crc = 0;
            for (int i = 0; i < count; i++)
            {
                int j = i ^ 1;
                byte b = (j < count) ? data[j] : (byte)0;
                crc ^= (uint)b << 24;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = ((crc & 0x80000000u) != 0) ? ((crc << 1) ^ 0x04C11DB7u) : (crc << 1);
                }
            }
            return crc;
        }

        // A block's CRC-9 when a receipt is wanted (B.3.10): x^9 + x^6 + x^4 +
        // x^3 + 1, over the block's user data and then its 7-bit serial number,
        // inverted, then the rate's mask.
        public static int Crc9(byte[] data, int offset, int count, int serial, int mask)
        {
            int crc = 0;
            for (int i = 0; i < count * 8 + 7; i++)
            {
                int bit = (i < count * 8) ? (data[offset + i / 8] >> (7 - (i % 8))) & 1 : (serial >> (6 - (i - count * 8))) & 1;
                int top = (crc >> 8) & 1;
                crc = (crc << 1) & 0x1FF;
                if ((top ^ bit) != 0)
                {
                    crc ^= 0x059;
                }
            }
            return (~crc & 0x1FF) ^ mask;
        }

        public static int Crc9Mask(int rate)
        {
            return (rate == DmrKind.ThreeQuarter) ? Crc9MaskThreeQuarter : (rate == DmrKind.FullRate) ? Crc9MaskFull : Crc9MaskHalf;
        }

        // The user data in a block: all of it, or two bytes fewer (the serial
        // number and the CRC-9) when a receipt is wanted.
        public static int DataPerBlock(int rate, bool confirmed)
        {
            return DmrKind.Length(rate) - (confirmed ? 2 : 0);
        }

        // A lead-in block: n bursts still to come after it, for to from from.
        public static byte[] LeadInBlock(int to, int from, bool group, int toCome)
        {
            var b = new byte[12];
            b[0] = 0xBD;                       // last block, opcode 0x3D: preamble
            b[1] = 0x00;
            b[2] = (byte)(0x80 | (group ? 0x40 : 0)); // data follows; to a talk group
            b[3] = (byte)Math.Min(255, toCome);
            b[4] = (byte)(to >> 16); b[5] = (byte)(to >> 8); b[6] = (byte)to;
            b[7] = (byte)(from >> 16); b[8] = (byte)(from >> 8); b[9] = (byte)from;
            SetHeaderChecksum(b, MaskControl);
            return b;
        }

        // A lead-in block's bursts to come, or -1 when it is not one.
        public static int LeadInCount(byte[] b)
        {
            return (b != null && b.Length >= 12 && (b[0] & 0x3F) == 0x3D) ? b[3] : -1;
        }

        // The bursts of a message: the lead-in, the header, the blocks.
        // header.Blocks and PadOctets (or BitPadding) are set here; the
        // message is padded and its CRC-32 put at the end of the last block.
        public static List<DmrOutBurst> Bursts(DmrDataHeader header, byte[] payload, int rate, int leadIn)
        {
            bool confirmed = header.Format == DmrFormat.Confirmed || (header.ReceiptWanted && header.Format == DmrFormat.ShortData);
            int per = DataPerBlock(rate, confirmed);
            int blocks = Math.Max(1, (payload.Length + 4 + per - 1) / per);
            int total = blocks * per;
            int pad = total - payload.Length - 4;
            header.Blocks = blocks;
            if (header.Format == DmrFormat.ShortData || header.Format == DmrFormat.RawShortData)
            {
                header.BitPadding = pad * 8;
            }
            else
            {
                header.PadOctets = pad;
            }

            var data = new byte[total];
            Array.Copy(payload, data, payload.Length);
            uint crc = Crc32(data, total - 4);
            data[total - 4] = (byte)crc;
            data[total - 3] = (byte)(crc >> 8);
            data[total - 2] = (byte)(crc >> 16);
            data[total - 1] = (byte)(crc >> 24);

            var list = new List<DmrOutBurst>();
            for (int i = 0; i < leadIn; i++)
            {
                list.Add(new DmrOutBurst { Kind = DmrKind.Control, Bytes = LeadInBlock(header.To, header.From, header.Group, leadIn - i + blocks) });
            }
            list.Add(new DmrOutBurst { Kind = DmrKind.Header, Bytes = header.ToBytes() });
            int mask = Crc9Mask(rate);
            for (int i = 0; i < blocks; i++)
            {
                var b = new byte[DmrKind.Length(rate)];
                if (confirmed)
                {
                    int c9 = Crc9(data, i * per, per, i & 0x7F, mask);
                    b[0] = (byte)(((i & 0x7F) << 1) | ((c9 >> 8) & 1));
                    b[1] = (byte)c9;
                    Array.Copy(data, i * per, b, 2, per);
                }
                else
                {
                    Array.Copy(data, i * per, b, 0, per);
                }
                list.Add(new DmrOutBurst { Kind = rate, Bytes = b });
            }
            return list;
        }

        // A receipt: "got number n" (an ACK, 9.2.4) to the station that asked.
        public static List<DmrOutBurst> Receipt(DmrDataHeader asked, int me)
        {
            var h = new DmrDataHeader
            {
                Format = DmrFormat.Response,
                Sap = asked.Sap,
                To = asked.From,
                From = me,
                ResponseClass = 0,
                ResponseType = 1,
                ResponseStatus = (asked.Format == DmrFormat.Confirmed) ? asked.Sequence : 0,
            };
            return new List<DmrOutBurst> { new DmrOutBurst { Kind = DmrKind.Header, Bytes = h.ToBytes() } };
        }

        // The body of a 0B frame's bursts: for each, the register value, the
        // length and the bytes. A header or control block goes as 10 bytes,
        // the chip adding its checksum, unless pcChecksums.
        public static byte[] Body(List<DmrOutBurst> bursts, bool pcChecksums)
        {
            var body = new List<byte>();
            foreach (DmrOutBurst b in bursts)
            {
                int len = b.Bytes.Length;
                if (!pcChecksums && (b.Kind == DmrKind.Header || b.Kind == DmrKind.Control || b.Kind == DmrKind.Terminator))
                {
                    len = 10;
                }
                body.Add(DmrKind.Register(b.Kind));
                body.Add((byte)len);
                for (int i = 0; i < len; i++)
                {
                    body.Add(b.Bytes[i]);
                }
            }
            return body.ToArray();
        }

        // The 0B frames for a transmission: its number, the part (bit 7 on the
        // last), in part 0 the flags, and the bursts cut into parts.
        public const int PartSize = 256;
        public const int MaxBody = 1536;

        public static List<byte[]> Frames(int id, byte[] body, bool pcChecksums)
        {
            var frames = new List<byte[]>();
            int parts = Math.Max(1, (body.Length + PartSize - 1) / PartSize);
            for (int p = 0; p < parts; p++)
            {
                int from = p * PartSize;
                int n = Math.Min(PartSize, body.Length - from);
                var f = new List<byte> { (byte)id, (byte)(p | ((p == parts - 1) ? 0x80 : 0)) };
                if (p == 0)
                {
                    f.Add((byte)(pcChecksums ? 0x01 : 0x00));
                }
                for (int i = 0; i < n; i++)
                {
                    f.Add(body[from + i]);
                }
                frames.Add(f.ToArray());
            }
            return frames;
        }
    }

    // Puts messages together from the bursts the radio hands over. A lead-in
    // is counted; a header starts a message; its blocks are placed by the
    // radio's count of time slots (two to a burst), so that a block not heard
    // leaves a gap rather than moving the rest; a receipt is a message by
    // itself. A message is finished when its last block is in, or when no
    // burst of it has come for TimeoutMs.
    public sealed class DmrAssembler
    {
        public const int TimeoutMs = 700; // ten bursts' time

        private sealed class Building
        {
            public DmrPacket Packet;
            public int HeaderSlot;
            public byte[][] Blocks;
            public int Have;
            public long LastAt;
            public bool BySlot; // the first block came two slots after the header: the radio's count can place the rest
        }

        private Building building;
        private int leadIn;
        private long leadInAt;
        private int lastNumber = -1;
        private int lastSlot = -1;
        private byte[] lastBytes;

        public int BurstsLost { get; private set; }

        // A message finished.
        public event Action<DmrPacket> Finished;

        // A header heard (before its blocks), so that a receipt can be made ready.
        public event Action<DmrDataHeader> HeaderHeard;

        // Lines for the Details page.
        public event Action<string> Detail;

        public void Take(DmrBurst b, long now)
        {
            if (lastNumber >= 0 && ((lastNumber + 1) & 0xFF) != b.Number)
            {
                int lost = (b.Number - lastNumber - 1) & 0xFF;
                BurstsLost += lost;
                Detail?.Invoke("DMR data: " + lost.ToString(CultureInfo.InvariantCulture) + " burst(s) the radio could not hand over.");
            }
            lastNumber = b.Number;

            // The same burst told twice.
            if (b.SlotCount == lastSlot && lastBytes != null && Same(lastBytes, b.Bytes))
            {
                return;
            }
            lastSlot = b.SlotCount;
            lastBytes = b.Bytes;

            Tick(now);

            switch (b.Kind)
            {
                case DmrKind.Control:
                    if (DmrData.LeadInCount(b.Bytes) >= 0)
                    {
                        if (now - leadInAt > TimeoutMs)
                        {
                            leadIn = 0;
                        }
                        leadIn++;
                        leadInAt = now;
                    }
                    break;

                case DmrKind.Header:
                    StartMessage(b, now);
                    break;

                case DmrKind.HalfRate:
                case DmrKind.ThreeQuarter:
                case DmrKind.FullRate:
                    AddBlock(b, now);
                    break;
            }
        }

        // Finishes a message whose bursts stopped coming.
        public void Tick(long now)
        {
            if (building != null && now - building.LastAt > TimeoutMs)
            {
                Finish();
            }
        }

        private void StartMessage(DmrBurst b, long now)
        {
            if (building != null)
            {
                Finish();
            }
            DmrDataHeader h = DmrDataHeader.Parse(b.Bytes);
            int lead = (now - leadInAt <= TimeoutMs) ? leadIn : 0;
            leadIn = 0;
            var p = new DmrPacket { Header = h, HeaderBytes = b.Bytes, LeadIn = lead, Slot2 = b.Slot2, Repeater = b.Repeater };
            HeaderHeard?.Invoke(h);
            if (h.Format == DmrFormat.Response && h.Blocks == 0)
            {
                Finished?.Invoke(p);
                return;
            }
            if (h.Blocks == 0 || h.Blocks > 127)
            {
                Finished?.Invoke(p);
                return;
            }
            building = new Building { Packet = p, HeaderSlot = b.SlotCount, Blocks = new byte[h.Blocks][], LastAt = now };
        }

        private void AddBlock(DmrBurst b, long now)
        {
            Building m = building;
            if (m == null)
            {
                return;
            }
            if (m.Packet.Rate == 0)
            {
                m.Packet.Rate = b.Kind;
            }
            // Where the block goes: one burst every other slot after the
            // header, when the radio's count of slots is seen to say so;
            // otherwise the next free place.
            int place = -1;
            int step = (b.SlotCount - m.HeaderSlot) & 0xFF;
            if (m.Have == 0)
            {
                m.BySlot = step == 2;
            }
            if (m.BySlot && step % 2 == 0 && step >= 2 && step / 2 - 1 < m.Blocks.Length && m.Blocks[step / 2 - 1] == null)
            {
                place = step / 2 - 1;
            }
            else
            {
                for (int i = 0; i < m.Blocks.Length; i++)
                {
                    if (m.Blocks[i] == null)
                    {
                        place = i;
                        break;
                    }
                }
            }
            if (place < 0)
            {
                return;
            }
            m.Blocks[place] = b.Bytes;
            m.Have++;
            m.LastAt = now;
            // The last block, or all of them: nothing more of this message is to come.
            if (place == m.Blocks.Length - 1 || m.Have == m.Blocks.Length)
            {
                Finish();
            }
        }

        private void Finish()
        {
            Building m = building;
            building = null;
            if (m == null)
            {
                return;
            }
            DmrPacket p = m.Packet;
            DmrDataHeader h = p.Header;
            bool confirmed = h.Format == DmrFormat.Confirmed || (h.ReceiptWanted && h.Format == DmrFormat.ShortData);
            int rate = (p.Rate != 0) ? p.Rate : DmrKind.HalfRate;
            int per = DmrData.DataPerBlock(rate, confirmed);
            var data = new byte[per * m.Blocks.Length];
            int mask = DmrData.Crc9Mask(rate);
            for (int i = 0; i < m.Blocks.Length; i++)
            {
                byte[] blk = m.Blocks[i];
                if (blk == null)
                {
                    p.BlocksMissing++;
                    continue;
                }
                int from = confirmed ? 2 : 0;
                Array.Copy(blk, from, data, i * per, Math.Min(per, blk.Length - from));
                if (confirmed && blk.Length >= 2 + per)
                {
                    int c9 = DmrData.Crc9(blk, 2, per, blk[0] >> 1, mask);
                    if (c9 != (((blk[0] & 1) << 8) | blk[1]))
                    {
                        p.BlockChecksBad++;
                    }
                }
            }
            p.Data = data;
            if (data.Length >= 4)
            {
                uint crc = DmrData.Crc32(data, data.Length - 4);
                uint got = (uint)(data[data.Length - 4] | (data[data.Length - 3] << 8) | (data[data.Length - 2] << 16) | (data[data.Length - 1] << 24));
                p.CrcOk = crc == got;
            }
            Finished?.Invoke(p);
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
