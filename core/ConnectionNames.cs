// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The names list written into the radio (core/RadioNames.cs), in the CPS's own
// requests (usb_com.c), which every OpenGD77 firmware for the MD-9600 takes:
//
//   C 0            the radio stops what it does and shows the CPS's screen;
//                  its session with this program ends with it
//   C 6 2          it saves its settings and its VFO
//   C 1, 2, 3      its screen: emptied, a line of text, shown
//   X 1 sector     that sector of the flash to be written, read into its memory
//   X 2 address, length, data    changed there: 1024 bytes at a time
//   X 3            erased, and written
//   C 6 0          settings saved, and a restart half a second later
//
// It answers each: a C with '-', an X with its first two bytes, or '-' when it
// will not or could not. One request goes at a time, each when the one before
// is answered: a request on top of another is thrown away.
//
// The heading goes last. The sector with it is first written empty, so that
// the radio has no list, rather than half of one, if this stops part-way.
//
// The restart is how the radio takes the new list in. The firmware has a way
// without one (C 5), but it looks for the list where the GD-77 has it, and so
// never notices one written to an MD-9600.
//
// This is the one part of the link that waits: 2,100 sectors at six requests
// each would take twice as long at a request to a pass of 20 ms. Each Tick()
// works for NamesSliceMs and returns.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed partial class Connection
    {
        public const string WritingNamesText = "Writing the names list to the radio.";

        // What NamesFinished says of a list that is in the radio, and of one
        // stopped by StopNames().
        public const string NamesOk = "ok";
        public const string NamesStopped = "stopped";

        private const int NamesSliceMs = 150;
        private const int NamesAnswerMs = 3000;  // an erase can take half a second, and a restart's saving longer
        private const int NamesWaitMs = 50;
        private const int NamesPart = 1024;      // the radio takes up to 2040
        private const int NamesTries = 4;        // of one sector
        private const int NamesRestartMs = 3000; // before the radio is looked for again

        private RadioNames names;
        private int namesAt;          // the sectors written; the first is written twice, empty and at the end
        private int namesShown;       // the percent on the radio's screen; -1: the screen not begun
        private long namesSince;
        private bool namesStop;
        private string namesEnding;   // what NamesFinished will say, once the restart has been asked for

        // The list is in the radio (NamesOk), or why it is not. The radio is
        // restarting, unless the link was lost.
        public event Action<string> NamesFinished;

        public bool WritingNames { get { return step == Step.Names; } }

        public int NamesPercent
        {
            get { return (names == null) ? 0 : (int)(100L * namesAt / (names.Sectors + 1)); }
        }

        // From how long it has taken so far; -1 until there is enough to go by.
        public int NamesSecondsLeft
        {
            get
            {
                long spent = clock.NowMs - namesSince;
                return (names == null || namesAt < 10 || spent < 2000) ? -1 : (int)(spent * (names.Sectors + 1 - namesAt) / namesAt / 1000);
            }
        }

        // Begins writing a list into the radio. Null when it has begun:
        // NamesFinished tells the end. Otherwise why it cannot.
        public string PushNames(RadioNames list)
        {
            if (step != Step.Connected || Radio == null)
            {
                return "the radio is not connected";
            }
            if (sending != null || PttOn || (Meter != null && Meter.Transmitting))
            {
                return "the radio is transmitting";
            }
            if (Meter != null && Meter.Crossband != CrossbandState.Off)
            {
                return "the crossband is running";
            }
            Say("Writing " + list.Count.ToString("#,0", CultureInfo.InvariantCulture) + " names into the radio: " + list.Sectors + " sectors of its flash.");
            step = Step.Names;
            LetGo();
            names = list;
            namesAt = 0;
            namesShown = -1;
            namesStop = false;
            namesEnding = null;
            namesSince = clock.NowMs;
            SetStatus(WritingNamesText);
            return null;
        }

        // Stops it. The radio is then without a list.
        public void StopNames()
        {
            namesStop = true;
        }

        private void TickNames()
        {
            long until = clock.NowMs + NamesSliceMs;
            do
            {
                NamesStep();
            }
            while (step == Step.Names && clock.NowMs < until);
        }

        private void NamesStep()
        {
            if (namesShown < 0)
            {
                if (NamesAsk('C', 0) && NamesAsk('C', 6, 2))
                {
                    NamesScreen();
                }
                else
                {
                    NamesEnd("the radio did not answer");
                }
                return;
            }
            if (namesStop)
            {
                NamesEnd(NamesStopped);
                return;
            }
            if (namesAt > names.Sectors)
            {
                NamesEnd(NamesOk);
                return;
            }
            bool written = false;
            for (int i = 0; i < NamesTries && !written && step == Step.Names; i++)
            {
                written = NamesSector((namesAt == names.Sectors) ? 0 : namesAt, namesAt == 0);
            }
            if (!written)
            {
                NamesEnd("the radio did not take it");
                return;
            }
            namesAt++;
            if (NamesPercent != namesShown)
            {
                NamesScreen();
            }
        }

        // One sector. A refusal leaves the radio ready to begin it again.
        private bool NamesSector(int sector, bool empty)
        {
            int address = names.AddressOf(sector), number = address / RadioNames.SectorLong;
            if (!NamesAsk('X', 1, (byte)(number >> 16), (byte)(number >> 8), (byte)number))
            {
                return false;
            }
            for (int from = 0; from < RadioNames.SectorLong; from += NamesPart)
            {
                int at = address + from;
                var part = new byte[8 + NamesPart];
                part[0] = (byte)'X';
                part[1] = 2;
                part[2] = (byte)(at >> 24);
                part[3] = (byte)(at >> 16);
                part[4] = (byte)(at >> 8);
                part[5] = (byte)at;
                part[6] = (byte)(NamesPart >> 8);
                part[7] = (byte)(NamesPart & 0xFF);
                if (!empty)
                {
                    names.Copy(sector, from, part, 8, NamesPart);
                }
                if (!NamesAsk(part))
                {
                    return false;
                }
            }
            return NamesAsk('X', 3);
        }

        // On the radio's own screen, 128 by 64: what it is busy with.
        private void NamesScreen()
        {
            namesShown = NamesPercent;
            NamesAsk('C', 1);
            NamesLine(4, 3, "DMR names");
            NamesLine(24, 3, namesShown.ToString(CultureInfo.InvariantCulture) + "%");
            NamesLine(50, 0, "Keep the radio on");
            NamesAsk('C', 3);
        }

        private void NamesLine(int y, int font, string text)
        {
            var line = new List<byte> { (byte)'C', 2, 0, (byte)y, (byte)font, 1, 0 };   // x, y, the font, centred, not inverted
            line.AddRange(Encoding.ASCII.GetBytes(text));
            NamesAsk(line.ToArray());
        }

        private bool NamesAsk(char kind, params byte[] rest)
        {
            var request = new byte[1 + rest.Length];
            request[0] = (byte)kind;
            rest.CopyTo(request, 1);
            return NamesAsk(request);
        }

        // One request, and its answer waited for. False when the radio would
        // not, when no answer came, and when the link is lost: step then says so.
        private bool NamesAsk(byte[] request)
        {
            if (step != Step.Names)
            {
                return false;
            }
            loose.Clear();
            if (!Write(request))
            {
                return false;
            }
            var frames = new List<KissFrame>(); // what the radio was still sending when it was told to stop
            long until = clock.NowMs + NamesAnswerMs;
            do
            {
                try
                {
                    int n = port.Read(readBuffer, NamesWaitMs);
                    reader.Push(readBuffer, n, frames, loose);
                }
                catch (Exception e)
                {
                    PortFailed(e);
                    return false;
                }
                if (loose.Count > 0 && loose[0] == (byte)'-')
                {
                    return request[0] == (byte)'C';
                }
                if (loose.Count > 1)
                {
                    return loose[0] == request[0] && loose[1] == request[1];
                }
            }
            while (clock.NowMs < until);
            return false;
        }

        // It is over, one way or the other: the radio is restarted, which also
        // takes it off the CPS's screen, and looked for again.
        private void NamesEnd(string result)
        {
            if (step != Step.Names)
            {
                return; // the link was lost, and that has been told
            }
            namesEnding = result;
            NamesAsk('C', 6, 0);
            if (step != Step.Names)
            {
                return; // it restarted before it answered, which Lose() has told
            }
            NamesOver(result);
            ClosePort();
            step = Step.Idle;
            PortName = "";
            lastPortList = null;
            nextRoundAt = clock.NowMs + NamesRestartMs;
            SetStatus(LookingText);
        }

        private void NamesOver(string result)
        {
            if (names == null)
            {
                return;
            }
            string whole = names.Count.ToString("#,0", CultureInfo.InvariantCulture) + " names";
            long seconds = (clock.NowMs - namesSince) / 1000;
            Say((result == NamesOk) ? whole + " written into the radio in " + seconds + " s. It is restarting."
                                    : "The names list was not written (" + result + "), after " + NamesPercent + "%. The radio has no names list until it is.");
            names = null;
            NamesFinished?.Invoke(result);
        }
    }
}
