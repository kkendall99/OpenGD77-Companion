// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The volume knob on the radio's panel (core/KnobTurn.cs): how a drag, the
// mouse wheel and the keys turn it. The knob that draws it (app/VolumeKnob.cs)
// is seen in the preview; its mouse cannot be moved on this PC.

using System;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static void KnobChecks()
        {
            const int pitch = 9;
            var knob = new KnobTurn(0, SoundShaper.VolumeMax);
            knob.Follow(8);
            Check(knob.Value == 8 && knob.Least == 0 && knob.Most == 10, "the knob starts where it was set: 8 of 0 to 10");

            // --- A drag ---
            knob.Grab(100, 100);
            Check(!knob.Drag(104, 100, pitch) && !knob.Drag(100, 96, pitch) && !knob.Drag(96, 104, pitch) && knob.Value == 8,
                  "a hand that shakes by a few pixels as it presses does not turn it");
            Check(knob.Drag(100, 91, pitch) && knob.Value == 9, "dragged up one pitch: one step up");
            Check(!knob.Drag(100, 84, pitch) && knob.Value == 9, "and not a second until a second whole pitch");
            Check(knob.Drag(100, 109, pitch) && knob.Value == 7, "dragged down past where it started: below it");
            knob.Drag(109, 100, pitch);
            Check(knob.Value == 9, "dragged to the right: up, as up does");
            knob.Drag(100 - 4 * pitch, 100, pitch);
            Check(knob.Value == 4, "and to the left: down");
            knob.Drag(100 + pitch, 100 - pitch, pitch);
            Check(knob.Value == 10, "up and to the right together, as a hand goes round the top of a knob: both count");

            knob.Drag(100, 100 - 40 * pitch, pitch);
            Check(knob.Value == 10, "far past the top: it stops at 10");
            knob.Drag(100, 100 - 39 * pitch, pitch);
            Check(knob.Value == 9, "and comes back down as soon as the pointer comes back one pitch, not after all the way past");
            knob.Drag(100, 100 + 60 * pitch, pitch);
            Check(knob.Value == 0, "far past the bottom: it stops at Off");
            knob.Drag(100, 100 + 59 * pitch, pitch);
            Check(knob.Value == 1, "and comes back up at once too");
            int flips = 0;
            for (int i = 0; i < 6; i++)
            {
                flips += knob.Drag(100, 100 + 59 * pitch + ((i % 2 == 0) ? 1 : 0), pitch) ? 1 : 0;
            }
            Check(flips == 0 && knob.Value == 1, "a hand resting on the edge of the step it just made, a pixel either way, does not flip it back and forth");
            Check(!knob.Drag(100, 100 + 59 * pitch + pitch - 1, pitch) && knob.Drag(100, 100 + 60 * pitch, pitch) && knob.Value == 0,
                  "going back takes a whole pitch from that step");
            knob.Follow(6);
            Check(knob.Value == 0, "a value set on the Settings page while the knob is held does not move it under the hand");
            knob.LetGo();
            Check(!knob.Held && !knob.Drag(100, 0, pitch) && knob.Value == 0, "let go, the pointer moving does nothing");
            knob.Follow(6);
            Check(knob.Value == 6, "and the Settings page's value is shown");
            knob.Follow(15);
            Check(knob.Value == 10, "one past the end is shown as the end");

            // A second drag counts from where it is now, not from the first.
            knob.Follow(5);
            knob.Grab(10, 10);
            knob.Drag(10, 10 - 2 * pitch, pitch);
            Check(knob.Value == 7, "a second drag counts from where the knob is: 5, two pitches up, 7");
            knob.Drag(10, 10 - 2 * pitch + 1, pitch);
            knob.Drag(10, 10 - pitch, pitch);
            Check(knob.Value == 6, "and comes back down a step a whole pitch below the last step's place");
            knob.Drag(10, 10 - 2 * pitch, pitch);
            Check(knob.Value == 7, "and up again a pitch above it");
            knob.Step(-1);
            knob.Drag(10, 10 - 3 * pitch, pitch);
            Check(knob.Value == 7, "a key pressed while it is held: the drag goes on from the new value");
            knob.LetGo();

            // --- The wheel ---
            knob.Follow(5);
            Check(knob.Wheel(KnobTurn.Notch) && knob.Value == 6, "one notch of the wheel away from the hand: one step up");
            Check(knob.Wheel(-KnobTurn.Notch) && knob.Value == 5, "one towards it: one down");
            Check(knob.Wheel(3 * KnobTurn.Notch) && knob.Value == 8, "three notches at once: three steps");
            Check(!knob.Wheel(40) && !knob.Wheel(40) && knob.Value == 8 && knob.Wheel(40) && knob.Value == 9,
                  "a wheel that sends thirds of a notch: one step for three of them");
            knob.Wheel(60);
            Check(!knob.Wheel(-60) && knob.Value == 9, "half a notch up, then half down: nothing");
            Check(knob.Wheel(-60) && knob.Value == 8, "and the half up is forgotten: one more half down is a step down");
            knob.Follow(10);
            Check(!knob.Wheel(KnobTurn.Notch) && knob.Value == 10, "at 10, up does nothing");
            knob.Wheel(KnobTurn.Notch * 2 / 3);
            Check(knob.Wheel(-KnobTurn.Notch) && knob.Value == 9, "and nothing up is kept to slow the way back");
            knob.Follow(0);
            knob.Wheel(-KnobTurn.Notch * 2 / 3);
            Check(knob.Wheel(KnobTurn.Notch) && knob.Value == 1, "nor at Off, the way up");

            // A smooth wheel: each step goes round the window and comes back
            // to the knob as the value it already has.
            knob.Follow(5);
            int turned = 0;
            for (int i = 0; i < 12; i++)
            {
                if (knob.Wheel(50))
                {
                    turned++;
                    knob.Follow(knob.Value);
                }
            }
            Check(knob.Value == 10 && turned == 5, "a smooth wheel sending a twelfth of five notches at a time, its turns handed back each time: five steps, 5 to 10");
            knob.Wheel(-60);
            knob.Follow(4);
            Check(!knob.Wheel(-60) && knob.Value == 4, "a value set elsewhere forgets the part of a notch waiting");

            // --- The keys ---
            knob.Follow(3);
            Check(knob.Step(1) && knob.Value == 4 && knob.Step(-2) && knob.Value == 2, "the keys: a step at a time");
            Check(knob.Step(int.MaxValue) && knob.Value == 10 && knob.Step(int.MinValue) && knob.Value == 0, "End and Home: to the ends, however far asked");
            Check(!knob.Step(-1) && knob.Value == 0, "at Off, down does nothing");

            // --- Where the pointer stands ---
            Check(KnobTurn.Angle(0, 0, 10) == -135f && KnobTurn.Angle(5, 0, 10) == 0f && KnobTurn.Angle(10, 0, 10) == 135f,
                  "the pointer: at Off down to the left, half way straight up, at 10 down to the right");
            Check(KnobTurn.Angle(-3, 0, 10) == -135f && KnobTurn.Angle(13, 0, 10) == 135f, "and never past its ends");
        }
    }
}
