// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// How long the program has been running, in milliseconds: for every "how
// long since" in the window. It never goes back and never starts again at
// zero. Environment.TickCount does, as a signed number after 24.9 days, and
// a comparison that goes wrong then stays wrong for as long again: a program
// left running in the shack would have had keys that did nothing for the
// rest of the month.

using System.Diagnostics;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // The same clock, for the parts of the core that count time.
    internal sealed class WindowClock : IClock
    {
        public long NowMs { get { return Clock.Now; } }
    }

    internal static class Clock
    {
        private static readonly Stopwatch watch = Stopwatch.StartNew();

        // A time before anything happened: "since then" is always long.
        public const long LongAgo = -1000000000000L;

        public static long Now { get { return watch.ElapsedMilliseconds; } }
    }
}
