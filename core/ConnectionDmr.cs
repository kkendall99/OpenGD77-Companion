// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The link's DMR data (link version 15; docs/development.md, 4.10): the
// bursts the radio hears come in as command 0A and are put together into
// messages here; a transmission goes to the radio as command 0B, in parts,
// and DMRTX says what became of it. One transmission at a time, as the radio
// keeps one.
//
// A receipt of the layer below (a text that asks for one, for this radio's
// own DMR ID, put together whole) is made and handed to the radio here, on
// the link's own thread, ahead of anything else waiting: the other radio
// waits for it a short time only.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    // A transmission of DMR data bursts, handed to Connection.DmrSend().
    public sealed class DmrJob
    {
        public List<DmrOutBurst> Bursts;
        public bool PcChecksums;     // the PC has made the checksums of headers and control blocks
        public string Label = "";    // for the Details page: "a text to 3104123, try 1"
        public int Sent { get; internal set; }  // bursts that went, from DMRTX ok
        public int Spi { get; internal set; }   // of them, how many the chip did not take
        internal int WireId;
        internal bool IsReceipt;
    }

    public sealed partial class Connection
    {
        public const int DmrAnswerTimeoutMs = 60000; // the radio waits up to 30 seconds for the channel, and may then still wake a repeater

        private readonly LinkedList<DmrJob> dmrQueue = new LinkedList<DmrJob>();
        private DmrJob dmrSending;
        private long dmrSendingSince;
        private int dmrNextId;
        private DmrAssembler dmrAssembler;

        // A message put together from the bursts the radio heard, and whether a
        // receipt was sent for it.
        public event Action<DmrPacket, bool> DmrPacketReceived;

        // What became of a job handed to DmrSend(): "ok", or why it was not sent.
        public event Action<DmrJob, string> DmrSendFinished;

        public long DmrBurstsHeard { get; private set; }

        // Jobs not yet answered for.
        public int DmrWaiting { get { return dmrQueue.Count + ((dmrSending != null) ? 1 : 0); } }

        // Queues a transmission for the radio. False when not connected, or the
        // radio's firmware does not send DMR data (RadioStatus.KnowsDmrText).
        public bool DmrSend(DmrJob job, bool first = false)
        {
            if (step != Step.Connected || Radio == null || !Radio.KnowsDmrText || job == null || job.Bursts == null || job.Bursts.Count == 0)
            {
                return false;
            }
            if (first)
            {
                dmrQueue.AddFirst(job);
            }
            else
            {
                dmrQueue.AddLast(job);
            }
            return true;
        }

        // Takes back a job still waiting its turn: DmrSendFinished then says
        // "withdrawn". One the radio has goes on.
        public bool DmrWithdraw(DmrJob job)
        {
            if (job == null || !dmrQueue.Remove(job))
            {
                return false;
            }
            DmrSendFinished?.Invoke(job, "withdrawn");
            return true;
        }

        private DmrAssembler Assembler()
        {
            if (dmrAssembler == null)
            {
                dmrAssembler = new DmrAssembler();
                dmrAssembler.Detail += Say;
                dmrAssembler.Finished += DmrPacketDone;
            }
            return dmrAssembler;
        }

        private void TakeDmr(long now, byte[] data)
        {
            foreach (DmrBurst b in DmrBurst.ParseFrame(data))
            {
                DmrBurstsHeard++;
                Assembler().Take(b, now);
            }
        }

        // A message put together. One for this radio's ID that asks for a
        // receipt, and came whole, is answered at once.
        private void DmrPacketDone(DmrPacket p)
        {
            DmrDataHeader h = p.Header;
            int me = (Radio != null) ? Radio.MyDmrId : 0;
            bool wantsReceipt = (h.Format == DmrFormat.Confirmed || ((h.Format == DmrFormat.ShortData || h.Format == DmrFormat.RawShortData) && h.ReceiptWanted));
            bool receipt = false;
            if (wantsReceipt && !h.Group && me != 0 && h.To == me && h.From != me && p.Complete && p.CrcOk)
            {
                var job = new DmrJob
                {
                    Bursts = DmrData.Receipt(h, me),
                    Label = "a receipt to " + h.From.ToString(CultureInfo.InvariantCulture) + " for number " + h.Sequence.ToString(CultureInfo.InvariantCulture),
                    IsReceipt = true,
                };
                receipt = DmrSend(job, true);
            }
            DmrPacketReceived?.Invoke(p, receipt);
        }

        private void TickDmr(long now)
        {
            if (dmrAssembler != null)
            {
                dmrAssembler.Tick(now);
            }

            if (dmrSending != null && now - dmrSendingSince >= DmrAnswerTimeoutMs)
            {
                DmrFinish("no answer from the radio", 0, 0);
            }

            if (dmrSending == null && dmrQueue.Count > 0 && Radio != null && Radio.KnowsDmrText && !Decoding)
            {
                DmrJob job = dmrQueue.First.Value;
                dmrQueue.RemoveFirst();
                byte[] body = DmrData.Body(job.Bursts, job.PcChecksums);
                if (body.Length > DmrData.MaxBody)
                {
                    DmrSendFinished?.Invoke(job, "too long");
                    return;
                }
                dmrNextId = (dmrNextId % 255) + 1;
                job.WireId = dmrNextId;
                dmrSending = job;
                dmrSendingSince = now;
                foreach (byte[] part in DmrData.Frames(job.WireId, body, job.PcChecksums))
                {
                    if (!Write(Kiss.Encode(Kiss.CommandDmrSend, part)))
                    {
                        return;
                    }
                }
                Say("DMR: " + job.Label + " handed to the radio, " + job.Bursts.Count.ToString(CultureInfo.InvariantCulture) + " bursts (number " + job.WireId.ToString(CultureInfo.InvariantCulture) + ").");
            }
        }

        // "DMRTX ok id=7 n=38 spi=0", "DMRTX no id=7 FM".
        private void DmrAnswer(string text)
        {
            string rest = text.Substring(6).Trim();
            string name;
            Dictionary<string, string> f = RadioStatus.Fields(rest, out name);
            long id = RadioStatus.Number(f, "id");
            if (dmrSending == null || id != dmrSending.WireId)
            {
                Say("Radio: " + text + " (for no transmission waiting here)");
                return;
            }
            if (rest.StartsWith("ok ", StringComparison.Ordinal))
            {
                DmrFinish("ok", (int)RadioStatus.Number(f, "n"), (int)RadioStatus.Number(f, "spi"));
                return;
            }
            // The reason is the rest after id=n.
            int at = text.IndexOf("id=", StringComparison.Ordinal);
            int space = (at >= 0) ? text.IndexOf(' ', at) : -1;
            string why = (space >= 0) ? text.Substring(space + 1).Trim() : "refused";
            DmrFinish(why, 0, 0);
        }

        private void DmrFinish(string result, int sent, int spi)
        {
            DmrJob job = dmrSending;
            dmrSending = null;
            if (job == null)
            {
                return;
            }
            job.Sent = sent;
            job.Spi = spi;
            Say("DMR: " + job.Label + ": " + ((result == "ok") ? "sent, " + sent.ToString(CultureInfo.InvariantCulture) + " bursts" + ((spi > 0) ? ", " + spi.ToString(CultureInfo.InvariantCulture) + " the chip did not take" : "") : "not sent (" + result + ")") + ".");
            DmrSendFinished?.Invoke(job, result);
        }

        private void DmrLose()
        {
            var dropped = new List<DmrJob>();
            if (dmrSending != null)
            {
                dropped.Add(dmrSending);
            }
            dropped.AddRange(dmrQueue);
            dmrSending = null;
            dmrQueue.Clear();
            dmrAssembler = null;
            foreach (DmrJob j in dropped)
            {
                DmrSendFinished?.Invoke(j, "link lost");
            }
        }
    }
}
