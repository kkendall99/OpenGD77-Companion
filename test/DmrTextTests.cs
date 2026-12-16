// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// DMR text messages (docs/DMR-SMS.md in the firmware's repository): the
// published captures of real texts read and written back byte for byte, the
// checksums against the captures' own, the three forms, a message put
// together from bursts with one lost or told twice, the messenger's tries and
// receipts; and against the firmware (radiosim), a text sent and delivered, a
// text received and its receipts sent, a text tried three ways and given up.
//
// The captures:
//   TYT: an MD-380 with TYT's firmware sending "This is a test from kk4vcz!"
//     from 3147092 to 99, published in md380tools (applet/src/dmr.c).
//   BrandMeister: its service 262993 answering 2040093, and a receipt, a
//     lead-in block and two short-data headers, published in
//     pyopower/opengd77-sms (DOCUMENTATIE/).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static byte[] HexBytes(string hex)
        {
            string[] parts = hex.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Select(p => byte.Parse(p, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        }

        private const string TytHeader = "02 40 00 00 63 30 05 54 88 00 83 0c";
        private const string TytData =
            "45 00 00 5c 00 03 00 00 40 11 5c a8 " +
            "0c 30 05 54 0c 00 00 63 0f a7 0f a7 " +
            "00 48 d1 dc 00 3e e0 00 92 04 0d 00 " +
            "0a 00 54 00 68 00 69 00 73 00 20 00 " +
            "69 00 73 00 20 00 61 00 20 00 74 00 " +
            "65 00 73 00 74 00 20 00 66 00 72 00 " +
            "6f 00 6d 00 20 00 6b 00 6b 00 34 00 " +
            "76 00 63 00 7a 00 21 00 9e 21 5a 5c";
        private const string BmData =
            "45 00 00 76 05 63 00 00 40 11 38 84 " +
            "0C 04 03 51 0C 1F 21 1D 0F A7 0F A7 " +
            "00 62 A3 80 00 58 E0 00 83 64 0D 00 " +
            "0A 00 48 00 69 00 20 00 48 00 61 00 " +
            "6E 00 73 00 2C 00 0A 00 53 00 4D 00 " +
            "53 00 20 00 77 00 61 00 73 00 20 00 " +
            "72 00 65 00 63 00 65 00 69 00 76 00 " +
            "65 00 64 00 20 00 62 00 79 00 20 00 " +
            "74 00 68 00 65 00 20 00 53 00 79 00 " +
            "73 00 74 00 65 00 6D 00 2E 00 00 00";

        private static void DmrTextChecks()
        {
            DmrChecksumChecks();
            DmrCaptureChecks();
            DmrFormChecks();
            DmrAssemblyChecks();
            DmrLinkFrameChecks();
            DmrMessengerChecks();
            string dir = Path.Combine(Path.GetTempPath(), "opengd77-companion-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                DmrFileChecks(dir);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static void DmrChecksumChecks()
        {
            Check(DmrData.HeaderChecksumOk(HexBytes(TytHeader), DmrData.MaskDataHeader), "TYT's header: its checksum is CRC-CCITT, inverted, then CCCC");
            Check(DmrData.HeaderChecksumOk(HexBytes("43 48 1F 21 1D 04 03 51 8D 88 E6 86"), DmrData.MaskDataHeader), "BrandMeister's header with receipt");
            Check(DmrData.HeaderChecksumOk(HexBytes("01 40 04 03 51 1F 21 1D 00 08 41 17"), DmrData.MaskDataHeader), "a receipt");
            Check(DmrData.HeaderChecksumOk(HexBytes("4D AA 23 F6 6E 04 03 51 53 20 D8 75"), DmrData.MaskDataHeader) &&
                  DmrData.HeaderChecksumOk(HexBytes("4D A8 23 F6 6E 04 03 51 53 00 3A 70"), DmrData.MaskDataHeader), "BrandMeister's two short-data headers");
            Check(DmrData.HeaderChecksumOk(HexBytes("BD 00 80 1B 1F 21 1D 04 03 51 86 1F"), DmrData.MaskControl), "a lead-in block: A5A5");
            Check(!DmrData.HeaderChecksumOk(HexBytes("BD 00 80 1B 1F 21 1D 04 03 51 86 1F"), DmrData.MaskDataHeader), "with the header's mask it is wrong");

            byte[] tyt = HexBytes(TytData);
            uint crc = DmrData.Crc32(tyt, 92);
            uint stored = (uint)(tyt[92] | (tyt[93] << 8) | (tyt[94] << 16) | (tyt[95] << 24));
            Check(crc == stored, "TYT's whole-message CRC-32, in its last four bytes, low first: " + crc.ToString("X8", CultureInfo.InvariantCulture));
            Equal(0x5CA8, DmrText.InternetChecksum(Zeroed(tyt, 10, 20), 0, 20, 0), "TYT's IP checksum");
            byte[] bm = HexBytes(BmData);
            Equal(0x3884, DmrText.InternetChecksum(Zeroed(bm, 10, 20), 0, 20, 0), "BrandMeister's IP checksum");
        }

        private static byte[] Zeroed(byte[] b, int at, int length)
        {
            var c = new byte[length];
            Array.Copy(b, c, length);
            c[at] = 0;
            c[at + 1] = 0;
            return c;
        }

        private static void DmrCaptureChecks()
        {
            // TYT's header read.
            DmrDataHeader h = DmrDataHeader.Parse(HexBytes(TytHeader));
            Check(h.Format == DmrFormat.Unconfirmed && !h.Group && !h.ReceiptWanted && h.Sap == 4 && h.PadOctets == 0 && h.To == 99 && h.From == 3147092 &&
                  h.Whole && h.Blocks == 8, "TYT's header: data without receipt, an internet packet, 8 blocks, from 3147092 to 99: " + h.Describe());
            Equal(TytHeader.ToUpperInvariant(), DmrData.Hex(h.ToBytes(), 0, 12), "written back the same");
            foreach (string capture in new[] { "43 48 1F 21 1D 04 03 51 8D 88 E6 86", "01 40 04 03 51 1F 21 1D 00 08 41 17", "4D AA 23 F6 6E 04 03 51 53 20 D8 75", "4D A8 23 F6 6E 04 03 51 53 00 3A 70" })
            {
                DmrDataHeader c = DmrDataHeader.Parse(HexBytes(capture));
                Equal(capture, DmrData.Hex(c.ToBytes(), 0, 12), "a captured header written back the same (" + c.Describe() + ")");
            }
            DmrDataHeader bmc = DmrDataHeader.Parse(HexBytes("43 48 1F 21 1D 04 03 51 8D 88 E6 86"));
            Check(bmc.Format == DmrFormat.Confirmed && bmc.ReceiptWanted && bmc.PadOctets == 8 && bmc.Blocks == 13 && bmc.Resync && bmc.Sequence == 0 && bmc.From == 262993, "BrandMeister's: with receipt, number 0, 13 blocks");
            DmrDataHeader sd = DmrDataHeader.Parse(HexBytes("4D AA 23 F6 6E 04 03 51 53 20 D8 75"));
            Check(sd.Format == DmrFormat.ShortData && sd.ReceiptWanted && sd.Sap == DmrData.SapShortData && sd.Blocks == 10 && sd.ShortFormat == DmrText.ShortFormatUtf16 && sd.BitPadding == 32,
                  "short data: 10 blocks, encoding 20, 32 bits of padding");

            // The receipt BrandMeister's header asked for, made here: byte for byte the one captured.
            List<DmrOutBurst> receipt = DmrData.Receipt(bmc, 0x1F211D);
            Check(receipt.Count == 1 && receipt[0].Kind == DmrKind.Header, "a receipt is one header");
            Equal("01 40 04 03 51 1F 21 1D 00 08 41 17", DmrData.Hex(receipt[0].Bytes, 0, 12), "the receipt made here is the one captured");
            Check(DmrDataHeader.Parse(receipt[0].Bytes).IsReceiptFor(0), "it says number 0 came");

            // A lead-in block made here, as captured.
            Equal("BD 00 80 1B 1F 21 1D 04 03 51 86 1F", DmrData.Hex(DmrData.LeadInBlock(0x1F211D, 0x040351, false, 0x1B), 0, 12), "a lead-in block made here, as captured");

            // TYT's text made into bursts here: its header and its eight blocks, byte for byte.
            byte[] tyt = HexBytes(TytData);
            var made = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = DmrData.SapPacket, To = 99, From = 3147092 };
            byte[] packet = new byte[92];
            Array.Copy(tyt, packet, 92);
            List<DmrOutBurst> bursts = DmrData.Bursts(made, packet, DmrKind.HalfRate, 0);
            Check(bursts.Count == 9 && bursts[0].Kind == DmrKind.Header, "a header and 8 blocks");
            Equal(TytHeader.ToUpperInvariant(), DmrData.Hex(bursts[0].Bytes, 0, 12), "its header, as TYT's");
            bool same = bursts.Count == 9;
            for (int i = 1; i < bursts.Count && same; i++)
            {
                same = bursts[i].Kind == DmrKind.HalfRate && DmrData.Hex(bursts[i].Bytes, 0, 12) == DmrData.Hex(tyt, (i - 1) * 12, 12);
            }
            Check(same, "and its blocks, the CRC-32 in the last");

            // The internet packet made here around TYT's own UDP data: the same 92 bytes.
            byte[] udpData = new byte[92 - 28];
            Array.Copy(tyt, 28, udpData, 0, udpData.Length);
            byte[] rebuilt = DmrText.Packet(3147092, 99, false, DmrText.PortMotorola, 3, udpData);
            Equal(DmrData.Hex(tyt, 0, 92), DmrData.Hex(rebuilt, 0, rebuilt.Length), "the IP and UDP headers made here, checksums and all, as TYT's");

            // Put together from its bursts, and read.
            DmrPacket p = AssembleBursts(bursts, 0);
            Check(p != null && p.Complete && p.CrcOk && p.LeadIn == 0 && p.Rate == DmrKind.HalfRate, "TYT's text put together from its bursts, the CRC-32 right");
            DmrTextRead r = (p != null) ? DmrText.Read(p) : null;
            Check(r != null && r.Form == DmrTextForm.Motorola && r.Text == "This is a test from kk4vcz!" && r.From == 3147092 && r.To == 99 && !r.Group,
                  "read: Motorola's form, \"" + r?.Text + "\"");
            Check(r != null && r.MotorolaReceiptWanted && r.MotorolaSequence == 0x12 && r.PacketId == 3, "it asks Motorola's receipt (E0), its number 18");

            // BrandMeister's text: ten of its eleven blocks were published; the
            // eleventh, padding and the CRC-32, is made here.
            byte[] bm = HexBytes(BmData);
            byte[] bmPacket = new byte[118];
            Array.Copy(bm, bmPacket, 118);
            var bmHeader = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = DmrData.SapPacket, To = 0x1F211D, From = 0x040351 };
            List<DmrOutBurst> bmBursts = DmrData.Bursts(bmHeader, bmPacket, DmrKind.HalfRate, 3);
            Check(bmHeader.PadOctets == 10 && bmHeader.Blocks == 11, "BrandMeister's text: 11 blocks, 10 bytes of padding, as its header said (pad=0A)");
            bool bmSame = true;
            for (int i = 0; i < 10; i++)
            {
                bmSame &= DmrData.Hex(bmBursts[4 + i].Bytes, 0, 12) == DmrData.Hex(bm, i * 12, 12);
            }
            Check(bmSame, "its ten published blocks made here the same");
            Check(DmrData.LeadInCount(bmBursts[0].Bytes) == 14 && DmrData.LeadInCount(bmBursts[2].Bytes) == 12, "the lead-in counts the bursts still to come: 14, 13, 12 (the last, as BrandMeister's, the header and the blocks)");
            p = AssembleBursts(bmBursts, 0);
            r = (p != null) ? DmrText.Read(p) : null;
            Check(p != null && p.LeadIn == 3 && p.CrcOk, "put together, its lead-in counted");
            Check(r != null && r.Text == "Hi Hans,\nSMS was received by the System." && r.From == 262993 && r.MotorolaReceiptWanted && r.MotorolaSequence == 3,
                  "read: \"" + r?.Text + "\", with a line break, Motorola's receipt asked");
        }

        // Bursts made here, as the radio would hand them over, through an assembler.
        private static DmrPacket AssembleBursts(List<DmrOutBurst> bursts, int firstSlot, int skip = -1, int twice = -1)
        {
            var a = new DmrAssembler();
            DmrPacket got = null;
            a.Finished += x => got = x;
            long now = 1000;
            int number = 0;
            int slot = firstSlot;
            for (int i = 0; i < bursts.Count; i++)
            {
                var b = new DmrBurst { Number = number++ & 0xFF, Kind = bursts[i].Kind, SlotCount = slot & 0xFF, Bytes = bursts[i].Bytes };
                slot += 2;
                now += 60;
                if (i == skip)
                {
                    continue; // not heard: no number used either
                }
                a.Take(b, now);
                if (i == twice)
                {
                    a.Take(new DmrBurst { Number = number++ & 0xFF, Kind = b.Kind, SlotCount = b.SlotCount, Bytes = b.Bytes }, now);
                }
            }
            a.Tick(now + DmrAssembler.TimeoutMs + 1);
            return got;
        }

        private static void DmrFormChecks()
        {
            foreach (DmrTextForm form in new[] { DmrTextForm.Motorola, DmrTextForm.Standard, DmrTextForm.ShortData })
            {
                foreach (int rate in new[] { DmrKind.HalfRate, DmrKind.ThreeQuarter })
                {
                    foreach (bool link in new[] { false, true })
                    {
                        string text = "Héllo from KK7TST, " + DmrText.FormName(form);
                        byte[] payload = DmrText.Write(form, 3104555, 3104123, false, text, 77, true);
                        var h = new DmrDataHeader
                        {
                            Format = (form == DmrTextForm.ShortData) ? DmrFormat.ShortData : link ? DmrFormat.Confirmed : DmrFormat.Unconfirmed,
                            ReceiptWanted = link,
                            Sap = (form == DmrTextForm.ShortData) ? DmrData.SapShortData : DmrData.SapPacket,
                            ShortFormat = DmrText.ShortFormatUtf16,
                            To = 3104123,
                            From = 3104555,
                            Sequence = 5,
                            Resync = true,
                        };
                        List<DmrOutBurst> bursts = DmrData.Bursts(h, payload, rate, 2);
                        DmrPacket p = AssembleBursts(bursts, 100);
                        DmrTextRead r = (p != null) ? DmrText.Read(p) : null;
                        string what = DmrText.FormName(form) + ", " + DmrKind.Rate(rate) + (link ? ", with receipt" : "");
                        Check(p != null && p.Complete && p.CrcOk && p.BlockChecksBad == 0 && p.Rate == rate, what + ": made into bursts and put together, every checksum right");
                        Check(r != null && r.Form == form && r.Text == text && r.From == 3104555 && r.To == 3104123, what + ": read back \"" + r?.Text + "\"");
                        if (form == DmrTextForm.Motorola)
                        {
                            Check(r != null && r.MotorolaReceiptWanted && r.MotorolaSequence == (77 & 0x1F) && r.PacketId == 77, what + ": Motorola's receipt asked, its number");
                        }
                    }
                }
            }

            // To a talk group: 225.(TG), and the header's group bit.
            byte[] tg = DmrText.Write(DmrTextForm.Motorola, 3104555, 3104, true, "Net at 7", 1, false);
            Check(tg[16] == 225 && tg[17] == 0 && tg[18] == 0x0C && tg[19] == 0x20 && tg[30] == 0xA0, "to TG 3104: 225.0.12.32, no receipt asked (A0)");
            var tgh = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, Group = true, To = 3104, From = 3104555 };
            DmrPacket tgp = AssembleBursts(DmrData.Bursts(tgh, tg, DmrKind.HalfRate, 1), 0);
            DmrTextRead tgr = DmrText.Read(tgp);
            Check(tgr.Group && tgr.To == 3104 && tgr.Text == "Net at 7" && !tgr.MotorolaReceiptWanted, "read back: to the talk group");
            Check((DmrData.LeadInBlock(3104, 3104555, true, 5)[2] & 0x40) != 0, "a lead-in block to a talk group says so");

            // Motorola's receipt.
            byte[] mr = DmrText.WriteMotorolaReceipt(3104555, 3104123, 0x12, 9);
            Check(mr.Length == 33 && mr[24] == 0 && mr[25] == 13 && mr[28] == 0x00 && mr[29] == 0x03 && mr[30] == 0xBF && mr[32] == 0x12, "Motorola's receipt: 00 03 BF 00 n, in a packet of 33 bytes");
            DmrPacket mp = AssembleBursts(DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104123, From = 3104555 }, mr, DmrKind.HalfRate, 0), 0);
            DmrTextRead mrr = DmrText.Read(mp);
            Check(mrr.MotorolaReceipt && mrr.MotorolaSequence == 0x12 && mrr.Text == null, "read back as a receipt for number 18");

            // Not a text.
            byte[] gps = DmrText.Packet(3104123, 3104555, false, 4001, 1, new byte[] { 1, 2, 3, 4 });
            DmrPacket gp = AssembleBursts(DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = 3104123 }, gps, DmrKind.HalfRate, 0), 0);
            DmrTextRead gr = DmrText.Read(gp);
            Check(gr.Text == null && gr.Other == "port 4001 (a position)", "a position (port 4001) is not a text: " + gr.Other);

            Equal(DmrText.MaxLetters, DmrText.CleanToSend(new string('x', 200)).Length, "a text is cut at 140 letters");
            Equal("two\nlines", DmrText.CleanToSend("  two\r\nlines\u0007 "), "line breaks kept, other control characters not");
        }

        private static void DmrAssemblyChecks()
        {
            var h = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = 3104123 };
            byte[] payload = DmrText.Write(DmrTextForm.Motorola, 3104123, 3104555, false, "A block lost on the way here", 5, false);
            List<DmrOutBurst> bursts = DmrData.Bursts(h, payload, DmrKind.HalfRate, 2);
            int blocks = h.Blocks;

            // A block not heard: a gap, not the rest moved up.
            DmrPacket p = AssembleBursts(bursts, 250, 5);
            Check(p != null && p.BlocksMissing == 1 && !p.CrcOk, "a block not heard: one missing, the CRC-32 wrong");
            Check(p != null && DmrData.Hex(p.Data, 3 * 12, 12) == DmrData.Hex(bursts[6].Bytes, 0, 12), "the blocks after it in their places, by the radio's count of slots (which went round past 255)");
            // A burst told twice.
            p = AssembleBursts(bursts, 0, -1, 4);
            Check(p != null && p.Complete && p.CrcOk, "a burst told twice is taken once");
            // The last block lost: the message ends when the bursts stop.
            p = AssembleBursts(bursts, 0, bursts.Count - 1);
            Check(p != null && p.BlocksMissing == 1, "the last block lost: finished by the time limit, one missing");
            // A burst the radio could not hand over: counted.
            var a = new DmrAssembler();
            var said = new List<string>();
            a.Detail += said.Add;
            a.Take(new DmrBurst { Number = 10, Kind = DmrKind.Control, Bytes = bursts[0].Bytes }, 0);
            a.Take(new DmrBurst { Number = 13, Kind = DmrKind.Control, Bytes = bursts[1].Bytes, SlotCount = 6 }, 60);
            Check(a.BurstsLost == 2 && said.Count == 1, "a step of 3 in the radio's numbers: 2 bursts lost, said on the Details page");
            Check(blocks >= 3, "the test text is several blocks: " + blocks);
        }

        private static void DmrLinkFrameChecks()
        {
            // 0A: a header and a three-quarter-rate block, on TS2 from a repeater, the second's flag wrong.
            var frame = new List<byte> { 7, (byte)(0x60 | 0x05), 40 };
            frame.AddRange(HexBytes(TytHeader));
            frame.AddRange(new byte[] { 8, (byte)(0x80 | 0x07), 42 });
            frame.AddRange(Enumerable.Repeat((byte)0x55, 18));
            List<DmrBurst> got = DmrBurst.ParseFrame(frame.ToArray());
            Check(got.Count == 2 && got[0].Number == 7 && got[0].Kind == DmrKind.Header && got[0].Slot2 && got[0].Repeater && !got[0].ChecksumBad && got[0].SlotCount == 40,
                  "0A: a header's number, kind, slot, repeater and count");
            Check(got.Count == 2 && got[1].Kind == DmrKind.ThreeQuarter && got[1].Bytes.Length == 18 && got[1].ChecksumBad, "and a three-quarter-rate block of 18 bytes, its flag wrong");
            frame.Add(0x99);
            Check(DmrBurst.ParseFrame(frame.ToArray()).Count == 2, "a stray byte at the end is passed over");

            // 0B: header and lead-in as 10 bytes (the chip makes their checksum), blocks whole.
            var h = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 99, From = 3104555 };
            List<DmrOutBurst> bursts = DmrData.Bursts(h, new byte[40], DmrKind.HalfRate, 2);
            byte[] body = DmrData.Body(bursts, false);
            Check(body[0] == 0x30 && body[1] == 10 && body[12] == 0x30 && body[24] == 0x60 && body[25] == 10 && body[36] == 0x70 && body[37] == 12,
                  "0B: lead-in 30, header 60 with 10 bytes; a half-rate block 70 with 12");
            byte[] mine = DmrData.Body(bursts, true);
            Check(mine[1] == 12 && mine[28] == 0x60 && mine[29] == 12, "with the PC's checksums, 12");
            List<byte[]> parts = DmrData.Frames(9, new byte[600], true);
            Check(parts.Count == 3 && parts[0][0] == 9 && parts[0][1] == 0 && parts[0][2] == 1 && parts[1][1] == 1 && parts[2][1] == 0x82 && parts[2].Length == 2 + 88,
                  "600 bytes go in three parts: the number, the part (bit 7 on the last), the flags in the first");

            RadioStatus s15 = RadioStatus.Parse("INFO v=15 fw=1.9 call=KK7TST ssid=9 path=WIDE1-1 freq=442800000 mode=DMR heard=0 good=0 lost=0 zone=0 ch=1 sq=10 cc=1 myid=3104555 au=0 name=BM Phoenix");
            Check(s15 != null && s15.KnowsDmrText && s15.KnowsCalls, "INFO v=15: DMR text messages known");
            Check(!DmrRadio("X", 442800000, 1).KnowsDmrText, "v=14: not");
            Equal("KD7YCX Edition v1.9 or later", Connection.FirmwareForDmrText, "the firmware the page asks for");
        }

        // The messenger with a stand-in for the radio: the jobs it is given,
        // answered by hand.
        private sealed class DmrBench
        {
            public readonly ManualClock Clock = new ManualClock { NowMs = 50000 };
            public readonly List<KeyValuePair<DmrJob, bool>> Jobs = new List<KeyValuePair<DmrJob, bool>>();
            public readonly List<ChatMessage> Arrived = new List<ChatMessage>();
            public readonly DmrMessages M;

            public DmrBench()
            {
                M = new DmrMessages(Clock, (j, first) => { Jobs.Add(new KeyValuePair<DmrJob, bool>(j, first)); return true; }) { MyId = 3104555, RadioReady = true, Channel = "BM Phoenix" };
                M.Arrived += Arrived.Add;
            }

            public DmrJob Last { get { return Jobs.Count > 0 ? Jobs[Jobs.Count - 1].Key : null; } }

            public void Ok(DmrJob j)
            {
                M.OnSendFinished(j, "ok");
            }

            public void Wait(int ms)
            {
                for (int t = 0; t < ms; t += 100)
                {
                    Clock.NowMs += 100;
                    M.Tick();
                }
            }

            // A message from another station, made into bursts and put together.
            public void Hear(DmrTextForm form, int from, int to, bool group, string text, int rate, bool link, bool motorolaReceipt, int number = 40)
            {
                byte[] payload = DmrText.Write(form, from, to, group, text, number, motorolaReceipt);
                var h = new DmrDataHeader
                {
                    Format = (form == DmrTextForm.ShortData) ? DmrFormat.ShortData : link ? DmrFormat.Confirmed : DmrFormat.Unconfirmed,
                    ReceiptWanted = link,
                    Group = group,
                    Sap = (form == DmrTextForm.ShortData) ? DmrData.SapShortData : DmrData.SapPacket,
                    ShortFormat = DmrText.ShortFormatUtf16,
                    To = to,
                    From = from,
                };
                DmrPacket p = AssembleBursts(DmrData.Bursts(h, payload, rate, 4), 0);
                M.OnPacket(p, link);
            }

            public void HearMotorolaReceipt(int from, int sequence)
            {
                byte[] payload = DmrText.WriteMotorolaReceipt(from, 3104555, sequence, 3);
                DmrPacket p = AssembleBursts(DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = from }, payload, DmrKind.HalfRate, 0), 0);
                M.OnPacket(p, false);
            }

            public void HearLinkReceipt(int from, int sequence)
            {
                var h = new DmrDataHeader { Format = DmrFormat.Response, Sap = 4, To = 3104555, From = from, ResponseClass = 0, ResponseType = 1, ResponseStatus = sequence };
                M.OnPacket(new DmrPacket { Header = h, HeaderBytes = h.ToBytes() }, false);
            }
        }

        // What a job sends, read back as the other radio would.
        private static DmrPacket JobPacket(DmrJob j)
        {
            return AssembleBursts(j.Bursts, 0);
        }

        private static void DmrMessengerChecks()
        {
            var b = new DmrBench();
            string problem;

            // A text to a station that never texted: Motorola's form, half rate,
            // no receipt from the layer below, Motorola's asked.
            ChatMessage m = b.M.Send("3104123", "Are you on the repeater tonight?", out problem);
            Check(m != null && problem == null && m.Peer == "3104123" && m.IsDmr, "a text to a DMR ID");
            Check(b.Jobs.Count == 1 && !b.Jobs[0].Value, "handed to the radio at once");
            Equal("Sending", m.StateText, "while the radio has it");
            DmrPacket p = JobPacket(b.Last);
            DmrTextRead r = DmrText.Read(p);
            Check(p.Header.Format == DmrFormat.Unconfirmed && p.Rate == DmrKind.HalfRate && p.LeadIn == DmrData.LeadIn && r.Form == DmrTextForm.Motorola && r.MotorolaReceiptWanted &&
                  r.Text == "Are you on the repeater tonight?" && r.From == 3104555 && r.To == 3104123, "try 1: Motorola, half rate, Motorola's receipt asked, 16 lead-in blocks");
            b.Ok(b.Last);
            Check(m.State == MessageState.Sent && m.GoingOut && m.Tries == 1, "on the air, an answer waited for");
            b.Wait(3000);
            b.HearMotorolaReceipt(3104123, r.MotorolaSequence);
            Equal(MessageState.Delivered, m.State, "Motorola's receipt: delivered");
            Equal("Delivered, on BM Phoenix", m.StateText, "the words, with the channel");
            Check(!m.GoingOut, "nothing more to stop");

            // No answer: three ways, then given up.
            ChatMessage n = b.M.Send("3104999", "Anyone there?", out problem);
            var ways = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                DmrJob j = b.Last;
                DmrPacket jp = JobPacket(j);
                ways.Add(DmrText.FormName(DmrText.Read(jp).Form) + "/" + DmrKind.Rate(jp.Rate) + "/" + (jp.Header.Format == DmrFormat.Confirmed ? "link" : "plain"));
                b.Ok(j);
                b.Wait(DmrMessages.MotorolaWaitMs + 200);
            }
            Equal("Motorola/half rate/plain, Motorola/three-quarter rate/link, Motorola/half rate/link", string.Join(", ", ways), "three tries, three ways");
            Check(n.State == MessageState.Failed && n.Tries == 3, "then not delivered");
            Equal("Not delivered: no answer after 3 tries", n.StateText, "the words");
            int before = b.Jobs.Count;
            Check(b.M.SendAgain(n) && b.Jobs.Count == before + 1 && n.State == MessageState.Waiting, "Send again starts over");
            Check(b.M.Stop(n) && n.State == MessageState.Failed, "and Stop stops it");

            // The radio cannot send: it waits, not counted as a try.
            ChatMessage w = b.M.Send("3104123", "Later", out problem);
            b.M.OnSendFinished(b.Last, "FM");
            Check(w.State == MessageState.Waiting && w.Tries == 0, "refused (FM): still waiting, no try counted");
            Equal("Waiting: the radio is on an FM channel", w.StateText, "and says why");
            before = b.Jobs.Count;
            b.Wait(DmrMessages.RefusalWaitMs + 200);
            Check(b.Jobs.Count == before + 1, "asked again after a while");
            b.M.OnSendFinished(b.Last, "chan. busy");
            Equal("Waiting: the channel is busy", w.StateText, "the channel stayed busy");
            b.M.RadioReady = false;
            b.M.NotReadyWhy = "the radio is on an FM channel";
            before = b.Jobs.Count;
            b.Wait(DmrMessages.RefusalWaitMs + 200);
            Check(b.Jobs.Count == before, "while the window knows the radio is on FM, it is not asked at all");
            b.M.RadioReady = true;
            b.Wait(DmrMessages.NotConnectedWaitMs + 200);
            Check(b.Jobs.Count == before + 1, "back on DMR: it goes");
            // The way the station answered to comes first now: it was Motorola's, half rate.
            p = JobPacket(b.Last);
            Check(p.Header.Format == DmrFormat.Unconfirmed && p.Rate == DmrKind.HalfRate, "to 3104123 the way that was answered");
            // The chip did not take a burst: sent again at once, not a new try.
            before = b.Jobs.Count;
            b.Last.Spi = 1;
            b.Ok(b.Last);
            b.Wait(200);
            Check(b.Jobs.Count == before + 1 && w.Tries == 0 && w.State == MessageState.Waiting, "spi=1: sent again at once, no try counted");
            b.Ok(b.Last);
            b.HearLinkReceipt(3104123, 0);
            Check(w.State == MessageState.Sent, "a receipt of the layer below does not answer a try that did not ask for it");
            b.HearMotorolaReceipt(3104123, 1);
            Equal(MessageState.Delivered, w.State, "Motorola's does");

            // The link's receipt answers a try that asked it.
            ChatMessage x = b.M.Send("3104777", "Second way", out problem);
            b.Ok(b.Last);
            b.Wait(DmrMessages.MotorolaWaitMs + 200);
            p = JobPacket(b.Last);
            Check(p.Header.Format == DmrFormat.Confirmed && p.Rate == DmrKind.ThreeQuarter, "try 2: with receipt, three-quarter rate");
            b.Ok(b.Last);
            b.HearLinkReceipt(3104777, p.Header.Sequence);
            Equal(MessageState.Delivered, x.State, "the link's receipt: delivered");
            ChatMessage x2 = b.M.Send("3104777", "Again", out problem);
            p = JobPacket(b.Last);
            Check(p.Header.Format == DmrFormat.Confirmed && p.Rate == DmrKind.ThreeQuarter, "the next text to it goes that way first");

            // A talk group: once, no receipt.
            ChatMessage t = b.M.Send("TG 3104", "Net at 7", out problem);
            p = JobPacket(b.Last);
            Check(t.Peer == "TG 3104" && p.Header.Group && p.Header.Format == DmrFormat.Unconfirmed && DmrText.Read(p).Group, "to TG 3104: to the group, no receipt");
            b.Ok(b.Last);
            Check(t.State == MessageState.Sent && !t.GoingOut, "sent, nothing waited for");
            Equal("Sent, on BM Phoenix", t.StateText, "the words");

            // Receipts turned off.
            b.M.AskReceipt = false;
            ChatMessage q = b.M.Send("3104888", "No receipt", out problem);
            p = JobPacket(b.Last);
            Check(p.Header.Format == DmrFormat.Unconfirmed && !DmrText.Read(p).MotorolaReceiptWanted, "receipts off: none asked");
            b.Ok(b.Last);
            Equal(MessageState.Sent, q.State, "sent");
            b.M.AskReceipt = true;

            // To: callsigns.
            b.M.IdsForCall = c => c.ToUpperInvariant() == "W7ABC" ? new List<int> { 3104123 } : c.ToUpperInvariant() == "N7TWO" ? new List<int> { 3104001, 3104002 } : new List<int>();
            List<int> ids;
            Equal("3104123", b.M.ResolveTo("w7abc", out problem, out ids), "a callsign with one ID");
            Check(b.M.ResolveTo("N7TWO", out problem, out ids) == null && ids != null && ids.Count == 2 && problem.Contains("2 DMR IDs"), "one with two: a list to pick from");
            Check(b.M.ResolveTo("K1NONE", out problem, out ids) == null && problem.Contains("not in the DMR names list"), "one not in the list: " + problem);
            Equal("TG 3104", b.M.ResolveTo("tg 3104", out problem, out ids), "TG and a number");
            Check(b.M.Send("3104123", "   ", out problem) == null && problem == "There is nothing to send.", "nothing to send");
            b.M.MyId = 0;
            ChatMessage noId = b.M.Send("3104123", "x", out problem);
            before = b.Jobs.Count;
            b.Wait(500);
            Check(noId.State == MessageState.Waiting && b.Jobs.Count == before && noId.Note == "the radio has not said its DMR ID", "without the radio's own ID nothing goes");
            b.M.Stop(noId);
            b.M.MyId = 3104555;

            // Texts arriving.
            b.Jobs.Clear();
            b.Hear(DmrTextForm.Motorola, 3021234, 3104555, false, "Hello from Hans", DmrKind.HalfRate, false, true);
            Check(b.Arrived.Count == 1 && b.Arrived[0].Text == "Hello from Hans" && b.Arrived[0].Peer == "3021234" && b.Arrived[0].State == MessageState.Received, "a text for this radio arrives in its conversation");
            Check(b.Jobs.Count == 1 && b.Jobs[0].Value, "Motorola's receipt asked: sent, ahead of anything waiting");
            DmrTextRead mr = DmrText.Read(JobPacket(b.Jobs[0].Key));
            Check(mr.MotorolaReceipt && mr.From == 3104555 && mr.To == 3021234 && mr.MotorolaSequence == (40 & 0x1F), "to the sender, for its number");
            b.Hear(DmrTextForm.Motorola, 3021234, 3104555, false, "Hello from Hans", DmrKind.HalfRate, false, true);
            Check(b.Arrived.Count == 1 && b.Jobs.Count == 2, "the same text again: shown once, its receipt sent again");
            b.Hear(DmrTextForm.Standard, 3021234, 3104555, false, "A second text", DmrKind.HalfRate, false, false, 41);
            Check(b.Arrived.Count == 2 && b.Jobs.Count == 2, "DMR Standard: no receipt of its own");
            ChatMessage reply = b.M.Send("3021234", "Hi Hans", out problem);
            p = JobPacket(b.Last);
            Check(DmrText.Read(p).Form == DmrTextForm.Standard && p.Header.Format == DmrFormat.Unconfirmed, "a reply goes the way the station last sent: DMR Standard");
            b.Hear(DmrTextForm.Motorola, 3021234, 3104999, false, "Not for us", DmrKind.HalfRate, false, true);
            Check(b.Arrived.Count == 2, "a text between two other stations is not kept");
            b.Hear(DmrTextForm.ShortData, 3021234, 3104, true, "To the group", DmrKind.ThreeQuarter, false, false);
            Check(b.Arrived.Count == 3 && b.Arrived[2].Peer == "TG 3104" && b.Arrived[2].Sender == 3021234 && b.Arrived[2].Text == "To the group", "a talk group's text: its conversation, its sender kept");

            // Texts between other stations, when Settings asks for them.
            Check(b.M.With(DmrMessages.OtherPeer).Count == 0, "nothing under Other stations while they are not asked for");
            b.M.ShowOthers = true;
            int jobsBefore = b.Jobs.Count;
            b.Hear(DmrTextForm.Motorola, 3021234, 3104999, false, "Not for us", DmrKind.HalfRate, false, true, 42);
            List<ChatMessage> others = b.M.With(DmrMessages.OtherPeer);
            Check(others.Count == 1 && others[0].Text == "Not for us" && others[0].Sender == 3021234 && others[0].To == 3104999 && others[0].State == MessageState.Received && others[0].Via == "BM Phoenix",
                  "asked for: under Other stations, with who sent it, who to and the channel");
            Check(b.Arrived.Count == 3, "quietly: not announced as a message for this station");
            Check(b.Jobs.Count == jobsBefore, "and never answered: Motorola's receipt it asked for is not sent");
            Check(b.M.KnownWay(3021234).Form == DmrTextForm.Standard, "what a station sent to somebody else does not change how it is written to");
            b.Hear(DmrTextForm.Motorola, 3021234, 3104999, false, "Not for us", DmrKind.HalfRate, false, true, 42);
            Check(b.M.With(DmrMessages.OtherPeer).Count == 1, "the same text again: shown once");
            b.Hear(DmrTextForm.Motorola, 3021234, 3104888, false, "Not for us", DmrKind.HalfRate, false, true, 42);
            Check(b.M.With(DmrMessages.OtherPeer).Count == 2, "the same words to another station: a text of its own");
            b.Hear(DmrTextForm.Motorola, 3104555, 3104999, false, "Our own, come back", DmrKind.HalfRate, false, false, 43);
            Check(b.M.With(DmrMessages.OtherPeer).Count == 2, "this radio's own text coming back is not one of them");
            b.M.ShowOthers = false;
            b.Hear(DmrTextForm.Motorola, 3021234, 3104999, false, "After the tick is taken out", DmrKind.HalfRate, false, false, 44);
            Check(b.M.With(DmrMessages.OtherPeer).Count == 2, "the tick taken out: no more are kept, and those kept stay");
            Equal("Heard, on BM Phoenix", b.M.With(DmrMessages.OtherPeer)[0].StateText, "what its state says");

            // A busy channel does not push out the person's own conversations.
            var busy = new DmrBench();
            busy.M.ShowOthers = true;
            busy.Hear(DmrTextForm.Standard, 3021234, 3104555, false, "Mine, and the oldest", DmrKind.HalfRate, false, false);
            for (int i = 0; i < DmrMessages.MaxOthersKept + 5; i++)
            {
                busy.Hear(DmrTextForm.Standard, 3021234, 3104999, false, "Chatter " + i.ToString(CultureInfo.InvariantCulture), DmrKind.HalfRate, false, false, 50 + i);
            }
            List<ChatMessage> kept = busy.M.With(DmrMessages.OtherPeer);
            Check(kept.Count == DmrMessages.MaxOthersKept && kept[0].Text == "Chatter 5" && busy.M.With("3021234").Count == 1,
                  "more than " + DmrMessages.MaxOthersKept.ToString(CultureInfo.InvariantCulture) + " texts between other stations: their oldest go, and no text of the person's own");

            // One that cannot be read.
            var bad = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = 3021235 };
            List<DmrOutBurst> badBursts = DmrData.Bursts(bad, DmrText.Write(DmrTextForm.Motorola, 3021235, 3104555, false, "lost in the middle of it all", 1, false), DmrKind.HalfRate, 0);
            b.M.OnPacket(AssembleBursts(badBursts, 0, 2), false);
            Check(b.M.With("3021235").Count == 1 && b.M.With("3021235")[0].Text == DmrMessages.Unreadable, "a text with a block lost: \"" + DmrMessages.Unreadable + "\"");
            Check(b.M.Peers()[0] == "3021235", "the conversation most recent first");
        }

        private static void DmrFileChecks(string dir)
        {
            var b = new DmrBench();
            string problem;
            ChatMessage m = b.M.Send("3104123", "Kept\nover two lines", out problem);
            b.Ok(b.Last);
            b.HearMotorolaReceipt(3104123, 1);
            b.M.Send("TG 3104", "Waiting at close", out problem);
            b.Hear(DmrTextForm.Standard, 3021234, 3104555, false, "From Hans", DmrKind.HalfRate, false, false);
            b.M.ShowOthers = true;
            b.Hear(DmrTextForm.Motorola, 3021777, 3104999, false, "Between two others", DmrKind.HalfRate, false, false, 45);
            var file = new DmrMessageFile(dir);
            file.Save(b.M.All);
            var back = new DmrMessages(new ManualClock(), (j, f) => true) { MyId = 3104555 };
            back.Load(file.Load());
            Equal(4, back.All.Count, "four messages read back");
            ChatMessage o = back.All.FirstOrDefault(x => x.Peer == DmrMessages.OtherPeer);
            Check(o != null && o.Text == "Between two others" && o.Sender == 3021777 && o.To == 3104999 && o.State == MessageState.Received, "one between other stations: who sent it and who to");
            Check(back.KnownWay(3021777) == null, "and nothing remembered of how to write to its sender");
            string csv = Csv.Messages(back.All, true);
            Check(csv.Contains("From DMR ID") && csv.Contains("Heard") && csv.Contains("3021777") && csv.Contains("3104999"), "the CSV of DMR texts names both");
            Check(!Csv.Messages(back.All).Contains("From DMR ID"), "the CSV of APRS messages is as it was");
            // A line written before the file had "to": eleven columns.
            File.WriteAllText(file.FilePath, "2026-12-13 20:00:00Z\tin\t3021234\t\tReceived\t0\t\t3021234\tS2\tBM Phoenix\tAn older line\r\n", Encoding.UTF8);
            List<ChatMessage> older = file.Load();
            Check(older.Count == 1 && older[0].Text == "An older line" && older[0].To == 0 && older[0].Via == "BM Phoenix", "a line from before the file had the column is read");
            file.Save(b.M.All);
            ChatMessage k = back.All.FirstOrDefault(x => x.Peer == "3104123");
            Check(k != null && k.Text == "Kept\nover two lines" && k.State == MessageState.Delivered && k.Way == m.Way && k.Via == "BM Phoenix", "a delivered one, its line break, the way and the channel");
            ChatMessage gone = back.All.FirstOrDefault(x => x.Peer == "TG 3104");
            Check(gone != null && gone.State == MessageState.Failed && gone.Note == "the program was closed before it was sent", "one waiting at close: not delivered, and why");
            DmrWay hans = back.KnownWay(3021234);
            Check(hans != null && hans.Form == DmrTextForm.Standard, "what each station sent is remembered from the file");
            Check(back.KnownWay(3104123) != null && back.KnownWay(3104123).Motorola, "and what it answered to");
        }

        // ------------------------------------------------------------------
        // With the firmware (section 11)

        private static byte[] SimBurst(int kind, byte flags, byte[] bytes)
        {
            var b = new byte[2 + DmrKind.Length(kind)];
            b[0] = (byte)kind;
            b[1] = flags;
            Array.Copy(bytes, 0, b, 2, Math.Min(bytes.Length, b.Length - 2));
            return b;
        }

        // A transmission the radio made, as radiosim reports it, put together
        // as the other radio would (the chip's checksums made here where the
        // radio was given 10 bytes).
        private static DmrPacket FromAir(byte[] m, out int bursts, out int leadIn)
        {
            var list = new List<DmrOutBurst>();
            leadIn = 0;
            for (int at = 0; at + 2 <= m.Length;)
            {
                int reg = m[at];
                int len = m[at + 1];
                int kind = (reg == 0x30) ? DmrKind.Control : (reg == 0x60) ? DmrKind.Header : (reg == 0x70) ? DmrKind.HalfRate : (reg == 0x80) ? DmrKind.ThreeQuarter : DmrKind.Terminator;
                var bytes = new byte[DmrKind.Length(kind)];
                Array.Copy(m, at + 2, bytes, 0, Math.Min(len, bytes.Length));
                if (len == 10)
                {
                    DmrData.SetHeaderChecksum(bytes, (kind == DmrKind.Control) ? DmrData.MaskControl : DmrData.MaskDataHeader);
                }
                if (kind == DmrKind.Control)
                {
                    leadIn++;
                }
                list.Add(new DmrOutBurst { Kind = kind, Bytes = bytes });
                at += 2 + len;
            }
            bursts = list.Count;
            return AssembleBursts(list, 0);
        }

        private static void DmrTextConversation(SimRig r)
        {
            var dmr = new DmrMessages(new SimClock(r.Sim), (j, first) => r.Link.DmrSend(j, first), j => r.Link.DmrWithdraw(j)) { Channel = "APRS" };
            var arrived = new List<ChatMessage>();
            var packets = new List<KeyValuePair<DmrPacket, bool>>();
            var finished = new List<KeyValuePair<DmrJob, string>>();
            dmr.Arrived += arrived.Add;
            Action<DmrPacket, bool> onPacket = (p, sent) => { packets.Add(new KeyValuePair<DmrPacket, bool>(p, sent)); dmr.OnPacket(p, sent); };
            Action<DmrJob, string> onFinished = (j, res) => { finished.Add(new KeyValuePair<DmrJob, string>(j, res)); dmr.OnSendFinished(j, res); };
            r.Link.DmrPacketReceived += onPacket;
            r.Link.DmrSendFinished += onFinished;
            Action before = r.EachStep;
            r.EachStep = () =>
            {
                before?.Invoke();
                RadioStatus s = r.Link.Radio;
                dmr.MyId = (s != null) ? s.MyDmrId : 0;
                dmr.RadioReady = r.Link.State == LinkPhase.Connected && s != null && s.KnowsDmrText && s.Mode == "DMR";
                dmr.NotReadyWhy = (s != null && s.Mode != "DMR") ? "the radio is on an FM channel" : "the radio is not connected";
                dmr.Tick();
            };
            try
            {
                Func<RadioStatus> radio = () => r.Link.Radio;
                r.Sim.Set("talker=");
                r.Sim.Set("busy=0");
                r.Sim.Set("myid=3104555");
                r.Sim.Set("mode=DMR");
                Check(r.RunUntil(() => radio() != null && radio().Mode == "DMR" && radio().MyDmrId == 3104555, 3000), "on DMR, the radio's own ID");
                Check(radio().KnowsDmrText, "v=15: it passes DMR data");
                r.Sim.DmrOnAir.Clear();

                // A text from another radio: Motorola's form, half rate, asking Motorola's receipt.
                byte[] payload = DmrText.Write(DmrTextForm.Motorola, 3104123, 3104555, false, "Are you on the repeater tonight?", 9, true);
                var h = new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = 3104123 };
                List<DmrOutBurst> bursts = DmrData.Bursts(h, payload, DmrKind.HalfRate, 4);
                r.Sim.Bursts(bursts.Select(b => SimBurst(b.Kind, 0x01, b.Bytes)));
                Check(r.RunUntil(() => arrived.Count == 1, 2000), "a text heard on the air arrives on the PC");
                Check(arrived.Count == 1 && arrived[0].Text == "Are you on the repeater tonight?" && arrived[0].Peer == "3104123", "in its conversation: \"" + (arrived.Count > 0 ? arrived[0].Text : "") + "\"");
                Check(packets.Count == 1 && packets[0].Key.LeadIn == 4 && packets[0].Key.Complete && packets[0].Key.CrcOk && packets[0].Key.Slot2, "put together whole: its lead-in, its CRC-32, its slot");
                Check(r.RunUntil(() => r.Sim.DmrOnAir.Count == 1, 3000), "Motorola's receipt goes out");
                int n;
                int lead;
                if (r.Sim.DmrOnAir.Count == 1)
                {
                    DmrPacket sent = FromAir(r.Sim.DmrOnAir[0], out n, out lead);
                    DmrTextRead rr = (sent != null) ? DmrText.Read(sent) : null;
                    Check(rr != null && rr.MotorolaReceipt && rr.To == 3104123 && rr.From == 3104555 && rr.MotorolaSequence == 9 && lead == DmrData.LeadIn,
                          "on the air: Motorola's receipt to 3104123 for number 9, after 16 lead-in blocks");
                }
                Check(r.RunUntil(() => finished.Count == 1, 2000) && finished[0].Value == "ok" && finished[0].Key.Sent > 0, "DMRTX ok for it, with the count of bursts");

                // A text with receipt: the link's receipt goes at once, by itself.
                r.Sim.DmrOnAir.Clear();
                payload = DmrText.Write(DmrTextForm.Motorola, 3104123, 3104555, false, "Second, with receipt", 10, false);
                h = new DmrDataHeader { Format = DmrFormat.Confirmed, ReceiptWanted = true, Sap = 4, To = 3104555, From = 3104123, Sequence = 3, Resync = true, Fragment = 8 };
                bursts = DmrData.Bursts(h, payload, DmrKind.ThreeQuarter, 2);
                long heardAt = r.Sim.Clock;
                r.Sim.Bursts(bursts.Select(b => SimBurst(b.Kind, 0x05, b.Bytes)));
                long lastBurstAt = r.Sim.Clock;
                Check(r.RunUntil(() => r.Sim.DmrOnAir.Count == 1, 3000), "the receipt of the layer below goes out");
                long receiptAt = r.Sim.Clock;
                if (r.Sim.DmrOnAir.Count == 1)
                {
                    byte[] air = r.Sim.DmrOnAir[0];
                    Check(air.Length == 12 && air[0] == 0x60 && air[1] == 10, "one header, 10 bytes for the chip");
                    DmrDataHeader rh = DmrDataHeader.Parse(air.Skip(2).ToArray());
                    Check(rh.Format == DmrFormat.Response && rh.To == 3104123 && rh.From == 3104555 && rh.IsReceiptFor(3), "\"got number 3\", to 3104123");
                }
                Check(receiptAt - lastBurstAt <= 1000, "within a second of the last block: " + (receiptAt - lastBurstAt) + " ms");
                Check(r.RunUntil(() => arrived.Count == 2, 1000) && packets.Count == 2 && packets[1].Value, "the text arrives, its receipt sent");

                // A text sent from here, and the pretend station's receipt.
                r.Sim.DmrOnAir.Clear();
                string problem;
                ChatMessage m = dmr.Send("3021234", "Hello Hans", out problem);
                Check(m != null && r.RunUntil(() => r.Sim.DmrOnAir.Count == 1, 3000), "a text written here goes on the air");
                int seq = 0;
                if (r.Sim.DmrOnAir.Count == 1)
                {
                    DmrPacket sent = FromAir(r.Sim.DmrOnAir[0], out n, out lead);
                    DmrTextRead tr = (sent != null) ? DmrText.Read(sent) : null;
                    Check(tr != null && tr.Text == "Hello Hans" && tr.From == 3104555 && tr.To == 3021234 && tr.Form == DmrTextForm.Motorola && tr.MotorolaReceiptWanted && lead == DmrData.LeadIn && sent.CrcOk,
                          "the other radio reads it: Motorola's form, 16 lead-in blocks, the checksums right");
                    seq = (tr != null) ? tr.MotorolaSequence : 0;
                }
                Check(r.RunUntil(() => m.State == MessageState.Sent, 2000), "DMRTX ok: waiting for the answer");
                byte[] ack = DmrText.WriteMotorolaReceipt(3021234, 3104555, seq, 2);
                bursts = DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = 3021234 }, ack, DmrKind.HalfRate, 2);
                r.Run(2000);
                r.Sim.Bursts(bursts.Select(b => SimBurst(b.Kind, 0x01, b.Bytes)));
                Check(r.RunUntil(() => m.State == MessageState.Delivered, 2000), "the station's receipt: delivered");

                // A text nobody answers: three ways on the air, then given up.
                r.Sim.DmrOnAir.Clear();
                ChatMessage lost = dmr.Send("3104999", "Anyone?", out problem);
                Check(r.RunUntil(() => lost.State == MessageState.Failed, 3 * DmrMessages.MotorolaWaitMs + 15000), "no answer: given up");
                Equal(3, r.Sim.DmrOnAir.Count, "after three transmissions");
                var forms = new List<string>();
                foreach (byte[] air in r.Sim.DmrOnAir)
                {
                    DmrPacket sp = FromAir(air, out n, out lead);
                    forms.Add((sp != null ? DmrKind.Rate(sp.Rate) + "/" + (sp.Header.Format == DmrFormat.Confirmed ? "link" : "plain") : "?"));
                }
                Equal("half rate/plain, three-quarter rate/link, half rate/link", string.Join(", ", forms), "each a different way");

                // On FM: waiting, and nothing heard.
                r.Sim.Set("mode=FM");
                Check(r.RunUntil(() => radio().Mode == "FM", 2000), "on FM");
                ChatMessage later = dmr.Send("3021234", "When back on DMR", out problem);
                r.Run(1500);
                Equal("Waiting: the radio is on an FM channel", later.StateText, "a text written on FM waits, and says why");
                int heard = packets.Count;
                r.Sim.Bursts(DmrData.Bursts(new DmrDataHeader { Format = DmrFormat.Unconfirmed, Sap = 4, To = 3104555, From = 3104123 }, payload, DmrKind.HalfRate, 1).Select(b => SimBurst(b.Kind, 0, b.Bytes)));
                r.Run(1000);
                Equal(heard, packets.Count, "on FM no DMR data comes");
                r.Sim.DmrOnAir.Clear();
                r.Sim.Set("mode=DMR");
                Check(r.RunUntil(() => r.Sim.DmrOnAir.Count == 1, 5000), "back on DMR: it goes by itself");
                dmr.Stop(later);
                r.Run(2000);
                r.Sim.Set("mode=FM");
                r.Run(500);
            }
            finally
            {
                r.Link.DmrPacketReceived -= onPacket;
                r.Link.DmrSendFinished -= onFinished;
                r.EachStep = before;
            }
        }
    }
}
