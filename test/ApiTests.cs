// OpenGD77 Companion tests: the API's web server (core/ApiServer.cs), its
// networks (core/ApiNetwork.cs) and JSON (core/Json.cs), with a handler of
// the tests' own in place of the window. Run alone with: dotnet run -c Release -- api

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    internal static class ApiTests
    {
        private const string Password = "correct horse";

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, what);
        }

        public static void Run()
        {
            JsonChecks();
            DmrJsonChecks();
            NetworkChecks();
            ServerChecks();
        }

        // ------------------------------------------------------------------

        private static void JsonChecks()
        {
            var o = new JsonObject { { "a", 1 }, { "b", "x\"y\n" }, { "c", new List<object> { true, null, 2.5 } }, { "d", double.NaN }, { "e", new DateTime(2026, 12, 12, 15, 4, 5, DateTimeKind.Utc) } };
            string text = Json.Write(o);
            Check(text == "{\"a\":1,\"b\":\"x\\\"y\\n\",\"c\":[true,null,2.5],\"d\":null,\"e\":\"2026-12-12T15:04:05.000Z\"}", "JSON written: " + text);
            var back = Json.Parse(text) as JsonObject;
            Check(back != null && (long)back["a"] == 1 && back.Text("b") == "x\"y\n" && ((List<object>)back["c"]).Count == 3 && back["d"] == null, "JSON read back as it was written");
            Check(Json.Parse("{\"u\":\"\\u00e9\\/\"}") is JsonObject && ((JsonObject)Json.Parse("{\"u\":\"\\u00e9\\/\"}")).Text("u") == "é/", "JSON escapes are read");
            Check(Json.Parse("-12") is long && Json.Parse("1e3") is double && Json.Parse("146.52") is double, "whole numbers are long, others double");
            foreach (string bad in new[] { "{", "{\"a\" 1}", "[1,]", "tru", "{\"a\":1} x", "\"abc", "{'a':1}" })
            {
                bool threw = false;
                try
                {
                    Json.Parse(bad);
                }
                catch (FormatException)
                {
                    threw = true;
                }
                Check(threw, "not JSON is refused: " + bad);
            }
            var nested = new StringBuilder();
            for (int i = 0; i < 200; i++)
            {
                nested.Append('[');
            }
            bool deep = false;
            try
            {
                Json.Parse(nested.ToString());
            }
            catch (FormatException)
            {
                deep = true;
            }
            Check(deep, "JSON nested 200 deep is refused, not a stack overflow");
            string problem = null;
            long l;
            var q = (JsonObject)Json.Parse("{\"n\":\"7\",\"m\":7.0}");
            Check(!q.TryLong("n", out l, ref problem) && problem != null, "a number in quotes is not taken as a number");
            problem = null;
            Check(q.TryLong("m", out l, ref problem) && l == 7, "7.0 is the whole number 7");
        }

        // A DMR call and a caller as GET /api/dmr/calls and /api/dmr/callers give them.
        private static void DmrJsonChecks()
        {
            var known = new DmrIdRecord { Id = 3104123, Callsign = "W7ABC", FirstName = "Kevin", LastName = "Jones", City = "Phoenix", State = "Arizona", Country = "United States" };
            var c = new DmrCall
            {
                StartUtc = new DateTime(2026, 12, 13, 21, 2, 11, 250, DateTimeKind.Utc), Ms = 14000, Id = 3104123, To = 3104, Slot = 1, ColourCode = 1,
                FrequencyHz = 449625000, Channel = "AZ Statewide", RadioName = "", Dbm = -73,
            };
            var o = Json.Parse(Json.Write(DmrJson.Call(c, known, "", "a.wav"))) as JsonObject;
            Check(o != null && o.Text("key") == "20261213210211250-3104123" && o.Text("callsign") == "W7ABC" && o.Text("name") == "Kevin" &&
                  o.Text("caller") == "W7ABC Kevin" && o.Text("from") == "Phoenix, Arizona" && o.Text("talkGroupName") == "Arizona" &&
                  o.Text("channel") == "AZ Statewide" && o.Text("recording") == "a.wav" && o.Text("start") == "2026-12-13T21:02:11.250Z",
                  "a DMR call in JSON: " + Json.Write(o));
            Check(o != null && Convert.ToInt64(o["talkGroup"]) == 3104 && Convert.ToInt64(o["dbm"]) == -73 && Convert.ToInt64(o["slot"]) == 1 &&
                  Equals(o["private"], false) && Equals(o["talking"], false), "its numbers and flags");
            c.Private = c.ForMe = true;
            c.To = 3104555;
            c.Dbm = DmrCall.NoSignal;
            o = Json.Parse(Json.Write(DmrJson.Call(c, null, "", null))) as JsonObject;
            Check(o != null && o["talkGroup"] == null && Convert.ToInt64(o["to"]) == 3104555 && Equals(o["forMe"], true) && o["dbm"] == null &&
                  o["callsign"] == null && o.Text("caller") == "ID 3104123" && o["recording"] == null, "a private call to me, nobody known: " + Json.Write(o));
            o = Json.Parse(Json.Write(DmrJson.Caller(3104123, known))) as JsonObject;
            Check(o != null && Equals(o["known"], true) && o.Text("lastName") == "Jones" && o.Text("country") == "United States", "a caller the list knows");
            o = Json.Parse(Json.Write(DmrJson.Caller(1, null))) as JsonObject;
            Check(o != null && Equals(o["known"], false) && o["callsign"] == null && o.Text("from") == "", "one it does not");
        }

        // ------------------------------------------------------------------

        private static void NetworkChecks()
        {
            string problem;
            List<ApiNetwork> nets = ApiNetworks.Parse("192.168.115.*", out problem);
            Check(nets != null && nets.Count == 1 && nets[0].ToString() == "192.168.115.0/24", "192.168.115.* is 192.168.115.0/24");
            Check(ApiNetworks.Allows(nets, IPAddress.Parse("192.168.115.7")), "192.168.115.7 is let in");
            Check(!ApiNetworks.Allows(nets, IPAddress.Parse("192.168.116.7")), "192.168.116.7 is not");
            Check(!ApiNetworks.Allows(nets, IPAddress.Parse("8.8.8.8")), "an address on the internet is not");
            Check(ApiNetworks.Allows(nets, IPAddress.Loopback) && ApiNetworks.Allows(nets, IPAddress.IPv6Loopback), "this PC always is");
            Check(ApiNetworks.Allows(nets, IPAddress.Parse("192.168.115.7").MapToIPv6()), "an IPv4 address carried as IPv6 is read as IPv4");
            Check(ApiNetworks.Allows(new List<ApiNetwork>(), IPAddress.Loopback) && !ApiNetworks.Allows(new List<ApiNetwork>(), IPAddress.Parse("192.168.115.7")),
                  "with no network, this PC only");
            nets = ApiNetworks.Parse("10.0.0.0/8, 192.168.1.5; 172.16.*.*", out problem);
            Check(nets != null && nets.Count == 3 && ApiNetworks.Allows(nets, IPAddress.Parse("10.200.1.1")) && ApiNetworks.Allows(nets, IPAddress.Parse("192.168.1.5")) &&
                  !ApiNetworks.Allows(nets, IPAddress.Parse("192.168.1.6")) && ApiNetworks.Allows(nets, IPAddress.Parse("172.16.9.9")), "several networks, and one address");
            nets = ApiNetworks.Parse("192.168.115.77/24", out problem);
            Check(nets != null && nets[0].ToString() == "192.168.115.0/24", "a network typed with a host's address is that host's network");
            foreach (string bad in new[] { "192.168.*.1", "192.168.115", "10.1", "192.168.115.0/33", "fred", "*.*.*.*.*" })
            {
                Check(ApiNetworks.Parse(bad, out problem) == null && problem != null, "not a network: " + bad);
            }
            nets = ApiNetworks.Parse("   ", out problem);
            Check(nets != null && nets.Count == 0, "nothing typed is no network");
            List<ApiNetwork> found = ApiNetworks.Detect();
            Check(found != null, "this PC's networks are looked up without failing (" + found.Count + " found: " + ApiNetworks.Describe(found) + ")");
        }

        // ------------------------------------------------------------------

        private sealed class EchoHandler : IApiHandler
        {
            public readonly List<string> Events = new List<string>();

            public ApiResponse Handle(ApiRequest r)
            {
                if (r.Path == "/api/slow")
                {
                    Thread.Sleep(200);
                }
                if (r.Path == "/api/stream")
                {
                    return new ApiResponse
                    {
                        ContentType = "text/plain",
                        Streamer = s =>
                        {
                            for (int i = 0; i < 3; i++)
                            {
                                byte[] b = Encoding.ASCII.GetBytes("part" + i + ";");
                                s.Write(b, 0, b.Length);
                            }
                        },
                    };
                }
                if (r.Path == "/api/boom")
                {
                    throw new InvalidOperationException("boom");
                }
                return ApiResponse.Json(new JsonObject
                {
                    { "method", r.Method }, { "path", r.Path }, { "body", r.BodyText }, { "client", r.Client },
                    { "segments", new List<string>(r.Segments) }, { "q", r.QueryValue("q") },
                });
            }

            public ApiResponse SocketWanted(ApiRequest r)
            {
                return (r.Path == "/api/events") ? null : ApiResponse.Error(404, "no");
            }

            public void SocketOpened(ApiSocket s)
            {
                lock (Events)
                {
                    Events.Add("open");
                }
                s.Send("hello");
            }

            public void SocketText(ApiSocket s, string text)
            {
                s.Send("echo:" + text);
            }

            public void SocketBinary(ApiSocket s, byte[] data)
            {
                s.Send(data);
            }

            public void SocketClosed(ApiSocket s)
            {
                lock (Events)
                {
                    Events.Add("closed");
                }
            }
        }

        private sealed class Reply
        {
            public int Status;
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Body = "";
            public long Ms;
        }

        private static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        private static void ServerChecks()
        {
            string problem;
            List<ApiNetwork> nets = ApiNetworks.Parse("192.0.2.0/24", out problem);   // a documentation network: nothing real on it
            var handler = new EchoHandler();

            var shortOne = new ApiServer(FreePort(), "short", nets, handler);
            Check(!shortOne.Start(out problem) && problem.Contains("at least"), "a password shorter than " + ApiServer.LeastPassword + " characters is refused: " + problem);

            int port = FreePort();
            var server = new ApiServer(port, Password, nets, handler);
            var said = new List<string>();
            server.Detail += t =>
            {
                lock (said)
                {
                    said.Add(t);
                }
            };
            var troubles = new List<Exception>();
            server.Problem += e =>
            {
                lock (troubles)
                {
                    troubles.Add(e);
                }
            };
            Check(server.Start(out problem), "the server starts on port " + port + (problem != null ? ": " + problem : ""));
            try
            {
                var twice = new ApiServer(port, Password, nets, handler);
                Check(!twice.Start(out problem) && problem != null && problem.Contains("in use"), "a port in use is said in words: " + problem);

                string bearer = "Authorization: Bearer " + Password + "\r\n";

                Reply r = Ask(port, "GET /api/status HTTP/1.1\r\nHost: x\r\n\r\n");
                Check(r.Status == 401 && r.Headers.ContainsKey("WWW-Authenticate") && r.Body.Contains("password"), "no password: 401, with a Basic challenge (" + r.Status + ")");
                Check(r.Ms < 800, "a request with no password is not held up (" + r.Ms + " ms)");

                r = Ask(port, "GET /api/status HTTP/1.1\r\nHost: x\r\nAuthorization: Bearer wrong one\r\n\r\n");
                Check(r.Status == 401, "a wrong password: 401");
                Check(r.Ms >= ApiServer.WrongDelayMs - 50, "a wrong password is answered a second late (" + r.Ms + " ms)");

                r = Ask(port, "GET /api/status HTTP/1.1\r\nHost: x\r\n" + bearer + "\r\n");
                var o = Json.Parse(r.Body) as JsonObject;
                Check(r.Status == 200 && o != null && o.Text("path") == "/api/status" && o.Text("client") == "127.0.0.1", "Bearer with the password: 200 (" + r.Status + " " + r.Body + ")");
                Check(r.Headers.ContainsKey("Access-Control-Allow-Origin") && r.Headers["Cache-Control"] == "no-store", "CORS and no-store on every answer");

                string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes("anyone:" + Password));
                r = Ask(port, "GET /api/x HTTP/1.1\r\nAuthorization: Basic " + basic + "\r\n\r\n");
                Check(r.Status == 200, "Basic, any user name, with the password: 200");
                r = Ask(port, "GET /api/x?password=" + Uri.EscapeDataString(Password) + "&q=a%20b+c HTTP/1.1\r\n\r\n");
                o = Json.Parse(r.Body) as JsonObject;
                Check(r.Status == 200 && o.Text("q") == "a b c", "?password= works, and the query is decoded (" + r.Status + ")");

                r = Ask(port, "OPTIONS /api/x HTTP/1.1\r\nOrigin: https://example.org\r\nAccess-Control-Request-Method: POST\r\nAccess-Control-Request-Headers: authorization\r\nAccess-Control-Request-Private-Network: true\r\n\r\n");
                Check(r.Status == 204 && r.Headers.ContainsKey("Access-Control-Allow-Headers") && r.Headers["Access-Control-Allow-Headers"].Contains("Authorization") &&
                      r.Headers.ContainsKey("Access-Control-Allow-Private-Network"), "a browser's preflight needs no password and allows Authorization (" + r.Status + ")");

                r = Ask(port, "GET /api/stations/W7ABC%2D9/track HTTP/1.1\r\n" + bearer + "\r\n");
                o = Json.Parse(r.Body) as JsonObject;
                Check(o != null && ((List<object>)o["segments"]).Count == 4 && (string)((List<object>)o["segments"])[2] == "W7ABC-9", "the path's parts are decoded one by one");

                // Two requests on one connection, and a body after 100-continue, and one in chunks.
                using (var c = new TcpClient("127.0.0.1", port))
                {
                    var s = c.GetStream();
                    s.ReadTimeout = 5000;
                    Send(s, "GET /api/one HTTP/1.1\r\n" + bearer + "\r\n");
                    Reply one = Read(s);
                    Send(s, "POST /api/two HTTP/1.1\r\n" + bearer + "Content-Length: 11\r\nExpect: 100-continue\r\n\r\n");
                    Reply cont = Read(s);
                    Send(s, "{\"a\":\"bc\"}\n");
                    Reply two = Read(s);
                    Send(s, "POST /api/three HTTP/1.1\r\n" + bearer + "Transfer-Encoding: chunked\r\n\r\n5\r\nhello\r\n6\r\n world\r\n0\r\n\r\n");
                    Reply three = Read(s);
                    Check(one.Status == 200 && cont.Status == 100 && two.Status == 200 && ((JsonObject)Json.Parse(two.Body)).Text("body") == "{\"a\":\"bc\"}\n",
                          "keep-alive: a second request on the same connection, its body after 100 Continue");
                    Check(three.Status == 200 && ((JsonObject)Json.Parse(three.Body)).Text("body") == "hello world", "a body sent in chunks");
                }

                r = Ask(port, "GET /api/boom HTTP/1.1\r\n" + bearer + "\r\n");
                Check(r.Status == 500 && troubles.Count == 1, "something going wrong in the program is a 500, and reported");

                r = Ask(port, "GET /api/stream HTTP/1.1\r\n" + bearer + "\r\n");
                Check(r.Status == 200 && r.Body == "part0;part1;part2;", "a streamed answer arrives whole, in chunks: " + r.Body);

                r = Ask(port, "POST /api/big HTTP/1.1\r\n" + bearer + "Content-Length: " + (ApiServer.MostBodyBytes + 1) + "\r\n\r\n");
                Check(r.Status == 413, "a body too large is refused before it is read (" + r.Status + ")");
                r = Ask(port, "NONSENSE\r\n\r\n");
                Check(r.Status == 400, "not HTTP: 400");

                // Tickets.
                string ticket = server.NewTicket();
                r = Ask(port, "GET /api/x?ticket=" + ticket + " HTTP/1.1\r\n\r\n");
                Check(r.Status == 200, "a ticket stands for the password");
                r = Ask(port, "GET /api/x?ticket=0123456789abcdef HTTP/1.1\r\nX-Forwarded-For: 203.0.113.50\r\n\r\n");
                Check(r.Status == 401, "a ticket that is not one is refused");

                // Lockout: five wrong from one client behind a proxy lock it out, not the next client.
                Reply last = null;
                for (int i = 0; i < ApiServer.ClientWrongMost; i++)
                {
                    last = Ask(port, "GET /api/x HTTP/1.1\r\nX-Forwarded-For: 198.51.100.1, 203.0.113.7\r\nAuthorization: Bearer guess" + i + "\r\n\r\n");
                }
                Reply locked = Ask(port, "GET /api/x HTTP/1.1\r\nX-Forwarded-For: 203.0.113.7\r\n" + bearer + "\r\n");
                Check(last.Status == 401 && locked.Status == 429 && locked.Headers.ContainsKey("Retry-After"),
                      "five wrong passwords from one client lock it out, the right one too (" + locked.Status + "), counted by the proxy's last address");
                Reply other = Ask(port, "GET /api/x HTTP/1.1\r\nX-Forwarded-For: 203.0.113.8\r\n" + bearer + "\r\n");
                Check(other.Status == 200, "another client through the same proxy is not locked out");
                bool sayLock;
                lock (said)
                {
                    sayLock = said.Exists(t => t.Contains("locked out")) && said.Exists(t => t.Contains("203.0.113.7"));
                }
                Check(sayLock, "the lockout is said in Details, with the client");

                // WebSocket.
                WebSocketChecks(port, handler);

                // Refused address: this PC's own address on its network, when it has one outside the networks allowed.
                IPAddress own = null;
                foreach (ApiNetwork n in ApiNetworks.Detect())
                {
                    if (n.Own != null && !ApiNetworks.Allows(nets, n.Own))
                    {
                        own = n.Own;
                    }
                }
                if (own != null)
                {
                    bool closed = false;
                    try
                    {
                        using (var c = new TcpClient(own.ToString(), port))
                        {
                            var s = c.GetStream();
                            s.ReadTimeout = 3000;
                            Send(s, "GET /api/x HTTP/1.1\r\n" + bearer + "\r\n");
                            closed = s.Read(new byte[100], 0, 100) == 0;
                        }
                    }
                    catch (System.IO.IOException)
                    {
                        closed = true;
                    }
                    catch (SocketException)
                    {
                        closed = true;
                    }
                    Check(closed, "a connection from " + own + ", outside the networks allowed, is hung up on with the password and all");
                }
                else
                {
                    Console.WriteLine("  (no address of this PC outside 192.0.2.0/24 to try a refused connection from)");
                }
            }
            finally
            {
                server.Stop();
            }
            bool gone = false;
            try
            {
                using (var c = new TcpClient("127.0.0.1", port))
                {
                }
            }
            catch (SocketException)
            {
                gone = true;
            }
            Check(gone, "stopped, it no longer listens");
        }

        private static void WebSocketChecks(int port, EchoHandler handler)
        {
            string key = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            using (var c = new TcpClient("127.0.0.1", port))
            {
                var s = c.GetStream();
                s.ReadTimeout = 5000;
                Send(s, "GET /api/nothing HTTP/1.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: " + key + "\r\nSec-WebSocket-Version: 13\r\n\r\n");
                Reply refused = Read(s);
                Check(refused.Status == 401, "a WebSocket with no password is refused (" + refused.Status + ")");
            }
            using (var c = new TcpClient("127.0.0.1", port))
            {
                var s = c.GetStream();
                s.ReadTimeout = 5000;
                Send(s, "GET /api/events?password=" + Uri.EscapeDataString(Password) + " HTTP/1.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: " + key + "\r\nSec-WebSocket-Version: 13\r\n\r\n");
                Reply up = Read(s, false);
                string expected;
                using (SHA1 sha = SHA1.Create())
                {
                    expected = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                }
                string accept;
                up.Headers.TryGetValue("Sec-WebSocket-Accept", out accept);
                Check(up.Status == 101 && accept == expected, "a WebSocket opens, with the right accept key (" + up.Status + ")");
                int op;
                byte[] data = ReadFrame(s, out op);
                Check(op == 1 && Encoding.UTF8.GetString(data) == "hello", "the program's first message arrives");
                SendFrame(s, 1, Encoding.UTF8.GetBytes("hi there"), true);
                data = ReadFrame(s, out op);
                Check(op == 1 && Encoding.UTF8.GetString(data) == "echo:hi there", "a text message from the client arrives, its mask taken off");
                // In two parts.
                SendFrame(s, 1, Encoding.UTF8.GetBytes("in "), false);
                SendFrame(s, 0, Encoding.UTF8.GetBytes("parts"), true);
                data = ReadFrame(s, out op);
                Check(Encoding.UTF8.GetString(data) == "echo:in parts", "a message in two frames is put together");
                var big = new byte[70000];
                new Random(1).NextBytes(big);
                SendFrame(s, 2, big, true);
                data = ReadFrame(s, out op);
                Check(op == 2 && data.Length == big.Length && data[69999] == big[69999], "a binary message longer than 65535 bytes goes and comes back");
                SendFrame(s, 9, Encoding.ASCII.GetBytes("p"), true);
                data = ReadFrame(s, out op);
                Check(op == 10 && Encoding.ASCII.GetString(data) == "p", "a ping is answered with a pong");
                SendFrame(s, 8, new byte[] { 3, 232 }, true);
                data = ReadFrame(s, out op);
                Check(op == 8, "a close is answered with a close");
            }
            Thread.Sleep(200);
            lock (handler.Events)
            {
                Check(handler.Events.Contains("open") && handler.Events.Contains("closed"), "the program is told the socket opened and closed");
            }
        }

        // ------------------------------------------------------------------

        private static Reply Ask(int port, string raw)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var c = new TcpClient("127.0.0.1", port))
            {
                var s = c.GetStream();
                s.ReadTimeout = 10000;
                Send(s, raw);
                Reply r = Read(s);
                r.Ms = clock.ElapsedMilliseconds;
                return r;
            }
        }

        private static void Send(NetworkStream s, string text)
        {
            byte[] b = Encoding.UTF8.GetBytes(text);
            s.Write(b, 0, b.Length);
        }

        private static string ReadLine(NetworkStream s)
        {
            var b = new List<byte>();
            while (true)
            {
                int x = s.ReadByte();
                if (x < 0)
                {
                    return b.Count > 0 ? Encoding.UTF8.GetString(b.ToArray()) : null;
                }
                if (x == '\n')
                {
                    if (b.Count > 0 && b[b.Count - 1] == '\r')
                    {
                        b.RemoveAt(b.Count - 1);
                    }
                    return Encoding.UTF8.GetString(b.ToArray());
                }
                b.Add((byte)x);
            }
        }

        // An answer: its head, and its body by Content-Length or in chunks.
        private static Reply Read(NetworkStream s, bool body = true)
        {
            var r = new Reply();
            string first = ReadLine(s);
            if (first == null)
            {
                r.Status = -1;
                return r;
            }
            string[] parts = first.Split(' ');
            int.TryParse(parts.Length > 1 ? parts[1] : "", out r.Status);
            while (true)
            {
                string line = ReadLine(s);
                if (string.IsNullOrEmpty(line))
                {
                    break;
                }
                int colon = line.IndexOf(':');
                r.Headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
            }
            if (!body || r.Status == 100 || r.Status == 101 || r.Status == 204)
            {
                return r;
            }
            string length, chunked;
            if (r.Headers.TryGetValue("Content-Length", out length))
            {
                int n = int.Parse(length);
                var data = new byte[n];
                int got = 0;
                while (got < n)
                {
                    int k = s.Read(data, got, n - got);
                    if (k <= 0)
                    {
                        break;
                    }
                    got += k;
                }
                r.Body = Encoding.UTF8.GetString(data, 0, got);
            }
            else if (r.Headers.TryGetValue("Transfer-Encoding", out chunked))
            {
                var sb = new StringBuilder();
                while (true)
                {
                    int n = Convert.ToInt32(ReadLine(s), 16);
                    if (n == 0)
                    {
                        ReadLine(s);
                        break;
                    }
                    var data = new byte[n];
                    int got = 0;
                    while (got < n)
                    {
                        got += s.Read(data, got, n - got);
                    }
                    sb.Append(Encoding.UTF8.GetString(data));
                    ReadLine(s);
                }
                r.Body = sb.ToString();
            }
            return r;
        }

        private static void SendFrame(NetworkStream s, int opcode, byte[] data, bool fin)
        {
            var f = new List<byte> { (byte)((fin ? 0x80 : 0) | opcode) };
            if (data.Length < 126)
            {
                f.Add((byte)(0x80 | data.Length));
            }
            else if (data.Length < 65536)
            {
                f.Add(0x80 | 126);
                f.Add((byte)(data.Length >> 8));
                f.Add((byte)data.Length);
            }
            else
            {
                f.Add(0x80 | 127);
                for (int i = 7; i >= 0; i--)
                {
                    f.Add((byte)((long)data.Length >> (8 * i)));
                }
            }
            byte[] mask = { 0x12, 0x34, 0x56, 0x78 };
            f.AddRange(mask);
            for (int i = 0; i < data.Length; i++)
            {
                f.Add((byte)(data[i] ^ mask[i & 3]));
            }
            byte[] all = f.ToArray();
            s.Write(all, 0, all.Length);
        }

        private static byte[] ReadExactly(NetworkStream s, int n)
        {
            var b = new byte[n];
            int got = 0;
            while (got < n)
            {
                int k = s.Read(b, got, n - got);
                if (k <= 0)
                {
                    throw new System.IO.IOException("closed");
                }
                got += k;
            }
            return b;
        }

        // A frame from the server, which never masks; pings from the server passed over.
        private static byte[] ReadFrame(NetworkStream s, out int opcode)
        {
            while (true)
            {
                byte[] two = ReadExactly(s, 2);
                opcode = two[0] & 0x0F;
                long n = two[1] & 0x7F;
                if (n == 126)
                {
                    byte[] b = ReadExactly(s, 2);
                    n = (b[0] << 8) | b[1];
                }
                else if (n == 127)
                {
                    byte[] b = ReadExactly(s, 8);
                    n = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        n = (n << 8) | b[i];
                    }
                }
                byte[] data = ReadExactly(s, (int)n);
                if (opcode != 9)
                {
                    return data;
                }
            }
        }
    }
}
