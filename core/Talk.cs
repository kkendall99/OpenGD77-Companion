// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Talking on the radio from this PC: the PTT key at the right of the radio's
// panel, docs/development.md 4.8.
//
// While the key is held the radio is keyed (PTT on) and this PC's sound goes
// to it as frames of their own (KISS command 8), the same shape as the
// radio's sound coming the other way: a number, a kind, 160 samples of 20 ms
// at 8000 a second, a byte each, mu-law. The radio plays them into its
// transmitter (pcTx.c) and unkeys when PTT off has come and what it had has
// played. The sound is a microphone (app/MicIn.cs) or a sound file chosen in
// Settings, from its start.
//
// None of this knows about Windows:
//
//   TalkFrame    one frame as it goes.
//   Resampler    any rate down to 8000 a second, its treble taken off first
//                so that it does not fold back as whistles.
//   TalkFile     a WAV file's samples, any of the usual forms, made ready:
//                one channel, 8000 a second, its loudest moment at full scale.
//   TalkLevel    how loud it goes on the air. A file is set once, by its
//                loudest moment; a microphone is followed as it goes: turned
//                down quickly when a word is too loud, up again slowly, never
//                on silence, so that a pause is not made into hiss, and
//                always gliding, never in steps.
//   Talker       the key: asks the radio, keeps what is said meanwhile, sends
//                it, lets go, and says in a sentence why the radio would not
//                or stopped.

using System;
using System.Collections.Generic;
using System.Text;

namespace OpenGD77Companion.Core
{
    public static class TalkFrame
    {
        public const int Samples = SoundFrame.Samples;   // 20 ms
        public const int HeaderSize = 2;
        public const byte KindMuLaw = 0;

        // The frame's bytes, without the KISS command: its number (0 to 255,
        // one more each frame), the kind, the samples.
        public static byte[] Build(int number, short[] samples)
        {
            var f = new byte[HeaderSize + Samples];
            f[0] = (byte)number;
            f[1] = KindMuLaw;
            for (int i = 0; i < Samples; i++)
            {
                f[HeaderSize + i] = MuLaw.Encode((i < samples.Length) ? samples[i] : 0);
            }
            return f;
        }
    }

    // ----------------------------------------------------------------------

    // From inRate to 8000 samples a second. Each sample made is a weighted sum
    // of the samples around its moment: a low-pass at 3.6 kHz, windowed, its
    // weights read from a table made once. Samples may be given a block at a
    // time; those that came last wait until enough has come after them.
    public sealed class Resampler
    {
        public const int OutRate = SoundFrame.Rate;
        private const int Phases = 128;     // table points per input sample
        private const int Crossings = 8;    // the filter's reach, in zero crossings each side

        private readonly double step;       // input samples per output sample
        private readonly int half;          // the filter's reach each side, in input samples
        private readonly float[] table;
        private readonly List<float> held = new List<float>();
        private double next;                // where the next output sample falls, in held

        public Resampler(int inRate)
        {
            if (inRate <= 0)
            {
                throw new ArgumentOutOfRangeException("inRate");
            }
            step = inRate / (double)OutRate;
            if (inRate == OutRate)
            {
                return;
            }
            double fc = Math.Min(3600.0, inRate * 0.45) / inRate;  // the cut-off, in cycles per input sample
            half = (int)Math.Ceiling(Crossings / (2.0 * fc));
            table = new float[2 * half * Phases + 2];
            for (int i = 0; i < table.Length; i++)
            {
                double x = i / (double)Phases - half;
                double t = 2.0 * fc * x;
                double sinc = (Math.Abs(t) < 1e-9) ? 1.0 : Math.Sin(Math.PI * t) / (Math.PI * t);
                double w = (Math.Abs(x) >= half) ? 0.0 : 0.42 + 0.5 * Math.Cos(Math.PI * x / half) + 0.08 * Math.Cos(2.0 * Math.PI * x / half);
                table[i] = (float)(2.0 * fc * sinc * w);
            }
        }

        public void Push(float[] input, int count, List<float> output)
        {
            if (table == null)
            {
                for (int i = 0; i < count; i++)
                {
                    output.Add(input[i]);
                }
                return;
            }
            for (int i = 0; i < count; i++)
            {
                held.Add(input[i]);
            }
            Run(output);
        }

        // The end: what was waiting for samples after it is made, as if silence followed.
        public void Finish(List<float> output)
        {
            if (table == null)
            {
                return;
            }
            for (int i = 0; i < half + 1; i++)
            {
                held.Add(0f);
            }
            Run(output);
            held.Clear();
            next = 0;
        }

