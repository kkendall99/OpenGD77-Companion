// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The radio's temperature as the panel in the band shows it. The radio says
// it with every STAT (t=, link version 20): the reading of its processor's
// built-in sensor, the only one it has, in tenths of a degree Celsius, as its
// own Temperature page (Radio info) shows it. One reading is one conversion,
// a third of a degree to a step and never quite still, so what is shown is
// the mean of the last seconds, and it moves only when that mean has moved
// half a degree: a figure that flickers between two values says nothing.
//
// Hot is the firmware's own limit and no other: over 50.0 degrees Celsius the
// thermometer of the radio's Temperature page blinks, the one warning the
// firmware has. The panel's glass turns red there. Once hot it stays so until
// the radio has cooled a degree under the limit, so that the glass does not
// go from red to green and back while the radio sits at the limit.
//
// Nothing is drawn here: RadioDisplay, in the window, draws what this says.
// It is here, apart from the window, so that it can be tested.

using System;
using System.Globalization;

namespace OpenGD77Companion.Core
{
    public sealed class RadioHeat
    {
        public const int HotTenths = 500;     // TEMPERATURE_CRITICAL in the firmware's menuRadioInfos.c
        public const int CoolTenths = 490;    // hot until it is under this
        private const double MeanMs = 5000.0; // the mean's time constant
        private const double MovesBy = 5.0;   // the figure moves when the mean has: tenths
        private const int GapMs = 30000;      // after this long without a reading the next one stands alone

        private double mean;
        private double shown;
        private int notedAt;

        // The radio has said its temperature.
        public bool Known { get; private set; }

        public bool Hot { get; private set; }

        // What is shown, in tenths of a degree Celsius.
        public int Tenths { get { return (int)Math.Round(shown); } }

        // A reading, at the time tick (Environment.TickCount). True when
        // what is shown has changed.
        public bool Note(int tenths, int tick)
        {
            string before = Picture();
            int since = unchecked(tick - notedAt);
            if (!Known || since < 0 || since > GapMs)
            {
                mean = tenths;
                shown = tenths;
            }
            else
            {
                mean += (tenths - mean) * (1.0 - Math.Exp(-since / MeanMs));
                if (Math.Abs(mean - shown) >= MovesBy)
                {
                    shown = mean;
                }
            }
            Known = true;
            notedAt = tick;
            Hot = Hot ? mean >= CoolTenths : mean > HotTenths;
            return Picture() != before;
        }

        // The radio no longer says. True when something was shown.
        public bool Forget()
        {
            bool was = Known;
            Known = false;
            Hot = false;
            return was;
        }

        private string Picture()
        {
            return Known ? Tenths.ToString(CultureInfo.InvariantCulture) + (Hot ? "!" : "") : "";
        }

        // "31°C" or "88°F", in whole degrees; "" when the radio has not said.
        public string Text(bool metric)
        {
            return Known ? Degrees(Tenths, metric) : "";
        }

        public static string Degrees(int tenths, bool metric)
        {
            double value = metric ? tenths / 10.0 : tenths / 10.0 * 9.0 / 5.0 + 32.0;
            return ((int)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + (metric ? "°C" : "°F");
        }

        // The limit, as the tip says it: "50°C", "122°F".
        public static string LimitText(bool metric)
        {
            return Degrees(HotTenths, metric);
        }
    }
}
