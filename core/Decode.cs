// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Decode Channel: what is being sent on the radio's channel, found out by
// trying everything at once. On the link's thread.
//
// Most of it is done from the radio's sound on FM. The radio decodes packet,
// DTMF and Morse all the time; SSTV pictures and weather alerts are decoded
// here. DMR is the exception: the radio hears it only when it is set to it, so
// it is sent to look (DECODE dmr), for half a second, when
//   - the sound has the steps of a digital signal (SoundSniffer.cs), or
//   - it is as steady as data and nothing has made anything of it, or
//   - there is a signal and the squelch stays shut.
// A look that finds DMR stays on it. Without a signal nothing is tried.
//
// The last minute of sound is kept all the time, and what was decoded in it:
// opened just after a transmission, it is worked through first. That is not
// possible for DMR, whose sound on FM cannot be decoded.
//
// The buzz of data is not played: each signal's first sound is held back for
// up to 0.3 s, until it is known what kind it is.

using System;
using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    public enum DecodeKind
    {
        None,
        Aprs,
        Packet,       // AX.25 that is not APRS
        Dtmf,
        Morse,
        Sstv,
        Alert,        // SAME, the data before a weather alert
        Dmr,          // somebody talking
        DmrData,      // a message, a position
        Digital,      // 4,800 steps a second and not DMR; heard before the window was opened, it may have been
        Voice,        // FM
    }

    // One thing decoded. The window makes words of it.
    public sealed class DecodeItem
    {
        public DecodeKind Kind;
        public DateTime WhenUtc;
        public bool Earlier;              // before the window was opened
        public int? Dbm;
        public Ax25Frame Frame;           // Aprs, Packet
        public HeardCode Code;            // Dtmf, Morse
        public DmrCall Call;              // Dmr: a copy; given again with the same Key as its name comes, and as it ends
        public DmrPacket Message;         // DmrData
        public SameAlert Alert;
        public SstvPicture Picture;
    }

    public enum DecodeStatus
    {
        Closed,
        Opening,      // the radio has been asked, or has said not now
        Listening,    // no signal
        Signal,
        CheckingDmr,
        Stopped,      // the radio has left it (Why)
    }

    public sealed class DecodeState
    {
        public DecodeStatus Status;
        public string Why;                // why the radio would not begin, or left
        public DecodeKind Now;            // what the signal there now is; None when not known
        public bool Dmr;                  // the radio is listening on DMR
        public bool BuzzMuted;            // data is coming in and is not played
        public SstvMode PictureMode;      // a picture coming in
        public int PictureRows;
        public int[] PicturePixels;       // a copy, never changed once given
    }

    public sealed class DecodeSession
    {
        public const int KeepMs = 60000;          // the sound kept
        public const int HoldFrames = 15;         // the first sound of a signal, held back until it is known: 300 ms
        public const int FirstLookMs = 500, SecondLookMs = 900;
        public const int SignalGoneMs = 500;      // no sound and no light for this long: the next is another signal
        public const int SteadyMs = 1500;
        public const int ShutMs = 400;            // a signal with the squelch shut, for this long
        public const int AboveFloorDb = 12;
        public const int NotDmrMs = 1200;         // on DMR, a signal and no DMR for this long: back to FM
        public const int RestMs = 30000;          // on an FM channel, DMR is stayed on for this long after the last of it
        private const int RetryMs = 1000;
        private const int WorkFrames = 150;       // of the sound kept, worked through in one pass: 3 s
        private const int PictureCopyMs = 300;

        private struct Kept
        {
            public SoundFrame Frame;
            public long At;
            public bool Before;                   // from before the window was opened
        }

        private readonly IClock clock;
        private readonly Func<string, int, bool> ask;    // Connection.Decode
        private readonly Action<SoundFrame> play;
        private readonly Queue<Kept> kept = new Queue<Kept>();
        private readonly List<KeyValuePair<long, DecodeItem>> log = new List<KeyValuePair<long, DecodeItem>>();
        private long keptHz;
        private int keptZone, keptChannel;

        private readonly SoundSniffer sniffer = new SoundSniffer();
        private readonly short[] samples = new short[SoundFrame.Samples];
        private readonly Queue<Kept> work = new Queue<Kept>();      // for the decoders here
        private readonly SoundSniffer workSniffer = new SoundSniffer();
        private int workDigital;
        private long workAt = -1, silentTo;
        private bool workSaid;
        private SstvReceiver sstv;
        private SameDecoder same;
        private int pictureVersion = -1;
        private long pictureAt;
        private int[] pictureCopy;

        private readonly List<SoundFrame> held = new List<SoundFrame>();
        private bool released;                    // this signal's sound is played as it comes

        private bool wanted, on, connected;
        private bool asking;                      // an answer is awaited
        private long askedAt, retryAt;
        private string why;
        private bool stopped, noDmr;
        private int settling;                     // the radio was sent to 1 FM, 2 DMR, and its meter has not said so yet
        private RadioStatus radio;
        private RadioMeter meter;
        private bool restDmr;                     // the channel is a DMR one
        private double floor = -118;
        private long floorAt;

        private bool signal;                      // there is one
        private bool voice;                       // somebody has been talking in it
        private long signalSeen, steadySince = -1, frameAt = -1, shutSince = -1;
        private int tries;
        private bool made;                        // something has been decoded in it
        private bool looking, looked;             // a look at DMR runs; the radio has said it is on DMR
        private long lookFrom;
        private long lastDigitalAt = -1;
        private bool digitalSaid;
        private DecodeKind now;
        private long dmrAt, dmrSignalSince = -1;
        private DateTime openedUtc;

        public DecodeSession(IClock clock, Func<string, int, bool> ask, Action<SoundFrame> play)
        {
            this.clock = clock;
            this.ask = ask;
            this.play = play;
        }

        public event Action<DecodeItem> Decoded;

        public bool Open { get { return wanted; } }

        // The Mute key.
        public bool Muted { get; set; }

        // ------------------------------------------------------------------

        public void Start()
        {
            if (wanted && !stopped)
            {
                return;
            }
            long t = clock.NowMs;
            wanted = true;
            stopped = false;
            settling = 0;
            looking = looked = false;
            on = asking = false;
            why = null;
            retryAt = t;
            noDmr = false;
            openedUtc = DateTime.UtcNow;
            NewSignal(t);
            signal = false;
            work.Clear();
            workSniffer.Reset();
            workDigital = 0;
            workAt = -1;
            workSaid = false;
            pictureVersion = -1;
            pictureCopy = null;
            sstv = new SstvReceiver { On = true };
            sstv.Decoder.Finished += p =>
            {
                if (p.Rows >= Math.Max(16, p.Height / 8))   // less is not worth showing: as the Pictures page judges it
                {
                    Made(new DecodeItem { Kind = DecodeKind.Sstv, WhenUtc = p.When, Picture = p, Earlier = p.When < openedUtc });
                }
            };
            same = new SameDecoder();
            same.Heard += (text, copies) =>
            {
                DateTime when = Utc(workAt);
                SameAlert a = SameAlert.Parse(text, when);
                if (a != null)
                {
                    a.Heard = copies;
                    Made(new DecodeItem { Kind = DecodeKind.Alert, WhenUtc = when, Alert = a, Earlier = when < openedUtc });
                }
            };

            Trim(t);
            foreach (KeyValuePair<long, DecodeItem> k in log)
            {
                k.Value.Earlier = true;
                Decoded?.Invoke(k.Value);
            }
            foreach (Kept k in kept)
            {
                work.Enqueue(new Kept { Frame = k.Frame, At = k.At, Before = true });
                if (k.Frame.Source == SoundSource.Fm && t - k.At < 1000 && frameAt >= 0 && t - frameAt < SignalGoneMs)
                {
                    Samples(k.Frame);         // the transmission going on now: known at once
                    sniffer.Feed(samples, 0, samples.Length);
                }
            }
        }

        public void Stop()
        {
            if (!wanted)
            {
                return;
            }
            wanted = false;
            if (!stopped && connected)
            {
                ask(Connection.DecodeOffWord, 0);
            }
            stopped = on = asking = looking = false;
            sstv.Stop();
            sstv = null;
            same = null;
            work.Clear();
            held.Clear();
        }

        public DecodeState State()
        {
            var s = new DecodeState { Why = why };
            if (!wanted)
            {
                return s;
            }
            SstvDecoder d = sstv.Decoder;
            if (d.Receiving && d.Mode != null)
            {
                if (d.Version != pictureVersion && (pictureCopy == null || pictureCopy.Length != d.Pixels.Length || clock.NowMs - pictureAt >= PictureCopyMs))
                {
                    pictureCopy = (int[])d.Pixels.Clone();
                    pictureVersion = d.Version;
                    pictureAt = clock.NowMs;
                }
                s.PictureMode = d.Mode;
                s.PictureRows = d.RowsDone;
                s.PicturePixels = pictureCopy;
            }
            s.Dmr = on && meter != null && (meter.Decode == DecodeRadio.Dmr || meter.Decode == DecodeRadio.DmrHeard) && !looking;
            s.Status = stopped ? DecodeStatus.Stopped : !on ? DecodeStatus.Opening : looking ? DecodeStatus.CheckingDmr :
                       (signal || (meter != null && meter.Decode == DecodeRadio.DmrHeard)) ? DecodeStatus.Signal : DecodeStatus.Listening;
            if (s.Status == DecodeStatus.Signal)
            {
                s.Now = (meter != null && meter.Decode == DecodeRadio.DmrHeard) ? DecodeKind.Dmr : (d.Receiving) ? DecodeKind.Sstv : same.Receiving ? DecodeKind.Alert :
                        (now != DecodeKind.None) ? now : (sniffer.Kind == SoundKind.Voice) ? DecodeKind.Voice : DecodeKind.None;
                s.BuzzMuted = !s.Dmr && Buzz();
            }
            return s;
        }

        // ------------------------------------------------------------------
        // From the link

        // Each frame of the radio's sound, whether the window is open or not.
        public void OnSound(SoundFrame frame)
        {
            long t = clock.NowMs;
            var k = new Kept { Frame = frame, At = t };
            kept.Enqueue(k);
            while (kept.Count > 0 && t - kept.Peek().At > KeepMs)
            {
                kept.Dequeue();
            }
            bool first = frameAt < 0 || t - frameAt >= SignalGoneMs;
            frameAt = t;
            if (!wanted)
            {
                return;
            }
            work.Enqueue(k);
            if (frame.Source == SoundSource.Dmr)
            {
                held.Clear();
                Play(frame);
                return;
            }
            if (!looking && (first || !signal))
            {
                NewSignal(t);
            }
            signalSeen = t;
            Samples(frame);
            sniffer.Feed(samples, 0, samples.Length);
            if (sniffer.Kind == SoundKind.Digital)
            {
                lastDigitalAt = t;
            }
            voice = voice || sniffer.Kind == SoundKind.Voice;
            steadySince = (sniffer.Kind != SoundKind.Steady) ? -1 : (steadySince < 0) ? t : steadySince;
            if (Buzz())
            {
                held.Clear();
                released = false;
                return;
            }
            if (released)
            {
                Play(frame);
                return;
            }
            held.Add(frame);
            if (sniffer.Kind == SoundKind.Voice || sniffer.Kind == SoundKind.Tone || held.Count >= HoldFrames)
            {
                released = true;
                foreach (SoundFrame f in held)
                {
                    Play(f);
                }
                held.Clear();
            }
        }

        public void OnMeter(RadioMeter m)
        {
            meter = m;
            if (m == null)
            {
                return;
            }
            long t = clock.NowMs;
            if (!m.Receiving && !m.Transmitting)
            {
                // The quietest it has been, forgotten at half a dB a second.
                double up = floor + (t - floorAt) * 0.0005;
                floor = Math.Max(-130, Math.Min(-95, Math.Min(m.Dbm, up)));
            }
            floorAt = t;
            if (!wanted)
            {
                return;
            }
            if (on && m.Decode == DecodeRadio.DmrHeard)
            {
                dmrAt = t;
                dmrSignalSince = -1;
                looking = false;
                made = true;
            }
        }

        public void OnRadio(RadioStatus r)
        {
            if (r == null)
            {
                return;
            }
            if (!on && (keptHz != r.FrequencyHz || keptZone != r.Zone || keptChannel != r.Channel))
            {
                // Another channel: what was heard before is not of this one.
                kept.Clear();
                log.Clear();
                frameAt = -1;
                keptHz = r.FrequencyHz;
                keptZone = r.Zone;
                keptChannel = r.Channel;
            }
            if (!on)
            {
                restDmr = r.Mode == "DMR";
            }
            radio = r;
        }

        // Something decoded elsewhere (the radio's packets and codes, DMR's
        // calls and messages), whether the window is open or not.
        public void OnItem(DecodeItem item)
        {
            long t = clock.NowMs;
            if (item.Call != null)
            {
                log.RemoveAll(k => k.Value.Call != null && k.Value.Call.Key == item.Call.Key);
            }
            log.Add(new KeyValuePair<long, DecodeItem>(t, item));
            Trim(t);
            if (wanted)
            {
                item.Earlier = item.WhenUtc < openedUtc;
                Made(item);
            }
        }

        public void OnAnswer(string what, string result)
        {
            if (!wanted || !asking)
            {
                return;
            }
            asking = false;
            long t = clock.NowMs;
            if (result == "ok")
            {
                if (what == Connection.DecodeOnWord)
                {
                    on = true;
                    why = null;
                    dmrAt = t;
                }
                lookFrom = t;
                settling = (what == Connection.DecodeOnWord) ? 0 : (what == Connection.DecodeDmrWord) ? 2 : 1;
                return;
            }
            if (what == Connection.DecodeOnWord)
            {
                why = result;         // a menu open, the crossband: asked again until it can
                retryAt = t + RetryMs;
            }
            else
            {
                looking = false;
                noDmr = noDmr || result == "no DMR";
                retryAt = t + RetryMs / 2;
            }
        }

        // The radio has left it by itself.
        public void OnEnded(string reason)
        {
            if (wanted)
            {
                stopped = true;
                on = asking = looking = false;
                why = reason;
            }
        }

        // ------------------------------------------------------------------

        // Each pass of the link's thread.
        public void Tick(bool isConnected)
        {
            long t = clock.NowMs;
            if (!isConnected)
            {
                if (connected && on)
                {
                    on = asking = looking = false;    // the radio ends it with the link: begun again when it is back
                }
                connected = false;
                asking = false;
                meter = null;
                return;
            }
            connected = true;
            if (!wanted)
            {
                return;
            }
            Work();
            if (stopped)
            {
                return;
            }
            if (!on)
            {
                if (!asking && t >= retryAt && radio != null && radio.KnowsDecode)
                {
                    Ask(Connection.DecodeOnWord, 0, t);
                }
                return;
            }
            if (meter == null || asking)
            {
                return;
            }
            if (meter.Decode == DecodeRadio.Off)
            {
                if (t - lookFrom > 3000)
                {
                    on = false;       // it has started again, or its word was lost
                    retryAt = t;
                }
                return;
            }
            if (settling != 0)
            {
                if ((meter.Decode != DecodeRadio.Fm) != (settling == 2) && t - lookFrom < 1000)
                {
                    return;
                }
                settling = 0;
            }
            if (meter.Decode == DecodeRadio.Fm)
            {
                TickFm(t);
            }
            else
            {
                TickDmr(t);
            }
        }

        private void TickFm(long t)
        {
            if (looking)
            {
                if (looked || t - lookFrom > SecondLookMs + 600)
                {
                    looking = looked = false;         // it has looked, and is back
                    signalSeen = frameAt = t;         // the signal has not been listened to meanwhile: it is the same one
                    sniffer.Reset();
                    held.Clear();
                }
                return;
            }

            bool strong = meter.Dbm >= floor + AboveFloorDb;
            bool open = frameAt >= 0 && t - frameAt < 200;
            shutSince = (strong && !open && !meter.Receiving) ? ((shutSince < 0) ? t : shutSince) : -1;
            bool shut = shutSince >= 0 && t - shutSince >= ShutMs;
            if (open || meter.Receiving || shut)
            {
                if (!signal)
                {
                    NewSignal(t);
                }
                signalSeen = t;
            }
            else if (signal && t - signalSeen >= SignalGoneMs)
            {
                signal = false;
                sniffer.Reset();
                held.Clear();
            }

            if (signal && !noDmr && t >= retryAt)
            {
                bool digital = sniffer.Kind == SoundKind.Digital && open;
                bool steady = open && steadySince >= 0 && t - steadySince >= SteadyMs && !voice && !made;
                bool receiving = sstv.Decoder.Receiving || same.Receiving;
                if (!receiving && ((digital && tries < 2) || ((steady || shut) && tries == 0)))
                {
                    tries++;
                    looking = true;
                    looked = false;
                    Ask(Connection.DecodeDmrWord, (tries == 1) ? FirstLookMs : SecondLookMs, t);
                    if (!asking)
                    {
                        looking = false;
                    }
                    return;
                }
                if (digital && tries >= 2 && !digitalSaid)
                {
                    digitalSaid = true;
                    Made(new DecodeItem { Kind = DecodeKind.Digital, WhenUtc = DateTime.UtcNow });
                }
            }
            if (tries > 0 && lastDigitalAt >= 0 && t - lastDigitalAt > 5000 && sniffer.Kind != SoundKind.Digital && open)
            {
                tries = 0;                            // a squelch always open: the next digital signal is looked at too
                digitalSaid = false;
                lastDigitalAt = -1;
                if (now == DecodeKind.Digital)
                {
                    now = DecodeKind.None;
                }
            }

            if (!signal && restDmr && !noDmr && t - signalSeen >= 2000 && t >= retryAt)
            {
                Ask(Connection.DecodeDmrWord, 0, t);  // a DMR channel, and FM has gone: where it belongs
                dmrAt = t;
            }
        }

        private void TickDmr(long t)
        {
            if (looking)
            {
                looked = true;
                return;
            }
            signal = false;
            if (meter.Decode == DecodeRadio.DmrHeard)
            {
                return;
            }
            bool strong = meter.Dbm >= floor + AboveFloorDb;
            dmrSignalSince = strong ? ((dmrSignalSince < 0) ? t : dmrSignalSince) : -1;
            bool other = dmrSignalSince >= 0 && t - dmrSignalSince >= NotDmrMs && t - dmrAt >= NotDmrMs;
            if (t >= retryAt && (other || (!restDmr && t - dmrAt >= RestMs)))
            {
                dmrSignalSince = -1;
                shutSince = -1;
                signalSeen = t;
                Ask(Connection.DecodeFmWord, 0, t);
                if (other)
                {
                    NewSignal(t);
                    tries = 1;                        // DMR has been listened for already
                }
            }
        }

        private void Ask(string what, int look, long t)
        {
            asking = ask(what, look);
            askedAt = lookFrom = t;
            if (!asking)
            {
                retryAt = t + RetryMs;
            }
        }

        private void NewSignal(long t)
        {
            signal = true;
            signalSeen = t;
            shutSince = steadySince = -1;
            voice = false;
            tries = 0;
            made = digitalSaid = released = false;
            lastDigitalAt = -1;
            now = DecodeKind.None;
            held.Clear();
            sniffer.Reset();
        }

        // Data, which nobody wants to listen to.
        private bool Buzz()
        {
            return sniffer.Kind == SoundKind.Data || sniffer.Kind == SoundKind.Digital || (sstv != null && sstv.Decoder.Receiving) || (same != null && same.Receiving);
        }

        private void Play(SoundFrame frame)
        {
            if (!Muted)
            {
                play(frame);
            }
        }

        private void Made(DecodeItem item)
        {
            if (!item.Earlier)
            {
                made = true;
                now = item.Kind;
            }
            Decoded?.Invoke(item);
        }

        // The decoders here, over the sound kept and then as it comes.
        private void Work()
        {
            for (int n = 0; n < WorkFrames && work.Count > 0; n++)
            {
                Kept k = work.Dequeue();
                if (k.Frame.Source != SoundSource.Fm)
                {
                    continue;
                }
                bool gap = workAt >= 0 && k.At - workAt >= SignalGoneMs;
                if (gap)
                {
                    sstv.Tick(k.At);
                    workSniffer.Reset();
                    workDigital = 0;
                    workSaid = false;
                    Silence(k.At - silentTo);
                }
                workAt = k.At;
                silentTo = k.At + SoundFrame.Ms;
                sstv.Take(k.Frame, k.At);
                Samples(k.Frame);
                same.Feed(samples, 0, samples.Length);
                if (k.Before && !workSaid)
                {
                    workSniffer.Feed(samples, 0, samples.Length);
                    workDigital = (workSniffer.Kind == SoundKind.Digital) ? workDigital + 1 : 0;
                    if (workDigital >= 15)
                    {
                        workSaid = true;
                        Made(new DecodeItem { Kind = DecodeKind.Digital, WhenUtc = Utc(k.At), Earlier = true });
                    }
                }
            }
            if (work.Count == 0)
            {
                sstv.Tick(clock.NowMs);
                long t = clock.NowMs;
                if (workAt >= 0 && t - workAt >= SignalGoneMs && t - workAt < 8000 && t - silentTo >= 100)
                {
                    Silence(t - silentTo);
                    silentTo = t;
                }
            }
        }

        // The alert decoder's time goes by with the squelch shut too: an alert
        // heard once is given at last.
        private void Silence(long ms)
        {
            Array.Clear(samples, 0, samples.Length);
            for (long i = 0; i < Math.Min(ms, 6000) / SoundFrame.Ms; i++) // six seconds: past the decoder's patience
            {
                same.Feed(samples, 0, samples.Length);
            }
        }

        private void Samples(SoundFrame frame)
        {
            for (int i = 0; i < SoundFrame.Samples; i++)
            {
                samples[i] = MuLaw.Decode(frame.Data[SoundFrame.HeaderSize + i]);
            }
        }

        private void Trim(long t)
        {
            log.RemoveAll(k => t - k.Key > KeepMs);
        }

        private DateTime Utc(long at)
        {
            return DateTime.UtcNow.AddMilliseconds(-Math.Max(0, clock.NowMs - at));
        }
    }
}