        private void Run(List<float> output)
        {
            while ((int)Math.Floor(next) + half < held.Count)
            {
                int centre = (int)Math.Floor(next);
                double frac = next - centre;
                float sum = 0f;
                for (int k = 1 - half; k <= half; k++)
                {
                    int i = centre + k;
                    if (i < 0)
                    {
                        continue; // before the first sample: silence
                    }
                    double at = (k - frac + half) * Phases;
                    int ti = (int)at;
                    float w = table[ti] + (table[ti + 1] - table[ti]) * (float)(at - ti);
                    sum += held[i] * w;
                }
                output.Add(sum);
                next += step;
            }
            int drop = (int)Math.Floor(next) - half;
            if (drop > 0)
            {
                held.RemoveRange(0, drop);
                next -= drop;
            }
        }
    }

    // ----------------------------------------------------------------------

    public static class TalkFile
    {
        public const int LongestSeconds = 15 * 60; // longer is refused: the radio's time-out timer would end it long before

        // A file's samples made ready to send: one channel at 8000 a second,
        // the loudest at full scale. Null, and problem says why, when there is
        // nothing to send.
        public static float[] Prepare(float[] mono, int rate, out string problem)
        {
            problem = null;
            if (mono == null || mono.Length == 0 || rate <= 0)
            {
                problem = "it holds no sound";
                return null;
            }
            if (mono.Length / (double)rate > LongestSeconds)
            {
                problem = "it is longer than " + (LongestSeconds / 60) + " minutes";
                return null;
            }
            var output = new List<float>(mono.Length / Math.Max(1, rate / Resampler.OutRate) + 16);
            var r = new Resampler(rate);
            r.Push(mono, mono.Length, output);
            r.Finish(output);
            float[] s = output.ToArray();

            // The middle taken out, and the loudest moment made full scale.
            double mean = 0;
            foreach (float v in s)
            {
                mean += v;
            }
            mean /= Math.Max(1, s.Length);
            float peak = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                s[i] -= (float)mean;
                peak = Math.Max(peak, Math.Abs(s[i]));
            }
            if (peak < 1e-4f)
            {
                problem = "it is silent";
                return null;
            }
            for (int i = 0; i < s.Length; i++)
            {
                s[i] /= peak;
            }
            return s;
        }

        // The samples of a WAV file, one channel (the channels mixed), at the
        // file's own rate. PCM of 8, 16, 24 or 32 bits, or floating point, as
        // Windows and every sound editor write them. Null, and problem says
        // why, for anything else.
        public static float[] ReadWav(byte[] b, out int rate, out string problem)
        {
            rate = 0;
            problem = null;
            if (b == null || b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE")
            {
                problem = "it is not a WAV file";
                return null;
            }
            int format = 0, channels = 0, bits = 0, align = 0;
            int at = 12;
            while (at + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, at, 4);
                long size = BitConverter.ToUInt32(b, at + 4);
                int body = at + 8;
                if (id == "fmt " && size >= 16 && body + 16 <= b.Length)
                {
                    format = BitConverter.ToUInt16(b, body);
                    channels = BitConverter.ToUInt16(b, body + 2);
                    rate = BitConverter.ToInt32(b, body + 4);
                    align = BitConverter.ToUInt16(b, body + 12);
                    bits = BitConverter.ToUInt16(b, body + 14);
                    if (format == 0xFFFE && size >= 40 && body + 26 <= b.Length)
                    {
                        format = BitConverter.ToUInt16(b, body + 24); // the sub-format GUID starts with the plain format's number
                    }
                }
                else if (id == "data")
                {
                    if (channels <= 0 || rate <= 0 || align <= 0)
                    {
                        problem = "its sound comes before it says what form the sound is in";
                        return null;
                    }
                    bool pcm = format == 1 && (bits == 8 || bits == 16 || bits == 24 || bits == 32);
                    bool real = format == 3 && (bits == 32 || bits == 64);
                    if (!pcm && !real)
                    {
                        problem = "its sound is in a form this program does not read (format " + format + ", " + bits + " bits); save it as ordinary 16-bit WAV, or as MP3";
                        return null;
                    }
                    int width = bits / 8;
                    if (align < width * channels)
                    {
                        problem = "it says the wrong size for its samples";
                        return null;
                    }
                    long room = b.Length - body;
                    long bytes = (size == 0 || size > room) ? room : size; // a file written as it was recorded may not say
                    int count = (int)(bytes / align);
                    var mono = new float[count];
                    for (int i = 0; i < count; i++)
                    {
                        float sum = 0f;
                        int p = body + i * align;
                        for (int c = 0; c < channels; c++, p += width)
                        {
                            sum += Sample(b, p, bits, real);
                        }
                        mono[i] = sum / channels;
                    }
                    return mono;
                }
                if (size > int.MaxValue - body)
                {
                    break;
                }
                at = body + (int)size + (int)(size & 1);
            }
            problem = "it holds no sound";
            return null;
        }

