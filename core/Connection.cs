// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Finding the radio and keeping the link to it: docs/development.md,
// sections 3 and 4. Driven by Tick(), called every few tens of milliseconds;
// nothing here waits, but for the names list's writing (ConnectionNames.cs).
//
// Every two seconds while not connected: list the serial ports, take those
// whose device name contains "opengd77", and for each in turn ask what it is
// (the CPS's radio-information read). An MD-9600 is then sent HELLO; firmware
// with the link answers INFO, firmware without it answers '-'. Connected, HELLO
// goes again every ten seconds; the link is lost when the port fails, when it
// leaves the list of ports, or when two HELLOs go unanswered.
//
// Connected, it also asks the radio for its zones and channels, to change
// channel, and to start, stop or move on its scan (README 4.2). The radio
// keeps one of the companion's messages at a time, so they go one by one: the
// next when the last has been answered, and never two within ControlGapMs.
//
// And it keeps the radio sending what it plays, or not, as Listen() was last
// told (4.7): the radio says in every INFO whether it does, and stops by
// itself whenever its session with the companion ends, so it is asked again
// whenever the two differ. The frames of sound go to SoundReceived as they come.
//
// And it keys the radio for this PC's sound, as Ptt() was last told (4.8):
// PTT on and PTT off go outside the queue of requests, at once, because a
// list of channels may take seconds and the key must not wait for it; the
// gap between two messages is kept all the same. The sound itself goes out
// as SendSound() is given it, only while the radio has said PTT ok.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    public enum LinkPhase
    {
        Looking,
        Connected,
    }

    public sealed partial class Connection
    {
        private enum RequestKind
        {
            Zones,
            ZonesOf,   // ZONES ch=: the zones one channel is in
            Channels,
            TgLists,
            Select,
            Scan,
            Set,
            Sound,
            Sweep,
            Crossband,
            Decode,
        }

        // ZONES, CHANNELS, SELECT, SCAN, or one of MODE, POWER, SQUELCH and
        // TUNE, waiting to go or waiting for its answer.
        private sealed class Request
        {
            public RequestKind Kind;
            public string Text;
            public int Zone;
            public int Channel;
            public string What;   // of SCAN: start, stop, nuisance, continue. Of a setting: its word, MODE and so on
            public string Value;  // of a setting: what was asked for, as SetFinished gives it back
            public int Tries;
            public int Copies;    // of SELECT: times it was asked again while it waited. Sent once, answered to each
        }

        // The settings of the channel the radio is on: what SetFinished says
        // was asked.
        public const string SetMode = "MODE";
        public const string SetPower = "POWER";
        public const string SetSquelch = "SQUELCH";
        public const string SetSlot = "SLOT";   // the DMR time slot, 1 or 2
        public const string SetColourCode = "CC"; // the DMR colour code, 0 to 15
        public const string SetTune = "TUNE";
        public const string SetSsid = "SSID";   // this station's SSID, 0 (none) to 15, in the radio's APRS settings
        public const string SetCallsign = "CALLSIGN"; // this station's callsign, in the radio's codeplug: SetFinished gives it
        public const string SetDmrId = "DMRID"; // this station's DMR ID, in the radio's codeplug: SetFinished gives it
        public const string SetSkip = "SKIP";   // a channel's Scan-skip: SetFinished gives "<channel> on" or "<channel> off"
        public const string SetWatch = "WATCH"; // Channel Watch: SetFinished gives "<channel> on" or "<channel> off"
        public const string SetTrack = "TRACK"; // the VFO moved for a satellite's Doppler shift: SetFinished gives "<receive Hz> <transmit Hz>"
        public const string SetInput = "INPUT"; // reverse repeater, the radio listening on a repeater's input: SetFinished gives "on" or "off"
        public const string SetTalkaround = "TALKAROUND"; // talkaround, the radio transmitting on a repeater's output: SetFinished gives "on" or "off"
        public const string SetDcOn = "DCON";   // the radio starting when its DC supply comes back: SetFinished gives "on" or "off"
        public const string SetLatch = "LATCH"; // the PTT latch: SetFinished gives "on" or "off"
        public const string SetTimeOut = "TOT"; // the radio's own time-out timer: SetFinished gives its seconds
        public const string SetNewZone = "NEWZONE";  // a zone added to the codeplug: SetFinished gives its name
        public const string SetNewChannel = "NEWCH"; // a channel added to the codeplug: SetFinished gives its name
        public const string SetEditChannel = "EDITCH"; // a channel of the codeplug written again: SetFinished gives its name
        public const string SetTgList = "TGLISTSET";   // a TG list written, a channel's talk groups: SetFinished gives its name
        public const string SetTgName = "TGNAME";      // a talk group named (its contact): SetFinished gives the name
        public const string SetZoneAdd = "ZONEADD";    // a channel put in a zone: SetFinished gives "<zone> <channel>"
        public const string SetZoneDrop = "ZONEDROP";  // a channel taken out of a zone: SetFinished gives "<zone> <channel>"
        public const string SetDeleteChannel = "DELCH"; // a channel deleted from the codeplug: SetFinished gives its number
        public const string SetZoneName = "ZONENAME";  // a zone renamed: SetFinished gives "<zone> <name>"
        public const string SetDeleteZone = "DELZONE"; // a zone deleted: SetFinished gives its number

        // What Scan() takes.
        public const string ScanStart = "start";
        public const string ScanStop = "stop";
        public const string ScanNuisance = "nuisance";
        public const string ScanContinue = "continue";
        public const string ScanUp = "up";             // from link version 18: the scan goes upwards from here, and on from a channel it has stopped on, which stays in the scan
        public const string ScanDown = "down";         // the same, downwards
        public const string ScanTone = "tone";         // find the tone of a signal heard (the VFO quick menu's Tone scan): PL, then DCS from link version 12

        public const int RoundIntervalMs = 2000;
        public const int IdentifyTimeoutMs = 500;
        public const int HelloTimeoutMs = 1000;
        public const int HelloIntervalMs = 10000;
        public const int InfoTimeoutMs = 25000;      // two HELLOs unanswered, and some
        public const int SendAnswerTimeoutMs = 45000; // the radio gives up on a busy channel after 30 seconds
        public const int ControlGapMs = 100;          // between two messages to the radio: it keeps one at a time
        public const int StraySweepGapMs = 3000;      // between two SWEEP stops for a scan that is nobody's
        public const int AnswerTimeoutMs = 3000;      // for SELECT's answer, or the next line of a list
        public const int RequestTries = 3;
        public const int ListenAskGapMs = 2000;       // before AUDIO is asked again for the same thing
        public const int ListenTries = 3;             // AUDIO given up unanswered this many times over: not asked again by itself
        public const string Hello = "HELLO v=1";
        public const string Bye = "BYE";
        public const string FirmwareNeeded = "KD7YCX Edition v1.2 or later";
        public const string FirmwareForSound = "KD7YCX Edition v1.3 or later"; // the first with the radio's sound (link version 6)
        public const string FirmwareForPtt = "KD7YCX Edition v1.4 or later";   // the first that transmits this PC's sound (link version 7)
        public const string FirmwareForSkip = "KD7YCX Edition v1.4 or later";  // the first with Scan-skip (link version 8)
        public const string FirmwareForRepeater = "KD7YCX Edition v1.5 or later"; // the first whose TUNE sets a shift and tones (link version 9)
        public const string FirmwareForSsid = "KD7YCX Edition v1.5 or later";     // the first that sets the SSID for the PC (link version 9)
        public const string FirmwareForNew = "KD7YCX Edition v1.5 or later";      // the first that adds zones and channels for the PC (link version 10)
        public const string FirmwareForTalkGroups = "KD7YCX Edition v1.6 or later"; // the first that writes TG lists for the PC (link version 11)
        public const string FirmwareForVfoSettings = "KD7YCX Edition v1.6 or later"; // the first that says its offset and tones (link version 11)
        public const string FirmwareForToneScan = "KD7YCX Edition v1.6 or later";    // the first that scans for a tone for the PC (SCAN tone)
        public const string FirmwareForToneSides = "KD7YCX Edition v1.10 or later";  // the first that scans the input and the output each for its own tone (link version 21)
        public const string FirmwareForSweep = "KD7YCX Edition v1.7 or later";       // the first that scans a band for the waterfall (link version 12)
        public const string FirmwareForWatch = "KD7YCX Edition v1.8 or later";       // the first that sets Channel Watch for the PC (link version 13)
        public const string FirmwareForCalls = "KD7YCX Edition v1.9 or later";       // the first that says who is talking on DMR (link version 14)
        public const string FirmwareForDmrText = "KD7YCX Edition v1.9 or later";     // the first that passes DMR data bursts for text messages (link version 15)
        public const string FirmwareForDcOn = "KD7YCX Edition v1.9 or later";        // the first that can start when its DC supply comes back (link version 16)
        public const string FirmwareForTimeOut = "KD7YCX Edition v1.9 or later";     // the first with a time-out timer of the radio's own and a PTT latch set for the PC (link version 19)
        public const string FirmwareForInput = "KD7YCX Edition v1.9 or later";       // the first with the Input key's request and the scan's way (INPUT, SCAN up and down, link version 18)
        public const string FirmwareForTrack = "KD7YCX Edition v1.9 or later";       // the first that follows a satellite's shift in fine steps (TRACK, link version 17)
        public const string FirmwareForRxOnly = "KD7YCX Edition v1.10 or later";    // the first that writes a channel's receive only (NEWCH and EDITCH rxonly=, link version 22)
        public const string FirmwareForZoneEdit = "KD7YCX Edition v1.10 or later";  // the first that deletes channels, changes the zones a channel is in, and renames or deletes zones (link version 23)
        public const string FirmwareForDmrPlace = "KD7YCX Edition v1.10 or later";  // the first that is put on a DMR station's channel, time slot, colour code and talk group in one request, and says its talk group (link version 24)
        public const string FirmwareForTalkaround = "KD7YCX Edition v1.10 or later"; // the first that switches its talkaround for the PC (TALKAROUND, link version 25)
        public const string FirmwareForOwnIds = "KD7YCX Edition v1.10 or later"; // the first that writes this station's callsign and DMR ID for the PC (CALLSIGN, DMRID, link version 26)
        public const string FirmwareForCodes = "KD7YCX Edition v1.11 or later"; // the first that hands over the DTMF and Morse it decodes (CODE, link version 27)
        public const string FirmwareForCrossband = "KD7YCX Edition v1.11 or later"; // the first with the crossband repeater (XBAND, link version 28)
        public const string FirmwareForDecode = "KD7YCX Edition v1.11 or later"; // the first with Decode Channel (DECODE, link version 29)
        public const byte PersistenceDefault = 63;  // KISS's own: a waiting packet goes in a free slot one time in four
        public const byte PersistenceAtOnce = 255;  // in the first free slot: through a satellite, where nobody on the ground is heard anyway
        public const int TgListAnswerMs = 15000;      // TGLISTSET makes a contact for each new talk group: up to 32 writes of the radio's memory
        public const int PttAnswerMs = 600;           // PTT on or off asked again when not answered this soon
        public const int PttTries = 3;

        // The status line on a DMR channel. The window knows it by this text:
        // connected, and still something to say.
        public const string OnDmrText = "Connected. The radio is on a DMR channel. APRS needs an FM channel.";

        public const string LookingText = "Looking for the radio. Plug in the USB cable and switch the radio on.";

        private enum Step
        {
            Idle,
            Identify,
            Hello,
            Connected,
            Names,      // connected, and the names list is being written into the radio (ConnectionNames.cs)
        }

        // What a round of looking found, the most useful kept for the status line.
        // A handheld ranks lowest: it has said what it is, so a port that has
        // not is the likelier MD-9600.
        private enum Finding
        {
            Nothing = 0,
            Handheld,
            NoAnswer,
            Busy,
            OldFirmware,
        }

        private readonly IPortSystem ports;
        private readonly IClock clock;
        private readonly KissReader reader = new KissReader();
        private readonly List<byte> loose = new List<byte>();
        private readonly byte[] readBuffer = new byte[4096];
        private readonly LinkedList<Ax25Frame> sendQueue = new LinkedList<Ax25Frame>();

        private Step step = Step.Idle;
        private long nextRoundAt;
        private long deadline;
        private List<SerialPortEntry> candidates = new List<SerialPortEntry>();
        private int candidateIndex;
        private IRadioPort port;
        private Finding finding;
        private string findingText;
        private string lastPortList;
        private long lastHelloAt;
        private long lastInfoAt;
        private long lastPortCheckAt;
        private Ax25Frame sending;
        private long sendingSince;
        private readonly LinkedList<Request> requests = new LinkedList<Request>();
        private Request asking;
        private long askingDeadline;
        private long lastControlAt = long.MinValue / 2;
        private readonly List<RadioZone> zonesSoFar = new List<RadioZone>();
        private readonly List<RadioChannel> channelsSoFar = new List<RadioChannel>();
        private readonly List<RadioTgList> tgListsSoFar = new List<RadioTgList>();
        private bool listenWanted;
        private bool listenAsking;        // an AUDIO request is waiting to go or for its answer
        private int listenUnanswered;     // AUDIO requests given up since the last answer
        private bool listenAskedFor;      // what the last one asked
        private long lastListenAskAt = long.MinValue / 2;
        private bool strangeSoundSaid;
        private int sweepId;              // the band scan asked for and not since stopped or ended; 0: none
        private long lastStraySweepAt = long.MinValue / 2;
        private bool pttWanted;
        private bool pttConfirmed;        // the radio last said PTT ok to PTT on, and has not ended it
        private string pttAsking;         // PTT on or PTT off, sent and not yet answered
        private long pttAskedAt;
        private int pttTries;
        private int talkNumber;

        public Connection(IPortSystem ports, IClock clock)
        {
            this.ports = ports;
            this.clock = clock;
            nextRoundAt = clock.NowMs;
            StatusLine = LookingText;
        }

        public LinkPhase State { get { return (step == Step.Connected) ? LinkPhase.Connected : LinkPhase.Looking; } }
        public string StatusLine { get; private set; }
        public string PortName { get; private set; } = "";
        public RadioIdentity Identity { get; private set; }
        public RadioStatus Radio { get; private set; }

        // The radio's lights and signal meter as it last reported them; null
        // when not connected, or when its firmware does not report them.
        public RadioMeter Meter { get; private set; }

        // Who is talking on DMR, as the radio last said it; null when nobody is.
        public DmrTalker Call { get; private set; }
        public long PacketsReceived { get; private set; }

        // The strength the radio heard the packet being handed out in dBm, while
        // PacketReceived runs: the SIG that came just before it (firmware of
        // 9 December 2026 on). Null when the radio did not say.
        public int? LastPacketDbm { get; private set; }
        private int? sigWaiting;   // a SIG not yet matched with its packet
        public long FramesSent { get; private set; }
        public int Waiting { get { return sendQueue.Count + ((sending != null) ? 1 : 0); } }

        // What Listen() was last told.
        public bool Listening { get { return listenWanted; } }

        // The radio is keyed for this PC: PTT on was answered ok, and nothing
        // has ended it since. The sound may go.
        public bool PttOn { get { return pttWanted && pttConfirmed; } }

        // Why the radio would not key for the last Ptt(true) ("FM only",
        // "scanning", ..., "no answer"); null when it has not refused.
        public string PttRefusal { get; private set; }

        // Why the radio stopped by itself ("time out", "no sound", "radio");
        // null when it has not. Both are cleared by the next Ptt(true).
        public string PttEnded { get; private set; }

        public long TalkFrames { get; private set; }

        // Why the radio would not send its sound when asked, in its words;
        // null when it has not refused. Asked again when Listen() is called
        // again, and at the next connection.
        public string ListenRefusal { get; private set; }

        // Frames of sound from the radio since the program started.
        public long SoundFrames { get; private set; }

        // A packet the radio heard: the frame, and its bytes as they came.
        public event Action<Ax25Frame, byte[]> PacketReceived;

        // Packet that is not APRS, heard on the channel: connected packet
        // (Winlink, a BBS), and others. Only Decode Channel shows it.
        public event Action<Ax25Frame> OtherPacketReceived;

        // What became of a frame handed to Send(): "ok", or why it was not sent.
        public event Action<Ax25Frame, string> SendFinished;

        // A line for the Details page: everything found and decided on the way.
        public event Action<string> Detail;

        public event Action StatusChanged;

        // The radio's lights or its meter have changed: up to twenty times a second.
        public event Action<RadioMeter> MeterChanged;

        // Who is talking on DMR has changed, as the radio's CALL says it: a
        // talker, or null when nobody is (CALL end, the link lost or closed).
        // A CALL the same as the one before is passed over: the radio says
        // it again after every HELLO.
        public event Action<DmrTalker> CallChanged;

        // DTMF or Morse the radio decoded (CODE), once each. Those it decoded
        // while no program was on the link come one after another behind the
        // first INFO.
        public event Action<HeardCode> CodeHeard;

        // The radio's zones, All Channels last; null when the radio did not finish the list.
        public event Action<List<RadioZone>> ZonesListed;

        // The zones a channel is in (RequestZonesOf): the channel's number,
        // and its zones; null when the radio did not finish the list.
        public event Action<int, List<RadioZone>> ZonesOfListed;

        // The channels of a zone; null when the radio did not finish the list.
        public event Action<int, List<RadioChannel>> ChannelsListed;

        // The radio's TG lists, for a new DMR channel; null when the radio did
        // not finish the list.
        public event Action<List<RadioTgList>> TgListsListed;

        // What became of Select(zone, channel): "ok", or why not.
        public event Action<int, int, string> SelectFinished;

        // What became of Scan(what): what was asked, then "ok" or why not.
        public event Action<string, string> ScanFinished;

        // What became of Mode(), Power(), Squelch() or Tune(): which (SetMode
        // and so on), what was asked for, then "ok" or why not. One that gave
        // way to a later one of its kind before it was sent is not reported.
        public event Action<string, string, string> SetFinished;

        // A frame of what the radio is playing: fifty a second while it plays
        // and Listen(true) stands.
        public event Action<SoundFrame> SoundReceived;

        // What became of Sweep() or SweepStop(): SweepStartWord or
        // SweepStopWord, then "ok" or why not.
        public event Action<string, string> SweepFinished;

        // The radio has ended the band scan by itself, and why: "key" (a key
        // or the PTT at the radio), "tx" (it transmitted), "packet" (a packet
        // of its own or of this PC's went out), "moved" (it was put on
        // another channel) or "scanning" (a scan of its own began).
        public event Action<string> SweepEnded;

        // Readings of the band scan: a frame twenty times a second or so.
        public event Action<SweepFrame> SweepReceived;

        public const string SweepStartWord = "start";
        public const string SweepStopWord = "stop";

        // Frames of readings since the program started.
        public long SweepFrames { get; private set; }

        // Starts the radio's band scan for the waterfall, in place of one
        // going. SweepFinished answers; the readings come by SweepReceived
        // until SweepStop(), or SweepEnded. False when not connected, or the
        // radio's firmware has no band scan (Radio.KnowsSweep).
        public bool Sweep(SweepPlan plan)
        {
            if (plan == null || Radio == null || !Radio.KnowsSweep || plan.Id < 1 || plan.Id > 255 || SweepPlan.Problem(plan.LoHz, plan.HiHz) != null ||
                plan.WaitMs < SweepPlan.WaitLeastMs || plan.WaitMs > SweepPlan.WaitMostMs)
            {
                return false;
            }
            if (!Ask(new Request { Kind = RequestKind.Sweep, What = SweepStartWord, Channel = plan.Id, Text = plan.RequestText() }))
            {
                return false;
            }
            sweepId = plan.Id;
            return true;
        }

        public bool SweepStop()
        {
            if (Radio == null || !Radio.KnowsSweep)
            {
                return false;
            }
            sweepId = 0;
            return Ask(new Request { Kind = RequestKind.Sweep, What = SweepStopWord, Text = "SWEEP stop" });
        }

        // What became of Crossband() or CrossbandStop(): CrossbandStartWord or
        // CrossbandStopWord, then "ok" or why not.
        public event Action<string, string> CrossbandFinished;

        // The radio has ended the crossband by itself, and why (CrossbandPlan.Ending).
        public event Action<string> CrossbandEnded;

        public const string CrossbandStartWord = "start";
        public const string CrossbandStopWord = "stop";

        // Starts the radio's crossband repeater. CrossbandFinished answers;
        // then RadioMeter.Crossband says what it is doing, until
        // CrossbandStop(), CrossbandEnded or the end of the link. False when
        // not connected, or the radio's firmware has none.
        public bool Crossband(CrossbandPlan plan)
        {
            return plan != null && Radio != null && Radio.KnowsCrossband && plan.Problem() == null &&
                   Ask(new Request { Kind = RequestKind.Crossband, What = CrossbandStartWord, Text = plan.RequestText() });
        }

        // Ends it: the radio goes back to where it was.
        public bool CrossbandStop()
        {
            return Radio != null && Radio.KnowsCrossband &&
                   Ask(new Request { Kind = RequestKind.Crossband, What = CrossbandStopWord, Text = "XBAND stop" });
        }

        // What became of Decode(): the word asked with, then "ok" or why not.
        public event Action<string, string> DecodeFinished;

        // The radio has left Decode Channel by itself, and why ("radio": a
        // key, the knob or the PTT was touched there; "moved": something else
        // has set it to another channel, frequency or mode).
        public event Action<string> DecodeEnded;

        public const string DecodeOnWord = "on";
        public const string DecodeOffWord = "off";
        public const string DecodeDmrWord = "dmr";
        public const string DecodeFmWord = "fm";

        // The radio opened up to find out what is being sent on its channel
        // (core/Decode.cs): on, dmr (a look at DMR for lookMs, 0 to stay), fm,
        // off. DecodeFinished answers; RadioMeter.Decode says how it stands.
        public bool Decode(string what, int lookMs = 0)
        {
            string text = "DECODE " + what + ((what == DecodeDmrWord && lookMs > 0) ? " look=" + lookMs.ToString(CultureInfo.InvariantCulture) : "");
            return Radio != null && Radio.KnowsDecode && Ask(new Request { Kind = RequestKind.Decode, What = what, Text = text });
        }

        // Nothing of ours is sent meanwhile: the radio would refuse it. It
        // waits in the queue until the radio is back on its channel.
        private bool Decoding { get { return Meter != null && Meter.Decode != DecodeRadio.Off; } }

        // Whether the radio is to send what it plays, FM or DMR, to this PC.
        // It may be told before the radio is found, and stands until told
        // otherwise: a radio whose firmware can (RadioStatus.KnowsSound) is
        // asked when it is connected, and again whenever it has stopped.
        public void Listen(bool on)
        {
            listenWanted = on;
            ListenRefusal = null;
            listenUnanswered = 0;
        }

        // Asks for the radio's zones; ZonesListed answers. False when not
        // connected, or the radio's firmware cannot list them.
        // The radio keyed for this PC's sound, or let go. Asked at once, and
        // again until answered.
        public void Ptt(bool on)
        {
            if (on && !pttWanted)
            {
                PttRefusal = null;
                PttEnded = null;
            }
            pttWanted = on;
        }

        // One frame of this PC's sound, 160 samples, to the radio. False, and
        // nothing sent, while the radio is not keyed for it.
        public bool SendSound(short[] samples)
        {
            if (step != Step.Connected || !PttOn)
            {
                return false;
            }
            byte[] frame = TalkFrame.Build(talkNumber, samples);
            talkNumber = (talkNumber + 1) & 0xFF;
            if (!Write(Kiss.Encode(Kiss.CommandTalk, frame)))
            {
                return false;
            }
            TalkFrames++;
            return true;
        }

        public bool RequestZones()
        {
            return Ask(new Request { Kind = RequestKind.Zones, Text = "ZONES" });
        }

        public bool RequestChannels(int zone)
        {
            return Ask(new Request { Kind = RequestKind.Channels, Zone = zone, Text = "CHANNELS zone=" + zone.ToString(CultureInfo.InvariantCulture) });
        }

        // The zones channel number channel is in (All Channels, which holds
        // every channel, is never among them); ZonesOfListed answers. False
        // when not connected, or the radio's firmware cannot say.
        public bool RequestZonesOf(int channel)
        {
            if (Radio == null || !Radio.KnowsZoneEdit || channel < 1 || channel > 1024)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.ZonesOf, Channel = channel, Text = "ZONES ch=" + channel.ToString(CultureInfo.InvariantCulture) });
        }

        // Channel number channel put in zone number zone (RadioZone.Number),
        // at its end, or taken out of it. The channel stays in the radio
        // either way. SetFinished answers, with SetZoneAdd or SetZoneDrop and
        // "<zone> <channel>". It can be asked again: a channel already in
        // the zone, or already out of it, is answered ok.
        public bool ZoneChannel(int zone, int channel, bool add)
        {
            if (Radio == null || !Radio.KnowsZoneEdit || zone < 0 || channel < 1 || channel > 1024)
            {
                return false;
            }
            string z = zone.ToString(CultureInfo.InvariantCulture), c = channel.ToString(CultureInfo.InvariantCulture);
            return Ask(new Request { Kind = RequestKind.Set, What = add ? SetZoneAdd : SetZoneDrop, Channel = channel, Zone = zone, Value = z + " " + c,
                                     Text = (add ? "ZONEADD" : "ZONEDROP") + " zone=" + z + " ch=" + c });
        }

        // Channel number channel deleted from the radio's codeplug: out of
        // every zone it is in. SetFinished answers, with SetDeleteChannel and
        // the number. Asked once only: asked again after an answer that was
        // lost, it would be refused as a channel the radio does not have.
        public bool DeleteChannel(int channel)
        {
            if (Radio == null || !Radio.KnowsZoneEdit || channel < 1 || channel > 1024)
            {
                return false;
            }
            string c = channel.ToString(CultureInfo.InvariantCulture);
            return Ask(new Request { Kind = RequestKind.Set, What = SetDeleteChannel, Channel = channel, Value = c, Text = "DELCH ch=" + c });
        }

        // Zone number zone given another name. SetFinished answers, with
        // SetZoneName and "<zone> <name>". It can be asked again.
        public bool RenameZone(int zone, string name)
        {
            string clean = NewChannel.CleanName(name);
            if (clean.Length == 0 || Radio == null || !Radio.KnowsZoneEdit || zone < 0)
            {
                return false;
            }
            string z = zone.ToString(CultureInfo.InvariantCulture);
            return Ask(new Request { Kind = RequestKind.Set, What = SetZoneName, Zone = zone, Value = z + " " + clean, Text = "ZONENAME zone=" + z + " name=" + clean });
        }

        // Zone number zone deleted; its channels stay in the radio. The zones
        // after it move down one number, so the zones are to be read again.
        // SetFinished answers, with SetDeleteZone and the number. Asked once
        // only: asked again after an answer that was lost, it would delete
        // the zone that has that number now.
        public bool DeleteZone(int zone)
        {
            if (Radio == null || !Radio.KnowsZoneEdit || zone < 0)
            {
                return false;
            }
            string z = zone.ToString(CultureInfo.InvariantCulture);
            return Ask(new Request { Kind = RequestKind.Set, What = SetDeleteZone, Zone = zone, Value = z, Text = "DELZONE zone=" + z });
        }

        // The radio's TG lists; TgListsListed answers. False when not
        // connected, or the radio's firmware cannot list them.
        public bool RequestTgLists()
        {
            if (Radio == null || !Radio.KnowsNew)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.TgLists, Text = "TGLISTS" });
        }

        // A zone, empty, added to the radio's codeplug. SetFinished answers,
        // with SetNewZone and the name. Asked once only: asked again after an
        // answer that was lost, it would be refused as a name that exists.
        public bool NewZone(string name)
        {
            string clean = NewChannel.CleanName(name);
            if (clean.Length == 0 || Radio == null || !Radio.KnowsNew)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.Set, What = SetNewZone, Value = clean, Text = "NEWZONE name=" + clean });
        }

        // A channel added to the radio's codeplug, in All Channels and the
        // zone it names. SetFinished answers, with SetNewChannel and the name.
        // Asked once only: asked again after an answer that was lost, it would
        // make the channel twice.
        public bool AddChannel(NewChannel channel)
        {
            if (channel == null || channel.Problem() != null || Radio == null || !Radio.KnowsNew)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.Set, What = SetNewChannel, Value = channel.Name, Text = channel.RequestText() });
        }

        // A channel of the radio's codeplug (channel.Number) written again
        // with what channel says. SetFinished answers, with SetEditChannel
        // and the name. Unlike AddChannel this can be asked again: it writes
        // the same channel the same way.
        public bool EditChannel(NewChannel channel)
        {
            if (channel == null || !channel.Editing || channel.Problem() != null || Radio == null || !Radio.KnowsNew)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.Set, What = SetEditChannel, Channel = channel.Number, Value = channel.Name, Text = channel.RequestText() });
        }

        // TG list number (1 to 76) written with these talk groups, in this
        // order, and this name: a channel's talk groups. SetFinished answers,
        // with SetTgList and the name. It can be asked again: it writes the
        // same list the same way, and finds the contacts it made the first time.
        public bool SetTalkGroups(int number, string name, IList<int> talkGroups)
        {
            string clean = NewChannel.CleanName(name);
            if (Radio == null || !Radio.KnowsTalkGroups || number < 1 || number > NewChannel.MaxTgLists || clean.Length == 0 ||
                talkGroups == null || talkGroups.Count == 0 || talkGroups.Count > NewChannel.MaxTalkGroupsInList)
            {
                return false;
            }
            var numbers = new List<string>();
            foreach (int tg in talkGroups)
            {
                if (tg < 1 || tg > NewChannel.MaxTalkGroup)
                {
                    return false;
                }
                numbers.Add(tg.ToString(CultureInfo.InvariantCulture));
            }
            return Ask(new Request { Kind = RequestKind.Set, What = SetTgList, Value = clean,
                                     Text = "TGLISTSET n=" + number.ToString(CultureInfo.InvariantCulture) + " tgs=" + string.Join(",", numbers) + " name=" + clean });
        }

        // A talk group's name: the radio's contact for it renamed, or made
        // with that name. SetFinished answers, with SetTgName and the name.
        // It can be asked again.
        public bool NameTalkGroup(int talkGroup, string name)
        {
            string clean = NewChannel.CleanName(name);
            if (Radio == null || !Radio.KnowsTalkGroups || talkGroup < 1 || talkGroup > NewChannel.MaxTalkGroup || clean.Length == 0)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.Set, What = SetTgName, Value = clean,
                                     Text = "TGNAME tg=" + talkGroup.ToString(CultureInfo.InvariantCulture) + " name=" + clean });
        }

        // Changes the radio's channel, as its knob would; SelectFinished answers.
        // channel is RadioChannel.Number.
        public bool Select(int zone, int channel)
        {
            return Ask(new Request
            {
                Kind = RequestKind.Select,
                Zone = zone,
                Channel = channel,
                Text = "SELECT zone=" + zone.ToString(CultureInfo.InvariantCulture) + " ch=" + channel.ToString(CultureInfo.InvariantCulture),
            });
        }

        // The same, and where a DMR station was heard on that channel (link
        // version 24, Radio.KnowsDmrPlace): its time slot (1 or 2), its colour
        // code (0 to 15) and its talk group; 0, -1 and 0 leave each as the
        // channel has it. The radio picks the talk group from the channel's TG
        // list when the list holds it, and takes it as one typed in when not.
        // Refused "FM" when the channel is not a DMR channel: the radio then
        // stays where it is. SelectFinished answers.
        public bool Select(int zone, int channel, int slot, int colourCode, int talkGroup)
        {
            if (slot == 0 && colourCode < 0 && talkGroup == 0)
            {
                return Select(zone, channel);
            }
            if (Radio == null || !Radio.KnowsDmrPlace || slot < 0 || slot > 2 || colourCode > 15 || talkGroup < 0 || talkGroup > DmrTalker.MaxId)
            {
                return false;
            }
            return Ask(new Request
            {
                Kind = RequestKind.Select,
                Zone = zone,
                Channel = channel,
                Text = "SELECT zone=" + zone.ToString(CultureInfo.InvariantCulture) + " ch=" + channel.ToString(CultureInfo.InvariantCulture) +
                       DmrPlaceText(slot, colourCode, talkGroup),
            });
        }

        private static string DmrPlaceText(int slot, int colourCode, int talkGroup)
        {
            return ((slot > 0) ? " ts=" + slot.ToString(CultureInfo.InvariantCulture) : "") +
                   ((colourCode >= 0) ? " cc=" + colourCode.ToString(CultureInfo.InvariantCulture) : "") +
                   ((talkGroup > 0) ? " tg=" + talkGroup.ToString(CultureInfo.InvariantCulture) : "");
        }

        // Tunes the VFO to where a DMR station was heard when the radio has
        // no channel for it (link version 24): the frequency, the one to
        // transmit on (0: the same), and its time slot, colour code and talk
        // group, each left as the VFO has it when 0, -1 and 0. SetFinished
        // answers as for Tune().
        public bool TuneDmr(long hz, long txHz, int slot, int colourCode, int talkGroup)
        {
            if (Radio == null || !Radio.KnowsDmrPlace || hz <= 0 || hz > int.MaxValue || txHz < 0 || txHz > int.MaxValue ||
                slot < 0 || slot > 2 || colourCode > 15 || talkGroup < 0 || talkGroup > DmrTalker.MaxId)
            {
                return false;
            }
            string value = hz.ToString(CultureInfo.InvariantCulture);
            return Set(SetTune, value, "TUNE freq=" + value + " mode=DMR" + ((txHz > 0 && txHz != hz) ? " tx=" + txHz.ToString(CultureInfo.InvariantCulture) : "") +
                                       DmrPlaceText(slot, colourCode, talkGroup));
        }

        // The radio's scan of the zone it is on, as its own keys work it: what
        // is ScanStart (as Up held does), ScanStop, ScanNuisance (the channel
        // the scan has stopped on leaves the scan until it is started again,
        // and the scan goes on) or ScanContinue (the scan goes on and the
        // channel stays in it). ScanFinished answers. False when not connected,
        // or the radio's firmware does not scan for the PC.
        public bool Scan(string what)
        {
            if (Radio == null || !Radio.KnowsScan)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.Scan, What = what, Text = "SCAN " + what });
        }

        // The scan for a tone (ScanTone), on the repeater's input when
        // inputHz is not 0: SCAN tone in=467725000. Answered as Scan.
        public bool ToneScan(long inputHz)
        {
            if (Radio == null || !Radio.KnowsScan)
            {
                return false;
            }
            string text = "SCAN " + ScanTone + ((inputHz > 0) ? " in=" + inputHz.ToString(CultureInfo.InvariantCulture) : "");
            return Ask(new Request { Kind = RequestKind.Scan, What = ScanTone, Text = text });
        }

        // The scan of one side of the channel the radio is on, for that side's
        // tone alone: its input (the tone sent) or its output (the tone waited
        // for), SCAN tone on=in, on=out. Firmware before link version 21 has
        // no such request: its plain scan is sent for the output, whose find
        // becomes both tones, and its scan on inputHz for the input.
        public bool ToneScanSide(bool input, long inputHz)
        {
            if (Radio == null || !Radio.KnowsScan)
            {
                return false;
            }
            if (!Radio.KnowsToneSides)
            {
                return ToneScan(input ? inputHz : 0);
            }
            return Ask(new Request { Kind = RequestKind.Scan, What = ScanTone, Text = "SCAN " + ScanTone + " on=" + (input ? "in" : "out") });
        }

        // The mode of the channel the radio is on: FMW (25 kHz), FMN (12.5) or
        // DMR, as its own keys set it. The channel in the radio's memory is
        // changed, not the codeplug. SetFinished answers, with SetMode and
        // the mode. False when not connected, or the firmware cannot do it.
        public bool Mode(string mode)
        {
            return RadioSettings.IsMode(mode) && Set(SetMode, RadioSettings.ModeWord(mode), "MODE " + RadioSettings.LinkMode(mode));
        }

        // The transmit power: one of RadioSettings.PowerLevels, in milliwatts.
        public bool Power(int milliwatts)
        {
            string value = milliwatts.ToString(CultureInfo.InvariantCulture);
            return RadioSettings.IsPowerLevel(milliwatts) && Set(SetPower, value, "POWER mw=" + value);
        }

        // Reverse repeater, the radio's own (# held on a channel): it listens
        // on the frequency it transmits on, a repeater's input, and transmits
        // on the one it listened on. A scan is stopped first. SetFinished
        // answers, with SetInput and "on" or "off"; INFO then says it
        // (RadioStatus.Reversed). False when not connected, or the firmware
        // cannot do it.
        public bool Input(bool on)
        {
            string word = on ? "on" : "off";
            return Radio != null && Radio.KnowsInput && Set(SetInput, word, "INPUT " + word);
        }

        // Talkaround, the radio's own (its Quick Menu on a channel), and on
        // the VFO as well: it transmits on the frequency it listens on, a
        // repeater's output, until it is switched off or the radio is on
        // another channel. SetFinished answers, with SetTalkaround and "on"
        // or "off"; INFO then says it (RadioStatus.Talkaround). False when
        // not connected, or the firmware cannot do it.
        public bool Talkaround(bool on)
        {
            string word = on ? "on" : "off";
            return Radio != null && Radio.KnowsTalkaround && Set(SetTalkaround, word, "TALKAROUND " + word);
        }

        // The squelch of an FM channel, 1 (open) to 21 as the radio counts it.
        public bool Squelch(int squelch)
        {
            string value = squelch.ToString(CultureInfo.InvariantCulture);
            return squelch >= RadioSettings.SquelchMin && squelch <= RadioSettings.SquelchMax && Set(SetSquelch, value, "SQUELCH sq=" + value);
        }

        // The time slot of a DMR channel or VFO, 1 or 2, as the radio's star
        // key sets it. Only firmware that says the time slot (RadioStatus.Slot)
        // can set it.
        public bool Slot(int slot)
        {
            string value = slot.ToString(CultureInfo.InvariantCulture);
            return (slot == 1 || slot == 2) && Radio != null && Radio.Slot > 0 && Set(SetSlot, value, "SLOT ts=" + value);
        }

        // The colour code of a DMR channel or VFO, 0 to 15. Only firmware that
        // says the colour code (RadioStatus.ColourCode) can set it.
        public bool ColourCode(int cc)
        {
            string value = cc.ToString(CultureInfo.InvariantCulture);
            return cc >= 0 && cc <= 15 && Radio != null && Radio.ColourCode >= 0 && Set(SetColourCode, value, "CC cc=" + value);
        }

        // Tunes the radio's VFO to a frequency, to receive and to transmit
        // on, in a mode; squelch 0 leaves the VFO's squelch as it is.
        // SetFinished answers, with SetTune and the frequency in Hz.
        public bool Tune(long hz, string mode, int squelch)
        {
            return Tune(hz, mode, squelch, 0, null, null);
        }

        // The same with the VFO's offset and tones, as the Channel page's
        // Offset and Tone set them: txHz the frequency to transmit on (0 for
        // the one it receives on); the tones as the link says them ("0" for
        // none, "1000", "D023"), null to leave the VFO's as they are. Only
        // firmware whose TUNE takes them (Radio.KnowsRepeater) is sent them.
        public bool Tune(long hz, string mode, int squelch, long txHz, string txTone, string rxTone)
        {
            if (hz <= 0 || hz > int.MaxValue || txHz < 0 || txHz > int.MaxValue || !RadioSettings.IsMode(mode) || squelch < 0 || squelch > RadioSettings.SquelchMax)
            {
                return false;
            }
            string value = hz.ToString(CultureInfo.InvariantCulture);
            string text = "TUNE freq=" + value + " mode=" + RadioSettings.LinkMode(mode);
            if (squelch != 0 && mode != "DMR")
            {
                text += " sq=" + squelch.ToString(CultureInfo.InvariantCulture);
            }
            if (Radio != null && Radio.KnowsRepeater)
            {
                if (txHz > 0 && txHz != hz)
                {
                    text += " tx=" + txHz.ToString(CultureInfo.InvariantCulture);
                }
                if (txTone != null)
                {
                    text += " txtone=" + txTone;
                }
                if (rxTone != null)
                {
                    text += " rxtone=" + rxTone;
                }
            }
            return Set(SetTune, value, text);
        }

        // Tunes the VFO to a repeater or a simplex frequency a station names
        // (VoiceChannel): its frequency, the one to transmit on, and its tones,
        // in FMW or FMN, with the VFO's squelch; on DMR its colour code and
        // time slot in place of the tones, those it names. Firmware before link version 9
        // takes the frequency alone (Radio.KnowsRepeater says which). SetFinished
        // answers as for Tune().
        public bool TuneTo(VoiceChannel v)
        {
            if (v == null || Radio == null)
            {
                return false;
            }
            if (!Radio.KnowsRepeater)
            {
                return Tune(v.RxHz, v.Mode, 0);
            }
            string value = v.RxHz.ToString(CultureInfo.InvariantCulture);
            string text = "TUNE freq=" + value + " mode=" + RadioSettings.LinkMode(v.Mode) + " tx=" + v.TxHz.ToString(CultureInfo.InvariantCulture);
            if (v.Dmr)
            {
                text += ((v.ColourCode >= 0) ? " cc=" + v.ColourCode.ToString(CultureInfo.InvariantCulture) : "") +
                        ((v.Slot > 0) ? " ts=" + v.Slot.ToString(CultureInfo.InvariantCulture) : "");
            }
            else
            {
                text += " txtone=" + v.TxTone + " rxtone=" + v.RxTone;
            }
            return Set(SetTune, value, text);
        }

        // Tunes the VFO back to where it was (was: the radio's INFO from
        // then, on its VFO): its frequency, mode and squelch; with firmware
        // that says them (Radio.KnowsVfoSettings) its offset and tones, or on
        // DMR its colour code and time slot. Older firmware's VFO comes back
        // simplex, with the tones it has. SetFinished answers as for Tune().
        public bool TuneBack(RadioStatus was)
        {
            if (was == null || Radio == null || was.FrequencyHz <= 0 || was.FrequencyHz > int.MaxValue)
            {
                return false;
            }
            string mode = RadioSettings.IsMode(was.ModeText) ? was.ModeText : RadioSettings.Modes[0];
            if (!Radio.KnowsRepeater)
            {
                return Tune(was.FrequencyHz, mode, 0);
            }
            string value = was.FrequencyHz.ToString(CultureInfo.InvariantCulture);
            string text = "TUNE freq=" + value + " mode=" + RadioSettings.LinkMode(mode);
            if (mode == "DMR")
            {
                text += ((was.ColourCode >= 0) ? " cc=" + was.ColourCode.ToString(CultureInfo.InvariantCulture) : "") +
                        ((was.Slot > 0) ? " ts=" + was.Slot.ToString(CultureInfo.InvariantCulture) : "");
            }
            else
            {
                if (was.Squelch >= RadioSettings.SquelchMin && was.Squelch <= RadioSettings.SquelchMax)
                {
                    text += " sq=" + was.Squelch.ToString(CultureInfo.InvariantCulture);
                }
                if (was.KnowsVfoSettings)
                {
                    text += " txtone=" + was.TxTone + " rxtone=" + (was.ToneScanning ? "0" : was.RxTone);
                }
            }
            if (was.KnowsVfoSettings && was.TxHz > 0 && was.TxHz != was.FrequencyHz && was.TxHz <= int.MaxValue)
            {
                text += " tx=" + was.TxHz.ToString(CultureInfo.InvariantCulture);
            }
            return Set(SetTune, value, text);
        }

        // Moves the VFO the radio is on to a frequency to receive on and one
        // to transmit on, in Hz, and changes nothing else about it (TRACK,
        // link version 17): a satellite's Doppler shift followed through a
        // pass. Unlike Tune() it leaves no screen on the radio, so it works
        // with a menu open there, and it does not wait for a packet of ours
        // that waits for a quiet moment: that packet is for the satellite.
        // txTone, as the link says a tone ("744"), changes the tone sent (a
        // satellite's arm tone, then its access tone again); null leaves it.
        // The radio counts itself as kept on a satellite for 15 seconds after
        // each, and its Channel Watch stands down meanwhile. SetFinished
        // answers, with SetTrack and TrackValue(rxHz, txHz); it is not asked
        // again by itself when the radio does not answer, because the
        // figures are for this moment.
        public bool Track(long rxHz, long txHz, string txTone)
        {
            if (Radio == null || !Radio.KnowsTrack || rxHz <= 0 || rxHz > int.MaxValue || txHz <= 0 || txHz > int.MaxValue)
            {
                return false;
            }
            string text = "TRACK rx=" + rxHz.ToString(CultureInfo.InvariantCulture) + " tx=" + txHz.ToString(CultureInfo.InvariantCulture);
            if (txTone != null)
            {
                text += " txtone=" + txTone;
            }
            return Set(SetTrack, TrackValue(rxHz, txHz), text);
        }

        public static string TrackValue(long rxHz, long txHz)
        {
            return rxHz.ToString(CultureInfo.InvariantCulture) + " " + txHz.ToString(CultureInfo.InvariantCulture);
        }

        // KISS's persistence (command 02), which the radio keeps: how readily
        // a packet of ours that waits takes a free slot, 0 to 255. Not
        // answered. False when not connected.
        public bool Persistence(byte value)
        {
            if (step != Step.Connected || Radio == null)
            {
                return false;
            }
            Write(Kiss.Encode(Kiss.CommandPersistence, new[] { value }));
            return true;
        }

        // This station's SSID, 0 (none) to 15. Like Skip() it is written to
        // the radio's codeplug: the sender's SSID in the APRS settings the
        // radio sends with now, which its own menu sets as well, so the
        // radio's own messages and beacons go out with it too. INFO follows
        // with the new SSID. SetFinished answers, with SetSsid and the number.
        public bool Ssid(int ssid)
        {
            string value = ssid.ToString(CultureInfo.InvariantCulture);
            return ssid >= 0 && ssid <= 15 && Radio != null && Radio.KnowsSsid && Set(SetSsid, value, "SSID ssid=" + value);
        }

        // This station's callsign, as RadioStatus.CleanCallsign() makes it.
        // Written to the radio's codeplug, where Radio Setup's Callsign writes
        // it, so the radio's own packets carry it too, at once. INFO follows
        // with it. SetFinished answers, with SetCallsign and the callsign.
        public bool Callsign(string call)
        {
            string problem;
            string clean = RadioStatus.CleanCallsign(call, out problem);
            return clean != null && Radio != null && Radio.KnowsOwnIds && Set(SetCallsign, clean, "CALLSIGN call=" + clean);
        }

        // This station's DMR ID. Written to the radio's codeplug and used from
        // then on, except on a channel that has a DMR ID of its own. INFO
        // follows, with dmrid=. SetFinished answers, with SetDmrId and the ID.
        public bool DmrId(int id)
        {
            string value = id.ToString(CultureInfo.InvariantCulture);
            return id > 0 && id <= DmrTalker.MaxId && Radio != null && Radio.KnowsOwnIds && Set(SetDmrId, value, "DMRID id=" + value);
        }

        // Whether the radio starts by itself when its DC supply comes back,
        // even when it was switched off with its power key before the supply
        // went. Kept in the radio's settings. INFO follows, with dcon=1 when
        // it does. SetFinished answers, with SetDcOn and "on" or "off".
        public bool DcOn(bool on)
        {
            string word = on ? "on" : "off";
            return Radio != null && Radio.KnowsDcOn && Set(SetDcOn, word, "DCON " + word);
        }

        // The times the radio's own time-out timer can be set to, in seconds.
        // There is no off: it is what keeps a PTT left on, or latched and
        // forgotten, from transmitting until the radio overheats.
        public static readonly int[] TimeOutChoices = { 60, 120, 180, 300 };

        // The radio's own time-out timer: the longest any transmission made
        // with a PTT may last, the microphone's as well as this program's. A
        // channel's own timer still counts when it is the shorter. Kept in
        // the radio's settings. INFO follows, and says it (tot=). SetFinished
        // answers, with SetTimeOut and the seconds.
        public bool TimeOut(int seconds)
        {
            string value = seconds.ToString(CultureInfo.InvariantCulture);
            return Array.IndexOf(TimeOutChoices, seconds) >= 0 && Radio != null && Radio.KnowsTimeOut && Set(SetTimeOut, value, "TOT s=" + value);
        }

        // The radio's PTT latch: one press of the PTT starts a transmission
        // and the next ends it. The radio's own option (Radio options, PTT
        // latch), for the microphone's PTT; this program's PTT key does the
        // same while it is on. Kept in the radio's settings. INFO follows,
        // with latch=1 while it is on. SetFinished answers, with SetLatch and
        // "on" or "off".
        public bool PttLatch(bool on)
        {
            string word = on ? "on" : "off";
            return Radio != null && Radio.KnowsTimeOut && Set(SetLatch, word, "LATCH " + word);
        }

        // Leaves channel number channel (RadioChannel.Number) out of the
        // radio's scan, or puts it back. Unlike the settings above this is
        // written to the radio's codeplug: the channel's Zone skip and All
        // skip flags, which its own scan reads. SetFinished answers, with
        // SetSkip and "<channel> on" or "<channel> off".
        public bool Skip(int channel, bool skip)
        {
            if (Radio == null || !Radio.KnowsSkip || channel < 1 || channel > 1024)
            {
                return false;
            }
            string number = channel.ToString(CultureInfo.InvariantCulture);
            string word = skip ? "on" : "off";
            return Ask(new Request { Kind = RequestKind.Set, What = SetSkip, Channel = channel, Value = number + " " + word, Text = "SKIP " + word + " ch=" + number });
        }

        // Channel Watch: the channel the radio goes to when a signal comes up
        // on it (RadioChannel.Number), and whether it does; turned off, the
        // radio keeps the channel. Kept in the radio's settings, as its
        // channel screen's quick menu sets it. INFO follows with watch= and
        // watchon=. SetFinished answers, with SetWatch and "<channel> on" or
        // "<channel> off". scan: the tone scans wanted, 1 the output's (the
        // receive tone), 2 the input's (the transmit tone), 3 both, 0 none;
        // -1 as they are. The radio runs them when stations are heard on the
        // channel, each until its tone is found and saved. INFO says
        // watchscan= while any is wanted, and watchwhy= when one would not start.
        public bool Watch(int channel, bool on, int scan = -1)
        {
            if (Radio == null || !Radio.KnowsWatch || channel < 1 || channel > 1024)
            {
                return false;
            }
            string number = channel.ToString(CultureInfo.InvariantCulture);
            string word = on ? "on" : "off";
            string text = "WATCH " + word + " ch=" + number;
            if (scan >= 0)
            {
                text += " scan=" + (scan & 3).ToString(CultureInfo.InvariantCulture);
            }
            return Ask(new Request { Kind = RequestKind.Set, What = SetWatch, Value = number + " " + word, Text = text });
        }

        private bool Set(string what, string value, string text)
        {
            if (Radio == null || !Radio.KnowsSettings)
            {
                return false;
            }
            return Ask(new Request { Kind = RequestKind.Set, What = what, Value = value, Text = text });
        }

        private bool Ask(Request r)
        {
            if (step != Step.Connected || Radio == null || !Radio.KnowsChannels)
            {
                return false;
            }
            // A setting says what the radio is to be set to, so only the last
            // one asked for matters: one still waiting its turn gives way to
            // it. A slider dragged across sends where it stopped, not every
            // step on the way.
            if (r.Kind == RequestKind.Set)
            {
                for (LinkedListNode<Request> n = requests.First; n != null;)
                {
                    LinkedListNode<Request> next = n.Next;
                    if (n.Value.Kind == RequestKind.Set && n.Value.What == r.What && n.Value.Channel == r.Channel && n.Value.Zone == r.Zone) // Scan-skip: one for each channel; a zone's: one for each zone
                    {
                        requests.Remove(n);
                    }
                    n = next;
                }
            }
            // The same question twice, from a double click, is asked once.
            // A list is asked for once however often it is wanted. A change
            // is another matter: asked again after a different one, it is a
            // new one (channel A, then B, then A again must end on A), so it
            // is only a copy of the one asked just before it. A change of
            // channel asked twice goes to the radio once and is answered
            // twice: whoever asked keeps count of what is still to come.
            if (r.Kind == RequestKind.Zones || r.Kind == RequestKind.ZonesOf || r.Kind == RequestKind.Channels || r.Kind == RequestKind.TgLists)
            {
                if (asking != null && asking.Text == r.Text)
                {
                    return true;
                }
                foreach (Request q in requests)
                {
                    if (q.Text == r.Text)
                    {
                        return true;
                    }
                }
            }
            else
            {
                Request before = (requests.Count > 0) ? requests.Last.Value : asking;
                if (before != null && before.Text == r.Text)
                {
                    before.Copies++;
                    return true;
                }
            }
            requests.AddLast(r);
            return true;
        }

        // Queues a frame for the radio to transmit. They go one at a time, each
        // when the radio has answered for the one before. False when not connected.
        public bool Send(Ax25Frame frame, bool first = false)
        {
            if (step != Step.Connected)
            {
                return false;
            }
            if (first)
            {
                sendQueue.AddFirst(frame);
            }
            else
            {
                sendQueue.AddLast(frame);
            }
            return true;
        }

        // Takes back a frame given to Send() that is still waiting its turn:
        // SendFinished then says "withdrawn" for it, and it never reaches the
        // radio. One the radio already has stays with it (the radio has no way
        // to be told to drop it) and is answered as usual. False for that, and
        // for a frame that is not waiting at all.
        public bool Withdraw(Ax25Frame frame)
        {
            if (frame == null || !sendQueue.Remove(frame))
            {
                return false;
            }
            Say("Taken back before it was sent: " + frame);
            SendFinished?.Invoke(frame, "withdrawn");
            return true;
        }

        public void Tick()
        {
            long now = clock.NowMs;

            switch (step)
            {
                case Step.Idle:
                    if (now >= nextRoundAt)
                    {
                        StartRound(now);
                    }
                    break;

                case Step.Identify:
                    TickIdentify(now);
                    break;

                case Step.Hello:
                    TickHello(now);
                    break;

                case Step.Connected:
                    TickConnected(now);
                    break;

                case Step.Names:
                    TickNames();
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Looking

        private void StartRound(long now)
        {
            nextRoundAt = now + RoundIntervalMs;
            finding = Finding.Nothing;
            findingText = null;

            IList<SerialPortEntry> all;
            try
            {
                all = ports.ListPorts();
            }
            catch (Exception e)
            {
                Say("Could not list the serial ports: " + e.Message);
                SetStatus(LookingText);
                return;
            }

            // The list goes to Details when it changes, not every two seconds.
            var list = new StringBuilder();
            foreach (SerialPortEntry e in all)
            {
                list.Append(e.PortName).Append('=').Append(e.DeviceName).Append(';');
            }
            bool changed = list.ToString() != lastPortList;
            lastPortList = list.ToString();

            candidates = new List<SerialPortEntry>();
            if (changed)
            {
                Say((all.Count == 0) ? "Serial ports: none." : ("Serial ports: " + all.Count + "."));
            }
            foreach (SerialPortEntry e in all)
            {
                bool match = PortRules.LooksLikeRadio(e.DeviceName);
                if (match)
                {
                    candidates.Add(e);
                }
                if (changed)
                {
                    Say("  " + e.PortName + " \"" + e.DeviceName + "\": " +
                        (match ? "a candidate, its name contains \"" + PortRules.NameMark + "\"" : "passed over, its name does not contain \"" + PortRules.NameMark + "\""));
                }
            }

            candidateIndex = 0;
            NextCandidate(now);
        }

        private void NextCandidate(long now)
        {
            while (candidateIndex < candidates.Count)
            {
                SerialPortEntry c = candidates[candidateIndex];

                try
                {
                    port = ports.Open(c.PortName);
                }
                catch (PortInUseException)
                {
                    Found(Finding.Busy, "The radio is there (" + c.PortName + ") but another program is using it. Close the CPS.",
                        c.PortName + ": another program has it open.");
                    candidateIndex++;
                    continue;
                }
                catch (Exception e)
                {
                    Found(Finding.Busy, "The radio is there (" + c.PortName + ") but it cannot be opened.", c.PortName + ": cannot be opened: " + e.Message);
                    candidateIndex++;
                    continue;
                }

                reader.Reset();
                loose.Clear();
                Identity = null;
                if (Write(RadioIdentity.Request))
                {
                    step = Step.Identify;
                    deadline = now + IdentifyTimeoutMs;
                    return;
                }

                Found(Finding.NoAnswer, "Something on " + c.PortName + " looks like the radio but does not answer.", c.PortName + ": could not be written to.");
                ClosePort();
                candidateIndex++;
            }

            // Every candidate tried, none connected.
            step = Step.Idle;
            SetStatus((finding == Finding.Nothing) ? LookingText : findingText);
        }

        private void Found(Finding what, string status, string detail)
        {
            Say(detail);
            if (what >= finding)
            {
                finding = what;
                findingText = status;
            }
        }

        private void TickIdentify(long now)
        {
            if (!ReadPort(null))
            {
                Found(Finding.NoAnswer, "Something on " + Candidate + " looks like the radio but does not answer.", Candidate + ": stopped working while being asked what it is.");
                ClosePort();
                candidateIndex++;
                NextCandidate(now);
                return;
            }

            RadioIdentity id = RadioIdentity.Find(loose);
            if (id != null)
            {
                Identity = id;
                loose.Clear();

                if (!id.IsMd9600)
                {
                    Found(Finding.Handheld, "Found a handheld (" + id.TypeName + ") on " + Candidate + ". Still looking for the MD-9600.",
                        Candidate + ": an OpenGD77 " + id.TypeName + ", not the MD-9600.");
                    ClosePort();
                    candidateIndex++;
                    NextCandidate(now);
                    return;
                }

                Say(Candidate + ": an MD-9600, firmware " + id.Commit + " built " + id.BuildDateText + ". Saying HELLO.");
                if (Write(Kiss.EncodeText(Hello)))
                {
                    step = Step.Hello;
                    deadline = now + HelloTimeoutMs;
                }
                return;
            }

            if (now >= deadline)
            {
                Found(Finding.NoAnswer, "Something on " + Candidate + " looks like the radio but does not answer.",
                    Candidate + ": no answer to the radio-information read in " + IdentifyTimeoutMs + " ms" + (loose.Count > 0 ? " (" + loose.Count + " other bytes)" : "") + ".");
                ClosePort();
                candidateIndex++;
                NextCandidate(now);
            }
        }

        private void TickHello(long now)
        {
            var frames = new List<KissFrame>();
            if (!ReadPort(frames))
            {
                return; // ReadPort has dealt with it
            }

            for (int i = 0; i < frames.Count; i++)
            {
                RadioStatus status = frames[i].IsCompanionMessage ? RadioStatus.Parse(frames[i].Text) : null;
                if (status != null)
                {
                    Connect(now, status);

                    // What the radio said in the same breath as its answer is
                    // not lost: its lights and its meter come right behind.
                    for (int k = i + 1; k < frames.Count && step == Step.Connected; k++)
                    {
                        Take(now, frames[k]);
                    }
                    return;
                }
            }

            if (loose.Contains((byte)'-') || now >= deadline)
            {
                string old = "Found the MD-9600, but its firmware cannot talk to this program. It needs " + FirmwareNeeded +
                             ". On the radio now: " + Identity.Commit + ", built " + Identity.BuildDateText + ".";
                Found(Finding.OldFirmware, old, Candidate + (loose.Contains((byte)'-') ? ": answered HELLO with '-'" : ": did not answer HELLO") +
                                               ": its firmware does not have the link.");
                ClosePort();
                candidateIndex++;
                NextCandidate(now);
            }
        }

        private string Candidate
        {
            get { return (candidateIndex < candidates.Count) ? candidates[candidateIndex].PortName : "?"; }
        }

        // ------------------------------------------------------------------
        // Connected

        private void Connect(long now, RadioStatus status)
        {
            PortName = Candidate;
            step = Step.Connected;
            lastHelloAt = now;
            lastInfoAt = now;
            lastPortCheckAt = now;
            lastControlAt = now; // the HELLO that was just answered
            Meter = null;
            listenAsking = false;
            listenUnanswered = 0;
            lastListenAskAt = long.MinValue / 2;
            ListenRefusal = null;
            strangeSoundSaid = false;
            sweepId = 0;   // the radio ends a scan with the session
            PttReset();
            Say("Connected on " + PortName + ". " + status.Text);
            UpdateRadio(status);
        }

        private void UpdateRadio(RadioStatus status)
        {
            Radio = status;
            Restate();
        }

        // The status line, from what the radio last said about itself and
        // about its scan. While it scans the line does not name the channel:
        // that changes several times a second, and a DMR channel going by is
        // nothing to put right.
        private void Restate()
        {
            RadioStatus status = Radio;
            if (status == null)
            {
                return;
            }
            if (Meter != null && Meter.Scanning)
            {
                SetStatus(status.HasCall
                    ? "Connected: " + status.CallWithSsid + ", scanning."
                    : "Connected, but the radio has no callsign. " + status.WhereToSetCall);
            }
            else if (!status.IsFm)
            {
                SetStatus(OnDmrText);
            }
            else if (!status.HasCall)
            {
                SetStatus("Connected on " + status.FrequencyText + ", but the radio has no callsign. " + status.WhereToSetCall);
            }
            else
            {
                SetStatus("Connected: " + status.CallWithSsid + " on " + status.WhereText + ".");
            }
        }

        // One frame from a connected radio.
        private void Take(long now, KissFrame f)
        {
            // A SIG belongs to the frame straight after it, and to no other.
            int? sig = sigWaiting;
            sigWaiting = null;
            if (f.IsPacket)
            {
                sigWaiting = sig;
                Ax25Frame frame = Ax25Frame.Decode(f.Data);
                if (frame != null && !frame.IsUi)
                {
                    // Connected packet (Winlink, a BBS) heard on the channel: firmware 1.6 on
                    // passes it to the PC for programs that use it. It is not APRS.
                    OtherPacketReceived?.Invoke(frame);
                }
                else if (frame != null)
                {
                    PacketsReceived++;
                    LastPacketDbm = sigWaiting;
                    PacketReceived?.Invoke(frame, f.Data);
                    LastPacketDbm = null;
                }
                else
                {
                    Say("A packet from the radio that is not AX.25 (" + f.Data.Length + " bytes).");
                }
            }
            else if (f.IsSound)
            {
                SoundFrame sound = SoundFrame.Parse(f.Data);
                if (sound != null)
                {
                    SoundFrames++;
                    SoundReceived?.Invoke(sound);
                }
                else if (!strangeSoundSaid)
                {
                    strangeSoundSaid = true; // once: there would be fifty a second
                    Say("Sound from the radio in a form this program does not know (" + f.Data.Length + " bytes): it is not played.");
                }
            }
            else if (f.IsDmrData)
            {
                TakeDmr(now, f.Data);
            }
            else if (f.IsSweep)
            {
                SweepFrame readings = SweepFrame.Parse(f.Data);
                if (readings != null && readings.Id == sweepId)
                {
                    SweepFrames++;
                    SweepReceived?.Invoke(readings);
                }
                else if (readings != null && sweepId == 0 && !SweepAsked() && now - lastStraySweepAt >= StraySweepGapMs)
                {
                    // A scan nobody here wants: one left going by a copy of
                    // this program that ended without saying so. The radio
                    // would stay silent on that band until a key is pressed.
                    lastStraySweepAt = now;
                    Say("The radio is scanning a band for a program that is gone: asking it to stop.");
                    Ask(new Request { Kind = RequestKind.Sweep, What = SweepStopWord, Text = "SWEEP stop" });
                }
            }
            else if (f.IsCompanionMessage)
            {
                string text = f.Text;
                RadioStatus status = RadioStatus.Parse(text);
                if (status != null)
                {
                    lastInfoAt = now;
                    if (Radio == null || Radio.Text != status.Text)
                    {
                        bool sameChannel = Radio != null && Radio.FrequencyHz == status.FrequencyHz && Radio.ModeText == status.ModeText && Radio.CallWithSsid == status.CallWithSsid &&
                                           Radio.Zone == status.Zone && Radio.Channel == status.Channel && Radio.ChannelName == status.ChannelName;
                        // Not while it scans: the channel changes four times a second.
                        if (!sameChannel && (Meter == null || !Meter.Scanning))
                        {
                            Say("Radio: " + text);
                        }
                        UpdateRadio(status);
                    }
                }
                else if (text.StartsWith("TX ", StringComparison.Ordinal))
                {
                    string result = text.Substring(3);
                    if (result.StartsWith("no ", StringComparison.Ordinal))
                    {
                        result = result.Substring(3);
                    }
                    Finish(result);
                }
                else if (text.StartsWith("DMRTX ", StringComparison.Ordinal))
                {
                    DmrAnswer(text);
                }
                else if (text.StartsWith("STAT ", StringComparison.Ordinal))
                {
                    // Not written to the Details page: there are ten a second.
                    RadioMeter meter = RadioMeter.Parse(text);
                    if (meter != null && (Meter == null || Meter.Text != meter.Text))
                    {
                        int scanBefore = (Meter != null) ? Meter.Scan : 0;
                        Meter = meter;
                        if (meter.Scan != scanBefore)
                        {
                            // A scan begun, stopped on a channel, moved on or ended:
                            // once each in Details, with where the radio is.
                            Say((meter.Scan == 0) ? "The radio's scan has ended" + Where() + "."
                                : (meter.Scan == 2) ? "The radio's scan has stopped on a channel" + Where() + "."
                                : (scanBefore == 0) ? "The radio is scanning." : "The radio's scan has moved on.");
                            Restate();
                        }
                        MeterChanged?.Invoke(meter);
                    }
                }
                else if (text.StartsWith("PTT ", StringComparison.Ordinal))
                {
                    PttAnswer(text);
                }
                else if (text.StartsWith("CALL ", StringComparison.Ordinal)) // with its space: CALLSIGN ok is an answer
                {
                    // Not written to the Details page: one for every over.
                    DmrTalker talker;
                    if (DmrTalker.TryParse(text, out talker))
                    {
                        SetCall(talker);
                    }
                }
                else if (text.StartsWith("CODE ", StringComparison.Ordinal))
                {
                    HeardCode code;
                    if (HeardCode.TryParse(text, DateTime.UtcNow, out code))
                    {
                        Say(HeardCode.KindName(code.Kind) + " heard on " + code.Channel + ", " + code.Dbm.ToString(CultureInfo.InvariantCulture) + " dBm: " + code.Text);
                        CodeHeard?.Invoke(code);
                    }
                }
                else if (text.StartsWith("SWEEP end", StringComparison.Ordinal))
                {
                    // Not an answer: the radio's own word that its band scan is over.
                    string why = text.Substring(9).Trim();
                    sweepId = 0;
                    Say("The radio has ended its band scan: " + why + ".");
                    SweepEnded?.Invoke(why);
                }
                else if (text.StartsWith("XBAND end", StringComparison.Ordinal))
                {
                    string why = text.Substring(9).Trim();
                    Say("The radio has ended the crossband: " + why + ".");
                    CrossbandEnded?.Invoke(why);
                }
                else if (text.StartsWith("DECODE end", StringComparison.Ordinal))
                {
                    string why = text.Substring(10).Trim();
                    Say("The radio has left Decode Channel: " + why + ".");
                    DecodeEnded?.Invoke(why);
                }
                else if (text.StartsWith("SIG ", StringComparison.Ordinal))
                {
                    // The strength of the packet that comes next, in the same write.
                    // Not written to the Details page: one for every packet.
                    string word;
                    Dictionary<string, string> sf = RadioStatus.Fields(text, out word);
                    long dbm = RadioStatus.Number(sf, "s");
                    sigWaiting = (sf.ContainsKey("s") && dbm >= -200 && dbm <= 50) ? (int?)dbm : null;
                }
                else
                {
                    Answer(now, text);
                }
            }
        }

        // ": APRS, 144.390 MHz FMW", for a line on the Details page.
        private string Where()
        {
            return (Radio == null) ? "" : ": " + Radio.WhereText + " " + Radio.ModeText;
        }

        private void TickConnected(long now)
        {
            var frames = new List<KissFrame>();
            if (!ReadPort(frames))
            {
                return;
            }
            loose.Clear(); // nothing but frames is expected now

            foreach (KissFrame f in frames)
            {
                Take(now, f);
            }

            if (step != Step.Connected)
            {
                return;
            }

            if (now - lastInfoAt >= InfoTimeoutMs)
            {
                Lose(now, "the radio stopped answering HELLO");
                return;
            }

            if (now - lastHelloAt >= HelloIntervalMs && now - lastControlAt >= ControlGapMs)
            {
                lastHelloAt = now;
                lastControlAt = now;
                if (!Write(Kiss.EncodeText(Hello)))
                {
                    return;
                }
            }

            if (now - lastPortCheckAt >= RoundIntervalMs)
            {
                lastPortCheckAt = now;
                try
                {
                    bool present = false;
                    foreach (SerialPortEntry e in ports.ListPorts())
                    {
                        if (string.Equals(e.PortName, PortName, StringComparison.OrdinalIgnoreCase))
                        {
                            present = true;
                        }
                    }
                    if (!present)
                    {
                        Lose(now, PortName + " is gone from the list of ports");
                        return;
                    }
                }
                catch (Exception)
                {
                    // Not being able to list the ports says nothing about this one.
                }
            }

            if (sending != null && now - sendingSince >= SendAnswerTimeoutMs)
            {
                Finish("no answer from the radio");
            }

            TickPtt(now);
            TickListen(now);
            TickRequests(now);
            if (step != Step.Connected)
            {
                return;
            }

            TickDmr(now);

            if (sending == null && sendQueue.Count > 0 && !Decoding)
            {
                sending = sendQueue.First.Value;
                sendQueue.RemoveFirst();
                sendingSince = now;
                if (Write(Kiss.Encode(Kiss.CommandData, sending.Encode())))
                {
                    FramesSent++;
                }
            }
        }

        // ------------------------------------------------------------------
        // The PTT key

        // PTT on or off when what the radio last said is not what is wanted,
        // one at a time, and asked again when it goes unanswered. A refusal
        // stands until Ptt(true) is called again.
        private void TickPtt(long now)
        {
            if (Radio == null || !Radio.KnowsPtt)
            {
                return;
            }
            if (pttAsking != null)
            {
                if (now - pttAskedAt < PttAnswerMs)
                {
                    return;
                }
                if (pttTries >= PttTries)
                {
                    Say("No answer from the radio to " + pttAsking + ".");
                    if (pttAsking == "PTT on" && pttWanted)
                    {
                        PttRefusal = "no answer";
                    }
                    pttAsking = null;
                    pttConfirmed = false; // PTT off unanswered: the radio lets go by itself when the sound stops
                    return;
                }
            }
            else
            {
                if (pttWanted == pttConfirmed || (pttWanted && (PttRefusal != null || PttEnded != null)))
                {
                    return;
                }
                pttTries = 0;
            }
            if (now - lastControlAt < ControlGapMs)
            {
                return;
            }
            pttAsking = pttWanted ? "PTT on" : "PTT off";
            pttAskedAt = now;
            pttTries++;
            lastControlAt = now;
            Write(Kiss.EncodeText(pttAsking));
        }

        private void PttAnswer(string text)
        {
            if (text.StartsWith("PTT done ", StringComparison.Ordinal))
            {
                // What became of the transmission, for Details: frames taken,
                // lost when they came, never come, breaks, skips, the carrier.
                Say("The radio's report on the transmission: " + text.Substring(9) + ".");
                return;
            }
            if (text.StartsWith("PTT end ", StringComparison.Ordinal))
            {
                string why = text.Substring(8);
                Say("The radio stopped transmitting for this PC: " + why + ".");
                pttConfirmed = false;
                if (pttWanted)
                {
                    PttEnded = why;
                }
                return;
            }
            string result = text.Substring(4);
            if (result.StartsWith("no ", StringComparison.Ordinal))
            {
                result = result.Substring(3);
            }
            string asked = pttAsking;
            pttAsking = null;
            if (asked == "PTT on")
            {
                pttConfirmed = result == "ok";
                if (result == "ok")
                {
                    Say("The radio is transmitting for this PC.");
                }
                else if (pttWanted)
                {
                    Say("The radio refused PTT on: " + result + ".");
                    PttRefusal = result;
                }
            }
            else if (asked == "PTT off")
            {
                pttConfirmed = false;
                Say("PTT let go: the radio stops transmitting when the sound it has is played.");
            }
        }

        private void PttReset()
        {
            pttConfirmed = false;
            pttAsking = null;
            pttTries = 0;
        }

        // ------------------------------------------------------------------
        // The radio's sound

        // The radio says in every INFO whether it sends its sound (au). When
        // that is not what is wanted, it is asked: at once when what is wanted
        // has changed, otherwise not more often than ListenAskGapMs, which is
        // also what the INFO after an answer needs to arrive. The radio stops
        // sending whenever its session with the companion ends (BYE, the CPS,
        // 35 seconds without HELLO), so this is also what starts it again.
        private void TickListen(long now)
        {
            if (Radio == null || !Radio.KnowsSound || Radio.Sound < 0 || Radio.SendsSound == listenWanted)
            {
                return;
            }
            if (listenAsking || ListenRefusal != null)
            {
                return;
            }
            if (listenAskedFor == listenWanted && now - lastListenAskAt < ListenAskGapMs)
            {
                return;
            }
            if (Ask(new Request { Kind = RequestKind.Sound, What = listenWanted ? "on" : "off", Text = "AUDIO " + (listenWanted ? "on" : "off") }))
            {
                listenAsking = true;
                listenAskedFor = listenWanted;
                lastListenAskAt = now;
            }
        }

        // ------------------------------------------------------------------
        // Zones, channels, changing channel

        private void TickRequests(long now)
        {
            if (asking != null && now >= askingDeadline)
            {
                Request r = asking;
                asking = null;
                // Nuisance and Continue are for the channel the scan has stopped
                // on now: asked again three seconds later, they could land on
                // the next one it stops on.
                bool forThisMoment = r.Kind == RequestKind.Scan && (r.What == ScanNuisance || r.What == ScanContinue || r.What == ScanUp || r.What == ScanDown);
                // A zone or a channel added may have been added, its answer
                // lost; and one deleted, deleted: the zone that has its
                // number now is another.
                bool writesOnce = r.Kind == RequestKind.Set && (r.What == SetNewZone || r.What == SetNewChannel || r.What == SetDeleteChannel || r.What == SetDeleteZone);
                // A satellite's frequencies are for the moment they were worked out.
                forThisMoment = forThisMoment || writesOnce || (r.Kind == RequestKind.Set && r.What == SetTrack) ||
                                (r.Kind == RequestKind.Decode && (r.What == DecodeDmrWord || r.What == DecodeFmWord));
                if (r.Tries < RequestTries && !forThisMoment)
                {
                    Say("No answer from the radio to " + r.Text + ": asking again.");
                    requests.AddFirst(r);
                }
                else
                {
                    Say("No answer from the radio to " + r.Text + ".");
                    Fail(r, "no answer from the radio");
                }
            }

            if (asking != null || requests.Count == 0 || now - lastControlAt < ControlGapMs)
            {
                return;
            }

            Request next = requests.First.Value;
            bool startsScan = next.Kind == RequestKind.Scan && next.What == ScanStart;
            bool movesRadio = next.Kind == RequestKind.Select || (next.Kind == RequestKind.Set && (next.What == SetMode || next.What == SetTune));
            startsScan = startsScan || (next.Kind == RequestKind.Sweep && next.What == SweepStartWord) ||
                         (next.Kind == RequestKind.Crossband && next.What == CrossbandStartWord) ||
                         (next.Kind == RequestKind.Decode && next.What == DecodeOnWord);
            if ((movesRadio || startsScan) && !Decoding && (sending != null || sendQueue.Count > 0 || DmrWaiting > 0))
            {
                // A packet of ours would go out on the new channel or in the
                // new mode, or be refused by a radio that is scanning: it
                // goes first.
                return;
            }

            requests.RemoveFirst();
            next.Tries++;
            asking = next;
            askingDeadline = now + ((next.Kind == RequestKind.Set && next.What == SetTgList) ? TgListAnswerMs : AnswerTimeoutMs);
            lastControlAt = now;
            zonesSoFar.Clear();
            channelsSoFar.Clear();
            tgListsSoFar.Clear();
            Write(Kiss.EncodeText(next.Text));
        }

        private void Answer(long now, string text)
        {
            Request r = asking;
            if (r == null)
            {
                return; // late: a question already given up
            }

            if (r.Kind == RequestKind.Zones || r.Kind == RequestKind.ZonesOf)
            {
                RadioZone z = RadioZone.Parse(text);
                if (z != null)
                {
                    zonesSoFar.Add(z);
                    askingDeadline = now + AnswerTimeoutMs;
                }
                else if (text.StartsWith("ZONES done", StringComparison.Ordinal))
                {
                    asking = null;
                    if (r.Kind == RequestKind.ZonesOf)
                    {
                        ZonesOfListed?.Invoke(r.Channel, new List<RadioZone>(zonesSoFar));
                    }
                    else
                    {
                        ZonesListed?.Invoke(new List<RadioZone>(zonesSoFar));
                    }
                }
            }
            else if (r.Kind == RequestKind.Channels)
            {
                RadioChannel c = RadioChannel.Parse(text);
                if (c != null && c.Zone == r.Zone)
                {
                    channelsSoFar.Add(c);
                    askingDeadline = now + AnswerTimeoutMs;
                }
                else if (text.StartsWith("CHANNELS done", StringComparison.Ordinal))
                {
                    asking = null;
                    ChannelsListed?.Invoke(r.Zone, new List<RadioChannel>(channelsSoFar));
                }
            }
            else if (r.Kind == RequestKind.TgLists)
            {
                RadioTgList t = RadioTgList.Parse(text);
                int list;
                TalkGroup member = RadioTgList.ParseMember(text, out list);
                if (t != null)
                {
                    tgListsSoFar.Add(t);
                    askingDeadline = now + AnswerTimeoutMs;
                }
                else if (member != null)
                {
                    // Its list's own line came just before it.
                    if (tgListsSoFar.Count > 0 && tgListsSoFar[tgListsSoFar.Count - 1].Number == list)
                    {
                        tgListsSoFar[tgListsSoFar.Count - 1].TalkGroups.Add(member);
                    }
                    askingDeadline = now + AnswerTimeoutMs;
                }
                else if (text.StartsWith("TGLISTS done", StringComparison.Ordinal))
                {
                    asking = null;
                    TgListsListed?.Invoke(new List<RadioTgList>(tgListsSoFar));
                }
            }
            else if (r.Kind == RequestKind.Select && text.StartsWith("SELECT ", StringComparison.Ordinal))
            {
                string result = text.Substring(7);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                if (result != "ok")
                {
                    Say("The radio did not change channel: " + result + ".");
                }
                SelectDone(r, result);
            }
            else if (r.Kind == RequestKind.Scan && text.StartsWith("SCAN ", StringComparison.Ordinal))
            {
                string result = text.Substring(5);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                Say((result == "ok") ? "The radio did as asked: " + r.Text + "." : "The radio refused " + r.Text + ": " + result + ".");
                ScanFinished?.Invoke(r.What, result);
            }
            else if (r.Kind == RequestKind.Set && text.StartsWith(r.What + " ", StringComparison.Ordinal))
            {
                string result = text.Substring(r.What.Length + 1);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                if (r.What != SetTrack || result != "ok")   // one every few seconds through a pass: only a refusal is worth a line
                {
                    Say((result == "ok") ? "The radio did as asked: " + r.Text + "." : "The radio refused " + r.Text + ": " + result + ".");
                }
                SetFinished?.Invoke(r.What, r.Value, result);
            }
            else if (r.Kind == RequestKind.Sweep && text.StartsWith("SWEEP ", StringComparison.Ordinal))
            {
                string result = text.Substring(6);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                if (result != "ok" && r.What == SweepStartWord && r.Channel == sweepId)
                {
                    sweepId = 0;
                }
                Say((result == "ok") ? "The radio did as asked: " + r.Text + "." : "The radio refused " + r.Text + ": " + result + ".");
                SweepFinished?.Invoke(r.What, result);
            }
            else if (r.Kind == RequestKind.Crossband && text.StartsWith("XBAND ", StringComparison.Ordinal))
            {
                string result = text.Substring(6);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                Say((result == "ok") ? "The radio did as asked: " + r.Text + "." : "The radio refused " + r.Text + ": " + result + ".");
                CrossbandFinished?.Invoke(r.What, result);
            }
            else if (r.Kind == RequestKind.Decode && text.StartsWith("DECODE ", StringComparison.Ordinal))
            {
                string result = text.Substring(7);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                if (result != "ok")
                {
                    Say("The radio refused " + r.Text + ": " + result + ".");
                }
                DecodeFinished?.Invoke(r.What, result);
            }
            else if (r.Kind == RequestKind.Sound && text.StartsWith("AUDIO ", StringComparison.Ordinal))
            {
                string result = text.Substring(6);
                if (result.StartsWith("no ", StringComparison.Ordinal))
                {
                    result = result.Substring(3);
                }
                asking = null;
                listenAsking = false;
                listenUnanswered = 0;
                lastListenAskAt = now;
                if (result == "ok")
                {
                    Say((r.What == "on") ? "The radio sends what it plays to this PC." : "The radio has stopped sending what it plays.");
                }
                else
                {
                    // Not asked again until Listen() is, or the next connection.
                    Say("The radio refused " + r.Text + ": " + result + ".");
                    ListenRefusal = result;
                }
            }
        }

        // A SWEEP request is waiting to go, or for its answer.
        private bool SweepAsked()
        {
            if (asking != null && asking.Kind == RequestKind.Sweep)
            {
                return true;
            }
            foreach (Request q in requests)
            {
                if (q.Kind == RequestKind.Sweep)
                {
                    return true;
                }
            }
            return false;
        }

        private void Fail(Request r, string why)
        {
            switch (r.Kind)
            {
                case RequestKind.Zones:
                    ZonesListed?.Invoke(null);
                    break;
                case RequestKind.ZonesOf:
                    ZonesOfListed?.Invoke(r.Channel, null);
                    break;
                case RequestKind.Channels:
                    ChannelsListed?.Invoke(r.Zone, null);
                    break;
                case RequestKind.TgLists:
                    TgListsListed?.Invoke(null);
                    break;
                case RequestKind.Scan:
                    ScanFinished?.Invoke(r.What, why);
                    break;
                case RequestKind.Set:
                    SetFinished?.Invoke(r.What, r.Value, why);
                    break;
                case RequestKind.Sweep:
                    if (r.What == SweepStartWord && r.Channel == sweepId)
                    {
                        sweepId = 0;
                    }
                    SweepFinished?.Invoke(r.What, why);
                    break;
                case RequestKind.Crossband:
                    CrossbandFinished?.Invoke(r.What, why);
                    break;
                case RequestKind.Decode:
                    DecodeFinished?.Invoke(r.What, why);
                    break;
                case RequestKind.Sound:
                    // Nobody waits for it: asked again while the radio's INFO
                    // says other than what is wanted. Not for ever: a radio
                    // that says it knows AUDIO and never answers it (none is
                    // known) would have three lines written to Details every
                    // eleven seconds.
                    listenAsking = false;
                    lastListenAskAt = clock.NowMs;
                    if (State == LinkPhase.Connected && ++listenUnanswered >= ListenTries)
                    {
                        Say("The radio does not answer " + r.Text + ": not asked again until Listen is pressed again.");
                        ListenRefusal = "no answer";
                    }
                    break;
                default:
                    SelectDone(r, why);
                    break;
            }
        }

        // One answer for each time the change of channel was asked.
        private void SelectDone(Request r, string result)
        {
            for (int i = 0; i <= r.Copies; i++)
            {
                SelectFinished?.Invoke(r.Zone, r.Channel, result);
            }
        }

        private void Finish(string result)
        {
            Ax25Frame frame = sending;
            sending = null;
            if (frame != null)
            {
                if (result != "ok")
                {
                    Say("Not sent (" + result + "): " + frame);
                }
                SendFinished?.Invoke(frame, result);
            }
        }

        private void Lose(long now, string why)
        {
            Say("Link lost: " + why + ".");
            ClosePort();
            step = Step.Idle;
            nextRoundAt = now;
            PortName = "";
            lastPortList = null;
            LetGo();
            NamesOver(namesEnding ?? "the link to the radio was lost");
            SetStatus(LookingText);
        }

        // The end of a session with the radio: everything still waiting for
        // it is answered "link lost".
        private void LetGo()
        {
            Radio = null;
            Meter = null;
            SetCall(null);
            PttReset();

            var dropped = new List<Ax25Frame>();
            if (sending != null)
            {
                dropped.Add(sending);
            }
            dropped.AddRange(sendQueue);
            sending = null;
            sendQueue.Clear();
            foreach (Ax25Frame f in dropped)
            {
                SendFinished?.Invoke(f, "link lost");
            }
            DmrLose();

            var unanswered = new List<Request>();
            if (asking != null)
            {
                unanswered.Add(asking);
            }
            unanswered.AddRange(requests);
            asking = null;
            requests.Clear();
            foreach (Request r in unanswered)
            {
                Fail(r, "link lost");
            }
        }

        // ------------------------------------------------------------------
        // The port

        // Takes in what has arrived. False when the port failed; the link, or this
        // candidate, has then been given up.
        private bool ReadPort(List<KissFrame> frames)
        {
            var sink = frames ?? new List<KissFrame>();
            try
            {
                for (int guard = 0; guard < 64; guard++)
                {
                    int n = port.Read(readBuffer);
                    if (n <= 0)
                    {
                        break;
                    }

                    // The radio-information answer is looked for in the raw bytes:
                    // with the USB KISS setting on, a packet may be on its way when
                    // the question goes, and the answer can land in the middle of
                    // it. The reader still sees every byte, so that it knows where
                    // the frames are once the answer has been taken.
                    if (step == Step.Identify)
                    {
                        for (int i = 0; i < n; i++)
                        {
                            loose.Add(readBuffer[i]);
                        }
                        reader.Push(readBuffer, n, sink, null);
                    }
                    else
                    {
                        reader.Push(readBuffer, n, sink, loose);
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                PortFailed(e);
                return false;
            }
        }

        private bool Write(byte[] data)
        {
            try
            {
                port.Write(data);
                return true;
            }
            catch (Exception e)
            {
                PortFailed(e);
                return false;
            }
        }

        private void PortFailed(Exception e)
        {
            long now = clock.NowMs;
            if (step == Step.Connected || step == Step.Names)
            {
                Lose(now, PortName + " stopped working (" + e.Message + ")");
            }
            else
            {
                Found(Finding.NoAnswer, "Something on " + Candidate + " looks like the radio but does not answer.", Candidate + ": " + e.Message);
                ClosePort();
                candidateIndex++;
                NextCandidate(now);
            }
        }

        private void ClosePort()
        {
            if (port != null)
            {
                try
                {
                    port.Dispose();
                }
                catch (Exception)
                {
                    // A port that has gone may fail to close as well.
                }
                port = null;
            }
        }

        // The program is closing. The radio is told (BYE), so that it stops
        // sending at once and the next program to open the port, the CPS, finds
        // it quiet; otherwise it would go on for the 35 seconds a HELLO lasts.
        public void Close()
        {
            if (step == Step.Connected && port != null)
            {
                try
                {
                    port.Write(Kiss.EncodeText(Bye));
                }
                catch (Exception)
                {
                    // The radio has gone already.
                }
            }
            if (step == Step.Names)
            {
                NamesEnd(NamesStopped); // not left on the CPS's screen
            }
            ClosePort();
            step = Step.Idle;
            SetCall(null);
        }

        // Who is talking, as the radio has just said it.
        private void SetCall(DmrTalker talker)
        {
            if ((talker == null) ? (Call == null) : talker.Same(Call))
            {
                return;
            }
            Call = talker;
            CallChanged?.Invoke(talker);
        }

        private void Say(string text)
        {
            Detail?.Invoke(text);
        }

        private void SetStatus(string text)
        {
            if (text != StatusLine)
            {
                StatusLine = text;
                StatusChanged?.Invoke();
            }
        }
    }
}
