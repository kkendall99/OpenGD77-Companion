// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Fetches RadioID.net's list of DMR IDs (core/DmrIds.cs) on a thread of its
// own: the list kept is read in at the start; a newer one is looked for the
// first time the program runs with Look up callers' names ticked, then once a
// week, and when Fetch now is pressed. It asks only for a list newer than the
// one kept (If-Modified-Since), so an unchanged list costs nothing. The
// request is the same for everybody: the program's name and version, as the
// map's requests carry, and nothing of the person's. No ID is ever sent.

using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal sealed class DmrIdFetcher : IDisposable
    {
        private static readonly string Agent = "OpenGD77-Companion/" + Program.Version + " (+https://github.com/kkendall99/OpenGD77-Companion)";
        private static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(30);   // how often a week's passing is noticed

        private readonly DmrIds ids;
        private readonly Control ui;
        private readonly Thread thread;
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private volatile bool stopping;
        private volatile bool asked;
        private volatile bool busy;
        private volatile bool lookUp;
        private long checkedTicks;    // DmrIdsCheckedUtc, set by the window

        // A fetch is over: null when it went well (a newer list, or none
        // newer), otherwise why not; and whether RadioID.net answered, when
        // the window keeps the time, so that the next look is a week on. Not
        // reached: looked for again in half an hour. Given on the window's
        // thread.
        public event Action<string, bool> Fetched;

        // The list kept has been read in. On the window's thread.
        public event Action Loaded;

        public DmrIdFetcher(DmrIds ids, Control ui, bool lookUp, DateTime checkedUtc)
        {
            this.ids = ids;
            this.ui = ui;
            this.lookUp = lookUp;
            checkedTicks = checkedUtc.Ticks;
            thread = new Thread(Run) { IsBackground = true, Name = "DMR names", Priority = ThreadPriority.BelowNormal };
        }

        public void Start()
        {
            thread.Start();
        }

        // A fetch is going now.
        public bool Busy { get { return busy || asked; } }

        // Why the last fetch failed; null when it went well or none was made.
        public string Problem { get; private set; }

        // The Settings page's tick: with it off, no list is fetched by itself.
        public bool LookUp
        {
            set
            {
                lookUp = value;
                if (value)
                {
                    wake.Set(); // the first time, or a week gone while it was off
                }
            }
        }

        // When a newer list was last looked for, as Settings keeps it.
        public DateTime CheckedUtc
        {
            set { Interlocked.Exchange(ref checkedTicks, value.Ticks); }
        }

        // Fetch now.
        public void Fetch()
        {
            asked = true;
            wake.Set();
        }

        private void Run()
        {
            string problem = ids.Load();
            if (problem != null)
            {
                Problem = "The list kept could not be read: " + problem;
            }
            Post(() => Loaded?.Invoke());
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
                bool now = asked;
                var checkedUtc = new DateTime(Interlocked.Read(ref checkedTicks), DateTimeKind.Utc);
                if (!now && !(lookUp && DmrIds.Due(checkedUtc, DateTime.UtcNow)))
                {
                    continue;
                }
                busy = true;
                asked = false;
                string why;
                bool answered = false;
                try
                {
                    why = Download(out answered);
                }
                catch (Exception e)
                {
                    why = e.Message;
                }
                if (answered)
                {
                    Interlocked.Exchange(ref checkedTicks, DateTime.UtcNow.Ticks); // a list that failed its check is not fetched again for a week
                }
                Problem = (why == null) ? null : "The last fetch failed: " + why;
                busy = false;
                Post(() => Fetched?.Invoke(why, answered));
            }
        }

        // Null when the list kept is the newest, or a newer one is now in its
        // place; otherwise why not.
        private string Download(out bool answered)
        {
            answered = false;
            HttpWebRequest request = WebRequest.CreateHttp(DmrIds.Address);
            request.UserAgent = Agent;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            DateTime? kept = (ids.Count > 0) ? ids.ListUtc : null;
            if (kept.HasValue)
            {
                request.IfModifiedSince = kept.Value.ToLocalTime();
            }
            try
            {
                Directory.CreateDirectory(ids.Folder);
                DateTime listUtc;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    answered = true;
                    using (Stream body = response.GetResponseStream())
                    using (var file = new FileStream(ids.DownloadPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        body.CopyTo(file);
                    }
                    listUtc = ServerTime(response.Headers[HttpResponseHeader.LastModified]);
                }
                return ids.Install(listUtc);
            }
            catch (WebException e)
            {
                var answer = e.Response as HttpWebResponse;
                if (answer != null)
                {
                    answered = true;
                    HttpStatusCode code = answer.StatusCode;
                    string text = (int)code + " " + answer.StatusDescription;
                    answer.Close();
                    return (code == HttpStatusCode.NotModified) ? null : "RadioID.net answered " + text;
                }
                return "RadioID.net could not be reached: " + e.Message;
            }
            finally
            {
                if (File.Exists(ids.DownloadPath))
                {
                    try
                    {
                        File.Delete(ids.DownloadPath); // a broken download is not left lying about
                    }
                    catch (Exception)
                    {
                        // Next time.
                    }
                }
            }
        }

        // The server's Last-Modified, or now when it gave none.
        private static DateTime ServerTime(string header)
        {
            DateTime when;
            if (!string.IsNullOrEmpty(header) &&
                DateTime.TryParse(header, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when))
            {
                return when;
            }
            return DateTime.UtcNow;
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
