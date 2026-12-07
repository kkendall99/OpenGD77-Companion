// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// How the volume knob on the radio's panel turns (app/VolumeKnob.cs): by a
// drag, by the mouse wheel and by the keys. Nothing is drawn here; it is apart
// from the knob so that it can be tested.
//
// A drag: up or to the right turns it up, down or to the left turns it down,
// one step for every Pitch pixels. Up and right are added together, so that a
// hand that drags round the top of the knob, as a knob is turned, turns it
// the way it went. Each step is a whole Pitch on from the place of the step
// before (where the button went down, for the first), in either direction: a
// hand that shakes as it presses does not turn it, and one that rests on the
// edge of a step does not flip it back and forth (each flip would be a
// change of the sound and a write of the settings).
//
// Past either end the knob stops, and the way back starts at once: a drag
// far past 10 and back turns it down a step as soon as the pointer has come
// back one Pitch, not after all the way it went past.
//
// The wheel: one notch is one step. A wheel or a touchpad that sends parts of
// a notch has them added up until they make one; turning the other way
// forgets what was added up, and so does a value set elsewhere, but not the
// same value handed back (the knob's own turn comes back to it from the
// window that way).

using System;

namespace OpenGD77Companion.Core
{
    public sealed class KnobTurn
    {
        public const int Notch = 120;   // what Windows calls one notch of the wheel

        private readonly int least;
        private readonly int most;
        private int value;
        private bool held;
        private int originX, originY;   // where the button went down
        private int stepAt;             // the drag's travel at the place of the last step
        private int wheelLeft;          // parts of a notch, not yet a step

        public KnobTurn(int least, int most)
        {
            this.least = least;
            this.most = Math.Max(least + 1, most);
            value = least;
        }

        public int Least { get { return least; } }

        public int Most { get { return most; } }

        public int Value { get { return value; } }

        // The mouse's button is down on the knob.
        public bool Held { get { return held; } }

        // A value set somewhere else (the Settings page): shown, nobody told.
        // Not while the knob is held: the hand on it decides.
        public void Follow(int shown)
        {
            if (!held && Clamp(shown) != value)
            {
                value = Clamp(shown);
                wheelLeft = 0;
            }
        }

        public void Grab(int x, int y)
        {
            held = true;
            originX = x;
            originY = y;
            stepAt = 0;
            wheelLeft = 0;
        }

        // The pointer at x, y with the button still down. True when the value
        // changed.
        public bool Drag(int x, int y, int pitch)
        {
            if (!held)
            {
                return false;
            }
            pitch = Math.Max(1, pitch);
            long travel = (long)(x - originX) - (y - originY);
            long steps = 0;
            if (travel >= stepAt + pitch)
            {
                steps = (travel - stepAt) / pitch;
            }
            else if (travel <= stepAt - pitch)
            {
                steps = -((stepAt - travel) / pitch);
            }
            if (steps == 0)
            {
                return false;
            }
            long to = value + steps;
            if (to > most || to < least)
            {
                to = Math.Max(least, Math.Min(most, to));
                stepAt = (int)travel; // at an end: the way back is a Pitch from here
            }
            else
            {
                stepAt += (int)(steps * pitch);
            }
            return Set((int)to);
        }

        public void LetGo()
        {
            held = false;
        }

        // The wheel turned by delta (Notch a notch, away from the hand is
        // more). True when the value changed.
        public bool Wheel(int delta)
        {
            if (delta == 0)
            {
                return false;
            }
            if (wheelLeft != 0 && Math.Sign(wheelLeft) != Math.Sign(delta))
            {
                wheelLeft = 0;
            }
            wheelLeft += delta;
            int steps = wheelLeft / Notch;
            wheelLeft -= steps * Notch;
            bool changed = Step(steps);
            if ((value == least && wheelLeft < 0) || (value == most && wheelLeft > 0))
            {
                wheelLeft = 0; // nothing carried towards an end it is already at
            }
            return changed;
        }

        // Turned by whole steps: the keys, or the wheel. True when the value
        // changed. While the knob is held, the drag goes on from the new value.
        public bool Step(int by)
        {
            if (by == 0)
            {
                return false;
            }
            return Set(Clamp((int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, (long)value + by))));
        }

        // Where the knob's pointer stands for a value: degrees clockwise from
        // straight up, from -135 at the least to 135 at the most, as on a
        // radio's knob.
        public static float Angle(int value, int least, int most)
        {
            most = Math.Max(least + 1, most);
            value = Math.Max(least, Math.Min(most, value));
            return -135f + 270f * (value - least) / (most - least);
        }

        private bool Set(int to)
        {
            if (to == value)
            {
                return false;
            }
            value = to;
            return true;
        }

        private int Clamp(int v)
        {
            return Math.Max(least, Math.Min(most, v));
        }
    }
}
