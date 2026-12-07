// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// This PC's sound output, for what the radio is playing (core/Sound.cs):
// 8000 samples a second, 16 bits, one channel, on whatever Windows has as
// its output (the speakers, headphones, a headset), which Windows turns into
// what that device plays.
//
// Windows' oldest sound calls (waveOut, in winmm.dll), which every Windows
// has and which need no other file beside the .exe. The sound goes over in
// small blocks, one for each frame from the radio. Windows marks a block when
// it has played it; nothing here is called by Windows, so there is no second
// thread: the link's thread hands blocks over and looks which are done.
//
// All of it runs on the link's thread. None of it could be tried where the
// program is built (there is no Windows there): docs/development.md, 7.4.
// Whatever goes wrong is a sentence for the Details page and no sound; it
// is never the end of the program. A block Windows did not give back is left
// to it (the memory is not freed) rather than taken from under it, and the
// Details page is told.

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class SoundOut : ISoundDevice
    {
        // More blocks than SoundPlayer ever has waiting (400 ms is twenty).
        private const int Blocks = 64;
        private const int BlockSamples = SoundFrame.Samples;
        private const int BlockBytes = BlockSamples * 2;

        private const uint WAVE_MAPPER = 0xFFFFFFFF;   // the output Windows would choose
        private const uint CALLBACK_NULL = 0;
        private const ushort WAVE_FORMAT_PCM = 1;
        private const int WHDR_DONE = 1;

        private const uint MMSYSERR_NOERROR = 0;
        private const uint MMSYSERR_BADDEVICEID = 2;
        private const uint MMSYSERR_ALLOCATED = 4;
        private const uint MMSYSERR_NODRIVER = 6;
        private const uint WAVERR_BADFORMAT = 32;
        private const uint WAVERR_STILLPLAYING = 33;

        public const string NoOutput = "Windows has no sound output set up: no speakers or headphones";

        // As mmsystem.h has them. The header's fields fall on the same places
        // with Windows' packing and with this one, in a 32-bit program and in
        // a 64-bit one; the format is 18 bytes there, so packed here.
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll")]
        private static extern uint waveOutGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern uint waveOutOpen(out IntPtr handle, uint device, ref WAVEFORMATEX format, IntPtr callback, IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern uint waveOutPrepareHeader(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveOutUnprepareHeader(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveOutWrite(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveOutReset(IntPtr handle);

        [DllImport("winmm.dll")]
        private static extern uint waveOutClose(IntPtr handle);

        private static readonly int HeaderSize = Marshal.SizeOf(typeof(WAVEHDR));
        private static readonly int FlagsAt = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags");

        private IntPtr handle = IntPtr.Zero;
        private IntPtr memory = IntPtr.Zero;                 // Blocks times a header and its samples
        private readonly bool[] waiting = new bool[Blocks];   // handed to Windows and not yet taken back
        private readonly int[] lengthMs = new int[Blocks];
        private string reapProblem;                           // Windows would not give a played block back

        public bool IsOpen { get { return handle != IntPtr.Zero; } }

        private IntPtr Header(int block)
        {
            return IntPtr.Add(memory, block * (HeaderSize + BlockBytes));
        }

        public bool Open(out string problem)
        {
            problem = null;
            if (handle != IntPtr.Zero)
            {
                return true;
            }
            IntPtr room = IntPtr.Zero;
            try
            {
                if (waveOutGetNumDevs() == 0)
                {
                    problem = NoOutput;
                    return false;
                }
                int size = Blocks * (HeaderSize + BlockBytes);
                room = Marshal.AllocHGlobal(size);
                for (int i = 0; i < size; i += 4)
                {
                    Marshal.WriteInt32(room, i, 0);
                }

                var format = new WAVEFORMATEX
                {
                    wFormatTag = WAVE_FORMAT_PCM,
                    nChannels = 1,
                    nSamplesPerSec = SoundFrame.Rate,
                    nAvgBytesPerSec = SoundFrame.Rate * 2,
                    nBlockAlign = 2,
                    wBitsPerSample = 16,
                    cbSize = 0,
                };
                IntPtr opened;
                uint result = waveOutOpen(out opened, WAVE_MAPPER, ref format, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
                if (result != MMSYSERR_NOERROR || opened == IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(room);
                    room = IntPtr.Zero; // not freed a second time, should the next lines fail
                    problem = (result == MMSYSERR_BADDEVICEID || result == MMSYSERR_NODRIVER) ? NoOutput
                            : (result == MMSYSERR_ALLOCATED) ? "the sound output is in use by another program"
                            : (result == WAVERR_BADFORMAT) ? "the sound output will not take the radio's sound (8000 samples a second)"
                            : "Windows would not open the sound output (error " + result.ToString(CultureInfo.InvariantCulture) + ")";
                    return false;
                }
                Array.Clear(waiting, 0, waiting.Length);
                reapProblem = null;
                memory = room;
                handle = opened;
                return true;
            }
            catch (Exception e)
            {
                // No winmm.dll (this is not Windows), or no memory.
                if (room != IntPtr.Zero && memory != room)
                {
                    Marshal.FreeHGlobal(room);
                }
                problem = "Windows' sound could not be used (" + e.GetType().Name + ")";
                return false;
            }
        }

        // Takes back the blocks Windows has played. One it says it has played
        // and will not give back would count as waiting for ever: the next
        // Write says so instead, and the output is let go and opened anew.
        private void Reap()
        {
            for (int i = 0; i < Blocks; i++)
            {
                if (!waiting[i] || (Marshal.ReadInt32(Header(i), FlagsAt) & WHDR_DONE) == 0)
                {
                    continue;
                }
                uint result = waveOutUnprepareHeader(handle, Header(i), (uint)HeaderSize);
                if (result == MMSYSERR_NOERROR)
                {
                    waiting[i] = false;
                }
                else if (result != WAVERR_STILLPLAYING && reapProblem == null)
                {
                    reapProblem = "Windows would not give back the sound it has played (error " + result.ToString(CultureInfo.InvariantCulture) + ")";
                }
            }
        }

        public int QueuedMs
        {
            get
            {
                if (handle == IntPtr.Zero)
                {
                    return 0;
                }
                try
                {
                    Reap();
                    int ms = 0;
                    for (int i = 0; i < Blocks; i++)
                    {
                        if (waiting[i])
                        {
                            ms += lengthMs[i];
                        }
                    }
                    return ms;
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        public bool Write(short[] samples, int count, out string problem)
        {
            problem = null;
            if (handle == IntPtr.Zero)
            {
                problem = "the sound output is not open";
                return false;
            }
            if (samples == null || count <= 0)
            {
                return true;
            }
            count = Math.Min(count, samples.Length);
            try
            {
                Reap();
                if (reapProblem != null)
                {
                    problem = reapProblem;
                    return false;
                }
                for (int from = 0; from < count; from += BlockSamples)
                {
                    int n = Math.Min(BlockSamples, count - from);
                    int block = Array.IndexOf(waiting, false);
                    if (block < 0)
                    {
                        // Sixty-four blocks handed over and none played.
                        problem = "the sound output has stopped playing";
                        return false;
                    }
                    IntPtr header = Header(block);
                    IntPtr data = IntPtr.Add(header, HeaderSize);
                    Marshal.Copy(samples, from, data, n);
                    var h = new WAVEHDR { lpData = data, dwBufferLength = (uint)(n * 2) };
                    Marshal.StructureToPtr(h, header, false);

                    uint result = waveOutPrepareHeader(handle, header, (uint)HeaderSize);
                    if (result == MMSYSERR_NOERROR)
                    {
                        result = waveOutWrite(handle, header, (uint)HeaderSize);
                        if (result != MMSYSERR_NOERROR)
                        {
                            waveOutUnprepareHeader(handle, header, (uint)HeaderSize);
                        }
                    }
                    if (result != MMSYSERR_NOERROR)
                    {
                        problem = "Windows stopped taking the sound (error " + result.ToString(CultureInfo.InvariantCulture) + ")";
                        return false;
                    }
                    waiting[block] = true;
                    lengthMs[block] = n * 1000 / SoundFrame.Rate;
                }
                return true;
            }
            catch (Exception e)
            {
                problem = "Windows' sound could not be used (" + e.GetType().Name + ")";
                return false;
            }
        }

        // Stops what is playing and lets the output go. When Windows will not
        // give every block back, or will not close, the blocks' memory is
        // left: Windows may still write to it. That is said (the answer is
        // null when all went as it should), because it would happen every
        // time and nobody would otherwise know.
        public string Close()
        {
            if (handle == IntPtr.Zero)
            {
                return null;
            }
            IntPtr was = handle;
            handle = IntPtr.Zero;
            string note = null;
            bool keep = false; // Windows may still have a use for the memory
            try
            {
                uint result = waveOutReset(was);
                if (result != MMSYSERR_NOERROR)
                {
                    note = "Windows would not stop the sound output (error " + Number(result) + ")";
                }
                // After the reset every block should be given back at once.
                // Should Windows say one is still playing, it is asked a few
                // times more; a wait here is a wait for the link too, so not
                // long: at most a tenth of a second in all, where Windows'
                // shortest sleep is a sixty-fourth.
                int kept = 0;
                int patience = 6;
                for (int i = 0; i < Blocks; i++)
                {
                    if (!waiting[i])
                    {
                        continue;
                    }
                    result = waveOutUnprepareHeader(was, Header(i), (uint)HeaderSize);
                    while (result == WAVERR_STILLPLAYING && patience > 0)
                    {
                        patience--;
                        Thread.Sleep(1);
                        result = waveOutUnprepareHeader(was, Header(i), (uint)HeaderSize);
                    }
                    if (result != MMSYSERR_NOERROR)
                    {
                        kept++;
                    }
                    waiting[i] = false;
                }
                if (kept > 0)
                {
                    keep = true;
                    note = Joined(note, "Windows kept " + Number((uint)kept) + " of the blocks of sound it was given");
                }
                result = waveOutClose(was);
                if (result != MMSYSERR_NOERROR)
                {
                    keep = true;
                    note = Joined(note, "Windows would not close the sound output (error " + Number(result) + ")");
                }
            }
            catch (Exception e)
            {
                keep = true;
                note = Joined(note, "Windows' sound could not be closed (" + e.GetType().Name + ")");
            }
            if (!keep && memory != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(memory);
            }
            memory = IntPtr.Zero;
            return (note == null || !keep) ? note : note + ": a little memory is left to it";
        }

        private static string Number(uint n)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }

        private static string Joined(string first, string second)
        {
            return (first == null) ? second : first + "; " + second;
        }
    }
}