        private static float Sample(byte[] b, int p, int bits, bool real)
        {
            if (real)
            {
                return (bits == 32) ? BitConverter.ToSingle(b, p) : (float)BitConverter.ToDouble(b, p);
            }
            switch (bits)
            {
                case 8:
                    return (b[p] - 128) / 128f;
                case 16:
                    return BitConverter.ToInt16(b, p) / 32768f;
                case 24:
                    return ((b[p] << 8 | b[p + 1] << 16 | b[p + 2] << 24) >> 8) / 8388608f;
                default:
                    return BitConverter.ToInt32(b, p) / 2147483648f;
            }
        }
    }

    // ----------------------------------------------------------------------

    public sealed class TalkLevel
    {
        public const float GainMost = 8f;      // a quiet microphone is raised this much at most
        public const float GainLeast = 0.05f;
        public const float Rise = 1.02f;       // a frame: about 8.6 dB a second
        public const float Silence = 0.01f;    // quieter than this (-40 dB) is a pause or the room: not raised
        public const int FallSamples = 16;     // a gain coming down gets there in 2 ms
        private const float DcPole = 0.985f;   // the microphone's DC taken out: a high-pass at about 20 Hz

        private float gain = 3f;               // kept from one press to the next: the same voice, the same microphone
        private bool fixedLevel;
        private float dcIn, dcOut;             // the high-pass's last input and output

        // The loudest a sample is let be, as a share of full scale: the level
        // set in Settings.
        public float Target { get; set; } = 0.5f;

        // The last frame's loudest sample, as sent, as a share of full scale.
        public float Peak { get; private set; }

        // The last frame's loudest sample as it came (a microphone's DC taken
        // out), before the gain: what the gain is worked out from, and what
        // the microphone's test shows (app/MicTest.cs).
        public float Heard { get; private set; }

        // A microphone at least this loud is brought up to the level on the
        // air (target, a share of full scale); a quieter one is not, the gain
        // being at its most.
        public static float HeardEnough(float target)
        {
            return Math.Max(0.05f, Math.Min(1f, target)) / GainMost;
        }

        public void Begin(bool file)
        {
            fixedLevel = file;
            Peak = 0f;
            Heard = 0f;
            dcIn = 0f;
            dcOut = 0f;
        }

        // A frame as it goes on the air. A file is sent at one gain, the
        // level, its loudest moment being full scale already. A microphone's
        // gain is worked out for each frame but never jumps: it glides from
        // the last frame's to this one's, down within 2 ms and up over the
        // whole frame. (The first build stepped it at every frame, fifty
        // times a second, and the user heard the microphone broken on the air
        // where a WAV file at its one gain was perfect.)
        public short[] Apply(float[] frame)
        {
            float t = Math.Max(0.05f, Math.Min(1f, Target));
            int n = frame.Length;
            var x = new float[n];
            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float v = frame[i];
                if (!fixedLevel)
                {
                    float y = v - dcIn + DcPole * dcOut;
                    dcIn = v;
                    dcOut = y;
                    v = y;
                }
                x[i] = v;
                peak = Math.Max(peak, Math.Abs(v));
            }
            Heard = peak;

            float from, to;
            if (fixedLevel)
            {
                from = to = t;
            }
            else
            {
                from = gain;
                to = gain;
                if (peak * to > t)
                {
                    to = t / peak;
                }
                else if (peak > Silence)
                {
                    to = Math.Min(to * Rise, t / peak); // up, but never past what keeps this frame at the level
                }
                to = Math.Max(GainLeast, Math.Min(GainMost, to));
                gain = to;
            }
            int span = (to < from) ? Math.Min(FallSamples, n) : n;

            var s = new short[n];
            float most = 0f;
            for (int i = 0; i < n; i++)
            {
                float g = (i < span) ? from + (to - from) * (i + 1) / span : to;
                float v = Math.Max(-1f, Math.Min(1f, x[i] * g));
                most = Math.Max(most, Math.Abs(v));
                s[i] = (short)Math.Round(v * 32767f);
            }
            Peak = most;
            return s;
        }
    }

    // ----------------------------------------------------------------------

    // Where the sound comes from: a microphone, or a file played from its start.
    public interface ITalkSource
    {
        bool IsFile { get; }

        // Ready to give sound, or false and why not.
        bool Start(out string problem);

        // Frames of 160 samples at 8000 a second, -1 to 1, ready since the last
        // call. A file's frames are timed from the first call.
        void Take(List<float[]> frames);

        // A file that has given its last frame.
        bool Ended { get; }

        void Stop();
    }

    // A file's samples (TalkFile.Prepare), given out as the clock goes, a
    // little ahead of it.
    public sealed class FileTalkSource : ITalkSource
    {
        public const int LeadMs = 100;

        private readonly float[] samples;
        private readonly IClock clock;
        private long startAt = -1;
        private int position;

        public FileTalkSource(float[] samples, IClock clock)
        {
            this.samples = samples ?? new float[0];
            this.clock = clock;
        }

        public bool IsFile { get { return true; } }
        public bool Ended { get; private set; }

        public bool Start(out string problem)
        {
            problem = null;
            startAt = -1;
            position = 0;
            Ended = false;
            return true;
        }

        public void Take(List<float[]> frames)
        {
            if (Ended)
            {
                return;
            }
            long now = clock.NowMs;
            if (startAt < 0)
            {
                startAt = now;
            }
            long due = (now - startAt + LeadMs) * Resampler.OutRate / 1000;
            while (position < samples.Length && position < due)
            {
                var f = new float[TalkFrame.Samples];
                int n = Math.Min(TalkFrame.Samples, samples.Length - position);
                Array.Copy(samples, position, f, 0, n);
                position += TalkFrame.Samples;
                frames.Add(f);
            }
            if (position >= samples.Length)
            {
                Ended = true;
            }
        }

        public void Stop()
        {
        }
    }

    // ----------------------------------------------------------------------

    // Sound arriving as it is made, from another program through the API (a
    // browser's microphone, docs/api.md): 16-bit samples at their own rate,
    // pushed in from the API's thread, given out as they came. While nothing
    // comes the radio is sent nothing, and it stops transmitting by itself
    // after a second and a half (Talker.EndText, "no sound").
    public sealed class StreamTalkSource : ITalkSource
    {
        public const int MostHeldMs = 1000;   // more waiting than this: the oldest is dropped, so that the air does not fall behind

        private readonly Resampler resampler;
        private readonly List<float> ready = new List<float>();
        private readonly List<float> made = new List<float>();
        private readonly object gate = new object();

        // rate: of the samples pushed, 8000 to 192000 a second.
        public StreamTalkSource(int rate)
        {
            resampler = (rate == Resampler.OutRate) ? null : new Resampler(rate);
        }

        public bool IsFile { get { return false; } }
        public bool Ended { get { return false; } }

        public bool Start(out string problem)
        {
            problem = null;
            return true;
        }

        // Little-endian 16-bit samples, one channel.
        public void Push(byte[] data)
        {
            if (data == null || data.Length < 2)
            {
                return;
            }
            int n = data.Length / 2;
            var f = new float[n];
            for (int i = 0; i < n; i++)
            {
                f[i] = (short)(data[2 * i] | (data[2 * i + 1] << 8)) / 32768f;
            }
            lock (gate)
            {
                if (resampler == null)
                {
                    ready.AddRange(f);
                }
                else
                {
                    made.Clear();
                    resampler.Push(f, n, made);
                    ready.AddRange(made);
                }
                int most = Resampler.OutRate * MostHeldMs / 1000;
                if (ready.Count > most)
                {
                    ready.RemoveRange(0, ready.Count - most);
                }
            }
        }

        public void Take(List<float[]> frames)
        {
            lock (gate)
            {
                int whole = ready.Count / TalkFrame.Samples;
                for (int i = 0; i < whole; i++)
                {
                    var f = new float[TalkFrame.Samples];
                    ready.CopyTo(i * TalkFrame.Samples, f, 0, TalkFrame.Samples);
                    frames.Add(f);
                }
                ready.RemoveRange(0, whole * TalkFrame.Samples);
            }
        }

        public void Stop()
        {
        }
    }

    // ----------------------------------------------------------------------

    public sealed class Talker
    {
        public const int BacklogMost = 25;   // 500 ms of the microphone kept while the radio is asked

        private enum State { Idle, Asking, Talking }

        private readonly Connection link;
        private readonly TalkLevel level = new TalkLevel();
        private readonly List<float[]> taken = new List<float[]>();
        private readonly Queue<short[]> backlog = new Queue<short[]>();
        private ITalkSource source;
        private State state;

        public Talker(Connection link)
        {
            this.link = link;
        }

        // The loudest a sample may be on the air, as a share of full scale.
        public float Level
        {
            get { return level.Target; }
            set { level.Target = value; }
        }

        // The key has taken effect: the radio is asked, or keyed.
        public bool Held { get { return state != State.Idle; } }

        // The radio is keyed for this PC, and the sound is going to it.
        public bool OnAir { get { return state == State.Talking; } }

        // How loud the last frame sent was, 0 to 1.
        public float Peak { get { return OnAir ? level.Peak : 0f; } }

        // Why the last press did not go out, or ended before it was let go,
        // in a sentence; null when there is nothing to say. Kept until the
        // next press.
        public string Problem { get; private set; }

        public void Press(ITalkSource s)
        {
            if (state != State.Idle || s == null)
            {
                return;
            }
            Problem = null;
            if (link.State != LinkPhase.Connected || link.Radio == null)
            {
                Problem = "The radio is not connected.";
                return;
            }
            if (!link.Radio.KnowsPtt)
            {
                Problem = "Talking from this PC needs firmware " + Connection.FirmwareForPtt + " on the radio.";
                return;
            }
            string why;
            if (!s.Start(out why))
            {
                Problem = why;
                return;
            }
            source = s;
            level.Begin(s.IsFile);
            backlog.Clear();
            state = State.Asking;
            link.Ptt(true);
        }

        public void Release()
        {
            if (state == State.Idle)
            {
                return;
            }
            if (state == State.Talking)
            {
                Collect(); // what was said up to the moment the key was let go
            }
            Stop();
        }

        public void Tick()
        {
            if (state == State.Idle)
            {
                return;
            }
            if (link.State != LinkPhase.Connected)
            {
                End("The link to the radio was lost: it stopped transmitting.");
                return;
            }
            if (link.PttRefusal != null)
            {
                End(RefusalText(link.PttRefusal));
                return;
            }
            if (link.PttEnded != null)
            {
                End(EndText(link.PttEnded));
                return;
            }
            if (state == State.Asking && link.PttOn)
            {
                state = State.Talking;
                while (backlog.Count > 0)
                {
                    link.SendSound(backlog.Dequeue());
                }
            }
            if (state == State.Talking || !source.IsFile)
            {
                Collect(); // a file starts when the radio is keyed, the microphone at once
            }
            if (source != null && source.Ended)
            {
                Release(); // the file has played to its end
            }
        }

        private void Collect()
        {
            taken.Clear();
            source.Take(taken);
            foreach (float[] f in taken)
            {
                short[] s = level.Apply(f);
                if (state == State.Talking)
                {
                    link.SendSound(s);
                }
                else
                {
                    backlog.Enqueue(s);
                    while (backlog.Count > BacklogMost)
                    {
                        backlog.Dequeue();
                    }
                }
            }
        }

        private void Stop()
        {
            if (source != null)
            {
                source.Stop();
                source = null;
            }
            backlog.Clear();
            state = State.Idle;
            link.Ptt(false);
        }

        private void End(string why)
        {
            Problem = why;
            Stop();
        }

        public static string RefusalText(string why)
        {
            switch (why)
            {
                case "FM only": return "The radio is on a DMR channel, and its firmware sends this PC's sound on FM channels only. Newer firmware sends it on DMR too.";
                case "decoding": return "Decode Channel is open. Close it, then press PTT again.";
                case "scanning": return "The radio is scanning. Stop the scan, then press PTT again.";
                case "RX only": return "This channel is for receiving only.";
                case "out of band": return "This channel is outside the bands the radio may transmit on.";
                case "radio busy": return "The radio is busy transmitting. Try again in a moment.";
                case "sending": return "The radio is sending a packet. Try again in a moment.";
                case "no answer": return "The radio did not answer the PTT key.";
                default: return "The radio would not transmit: " + why + ".";
            }
        }

        public static string EndText(string why)
        {
            switch (why)
            {
                case "time out": return "The time-out timer ended the transmission.";
                case "no sound": return "The radio stopped transmitting: no sound came from this PC for a second and a half.";
                case "radio": return "A key on the radio was pressed, so it stopped transmitting for this PC.";
                case "not keyed": return "The radio did not start transmitting. Close any menu open on the radio (Radio Setup keeps PTT for itself), then press PTT again.";
                case "no repeater": return "The repeater did not answer, so the radio stopped transmitting.";
                default: return "The radio stopped transmitting: " + why + ".";
            }
        }
    }
}
