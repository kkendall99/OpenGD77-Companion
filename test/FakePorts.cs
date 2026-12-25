// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// A PC's serial ports, as the tests want them: the simulated MD-9600, and
// devices that are not it - a handheld with the same name, a port another
// program holds, an MD-9600 with firmware that has no link, a port that says
// nothing, a port with another name.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public sealed class ManualClock : IClock
    {
        public long NowMs { get; set; }
    }

    public sealed class World : IPortSystem
    {
        private sealed class Device
        {
            public string PortName;
            public string DeviceName;
            public bool Present;
            public Func<World, string, IRadioPort> Open;
        }

        private readonly List<Device> devices = new List<Device>();
        public readonly HashSet<string> Opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool RadioMute { get; set; } // the radio stops answering, the port stays
        public bool ListFails { get; set; } // listing the ports throws

        public void Add(string portName, string deviceName, Func<World, string, IRadioPort> open)
        {
            devices.Add(new Device { PortName = portName, DeviceName = deviceName, Present = true, Open = open });
        }

        public void SetPresent(string portName, bool present)
        {
            foreach (Device d in devices)
            {
                if (d.PortName == portName)
                {
                    d.Present = present;
                }
            }
        }

        public bool IsPresent(string portName)
        {
            foreach (Device d in devices)
            {
                if (d.PortName == portName && d.Present)
                {
                    return true;
                }
            }
            return false;
        }

        public IList<SerialPortEntry> ListPorts()
        {
            if (ListFails)
            {
                throw new IOException("listing failed");
            }
            var list = new List<SerialPortEntry>();
            foreach (Device d in devices)
            {
                if (d.Present)
                {
                    list.Add(new SerialPortEntry(d.PortName, d.DeviceName));
                }
            }
            return list;
        }

        public IRadioPort Open(string portName)
        {
            foreach (Device d in devices)
            {
                if (d.PortName == portName && d.Present)
                {
                    if (Opened.Contains(portName))
                    {
                        throw new PortInUseException(portName, null);
                    }
                    IRadioPort p = d.Open(this, portName);
                    Opened.Add(portName);
                    return p;
                }
            }
            throw new FileNotFoundException("The port '" + portName + "' does not exist.");
        }

        // Another program has it open.
        public static IRadioPort Busy(World w, string portName)
        {
            throw new PortInUseException(portName, new UnauthorizedAccessException("Access to the port '" + portName + "' is denied."));
        }
    }

    // A port that answers what is written to it by a rule: at once, or later.
    public sealed class ScriptPort : IRadioPort
    {
        private readonly World world;
        private readonly Func<ScriptPort, byte[], byte[]> answer;
        private readonly IClock clock;
        private readonly List<byte> inbox = new List<byte>();
        private readonly List<KeyValuePair<long, byte[]>> later = new List<KeyValuePair<long, byte[]>>();
        private bool closed;

        public ScriptPort(World world, string portName, Func<byte[], byte[]> answer)
            : this(world, portName, (p, d) => answer(d), null)
        {
        }

        public ScriptPort(World world, string portName, Func<ScriptPort, byte[], byte[]> answer, IClock clock)
        {
            this.world = world;
            this.answer = answer;
            this.clock = clock;
            PortName = portName;
        }

        public string PortName { get; }

        // Bytes that arrive this many milliseconds from now.
        public void Later(byte[] data, int ms)
        {
            later.Add(new KeyValuePair<long, byte[]>(clock.NowMs + ms, data));
        }

        public void Write(byte[] data)
        {
            Check();
            byte[] a = answer(this, data);
            if (a != null)
            {
                inbox.AddRange(a);
            }
        }

        public int Read(byte[] buffer, int waitMs)
        {
            int n = Read(buffer);
            var time = clock as ManualClock;
            if (n == 0 && time != null)
            {
                time.NowMs += waitMs;
                n = Read(buffer);
            }
            return n;
        }

        public int Read(byte[] buffer)
        {
            Check();
            for (int i = 0; i < later.Count; i++)
            {
                if (later[i].Key <= clock.NowMs)
                {
                    inbox.AddRange(later[i].Value);
                    later.RemoveAt(i);
                    i--;
                }
            }
            int n = Math.Min(buffer.Length, inbox.Count);
            inbox.CopyTo(0, buffer, 0, n);
            inbox.RemoveRange(0, n);
            return n;
        }

        private void Check()
        {
            if (closed)
            {
                throw new ObjectDisposedException(PortName);
            }
            if (!world.IsPresent(PortName))
            {
                throw new IOException("The device does not recognize the command.");
            }
        }

        public void Dispose()
        {
            closed = true;
            world.Opened.Remove(PortName);
        }
    }

    public static class Radios
    {
        // The answer to the radio-information read: R, 0, 46, then 46 bytes.
        public static byte[] IdentityReply(int radioType, string commit = "1a2b3c4", string buildDate = "20261205143000")
        {
            var b = new List<byte> { (byte)'R', 0, 46 };
            b.AddRange(BitConverter.GetBytes((uint)3));          // structure version
            b.AddRange(BitConverter.GetBytes((uint)radioType));
            b.AddRange(Fixed(commit, 16));
            b.AddRange(Fixed(buildDate, 16));
            b.AddRange(BitConverter.GetBytes((uint)0x2D2D2D2D)); // flash id: four '-' to tempt a careless reader
            b.AddRange(BitConverter.GetBytes((ushort)0));
            return b.ToArray();
        }

        private static byte[] Fixed(string text, int size)
        {
            byte[] b = new byte[size];
            byte[] t = Encoding.ASCII.GetBytes(text);
            Array.Copy(t, b, Math.Min(size, t.Length));
            return b;
        }

        private static bool IsIdentityRequest(byte[] data)
        {
            return data.Length >= 2 && data[0] == (byte)'R' && data[1] == 9;
        }

        private static readonly byte[] Minus = { (byte)'-' };

        // Any OpenGD77 radio without the link: it answers the read, and '-' to
        // anything it does not understand, HELLO included.
        public static Func<byte[], byte[]> WithoutLink(int radioType)
        {
            return data => IsIdentityRequest(data) ? IdentityReply(radioType) : Minus;
        }

        // An MD-9600 that answers the read and nothing else.
        public static Func<byte[], byte[]> QuietAfterRead()
        {
            return data => IsIdentityRequest(data) ? IdentityReply(5) : null;
        }

        public static Func<byte[], byte[]> Silent()
        {
            return data => null;
        }

        public const int Md9600 = 5;
        public const int Uv390 = 6;
    }
}
