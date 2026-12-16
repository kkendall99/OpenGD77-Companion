// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// KISS, the framing packet modems have used to talk to computers since the
// 1980s: C0, a command byte, the data with C0 and DB escaped, C0. The radio's
// side is md9600/.../functions/aprsKiss.c; the agreement between the two is
// docs/development.md, section 4.

using System.Collections.Generic;
using System.Text;

namespace OpenGD77Companion.Core
{
    public static class Kiss
    {
        public const byte Fend = 0xC0;
        public const byte Fesc = 0xDB;
        public const byte Tfend = 0xDC;
        public const byte Tfesc = 0xDD;

        public const byte CommandData = 0x00;      // a packet, either way
        public const byte CommandPersistence = 0x02; // to the radio: how readily a waiting packet takes a free slot, one byte
        public const byte CommandCompanion = 0x06; // HELLO, INFO, TX: the companion's own messages
        public const byte CommandSound = 0x07;     // from the radio only: a frame of what it is playing (Sound.cs)
        public const byte CommandTalk = 0x08;      // to the radio only: a frame of this PC's sound, for its transmitter (Talk.cs)
        public const byte CommandSweep = 0x09;     // from the radio only: readings of its band scan, for the waterfall (Sweep.cs)
        public const byte CommandDmrHeard = 0x0A;  // from the radio only: DMR data bursts it heard (DmrData.cs)
        public const byte CommandDmrSend = 0x0B;   // to the radio only: DMR data bursts for it to send

        public static byte[] Encode(byte command, byte[] data)
        {
            var output = new List<byte>(data.Length + 8) { Fend, command };
            foreach (byte b in data)
            {
                if (b == Fend) { output.Add(Fesc); output.Add(Tfend); }
                else if (b == Fesc) { output.Add(Fesc); output.Add(Tfesc); }
                else { output.Add(b); }
            }
            output.Add(Fend);
            return output.ToArray();
        }

        public static byte[] EncodeText(string text)
        {
            return Encode(CommandCompanion, Encoding.ASCII.GetBytes(text));
        }
    }

    public sealed class KissFrame
    {
        public KissFrame(byte command, byte[] data)
        {
            Command = command;
            Data = data;
        }

        public byte Command { get; }
        public byte[] Data { get; }

        public bool IsPacket { get { return (Command & 0x0F) == Kiss.CommandData; } }
        public bool IsCompanionMessage { get { return (Command & 0x0F) == Kiss.CommandCompanion; } }
        public bool IsSound { get { return (Command & 0x0F) == Kiss.CommandSound; } }
        public bool IsSweep { get { return (Command & 0x0F) == Kiss.CommandSweep; } }
        public bool IsDmrData { get { return (Command & 0x0F) == Kiss.CommandDmrHeard; } }
        public bool IsDmrSend { get { return (Command & 0x0F) == Kiss.CommandDmrSend; } }
        public string Text { get { return Encoding.ASCII.GetString(Data); } }
    }

    // Splits what the radio sends into KISS frames and the bytes between frames
    // (the answers to CPS requests). Works on the stream as it comes, in pieces
    // of any size. A frame starts at a C0 and ends at the next C0 after at least
    // one byte; C0 C0 is an empty frame and is passed over, as the radio does.
    public sealed class KissReader
    {
        private enum State { Outside, Open, Body, Escape }

        private State state = State.Outside;
        private readonly List<byte> body = new List<byte>();

        public const int MaxFrame = 1100; // longer than anything either side sends; more is thrown away

        public void Push(byte[] data, int count, List<KissFrame> frames, List<byte> loose)
        {
            for (int i = 0; i < count; i++)
            {
                byte b = data[i];

                switch (state)
                {
                    case State.Outside:
                        if (b == Kiss.Fend) { state = State.Open; }
                        else if (loose != null) { loose.Add(b); }
                        break;

                    case State.Open:
                        if (b != Kiss.Fend)
                        {
                            body.Clear();
                            body.Add(b); // the command byte
                            state = State.Body;
                        }
                        break;

                    case State.Body:
                        if (b == Kiss.Fend)
                        {
                            End(frames);
                        }
                        else if (b == Kiss.Fesc)
                        {
                            state = State.Escape;
                        }
                        else
                        {
                            Add(b);
                        }
                        break;

                    case State.Escape:
                        if (b == Kiss.Fend)
                        {
                            End(frames);
                        }
                        else
                        {
                            Add(b == Kiss.Tfend ? Kiss.Fend : (b == Kiss.Tfesc ? Kiss.Fesc : b));
                            state = State.Body;
                        }
                        break;
                }
            }
        }

        public void Reset()
        {
            state = State.Outside;
            body.Clear();
        }

        private void Add(byte b)
        {
            if (body.Count < MaxFrame)
            {
                body.Add(b);
            }
        }

        private void End(List<KissFrame> frames)
        {
            if (body.Count > 0 && body.Count < MaxFrame)
            {
                byte[] data = new byte[body.Count - 1];
                body.CopyTo(1, data, 0, data.Length);
                frames.Add(new KissFrame(body[0], data));
            }
            body.Clear();
            state = State.Outside;
        }
    }
}
