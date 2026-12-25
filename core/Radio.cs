// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// What the radio says about itself: the CPS's radio-information read (any
// OpenGD77 firmware answers it), and the link's INFO message (only firmware
// with the link sends it).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenGD77Companion.Core
{
    // The answer to R, area 9: README section 2.2.
    public sealed class RadioIdentity
    {
        public static readonly byte[] Request = { (byte)'R', 9, 0, 0, 0, 0, 0, 0 };

        public int StructVersion { get; private set; }
        public int RadioType { get; private set; }
        public string Commit { get; private set; }
        public string BuildDate { get; private set; }
        public uint FlashId { get; private set; }
        public int Features { get; private set; }

        public bool IsMd9600 { get { return RadioType == 5; } }

        public string TypeName
        {
            get
            {
                switch (RadioType)
                {
                    case 0: return "GD-77";
                    case 1: return "GD-77S";
                    case 2: return "DM-1801";
                    case 3: return "RD-5R";
                    case 4: return "DM-1801A";
                    case 5: return "MD-9600";
                    case 6: return "MD-UV380/UV390";
                    case 7: return "MD-380";
                    case 8:
                    case 10: return "DM-1701";
                    case 9: return "MD-2017";
                    default: return "type " + RadioType.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        public bool IsHandheld { get { return !IsMd9600; } }

        // The radio by its maker's name and its model, as the band shows it
        // over the callsign: TYT MD-9600. The firmware tells only the model's
        // family: a Retevis RT90, which is the same radio, also answers 5, and
        // the UV380 and UV390 both answer 6.
        public string ModelName
        {
            get
            {
                switch (RadioType)
                {
                    case 0:
                    case 1: return "Radioddity " + TypeName;
                    case 2:
                    case 3:
                    case 4:
                    case 8:
                    case 10: return "Baofeng " + TypeName;
                    case 5:
                    case 6:
                    case 7:
                    case 9: return "TYT " + TypeName;
                    default: return "OpenGD77 radio";
                }
            }
        }

        // The build date as the radio's Firmware info page shows it, 2026-12-05 14:30.
        public string BuildDateText
        {
            get
            {
                string d = BuildDate ?? "";
                return (d.Length >= 12) ? (d.Substring(0, 4) + "-" + d.Substring(4, 2) + "-" + d.Substring(6, 2) + " " + d.Substring(8, 2) + ":" + d.Substring(10, 2)) : d;
            }
        }

        // Looks for the answer in what has arrived: R, 0, 46 and 46 bytes. Null
        // until it is all there.
        public static RadioIdentity Find(IList<byte> stream)
        {
            for (int i = 0; i + 49 <= stream.Count; i++)
            {
                if (stream[i] == (byte)'R' && stream[i + 1] == 0 && stream[i + 2] == 46)
                {
                    byte[] b = new byte[46];
                    for (int j = 0; j < 46; j++)
                    {
                        b[j] = stream[i + 3 + j];
                    }
                    return new RadioIdentity
                    {
                        StructVersion = (int)BitConverter.ToUInt32(b, 0),
                        RadioType = (int)BitConverter.ToUInt32(b, 4),
                        Commit = Text(b, 8, 16),
                        BuildDate = Text(b, 24, 16),
                        FlashId = BitConverter.ToUInt32(b, 40),
                        Features = BitConverter.ToUInt16(b, 44),
                    };
                }
            }
            return null;
        }

        private static string Text(byte[] b, int offset, int size)
        {
            int n = 0;
            while (n < size && b[offset + n] != 0)
            {
                n++;
            }
            return Encoding.ASCII.GetString(b, offset, n);
        }
    }

    // INFO v=5 fw=1.2 call=KD7YCX ssid=9 path=WIDE1-1,WIDE2-1 freq=144390000 mode=FM bw=25 heard=41 good=37 lost=0
    //      zone=0 ch=1 sq=10 lat=33.448400 lon=-112.074000 name=APRS 2M
    // Version 1 stops after lost. The name goes last because it may have spaces
    // in it; lat and lon are there only when the radio has a location; bw, an
    // FM channel's width in kHz, only from link version 4; sq, its squelch as
    // the radio counts it, only from version 5.
    public sealed class RadioStatus
    {
        public int Version { get; private set; }
        public string Firmware { get; private set; } = "";
        public string Call { get; private set; } = "";
        public int Ssid { get; private set; }
        public string Path { get; private set; } = "";
        public long FrequencyHz { get; private set; }
        public string Mode { get; private set; } = "";
        public string Width { get; private set; } = "";   // of an FM channel, in kHz: "25", "12.5", or "" when the radio does not say
        public long Heard { get; private set; }
        public long Good { get; private set; }
        public long Lost { get; private set; }
        public int Zone { get; private set; } = -2;    // -1 in VFO mode; -2 when the radio does not say (version 1)
        public int Channel { get; private set; }       // the channel's number in the codeplug, 1 to 1024
        public int ChannelShown { get; private set; }  // its number as the radio's screen gives it (Ch:): its place in the zone, or in All Channels the codeplug's; 0 when the radio does not say
        public int Slot { get; private set; }          // the DMR time slot, 1 or 2; 0 on FM and when the radio does not say
        public int ColourCode { get; private set; } = -1; // the DMR colour code, 0 to 15; -1 on FM and when the radio does not say
        public string ChannelName { get; private set; } = "";
        public long TxHz { get; private set; }         // the frequency it transmits on when not FrequencyHz (a repeater's offset); 0 when it is, or the radio does not say
        public string RxTone { get; private set; } = "0"; // on FM, the tones as the link says them ("0" none, "1000", "D023I"); "0" when the radio does not say
        public string TxTone { get; private set; } = "0";
        public bool ToneScanning { get; private set; } // the VFO is scanning for a tone: RxTone is the one it is trying (tscan=1)
        public string ToneSide { get; private set; } = ""; // that scan is of the input, for the tone sent ("in"), or of the output, for the tone waited for ("out"); "" for both tones, or none running (tside=)
        public int ToneFound { get; private set; }     // the tones the radio's scans have found since it was switched on, counted round to 255 (tfound=)
        public bool Reversed { get; private set; }     // reverse repeater is on (rev=1): the radio listens on TxHz, a repeater's input, and transmits on FrequencyHz
        public bool Talkaround { get; private set; }   // talkaround is on (ta=1): the radio transmits on FrequencyHz, where it listens, a repeater's output, and not on TxHz
        public int Squelch { get; private set; }       // 1 (open) to 21 (100%) on FM; 0 on DMR and when the radio does not say
        public int Sound { get; private set; } = -1;   // 1 while the radio sends what it plays to the PC, 0 while it does not; -1 when it does not say
        public int WatchChannel { get; private set; }  // Channel Watch's channel (its number in the codeplug), on or off; 0 for none, and when the radio does not say
        public bool WatchOn { get; private set; }      // Channel Watch is on: the radio goes to WatchChannel when a signal comes up on it
        public int WatchScan { get; private set; }     // its tone scans still wanted: 1 the output's (receive tone), 2 the input's (transmit tone) (watchscan=)
        public string WatchScanWhy { get; private set; } // why the last would not start (watchwhy=), null when it did
        public int MyDmrId { get; private set; }       // on DMR, the radio's own DMR ID (myid=); 0 on FM and when the radio does not say
        public int DmrId { get; private set; }         // the DMR ID the radio is set up with, on FM as well (dmrid=); 0 when it has none or does not say. MyDmrId is another on a channel with its own
        public int TalkGroup { get; private set; }     // on DMR, the talk group the radio calls when its PTT is pressed (tg=); 0 on FM, with a private call picked, and when the radio does not say
        public int PrivateTo { get; private set; }     // on DMR, the DMR ID of the private call picked on the radio (pc=); 0 for none
        public bool DcOn { get; private set; }         // the radio starts by itself when its DC supply comes back (dcon=1); false when it does not, or does not say
        public bool PttLatch { get; private set; }     // the PTT latch is on (latch=1): one press starts a transmission, the next ends it; false when it is off, or the radio does not say
        public int TimeOutSeconds { get; private set; } // the radio's own time-out timer (tot=): the longest any transmission lasts; 0 when the radio does not say
        public bool HasLocation { get; private set; }
        public double Latitude { get; private set; }
        public double Longitude { get; private set; }
        public string Text { get; private set; } = "";

        // Firmware that lists its zones and channels and changes channel for the PC.
        public bool KnowsChannels { get { return Version >= 2; } }

        // Firmware that says how its lights and its signal meter stand (STAT).
        public bool KnowsMeter { get { return Version >= 3; } }

        // Firmware that scans for the PC (SCAN), says whether it is scanning,
        // and says how wide an FM channel is.
        public bool KnowsScan { get { return Version >= 4; } }

        // Firmware that sets the mode, the power and the squelch of the
        // channel it is on for the PC, and tunes its VFO to a frequency.
        public bool KnowsSettings { get { return Version >= 5; } }

        // Firmware that sends what the radio is playing to the PC (AUDIO), and
        // says whether it is doing so.
        public bool KnowsSound { get { return Version >= 6; } }

        // Firmware that transmits this PC's sound (PTT, and frames of sound
        // to the radio).
        public bool KnowsPtt { get { return Version >= 7; } }

        // Firmware that says which channels its scan leaves out (skip in
        // CHANNEL), and sets that for the PC (SKIP): the Scan-skip box.
        public bool KnowsSkip { get { return Version >= 8; } }

        // Firmware whose TUNE also sets the frequency to transmit on and the
        // tones: a repeater named in a station's packets, set up whole.
        public bool KnowsRepeater { get { return Version >= 9; } }

        // Firmware that writes this station's SSID to its APRS settings for
        // the PC (Connection.Ssid).
        public bool KnowsSsid { get { return Version >= 9; } }

        // Firmware that writes this station's callsign and DMR ID for the PC
        // (CALLSIGN, DMRID), and says that ID on FM as well (dmrid=).
        public bool KnowsOwnIds { get { return Version >= 26; } }

        // Firmware that hands over the DTMF and Morse it decodes on FM (CODE):
        // each channel's DTMF log and Morse log.
        public bool KnowsCodes { get { return Version >= 27; } }

        // Firmware with the crossband repeater (XBAND, xb= in STAT): the
        // Crossband page.
        public bool KnowsCrossband { get { return Version >= 28; } }

        // Firmware that opens its receiver up to find out what is being sent
        // (DECODE), and says how that stands (dec= in STAT): Decode Channel.
        public bool KnowsDecode { get { return Version >= 29; } }

        // Firmware that adds a zone or a channel to its codeplug for the PC
        // (NEWZONE, NEWCH), and lists its TG lists (TGLISTS): the New key.
        public bool KnowsNew { get { return Version >= 10; } }

        // Firmware that lists the talk groups of each TG list and how many
        // channels use it (TGMEMBER, used=), and writes a list for the PC
        // (TGLISTSET): a channel's talk groups set in the New window.
        public bool KnowsTalkGroups { get { return Version >= 11; } }

        // Firmware whose INFO says the frequency it transmits on and the
        // tones (tx=, txtone=, rxtone=), on a channel and on the VFO: the
        // Channel page's Offset and Tone, which set the VFO's.
        public bool KnowsVfoSettings { get { return Version >= 11; } }

        // Firmware that reads a range of frequencies for signal strength as
        // fast as its receiver allows (SWEEP): the Waterfall page.
        public bool KnowsSweep { get { return Version >= 12; } }

        // Firmware whose tone scan (SCAN tone) tries the DCS codes, normal
        // and inverted, after the PL tones; before, the PL tones only.
        public bool KnowsDcsScan { get { return Version >= 12; } }

        // Firmware whose tone scan can listen on a repeater's input
        // (SCAN tone in=): the tone found is then the one sent only.
        public bool KnowsInputScan { get { return Version >= 12; } }

        // Firmware that scans one side of the channel it is on for that
        // side's tone alone (SCAN tone on=in, on=out), says which runs
        // (ToneSide) and counts the tones found (ToneFound). Its tone scans
        // also wait for a station with the squelch open.
        public bool KnowsToneSides { get { return Version >= 21; } }

        // Firmware whose channels say their transmit power (CHANNEL pw=) and
        // whose NEWCH and EDITCH set it.
        public bool KnowsChannelPower { get { return Version >= 12; } }

        // Firmware whose NEWCH and EDITCH set whether a channel is receive
        // only (rxonly=), as its CHANNEL lines have always said it.
        public bool KnowsChannelRxOnly { get { return Version >= 22; } }

        // Firmware whose INFO says Channel Watch's channel and whether it is
        // on (watch=, watchon=), and that sets them for the PC (WATCH).
        public bool KnowsWatch { get { return Version >= 13; } }

        // Firmware that deletes a channel (DELCH), says the zones a channel
        // is in and changes them (ZONES ch=, ZONEADD, ZONEDROP), and renames
        // or deletes a zone (ZONENAME, DELZONE).
        public bool KnowsZoneEdit { get { return Version >= 23; } }

        // Firmware whose SELECT and TUNE take the time slot, the colour code
        // and the talk group a DMR station was heard on, and whose INFO says
        // the talk group the radio is on (tg=, pc=).
        public bool KnowsDmrPlace { get { return Version >= 24; } }

        // Firmware that says who is talking on DMR (CALL), and its own DMR ID
        // in INFO (myid=).
        public bool KnowsCalls { get { return Version >= 14; } }

        // Firmware that hands over the DMR data bursts it hears (0A) and sends
        // those it is given (0B, DMRTX): DMR text messages.
        public bool KnowsDmrText { get { return Version >= 15; } }

        // Firmware that can start by itself when its DC supply comes back,
        // says so in INFO when it does (dcon=1), and is set for the PC (DCON).
        public bool KnowsDcOn { get { return Version >= 16; } }

        // Firmware with a time-out timer of the radio's own, never off, that
        // ends every transmission (TOT, tot= in INFO), and whose PTT latch is
        // set for the PC and works on every channel (LATCH, latch=1).
        public bool KnowsTimeOut { get { return Version >= 19; } }

        // Firmware whose STAT ends with the radio's temperature (t=).
        public bool KnowsTemperature { get { return Version >= 20; } }

        // Firmware that moves the VFO it is on to two frequencies and touches
        // nothing else (TRACK), and whose Channel Watch stands down while it
        // is kept on a satellite that way: a satellite's Doppler shift
        // followed in fine steps.
        public bool KnowsTrack { get { return Version >= 17; } }

        // Firmware that switches its reverse repeater for the PC (INPUT) and
        // says in INFO when it is on (rev=1); whose scan is told which way
        // to go (SCAN up, SCAN down) and says in STAT when it goes downwards
        // (dir=-1).
        public bool KnowsInput { get { return Version >= 18; } }

        // Firmware that switches its talkaround for the PC (TALKAROUND), on a
        // channel or the VFO, and says in INFO when it is on (ta=1).
        public bool KnowsTalkaround { get { return Version >= 25; } }
        public bool KnowsScanWay { get { return Version >= 18; } }

        // The frequency the radio listens on now: the one it would transmit
        // on while reverse repeater is on, a repeater's input.
        public long ListenHz { get { return (Reversed && TxHz != 0) ? TxHz : FrequencyHz; } }

        // The frequency it transmits on now: a repeater's input, or the one
        // it is heard on when simplex, talking around or reversed.
        public long TransmitHz { get { return (TxHz != 0 && !Reversed && !Talkaround) ? TxHz : FrequencyHz; } }

        // The same radio under another name: a satellite's, while the VFO is
        // kept on it, where the display and a recording would say VFO A.
        public RadioStatus Named(string name)
        {
            var copy = (RadioStatus)MemberwiseClone();
            copy.ChannelName = name ?? "";
            return copy;
        }

        public bool SendsSound { get { return Sound == 1; } }

        public bool HasSquelch { get { return Squelch > 0; } }
        public bool IsVfo { get { return Zone == -1; } }

        // "APRS, 144.390 MHz" or "144.390 MHz" when the radio does not say.
        public string WhereText
        {
            get { return (ChannelName.Length > 0) ? ChannelName + ", " + FrequencyText : FrequencyText; }
        }

        public bool IsFm { get { return Mode == "FM"; } }

        // "+0.600", "-5.000", or "" for simplex, as the channel list says it.
        public string OffsetText { get { return RadioChannel.Offset(FrequencyHz, TxHz); } }

        // How far the frequency it transmits on is from the one it listens
        // on, in Hz: -600000 for a repeater on 2 m below; 0 for simplex.
        public long ShiftHz { get { return (TxHz == 0) ? 0 : TxHz - FrequencyHz; } }

        // "PL 100.0", "DCS 023  RX DCS 023", or "" when it has no tone.
        public string ToneText { get { return RadioChannel.ToneWords(TxTone, RxTone); } }

        // The mode as the program names it: FMW for a channel 25 kHz wide,
        // FMN for one of 12.5, DMR. Firmware that does not say the width
        // (before link version 4) gives FMW for both.
        public string ModeText { get { return RadioChannel.ModeName(Mode, Width); } }

        public bool HasCall { get { return Call.Length > 0; } }

        // Said after "the radio has no callsign": where one is set.
        public string WhereToSetCall
        {
            get { return KnowsOwnIds ? "Type it on the Settings page, under Station." : "Set it on the radio (Radio Setup > Callsign) or in the CPS."; }
        }

        // A callsign as typed, made ready for the radio: upper case, 3 to 6
        // letters and digits with at least one of each, which is what an APRS
        // packet has room for. Null when it is not one, and problem says why.
        public static string CleanCallsign(string typed, out string problem)
        {
            string call = (typed ?? "").Trim().ToUpperInvariant();
            problem = null;
            if (call.Length == 0)
            {
                problem = "Type a callsign";
            }
            else if (call.IndexOf('-') >= 0)
            {
                problem = "Leave out the dash: the SSID is set below";
            }
            else if (!call.All(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
            {
                problem = "Letters and digits only";
            }
            else if (call.Length < 3 || call.Length > 6)
            {
                problem = "A callsign is 3 to 6 letters and digits";
            }
            else if (!call.Any(char.IsLetter) || !call.Any(char.IsDigit))
            {
                problem = "A callsign has letters and a digit";
            }
            return (problem == null) ? call : null;
        }

        // A DMR ID as typed; 0 when it is not one, and problem says why.
        public static int CleanDmrId(string typed, out string problem)
        {
            string text = (typed ?? "").Trim();
            int id;
            problem = null;
            if (text.Length == 0)
            {
                problem = "Type a DMR ID";
            }
            else if (!text.All(c => c >= '0' && c <= '9'))
            {
                problem = "Digits only";
            }
            else if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0 && id <= DmrTalker.MaxId)
            {
                return id;
            }
            else
            {
                problem = "A radio's DMR ID has 7 digits";
            }
            return 0;
        }

        public string CallWithSsid { get { return (Ssid == 0) ? Call : Call + "-" + Ssid.ToString(CultureInfo.InvariantCulture); } }

        public Ax25Address Address { get { return HasCall ? new Ax25Address(Call.ToUpperInvariant(), Ssid) : null; } }

        public string FrequencyText
        {
            get
            {
                return (FrequencyHz / 1000000.0).ToString("0.000", CultureInfo.InvariantCulture) + " MHz";
            }
        }

        public static RadioStatus Parse(string text)
        {
            if (text == null || !text.StartsWith("INFO", StringComparison.Ordinal))
            {
                return null;
            }

            var s = new RadioStatus { Text = text };
            string name;
            Dictionary<string, string> fields = Fields(text, out name);

            s.Version = (int)Number(fields, "v");
            s.Firmware = Field(fields, "fw");
            s.Call = Field(fields, "call");
            s.Ssid = (int)Number(fields, "ssid");
            s.Path = Field(fields, "path");
            s.FrequencyHz = Number(fields, "freq");
            s.Mode = Field(fields, "mode");
            s.Width = Field(fields, "bw");
            s.Heard = Number(fields, "heard");
            s.Good = Number(fields, "good");
            s.Lost = Number(fields, "lost");
            s.ChannelName = name ?? "";
            s.TxHz = Number(fields, "tx");
            s.RxTone = fields.ContainsKey("rxtone") ? Field(fields, "rxtone") : "0";
            s.TxTone = fields.ContainsKey("txtone") ? Field(fields, "txtone") : "0";
            s.ToneScanning = Field(fields, "tscan") == "1";
            string side = s.ToneScanning ? Field(fields, "tside") : "";
            s.ToneSide = (side == "in" || side == "out") ? side : "";
            s.ToneFound = (int)Number(fields, "tfound");
            s.Reversed = Field(fields, "rev") == "1";
            s.Talkaround = Field(fields, "ta") == "1";
            long squelch = Number(fields, "sq");
            s.Squelch = (squelch >= RadioSettings.SquelchMin && squelch <= RadioSettings.SquelchMax) ? (int)squelch : 0;
            long slot = Number(fields, "ts");
            s.Slot = (slot == 1 || slot == 2) ? (int)slot : 0;
            long cc;
            s.ColourCode = (fields.ContainsKey("cc") && long.TryParse(Field(fields, "cc"), NumberStyles.None, CultureInfo.InvariantCulture, out cc) && cc <= 15) ? (int)cc : -1;
            s.Sound = fields.ContainsKey("au") ? ((Field(fields, "au") == "1") ? 1 : 0) : -1;
            long watch = Number(fields, "watch");
            s.WatchChannel = (watch > 0 && watch <= 1024) ? (int)watch : 0;
            s.WatchOn = s.WatchChannel != 0 && Field(fields, "watchon") == "1";
            s.WatchScan = (s.WatchChannel != 0) ? (int)(Number(fields, "watchscan") & 3) : 0;
            string why = Field(fields, "watchwhy");
            s.WatchScanWhy = (s.WatchScan != 0 && why.Length > 0) ? why.Replace('_', ' ') : null;
            long myId = Number(fields, "myid");
            s.MyDmrId = (myId > 0 && myId <= DmrTalker.MaxId) ? (int)myId : 0;
            long dmrId = Number(fields, "dmrid");
            s.DmrId = (dmrId > 0 && dmrId <= DmrTalker.MaxId) ? (int)dmrId : 0;
            long talkGroup = Number(fields, "tg");
            s.TalkGroup = (talkGroup > 0 && talkGroup <= DmrTalker.MaxId) ? (int)talkGroup : 0;
            long privateTo = Number(fields, "pc");
            s.PrivateTo = (privateTo > 0 && privateTo <= DmrTalker.MaxId) ? (int)privateTo : 0;
            s.DcOn = Field(fields, "dcon") == "1";
            s.PttLatch = Field(fields, "latch") == "1";
            long tot = Number(fields, "tot");
            s.TimeOutSeconds = (tot > 0 && tot <= 3600) ? (int)tot : 0;
            int zone;
            if (fields.ContainsKey("zone") && int.TryParse(Field(fields, "zone"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out zone))
            {
                s.Zone = zone;
                s.Channel = (int)Number(fields, "ch");
                long shown = Number(fields, "num");
                s.ChannelShown = (shown > 0 && shown <= 1024) ? (int)shown : 0;
            }
            double lat, lon;
            if (double.TryParse(Field(fields, "lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
                double.TryParse(Field(fields, "lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out lon) &&
                Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)
            {
                s.HasLocation = true;
                s.Latitude = lat;
                s.Longitude = lon;
            }
            return s;
        }

        // The key=value fields of one of the radio's messages. name= is the last
        // field and runs to the end, spaces and all.
        internal static Dictionary<string, string> Fields(string text, out string name)
        {
            name = null;
            int at = text.IndexOf(" name=", StringComparison.Ordinal);
            if (at >= 0)
            {
                name = text.Substring(at + 6);
                text = text.Substring(0, at);
            }

            var fields = new Dictionary<string, string>();
            foreach (string part in text.Split(' '))
            {
                int eq = part.IndexOf('=');
                if (eq > 0)
                {
                    fields[part.Substring(0, eq)] = part.Substring(eq + 1);
                }
            }
            return fields;
        }

        internal static string Field(Dictionary<string, string> fields, string key)
        {
            string v;
            return fields.TryGetValue(key, out v) ? v : "";
        }

        internal static long Number(Dictionary<string, string> fields, string key)
        {
            long n;
            return long.TryParse(Field(fields, key), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) ? n : 0;
        }
    }

    public enum DecodeRadio
    {
        Off = 0,
        Fm = 1,
        Dmr = 2,        // on DMR, and none heard in the last second
        DmrHeard = 3,
    }

    // STAT rx=1 tx=0 s=-97 pw=25000 scan=0
    // The radio's two lights, its signal meter and the power it is set to, sent
    // unasked several times a second by firmware with link version 3; from
    // version 4, also whether it is scanning.
    public sealed class RadioMeter
    {
        // The radio's own S-meter: S0 at -129 dBm, 4 dB to a unit, S9 at -93,
        // then in tens of dB to S9+60 (uiGlobals.h in the firmware).
        public const int S0Dbm = -129;
        public const int S9Dbm = -93;
        public const int DbPerUnit = 4;
        public const int TopDbm = -33;

        public bool Receiving { get; private set; }      // the green light: the squelch is open
        public bool Transmitting { get; private set; }   // the red light
        public int Dbm { get; private set; }             // the strongest reading since the last STAT
        public int PowerMilliwatts { get; private set; } // what the radio is set to; 0 for its +W- level, which has no number
        public int Scan { get; private set; }            // 0 not scanning, 1 moving through its channels, 2 stopped on one that has a signal
        public bool ScanDown { get; private set; }       // the scan goes downwards (dir=-1, from link version 18); false while it goes up, and when the radio does not say
        public bool HasTemperature { get; private set; } // the radio said its temperature (t=, from link version 20)
        public int Tenths { get; private set; }          // in tenths of a degree Celsius, as its own Temperature page shows it
        public DecodeRadio Decode { get; private set; }  // how its receiver stands while Decode Channel is on (dec=, from link version 29); Off when it is not
        public CrossbandState Crossband { get; private set; } // what its crossband repeater is doing (xb=, from link version 28); Off when it is not on, or the radio does not say
        public string Text { get; private set; } = "";

        public bool Scanning { get { return Scan != 0; } }

        // The scan has found a signal and is staying on that channel: the
        // moment for Nuisance or Continue.
        public bool ScanStopped { get { return Scan == 2; } }

        public static RadioMeter Parse(string text)
        {
            if (text == null || !text.StartsWith("STAT ", StringComparison.Ordinal))
            {
                return null;
            }
            string name;
            var f = RadioStatus.Fields(text, out name);
            if (!f.ContainsKey("rx") || !f.ContainsKey("tx") || !f.ContainsKey("s"))
            {
                return null;
            }
            int tenths;
            return new RadioMeter
            {
                Receiving = RadioStatus.Field(f, "rx") == "1",
                Transmitting = RadioStatus.Field(f, "tx") == "1",
                Dbm = (int)Math.Max(-200, Math.Min(50, RadioStatus.Number(f, "s"))),
                PowerMilliwatts = (int)Math.Max(0, Math.Min(1000000, RadioStatus.Number(f, "pw"))),
                Scan = ScanState(RadioStatus.Number(f, "scan")),
                ScanDown = RadioStatus.Field(f, "dir") == "-1",
                HasTemperature = int.TryParse(RadioStatus.Field(f, "t"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out tenths) && tenths >= -500 && tenths <= 1500,
                Tenths = tenths,
                Decode = (DecodeRadio)Math.Max(0, Math.Min((int)DecodeRadio.DmrHeard, RadioStatus.Number(f, "dec"))),
                Crossband = (CrossbandState)Math.Max(0, Math.Min((int)CrossbandState.TimedOut, RadioStatus.Number(f, "xb"))),
                Text = text,
            };
        }

        // A state past the ones this program knows is still a scan, of a kind
        // later firmware has: shown as one that moves, which offers nothing
        // but stopping it.
        private static int ScanState(long said)
        {
            return (said <= 0) ? 0 : (said == 2) ? 2 : 1;
        }

        // 0 to 9.
        public static int SUnits(int dbm)
        {
            return Math.Max(0, Math.Min(9, (dbm - S0Dbm) / DbPerUnit));
        }

        // The tens of dB over S9: 0, 10, 20 ... 60.
        public static int OverS9(int dbm)
        {
            return (dbm < S9Dbm) ? 0 : Math.Min(60, (dbm - S9Dbm) / 10 * 10);
        }

        // "S7", "S9+20": as the radio's own meter counts.
        public static string SText(int dbm)
        {
            int over = OverS9(dbm);
            return "S" + SUnits(dbm).ToString(CultureInfo.InvariantCulture) + ((over > 0) ? "+" + over.ToString(CultureInfo.InvariantCulture) : "");
        }

        // A packet heard weaker than this is weak, for the Maps page's Signal filter.
        public const int WeakDbm = -100;

        // "S6 -104 dBm": a packet's strength, as the map and the Packets page say it.
        public static string SignalText(int dbm)
        {
            return SText(dbm) + " " + dbm.ToString(CultureInfo.InvariantCulture) + " dBm";
        }

        // The bars beside a station heard direct, 1 to 5: S9 and up 5, S7 and
        // S8 4, S5 and S6 3, S3 and S4 2, below S3 1.
        public static int Bars(int dbm)
        {
            int s = SUnits(dbm);
            return (dbm >= S9Dbm) ? 5 : (s >= 7) ? 4 : (s >= 5) ? 3 : (s >= 3) ? 2 : 1;
        }

        public bool HasPower { get { return PowerMilliwatts > 0; } }

        // The number and the unit apart, for a display: "25" and "W", "750" and
        // "mW", "2.5" and "W". Both empty when the radio gives no number.
        public string PowerNumber
        {
            get
            {
                if (!HasPower)
                {
                    return "";
                }
                if (PowerMilliwatts < 1000)
                {
                    return PowerMilliwatts.ToString(CultureInfo.InvariantCulture);
                }
                return (PowerMilliwatts / 1000.0).ToString("0.#", CultureInfo.InvariantCulture);
            }
        }

        public string PowerUnit { get { return !HasPower ? "" : (PowerMilliwatts < 1000) ? "mW" : "W"; } }

        // "25 W", "750 mW"; "" when the radio gives no number.
        public string PowerText { get { return HasPower ? PowerNumber + " " + PowerUnit : ""; } }
    }

    // What the PC can set on the channel the radio is on, from link version 5:
    // the values the radio has for each, and the next one for a control that
    // goes round them.
    public static class RadioSettings
    {
        // As the program names them, in the order a click goes round: FMW
        // for an FM channel 25 kHz wide, FMN for one of 12.5, DMR. The
        // radio's own screen says FM for the wide one, which says nothing of
        // the width (the user, 16 December 2026: "FM by itself is ambiguous,
        // we should either show FMN or FMW"); the link says FM for it too
        // (LinkMode).
        public static readonly string[] Modes = { "FMW", "FMN", "DMR" };

        // The MD-9600's power settings, in milliwatts. It has one more, +W-,
        // set by hand on the radio and without a number.
        public static readonly int[] PowerLevels = { 100, 250, 500, 750, 1000, 5000, 10000, 25000, 40000 };

        // The squelch as the radio counts it: 1 is 0% (open), 21 is 100%, 5% a step.
        public const int SquelchMin = 1;
        public const int SquelchMax = 21;

        // FM, the link's word and the API's before 1.17, is taken for FMW.
        public static bool IsMode(string mode)
        {
            return Array.IndexOf(Modes, ModeWord(mode)) >= 0;
        }

        // The program's word for a mode: FMW for FM.
        public static string ModeWord(string mode)
        {
            return (mode == "FM") ? "FMW" : mode;
        }

        // The mode as the link says it: FM for FMW.
        public static string LinkMode(string mode)
        {
            return (ModeWord(mode) == "FMW") ? "FM" : mode;
        }

        // FMW, FMN, DMR and round again. From a mode this program does not
        // know, FMW.
        public static string NextMode(string now)
        {
            int at = Array.IndexOf(Modes, ModeWord(now));
            return Modes[(at + 1) % Modes.Length];
        }

        public static bool IsPowerLevel(int milliwatts)
        {
            return Array.IndexOf(PowerLevels, milliwatts) >= 0;
        }

        // The radio's next setting up, and from the highest round to the
        // lowest. From +W- (0), or a power between two settings, the next
        // setting above it.
        public static int NextPower(int milliwattsNow)
        {
            foreach (int level in PowerLevels)
            {
                if (level > milliwattsNow)
                {
                    return level;
                }
            }
            return PowerLevels[0];
        }

        // "25 W", "750 mW".
        public static string PowerText(int milliwatts)
        {
            return (milliwatts < 1000)
                ? milliwatts.ToString(CultureInfo.InvariantCulture) + " mW"
                : (milliwatts / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " W";
        }

        public static int SquelchPercent(int squelch)
        {
            return (Math.Max(SquelchMin, Math.Min(SquelchMax, squelch)) - 1) * 5;
        }

        // "45%", as the radio's own screen says it.
        public static string SquelchText(int squelch)
        {
            return SquelchPercent(squelch).ToString(CultureInfo.InvariantCulture) + "%";
        }

        // A frequency as somebody types it: 449.545, 449,545, 449.545 MHz,
        // 449545 (kHz) or 449545000 (Hz). In Hz, to the 10 Hz the radio
        // counts in. False for anything that is not a frequency.
        public static bool TryParseFrequency(string typed, out long hz)
        {
            hz = 0;
            string t = (typed ?? "").Trim().ToLowerInvariant();
            decimal unit = 0;
            if (t.EndsWith("mhz", StringComparison.Ordinal))
            {
                unit = 1000000m;
                t = t.Substring(0, t.Length - 3);
            }
            else if (t.EndsWith("khz", StringComparison.Ordinal))
            {
                unit = 1000m;
                t = t.Substring(0, t.Length - 3);
            }
            else if (t.EndsWith("hz", StringComparison.Ordinal))
            {
                unit = 1m;
                t = t.Substring(0, t.Length - 2);
            }
            t = t.Trim().Replace(',', '.');

            decimal n;
            if (t.Length == 0 || t.Length > 15 || !decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n) || n <= 0)
            {
                return false;
            }
            if (unit == 0)
            {
                // No unit: the size of the number says which it is. The radio
                // tunes between 100 and 600 MHz.
                unit = (n < 10000m) ? 1000000m : (n < 10000000m) ? 1000m : 1m;
            }

            decimal value = n * unit;
            if (value < 10m || value > 2000000000m)
            {
                return false;
            }
            hz = (long)Math.Round(value / 10m, MidpointRounding.AwayFromZero) * 10;
            return true;
        }

        // Whether the MD-9600 tunes to a frequency: 127 to 178 MHz and 380
        // to 564 MHz, as its firmware says "out of band" outside them.
        public static bool CanTune(long hz)
        {
            return (hz >= 127000000 && hz <= 178000000) || (hz >= 380000000 && hz <= 564000000);
        }

        // A repeater's offset as people type it, in MHz unless they say kHz:
        // "+5", "-0.6", "-0.600", "+600k", "600 kHz"; empty, "0" or "simplex"
        // for none. A figure of 100 or more without its unit is kHz (no
        // repeater is 100 MHz off). With no sign, the way the US band plan
        // shifts a repeater on rxHz, up where it says none. False for
        // anything else.
        public static bool TryParseShift(string typed, long rxHz, out long shiftHz)
        {
            shiftHz = 0;
            string t = (typed ?? "").Trim().Replace(',', '.').Replace('\u2212', '-');
            if (t.Length == 0 || t == "0" || t.Equals("simplex", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("none", StringComparison.OrdinalIgnoreCase) || t.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            int sign = 0;
            if (t[0] == '+' || t[0] == '-')
            {
                sign = (t[0] == '+') ? 1 : -1;
                t = t.Substring(1).TrimStart();
            }
            bool khz = false, mhz = false;
            string lower = t.ToLowerInvariant();
            foreach (string unit in new[] { "khz", "k" })
            {
                if (!khz && !mhz && lower.EndsWith(unit, StringComparison.Ordinal))
                {
                    khz = true;
                    t = t.Substring(0, t.Length - unit.Length).TrimEnd();
                }
            }
            foreach (string unit in new[] { "mhz", "m" })
            {
                if (!khz && !mhz && lower.EndsWith(unit, StringComparison.Ordinal))
                {
                    mhz = true;
                    t = t.Substring(0, t.Length - unit.Length).TrimEnd();
                }
            }
            decimal value;
            if (t.Length == 0 || !decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }
            if (!mhz && (khz || value >= 100))
            {
                value /= 1000;
            }
            long hz = (long)Math.Round(value * 1000000m);
            if (hz == 0)
            {
                return true;
            }
            if (hz > 100000000)
            {
                return false;
            }
            if (sign == 0)
            {
                sign = (VoiceChannel.StandardShift(rxHz) < 0) ? -1 : 1;
            }
            shiftHz = sign * hz;
            return true;
        }

        // A repeater's usual shift on a band: 600 kHz on 2 m, 5 MHz on 70 cm
        // and on GMRS.
        public static long ShiftSize(long hz)
        {
            return (hz < 300000000) ? 600000 : 5000000;
        }

        // The VFO's shift once it is tuned from fromHz to toHz: kept while
        // the radio stays on the band, so that a repeater's offset goes with
        // the frequency as it is stepped; simplex on another band, and where
        // the shift would put the transmitter outside the amateur band the
        // frequency is in (446.000 with +5.000 would transmit on 451.000).
        public static long KeptShift(long fromHz, long shiftHz, long toHz)
        {
            if (shiftHz == 0 || (fromHz < 300000000) != (toHz < 300000000))
            {
                return 0;
            }
            long tx = toHz + shiftHz;
            if (!CanTune(tx))
            {
                return 0;
            }
            foreach (long[] band in HamBands)
            {
                bool rxIn = toHz >= band[0] && toHz <= band[1];
                bool txIn = tx >= band[0] && tx <= band[1];
                if (rxIn != txIn)
                {
                    return 0;
                }
            }
            return shiftHz;
        }

        // 2 m and 70 cm as the US has them.
        private static readonly long[][] HamBands = { new long[] { 144000000, 148000000 }, new long[] { 420000000, 450000000 } };

        // "449.545", "446.00625": MHz, as it would be typed.
        public static string FrequencyText(long hz)
        {
            return (hz / 1000000m).ToString("0.000##", CultureInfo.InvariantCulture);
        }
    }

    // What has been asked of the radio and does not show in what the radio
    // says yet. A control that goes round the radio's settings steps from
    // this, so that two quick clicks are two steps and not the same step
    // asked for twice. It is forgotten when the radio shows it, when the
    // radio refuses, or after a few seconds without either.
    public sealed class Asked<T>
    {
        // How long the radio's own account may take to follow its answer.
        public const int LifeMs = 4000;
        // How long a request may be on its way: it can wait behind a packet
        // of ours for a clear channel, and be asked three times. Only a
        // request whose end was never reported lasts this long.
        public const int OutMs = 60000;

        private readonly IClock clock;
        private readonly IEqualityComparer<T> same = EqualityComparer<T>.Default;
        private bool waiting;
        private bool answered;
        private T value;
        private long since;

        public Asked(IClock clock)
        {
            this.clock = clock;
        }

        public void Set(T asked)
        {
            waiting = true;
            answered = false;
            value = asked;
            since = clock.NowMs;
        }

        public void Clear()
        {
            waiting = false;
            answered = false;
            value = default(T);
        }

        // The radio has done value, if it is still the one waited for: its
        // own account of the change follows within moments.
        public void Answered(T asked)
        {
            if (waiting && same.Equals(value, asked))
            {
                answered = true;
                since = clock.NowMs;
            }
        }

        // The radio refused value, or the request was lost: forgotten, if it
        // is still the one waited for.
        public void Refused(T asked)
        {
            if (waiting && same.Equals(value, asked))
            {
                Clear();
            }
        }

        // What to go on from: what was asked, until the radio says the same
        // (shown is what it says now) or the wait has been too long: for the
        // radio's account once it has answered, for the answer before that.
        public T From(T shown)
        {
            if (waiting && (same.Equals(value, shown) || clock.NowMs - since >= (answered ? LifeMs : OutMs)))
            {
                Clear();
            }
            return waiting ? value : shown;
        }

        public bool Waiting { get { return waiting; } }
    }

    // One of the radio's zones: ZONE n=0 name=Local
    public sealed class RadioZone
    {
        public int Number { get; private set; }
        public string Name { get; private set; } = "";

        public override string ToString()
        {
            return Name;
        }

        public static RadioZone Parse(string text)
        {
            if (text == null || !text.StartsWith("ZONE ", StringComparison.Ordinal))
            {
                return null;
            }
            string name;
            var f = RadioStatus.Fields(text, out name);
            if (!f.ContainsKey("n"))
            {
                return null;
            }
            return new RadioZone { Number = (int)RadioStatus.Number(f, "n"), Name = name ?? "" };
        }
    }

    // One talk group: its number, and the name the radio's contact for it
    // has (or the built-in table's, or "").
    public sealed class TalkGroup
    {
        public int Number { get; set; }
        public string Name { get; set; } = "";
    }

    // One of the radio's TG lists, for a DMR channel: TGLIST n=2 used=3 name=BM Arizona,
    // then on link version 11 its talk groups in order: TGMEMBER n=2 tg=3104 name=Arizona
    public sealed class RadioTgList
    {
        public int Number { get; private set; }
        public string Name { get; private set; } = "";
        public int Used { get; private set; } = -1;   // the DMR channels that use it; -1 when the radio does not say
        public List<TalkGroup> TalkGroups { get; } = new List<TalkGroup>();

        // Whether it holds just these talk groups, in this order.
        public bool Holds(IList<int> numbers)
        {
            if (numbers.Count != TalkGroups.Count)
            {
                return false;
            }
            for (int i = 0; i < numbers.Count; i++)
            {
                if (numbers[i] != TalkGroups[i].Number)
                {
                    return false;
                }
            }
            return true;
        }

        // A TGMEMBER line: the list's number and the talk group, or null.
        public static TalkGroup ParseMember(string text, out int list)
        {
            list = 0;
            if (text == null || !text.StartsWith("TGMEMBER ", StringComparison.Ordinal))
            {
                return null;
            }
            string name;
            var f = RadioStatus.Fields(text, out name);
            if (!f.ContainsKey("n") || !f.ContainsKey("tg"))
            {
                return null;
            }
            list = (int)RadioStatus.Number(f, "n");
            return new TalkGroup { Number = (int)RadioStatus.Number(f, "tg"), Name = name ?? "" };
        }

        public static RadioTgList Parse(string text)
        {
            if (text == null || !text.StartsWith("TGLIST ", StringComparison.Ordinal))
            {
                return null;
            }
            string name;
            var f = RadioStatus.Fields(text, out name);
            if (!f.ContainsKey("n"))
            {
                return null;
            }
            return new RadioTgList { Number = (int)RadioStatus.Number(f, "n"), Name = name ?? "", Used = f.ContainsKey("used") ? (int)RadioStatus.Number(f, "used") : -1 };
        }
    }

    // One channel of a zone, in the order the knob steps through them:
    // CHANNEL zone=0 n=1 ch=17 rx=144390000 tx=144390000 mode=FM bw=25 aprs=1 rxonly=0 skip=0 pw=radio name=APRS
    public sealed class RadioChannel
    {
        public int Zone { get; private set; }
        public int Position { get; private set; }  // 1 for the first in the zone
        public int Number { get; private set; }    // in the codeplug, 1 to 1024: what SELECT takes
        public long RxHz { get; private set; }
        public long TxHz { get; private set; }
        public bool IsFm { get; private set; }
        public string Width { get; private set; } = "";   // of an FM channel, in kHz: "25", "12.5", or "" from firmware that does not say
        public bool HasAprs { get; private set; }
        public bool RxOnly { get; private set; }
        public bool Skip { get; set; }             // the radio's scan leaves it out (link version 8); set by the window when it changes it
        public string Power { get; private set; } = ""; // its transmit power (link version 12) as pw= says it: "radio", milliwatts, "+W-"; "" from firmware that does not say
        public string Name { get; private set; } = "";

        // What the window that edits it starts from (link version 10, the
        // firmware that has EDITCH): on FM the tones as TUNE says them ("0"
        // none, "1000" for 100.0 Hz, "D023", "D023I"); on DMR the colour
        // code, the time slot, the talk group of its contact (0: none) and
        // its TG list (0: none).
        public bool HasDetails { get; private set; }
        public string RxTone { get; private set; } = "0";
        public string TxTone { get; private set; } = "0";
        public int ColourCode { get; private set; } = 1;
        public int Slot { get; private set; } = 1;
        public int TalkGroup { get; private set; }
        public int TgList { get; private set; }

        public string RxText { get { return (RxHz / 1000000.0).ToString("0.0000", CultureInfo.InvariantCulture); } }

        public bool HasPower { get { return Power.Length > 0; } }

        // "25 W", "500 mW", "+W-", or "Master" when the channel transmits at
        // the power set on the radio itself (its power keys), as the radio's
        // channel details say it. "" from firmware that does not say.
        public string PowerText { get { return PowerWords(Power); } }

        public static string PowerWords(string power)
        {
            int milliwatts;
            if (power == "radio")
            {
                return "Master";
            }
            if (int.TryParse(power, NumberStyles.None, CultureInfo.InvariantCulture, out milliwatts) && milliwatts > 0)
            {
                return RadioSettings.PowerText(milliwatts);
            }
            return power ?? "";
        }

        // FMW, FMN or DMR.
        public string ModeText { get { return ModeName(IsFm ? "FM" : "DMR", Width); } }

        // The program's name for the link's mode and width (RadioSettings.Modes):
        // an FM channel 12.5 kHz wide is FMN, any other FMW.
        public static string ModeName(string mode, string width)
        {
            return (mode == "FM") ? ((width == "12.5") ? "FMN" : "FMW") : (mode ?? "");
        }

        // "+0.600", "-5.000", or "" for simplex: what a repeater's offset is called on the radio.
        public string OffsetText { get { return Offset(RxHz, TxHz); } }

        public static string Offset(long rxHz, long txHz)
        {
            if (txHz == rxHz || txHz == 0)
            {
                return "";
            }
            double mhz = (txHz - rxHz) / 1000000.0;
            return ((mhz > 0) ? "+" : "") + mhz.ToString("0.000", CultureInfo.InvariantCulture);
        }

        // An FM channel's tones as the display and the list give them: the
        // one sent with the voice to open a repeater, "PL 100.0" or "DCS 023",
        // then the one this radio waits for before it opens, after RX: "PL
        // 100.0  RX 88.5"; "PL 100.0 both" when the two are the same. "" for
        // none.
        public string ToneText { get { return IsFm ? ToneWords(TxTone, RxTone) : ""; } }

        public static string ToneWords(string txTone, string rxTone)
        {
            string tx = OneTone(txTone), rx = OneTone(rxTone);
            if (tx.Length > 0 && tx == rx)
            {
                return tx + " both";
            }
            if (rx.Length > 0)
            {
                rx = "RX " + (rx.StartsWith("PL ", StringComparison.Ordinal) ? rx.Substring(3) : rx);
            }
            return (tx.Length > 0 && rx.Length > 0) ? tx + "  " + rx : tx + rx;
        }

        private static string OneTone(string tone)
        {
            string t = NewChannel.ToneText(tone);
            if (t.Length == 0)
            {
                return "";
            }
            return t.StartsWith("D", StringComparison.Ordinal) ? "DCS " + t.Substring(1) : "PL " + t;
        }

        // The channel after (up) or before the one numbered number in a
        // zone's list, as the radio's own Up and Down keys go: round from
        // the last to the first and back. From a channel that is not in the
        // list, the first for up and the last for down. Null for no list.
        public static RadioChannel Neighbour(IList<RadioChannel> channels, int number, bool up)
        {
            if (channels == null || channels.Count == 0)
            {
                return null;
            }
            for (int i = 0; i < channels.Count; i++)
            {
                if (channels[i].Number == number)
                {
                    return channels[(i + (up ? 1 : channels.Count - 1)) % channels.Count];
                }
            }
            return up ? channels[0] : channels[channels.Count - 1];
        }

        public static RadioChannel Parse(string text)
        {
            if (text == null || !text.StartsWith("CHANNEL ", StringComparison.Ordinal))
            {
                return null;
            }
            string name;
            var f = RadioStatus.Fields(text, out name);
            if (!f.ContainsKey("zone") || !f.ContainsKey("ch"))
            {
                return null;
            }
            return new RadioChannel
            {
                Zone = (int)RadioStatus.Number(f, "zone"),
                Position = (int)RadioStatus.Number(f, "n"),
                Number = (int)RadioStatus.Number(f, "ch"),
                RxHz = RadioStatus.Number(f, "rx"),
                TxHz = RadioStatus.Number(f, "tx"),
                IsFm = RadioStatus.Field(f, "mode") == "FM",
                Width = RadioStatus.Field(f, "bw"),
                HasAprs = RadioStatus.Field(f, "aprs") == "1",
                RxOnly = RadioStatus.Field(f, "rxonly") == "1",
                Skip = RadioStatus.Field(f, "skip") == "1",
                Power = RadioStatus.Field(f, "pw") ?? "",
                Name = name ?? "",
                HasDetails = f.ContainsKey("rxtone") || f.ContainsKey("cc"),
                RxTone = f.ContainsKey("rxtone") ? RadioStatus.Field(f, "rxtone") : "0",
                TxTone = f.ContainsKey("txtone") ? RadioStatus.Field(f, "txtone") : "0",
                ColourCode = f.ContainsKey("cc") ? (int)RadioStatus.Number(f, "cc") : 1,
                Slot = (RadioStatus.Field(f, "ts") == "2") ? 2 : 1,
                TalkGroup = (int)RadioStatus.Number(f, "tg"),
                TgList = (int)RadioStatus.Number(f, "list"),
            };
        }
    }
}
