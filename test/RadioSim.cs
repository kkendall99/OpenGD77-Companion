// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The simulated radio: md9600/hosttest/radiosim, the firmware's own code built
// for this PC, driven over its standard input and output. The protocol is
// described at the top of md9600/hosttest/radiosim.c.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public sealed class RadioSim : IDisposable
    {
        private readonly Process process;
        private readonly Stream toSim;
        private readonly Stream fromSim;
        private readonly StringBuilder stderr = new StringBuilder();

        public long Clock { get; private set; }               // the radio's milliseconds
        public readonly List<byte> FromRadio = new List<byte>(); // sent by the radio, not yet read by the PC
        public readonly List<byte[]> OnAir = new List<byte[]>();  // frames the radio transmitted
        public readonly List<byte> ToRadio = new List<byte>();    // everything the PC has written to the radio
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Played = new List<string>();  // each time the radio stopped playing the PC's sound into its transmitter: "samples=n cycles=c peak=p"
        public readonly List<byte[]> DmrOnAir = new List<byte[]>(); // each DMR data transmission the radio made: its bursts as the 0B frame gives them (register 0x50 value, length, bytes)

        public RadioSim(string binary)
        {
            var start = new ProcessStartInfo(binary)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            process = Process.Start(start);
            process.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    lock (stderr)
                    {
                        stderr.AppendLine(e.Data);
                    }
                }
            };
            process.BeginErrorReadLine();
            toSim = process.StandardInput.BaseStream;
            fromSim = process.StandardOutput.BaseStream;
        }

        public string Stderr
        {
            get { lock (stderr) { return stderr.ToString(); } }
        }

        public void Write(byte[] data)
        {
            ToRadio.AddRange(data);
            for (int from = 0; from < data.Length; from += 60000)
            {
                int n = Math.Min(60000, data.Length - from);
                byte[] part = new byte[n];
                Array.Copy(data, from, part, 0, n);
                Command('W', part);
            }
        }

        public void Run(int ms)
        {
            Command('T', BitConverter.GetBytes((uint)ms));
        }

        // "FROM>TO,DIGI:info" on the air; the radio hears it.
        public void Air(string packet)
        {
            Command('A', Encoding.Latin1.GetBytes(packet)); // one byte per character, so that any byte can be sent
        }

        public void Set(string keyValue)
        {
            Command('S', Encoding.ASCII.GetBytes(keyValue));
        }

        // The radio hears a tone for so long, with its speaker on: on its FM
        // channel, or as the sound of a DMR call (mode=DMR first). The radio's
        // main loop runs meanwhile, and the PC collects what it sends.
        public void Tone(bool dmr, int hz, int ms, int amplitude)
        {
            string text = hz.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + ms.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                          amplitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Command(dmr ? 'D' : 'N', Encoding.ASCII.GetBytes(text));
        }

        // DTMF or Morse on the air ("dtmf:147*0#", "morse:DE W7ABC"), decoded by
        // the radio, and the pause that ends it.
        public void Code(string kindAndText)
        {
            Command('C', Encoding.ASCII.GetBytes(kindAndText));
        }

        // DMR data bursts on the air, heard by the radio one every 60ms: each
        // the kind as the chip names it, the flags of the 0A frame's byte 1,
        // and its 12, 18 or 24 bytes.
        public void Bursts(IEnumerable<byte[]> bursts)
        {
            var all = new List<byte>();
            foreach (byte[] b in bursts)
            {
                all.AddRange(b);
            }
            Command('B', all.ToArray());
        }

        private void Command(char type, byte[] data)
        {
            byte[] head = { (byte)type, (byte)(data.Length & 0xFF), (byte)(data.Length >> 8) };
            toSim.Write(head, 0, 3);
            toSim.Write(data, 0, data.Length);
            toSim.Flush();

            for (;;)
            {
                byte[] h = ReadExactly(3);
                int len = h[1] | (h[2] << 8);
                byte[] body = ReadExactly(len);

                switch ((char)h[0])
                {
                    case 'R':
                        FromRadio.AddRange(body);
                        break;
                    case 'O':
                        OnAir.Add(body);
                        break;
                    case 'E':
                        Errors.Add(Encoding.ASCII.GetString(body));
                        break;
                    case 'P':
                        Played.Add(Encoding.ASCII.GetString(body));
                        break;
                    case 'M':
                        DmrOnAir.Add(body);
                        break;
                    case 'K':
                        Clock = BitConverter.ToUInt32(body, 0);
                        return;
                    default:
                        throw new InvalidDataException("radiosim sent message type " + h[0]);
                }
            }
        }

        private byte[] ReadExactly(int len)
        {
            byte[] b = new byte[len];
            int got = 0;
            while (got < len)
            {
                int n = fromSim.Read(b, got, len - got);
                if (n <= 0)
                {
                    throw new EndOfStreamException("radiosim stopped. Its output:\n" + Stderr);
                }
                got += n;
            }
            return b;
        }

        public void Dispose()
        {
            try
            {
                byte[] q = { (byte)'Q', 0, 0 };
                toSim.Write(q, 0, 3);
                toSim.Flush();
                toSim.Close();
                process.WaitForExit(5000);
            }
            catch (Exception)
            {
                // It may already have gone.
            }
            if (!process.HasExited)
            {
                process.Kill();
            }
            process.Dispose();
        }
    }

    // The time the companion sees is the radio's: both run off the same clock.
    public sealed class SimClock : IClock
    {
        private readonly RadioSim sim;

        public SimClock(RadioSim sim)
        {
            this.sim = sim;
        }

        public long NowMs { get { return sim.Clock; } }
    }

    // The serial port the radio shows as. Opening it is the PC starting to read
    // what the radio sends; closing it, stopping.
    public sealed class SimRadioPort : IRadioPort
    {
        private readonly RadioSim sim;
        private readonly World world;
        private bool closed;

        public SimRadioPort(RadioSim sim, World world, string portName)
        {
            this.sim = sim;
            this.world = world;
            PortName = portName;
            sim.FromRadio.Clear();
            sim.Set("reading=1");
        }

        public string PortName { get; }

        public void Write(byte[] data)
        {
            Check();
            if (!world.RadioMute)
            {
                sim.Write(data);
            }
        }

        public int Read(byte[] buffer, int waitMs)
        {
            int n = Read(buffer);
            if (n == 0)
            {
                sim.Run(waitMs);
                n = Read(buffer);
            }
            return n;
        }

        public int Read(byte[] buffer)
        {
            Check();
            if (world.RadioMute)
            {
                sim.FromRadio.Clear();
                return 0;
            }
            int n = Math.Min(buffer.Length, sim.FromRadio.Count);
            sim.FromRadio.CopyTo(0, buffer, 0, n);
            sim.FromRadio.RemoveRange(0, n);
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
            if (!closed)
            {
                closed = true;
                world.Opened.Remove(PortName);
                sim.Set("reading=0");
            }
        }
    }
}
