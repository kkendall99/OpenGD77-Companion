// OpenGD77 Companion tests. Copyright (C) 2026 KD7YCX. Under the OpenGD77
// licence: see license.txt. No commercial use.
//
// The crossband repeater behind the Crossband page (core/Crossband.cs): what
// the radio can be asked for, the request, the settings kept, and the
// firmware's own crossband through radiosim, with its recordings.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private static CrossbandPlan CrossbandExample()
        {
            // A handheld on 446.000 through a repeater heard on 146.940.
            return new CrossbandPlan
            {
                InHz = 446000000, InTone = "1000", InMode = "FMN", OutHz = 146340000, OutTone = "D023", OutMode = "FMW", PowerMw = 25000,
                BackInHz = 146940000, BackOutHz = 446000000, BackOutTone = "1000", BackPowerMw = 1000,
            };
        }

        private static void CrossbandChecks()
        {
            CrossbandPlan p = CrossbandExample();
            Check(p.Problem() == null, "UHF in, VHF out: " + p.Problem());
            Equal("XBAND start rx=446000000 tx=146340000 rxtone=1000 txtone=D023 rxmode=FMN txmode=FM pw=25000 sq=10 level=50 hang=500", p.RequestText(), "the request, one way");
            p.Both = true;
            Check(p.Problem() == null, "both ways: " + p.Problem());
            Equal("XBAND start rx=446000000 tx=146340000 rxtone=1000 txtone=D023 rxmode=FMN txmode=FM pw=25000 sq=10 level=50 hang=500 both=1 rx2=146940000 tx2=446000000 rxtone2=0 txtone2=1000 pw2=1000",
                  p.RequestText(), "and both ways");

            CrossbandPlan kept = CrossbandPlan.FromSetting(p.SettingText());
            Check(kept.Both && kept.RequestText() == p.RequestText(), "both ways kept in the settings and read back: " + kept.RequestText());
            p.Both = false;
            kept = CrossbandPlan.FromSetting(p.SettingText());
            Check(!kept.Both && kept.BackInHz == 146940000 && kept.BackOutTone == "1000" && kept.RequestText() == p.RequestText(), "one way, with the way back kept for later");
            kept = CrossbandPlan.FromSetting("");
            Check(kept.InHz == 0 && kept.Squelch == CrossbandPlan.SquelchUsual && kept.Level == 50 && kept.HangMs == 500 && kept.PowerMw == 5000 && kept.Problem() != null, "nothing kept: empty, and it cannot start");
            kept = CrossbandPlan.FromSetting("XBAND start rx=1 tx=146340000 rxtone=9999 sq=1 level=900 hang=-4 pw=7");
            Check(kept.InHz == 0 && kept.InTone == "0" && kept.Squelch == CrossbandPlan.SquelchUsual && kept.Level == 50 && kept.HangMs == 500 && kept.PowerMw == 5000, "what cannot be is left out");

            p.OutHz = 440000000;
            Check(p.Problem() != null && p.Problem().Contains("different bands"), "not on one band: " + p.Problem());
            p.OutHz = 220000000;
            Check(p.Problem() != null && p.Problem().Contains("output"), "nor where the radio does not go: " + p.Problem());
            p = CrossbandExample();
            p.Both = true;
            p.BackInHz = 447000000;
            Check(p.Problem() != null && p.Problem().Contains("VHF"), "both of the output's side on its band: " + p.Problem());

            // One frequency to a side; two only for a repeater.
            p = new CrossbandPlan { InHz = 446000000, OutHz = 146520000, Both = true };
            p.Pair();
            Check(p.BackOutHz == 446000000 && p.BackInHz == 146520000 && p.Problem() == null, "a side with one frequency listens and transmits on it: " + p.RequestText());
            p = CrossbandExample();
            p.Pair();
            Check(p.OutHz == 146340000 && p.BackInHz == 146940000, "a repeater keeps its two");
            p.OutHz = 446500000;
            p.Pair();
            Check(p.BackInHz == 446500000, "but not from one band to another");

            Check(RadioMeter.Parse("STAT rx=0 tx=1 s=-90 pw=25000 scan=0 xb=2 t=312").Crossband == CrossbandState.Out &&
                  RadioMeter.Parse("STAT rx=0 tx=0 s=-90 pw=25000 scan=0 t=312").Crossband == CrossbandState.Off, "STAT says what it is doing");
        }

        private static void CrossbandConversation(SimRig r)
        {
            var finished = new List<string>();
            var ended = new List<string>();
            r.Link.CrossbandFinished += (what, result) => finished.Add(what + " " + result);
            r.Link.CrossbandEnded += why => ended.Add(why);
            Func<string> all = () => string.Join(", ", finished);
            Func<CrossbandState> state = () => (r.Link.Meter != null) ? r.Link.Meter.Crossband : CrossbandState.Off;

            string folder = Path.Combine(Path.GetTempPath(), "crossband-" + Guid.NewGuid().ToString("N"));
            var recorder = new SoundRecorder(folder, new SimClock(r.Sim)) { VfoName = CrossbandPlan.RecordingName, SkipPackets = false };
            var kept = new List<Recording>();
            recorder.Finished += k => kept.Add(k);
            Action<SoundFrame> take = f => recorder.Take(f, r.Link.Radio);
            r.Link.SoundReceived += take;
            Action before = r.EachStep;
            r.EachStep = () =>
            {
                before?.Invoke();
                recorder.Tick();
            };
            try
            {
                r.Sim.Set("busy=0");
                r.Sim.Set("mode=FM");
                r.Link.Listen(true);
                r.Link.Select(0, 1);
                Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && r.Link.Radio != null && r.Link.Radio.Channel == 1 && r.Link.Radio.SendsSound, 30000), "connected for the crossband: " + r.Link.Radio?.Text);
                Check(r.Link.Radio.KnowsCrossband, "the firmware has a crossband: " + r.Link.Radio.Text);
                r.Run(1500);
                recorder.On = true;

                CrossbandPlan p = CrossbandExample();
                p.Both = true;
                Check(r.Link.Crossband(p), "Crossband takes the plan");
                Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start ok", "started: " + all());
                Check(r.RunUntil(() => state() == CrossbandState.Listening && r.Link.Radio.FrequencyHz == p.InHz, 3000), "listening on the input: " + state() + ", " + r.Link.Radio.Text);

                r.Sim.Set("station=446000000,1000,3000");
                Check(r.RunUntil(() => state() == CrossbandState.Out && r.Link.Meter.Transmitting, 1500), "a station on the input goes out: " + state());
                r.Run(2500);
                r.Sim.Set("station=0");
                Check(r.RunUntil(() => state() == CrossbandState.Listening, 3000), "and it listens again when the station stops: " + state());
                Check(r.RunUntil(() => kept.Count == 1, 4000), "the station is recorded: " + kept.Count);
                Check(kept.Count == 1 && kept[0].Channel == "Crossband" && kept[0].FrequencyHz == p.InHz && kept[0].Ms >= 2000 && kept[0].Ms <= 4500,
                      "under Crossband, on the input: " + string.Join("; ", kept.Select(k => k.Channel + " " + k.FrequencyHz + " " + k.Ms)));

                r.Sim.Set("station=146940000,800,3000");
                Check(r.RunUntil(() => state() == CrossbandState.Back, 3000), "an answer on the output comes back: " + state());
                r.Run(2000);
                r.Sim.Set("station=0");
                Check(r.RunUntil(() => kept.Count == 2, 6000) && kept[1].FrequencyHz == p.BackInHz, "and is recorded, on its own frequency: " + kept.Count);

                finished.Clear();
                r.Link.Crossband(p);
                Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start crossband", "not started twice: " + all());

                finished.Clear();
                Check(r.Link.CrossbandStop(), "CrossbandStop is taken");
                Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "stop ok", "stopped: " + all());
                Check(r.RunUntil(() => state() == CrossbandState.Off && r.Link.Radio.Channel == 1 && r.Link.Radio.FrequencyHz == 144390000, 3000), "the radio is back where it was: " + r.Link.Radio.Text);
                Equal(0, ended.Count, "nothing said of an end that was asked for");

                // The same two frequencies both ways, as the page asks with two
                // frequencies typed: heard on 446.000 and sent on 146.520, heard on
                // 146.520 and sent on 446.000.
                finished.Clear();
                kept.Clear();
                var two = new CrossbandPlan { InHz = 446000000, InTone = "1000", OutHz = 146520000, Both = true };
                two.Pair();
                Equal("XBAND start rx=446000000 tx=146520000 rxtone=1000 txtone=0 rxmode=FM txmode=FM pw=5000 sq=10 level=50 hang=500 both=1 rx2=146520000 tx2=446000000 rxtone2=0 txtone2=0 pw2=5000",
                      two.RequestText(), "two frequencies, both ways: the request");
                Check(r.Link.Crossband(two), "the radio is asked");
                Check(r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "start ok", "the firmware starts it: " + all());
                Check(r.RunUntil(() => state() == CrossbandState.Listening && r.Link.Radio.FrequencyHz == 446000000, 3000), "listening on the input: " + state() + ", " + r.Link.Radio.Text);
                r.Sim.Set("station=446000000,1000,3000");
                Check(r.RunUntil(() => state() == CrossbandState.Out && r.Link.Meter.Transmitting, 1500), "a station on 446.000 goes out: " + state());
                Check(r.RunUntil(() => r.Link.Radio.FrequencyHz == 446000000 && r.Link.Radio.TxHz == 146520000, 1500), "on 146.520: " + r.Link.Radio.Text);
                r.Run(2500);
                r.Sim.Set("station=0");
                Check(r.RunUntil(() => state() == CrossbandState.Listening, 3000), "it listens again when the station stops: " + state());
                Check(!r.RunUntil(() => state() != CrossbandState.Listening, 3000), "and its own transmission brings nothing back: " + state());
                r.Sim.Set("station=146520000,800,3000");
                Check(r.RunUntil(() => state() == CrossbandState.Back && r.Link.Meter.Transmitting, 3000), "a station on 146.520 goes out the other way: " + state());
                Check(r.RunUntil(() => r.Link.Radio.FrequencyHz == 146520000 && r.Link.Radio.TxHz == 446000000, 1500), "on 446.000: " + r.Link.Radio.Text);
                r.Run(2000);
                r.Sim.Set("station=0");
                Check(r.RunUntil(() => state() == CrossbandState.Listening, 4000), "and it listens again: " + state());
                Check(!r.RunUntil(() => state() != CrossbandState.Listening, 3000), "with nothing going round: " + state());
                Check(r.RunUntil(() => kept.Count == 2, 4000) && kept[0].FrequencyHz == 446000000 && kept[1].FrequencyHz == 146520000,
                      "both recorded, each on the frequency it was heard on: " + string.Join("; ", kept.Select(k => k.FrequencyHz + " " + k.Ms)));
                finished.Clear();
                Check(r.Link.CrossbandStop() && r.RunUntil(() => finished.Count == 1, 3000) && finished[0] == "stop ok", "stopped: " + all());
                Check(r.RunUntil(() => state() == CrossbandState.Off && r.Link.Radio.Channel == 1, 3000), "and the radio is back: " + r.Link.Radio.Text);

                // A key at the radio ends it.
                finished.Clear();
                p.Both = false;
                r.Link.Crossband(p);
                Check(r.RunUntil(() => finished.Count == 1 && state() == CrossbandState.Listening, 3000), "started again: " + all());
                r.Sim.Set("touch=1");
                r.Sim.Set("touch=0");
                Check(r.RunUntil(() => ended.Count == 1, 3000) && ended[0] == "radio", "a key at the radio ends it: " + string.Join(", ", ended));
                Equal("Stopped: a key was pressed on the radio.", CrossbandPlan.Ending(ended[0]), "said in words");

                p.OutHz = 440000000;
                Check(!r.Link.Crossband(p), "a plan the radio cannot do is not asked for");
                Check(r.RunUntil(() => state() == CrossbandState.Off && r.Link.Radio.Channel == 1, 3000), "the radio is back again: " + r.Link.Radio.Text);
            }
            finally
            {
                recorder.On = false;
                r.Link.SoundReceived -= take;
                r.EachStep = before;
                r.Link.Listen(false);
                r.Sim.Set("station=0");
                r.Run(500);
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
