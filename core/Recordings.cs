// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Audio page's recorder: every time the radio's squelch opens, what it
// hears is kept as a sound file (docs/development.md, 7.3, version 1.10).
//
// The radio sends its sound only while its speaker is on for the receiver
// (FM: the squelch is open, and the tone is right on a channel with a tone
// squelch) or a DMR call plays (4.7). So a stretch of frames is one opening
// of the squelch: it begins with the first frame and ends when none has come
// for BreakMs (frames that come after that are the next recording) or, with
// nothing after, for EndAfterMs. The radio numbers the frames it makes, so a
// gap with no frames missing is the squelch closing, not sound lost on the
// way; and a gap whose frames then arrive in a bunch and catch up was sound
// held up on the way, and stays one recording. On DMR each caller is a
// recording of their own (the radio's CALL, link version 14): two stations
// who follow each other without a pause are two recordings, each with its
// caller. Three things here, none of which knows about Windows:
//
//   SoundRecorder  frames to recordings, on the link's thread. While Hold is
//                  on it takes the frames with recording off too, so that the
//                  deck's SAVE TRANSMISSION can keep the one going now, or the
//                  one just heard, whatever the Shortest and Skip APRS
//                  choices would have done with it. Each is shaped
//                  as the Listen key plays it (SoundShaper: the tone squelch's
//                  hum taken off, the loudness levelled), at full volume, and
//                  written as a plain WAV file: 8000 samples a second, 16
//                  bits, one channel, which every PC plays.
//   RecordingList  the recordings kept, oldest first, in Recordings\ in the
//                  data folder with recordings.txt saying what each one is.
//                  On the window's thread.
//   ClipPlayer     one recording played through the PC's sound device, on the
//                  link's thread like the Listen key's sound.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class Recording
    {
        public string File = "";        // its name in the Recordings folder
        public DateTime StartUtc;
        public string Channel = "";     // the channel's name as the radio said it, or VFO A / VFO B
        public long FrequencyHz;
        public string Mode = "";        // FMW, FMN or DMR
        public int Ms;                  // how long
        public int CallerId;            // on DMR, who was talking (the radio's CALL); 0 when not known
        public int CallerTo;            // the talk group, or the ID a private call was for
        public bool CallerPrivate;
        public string CallerName = "";  // the radio's name for the caller; "" when it had only the number

        public bool HasCaller { get { return CallerId > 0; } }

        // Takes the caller of a DMR call.
        public void SetCaller(DmrTalker talker)
        {
            CallerId = talker.Id;
            CallerTo = talker.To;
            CallerPrivate = talker.Private;
            CallerName = talker.Name;
        }

        public bool IsCaller(DmrTalker talker)
        {
            return talker != null && talker.Id == CallerId && talker.To == CallerTo && talker.Private == CallerPrivate;
        }

        // "0:07", "12:40", "1:02:03".
        public static string LengthText(int ms)
        {
            int s = (Math.Max(0, ms) + 500) / 1000;
            if (s >= 3600)
            {
                return (s / 3600).ToString(CultureInfo.InvariantCulture) + ":" + (s / 60 % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
            }
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        // "144.390", "462.5625": three places, four when the fourth is needed.
        public static string FrequencyText(long hz)
        {
            if (hz <= 0)
            {
                return "";
            }
            string text = (hz / 1000000.0).ToString("0.0000", CultureInfo.InvariantCulture);
            return text.EndsWith("0", StringComparison.Ordinal) ? text.Substring(0, text.Length - 1) : text;
        }
    }

    // ----------------------------------------------------------------------

    // Which recordings the Audio page lists: all of them, those of one saved
    // channel (by its name), or those made on the VFO in DMR, or in FM on VHF
    // or on UHF.
    public enum RecordingFilterKind { All, Dmr, Vhf, Uhf, Channel }

    public static class RecordingFilter
    {
        public const long UhfFromHz = 300000000;   // the MD-9600's VHF is 136-174 MHz, its UHF 400-480

        // Made on the VFO: the radio names it VFO A or VFO B.
        public static bool IsVfo(string channel)
        {
            return channel == "VFO A" || channel == "VFO B";
        }

        // DMR, VHF or UHF, for the VFO in that mode on that frequency.
        public static RecordingFilterKind ForVfo(bool dmr, long hz)
        {
            return dmr ? RecordingFilterKind.Dmr : (hz < UhfFromHz) ? RecordingFilterKind.Vhf : RecordingFilterKind.Uhf;
        }

        public static bool Matches(RecordingFilterKind kind, string channel, Recording r)
        {
            switch (kind)
            {
                case RecordingFilterKind.All:
                    return true;
                case RecordingFilterKind.Channel:
                    return string.Equals(r.Channel, channel, StringComparison.Ordinal);
                default:
                    return IsVfo(r.Channel) && ForVfo(r.Mode == "DMR", r.FrequencyHz) == kind;
            }
        }
    }

    // ----------------------------------------------------------------------

    public static class Wav
    {
        // A WAV file of 16-bit samples, one channel, 8000 a second.
        public static void Write(string path, short[] samples, int count)
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var w = new BinaryWriter(file))
            {
                int bytes = count * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + bytes);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);
                w.Write((short)1);                         // PCM
                w.Write((short)1);                         // one channel
                w.Write(SoundFrame.Rate);
                w.Write(SoundFrame.Rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(bytes);
                var buffer = new byte[bytes];
                Buffer.BlockCopy(samples, 0, buffer, 0, bytes);
                w.Write(buffer);
            }
        }

        // The same sound at four times the rate (32000 a second), for the MP3
        // encoder Windows has, which takes nothing slower. Each new sample is
        // read off a windowed sinc through its neighbours (8 each side), so the
        // sound gains no images of itself above 4 kHz.
        public const int FourTimesRate = SoundFrame.Rate * 4;

        public static short[] FourTimes(short[] samples)
        {
            const int reach = 8;
            var table = new double[4, 2 * reach];
            for (int p = 0; p < 4; p++)
            {
                for (int k = 0; k < 2 * reach; k++)
                {
                    double x = p / 4.0 - (k - reach + 1);      // from input sample n-reach+1+k to the point n+p/4
                    double t = 0.95 * x;
                    double sinc = (Math.Abs(t) < 1e-9) ? 1.0 : Math.Sin(Math.PI * t) / (Math.PI * t);
                    double w = 0.42 + 0.5 * Math.Cos(Math.PI * x / reach) + 0.08 * Math.Cos(2.0 * Math.PI * x / reach);
                    table[p, k] = 0.95 * sinc * w;
                }
            }
            var output = new short[samples.Length * 4];
            for (int n = 0; n < samples.Length; n++)
            {
                for (int p = 0; p < 4; p++)
                {
                    double sum = 0;
                    for (int k = 0; k < 2 * reach; k++)
                    {
                        int j = n - reach + 1 + k;
                        if (j >= 0 && j < samples.Length)
                        {
                            sum += samples[j] * table[p, k];
                        }
                    }
                    output[n * 4 + p] = (short)Math.Max(-32768, Math.Min(32767, Math.Round(sum)));
                }
            }
            return output;
        }

        // Several recordings as one: each after the one before, with gapMs of
        // silence between them, so that one station is not heard running
        // into the next.
        public static short[] Join(IList<short[]> parts, int gapMs)
        {
            int gap = SoundFrame.Rate * Math.Max(0, gapMs) / 1000;
            long length = 0;
            foreach (short[] p in parts)
            {
                length += p.Length;
            }
            length += (long)gap * Math.Max(0, parts.Count - 1);
            var joined = new short[length];
            long at = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                {
                    at += gap;
                }
                Array.Copy(parts[i], 0, joined, at, parts[i].Length);
                at += parts[i].Length;
            }
            return joined;
        }

        // The samples of a file Write made. Null, and problem says why, for
        // anything else: another rate, two channels, 8 bits.
        public static short[] Read(string path, out string problem)
        {
            problem = null;
            try
            {
                byte[] b = System.IO.File.ReadAllBytes(path);
                if (b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE")
                {
                    problem = "it is not a sound file";
                    return null;
                }
                bool format = false;
                int at = 12;
                while (at + 8 <= b.Length)
                {
                    string id = Encoding.ASCII.GetString(b, at, 4);
                    int size = BitConverter.ToInt32(b, at + 4);
                    int body = at + 8;
                    if (size < 0)
                    {
                        break;
                    }
                    if (id == "fmt " && size >= 16 && body + 16 <= b.Length)
                    {
                        format = BitConverter.ToInt16(b, body) == 1 && BitConverter.ToInt16(b, body + 2) == 1 &&
                                 BitConverter.ToInt32(b, body + 4) == SoundFrame.Rate && BitConverter.ToInt16(b, body + 14) == 16;
                    }
                    else if (id == "data")
                    {
                        if (!format)
                        {
                            problem = "it is not a recording this program made";
                            return null;
                        }
                        int bytes = Math.Min(size, b.Length - body) & ~1;
                        var samples = new short[bytes / 2];
                        Buffer.BlockCopy(b, body, samples, 0, bytes);
                        return samples;
                    }
                    at = body + size + (size & 1);
                }
                problem = "it holds no sound";
                return null;
            }
            catch (Exception e)
            {
                problem = e.Message;
                return null;
            }
        }
    }

    // ----------------------------------------------------------------------

    // The deck's SAVE TRANSMISSION: nothing to save, a transmission to
    // save, the one going will be kept when it ends, or one was just saved.
    public enum SaveState { None, Ready, Saving, Saved }

    public sealed class SoundRecorder
    {
        public const int EndAfterMs = 1500;        // no sound for this long and none after: the recording is ended and kept
        public const int BreakMs = 200;            // no sound for this long, none of it lost on the way: the squelch closed, and what comes next is a recording of its own
        public const int JudgeMs = 200;            // the frames after such a gap are watched this long: if they catch up, they were held up on the way and there was no gap
        public const int ShortestMs = 500;         // shorter: the squelch only clicked open, never kept
        public const int LongestMs = 10 * 60000;   // a recording this long is ended, and the next one begun
        public const int PacketMostMs = 3000;      // no longer than this, with a packet decoded in it: it was the packet
        public const int RelabelMs = 1000;         // the radio moves channel this soon after a recording began: it is the new channel's
        public const int MostLostFrames = 25;      // frames the radio or the cable lost, filled with silence up to this many
        public const int HeldForMs = 60000;        // a transmission heard and not kept can still be saved this long after it ended
        public const int SavedShownMs = 3000;      // SAVED stays on the deck this long

        // The level meter on the Audio page's deck, while a recording is made:
        // how loud the sound is as it comes from the radio, before it is
        // levelled for the file, in dB below the loudest a sample can be. It
        // moves as a VU meter does: up at once with each frame's average,
        // down at MeterFallDbPerSecond; the peak mark stays MeterHoldMs at the
        // loudest sample, then falls the same way.
        public const double MeterFloorDb = -48.0;
        public const double MeterFallDbPerSecond = 30.0;
        public const int MeterHoldMs = 1000;

        private readonly IClock clock;
        private readonly string folder;
        private readonly SoundShaper shaper = new SoundShaper { Volume = SoundShaper.VolumeMax };
        private readonly short[] frameSamples = new short[SoundFrame.Samples];
        private short[] samples = new short[SoundFrame.Rate * 30];
        private int count;
        private bool on;
        private bool going;
        private bool packet;
        private long lastFrameAt;
        private int lastNumber;
        private Recording current;
        private bool gap;              // a gap is being judged: the samples from gapAt on came after it
        private int gapAt;
        private long gapMs;            // how long no frame came
        private long gapFrameAt;       // when the first frame after it came, and its number
        private int gapNumber;
        private Recording after;       // what came after it, should it be a recording of its own
        private double meterDb = MeterFloorDb, peakDb = MeterFloorDb;
        private long meterAt, peakAt;
        private bool hold;
        private bool saveAsked;        // the one going is kept when it ends, however short
        private Recording heard;       // the last one heard, not kept: Save can still keep it
        private short[] heardSamples;
        private long heardEndedAt;
        private long savedAt = -1000000000000L; // long ago

        public SoundRecorder(string folder, IClock clock)
        {
            this.folder = folder;
            this.clock = clock;
        }

        // A recording kept, its file written.
        public event Action<Recording> Finished;
        public event Action<string> Detail;

        // Off: the recording going on is ended and kept, and frames are passed over.
        public bool On
        {
            get { return on; }
            set
            {
                if (on && !value)
                {
                    Finish();
                }
                on = value;
            }
        }

        // Frames are taken with recording off as well, so that Save has
        // something to keep. Off with recording off: what is going is let
        // go, unless Save was pressed for it.
        public bool Hold
        {
            get { return hold; }
            set
            {
                if (hold && !value && !on)
                {
                    if (saveAsked)
                    {
                        Finish();
                    }
                    Forget();
                }
                hold = value;
            }
        }

        // A short recording with an APRS packet decoded in it is not kept.
        public bool SkipPackets { get; set; } = true;

        // Shorter than this, a recording is not kept (the Audio page's
        // "Shortest to keep"); never less than ShortestMs.
        public int ShortestKeptMs { get; set; } = ShortestMs;

        public bool Soften
        {
            get { return shaper.Soften; }
            set { shaper.Soften = value; }
        }

        // The squelch is open and its sound is being taken: recorded, or
        // held for Save.
        public bool Going { get { return going; } }

        // What is going now will be kept: recording is on, or Save was pressed.
        public bool Recorded { get { return going && (on || saveAsked); } }

        // What the deck's SAVE TRANSMISSION shows: Ready only while a
        // transmission is going (the user, 20 December 2026; until then for
        // a minute after one as well).
        public SaveState SaveNow
        {
            get
            {
                if (going)
                {
                    return saveAsked ? SaveState.Saving : SaveState.Ready;
                }
                return (clock.NowMs - savedAt < SavedShownMs) ? SaveState.Saved : SaveState.None;
            }
        }

        // SAVE TRANSMISSION pressed: the transmission going now is kept when
        // it ends, however short and whatever is in it; with none going, the
        // last one heard, if it was not kept and ended less than HeldForMs ago
        // (a click that came just as it ended, or another program's: the key
        // itself is dim by then).
        public void Save()
        {
            if (going)
            {
                saveAsked = true;
                return;
            }
            if (heard != null && clock.NowMs - heardEndedAt < HeldForMs)
            {
                Write(heard, heardSamples, heardSamples.Length, true);
            }
            heard = null;
            heardSamples = null;
        }

        public int Ms { get { return (int)((long)count * 1000 / SoundFrame.Rate); } }

        // The meter's level and its peak mark now, MeterFloorDb to 0; the
        // floor while no recording is being made.
        public double LevelDb { get { return going ? Fallen(meterDb, clock.NowMs - meterAt) : MeterFloorDb; } }

        public double PeakDb { get { return going ? Fallen(peakDb, clock.NowMs - peakAt - MeterHoldMs) : MeterFloorDb; } }

        private static double Fallen(double db, long ms)
        {
            return (ms <= 0) ? db : Math.Max(MeterFloorDb, db - MeterFallDbPerSecond * ms / 1000.0);
        }

        private static double Db(double value)
        {
            return (value <= 0.0) ? MeterFloorDb : Math.Max(MeterFloorDb, Math.Min(0.0, 20.0 * Math.Log10(value / 32768.0)));
        }

        // A frame's sound, as the radio sent it, onto the meter.
        private void Measure(SoundFrame frame, long now)
        {
            double sum = 0.0;
            int peak = 0;
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                int s = MuLaw.Decode(frame.Data[SoundFrame.HeaderSize + i]);
                sum += (double)s * s;
                peak = Math.Max(peak, Math.Abs(s));
            }
            double level = Db(Math.Sqrt(sum / SoundFrame.Samples));
            double shown = Fallen(meterDb, now - meterAt);
            meterDb = Math.Max(shown, level);
            meterAt = now;
            double top = Db(peak);
            if (top >= Fallen(peakDb, now - peakAt - MeterHoldMs))
            {
                peakDb = top;
                peakAt = now;
            }
        }

        public string Channel { get { return going ? current.Channel : ""; } }

        public long FrequencyHz { get { return going ? current.FrequencyHz : 0; } }

        // A frame from the radio, where the radio is, and on DMR who is
        // talking as the radio last said it (null: nobody, or not known).
        public void Take(SoundFrame frame, RadioStatus radio, DmrTalker caller = null)
        {
            if (!(on || hold) || frame == null)
            {
                return;
            }
            long now = clock.NowMs;
            if (frame.Source != SoundSource.Dmr)
            {
                caller = null;
            }
            if (going && caller != null)
            {
                Recording latest = gap ? after : current;
                if (!latest.HasCaller || (!latest.IsCaller(caller) && (gap || Ms < RelabelMs)))
                {
                    latest.SetCaller(caller); // the caller is told a moment after their sound begins: a recording just begun, or begun at a pause, is theirs
                }
                else if (!latest.IsCaller(caller))
                {
                    Finish(); // another station: a recording of their own, from this frame
                }
                else
                {
                    latest.CallerName = caller.Name; // the name their radio sends, come a second in
                }
            }
            if (going && gap)
            {
                // How far ahead of a steady flow from the first frame after the
                // gap this one came: frames held up on the way arrive together.
                int made = (frame.Number - gapNumber) & 0xFF;
                long ahead = (long)made * SoundFrame.Ms - (now - gapFrameAt);
                if (gapMs - ahead < BreakMs)
                {
                    gap = false; // caught up: the sound went on all along
                }
                else if (now - gapFrameAt >= JudgeMs)
                {
                    Split();
                }
            }

            long hz = (radio != null) ? radio.FrequencyHz : 0;
            if (going && hz != current.FrequencyHz)
            {
                if (Ms < RelabelMs && !gap)
                {
                    // A scan that has stopped on a channel: its sound may come a
                    // moment before the radio says where it is.
                    Label(current, frame, radio);
                }
                else
                {
                    Finish();
                }
            }

            if (!going)
            {
                going = true;
                packet = false;
                count = 0;
                current = new Recording { StartUtc = DateTime.UtcNow };
                Label(current, frame, radio);
                if (caller != null)
                {
                    current.SetCaller(caller);
                }
                shaper.Start();
                meterDb = peakDb = MeterFloorDb;
                meterAt = peakAt = now;
            }
            else
            {
                int lost = (frame.Number - lastNumber - 1) & 0xFF;
                long quiet = now - lastFrameAt;
                if (lost > 0 && lost <= MostLostFrames)
                {
                    Silence(lost * SoundFrame.Samples);
                }
                else if (quiet >= BreakMs && !gap)
                {
                    // The squelch closed and opened again: another station,
                    // most likely. What comes from here is a recording of its
                    // own, unless the frames after this one catch up.
                    shaper.Paused();
                    shaper.Start();
                    gap = true;
                    gapAt = count;
                    gapMs = quiet;
                    gapFrameAt = now;
                    gapNumber = frame.Number;
                    after = new Recording { StartUtc = DateTime.UtcNow };
                    Label(after, frame, radio);
                    if (caller != null)
                    {
                        after.SetCaller(caller);
                    }
                }
            }

            Measure(frame, now);
            shaper.Shape(frame, frameSamples);
            Append(frameSamples, SoundFrame.Samples);
            lastNumber = frame.Number;
            lastFrameAt = now;
            if (Ms >= LongestMs)
            {
                Finish();
            }
        }

        // The radio decoded an APRS packet.
        public void PacketHeard()
        {
            if (going)
            {
                packet = true;
            }
        }

        // Each pass of the link's thread.
        public void Tick()
        {
            if (going && clock.NowMs - lastFrameAt >= EndAfterMs)
            {
                Finish();
            }
        }

        // What a recording made on the VFO is named in place of "VFO A": the
        // satellite the radio is kept on (the Satellites page says). Null: none.
        public volatile string VfoName;

        private void Label(Recording r, SoundFrame frame, RadioStatus radio)
        {
            string named = VfoName;
            r.FrequencyHz = (radio != null) ? radio.FrequencyHz : 0;
            r.Channel = (radio == null) ? "" : (named != null && radio.IsVfo) ? named : radio.ChannelName;
            r.Mode = (frame.Source == SoundSource.Dmr) ? "DMR" : (radio != null && radio.IsFm) ? radio.ModeText : RadioSettings.Modes[0];
        }

        private void Silence(int n)
        {
            Room(n);
            Array.Clear(samples, count, n);
            count += n;
        }

        private void Append(short[] from, int n)
        {
            Room(n);
            Array.Copy(from, 0, samples, count, n);
            count += n;
        }

        private void Room(int n)
        {
            if (count + n > samples.Length)
            {
                Array.Resize(ref samples, Math.Max(samples.Length * 2, count + n));
            }
        }

        private void Finish()
        {
            if (!going)
            {
                return;
            }
            if (gap)
            {
                Split();
            }
            shaper.Paused();
            Keep();
        }

        // The gap was the squelch closing: what came before it is kept as one
        // recording, and what came after goes on as the next.
        private void Split()
        {
            gap = false;
            int rest = count - gapAt;
            var tail = new short[rest];
            Array.Copy(samples, gapAt, tail, 0, rest);
            count = gapAt;
            Keep();
            going = true;
            packet = false;
            count = 0;
            current = after;
            after = null;
            Append(tail, rest);
        }

        // The recording is ended: its file is written if recording is on and
        // it is long enough, or Save was pressed. Otherwise it is held, for
        // Save, until the next one ends.
        private void Keep()
        {
            going = false;
            bool asked = saveAsked;
            saveAsked = false;
            int ms = Ms;
            if (ms < ShortestMs)
            {
                return; // the squelch only clicked open
            }
            current.Ms = ms;
            heard = null;
            heardSamples = null;
            if (asked || (on && ms >= ShortestKeptMs && !(packet && SkipPackets && ms <= PacketMostMs)))
            {
                Write(current, samples, count, asked);
            }
            else
            {
                heard = current;
                heardSamples = new short[count];
                Array.Copy(samples, heardSamples, count);
                heardEndedAt = clock.NowMs;
            }
            current = null;
            if (samples.Length > SoundFrame.Rate * 120)
            {
                samples = new short[SoundFrame.Rate * 30]; // a long one is not held on to
            }
        }

        // What was going is let go, kept nowhere.
        private void Forget()
        {
            going = gap = saveAsked = false;
            current = after = null;
            heard = null;
            heardSamples = null;
            shaper.Paused();
        }

        private void Write(Recording r, short[] sound, int n, bool asked)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string name = FileName(r);
                Wav.Write(Path.Combine(folder, name), sound, n);
                r.File = name;
                RecordingList.Append(folder, r); // here, not by the window: one ended as the program closes is kept too
            }
            catch (Exception e)
            {
                Detail?.Invoke("A recording could not be saved in " + folder + ": " + e.Message);
                return;
            }
            if (asked)
            {
                savedAt = clock.NowMs;
            }
            Finished?.Invoke(r);
        }

        // "2026-12-06 18-42-07 APRS.wav": the time on this PC, then the channel,
        // so that the folder reads well by itself.
        private string FileName(Recording r)
        {
            var name = new StringBuilder();
            foreach (char c in r.Channel ?? "")
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.')
                {
                    name.Append(c);
                }
            }
            string channel = name.ToString().Trim().TrimEnd('.');
            if (channel.Length > 24)
            {
                channel = channel.Substring(0, 24).Trim();
            }
            string stem = r.StartUtc.ToLocalTime().ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ((channel.Length > 0) ? " " + channel : "");
            string file = stem + ".wav";
            for (int n = 2; System.IO.File.Exists(Path.Combine(folder, file)); n++)
            {
                file = stem + " (" + n.ToString(CultureInfo.InvariantCulture) + ").wav";
            }
            return file;
        }
    }

    // ----------------------------------------------------------------------

    public sealed class RecordingList
    {
        public const string FolderName = "Recordings";
        public const string IndexName = "recordings.txt";

        // recordings.txt is written by the recorder on the link's thread and
        // by the window when one is deleted.
        private static readonly object indexGate = new object();

        private readonly List<Recording> items = new List<Recording>();   // oldest first

        public RecordingList(string dataFolder)
        {
            Folder = Path.Combine(dataFolder, FolderName);
        }

        public string Folder { get; private set; }

        public List<Recording> Items { get { return new List<Recording>(items); } }

        public int Count { get { return items.Count; } }

        public string PathOf(Recording r)
        {
            return Path.Combine(Folder, r.File);
        }

        // The list as recordings.txt has it, leaving out any whose file has
        // gone. Null, or why it could not be read.
        public string Load()
        {
            items.Clear();
            string index = Path.Combine(Folder, IndexName);
            try
            {
                string[] lines;
                lock (indexGate)
                {
                    if (!System.IO.File.Exists(index))
                    {
                        return null;
                    }
                    lines = System.IO.File.ReadAllLines(index, Encoding.UTF8);
                }
                var gone = new List<string>();
                foreach (string line in lines)
                {
                    Recording r = Parse(line);
                    if (r == null)
                    {
                        continue;
                    }
                    if (!System.IO.File.Exists(PathOf(r)))
                    {
                        gone.Add(r.File);
                        continue;
                    }
                    items.Add(r);
                }
                items.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));
                return (gone.Count > 0) ? Remove(gone) : null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // A recording the recorder has written, and already put in the file.
        public void Add(Recording r)
        {
            items.Add(r);
        }

        // Its line in recordings.txt, from the recorder.
        public static void Append(string folder, Recording r)
        {
            lock (indexGate)
            {
                System.IO.File.AppendAllText(Path.Combine(folder, IndexName), Line(r) + "\r\n", Encoding.UTF8);
            }
        }

        // The file and its line. Null, or why the file could not be deleted.
        public string Delete(Recording r)
        {
            try
            {
                string path = PathOf(r);
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }
            }
            catch (Exception e)
            {
                return e.Message;
            }
            items.Remove(r);
            return Remove(new List<string> { r.File });
        }

        // Several at once, recordings.txt written once: how many went.
        // problem: null, or why the first that stayed could not be deleted.
        public int Delete(ICollection<Recording> list, out string problem)
        {
            problem = null;
            var gone = new HashSet<string>(StringComparer.Ordinal);
            foreach (Recording r in list)
            {
                try
                {
                    string path = PathOf(r);
                    if (System.IO.File.Exists(path))
                    {
                        System.IO.File.Delete(path);
                    }
                    gone.Add(r.File);
                }
                catch (Exception e)
                {
                    problem = problem ?? e.Message;
                }
            }
            if (gone.Count > 0)
            {
                items.RemoveAll(r => gone.Contains(r.File));
                string written = Remove(new List<string>(gone));
                problem = problem ?? written;
            }
            return gone.Count;
        }

        // The lines of those files taken out of recordings.txt; the rest kept
        // as the file has them, a line the recorder has just added included.
        private string Remove(List<string> files)
        {
            try
            {
                lock (indexGate)
                {
                    string index = Path.Combine(Folder, IndexName);
                    if (!System.IO.File.Exists(index))
                    {
                        return null;
                    }
                    var names = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
                    var kept = new List<string>();
                    foreach (string line in System.IO.File.ReadAllLines(index, Encoding.UTF8))
                    {
                        int tab = line.IndexOf('\t');
                        if (line.Length > 0 && !names.Contains((tab >= 0) ? line.Substring(0, tab) : line))
                        {
                            kept.Add(line);
                        }
                    }
                    System.IO.File.WriteAllLines(index, kept.ToArray(), Encoding.UTF8);
                }
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // The file, when it began (UTC), the frequency, the mode, how long,
        // the channel's name, which may hold spaces; then, from 1.17, on DMR
        // the caller's ID, tg or pc, the talk group or ID called and the
        // radio's name for the caller, which older versions pass over.
        private static string Line(Recording r)
        {
            var f = new List<string>
            {
                r.File,
                r.StartUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                r.FrequencyHz.ToString(CultureInfo.InvariantCulture),
                r.Mode,
                r.Ms.ToString(CultureInfo.InvariantCulture),
                (r.Channel ?? "").Replace('\t', ' '),
            };
            if (r.HasCaller)
            {
                f.Add(r.CallerId.ToString(CultureInfo.InvariantCulture));
                f.Add(r.CallerPrivate ? "pc" : "tg");
                f.Add(r.CallerTo.ToString(CultureInfo.InvariantCulture));
                f.Add((r.CallerName ?? "").Replace('\t', ' '));
            }
            return string.Join("\t", f);
        }

        private static Recording Parse(string line)
        {
            string[] f = line.Split('\t');
            DateTime start;
            long hz;
            int ms;
            if (f.Length < 6 || f[0].Length == 0 || f[0].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !DateTime.TryParseExact(f[1], "yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out start) ||
                !long.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out hz) ||
                !int.TryParse(f[4], NumberStyles.None, CultureInfo.InvariantCulture, out ms))
            {
                return null;
            }
            // FM in a line written before 1.17 is FMW (RadioSettings.Modes).
            var r = new Recording { File = f[0], StartUtc = start, FrequencyHz = hz, Mode = RadioSettings.ModeWord(f[3]), Ms = ms, Channel = f[5] };
            int id, to;
            if (f.Length >= 10 && int.TryParse(f[6], NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0 && id <= DmrTalker.MaxId &&
                (f[7] == "tg" || f[7] == "pc") && int.TryParse(f[8], NumberStyles.None, CultureInfo.InvariantCulture, out to) && to > 0 && to <= DmrTalker.MaxId)
            {
                r.CallerId = id;
                r.CallerPrivate = f[7] == "pc";
                r.CallerTo = to;
                r.CallerName = f[9];
            }
            return r;
        }
    }

    // ----------------------------------------------------------------------

    public sealed class ClipPlayer
    {
        public const int AheadMs = 240;        // handed to the device ahead of what is heard
        public const int CloseAfterMs = 4000;  // the device is let go this long after the playing stopped

        private readonly ISoundDevice device;
        private readonly IClock clock;
        private readonly short[] block = new short[SoundFrame.Samples];
        private short[] clip;
        private int written;          // samples handed to the device
        private int from;             // where the sound handed over since the device was last emptied began
        private bool playing;
        private long stoppedAt;
        private int volume = SoundShaper.VolumeDefault;

        public ClipPlayer(ISoundDevice device, IClock clock)
        {
            this.device = device;
            this.clock = clock;
        }

        // The file of the recording played or paused; null when none.
        public string Key { get; private set; }

        public bool Playing { get { return playing; } }

        public int LengthMs { get { return (clip == null) ? 0 : (int)((long)clip.Length * 1000 / SoundFrame.Rate); } }

        public int PositionMs
        {
            get
            {
                if (clip == null)
                {
                    return 0;
                }
                int ms = (int)((long)written * 1000 / SoundFrame.Rate) - (playing ? device.QueuedMs : 0);
                return Math.Max((int)((long)from * 1000 / SoundFrame.Rate), Math.Min(LengthMs, ms));
            }
        }

        // Why it cannot be played; null when nothing is wrong.
        public string Problem { get; private set; }

        // The recording played to its end, with its key.
        public event Action<string> Ended;

        public int Volume
        {
            get { return volume; }
            set { volume = Math.Max(0, Math.Min(SoundShaper.VolumeMax, value)); }
        }

        public void Play(string key, short[] samples, int fromMs)
        {
            Empty();
            Key = key;
            clip = samples ?? new short[0];
            written = from = Math.Max(0, Math.Min(clip.Length, (int)((long)fromMs * SoundFrame.Rate / 1000)));
            playing = true;
            Problem = null;
        }

        // Stops where it is: Play with the same samples and PositionMs goes on.
        public void Pause()
        {
            if (!playing)
            {
                return;
            }
            int at = PositionMs;
            Empty();
            written = from = (int)((long)at * SoundFrame.Rate / 1000);
            playing = false;
            stoppedAt = clock.NowMs;
        }

        // Goes on from where Pause left it.
        public void Resume()
        {
            if (clip != null && !playing)
            {
                playing = true;
                Problem = null;
            }
        }

        public void Stop()
        {
            Empty();
            playing = false;
            clip = null;
            Key = null;
            stoppedAt = clock.NowMs;
        }

        // To that place in the recording, playing or paused.
        public void Seek(int ms)
        {
            if (clip == null)
            {
                return;
            }
            bool was = playing;
            Empty();
            written = from = Math.Max(0, Math.Min(clip.Length, (int)((long)ms * SoundFrame.Rate / 1000)));
            playing = was;
        }

        // What was handed over and not yet heard is thrown away.
        private void Empty()
        {
            if (device.IsOpen)
            {
                device.Close();
            }
        }

        public void Tick()
        {
            if (!playing)
            {
                if (device.IsOpen && clock.NowMs - stoppedAt >= CloseAfterMs)
                {
                    device.Close();
                }
                return;
            }
            string problem;
            if (!device.IsOpen && !device.Open(out problem))
            {
                Problem = problem;
                playing = false;
                stoppedAt = clock.NowMs;
                return;
            }
            double loud = (volume <= 0) ? 0.0 : Math.Pow(10.0, (volume - SoundShaper.VolumeMax) * 3.0 / 20.0);
            while (written < clip.Length && device.QueuedMs < AheadMs)
            {
                int n = Math.Min(block.Length, clip.Length - written);
                for (int i = 0; i < n; i++)
                {
                    block[i] = (short)Math.Round(clip[written + i] * loud);
                }
                if (!device.Write(block, n, out problem))
                {
                    Problem = problem;
                    Empty();
                    playing = false;
                    stoppedAt = clock.NowMs;
                    return;
                }
                written += n;
            }
            if (written >= clip.Length && device.QueuedMs <= 0)
            {
                playing = false;
                written = from = 0;   // pressed again, it plays from the start
                stoppedAt = clock.NowMs;
                Ended?.Invoke(Key);
            }
        }
    }
}
