// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A microphone of this PC, for the PTT key (core/Talk.cs): 8000 samples a
// second, 16 bits, one channel, which Windows makes from whatever the
// microphone gives. Should Windows refuse that, the microphone's own 48000
// (or 44100, or 16000) is taken and brought down here (Resampler).
//
// Windows' oldest sound calls again (waveIn, in winmm.dll), as SoundOut.cs
// uses for the other direction, and in the same way: blocks of 20 ms are
// handed to Windows, Windows marks each when it has filled it, and the
// link's thread looks which are full. Nothing here is called by Windows.
//
// Windows' list of microphones calls each by a name cut to 31 letters
// ("Microphone (2- USB PnP Sound De"). The whole name, as Windows' own
// Sound settings show it, is asked of the newer list (the "endpoints") that
// each old device number belongs to; where that cannot be had, the short
// name stands. The choice in Settings is kept by name, because the numbers
// change when a microphone is plugged in or out.
//
// None of it could be tried where the program is built (there is no Windows
// there): docs/development.md, 7.4.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class MicIn : ITalkSource
    {
        public const string WindowsDefault = "";      // the setting for the microphone Windows uses
        public const string WindowsDefaultName = "The one Windows uses";

        private const int Blocks = 24;                // 480 ms, more than the link's thread is ever away
        private const uint WAVE_MAPPER = 0xFFFFFFFF;
        private const uint CALLBACK_NULL = 0;
        private const ushort WAVE_FORMAT_PCM = 1;
        private const int WHDR_DONE = 1;
        private const uint MMSYSERR_NOERROR = 0;
        private const uint MMSYSERR_BADDEVICEID = 2;
        private const uint MMSYSERR_ALLOCATED = 4;
        private const uint MMSYSERR_NODRIVER = 6;
        private const uint WAVERR_BADFORMAT = 32;
        private const uint WAVERR_STILLPLAYING = 33;
        private const int DRV_QUERYFUNCTIONINSTANCEID = 0x0811;
        private const int DRV_QUERYFUNCTIONINSTANCEIDSIZE = 0x0812;
        private static readonly int[] Rates = { 8000, 48000, 44100, 16000 };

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

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEINCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
        }

        [DllImport("winmm.dll")]
        private static extern uint waveInGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")]
        private static extern uint waveInGetDevCaps(UIntPtr device, ref WAVEINCAPS caps, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveInMessage(IntPtr device, uint message, IntPtr param1, IntPtr param2);

        [DllImport("winmm.dll")]
        private static extern uint waveInOpen(out IntPtr handle, uint device, ref WAVEFORMATEX format, IntPtr callback, IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern uint waveInPrepareHeader(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveInUnprepareHeader(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveInAddBuffer(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveInStart(IntPtr handle);

        [DllImport("winmm.dll")]
        private static extern uint waveInReset(IntPtr handle);

        [DllImport("winmm.dll")]
        private static extern uint waveInClose(IntPtr handle);

        private static readonly int HeaderSize = Marshal.SizeOf(typeof(WAVEHDR));
        private static readonly int FlagsAt = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags");
        private static readonly int RecordedAt = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwBytesRecorded");

        private readonly string wanted;               // the microphone's name, or WindowsDefault
        private IntPtr handle = IntPtr.Zero;
        private IntPtr memory = IntPtr.Zero;
        private int blockBytes;
        private int next;                             // the block Windows fills next: they come back in the order given
        private Resampler resampler;
        private readonly List<float> ready = new List<float>();
        private float[] scratch = new float[0];
        private short[] raw = new short[0];

        public MicIn(string name)
        {
            wanted = name ?? WindowsDefault;
        }

        public bool IsFile { get { return false; } }
        public bool Ended { get { return false; } }

        // Something went wrong while it ran; null when nothing did. For the
        // Details page.
        public string Trouble { get; private set; }

        // ------------------------------------------------------------------
        // The list

        // The microphones Windows has now, by their whole names, in Windows'
        // order. Empty when there are none, or this is not Windows.
        public static List<string> Names()
        {
            var names = new List<string>();
            try
            {
                uint count = waveInGetNumDevs();
                for (uint i = 0; i < count; i++)
                {
                    names.Add(NameOf(i));
                }
            }
            catch (Exception)
            {
                // No winmm.dll: not Windows. No microphones.
            }
            return names;
        }

        private static string NameOf(uint device)
        {
            string full = Endpoints.FriendlyName(EndpointId(device));
            if (!string.IsNullOrEmpty(full))
            {
                return full;
            }
            var caps = new WAVEINCAPS();
            if (waveInGetDevCaps(new UIntPtr(device), ref caps, (uint)Marshal.SizeOf(typeof(WAVEINCAPS))) == MMSYSERR_NOERROR && !string.IsNullOrEmpty(caps.szPname))
            {
                return caps.szPname.Trim();
            }
            return "Microphone " + (device + 1).ToString(CultureInfo.InvariantCulture);
        }

        // The newer list's name for an old device number; null when Windows
        // will not say.
        private static string EndpointId(uint device)
        {
            IntPtr size = IntPtr.Zero, text = IntPtr.Zero;
            try
            {
                size = Marshal.AllocHGlobal(4);
                Marshal.WriteInt32(size, 0);
                if (waveInMessage(new IntPtr((long)device), DRV_QUERYFUNCTIONINSTANCEIDSIZE, size, IntPtr.Zero) != MMSYSERR_NOERROR)
                {
                    return null;
                }
                int bytes = Marshal.ReadInt32(size);
                if (bytes <= 2 || bytes > 4096)
                {
                    return null;
                }
                text = Marshal.AllocHGlobal(bytes);
                if (waveInMessage(new IntPtr((long)device), DRV_QUERYFUNCTIONINSTANCEID, text, new IntPtr(bytes)) != MMSYSERR_NOERROR)
                {
                    return null;
                }
                return Marshal.PtrToStringUni(text);
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (size != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(size);
                }
                if (text != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(text);
                }
            }
        }

        // ------------------------------------------------------------------
        // Listening

        public bool Start(out string problem)
        {
            problem = null;
            Trouble = null;
            ready.Clear();
            if (handle != IntPtr.Zero)
            {
                return true;
            }
            try
            {
                if (waveInGetNumDevs() == 0)
                {
                    problem = "This PC has no microphone. Plug one in, or choose a sound file in Settings.";
                    return false;
                }
                uint device = WAVE_MAPPER;
                if (wanted != WindowsDefault)
                {
                    List<string> names = Names();
                    int at = names.IndexOf(wanted);
                    if (at < 0)
                    {
                        problem = "The microphone chosen in Settings (" + wanted + ") is not there. Plug it in, or choose another in Settings.";
                        return false;
                    }
                    device = (uint)at;
                }

                uint result = WAVERR_BADFORMAT;
                foreach (int rate in Rates)
                {
                    var format = new WAVEFORMATEX
                    {
                        wFormatTag = WAVE_FORMAT_PCM,
                        nChannels = 1,
                        nSamplesPerSec = (uint)rate,
                        nAvgBytesPerSec = (uint)(rate * 2),
                        nBlockAlign = 2,
                        wBitsPerSample = 16,
                        cbSize = 0,
                    };
                    IntPtr opened;
                    result = waveInOpen(out opened, device, ref format, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
                    if (result == MMSYSERR_NOERROR && opened != IntPtr.Zero)
                    {
                        handle = opened;
                        resampler = (rate == Resampler.OutRate) ? null : new Resampler(rate);
                        blockBytes = rate / 50 * 2; // 20 ms
                        break;
                    }
                    if (result != WAVERR_BADFORMAT)
                    {
                        break;
                    }
                }
                if (handle == IntPtr.Zero)
                {
                    problem = (result == MMSYSERR_BADDEVICEID || result == MMSYSERR_NODRIVER) ? "The microphone could not be found. Plug it in, or choose another in Settings."
                            : (result == MMSYSERR_ALLOCATED) ? "The microphone is in use by another program."
                            : "Windows would not open the microphone (error " + result.ToString(CultureInfo.InvariantCulture) + ").";
                    return false;
                }

                int size = Blocks * (HeaderSize + blockBytes);
                memory = Marshal.AllocHGlobal(size);
                for (int i = 0; i < size; i += 4)
                {
                    Marshal.WriteInt32(memory, i, 0);
                }
                for (int i = 0; i < Blocks; i++)
                {
                    if (!Give(i))
                    {
                        problem = "Windows would not take the blocks for the microphone's sound.";
                        Stop();
                        return false;
                    }
                }
                next = 0;
                result = waveInStart(handle);
                if (result != MMSYSERR_NOERROR)
                {
                    problem = "Windows would not start the microphone (error " + result.ToString(CultureInfo.InvariantCulture) + ").";
                    Stop();
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                problem = "The microphone could not be used (" + e.GetType().Name + ").";
                Stop();
                return false;
            }
        }

        private IntPtr Header(int block)
        {
            return IntPtr.Add(memory, block * (HeaderSize + blockBytes));
        }

        // A block handed to Windows to fill.
        private bool Give(int block)
        {
            IntPtr header = Header(block);
            var h = new WAVEHDR { lpData = IntPtr.Add(header, HeaderSize), dwBufferLength = (uint)blockBytes };
            Marshal.StructureToPtr(h, header, false);
            if (waveInPrepareHeader(handle, header, (uint)HeaderSize) != MMSYSERR_NOERROR)
            {
                return false;
            }
            if (waveInAddBuffer(handle, header, (uint)HeaderSize) != MMSYSERR_NOERROR)
            {
                waveInUnprepareHeader(handle, header, (uint)HeaderSize);
                return false;
            }
            return true;
        }

        public void Take(List<float[]> frames)
        {
            if (handle == IntPtr.Zero)
            {
                return;
            }
            try
            {
                for (int guard = 0; guard < Blocks; guard++)
                {
                    IntPtr header = Header(next);
                    if ((Marshal.ReadInt32(header, FlagsAt) & WHDR_DONE) == 0)
                    {
                        break;
                    }
                    int bytes = Math.Min(blockBytes, Marshal.ReadInt32(header, RecordedAt));
                    int count = bytes / 2;
                    if (raw.Length < count)
                    {
                        raw = new short[count];
                        scratch = new float[count];
                    }
                    Marshal.Copy(IntPtr.Add(header, HeaderSize), raw, 0, count);
                    for (int i = 0; i < count; i++)
                    {
                        scratch[i] = raw[i] / 32768f;
                    }
                    if (resampler != null)
                    {
                        resampler.Push(scratch, count, ready);
                    }
                    else
                    {
                        for (int i = 0; i < count; i++)
                        {
                            ready.Add(scratch[i]);
                        }
                    }
                    waveInUnprepareHeader(handle, header, (uint)HeaderSize);
                    if (!Give(next) && Trouble == null)
                    {
                        Trouble = "Windows stopped taking blocks for the microphone's sound";
                    }
                    next = (next + 1) % Blocks;
                }
                int at = 0;
                while (ready.Count - at >= TalkFrame.Samples)
                {
                    var f = new float[TalkFrame.Samples];
                    ready.CopyTo(at, f, 0, TalkFrame.Samples);
                    frames.Add(f);
                    at += TalkFrame.Samples;
                }
                ready.RemoveRange(0, at);
            }
            catch (Exception e)
            {
                Trouble = "The microphone could not be read (" + e.GetType().Name + ")";
            }
        }

        // Stops listening and lets the microphone go. When Windows will not
        // give every block back, the memory is left to it, as SoundOut does.
        public void Stop()
        {
            if (handle == IntPtr.Zero)
            {
                if (memory != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(memory);
                    memory = IntPtr.Zero;
                }
                return;
            }
            IntPtr was = handle;
            handle = IntPtr.Zero;
            bool keep = false;
            try
            {
                waveInReset(was); // every block comes back, marked done
                if (memory != IntPtr.Zero)
                {
                    for (int i = 0; i < Blocks; i++)
                    {
                        uint result = waveInUnprepareHeader(was, Header(i), (uint)HeaderSize);
                        for (int patience = 0; result == WAVERR_STILLPLAYING && patience < 6; patience++)
                        {
                            Thread.Sleep(1);
                            result = waveInUnprepareHeader(was, Header(i), (uint)HeaderSize);
                        }
                        keep |= result == WAVERR_STILLPLAYING;
                    }
                }
                keep |= waveInClose(was) != MMSYSERR_NOERROR;
            }
            catch (Exception)
            {
                keep = true;
            }
            if (!keep && memory != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(memory);
            }
            memory = IntPtr.Zero;
            ready.Clear();
        }

        // ------------------------------------------------------------------
        // The newer list of Windows' sound devices, for the whole names

        private static class Endpoints
        {
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            private class MMDeviceEnumerator
            {
            }

            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMMDeviceEnumerator
            {
                [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
                [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IntPtr endpoint);
                [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            }

            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMMDevice
            {
                [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, out IntPtr result);
                [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            }

            [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IPropertyStore
            {
                [PreserveSig] int GetCount(out int count);
                [PreserveSig] int GetAt(int index, out PropertyKey key);
                [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct PropertyKey
            {
                public Guid Format;
                public int Id;
            }

            // As large as Windows' own in a 64-bit program, where it is 24
            // bytes; Windows writes 16 of them in a 32-bit one.
            [StructLayout(LayoutKind.Explicit, Size = 24)]
            private struct PropVariant
            {
                [FieldOffset(0)] public ushort Type;
                [FieldOffset(8)] public IntPtr Pointer;
            }

            [DllImport("ole32.dll")]
            private static extern int PropVariantClear(ref PropVariant value);

            private const ushort VT_LPWSTR = 31;

            // PKEY_Device_FriendlyName: "Microphone (USB PnP Sound Device)".
            private static readonly Guid FriendlyNameFormat = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0");
            private const int FriendlyNameId = 14;

            public static string FriendlyName(string endpointId)
            {
                if (string.IsNullOrEmpty(endpointId))
                {
                    return null;
                }
                object enumerator = null;
                IMMDevice device = null;
                IPropertyStore store = null;
                try
                {
                    enumerator = new MMDeviceEnumerator();
                    if (((IMMDeviceEnumerator)enumerator).GetDevice(endpointId, out device) != 0 || device == null)
                    {
                        return null;
                    }
                    if (device.OpenPropertyStore(0, out store) != 0 || store == null)
                    {
                        return null;
                    }
                    var key = new PropertyKey { Format = FriendlyNameFormat, Id = FriendlyNameId };
                    PropVariant value;
                    if (store.GetValue(ref key, out value) != 0)
                    {
                        return null;
                    }
                    string name = (value.Type == VT_LPWSTR && value.Pointer != IntPtr.Zero) ? Marshal.PtrToStringUni(value.Pointer) : null;
                    PropVariantClear(ref value);
                    return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
                }
                catch (Exception)
                {
                    return null; // Windows before Vista, or no COM here
                }
                finally
                {
                    if (store != null)
                    {
                        Marshal.ReleaseComObject(store);
                    }
                    if (device != null)
                    {
                        Marshal.ReleaseComObject(device);
                    }
                    if (enumerator != null)
                    {
                        Marshal.ReleaseComObject(enumerator);
                    }
                }
            }
        }
    }
}
