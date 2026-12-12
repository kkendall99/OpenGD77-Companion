// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The band scan behind the Waterfall page (core/Sweep.cs): what is asked,
// how the readings are kept, and the whole of it with the firmware through
// radiosim.

using System;
using System.Collections.Generic;
using System.Linq;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static SweepFrame Readings(int id, int pass, int first, params int[] dbm)
        {
            var data = new byte[SweepFrame.HeaderSize + dbm.Length];
            data[0] = (byte)id;
            data[1] = (byte)pass;
            data[2] = (byte)(first >> 8);
            data[3] = (byte)first;
            for (int i = 0; i < dbm.Length; i++)
            {
                data[SweepFrame.HeaderSize + i] = (byte)(dbm[i] + SweepFrame.LevelOffset);
            }
            return SweepFrame.Parse(data);
        }

        private static void SweepChecks()
        {
            // What is asked.
            var plan = new SweepPlan { Id = 7, LoHz = 144000000, HiHz = 148000000, WaitMs = 4 };
            Equal(321, plan.Looks, "2 m in 12.5 kHz steps: readings to a line");
            Equal(146525000L, plan.HzAt(202), "the frequency of a reading");
            Equal(202, plan.LookAt(146520000), "the reading nearest a frequency");
            Equal(0, plan.LookAt(100000000), "below the range: the first");
            Equal(320, plan.LookAt(999000000), "above it: the last");
            Equal(1284, plan.LineMsPlanned, "what a line should take");
            Equal("SWEEP start id=7 lo=144000000 hi=148000000 step=12500 wide=1 wait=4", plan.RequestText(), "the request");
            plan.Listen = true;
            Check(plan.RequestText().EndsWith(" listen=1", StringComparison.Ordinal), "with the other receiver asked for");
            Check(plan.LeavesFree(446000000) && !plan.LeavesFree(146520000) && !plan.LeavesFree(50000000), "a channel on the other band can go on being heard, one on this band cannot");
            Check(SweepPlan.Problem(144000000, 148000000) == null && SweepPlan.Problem(420000000, 450000000) == null, "the amateur bands can be scanned");
            Check(SweepPlan.Problem(148000000, 144000000) != null && SweepPlan.Problem(144000000, 144000000) != null, "not backwards, nor nothing");
            Check(SweepPlan.Problem(144000000, 440000000) != null, "not across the two bands");
            Check(SweepPlan.Problem(200000000, 210000000) != null && SweepPlan.Problem(100000000, 130000000) != null, "not where the radio does not receive");
            Check(SweepPlan.Problem(380000000, 564000000) == null, "the whole of UHF: 14,721 readings");

            // A frame.
            Check(SweepFrame.Parse(null) == null && SweepFrame.Parse(new byte[4]) == null, "a frame with no reading is not one");
            SweepFrame f = Readings(7, 3, 300, -120, -90);
            Check(f.Id == 7 && f.Pass == 3 && f.First == 300 && f.Count == 2 && SweepFrame.Dbm(f.Data[5]) == -90, "a frame read: its scan, pass, place and readings");

            // The board: readings in their places, a pass ended, lines kept.
            plan = new SweepPlan { Id = 7, LoHz = 144000000, HiHz = 144050000, WaitMs = 4 }; // 5 readings
            var board = new SweepBoard(plan);
            Equal(5, board.Newest.Length, "a board as wide as its range");
            Check(!board.Add(Readings(8, 0, 0, -100), 0), "readings of another scan are not taken");
            Check(!board.Add(Readings(7, 0, 5, -100), 0), "nor ones past the end of the range");
            Check(board.Add(Readings(7, 0, 0, -120, -119, -70), 1000), "the start of a pass");
            Check(board.At == 2 && board.LinesDone == 0 && SweepFrame.Dbm(board.Newest[2]) == -70 && board.Newest[3] == 0, "three read, two not yet");
            Check(board.Add(Readings(7, 0, 3, -121, -118, -122, -117), 1020), "the rest of it and the start of the next, in one frame");
            Check(board.LinesDone == 1 && board.LineCount == 1 && board.At == 1, "the first line is finished");
            Check(board.Line(0) != null && board.Line(0).Select(b => SweepFrame.Dbm(b)).SequenceEqual(new[] { -120, -119, -70, -121, -118 }), "as it was read");
            Check(SweepFrame.Dbm(board.Coming[0]) == -122 && board.Coming[2] == 0, "the next line is coming in from its start");
            Check(SweepFrame.Dbm(board.Newest[0]) == -122 && SweepFrame.Dbm(board.Peak[0]) == -120, "the newest reading of a frequency, and its strongest");
            Equal(0, board.LineMs, "a line is not timed until one has been seen from end to end and the next followed");
            board.Add(Readings(7, 1, 2, -60, -121, -118), 1040);
            board.Add(Readings(7, 2, 0, -120), 1060);
            Check(board.LinesDone == 2 && board.LineMs == 40, "the second took 40 ms: " + board.LineMs);
            Check(SweepFrame.Dbm(board.Line(0)[2]) == -60 && SweepFrame.Dbm(board.Line(1)[2]) == -70 && board.Line(2) == null, "the newest line first");
            Check(board.LineAt(0) == 1060 && board.LineAt(1) == 1020, "and when each was finished");
            Equal(-121, SweepFrame.Dbm((byte)board.FloorLevel), "the level the empty part of the range sits at");
            Check(SweepFrame.Dbm(board.Peak[2]) == -60, "the strongest stays");
            board.ClearPeaks();
            Check(SweepFrame.Dbm(board.Peak[0]) == -120 && SweepFrame.Dbm(board.Peak[2]) == -60, "until the peaks are cleared: then they are the newest readings");

            // Frames lost on the way: what was not read stays unread, and the line is not timed.
            board.Add(Readings(7, 2, 3, -119, -118, -120), 1080);   // readings 1 and 2 of pass 2 never came
            Check(board.LinesDone == 3 && board.Line(0)[1] == 0 && board.Line(0)[2] == 0 && board.Line(0)[3] != 0, "readings that never came stay empty");
            int timed = board.LineMs;
            board.Add(Readings(7, 5, 0, -120), 1500);               // passes 3 and 4 never came
            Check(board.LinesDone == 4 && board.LineMs == timed, "a line with a hole after it is not timed");

            // The same range again, with another number: the lines stay.
            var again = new SweepPlan { Id = 9, LoHz = plan.LoHz, HiHz = plan.HiHz, WaitMs = 2 };
            Check(board.Resume(again) && board.LineCount == 4 && board.At == -1 && board.Coming.All(b => b == 0), "a scan taken up again keeps its lines and starts its pass afresh");
            Check(!board.Add(Readings(7, 6, 0, -100), 1600) && board.Add(Readings(9, 0, 0, -100), 1600), "the old scan's readings are no longer taken, the new one's are");
            Check(!board.Resume(new SweepPlan { Id = 10, LoHz = plan.LoHz, HiHz = plan.HiHz + 12500, WaitMs = 2 }), "another range is another board");

            // More lines than are kept.
            var small = new SweepBoard(new SweepPlan { Id = 1, LoHz = 144000000, HiHz = 144000000 + 12500, WaitMs = 2 });
            for (int p = 0; p < SweepBoard.LinesKept + 30; p++)
            {
                small.Add(Readings(1, p & 0xFF, 0, -100 - (p % 20), -90), p * 10);
            }
            Check(small.LineCount == SweepBoard.LinesKept && small.LinesDone == SweepBoard.LinesKept + 29, "the oldest lines go when there are too many");
            Check(SweepFrame.Dbm(small.Line(0)[0]) == -100 - ((SweepBoard.LinesKept + 28) % 20), "and the newest is still first");
        }

        private static void SweepConversation(SimRig r)
        {
            var finished = new List<string>();
            var ended = new List<string>();
            SweepBoard board = null;
            int frames = 0, strays = 0;
            r.Link.SweepFinished += (what, result) => finished.Add(what + " " + result);
            r.Link.SweepEnded += why => ended.Add(why);
            r.Link.SweepReceived += f =>
            {
                frames++;
                if (board == null || !board.Add(f, r.Sim.Clock))
                {
                    strays++;
                }
            };
            Func<string> all = () => string.Join(", ", finished);

            r.Sim.Set("busy=0");
            r.Sim.Set("mode=FM");
            r.Link.Select(0, 1);
            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Link.Radio != null && r.Link.Radio.Channel == 1 && r.Link.Radio.FrequencyHz == 144390000, 30000),
                  "connected for the band scan, on the APRS channel: " + r.Link.Radio?.Text);
            Check(r.Link.Radio.KnowsSweep, "the firmware says it scans a band for the PC: " + r.Link.Radio.Text);
            r.Run(1000);

            // Two carriers on 2 m. The readings are 12.5 kHz apart from
            // 144.000: 146.520 is 5 kHz from one of them and 7.5 from the next.
            r.Sim.Set("air=0,146520000,-70");
            r.Sim.Set("air=1,144390000,-95");
            var plan = new SweepPlan { Id = 7, LoHz = 144000000, HiHz = 148000000, WaitMs = 4 };
            board = new SweepBoard(plan);
            Check(r.Link.Sweep(plan), "Sweep takes the plan");
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start ok", "the radio starts its band scan: " + all());
            Check(r.RunUntil(() => board.LinesDone >= 3, 10000), "three lines came: " + board.LinesDone + " (" + frames + " frames)");
            byte[] line = board.Line(0) ?? new byte[plan.Looks];
            Check(line.All(b => b != 0), "every frequency of the range was read: none missing");
            Equal(-70, SweepFrame.Dbm(line[202]), "the carrier on 146.520, read on 146.525");
            Equal(-70, SweepFrame.Dbm(line[201]), "and on 146.5125, the filter's edge: no gap between two readings");
            Check(SweepFrame.Dbm(line[200]) == -120 && SweepFrame.Dbm(line[203]) == -120, "and not a step further off");
            Equal(-95, SweepFrame.Dbm(line[31]), "the weaker one on 144.390, read on 144.3875");
            Check(SweepFrame.Dbm(line[0]) == -120 && SweepFrame.Dbm(line[320]) == -120, "both ends of the range, with nobody on them");
            Equal(-120, SweepFrame.Dbm((byte)board.FloorLevel), "the floor of an empty band");
            Check(board.LineMs >= plan.LineMsPlanned && board.LineMs <= plan.LineMsPlanned * 13 / 10, "a line takes what its readings take: " + board.LineMs + " ms for " + plan.LineMsPlanned);
            Equal(0, strays, "no reading out of place");

            // A carrier that comes up while it scans is in the next line.
            r.Sim.Set("air=2,147000000,-60");
            long had = board.LinesDone;
            Check(r.RunUntil(() => board.LinesDone >= had + 2, 6000) && SweepFrame.Dbm(board.Line(0)[240]) == -60 && SweepFrame.Dbm(board.Line(2)[240]) == -120,
                  "a signal that comes up shows in the lines after it");
            r.Sim.Set("air=2,0,0");

            // Stop: answered, and nothing more comes.
            finished.Clear();
            Check(r.Link.SweepStop(), "SweepStop is taken");
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "stop ok", "the radio stops: " + all());
            int framesAtStop = frames;
            r.Run(1500);
            Equal(framesAtStop, frames, "no readings after the stop");
            Equal(0, ended.Count, "a scan the PC stopped is not one the radio ended");
            Equal(LinkPhase.Connected, r.Link.State, "the link is as it was");

            // A key at the radio ends it, and the radio says so.
            finished.Clear();
            var second = new SweepPlan { Id = 8, LoHz = plan.LoHz, HiHz = plan.HiHz, WaitMs = 4 };
            Check(board.Resume(second), "the same range again");
            r.Link.Sweep(second);
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start ok", "started again: " + all());
            long linesBefore = board.LinesDone;
            Check(r.RunUntil(() => board.LinesDone > linesBefore, 5000), "and the lines go on from where they were");
            r.Sim.Set("touch=1");
            Check(r.RunUntil(() => ended.Count == 1, 2000) && ended[0] == "key", "a key pressed on the radio ends the scan: " + string.Join(",", ended));
            r.Sim.Set("touch=0");
            framesAtStop = frames;
            r.Run(1000);
            Equal(framesAtStop, frames, "and nothing more comes");

            // A packet of this PC's: the scan gives way, the packet goes out, and the radio says why.
            finished.Clear();
            ended.Clear();
            var third = new SweepPlan { Id = 9, LoHz = plan.LoHz, HiHz = plan.HiHz, WaitMs = 4 };
            board.Resume(third);
            r.Link.Sweep(third);
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start ok", "started a third time: " + all());
            r.Run(600);
            r.Finished.Clear();
            r.Sim.OnAir.Clear();
            r.Link.Send(Ax25Frame.Build(r.Link.Radio.Address, Aprs.ToCall, "WIDE1-1", ">during a band scan"));
            Check(r.RunUntil(() => r.Finished.Count == 1, 10000) && r.Finished[0].Value == "ok" && r.Sim.OnAir.Count == 1, "a packet sent while it scans goes out");
            Check(ended.Count == 1 && ended[0] == "packet", "and the radio says the scan gave way to it: " + string.Join(",", ended));

            // A wait the firmware will not take, and a range off the band: refused, and said so.
            finished.Clear();
            Check(!r.Link.Sweep(new SweepPlan { Id = 10, LoHz = plan.LoHz, HiHz = plan.HiHz, WaitMs = 1 }), "a wait of 1 ms is not asked for");
            Check(!r.Link.Sweep(new SweepPlan { Id = 10, LoHz = 144000000, HiHz = 440000000, WaitMs = 4 }), "nor a range across both bands");
            Equal(0, finished.Count, "nothing was sent for them");

            // Keep listening: a range on 70 cm while the radio is on 2 m is
            // read by the other receiver, and the radio hears its channel.
            finished.Clear();
            ended.Clear();
            r.Sim.Set("air=3,446000000,-80");
            var uhf = new SweepPlan { Id = 11, LoHz = 445000000, HiHz = 447000000, WaitMs = 4, Listen = true };
            Check(uhf.LeavesFree(r.Link.Radio.FrequencyHz), "70 cm leaves the radio's 2 m channel free");
            board = new SweepBoard(uhf);
            r.Link.Sweep(uhf);
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start ok", "the other band's scan starts: " + all());
            Check(r.RunUntil(() => board.LinesDone >= 2, 6000) && SweepFrame.Dbm(board.Line(0)[80]) == -80, "and reads the carrier on 446.000");
            r.Heard.Clear();
            r.Sim.Set("rssi=-97");
            r.Sim.Air("W7ABC-9>APRS,WIDE1-1:>heard while the other band is scanned");
            long linesThen = board.LinesDone;
            Check(r.RunUntil(() => r.Heard.Count == 1, 3000), "a packet on the radio's own channel is heard meanwhile");
            Check(r.RunUntil(() => board.LinesDone >= linesThen + 2, 6000) && ended.Count == 0, "and the scan goes on");
            finished.Clear();
            r.Link.SweepStop();
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "stop ok", "stopped: " + all());
            r.Sim.Set("air=3,0,0");

            // A scan left going by a program that is gone: this one, which did
            // not ask for it, tells the radio to stop.
            finished.Clear();
            board = null;
            strays = 0;
            int straysBefore = details.Count(d => d.Contains("for a program that is gone"));
            r.Sim.Write(Kiss.EncodeText("SWEEP start id=99 lo=144000000 hi=148000000 step=12500 wide=1 wait=4"));
            Check(r.RunUntil(() => details.Count(d => d.Contains("for a program that is gone")) > straysBefore, 3000), "readings nobody asked for: Details says so");
            Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "stop ok", "and the radio is told to stop: " + all());
            Equal(0, strays, "none of them was passed on as this program's");
            framesAtStop = frames;
            r.Run(1500);
            Equal(framesAtStop, frames, "the scan is over");

            r.Sim.Set("air=0,0,0");
            r.Sim.Set("air=1,0,0");
            Check(r.Link.State == LinkPhase.Connected && r.Link.Radio.Channel == 1 && r.Link.Radio.FrequencyHz == 144390000, "the radio is where it was: " + r.Link.Radio.Text);
        }
    }
}
