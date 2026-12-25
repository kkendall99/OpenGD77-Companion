// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What the core needs from the machine it runs on: a clock, the list of serial
// ports, and an opened port. The Windows program gives it the real ones
// (app/WindowsPorts.cs); the tests give it the simulated radio.

using System;
using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    public interface IClock
    {
        long NowMs { get; }
    }

    public sealed class SerialPortEntry
    {
        public SerialPortEntry(string portName, string deviceName)
        {
            PortName = portName;
            DeviceName = deviceName ?? "";
        }

        public string PortName { get; }   // COM7
        public string DeviceName { get; } // OpenGD77 (COM7), as Windows names the device; "" when it gives none
    }

    public interface IPortSystem
    {
        // Every serial port present now, with its device name.
        IList<SerialPortEntry> ListPorts();

        // Throws PortInUseException when another program has the port open.
        IRadioPort Open(string portName);
    }

    public interface IRadioPort : IDisposable
    {
        string PortName { get; }

        // Both throw when the port has gone (cable out, radio off).
        void Write(byte[] data);
        int Read(byte[] buffer); // what has arrived, without waiting; 0 when nothing has
        int Read(byte[] buffer, int waitMs); // the same, but waits up to waitMs for something to arrive
    }

    public sealed class PortInUseException : Exception
    {
        public PortInUseException(string portName, Exception inner)
            : base(portName + " is in use by another program", inner)
        {
        }
    }

    // Decided by the user, 5 December 2026: the radio is a serial port whose
    // device name contains "opengd77", whatever the case (as grep -i would find it).
    public static class PortRules
    {
        public const string NameMark = "opengd77";

        public static bool LooksLikeRadio(string deviceName)
        {
            return (deviceName ?? "").ToLowerInvariant().Contains(NameMark);
        }
    }
}
