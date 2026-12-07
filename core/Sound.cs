// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What the radio is playing, played on this PC: docs/development.md, 4.7.
//
// The radio sends it in frames of their own (KISS command 7) while the
// companion has asked for it (AUDIO on): a number that goes up by one a
// frame, where the samples came from (FM or a DMR call), and 160 samples,
// 20 ms at 8000 a second, one byte each (G.711 mu-law, as a telephone
// exchange squeezes them). The radio's side is usbAudio.c and aprsKiss.c.
//
// Three things here, none of which knows about Windows:
//
//   SoundFrame   one frame as it came.
//   SoundShaper  bytes to samples, and the samples made fit to listen to. On
//                FM the radio's samples are the receiver's sound from before
//                its speaker's own filters: the hum of a tone squelch is
//                taken off, and (Soften) the treble an FM transmitter adds is
//                taken down again. Then the loudness is levelled: nobody has
//                measured how loud the receiver's sound arrives, and a DMR
//                call's loudness is set in the radio after the point the
//                samples are taken from. The level is taken from the last
//                three seconds of sound, passing over its loudest tenth: the
//                burst of noise as a squelch closes is far louder than the
//                speech before it, and must not turn the next station down.
//   SoundPlayer  when each frame is handed to the PC's sound device. Frames
//                come in twos and threes, when the link's thread looks at the
//                port, and now and then late: a tenth of a second is held
//                back before the first is played, so that the device does
//                not run dry between them.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public enum SoundSource
    {
        Fm = 0,
        Dmr = 1,
    }

    public sealed class SoundFrame
    {
        public const int Samples = 160;      // 20 ms
        public const int HeaderSize = 2;
        public const int Rate = 8000;
        public const int Ms = 20;

        public int Number { get; private set; }          // 0 to 255, one more than the frame before
        public SoundSource Source { get; private set; }
        public byte[] Data { get; private set; }         // the whole frame: the samples start at HeaderSize

        // A frame's bytes, without the KISS command. Null for anything this
        // program does not know how to play: another length, another source.
        public static SoundFrame Parse(byte[] data)
        {
            if (data == null || data.Length != HeaderSize + Samples || data[1] > (byte)SoundSource.Dmr)
            {
                return null;
            }
            return new SoundFrame { Number = data[0], Source = (SoundSource)data[1], Data = data };
        }
    }

    public static class MuLaw
    {
        private static readonly short[] table = Make();

        private static short[] Make()
        {
            var t = new short[256];
            for (int i = 0; i < 256; i++)
            {
                int u = ~i & 0xFF;
                int v = ((u & 0x0F) << 3) + 0x84;
                v <<= (u & 0x70) >> 4;
                t[i] = (short)(((u & 0x80) != 0) ? (0x84 - v) : (v - 0x84));
            }
            return t;
        }

        public static short Decode(byte b)
        {
            return table[b];
        }

        // For the tests and the preview's pretend radio: the standard's encoder.
        public static byte Encode(int sample)
        {
            int sign = 0;
            if (sample < 0)
            {
                sample = -sample;
                sign = 0x80;
            }
            if (sample > 32635)
            {
                sample = 32635;
            }
            sample += 0x84;
            int range = 7;
            for (int top = 0x4000; range > 0 && (sample & top) == 0; top >>= 1)
            {
                range--;
            }
            return (byte)~(sign | (range << 4) | ((sample >> (range + 3)) & 0x0F));
        }
    }

    public sealed class SoundShaper
    {
        public const int VolumeMax = 10;
        public const int VolumeDefault = 8;

        // The hum of a tone squelch is 67 to 254 Hz; speech starts at 300.
        public const double HumCornerHz = 300.0;

        // An FM transmitter lifts the treble 6 dB for each doubling of the
        // pitch from about here up, and a receiver takes it down again.
        public const double SoftenCornerHz = 212.0;

        // The loud frames of what is played are brought to this, of 32767 for
        // full scale, at volume 10.
        public const double TargetPeak = 12000.0;
        public const double MostGain = 16.0;     // a quiet source is lifted this much at most: 24 dB
        public const double LeastGain = 0.25;
        public const int QuietPeak = 160;        // a frame no louder than this says nothing about how loud the source is
        public const double Ceiling = 18000.0;   // no frame is played louder than this, whatever the level was a moment ago
        public const int Remembered = 150;       // frames with sound in them the level is taken from: three seconds
        public const int Young = 15;             // with no more than this known, the gain goes where it should at once
        public const double Down = 0.5;          // of the way to a lower gain each frame, when the source has become louder
        public const double Up = 0.05;           // and to a higher one: slowly, so that it is not heard to pump
        public const int Tail = 25;              // frames with sound in them, the last before a pause, that are forgotten again: half a second

        // How loud one source is: the peaks of its last frames with sound in
        // them, and the gain that follows from them.
        private sealed class Leveller
        {
            public readonly int[] Peaks = new int[Remembered];
            public int Count, Next;
            public int SincePause;        // how many of them came since the sound last paused
            public double Gain = 1.0;     // where the gain stands, apart from the ceiling
            public double Played = 1.0;   // what the last sample played was multiplied by
            public bool Any;

            public void Add(int peak)
            {
                Peaks[Next] = peak;
                Next = (Next + 1) % Remembered;
                Count = Math.Min(Count + 1, Remembered);
                SincePause++;
            }

            // The newest are taken out again.
            public void Forget(int newest)
            {
                newest = Math.Min(newest, Count);
                Next = (Next - newest + Remembered) % Remembered;
                Count -= newest;
            }

            // The peak that nine frames in ten stay under. Of the first few
            // frames the middle one: a click when the sound begins is not
            // how loud the station is.
            public int Level(int[] sorted)
            {
                // The Count newest, back from Next: once the ring has gone
                // round and some were forgotten, they are not the first Count
                // places.
                for (int i = 0; i < Count; i++)
                {
                    sorted[i] = Peaks[(Next - 1 - i + 2 * Remembered) % Remembered];
                }
                Array.Sort(sorted, 0, Count);
                int above = (Count < 10) ? Count / 2 : Count / 10;
                return sorted[Count - 1 - above];
            }
        }

        // Two second-order sections, one after the other: together a
        // fourth-order Butterworth high-pass, 3 dB down at the corner, 38 at
        // 100 Hz, and less than half a dB at 400.
        private static readonly double[] HumQ = { 0.54119610, 1.30656296 };
        private const double Tiny = 1e-20;
        private readonly double[,] humB = new double[2, 3];
        private readonly double[,] humA = new double[2, 3];
        private readonly double[,] humState = new double[2, 2];
        private readonly double softenStep;
        private readonly double softenMakeUp;   // so that 1 kHz comes out as loud as it went in
        private double softenState;
        private readonly Leveller[] levellers = { new Leveller(), new Leveller() };
        private readonly double[] work = new double[SoundFrame.Samples];
        private readonly int[] sorted = new int[Remembered];
        private int volume = VolumeDefault;

        public SoundShaper()
        {
            // R. Bristow-Johnson's formulas for a high-pass section.
            double w = 2.0 * Math.PI * HumCornerHz / SoundFrame.Rate;
            double cos = Math.Cos(w);
            for (int stage = 0; stage < 2; stage++)
            {
                double alpha = Math.Sin(w) / (2.0 * HumQ[stage]);
                double a0 = 1.0 + alpha;
                humB[stage, 0] = (1.0 + cos) / 2.0 / a0;
                humB[stage, 1] = -(1.0 + cos) / a0;
                humB[stage, 2] = (1.0 + cos) / 2.0 / a0;
                humA[stage, 1] = -2.0 * cos / a0;
                humA[stage, 2] = (1.0 - alpha) / a0;
            }

            softenStep = 1.0 - Math.Exp(-2.0 * Math.PI * SoftenCornerHz / SoundFrame.Rate);
            double w1 = 2.0 * Math.PI * 1000.0 / SoundFrame.Rate;
            double re = 1.0 - (1.0 - softenStep) * Math.Cos(w1);
            double im = (1.0 - softenStep) * Math.Sin(w1);
            softenMakeUp = Math.Sqrt(re * re + im * im) / softenStep;
        }

        // FM only: the treble taken down, as the radio's own speaker has it.
        public bool Soften { get; set; } = true;

        // 0 (nothing) to 10; each step down is 3 dB quieter.
        public int Volume
        {
            get { return volume; }
            set { volume = Math.Max(0, Math.Min(VolumeMax, value)); }
        }

        // The loudest sample of the last frame as the radio sent it, of 32767.
        public int ReceivedPeak { get; private set; }

        // What the leveller has turned the last frame's source up by (or,
        // under 1, down).
        public double Gain { get; private set; } = 1.0;

        // A stretch of sound begins: the filters forget what came before. How
        // loud each source is, is remembered.
        public void Start()
        {
            Array.Clear(humState, 0, humState.Length);
            softenState = 0.0;
            foreach (Leveller lv in levellers)
            {
                lv.Played = lv.Gain;
            }
        }

        // The sound has paused: no frame for a moment. On FM that is a squelch
        // closing, and what came last before it is the crash of noise as it
        // closed, several times louder than the voice. It lasts a fifth of a
        // second or so, with a tone squelch up to half a second: in a long
        // over that is the loudest tenth, which the level passes over anyway,
        // but after a few short overs the crashes would be more than a tenth
        // of all that is remembered and every voice would be turned down to
        // suit them. So the last frames before a pause are forgotten, and
        // what is played next starts at the gain the rest asks for. (Noise in
        // the middle of sound that goes on, with no pause after it, is not
        // told from a loud voice.)
        public void Paused()
        {
            foreach (Leveller lv in levellers)
            {
                lv.Forget(Math.Min(lv.SincePause, Tail));
                lv.SincePause = 0;
                if (lv.Count > 0)
                {
                    lv.Gain = Wanted(lv);
                }
                else
                {
                    lv.Any = false; // nothing is known of it any more: its next sound sets the gain
                }
                lv.Played = lv.Gain;
            }
        }

        private double Wanted(Leveller lv)
        {
            return Math.Max(LeastGain, Math.Min(MostGain, TargetPeak / lv.Level(sorted)));
        }

        // One frame made into samples to play: output takes SoundFrame.Samples.
        public void Shape(SoundFrame frame, short[] output)
        {
            int peak = 0;
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                int s = MuLaw.Decode(frame.Data[SoundFrame.HeaderSize + i]);
                peak = Math.Max(peak, Math.Abs(s));
                work[i] = s;
            }
            ReceivedPeak = Math.Min(peak, short.MaxValue);

            if (frame.Source == SoundSource.Fm)
            {
                for (int stage = 0; stage < 2; stage++)
                {
                    double z1 = humState[stage, 0], z2 = humState[stage, 1];
                    for (int i = 0; i < SoundFrame.Samples; i++)
                    {
                        double x = work[i];
                        double y = humB[stage, 0] * x + z1;
                        z1 = humB[stage, 1] * x - humA[stage, 1] * y + z2;
                        z2 = humB[stage, 2] * x - humA[stage, 2] * y;
                        work[i] = y;
                    }
                    // Dying away after sound, these would become numbers so
                    // small that a PC's arithmetic slows down a hundredfold on
                    // them.
                    humState[stage, 0] = (Math.Abs(z1) < Tiny) ? 0.0 : z1;
                    humState[stage, 1] = (Math.Abs(z2) < Tiny) ? 0.0 : z2;
                }

                if (Soften)
                {
                    double y = softenState;
                    for (int i = 0; i < SoundFrame.Samples; i++)
                    {
                        y += softenStep * (work[i] - y);
                        work[i] = y * softenMakeUp;
                    }
                    softenState = (Math.Abs(y) < Tiny) ? 0.0 : y;
                }
            }

            // How loud this frame is after the filters. A frame with sound in
            // it is remembered; silence is not, so that silence is never
            // turned up.
            double loudest = 0.0;
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                loudest = Math.Max(loudest, Math.Abs(work[i]));
            }
            Leveller lv = levellers[(int)frame.Source];
            if (loudest > QuietPeak)
            {
                lv.Add((int)Math.Min(loudest, int.MaxValue));
            }
            if (lv.Count > 0)
            {
                double wanted = Wanted(lv);
                lv.Gain = (!lv.Any || lv.Count <= Young) ? wanted : lv.Gain + (wanted - lv.Gain) * ((wanted < lv.Gain) ? Down : Up);
                if (!lv.Any)
                {
                    lv.Played = lv.Gain; // the first sound of a source starts at its own gain
                    lv.Any = true;
                }
            }
            Gain = lv.Gain;

            // A frame much louder than the level, a station stronger than
            // the last or the burst as a squelch closes, is held under the
            // ceiling by itself: the gain stays where it stands for the
            // frames after it.
            double from = lv.Played;
            double to = (loudest > 0.0) ? Math.Min(lv.Gain, Ceiling / loudest) : lv.Gain;
            from = (loudest > 0.0) ? Math.Min(from, Ceiling / loudest) : from;
            lv.Played = to;

            // From the last frame's gain to this one's over the frame, so that
            // a change is not heard as a step.
            double loud = (volume <= 0) ? 0.0 : Math.Pow(10.0, (volume - VolumeMax) * 3.0 / 20.0);
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                double g = from + (to - from) * (i + 1) / SoundFrame.Samples;
                double v = work[i] * g * loud;
                output[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(v)));
            }
        }
    }

    // The PC's sound device, as the player needs it: 8000 samples a second,
    // 16 bits, one channel. The window's is Windows' (SoundOut.cs); the tests
    // have one that keeps what it is given.
    public interface ISoundDevice
    {
        bool IsOpen { get; }

        // False when it cannot be opened; problem then says why, in words
        // for the Details page.
        bool Open(out string problem);

        // Null, or what was not as it should be when it was let go, in words
        // for the Details page.
        string Close();

        // Sound handed over and not yet played, in milliseconds, as far as
        // the device says: it may say a block is played a little before it
        // is heard.
        int QueuedMs { get; }

        // Hands over count samples to play after what is queued. False when
        // the device would not take them.
        bool Write(short[] samples, int count, out string problem);
    }

    public sealed class SoundPlayer
    {
        public const int StartMs = 100;         // held back before a stretch of sound starts to play
        public const int ShortWaitMs = 60;      // a stretch shorter than that is played once nothing more has come for this long
        public const int MostMs = 400;          // more than this waiting to be played: what comes is dropped until it is back to StartMs
        public const int PauseMs = 250;         // no frame for this long: the next one starts a new stretch
        public const int QuietMs = 100;         // no frame for this long: the sound has paused (a squelch has closed)
        public const int FlowingMs = 300;       // sound "is arriving" for this long after a frame
        public const int CloseAfterMs = 60000;  // the device is let go when nothing has come for this long. Not sooner: some outputs (Bluetooth, a television) lose the first syllable each time they are opened
        public const int RetryOpenMs = 5000;    // a device that would not open is tried again after this
        public const int StallMs = 2000;        // frames dropped as late for this long with no less waiting in the device: it takes sound and plays none
        public const int SlowStartMs = 10000;   // the same for a device that has played nothing yet since it was opened: some (Bluetooth) take seconds to begin
        public const int MeasureFromMs = 40;    // the device's count is compared with the clock from this long after a stretch has started to play
        public const int MeasureForMs = 600;    // until this long after
        public const int MeasureTimes = 5;      // and it takes this many comparisons to believe the result
        public const int BlindMs = 1000;        // the clock is believed for this long after the device's count last had anything in it
        public const int SayCountMs = 20;       // what was measured is said again when it is this far from all that was said before
        public const int SaidMost = 3;          // and not more than this many different findings: by then it is clear that it varies
        public const int SteadyFrames = 50;     // a device that failed "works again" when it has taken this much since: a second
        public const int ReportAfterMs = 5000;  // the first line for the Details page comes this long after the first sound has ended
        public const int ReportMs = 60000;      // a line for the Details page, at most this often

        private readonly ISoundDevice device;
        private readonly IClock clock;
        private readonly SoundShaper shaper = new SoundShaper();
        private readonly List<short[]> held = new List<short[]>();
        private bool on;
        private bool any;                 // a frame has come since it was switched on
        private bool playing;             // the stretch has started to play
        private bool shedding;
        private long shedSince;           // when frames began to be dropped as late, or the device's count last went down since
        private int shedCount;            // the device's count when the last one was dropped
        private int deviceCount;          // the device's count as last read
        private long playEndsAt;          // by the clock: when all that was handed over will have been played
        private int shortBy = -1;         // how much less the device's count says than truly waits, in this stretch; -1 when not known, or its count says nothing
        private long countedAt;           // when the device's count last had anything in it
        private bool measuring;           // the device's count is being compared with the clock
        private long measureFrom;         // when the stretch it is measured in started to play,
        private long measureEndsAt;       // and when, by the clock alone, what was handed over in it will have been played
        private int measureLeast, measureTimes, measureBlind;
        private bool blindSaid;           // what the Details page was told of the device's count:
        private readonly List<int> aheadSaid = new List<int>();   // every finding, not only the last
        private int lastCounted;          // the device's count at the reading before,
        private int handedSinceRead;      // and what was handed over since then
        private bool seenPlaying;         // the device's count has gone down: it plays
        private long lastFrameAt;
        private int lastNumber;
        private bool numbered;            // lastNumber is of a frame of this connection
        private SoundSource lastSource;
        private long lastOpenTryAt = long.MinValue / 2;
        private string problem;           // what is wrong now, for the window
        private readonly HashSet<string> faultsSince = new HashSet<string>();                 // the faults met since the device last worked
        private readonly Dictionary<string, long> faultSaidAt = new Dictionary<string, long>(); // when the Details page was last told of each
        private bool worksOwed;           // the Details page was told of a fault, and not yet that it is over
        private int goodSince;            // frames the device has taken since it last failed, as far as SteadyFrames
        private int uncleanCloses;
        private long reportAt;                         // when the first frame not yet reported came
        private long reportedAt = long.MinValue / 2;   // when the last report was made
        private int reportFrames, reportMissing, reportShed, reportBreaks, reportPeak, reportUnplayed;
        private readonly int[] reportBySource = new int[2];

        public SoundPlayer(ISoundDevice device, IClock clock)
        {
            this.device = device;
            this.clock = clock;
        }

        // A line for the Details page.
        public event Action<string> Detail;

        public long Frames { get; private set; }     // frames of sound taken since the program started
        public long Missing { get; private set; }    // frames the radio or the cable lost, by the frames' numbers
        public long Shed { get; private set; }       // frames not played because too much was waiting
        public long Breaks { get; private set; }     // times the device ran dry in the middle of a stretch
        public long Unplayed { get; private set; }   // frames not played because the device would not open or take them

        // Why nothing can be played, in words; null when nothing is wrong.
        public string Problem { get { return problem; } }

        public int Volume
        {
            get { return shaper.Volume; }
            set { shaper.Volume = value; }
        }

        public bool Soften
        {
            get { return shaper.Soften; }
            set { shaper.Soften = value; }
        }

        // Off: frames are passed over and the device is let go.
        public bool On
        {
            get { return on; }
            set
            {
                if (on == value)
                {
                    return;
                }
                on = value;
                Report(clock.NowMs);
                held.Clear();
                any = false;
                numbered = false;
                playing = false;
                shedding = false;
                problem = null;
                faultsSince.Clear();
                faultSaidAt.Clear(); // switched on again, what is wrong is said again
                worksOwed = false;
                lastOpenTryAt = long.MinValue / 2;
                if (!on && device.IsOpen)
                {
                    CloseDevice();
                }
            }
        }

        // Sound is arriving now.
        public bool Flowing
        {
            get { return on && any && clock.NowMs - lastFrameAt < FlowingMs; }
        }

        // The link to the radio is new, or down: the next frame's number says
        // nothing about frames lost.
        public void Forget()
        {
            numbered = false;
        }

        // A frame from the radio.
        public void Take(SoundFrame frame)
        {
            if (!on || frame == null)
            {
                return;
            }
            long now = clock.NowMs;
            if (any && now - lastFrameAt >= QuietMs)
            {
                shaper.Paused();
            }
            bool fresh = !any || now - lastFrameAt >= PauseMs || frame.Source != lastSource;
            if (fresh)
            {
                shaper.Start();
            }
            if (numbered)
            {
                // The radio numbers the frames it makes, also those it then
                // has no room for or cannot send: a step in the numbers is
                // sound that was lost on the way, however long ago the last
                // frame came.
                int missing = (frame.Number - lastNumber - 1) & 0xFF;
                Missing += missing;
                reportMissing += missing;
            }
            numbered = true;
            any = true;
            lastFrameAt = now;
            lastNumber = frame.Number;
            lastSource = frame.Source;
            Frames++;
            if (reportFrames == 0)
            {
                reportAt = now;
            }
            reportFrames++;
            reportBySource[(int)frame.Source]++;

            var samples = new short[SoundFrame.Samples];
            shaper.Shape(frame, samples);
            reportPeak = Math.Max(reportPeak, shaper.ReceivedPeak);

            if (!Ready(now))
            {
                NotPlayed(1 + held.Count);
                held.Clear();
                playing = false;
                return;
            }

            int queued = Queued(now);
            if (playing && queued <= 0)
            {
                // The device has played all it had. After a pause that is how
                // a stretch ends; in the middle of one it is a break, and
                // either way the next sound is held back again first.
                playing = false;
                shedding = false;
                if (!fresh)
                {
                    Breaks++;
                    reportBreaks++;
                }
            }

            if (!playing)
            {
                held.Add(samples);
                if (held.Count * SoundFrame.Ms >= StartMs)
                {
                    Release();
                }
                return;
            }

            if (queued > MostMs && !shedding)
            {
                shedding = true;
                shedSince = now;
                shedCount = deviceCount;
            }
            if (shedding)
            {
                if (queued > StartMs)
                {
                    Shed++;
                    reportShed++;
                    if (deviceCount < shedCount)
                    {
                        shedSince = now; // it is playing: what waits is going down, as it should
                    }
                    shedCount = deviceCount;
                    if (now - shedSince >= (seenPlaying ? StallMs : SlowStartMs))
                    {
                        // What waits has not become less in all that time.
                        // The device takes sound and plays none of it: let
                        // go, said, and tried again like one that would not
                        // open. One that has not played anything yet is given
                        // longer: let go after two seconds, an output that
                        // takes three to begin would never play.
                        Fault(seenPlaying ? "the sound output has stopped playing" : "the sound output does not start to play");
                        CloseDevice();
                        playing = false;
                        shedding = false;
                        lastOpenTryAt = now;
                    }
                    return;
                }
                shedding = false;
            }
            Hand(samples);
        }

        // How much sound waits to be played.
        //
        // The device counts what it has not yet marked as played. Windows may
        // mark a block when it has taken it into a store of its own, some tens
        // of milliseconds before it is heard, and a count that reads low
        // would be taken for a device run dry in the middle of sound, again
        // and again. The clock knows how long what was handed over lasts; but
        // the PC's clock and its sound device do not keep the same time, and
        // over a long transmission the clock alone would be wrong by more
        // than what waits, either way.
        //
        // So each stretch starts on the larger of the two, and they are
        // compared in its first half second, while they cannot have drifted
        // apart (Compare). For the rest of the stretch the device's count is
        // believed, with what it was found to be short by added; the clock
        // only carries on from there while the count has nothing in it, and
        // not for long. Where the count had nothing in it all through the
        // comparing (the device marks everything at once) the stretch stays
        // on the clock: there is nothing else.
        private int Queued(long now)
        {
            int counted = deviceCount = device.QueuedMs;
            int byClock = Left(playEndsAt, now);
            // Less than before and what came since: some of it was played.
            // Not from nothing: Windows may mark the first blocks as played
            // as it takes them into a store of its own, seconds before an
            // output that is slow to begin plays any of them.
            if (lastCounted > 0 && counted < lastCounted + handedSinceRead)
            {
                seenPlaying = true;
            }
            lastCounted = counted;
            handedSinceRead = 0;
            if (measuring)
            {
                Compare(now, counted);
            }
            if (shortBy < 0)
            {
                return Math.Max(counted, byClock);
            }
            if (counted > 0)
            {
                int waits = counted + shortBy;
                playEndsAt = now + waits; // the clock is set by it
                countedAt = now;
                return waits;
            }
            // Nothing in the count: no more waits than it is short by, and
            // less as time goes by. When that has lasted a second with sound
            // still coming, the clock has nothing behind it any more: taken as
            // run dry. That holds a tenth of a second back again, which costs
            // a gap only as long as what was truly missing, and starts a new
            // stretch, measured anew.
            return (now - countedAt < BlindMs) ? Math.Min(byClock, shortBy) : 0;
        }

        private static int Left(long endsAt, long now)
        {
            return (int)Math.Max(0, Math.Min(int.MaxValue, endsAt - now));
        }

        // One comparison of the device's count with the clock, in the first
        // half second after a stretch has started to play on a device that had
        // nothing left; not in its first moment, when the device may not have
        // looked at what it was given yet. The smallest difference found is
        // kept: the count goes down a block at a time, so it reads up to a
        // block high between whiles, and a result too large would hide a
        // device run dry, where one too small only holds sound back once more
        // than was needed.
        private void Compare(long now, int counted)
        {
            long since = now - measureFrom;
            int byClock = Left(measureEndsAt, now);
            if (since >= MeasureFromMs && byClock > 0)
            {
                if (counted > 0)
                {
                    measureLeast = Math.Min(measureLeast, byClock - counted);
                    measureTimes++;
                }
                else
                {
                    measureBlind++;
                }
            }
            if (since > MeasureForMs)
            {
                Measured(now);
            }
        }

        // The comparing is over: what it found, if it found enough.
        private void Measured(long now)
        {
            if (!measuring)
            {
                return;
            }
            measuring = false;
            if (measureTimes >= MeasureTimes)
            {
                shortBy = Math.Max(0, measureLeast);
                countedAt = now;
                SayMeasured(false, measureLeast);
            }
            else if (measureBlind >= MeasureTimes)
            {
                shortBy = -1; // sound waited and the count had none of it
                SayMeasured(true, 0);
            }
        }

        // Nobody has seen what Windows' count does (docs/development.md, 11):
        // the Details page is told what was found on this PC, and again only
        // what it has not been told before. An output on the edge between two
        // findings may give one in one stretch and the other in the next;
        // each is said once.
        private void SayMeasured(bool blind, int ahead)
        {
            // A device slow to begin reads behind the clock by a different
            // amount each time: all of that is "not ahead".
            int found = Math.Max(0, ahead);
            if (blind ? blindSaid : (aheadSaid.Exists(said => Math.Abs(said - found) < SayCountMs) || aheadSaid.Count >= SaidMost))
            {
                return;
            }
            if (blind)
            {
                blindSaid = true;
            }
            else
            {
                aheadSaid.Add(found);
            }
            string ms = Math.Abs(ahead).ToString(CultureInfo.InvariantCulture) + " ms ";
            Detail?.Invoke("Sound: this PC's sound output counts sound as played " +
                           (blind ? "as soon as it has it; the clock is used instead."
                            : (ahead > 0) ? ms + "ahead of the clock; that is allowed for."
                            : (ahead < 0) ? ms + "behind the clock."
                            : "in step with the clock."));
        }

        // Every pass of the link's thread.
        public void Tick()
        {
            if (!on)
            {
                return;
            }
            long now = clock.NowMs;
            if (!playing && held.Count > 0 && now - lastFrameAt >= ShortWaitMs)
            {
                Release(); // a stretch shorter than what is held back: all there will be
            }
            // Whatever the device says it still has by then, it is not going
            // to play.
            if (device.IsOpen && any && now - lastFrameAt >= CloseAfterMs)
            {
                CloseDevice();
                playing = false;
                shedding = false;
            }
            // Soon after the first stretch of sound has ended, so that somebody
            // trying it sees a line; after that once a minute at most.
            if (reportFrames > 0 && now - reportedAt >= ReportMs && (now - lastFrameAt >= ReportAfterMs || now - reportAt >= ReportMs))
            {
                Report(now);
            }
        }

        private void Release()
        {
            playing = true;
            // Every stretch starts on a device that has nothing left: the
            // clock is right, and it is the moment to compare the device's
            // count with it. What the last stretch found is not carried over:
            // the device may be another by now.
            shortBy = -1;
            measuring = true;
            measureFrom = measureEndsAt = playEndsAt = clock.NowMs;
            measureLeast = int.MaxValue;
            measureTimes = measureBlind = 0;
            for (int i = 0; i < held.Count; i++)
            {
                if (!Hand(held[i]))
                {
                    NotPlayed(held.Count - i - 1); // the rest of what was held back
                    break;
                }
            }
            held.Clear();
        }

        private bool Hand(short[] samples)
        {
            string why;
            long now = clock.NowMs;
            if (device.Write(samples, samples.Length, out why))
            {
                int ms = samples.Length * 1000 / SoundFrame.Rate;
                playEndsAt = Math.Max(playEndsAt, now) + ms;
                measureEndsAt = Math.Max(measureEndsAt, now) + ms;
                handedSinceRead += ms;
                // A fault is over, for the window and for the Details page,
                // when the device has kept going a while: one that takes a few
                // frames each time it is opened and then no more would
                // otherwise blink in the window and fill the Details page.
                if (goodSince < SteadyFrames && ++goodSince >= SteadyFrames)
                {
                    problem = null;
                    faultsSince.Clear();
                    if (worksOwed)
                    {
                        worksOwed = false;
                        Detail?.Invoke("Sound: this PC's sound device works again.");
                    }
                }
                return true;
            }
            NotPlayed(1);
            Fault(why ?? "the sound device would not take it");
            CloseDevice();
            playing = false;
            lastOpenTryAt = now; // not opened again for the very next frame
            return false;
        }

        private void NotPlayed(int frames)
        {
            Unplayed += frames;
            reportUnplayed += frames;
        }

        private void CloseDevice()
        {
            string note = device.Close();
            playEndsAt = 0;
            measuring = false;
            lastCounted = handedSinceRead = 0;
            seenPlaying = false;
            if (note != null)
            {
                // Not for every time: it is let go after every minute of quiet.
                uncleanCloses++;
                if (uncleanCloses == 1 || uncleanCloses == 10 || uncleanCloses == 100)
                {
                    Detail?.Invoke("Sound: " + note + ((uncleanCloses > 1) ? " (" + uncleanCloses.ToString(CultureInfo.InvariantCulture) + " times so far)" : "") + ".");
                }
            }
        }

        // The device open, or opened now. A device that would not open is
        // not tried again for every frame.
        private bool Ready(long now)
        {
            if (device.IsOpen)
            {
                return true;
            }
            if (problem != null && now - lastOpenTryAt < RetryOpenMs)
            {
                return false;
            }
            lastOpenTryAt = now;
            string why;
            if (!device.Open(out why))
            {
                Fault(why ?? "the sound device would not open");
                return false;
            }
            playing = false;
            shedding = false;
            playEndsAt = 0;
            return true;
        }

        // The window is shown what is wrong until the device has worked for a
        // while. The Details page is told of each fault once, and not again
        // until the device has worked since; and of the same fault not twice
        // within a minute, for a device that works for a few seconds at a
        // time: one that comes again after "works again" is said once the
        // minute is over.
        private void Fault(string why)
        {
            problem = why;
            goodSince = 0;
            if (faultsSince.Contains(why))
            {
                return;
            }
            long now = clock.NowMs;
            long before;
            if (faultSaidAt.TryGetValue(why, out before) && now - before < ReportMs)
            {
                return; // not yet: it is said when it comes again after the minute
            }
            faultsSince.Add(why);
            if (faultSaidAt.Count >= 16)
            {
                faultSaidAt.Clear(); // the sentences carry Windows' error numbers: not many, but not kept for ever
            }
            faultSaidAt[why] = now;
            worksOwed = true;
            Detail?.Invoke("Sound: the radio's sound cannot be played on this PC: " + why + ".");
        }

        // What came since the last report, in one line: how much, from where,
        // how loud the radio sent it (nobody has measured that), and what was
        // lost on the way or in the playing.
        private void Report(long now)
        {
            if (reportFrames == 0)
            {
                return;
            }
            double seconds = reportFrames * SoundFrame.Ms / 1000.0;
            string from = (reportBySource[1] == 0) ? "FM" : (reportBySource[0] == 0) ? "DMR" : "FM and DMR";
            // A quiet source is the one whose loudness matters most to know.
            double percent = reportPeak * 100.0 / short.MaxValue;
            Detail?.Invoke("Sound: " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s from the radio (" + from + "), loudest " +
                           percent.ToString((percent < 9.95) ? "0.0" : "0", CultureInfo.InvariantCulture) + "% of full scale as it came, turned " +
                           ((shaper.Gain >= 1.0) ? "up " : "down ") + Decibels(shaper.Gain) + "; " +
                           Count(reportMissing, "frame") + " lost on the way, " + Count(reportShed, "frame") + " dropped as late, " +
                           Count(reportBreaks, "break") + " in the playing" +
                           ((reportUnplayed > 0) ? "; " + Count(reportUnplayed, "frame") + " could not be played on this PC." : "."));
            reportFrames = reportMissing = reportShed = reportBreaks = reportPeak = reportUnplayed = 0;
            reportBySource[0] = reportBySource[1] = 0;
            reportedAt = now;
        }

        private static string Decibels(double gain)
        {
            double db = Math.Abs(20.0 * Math.Log10(Math.Max(gain, 1e-6)));
            return db.ToString("0", CultureInfo.InvariantCulture) + " dB";
        }

        private static string Count(int n, string what)
        {
            return (n == 0) ? "no " + what + "s" : n.ToString(CultureInfo.InvariantCulture) + " " + what + ((n == 1) ? "" : "s");
        }
    }
}
