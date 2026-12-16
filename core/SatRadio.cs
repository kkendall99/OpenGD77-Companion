// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What the radio is set to for a satellite, with no window in it: which of a
// satellite's frequency pairs, the Doppler-corrected receive and transmit
// frequencies for a moment of a pass, and when the radio has to be set again
// because the shift has moved on; the path an APRS packet through it
// carries, and whether a packet heard came through it.
//
// The shift is the firmware's own rule (satellite.c): frequency x range rate
// / the speed of light, taken off the receive frequency and added to the
// transmit frequency, so that the satellite hears its nominal frequency.
//
// The radio is set again when the shift has moved a step on the higher of
// the two frequencies, and then set half a step ahead of the satellite, so
// that it is never more than half a step off. The range rate only ever rises
// through a pass, which is what "ahead" rests on.
//
// The step is 500 Hz with firmware that has TRACK (link version 17), which
// moves the VFO and nothing else: the step of the radio's own satellite
// screen. Older firmware is set with TUNE, which starts its VFO screen again
// each time, so its step is 2.5 kHz.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public static class SatRadio
    {
        public const int Voice = 0, Aprs = 1, Other = 2;
        public static readonly string[] PairNames = { "Voice", "APRS", "Other" };

        // The radio is set again when the shift has moved this far: with
        // TUNE, and with TRACK.
        public const long StepHz = 2500;
        public const long FineStepHz = 500;

        // With TRACK the radio counts itself as kept on a satellite for 15
        // seconds after each one (its Channel Watch stands down meanwhile),
        // so one is sent at least this often, with the same figures when
        // nothing has moved enough.
        public const int RepeatMs = 5000;

        // A satellite's arm tone is sent for this long, without sound: two
        // seconds are asked for, and the radio takes a moment to key.
        public const int ArmMs = 2500;

        // A satellite with Alarm ticked is told of this long before it rises.
        public const int TellSeconds = 60;

        public static long Step(bool fine)
        {
            return fine ? FineStepHz : StepHz;
        }

        // After the satellite has set the radio goes back to where it was.
        public const int BackAfterSeconds = 30;

        public static bool Has(SatelliteEntry s, int pair)
        {
            return (pair == Voice) ? s.HasVoice : (pair == Aprs) ? s.HasAprs : (pair == Other) && s.HasOther;
        }

        // The pair to use: the one wanted when the satellite has it, else the
        // first it has; -1 for a satellite with no frequencies.
        public static int PairFor(SatelliteEntry s, int wanted)
        {
            if (wanted >= Voice && wanted <= Other && Has(s, wanted))
            {
                return wanted;
            }
            return s.HasVoice ? Voice : s.HasAprs ? Aprs : s.HasOther ? Other : -1;
        }

        // A pair's nominal frequencies in Hz, and the tone sent with it in
        // tenths of a hertz (the voice pair alone has one).
        public static void Nominal(SatelliteEntry s, int pair, out long down, out long up, out int tone)
        {
            down = (pair == Voice) ? s.VoiceDown : (pair == Aprs) ? s.AprsDown : (pair == Other) ? s.OtherDown : 0;
            up = (pair == Voice) ? s.VoiceUp : (pair == Aprs) ? s.AprsUp : (pair == Other) ? s.OtherUp : 0;
            tone = (pair == Voice) ? s.Tone : 0;
        }

        // The moment of a pass the radio is set for: before it rises, the
        // moment it rises (the radio waits where the satellite will first be
        // heard); after it has set, the moment it set.
        public static DateTime Moment(SatPass pass, DateTime utc)
        {
            return (utc < pass.Rise) ? pass.Rise : (utc > pass.Set) ? pass.Set : utc;
        }

        // The frequencies for a range rate (km/s, positive while it goes
        // away), as the radio counts them: in tens of hertz. A pair with one
        // frequency receives and transmits on it.
        public static void Frequencies(long down, long up, double rangeRate, out long rxHz, out long txHz)
        {
            rxHz = Tens(Doppler.Receive(down, rangeRate));
            txHz = Tens(Doppler.Transmit(up, rangeRate));
            if (rxHz == 0)
            {
                rxHz = txHz;
            }
            if (txHz == 0)
            {
                txHz = rxHz;
            }
        }

        // How far the shift has moved, on the higher of the pair's two
        // frequencies, since the radio was set for the range rate setFor.
        public static long Moved(long down, long up, double setFor, double rangeRate)
        {
            return Doppler.Shift(Math.Max(down, up), rangeRate - setFor);
        }

        // Whether the radio, set for the range rate setFor, is to be set
        // again: the satellite has got half a step past where the radio is.
        // (Or the radio is a whole step ahead of it, which following a pass
        // never brings about.)
        public static bool IsOff(long down, long up, double setFor, double rangeRate)
        {
            return IsOff(down, up, setFor, rangeRate, StepHz);
        }

        public static bool IsOff(long down, long up, double setFor, double rangeRate, long step)
        {
            long moved = Moved(down, up, setFor, rangeRate);
            return moved >= step / 2 || moved < -step;
        }

        // The range rate to set the radio for when it is set again: half a
        // step ahead of the satellite. The satellite then comes to the
        // radio's frequency, passes it, and is half a step past it when the
        // radio is next set: a step between two settings, half a step off
        // at the most.
        public static double Next(long down, long up, double setFor, double rangeRate)
        {
            return Next(down, up, setFor, rangeRate, StepHz);
        }

        public static double Next(long down, long up, double setFor, double rangeRate, long step)
        {
            long top = Math.Max(down, up);
            if (top <= 0 || Moved(down, up, setFor, rangeRate) < step / 2)
            {
                return rangeRate;
            }
            return rangeRate + (step / 2.0) * Doppler.LightKmPerSecond / top;
        }

        // The path a packet through the satellite carries: the one given in
        // My satellites, else ARISS, which the ISS and the other 145.825 MHz
        // digipeaters answer to. Nothing after it: no station on the ground
        // should repeat what came down from a satellite.
        public const string DefaultPath = "ARISS";

        public static string Path(SatelliteEntry s)
        {
            string path = (s == null) ? "" : (s.AprsPath ?? "").Trim().ToUpperInvariant();
            return (path.Length > 0) ? path : DefaultPath;
        }

        // The names a satellite repeats under: its callsigns (RS0ISS NA1SS)
        // and the entries of its path (ARISS).
        public static List<string> Names(SatelliteEntry s)
        {
            var names = new List<string>();
            if (s == null)
            {
                return names;
            }
            foreach (string word in ((s.AprsCalls ?? "") + " " + Path(s)).Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = word.Trim().ToUpperInvariant();
                if (name.Length > 0 && !names.Contains(name))
                {
                    names.Add(name);
                }
            }
            return names;
        }

        // The digipeater of the satellite's that repeated a packet heard, as
        // the packet names it ("RS0ISS"); null when it did not come through
        // the satellite. A name without an SSID stands for every SSID of it.
        public static string Through(Ax25Frame frame, SatelliteEntry s)
        {
            if (frame == null || s == null)
            {
                return null;
            }
            List<string> names = Names(s);
            foreach (Ax25Address a in frame.Path)
            {
                if (a.Repeated && (names.Contains(a.ToString().ToUpperInvariant()) || names.Contains(a.Call.ToUpperInvariant())))
                {
                    return a.ToString();
                }
            }
            return null;
        }

        // Whether a packet is the satellite's own: sent by one of its callsigns.
        public static bool IsFrom(Ax25Frame frame, SatelliteEntry s)
        {
            if (frame == null || frame.Source == null || s == null)
            {
                return false;
            }
            List<string> names = Names(s);
            return names.Contains(frame.Source.ToString().ToUpperInvariant()) || names.Contains(frame.Source.Call.ToUpperInvariant());
        }

        // A tone as the link says it: "670" for 67.0 Hz, "0" for none.
        public static string ToneText(int tenths)
        {
            return (tenths > 0) ? tenths.ToString(CultureInfo.InvariantCulture) : "0";
        }

        private static long Tens(long hz)
        {
            return (hz <= 0) ? 0 : (long)Math.Round(hz / 10.0, MidpointRounding.AwayFromZero) * 10;
        }
    }
}
