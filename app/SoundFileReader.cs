// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A sound file chosen in Settings, for the PTT key to send (core/Talk.cs),
// read whole when it is chosen and made ready: one channel, 8000 samples a
// second, its loudest moment at full scale (TalkFile.Prepare).
//
// A WAV file is read here (TalkFile.ReadWav). An MP3, or a WAV in a form
// that reads nothing (compressed), is handed to Windows' own decoders, Media
// Foundation, which every Windows since 7 has: its "source reader" is asked
// for plain 16-bit samples at the file's own rate, and gives them a block at
// a time. Windows' N editions have no Media Foundation until its Media
// Feature Pack is added: that is said in the sentence.
//
// Read on a thread of its own: a long MP3 takes a second or two.
//
// None of it could be tried where the program is built (there is no Windows
// there): docs/development.md, 7.4.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal static class SoundFileReader
    {
        // The file made ready, or null and why not, in a sentence that ends
        // without a full stop ("it is not a sound file").
        public static float[] Read(string path, out string problem)
        {
            problem = null;
            byte[] bytes = null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    problem = "the file is not there any more";
                    return null;
                }
                if (string.Equals(info.Extension, ".wav", StringComparison.OrdinalIgnoreCase))
                {
                    if (info.Length > 120L * 1024 * 1024)
                    {
                        problem = "it is too large (more than 120 MB): make it shorter, or save it as MP3";
                        return null;
                    }
                    bytes = File.ReadAllBytes(path);
                }
            }
            catch (Exception e)
            {
                problem = e.Message.TrimEnd('.');
                return null;
            }

            int rate;
            float[] mono = null;
            if (bytes != null)
            {
                mono = TalkFile.ReadWav(bytes, out rate, out problem);
                if (mono != null)
                {
                    return TalkFile.Prepare(mono, rate, out problem);
                }
            }
            string wavProblem = problem;
            mono = MediaFoundation.Read(path, out rate, out problem);
            if (mono == null)
            {
                problem = wavProblem ?? problem;
                return null;
            }
            return TalkFile.Prepare(mono, rate, out problem);
        }

        private static class MediaFoundation
        {
            private const int MF_VERSION = 0x00020070;
            private const int MFSTARTUP_FULL = 0;
            private const int FirstAudioStream = unchecked((int)0xFFFFFFFD);
            private const int AllStreams = unchecked((int)0xFFFFFFFE);
            private const int EndOfStream = 0x2;
            private const int LongestSamples = TalkFile.LongestSeconds * Resampler.OutRate;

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

            [DllImport("mfplat.dll", ExactSpelling = true)]
            private static extern int MFStartup(int version, int flags);

            [DllImport("mfplat.dll", ExactSpelling = true)]
            private static extern int MFShutdown();

            [DllImport("mfplat.dll", ExactSpelling = true)]
            private static extern int MFCreateMediaType(out IntPtr mediaType);

            [DllImport("mfplat.dll", ExactSpelling = true)]
            private static extern int MFInitMediaTypeFromWaveFormatEx(IntPtr mediaType, ref WAVEFORMATEX format, int size);

            [DllImport("mfplat.dll", ExactSpelling = true)]
            private static extern int MFCreateWaveFormatExFromMFMediaType(IntPtr mediaType, out IntPtr format, out int size, int flags);

            [DllImport("mfreadwrite.dll", ExactSpelling = true)]
            private static extern int MFCreateSourceReaderFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr attributes, out IMFSourceReader reader);

            [ComImport, Guid("70AE66F2-C809-4E4F-8915-BDCB406B7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMFSourceReader
            {
                [PreserveSig] int GetStreamSelection(int stream, out bool selected);
                [PreserveSig] int SetStreamSelection(int stream, bool selected);
                [PreserveSig] int GetNativeMediaType(int stream, int index, out IntPtr mediaType);
                [PreserveSig] int GetCurrentMediaType(int stream, out IntPtr mediaType);
                [PreserveSig] int SetCurrentMediaType(int stream, IntPtr reserved, IntPtr mediaType);
                [PreserveSig] int SetCurrentPosition(ref Guid format, IntPtr position);
                [PreserveSig] int ReadSample(int stream, int control, out int actualStream, out int flags, out long time, out IMFSample sample);
            }

            // IMFSample comes after the thirty calls of IMFAttributes, which
            // are not used here but must hold their places.
            [ComImport, Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMFSample
            {
                void A00(); void A01(); void A02(); void A03(); void A04(); void A05(); void A06(); void A07(); void A08(); void A09();
                void A10(); void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19();
                void A20(); void A21(); void A22(); void A23(); void A24(); void A25(); void A26(); void A27(); void A28(); void A29();
                [PreserveSig] int GetSampleFlags(out int flags);
                [PreserveSig] int SetSampleFlags(int flags);
                [PreserveSig] int GetSampleTime(out long time);
                [PreserveSig] int SetSampleTime(long time);
                [PreserveSig] int GetSampleDuration(out long duration);
                [PreserveSig] int SetSampleDuration(long duration);
                [PreserveSig] int GetBufferCount(out int count);
                [PreserveSig] int GetBufferByIndex(int index, out IMFMediaBuffer buffer);
                [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
            }

            [ComImport, Guid("045FA593-8799-42B8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMFMediaBuffer
            {
                [PreserveSig] int Lock(out IntPtr data, out int most, out int length);
                [PreserveSig] int Unlock();
            }

            public static float[] Read(string path, out int rate, out string problem)
            {
                rate = 0;
                problem = null;
                bool started = false;
                IMFSourceReader reader = null;
                try
                {
                    if (MFStartup(MF_VERSION, MFSTARTUP_FULL) < 0)
                    {
                        problem = "Windows cannot read MP3 files here (no Media Foundation: Windows N needs its Media Feature Pack)";
                        return null;
                    }
                    started = true;
                    if (MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader) < 0 || reader == null)
                    {
                        problem = "it is not a sound file Windows can read";
                        return null;
                    }
                    reader.SetStreamSelection(AllStreams, false);
                    if (reader.SetStreamSelection(FirstAudioStream, true) < 0)
                    {
                        problem = "it has no sound in it";
                        return null;
                    }

                    // Its own rate and channels, then plain 16-bit samples asked for at those.
                    int channels;
                    IntPtr native;
                    if (reader.GetNativeMediaType(FirstAudioStream, 0, out native) < 0 || !Describe(native, out rate, out channels))
                    {
                        problem = "Windows cannot say what form its sound is in";
                        return null;
                    }
                    var pcm = new WAVEFORMATEX
                    {
                        wFormatTag = 1,
                        nChannels = (ushort)channels,
                        nSamplesPerSec = (uint)rate,
                        nAvgBytesPerSec = (uint)(rate * channels * 2),
                        nBlockAlign = (ushort)(channels * 2),
                        wBitsPerSample = 16,
                    };
                    IntPtr wanted;
                    if (MFCreateMediaType(out wanted) < 0)
                    {
                        problem = "Windows could not make a description of plain sound";
                        return null;
                    }
                    int hr = MFInitMediaTypeFromWaveFormatEx(wanted, ref pcm, Marshal.SizeOf(typeof(WAVEFORMATEX)));
                    if (hr >= 0)
                    {
                        hr = reader.SetCurrentMediaType(FirstAudioStream, IntPtr.Zero, wanted);
                    }
                    Marshal.Release(wanted);
                    IntPtr current;
                    if (hr < 0 || reader.GetCurrentMediaType(FirstAudioStream, out current) < 0 || !Describe(current, out rate, out channels))
                    {
                        problem = "Windows will not turn its sound into plain samples";
                        return null;
                    }

                    // Brought down to 8000 a second block by block, so that a long
                    // file is never held whole at its own rate.
                    var samples = new List<float>();
                    var resampler = new Resampler(rate);
                    short[] block = new short[0];
                    float[] mono = new float[0];
                    for (;;)
                    {
                        int actual, flags;
                        long time;
                        IMFSample sample;
                        hr = reader.ReadSample(FirstAudioStream, 0, out actual, out flags, out time, out sample);
                        if (hr < 0)
                        {
                            problem = "Windows could not read it to the end";
                            return null;
                        }
                        if (sample != null)
                        {
                            IMFMediaBuffer buffer = null;
                            try
                            {
                                if (sample.ConvertToContiguousBuffer(out buffer) >= 0 && buffer != null)
                                {
                                    IntPtr data;
                                    int most, length;
                                    if (buffer.Lock(out data, out most, out length) >= 0)
                                    {
                                        int count = length / 2;
                                        if (block.Length < count)
                                        {
                                            block = new short[count];
                                        }
                                        Marshal.Copy(data, block, 0, count);
                                        buffer.Unlock();
                                        int frames = count / channels;
                                        if (mono.Length < frames)
                                        {
                                            mono = new float[frames];
                                        }
                                        for (int i = 0, p = 0; i < frames; i++)
                                        {
                                            int sum = 0;
                                            for (int c = 0; c < channels; c++, p++)
                                            {
                                                sum += block[p];
                                            }
                                            mono[i] = sum / (32768f * channels);
                                        }
                                        resampler.Push(mono, frames, samples);
                                    }
                                }
                            }
                            finally
                            {
                                if (buffer != null)
                                {
                                    Marshal.ReleaseComObject(buffer);
                                }
                                Marshal.ReleaseComObject(sample);
                            }
                        }
                        if ((flags & EndOfStream) != 0)
                        {
                            break;
                        }
                        if (samples.Count > LongestSamples)
                        {
                            problem = "it is longer than " + (TalkFile.LongestSeconds / 60) + " minutes";
                            return null;
                        }
                    }
                    resampler.Finish(samples);
                    rate = Resampler.OutRate;
                    return samples.ToArray();
                }
                catch (DllNotFoundException)
                {
                    problem = "Windows cannot read MP3 files here (no Media Foundation: Windows N needs its Media Feature Pack)";
                    return null;
                }
                catch (Exception e)
                {
                    problem = "Windows could not read it (" + e.GetType().Name + ")";
                    return null;
                }
                finally
                {
                    if (reader != null)
                    {
                        Marshal.ReleaseComObject(reader);
                    }
                    if (started)
                    {
                        MFShutdown();
                    }
                }
            }

            // The rate and channels of a media type, which is let go.
            private static bool Describe(IntPtr mediaType, out int rate, out int channels)
            {
                rate = 0;
                channels = 0;
                IntPtr format = IntPtr.Zero;
                try
                {
                    int size;
                    if (MFCreateWaveFormatExFromMFMediaType(mediaType, out format, out size, 0) < 0 || format == IntPtr.Zero)
                    {
                        return false;
                    }
                    var f = (WAVEFORMATEX)Marshal.PtrToStructure(format, typeof(WAVEFORMATEX));
                    rate = (int)f.nSamplesPerSec;
                    channels = f.nChannels;
                    return rate > 0 && channels > 0;
                }
                finally
                {
                    if (format != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(format);
                    }
                    Marshal.Release(mediaType);
                }
            }
        }
    }
}
