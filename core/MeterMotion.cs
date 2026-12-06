// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// How the radio's signal meter moves on the panel in the band: a row of bars
// that jumps up with a signal and falls back, a marker left for a moment at
// the highest bar it reached, and a figure that changes no faster than it can
// be read. While the radio transmits the same row shows the power it is set
// to. Nothing is drawn here: RadioDisplay, in the window, draws what this
// says. It is here, apart from the window, so that it can be tested.

using System;

namespace OpenGD77Companion.Core
{
    public sealed class MeterMotion
    {
        // The row of bars: eighteen up to S9, two dB each, and twelve above
        // it, five dB each, to S9+60.
        public const int Bars = 30;
        public const int BarsToS9 = 18;

        public const float FallPerSecond = 34f;     // how fast the row falls back: bars a second
        public const int PeakHoldMs = 900;          // how long the marker stays at the highest bar
        public const int ReadingEveryMs = 300;      // the figure changes no faster than can be read
        private const int LongestStepMs = 250;      // a gap between steps counts as no more than this

        private float lit;              // bars lit now
        private int peakAt;
        private int steppedAt;
        private bool stepped;
        private int readingAt;
        private string picture = "";    // everything a change of which is a change of the picture

        // What the radio last said; null when it has not, or its firmware cannot.
        public RadioMeter Meter { get; private set; }

        // The marker's bar, counted from 1; 0 for none.
        public int Peak { get; private set; }

        // The figure shown, in dBm, once there is one.
        public int Reading { get; private set; }

        public bool HasReading { get; private set; }

        // Bars lit, 0 to Bars. Halves go up: Math.Round would send every
        // other one down, and the bars would step one, three, one, three dB
        // apart.
        public int LitBars { get { return (int)Math.Floor(lit + 0.5f); } }

        // How many bars a signal lights.
        public static float BarsFor(int dbm)
        {
            float bars = (dbm <= RadioMeter.S9Dbm)
                ? (dbm - RadioMeter.S0Dbm) / 2f
                : BarsToS9 + (dbm - RadioMeter.S9Dbm) / 5f;
            return Math.Max(0f, Math.Min(Bars, bars));
        }

        // And a power: 100 mW lights three, 5 W twenty, 40 W all of them.
        public static float BarsForPower(int milliwatts)
        {
            if (milliwatts <= 0)
            {
                return 0f;
            }
            double bars = Bars * Math.Log10(milliwatts / 50.0) / Math.Log10(40000 / 50.0);
            return (float)Math.Max(1.0, Math.Min(Bars, bars));
        }

        private float Target
        {
            get
            {
                if (Meter == null)
                {
                    return 0f;
                }
                return Meter.Transmitting ? BarsForPower(Meter.PowerMilliwatts) : BarsFor(Meter.Dbm);
            }
        }

        // True while the picture is still moving and Step is to be called again.
        public bool Moving
        {
            get
            {
                if (Meter == null)
                {
                    return false;
                }
                return lit > Target + 0.01f || Peak > LitBars || (!Meter.Transmitting && HasReading && Reading != Meter.Dbm);
            }
        }

        // What the radio says now, at the time tick (Environment.TickCount, in
        // milliseconds; it may wrap). True when the picture has changed.
        public bool Set(RadioMeter m, int tick)
        {
            if (ReferenceEquals(m, Meter))
            {
                return false;
            }
            bool modeChanged = (m == null) != (Meter == null) || (m != null && Meter != null && m.Transmitting != Meter.Transmitting);
            bool rested = Meter == null || !Moving;
            Meter = m;
            if (m == null)
            {
                lit = 0f;
                Peak = 0;
                HasReading = false;
                stepped = false;
            }
            else if (modeChanged)
            {
                // Receive to transmit, or back: other figures at once, and the
                // bars begin again. Left standing, the power's bars would fall
                // away as a signal that was never heard, marker and all.
                HasReading = false;
                Peak = 0;
                lit = 0f;
            }
            if (rested)
            {
                // Nothing was moving, so nobody has stepped it since: the fall
                // and the marker's wait are counted from now, not from then.
                steppedAt = tick;
                peakAt = tick;
            }
            return Step(tick);
        }

        // Moves the picture on to the time tick. True when it has changed and
        // is to be drawn again.
        public bool Step(int tick)
        {
            if (Meter == null)
            {
                return Changed();
            }

            float target = Target;
            int passed = stepped ? Math.Max(0, Math.Min(LongestStepMs, unchecked(tick - steppedAt))) : 0;
            steppedAt = tick;
            stepped = true;

            // Up at once, down slowly, as a meter's needle goes. The power is
            // a setting, not a needle: it is shown as it is.
            lit = (target >= lit || Meter.Transmitting) ? target : Math.Max(target, lit - FallPerSecond * passed / 1000f);

            int bars = LitBars;
            if (Meter.Transmitting || bars >= Peak)
            {
                Peak = Meter.Transmitting ? 0 : bars;
                peakAt = tick;
            }
            else if (Since(tick, peakAt) > PeakHoldMs && passed > 0)
            {
                Peak = Math.Max(bars, Peak - 1);
            }

            if (!Meter.Transmitting && (!HasReading || Since(tick, readingAt) >= ReadingEveryMs) && (!HasReading || Reading != Meter.Dbm))
            {
                Reading = Meter.Dbm;
                readingAt = tick;
                HasReading = true;
            }
            return Changed();
        }

        // Milliseconds from then to now, both Environment.TickCount. That
        // count turns negative after 24.9 days and a plain difference with
        // it: a signal that held steady that long would have kept its figure
        // for another 24.9. Taken as a number without a sign it is right for
        // 49.7 days, however the count stands.
        private static long Since(int now, int then)
        {
            return unchecked((uint)(now - then));
        }

        // Asked once for each step: it forgets as it answers.
        private bool Changed()
        {
            string now = (Meter == null)
                ? ""
                : (Meter.Receiving ? "r" : "") + (Meter.Transmitting ? "t" : "") + LitBars + "/" + Peak + "/" + (HasReading ? Reading.ToString() : "") + "/" + Meter.PowerMilliwatts +
                  "/" + Meter.Scan;
            if (now == picture)
            {
                return false;
            }
            picture = now;
            return true;
        }
    }
}
