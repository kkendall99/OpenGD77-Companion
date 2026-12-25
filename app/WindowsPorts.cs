// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The serial ports of a Windows PC: which are present, the name Windows gives
// each device, and an opened port.
//
// The port is opened with the Windows calls themselves, not with .NET's
// SerialPort. SerialPort keeps a thread of its own on an open port, and when
// the device goes (the cable pulled, the radio switched off) that thread or the
// port's finalizer can throw where no program can catch it, and the program
// closes (docs/development.md, trap 9). A handle read and written from
// one thread has no such thread: a vanished device is an error from ReadFile or
// WriteFile, which the link handles.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using OpenGD77Companion.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace OpenGD77Companion
{
    public sealed class StopwatchClock : IClock
    {
        private readonly Stopwatch watch = Stopwatch.StartNew();

        public long NowMs { get { return watch.ElapsedMilliseconds; } }
    }

    public sealed class WindowsPorts : IPortSystem
    {
        private static readonly Regex ComName = new Regex(@"\b(COM\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string lastSet;
        private readonly Stopwatch sinceNames = new Stopwatch();

        // How the device names were found, for the Details page.
        public event Action<string> Detail;

        public IList<SerialPortEntry> ListPorts()
        {
            // The ports present now: Windows keeps them in HARDWARE\DEVICEMAP\SERIALCOMM.
            var present = new List<string>();
            foreach (string raw in SerialPort.GetPortNames())
            {
                Match m = ComName.Match(raw ?? ""); // some drivers leave rubbish after the name
                if (m.Success && !present.Contains(m.Groups[1].Value.ToUpperInvariant()))
                {
                    present.Add(m.Groups[1].Value.ToUpperInvariant());
                }
            }
            present.Sort((a, b) => Number(a).CompareTo(Number(b)));

            // Device names take a moment to look up, so only when the set of
            // ports changes, or now and then while a port has none.
            string set = string.Join(",", present.ToArray());
            bool missing = present.Exists(p => !names.ContainsKey(p));
            if (set != lastSet || (missing && sinceNames.ElapsedMilliseconds > 30000))
            {
                lastSet = set;
                LookUpNames();
            }

            var list = new List<SerialPortEntry>();
            foreach (string p in present)
            {
                string name;
                list.Add(new SerialPortEntry(p, names.TryGetValue(p, out name) ? name : ""));
            }
            return list;
        }

        private static int Number(string port)
        {
            int n;
            return int.TryParse(port.Substring(3), out n) ? n : int.MaxValue;
        }

        private void LookUpNames()
        {
            sinceNames.Restart();
            names.Clear();
            try
            {
                // A damaged WMI can hang for ever; after 5 seconds the registry is read instead.
                var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(5), ReturnImmediately = true };
                using (var searcher = new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"),
                    new ObjectQuery("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'"), options))
                using (ManagementObjectCollection found = searcher.Get())
                {
                    foreach (ManagementBaseObject o in found)
                    {
                        string name = o["Name"] as string;
                        string id = o["PNPDeviceID"] as string;
                        Match m = ComName.Match(name ?? "");
                        if (m.Success)
                        {
                            names[m.Groups[1].Value.ToUpperInvariant()] = name;
                            Say("Device: " + name + "   " + id);
                        }
                    }
                }
                return;
            }
            catch (Exception e)
            {
                Say("Device names: Windows Management did not answer (" + e.Message + "). Reading them from the registry.");
            }

            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum"))
                {
                    if (root != null)
                    {
                        foreach (string bus in root.GetSubKeyNames())
                        {
                            using (RegistryKey busKey = root.OpenSubKey(bus))
                            {
                                if (busKey == null)
                                {
                                    continue;
                                }
                                foreach (string device in busKey.GetSubKeyNames())
                                {
                                    using (RegistryKey deviceKey = busKey.OpenSubKey(device))
                                    {
                                        if (deviceKey == null)
                                        {
                                            continue;
                                        }
                                        foreach (string instance in deviceKey.GetSubKeyNames())
                                        {
                                            ReadInstance(deviceKey, instance, bus + "\\" + device + "\\" + instance);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Say("Device names: the registry could not be read either (" + e.Message + ").");
            }
        }

        private void ReadInstance(RegistryKey deviceKey, string instance, string id)
        {
            try
            {
                using (RegistryKey key = deviceKey.OpenSubKey(instance))
                using (RegistryKey parameters = (key != null) ? key.OpenSubKey("Device Parameters") : null)
                {
                    string port = (parameters != null) ? parameters.GetValue("PortName") as string : null;
                    if (port == null)
                    {
                        return;
                    }
                    string name = (key.GetValue("FriendlyName") as string) ?? "";
                    Match m = ComName.Match(port);
                    if (m.Success && name.Length > 0)
                    {
                        // A device unplugged long ago keeps its entry; the one in
                        // the list of present ports is all that is used.
                        names[m.Groups[1].Value.ToUpperInvariant()] = name;
                        Say("Device (registry): " + name + "   " + id);
                    }
                }
            }
            catch (Exception)
            {
                // A key this program may not read: not the radio's.
            }
        }

        private void Say(string text)
        {
            Detail?.Invoke(text);
        }

        public IRadioPort Open(string portName)
        {
            return Win32Port.Open(portName);
        }
    }

    public sealed class Win32Port : IRadioPort
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint OpenExisting = 3;
        private const int ErrorAccessDenied = 5;
        private const int ErrorSharingViolation = 32;
        private const uint PurgeRxClear = 0x0008;
        private const uint PurgeTxClear = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        private struct Dcb
        {
            public uint DCBlength;
            public uint BaudRate;
            public uint Flags;
            public ushort wReserved;
            public ushort XonLim;
            public ushort XoffLim;
            public byte ByteSize;
            public byte Parity;
            public byte StopBits;
            public byte XonChar;
            public byte XoffChar;
            public byte ErrorChar;
            public byte EofChar;
            public byte EvtChar;
            public ushort wReserved1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CommTimeouts
        {
            public uint ReadIntervalTimeout;
            public uint ReadTotalTimeoutMultiplier;
            public uint ReadTotalTimeoutConstant;
            public uint WriteTotalTimeoutMultiplier;
            public uint WriteTotalTimeoutConstant;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetCommState(SafeFileHandle handle, ref Dcb dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetCommState(SafeFileHandle handle, ref Dcb dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetCommTimeouts(SafeFileHandle handle, ref CommTimeouts timeouts);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool PurgeComm(SafeFileHandle handle, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(SafeFileHandle handle, byte[] buffer, int count, out int read, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(SafeFileHandle handle, byte[] buffer, int count, out int written, IntPtr overlapped);

        private readonly SafeFileHandle handle;
        private int waits;   // how long a read waits for the first byte, as the port is set now

        private Win32Port(string portName, SafeFileHandle handle)
        {
            PortName = portName;
            this.handle = handle;
        }

        public string PortName { get; }

        public static Win32Port Open(string portName)
        {
            SafeFileHandle h = CreateFile(@"\\.\" + portName, GenericRead | GenericWrite, 0, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                h.Dispose();
                var why = new Win32Exception(error);
                if (error == ErrorAccessDenied || error == ErrorSharingViolation)
                {
                    throw new PortInUseException(portName, why);
                }
                throw new IOException(why.Message, why);
            }

            // 115200 8N1 and no flow control. The radio ignores all of it (it is
            // USB), but a driver may hold data back on a flow-control setting
            // left by another program.
            var dcb = new Dcb();
            dcb.DCBlength = (uint)Marshal.SizeOf(typeof(Dcb));
            if (!GetCommState(h, ref dcb))
            {
                dcb = new Dcb { DCBlength = (uint)Marshal.SizeOf(typeof(Dcb)) };
            }
            dcb.BaudRate = 115200;
            dcb.ByteSize = 8;
            dcb.Parity = 0;
            dcb.StopBits = 0;
            dcb.Flags = 0x0001;            // binary; no parity check, no CTS/DSR/XON flow, DTR and RTS off, no abort on error
            SetCommState(h, ref dcb);      // a refusal changes nothing that matters to the radio

            if (!SetWait(h, 0))
            {
                var why = new Win32Exception(Marshal.GetLastWin32Error());
                h.Dispose();
                throw new IOException(portName + ": the port refused its settings (" + why.Message + ")", why);
            }

            PurgeComm(h, PurgeRxClear | PurgeTxClear);
            return new Win32Port(portName, h);
        }

        // A read returns at once with what has arrived or, with a wait, as soon
        // as anything does (Windows' own meaning of these three values); a
        // write gives up after a second.
        private static bool SetWait(SafeFileHandle h, int waitMs)
        {
            var timeouts = new CommTimeouts
            {
                ReadIntervalTimeout = uint.MaxValue,
                ReadTotalTimeoutMultiplier = (waitMs > 0) ? uint.MaxValue : 0,
                ReadTotalTimeoutConstant = (uint)waitMs,
                WriteTotalTimeoutMultiplier = 0,
                WriteTotalTimeoutConstant = 1000,
            };
            return SetCommTimeouts(h, ref timeouts);
        }

        public void Write(byte[] data)
        {
            int written;
            if (!WriteFile(handle, data, data.Length, out written, IntPtr.Zero))
            {
                var why = new Win32Exception(Marshal.GetLastWin32Error());
                throw new IOException(why.Message, why);
            }
            if (written != data.Length)
            {
                throw new TimeoutException(PortName + ": the radio took " + written + " of " + data.Length + " bytes");
            }
        }

        public int Read(byte[] buffer)
        {
            return Read(buffer, 0);
        }

        public int Read(byte[] buffer, int waitMs)
        {
            if (waitMs != waits && SetWait(handle, waitMs))
            {
                waits = waitMs;
            }
            int began = Environment.TickCount;
            int n = ReadNow(buffer);
            if (n == 0 && waitMs > 0 && Environment.TickCount - began < 2)
            {
                System.Threading.Thread.Sleep(1); // a driver that does not wait, or a port that refused to be set
            }
            return n;
        }

        private int ReadNow(byte[] buffer)
        {
            int read;
            if (!ReadFile(handle, buffer, buffer.Length, out read, IntPtr.Zero))
            {
                var why = new Win32Exception(Marshal.GetLastWin32Error());
                throw new IOException(why.Message, why);
            }
            return read;
        }

        public void Dispose()
        {
            handle.Dispose();
        }
    }
}
