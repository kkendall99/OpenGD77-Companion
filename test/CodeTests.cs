// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// DTMF and Morse the radio decoded (core/HeardCodes.cs): the CODE line, the
// file, which channel a code belongs to, and the firmware's own decoders
// through radiosim.

using System;
using System.Collections.Generic;
using System.IO;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static void CodeChecks()
        {
            var now = new DateTime(2026, 12, 21, 18, 0, 10, DateTimeKind.Utc);
            HeardCode c, m;
            Check(HeardCode.TryParse("CODE kind=dtmf age=2350 s=-97 freq=462675000 zone=0 ch=28 text=0147*0# name=GMRS 675", now, out c) && c.Kind == HeardCodeKind.Dtmf &&
                  c.Text == "0147*0#" && c.Dbm == -97 && c.FrequencyHz == 462675000 && c.Zone == 0 && c.ChannelNumber == 28 && c.Channel == "GMRS 675" &&
                  c.StartUtc == now.AddMilliseconds(-2350), "a CODE with DTMF, dated by how long ago it began");
            Check(HeardCode.TryParse("CODE kind=morse age=9000 s=-101 freq=146940000 zone=1 ch=3 text=DE_W7ABC=/R name=N Mountain", now, out m) && m.Kind == HeardCodeKind.Morse &&
                  m.Text == "DE W7ABC=/R", "a CODE with Morse, its spaces back and its signs kept");
            HeardCode none;
            Check(!HeardCode.TryParse("CODE kind=5tone age=1 text=12345 name=X", now, out none) && !HeardCode.TryParse("CODE kind=dtmf age=1 name=X", now, out none) &&
                  !HeardCode.TryParse("CALL end", now, out none), "a kind it does not know, one with no text, and another message are passed over");

            Check(c.IsOf(28, "GMRS 675", 462675000) && c.IsOf(28, "Mesa GMRS", 462675000) && c.IsOf(31, "GMRS 675", 462675000) && c.IsOf(28, "GMRS 675", 462700000),
                  "a channel keeps its logs when it is renamed, renumbered or retuned");
            Check(!c.IsOf(28, "Home", 443000000) && !c.IsOf(5, "GMRS Mesa", 462675000), "another channel in its place, or on its frequency, has none of them");
            Check(HeardCode.TryParse("CODE kind=dtmf age=0 s=-80 freq=462675000 zone=-1 ch=0 text=12 name=VFO A", now, out none) && !none.IsOf(0, "VFO A", 462675000), "one heard on the VFO is no channel's");

            string folder = Path.Combine(Path.GetTempPath(), "companion-codes-" + Guid.NewGuid().ToString("N"));
            try
            {
                Check(HeardCodeList.Append(folder, c) == null && HeardCodeList.Append(folder, m) == null, "both are written");
                File.AppendAllText(Path.Combine(folder, HeardCodeList.FileName), "a line that is none\r\n");
                var list = new HeardCodeList(folder);
                Check(list.Load() == null && list.Count == 2, "and read back, a damaged line passed over");
                List<HeardCode> of = list.Of(HeardCodeKind.Dtmf, 28, "GMRS 675", 462675000);
                Check(of.Count == 1 && of[0].Text == "0147*0#" && of[0].Dbm == -97 && of[0].StartUtc == c.StartUtc && of[0].Channel == "GMRS 675" && of[0].Zone == 0, "as they were");
                Check(list.Of(HeardCodeKind.Morse, 28, "GMRS 675", 462675000).Count == 0 && list.Of(HeardCodeKind.Morse, 3, "N Mountain", 146940000).Count == 1, "each kind and each channel apart");
                HeardCode later;
                HeardCode.TryParse("CODE kind=dtmf age=0 s=-90 freq=462675000 zone=0 ch=28 text=99 name=GMRS 675", now, out later);
                HeardCodeList.Append(folder, later);
                list.Add(later);
                of = list.Of(HeardCodeKind.Dtmf, 28, "GMRS 675", 462675000);
                Check(of.Count == 2 && of[0].Text == "99", "the newest first");
                string csv = Csv.HeardCodes(of);
                Check(csv.Contains(",\"=\"\"0147*0#\"\"\",-97\r\n") && csv.Contains(",GMRS 675,462.67500,DTMF,"), "a CSV keeps a code's zeros in front");
                Check(list.Delete(new[] { of[1] }) == null && list.Count == 2, "one deleted");
                var again = new HeardCodeList(folder);
                Check(again.Load() == null && again.Count == 2 && again.Of(HeardCodeKind.Dtmf, 28, "GMRS 675", 462675000).Count == 1, "is gone from the file too");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // The firmware's own decoders hear DTMF and Morse on the air, with this
        // program on the link and without.
        private static void CodeConversation(SimRig r)
        {
            var heard = new List<HeardCode>();
            Action<HeardCode> on = heard.Add;
            r.Link.CodeHeard += on;
            try
            {
                Check(r.Link.Radio != null && r.Link.Radio.KnowsCodes, "the radio hands over what it decodes: " + r.Link.Radio?.Text);
                r.Sim.Set("rssi=-97");
                DateTime before = DateTime.UtcNow;
                r.Sim.Code("dtmf:147*0#");
                r.RunUntil(() => heard.Count > 0, 3000);
                Check(heard.Count == 1 && heard[0].Kind == HeardCodeKind.Dtmf && heard[0].Text == "147*0#" && heard[0].Dbm == -97 &&
                      heard[0].FrequencyHz == r.Link.Radio.FrequencyHz && heard[0].ChannelNumber == r.Link.Radio.Channel && heard[0].Channel == r.Link.Radio.ChannelName,
                      "DTMF on the air comes once, with its signal and channel (" + heard.Count + ")");
                r.Sim.Set("rssi=-104");
                r.Sim.Code("morse:DE W7ABC");
                r.RunUntil(() => heard.Count > 1, 3000);
                Check(heard.Count == 2 && heard[1].Kind == HeardCodeKind.Morse && heard[1].Text == "DE W7ABC" && heard[1].Dbm == -104, "Morse on the air comes once (" + heard.Count + ")");
            }
            finally
            {
                r.Link.CodeHeard -= on;
                r.Sim.Set("rssi=-121");
            }
        }
    }
}
