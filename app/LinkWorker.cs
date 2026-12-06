// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The link runs on a thread of its own, so that looking up port names or a
// slow port never holds up the window. Everything it reports reaches the
// window on the window's thread, and everything the window asks of it (a
// frame to send, the zones, a change of channel) waits in a queue for the
// link's next pass: the window never waits for the link (README trap 16).

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed class LinkSnapshot
    {
        public LinkPhase State;
        public string StatusLine;
        public string PortName;
        public RadioIdentity Identity;
        public RadioStatus Radio;
        public RadioMeter Meter;      // the radio's lights and signal meter; the window looks at it many times a second
        public long PacketsReceived;
        public long FramesSent;
        public int Waiting;           // frames of ours the radio has not yet answered for
    }

    public sealed class LinkWorker : IDisposable
    {
        private const int TickMs = 20;

        private readonly Control ui;
        private readonly Connection link;
        private readonly object gate = new object();
        private readonly Thread thread;
        private volatile bool stopping;
        private volatile LinkSnapshot latest;
        private readonly ConcurrentQueue<Action> commands = new ConcurrentQueue<Action>();

        public event Action<string> StatusChanged;
        public event Action<Ax25Frame, byte[], DateTime> PacketReceived;
        public event Action<string> Detail;
        public event Action<Ax25Frame, string> SendFinished;
        public event Action<List<RadioZone>> ZonesListed;
        public event Action<int, List<RadioChannel>> ChannelsListed;
        public event Action<int, int, string> SelectFinished;
        public event Action<string, string> ScanFinished;
        public event Action<string, string, string> SetFinished;

        // The PC's serial ports, given where to report how it found their
        // names. The preview (companion/preview) puts a pretend radio here, so
        // that the window can be looked at on a PC with no radio.
        internal static Func<Action<string>, IPortSystem> PortsFor = detail =>
        {
            var ports = new WindowsPorts();
            ports.Detail += detail;
            return ports;
        };

        public LinkWorker(Control ui)
        {
            this.ui = ui;
            IPortSystem ports = PortsFor(text => Post(() => Detail?.Invoke(text)));
            link = new Connection(ports, new StopwatchClock());

            link.Detail += text => Post(() => Detail?.Invoke(text));
            link.StatusChanged += () =>
            {
                string text = link.StatusLine;
                Post(() => StatusChanged?.Invoke(text));
            };
            link.PacketReceived += (frame, bytes) =>
            {
                DateTime when = DateTime.UtcNow;
                Post(() => PacketReceived?.Invoke(frame, bytes, when));
            };
            link.SendFinished += (frame, result) => Post(() => SendFinished?.Invoke(frame, result));
            link.ZonesListed += zones => Post(() => ZonesListed?.Invoke(zones));
            link.ChannelsListed += (zone, list) => Post(() => ChannelsListed?.Invoke(zone, list));
            link.SelectFinished += (zone, channel, result) => Post(() => SelectFinished?.Invoke(zone, channel, result));
            link.ScanFinished += (what, result) => Post(() => ScanFinished?.Invoke(what, result));
            link.SetFinished += (what, value, result) => Post(() => SetFinished?.Invoke(what, value, result));

            thread = new Thread(Run) { IsBackground = true, Name = "Radio link" };
        }

        public void Start()
        {
            thread.Start();
        }

        // A frame for the radio to transmit, at the front of the queue when first.
        // False when the link is not up, as far as the last pass knew; if it goes
        // down before the frame is taken, SendFinished says "link lost".
        public bool Send(Ax25Frame frame, bool first)
        {
            LinkSnapshot s = latest;
            if (s == null || s.State != LinkPhase.Connected)
            {
                return false;
            }
            commands.Enqueue(() =>
            {
                if (!link.Send(frame, first))
                {
                    Post(() => SendFinished?.Invoke(frame, "link lost"));
                }
            });
            return true;
        }

        // Takes a frame back, if it has not reached the radio yet: SendFinished
        // then says "withdrawn" for it (Connection.Withdraw).
        public void Withdraw(Ax25Frame frame)
        {
            commands.Enqueue(() => link.Withdraw(frame));
        }

        public void RequestZones()
        {
            commands.Enqueue(() =>
            {
                if (!link.RequestZones())
                {
                    Post(() => ZonesListed?.Invoke(null));
                }
            });
        }

        public void RequestChannels(int zone)
        {
            commands.Enqueue(() =>
            {
                if (!link.RequestChannels(zone))
                {
                    Post(() => ChannelsListed?.Invoke(zone, null));
                }
            });
        }

        public void Select(int zone, int channel)
        {
            commands.Enqueue(() =>
            {
                if (!link.Select(zone, channel))
                {
                    Post(() => SelectFinished?.Invoke(zone, channel, "link lost"));
                }
            });
        }

        // The radio's scan: Connection.ScanStart, ScanStop, ScanNuisance or
        // ScanContinue. ScanFinished answers, on the window's thread.
        public void Scan(string what)
        {
            commands.Enqueue(() =>
            {
                if (!link.Scan(what))
                {
                    Post(() => ScanFinished?.Invoke(what, "link lost"));
                }
            });
        }

        // The mode, the power and the squelch of the channel the radio is on,
        // and its VFO tuned to a frequency: SetFinished answers, on the
        // window's thread, with Connection.SetMode and so on, what was asked
        // for, and "ok" or why not.
        public void Mode(string mode)
        {
            commands.Enqueue(() =>
            {
                if (!link.Mode(mode))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetMode, mode, "link lost"));
                }
            });
        }

        public void Power(int milliwatts)
        {
            commands.Enqueue(() =>
            {
                if (!link.Power(milliwatts))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetPower, milliwatts.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void Squelch(int squelch)
        {
            commands.Enqueue(() =>
            {
                if (!link.Squelch(squelch))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetSquelch, squelch.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void Tune(long hz, string mode, int squelch)
        {
            commands.Enqueue(() =>
            {
                if (!link.Tune(hz, mode, squelch))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTune, hz.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        // The link as it stood after its last pass. Taken without waiting for
        // the link's thread, which may be in a slow port lookup or a write:
        // the window must never wait for it. Null before the first pass.
        public LinkSnapshot Snapshot()
        {
            return latest;
        }

        private LinkSnapshot Take()
        {
            return new LinkSnapshot
            {
                State = link.State,
                StatusLine = link.StatusLine,
                PortName = link.PortName,
                Identity = link.Identity,
                Radio = link.Radio,
                Meter = link.Meter,
                PacketsReceived = link.PacketsReceived,
                FramesSent = link.FramesSent,
                Waiting = link.Waiting,
            };
        }

        private void Run()
        {
            while (!stopping)
            {
                try
                {
                    lock (gate)
                    {
                        Action command;
                        while (commands.TryDequeue(out command))
                        {
                            command();
                        }
                        link.Tick();
                        latest = Take();
                    }
                }
                catch (Exception e)
                {
                    Program.Problem(e);
                    string text = "Something unexpected went wrong in the link: " + e.Message + " (saved in problems.log)";
                    Post(() => Detail?.Invoke(text));
                    Thread.Sleep(1000);
                }
                Thread.Sleep(TickMs);
            }
        }

        private void Post(Action action)
        {
            try
            {
                if (ui.IsHandleCreated && !ui.IsDisposed)
                {
                    ui.BeginInvoke(action);
                }
            }
            catch (InvalidOperationException)
            {
                // The window is closing.
            }
        }

        public void Dispose()
        {
            stopping = true;
            if (thread.IsAlive)
            {
                thread.Join(700);
            }

            // If the link's thread is still stuck in something slow, the window
            // closes anyway: the end of the program closes the port.
            if (Monitor.TryEnter(gate, 300))
            {
                try
                {
                    link.Close();
                }
                finally
                {
                    Monitor.Exit(gate);
                }
            }
        }
    }
}
