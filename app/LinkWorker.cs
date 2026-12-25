// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The link runs on a thread of its own, so that looking up port names or a
// slow port never holds up the window. Everything it reports reaches the
// window on the window's thread, and everything the window asks of it (a
// frame to send, the zones, a change of channel) waits in a queue for the
// link's next pass: the window never waits for the link (README trap 16).
//
// What the radio is playing is played from here too (core/Sound.cs): its
// frames go from the link to the player on this thread, fifty a second, and
// never by way of the window, which may be busy drawing. The Audio page's
// recorder takes the same frames, and its recordings are played from here
// as well (core/Recordings.cs): while one plays, the radio's live sound is
// not, so that the two are not heard over each other.
//
// The PTT key's sound goes to the radio from here as well (core/Talk.cs):
// the microphone or the sound file is read on this thread and sent at once,
// so that the window's drawing never holds it up.
//
// SSTV pictures (core/Sstv.cs) are made from the radio's frames here too,
// while the Pictures page's Receive is on: the picture as it comes is copied
// for the window a few times a second, and a finished one is posted to it.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        public bool Listening;        // the radio's sound is wanted on this PC
        public bool SoundFlowing;     // and is arriving now
        public string SoundProblem;   // why it cannot be played here; null when nothing is wrong
        public string ListenRefusal;  // why the radio would not send it; null when it has not refused
        public bool RecordingNow;     // the squelch is open and what it hears will be kept: recording is on, or SAVE TRANSMISSION was pressed
        public bool HeldNow;          // the squelch is open and its sound is taken, kept or not
        public SaveState Save;        // what the deck's SAVE TRANSMISSION shows
        public string RecordingChannel;
        public long RecordingHz;
        public int RecordingMs;
        public double RecordingLevelDb = SoundRecorder.MeterFloorDb;   // the deck's meter while recording: SoundRecorder.LevelDb
        public double RecordingPeakDb = SoundRecorder.MeterFloorDb;
        public string ClipKey;        // the file of the recording playing or paused; null when none
        public bool ClipPlaying;
        public int ClipPositionMs;
        public int ClipLengthMs;
        public string ClipProblem;    // why a recording cannot be played here; null when nothing is wrong
        public bool TalkHeld;         // PTT has taken effect: the radio is asked, or on the air
        public bool TalkOnAir;        // the radio is transmitting this PC's sound
        public string TalkProblem;    // why the last press did not go out, or ended early; null when nothing is wrong
        public SstvMode PictureMode;  // the SSTV picture coming in; null when none is
        public int PictureRows;       // its rows so far
        public int[] PicturePixels;   // a copy of it, renewed a few times a second; never changed once given
        public int TalkPresses;       // the presses of PTT the link has taken, so that a problem is known to be the last one's
        public bool WritingNames;     // the names list is being written into the radio (the State is then not Connected)
        public int NamesPercent;
        public int NamesSecondsLeft;  // -1 while not known
        public DecodeState Decode;    // Decode Channel: what is there now
        public DmrCall DmrCall;       // the DMR station talking now, a copy; null when nobody is (firmware v1.9 and later)
    }

    public sealed class LinkWorker : IDisposable
    {
        private const int TickMs = 20;

        private readonly Control ui;
        private readonly Connection link;
        private readonly SoundPlayer player;
        private readonly SoundRecorder recorder;
        private readonly DmrCallTracker calls;
        private readonly DecodeSession decode;
        private readonly ClipPlayer clip;
        private readonly Talker talker;
        private readonly IClock time;
        private int talkPresses;
        private bool listenOn, recordOn, picturesOn;
        private readonly SstvReceiver sstv = new SstvReceiver();
        private int sstvVersionCopied = -1;
        private long sstvCopiedAt;
        private int[] sstvCopy;
        private const int PictureCopyMs = 300;
        private bool clipWasPlaying;
        private readonly object gate = new object();
        private readonly Thread thread;
        private volatile bool stopping;
        private volatile LinkSnapshot latest;
        private readonly ConcurrentQueue<Action> commands = new ConcurrentQueue<Action>();
        private int asked;                    // requests handed to the link's thread: the API sees whether the window asked
        private volatile bool apiSoundOn;     // a program is taking the radio's sound through the API
        private readonly object apiSoundGate = new object();
        private Action<short[]> apiSound;     // called on the link's thread with each frame's samples

        public event Action<string> StatusChanged;
        public event Action<Ax25Frame, byte[], DateTime, HeardOn> PacketReceived;
        public event Action<string> Detail;
        public event Action<Ax25Frame, string> SendFinished;
        public event Action<List<RadioZone>> ZonesListed;
        public event Action<int, List<RadioZone>> ZonesOfListed;   // a channel's number, and the zones it is in
        public event Action<int, List<RadioChannel>> ChannelsListed;
        public event Action<List<RadioTgList>> TgListsListed;
        public event Action<int, int, string> SelectFinished;
        public event Action<string, string> ScanFinished;
        public event Action<string, string, string> SetFinished;
        public event Action<string, string> SweepFinished;   // Connection.SweepStartWord or SweepStopWord, then "ok" or why not
        public event Action<string> SweepEnded;              // the radio ended its band scan, and why
        public event Action<string, string> CrossbandFinished; // Connection.CrossbandStartWord or CrossbandStopWord, then "ok" or why not
        public event Action<string> CrossbandEnded;            // the radio ended its crossband, and why
        public event Action<DecodeItem> Decoded;               // Decode Channel has made something out
        public event Action<SweepFrame, long> SweepReceived; // readings of the band scan, and when they came (Clock.Now)
        public event Action<Recording> RecordingMade;
        public event Action<string> ClipEnded;
        public event Action<SstvPicture, HeardOn> PictureReceived;
        public event Action<DmrCall> DmrCallBegan;    // a DMR station began talking
        public event Action<DmrCall> DmrCallChanged;  // its name came, a second in
        public event Action<DmrCall> DmrCallEnded;    // it stopped, and is written in dmr.log
        public event Action<HeardCode> CodeHeard;     // DTMF or Morse the radio decoded, already written in codes.log
        public event Action<DmrPacket, bool> DmrPacketReceived; // a DMR message put together, and whether its receipt was sent (firmware with link version 15)
        public event Action<string, bool> NamesFinished;        // the names list is in the radio (Connection.NamesOk), or why it is not; whether it was begun: the radio's old list is then gone
        public event Action<DmrJob, string> DmrSendFinished;    // what became of a DMR transmission: "ok", or why not

        // The PC's serial ports, given where to report how it found their
        // names. The preview (companion/preview) puts a pretend radio here, so
        // that the window can be looked at on a PC with no radio.
        internal static Func<Action<string>, IPortSystem> PortsFor = detail =>
        {
            var ports = new WindowsPorts();
            ports.Detail += detail;
            return ports;
        };

        // This PC's sound output. The preview puts one here that plays nothing.
        internal static Func<ISoundDevice> SoundFor = () => new SoundOut();

        // The same, for playing a recording: a device of its own.
        internal static Func<ISoundDevice> ClipSoundFor = () => new SoundOut();

        public LinkWorker(Control ui)
        {
            this.ui = ui;
            IPortSystem ports = PortsFor(text => Post(() => Detail?.Invoke(text)));
            time = new StopwatchClock();
            link = new Connection(ports, time);
            talker = new Talker(link);
            player = new SoundPlayer(SoundFor(), time);
            player.Detail += text => Post(() => Detail?.Invoke(text));
            recorder = new SoundRecorder(Path.Combine(Program.DataFolder, RecordingList.FolderName), time);
            recorder.Detail += text => Post(() => Detail?.Invoke(text));
            recorder.Finished += r => Post(() => RecordingMade?.Invoke(r));
            recorder.Hold = true; // always, so that SAVE TRANSMISSION has something to keep with recording off
            link.Listen(SoundWanted());
            clip = new ClipPlayer(ClipSoundFor(), time);
            clip.Ended += key => Post(() => ClipEnded?.Invoke(key));
            decode = new DecodeSession(time, (what, look) => link.Decode(what, look), frame =>
            {
                if (!clip.Playing)
                {
                    player.Take(frame);
                }
            });
            decode.Decoded += item =>
            {
                HeardOn on = HeardOn.From(link.Radio);
                bool forPictures = item.Picture != null && !picturesOn; // the Pictures page keeps it as well; with its Receive on, it has it already
                Post(() =>
                {
                    Decoded?.Invoke(item);
                    if (forPictures)
                    {
                        PictureReceived?.Invoke(item.Picture, on);
                    }
                });
            };
            link.DecodeFinished += (what, result) => decode.OnAnswer(what, result);
            link.DecodeEnded += why => decode.OnEnded(why);
            link.SoundReceived += frame =>
            {
                if (!decode.Open && !clip.Playing)
                {
                    player.Take(frame);
                }
                decode.OnSound(frame);
                recorder.Take(frame, link.Radio, link.Call);
                sstv.Take(frame, time.NowMs);
                GiveApiSound(frame);
            };
            sstv.Decoder.Finished += picture =>
            {
                HeardOn on = HeardOn.From(link.Radio);
                Post(() => PictureReceived?.Invoke(picture, on));
            };
            link.PacketReceived += (frame, bytes) => recorder.PacketHeard();
            link.PacketReceived += (frame, bytes) => decode.OnItem(new DecodeItem { Kind = DecodeKind.Aprs, WhenUtc = DateTime.UtcNow, Frame = frame, Dbm = link.LastPacketDbm });
            link.OtherPacketReceived += frame => decode.OnItem(new DecodeItem { Kind = DecodeKind.Packet, WhenUtc = DateTime.UtcNow, Frame = frame });
            link.DmrPacketReceived += (packet, receipt) => decode.OnItem(new DecodeItem { Kind = DecodeKind.DmrData, WhenUtc = DateTime.UtcNow, Message = packet });
            calls = new DmrCallTracker(Program.DataFolder, time);
            calls.Began += call => Post(() => DmrCallBegan?.Invoke(call));
            calls.Changed += call => Post(() => DmrCallChanged?.Invoke(call));
            calls.Ended += call => Post(() => DmrCallEnded?.Invoke(call));
            calls.Began += DecodeCall;
            calls.Changed += DecodeCall;
            calls.Ended += DecodeCall;
            calls.Detail += text => Post(() => Detail?.Invoke(text));
            link.CallChanged += talker => calls.OnCall(talker, link.Radio, link.Meter);
            link.MeterChanged += meter => calls.OnMeter(meter);
            link.MeterChanged += meter => decode.OnMeter(meter);
            link.CodeHeard += code =>
            {
                decode.OnItem(new DecodeItem { Kind = (code.Kind == HeardCodeKind.Morse) ? DecodeKind.Morse : DecodeKind.Dtmf, WhenUtc = code.StartUtc, Code = code, Dbm = code.Dbm });
                string problem = HeardCodeList.Append(Program.DataFolder, code);
                if (problem != null)
                {
                    Post(() => Detail?.Invoke("It could not be written in " + HeardCodeList.FileName + ": " + problem));
                }
                Post(() => CodeHeard?.Invoke(code));
            };

            link.Detail += text => Post(() => Detail?.Invoke(text));
            link.StatusChanged += () =>
            {
                string text = link.StatusLine;
                Post(() => StatusChanged?.Invoke(text));
            };
            link.PacketReceived += (frame, bytes) =>
            {
                DateTime when = DateTime.UtcNow;
                HeardOn on = HeardOn.From(link.Radio, link.LastPacketDbm); // where the radio is as it comes in, not by the time the window takes it
                Post(() => PacketReceived?.Invoke(frame, bytes, when, on));
            };
            link.SendFinished += (frame, result) => Post(() => SendFinished?.Invoke(frame, result));
            link.DmrPacketReceived += (packet, receipt) => Post(() => DmrPacketReceived?.Invoke(packet, receipt));
            link.DmrSendFinished += (job, result) => Post(() => DmrSendFinished?.Invoke(job, result));
            link.ZonesListed += zones => Post(() => ZonesListed?.Invoke(zones));
            link.ZonesOfListed += (channel, zones) => Post(() => ZonesOfListed?.Invoke(channel, zones));
            link.ChannelsListed += (zone, list) => Post(() => ChannelsListed?.Invoke(zone, list));
            link.TgListsListed += list => Post(() => TgListsListed?.Invoke(list));
            link.SelectFinished += (zone, channel, result) => Post(() => SelectFinished?.Invoke(zone, channel, result));
            link.ScanFinished += (what, result) => Post(() => ScanFinished?.Invoke(what, result));
            link.SetFinished += (what, value, result) => Post(() => SetFinished?.Invoke(what, value, result));
            link.SweepFinished += (what, result) => Post(() => SweepFinished?.Invoke(what, result));
            link.SweepEnded += why => Post(() => SweepEnded?.Invoke(why));
            link.CrossbandFinished += (what, result) => Post(() => CrossbandFinished?.Invoke(what, result));
            link.CrossbandEnded += why => Post(() => CrossbandEnded?.Invoke(why));
            link.NamesFinished += result => Post(() => NamesFinished?.Invoke(result, true));
            link.SweepReceived += frame =>
            {
                long when = Clock.Now; // as it came, not when the window gets to it: the lines are timed by it
                Post(() => SweepReceived?.Invoke(frame, when));
            };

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
            Do(() =>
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
            Do(() => link.Withdraw(frame));
        }

        // A DMR transmission for the radio (Connection.DmrSend), as Send.
        public bool DmrSend(DmrJob job, bool first)
        {
            LinkSnapshot s = latest;
            if (s == null || s.State != LinkPhase.Connected)
            {
                return false;
            }
            Do(() =>
            {
                if (!link.DmrSend(job, first))
                {
                    Post(() => DmrSendFinished?.Invoke(job, "link lost"));
                }
            });
            return true;
        }

        public void DmrWithdraw(DmrJob job)
        {
            Do(() => link.DmrWithdraw(job));
        }

        // The names list into the radio (Push to radio), and stopped.
        // NamesFinished answers.
        public void PushNames(RadioNames list)
        {
            Do(() =>
            {
                string problem = link.PushNames(list);
                if (problem != null)
                {
                    Post(() => NamesFinished?.Invoke(problem, false));
                }
            });
        }

        public void StopNames()
        {
            Do(() => link.StopNames());
        }

        public void RequestZones()
        {
            Do(() =>
            {
                if (!link.RequestZones())
                {
                    Post(() => ZonesListed?.Invoke(null));
                }
            });
        }

        public void RequestChannels(int zone)
        {
            Do(() =>
            {
                if (!link.RequestChannels(zone))
                {
                    Post(() => ChannelsListed?.Invoke(zone, null));
                }
            });
        }

        public void RequestTgLists()
        {
            Do(() =>
            {
                if (!link.RequestTgLists())
                {
                    Post(() => TgListsListed?.Invoke(null));
                }
            });
        }

        // A zone or a channel added to the radio's codeplug (the New key):
        // SetFinished answers, with Connection.SetNewZone or SetNewChannel and
        // the name.
        public void NewZone(string name)
        {
            Do(() =>
            {
                if (!link.NewZone(name))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetNewZone, name, "link lost"));
                }
            });
        }

        // A channel's talk groups: TG list number written (the New window).
        // SetFinished answers, with Connection.SetTgList and the name.
        public void SetTalkGroups(int number, string name, List<int> talkGroups)
        {
            var copy = new List<int>(talkGroups);
            Do(() =>
            {
                if (!link.SetTalkGroups(number, name, copy))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTgList, name, "link lost"));
                }
            });
        }

        // A talk group's name (the New window). SetFinished answers, with
        // Connection.SetTgName and the name.
        public void NameTalkGroup(int talkGroup, string name)
        {
            Do(() =>
            {
                if (!link.NameTalkGroup(talkGroup, name))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTgName, name, "link lost"));
                }
            });
        }

        // The zones a channel is in; ZonesOfListed answers.
        public void RequestZonesOf(int channel)
        {
            Do(() =>
            {
                if (!link.RequestZonesOf(channel))
                {
                    Post(() => ZonesOfListed?.Invoke(channel, null));
                }
            });
        }

        // A channel put in a zone or taken out of it (the Edit window's
        // Zones). SetFinished answers, with Connection.SetZoneAdd or
        // SetZoneDrop and "<zone> <channel>".
        public void ZoneChannel(int zone, int channel, bool add)
        {
            Do(() =>
            {
                if (!link.ZoneChannel(zone, channel, add))
                {
                    Post(() => SetFinished?.Invoke(add ? Connection.SetZoneAdd : Connection.SetZoneDrop,
                                                   zone.ToString(CultureInfo.InvariantCulture) + " " + channel.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        // A channel deleted from the radio. SetFinished answers, with
        // Connection.SetDeleteChannel and the number.
        public void DeleteChannel(int channel)
        {
            Do(() =>
            {
                if (!link.DeleteChannel(channel))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetDeleteChannel, channel.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        // A zone renamed, or deleted. SetFinished answers, with
        // Connection.SetZoneName and "<zone> <name>", or SetDeleteZone and
        // the number.
        public void RenameZone(int zone, string name)
        {
            Do(() =>
            {
                if (!link.RenameZone(zone, name))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetZoneName, zone.ToString(CultureInfo.InvariantCulture) + " " + name, "link lost"));
                }
            });
        }

        public void DeleteZone(int zone)
        {
            Do(() =>
            {
                if (!link.DeleteZone(zone))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetDeleteZone, zone.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void AddChannel(NewChannel channel)
        {
            Do(() =>
            {
                if (!link.AddChannel(channel))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetNewChannel, channel.Name, "link lost"));
                }
            });
        }

        public void EditChannel(NewChannel channel)
        {
            Do(() =>
            {
                if (!link.EditChannel(channel))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetEditChannel, channel.Name, "link lost"));
                }
            });
        }

        public void Select(int zone, int channel)
        {
            Do(() =>
            {
                if (!link.Select(zone, channel))
                {
                    Post(() => SelectFinished?.Invoke(zone, channel, "link lost"));
                }
            });
        }

        // A channel, with the time slot, colour code and talk group a DMR
        // station was heard on (Connection.Select); SelectFinished answers.
        public void Select(int zone, int channel, int slot, int colourCode, int talkGroup)
        {
            Do(() =>
            {
                if (!link.Select(zone, channel, slot, colourCode, talkGroup))
                {
                    Post(() => SelectFinished?.Invoke(zone, channel, "link lost"));
                }
            });
        }

        // The VFO, where the radio has no channel for a DMR station
        // (Connection.TuneDmr); SetFinished answers as for Tune().
        public void TuneDmr(long hz, long txHz, int slot, int colourCode, int talkGroup)
        {
            Do(() =>
            {
                if (!link.TuneDmr(hz, txHz, slot, colourCode, talkGroup))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTune, hz.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        // The radio's scan: Connection.ScanStart, ScanStop, ScanNuisance or
        // ScanContinue. ScanFinished answers, on the window's thread.
        public void Scan(string what)
        {
            Do(() =>
            {
                if (!link.Scan(what))
                {
                    Post(() => ScanFinished?.Invoke(what, "link lost"));
                }
            });
        }

        // The scan for a tone, on the repeater's input when inputHz is not 0.
        public void ToneScan(long inputHz)
        {
            Do(() =>
            {
                if (!link.ToneScan(inputHz))
                {
                    Post(() => ScanFinished?.Invoke(Connection.ScanTone, "link lost"));
                }
            });
        }

        // The radio's band scan, for the Waterfall page: SweepFinished
        // answers, on the window's thread, and the readings come by
        // SweepReceived.
        public void Sweep(SweepPlan plan)
        {
            Do(() =>
            {
                if (!link.Sweep(plan))
                {
                    Post(() => SweepFinished?.Invoke(Connection.SweepStartWord, "link lost"));
                }
            });
        }

        public void SweepStop()
        {
            Do(() =>
            {
                if (!link.SweepStop())
                {
                    Post(() => SweepFinished?.Invoke(Connection.SweepStopWord, "link lost"));
                }
            });
        }

        // The radio's crossband repeater, for the Crossband page:
        // CrossbandFinished answers, on the window's thread, and what it is
        // doing is in the meter (RadioMeter.Crossband).
        public void Crossband(CrossbandPlan plan)
        {
            Do(() =>
            {
                if (!link.Crossband(plan))
                {
                    Post(() => CrossbandFinished?.Invoke(Connection.CrossbandStartWord, "link lost"));
                }
            });
        }

        public void CrossbandStop()
        {
            Do(() =>
            {
                if (!link.CrossbandStop())
                {
                    Post(() => CrossbandFinished?.Invoke(Connection.CrossbandStopWord, "link lost"));
                }
            });
        }

        // The mode, the power and the squelch of the channel the radio is on,
        // and its VFO tuned to a frequency: SetFinished answers, on the
        // window's thread, with Connection.SetMode and so on, what was asked
        // for, and "ok" or why not.
        public void Mode(string mode)
        {
            Do(() =>
            {
                if (!link.Mode(mode))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetMode, mode, "link lost"));
                }
            });
        }

        public void Power(int milliwatts)
        {
            Do(() =>
            {
                if (!link.Power(milliwatts))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetPower, milliwatts.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void Squelch(int squelch)
        {
            Do(() =>
            {
                if (!link.Squelch(squelch))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetSquelch, squelch.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void Slot(int slot)
        {
            Do(() =>
            {
                if (!link.Slot(slot))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetSlot, slot.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void ColourCode(int cc)
        {
            Do(() =>
            {
                if (!link.ColourCode(cc))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetColourCode, cc.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void Ssid(int ssid)
        {
            Do(() =>
            {
                if (!link.Ssid(ssid))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetSsid, ssid.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void Callsign(string call)
        {
            Do(() =>
            {
                if (!link.Callsign(call))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetCallsign, call, "link lost"));
                }
            });
        }

        public void DmrId(int id)
        {
            Do(() =>
            {
                if (!link.DmrId(id))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetDmrId, id.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void DcOn(bool on)
        {
            Do(() =>
            {
                if (!link.DcOn(on))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetDcOn, on ? "on" : "off", "link lost"));
                }
            });
        }

        public void TimeOut(int seconds)
        {
            Do(() =>
            {
                if (!link.TimeOut(seconds))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTimeOut, seconds.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void PttLatch(bool on)
        {
            Do(() =>
            {
                if (!link.PttLatch(on))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetLatch, on ? "on" : "off", "link lost"));
                }
            });
        }

        // The scan of the input or of the output for its own tone.
        public void ToneScanSide(bool input, long inputHz)
        {
            Do(() =>
            {
                if (!link.ToneScanSide(input, inputHz))
                {
                    Post(() => ScanFinished?.Invoke(Connection.ScanTone, "link lost"));
                }
            });
        }

        // Reverse repeater on or off: the panel's Input key.
        public void Input(bool on)
        {
            Do(() =>
            {
                if (!link.Input(on))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetInput, on ? "on" : "off", "link lost"));
                }
            });
        }

        // Talkaround on or off: the Talk around tick of the offset and tone panel.
        public void Talkaround(bool on)
        {
            Do(() =>
            {
                if (!link.Talkaround(on))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTalkaround, on ? "on" : "off", "link lost"));
                }
            });
        }

        public void Skip(int channel, bool skip)
        {
            Do(() =>
            {
                if (!link.Skip(channel, skip))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetSkip, channel.ToString(CultureInfo.InvariantCulture) + (skip ? " on" : " off"), "link lost"));
                }
            });
        }

        public void Watch(int channel, bool on, int scan = -1)
        {
            Do(() =>
            {
                if (!link.Watch(channel, on, scan))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetWatch, channel.ToString(CultureInfo.InvariantCulture) + (on ? " on" : " off"), "link lost"));
                }
            });
        }

        public void Tune(long hz, string mode, int squelch, long txHz = 0, string txTone = null, string rxTone = null)
        {
            Do(() =>
            {
                if (!link.Tune(hz, mode, squelch, txHz, txTone, rxTone))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTune, hz.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void TuneTo(VoiceChannel v)
        {
            Do(() =>
            {
                if (!link.TuneTo(v))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTune, v.RxHz.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        public void TuneBack(RadioStatus was)
        {
            Do(() =>
            {
                if (!link.TuneBack(was))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTune, was.FrequencyHz.ToString(CultureInfo.InvariantCulture), "link lost"));
                }
            });
        }

        // The VFO the radio is on moved to a satellite's frequencies of the
        // moment, and nothing else about it (TRACK, firmware with link
        // version 17); txTone as the link says a tone, null to leave it.
        public void Track(long rxHz, long txHz, string txTone = null)
        {
            Do(() =>
            {
                if (!link.Track(rxHz, txHz, txTone))
                {
                    Post(() => SetFinished?.Invoke(Connection.SetTrack, Connection.TrackValue(rxHz, txHz), "link lost"));
                }
            });
        }

        // How readily a packet of ours that waits takes a free slot (KISS's
        // persistence): at once through a satellite, the usual one in four
        // otherwise.
        public void Persistence(bool atOnce)
        {
            Do(() => link.Persistence(atOnce ? Connection.PersistenceAtOnce : Connection.PersistenceDefault));
        }

        // What a recording made on the VFO is named: the satellite the radio
        // is kept on; null for "VFO A" again.
        public void NameVfo(string name)
        {
            recorder.VfoName = string.IsNullOrEmpty(name) ? null : name;
        }

        // Whether the radio's sound is played on this PC: the radio is asked
        // to send it, now or when it is next found, and what comes is played.
        public void Listen(bool on)
        {
            Do(() =>
            {
                listenOn = on;
                link.Listen(SoundWanted());
                player.On = on || decode.Open;
            });
        }

        // Decode Channel opened and closed: Decoded gives what is made out,
        // LinkSnapshot.Decode how it stands. The sound is played meanwhile,
        // whatever Listen says; muted, it is not.
        public void DecodeStart()
        {
            Do(() =>
            {
                decode.Start();
                player.On = true;
                link.Listen(SoundWanted());
            });
        }

        public void DecodeStop()
        {
            Do(() =>
            {
                decode.Stop();
                player.On = listenOn;
                link.Listen(SoundWanted());
            });
        }

        public void DecodeMute(bool on)
        {
            Do(() => decode.Muted = on);
        }

        private void DecodeCall(DmrCall call)
        {
            decode.OnItem(new DecodeItem { Kind = DecodeKind.Dmr, WhenUtc = call.StartUtc, Call = call, Dbm = call.HasSignal ? (int?)call.Dbm : null });
        }

        // Whether each opening of the squelch is recorded: the radio is asked
        // for its sound for that as well. Off: a recording going on is kept.
        // Shorter than shortestMs, a recording is not kept.
        public void Record(bool on, bool skipPackets, int shortestMs)
        {
            Do(() =>
            {
                recorder.SkipPackets = skipPackets;
                recorder.ShortestKeptMs = shortestMs;
                if (recordOn != on)
                {
                    recordOn = on;
                    recorder.On = on;
                    link.Listen(SoundWanted());
                }
            });
        }

        // The radio's sound is asked for whenever the radio can send it: the
        // recorder holds each transmission for SAVE TRANSMISSION.
        private bool SoundWanted()
        {
            return listenOn || recordOn || picturesOn || recorder.Hold || apiSoundOn || decode.Open;
        }

        // SAVE TRANSMISSION: the transmission going now kept when it ends,
        // or the one just heard kept now, whatever the Shortest and Skip
        // APRS choices.
        public void SaveTransmission()
        {
            Do(() => recorder.Save());
        }

        // Whether SSTV pictures are looked for in the radio's sound: the radio
        // is asked for its sound for that as well. Off: a picture coming is
        // ended, and what came of it kept.
        public void Pictures(bool on)
        {
            Do(() =>
            {
                if (picturesOn != on)
                {
                    picturesOn = on;
                    if (!on)
                    {
                        sstv.Stop();
                    }
                    sstv.On = on;
                    link.Listen(SoundWanted());
                }
            });
        }

        // The picture coming in ends here, keeping what has come.
        public void StopPicture()
        {
            Do(() => sstv.Stop());
        }

        // A recording, played from fromMs; samples as Wav.Read gave them.
        public void PlayClip(string key, short[] samples, int fromMs)
        {
            Do(() => clip.Play(key, samples, fromMs));
        }

        public void PauseClip()
        {
            Do(() => clip.Pause());
        }

        public void ResumeClip()
        {
            Do(() => clip.Resume());
        }

        public void StopClip()
        {
            Do(() => clip.Stop());
        }

        public void SeekClip(int ms)
        {
            Do(() => clip.Seek(ms));
        }

        // PTT went down: this PC's sound goes to the radio, from the sound
        // file's samples (TalkFile.Prepare) when there are any, otherwise from
        // the microphone of that name ("" for the one Windows uses).
        public void TalkPress(string microphone, float[] file)
        {
            Do(() =>
            {
                talkPresses++;
                ITalkSource source = (file != null) ? (ITalkSource)new FileTalkSource(file, time) : new MicIn(microphone);
                talker.Press(source);
            });
        }

        // PTT was let go: the radio stops transmitting.
        public void TalkRelease()
        {
            Do(() => talker.Release());
        }

        // The loudest the sound may be on the air, in percent.
        public void SetTalkLevel(int percent)
        {
            Do(() => talker.Level = Math.Max(1, Math.Min(100, percent)) / 100f);
        }

        // How loud, 0 to SoundShaper.VolumeMax, and whether FM's treble is
        // taken down.
        public void SetSound(int volume, bool soften)
        {
            Do(() =>
            {
                player.Volume = volume;
                player.Soften = soften;
                recorder.Soften = soften;
            });
        }

        // How loud the recordings play, 0 to SoundShaper.VolumeMax.
        public void SetClipVolume(int volume)
        {
            Do(() => clip.Volume = volume);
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
                Listening = link.Listening,
                SoundFlowing = player.Flowing,
                SoundProblem = player.Problem,
                ListenRefusal = link.ListenRefusal,
                RecordingNow = recorder.Recorded,
                HeldNow = recorder.Going,
                Save = recorder.SaveNow,
                RecordingChannel = recorder.Channel,
                RecordingHz = recorder.FrequencyHz,
                RecordingMs = recorder.Ms,
                RecordingLevelDb = recorder.LevelDb,
                RecordingPeakDb = recorder.PeakDb,
                ClipKey = clip.Key,
                ClipPlaying = clip.Playing,
                ClipPositionMs = clip.PositionMs,
                ClipLengthMs = clip.LengthMs,
                ClipProblem = clip.Problem,
                TalkHeld = talker.Held,
                TalkOnAir = talker.OnAir,
                TalkProblem = talker.Problem,
                TalkPresses = talkPresses,
                PictureMode = sstv.Decoder.Receiving ? sstv.Decoder.Mode : null,
                PictureRows = sstv.Decoder.Receiving ? sstv.Decoder.RowsDone : 0,
                PicturePixels = sstv.Decoder.Receiving ? PictureCopy() : null,
                WritingNames = link.WritingNames,
                NamesPercent = link.NamesPercent,
                NamesSecondsLeft = link.NamesSecondsLeft,
                DmrCall = calls.Current,
                Decode = decode.State(),
            };
        }

        // The picture coming in, copied when it has changed, at most every
        // PictureCopyMs: a PD 120 picture is over a megabyte.
        private int[] PictureCopy()
        {
            SstvDecoder d = sstv.Decoder;
            long now = time.NowMs;
            if (d.Version != sstvVersionCopied && (sstvCopy == null || now - sstvCopiedAt >= PictureCopyMs || sstvCopy.Length != d.Pixels.Length))
            {
                sstvCopy = (int[])d.Pixels.Clone();
                sstvVersionCopied = d.Version;
                sstvCopiedAt = now;
            }
            return sstvCopy;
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
                        calls.OnRadio(link.Radio); // another channel ends the call; the CALL that came with it, if any, has begun the next
                        calls.Tick();
                        decode.OnRadio(link.Radio);
                        decode.Tick(link.State == LinkPhase.Connected && link.Radio != null);
                        talker.Tick();
                        if (link.State != LinkPhase.Connected)
                        {
                            player.Forget(); // the next radio's frames are numbered anew
                        }
                        player.Tick();
                        recorder.Tick();
                        sstv.Tick(time.NowMs);
                        clip.Tick();
                        if (clipWasPlaying && !clip.Playing)
                        {
                            player.Forget(); // the frames passed over meanwhile are not frames lost
                        }
                        clipWasPlaying = clip.Playing;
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
                Thread.Sleep(link.WritingNames ? 0 : TickMs); // its passes wait by themselves
            }
        }

        // A request for the link's thread, counted.
        private void Do(Action command)
        {
            Interlocked.Increment(ref asked);
            commands.Enqueue(command);
        }

        // The requests handed over so far: a window's method that changed
        // this did ask the radio something.
        public int Asked { get { return Volatile.Read(ref asked); } }

        // The radio's sound for the API (docs/api.md): each frame's samples,
        // 8000 a second, given to listen on the link's thread while it is set;
        // the radio is asked for its sound while it is. Null: no more.
        public void ApiSound(Action<short[]> listen)
        {
            lock (apiSoundGate)
            {
                apiSound = listen;
            }
            Do(() =>
            {
                apiSoundOn = listen != null;
                link.Listen(SoundWanted());
            });
        }

        private void GiveApiSound(SoundFrame frame)
        {
            Action<short[]> to;
            lock (apiSoundGate)
            {
                to = apiSound;
            }
            if (to == null)
            {
                return;
            }
            var samples = new short[SoundFrame.Samples];
            int n = Math.Min(SoundFrame.Samples, frame.Data.Length - SoundFrame.HeaderSize);
            for (int i = 0; i < n; i++)
            {
                samples[i] = MuLaw.Decode(frame.Data[SoundFrame.HeaderSize + i]);
            }
            to(samples);
        }

        // PTT pressed by a program through the API, with its own sound as it
        // comes (StreamTalkSource), or a file's samples.
        public void TalkPress(ITalkSource source)
        {
            Do(() =>
            {
                talkPresses++;
                talker.Press(source);
            });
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
                    talker.Release(); // the radio stops transmitting, and the microphone is let go
                    player.On = false; // the sound output is let go
                    recorder.On = false; // a recording going on is kept
                    recorder.Hold = false; // and one SAVE TRANSMISSION was pressed for
                    clip.Stop();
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
