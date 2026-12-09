// OpenGD77 Companion: a recording saved as MP3, for the Audio page's Download.
//
// Written by the MP3 encoder that comes with Windows (Media Foundation's sink
// writer, Windows 8 and later; Windows N needs its Media Feature Pack, as for
// reading MP3s in SoundFileReader.cs). That encoder takes 32000, 44100 or
// 48000 samples a second only, so the recording (8000) is brought up to 32000
// first (Wav.FourTimes), one channel, at the first bit rate it accepts of 64,
// 48 and 128 kbit/s: radio speech needs no more.

using System;
using System.IO;
using System.Runtime.InteropServices;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal static class Mp3File
    {
        private const int MF_VERSION = 0x00020070;
        private const int MFSTARTUP_FULL = 0;
        private const string NoMediaFoundation = "Windows cannot make MP3 files here (no Media Foundation: Windows N needs its Media Feature Pack). Save it as WAV instead";

        private static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        private static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        private static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        private static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        private static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        private static readonly Guid MFAudioFormat_MP3 = new Guid("00000055-0000-0010-8000-00aa00389b71");
        private static readonly Guid MF_TRANSCODE_CONTAINERTYPE = new Guid("150ff23f-4abc-478b-ac4f-e1916fba1cca");
        private static readonly Guid MFTranscodeContainerType_MP3 = new Guid("e438b912-83f1-4de6-9e3a-9ffbc6dd24d1");

        private static readonly int[] BytesPerSecond = { 8000, 6000, 16000 };   // 64, 48, 128 kbit/s

        [StructLayout(LayoutKind.Sequential)]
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
        private static extern int MFCreateAttributes(out IntPtr attributes, int initialSize);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFInitMediaTypeFromWaveFormatEx(IntPtr mediaType, ref WAVEFORMATEX format, int size);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateSample(out IMFSample sample);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateMemoryBuffer(int maxLength, out IMFMediaBuffer buffer);

        [DllImport("mfreadwrite.dll", ExactSpelling = true)]
        private static extern int MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr byteStream, IntPtr attributes, out IMFSinkWriter writer);

        // Only SetUINT32 (18) and SetGUID (21) are called; the others hold their places.
        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFAttributes
        {
            void A00(); void A01(); void A02(); void A03(); void A04(); void A05(); void A06(); void A07(); void A08(); void A09();
            void A10(); void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17();
            [PreserveSig] int SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
            void A19(); void A20();
            [PreserveSig] int SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        }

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
            [PreserveSig] int AddBuffer(IMFMediaBuffer buffer);
        }

        [ComImport, Guid("045FA593-8799-42B8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr data, out int most, out int length);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out int length);
            [PreserveSig] int SetCurrentLength(int length);
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSinkWriter
        {
            [PreserveSig] int AddStream(IntPtr targetMediaType, out int streamIndex);
            [PreserveSig] int SetInputMediaType(int streamIndex, IntPtr inputMediaType, IntPtr encodingParameters);
            [PreserveSig] int BeginWriting();
            [PreserveSig] int WriteSample(int streamIndex, IMFSample sample);
            [PreserveSig] int SendStreamTick(int streamIndex, long time);
            [PreserveSig] int PlaceMarker(int streamIndex, IntPtr context);
            [PreserveSig] int NotifyEndOfSegment(int streamIndex);
            [PreserveSig] int Flush(int streamIndex);
            [PreserveSig] int Finalize_();
        }

        // The recording's samples (8000 a second) written to path as MP3.
        // Null when done, else what went wrong; no half-made file is left.
        public static string Write(string path, short[] samples)
        {
            short[] sound = Wav.FourTimes(samples);
            bool started = false;
            try
            {
                if (MFStartup(MF_VERSION, MFSTARTUP_FULL) < 0)
                {
                    return NoMediaFoundation;
                }
                started = true;
                // Made beside the temporary files first, so that a file it
                // was to replace is kept when anything goes wrong.
                string part = Path.Combine(Path.GetTempPath(), "OpenGD77-Companion-" + Guid.NewGuid().ToString("N") + ".mp3");
                string problem = "the MP3 encoder in Windows would not take this sound";
                foreach (int rate in BytesPerSecond)
                {
                    problem = TryWrite(part, sound, rate);
                    if (problem == null)
                    {
                        try
                        {
                            File.Copy(part, path, true);
                        }
                        catch (Exception e)
                        {
                            problem = e.Message;
                        }
                        try { File.Delete(part); } catch (Exception) { }
                        return problem;
                    }
                    try { File.Delete(part); } catch (Exception) { }
                }
                return problem;
            }
            catch (DllNotFoundException)
            {
                return NoMediaFoundation;
            }
            catch (EntryPointNotFoundException)
            {
                return NoMediaFoundation;
            }
            finally
            {
                if (started)
                {
                    MFShutdown();
                }
            }
        }

        private static string TryWrite(string path, short[] sound, int bytesPerSecond)
        {
            IntPtr attributes = IntPtr.Zero, target = IntPtr.Zero, input = IntPtr.Zero;
            IMFSinkWriter writer = null;
            try
            {
                // The file: an MP3 one, whatever its name ends in.
                if (MFCreateAttributes(out attributes, 1) < 0)
                {
                    return "Windows could not start an MP3 file";
                }
                var a = (IMFAttributes)Marshal.GetObjectForIUnknown(attributes);
                a.SetGUID(MF_TRANSCODE_CONTAINERTYPE, MFTranscodeContainerType_MP3);
                Marshal.ReleaseComObject(a);
                if (MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out writer) < 0 || writer == null)
                {
                    return "Windows could not start an MP3 file there";
                }

                // What goes in the file: MP3, one channel, 32000 a second.
                if (MFCreateMediaType(out target) < 0)
                {
                    return "Windows could not describe an MP3 sound";
                }
                var t = (IMFAttributes)Marshal.GetObjectForIUnknown(target);
                int hr = t.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio);
                if (hr >= 0) hr = t.SetGUID(MF_MT_SUBTYPE, MFAudioFormat_MP3);
                if (hr >= 0) hr = t.SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, 1);
                if (hr >= 0) hr = t.SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, Wav.FourTimesRate);
                if (hr >= 0) hr = t.SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, bytesPerSecond);
                Marshal.ReleaseComObject(t);
                int stream;
                if (hr < 0 || writer.AddStream(target, out stream) < 0)
                {
                    return "the MP3 encoder in Windows would not take this sound";
                }

                // What is handed to it: plain 16-bit samples, the same rate.
                var pcm = new WAVEFORMATEX
                {
                    wFormatTag = 1,
                    nChannels = 1,
                    nSamplesPerSec = Wav.FourTimesRate,
                    nAvgBytesPerSec = Wav.FourTimesRate * 2,
                    nBlockAlign = 2,
                    wBitsPerSample = 16,
                };
                if (MFCreateMediaType(out input) < 0 ||
                    MFInitMediaTypeFromWaveFormatEx(input, ref pcm, Marshal.SizeOf(typeof(WAVEFORMATEX))) < 0 ||
                    writer.SetInputMediaType(stream, input, IntPtr.Zero) < 0 ||
                    writer.BeginWriting() < 0)
                {
                    return "the MP3 encoder in Windows would not take this sound";
                }

                // A tenth of a second at a time; times in units of 100 ns.
                const int block = Wav.FourTimesRate / 10;
                for (int at = 0; at < sound.Length; at += block)
                {
                    int count = Math.Min(block, sound.Length - at);
                    if (!WriteBlock(writer, stream, sound, at, count))
                    {
                        return "Windows stopped while making the MP3";
                    }
                }
                if (writer.Finalize_() < 0)
                {
                    return "Windows could not finish the MP3";
                }
                return null;
            }
            finally
            {
                if (writer != null)
                {
                    Marshal.ReleaseComObject(writer);
                }
                if (input != IntPtr.Zero) Marshal.Release(input);
                if (target != IntPtr.Zero) Marshal.Release(target);
                if (attributes != IntPtr.Zero) Marshal.Release(attributes);
            }
        }

        private static bool WriteBlock(IMFSinkWriter writer, int stream, short[] sound, int at, int count)
        {
            IMFMediaBuffer buffer = null;
            IMFSample sample = null;
            try
            {
                if (MFCreateMemoryBuffer(count * 2, out buffer) < 0 || buffer == null)
                {
                    return false;
                }
                IntPtr data;
                int most, length;
                if (buffer.Lock(out data, out most, out length) < 0)
                {
                    return false;
                }
                Marshal.Copy(sound, at, data, count);
                buffer.Unlock();
                if (buffer.SetCurrentLength(count * 2) < 0 || MFCreateSample(out sample) < 0 || sample == null || sample.AddBuffer(buffer) < 0)
                {
                    return false;
                }
                sample.SetSampleTime((long)at * 10000000 / Wav.FourTimesRate);
                sample.SetSampleDuration((long)count * 10000000 / Wav.FourTimesRate);
                return writer.WriteSample(stream, sample) >= 0;
            }
            finally
            {
                if (sample != null) Marshal.ReleaseComObject(sample);
                if (buffer != null) Marshal.ReleaseComObject(buffer);
            }
        }
    }
}
