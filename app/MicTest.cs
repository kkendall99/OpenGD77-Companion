// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The microphone's test (the Test key on the Settings card, MainForm.Talk.cs):
// the microphone chosen is listened to as PTT would listen to it, but the
// radio is asked for nothing, so nothing goes on the air. What comes of it is
// how loud the microphone is, for the bar beside the key.
//
// It has a thread of its own: Windows can take a moment to open a microphone
// (a Bluetooth headset, a second), and the window must not wait for it. The
// thread opens the microphone, looks fifty times a second at what has come,
// and lets the microphone go when it is told to stop. The window asks, at its
// own pace, for the loudest sample since it last asked.
//
// The loudness is taken where the gain on the air takes it (TalkLevel.Heard):
// at 8000 samples a second, with the microphone's DC taken out.
//
// None of it could be tried where the program is built (there is no Windows
// there): docs/development.md, 7.4.

using System;
using System.Collections.Generic;
using System.Threading;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class MicTest
    {
        // Where the sound comes from, by the microphone's name. The preview
        // puts a pretend microphone here.
        public static Func<string, ITalkSource> Open = name => new MicIn(name);

        private readonly string microphone;
        private readonly object gate = new object();
        private volatile bool stop;
        private float loudest;      // since the window last asked
        private int frames;         // since the window last asked
        private string problem;
        private bool ended;

        public MicTest(string microphone)
        {
            this.microphone = microphone;
        }

        public void Start()
        {
            var thread = new Thread(Run) { IsBackground = true, Name = "Microphone test" };
            thread.Start();
        }

        // Asks it to end; its thread lets the microphone go.
        public void Stop()
        {
            stop = true;
        }

        // How many frames of 20 ms have come since the last call (none while
        // the microphone is being opened), and the loudest sample in them, 0
        // to 1.
        public int Take(out float peak)
        {
            lock (gate)
            {
                int count = frames;
                peak = loudest;
                frames = 0;
                loudest = 0f;
                return count;
            }
        }

        // Why it could not start, or ended by itself, in a sentence; null
        // when nothing went wrong.
        public string Problem
        {
            get { lock (gate) { return problem; } }
        }

        // Its thread is done, and the microphone let go.
        public bool Ended
        {
            get { lock (gate) { return ended; } }
        }

        private void Run()
        {
            ITalkSource source = null;
            try
            {
                source = Open(microphone);
                string why;
                if (!source.Start(out why))
                {
                    lock (gate) { problem = why ?? "The microphone could not be used."; }
                    return;
                }
                var level = new TalkLevel();
                level.Begin(false);
                var taken = new List<float[]>();
                var mic = source as MicIn;
                while (!stop)
                {
                    taken.Clear();
                    source.Take(taken);
                    if (taken.Count > 0)
                    {
                        float most = 0f;
                        foreach (float[] f in taken)
                        {
                            level.Apply(f);
                            most = Math.Max(most, level.Heard);
                        }
                        lock (gate)
                        {
                            loudest = Math.Max(loudest, most);
                            frames += taken.Count;
                        }
                    }
                    if (mic != null && mic.Trouble != null)
                    {
                        lock (gate) { problem = mic.Trouble + "."; }
                        break;
                    }
                    Thread.Sleep(20);
                }
            }
            catch (Exception e)
            {
                lock (gate) { problem = "The microphone could not be used (" + e.GetType().Name + ")."; }
            }
            finally
            {
                try
                {
                    if (source != null)
                    {
                        source.Stop();
                    }
                }
                catch (Exception)
                {
                    // Windows would not let it go: nothing more to do here.
                }
                lock (gate) { ended = true; }
            }
        }
    }
}
