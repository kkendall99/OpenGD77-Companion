// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The map's pictures (core/MapTiles.cs says what they are): fetched from the
// map's servers on two threads of their own, kept on this PC so that a place
// seen once is there again without the internet, and the ones drawn lately
// kept in memory, already at the size they are drawn at. The window asks for
// what it is missing each time it draws; what has scrolled away before its
// turn is never fetched.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    internal struct TileKey : IEquatable<TileKey>
    {
        public TileKey(int layer, int z, int x, int y)
        {
            Layer = layer;
            Z = z;
            X = x;
            Y = y;
        }

        public readonly int Layer, Z, X, Y;

        public bool Equals(TileKey o)
        {
            return Layer == o.Layer && Z == o.Z && X == o.X && Y == o.Y;
        }

        public override bool Equals(object o)
        {
            return o is TileKey && Equals((TileKey)o);
        }

        public override int GetHashCode()
        {
            return ((Layer * 31 + Z) * 1000003 + X) * 1000033 + Y;
        }

        public TileKey Parent(int up)
        {
            return new TileKey(Layer, Z - up, X >> up, Y >> up);
        }
    }

    internal sealed class TileStore : IDisposable
    {
        // The preview's own pictures, so that it never fetches from the
        // servers; null in the program.
        internal static Func<MapLayer, int, int, int, Bitmap> Pretend { get; set; }

        private const int Fetchers = 2;           // OpenStreetMap's limit: two at once
        private const int InMemory = 240;          // tiles, about 60 MB at 100%
        private const long KeepMost = 300L << 20;  // on disk: past 300 MB, trimmed to 200
        private const long KeepTrimmed = 200L << 20;
        private static readonly TimeSpan FreshFor = TimeSpan.FromDays(7);
        private const int TryAgainMs = 30000;      // a tile that could not be had, asked for again after

        private static readonly string Agent = "OpenGD77-Companion/" + Program.Version + " (+https://github.com/kkendall99/OpenGD77-Companion)";

        private readonly Control owner;
        private readonly string dataFolder;
        private readonly int side;
        private readonly Dictionary<TileKey, Entry> memory = new Dictionary<TileKey, Entry>();
        private long use;              // counts draws; what was used in the current one is kept
        private long frameStart;

        private readonly object gate = new object();   // guards the four below
        private readonly List<TileKey> wanted = new List<TileKey>();
        private readonly HashSet<TileKey> fetching = new HashSet<TileKey>();
        private readonly Dictionary<TileKey, long> failedAt = new Dictionary<TileKey, long>();
        private bool stopping;
        private readonly List<Thread> threads = new List<Thread>();

        private volatile bool offline;
        private volatile string problem;

        private sealed class Entry
        {
            public Bitmap Picture;
            public long Used;
        }

        public TileStore(Control owner, string dataFolder, int side)
        {
            this.owner = owner;
            this.dataFolder = dataFolder;
            this.side = side;
        }

        // A tile arrived: the map draws again.
        public event Action Arrived;

        // The last fetch failed for want of a connection; false again at the next that works.
        public bool Offline { get { return offline; } }

        // What went wrong last, for the Details page; null when nothing has.
        public string Problem { get { return problem; } }

        // Before a draw: what this draw uses is kept in memory.
        public void BeginFrame()
        {
            frameStart = ++use;
        }

        // A tile in memory, or null. UI thread only.
        public Bitmap Get(TileKey key)
        {
            Entry e;
            if (memory.TryGetValue(key, out e))
            {
                e.Used = ++use;
                return e.Picture;
            }
            return null;
        }

        // After a draw: the tiles it lacked, the most wanted first. Replaces
        // what was asked before and not yet fetched.
        public void Want(List<TileKey> keys)
        {
            Start();
            long now = Clock.Now;
            lock (gate)
            {
                wanted.Clear();
                foreach (TileKey k in keys)
                {
                    long at;
                    if (fetching.Contains(k) || (failedAt.TryGetValue(k, out at) && now - at < TryAgainMs))
                    {
                        continue;
                    }
                    wanted.Add(k);
                }
                if (wanted.Count > 0)
                {
                    Monitor.PulseAll(gate);
                }
            }
        }

        private void Start()
        {
            if (threads.Count > 0)
            {
                return;
            }
            for (int i = 0; i < Fetchers; i++)
            {
                var t = new Thread(Fetch) { IsBackground = true, Name = "Map tiles " + (i + 1) };
                threads.Add(t);
                t.Start();
            }
            if (Pretend == null)
            {
                // Old tiles go, now and then, so that the folder does not grow for ever.
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        // CARTO's tiles from the first try at Dark: each a notice that a key is needed.
                        string carto = Path.Combine(dataFolder, TileFiles.FolderName, "dark");
                        if (Directory.Exists(carto))
                        {
                            Directory.Delete(carto, true);
                        }
                        TileFiles.Trim(dataFolder, KeepMost, KeepTrimmed);
                    }
                    catch (Exception e)
                    {
                        problem = "The map's folder could not be tidied: " + e.Message;
                    }
                });
            }
        }

        private void Fetch()
        {
            while (true)
            {
                TileKey k;
                lock (gate)
                {
                    while (!stopping && wanted.Count == 0)
                    {
                        Monitor.Wait(gate);
                    }
                    if (stopping)
                    {
                        return;
                    }
                    k = wanted[0];
                    wanted.RemoveAt(0);
                    fetching.Add(k);
                }

                Bitmap picture = null;
                try
                {
                    picture = Load(k);
                }
                catch (Exception e)
                {
                    problem = "A map tile could not be read: " + e.Message;
                }

                lock (gate)
                {
                    fetching.Remove(k);
                    if (picture == null)
                    {
                        failedAt[k] = Clock.Now;
                    }
                    else
                    {
                        failedAt.Remove(k);
                    }
                }
                if (picture != null)
                {
                    Hand(k, picture);
                }
            }
        }

        // From the disk when kept there lately, else from the server (asking
        // only whether it has changed, when one is kept), else the old copy.
        private Bitmap Load(TileKey k)
        {
            MapLayer layer = MapLayers.At(k.Layer);
            if (Pretend != null)
            {
                Bitmap made = Pretend(layer, k.Z, k.X, k.Y);
                return (made == null) ? null : Sized(made, layer.Night);
            }

            string path = TileFiles.PathOf(dataFolder, layer, k.Z, k.X, k.Y);
            var file = new FileInfo(path);
            byte[] bytes = null;
            if (file.Exists && DateTime.UtcNow - file.LastWriteTimeUtc < FreshFor)
            {
                bytes = File.ReadAllBytes(path);
            }
            else
            {
                bool same;
                byte[] fetched = Download(layer.Url(k.Z, k.X, k.Y), file.Exists ? file.LastWriteTimeUtc : (DateTime?)null, out same);
                if (fetched != null)
                {
                    bytes = fetched;
                    Keep(path, bytes);
                }
                else if (file.Exists)
                {
                    if (same)
                    {
                        Touch(path);
                    }
                    bytes = File.ReadAllBytes(path);   // unchanged, or the server cannot be reached: the old one will do
                }
            }
            if (bytes == null)
            {
                return null;
            }
            using (var stream = new MemoryStream(bytes))
            using (var image = Image.FromStream(stream))
            {
                return Sized(image, layer.Night);
            }
        }

        // The tile's bytes; null when the server says it has not changed
        // (same) or cannot be reached.
        private byte[] Download(string url, DateTime? kept, out bool same)
        {
            same = false;
            HttpWebRequest request = WebRequest.CreateHttp(url);
            request.UserAgent = Agent;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            if (kept.HasValue)
            {
                request.IfModifiedSince = kept.Value.ToLocalTime();
            }
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (Stream body = response.GetResponseStream())
                using (var copy = new MemoryStream())
                {
                    offline = false;
                    if (!(response.ContentType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    {
                        problem = "The map's server sent something that is not a picture, for " + url + ".";
                        return null;
                    }
                    body.CopyTo(copy);
                    return copy.ToArray();
                }
            }
            catch (WebException e)
            {
                var answer = e.Response as HttpWebResponse;
                if (answer != null)
                {
                    offline = false;
                    same = answer.StatusCode == HttpStatusCode.NotModified;
                    if (!same)
                    {
                        problem = "The map's server answered " + (int)answer.StatusCode + " " + answer.StatusDescription + " for " + url + ".";
                    }
                    answer.Close();
                }
                else
                {
                    offline = true;
                    problem = "The map's server could not be reached: " + e.Message;
                }
                return null;
            }
        }

        private static void Keep(string path, byte[] bytes)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string part = path + ".part";
                File.WriteAllBytes(part, bytes);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(part, path);
            }
            catch (IOException)
            {
                // Two fetchers wrote the same tile, or the disk is full: it is shown all the same.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void Touch(string path)
        {
            try
            {
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        // At the size it is drawn at, made once here, not at each draw; for
        // a night map, with its colours turned as well.
        private Bitmap Sized(Image image, bool night)
        {
            var b = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            using (ImageAttributes colours = night ? NightColours() : null)
            {
                g.InterpolationMode = (image.Width == side) ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(image, new Rectangle(0, 0, side, side), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, colours);
            }
            if (Pretend != null)
            {
                image.Dispose();
            }
            return b;
        }

        // A street map turned into a dark one, as web maps' "dark mode" does
        // it: every colour inverted (light land dark, black words light),
        // then the hue turned half way round, which puts the hues back (the
        // inverted water, brown, is blue again), and the whole kept off pure
        // black and white. One matrix: out = Lift + Keep * (1 - H * in), H
        // the standard hue rotation by 180 degrees.
        private static ImageAttributes NightColours()
        {
            const float Keep = 0.86f, Lift = 0.07f;
            float[,] h =
            {
                { -0.574f, 1.430f, 0.144f },
                { 0.426f, 0.430f, 0.144f },
                { 0.426f, 1.430f, -0.856f },
            };
            var m = new float[5][];
            for (int i = 0; i < 5; i++)
            {
                m[i] = new float[5];
            }
            for (int from = 0; from < 3; from++)
            {
                for (int to = 0; to < 3; to++)
                {
                    m[from][to] = -Keep * h[to, from];   // GDI+ reads a colour as a row: m[in][out]
                }
            }
            m[3][3] = 1;
            m[4][0] = m[4][1] = m[4][2] = Keep + Lift;
            var a = new ImageAttributes();
            a.SetColorMatrix(new ColorMatrix(m));
            return a;
        }

        // To the window's thread, where the memory is.
        private void Hand(TileKey k, Bitmap picture)
        {
            try
            {
                if (owner.IsDisposed || !owner.IsHandleCreated)
                {
                    picture.Dispose();
                    return;
                }
                owner.BeginInvoke((Action)(() =>
                {
                    if (owner.IsDisposed)
                    {
                        picture.Dispose();
                        return;
                    }
                    Entry e;
                    if (memory.TryGetValue(k, out e))
                    {
                        e.Picture.Dispose();
                    }
                    memory[k] = new Entry { Picture = picture, Used = ++use };
                    Forget();
                    Arrived?.Invoke();
                }));
            }
            catch (InvalidOperationException)
            {
                picture.Dispose();   // the window closed meanwhile
            }
        }

        // Past InMemory, the tiles drawn longest ago, never one the current draw uses.
        private void Forget()
        {
            if (memory.Count <= InMemory)
            {
                return;
            }
            var old = new List<KeyValuePair<TileKey, Entry>>();
            foreach (KeyValuePair<TileKey, Entry> p in memory)
            {
                if (p.Value.Used < frameStart)
                {
                    old.Add(p);
                }
            }
            old.Sort((a, b) => a.Value.Used.CompareTo(b.Value.Used));
            for (int i = 0; i < old.Count && memory.Count > InMemory; i++)
            {
                memory.Remove(old[i].Key);
                old[i].Value.Picture.Dispose();
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                stopping = true;
                wanted.Clear();
                Monitor.PulseAll(gate);
            }
            foreach (Entry e in memory.Values)
            {
                e.Picture.Dispose();
            }
            memory.Clear();
        }
    }
}
