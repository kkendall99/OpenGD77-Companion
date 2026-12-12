// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The band scan behind the Waterfall page (link version 12, firmware's
// functions/bandScan.c). The radio has one narrow receiver for each band and
// no way to see a whole band at once, so it reads a range one frequency
// after another: tune, wait, read the signal strength, and on to the next,
// round and round. Its readings come in KISS command 9, a byte for each.
//
// Nothing between two steps is missed: the steps are 12.5 kHz apart and each
// is read through the radio's 25 kHz filter, which takes in about 7.5 kHz
// either side of where it is tuned.
//
// Here: what is asked of the radio (SweepPlan), a frame of its readings
// (SweepFrame), and the readings as they stand for the page to draw
// (SweepBoard). No Windows types: the tests run all of it.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public sealed class SweepPlan
    {
        public const int StepHz = 12500;
        public const int WaitLeastMs = 2;        // the firmware's own limits
        public const int WaitMostMs = 50;
        public const int LooksMost = 40000;

        // What the MD-9600's two receivers tune to (the firmware's hardware
        // bands). A range is on one of them.
        public const long VhfLoHz = 127000000, VhfHiHz = 178000000;
        public const long UhfLoHz = 380000000, UhfHiHz = 564000000;

        public int Id;          // 1 to 255: comes back with every reading, so that those of a scan before are known
        public long LoHz;       // the first frequency read
        public long HiHz;       // the last, or less than a step above it
        public int WaitMs;      // from tuning to a frequency to reading it
        public bool Listen;     // with the receiver of the band the radio is not on, when the range is on that band: the radio goes on hearing its channel

        // Readings to one pass of the range.
        public int Looks { get { return (HiHz < LoHz) ? 0 : (int)((HiHz - LoHz) / StepHz) + 1; } }

        public long HzAt(int look)
        {
            return LoHz + (long)look * StepHz;
        }

        // The reading nearest a frequency; the first or the last for one outside the range.
        public int LookAt(long hz)
        {
            long look = (hz - LoHz + StepHz / 2) / StepHz;
            return (int)Math.Max(0, Math.Min(Looks - 1, look));
        }

        // What one pass takes when nothing holds the radio up: this many
        // readings, each after this wait. The board says what it did take.
        public int LineMsPlanned { get { return Looks * WaitMs; } }

        public static bool IsVhf(long hz)
        {
            return hz >= VhfLoHz && hz <= VhfHiHz;
        }

        public static bool IsUhf(long hz)
        {
            return hz >= UhfLoHz && hz <= UhfHiHz;
        }

        // Whether the radio can go on hearing a frequency while it scans this
        // range: they are on different bands, so the scan has a receiver of
        // its own.
        public bool LeavesFree(long hz)
        {
            return (IsVhf(LoHz) && IsUhf(hz)) || (IsUhf(LoHz) && IsVhf(hz));
        }

        // Why a range cannot be scanned, in words for whoever typed it; null when it can.
        public static string Problem(long loHz, long hiHz)
        {
            if (hiHz <= loHz)
            {
                return "The range ends where it starts, or before. Type the lower frequency first.";
            }
            bool vhf = IsVhf(loHz) && IsVhf(hiHz);
            bool uhf = IsUhf(loHz) && IsUhf(hiHz);
            if (!vhf && !uhf)
            {
                return "The radio receives 127 to 178 MHz and 380 to 564 MHz. A range has to be inside one of the two.";
            }
            if ((hiHz - loHz) / StepHz + 1 > LooksMost)
            {
                return "That range is too wide to scan.";
            }
            return null;
        }

        public string RequestText()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return "SWEEP start id=" + Id.ToString(c) + " lo=" + LoHz.ToString(c) + " hi=" + HiHz.ToString(c) +
                   " step=" + StepHz.ToString(c) + " wide=1 wait=" + WaitMs.ToString(c) + (Listen ? " listen=1" : "");
        }
    }

    public sealed class SweepFrame
    {
        public const int HeaderSize = 4;
        public const int LevelOffset = 160;    // a reading is its dBm and this; 0 is kept for "not read"

        public int Id { get; private set; }     // the scan's number, as the PC asked
        public int Pass { get; private set; }   // the pass its first reading belongs to: 0 to 255, and round
        public int First { get; private set; }  // that reading's place in the pass
        public byte[] Data { get; private set; } // the whole frame: the readings start at HeaderSize

        public int Count { get { return Data.Length - HeaderSize; } }

        // A frame's bytes, without the KISS command. Null when it holds no reading.
        public static SweepFrame Parse(byte[] data)
        {
            if (data == null || data.Length <= HeaderSize)
            {
                return null;
            }
            return new SweepFrame { Id = data[0], Pass = data[1], First = (data[2] << 8) | data[3], Data = data };
        }

        public static int Dbm(byte level)
        {
            return level - LevelOffset;
        }
    }

    // A scan's readings as they stand: the newest of each frequency, the
    // strongest since Clear, the pass coming in, and the passes finished
    // (the waterfall's lines), newest first.
    public sealed class SweepBoard
    {
        public const int LinesKept = 1200;

        private readonly byte[][] lines = new byte[LinesKept][];
        private readonly long[] lineAt = new long[LinesKept];
        private int lineHead;        // where the next finished line goes
        private int pass = -1;       // of the pass coming in: the radio's number for it
        private long passBeganAt;
        private bool passWhole;      // the pass coming in began in the frame that ended the one before: its start was seen as its end will be
        private int floorLevel;

        public SweepBoard(SweepPlan plan)
        {
            Plan = plan;
            int n = Math.Max(1, plan.Looks);
            Newest = new byte[n];
            Peak = new byte[n];
            Coming = new byte[n];
        }

        public SweepPlan Plan { get; private set; }
        public byte[] Newest { get; private set; }  // the last reading of each frequency; 0: none yet
        public byte[] Peak { get; private set; }    // the strongest since Clear
        public byte[] Coming { get; private set; }  // the pass coming in; 0: not read yet
        public int At { get; private set; } = -1;   // the frequency read last: where the scan is
        public int LineCount { get; private set; }  // finished lines kept, LinesKept at most
        public long LinesDone { get; private set; } // finished since the scan began
        public long Readings { get; private set; }
        public int Version { get; private set; }    // one more whenever anything here has changed

        // What the last whole pass took, in ms; 0 before one has been timed.
        public int LineMs { get; private set; }

        // The level most of the range sits at, where nobody is transmitting:
        // three readings in ten of the last finished line are at or under
        // it. 0 before there is anything to go by.
        public int FloorLevel { get { return floorLevel; } }

        // A finished line: 0 the newest. Null for one not kept.
        public byte[] Line(int back)
        {
            return (back < 0 || back >= LineCount) ? null : lines[(lineHead - 1 - back + LinesKept * 2) % LinesKept];
        }

        // When that line was finished, on the clock given to Add.
        public long LineAt(int back)
        {
            return (back < 0 || back >= LineCount) ? 0 : lineAt[(lineHead - 1 - back + LinesKept * 2) % LinesKept];
        }

        // The same range asked for again (after a packet went out, or with
        // another wait): the lines stay, and the pass that was coming in is
        // dropped. False when the range is another: a new board is needed.
        public bool Resume(SweepPlan plan)
        {
            if (plan == null || plan.LoHz != Plan.LoHz || plan.HiHz != Plan.HiHz)
            {
                return false;
            }
            Plan = plan;
            pass = -1;
            passWhole = false;
            At = -1;
            Array.Clear(Coming, 0, Coming.Length);
            Version++;
            return true;
        }

        public void ClearPeaks()
        {
            Array.Copy(Newest, Peak, Peak.Length);
            Version++;
        }

        // A frame of this scan's readings, as it came. False for one that is
        // not this scan's, or does not fit the range.
        public bool Add(SweepFrame f, long nowMs)
        {
            int looks = Newest.Length;
            if (f == null || f.Id != Plan.Id || f.First >= looks)
            {
                return false;
            }
            int at = f.First;
            int p = f.Pass;
            for (int i = 0; i < f.Count; i++)
            {
                if (at >= looks)
                {
                    at = 0;
                    p = (p + 1) & 0xFF;
                }
                if (p != pass)
                {
                    // It follows on when it begins where the pass before ended.
                    bool follows = pass >= 0 && p == ((pass + 1) & 0xFF) && at == 0;
                    if (pass >= 0)
                    {
                        Finish(nowMs, follows);
                    }
                    pass = p;
                    passBeganAt = nowMs;
                    passWhole = follows;
                }
                byte level = f.Data[SweepFrame.HeaderSize + i];
                Coming[at] = level;
                Newest[at] = level;
                if (level > Peak[at])
                {
                    Peak[at] = level;
                }
                At = at;
                at++;
                Readings++;
            }
            if (floorLevel == 0 && Readings >= 40)
            {
                floorLevel = FloorOf(Newest);   // something to draw the first line by
            }
            Version++;
            return true;
        }

        // The pass coming in is over: it becomes the newest line.
        private void Finish(long nowMs, bool nextFollows)
        {
            byte[] line = lines[lineHead];
            if (line == null)
            {
                line = lines[lineHead] = new byte[Coming.Length];
            }
            Array.Copy(Coming, line, line.Length);
            Array.Clear(Coming, 0, Coming.Length);
            lineAt[lineHead] = nowMs;
            lineHead = (lineHead + 1) % LinesKept;
            LineCount = Math.Min(LinesKept, LineCount + 1);
            LinesDone++;
            // Timed from the frame it began in to the frame it ended in, and
            // only when both were seen: the first pass of a scan is not, as
            // its first frame comes when it is already some way in.
            if (passWhole && nextFollows && nowMs > passBeganAt)
            {
                LineMs = (int)Math.Min(int.MaxValue, nowMs - passBeganAt);
            }
            int floor = FloorOf(line);
            if (floor != 0)
            {
                floorLevel = floor;
            }
        }

        private static int FloorOf(byte[] levels)
        {
            var read = new List<byte>(levels.Length);
            foreach (byte b in levels)
            {
                if (b != 0)
                {
                    read.Add(b);
                }
            }
            if (read.Count == 0)
            {
                return 0;
            }
            read.Sort();
            return read[read.Count * 3 / 10];
        }
    }
}
