// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The API's web server: HTTP/1.1 and WebSocket, written here on a plain TCP
// listener, so that it needs no administrator's rights on Windows (HttpListener
// would, to answer anyone but this PC) and no library (the program is one
// .exe). docs/api.md describes the API; app/MainForm.Api.cs answers it.
//
// What it does itself, before the program sees a request:
//
//   - Who may connect: this PC and the networks allowed (ApiNetwork.cs). Any
//     other address is hung up on without a word.
//   - The password, on every request but a browser's preflight (OPTIONS):
//     "Authorization: Bearer <password>", or Basic with any user name, or
//     ?password=, or ?ticket= (a ticket from POST /api/ticket: for a browser,
//     whose WebSocket and <audio> cannot carry a header).
//   - Wrong passwords: each answered a second late; five from one client in
//     fifteen minutes lock it out for fifteen, and twenty from one address
//     (a proxy carrying many clients) lock out the address. The client is the
//     last address of X-Forwarded-For, which a proxy such as nginx appends.
//   - CORS, so that a page from anywhere may call it with the password, and
//     Chrome's Private Network Access for a public page calling a home address.
//   - WebSocket (RFC 6455): frames read and written, pings every 25 seconds
//     so that a proxy does not drop a quiet connection, a client too slow to
//     keep up dropped instead of holding up the others.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace OpenGD77Companion.Core
{
    public sealed class ApiRequest
    {
        public string Method = "";                 // in capitals
        public string Path = "";                   // without the query, decoded
        public string[] Segments = new string[0];  // the path's parts, each decoded: "api", "stations", "W7ABC-9"
        public readonly Dictionary<string, string> Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Params = new Dictionary<string, string>(StringComparer.Ordinal);   // the route's {names}, filled by the program
        public byte[] Body = new byte[0];
        public IPAddress Peer;                     // the address that connected
        public string Client = "";                 // who sent it: X-Forwarded-For's last address when there is one, else Peer

        public string Header(string name)
        {
            string v;
            return Headers.TryGetValue(name, out v) ? v : null;
        }

        public string QueryValue(string name)
        {
            string v;
            return Query.TryGetValue(name, out v) ? v : null;
        }

        public string Param(string name)
        {
            string v;
            return Params.TryGetValue(name, out v) ? v : null;
        }

        public string BodyText { get { return Encoding.UTF8.GetString(Body); } }

        // The body as a JSON object; an empty body is an empty object. Null,
        // with why, when it is something else.
        public JsonObject JsonBody(out string problem)
        {
            problem = null;
            string text = BodyText.Trim();
            if (text.Length == 0)
            {
                return new JsonObject();
            }
            try
            {
                var o = Json.Parse(text) as JsonObject;
                if (o == null)
                {
                    problem = "The body must be a JSON object, in { }.";
                }
                return o;
            }
            catch (FormatException e)
            {
                problem = e.Message;
                return null;
            }
        }
    }

    public sealed class ApiResponse
    {
        public const string JsonType = "application/json; charset=utf-8";

        public int Status = 200;
        public string ContentType = JsonType;
        public byte[] Body = new byte[0];
        public string FileName;                    // offered as a download under this name; null for none
        public Action<Stream> Streamer;            // in place of Body: writes until the client goes or the server stops
        public int RetryAfterSeconds;

        public static ApiResponse Json(object value, int status = 200)
        {
            return new ApiResponse { Status = status, Body = Encoding.UTF8.GetBytes(Core.Json.Write(value)) };
        }

        // {"error": {"status": 409, "message": "..."}}, with more beside the message when given.
        public static ApiResponse Error(int status, string message, JsonObject more = null)
        {
            var e = new JsonObject { { "status", status }, { "message", message } };
            if (more != null)
            {
                foreach (KeyValuePair<string, object> kv in more)
                {
                    e.Add(kv.Key, kv.Value);
                }
            }
            return Json(new JsonObject { { "error", e } }, status);
        }

        public static ApiResponse Bytes(byte[] data, string contentType, string fileName = null)
        {
            return new ApiResponse { Body = data ?? new byte[0], ContentType = contentType, FileName = fileName };
        }

        public static ApiResponse Text(string text, string contentType)
        {
            return new ApiResponse { Body = Encoding.UTF8.GetBytes(text ?? ""), ContentType = contentType };
        }
    }

    // What answers: on the server's threads, one per connection. A request
    // may take its time; a socket's calls come from its connection's thread.
    public interface IApiHandler
    {
        ApiResponse Handle(ApiRequest request);

        // A WebSocket asked for: an error to refuse it, null to take it.
        ApiResponse SocketWanted(ApiRequest request);

        void SocketOpened(ApiSocket socket);
        void SocketText(ApiSocket socket, string text);
        void SocketBinary(ApiSocket socket, byte[] data);
        void SocketClosed(ApiSocket socket);
    }

    public sealed class ApiSocket
    {
        public const int MostWaiting = 1500;   // messages not yet written: a client this far behind is dropped
        public const int LargestMessage = 1 << 20;

        private readonly Stream stream;
        private readonly object writeLock;
        private readonly Queue<KeyValuePair<int, byte[]>> waiting = new Queue<KeyValuePair<int, byte[]>>();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private volatile bool open = true;

        internal ApiSocket(ApiRequest request, Stream stream, object writeLock)
        {
            Request = request;
            this.stream = stream;
            this.writeLock = writeLock;
        }

        public ApiRequest Request { get; private set; }
        public string Path { get { return Request.Path; } }
        public object Tag { get; set; }        // for the program
        public bool IsOpen { get { return open; } }

        public void Send(string text)
        {
            Queue(1, Encoding.UTF8.GetBytes(text ?? ""));
        }

        public void Send(byte[] data)
        {
            Queue(2, data ?? new byte[0]);
        }

        public void Close()
        {
            if (open)
            {
                Queue(8, new byte[] { 0x03, 0xE8 });   // 1000: done
                open = false;
            }
        }

        internal void Ping()
        {
            Queue(9, new byte[0]);
        }

        internal void Pong(byte[] data)
        {
            Queue(10, data);
        }

        private void Queue(int opcode, byte[] data)
        {
            if (!open)
            {
                return;
            }
            lock (waiting)
            {
                if (waiting.Count >= MostWaiting)
                {
                    open = false;   // too slow to keep up: the writer ends it
                }
                else
                {
                    waiting.Enqueue(new KeyValuePair<int, byte[]>(opcode, data));
                }
            }
            wake.Set();
        }

        // The writer's thread, until the socket is closed or a write fails.
        internal void RunWriter()
        {
            try
            {
                while (true)
                {
                    KeyValuePair<int, byte[]> next;
                    bool have;
                    lock (waiting)
                    {
                        have = waiting.Count > 0;
                        next = have ? waiting.Dequeue() : default(KeyValuePair<int, byte[]>);
                    }
                    if (!have)
                    {
                        if (!open)
                        {
                            break;
                        }
                        wake.WaitOne(1000);
                        continue;
                    }
                    lock (writeLock)
                    {
                        ApiServer.WriteFrame(stream, next.Key, next.Value);
                    }
                    if (next.Key == 8)
                    {
                        break;
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException)
            {
            }
            open = false;
            try
            {
                stream.Close();   // the reader's thread ends with it
            }
            catch (IOException)
            {
            }
        }

        internal void Ended()
        {
            open = false;
            wake.Set();
        }
    }

    public sealed class ApiServer : IDisposable
    {
        public const int MostConnections = 40;
        public const int MostHeadBytes = 32 * 1024;
        public const int MostBodyBytes = 64 * 1024 * 1024;   // a sound file to send, a picture
        public const int IdleMs = 120000;                    // a quiet connection between requests is closed after this
        public const int SocketQuietMs = 90000;              // a WebSocket that answers nothing, not even our pings, is closed
        public const int PingMs = 25000;
        public const int WrongDelayMs = 1000;
        public const int ClientWrongMost = 5;                // wrong passwords from one client, then locked out
        public const int AddressWrongMost = 20;              // from one address, whatever clients it carries
        public const int WrongWindowMinutes = 15;
        public const int LockMinutes = 15;
        public const int TicketSeconds = 120;
        public const int LeastPassword = 8;
        public const string Realm = "OpenGD77 Companion";

        private readonly int port;
        private readonly string password;
        private readonly IApiHandler handler;
        private volatile IList<ApiNetwork> allowed;
        private TcpListener listener;
        private Thread acceptThread;
        private Timer pinger;
        private volatile bool stopping;
        private int connections;
        private readonly List<TcpClient> clients = new List<TcpClient>();
        private readonly List<ApiSocket> sockets = new List<ApiSocket>();
        private readonly Dictionary<string, Wrongs> wrongs = new Dictionary<string, Wrongs>(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTime> tickets = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTime> refusedSaid = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        private sealed class Wrongs
        {
            public readonly List<DateTime> Times = new List<DateTime>();
            public DateTime LockedUntil = DateTime.MinValue;
        }

        public ApiServer(int port, string password, IList<ApiNetwork> allowed, IApiHandler handler)
        {
            this.port = port;
            this.password = password ?? "";
            this.allowed = allowed ?? new List<ApiNetwork>();
            this.handler = handler;
        }

        public int Port { get { return port; } }

        // What happened that the user may want to know: on the server's threads.
        public event Action<string> Detail;

        // Something unexpected in the program's answer: on the server's threads.
        public event Action<Exception> Problem;

        // The networks may change while it runs (the PC moved, or a new address).
        public IList<ApiNetwork> Allowed
        {
            get { return allowed; }
            set { allowed = value ?? new List<ApiNetwork>(); }
        }

        // Listening, or false and why not.
        public bool Start(out string problem)
        {
            problem = null;
            if (password.Length < LeastPassword)
            {
                problem = "The password must be at least " + LeastPassword.ToString(CultureInfo.InvariantCulture) + " characters.";
                return false;
            }
            try
            {
                // Both IPv4 and IPv6 on one socket, so that "localhost" works
                // whichever a program tries first.
                listener = new TcpListener(IPAddress.IPv6Any, port);
                listener.Server.DualMode = true;
                listener.Start(50);
            }
            catch (SocketException e)
            {
                listener = null;
                try
                {
                    listener = new TcpListener(IPAddress.Any, port);   // a PC without IPv6
                    listener.Start(50);
                }
                catch (SocketException)
                {
                    listener = null;
                    problem = (e.SocketErrorCode == SocketError.AddressAlreadyInUse)
                        ? "Port " + port.ToString(CultureInfo.InvariantCulture) + " is in use by another program. Choose another port."
                        : "It could not listen on port " + port.ToString(CultureInfo.InvariantCulture) + ": " + e.Message;
                    return false;
                }
            }
            acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "API" };
            acceptThread.Start();
            pinger = new Timer(_ => PingAll(), null, PingMs, PingMs);
            return true;
        }

        public void Stop()
        {
            stopping = true;
            if (pinger != null)
            {
                pinger.Dispose();
                pinger = null;
            }
            try
            {
                listener?.Stop();
            }
            catch (SocketException)
            {
            }
            lock (clients)
            {
                foreach (TcpClient c in clients)
                {
                    try
                    {
                        c.Close();
                    }
                    catch (SocketException)
                    {
                    }
                }
                clients.Clear();
            }
        }

        public void Dispose()
        {
            Stop();
        }

        // A ticket: the password's stand-in for a while, for a browser.
        public string NewTicket()
        {
            var bytes = new byte[18];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            var sb = new StringBuilder();
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }
            string t = sb.ToString();
            lock (tickets)
            {
                DateTime now = DateTime.UtcNow;
                var old = new List<string>();
                foreach (KeyValuePair<string, DateTime> kv in tickets)
                {
                    if (kv.Value < now)
                    {
                        old.Add(kv.Key);
                    }
                }
                foreach (string k in old)
                {
                    tickets.Remove(k);
                }
                tickets[t] = now.AddSeconds(TicketSeconds);
            }
            return t;
        }

        private void Say(string text)
        {
            Action<string> d = Detail;
            if (d != null)
            {
                d(text);
            }
        }

        private void AcceptLoop()
        {
            while (!stopping)
            {
                TcpClient c;
                try
                {
                    c = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    if (stopping)
                    {
                        break;
                    }
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }
                var t = new Thread(() => Serve(c)) { IsBackground = true, Name = "API connection" };
                t.Start();
            }
        }

        private void Serve(TcpClient c)
        {
            IPAddress peer = null;
            try
            {
                var end = c.Client.RemoteEndPoint as IPEndPoint;
                peer = ApiNetworks.Plain(end?.Address);
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            if (peer == null || !ApiNetworks.Allows(allowed, peer))
            {
                SayRefused(peer);
                c.Close();
                return;
            }
            lock (clients)
            {
                if (stopping)
                {
                    c.Close();
                    return;
                }
                clients.Add(c);
            }
            int now = Interlocked.Increment(ref connections);
            try
            {
                c.NoDelay = true;
                NetworkStream stream = c.GetStream();
                var reader = new Reader(stream);
                var writeLock = new object();
                if (now > MostConnections)
                {
                    Write(stream, writeLock, ApiResponse.Error(503, "Too many connections to the API at once."), null, false);
                    return;
                }
                ServeRequests(stream, reader, writeLock, peer);
            }
            catch (IOException)
            {
                // The client went.
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception e)
            {
                Problem?.Invoke(e);
            }
            finally
            {
                Interlocked.Decrement(ref connections);
                lock (clients)
                {
                    clients.Remove(c);
                }
                try
                {
                    c.Close();
                }
                catch (SocketException)
                {
                }
            }
        }

        private void SayRefused(IPAddress peer)
        {
            string key = (peer != null) ? peer.ToString() : "?";
            lock (refusedSaid)
            {
                DateTime said;
                if (refusedSaid.TryGetValue(key, out said) && (DateTime.UtcNow - said).TotalMinutes < 10)
                {
                    return;
                }
                refusedSaid[key] = DateTime.UtcNow;
            }
            Say("API: a connection from " + key + " was refused: it is not on the network the API answers.");
        }

        private void ServeRequests(NetworkStream stream, Reader reader, object writeLock, IPAddress peer)
        {
            while (!stopping)
            {
                stream.ReadTimeout = IdleMs;
                ApiRequest request;
                string head = reader.ReadHead(MostHeadBytes);
                if (head == null)
                {
                    return; // closed, quietly, between requests
                }
                string problem;
                request = ParseHead(head, peer, out problem);
                if (request == null)
                {
                    Write(stream, writeLock, ApiResponse.Error(400, problem), null, false);
                    return;
                }
                bool keepAlive = KeepAlive(request);

                // A WebSocket.
                string upgrade = request.Header("Upgrade");
                if (upgrade != null && upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase))
                {
                    OpenSocket(stream, reader, writeLock, request);
                    return;
                }

                // The body: as long as it says, or in chunks.
                if (!ReadBody(stream, reader, writeLock, request, out problem))
                {
                    if (problem != null)
                    {
                        Write(stream, writeLock, ApiResponse.Error(413, problem), request, false);
                    }
                    return;
                }

                ApiResponse response;
                if (request.Method == "OPTIONS")
                {
                    response = new ApiResponse { Status = 204 };
                }
                else
                {
                    response = Admit(request) ?? Answer(request);
                }
                if (response.Streamer != null)
                {
                    WriteStreamed(stream, writeLock, response, request);
                    return;
                }
                Write(stream, writeLock, response, request, keepAlive);
                if (!keepAlive)
                {
                    return;
                }
            }
        }

        private ApiResponse Answer(ApiRequest request)
        {
            try
            {
                return handler.Handle(request) ?? ApiResponse.Error(500, "No answer.");
            }
            catch (Exception e)
            {
                Problem?.Invoke(e);
                return ApiResponse.Error(500, "Something went wrong in the Companion (" + e.GetType().Name + "). It is written in problems.log.");
            }
        }

        private static bool KeepAlive(ApiRequest request)
        {
            string connection = request.Header("Connection") ?? "";
            bool http10 = request.Header(":version") == "HTTP/1.0";
            if (connection.IndexOf("close", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            return !http10 || connection.IndexOf("keep-alive", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------------------
        // The password

        // Null when the request may go on; otherwise the answer.
        private ApiResponse Admit(ApiRequest request)
        {
            string client = request.Client;
            string address = request.Peer.ToString();
            DateTime now = DateTime.UtcNow;
            lock (wrongs)
            {
                foreach (string key in new[] { "c:" + client, "a:" + address })
                {
                    Wrongs w;
                    if (wrongs.TryGetValue(key, out w) && w.LockedUntil > now)
                    {
                        int minutes = (int)Math.Ceiling((w.LockedUntil - now).TotalMinutes);
                        var r = ApiResponse.Error(429, "Too many wrong passwords. Try again in " + minutes.ToString(CultureInfo.InvariantCulture) +
                                                       ((minutes == 1) ? " minute." : " minutes."));
                        r.RetryAfterSeconds = (int)Math.Ceiling((w.LockedUntil - now).TotalSeconds);
                        return r;
                    }
                }
            }
            string given = GivenPassword(request);
            if (given == null)
            {
                string ticket = request.QueryValue("ticket");
                if (ticket != null && TicketGood(ticket))
                {
                    return null;
                }
                if (ticket == null)
                {
                    return Unauthorized("The API needs the password: send \"Authorization: Bearer <password>\".");
                }
                given = "";   // a ticket that is not one counts as a wrong password
            }
            if (Same(given, password))
            {
                lock (wrongs)
                {
                    wrongs.Remove("c:" + client);
                }
                return null;
            }
            bool locked = false;
            lock (wrongs)
            {
                locked |= Count("c:" + client, ClientWrongMost, now);
                locked |= Count("a:" + address, AddressWrongMost, now);
            }
            Say("API: a wrong password from " + client + ((client != address) ? " (through " + address + ")" : "") + "." +
                (locked ? " It is locked out for " + LockMinutes.ToString(CultureInfo.InvariantCulture) + " minutes." : ""));
            Thread.Sleep(WrongDelayMs);
            return Unauthorized("That is not the password.");
        }

        private bool Count(string key, int most, DateTime now)
        {
            Wrongs w;
            if (!wrongs.TryGetValue(key, out w))
            {
                w = new Wrongs();
                wrongs[key] = w;
            }
            w.Times.Add(now);
            w.Times.RemoveAll(t => (now - t).TotalMinutes > WrongWindowMinutes);
            if (w.Times.Count >= most)
            {
                w.LockedUntil = now.AddMinutes(LockMinutes);
                w.Times.Clear();
                return true;
            }
            return false;
        }

        private static ApiResponse Unauthorized(string message)
        {
            return ApiResponse.Error(401, message);
        }

        // From the Authorization header (Bearer, or Basic with any user name)
        // or ?password=; null when none was given.
        private static string GivenPassword(ApiRequest request)
        {
            string auth = request.Header("Authorization");
            if (auth != null)
            {
                auth = auth.Trim();
                if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    return auth.Substring(7).Trim();
                }
                if (auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        string pair = Encoding.UTF8.GetString(Convert.FromBase64String(auth.Substring(6).Trim()));
                        int colon = pair.IndexOf(':');
                        return (colon >= 0) ? pair.Substring(colon + 1) : pair;
                    }
                    catch (FormatException)
                    {
                        return "";
                    }
                }
            }
            return request.QueryValue("password");
        }

        private bool TicketGood(string ticket)
        {
            lock (tickets)
            {
                DateTime until;
                return tickets.TryGetValue(ticket, out until) && until >= DateTime.UtcNow;
            }
        }

        // Compared in the same time however much of it matches.
        private static bool Same(string a, string b)
        {
            byte[] x = Encoding.UTF8.GetBytes(a ?? ""), y = Encoding.UTF8.GetBytes(b ?? "");
            int diff = x.Length ^ y.Length;
            int n = Math.Max(x.Length, y.Length);
            for (int i = 0; i < n; i++)
            {
                diff |= ((i < x.Length) ? x[i] : 0) ^ ((i < y.Length) ? y[i] : 0);
            }
            return diff == 0 && y.Length > 0;
        }

        // ------------------------------------------------------------------
        // Reading a request

        private static ApiRequest ParseHead(string head, IPAddress peer, out string problem)
        {
            problem = null;
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
            {
                problem = "Not an HTTP request.";
                return null;
            }
            var r = new ApiRequest { Method = first[0].ToUpperInvariant(), Peer = peer };
            r.Headers[":version"] = first[2];
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0)
                {
                    continue;
                }
                int colon = lines[i].IndexOf(':');
                if (colon <= 0)
                {
                    problem = "A header line without a name.";
                    return null;
                }
                string name = lines[i].Substring(0, colon).Trim();
                string value = lines[i].Substring(colon + 1).Trim();
                string had;
                r.Headers[name] = r.Headers.TryGetValue(name, out had) ? had + ", " + value : value;
            }

            string target = first[1];
            int q = target.IndexOf('?');
            string path = (q >= 0) ? target.Substring(0, q) : target;
            if (q >= 0)
            {
                foreach (string pair in target.Substring(q + 1).Split('&'))
                {
                    if (pair.Length == 0)
                    {
                        continue;
                    }
                    int eq = pair.IndexOf('=');
                    string k = Unescape((eq >= 0) ? pair.Substring(0, eq) : pair);
                    string v = (eq >= 0) ? Unescape(pair.Substring(eq + 1)) : "";
                    r.Query[k] = v;
                }
            }
            if (!path.StartsWith("/", StringComparison.Ordinal))
            {
                int scheme = path.IndexOf("://", StringComparison.Ordinal);   // an absolute URI, as a proxy may send
                int slash = (scheme >= 0) ? path.IndexOf('/', scheme + 3) : -1;
                path = (slash >= 0) ? path.Substring(slash) : "/";
            }
            var segments = new List<string>();
            foreach (string s in path.Split('/'))
            {
                if (s.Length > 0)
                {
                    segments.Add(Uri.UnescapeDataString(s));
                }
            }
            r.Segments = segments.ToArray();
            r.Path = "/" + string.Join("/", r.Segments);

            // Who sent it: the address a proxy says it came from, when it says.
            string forwarded = r.Header("X-Forwarded-For");
            string client = null;
            if (!string.IsNullOrEmpty(forwarded))
            {
                string[] hops = forwarded.Split(',');
                client = hops[hops.Length - 1].Trim();
            }
            r.Client = string.IsNullOrEmpty(client) ? peer.ToString() : client;
            return r;
        }

        private static string Unescape(string s)
        {
            try
            {
                return Uri.UnescapeDataString(s.Replace('+', ' '));
            }
            catch (UriFormatException)
            {
                return s;
            }
        }

        private static bool ReadBody(NetworkStream stream, Reader reader, object writeLock, ApiRequest r, out string problem)
        {
            problem = null;
            string length = r.Header("Content-Length");
            string chunked = r.Header("Transfer-Encoding");
            bool isChunked = chunked != null && chunked.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0;
            long n = 0;
            if (!isChunked && length != null && (!long.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 0))
            {
                problem = "A bad Content-Length.";
                return false;
            }
            if (n > MostBodyBytes)
            {
                problem = "Too large: " + (MostBodyBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB at most.";
                return false;
            }
            if ((n > 0 || isChunked) && string.Equals(r.Header("Expect"), "100-continue", StringComparison.OrdinalIgnoreCase))
            {
                lock (writeLock)
                {
                    byte[] go = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                    stream.Write(go, 0, go.Length);
                }
            }
            if (!isChunked)
            {
                r.Body = (n == 0) ? new byte[0] : reader.ReadExactly((int)n);
                return r.Body != null;
            }
            var body = new MemoryStream();
            while (true)
            {
                string line = reader.ReadLine(1024);
                if (line == null)
                {
                    return false;
                }
                int semi = line.IndexOf(';');
                string size = ((semi >= 0) ? line.Substring(0, semi) : line).Trim();
                int count;
                if (!int.TryParse(size, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out count) || count < 0)
                {
                    problem = "A bad chunk.";
                    return false;
                }
                if (count == 0)
                {
                    // Trailers, to the empty line.
                    while (true)
                    {
                        string t = reader.ReadLine(MostHeadBytes);
                        if (t == null)
                        {
                            return false;
                        }
                        if (t.Length == 0)
                        {
                            break;
                        }
                    }
                    break;
                }
                if (body.Length + count > MostBodyBytes)
                {
                    problem = "Too large: " + (MostBodyBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB at most.";
                    return false;
                }
                byte[] part = reader.ReadExactly(count);
                if (part == null || reader.ReadLine(2) == null)
                {
                    return false;
                }
                body.Write(part, 0, part.Length);
            }
            r.Body = body.ToArray();
            return true;
        }

        // ------------------------------------------------------------------
        // Writing an answer

        private static readonly Dictionary<int, string> Reasons = new Dictionary<int, string>
        {
            { 100, "Continue" }, { 101, "Switching Protocols" }, { 200, "OK" }, { 201, "Created" }, { 202, "Accepted" }, { 204, "No Content" },
            { 400, "Bad Request" }, { 401, "Unauthorized" }, { 403, "Forbidden" }, { 404, "Not Found" }, { 405, "Method Not Allowed" },
            { 409, "Conflict" }, { 413, "Payload Too Large" }, { 415, "Unsupported Media Type" }, { 422, "Unprocessable Entity" },
            { 426, "Upgrade Required" }, { 429, "Too Many Requests" }, { 500, "Internal Server Error" }, { 501, "Not Implemented" },
            { 502, "Bad Gateway" }, { 503, "Service Unavailable" }, { 504, "Gateway Timeout" },
        };

        private static string StatusLine(int status)
        {
            string reason;
            return "HTTP/1.1 " + status.ToString(CultureInfo.InvariantCulture) + " " + (Reasons.TryGetValue(status, out reason) ? reason : "Status") + "\r\n";
        }

        private static void Head(StringBuilder h, ApiResponse response, ApiRequest request)
        {
            h.Append("Cache-Control: no-store\r\n");
            h.Append("X-Content-Type-Options: nosniff\r\n");
            h.Append("Access-Control-Allow-Origin: *\r\n");
            h.Append("Access-Control-Expose-Headers: Content-Disposition, Retry-After\r\n");
            if (request != null && request.Method == "OPTIONS")
            {
                h.Append("Access-Control-Allow-Methods: GET, POST, PUT, DELETE, OPTIONS\r\n");
                h.Append("Access-Control-Allow-Headers: Authorization, Content-Type\r\n");
                h.Append("Access-Control-Max-Age: 600\r\n");
                if (request.Header("Access-Control-Request-Private-Network") != null)
                {
                    h.Append("Access-Control-Allow-Private-Network: true\r\n");
                }
            }
            if (response.Status == 401)
            {
                h.Append("WWW-Authenticate: Basic realm=\"" + Realm + "\", charset=\"UTF-8\"\r\n");
            }
            if (response.RetryAfterSeconds > 0)
            {
                h.Append("Retry-After: " + response.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture) + "\r\n");
            }
            if (response.FileName != null)
            {
                h.Append("Content-Disposition: attachment; filename=\"" + AsciiName(response.FileName) + "\"; filename*=UTF-8''" +
                         Uri.EscapeDataString(response.FileName) + "\r\n");
            }
        }

        private static string AsciiName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                sb.Append((c >= 0x20 && c < 0x7F && c != '"' && c != '\\') ? c : '_');
            }
            return sb.ToString();
        }

        private static void Write(Stream stream, object writeLock, ApiResponse response, ApiRequest request, bool keepAlive)
        {
            var h = new StringBuilder(StatusLine(response.Status));
            Head(h, response, request);
            bool noBody = response.Status == 204 || response.Status == 304 || (request != null && request.Method == "HEAD");
            if (!noBody)
            {
                h.Append("Content-Type: " + response.ContentType + "\r\n");
                h.Append("Content-Length: " + response.Body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n");
            }
            h.Append(keepAlive ? "Connection: keep-alive\r\n" : "Connection: close\r\n");
            h.Append("\r\n");
            byte[] head = Encoding.UTF8.GetBytes(h.ToString());
            lock (writeLock)
            {
                stream.Write(head, 0, head.Length);
                if (!noBody && response.Body.Length > 0)
                {
                    stream.Write(response.Body, 0, response.Body.Length);
                }
                stream.Flush();
            }
        }

        // A stream with no end known (the radio's sound as WAV): chunked,
        // and the connection closed when it ends.
        private void WriteStreamed(NetworkStream stream, object writeLock, ApiResponse response, ApiRequest request)
        {
            var h = new StringBuilder(StatusLine(response.Status));
            Head(h, response, request);
            h.Append("Content-Type: " + response.ContentType + "\r\n");
            h.Append("Transfer-Encoding: chunked\r\n");
            h.Append("Connection: close\r\n\r\n");
            byte[] head = Encoding.UTF8.GetBytes(h.ToString());
            lock (writeLock)
            {
                stream.Write(head, 0, head.Length);
                stream.Flush();
            }
            stream.WriteTimeout = 15000;
            var chunks = new ChunkedStream(stream, () => stopping);
            try
            {
                response.Streamer(chunks);
                chunks.End();
            }
            catch (IOException)
            {
            }
        }

        private sealed class ChunkedStream : Stream
        {
            private readonly Stream inner;
            private readonly Func<bool> stopping;

            public ChunkedStream(Stream inner, Func<bool> stopping)
            {
                this.inner = inner;
                this.stopping = stopping;
            }

            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }

            public override void Write(byte[] buffer, int offset, int count)
            {
                if (stopping())
                {
                    throw new IOException("the API stopped");
                }
                if (count <= 0)
                {
                    return;
                }
                byte[] size = Encoding.ASCII.GetBytes(count.ToString("x", CultureInfo.InvariantCulture) + "\r\n");
                inner.Write(size, 0, size.Length);
                inner.Write(buffer, offset, count);
                inner.Write(new byte[] { 13, 10 }, 0, 2);
                inner.Flush();
            }

            public void End()
            {
                byte[] last = Encoding.ASCII.GetBytes("0\r\n\r\n");
                inner.Write(last, 0, last.Length);
                inner.Flush();
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
        }

        // ------------------------------------------------------------------
        // WebSocket

        private const string SocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        private void OpenSocket(NetworkStream stream, Reader reader, object writeLock, ApiRequest request)
        {
            string key = request.Header("Sec-WebSocket-Key");
            string version = request.Header("Sec-WebSocket-Version");
            if (request.Method != "GET" || key == null || version != "13")
            {
                Write(stream, writeLock, ApiResponse.Error(426, "A WebSocket needs GET, Sec-WebSocket-Key, and Sec-WebSocket-Version 13."), request, false);
                return;
            }
            ApiResponse refusal = Admit(request) ?? handler.SocketWanted(request);
            if (refusal != null)
            {
                Write(stream, writeLock, refusal, request, false);
                return;
            }
            string accept;
            using (SHA1 sha = SHA1.Create())
            {
                accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key.Trim() + SocketGuid)));
            }
            string head = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(head);
            lock (writeLock)
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }

            var socket = new ApiSocket(request, stream, writeLock);
            var writer = new Thread(socket.RunWriter) { IsBackground = true, Name = "API socket" };
            writer.Start();
            lock (sockets)
            {
                sockets.Add(socket);
            }
            try
            {
                handler.SocketOpened(socket);
                stream.ReadTimeout = SocketQuietMs;
                var message = new MemoryStream();
                int messageKind = 0;
                while (socket.IsOpen && !stopping)
                {
                    int opcode;
                    bool fin;
                    byte[] data = ReadFrame(reader, out opcode, out fin);
                    if (data == null)
                    {
                        break;
                    }
                    if (opcode == 8)
                    {
                        socket.Close();
                        break;
                    }
                    if (opcode == 9)
                    {
                        socket.Pong(data);
                        continue;
                    }
                    if (opcode == 10)
                    {
                        continue;
                    }
                    if (opcode == 1 || opcode == 2)
                    {
                        messageKind = opcode;
                        message.SetLength(0);
                    }
                    else if (opcode != 0 || messageKind == 0)
                    {
                        break; // not a frame we know
                    }
                    if (message.Length + data.Length > ApiSocket.LargestMessage)
                    {
                        break;
                    }
                    message.Write(data, 0, data.Length);
                    if (!fin)
                    {
                        continue;
                    }
                    byte[] whole = message.ToArray();
                    if (messageKind == 1)
                    {
                        handler.SocketText(socket, Encoding.UTF8.GetString(whole));
                    }
                    else
                    {
                        handler.SocketBinary(socket, whole);
                    }
                    messageKind = 0;
                }
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                socket.Ended();
                lock (sockets)
                {
                    sockets.Remove(socket);
                }
                try
                {
                    handler.SocketClosed(socket);
                }
                catch (Exception e)
                {
                    Problem?.Invoke(e);
                }
                writer.Join(2000);
            }
        }

        private void PingAll()
        {
            List<ApiSocket> all;
            lock (sockets)
            {
                all = new List<ApiSocket>(sockets);
            }
            foreach (ApiSocket s in all)
            {
                s.Ping();
            }
        }

        // One frame from the client, its mask taken off; null when the
        // connection ended or the frame is not one a client may send.
        private static byte[] ReadFrame(Reader reader, out int opcode, out bool fin)
        {
            opcode = 0;
            fin = false;
            byte[] two = reader.ReadExactly(2);
            if (two == null)
            {
                return null;
            }
            fin = (two[0] & 0x80) != 0;
            opcode = two[0] & 0x0F;
            bool masked = (two[1] & 0x80) != 0;
            long length = two[1] & 0x7F;
            if (length == 126)
            {
                byte[] b = reader.ReadExactly(2);
                if (b == null)
                {
                    return null;
                }
                length = (b[0] << 8) | b[1];
            }
            else if (length == 127)
            {
                byte[] b = reader.ReadExactly(8);
                if (b == null)
                {
                    return null;
                }
                length = 0;
                for (int i = 0; i < 8; i++)
                {
                    length = (length << 8) | b[i];
                }
            }
            if (!masked || length < 0 || length > ApiSocket.LargestMessage)
            {
                return null;
            }
            byte[] mask = reader.ReadExactly(4);
            byte[] data = (length == 0) ? new byte[0] : reader.ReadExactly((int)length);
            if (mask == null || data == null)
            {
                return null;
            }
            for (int i = 0; i < data.Length; i++)
            {
                data[i] ^= mask[i & 3];
            }
            return data;
        }

        internal static void WriteFrame(Stream stream, int opcode, byte[] data)
        {
            int n = data.Length;
            byte[] head;
            if (n < 126)
            {
                head = new byte[] { (byte)(0x80 | opcode), (byte)n };
            }
            else if (n < 65536)
            {
                head = new byte[] { (byte)(0x80 | opcode), 126, (byte)(n >> 8), (byte)n };
            }
            else
            {
                head = new byte[10];
                head[0] = (byte)(0x80 | opcode);
                head[1] = 127;
                for (int i = 0; i < 8; i++)
                {
                    head[9 - i] = (byte)((long)n >> (8 * i));
                }
            }
            var all = new byte[head.Length + n];
            Buffer.BlockCopy(head, 0, all, 0, head.Length);
            Buffer.BlockCopy(data, 0, all, head.Length, n);
            stream.Write(all, 0, all.Length);
            stream.Flush();
        }

        // ------------------------------------------------------------------

        // Bytes from the connection, through a buffer: a request's head, its
        // body, and after an upgrade the WebSocket's frames.
        private sealed class Reader
        {
            private readonly Stream stream;
            private readonly byte[] buffer = new byte[16384];
            private int start, end;

            public Reader(Stream stream)
            {
                this.stream = stream;
            }

            private bool Fill()
            {
                if (start > 0 && start == end)
                {
                    start = end = 0;
                }
                if (end == buffer.Length)
                {
                    Buffer.BlockCopy(buffer, start, buffer, 0, end - start);
                    end -= start;
                    start = 0;
                }
                int n;
                try
                {
                    n = stream.Read(buffer, end, buffer.Length - end);
                }
                catch (IOException)
                {
                    return false;   // closed, or quiet too long
                }
                if (n <= 0)
                {
                    return false;
                }
                end += n;
                return true;
            }

            // Up to the empty line, without it; null when the connection ended
            // first or the head is too long.
            public string ReadHead(int most)
            {
                var sb = new StringBuilder();
                while (true)
                {
                    string line = ReadLine(most);
                    if (line == null)
                    {
                        return null;
                    }
                    if (line.Length == 0)
                    {
                        if (sb.Length == 0)
                        {
                            continue; // an empty line between requests is passed over
                        }
                        return sb.ToString();
                    }
                    if (sb.Length + line.Length > most)
                    {
                        return null;
                    }
                    if (sb.Length > 0)
                    {
                        sb.Append("\r\n");
                    }
                    sb.Append(line);
                }
            }

            public string ReadLine(int most)
            {
                var bytes = new List<byte>();
                while (true)
                {
                    if (start == end && !Fill())
                    {
                        return null;
                    }
                    byte b = buffer[start++];
                    if (b == (byte)'\n')
                    {
                        if (bytes.Count > 0 && bytes[bytes.Count - 1] == (byte)'\r')
                        {
                            bytes.RemoveAt(bytes.Count - 1);
                        }
                        return Encoding.UTF8.GetString(bytes.ToArray());
                    }
                    bytes.Add(b);
                    if (bytes.Count > most)
                    {
                        return null;
                    }
                }
            }

            public byte[] ReadExactly(int n)
            {
                var data = new byte[n];
                int got = 0;
                while (got < n)
                {
                    if (start == end && !Fill())
                    {
                        return null;
                    }
                    int take = Math.Min(n - got, end - start);
                    Buffer.BlockCopy(buffer, start, data, got, take);
                    start += take;
                    got += take;
                }
                return data;
            }
        }
    }
}
