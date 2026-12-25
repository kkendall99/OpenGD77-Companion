// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The API: everything this program does, for other programs (the user, 12
// December 2026: "This API should cover the full functionality of the
// companion", on and off on the Settings page with a password). The web
// server is core/ApiServer.cs; what it answers is docs/api.md.
//
// Each request is done on the window's thread, through the same methods the
// pages use, so that the window shows what a program did as if it had been
// clicked: the channel list marks the channel asked for, the notes under the
// band say what the radio answered. Where the radio has to answer, the
// request waits for the answer on the link's events (as the window does) and
// says it; what the window said meanwhile goes with it. What only a person
// needs (dialogs, the map's view, opening folders) is left out; the data
// under them is all here.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private const int ApiWaitMs = 12000;          // for the radio's answer
        private const int ApiListWaitMs = 25000;      // for a list read from the radio
        private const int ApiStatusEveryMs = 250;     // status events, at most this often
        private const int ApiStreamQuietMs = 3000;    // PTT held by a program sending its own sound lets go when no sound comes for this long
        private const int ApiPttMostSeconds = 600;    // PTT by microphone through the API lets go by itself, at most after this
        private const int ApiPttDefaultSeconds = 60;
        private const int ApiPttAnswerMs = 4000;      // for the radio to key, or say why not

        private ApiServer apiServer;
        private ApiBridge apiBridge;
        private ApiSoundTap apiTap;
        private string apiProblem;                    // why it does not answer though it is on; null when it does or is off
        private List<ApiNetwork> apiDetected = new List<ApiNetwork>();
        private NetworkAddressChangedEventHandler apiNetworkWatch;
        private readonly List<ApiRoute> apiRoutes = new List<ApiRoute>();
        private readonly List<ApiWait> apiWaits = new List<ApiWait>();
        private readonly List<ApiSocket> apiEventSockets = new List<ApiSocket>();
        private readonly List<ApiAudioClient> apiAudioClients = new List<ApiAudioClient>();
        private StringBuilder apiHeard;               // what the window says while a request is done; null otherwise
        private int apiAskedBefore;                   // the link's count of requests when the request began
        private string apiLastStatus;
        private long apiLastStatusAt;
        private List<RadioTgList> apiTgLists;         // the radio's TG lists, as last read
        private long apiPttUntil;                     // PTT by microphone through the API lets go at this Clock.Now; 0 for none
        private long apiSweepLines;                   // the waterfall's lines already sent as events

        // Settings page
        private TickLabel apiTick;
        private InputBox apiPasswordBox, apiPortBox, apiNetworksBox;
        private TickLabel apiShowPassword;
        private TextLabel apiAddressText;
        private string apiNetworkFound = "";          // the network found, as it stands in the Network box while none is typed

        private delegate ApiResponse ApiHandlerFn(ApiRequest request, ApiCall call);

        private sealed class ApiRoute
        {
            public string Method;
            public string[] Parts;
            public string Path;
            public string About;
            public ApiHandlerFn Run;
        }

        // What a request leaves to be done after its part on the window's thread.
        private sealed class ApiCall
        {
            public ApiWait Wait;                 // the radio's answer
            public Func<ApiResponse> Later;      // done on the server's thread (files, sound)
        }

        private sealed class ApiWait
        {
            public string What;                  // "SELECT", "SET:MODE", "SCAN:start", "SWEEP:start", "ZONES", "CHANNELS", "TGLISTS"
            public string Value;                 // must match as well, when not null
            public int Ms = ApiWaitMs;
            public bool Retry;                   // the request is done again once it comes: a list it needed has been read
            public string Said = "";
            public Func<string, ApiResponse> Answer;
            public readonly ManualResetEvent Done = new ManualResetEvent(false);
            public ApiResponse Response;
        }

        private sealed class ApiAudioClient
        {
            public ApiSocket Socket;
            public Action<short[]> Listener;
            public StreamTalkSource Source;      // while it holds PTT
            public int PressedAt = -1;           // the link's count of presses before its press
            public bool SaidOnAir;
            public long PressedClock;            // Clock.Now when it pressed PTT
            public long LastSoundAt;             // Clock.Now when its sound last came (the socket's thread writes it)
        }

        // ------------------------------------------------------------------
        // On and off

        private void ApiBegin()
        {
            BuildApiRoutes();
            apiBridge = new ApiBridge(this);
            apiTap = new ApiSoundTap(worker);
            worker.SelectFinished += (zone, channel, result) =>
            {
                ApiFinish("SELECT", zone.ToString(CultureInfo.InvariantCulture) + "/" + channel.ToString(CultureInfo.InvariantCulture), result);
                ApiEvent("answer", () => new JsonObject { { "what", "SELECT" }, { "zone", zone }, { "channel", channel }, { "result", result } });
            };
            worker.SetFinished += (what, value, result) =>
            {
                ApiFinish("SET:" + what, value, result);
                if (what != Connection.SetTrack)   // a satellite followed: a step every few seconds, the program's own business
                {
                    ApiEvent("answer", () => new JsonObject { { "what", what }, { "value", value }, { "result", result } });
                }
                if (result == "ok" && (what == Connection.SetNewZone || what == Connection.SetNewChannel || what == Connection.SetEditChannel ||
                                       what == Connection.SetTgList || what == Connection.SetTgName ||
                                       what == Connection.SetZoneAdd || what == Connection.SetZoneDrop || what == Connection.SetDeleteChannel ||
                                       what == Connection.SetZoneName || what == Connection.SetDeleteZone))
                {
                    ApiEvent("channels", () => new JsonObject { { "changed", what } });
                }
            };
            worker.ScanFinished += (what, result) =>
            {
                ApiFinish("SCAN:" + what, null, result);
                ApiEvent("answer", () => new JsonObject { { "what", "SCAN" }, { "value", what }, { "result", result } });
            };
            worker.SweepFinished += (what, result) =>
            {
                ApiFinish("SWEEP:" + what, null, result);
                ApiEvent("answer", () => new JsonObject { { "what", "SWEEP" }, { "value", what }, { "result", result } });
            };
            worker.SweepEnded += why => ApiEvent("waterfall", () => new JsonObject { { "ended", why } });
            worker.CrossbandFinished += (what, result) =>
            {
                ApiFinish("XBAND:" + what, null, result);
                ApiEvent("answer", () => new JsonObject { { "what", "XBAND" }, { "value", what }, { "result", result } });
            };
            worker.CrossbandEnded += why => ApiEvent("crossband", () => new JsonObject { { "ended", why } });
            worker.ZonesListed += list => ApiFinish("ZONES", null, (list != null) ? "ok" : "not sent");
            worker.ChannelsListed += (zone, list) => ApiFinish("CHANNELS", zone.ToString(CultureInfo.InvariantCulture), (list != null) ? "ok" : "not sent");
            worker.TgListsListed += list =>
            {
                if (list != null)
                {
                    apiTgLists = list;
                }
                ApiFinish("TGLISTS", null, (list != null) ? "ok" : "not sent");
            };
            worker.ZonesOfListed += (channel, list) =>
            {
                apiZonesOf = list;
                apiZonesOfChannel = channel;
                ApiFinish("ZONESOF", channel.ToString(CultureInfo.InvariantCulture), (list != null) ? "ok" : "not sent");
            };
            worker.PacketReceived += (frame, bytes, when, on) => ApiPacketHeard(frame);
            worker.RecordingMade += r => ApiEvent("recording", () => ApiRecording(r));
            worker.DmrCallBegan += c => ApiEvent("dmr", () => new JsonObject { { "happened", "began" }, { "call", ApiDmrCall(c) } });
            worker.DmrCallChanged += c => ApiEvent("dmr", () => new JsonObject { { "happened", "changed" }, { "call", ApiDmrCall(c) } });
            worker.DmrCallEnded += c => ApiEvent("dmr", () => new JsonObject { { "happened", "ended" }, { "call", ApiDmrCall(c) } });
            worker.SweepReceived += (frame, when) => ApiSweepLine();
            messenger.Arrived += m => ApiEvent("message", () => ApiMessage(m, "arrived"));
            messenger.Changed += m => ApiEvent("message", () => ApiMessage(m, "changed"));

            apiNetworkWatch = (s, e) =>
            {
                try
                {
                    BeginInvoke((Action)ApiNetworksChanged);
                }
                catch (InvalidOperationException)
                {
                    // The window is closing.
                }
            };
            NetworkChange.NetworkAddressChanged += apiNetworkWatch;
            ApiApply();
        }

        private void ApiEnd()
        {
            if (apiNetworkWatch != null)
            {
                NetworkChange.NetworkAddressChanged -= apiNetworkWatch;
                apiNetworkWatch = null;
            }
            ApiStop();
        }

        // Started or stopped as the settings say, and started again with any change.
        private void ApiApply()
        {
            ApiStop();
            apiProblem = null;
            apiDetected = ApiNetworks.Detect();
            if (settings.ApiOn && apiBridge != null)
            {
                string problem;
                List<ApiNetwork> allowed = ApiAllowed(out problem);
                if (allowed == null)
                {
                    apiProblem = problem;
                }
                else
                {
                    var server = new ApiServer(settings.ApiPort, settings.ApiPassword, allowed, apiBridge);
                    server.Detail += text =>
                    {
                        try
                        {
                            BeginInvoke((Action)(() => AddDetail(text)));
                        }
                        catch (InvalidOperationException)
                        {
                        }
                    };
                    server.Problem += Program.Problem;
                    if (server.Start(out problem))
                    {
                        apiServer = server;
                        AddDetail("API: answering on port " + settings.ApiPort.ToString(CultureInfo.InvariantCulture) + ", for this PC" +
                                  ((allowed.Count > 0) ? " and " + ApiNetworks.Describe(allowed) : "") + ".");
                    }
                    else
                    {
                        apiProblem = problem;
                        AddDetail("API: not started. " + problem);
                    }
                }
            }
            ShowApiState();
        }

        private void ApiStop()
        {
            if (apiServer != null)
            {
                apiServer.Stop();
                apiServer = null;
                AddDetail("API: stopped.");
            }
            foreach (ApiWait w in apiWaits)
            {
                w.Response = ApiResponse.Error(503, "The API was stopped.");
                w.Done.Set();
            }
            apiWaits.Clear();
            apiEventSockets.Clear();
            foreach (ApiAudioClient c in apiAudioClients)
            {
                ApiStreamRelease(c);
            }
            apiAudioClients.Clear();
            if (apiPttUntil != 0)
            {
                apiPttUntil = 0;
                worker?.TalkRelease();
            }
        }

        // The networks typed, or those this PC is on; null with why when what was typed cannot be read.
        private List<ApiNetwork> ApiAllowed(out string problem)
        {
            problem = null;
            if (settings.ApiNetworks.Trim().Length > 0)
            {
                return ApiNetworks.Parse(settings.ApiNetworks, out problem);
            }
            return apiDetected;
        }

        private void ApiNetworksChanged()
        {
            apiDetected = ApiNetworks.Detect();
            if (apiServer != null && settings.ApiNetworks.Trim().Length == 0)
            {
                apiServer.Allowed = apiDetected;
                AddDetail("API: this PC's networks changed; it answers " + ((apiDetected.Count > 0) ? ApiNetworks.Describe(apiDetected) : "this PC only") + " now.");
            }
            ShowApiState();
        }

        // ------------------------------------------------------------------
        // The Settings page's group

        private SettingGroup BuildApiGroup()
        {
            SettingGroup group = SettingsGroup("API");
            apiTick = new TickLabel { Text = "Active", Font = Theme.Body, Checked = settings.ApiOn };
            apiTick.FitWidth();
            apiTick.CheckedChanged += (s, e) =>
            {
                if (apiTick.Checked != settings.ApiOn)
                {
                    ApiTakeTyped(false);
                    settings.ApiOn = apiTick.Checked;
                    SaveSettings();
                    ApiApply();
                }
            };
            settingsTips.SetToolTip(apiTick, "Scripts, web pages and home automation can then do what this window does,\nwith the password. docs/api.md in this program's repository says how.");
            apiPasswordBox = new InputBox { Text = settings.ApiPassword, Cue = ApiServer.LeastPassword.ToString(CultureInfo.InvariantCulture) + " characters or more", Height = StripKey, AccessibleName = "The API's password" };
            apiPasswordBox.Box.UseSystemPasswordChar = true;
            apiShowPassword = new TickLabel { Text = "Show", Font = Theme.Body };
            apiShowPassword.FitWidth();
            apiShowPassword.CheckedChanged += (s, e) => apiPasswordBox.Box.UseSystemPasswordChar = !apiShowPassword.Checked;
            apiPortBox = new InputBox { Text = settings.ApiPort.ToString(CultureInfo.InvariantCulture), Height = StripKey, Width = S(80), AccessibleName = "The API's port" };
            apiNetworksBox = new InputBox { Text = settings.ApiNetworks, Cue = "none found: this PC only", Height = StripKey, AccessibleName = "The network the API answers" };
            settingsTips.SetToolTip(apiNetworksBox, "The network this PC is on, found by itself, unless others are typed:\n192.168.115.* or 192.168.115.0/24, commas between. Empty it to go back to the one found.\nThis PC itself is always let in.");
            apiAddressText = Words.Line("", Theme.BodyBold, Theme.Text);
            foreach (InputBox box in new[] { apiPasswordBox, apiPortBox, apiNetworksBox })
            {
                box.Box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.SuppressKeyPress = true;
                        ApiTakeTyped(true);
                    }
                };
                box.Box.Leave += (s, e) => ApiTakeTyped(true);
            }
            AddSettings(apiTick, apiPasswordBox, apiShowPassword, apiPortBox, apiNetworksBox, apiAddressText);
            group.Lines.Add(TickLine(apiTick));
            group.Lines.Add(NamedLine("Password", (x, y, right) =>
            {
                apiPasswordBox.Width = Math.Max(S(120), Math.Min(S(220), right - x - S(10) - apiShowPassword.Width));
                Middle(apiPasswordBox, x, y);
                Middle(apiShowPassword, apiPasswordBox.Right + S(10), y);
            }));
            group.Lines.Add(NamedLine("Port", (x, y, right) => Middle(apiPortBox, x, y)));
            group.Lines.Add(NamedLine("Network", (x, y, right) =>
            {
                apiNetworksBox.Width = Math.Max(S(120), Math.Min(S(260), right - x));
                Middle(apiNetworksBox, x, y);
            }));
            group.Lines.Add(NamedLine("Address", (x, y, right) => apiAddressText.SetBounds(x, y, Math.Max(0, right - x), SettingWords)));
            group.Lines.Add(NoteLine("Every request needs the password. A reverse proxy on this network can bring it to the internet. " +
                                     "Windows may ask once to let this program through its firewall: allow it on private networks."));
            return group;
        }

        // What was typed in the three boxes, kept; the API started again when
        // it is on and something changed.
        private void ApiTakeTyped(bool apply)
        {
            if (apiPasswordBox == null)
            {
                return;
            }
            bool changed = false;
            string password = apiPasswordBox.Text.Trim();
            if (password != settings.ApiPassword)
            {
                settings.ApiPassword = password;
                changed = true;
            }
            int port;
            if (int.TryParse(apiPortBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port > 0 && port < 65536)
            {
                if (port != settings.ApiPort)
                {
                    settings.ApiPort = port;
                    changed = true;
                }
            }
            else
            {
                apiPortBox.Text = settings.ApiPort.ToString(CultureInfo.InvariantCulture);
            }
            string nets = apiNetworksBox.Text.Trim();
            if (settings.ApiNetworks.Trim().Length == 0 && nets == apiNetworkFound)
            {
                nets = "";    // the network found, left as it was
            }
            if (nets != settings.ApiNetworks)
            {
                settings.ApiNetworks = nets;
                changed = true;
            }
            if (!changed)
            {
                return;
            }
            SaveSettings();
            if (apply && settings.ApiOn)
            {
                ApiApply();
            }
            else
            {
                ShowApiState();
            }
        }

        private void ShowApiState()
        {
            if (apiAddressText == null)
            {
                return;
            }
            // While none is typed, the network found stands in the box,
            // unless something else is being typed there.
            if (settings.ApiNetworks.Trim().Length == 0)
            {
                string shown = apiNetworksBox.Text.Trim();
                if (!apiNetworksBox.Box.Focused || shown.Length == 0 || shown == apiNetworkFound)
                {
                    var found = new List<string>();
                    foreach (ApiNetwork n in apiDetected)
                    {
                        found.Add(n.ToString());
                    }
                    apiNetworkFound = string.Join(", ", found.ToArray());
                    apiNetworksBox.Text = apiNetworkFound;
                }
            }
            string problem;
            if (!settings.ApiOn)
            {
                apiAddressText.Text = "Off";
                apiAddressText.ForeColor = Theme.TextMuted;
            }
            else if (apiServer == null)
            {
                apiAddressText.Text = apiProblem ?? "Not answering";
                apiAddressText.ForeColor = Theme.AmberInk;
            }
            else
            {
                List<ApiNetwork> allowed = ApiAllowed(out problem) ?? new List<ApiNetwork>();
                List<IPAddress> own = ApiNetworks.OwnAddresses(allowed, apiDetected);
                string host = (own.Count > 0) ? own[0].ToString() : "localhost";
                apiAddressText.Text = "http://" + host + ":" + apiServer.Port.ToString(CultureInfo.InvariantCulture) + "/api";
                apiAddressText.ForeColor = Theme.GreenInk;
            }
            settingsTips.SetToolTip(apiAddressText, apiAddressText.Text);
        }

        // ------------------------------------------------------------------
        // The requests, on the server's threads

        private sealed class ApiBridge : IApiHandler
        {
            private readonly MainForm form;

            public ApiBridge(MainForm form)
            {
                this.form = form;
            }

            public ApiResponse Handle(ApiRequest request)
            {
                bool pathKnown;
                ApiRoute route = form.ApiMatch(request, out pathKnown);
                if (route == null)
                {
                    return pathKnown ? ApiResponse.Error(405, request.Method + " is not one of the ways to use " + request.Path + ". GET /api lists them.")
                                     : ApiResponse.Error(404, "The API has nothing at " + request.Path + ". GET /api lists what there is.");
                }
                for (int round = 0; round < 3; round++)
                {
                    var call = new ApiCall();
                    ApiResponse response = null;
                    if (!form.ApiOnWindow(() => response = form.ApiRun(route, request, call)))
                    {
                        return Closing();
                    }
                    if (call.Later != null)
                    {
                        return call.Later();
                    }
                    if (call.Wait == null)
                    {
                        return response;
                    }
                    bool done = call.Wait.Done.WaitOne(call.Wait.Ms);
                    ApiResponse after = null;
                    if (!form.ApiOnWindow(() => after = form.ApiWaitOver(call.Wait, done)))
                    {
                        return Closing();
                    }
                    if (after != null)
                    {
                        return after;
                    }
                }
                return ApiResponse.Error(503, "The radio's lists could not be read. Try again.");
            }

            private static ApiResponse Closing()
            {
                return ApiResponse.Error(503, "The Companion is closing.");
            }

            public ApiResponse SocketWanted(ApiRequest request)
            {
                if (request.Path == "/api/events" || request.Path == "/api/audio")
                {
                    return null;
                }
                return ApiResponse.Error(404, "The API's WebSockets are /api/events and /api/audio.");
            }

            public void SocketOpened(ApiSocket socket)
            {
                if (socket.Path == "/api/events")
                {
                    string wanted = socket.Request.QueryValue("events");
                    if (!string.IsNullOrEmpty(wanted))
                    {
                        socket.Tag = new HashSet<string>(wanted.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
                    }
                    form.ApiOnWindow(() =>
                    {
                        form.apiEventSockets.Add(socket);
                        socket.Send(Json.Write(new JsonObject { { "event", "status" }, { "time", DateTime.UtcNow }, { "data", form.ApiStatus() } }));
                    });
                    return;
                }
                var client = new ApiAudioClient { Socket = socket };
                client.Listener = samples => socket.Send(ApiSoundTap.Bytes(samples));
                socket.Tag = client;
                form.ApiOnWindow(() => form.apiAudioClients.Add(client));
                form.apiTap.Add(client.Listener);
            }

            public void SocketText(ApiSocket socket, string text)
            {
                JsonObject o;
                try
                {
                    o = Json.Parse(text) as JsonObject;
                }
                catch (FormatException e)
                {
                    socket.Send(Json.Write(new JsonObject { { "error", e.Message } }));
                    return;
                }
                if (o == null)
                {
                    return;
                }
                var client = socket.Tag as ApiAudioClient;
                if (client == null)
                {
                    // The events socket: which events, changed.
                    var list = o["events"] as List<object>;
                    if (list != null)
                    {
                        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (object x in list)
                        {
                            if (x is string)
                            {
                                set.Add((string)x);
                            }
                        }
                        socket.Tag = (set.Count > 0) ? set : null;
                    }
                    return;
                }
                string problem = null;
                bool ptt;
                if (!o.TryBool("ptt", out ptt, ref problem))
                {
                    socket.Send(Json.Write(new JsonObject { { "error", problem ?? "Send {\"ptt\": true, \"rate\": 48000} to talk, {\"ptt\": false} to stop." } }));
                    return;
                }
                if (!ptt)
                {
                    form.ApiOnWindow(() => form.ApiStreamRelease(client));
                    socket.Send(Json.Write(new JsonObject { { "ptt", "off" } }));
                    return;
                }
                int rate = 8000;
                if (o.Has("rate") && !o.TryInt("rate", out rate, ref problem))
                {
                    socket.Send(Json.Write(new JsonObject { { "error", problem } }));
                    return;
                }
                JsonObject reply = null;
                form.ApiOnWindow(() => reply = form.ApiStreamPress(client, rate));
                if (reply != null)
                {
                    socket.Send(Json.Write(reply));
                }
            }

            public void SocketBinary(ApiSocket socket, byte[] data)
            {
                var client = socket.Tag as ApiAudioClient;
                StreamTalkSource source = (client != null) ? client.Source : null;
                if (source != null)
                {
                    Interlocked.Exchange(ref client.LastSoundAt, Clock.Now);
                    source.Push(data);
                }
            }

            public void SocketClosed(ApiSocket socket)
            {
                var client = socket.Tag as ApiAudioClient;
                if (client != null)
                {
                    form.apiTap.Remove(client.Listener);
                    form.ApiOnWindow(() =>
                    {
                        form.ApiStreamRelease(client);
                        form.apiAudioClients.Remove(client);
                    });
                }
                else
                {
                    form.ApiOnWindow(() => form.apiEventSockets.Remove(socket));
                }
            }
        }

        // Runs on the window's thread and waits for it; false when the window is gone.
        private bool ApiOnWindow(Action action)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated)
                {
                    return false;
                }
                Invoke(action);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;   // the window is closing (ObjectDisposedException too)
            }
        }

        private ApiRoute ApiMatch(ApiRequest r, out bool pathKnown)
        {
            pathKnown = false;
            foreach (ApiRoute route in apiRoutes)
            {
                if (route.Parts.Length != r.Segments.Length)
                {
                    continue;
                }
                var found = new Dictionary<string, string>();
                bool same = true;
                for (int i = 0; i < route.Parts.Length && same; i++)
                {
                    string part = route.Parts[i];
                    if (part.StartsWith("{", StringComparison.Ordinal))
                    {
                        found[part.Substring(1, part.Length - 2)] = r.Segments[i];
                    }
                    else if (!string.Equals(part, r.Segments[i], StringComparison.OrdinalIgnoreCase))
                    {
                        same = false;
                    }
                }
                if (!same)
                {
                    continue;
                }
                pathKnown = true;
                if (route.Method != r.Method && !(r.Method == "HEAD" && route.Method == "GET"))
                {
                    continue;
                }
                foreach (KeyValuePair<string, string> kv in found)
                {
                    r.Params[kv.Key] = kv.Value;
                }
                return route;
            }
            return null;
        }

        // On the window's thread.
        private ApiResponse ApiRun(ApiRoute route, ApiRequest r, ApiCall call)
        {
            apiHeard = new StringBuilder();
            apiAskedBefore = (worker != null) ? worker.Asked : 0;
            try
            {
                return route.Run(r, call) ?? ApiOk();
            }
            catch (Exception e)
            {
                Program.Problem(e);
                call.Wait = null;
                call.Later = null;
                return ApiResponse.Error(500, "Something went wrong in the Companion (" + e.GetType().Name + "). It is written in problems.log.");
            }
            finally
            {
                apiHeard = null;
            }
        }

        private ApiResponse ApiWaitOver(ApiWait wait, bool done)
        {
            apiWaits.Remove(wait);
            if (!done)
            {
                string waited = (wait.Ms / 1000).ToString(CultureInfo.InvariantCulture);
                return ApiResponse.Error(504, "The radio did not answer in " + waited + " seconds." + ((wait.Said.Length > 0) ? " " + wait.Said : ""));
            }
            return wait.Response;
        }

        // A sentence of the window's, kept while a request is done.
        private void ApiHears(string text)
        {
            if (apiHeard != null && !string.IsNullOrEmpty(text))
            {
                if (apiHeard.Length > 0)
                {
                    apiHeard.Append(' ');
                }
                apiHeard.Append(text.Trim());
            }
        }

        private string ApiSaid()
        {
            return (apiHeard != null) ? apiHeard.ToString() : "";
        }

        private ApiResponse ApiOk(object data = null, int status = 200)
        {
            var o = new JsonObject { { "ok", true } };
            string said = ApiSaid();
            if (said.Length > 0)
            {
                o.Add("said", said);
            }
            if (data != null)
            {
                o.Add("data", data);
            }
            return ApiResponse.Json(o, status);
        }

        // After one of the window's methods: when it asked the radio, the
        // answer waited for; otherwise what it said, as a refusal.
        private ApiResponse ApiAsked(ApiCall call, string what, string value = null, Func<string, ApiResponse> answer = null)
        {
            string said = ApiSaid();
            if (worker == null || worker.Asked == apiAskedBefore)
            {
                return ApiResponse.Error(409, (said.Length > 0) ? said : "Nothing was asked of the radio.");
            }
            var w = new ApiWait { What = what, Value = value, Said = said };
            w.Answer = answer ?? (result => ApiRadioAnswer(result, w.Said));
            call.Wait = w;
            apiWaits.Add(w);
            return null;
        }

        // A list needed is being read: the request is done again when it comes.
        private ApiResponse ApiAfterList(ApiCall call, string what, string value)
        {
            var w = new ApiWait { What = what, Value = value, Retry = true, Ms = ApiListWaitMs };
            call.Wait = w;
            apiWaits.Add(w);
            return null;
        }

        private static ApiResponse ApiRadioAnswer(string result, string said)
        {
            if (result == "ok")
            {
                var o = new JsonObject { { "ok", true } };
                if (!string.IsNullOrEmpty(said))
                {
                    o.Add("said", said);
                }
                return ApiResponse.Json(o);
            }
            return ApiResponse.Error(409, WhyNot(result, "The radio is not connected.", "The radio said no: "), new JsonObject { { "radio", result } });
        }

        // The link's events, on the window's thread: the requests waiting for them answered.
        private void ApiFinish(string what, string value, string result)
        {
            bool all = what == "ZONES" || what == "CHANNELS" || what == "TGLISTS";
            for (int i = 0; i < apiWaits.Count; i++)
            {
                ApiWait w = apiWaits[i];
                if (w.What != what || (w.Value != null && value != null && w.Value != value))
                {
                    continue;
                }
                apiWaits.RemoveAt(i--);
                try
                {
                    if (w.Retry)
                    {
                        w.Response = (result == "ok") ? null : ApiResponse.Error(503, "The radio did not send the list. Try again.");
                    }
                    else
                    {
                        w.Response = (w.Answer != null) ? w.Answer(result) : ApiRadioAnswer(result, w.Said);
                    }
                }
                catch (Exception e)
                {
                    Program.Problem(e);
                    w.Response = ApiResponse.Error(500, "Something went wrong in the Companion (" + e.GetType().Name + ").");
                }
                w.Done.Set();
                if (!all)
                {
                    break;
                }
            }
        }

        // The body as JSON, or the answer saying why it is not.
        private static JsonObject ApiBody(ApiRequest r, out ApiResponse bad)
        {
            string problem;
            JsonObject b = r.JsonBody(out problem);
            bad = (b == null) ? ApiResponse.Error(400, problem) : null;
            return b;
        }

        private static ApiResponse ApiBad(string problem)
        {
            return ApiResponse.Error(422, problem);
        }

        private LinkSnapshot ApiConnected(out ApiResponse bad)
        {
            LinkSnapshot now = Fresh();
            bad = (now == null) ? ApiResponse.Error(409, "The radio is not connected.") : null;
            return now;
        }

        private static ApiResponse ApiNeedsFirmware(string firmware)
        {
            return ApiResponse.Error(409, "That needs newer firmware on the radio: " + firmware + ".");
        }

        private static int ApiLimit(ApiRequest r, int fallback, int most)
        {
            int n;
            string v = r.QueryValue("limit");
            if (v != null && int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0)
            {
                return Math.Min(n, most);
            }
            return fallback;
        }

        private static bool ApiSince(ApiRequest r, out DateTime since, out ApiResponse bad)
        {
            since = DateTime.MinValue;
            bad = null;
            string v = r.QueryValue("since");
            if (string.IsNullOrEmpty(v))
            {
                return true;
            }
            if (!DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out since))
            {
                bad = ApiResponse.Error(400, "since must be a time like 2026-12-12T15:04:05Z.");
                return false;
            }
            return true;
        }

        // ------------------------------------------------------------------
        // The routes

        private void R(string method, string path, string about, ApiHandlerFn run)
        {
            apiRoutes.Add(new ApiRoute
            {
                Method = method,
                Path = path,
                Parts = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries),
                About = about,
                Run = run,
            });
        }

        private void BuildApiRoutes()
        {
            apiRoutes.Clear();
            R("GET", "/api", "What the API offers: this list", ApiIndex);
            R("POST", "/api/ticket", "A ticket that stands for the password for 2 minutes, for a browser's WebSocket or <audio>: ?ticket=", (r, c) =>
                (apiServer == null) ? ApiResponse.Error(503, "The API is stopping.")
                                    : ApiResponse.Json(new JsonObject { { "ticket", apiServer.NewTicket() }, { "expiresInSeconds", ApiServer.TicketSeconds } }));
            R("GET", "/api/status", "The link, the radio, its meter, the sound, PTT, pictures and the waterfall as they stand", (r, c) => ApiResponse.Json(ApiStatus()));
            R("GET", "/api/details", "The Details log: ?limit=", ApiDetails);

            // The radio
            R("POST", "/api/radio/channel", "Go to a channel: {\"zone\": number or name, \"channel\": number or name}", ApiSelect);
            R("POST", "/api/radio/step", "The next channel of the zone, or the one before: {\"direction\": \"up\" or \"down\"}", ApiStep);
            R("POST", "/api/radio/scan", "The radio's scan: {\"action\": \"start\", \"stop\", \"nuisance\" or \"continue\"}", ApiScan);
            R("POST", "/api/radio/mode", "{\"mode\": \"FMW\", \"FMN\" or \"DMR\"}", ApiMode);
            R("POST", "/api/radio/power", "{\"milliwatts\": one of the radio's levels}", ApiPower);
            R("POST", "/api/radio/squelch", "{\"squelch\": 1 (open) to 21}", ApiSquelch);
            R("POST", "/api/radio/slot", "DMR time slot: {\"slot\": 1 or 2}", ApiSlot);
            R("POST", "/api/radio/colourcode", "DMR colour code: {\"colourCode\": 0 to 15}", ApiColourCode);
            R("POST", "/api/radio/frequency", "Tune the VFO: {\"hz\": 146520000} or {\"mhz\": 146.52}, with \"mode\" and \"squelch\" if wanted", ApiFrequency);
            R("POST", "/api/radio/offset", "Offset and tone of the VFO or the channel the radio is on: {\"offsetHz\", \"tone\", \"toneSquelch\"}", ApiOffset);
            R("POST", "/api/radio/tonescan", "Find the tone of a signal heard: {\"input\": true} listens on the repeater's input", ApiToneScan);
            R("POST", "/api/radio/callsign", "This station's callsign, in the radio: {\"callsign\"}", ApiCallsign);
            R("POST", "/api/radio/dmrid", "This station's DMR ID, in the radio: {\"dmrId\": 3186234}", ApiDmrId);
            R("POST", "/api/radio/ssid", "This station's APRS SSID, in the radio: {\"ssid\": 0 to 15}", ApiSsid);

            // Channels
            R("GET", "/api/zones", "The radio's zones (the last is All Channels)", ApiZones);
            R("POST", "/api/zones", "Add a zone: {\"name\"}", ApiNewZone);
            R("GET", "/api/zones/{zone}/channels", "A zone's channels; the zone by number or name", ApiZoneChannels);
            R("GET", "/api/channels", "Every channel (All Channels)", (r, c) => ApiZoneChannelsOf(r, c, null));
            R("POST", "/api/channels", "Add a channel: {\"name\", \"zone\", \"rxHz\", \"txHz\", \"mode\", \"rxTone\", \"txTone\", \"colourCode\", \"slot\", \"talkGroup\", \"tgList\", \"power\", \"rxOnly\"}", ApiNewChannel);
            R("GET", "/api/channels/{number}", "One channel, by its number in the codeplug", ApiChannel);
            R("PUT", "/api/channels/{number}", "Change a channel: any of the fields of POST /api/channels", ApiEditChannel);
            R("PUT", "/api/channels/{number}/skip", "Leave it out of the radio's scan, or put it back: {\"skip\": true or false}", ApiSkip);
            R("DELETE", "/api/channels/{number}", "Delete a channel from the radio: it leaves every zone it is in", ApiDeleteChannel);
            R("GET", "/api/channels/{number}/zones", "The zones a channel is in, read from the radio", ApiChannelZones);
            R("PUT", "/api/channels/{number}/zones/{zone}", "Put a channel in a zone; the zone by number or name", (r, c) => ApiZoneChannel(r, c, true));
            R("DELETE", "/api/channels/{number}/zones/{zone}", "Take a channel out of a zone; it stays in the radio", (r, c) => ApiZoneChannel(r, c, false));
            R("PUT", "/api/zones/{zone}", "Rename a zone: {\"name\"}; the zone by number or name", ApiRenameZone);
            R("DELETE", "/api/zones/{zone}", "Delete a zone; its channels stay in the radio", ApiDeleteZone);
            R("GET", "/api/watch", "Channel Watch as the radio has it", ApiWatch);
            R("PUT", "/api/watch", "Channel Watch: {\"channel\", \"active\", \"scanOutput\", \"scanInput\"}", ApiSetWatch);
            R("GET", "/api/talkgroups", "The radio's TG lists, read from it", ApiTalkGroups);
            R("PUT", "/api/talkgroups/{list}", "Write a TG list: {\"name\", \"talkGroups\": [91, 3100]}", ApiSetTalkGroups);
            R("PUT", "/api/talkgroup-names/{talkgroup}", "Name a talk group in the radio: {\"name\"}", ApiNameTalkGroup);

            // APRS
            R("GET", "/api/stations", "Stations heard, newest first: ?limit=, ?since=, ?withPosition=true", ApiStations);
            R("GET", "/api/stations/{call}", "One station: what it sent, where it went", ApiStationOne);
            R("GET", "/api/stations/{call}/packets", "A station's packets, newest first: ?limit=", ApiStationPackets);
            R("GET", "/api/stations/{call}/track", "A station's track, oldest first: ?minutes=", ApiStationTrack);
            R("POST", "/api/stations/{call}/tune", "Tune the radio to the voice channel a station gives (as Tune radio on the map)", ApiStationTune);
            R("GET", "/api/packets", "Every packet, newest first: ?limit=, ?since=, ?from=", ApiPackets);
            R("GET", "/api/messages", "Conversations", ApiConversations);
            R("POST", "/api/messages", "Send a message: {\"to\": \"W7ABC-9\", \"text\"}", ApiSendMessage);
            R("GET", "/api/messages/{call}", "A conversation's messages, oldest first", ApiConversation);
            R("DELETE", "/api/messages/{call}", "Delete a conversation", ApiDeleteConversation);
            R("POST", "/api/messages/{call}/read", "Mark a conversation read", ApiMarkRead);
            R("POST", "/api/messages/{call}/{id}/stop", "Stop sending a message again", ApiStopMessage);
            R("GET", "/api/beacon", "The beacon: as set, the last sent, whether one can go now", ApiBeacon);
            R("POST", "/api/beacon", "Send this station's position now, and every so often: {\"symbol\", \"comment\", \"everyMinutes\"}", ApiSendBeacon);
            R("DELETE", "/api/beacon", "No more timed beacons", (r, c) =>
            {
                StopBeaconing();
                return ApiOk();
            });
            R("GET", "/api/export/{what}", "CSV files as the pages save them: heard.csv, packets.csv, messages.csv, callsigns.txt, dmr.csv", ApiExport);
            R("GET", "/api/export/station/{call}", "A station's packets as CSV", ApiExportStation);

            // Sound
            R("GET", "/api/audio/live.wav", "What the radio hears, as it hears it: WAV, 8000 samples a second", ApiLiveWav);
            R("POST", "/api/audio/save", "SAVE TRANSMISSION: the transmission going now, or the one just heard, kept", (r, c) =>
            {
                OnSaveTransmission();
                return ApiOk();
            });
            R("GET", "/api/recordings", "The recordings, newest first", ApiRecordings);
            R("GET", "/api/recordings/{file}", "A recording: WAV, or ?format=mp3", ApiRecordingFile);
            R("DELETE", "/api/recordings/{file}", "Delete a recording", ApiDeleteRecording);
            R("POST", "/api/recordings/join", "Recordings joined into one file, oldest first: {\"files\": [...], \"format\": \"wav\" or \"mp3\"}", ApiJoinRecordings);
            R("POST", "/api/recordings/delete", "Delete several: {\"files\": [...]}", ApiDeleteRecordings);
            R("GET", "/api/dmr/calls", "DMR calls heard, newest first, the station talking now first: ?limit=, ?before=, ?search=", ApiDmrCalls);
            R("POST", "/api/dmr/calls/delete", "Delete DMR calls from the list: {\"keys\": [...]}, as GET /api/dmr/calls names them", ApiDeleteDmrCalls);
            R("POST", "/api/dmr/calls/tune", "Put the radio where a call was heard, its channel, time slot, colour code and talk group: {\"key\": \"...\"}", ApiDmrTune);
            R("GET", "/api/dmr/callers/{id}", "What RadioID.net's list says of a DMR ID, and its calls heard", ApiDmrCaller);
            R("GET", "/api/dmr/names", "The names list: how many, its date, a fetch going, or why the last failed", ApiDmrNames);
            R("POST", "/api/dmr/names/fetch", "Look for a newer names list now (Fetch now on the Settings page)", ApiDmrFetch);
            R("POST", "/api/dmr/names/push", "Write the names list into the radio (Push to radio): several minutes, then the radio restarts", ApiDmrPush);
            R("POST", "/api/dmr/names/push/stop", "Stop writing it: the radio is then without a list", ApiDmrPushStop);
            R("POST", "/api/playback", "Play a recording on this PC: {\"action\": \"play\", \"pause\", \"resume\", \"stop\" or \"seek\", \"file\", \"ms\"}", ApiPlayback);
            R("POST", "/api/ptt", "Talk from this PC's microphone or the sound file in Settings: {\"source\": \"microphone\" or \"file\", \"seconds\"}", ApiPtt);
            R("POST", "/api/ptt/sound", "Talk with a sound file sent as the body: WAV or MP3", ApiPttSound);
            R("DELETE", "/api/ptt", "Let PTT go", (r, c) =>
            {
                apiPttUntil = 0;
                worker?.TalkRelease();
                return ApiOk();
            });

            // SSTV pictures
            R("GET", "/api/pictures", "Pictures received, newest first", ApiPictures);
            R("GET", "/api/pictures/incoming.png", "The picture coming in now, so far", ApiIncomingPicture);
            R("GET", "/api/pictures/{file}", "A picture received: PNG", ApiPictureFile);
            R("DELETE", "/api/pictures/{file}", "Delete a picture", ApiDeletePicture);
            R("POST", "/api/sstv/send", "Send a picture (JPEG, PNG, BMP, GIF as the body): ?mode=Robot 36", ApiSendPicture);
            R("POST", "/api/sstv/stop", "Stop the picture going out, or end the one coming in", (r, c) =>
            {
                OnStopPicturePressed();
                return ApiOk();
            });

            // The waterfall
            R("GET", "/api/waterfall", "The band scan: its range, the newest reading and the strongest of each frequency", ApiWaterfall);
            R("POST", "/api/waterfall/start", "Start it: {\"fromHz\", \"toHz\", \"waitMs\", \"listen\"}; left out, as the page has them", ApiWaterStart);
            R("POST", "/api/waterfall/stop", "Stop it", ApiWaterStop);

            // The crossband
            R("GET", "/api/crossband", "The crossband repeater: what it is doing and its settings", (r, c) => ApiResponse.Json(ApiCrossband()));
            R("POST", "/api/crossband/start", "Start it, with the Crossband page's settings and what is given of \"in\", \"out\", \"back\", \"both\", \"squelch\", \"hangMs\", \"level\", \"record\"", ApiCrossStart);
            R("POST", "/api/crossband/stop", "Stop it: the radio goes back to where it was", ApiCrossStop);

            // Satellites
            R("GET", "/api/satellites", "The satellites of My satellites: frequencies, tones, the ticks, how old the orbit data is", ApiSatellites);
            R("GET", "/api/satellites/passes", "The passes of the next 48 hours as the page lists them, soonest first: ?satellite=, ?limit=", ApiSatPasses);
            R("GET", "/api/satellites/now", "Where each satellite shown is now, and the Doppler-corrected frequencies", ApiSatNow);
            R("GET", "/api/satellites/track", "The satellite the radio is kept on, if any", (r, c) => ApiResponse.Json(ApiSatTrackState()));
            R("POST", "/api/satellites/track", "Put the radio on a satellite's pass and follow its shift: {\"satellite\", \"use\": \"voice\", \"aprs\" or \"other\"}", ApiSatTrack);
            R("DELETE", "/api/satellites/track", "Put the radio back where it was (Back)", ApiSatUntrack);
            R("POST", "/api/satellites/live", "Track Live on: the radio put on each listed pass as its satellite rises", (r, c) => ApiSatLive(true));
            R("DELETE", "/api/satellites/live", "Track Live off", (r, c) => ApiSatLive(false));
            R("POST", "/api/satellites/arm", "Arm the satellite the radio is on: two seconds of its arm tone", ApiSatArm);
            R("POST", "/api/satellites/beacon", "Send this station's place through the satellite the radio is on", ApiSatBeacon);
            R("GET", "/api/satellites/orbits", "The orbit data: how many satellites, when fetched, a fetch going", ApiSatOrbits);
            R("POST", "/api/satellites/orbits/fetch", "Fetch the orbit data from CelesTrak now (Update): no more than once in two hours", ApiSatFetch);

            // Settings
            R("GET", "/api/settings", "This program's settings", (r, c) => ApiResponse.Json(ApiSettings()));
            R("PUT", "/api/settings", "Change any of them", ApiPutSettings);
        }

        private ApiResponse ApiIndex(ApiRequest r, ApiCall call)
        {
            var list = new List<object>();
            foreach (ApiRoute route in apiRoutes)
            {
                list.Add(new JsonObject { { "method", route.Method }, { "path", route.Path }, { "about", route.About } });
            }
            list.Add(new JsonObject { { "method", "WEBSOCKET" }, { "path", "/api/events" }, { "about", "Events as they happen: status, packet, message, answer, detail, recording, picture, waterfall, crossband, channels, dmr. ?events= to choose" } });
            list.Add(new JsonObject { { "method", "WEBSOCKET" }, { "path", "/api/audio" }, { "about", "What the radio hears, 16-bit 8000 a second; send {\"ptt\": true, \"rate\": 48000} then 16-bit sound to talk" } });
            return ApiResponse.Json(new JsonObject
            {
                { "name", Program.Name },
                { "version", Program.Version },
                { "connected", Fresh() != null },
                { "endpoints", list },
            });
        }

        // ------------------------------------------------------------------
        // Status

        private JsonObject ApiStatus()
        {
            LinkSnapshot s = (worker != null) ? worker.Snapshot() : null;
            bool connected = s != null && s.State == LinkPhase.Connected && s.Radio != null;
            var link = new JsonObject
            {
                { "state", (s == null) ? "starting" : connected ? "connected" : "looking" },
                { "text", (s != null) ? s.StatusLine : "" },
                { "port", (s != null) ? s.PortName : null },
                { "packetsReceived", (s != null) ? s.PacketsReceived : 0 },
                { "framesSent", (s != null) ? s.FramesSent : 0 },
                { "waiting", (s != null) ? s.Waiting : 0 },
            };
            var o = new JsonObject
            {
                { "program", new JsonObject { { "name", Program.Name }, { "version", Program.Version } } },
                { "link", link },
                { "radio", connected ? ApiRadio(s) : null },
            };
            if (s != null)
            {
                o.Add("sound", new JsonObject
                {
                    { "listening", s.Listening },
                    { "flowing", s.SoundFlowing },
                    { "problem", s.SoundProblem ?? s.ListenRefusal },
                    { "recording", settings.Record },
                    { "recordingNow", s.RecordingNow },
                    { "heldNow", s.HeldNow },
                    { "save", s.Save.ToString().ToLowerInvariant() },
                    { "playing", (s.ClipKey == null) ? null : new JsonObject
                        {
                            { "file", s.ClipKey }, { "playing", s.ClipPlaying }, { "positionMs", s.ClipPositionMs }, { "lengthMs", s.ClipLengthMs }, { "problem", s.ClipProblem },
                        } },
                });
                o.Add("ptt", new JsonObject { { "held", s.TalkHeld }, { "onAir", s.TalkOnAir }, { "problem", s.TalkProblem }, { "byApi", apiPttUntil != 0 } });
                o.Add("picture", new JsonObject
                {
                    { "receiving", settings.PicturesReceive },
                    { "incoming", (s.PictureMode == null) ? null : new JsonObject { { "mode", s.PictureMode.Name }, { "rows", s.PictureRows }, { "height", s.PictureMode.Height } } },
                    { "sending", pictureSending },
                });
            }
            o.Add("waterfall", new JsonObject { { "running", waterRunning }, { "wanted", waterWanted } });
            o.Add("crossband", new JsonObject { { "running", crossRunning }, { "state", ApiCrossState() } });
            o.Add("dmrCall", (connected && s.DmrCall != null) ? ApiDmrCall(s.DmrCall) : null);
            o.Add("beacon", new JsonObject { { "everyMinutes", beaconEvery }, { "sending", beaconInFlight != null } });
            o.Add("unreadMessages", unread.Count);
            return o;
        }

        private static JsonObject ApiRadio(LinkSnapshot s)
        {
            RadioStatus r = s.Radio;
            RadioMeter m = s.Meter;
            var o = new JsonObject
            {
                { "model", (s.Identity != null) ? s.Identity.ModelName : null },
                { "firmware", r.Firmware },
                { "commit", (s.Identity != null) ? s.Identity.Commit : null },
                { "buildDate", (s.Identity != null) ? s.Identity.BuildDate : null },
                { "linkVersion", r.Version },
                { "call", r.Call },
                { "ssid", r.Ssid },
                { "callWithSsid", r.CallWithSsid },
                { "dmrId", (r.DmrId > 0) ? (object)r.DmrId : null },
                { "path", r.Path },
                { "vfo", r.IsVfo },
                { "zone", r.Zone },
                { "channel", r.Channel },
                { "channelShown", r.ChannelShown },
                { "channelName", r.ChannelName },
                { "frequencyHz", r.FrequencyHz },
                { "txHz", (r.TxHz != 0) ? r.TxHz : r.FrequencyHz },
                { "offsetHz", r.ShiftHz },
                { "mode", r.ModeText },
                { "rxTone", r.RxTone },
                { "txTone", r.TxTone },
                { "toneText", r.ToneText },
                { "toneScanning", r.ToneScanning },
                { "squelch", r.Squelch },
                { "slot", r.Slot },
                { "colourCode", r.ColourCode },
                { "talkGroup", (r.TalkGroup > 0) ? (object)r.TalkGroup : null },
                { "privateTo", (r.PrivateTo > 0) ? (object)r.PrivateTo : null },
                { "location", r.HasLocation ? new JsonObject { { "latitude", r.Latitude }, { "longitude", r.Longitude } } : null },
                { "packetsHeard", r.Heard },
                { "packetsGood", r.Good },
                { "packetsLost", r.Lost },
                { "watch", new JsonObject { { "channel", r.WatchChannel }, { "active", r.WatchOn }, { "scanOutput", (r.WatchScan & 1) != 0 }, { "scanInput", (r.WatchScan & 2) != 0 }, { "why", r.WatchScanWhy } } },
            };
            if (m != null)
            {
                o.Add("receiving", m.Receiving);
                o.Add("transmitting", m.Transmitting);
                o.Add("dbm", m.Dbm);
                o.Add("powerMilliwatts", m.PowerMilliwatts);
                o.Add("power", m.PowerText);
                o.Add("scan", (m.Scan == 0) ? "off" : (m.Scan == 2) ? "stopped" : "moving");
                if (m.HasTemperature)
                {
                    // The radio's own reading at this moment, not the steadied figure of the panel.
                    o.Add("temperatureC", m.Tenths / 10.0);
                    o.Add("hot", m.Tenths > RadioHeat.HotTenths);
                }
            }
            return o;
        }

        // Twenty-five times a second (OnLights): requests watching the link,
        // PTT's own time limit, and the status for those listening, when it changed.
        private void ApiTick(LinkSnapshot s)
        {
            if (apiBridge == null)
            {
                return;
            }
            if (apiPttUntil != 0 && Clock.Now >= apiPttUntil)
            {
                apiPttUntil = 0;
                worker?.TalkRelease();
                AddDetail("API: PTT let go: the time asked for is over.");
            }
            if (apiPttUntil != 0 && s != null && !s.TalkHeld && s.TalkPresses >= talkPressesAsked)
            {
                apiPttUntil = 0; // it ended by itself, or the radio refused
            }
            foreach (ApiAudioClient c in apiAudioClients)
            {
                // A program that pressed PTT and stopped sending sound, or held it too long: let go,
                // so that the radio is not left on the air.
                string why = null;
                if (c.Source != null && Clock.Now - Interlocked.Read(ref c.LastSoundAt) > ApiStreamQuietMs)
                {
                    why = "No sound came for " + (ApiStreamQuietMs / 1000).ToString(CultureInfo.InvariantCulture) + " seconds.";
                }
                else if (c.Source != null && Clock.Now - c.PressedClock > ApiPttMostSeconds * 1000L)
                {
                    why = "PTT was held " + (ApiPttMostSeconds / 60).ToString(CultureInfo.InvariantCulture) + " minutes, the most the API allows.";
                }
                if (why != null)
                {
                    ApiStreamRelease(c);
                    c.Socket.Send(Json.Write(new JsonObject { { "ptt", "off" }, { "problem", why } }));
                    AddDetail("API: PTT let go: " + why);
                    continue;
                }
                if (c.Source == null || s == null || s.TalkPresses <= c.PressedAt)
                {
                    continue;
                }
                if (s.TalkOnAir && !c.SaidOnAir)
                {
                    c.SaidOnAir = true;
                    c.Socket.Send(Json.Write(new JsonObject { { "ptt", "on air" } }));
                }
                else if (!s.TalkHeld)
                {
                    c.Source = null;
                    c.Socket.Send(Json.Write(new JsonObject { { "ptt", "off" }, { "problem", s.TalkProblem } }));
                }
            }
            if (apiEventSockets.Count == 0)
            {
                return;
            }
            long now = Clock.Now;
            if (now - apiLastStatusAt < ApiStatusEveryMs)
            {
                return;
            }
            JsonObject status = ApiStatus();
            string text = Json.Write(status);
            if (text != apiLastStatus)
            {
                apiLastStatus = text;
                apiLastStatusAt = now;
                ApiEvent("status", () => status);
            }
        }

        // An event for those listening on /api/events.
        private void ApiEvent(string name, Func<object> data)
        {
            if (apiEventSockets.Count == 0)
            {
                return;
            }
            string text = null;
            for (int i = apiEventSockets.Count - 1; i >= 0; i--)
            {
                ApiSocket socket = apiEventSockets[i];
                if (!socket.IsOpen)
                {
                    apiEventSockets.RemoveAt(i);
                    continue;
                }
                var wanted = socket.Tag as HashSet<string>;
                if (wanted != null && !wanted.Contains(name))
                {
                    continue;
                }
                if (text == null)
                {
                    text = Json.Write(new JsonObject { { "event", name }, { "time", DateTime.UtcNow }, { "data", data() } });
                }
                socket.Send(text);
            }
        }

        private void ApiDetail(string text, DateTime whenLocal)
        {
            ApiEvent("detail", () => new JsonObject { { "text", text }, { "time", whenLocal.ToUniversalTime() } });
        }

        private void ApiPacketHeard(Ax25Frame frame)
        {
            if (apiEventSockets.Count == 0)
            {
                return;
            }
            IList<PacketRecord> all = stations.Packets;
            PacketRecord p = (all.Count > 0 && ReferenceEquals(all[all.Count - 1].Frame, frame)) ? all[all.Count - 1] : null;
            if (p == null)
            {
                return;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            HeardStation st = stations.Find(p.From);
            ApiEvent("packet", () => new JsonObject { { "packet", ApiPacket(p) }, { "station", (st != null) ? ApiStation(st, lat, lon) : null } });
        }

        private void ApiPictureSaved(string file)
        {
            ApiEvent("picture", () => ApiPicture(ParsePictureName(Path.Combine(picturesFolder, file))));
        }

        // Each finished line of the band scan, as dBm from the range's first frequency.
        private void ApiSweepLine()
        {
            if (waterBoard == null || apiEventSockets.Count == 0)
            {
                return;
            }
            if (waterBoard.LinesDone <= apiSweepLines)
            {
                if (waterBoard.LinesDone < apiSweepLines)
                {
                    apiSweepLines = waterBoard.LinesDone;   // a new scan
                }
                return;
            }
            apiSweepLines = waterBoard.LinesDone;
            byte[] line = waterBoard.Line(0);
            SweepPlan plan = waterBoard.Plan;
            if (line == null || plan == null)
            {
                return;
            }
            ApiEvent("waterfall", () => new JsonObject { { "fromHz", plan.LoHz }, { "stepHz", SweepPlan.StepHz }, { "dbm", ApiLevels(line) } });
        }

        private static List<object> ApiLevels(byte[] levels)
        {
            var list = new List<object>(levels.Length);
            foreach (byte b in levels)
            {
                list.Add((b == 0) ? null : (object)SweepFrame.Dbm(b));
            }
            return list;
        }

        private ApiResponse ApiDetails(ApiRequest r, ApiCall call)
        {
            int limit = ApiLimit(r, 500, MaxDetailLines + 500);
            int from = Math.Max(0, detailLines.Count - limit);
            return ApiResponse.Json(new JsonObject
            {
                { "summary", summaryText },
                { "lines", detailLines.GetRange(from, detailLines.Count - from) },
            });
        }

        // ------------------------------------------------------------------
        // The radio

        private ApiResponse ApiSelect(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsChannels)
            {
                return ApiNeedsFirmware(Connection.FirmwareNeeded);
            }
            if (!b.Has("channel"))
            {
                return ApiBad("Say which channel: {\"channel\": its number or name}.");
            }
            RadioZone z;
            List<RadioChannel> list;
            ApiResponse waiting = ApiZoneList(call, b["zone"], now.Radio, out z, out list);
            if (z == null)
            {
                return waiting;
            }
            RadioChannel c = ApiFindChannel(list, b["channel"]);
            if (c == null)
            {
                return ApiResponse.Error(404, "The zone " + z.Name + " has no channel " + Convert.ToString(b["channel"], CultureInfo.InvariantCulture) + ".");
            }
            bool scanning = now.Meter != null && now.Meter.Scanning;
            if (!scanning && !now.Radio.IsVfo && now.Radio.Channel == c.Number && now.Radio.Zone == z.Number)
            {
                return ApiOk(new JsonObject { { "already", true } });
            }
            SwitchTo(z, c, false);
            return ApiAsked(call, "SELECT", z.Number.ToString(CultureInfo.InvariantCulture) + "/" + c.Number.ToString(CultureInfo.InvariantCulture));
        }

        // The zone asked for (a number, a name, or null for the radio's own,
        // else All Channels) and its channels; when either is still to be read
        // from the radio, it is asked for, and z is null with the request
        // waiting on it (or the answer to give, when there is no such zone).
        private ApiResponse ApiZoneList(ApiCall call, object asked, RadioStatus radio, out RadioZone z, out List<RadioChannel> list)
        {
            z = null;
            list = null;
            if (zones == null)
            {
                EnsureChannels();
                return ApiAfterList(call, "ZONES", null);
            }
            if (zones.Count == 0)
            {
                return ApiResponse.Error(404, "The radio has no zones.");
            }
            RadioZone found;
            if (asked == null)
            {
                found = ((radio != null) ? zones.Find(x => x.Number == radio.Zone) : null) ?? zones[zones.Count - 1];
            }
            else
            {
                found = ApiFindZone(asked);
                if (found == null)
                {
                    return ApiResponse.Error(404, "The radio has no zone " + Convert.ToString(asked, CultureInfo.InvariantCulture) + ".");
                }
            }
            if (!channelsOf.TryGetValue(found.Number, out list))
            {
                worker.RequestChannels(found.Number);
                return ApiAfterList(call, "CHANNELS", found.Number.ToString(CultureInfo.InvariantCulture));
            }
            z = found;
            return null;
        }

        private RadioZone ApiFindZone(object asked)
        {
            if (zones == null)
            {
                return null;
            }
            if (asked is long)
            {
                return zones.Find(x => x.Number == (long)asked);
            }
            string name = asked as string;
            if (name == null)
            {
                return null;
            }
            int n;
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out n))
            {
                RadioZone byNumber = zones.Find(x => x.Number == n);
                if (byNumber != null)
                {
                    return byNumber;
                }
            }
            return zones.Find(x => string.Equals(x.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static RadioChannel ApiFindChannel(List<RadioChannel> list, object asked)
        {
            if (asked is long)
            {
                return list.Find(x => x.Number == (long)asked);
            }
            string name = asked as string;
            if (name == null)
            {
                return null;
            }
            int n;
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out n))
            {
                RadioChannel byNumber = list.Find(x => x.Number == n);
                if (byNumber != null)
                {
                    return byNumber;
                }
            }
            return list.Find(x => string.Equals(x.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private ApiResponse ApiStep(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string way = b.Text("direction");
            if (way != "up" && way != "down")
            {
                return ApiBad("{\"direction\": \"up\"} or {\"direction\": \"down\"}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (zones == null)
            {
                EnsureChannels();
                return ApiAfterList(call, "ZONES", null);
            }
            OnStepAsked(way == "up");
            return ApiAsked(call, "SELECT");
        }

        private ApiResponse ApiScan(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string what = b.Text("action");
            if (what != Connection.ScanStart && what != Connection.ScanStop && what != Connection.ScanNuisance && what != Connection.ScanContinue)
            {
                return ApiBad("{\"action\": \"start\", \"stop\", \"nuisance\" or \"continue\"}.");
            }
            if (ApiConnected(out bad) == null)
            {
                return bad;
            }
            OnScanAsked(what);
            return ApiAsked(call, "SCAN:" + what);
        }

        private ApiResponse ApiMode(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string mode = RadioSettings.ModeWord((b.Text("mode") ?? "").ToUpperInvariant()); // FM, as 1.16 took it, is FMW
            if (!RadioSettings.IsMode(mode))
            {
                return ApiBad("{\"mode\": \"FMW\", \"FMN\" or \"DMR\"}.");
            }
            if (ApiConnected(out bad) == null)
            {
                return bad;
            }
            AskMode(mode, false);
            return ApiAsked(call, "SET:" + Connection.SetMode);
        }

        private ApiResponse ApiPower(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            int mw;
            if (!b.TryInt("milliwatts", out mw, ref problem) || Array.IndexOf(RadioSettings.PowerLevels, mw) < 0)
            {
                return ApiBad("{\"milliwatts\": one of " + string.Join(", ", Array.ConvertAll(RadioSettings.PowerLevels, x => x.ToString(CultureInfo.InvariantCulture))) + "}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!CanSet(now, false, "the power"))
            {
                return ApiAsked(call, "SET:" + Connection.SetPower);
            }
            if (now.Meter != null && now.Meter.Scanning)
            {
                return ApiResponse.Error(409, WhyNot("scanning", "", ""));
            }
            powerAsked.Set(mw);
            worker.Power(mw);
            return ApiAsked(call, "SET:" + Connection.SetPower);
        }

        private ApiResponse ApiSquelch(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            int sq;
            if (!b.TryInt("squelch", out sq, ref problem) || sq < RadioSettings.SquelchMin || sq > RadioSettings.SquelchMax)
            {
                return ApiBad("{\"squelch\": " + RadioSettings.SquelchMin.ToString(CultureInfo.InvariantCulture) + " (open) to " + RadioSettings.SquelchMax.ToString(CultureInfo.InvariantCulture) + "}.");
            }
            if (ApiConnected(out bad) == null)
            {
                return bad;
            }
            AskSquelch(sq);
            return ApiAsked(call, "SET:" + Connection.SetSquelch);
        }

        private ApiResponse ApiSlot(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            int slot;
            if (!b.TryInt("slot", out slot, ref problem) || (slot != 1 && slot != 2))
            {
                return ApiBad("{\"slot\": 1 or 2}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (now.Radio.Slot == 0)
            {
                return ApiResponse.Error(409, "The time slot is for DMR. The radio is on FM.");
            }
            AskSlot(slot, false);
            return ApiAsked(call, "SET:" + Connection.SetSlot);
        }

        private ApiResponse ApiColourCode(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            int cc;
            if (!b.TryInt("colourCode", out cc, ref problem) || cc < 0 || cc > 15)
            {
                return ApiBad("{\"colourCode\": 0 to 15}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!CanSet(now, false, "the colour code"))
            {
                return ApiAsked(call, "SET:" + Connection.SetColourCode);
            }
            if (now.Radio.ColourCode < 0)
            {
                return ApiResponse.Error(409, "The colour code is for DMR. The radio is on FM.");
            }
            if (now.Meter != null && now.Meter.Scanning)
            {
                return ApiResponse.Error(409, WhyNot("scanning", "", ""));
            }
            colourAsked.Set(cc);
            worker.ColourCode(cc);
            return ApiAsked(call, "SET:" + Connection.SetColourCode);
        }

        // As TuneToTyped, with the frequency, mode and squelch given.
        private ApiResponse ApiFrequency(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            long hz;
            double mhz;
            if (b.Has("hz"))
            {
                b.TryLong("hz", out hz, ref problem);
            }
            else if (b.TryDouble("mhz", out mhz, ref problem))
            {
                hz = (long)Math.Round(mhz * 1000000);
            }
            else
            {
                hz = 0;
            }
            if (problem != null || hz <= 0 || hz > int.MaxValue)
            {
                return ApiBad(problem ?? "{\"hz\": 146520000} or {\"mhz\": 146.52}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!CanSet(now, false, "the frequency"))
            {
                return ApiAsked(call, "SET:" + Connection.SetTune);
            }
            string mode = b.Has("mode") ? RadioSettings.ModeWord((b.Text("mode") ?? "").ToUpperInvariant()) : modeAsked.From(now.Radio.ModeText);
            if (!RadioSettings.IsMode(mode))
            {
                if (b.Has("mode"))
                {
                    return ApiBad("{\"mode\": \"FMW\", \"FMN\" or \"DMR\"}.");
                }
                mode = RadioSettings.Modes[0];
            }
            int squelch = SquelchForTune(now.Radio, mode);
            if (b.Has("squelch") && (!b.TryInt("squelch", out squelch, ref problem) || squelch < RadioSettings.SquelchMin || squelch > RadioSettings.SquelchMax))
            {
                return ApiBad("{\"squelch\": 1 (open) to 21}.");
            }
            if (mode == "DMR" || !now.Radio.HasSquelch)
            {
                squelch = 0;
            }
            tuneFromBand = false;
            long txHz;
            string txTone, rxTone;
            VfoExtras(now.Radio, hz, out txHz, out txTone, out rxTone);
            tuneOkWords = NoteVfoTune(now.Radio, hz, txHz, txTone, rxTone);
            SayOutcome("Tuning the radio to " + RadioSettings.FrequencyText(hz) + " MHz...", Tone.Grey);
            AddDetail("API: asking the radio to tune its VFO to " + RadioSettings.FrequencyText(hz) + " MHz, " + mode +
                      ((txHz != 0) ? ", transmitting on " + RadioSettings.FrequencyText(txHz) + " MHz" : "") + ".");
            worker.Tune(hz, mode, squelch, txHz, txTone, rxTone);
            UpdateTuneCard();
            string words = tuneOkWords;
            return ApiAsked(call, "SET:" + Connection.SetTune, hz.ToString(CultureInfo.InvariantCulture),
                result => (result == "ok") ? ApiResponse.Json(new JsonObject { { "ok", true }, { "said", words } })
                        : (result == "out of band") ? ApiResponse.Error(409, "The radio cannot tune to " + RadioSettings.FrequencyText(hz) + " MHz. It tunes from 127 to 178 MHz and from 380 to 564 MHz.")
                        : ApiRadioAnswer(result, ""));
        }

        private ApiResponse ApiOffset(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            RadioStatus radio = now.Radio;
            string problem = null;
            long shift = shiftAsked.From(radio.ShiftHz);
            if (b.Has("offsetHz") && !b.TryLong("offsetHz", out shift, ref problem))
            {
                return ApiBad(problem);
            }
            string[] tones = TonesNow(radio);
            string tone = tones[0];
            bool squelch = tones.Length > 1 && tones[1] != "0";
            if (b.Has("tone"))
            {
                string typed = (b["tone"] == null) ? "0" : Convert.ToString(b["tone"], CultureInfo.InvariantCulture);
                if (typed.Trim().Length == 0 || typed.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    typed = "0";
                }
                if (typed != "0" && !NewChannel.TryParseTone(typed, out tone))
                {
                    return ApiBad("\"" + typed + "\" is not a tone. Nearest: " + NewChannel.NearestTones(typed) + ".");
                }
                if (typed == "0")
                {
                    tone = "0";
                }
            }
            if (b.Has("toneSquelch") && !b.TryBool("toneSquelch", out squelch, ref problem))
            {
                return ApiBad(problem);
            }
            if (VfoSettable(now))
            {
                AskShiftAndTone(shift, tone, squelch);
                return ApiAsked(call, "SET:" + Connection.SetTune);
            }
            RadioChannel c = ChannelSettable(now);
            if (c != null)
            {
                AskChannelShiftAndTone(c, shift, tone, squelch);
                return ApiAsked(call, "SET:" + Connection.SetEditChannel);
            }
            if (!radio.IsVfo && radio.KnowsNew && zones == null)
            {
                EnsureChannels();
                return ApiAfterList(call, "ZONES", null);
            }
            SayVfoOnly(now);
            return ApiAsked(call, "SET:" + Connection.SetTune);
        }

        private ApiResponse ApiToneScan(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            bool input = false;
            if (b.Has("input") && !b.TryBool("input", out input, ref problem))
            {
                return ApiBad(problem);
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            RadioStatus radio = now.Radio;
            if (!radio.KnowsVfoSettings)
            {
                return ApiNeedsFirmware(Connection.FirmwareForToneScan);
            }
            if (!radio.IsFm)
            {
                return ApiResponse.Error(409, "The radio is on DMR. A tone scan is for FM.");
            }
            if (radio.ToneScanning)
            {
                return ApiResponse.Error(409, "The radio is scanning for a tone already. {\"action\": \"stop\"} on /api/radio/scan ends it.");
            }
            long inputHz = 0;
            if (input)
            {
                if (!radio.KnowsInputScan)
                {
                    return ApiNeedsFirmware(Connection.FirmwareForSweep);
                }
                if (radio.TxHz == 0 || radio.TxHz == radio.FrequencyHz)
                {
                    return ApiResponse.Error(409, "There is no offset: the input is the frequency the radio is on.");
                }
                inputHz = radio.TxHz;
            }
            string why = AskToneScan(false, inputHz);
            if (why != null)
            {
                return ApiResponse.Error(409, why);
            }
            return ApiAsked(call, "SCAN:" + Connection.ScanTone);
        }

        private ApiResponse ApiSsid(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            int ssid;
            if (!b.TryInt("ssid", out ssid, ref problem) || ssid < 0 || ssid > 15)
            {
                return ApiBad("{\"ssid\": 0 (none) to 15}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsSsid)
            {
                return ApiNeedsFirmware(Connection.FirmwareForSsid);
            }
            AskSsid(ssid);
            return ApiAsked(call, "SET:" + Connection.SetSsid, null,
                result => (result == "ok") ? ApiResponse.Json(new JsonObject { { "ok", true } })
                        : ApiResponse.Error(409, (result == "write failed") ? "The radio could not write its APRS settings. Try again."
                                                 : WhyNot(result, "The radio is not connected.", "The radio did not change the SSID: ")));
        }

        private ApiResponse ApiCallsign(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem;
            string wanted = RadioStatus.CleanCallsign(b.Text("callsign"), out problem);
            if (wanted == null)
            {
                return ApiBad("{\"callsign\"}: 3 to 6 letters and digits, without an SSID.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsOwnIds)
            {
                return ApiNeedsFirmware(Connection.FirmwareForOwnIds);
            }
            AskCallsign(wanted);
            return ApiAsked(call, "SET:" + Connection.SetCallsign, null,
                result => (result == "ok") ? ApiResponse.Json(new JsonObject { { "ok", true } }) : ApiResponse.Error(409, WhyNotStation(result, "callsign")));
        }

        private ApiResponse ApiDmrId(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            int id;
            if (!b.TryInt("dmrId", out id, ref problem) || id < 1 || id > DmrTalker.MaxId)
            {
                return ApiBad("{\"dmrId\": 1 to 16777215}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsOwnIds)
            {
                return ApiNeedsFirmware(Connection.FirmwareForOwnIds);
            }
            AskDmrId(id);
            return ApiAsked(call, "SET:" + Connection.SetDmrId, null,
                result => (result == "ok") ? ApiResponse.Json(new JsonObject { { "ok", true } }) : ApiResponse.Error(409, WhyNotStation(result, "DMR ID")));
        }

        // ------------------------------------------------------------------
        // Channels

        private ApiResponse ApiZones(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            LinkSnapshot now = ApiConnected(out bad);
            if (zones == null)
            {
                if (now == null)
                {
                    return bad;
                }
                if (!now.Radio.KnowsChannels)
                {
                    return ApiNeedsFirmware(Connection.FirmwareNeeded);
                }
                EnsureChannels();
                return ApiAfterList(call, "ZONES", null);
            }
            var list = new List<object>();
            for (int i = 0; i < zones.Count; i++)
            {
                list.Add(new JsonObject { { "number", zones[i].Number }, { "name", zones[i].Name }, { "allChannels", i == zones.Count - 1 } });
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiZoneChannels(ApiRequest r, ApiCall call)
        {
            return ApiZoneChannelsOf(r, call, r.Param("zone"));
        }

        private ApiResponse ApiZoneChannelsOf(ApiRequest r, ApiCall call, string zone)
        {
            ApiResponse bad;
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null && zones == null)
            {
                return bad;
            }
            if (zones == null)
            {
                EnsureChannels();
                return ApiAfterList(call, "ZONES", null);
            }
            object asked = zone;
            if (zone == null && zones.Count > 0)
            {
                asked = (long)zones[zones.Count - 1].Number;
            }
            RadioZone z;
            List<RadioChannel> list;
            ApiResponse waiting = ApiZoneList(call, asked, (now != null) ? now.Radio : null, out z, out list);
            if (z == null)
            {
                return waiting;
            }
            var rows = new List<object>();
            foreach (RadioChannel c in list)
            {
                rows.Add(ApiChannelJson(c));
            }
            return ApiResponse.Json(rows);
        }

        private static JsonObject ApiChannelJson(RadioChannel c)
        {
            return new JsonObject
            {
                { "number", c.Number },
                { "zone", c.Zone },
                { "position", c.Position },
                { "name", c.Name },
                { "rxHz", c.RxHz },
                { "txHz", c.TxHz },
                { "offsetHz", c.TxHz - c.RxHz },
                { "mode", c.ModeText },
                { "rxOnly", c.RxOnly },
                { "aprs", c.HasAprs },
                { "skip", c.Skip },
                { "power", c.HasPower ? c.Power : null },
                { "rxTone", c.HasDetails ? c.RxTone : null },
                { "txTone", c.HasDetails ? c.TxTone : null },
                { "toneText", c.ToneText },
                { "colourCode", c.HasDetails && !c.IsFm ? (object)c.ColourCode : null },
                { "slot", c.HasDetails && !c.IsFm ? (object)c.Slot : null },
                { "talkGroup", c.HasDetails && !c.IsFm ? (object)c.TalkGroup : null },
                { "tgList", c.HasDetails && !c.IsFm ? (object)c.TgList : null },
            };
        }

        // A channel by its number in the codeplug; All Channels read first when it has not been.
        private RadioChannel ApiChannelByNumber(ApiRequest r, ApiCall call, out ApiResponse answer)
        {
            answer = null;
            int number;
            if (!int.TryParse(r.Param("number"), NumberStyles.None, CultureInfo.InvariantCulture, out number))
            {
                answer = ApiResponse.Error(404, "A channel is named by its number in the codeplug, 1 to 1024.");
                return null;
            }
            RadioChannel c = FindChannel(number);
            if (c != null)
            {
                return c;
            }
            ApiResponse bad;
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                answer = bad;
                return null;
            }
            if (zones == null)
            {
                EnsureChannels();
                answer = ApiAfterList(call, "ZONES", null);
                return null;
            }
            int all = AllChannelsZone();
            if (all != int.MinValue && !channelsOf.ContainsKey(all))
            {
                worker.RequestChannels(all);
                answer = ApiAfterList(call, "CHANNELS", all.ToString(CultureInfo.InvariantCulture));
                return null;
            }
            answer = ApiResponse.Error(404, "The radio has no channel " + number.ToString(CultureInfo.InvariantCulture) + ".");
            return null;
        }

        private ApiResponse ApiChannel(ApiRequest r, ApiCall call)
        {
            ApiResponse answer;
            RadioChannel c = ApiChannelByNumber(r, call, out answer);
            return (c == null) ? answer : ApiResponse.Json(ApiChannelJson(c));
        }

        private ApiResponse ApiNewZone(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string name = NewChannel.CleanName(b.Text("name") ?? "");
            if (name.Length == 0)
            {
                return ApiBad("{\"name\": up to " + NewChannel.MaxName.ToString(CultureInfo.InvariantCulture) + " characters}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsNew)
            {
                return ApiNeedsFirmware(Connection.FirmwareForNew);
            }
            if (zones != null && zones.Exists(z => string.Equals(z.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            {
                return ApiResponse.Error(409, "The radio has a zone called " + name + " already.");
            }
            AddDetail("API: asking the radio to add the zone " + name + ".");
            worker.NewZone(name);
            return ApiAsked(call, "SET:" + Connection.SetNewZone, null, result => ApiWritten(result, 201));
        }

        // A zone, a channel or a TG list written: the lists read again, so that the pages show it.
        private ApiResponse ApiWritten(string result, int status = 200)
        {
            if (result != "ok")
            {
                return ApiResponse.Error(409, ChannelWriteRefusal(result), new JsonObject { { "radio", result } });
            }
            ReadChannelsAgain(null);
            return ApiResponse.Json(new JsonObject { { "ok", true } }, status);
        }

        private ApiResponse ApiNewChannel(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsNew)
            {
                return ApiNeedsFirmware(Connection.FirmwareForNew);
            }
            if (zones == null)
            {
                EnsureChannels();
                return ApiAfterList(call, "ZONES", null);
            }
            var ch = new NewChannel { Zone = AllChannelsZone() };
            if (b.Has("zone"))
            {
                RadioZone z = ApiFindZone(b["zone"]);
                if (z == null)
                {
                    return ApiResponse.Error(404, "The radio has no zone " + Convert.ToString(b["zone"], CultureInfo.InvariantCulture) + ".");
                }
                ch.Zone = z.Number;
            }
            string problem = ApiChannelFields(b, ch, true);
            if (problem != null)
            {
                return ApiBad(problem);
            }
            if (ch.RxOnly.HasValue && !now.Radio.KnowsChannelRxOnly)
            {
                return ApiNeedsFirmware(Connection.FirmwareForRxOnly);
            }
            AddDetail("API: asking the radio to add the channel " + ch.Name + ".");
            worker.AddChannel(ch);
            return ApiAsked(call, "SET:" + Connection.SetNewChannel, null, result => ApiWritten(result, 201));
        }

        private ApiResponse ApiEditChannel(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            ApiResponse answer;
            RadioChannel c = ApiChannelByNumber(r, call, out answer);
            if (c == null)
            {
                return answer;
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsNew)
            {
                return ApiNeedsFirmware(Connection.FirmwareForNew);
            }
            if (!c.HasDetails)
            {
                return ApiResponse.Error(409, "The radio's firmware does not say enough of a channel to write it again.");
            }
            var ch = new NewChannel
            {
                Number = c.Number,
                Name = c.Name,
                RxHz = c.RxHz,
                TxHz = c.TxHz,
                Mode = c.ModeText,
                RxTone = c.RxTone,
                TxTone = c.TxTone,
                ColourCode = c.ColourCode,
                Slot = c.Slot,
                TalkGroup = c.TalkGroup,
                TgList = c.TgList,
            };
            string problem = ApiChannelFields(b, ch, false);
            if (problem != null)
            {
                return ApiBad(problem);
            }
            if (ch.RxOnly.HasValue && !now.Radio.KnowsChannelRxOnly)
            {
                return ApiNeedsFirmware(Connection.FirmwareForRxOnly);
            }
            AddDetail("API: asking the radio to save " + ch.Name + ".");
            worker.EditChannel(ch);
            return ApiAsked(call, "SET:" + Connection.SetEditChannel, null, result => ApiWritten(result));
        }

        // The fields given, into the channel; null, or what is wrong.
        private static string ApiChannelFields(JsonObject b, NewChannel ch, bool isNew)
        {
            string problem = null;
            if (b.Has("name"))
            {
                ch.Name = NewChannel.CleanName(b.Text("name") ?? "");
            }
            long hz;
            if (b.TryLong("rxHz", out hz, ref problem))
            {
                long was = ch.RxHz;
                ch.RxHz = hz;
                if (!b.Has("txHz") && !b.Has("offsetHz"))
                {
                    ch.TxHz = (isNew || was == 0) ? hz : hz + (ch.TxHz - was);   // the same offset
                }
            }
            if (b.TryLong("txHz", out hz, ref problem))
            {
                ch.TxHz = hz;
            }
            long offset;
            if (b.TryLong("offsetHz", out offset, ref problem))
            {
                ch.TxHz = ch.RxHz + offset;
            }
            if (b.Has("mode"))
            {
                string mode = RadioSettings.ModeWord((b.Text("mode") ?? "").ToUpperInvariant());
                if (!RadioSettings.IsMode(mode))
                {
                    return "\"mode\" must be FMW, FMN or DMR.";
                }
                ch.Mode = mode;
            }
            foreach (string field in new[] { "rxTone", "txTone" })
            {
                if (!b.Has(field))
                {
                    continue;
                }
                string typed = (b[field] == null) ? "0" : Convert.ToString(b[field], CultureInfo.InvariantCulture).Trim();
                string tone = "0";
                if (typed.Length > 0 && typed != "0" && !typed.Equals("none", StringComparison.OrdinalIgnoreCase) && !NewChannel.TryParseTone(typed, out tone))
                {
                    return "\"" + typed + "\" is not a tone. Nearest: " + NewChannel.NearestTones(typed) + ".";
                }
                if (field == "rxTone")
                {
                    ch.RxTone = tone;
                }
                else
                {
                    ch.TxTone = tone;
                }
            }
            int n;
            if (b.TryInt("colourCode", out n, ref problem))
            {
                ch.ColourCode = n;
            }
            if (b.TryInt("slot", out n, ref problem))
            {
                ch.Slot = n;
            }
            if (b.TryInt("talkGroup", out n, ref problem))
            {
                ch.TalkGroup = n;
            }
            if (b.TryInt("tgList", out n, ref problem))
            {
                ch.TgList = n;
            }
            if (b.Has("power"))
            {
                object p = b["power"];
                if (p is long)
                {
                    ch.Power = ((long)p).ToString(CultureInfo.InvariantCulture);
                }
                else if (p is string && ((string)p == "radio" || (string)p == "+W-"))
                {
                    ch.Power = (string)p;
                }
                else
                {
                    return "\"power\" must be milliwatts, \"radio\" (the radio's own setting) or \"+W-\".";
                }
            }
            bool rxOnly;
            if (b.TryBool("rxOnly", out rxOnly, ref problem))
            {
                ch.RxOnly = rxOnly;
            }
            return problem ?? ch.Problem();
        }

        private ApiResponse ApiSkip(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            bool skip;
            if (!b.TryBool("skip", out skip, ref problem))
            {
                return ApiBad(problem ?? "{\"skip\": true or false}.");
            }
            ApiResponse answer;
            RadioChannel c = ApiChannelByNumber(r, call, out answer);
            if (c == null)
            {
                return answer;
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsSkip)
            {
                return ApiNeedsFirmware(Connection.FirmwareForSkip);
            }
            c.Skip = skip;
            MarkSkip(c.Number, skip);
            AddDetail("API: asking the radio to " + (skip ? "leave " + c.Name + " out of its scan." : "scan " + c.Name + " again."));
            worker.Skip(c.Number, skip);
            return ApiAsked(call, "SET:" + Connection.SetSkip, c.Number.ToString(CultureInfo.InvariantCulture) + (skip ? " on" : " off"));
        }

        // A channel deleted, put in a zone or taken out of one; a zone renamed
        // or deleted (link version 23). The zone by its number or its name,
        // never All Channels. Each is answered when the radio has answered.
        private List<RadioZone> apiZonesOf;           // the zones of a channel, as the radio last listed them
        private int apiZonesOfChannel;                // and the channel they are of

        private LinkSnapshot ApiZoneEditor(out ApiResponse bad)
        {
            LinkSnapshot now = ApiConnected(out bad);
            if (now != null && !now.Radio.KnowsZoneEdit)
            {
                bad = ApiNeedsFirmware(Connection.FirmwareForZoneEdit);
                return null;
            }
            return now;
        }

        // The zone a request names, not All Channels; null, and the answer, when there is none.
        private RadioZone ApiRealZone(ApiRequest r, ApiCall call, out ApiResponse answer)
        {
            answer = null;
            if (zones == null)
            {
                EnsureChannels();
                answer = ApiAfterList(call, "ZONES", null);
                return null;
            }
            RadioZone z = ApiFindZone(r.Param("zone"));
            if (z == null)
            {
                answer = ApiResponse.Error(404, "The radio has no zone " + r.Param("zone") + ".");
                return null;
            }
            if (z.Number == AllChannelsZone())
            {
                answer = ApiResponse.Error(409, "All Channels is the radio's own list of every channel: it is not a zone to change.");
                return null;
            }
            return z;
        }

        private ApiResponse ApiZoneWritten(string result)
        {
            switch (result)
            {
                case "zone full":
                    return ApiResponse.Error(409, "That zone is full.", new JsonObject { { "radio", result } });
                case "no such zone":
                    return ApiResponse.Error(409, "The radio does not have that zone any more.", new JsonObject { { "radio", result } });
                case "name exists":
                    return ApiResponse.Error(409, "The radio has a zone of that name already.", new JsonObject { { "radio", result } });
                case "last channel":
                    return ApiResponse.Error(409, "It is the radio's only channel, and the radio keeps one.", new JsonObject { { "radio", result } });
                case "sending":
                    return ApiResponse.Error(409, "The radio is sending a packet. Try again in a moment.", new JsonObject { { "radio", result } });
                default:
                    return ApiWritten(result);
            }
        }

        private ApiResponse ApiDeleteChannel(ApiRequest r, ApiCall call)
        {
            ApiResponse answer;
            RadioChannel c = ApiChannelByNumber(r, call, out answer);
            if (c == null)
            {
                return answer;
            }
            if (ApiZoneEditor(out answer) == null)
            {
                return answer;
            }
            AddDetail("API: asking the radio to delete the channel " + c.Name + ".");
            deleteAsked = c.Name;
            worker.DeleteChannel(c.Number);
            return ApiAsked(call, "SET:" + Connection.SetDeleteChannel, c.Number.ToString(CultureInfo.InvariantCulture), ApiZoneWritten);
        }

        private ApiResponse ApiChannelZones(ApiRequest r, ApiCall call)
        {
            ApiResponse answer;
            RadioChannel c = ApiChannelByNumber(r, call, out answer);
            if (c == null)
            {
                return answer;
            }
            if (ApiZoneEditor(out answer) == null)
            {
                return answer;
            }
            worker.RequestZonesOf(c.Number);
            var w = new ApiWait { What = "ZONESOF", Value = c.Number.ToString(CultureInfo.InvariantCulture), Ms = ApiListWaitMs };
            w.Answer = result =>
            {
                if (result != "ok" || apiZonesOf == null || apiZonesOfChannel != c.Number)
                {
                    return ApiResponse.Error(503, "The radio did not send the channel's zones. Try again.");
                }
                var list = new List<object>();
                foreach (RadioZone z in apiZonesOf)
                {
                    list.Add(new JsonObject { { "number", z.Number }, { "name", z.Name } });
                }
                return ApiResponse.Json(list);
            };
            call.Wait = w;
            apiWaits.Add(w);
            return null;
        }

        private ApiResponse ApiZoneChannel(ApiRequest r, ApiCall call, bool add)
        {
            ApiResponse answer;
            RadioChannel c = ApiChannelByNumber(r, call, out answer);
            if (c == null)
            {
                return answer;
            }
            RadioZone z = ApiRealZone(r, call, out answer);
            if (z == null)
            {
                return answer;
            }
            if (ApiZoneEditor(out answer) == null)
            {
                return answer;
            }
            AddDetail("API: asking the radio to " + (add ? "put " + c.Name + " in " : "take " + c.Name + " out of ") + z.Name + ".");
            worker.ZoneChannel(z.Number, c.Number, add);
            return ApiAsked(call, "SET:" + (add ? Connection.SetZoneAdd : Connection.SetZoneDrop),
                            z.Number.ToString(CultureInfo.InvariantCulture) + " " + c.Number.ToString(CultureInfo.InvariantCulture), ApiZoneWritten);
        }

        private ApiResponse ApiRenameZone(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string name = NewChannel.CleanName(b.Text("name") ?? "");
            if (name.Length == 0)
            {
                return ApiBad("{\"name\": up to " + NewChannel.MaxName.ToString(CultureInfo.InvariantCulture) + " characters}.");
            }
            RadioZone z = ApiRealZone(r, call, out bad);
            if (z == null)
            {
                return bad;
            }
            if (ApiZoneEditor(out bad) == null)
            {
                return bad;
            }
            AddDetail("API: asking the radio to rename the zone " + z.Name + " to " + name + ".");
            worker.RenameZone(z.Number, name);
            return ApiAsked(call, "SET:" + Connection.SetZoneName, z.Number.ToString(CultureInfo.InvariantCulture) + " " + name, ApiZoneWritten);
        }

        private ApiResponse ApiDeleteZone(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            RadioZone z = ApiRealZone(r, call, out bad);
            if (z == null)
            {
                return bad;
            }
            if (ApiZoneEditor(out bad) == null)
            {
                return bad;
            }
            AddDetail("API: asking the radio to delete the zone " + z.Name + ".");
            deleteAsked = z.Name;
            worker.DeleteZone(z.Number);
            return ApiAsked(call, "SET:" + Connection.SetDeleteZone, z.Number.ToString(CultureInfo.InvariantCulture), ApiZoneWritten);
        }

        private ApiResponse ApiWatch(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            RadioStatus radio = now.Radio;
            if (!radio.KnowsWatch)
            {
                return ApiNeedsFirmware(Connection.FirmwareForWatch);
            }
            RadioChannel c = (radio.WatchChannel > 0) ? FindChannel(radio.WatchChannel) : null;
            return ApiResponse.Json(new JsonObject
            {
                { "channel", radio.WatchChannel },
                { "name", (c != null) ? c.Name : null },
                { "active", radio.WatchOn },
                { "scanOutput", (radio.WatchScan & 1) != 0 },
                { "scanInput", (radio.WatchScan & 2) != 0 },
                { "why", radio.WatchScanWhy },
            });
        }

        private ApiResponse ApiSetWatch(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            RadioStatus radio = now.Radio;
            if (!radio.KnowsWatch)
            {
                return ApiNeedsFirmware(Connection.FirmwareForWatch);
            }
            string problem = null;
            int channel = radio.WatchChannel;
            bool active = radio.WatchOn, output = (radio.WatchScan & 1) != 0, input = (radio.WatchScan & 2) != 0;
            b.TryInt("channel", out channel, ref problem);
            if (!b.Has("channel"))
            {
                channel = radio.WatchChannel;
            }
            if (b.Has("active"))
            {
                b.TryBool("active", out active, ref problem);
            }
            if (b.Has("scanOutput"))
            {
                b.TryBool("scanOutput", out output, ref problem);
            }
            if (b.Has("scanInput"))
            {
                b.TryBool("scanInput", out input, ref problem);
            }
            if (problem != null)
            {
                return ApiBad(problem);
            }
            if (channel <= 0)
            {
                return ApiBad("Say which channel to watch: {\"channel\": its number in the codeplug}.");
            }
            int scan = (output ? 1 : 0) | (input ? 2 : 0);
            watchScanSentAt = Clock.Now;
            AddDetail("API: asking the radio to " + (active ? "watch" : "stop watching") + " channel " + channel.ToString(CultureInfo.InvariantCulture) + ".");
            worker.Watch(channel, active, scan);
            return ApiAsked(call, "SET:" + Connection.SetWatch, null, result => (result == "ok") ? ApiResponse.Json(new JsonObject { { "ok", true } })
                                                                         : ApiResponse.Error(409, ChannelWriteRefusal(result), new JsonObject { { "radio", result } }));
        }

        private ApiResponse ApiTalkGroups(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsTalkGroups)
            {
                return ApiNeedsFirmware(Connection.FirmwareForTalkGroups);
            }
            worker.RequestTgLists();
            var w = new ApiWait { What = "TGLISTS", Ms = ApiListWaitMs };
            w.Answer = result =>
            {
                if (result != "ok" || apiTgLists == null)
                {
                    return ApiResponse.Error(503, "The radio did not send its TG lists. Try again.");
                }
                var list = new List<object>();
                foreach (RadioTgList t in apiTgLists)
                {
                    var groups = new List<object>();
                    foreach (TalkGroup g in t.TalkGroups)
                    {
                        groups.Add(new JsonObject { { "number", g.Number }, { "name", g.Name } });
                    }
                    list.Add(new JsonObject { { "number", t.Number }, { "name", t.Name }, { "usedBy", (t.Used >= 0) ? (object)t.Used : null }, { "talkGroups", groups } });
                }
                return ApiResponse.Json(list);
            };
            call.Wait = w;
            apiWaits.Add(w);
            return null;
        }

        private ApiResponse ApiSetTalkGroups(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            int number;
            if (!int.TryParse(r.Param("list"), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > NewChannel.MaxTgLists)
            {
                return ApiResponse.Error(404, "TG lists are numbered 1 to " + NewChannel.MaxTgLists.ToString(CultureInfo.InvariantCulture) + ".");
            }
            string name = NewChannel.CleanName(b.Text("name") ?? "");
            var given = b["talkGroups"] as List<object>;
            if (name.Length == 0 || given == null)
            {
                return ApiBad("{\"name\", \"talkGroups\": [91, 3100]}.");
            }
            var groups = new List<int>();
            foreach (object x in given)
            {
                if (!(x is long) || (long)x < 1 || (long)x > NewChannel.MaxTalkGroup)
                {
                    return ApiBad("Talk groups are numbers, 1 to " + NewChannel.MaxTalkGroup.ToString(CultureInfo.InvariantCulture) + ".");
                }
                groups.Add((int)(long)x);
            }
            if (groups.Count > NewChannel.MaxTalkGroupsInList)
            {
                return ApiBad("A TG list holds " + NewChannel.MaxTalkGroupsInList.ToString(CultureInfo.InvariantCulture) + " talk groups at most.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsTalkGroups)
            {
                return ApiNeedsFirmware(Connection.FirmwareForTalkGroups);
            }
            AddDetail("API: asking the radio to write TG list " + number.ToString(CultureInfo.InvariantCulture) + " (" + name + ").");
            worker.SetTalkGroups(number, name, groups);
            return ApiAsked(call, "SET:" + Connection.SetTgList, null, result => ApiWritten(result));
        }

        private ApiResponse ApiNameTalkGroup(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            int tg;
            if (!int.TryParse(r.Param("talkgroup"), NumberStyles.None, CultureInfo.InvariantCulture, out tg) || tg < 1 || tg > NewChannel.MaxTalkGroup)
            {
                return ApiResponse.Error(404, "A talk group is a number, 1 to " + NewChannel.MaxTalkGroup.ToString(CultureInfo.InvariantCulture) + ".");
            }
            string name = NewChannel.CleanName(b.Text("name") ?? "");
            if (name.Length == 0)
            {
                return ApiBad("{\"name\"}.");
            }
            LinkSnapshot now = ApiConnected(out bad);
            if (now == null)
            {
                return bad;
            }
            if (!now.Radio.KnowsTalkGroups)
            {
                return ApiNeedsFirmware(Connection.FirmwareForTalkGroups);
            }
            worker.NameTalkGroup(tg, name);
            return ApiAsked(call, "SET:" + Connection.SetTgName, null, result => ApiWritten(result));
        }

        // ------------------------------------------------------------------
        // APRS

        private static object ApiPosition(AprsPosition p)
        {
            if (p == null)
            {
                return null;
            }
            return new JsonObject
            {
                { "latitude", p.Latitude },
                { "longitude", p.Longitude },
                { "symbol", new string(new[] { p.SymbolTable, p.SymbolCode }) },
                { "courseDeg", p.CourseDeg },
                { "speedKmh", p.SpeedKmh },
                { "altitudeM", p.AltitudeM },
                { "ambiguity", p.Ambiguity },
            };
        }

        private static object ApiWeather(AprsWeather w)
        {
            if (w == null)
            {
                return null;
            }
            return new JsonObject
            {
                { "windDirDeg", w.WindDirDeg }, { "windMph", w.WindMph }, { "gustMph", w.GustMph }, { "tempF", w.TempF },
                { "rainLastHourIn", w.RainLastHourIn }, { "rain24hIn", w.Rain24hIn }, { "rainSinceMidnightIn", w.RainSinceMidnightIn },
                { "humidityPct", w.HumidityPct }, { "pressureMb", w.PressureMb }, { "luminosity", w.Luminosity },
            };
        }

        private static object ApiHeardOn(HeardOn on)
        {
            if (on == null || !on.Known)
            {
                return null;
            }
            return new JsonObject { { "frequencyHz", on.FrequencyHz }, { "channel", on.Channel }, { "channelNumber", on.Number }, { "dbm", on.Dbm } };
        }

        private static object ApiVoice(VoiceChannel v)
        {
            if (v == null)
            {
                return null;
            }
            return new JsonObject
            {
                { "rxHz", v.RxHz }, { "txHz", v.TxHz }, { "offsetHz", v.ShiftHz }, { "mode", v.Mode },
                { "ctcssHz", (v.ToneTenths > 0) ? (object)(v.ToneTenths / 10.0) : null }, { "dcs", v.Dcs }, { "toneSquelch", v.ToneBothWays },
                { "colourCode", (v.ColourCode >= 0) ? (object)v.ColourCode : null }, { "slot", (v.Slot > 0) ? (object)v.Slot : null },
            };
        }

        private JsonObject ApiStation(HeardStation s, double lat, double lon)
        {
            bool place = s.Position != null && !double.IsNaN(lat);
            string bare = s.Call.Split('-')[0];
            return new JsonObject
            {
                { "call", s.Call },
                { "lastHeard", s.LastHeardUtc },
                { "what", s.What },
                { "via", s.Via },
                { "direct", s.Via == "direct" },
                { "count", s.Count },
                { "kinds", new List<string>(s.Kinds) },
                { "lastText", s.LastText },
                { "position", ApiPosition(s.Position) },
                { "positionTime", (s.Position != null) ? (object)s.PositionUtc : null },
                { "distanceKm", place ? (object)Geo.DistanceKm(lat, lon, s.Position.Latitude, s.Position.Longitude) : null },
                { "bearingDeg", place ? (object)Geo.BearingDeg(lat, lon, s.Position.Latitude, s.Position.Longitude) : null },
                { "weather", (s.LastDecoded != null) ? ApiWeather(s.LastDecoded.Weather) : null },
                { "heardOn", ApiHeardOn(s.LastOn) },
                { "voice", ApiVoice(s.Voice) },
                { "qrz", "https://www.qrz.com/db/" + Uri.EscapeDataString(bare) },
            };
        }

        private JsonObject ApiPacket(PacketRecord p)
        {
            AprsDecoded d = p.Decoded;
            return new JsonObject
            {
                { "time", p.WhenUtc },
                { "from", p.From },
                { "to", p.Frame.Destination.ToString() },
                { "path", p.PathText },
                { "via", p.Via },
                { "direct", p.Direct },
                { "info", PacketLog.Printable(p.Frame.InfoText) },
                { "kind", (d != null) ? d.Kind : null },
                { "text", (d != null) ? HeardList.PacketText(d, settings.Metric, settings.WeatherCelsius) : "" },
                { "position", (d != null) ? ApiPosition(d.Position) : null },
                { "weather", (d != null) ? ApiWeather(d.Weather) : null },
                { "object", (d != null) ? d.ObjectName : null },
                { "addressee", (d != null) ? d.Addressee : null },
                { "heardOn", ApiHeardOn(p.On) },
            };
        }

        private ApiResponse ApiStations(ApiRequest r, ApiCall call)
        {
            DateTime since;
            ApiResponse bad;
            if (!ApiSince(r, out since, out bad))
            {
                return bad;
            }
            bool placed = string.Equals(r.QueryValue("withPosition"), "true", StringComparison.OrdinalIgnoreCase);
            int limit = ApiLimit(r, 1000, 100000);
            List<HeardStation> all = stations.Stations();
            all.Sort((a, b) => b.LastHeardUtc.CompareTo(a.LastHeardUtc));
            double lat, lon;
            MyLocation(out lat, out lon);
            var list = new List<object>();
            foreach (HeardStation s in all)
            {
                if (list.Count >= limit)
                {
                    break;
                }
                if (s.LastHeardUtc < since || (placed && s.Position == null))
                {
                    continue;
                }
                list.Add(ApiStation(s, lat, lon));
            }
            return ApiResponse.Json(list);
        }

        private HeardStation ApiStationAsked(ApiRequest r, out ApiResponse bad)
        {
            HeardStation s = stations.Find(r.Param("call"));
            bad = (s == null) ? ApiResponse.Error(404, r.Param("call") + " has not been heard.") : null;
            return s;
        }

        private ApiResponse ApiStationOne(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            HeardStation s = ApiStationAsked(r, out bad);
            if (s == null)
            {
                return bad;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            JsonObject o = ApiStation(s, lat, lon);
            List<PacketRecord> packets = stations.PacketsFrom(s.Call);
            Travel t = Travel.Of(packets);
            o.Add("travel", (t.Positions == 0) ? null : new JsonObject
            {
                { "positions", t.Positions },
                { "first", t.FirstUtc },
                { "last", t.LastUtc },
                { "totalKm", t.TotalKm },
                { "moving", t.Moving },
                { "stillSince", t.Moving ? null : (object)t.StillSinceUtc },
                { "headingDeg", t.HeadingDeg },
                { "speedKmh", t.SpeedKmh },
                { "altitudeM", t.AltitudeM },
                { "climbMPerMin", t.ClimbMPerMin },
                { "summary", t.Summary(settings.Metric, DateTime.UtcNow) },
            });
            var recent = new List<object>();
            for (int i = 0; i < packets.Count && i < 50; i++)
            {
                recent.Add(ApiPacket(packets[i]));
            }
            o.Add("packets", recent);
            return ApiResponse.Json(o);
        }

        private ApiResponse ApiStationPackets(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            HeardStation s = ApiStationAsked(r, out bad);
            if (s == null)
            {
                return bad;
            }
            int limit = ApiLimit(r, 500, HeardList.MaxPackets);
            var list = new List<object>();
            foreach (PacketRecord p in stations.PacketsFrom(s.Call))
            {
                if (list.Count >= limit)
                {
                    break;
                }
                list.Add(ApiPacket(p));
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiStationTrack(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            HeardStation s = ApiStationAsked(r, out bad);
            if (s == null)
            {
                return bad;
            }
            List<TravelPlace> places = Travel.Places(stations.PacketsFrom(s.Call));
            int minutes;
            if (int.TryParse(r.QueryValue("minutes") ?? "", NumberStyles.None, CultureInfo.InvariantCulture, out minutes) && minutes > 0)
            {
                places = Travel.Within(places, minutes, DateTime.UtcNow);
            }
            var list = new List<object>();
            foreach (TravelPlace p in places)
            {
                list.Add(new JsonObject
                {
                    { "latitude", p.Latitude }, { "longitude", p.Longitude }, { "first", p.FirstUtc }, { "last", p.LastUtc }, { "positions", p.Positions },
                    { "fromKm", p.FromKm }, { "headingDeg", p.HeadingDeg }, { "speedKmh", p.SpeedKmh },
                });
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiStationTune(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            HeardStation s = ApiStationAsked(r, out bad);
            if (s == null)
            {
                return bad;
            }
            if (s.Voice == null)
            {
                return ApiResponse.Error(409, s.Call + " has not said what voice channel it is on.");
            }
            TuneToStation(s.Call);
            if (worker == null || worker.Asked == apiAskedBefore)
            {
                string said = ApiSaid();
                return ApiResponse.Error(409, (said.Length > 0) ? said : "The radio was not asked.");
            }
            return ApiOk(null, 202);
        }

        private ApiResponse ApiPackets(ApiRequest r, ApiCall call)
        {
            DateTime since;
            ApiResponse bad;
            if (!ApiSince(r, out since, out bad))
            {
                return bad;
            }
            string from = r.QueryValue("from");
            int limit = ApiLimit(r, 500, HeardList.MaxPackets);
            IList<PacketRecord> all = stations.Packets;
            var list = new List<object>();
            for (int i = all.Count - 1; i >= 0 && list.Count < limit; i--)
            {
                PacketRecord p = all[i];
                if (p.WhenUtc < since)
                {
                    continue;
                }
                if (from != null && !string.Equals(p.From, from, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                list.Add(ApiPacket(p));
            }
            return ApiResponse.Json(list);
        }

        private JsonObject ApiMessage(ChatMessage m, string happened = null)
        {
            var o = new JsonObject
            {
                { "peer", m.Peer },
                { "outgoing", m.Outgoing },
                { "text", m.Text },
                { "id", m.Id },
                { "time", m.WhenUtc },
                { "state", m.State.ToString().ToLowerInvariant() },
                { "tries", m.Tries },
                { "note", m.Note },
                { "unread", unread.Contains(m) },
            };
            if (happened != null)
            {
                o.Add("happened", happened);
            }
            return o;
        }

        private ApiResponse ApiConversations(ApiRequest r, ApiCall call)
        {
            var list = new List<object>();
            foreach (string peer in messenger.Peers())
            {
                List<ChatMessage> with = messenger.With(peer);
                list.Add(new JsonObject
                {
                    { "peer", peer },
                    { "messages", with.Count },
                    { "unread", UnreadFrom(peer) },
                    { "last", (with.Count > 0) ? ApiMessage(with[with.Count - 1]) : null },
                });
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiConversation(ApiRequest r, ApiCall call)
        {
            var list = new List<object>();
            foreach (ChatMessage m in messenger.With(r.Param("call")))
            {
                list.Add(ApiMessage(m));
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiSendMessage(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string to = b.Text("to"), text = b.Text("text");
            if (string.IsNullOrEmpty(to) || string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                return ApiBad("{\"to\": \"W7ABC-9\", \"text\": \"...\"}.");
            }
            string problem;
            ChatMessage m = messenger.Send(to, text, out problem);
            if (m == null)
            {
                return ApiBad(problem);
            }
            AddDetail("API: message " + m.Id + " to " + m.Peer + ": " + m.Text);
            RefreshConversations();
            if (currentPeer != null && string.Equals(currentPeer, m.Peer, StringComparison.OrdinalIgnoreCase))
            {
                FillConversation();
            }
            return ApiResponse.Json(ApiMessage(m), 201);
        }

        private ApiResponse ApiDeleteConversation(ApiRequest r, ApiCall call)
        {
            string peer = r.Param("call");
            int n = messenger.With(peer).Count;
            if (n == 0)
            {
                return ApiResponse.Error(404, "There is no conversation with " + peer + ".");
            }
            DeleteConversationNow(peer, null);
            return ApiOk(new JsonObject { { "deleted", n } });
        }

        private ApiResponse ApiMarkRead(ApiRequest r, ApiCall call)
        {
            string peer = r.Param("call");
            int before = unread.Count;
            unread.RemoveWhere(m => string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase));
            if (unread.Count != before)
            {
                conversations.Invalidate();
                FillConversation();
                UpdateMessagesHeader();
            }
            return ApiOk();
        }

        private ApiResponse ApiStopMessage(ApiRequest r, ApiCall call)
        {
            string id = r.Param("id");
            ChatMessage m = messenger.With(r.Param("call")).Find(x => x.Outgoing && x.Id == id);
            if (m == null)
            {
                return ApiResponse.Error(404, "No message " + id + " to " + r.Param("call") + ".");
            }
            if (!m.GoingOut)
            {
                return ApiResponse.Error(409, "That message is not being sent any more.");
            }
            StopMessage(m);
            return ApiResponse.Json(ApiMessage(m));
        }

        private ApiResponse ApiBeacon(ApiRequest r, ApiCall call)
        {
            string brief;
            string blocker = BeaconBlocker(out brief);
            var symbols = new List<string>();
            foreach (BeaconSymbol s in Beacon.Symbols)
            {
                symbols.Add(s.Name);
            }
            return ApiResponse.Json(new JsonObject
            {
                { "symbol", settings.BeaconSymbol },
                { "comment", settings.BeaconComment },
                { "everyMinutes", beaconEvery },
                { "lastSent", (beaconSentUtc == DateTime.MinValue) ? null : (object)beaconSentUtc },
                { "next", (beaconEvery > 0 && beaconNextUtc != DateTime.MinValue) ? (object)beaconNextUtc : null },
                { "sending", beaconInFlight != null },
                { "problem", beaconProblem },
                { "waiting", beaconWaiting },
                { "canSendNow", blocker == null },
                { "blocker", blocker },
                { "symbols", symbols },
                { "intervals", Beacon.IntervalMinutes },
                { "longestComment", Beacon.MaxComment },
            });
        }

        private ApiResponse ApiSendBeacon(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            string symbolName = b.Has("symbol") ? b.Text("symbol") : settings.BeaconSymbol;
            int symbol = Math.Max(0, Beacon.SymbolIndex(symbolName ?? ""));
            if (b.Has("symbol") && (symbolName == null || !string.Equals(Beacon.Symbols[symbol].Name, symbolName, StringComparison.OrdinalIgnoreCase)))
            {
                return ApiBad("\"symbol\" must be one of the names GET /api/beacon lists.");
            }
            string comment = b.Has("comment") ? (b.Text("comment") ?? "") : settings.BeaconComment;
            int every = 0;
            if (b.Has("everyMinutes") && (!b.TryInt("everyMinutes", out every, ref problem) || Array.IndexOf(Beacon.IntervalMinutes, every) < 0))
            {
                return ApiBad("\"everyMinutes\" must be one of " + string.Join(", ", Array.ConvertAll(Beacon.IntervalMinutes, x => x.ToString(CultureInfo.InvariantCulture))) + " (0: once).");
            }
            string why = SendBeacon(symbol, comment, every);
            if (why != null)
            {
                return ApiResponse.Error(409, why);
            }
            return ApiOk(null, 202);
        }

        private ApiResponse ApiExport(ApiRequest r, ApiCall call)
        {
            double lat, lon;
            MyLocation(out lat, out lon);
            string what = r.Param("what").ToLowerInvariant();
            string text;
            switch (what)
            {
                case "heard.csv":
                    List<HeardStation> all = stations.Stations();
                    all.Sort((a, b) => b.LastHeardUtc.CompareTo(a.LastHeardUtc));
                    text = Csv.Heard(all, lat, lon, settings.Metric, settings.WeatherCelsius);
                    break;
                case "packets.csv":
                    var packets = new List<PacketRecord>(stations.Packets);
                    packets.Reverse();
                    text = Csv.Packets(packets, lat, lon, settings.Metric, settings.WeatherCelsius);
                    break;
                case "messages.csv":
                    text = Csv.Messages(messenger.All);
                    break;
                case "dmr":
                case "dmr.csv":
                    what = "dmr.csv";
                    text = Csv.DmrCalls(dmrCalls.Items, DmrFind, DmrTgName);
                    break;
                case "callsigns.txt":
                    List<HeardStation> calls = stations.Stations();
                    calls.Sort((a, b) => b.LastHeardUtc.CompareTo(a.LastHeardUtc));
                    return ApiResponse.Text(Csv.Callsigns(Csv.BareCallsigns(calls)), "text/plain; charset=utf-8");
                default:
                    return ApiResponse.Error(404, "Exports: heard.csv, packets.csv, messages.csv, callsigns.txt, dmr.csv.");
            }
            var res = ApiResponse.Text(text, "text/csv; charset=utf-8");
            res.FileName = what;
            return res;
        }

        private ApiResponse ApiExportStation(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            HeardStation s = ApiStationAsked(r, out bad);
            if (s == null)
            {
                return bad;
            }
            double lat, lon;
            MyLocation(out lat, out lon);
            List<PacketRecord> list = stations.PacketsFrom(s.Call);
            list.Reverse();
            var res = ApiResponse.Text(Csv.Packets(list, lat, lon, settings.Metric, settings.WeatherCelsius), "text/csv; charset=utf-8");
            res.FileName = s.Call + ".csv";
            return res;
        }

        // ------------------------------------------------------------------
        // Sound

        // What the radio hears, given to any number of listeners on the link's thread.
        private sealed class ApiSoundTap
        {
            private readonly LinkWorker worker;
            private readonly object gate = new object();
            private readonly List<Action<short[]>> listeners = new List<Action<short[]>>();

            public ApiSoundTap(LinkWorker worker)
            {
                this.worker = worker;
            }

            public void Add(Action<short[]> listener)
            {
                lock (gate)
                {
                    listeners.Add(listener);
                    if (listeners.Count == 1)
                    {
                        worker.ApiSound(Give);
                    }
                }
            }

            public void Remove(Action<short[]> listener)
            {
                lock (gate)
                {
                    if (listeners.Remove(listener) && listeners.Count == 0)
                    {
                        worker.ApiSound(null);
                    }
                }
            }

            private void Give(short[] samples)
            {
                Action<short[]>[] all;
                lock (gate)
                {
                    all = listeners.ToArray();
                }
                foreach (Action<short[]> a in all)
                {
                    a(samples);
                }
            }

            public static byte[] Bytes(short[] samples)
            {
                var b = new byte[samples.Length * 2];
                for (int i = 0; i < samples.Length; i++)
                {
                    b[2 * i] = (byte)samples[i];
                    b[2 * i + 1] = (byte)(samples[i] >> 8);
                }
                return b;
            }
        }

        private ApiResponse ApiLiveWav(ApiRequest r, ApiCall call)
        {
            ApiSoundTap tap = apiTap;
            return new ApiResponse { ContentType = "audio/wav", Streamer = stream => ApiStreamWav(tap, stream) };
        }

        // On the connection's thread, until the client goes: the radio's
        // sound as it comes, and silence between, so that a player never runs dry.
        private static void ApiStreamWav(ApiSoundTap tap, Stream stream)
        {
            var queue = new Queue<short[]>();
            var wake = new AutoResetEvent(false);
            Action<short[]> take = samples =>
            {
                lock (queue)
                {
                    if (queue.Count < 250)
                    {
                        queue.Enqueue(samples);
                    }
                }
                wake.Set();
            };
            tap.Add(take);
            try
            {
                byte[] head = ApiWavHead(int.MaxValue - 36);
                stream.Write(head, 0, head.Length);
                var silence = new byte[SoundFrame.Samples * 2];
                var clock = Stopwatch.StartNew();
                long sent = 0;
                while (true)
                {
                    wake.WaitOne(40);
                    while (true)
                    {
                        short[] next = null;
                        lock (queue)
                        {
                            if (queue.Count > 0)
                            {
                                next = queue.Dequeue();
                            }
                        }
                        if (next == null)
                        {
                            break;
                        }
                        byte[] b = ApiSoundTap.Bytes(next);
                        stream.Write(b, 0, b.Length);
                        sent += next.Length;
                    }
                    long due = clock.ElapsedMilliseconds * SoundFrame.Rate / 1000;
                    while (sent < due - SoundFrame.Rate / 10)
                    {
                        stream.Write(silence, 0, silence.Length);
                        sent += SoundFrame.Samples;
                    }
                }
            }
            finally
            {
                tap.Remove(take);   // (the event is not disposed: the link may still be setting it)
            }
        }

        private static byte[] ApiWavHead(int dataBytes)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(dataBytes + 36);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(SoundFrame.Rate);
            w.Write(SoundFrame.Rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(dataBytes);
            w.Flush();
            return ms.ToArray();
        }

        private JsonObject ApiRecording(Recording r)
        {
            return new JsonObject
            {
                { "file", r.File },
                { "start", r.StartUtc },
                { "channel", r.Channel },
                { "frequencyHz", r.FrequencyHz },
                { "mode", r.Mode },
                { "ms", r.Ms },
                { "caller", r.HasCaller ? new JsonObject
                    {
                        { "id", r.CallerId },
                        { "caller", DmrNaming.Caller(DmrFind(r.CallerId), r.CallerName, r.CallerId) },
                        { "private", r.CallerPrivate },
                        { "talkGroup", r.CallerPrivate ? null : (object)r.CallerTo },
                        { "to", r.CallerTo },
                        { "radioName", r.CallerName },
                    } : null },
                { "url", "/api/recordings/" + Uri.EscapeDataString(r.File) },
            };
        }

        private ApiResponse ApiRecordings(ApiRequest r, ApiCall call)
        {
            List<Recording> all = recordings.Items;
            all.Sort((a, b) => b.StartUtc.CompareTo(a.StartUtc));
            var list = new List<object>();
            foreach (Recording x in all)
            {
                list.Add(ApiRecording(x));
            }
            return ApiResponse.Json(list);
        }

        private ApiResponse ApiRecordingFile(ApiRequest r, ApiCall call)
        {
            Recording rec = FindRecording(r.Param("file"));
            if (rec == null)
            {
                return ApiResponse.Error(404, "There is no recording " + r.Param("file") + ".");
            }
            bool mp3 = string.Equals(r.QueryValue("format"), "mp3", StringComparison.OrdinalIgnoreCase);
            string path = recordings.PathOf(rec);
            string name = Path.GetFileNameWithoutExtension(rec.File);
            call.Later = () => ApiSoundFile(new List<string> { path }, name, mp3);
            return null;
        }

        // On the server's thread: one recording as its file, or several joined, as WAV or MP3.
        private static ApiResponse ApiSoundFile(List<string> paths, string name, bool mp3)
        {
            try
            {
                if (paths.Count == 1 && !mp3)
                {
                    return ApiResponse.Bytes(File.ReadAllBytes(paths[0]), "audio/wav", name + ".wav");
                }
                var parts = new List<short[]>();
                foreach (string p in paths)
                {
                    string problem;
                    short[] samples = Wav.Read(p, out problem);
                    if (samples == null)
                    {
                        return ApiResponse.Error(500, Path.GetFileName(p) + " could not be read: " + problem + ".");
                    }
                    parts.Add(samples);
                }
                short[] sound = (parts.Count == 1) ? parts[0] : Wav.Join(parts, JoinGapMs);
                string temp = Path.Combine(Path.GetTempPath(), "OpenGD77-Companion-" + Guid.NewGuid().ToString("N") + (mp3 ? ".mp3" : ".wav"));
                try
                {
                    if (mp3)
                    {
                        string problem = Mp3File.Write(temp, sound);
                        if (problem != null)
                        {
                            return ApiResponse.Error(500, problem + ".");
                        }
                    }
                    else
                    {
                        Wav.Write(temp, sound, sound.Length);
                    }
                    return ApiResponse.Bytes(File.ReadAllBytes(temp), mp3 ? "audio/mpeg" : "audio/wav", name + (mp3 ? ".mp3" : ".wav"));
                }
                finally
                {
                    try
                    {
                        File.Delete(temp);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
            catch (IOException e)
            {
                return ApiResponse.Error(500, "It could not be read: " + e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                return ApiResponse.Error(500, "It could not be read: " + e.Message);
            }
        }

        private ApiResponse ApiDeleteRecording(ApiRequest r, ApiCall call)
        {
            Recording rec = FindRecording(r.Param("file"));
            if (rec == null)
            {
                return ApiResponse.Error(404, "There is no recording " + r.Param("file") + ".");
            }
            if (playingKey == rec.File)
            {
                worker?.StopClip();
            }
            string problem = recordings.Delete(rec);
            ticked.Remove(rec.File);
            RefreshRecordingsNow();
            return (problem != null) ? ApiResponse.Error(500, "It could not be deleted: " + problem) : ApiOk();
        }

        private List<Recording> ApiRecordingsAsked(JsonObject b, out ApiResponse bad)
        {
            bad = null;
            var files = b["files"] as List<object>;
            if (files == null || files.Count == 0)
            {
                bad = ApiBad("{\"files\": [\"...\", \"...\"]}, as GET /api/recordings names them.");
                return null;
            }
            var list = new List<Recording>();
            foreach (object f in files)
            {
                Recording rec = FindRecording(f as string);
                if (rec == null)
                {
                    bad = ApiResponse.Error(404, "There is no recording " + Convert.ToString(f, CultureInfo.InvariantCulture) + ".");
                    return null;
                }
                if (!list.Contains(rec))
                {
                    list.Add(rec);
                }
            }
            return list;
        }

        private ApiResponse ApiJoinRecordings(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            List<Recording> list = ApiRecordingsAsked(b, out bad);
            if (list == null)
            {
                return bad;
            }
            list.Sort((x, y) => x.StartUtc.CompareTo(y.StartUtc));
            long ms = 0;
            foreach (Recording rec in list)
            {
                ms += rec.Ms + JoinGapMs;
            }
            if (ms > JoinLongestHours * 3600000L)
            {
                return ApiBad("Together they are more than " + JoinLongestHours.ToString(CultureInfo.InvariantCulture) + " hours long, too long for one file.");
            }
            bool mp3 = string.Equals(b.Text("format"), "mp3", StringComparison.OrdinalIgnoreCase);
            var paths = list.ConvertAll(x => recordings.PathOf(x));
            string name = Path.GetFileNameWithoutExtension(list[0].File) + " (" + list.Count.ToString(CultureInfo.InvariantCulture) + " joined)";
            call.Later = () => ApiSoundFile(paths, name, mp3);
            return null;
        }

        private ApiResponse ApiDeleteRecordings(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            List<Recording> list = ApiRecordingsAsked(b, out bad);
            if (list == null)
            {
                return bad;
            }
            if (playingKey != null && list.Exists(x => x.File == playingKey))
            {
                worker?.StopClip();
            }
            string problem;
            int gone = recordings.Delete(list, out problem);
            foreach (Recording rec in list)
            {
                ticked.Remove(rec.File);
            }
            AddDetail("API: " + Count(gone, "recording", "recordings") + " deleted.");
            RefreshRecordingsNow();
            return (problem != null) ? ApiResponse.Error(500, Count(list.Count - gone, "recording", "recordings") + " could not be deleted: " + problem)
                                     : ApiOk(new JsonObject { { "deleted", gone } });
        }

        private ApiResponse ApiPlayback(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            if (worker == null)
            {
                return ApiResponse.Error(503, "Not ready.");
            }
            string problem = null;
            int ms = 0;
            if (b.Has("ms") && (!b.TryInt("ms", out ms, ref problem) || ms < 0))
            {
                return ApiBad("\"ms\" is a time into the recording, in milliseconds.");
            }
            switch (b.Text("action"))
            {
                case "play":
                    Recording rec = b.Has("file") ? FindRecording(b.Text("file")) : Newest();
                    if (rec == null)
                    {
                        return ApiResponse.Error(404, b.Has("file") ? "There is no recording " + b.Text("file") + "." : "There are no recordings.");
                    }
                    PlayRecording(rec, ms);
                    break;
                case "pause":
                    worker.PauseClip();
                    break;
                case "resume":
                    worker.ResumeClip();
                    break;
                case "stop":
                    worker.StopClip();
                    break;
                case "seek":
                    worker.SeekClip(ms);
                    break;
                default:
                    return ApiBad("{\"action\": \"play\", \"pause\", \"resume\", \"stop\" or \"seek\"}.");
            }
            string said = ApiSaid();
            return (said.Length > 0 && b.Text("action") == "play") ? ApiResponse.Error(409, said) : ApiOk();
        }

        // Why PTT cannot be pressed now; null when it can.
        private string ApiTalkBlocker(LinkSnapshot s)
        {
            if (s == null || s.State != LinkPhase.Connected || s.Radio == null)
            {
                return "The radio is not connected.";
            }
            if (!s.Radio.KnowsPtt)
            {
                return "Talking on the radio from this PC needs newer firmware on the radio: " + Connection.FirmwareForPtt + ".";
            }
            if (s.TalkHeld || talkPressedHere)
            {
                return "PTT is held already.";
            }
            return TalkWhyNot(s);
        }

        private ApiResponse ApiPtt(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            string source = b.Text("source") ?? (string.IsNullOrEmpty(settings.TalkFile) ? "microphone" : "file");
            if (source != "microphone" && source != "file")
            {
                return ApiBad("{\"source\": \"microphone\" or \"file\"}.");
            }
            int seconds = ApiPttDefaultSeconds;
            if (b.Has("seconds") && (!b.TryInt("seconds", out seconds, ref problem) || seconds < 1 || seconds > ApiPttMostSeconds))
            {
                return ApiBad("\"seconds\": how long to hold PTT, 1 to " + ApiPttMostSeconds.ToString(CultureInfo.InvariantCulture) + ".");
            }
            LinkSnapshot s = worker?.Snapshot();
            string blocker = ApiTalkBlocker(s);
            if (blocker != null)
            {
                return ApiResponse.Error(409, blocker);
            }
            float[] file = null;
            if (source == "file")
            {
                if (string.IsNullOrEmpty(settings.TalkFile))
                {
                    return ApiResponse.Error(409, "No sound file is chosen in Settings.");
                }
                if (talkFileReading)
                {
                    return ApiResponse.Error(409, "The sound file is still being read. Try again in a moment.");
                }
                if (talkSamples == null || talkSamplesFor != settings.TalkFile)
                {
                    return ApiResponse.Error(409, "The sound file chosen in Settings cannot be played: " + (talkFileProblem ?? "it could not be read") + ".");
                }
                file = talkSamples;
            }
            StopMicTest();
            int before = s.TalkPresses;
            talkPressesAsked++;
            talkProblemSaid = null;
            worker.TalkPress(settings.TalkMicrophone, file);
            apiPttUntil = (file == null) ? Clock.Now + seconds * 1000L : 0;
            AddDetail("API: PTT pressed, " + ((file == null) ? "the microphone, for " + seconds.ToString(CultureInfo.InvariantCulture) + " seconds at most." : "the sound file " + Path.GetFileName(settings.TalkFile) + "."));
            LinkWorker w = worker;
            call.Later = () => ApiAwaitPtt(w, before);
            return null;
        }

        // On the server's thread: the radio keyed for the press, or why not.
        private static ApiResponse ApiAwaitPtt(LinkWorker w, int before, JsonObject more = null)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < ApiPttAnswerMs)
            {
                LinkSnapshot s = w.Snapshot();
                if (s != null && s.TalkPresses > before)
                {
                    if (s.TalkOnAir)
                    {
                        var o = new JsonObject { { "ok", true }, { "onAir", true } };
                        if (more != null)
                        {
                            foreach (KeyValuePair<string, object> kv in more)
                            {
                                o.Add(kv.Key, kv.Value);
                            }
                        }
                        return ApiResponse.Json(o);
                    }
                    if (!s.TalkHeld)
                    {
                        return ApiResponse.Error(409, s.TalkProblem ?? "The radio did not transmit.");
                    }
                }
                Thread.Sleep(50);
            }
            return ApiResponse.Error(504, "The radio did not key in " + (ApiPttAnswerMs / 1000).ToString(CultureInfo.InvariantCulture) + " seconds. DELETE /api/ptt lets go.");
        }

        private ApiResponse ApiPttSound(ApiRequest r, ApiCall call)
        {
            if (r.Body.Length < 4)
            {
                return ApiResponse.Error(400, "Send the sound file, WAV or MP3, as the body.");
            }
            string blocker = ApiTalkBlocker(worker?.Snapshot());
            if (blocker != null)
            {
                return ApiResponse.Error(409, blocker);
            }
            byte[] body = r.Body;
            call.Later = () =>
            {
                string problem;
                float[] samples = ApiReadSound(body, out problem);
                if (samples == null)
                {
                    return ApiResponse.Error(415, problem);
                }
                int before = 0;
                ApiResponse refused = null;
                LinkWorker w = null;
                if (!ApiOnWindow(() =>
                {
                    LinkSnapshot s = worker?.Snapshot();
                    string why = ApiTalkBlocker(s);
                    if (why != null)
                    {
                        refused = ApiResponse.Error(409, why);
                        return;
                    }
                    before = s.TalkPresses;
                    talkPressesAsked++;
                    talkProblemSaid = null;
                    worker.TalkPress(null, samples);
                    w = worker;
                    AddDetail("API: PTT pressed with a sound file sent by a program, " + Seconds(samples.Length) + ".");
                }))
                {
                    return ApiResponse.Error(503, "The Companion is closing.");
                }
                return refused ?? ApiAwaitPtt(w, before, new JsonObject { { "seconds", samples.Length / (double)SoundFrame.Rate } });
            };
            return null;
        }

        // A WAV or MP3 file's bytes, made ready to send (SoundFileReader); null with why when not.
        private static float[] ApiReadSound(byte[] data, out string problem)
        {
            string ending;
            if (data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F')
            {
                ending = ".wav";
            }
            else if ((data[0] == 'I' && data[1] == 'D' && data[2] == '3') || (data[0] == 0xFF && (data[1] & 0xE0) == 0xE0))
            {
                ending = ".mp3";
            }
            else
            {
                problem = "The body is not a WAV or MP3 file.";
                return null;
            }
            string temp = Path.Combine(Path.GetTempPath(), "OpenGD77-Companion-" + Guid.NewGuid().ToString("N") + ending);
            try
            {
                File.WriteAllBytes(temp, data);
                float[] samples = SoundFileReader.Read(temp, out problem);
                if (samples == null && problem != null)
                {
                    problem = "The sound cannot be played: " + problem + ".";
                }
                return samples;
            }
            catch (IOException e)
            {
                problem = "The sound could not be read: " + e.Message;
                return null;
            }
            finally
            {
                try
                {
                    File.Delete(temp);
                }
                catch (IOException)
                {
                }
            }
        }

        // PTT for a program sending its sound over /api/audio.
        private JsonObject ApiStreamPress(ApiAudioClient client, int rate)
        {
            if (rate < 8000 || rate > 192000)
            {
                return new JsonObject { { "error", "\"rate\" is the samples a second of the sound sent, 8000 to 192000." } };
            }
            LinkSnapshot s = worker?.Snapshot();
            string blocker = (client.Source != null) ? "PTT is held already." : ApiTalkBlocker(s);
            if (blocker != null)
            {
                return new JsonObject { { "ptt", "off" }, { "problem", blocker } };
            }
            StopMicTest();
            client.Source = new StreamTalkSource(rate);
            client.PressedAt = s.TalkPresses;
            client.SaidOnAir = false;
            client.PressedClock = Clock.Now;
            Interlocked.Exchange(ref client.LastSoundAt, client.PressedClock);
            talkPressesAsked++;
            talkProblemSaid = null;
            worker.TalkPress(client.Source);
            AddDetail("API: PTT pressed by a program sending its own sound.");
            return new JsonObject { { "ptt", "asked" } };
        }

        private void ApiStreamRelease(ApiAudioClient client)
        {
            if (client.Source == null)
            {
                return;
            }
            client.Source = null;
            worker?.TalkRelease();
        }

        // ------------------------------------------------------------------
        // SSTV pictures

        private JsonObject ApiPicture(SavedPicture p)
        {
            return new JsonObject
            {
                { "file", p.File },
                { "time", p.WhenUtc },
                { "mode", p.Mode },
                { "frequencyHz", p.FrequencyHz },
                { "channel", p.Channel },
                { "complete", !p.Part },
                { "url", "/api/pictures/" + Uri.EscapeDataString(p.File) },
            };
        }

        private List<SavedPicture> ApiPictureList()
        {
            var rows = new List<SavedPicture>();
            if (picturesFolder != null && Directory.Exists(picturesFolder))
            {
                foreach (string path in Directory.GetFiles(picturesFolder, "*.png"))
                {
                    rows.Add(ParsePictureName(path));
                }
            }
            rows.Sort((a, b) => b.WhenUtc.CompareTo(a.WhenUtc));
            return rows;
        }

        private ApiResponse ApiPictures(ApiRequest r, ApiCall call)
        {
            var list = new List<object>();
            foreach (SavedPicture p in ApiPictureList())
            {
                list.Add(ApiPicture(p));
            }
            return ApiResponse.Json(list);
        }

        // The file of that name among the pictures, never a path made from what was sent.
        private string ApiPicturePath(string file)
        {
            SavedPicture p = ApiPictureList().Find(x => x.File == file);
            return (p != null) ? Path.Combine(picturesFolder, p.File) : null;
        }

        private ApiResponse ApiPictureFile(ApiRequest r, ApiCall call)
        {
            string path = ApiPicturePath(r.Param("file"));
            if (path == null)
            {
                return ApiResponse.Error(404, "There is no picture " + r.Param("file") + ".");
            }
            string name = Path.GetFileName(path);
            call.Later = () =>
            {
                try
                {
                    var res = ApiResponse.Bytes(File.ReadAllBytes(path), "image/png");
                    if (r.QueryValue("download") != null)
                    {
                        res.FileName = name;
                    }
                    return res;
                }
                catch (IOException e)
                {
                    return ApiResponse.Error(500, "It could not be read: " + e.Message);
                }
            };
            return null;
        }

        private ApiResponse ApiDeletePicture(ApiRequest r, ApiCall call)
        {
            string path = ApiPicturePath(r.Param("file"));
            if (path == null)
            {
                return ApiResponse.Error(404, "There is no picture " + r.Param("file") + ".");
            }
            try
            {
                File.Delete(path);
            }
            catch (Exception e)
            {
                return ApiResponse.Error(500, "It could not be deleted: " + e.Message);
            }
            LoadPictures(null);
            return ApiOk();
        }

        private ApiResponse ApiIncomingPicture(ApiRequest r, ApiCall call)
        {
            LinkSnapshot s = worker?.Snapshot();
            if (s == null || s.PictureMode == null || s.PicturePixels == null)
            {
                return ApiResponse.Error(404, "No picture is coming in.");
            }
            using (Bitmap b = ToBitmap(s.PicturePixels, s.PictureMode.Width, s.PictureMode.Height))
            using (var ms = new MemoryStream())
            {
                b.Save(ms, ImageFormat.Png);
                return ApiResponse.Bytes(ms.ToArray(), "image/png");
            }
        }

        private ApiResponse ApiSendPicture(ApiRequest r, ApiCall call)
        {
            if (r.Body.Length == 0)
            {
                return ApiResponse.Error(400, "Send the picture, JPEG, PNG, BMP or GIF, as the body.");
            }
            string modeName = r.QueryValue("mode") ?? settings.PictureMode;
            SstvMode mode = Array.Find(SstvMode.All, m => string.Equals(m.Name, modeName, StringComparison.OrdinalIgnoreCase));
            if (mode == null)
            {
                return ApiBad("?mode= must be one of " + string.Join(", ", Array.ConvertAll(SstvMode.All, m => m.Name)) + ".");
            }
            LinkSnapshot s = worker?.Snapshot();
            string blocker = ApiTalkBlocker(s);
            if (blocker != null)
            {
                return ApiResponse.Error(409, blocker);
            }
            int before = s.TalkPresses;
            string problem = SendPictureData(r.Body, "a picture sent by a program", mode);
            if (problem != null)
            {
                return ApiResponse.Error(422, problem);
            }
            LinkWorker w = worker;
            call.Later = () => ApiAwaitPtt(w, before, new JsonObject { { "mode", mode.Name }, { "seconds", Math.Ceiling(mode.Seconds) } });
            return null;
        }

        // ------------------------------------------------------------------
        // The waterfall

        private ApiResponse ApiWaterfall(ApiRequest r, ApiCall call)
        {
            SweepBoard board = waterBoard;
            SweepPlan plan = (board != null) ? board.Plan : null;
            return ApiResponse.Json(new JsonObject
            {
                { "running", waterRunning },
                { "wanted", waterWanted },
                { "plan", (plan == null) ? null : new JsonObject
                    {
                        { "fromHz", plan.LoHz }, { "toHz", plan.HiHz }, { "stepHz", SweepPlan.StepHz }, { "waitMs", plan.WaitMs }, { "listen", plan.Listen }, { "readings", plan.Looks },
                    } },
                { "lineMs", (board != null) ? board.LineMs : 0 },
                { "linesDone", (board != null) ? board.LinesDone : 0 },
                { "newest", (board != null && board.Newest != null) ? ApiLevels(board.Newest) : null },
                { "peaks", (board != null && board.Peak != null) ? ApiLevels(board.Peak) : null },
                { "waits", WaterWaits },
            });
        }

        private ApiResponse ApiWaterStart(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            string problem = null;
            long lo = settings.WaterFromHz, hi = settings.WaterToHz;
            bool typed = b.Has("fromHz") || b.Has("toHz");
            if (typed && (!b.TryLong("fromHz", out lo, ref problem) | !b.TryLong("toHz", out hi, ref problem)))
            {
                return ApiBad(problem ?? "Give both ends: {\"fromHz\": 144000000, \"toHz\": 148000000}.");
            }
            int wait = settings.WaterWaitMs;
            if (b.Has("waitMs") && (!b.TryInt("waitMs", out wait, ref problem) || Array.IndexOf(WaterWaits, wait) < 0))
            {
                return ApiBad("\"waitMs\" must be one of " + string.Join(", ", Array.ConvertAll(WaterWaits, x => x.ToString(CultureInfo.InvariantCulture))) + ".");
            }
            bool listen = settings.WaterListen;
            if (b.Has("listen") && !b.TryBool("listen", out listen, ref problem))
            {
                return ApiBad(problem);
            }
            if (typed)
            {
                if (hi < lo)
                {
                    long swap = lo;
                    lo = hi;
                    hi = swap;
                }
                string why = SweepPlan.Problem(lo - lo % SweepPlan.StepHz, hi);
                if (why != null)
                {
                    return ApiBad(why);
                }
                settings.WaterFromHz = lo;
                settings.WaterToHz = hi;
                settings.WaterRange = WaterRanges.Length - 1;
                waterRange.Choose(settings.WaterRange);
                ShowWaterRange();
            }
            settings.WaterWaitMs = wait;
            waterWait.Choose(Array.IndexOf(WaterWaits, wait));
            settings.WaterListen = listen;
            waterListen.Checked = listen;
            SaveSettings();
            StartWater(false);
            return ApiAsked(call, "SWEEP:" + Connection.SweepStartWord);
        }

        private ApiResponse ApiWaterStop(ApiRequest r, ApiCall call)
        {
            if (!waterWanted && !waterAsking && !waterRunning)
            {
                return ApiOk(new JsonObject { { "running", false } });
            }
            StopWater(null, Tone.None);
            return ApiAsked(call, "SWEEP:" + Connection.SweepStopWord);
        }

        // ------------------------------------------------------------------
        // The crossband

        private string ApiCrossState()
        {
            string[] words = { "off", "listening", "out", "back", "timed out" };
            return crossRunning ? words[(int)crossState] : "off";
        }

        private JsonObject ApiCrossband()
        {
            CrossbandPlan p = settings.Crossband;
            return new JsonObject
            {
                { "running", crossRunning },
                { "state", ApiCrossState() },
                { "in", new JsonObject { { "hz", p.InHz }, { "tone", p.InTone }, { "mode", p.InMode } } },
                { "out", new JsonObject { { "hz", p.OutHz }, { "tone", p.OutTone }, { "mode", p.OutMode }, { "powerMw", p.PowerMw } } },
                { "both", p.Both },
                { "back", new JsonObject { { "inHz", p.BackInHz }, { "inTone", p.BackInTone }, { "outHz", p.BackOutHz }, { "outTone", p.BackOutTone }, { "powerMw", p.BackPowerMw } } },
                { "squelch", p.Squelch },
                { "hangMs", p.HangMs },
                { "level", p.Level },
                { "record", settings.CrossbandRecord },
            };
        }

        // A frequency, tone, mode or power of one side; what is not given stays.
        private static void ApiCrossSide(JsonObject side, string prefix, ref long hz, ref string tone, ref string problem)
        {
            string hzKey = (prefix.Length > 0) ? prefix + "Hz" : "hz", toneKey = (prefix.Length > 0) ? prefix + "Tone" : "tone";
            long n;
            if (side.Has(hzKey) && side.TryLong(hzKey, out n, ref problem))
            {
                hz = n;
            }
            if (side.Has(toneKey))
            {
                string typed = side.Text(toneKey) ?? "?", read;
                if (NewChannel.TryParseTone(typed, out read) || NewChannel.TryParseTone(NewChannel.ToneText(typed), out read))
                {
                    tone = read;
                }
                else
                {
                    problem = problem ?? "\"" + toneKey + "\": a tone like \"100.0\" or \"D023\", or \"0\" for none.";
                }
            }
        }

        private static void ApiCrossMode(JsonObject side, ref string mode, ref string problem)
        {
            if (side.Has("mode"))
            {
                string typed = side.Text("mode");
                if (Array.IndexOf(CrossWidths, typed) < 0)
                {
                    problem = problem ?? "\"mode\" must be \"FMW\" or \"FMN\".";
                    return;
                }
                mode = typed;
            }
        }

        private static void ApiCrossPower(JsonObject side, ref int mw, ref string problem)
        {
            int n;
            if (side.Has("powerMw") && side.TryInt("powerMw", out n, ref problem))
            {
                if (!RadioSettings.IsPowerLevel(n))
                {
                    problem = problem ?? "\"powerMw\" must be one of " + string.Join(", ", Array.ConvertAll(RadioSettings.PowerLevels, x => x.ToString(CultureInfo.InvariantCulture))) + ".";
                    return;
                }
                mw = n;
            }
        }

        private ApiResponse ApiCrossStart(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            LinkSnapshot now = Fresh();
            if (now != null && !now.Radio.KnowsCrossband)
            {
                return ApiNeedsFirmware(Connection.FirmwareForCrossband);
            }
            if (crossWanted)
            {
                return ApiResponse.Error(409, "The crossband is running. Stop it first.");
            }
            CrossbandPlan p = CrossbandPlan.FromSetting(settings.Crossband.SettingText());
            long wasIn = p.InHz, wasOut = p.OutHz;
            string problem = null;
            JsonObject side = b["in"] as JsonObject;
            if (side != null)
            {
                ApiCrossSide(side, "", ref p.InHz, ref p.InTone, ref problem);
                ApiCrossMode(side, ref p.InMode, ref problem);
            }
            side = b["out"] as JsonObject;
            if (side != null)
            {
                ApiCrossSide(side, "", ref p.OutHz, ref p.OutTone, ref problem);
                ApiCrossMode(side, ref p.OutMode, ref problem);
                ApiCrossPower(side, ref p.PowerMw, ref problem);
            }
            side = b["back"] as JsonObject;
            // A side given another frequency is simplex on it, unless a repeater's other one is given too.
            if (p.InHz != wasIn && (side == null || !side.Has("outHz")))
            {
                p.BackOutHz = p.InHz;
            }
            if (p.OutHz != wasOut && (side == null || !side.Has("inHz")))
            {
                p.BackInHz = p.OutHz;
            }
            if (side != null)
            {
                ApiCrossSide(side, "in", ref p.BackInHz, ref p.BackInTone, ref problem);
                ApiCrossSide(side, "out", ref p.BackOutHz, ref p.BackOutTone, ref problem);
                ApiCrossPower(side, ref p.BackPowerMw, ref problem);
            }
            bool both = p.Both, record = settings.CrossbandRecord;
            int squelch = p.Squelch, hang = p.HangMs, level = p.Level;
            if (b.Has("both")) { b.TryBool("both", out both, ref problem); }
            if (b.Has("record")) { b.TryBool("record", out record, ref problem); }
            if (b.Has("squelch") && b.TryInt("squelch", out squelch, ref problem) && (squelch < CrossbandPlan.SquelchLeast || squelch > RadioSettings.SquelchMax)) { problem = problem ?? "\"squelch\": 2 to 21."; }
            if (b.Has("hangMs") && b.TryInt("hangMs", out hang, ref problem) && Array.IndexOf(CrossHangs, hang) < 0) { problem = problem ?? "\"hangMs\" must be one of 0, 500, 1000, 2000, 3000, 5000."; }
            if (b.Has("level") && b.TryInt("level", out level, ref problem) && (level < CrossbandPlan.LevelLeast || level > CrossbandPlan.LevelMost)) { problem = problem ?? "\"level\": 10 to 100."; }
            p.Both = both;
            p.Squelch = squelch;
            p.HangMs = hang;
            p.Level = level;
            problem = problem ?? p.Problem();
            if (problem != null)
            {
                return ApiBad(problem);
            }
            settings.Crossband = p;
            settings.CrossbandRecord = crossRecord.Checked = record;
            FillCross();
            SaveSettings();
            StartCross();
            return ApiAsked(call, "XBAND:" + Connection.CrossbandStartWord);
        }

        private ApiResponse ApiCrossStop(ApiRequest r, ApiCall call)
        {
            if (!crossWanted && !crossRunning)
            {
                return ApiOk(ApiCrossband());
            }
            StopCross(null, Tone.None);
            return ApiAsked(call, "XBAND:" + Connection.CrossbandStopWord);
        }

        // ------------------------------------------------------------------
        // Settings

        private JsonObject ApiSettings()
        {
            double lat, lon;
            MyLocation(out lat, out lon);
            var modes = new List<string>();
            foreach (SstvMode m in SstvMode.All)
            {
                modes.Add(m.Name);
            }
            return new JsonObject
            {
                { "units", settings.Metric ? "metric" : "imperial" },
                { "weatherTemperature", settings.WeatherCelsius ? "celsius" : "fahrenheit" },
                { "radioTemperature", settings.RadioCelsius ? "celsius" : "fahrenheit" },
                { "location", settings.HasMyLocation ? new JsonObject { { "latitude", settings.MyLatitude }, { "longitude", settings.MyLongitude } } : null },
                { "locationInUse", double.IsNaN(lat) ? null : new JsonObject { { "latitude", lat }, { "longitude", lon }, { "from", settings.HasMyLocation ? "typed" : "radio" } } },
                { "messageSound", settings.SoundOnMessage },
                { "messageFlash", settings.FlashOnMessage },
                { "listen", settings.Listen },
                { "volume", settings.Volume },
                { "volumeMost", SoundShaper.VolumeMax },
                { "softenFm", settings.SoftenFm },
                { "record", settings.Record },
                { "recordSkipPackets", settings.RecordSkipPackets },
                { "recordShortestSeconds", settings.RecordShortestSeconds },
                { "recordShortestChoices", ShortestChoicesSeconds },
                { "playbackVolume", settings.PlaybackVolume },
                { "picturesReceive", settings.PicturesReceive },
                { "pictureMode", settings.PictureMode },
                { "pictureModes", modes },
                { "pictureCallsign", settings.PictureCallsign },
                { "talkMicrophone", settings.TalkMicrophone },
                { "talkMicrophones", talkMicNames },
                { "talkFile", settings.TalkFile },
                { "talkLevel", settings.TalkLevel },
                { "dmrLookUpNames", settings.DmrLookUpNames },
            };
        }

        // Everything given is checked first; then each is done as its control on the page would.
        private ApiResponse ApiPutSettings(ApiRequest r, ApiCall call)
        {
            ApiResponse bad;
            JsonObject b = ApiBody(r, out bad);
            if (b == null)
            {
                return bad;
            }
            var todo = new List<Action>();
            string problem = null;
            bool flag;
            int n;

            foreach (KeyValuePair<string, object> kv in b)
            {
                switch (kv.Key)
                {
                    case "units":
                    case "weatherTemperature":
                    case "radioTemperature":
                    case "location":
                    case "messageSound":
                    case "messageFlash":
                    case "listen":
                    case "volume":
                    case "softenFm":
                    case "record":
                    case "recordSkipPackets":
                    case "recordShortestSeconds":
                    case "playbackVolume":
                    case "picturesReceive":
                    case "pictureMode":
                    case "pictureCallsign":
                    case "talkMicrophone":
                    case "talkFile":
                    case "talkLevel":
                    case "dmrLookUpNames":
                        break;
                    default:
                        return ApiBad("\"" + kv.Key + "\" is not a setting the API changes. GET /api/settings shows them.");
                }
            }

            if (b.Has("units"))
            {
                string u = b.Text("units");
                if (u != "metric" && u != "imperial")
                {
                    return ApiBad("\"units\": \"metric\" or \"imperial\".");
                }
                bool metric = u == "metric";
                todo.Add(() =>
                {
                    settings.Metric = metric;
                    unitChoice.Follow(metric ? 1 : 0);
                    SaveSettings();
                    RefreshEverything();
                });
            }
            if (b.Has("weatherTemperature"))
            {
                string u = b.Text("weatherTemperature");
                if (u != "celsius" && u != "fahrenheit")
                {
                    return ApiBad("\"weatherTemperature\": \"celsius\" or \"fahrenheit\".");
                }
                bool celsius = u == "celsius";
                todo.Add(() =>
                {
                    settings.WeatherCelsius = celsius;
                    weatherChoice.Follow(celsius ? 1 : 0);
                    SaveSettings();
                    RefreshEverything();
                });
            }
            if (b.Has("radioTemperature"))
            {
                string u = b.Text("radioTemperature");
                if (u != "celsius" && u != "fahrenheit")
                {
                    return ApiBad("\"radioTemperature\": \"celsius\" or \"fahrenheit\".");
                }
                bool celsius = u == "celsius";
                todo.Add(() =>
                {
                    settings.RadioCelsius = celsius;
                    radioHeatChoice.Follow(celsius ? 1 : 0);
                    SaveSettings();
                    header.SetCelsius(celsius);
                });
            }
            if (b.Has("location"))
            {
                var place = b["location"] as JsonObject;
                if (b["location"] == null)
                {
                    todo.Add(() =>
                    {
                        typedPlace.Text = "";
                        settings.MyLatitude = settings.MyLongitude = double.NaN;
                        SaveSettings();
                        RefreshEverything();
                    });
                }
                else
                {
                    double lat, lon;
                    if (place == null || !place.TryDouble("latitude", out lat, ref problem) || !place.TryDouble("longitude", out lon, ref problem) ||
                        Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
                    {
                        return ApiBad("\"location\": {\"latitude\": 33.4484, \"longitude\": -112.074}, or null for the radio's own.");
                    }
                    todo.Add(() =>
                    {
                        settings.MyLatitude = lat;
                        settings.MyLongitude = lon;
                        typedPlace.Text = Geo.FormatLatLon(lat, lon);
                        SaveSettings();
                        RefreshEverything();
                    });
                }
            }
            if (b.TryBool("messageSound", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    settings.SoundOnMessage = v;
                    messageSoundTick.Checked = v;
                    SaveSettings();
                });
            }
            if (b.TryBool("dmrLookUpNames", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    dmrLookUpTick.Checked = v;
                    SetDmrLookUp(v);
                });
            }
            if (b.TryBool("messageFlash", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    settings.FlashOnMessage = v;
                    messageFlashTick.Checked = v;
                    SaveSettings();
                });
            }
            if (b.TryBool("listen", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    listenSwitch.Checked = v;
                    if (settings.Listen != v)
                    {
                        SetListening(v);
                    }
                });
            }
            if (b.Has("volume"))
            {
                if (!b.TryInt("volume", out n, ref problem) || n < 0 || n > SoundShaper.VolumeMax)
                {
                    return ApiBad("\"volume\": 0 to " + SoundShaper.VolumeMax.ToString(CultureInfo.InvariantCulture) + ".");
                }
                int v = n;
                todo.Add(() => SetVolume(v));
            }
            if (b.TryBool("softenFm", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    settings.SoftenFm = v;
                    softenTick.Checked = v;
                    SoundChanged();
                });
            }
            if (b.TryBool("record", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    if (settings.Record != v)
                    {
                        settings.Record = v;
                        SaveSettings();
                        TellRecorder();
                        AddDetail(v ? "API: recording is on: each time the radio's squelch opens, what it hears is saved." : "API: recording is off.");
                        RefreshRecordingsNow();
                    }
                });
            }
            if (b.TryBool("recordSkipPackets", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    settings.RecordSkipPackets = v;
                    skipPackets.Checked = v;
                    SaveSettings();
                    TellRecorder();
                });
            }
            if (b.Has("recordShortestSeconds"))
            {
                if (!b.TryInt("recordShortestSeconds", out n, ref problem) || Array.IndexOf(ShortestChoicesSeconds, n) < 0)
                {
                    return ApiBad("\"recordShortestSeconds\" must be one of " + string.Join(", ", Array.ConvertAll(ShortestChoicesSeconds, x => x.ToString(CultureInfo.InvariantCulture))) + ".");
                }
                int v = n;
                todo.Add(() =>
                {
                    settings.RecordShortestSeconds = v;
                    shortestChoice.Choose(Array.IndexOf(ShortestChoicesSeconds, v));
                    SaveSettings();
                    TellRecorder();
                });
            }
            if (b.Has("playbackVolume"))
            {
                if (!b.TryInt("playbackVolume", out n, ref problem) || n < 0 || n > SoundShaper.VolumeMax)
                {
                    return ApiBad("\"playbackVolume\": 0 to " + SoundShaper.VolumeMax.ToString(CultureInfo.InvariantCulture) + ".");
                }
                int v = n;
                todo.Add(() =>
                {
                    settings.PlaybackVolume = v;
                    deck.Knob.Follow(v);
                    SaveSettings();
                    worker?.SetClipVolume(v);
                });
            }
            if (b.TryBool("picturesReceive", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    if (settings.PicturesReceive != v)
                    {
                        receiveTick.Checked = v;
                        OnReceivePicturesChanged();
                    }
                });
            }
            if (b.Has("pictureMode"))
            {
                string name = b.Text("pictureMode");
                int at = Array.FindIndex(SstvMode.All, m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
                if (at < 0)
                {
                    return ApiBad("\"pictureMode\" must be one of " + string.Join(", ", Array.ConvertAll(SstvMode.All, m => m.Name)) + ".");
                }
                todo.Add(() =>
                {
                    settings.PictureMode = SstvMode.All[at].Name;
                    sendModeChoice.Choose(at);
                    SaveSettings();
                });
            }
            if (b.TryBool("pictureCallsign", out flag, ref problem))
            {
                bool v = flag;
                todo.Add(() =>
                {
                    settings.PictureCallsign = v;
                    callsignTick.Checked = v;
                    SaveSettings();
                });
            }
            if (b.Has("talkMicrophone"))
            {
                string name = b.Text("talkMicrophone") ?? "";
                int at = talkMicNames.IndexOf(name);
                if (at < 0)
                {
                    return ApiBad("\"talkMicrophone\" must be one of the names in \"talkMicrophones\" (\"\" for the one Windows uses).");
                }
                todo.Add(() =>
                {
                    settings.TalkMicrophone = name;
                    talkMicChoice.Choose(at);
                    SaveSettings();
                });
            }
            if (b.Has("talkFile"))
            {
                string path = (b.Text("talkFile") ?? "").Trim();
                if (path.Length > 0 && !File.Exists(path))
                {
                    return ApiBad("There is no file " + path + " on this PC.");
                }
                todo.Add(() => SetTalkFile(path));
            }
            if (b.Has("talkLevel"))
            {
                if (!b.TryInt("talkLevel", out n, ref problem) || n < Settings.TalkLevelLeast || n > Settings.TalkLevelMost)
                {
                    return ApiBad("\"talkLevel\": " + Settings.TalkLevelLeast.ToString(CultureInfo.InvariantCulture) + " to " + Settings.TalkLevelMost.ToString(CultureInfo.InvariantCulture) + " (percent).");
                }
                int v = n;
                todo.Add(() =>
                {
                    settings.TalkLevel = v;
                    talkLevelSlider.Follow(v);
                    talkLevelText.Text = LevelWord(v);
                    SaveSettings();
                    worker?.SetTalkLevel(v);
                    talkTestMeter.Enough = LevelMeter.Db(TalkLevel.HeardEnough(v / 100f));
                });
            }
            if (problem != null)
            {
                return ApiBad(problem);
            }
            foreach (Action a in todo)
            {
                a();
            }
            if (todo.Count > 0)
            {
                settingsArea.Content.Invalidate(true);
            }
            return ApiResponse.Json(ApiSettings());
        }
    }
}
