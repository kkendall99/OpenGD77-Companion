// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Maps page's map: the tiles (TileStore.cs), the stations on them as the
// pictures the Heard list gives them with their callsigns beside, this
// station in the display's light, a scale and the map makers' credit. Drag
// to move it, the wheel or + and - to zoom at the pointer, a double-click to
// zoom in there. A click on a station says which (MarkClicked); the page
// opens its card (MapCard, below), which follows the station as the map moves.
//
// The station heard last is drawn in red, the colour of transmitting: rings
// spread from it for a few seconds as its packet comes in, and it stays red
// until the next one. When its packet was for another station (a message, an
// ack) that one is edged in red, with a red arrow to it. A plate top left
// names the last one heard; a click on it goes to the station.
//
// A station that names a voice frequency in its packets (VoiceChannel) has
// it beside its callsign, on the radio display's green, and a green corner on
// its picture: its card can tune the radio there.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    // A station to put on the map.
    internal sealed class MapMark
    {
        public string Call;
        public double Latitude, Longitude;
        public Glyph Picture;
        public Tone Tone;
        public bool Old;    // not heard for a while: drawn grey
        public bool Me;     // this station
        public string Frequency;   // the voice frequency it names, "145.310"; null for none
        public bool Direct;        // heard straight from it (in the Heard filter's time): bars after its callsign
        public int Bars;           // ... how many lit, 1 to 5; 0 when the radio did not say how strong
        public string Via;         // the digipeater its last packet came through, when not Direct; null when not known
    }

    internal sealed class MapView : Control
    {
        private readonly TileStore tiles;
        private readonly int side;               // a tile's pixels, at the screen's text size
        private MapLayer layer = MapLayers.Street;
        private int zoom = 4;
        private double cx, cy;                   // the centre, in the world's pixels at zoom
        private List<MapMark> marks = new List<MapMark>();
        private readonly List<Placed> placed = new List<Placed>();   // as last drawn, the last on top
        private readonly Dictionary<string, int> labelWidths = new Dictionary<string, int>();
        private string selected;
        private string pointed;
        private bool down, dragging, swallowUp;
        private Point downAt;
        private double downCx, downCy;
        private int wheel;
        private Rectangle creditBox;

        // The station heard last, who its packet was for, and the plate that names them.
        private const int RippleMs = 4000;   // how long the rings spread from a station just heard
        private const int RingEvery = 500, RingLife = 1500;
        private const int GlideMs = 600;
        private string latest, latestTo, latestWhat;
        private DateTime latestWhen;
        private long latestAt = Clock.LongAgo;
        private Rectangle latestBox;
        private readonly Timer moving;
        private bool gliding;
        private double glideFromX, glideFromY, glideToX, glideToY;
        private long glideAt;

        private sealed class Placed
        {
            public MapMark Mark;
            public int Index;           // its place in marks: the oldest first
            public PointF At;
            public RectangleF Chip;
            public Rectangle Label;     // empty when another label is already there
        }

        public MapView(string dataFolder)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            side = Theme.S(256);
            tiles = new TileStore(this, dataFolder, side);
            tiles.Arrived += Invalidate;
            TabStop = true;
            AccessibleName = "Map";
            AccessibleRole = AccessibleRole.Graphic;
            moving = new Timer { Interval = 33 };
            moving.Tick += (s, e) => Step();
            CentreOn(39.5, -98.35, 4);   // the United States, until there is somewhere better
        }

        // A click on the plate that names the station heard last: its callsign.
        public event Action<string> LatestClicked;

        // A click on a station: its callsign; on the map, or on this station: null.
        public event Action<string> MarkClicked;

        // A double-click on a station, or Enter with one picked.
        public event Action<string> MarkOpened;

        // Moved or zoomed.
        public event Action ViewChanged;

        public bool Metric { get; set; }

        // Stations that have a place but are left off by the page's filters.
        public HashSet<string> Hidden { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public MapLayer Layer
        {
            get { return layer; }
            set
            {
                layer = value ?? MapLayers.Street;
                if (zoom > layer.MaxZoom)
                {
                    ZoomBy(layer.MaxZoom - zoom);
                }
                Invalidate();
            }
        }

        public int Zoom { get { return zoom; } }

        public double Latitude
        {
            get
            {
                double lat, lon;
                MapMath.FromWorld(cx, cy, World, out lat, out lon);
                return lat;
            }
        }

        public double Longitude
        {
            get
            {
                double lat, lon;
                MapMath.FromWorld(cx, cy, World, out lat, out lon);
                return lon;
            }
        }

        // The map's server could not be reached at the last try.
        public bool Offline { get { return tiles.Offline; } }

        public string Problem { get { return tiles.Problem; } }

        // The station picked, drawn so; null for none.
        public string Selected
        {
            get { return selected; }
            set
            {
                if (selected != value)
                {
                    selected = value;
                    Invalidate();
                }
            }
        }

        // Oldest first: the newest is drawn on top.
        public void SetMarks(List<MapMark> list)
        {
            marks = list ?? new List<MapMark>();
            if (pointed != null && !marks.Exists(m => m.Call == pointed))
            {
                pointed = null;
            }
            Invalidate();
        }

        // A packet just in: from, and who it was for (null when nobody, as for
        // a position); what it was, as the APRS page says it; when, local time.
        public void ShowLatest(string from, string to, string what, DateTime whenLocal)
        {
            latest = from;
            latestTo = (to != null && !Same(to, from)) ? to : null;
            latestWhat = what ?? "";
            latestWhen = whenLocal;
            latestAt = Clock.Now;
            moving.Start();
            Invalidate();
        }

        // The map glides to the station heard last, and halfway to the one its
        // packet was for when both fit at this zoom. False when the station has
        // not said where it is.
        public bool BringLatest()
        {
            MapMark from = FindMark(latest);
            if (from == null)
            {
                return false;
            }
            if (down)
            {
                return true;   // not out of the hand of someone dragging it
            }
            double world = World, x, y;
            MapMath.ToWorld(from.Latitude, from.Longitude, world, out x, out y);
            MapMark to = FindMark(latestTo);
            if (to != null)
            {
                double x2, y2;
                MapMath.ToWorld(to.Latitude, to.Longitude, world, out x2, out y2);
                double dx = x2 - x;
                dx -= Math.Round(dx / world) * world;
                int margin = Theme.S(80);
                if (Math.Abs(dx) < Width - margin * 2 && Math.Abs(y2 - y) < Height - margin * 2)
                {
                    x += dx / 2;
                    y = (y + y2) / 2;
                }
            }
            GlideTo(x, y);
            return true;
        }

        public void CentreOn(double lat, double lon, int newZoom)
        {
            gliding = false;
            zoom = Math.Max(MapMath.MinZoom, Math.Min(layer.MaxZoom, newZoom));
            MapMath.ToWorld(lat, lon, World, out cx, out cy);
            Settle();
            Invalidate();
            Moved();
        }

        // So that every one of the places shows, as close as zoom most.
        public void Fit(List<PointF> latLons, int most)
        {
            if (latLons == null || latLons.Count == 0)
            {
                return;
            }
            double south = 90, north = -90, west = 180, east = -180;
            foreach (PointF p in latLons)
            {
                south = Math.Min(south, p.X);
                north = Math.Max(north, p.X);
                west = Math.Min(west, p.Y);
                east = Math.Max(east, p.Y);
            }
            gliding = false;
            int margin = Theme.S(70);
            int z = MapMath.ZoomToFit(south, west, north, east, Math.Max(1, Width - margin * 2), Math.Max(1, Height - margin * 2), side,
                                      Math.Min(most, layer.MaxZoom));
            zoom = z;
            double x1, y1, x2, y2;
            MapMath.ToWorld(north, west, World, out x1, out y1);
            MapMath.ToWorld(south, east, World, out x2, out y2);
            cx = (x1 + x2) / 2;
            cy = (y1 + y2) / 2;
            Settle();
            Invalidate();
            Moved();
        }

        public void ZoomBy(int steps)
        {
            ZoomAt(steps, new Point(Width / 2, Height / 2));
        }

        // Where the station is on the control now; false when off it.
        public bool PointOf(string call, out Point at)
        {
            at = Point.Empty;
            MapMark m = marks.Find(k => k.Call == call);
            if (m == null)
            {
                return false;
            }
            PointF p = ScreenOf(m.Latitude, m.Longitude);
            at = Point.Round(p);
            return p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
        }

        // The station's picture and callsign on the control now; false when
        // the station is off it.
        public bool AreaOf(string call, out Rectangle area)
        {
            area = Rectangle.Empty;
            Point at;
            if (!PointOf(call, out at))
            {
                return false;
            }
            int chip = Theme.S(26);
            int labelHigh = Theme.SmallBold.Height + Theme.S(4);
            int left = at.X - chip / 2;
            int right = at.X + chip / 2 + Theme.S(3) + LabelWidth(FindMark(call) ?? new MapMark { Call = call });
            int high = Math.Max(chip, labelHigh);
            area = new Rectangle(left, at.Y - high / 2, right - left, high);
            return true;
        }

        private double World
        {
            get { return MapMath.WorldSize(zoom, side); }
        }

        // The copy of the world nearest the centre: the map goes round.
        private PointF ScreenOf(double lat, double lon)
        {
            double world = World;
            double x, y;
            MapMath.ToWorld(lat, lon, world, out x, out y);
            double dx = x - cx;
            dx -= Math.Round(dx / world) * world;
            return new PointF((float)(Width / 2.0 + dx), (float)(Height / 2.0 + y - cy));
        }

        private void Settle()
        {
            double world = World;
            cx %= world;
            if (cx < 0)
            {
                cx += world;
            }
            cy = Math.Max(0, Math.Min(world, cy));
        }

        private void ZoomAt(int steps, Point at)
        {
            int z = Math.Max(MapMath.MinZoom, Math.Min(layer.MaxZoom, zoom + steps));
            if (z == zoom)
            {
                return;
            }
            gliding = false;
            // The place under the pointer stays under it.
            double offX = at.X - Width / 2.0, offY = at.Y - Height / 2.0;
            double f = Math.Pow(2, z - zoom);
            double px = (cx + offX) * f, py = (cy + offY) * f;
            zoom = z;
            cx = px - offX;
            cy = py - offY;
            Settle();
            Invalidate();
            Moved();
        }

        private void Moved()
        {
            ViewChanged?.Invoke();
        }

        private static bool Same(string a, string b)
        {
            return a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private MapMark FindMark(string call)
        {
            return (call == null) ? null : marks.Find(k => Same(k.Call, call));
        }

        // A short way: a glide. Far, or while the page is not showing: there at once.
        private void GlideTo(double x, double y)
        {
            double world = World;
            double dx = x - cx;
            dx -= Math.Round(dx / world) * world;
            double dy = y - cy;
            if (Math.Abs(dx) < 1 && Math.Abs(dy) < 1)
            {
                return;
            }
            if (!Visible || Math.Abs(dx) > Width * 3 || Math.Abs(dy) > Height * 3)
            {
                gliding = false;
                cx += dx;
                cy = y;
                Settle();
                Invalidate();
                Moved();
                return;
            }
            glideFromX = cx;
            glideFromY = cy;
            glideToX = cx + dx;
            glideToY = y;
            glideAt = Clock.Now;
            gliding = true;
            moving.Start();
        }

        // Each frame of the glide and of the rings.
        private void Step()
        {
            long now = Clock.Now;
            bool rippling = now - latestAt < RippleMs;
            if (gliding)
            {
                double t = Math.Min(1.0, (now - glideAt) / (double)GlideMs);
                double ease = 1 - Math.Pow(1 - t, 3);
                cx = glideFromX + (glideToX - glideFromX) * ease;
                cy = glideFromY + (glideToY - glideFromY) * ease;
                Settle();
                gliding = t < 1.0;
                Moved();
            }
            if (!gliding && !rippling)
            {
                moving.Stop();
            }
            if (Visible)
            {
                Invalidate();
            }
        }

        // ------------------------------------------------------------------
        // Drawing

        private static Color GroundOf(MapLayer l)
        {
            // What shows where a tile has not come yet: the map's own land colour.
            return (l == MapLayers.Dark) ? Color.FromArgb(0x26, 0x29, 0x2C)
                 : (l == MapLayers.Topo) ? Color.FromArgb(0xEC, 0xEA, 0xE0)
                 : Color.FromArgb(0xF2, 0xEF, 0xE9);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = Width, h = Height;
            if (w <= 0 || h <= 0)
            {
                return;
            }
            g.Clear(GroundOf(layer));
            double left = cx - w / 2.0, top = cy - h / 2.0;
            long ox = (long)Math.Round(-left), oy = (long)Math.Round(-top);
            int n = 1 << zoom;
            int tx0 = (int)Math.Floor(left / side), tx1 = (int)Math.Floor((left + w - 1) / side);
            int ty0 = Math.Max(0, (int)Math.Floor(top / side)), ty1 = Math.Min(n - 1, (int)Math.Floor((top + h - 1) / side));

            tiles.BeginFrame();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            var missing = new List<KeyValuePair<double, TileKey>>();
            for (int ty = ty0; ty <= ty1; ty++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    var key = new TileKey(layer.Index, zoom, MapMath.Wrap(tx, zoom), ty);
                    int sx = (int)(ox + (long)tx * side), sy = (int)(oy + (long)ty * side);
                    Bitmap b = tiles.Get(key);
                    if (b != null)
                    {
                        g.DrawImageUnscaled(b, sx, sy);
                        continue;
                    }
                    DrawFromParent(g, key, sx, sy);
                    double dx = (tx + 0.5) * side - cx, dy = (ty + 0.5) * side - cy;
                    missing.Add(new KeyValuePair<double, TileKey>(dx * dx + dy * dy, key));
                }
            }
            g.PixelOffsetMode = PixelOffsetMode.Default;
            missing.Sort((a, b) => a.Key.CompareTo(b.Key));
            tiles.Want(missing.ConvertAll(p => p.Value));

            bool noPictures = missing.Count > 0 && tiles.Offline;
            if (noPictures)
            {
                DrawGrid(g, left, top);
            }
            DrawMarks(g);
            DrawScale(g);
            DrawCredit(g);
            int noteTop = DrawLatest(g);
            if (noPictures)
            {
                DrawNote(g, "No internet: the map's pictures cannot be fetched. Places seen before still show.", noteTop);
            }
            if (Focused && ShowFocusCues)
            {
                int edge = Theme.EdgeWidth * 2;
                using (var pen = new Pen(Theme.Blue, edge))
                {
                    g.DrawRectangle(pen, edge / 2f, edge / 2f, w - edge, h - edge);
                }
            }
        }

        // While a tile is on its way: the part of a smaller-scale tile already
        // here that covers the same ground, enlarged.
        private void DrawFromParent(Graphics g, TileKey key, int sx, int sy)
        {
            for (int up = 1; up <= 6 && key.Z - up >= 0; up++)
            {
                Bitmap parent = tiles.Get(key.Parent(up));
                if (parent == null)
                {
                    continue;
                }
                float part = side / (float)(1 << up);
                float px = (key.X - ((key.X >> up) << up)) * part;
                float py = (key.Y - ((key.Y >> up) << up)) * part;
                g.DrawImage(parent, new RectangleF(sx, sy, side, side), new RectangleF(px, py, part, part), GraphicsUnit.Pixel);
                return;
            }
        }

        // Lines of latitude and longitude, labelled, for a map with no pictures.
        private void DrawGrid(Graphics g, double left, double top)
        {
            double world = World;
            double south, west, north, east;
            MapMath.FromWorld(left, top + Height, world, out south, out west);
            MapMath.FromWorld(left + Width, top, world, out north, out east);
            double step = MapMath.RoundDown((east - west) / 4);
            if (!(step > 0))
            {
                return;
            }
            int places = Math.Max(0, Math.Min(4, (int)Math.Ceiling(-Math.Log10(step) - 1e-9)));
            string format = (places == 0) ? "0" : "0." + new string('0', places);
            Color ink = (layer == MapLayers.Dark) ? Theme.OnInkMuted : Theme.TextMuted;
            using (var pen = new Pen(Color.FromArgb(90, ink), Theme.EdgeWidth))
            {
                for (double lon = Math.Ceiling(west / step) * step; lon <= east; lon += step)
                {
                    float x = (float)((lon + 180) / 360 * world - left);
                    g.DrawLine(pen, x, 0, x, Height);
                    string text = Math.Abs(lon).ToString(format, CultureInfo.InvariantCulture) + ((lon < 0) ? " W" : " E");
                    Theme.Draw(g, text, Theme.Small, new Rectangle((int)x + Theme.S(4), Height - Theme.S(52), Theme.S(120), Theme.S(20)), ink);
                }
                double latStep = step;
                for (double lat = Math.Ceiling(south / latStep) * latStep; lat <= north; lat += latStep)
                {
                    double x, y;
                    MapMath.ToWorld(lat, 0, world, out x, out y);
                    float sy = (float)(y - top);
                    g.DrawLine(pen, 0, sy, Width, sy);
                    string text = Math.Abs(lat).ToString(format, CultureInfo.InvariantCulture) + ((lat < 0) ? " S" : " N");
                    Theme.Draw(g, text, Theme.Small, new Rectangle(Theme.S(6), (int)sy - Theme.S(20), Theme.S(120), Theme.S(20)), ink);
                }
            }
        }

        // The callsign's part of the label, and the frequency's after it.
        private int TextWidth(string text)
        {
            int width;
            if (!labelWidths.TryGetValue(text, out width))
            {
                width = Theme.Measure(text, Theme.SmallBold).Width + Theme.S(10);
                labelWidths[text] = width;
            }
            return width;
        }

        private int LabelWidth(MapMark m)
        {
            return TextWidth(m.Call) + ((m.Frequency != null) ? TextWidth(m.Frequency) - Theme.EdgeWidth : 0)
                 + (m.Direct ? BarsWidth - Theme.EdgeWidth : 0);
        }

        // The signal bars after a callsign heard direct: five, rising, as on a meter.
        private static int BarsWidth { get { return Theme.S(28); } }

        // Below this zoom only the stations heard direct have their callsign;
        // one heard through a digipeater has it when pointed at, picked or just heard.
        private const int AllNamesZoom = 10;

        private void DrawMarks(Graphics g)
        {
            placed.Clear();
            float chip = Theme.S(26);
            int labelHigh = Theme.SmallBold.Height + Theme.S(4);
            int reach = Theme.S(200);   // how far off the edge a station can be and still show its label
            for (int i = 0; i < marks.Count; i++)
            {
                MapMark m = marks[i];
                PointF p = ScreenOf(m.Latitude, m.Longitude);
                if (p.X < -reach || p.Y < -chip || p.X > Width + chip || p.Y > Height + chip)
                {
                    continue;
                }
                placed.Add(new Placed { Mark = m, Index = i, At = p, Chip = new RectangleF(p.X - chip / 2, p.Y - chip / 2, chip, chip) });
            }
            // On top, and the first to have its label: the station picked, the
            // one under the pointer, this station, then the newest.
            placed.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            var order = new List<Placed>(placed);
            order.Reverse();
            var taken = new List<Rectangle>();
            foreach (Placed p in order)
            {
                MapMark m = p.Mark;
                if (!m.Me && !m.Direct && zoom < AllNamesZoom && m.Call != selected && m.Call != pointed && !Same(m.Call, latest) && !Same(m.Call, latestTo))
                {
                    continue;   // the map is not buried in the names of stations far off
                }
                var label = new Rectangle((int)(p.Chip.Right + Theme.S(3)), (int)(p.At.Y - labelHigh / 2f), LabelWidth(p.Mark), labelHigh);
                if (!taken.Exists(t => t.IntersectsWith(label)))
                {
                    p.Label = label;
                    taken.Add(label);
                }
            }
            DrawLink(g, chip);
            DrawPath(g, chip);
            foreach (Placed p in placed)
            {
                DrawMark(g, p);
            }
            DrawRings(g, chip);
        }

        // The red arrow from the station heard last to the one its packet was
        // for, under the stations. Drawn when either is off the map too: it
        // points the way.
        private void DrawLink(Graphics g, float chip)
        {
            MapMark from = FindMark(latest), to = FindMark(latestTo);
            if (from == null || to == null)
            {
                return;
            }
            PointF a = ScreenOf(from.Latitude, from.Longitude), b = ScreenOf(to.Latitude, to.Longitude);
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            float off = chip / 2 + Theme.S(6);
            if (length < off * 2 + Theme.S(8) || Math.Abs(a.X) > 1e6f || Math.Abs(a.Y) > 1e6f || Math.Abs(b.X) > 1e6f || Math.Abs(b.Y) > 1e6f)
            {
                return;
            }
            float ux = dx / length, uy = dy / length;
            var p1 = new PointF(a.X + ux * off, a.Y + uy * off);
            var p2 = new PointF(b.X - ux * off, b.Y - uy * off);
            Theme.Smooth(g);
            using (var casing = new Pen(Color.FromArgb(190, Color.White), Theme.S(6f)))
            using (var pen = new Pen(Theme.Red, Theme.S(3f)))
            using (var head = new AdjustableArrowCap(3.2f, 3.6f, true))
            {
                casing.StartCap = casing.EndCap = LineCap.Round;
                g.DrawLine(casing, p1, p2);
                pen.StartCap = LineCap.Round;
                pen.CustomEndCap = head;
                g.DrawLine(pen, p1, p2);
            }
            // While the packet is new, a dot runs along it, from the sender.
            long age = Clock.Now - latestAt;
            if (age >= 0 && age < RippleMs)
            {
                float t = (age % 1000) / 1000f;
                var dot = new PointF(p1.X + (p2.X - p1.X) * t, p1.Y + (p2.Y - p1.Y) * t);
                float r = Theme.S(5f);
                using (var fill = new SolidBrush(Theme.Red))
                using (var rim = new Pen(Color.White, Theme.S(1.5f)))
                {
                    g.FillEllipse(fill, dot.X - r, dot.Y - r, r * 2, r * 2);
                    g.DrawEllipse(rim, dot.X - r, dot.Y - r, r * 2, r * 2);
                }
            }
        }

        // The way the open card's station reached this one, when it came through
        // a digipeater the map knows: a dashed line from it to the digipeater,
        // and on to this station, under the stations.
        private void DrawPath(Graphics g, float chip)
        {
            MapMark from = FindMark(selected);
            MapMark digi = (from != null && !from.Direct) ? FindMark(from.Via) : null;
            if (digi == null || digi == from)
            {
                return;
            }
            MapMark me = marks.Find(k => k.Me);
            var points = new List<PointF> { ScreenOf(from.Latitude, from.Longitude), ScreenOf(digi.Latitude, digi.Longitude) };
            if (me != null)
            {
                points.Add(ScreenOf(me.Latitude, me.Longitude));
            }
            Theme.Smooth(g);
            float off = chip / 2 + Theme.S(5);
            using (var casing = new Pen(Color.FromArgb(170, Color.White), Theme.S(4.5f)))
            using (var pen = new Pen(Theme.BlueInk, Theme.S(2f)))
            using (var head = new AdjustableArrowCap(3.5f, 4f, true))
            {
                pen.DashStyle = DashStyle.Dash;
                pen.CustomEndCap = head;
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    PointF a = points[i], b = points[i + 1];
                    float dx = b.X - a.X, dy = b.Y - a.Y;
                    float length = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (length < off * 2 + Theme.S(8) || Math.Abs(a.X) > 1e6f || Math.Abs(a.Y) > 1e6f || Math.Abs(b.X) > 1e6f || Math.Abs(b.Y) > 1e6f)
                    {
                        continue;
                    }
                    float ux = dx / length, uy = dy / length;
                    var p1 = new PointF(a.X + ux * off, a.Y + uy * off);
                    var p2 = new PointF(b.X - ux * off, b.Y - uy * off);
                    g.DrawLine(casing, p1, p2);
                    g.DrawLine(pen, p1, p2);
                }
            }
        }

        // Rings spreading from the station just heard, over the others, for
        // the first few seconds: one every half second, each fading as it grows.
        private void DrawRings(Graphics g, float chip)
        {
            long age = Clock.Now - latestAt;
            if (age < 0 || age >= RippleMs)
            {
                return;
            }
            Placed p = placed.Find(k => Same(k.Mark.Call, latest));
            if (p == null)
            {
                return;
            }
            Theme.Smooth(g);
            for (long start = 0; start + RingLife <= RippleMs; start += RingEvery)
            {
                long ringAge = age - start;
                if (ringAge < 0 || ringAge >= RingLife)
                {
                    continue;
                }
                float f = ringAge / (float)RingLife;
                float r = chip / 2 + Theme.S(4f) + f * Theme.S(46f);
                using (var pen = new Pen(Color.FromArgb((int)(230 * (1 - f)), Theme.Red), Theme.S(3.5f) * (1 - f * 0.6f)))
                {
                    g.DrawEllipse(pen, p.At.X - r, p.At.Y - r, r * 2, r * 2);
                }
            }
        }

        // Higher is drawn later (on top) and labelled first.
        private long Rank(Placed p)
        {
            long r = p.Index;
            if (p.Mark.Direct)
            {
                r += 1L << 19;   // labelled before those heard through a digipeater
            }
            if (p.Mark.Me)
            {
                r += 1L << 20;
            }
            if (Same(p.Mark.Call, latestTo))
            {
                r += 1L << 21;
            }
            if (Same(p.Mark.Call, latest))
            {
                r += 1L << 22;
            }
            if (p.Mark.Call == pointed)
            {
                r += 1L << 23;
            }
            if (p.Mark.Call == selected)
            {
                r += 1L << 24;
            }
            return r;
        }

        private void DrawMark(Graphics g, Placed p)
        {
            MapMark m = p.Mark;
            bool picked = m.Call == selected;
            bool last = Same(m.Call, latest);
            bool forIt = Same(m.Call, latestTo);
            RectangleF ring = RectangleF.Inflate(p.Chip, Theme.S(3), Theme.S(3));
            Theme.Smooth(g);
            if (m.Me)
            {
                // This station: in the display's light on its dark, as the radio's flags are.
                if (last || forIt)
                {
                    Theme.StrokeRound(g, Theme.Red, ring, Theme.Corner + Theme.S(2), Theme.S(2.5f));
                }
                Theme.FillRound(g, Theme.LitDark, p.Chip, Theme.Corner);
                Theme.StrokeRound(g, Theme.Lit, p.Chip, Theme.Corner, Theme.EdgeWidth);
                float inset = p.Chip.Width * 0.2f;
                Icons.Draw(g, Glyph.Radio, RectangleF.Inflate(p.Chip, -inset, -inset), Theme.Lit, 2.1f);
            }
            else
            {
                if (picked || last)
                {
                    // A ring round the one whose card is open (blue), or the one heard last (red).
                    Theme.FillRound(g, picked ? Theme.BlueInk : Theme.Red, ring, Theme.Corner + Theme.S(2));
                }
                Icons.DrawChip(g, m.Picture, m.Old ? Tone.Grey : m.Tone, p.Chip);
                if (m.Frequency != null)
                {
                    // A corner of the radio display's green: the radio can be tuned to it.
                    float d = Theme.S(10f);
                    var dot = new RectangleF(p.Chip.Right - d * 0.7f, p.Chip.Top - d * 0.3f, d, d);
                    Theme.FillRound(g, Theme.Lit, dot, Theme.S(2));
                    Theme.StrokeRound(g, Theme.LitDark, dot, Theme.S(2), Theme.S(1.5f));
                }
                if (forIt && !picked)
                {
                    Theme.StrokeRound(g, Theme.Red, RectangleF.Inflate(ring, Theme.S(1), Theme.S(1)), Theme.Corner + Theme.S(3), Theme.S(2.5f));
                }
            }
            if (p.Label.IsEmpty)
            {
                return;
            }
            Color back, edge, ink;
            float edgeWide = Theme.EdgeWidth;
            if (m.Me)
            {
                back = Theme.LitDark;
                edge = (last || forIt) ? Theme.Red : Theme.LitEdge;
                ink = Theme.Lit;
            }
            else if (picked)
            {
                back = Theme.Selected;
                edge = Theme.BlueInk;
                ink = Theme.Text;
            }
            else if (last)
            {
                back = Theme.Red;
                edge = Theme.RedInk;
                ink = Theme.OnInk;
            }
            else if (forIt)
            {
                back = Theme.Surface;
                edge = Theme.Red;
                ink = Theme.RedInk;
                edgeWide = Theme.S(2f);
            }
            else
            {
                back = m.Old ? Theme.Legend : Theme.Surface;
                edge = (m.Call == pointed) ? Theme.Text : Theme.LineStrong;
                ink = m.Old ? Theme.TextMuted : Theme.Text;
            }
            Rectangle name = p.Label;
            if (m.Frequency != null)
            {
                // The frequency after the callsign, as the radio's display would show it.
                int part = TextWidth(m.Frequency);
                var tab = new Rectangle(name.Right - part, name.Y, part, name.Height);
                name = new Rectangle(name.X, name.Y, name.Width - part + Theme.EdgeWidth, name.Height);
                Theme.FillRound(g, Theme.Lit, tab, Theme.Corner);
                Theme.StrokeRound(g, Theme.LitDark, tab, Theme.Corner, Theme.EdgeWidth);
                Theme.DrawCentre(g, m.Frequency, Theme.SmallBold, tab, Theme.LitDark);
            }
            if (m.Direct && !m.Me)
            {
                // Heard straight from it: the signal, as bars on the display's green.
                var tab = new Rectangle(name.Right - BarsWidth, name.Y, BarsWidth, name.Height);
                name = new Rectangle(name.X, name.Y, name.Width - BarsWidth + Theme.EdgeWidth, name.Height);
                Theme.FillRound(g, Theme.Lit, tab, Theme.Corner);
                Theme.StrokeRound(g, Theme.LitDark, tab, Theme.Corner, Theme.EdgeWidth);
                DrawBars(g, Rectangle.Inflate(tab, -Theme.S(6), -Theme.S(4)), m.Bars, Theme.LitDark, Theme.Mix(Theme.Lit, Theme.LitDark, 0.2f));
            }
            Theme.FillRound(g, back, name, Theme.Corner);
            Theme.StrokeRound(g, edge, name, Theme.Corner, edgeWide);
            Theme.DrawCentre(g, m.Call, Theme.SmallBold, name, ink);
        }

        // Five bars rising left to right in the box, the first `lit` in `on`,
        // the rest in `off`. Also the map card's.
        internal static void DrawBars(Graphics g, Rectangle box, int lit, Color on, Color off)
        {
            const int count = 5;
            float gap = Math.Max(1f, Theme.S(1.5f));
            float wide = (box.Width - gap * (count - 1)) / count;
            using (var litBrush = new SolidBrush(on))
            using (var offBrush = new SolidBrush(off))
            {
                for (int i = 0; i < count; i++)
                {
                    float high = box.Height * (0.36f + 0.16f * i);
                    var bar = new RectangleF(box.X + i * (wide + gap), box.Bottom - high, wide, high);
                    g.FillRectangle((i < lit) ? litBrush : offBrush, bar);
                }
            }
        }

        // A bar a round number of miles or feet long (km or m), bottom left.
        private void DrawScale(Graphics g)
        {
            double perPixel = MapMath.MetresPerPixel(Latitude, World);
            int most = Theme.S(120);
            double metres = most * perPixel;
            double length;
            string text;
            if (Metric)
            {
                if (metres >= 1000)
                {
                    double km = MapMath.RoundDown(metres / 1000);
                    length = km * 1000;
                    text = km.ToString("0.###", CultureInfo.InvariantCulture) + " km";
                }
                else
                {
                    length = MapMath.RoundDown(metres);
                    text = length.ToString("0.###", CultureInfo.InvariantCulture) + " m";
                }
            }
            else
            {
                double miles = metres / 1609.344;
                if (miles >= 1)
                {
                    double whole = MapMath.RoundDown(miles);
                    length = whole * 1609.344;
                    text = whole.ToString("0.###", CultureInfo.InvariantCulture) + " mi";
                }
                else
                {
                    double feet = MapMath.RoundDown(metres * 3.28084);
                    length = feet / 3.28084;
                    text = feet.ToString("0.###", CultureInfo.InvariantCulture) + " ft";
                }
            }
            int bar = (int)Math.Round(length / perPixel);
            if (bar <= 0)
            {
                return;
            }
            int pad = Theme.S(8);
            int textWide = Theme.Measure(text, Theme.SmallBold).Width;
            int high = Theme.S(26);
            var plate = new Rectangle(Theme.S(10), Height - Theme.S(10) - high, pad + bar + Theme.S(8) + textWide + pad, high);
            Theme.Smooth(g);
            Theme.FillRound(g, Color.FromArgb(230, Theme.Surface), plate, Theme.Corner);
            Theme.StrokeRound(g, Theme.LineStrong, plate, Theme.Corner, Theme.EdgeWidth);
            int y = plate.Y + high / 2 + Theme.S(4);
            int x = plate.X + pad;
            using (var pen = new Pen(Theme.Text, Theme.S(2f)))
            {
                g.DrawLine(pen, x, y, x + bar, y);
                g.DrawLine(pen, x, y - Theme.S(7), x, y);
                g.DrawLine(pen, x + bar, y - Theme.S(7), x + bar, y);
            }
            Theme.Draw(g, text, Theme.SmallBold, new Rectangle(x + bar + Theme.S(8), plate.Y, textWide + Theme.S(4), high), Theme.Text);
        }

        // The makers' credit, bottom right: their terms ask for it on the map.
        private void DrawCredit(Graphics g)
        {
            string text = layer.Credit;
            Size size = Theme.Measure(text, Theme.Small);
            int pad = Theme.S(6);
            int wide = Math.Min(Width - Theme.S(20), size.Width + pad * 2);
            creditBox = new Rectangle(Width - wide, Height - size.Height - Theme.S(6), wide, size.Height + Theme.S(6));
            Theme.Fill(g, Color.FromArgb(215, Theme.Surface), creditBox);
            Theme.Draw(g, text, Theme.Small, new Rectangle(creditBox.X + pad, creditBox.Y, creditBox.Width - pad * 2, creditBox.Height), Theme.TextSoft);
        }

        // The plate top left that names the station heard last: a red dot,
        // "Last heard", its callsign, what it sent, when; and when it, or the
        // station its packet was for, is not on the map, that. Returns where a
        // note below it can start.
        private int DrawLatest(Graphics g)
        {
            latestBox = Rectangle.Empty;
            int top = Theme.S(10);
            if (latest == null)
            {
                return top;
            }
            string lead = "Last heard";
            string rest = "  " + latestWhat + "  " + latestWhen.ToString("T", CultureInfo.CurrentCulture);
            if (FindMark(latest) == null)
            {
                rest += Hidden.Contains(latest) ? "  (hidden by the filters)" : "  (sent no position)";
            }
            else if (latestTo != null && FindMark(latestTo) == null && !latestTo.StartsWith("BLN", StringComparison.OrdinalIgnoreCase))
            {
                rest += "  (" + latestTo + " is not on the map)";
            }
            int pad = Theme.S(10), dot = Theme.S(10), gap = Theme.S(8);
            int leadWide = Theme.Measure(lead, Theme.Small).Width;
            int callWide = Theme.Measure(latest, Theme.SmallBold).Width;
            int restWide = Theme.Measure(rest, Theme.Small).Width;
            int high = Theme.Small.Height + Theme.S(12);
            int wide = Math.Min(Width - Theme.S(20), pad + dot + gap + leadWide + gap + callWide + restWide + pad);
            if (wide <= pad * 2)
            {
                return top;
            }
            latestBox = new Rectangle(Theme.S(10), top, wide, high);
            Theme.Smooth(g);
            Theme.FillRound(g, Color.FromArgb(240, Theme.Surface), latestBox, Theme.Corner);
            Theme.StrokeRound(g, Theme.LineStrong, latestBox, Theme.Corner, Theme.EdgeWidth);
            float dotY = latestBox.Y + (high - dot) / 2f;
            using (var fill = new SolidBrush(Theme.Red))
            {
                g.FillEllipse(fill, latestBox.X + pad, dotY, dot, dot);
            }
            int x = latestBox.X + pad + dot + gap, right = latestBox.Right - pad;
            Theme.Draw(g, lead, Theme.Small, new Rectangle(x, latestBox.Y, Math.Max(0, right - x), high), Theme.TextSoft);
            x += leadWide + gap;
            Theme.Draw(g, latest, Theme.SmallBold, new Rectangle(x, latestBox.Y, Math.Max(0, right - x), high), Theme.RedInk);
            x += callWide;
            Theme.Draw(g, rest, Theme.Small, new Rectangle(x, latestBox.Y, Math.Max(0, right - x), high), Theme.Text);
            return latestBox.Bottom + Theme.S(8);
        }

        // A sentence on an amber plate, top left, from top down.
        private void DrawNote(Graphics g, string text, int top)
        {
            int pad = Theme.S(10);
            int wide = Math.Min(Width - Theme.S(20), Theme.Measure(text, Theme.Small).Width + pad * 2);
            var plate = new Rectangle(Theme.S(10), top, wide, Theme.Small.Height + Theme.S(12));
            Theme.Smooth(g);
            Theme.FillRound(g, Theme.AmberSoft, plate, Theme.Corner);
            Theme.StrokeRound(g, Theme.Amber, plate, Theme.Corner, Theme.EdgeWidth);
            Theme.Draw(g, text, Theme.Small, new Rectangle(plate.X + pad, plate.Y, plate.Width - pad * 2, plate.Height), Theme.AmberInk);
        }

        // ------------------------------------------------------------------
        // The mouse and the keys

        private Placed MarkAt(Point p)
        {
            for (int i = placed.Count - 1; i >= 0; i--)
            {
                Placed m = placed[i];
                if (RectangleF.Inflate(m.Chip, Theme.S(3), Theme.S(3)).Contains(p) || m.Label.Contains(p))
                {
                    return m;
                }
            }
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Focused)
            {
                Focus();
            }
            gliding = false;
            if (e.Button == MouseButtons.Left && e.Clicks == 1)
            {
                down = true;
                dragging = false;
                downAt = e.Location;
                downCx = cx;
                downCy = cy;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (down)
            {
                if (!dragging && (Math.Abs(e.X - downAt.X) > Theme.S(3) || Math.Abs(e.Y - downAt.Y) > Theme.S(3)))
                {
                    dragging = true;
                    Cursor = Cursors.SizeAll;
                }
                if (dragging)
                {
                    cx = downCx - (e.X - downAt.X);
                    cy = downCy - (e.Y - downAt.Y);
                    Settle();
                    Invalidate();
                    Moved();
                }
                return;
            }
            Placed over = latestBox.Contains(e.Location) ? null : MarkAt(e.Location);
            string call = (over != null && !over.Mark.Me) ? over.Mark.Call : null;
            if (call != pointed)
            {
                pointed = call;
                Invalidate();
            }
            Cursor = (over != null || creditBox.Contains(e.Location) || latestBox.Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (swallowUp)
            {
                // The second half of a double-click, done already.
                swallowUp = false;
                return;
            }
            if (!down)
            {
                return;
            }
            down = false;
            if (dragging)
            {
                dragging = false;
                Cursor = Cursors.Default;
                return;
            }
            if (creditBox.Contains(e.Location))
            {
                OpenCredit();
                return;
            }
            if (latestBox.Contains(e.Location))
            {
                LatestClicked?.Invoke(latest);
                return;
            }
            Placed p = MarkAt(e.Location);
            MarkClicked?.Invoke((p != null && !p.Mark.Me) ? p.Mark.Call : null);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || creditBox.Contains(e.Location) || latestBox.Contains(e.Location))
            {
                return;
            }
            swallowUp = true;
            Placed p = MarkAt(e.Location);
            if (p == null)
            {
                ZoomAt(1, e.Location);
            }
            else if (!p.Mark.Me)
            {
                MarkOpened?.Invoke(p.Mark.Call);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && down)
            {
                down = dragging = false;
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (pointed != null)
            {
                pointed = null;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var handled = e as HandledMouseEventArgs;
            if (handled != null)
            {
                handled.Handled = true;
            }
            // A touchpad sends the wheel in small pieces: a step for each whole notch.
            wheel += e.Delta;
            int steps = wheel / 120;
            if (steps != 0)
            {
                wheel -= steps * 120;
                ZoomAt(steps, e.Location);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control || e.Alt)
            {
                return;
            }
            switch (e.KeyCode)
            {
                case Keys.Left:
                    Pan(-Width / 4, 0);
                    break;
                case Keys.Right:
                    Pan(Width / 4, 0);
                    break;
                case Keys.Up:
                    Pan(0, -Height / 4);
                    break;
                case Keys.Down:
                    Pan(0, Height / 4);
                    break;
                case Keys.Add:
                case Keys.Oemplus:
                    ZoomBy(1);
                    break;
                case Keys.Subtract:
                case Keys.OemMinus:
                    ZoomBy(-1);
                    break;
                case Keys.Escape:
                    MarkClicked?.Invoke(null);
                    break;
                case Keys.Enter:
                    if (selected != null)
                    {
                        MarkOpened?.Invoke(selected);
                    }
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        private void Pan(int dx, int dy)
        {
            gliding = false;
            cx += dx;
            cy += dy;
            Settle();
            Invalidate();
            Moved();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        private void OpenCredit()
        {
            try
            {
                Process.Start(new ProcessStartInfo(layer.CreditUrl) { UseShellExecute = true });
            }
            catch (Exception)
            {
                // No browser to open it in: the credit is on the map all the same.
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                moving.Dispose();
                tiles.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // A station's card on the map: what it is, when it was heard, how far and
    // which way, what it said, where the radio heard it; and the two things
    // to do from there.
    internal sealed class MapCard : Control
    {
        private const int CommentLines = 4;

        public readonly FlatButton MessageKey;
        public readonly FlatButton DetailsKey;
        public readonly FlatButton QrzKey;
        public readonly FlatButton TuneKey;
        public readonly FlatButton CloseKey;

        private string call = "";
        private Glyph picture = Glyph.Pin;
        private Tone tone = Tone.Blue;
        private string kind = "";
        private string ago = "";
        private string distance = "";
        private double bearing = double.NaN;
        private string comment = "";
        private string heardOn = "";
        private string voice = "";
        private bool qrzShown;
        private bool? direct;     // heard straight from it (true) or through a digipeater (false); null: not known
        private int? dbm;         // the strength to show: the strongest direct, else the digipeater's

        public MapCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Width = Theme.S(330);
            Height = Theme.S(200);
            int key = Theme.S(28);
            CloseKey = new FlatButton { Icon = Glyph.Close, Compact = true, Width = key, Height = key, AccessibleName = "Close the card" };
            MessageKey = new FlatButton { Text = "Message", Icon = Glyph.Chat, Kind = ButtonKind.Primary, Compact = true, Height = key };
            MessageKey.FitWidth();
            DetailsKey = new FlatButton { Text = "Details", Icon = Glyph.Stack, Compact = true, Height = key };
            DetailsKey.FitWidth();
            QrzKey = new FlatButton { Text = "QRZ", Compact = true, Height = key, AccessibleName = "Look up on qrz.com" };
            QrzKey.FitWidth();
            TuneKey = new FlatButton { Text = "Tune radio", Icon = Glyph.Radio, Compact = true, Height = key, Visible = false };
            TuneKey.FitWidth();
            Controls.Add(CloseKey);
            Controls.Add(MessageKey);
            Controls.Add(DetailsKey);
            Controls.Add(QrzKey);
            Controls.Add(TuneKey);
            MessageKey.TabIndex = 0;
            DetailsKey.TabIndex = 1;
            QrzKey.TabIndex = 2;
            TuneKey.TabIndex = 3;
            CloseKey.TabIndex = 4;
        }

        private int Pad { get { return Theme.S(10); } }
        private int HeadHigh { get { return Theme.S(40); } }

        // talkOn: the voice frequency it names, as VoiceChannel.Text says it;
        // "" for none, and then no Tune radio key. lookUp: a callsign qrz.com
        // can look up (not an object's name), for the QRZ key.
        // heardDirect: true when a packet came straight from it, false when all
        // came through a digipeater, null when not known; signal: the reading
        // to show at the right of the strip, null for none.
        public void Fill(string station, Glyph glyph, Tone glyphTone, string what, string heardAgo, string far, double way, string said, string where, string talkOn, bool lookUp,
                         bool? heardDirect = null, int? signal = null)
        {
            direct = heardDirect;
            dbm = signal;
            voice = talkOn ?? "";
            TuneKey.Visible = voice.Length > 0;
            QrzKey.Visible = lookUp;
            // Wide enough for the keys in one row (Tune radio makes four).
            int keys = MessageKey.Width + Theme.S(6) + DetailsKey.Width;
            if (lookUp)
            {
                keys += Theme.S(6) + QrzKey.Width;
            }
            if (voice.Length > 0)
            {
                keys += Theme.S(6) + TuneKey.Width;
            }
            Width = Math.Max(Theme.S(330), Pad * 2 + keys);
            qrzShown = lookUp;
            call = station ?? "";
            picture = glyph;
            tone = glyphTone;
            kind = what ?? "";
            ago = heardAgo ?? "";
            distance = far ?? "";
            bearing = way;
            comment = (said ?? "").Trim();
            heardOn = where ?? "";
            Height = Lay();
            Invalidate();
        }

        // The rows from the top; returns the height they need.
        private int Lay()
        {
            int y = HeadHigh + Theme.S(8);
            y += Theme.Small.Height + Theme.S(8);                 // the kind and when
            if (distance.Length > 0)
            {
                y += Theme.Body.Height + Theme.S(4);
            }
            if (comment.Length > 0)
            {
                y += CommentHigh() + Theme.S(4);
            }
            if (heardOn.Length > 0)
            {
                y += HeardOnHigh + Theme.S(4);
            }
            if (voice.Length > 0)
            {
                y += VoiceHigh + Theme.S(4);
            }
            y += Theme.S(6);
            int key = MessageKey.Height;
            MessageKey.Location = new Point(Pad, y);
            DetailsKey.Location = new Point(MessageKey.Right + Theme.S(6), y);
            QrzKey.Location = new Point(DetailsKey.Right + Theme.S(6), y);
            TuneKey.Location = new Point((qrzShown ? QrzKey.Right : DetailsKey.Right) + Theme.S(6), y);
            CloseKey.Location = new Point(Width - Theme.S(6) - CloseKey.Width, (HeadHigh - CloseKey.Height) / 2);
            return y + key + Pad;
        }

        // The plate saying what Tune radio sets: two lines when it needs them.
        private int VoiceHigh
        {
            get
            {
                int most = Theme.SmallBold.Height * 2;
                return Math.Min(most, Theme.MeasureWrapped("Talk on " + voice, Theme.SmallBold, Width - Pad * 2 - Theme.S(16))) + Theme.S(8);
            }
        }

        // Where it was heard, and through which digipeater: two lines when it needs them.
        private int HeardOnHigh
        {
            get { return Math.Min(Theme.Small.Height * 2, Theme.MeasureWrapped(heardOn, Theme.Small, Width - Pad * 2)) + Theme.S(2); }
        }

        private int CommentHigh()
        {
            int most = Theme.Body.Height * CommentLines;
            return Math.Min(most, Theme.MeasureWrapped(comment, Theme.Body, Width - Pad * 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            int edge = Theme.EdgeWidth;

            // The strip that names it: on the display's green when it was heard
            // straight from it. At its right, DIRECT or DIGI and the signal.
            bool lit = direct == true;
            Theme.Fill(g, lit ? Theme.Lit : Theme.Legend, new Rectangle(0, 0, Width, HeadHigh));
            Theme.Hairline(g, lit ? Theme.LitEdge : Theme.LineStrong, 0, HeadHigh - edge, Width);
            float chip = Theme.S(26);
            Icons.DrawChip(g, picture, tone, new RectangleF(Pad, (HeadHigh - chip) / 2f, chip, chip));
            int textX = Pad + (int)chip + Theme.S(8);
            int right = CloseKey.Left - Theme.S(8);
            if (direct.HasValue)
            {
                string reading = dbm.HasValue ? RadioMeter.SignalText(dbm.Value) : "";
                if (reading.Length > 0)
                {
                    int wide = Theme.Measure(reading, Theme.Small).Width;
                    Theme.Draw(g, reading, Theme.Small, new Rectangle(right - wide, 0, wide + Theme.S(2), HeadHigh), lit ? Theme.LitDark : Theme.TextSoft);
                    right -= wide + Theme.S(6);
                }
                string word = lit ? "Direct" : "Digi";
                int tagWide = Theme.TagWidth(word);
                var tagAt = new Rectangle(right - tagWide, 0, tagWide, HeadHigh);
                if (lit)
                {
                    Theme.Tag(g, word, tagAt, Tone.Lit);
                }
                else
                {
                    Theme.Tag(g, word, tagAt, Tone.Grey);
                }
                right -= tagWide + Theme.S(8);
            }
            Theme.Draw(g, call, Theme.BodyBold, new Rectangle(textX, 0, Math.Max(0, right - textX), HeadHigh), lit ? Theme.LitDark : Theme.Text);

            int y = HeadHigh + Theme.S(8);
            int lineHigh = Theme.Small.Height + Theme.S(4);
            int x = Pad;
            if (kind.Length > 0)
            {
                x += Theme.Tag(g, kind, new Rectangle(x, y, Width - Pad * 2, lineHigh), StationLook.KindTone(kind)) + Theme.S(8);
            }
            Theme.Draw(g, ago, Theme.Small, new Rectangle(x, y, Width - Pad - x, lineHigh), Theme.TextSoft);
            y += Theme.Small.Height + Theme.S(8);

            if (distance.Length > 0)
            {
                int high = Theme.Body.Height;
                int arrow = Theme.S(16);
                Icons.DrawBearing(g, bearing, new RectangleF(Pad, y + (high - arrow) / 2f, arrow, arrow), Theme.TextSoft);
                Theme.Draw(g, distance, Theme.Body, new Rectangle(Pad + arrow + Theme.S(6), y, Width - Pad * 2 - arrow, high), Theme.Text);
                y += high + Theme.S(4);
            }
            if (comment.Length > 0)
            {
                int high = CommentHigh();
                Theme.Draw(g, comment, Theme.Body, new Rectangle(Pad, y, Width - Pad * 2, high), Theme.Text,
                           TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                y += high + Theme.S(4);
            }
            if (heardOn.Length > 0)
            {
                int high = HeardOnHigh;
                Theme.Draw(g, heardOn, Theme.Small, new Rectangle(Pad, y, Width - Pad * 2, high), Theme.TextSoft,
                           TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                y += high + Theme.S(4);
            }
            if (voice.Length > 0)
            {
                // What Tune radio sets, on the display's green.
                var plate = new Rectangle(Pad, y, Width - Pad * 2, VoiceHigh);
                Theme.FillRound(g, Theme.Lit, plate, Theme.Corner);
                Theme.StrokeRound(g, Theme.LitEdge, plate, Theme.Corner, Theme.EdgeWidth);
                Theme.Draw(g, "Talk on " + voice, Theme.SmallBold, Rectangle.Inflate(plate, -Theme.S(8), -Theme.S(4)), Theme.LitDark,
                           TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
            }

            using (var pen = new Pen(Theme.LineStrong, edge))
            {
                g.DrawRectangle(pen, edge / 2f, edge / 2f, Width - edge, Height - edge);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                CloseKey.PerformClick();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
