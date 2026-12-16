// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Fetches the amateur satellites' orbit data from CelesTrak on a thread of
// its own (docs/satellites.md 4.7 and 5.3): when the program starts and the
// data kept is more than a day old, once a day while it runs, and when
// Update is pressed. CelesTrak's rules: its data changes every two hours at
// most, a second request inside that is refused, and a program that goes on
// asking is blocked; on any answer but a good one, stop. So: never twice in
// two hours, and after a refusal not again for a day.
//
// One request for the "amateur" group, in CSV (two-line text can no longer
// carry catalogue numbers past 99,999); then, for a satellite whose passes
// are shown and that the group does not hold, one request by its number,
// five at most. The request is the same for everybody: the program's name
// and version, and nothing of the person's.
//
// What arrives is read here and handed to the window, which merges it into
// the orbit data kept (core/Satellites.cs, OrbitStore).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class OrbitFetcher : IDisposable
    {
        private static readonly string Agent = "OpenGD77-Companion/" + Program.Version + " (+https://github.com/kkendall99/OpenGD77-Companion)";
        public const string GroupAddress = "https://celestrak.org/NORAD/elements/gp.php?GROUP=amateur&FORMAT=csv";
        private const string NumberAddress = "https://celestrak.org/NORAD/elements/gp.php?CATNR={0}&FORMAT=csv";
        public static readonly TimeSpan NotSooner = TimeSpan.FromHours(2);
        public static readonly TimeSpan Every = TimeSpan.FromDays(1);
        private static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(20);
        private const int FewestInGroup = 10;
        private const int MostByNumber = 5;

        private readonly Control ui;
        private readonly Thread thread;
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private volatile bool stopping;
        private volatile bool asked;
        private volatile bool busy;
        private volatile bool byItself;
        private long fetchedTicks, askedTicks, refusedTicks;
        private volatile int[] wanted = new int[0];    // shown satellites' numbers, set by the window

        // A fetch is over. The elements read (empty when none); null when it
        // went well, otherwise why not; whether CelesTrak refused (no more
        // for a day). On the window's thread.
        public event Action<List<OrbitElements>, string, bool> Fetched;

        // A fetch has begun: the window keeps the time it was asked.
        public event Action Asking;

        public OrbitFetcher(Control ui, bool byItself, DateTime fetchedUtc, DateTime askedUtc, DateTime refusedUtc)
        {
            this.ui = ui;
            this.byItself = byItself;
            fetchedTicks = fetchedUtc.Ticks;
            askedTicks = askedUtc.Ticks;
            refusedTicks = refusedUtc.Ticks;
            thread = new Thread(Run) { IsBackground = true, Name = "Orbit data", Priority = ThreadPriority.BelowNormal };
        }

        public void Start()
        {
            thread.Start();
        }

        public bool Busy { get { return busy || asked; } }

        public bool ByItself
        {
            set
            {
                byItself = value;
                if (value)
                {
                    wake.Set();
                }
            }
        }

        // The catalogue numbers of the satellites whose passes are shown.
        public int[] Wanted
        {
            set { wanted = value ?? new int[0]; }
        }

        // The next moment Update may ask, when it is not now.
        public static DateTime FreeAt(DateTime askedUtc, DateTime refusedUtc)
        {
            DateTime a = (askedUtc == DateTime.MinValue) ? DateTime.MinValue : askedUtc + NotSooner;
            DateTime r = (refusedUtc == DateTime.MinValue) ? DateTime.MinValue : refusedUtc + Every;
            return (a > r) ? a : r;
        }

        public static bool Due(DateTime fetchedUtc, DateTime askedUtc, DateTime refusedUtc, DateTime nowUtc)
        {
            return nowUtc >= FreeAt(askedUtc, refusedUtc) && (fetchedUtc == DateTime.MinValue || nowUtc - fetchedUtc >= Every || fetchedUtc > nowUtc);
        }

        // Update: now, unless CelesTrak's two hours (or a refusal's day) are not up.
        public bool Fetch()
        {
            if (DateTime.UtcNow < FreeAt(Utc(askedTicks), Utc(refusedTicks)))
            {
                return false;
            }
            asked = true;
            wake.Set();
            return true;
        }

        private static DateTime Utc(long ticks)
        {
            return new DateTime(ticks, DateTimeKind.Utc);
        }

        private void Run()
        {
            bool first = true;
            while (!stopping)
            {
                if (!first)
                {
                    wake.WaitOne(LookEvery);
                }
                first = false;
                if (stopping)
                {
                    break;
                }
                DateTime now = DateTime.UtcNow;
                DateTime fetched = Utc(Interlocked.Read(ref fetchedTicks)), askedAt = Utc(Interlocked.Read(ref askedTicks)), refused = Utc(Interlocked.Read(ref refusedTicks));
                bool please = asked && now >= FreeAt(askedAt, refused);
                asked = false;
                if (!please && !(byItself && Due(fetched, askedAt, refused, now)))
                {
                    continue;
                }
                busy = true;
                Interlocked.Exchange(ref askedTicks, now.Ticks);
                Post(() => Asking?.Invoke());
                var got = new List<OrbitElements>();
                string why;
                bool refusedNow = false;
                try
                {
                    why = Download(got, out refusedNow);
                }
                catch (Exception e)
                {
                    why = e.Message;
                }
                if (why == null)
                {
                    Interlocked.Exchange(ref fetchedTicks, DateTime.UtcNow.Ticks);
                }
                if (refusedNow)
                {
                    Interlocked.Exchange(ref refusedTicks, DateTime.UtcNow.Ticks);
                }
                busy = false;
                Post(() => Fetched?.Invoke(got, why, refusedNow));
            }
        }

        // Null when the group came; otherwise why not.
        private string Download(List<OrbitElements> got, out bool refused)
        {
            string text = Get(GroupAddress, out refused);
            if (refused || text == null)
            {
                return refused ? "CelesTrak refused the request: no more today" : "CelesTrak could not be reached";
            }
            List<OrbitElements> group = OrbitFile.Read(text);
            if (group.Count < FewestInGroup)
            {
                return "CelesTrak's answer held no orbit data";
            }
            got.AddRange(group);
            var have = new HashSet<int>(group.Select(e => e.Catalogue));
            foreach (int n in wanted.Where(n => n > 0 && !have.Contains(n)).Take(MostByNumber))
            {
                bool no;
                string one = Get(string.Format(System.Globalization.CultureInfo.InvariantCulture, NumberAddress, n), out no);
                if (no)
                {
                    refused = true;
                    break;
                }
                if (one != null)
                {
                    got.AddRange(OrbitFile.Read(one).Where(e => e.Catalogue == n));
                }
            }
            return null;
        }

        // The answer's text; null, with refused set, for anything but a good
        // answer; null alone when nobody answered.
        private static string Get(string address, out bool refused)
        {
            refused = false;
            HttpWebRequest request = WebRequest.CreateHttp(address);
            request.UserAgent = Agent;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (Stream body = response.GetResponseStream())
                using (var reader = new StreamReader(body, Encoding.UTF8))
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        refused = true;
                        return null;
                    }
                    return reader.ReadToEnd();
                }
            }
            catch (WebException e)
            {
                var answer = e.Response as HttpWebResponse;
                if (answer != null)
                {
                    refused = true;
                    answer.Close();
                }
                return null;
            }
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
            wake.Set();
        }
    }
}
