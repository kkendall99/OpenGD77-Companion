// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Maps page's map: the tiles (TileStore.cs), the stations on them as the
// pictures the Heard list gives them with their callsigns beside, this
// station in the display's light, a scale and the map makers' credit. Drag
// to move it, the wheel or + and - to zoom at the pointer, a double-click to
// zoom in there (with Center on selected, about that station, which stays in
// the middle). A click on a station says which (MarkClicked); the page
// opens its panel (MapPanel.cs), over the right of the map: CoverRight says
// how wide, so that the credit moves left of it and a station is centred
// in what is left.
//
// The station heard last is drawn in red, the colour of transmitting: rings
// spread from it for a few seconds as its packet comes in, and it stays red
// until the next one. When its packet was for another station (a message, an
// ack) that one is edged in red, with a red arrow to it. A plate top left
// names the last one heard; a click on it goes to the station.
//
// A station that names a voice frequency in its packets (VoiceChannel) has
// it beside its callsign, on the radio display's green, and a green corner on
// its picture: its panel can tune the radio there.
//
// Back in time (History): the page shows one station at an earlier place and
// its track, the line through every place it has been with a dot at each (a
// click on a dot steps there, TrackClicked); a plate top left, the map
// showing through it, lists the place shown (when, which of how many, how
// long there, heading, speed) in place of the last one heard; nothing is
// drawn in red.
//
// Propagation (RangeKm): a ring round the picked station, that far from it
// on the ground, lightly filled, under the track and the stations. It goes
// with the station back in time and while playing.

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
        public double Heading = double.NaN;   // moving: the way it is going (Travel.HeadingNow); NaN when not
    }

    internal sealed class MapView : Control
    {
        private readonly TileStore tiles;
        private readonly int side;               // a tile's pixels, at the screen's text size
        private MapLayer layer = MapLayers.Street;
        private int opacity = 100;          // percent; the rest is washed toward the ground colour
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
        private int coverRight;   // the width at the right under the station panel

        // The station heard last, who its packet was for, and the plate that names them.
        private const int RippleMs = 4000;   // how long the rings spread from a station just heard
        private const int RingEvery = 500, RingLife = 1500;
        private const int GlideMs = 600;
        private string latest, latestTo, latestWhat;
        private DateTime latestWhen;
        private long latestAt = Clock.LongAgo;
        private Rectangle latestBox;

        // Back in time: the plate's words (null: now), the track, its dots as drawn.
        private List<KeyValuePair<string, string>> history;
        private List<PointF> track;
        private double rangeKm = double.NaN;
        private readonly List<KeyValuePair<int, PointF>> trackDots = new List<KeyValuePair<int, PointF>>();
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

        // Back in time: a click on a dot of the track (its place in Track);
        // Escape (otherwise MarkClicked(null)).
        public event Action<int> TrackClicked;
        public event Action EscapePressed;

        // A click on a station: its callsign; on the map, or on this station: null.
        public event Action<string> MarkClicked;

        // A double-click on a station, or Enter with one picked.
        public event Action<string> MarkOpened;

        // Moved or zoomed.
        public event Action ViewChanged;

        // The station kept in the middle (Center on selected), or null: a
        // zoom keeps it where it is and then brings it back to the middle,
        // so the zoom does not lose it until its next packet.
        public Func<string> Held;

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

        // How strongly the map's picture shows, 10 to 100 percent: below 100 the
        // picture is washed toward its own ground colour, so that the stations
        // stand out on a busy map.
        public int Opacity
        {
            get { return opacity; }
            set
            {
                value = Math.Max(0, Math.Min(100, value));
                if (opacity != value)
                {
                    opacity = value;
                    Invalidate();
                }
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

        // Back in time: what the plate top left lists, each a name and what
        // it is ("Heading", "NE 42°"); null: now.
        public List<KeyValuePair<string, string>> History
        {
            get { return history; }
            set
            {
                if (history != null || value != null)
                {
                    history = value;
                    Invalidate();
                }
            }
        }

        // How far the picked station is reckoned to reach (Propagation), km: a
        // ring that far round it. NaN for none.
        public double RangeKm
        {
            get { return rangeKm; }
            set
            {
                if (!rangeKm.Equals(value))
                {
                    rangeKm = value;
                    Invalidate();
                }
            }
        }

        // The places of the station shown back in time, oldest first, as
        // latitude (Y) and longitude (X); null for none.
        public List<PointF> Track
        {
            get { return track; }
            set
            {
                track = value;
                Invalidate();
            }
        }

        // The station brought into the part of the map the panel leaves: the
        // map glides to it when it is off the map, or just out from under the panel.
        public void ShowMark(string call)
        {
            Rectangle area;
            if (!AreaOf(call, out area) || area.Left < 0 || area.Top < 0 || area.Bottom > Height || area.Left > Width - coverRight)
            {
                Bring(call);
                return;
            }
            KeepClear(call);
        }

        // The width at the right the station panel covers: the credit moves
        // left of it, and Bring centres a station in the rest of the map.
        public int CoverRight
        {
            get { return coverRight; }
            set
            {
                if (value != coverRight)
                {
                    coverRight = Math.Max(0, value);
                    Invalidate();
                }
            }
        }

        // When the station is under the panel at the right, the map glides
        // just far enough to bring it out beside the panel.
        public void KeepClear(string call)
        {
            Rectangle area;
            if (down || coverRight <= 0 || !AreaOf(call, out area))
            {
                return;
            }
            int margin = Theme.S(16);
            int over = area.Right - (Width - coverRight - margin);
            int shift = Math.Min(over, area.Left - margin);   // not off the left edge either
            if (shift > 0)
            {
                GlideTo((gliding ? glideToX : cx) + shift, gliding ? glideToY : cy);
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

        // The station heard last, or null.
        public string Latest
        {
            get { return latest; }
        }

        // The map glides to the station heard last, and halfway to the one its
        // packet was for when both fit at this zoom, in the part of the map the
        // station panel leaves. False when the station has not said where it is.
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
                if (Math.Abs(dx) < Width - coverRight - margin * 2 && Math.Abs(y2 - y) < Height - margin * 2)
                {
                    x += dx / 2;
                    y = (y + y2) / 2;
                }
            }
            GlideTo(x + coverRight / 2.0, y);
            return true;
        }

        // The map glides to the station named, at this zoom. Its mark, or null
        // when it is not on the map.
        public MapMark Bring(string call)
        {
            MapMark mark = FindMark(call);
            if (mark == null)
            {
                return null;
            }
            if (!down)
            {
                double x, y;
                MapMath.ToWorld(mark.Latitude, mark.Longitude, World, out x, out y);
                GlideTo(x + coverRight / 2.0, y);   // not out of the hand of someone dragging it
            }
            return mark;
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
            string held = (Held != null) ? Held() : null;
            MapMark kept = down ? null : FindMark(held);
            if (kept != null)
            {
                PointF p = ScreenOf(kept.Latitude, kept.Longitude);
                at = new Point((int)Math.Round(p.X), (int)Math.Round(p.Y));
            }
            // The place under the pointer (or the station kept) stays under it.
            double offX = at.X - Width / 2.0, offY = at.Y - Height / 2.0;
            double f = Math.Pow(2, z - zoom);
            double px = (cx + offX) * f, py = (cy + offY) * f;
            zoom = z;
            cx = px - offX;
            cy = py - offY;
            Settle();
            Invalidate();
            Moved();
            if (kept != null)
            {
                Bring(kept.Call);   // back to the middle, when it was off it
            }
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
            if (opacity < 100)
            {
                using (var wash = new SolidBrush(Color.FromArgb((100 - opacity) * 255 / 100, GroundOf(layer))))
                {
                    g.FillRectangle(wash, 0, 0, w, h);
                }
            }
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
                // Past the arrow of a station moving to the right.
                float gap = (!double.IsNaN(m.Heading) && Math.Sin(m.Heading * Math.PI / 180) > 0.3) ? Theme.S(13) : Theme.S(3);
                var label = new Rectangle((int)(p.Chip.Right + gap), (int)(p.At.Y - labelHigh / 2f), LabelWidth(p.Mark), labelHigh);
                if (!taken.Exists(t => t.IntersectsWith(label)))
                {
                    p.Label = label;
                    taken.Add(label);
                }
            }
            DrawRange(g);
            if (history != null)
            {
                DrawTrack(g);
            }
            else
            {
                DrawLink(g, chip);
                DrawPath(g, chip);
            }
            foreach (Placed p in placed)
            {
                DrawMark(g, p);
            }
            if (history == null)
            {
                DrawRings(g, chip);
            }
        }

        // Propagation: the ring round the picked station, RangeKm from it every
        // way on the ground (so not quite a circle on a map this far north or
        // south), lightly filled, under everything else on the map. Drawn when
        // the station itself is off the map too.
        private void DrawRange(Graphics g)
        {
            MapMark m = (!double.IsNaN(rangeKm) && rangeKm > 0) ? FindMark(selected) : null;
            if (m == null)
            {
                return;
            }
            PointF middle = ScreenOf(m.Latitude, m.Longitude);
            double turn = rangeKm / 6371.0088;   // the range as an angle at the earth's middle
            double lat0 = m.Latitude * Math.PI / 180;
            float radius = Math.Abs(ScreenOf(Math.Min(85, m.Latitude + turn * 180 / Math.PI), m.Longitude).Y - middle.Y);
            if (radius < Theme.S(16f) || radius > 1e6f || Math.Abs(middle.X) > 1e6f || Math.Abs(middle.Y) > 1e6f)
            {
                return;   // under the station's picture, or the map is in too close to draw it
            }
            int count = Math.Max(72, Math.Min(720, (int)(radius / 4)));
            var points = new PointF[count];
            for (int i = 0; i < count; i++)
            {
                // The place that far from the station, setting off this way.
                double way = i * 2 * Math.PI / count;
                double lat = Math.Asin(Math.Sin(lat0) * Math.Cos(turn) + Math.Cos(lat0) * Math.Sin(turn) * Math.Cos(way));
                double east = Math.Atan2(Math.Sin(way) * Math.Sin(turn) * Math.Cos(lat0), Math.Cos(turn) - Math.Sin(lat0) * Math.Sin(lat));
                // Across the screen from the station, not through ScreenOf: that
                // would bring a point past the date line round to the other side.
                float y = ScreenOf(Math.Max(-85, Math.Min(85, lat * 180 / Math.PI)), m.Longitude).Y;
                points[i] = new PointF(middle.X + (float)(east / (2 * Math.PI) * World), y);
            }
            Theme.Smooth(g);
            using (var fill = new SolidBrush(Color.FromArgb(26, Theme.Blue)))
            using (var casing = new Pen(Color.FromArgb(190, Color.White), Theme.S(4.5f)) { LineJoin = LineJoin.Round })
            using (var pen = new Pen(Color.FromArgb(230, Theme.BlueInk), Theme.S(2f)) { LineJoin = LineJoin.Round, DashStyle = DashStyle.Dash })
            {
                g.FillPolygon(fill, points);
                g.DrawPolygon(casing, points);
                g.DrawPolygon(pen, points);
            }
        }

        // Back in time: the line through the station's places, oldest to
        // newest, with a dot at each; a dot within a few pixels of the one
        // before is left out.
        private void DrawTrack(Graphics g)
        {
            trackDots.Clear();
            if (track == null || track.Count < 2)
            {
                return;
            }
            var points = new List<PointF>(track.Count);
            foreach (PointF t in track)
            {
                points.Add(ScreenOf(t.Y, t.X));
            }
            Theme.Smooth(g);
            using (var casing = new Pen(Color.FromArgb(190, Color.White), Theme.S(5f)) { LineJoin = LineJoin.Round })
            using (var pen = new Pen(Theme.BlueInk, Theme.S(2f)) { LineJoin = LineJoin.Round })
            {
                for (int i = 1; i < points.Count; i++)
                {
                    PointF a = points[i - 1], b = points[i];
                    if (Math.Abs(a.X) > 1e6f || Math.Abs(a.Y) > 1e6f || Math.Abs(b.X) > 1e6f || Math.Abs(b.Y) > 1e6f)
                    {
                        continue;
                    }
                    g.DrawLine(casing, a, b);
                }
                for (int i = 1; i < points.Count; i++)
                {
                    PointF a = points[i - 1], b = points[i];
                    if (Math.Abs(a.X) > 1e6f || Math.Abs(a.Y) > 1e6f || Math.Abs(b.X) > 1e6f || Math.Abs(b.Y) > 1e6f)
                    {
                        continue;
                    }
                    g.DrawLine(pen, a, b);
                }
            }
            float r = Theme.S(4f), apart = Theme.S(7f);
            PointF lastDot = new PointF(float.NaN, float.NaN);
            using (var fill = new SolidBrush(Theme.Surface))
            using (var rim = new Pen(Theme.BlueInk, Theme.S(2f)))
            {
                for (int i = points.Count - 1; i >= 0; i--)   // the newest first: it keeps its dot
                {
                    PointF p = points[i];
                    if (p.X < -r || p.Y < -r || p.X > Width + r || p.Y > Height + r)
                    {
                        continue;
                    }
                    if (!float.IsNaN(lastDot.X) && Math.Abs(p.X - lastDot.X) < apart && Math.Abs(p.Y - lastDot.Y) < apart)
                    {
                        continue;
                    }
                    lastDot = p;
                    trackDots.Add(new KeyValuePair<int, PointF>(i, p));
                    g.FillEllipse(fill, p.X - r, p.Y - r, r * 2, r * 2);
                    g.DrawEllipse(rim, p.X - r, p.Y - r, r * 2, r * 2);
                }
            }
        }

        // The track's dot under the pointer: its place in Track; -1 for none.
        private int TrackDotAt(Point p)
        {
            if (history == null)
            {
                return -1;
            }
            float reach = Theme.S(7f);
            foreach (KeyValuePair<int, PointF> d in trackDots)
            {
                if (Math.Abs(d.Value.X - p.X) <= reach && Math.Abs(d.Value.Y - p.Y) <= reach)
                {
                    return d.Key;
                }
            }
            return -1;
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

        // The way the open panel's station reached this one, when it came through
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
            if (history == null && Same(p.Mark.Call, latestTo))
            {
                r += 1L << 21;
            }
            if (history == null && Same(p.Mark.Call, latest))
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

        // A moving station: a pointer on the edge of its picture, the way it is
        // going (0 up, north; 90 right, east), with a light edge for any map.
        private static void DrawHeading(Graphics g, RectangleF chip, double headingDeg, Color ink)
        {
            double rad = headingDeg * Math.PI / 180;
            float sx = (float)Math.Sin(rad), sy = (float)-Math.Cos(rad);
            float half = chip.Width / 2f;
            // From the middle to the square's edge that way, a little in at the rounded corners.
            float edge = half / Math.Max(Math.Abs(sx), Math.Abs(sy)) * 0.94f;
            float cx = chip.X + half, cy = chip.Y + half;
            float baseR = edge - Theme.S(1f), tipR = edge + Theme.S(11f), wide = Theme.S(7f);
            var points = new[]
            {
                new PointF(cx + sx * tipR, cy + sy * tipR),
                new PointF(cx + sx * baseR - sy * wide, cy + sy * baseR + sx * wide),
                new PointF(cx + sx * baseR + sy * wide, cy + sy * baseR - sx * wide),
            };
            using (var brush = new SolidBrush(ink))
            using (var pen = new Pen(Color.FromArgb(220, Color.White), Theme.S(1.5f)) { LineJoin = LineJoin.Round })
            {
                g.DrawPolygon(pen, points);
                g.FillPolygon(brush, points);
            }
        }

        private void DrawMark(Graphics g, Placed p)
        {
            MapMark m = p.Mark;
            bool picked = m.Call == selected;
            bool last = history == null && Same(m.Call, latest);
            bool forIt = history == null && Same(m.Call, latestTo);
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
                    // A ring round the one whose panel is open (blue), or the one heard last (red).
                    Theme.FillRound(g, picked ? Theme.BlueInk : Theme.Red, ring, Theme.Corner + Theme.S(2));
                }
                Icons.DrawChip(g, m.Picture, m.Old ? Tone.Grey : m.Tone, p.Chip);
                if (!double.IsNaN(m.Heading))
                {
                    DrawHeading(g, p.Chip, m.Heading, Theme.InkOf(m.Old ? Tone.Grey : m.Tone));
                }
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
        // the rest in `off`. Also the station panel's.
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
            int wide = Math.Min(Math.Max(Theme.S(60), Width - coverRight - Theme.S(20)), size.Width + pad * 2);
            creditBox = new Rectangle(Width - coverRight - wide, Height - size.Height - Theme.S(6), wide, size.Height + Theme.S(6));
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
            if (history != null)
            {
                return DrawHistory(g, top);
            }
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
            int wide = Math.Min(Math.Max(Theme.S(60), Width - coverRight - Theme.S(20)), pad + dot + gap + leadWide + gap + callWide + restWide + pad);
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

        // The face of a plate laid on the map: the panel's own, the map
        // showing through it.
        private static readonly Color PlateFace = Color.FromArgb(215, Theme.Surface);

        // Back in time: the plate top left, in place of the last one heard:
        // "Selected Station:" over the place shown, one line each, white on
        // black with the map showing through, the names as legends down the
        // left and what they are in a column beside them, a faint rule under
        // every line. Nothing happens on a click.
        private static readonly Color PastFace = Color.FromArgb(178, 0, 0, 0);
        private static readonly Color PastEdge = Color.FromArgb(56, 255, 255, 255);
        private static readonly Color PastRule = Color.FromArgb(44, 255, 255, 255);

        private int DrawHistory(Graphics g, int top)
        {
            const string title = "Selected Station:";
            int padX = Theme.S(12), padTop = Theme.S(4), padBottom = Theme.S(8), gap = Theme.S(14);
            int rowHigh = Theme.Small.Height + Theme.S(9);
            int nameWide = 0, valueWide = 0;
            foreach (KeyValuePair<string, string> line in history)
            {
                nameWide = Math.Max(nameWide, Theme.LegendWidth(line.Key));
                valueWide = Math.Max(valueWide, Theme.Measure(line.Value, Theme.SmallBold).Width);
            }
            nameWide += Theme.S(4);   // Windows measures a legend a little short
            int inside = Math.Max(nameWide + gap + valueWide, Theme.Measure(title, Theme.SmallBold).Width) + Theme.S(10);
            int wide = Math.Min(Math.Max(Theme.S(60), Width - coverRight - Theme.S(20)), padX + inside + padX);
            if (history.Count == 0 || wide <= padX * 2 + nameWide + gap)
            {
                return top;
            }
            var plate = new Rectangle(Theme.S(10), top, wide, padTop + rowHigh * (history.Count + 1) + padBottom);
            Theme.Smooth(g);
            Theme.FillRound(g, PastFace, plate, Theme.PanelCorner);
            Theme.StrokeRound(g, PastEdge, plate, Theme.PanelCorner, Theme.EdgeWidth);
            int y = plate.Y + padTop;
            int valueX = plate.X + padX + nameWide + gap;
            var head = new Rectangle(plate.X + padX, y, plate.Width - padX * 2, rowHigh - Theme.EdgeWidth);
            Theme.Draw(g, title, Theme.SmallBold, head, Theme.OnInk, Theme.OneLine | TextFormatFlags.EndEllipsis);
            Theme.Hairline(g, PastRule, head.X, head.Bottom, head.Right);
            y += rowHigh;
            foreach (KeyValuePair<string, string> line in history)
            {
                var row = new Rectangle(plate.X + padX, y, plate.Width - padX * 2, rowHigh - Theme.EdgeWidth);
                Theme.DrawLegend(g, line.Key, new Rectangle(row.X, row.Y, nameWide, row.Height), Theme.OnInkMuted);
                Theme.Draw(g, line.Value, Theme.SmallBold, new Rectangle(valueX, row.Y, Math.Max(0, row.Right - valueX), row.Height), Theme.OnInk,
                           Theme.OneLine | TextFormatFlags.EndEllipsis);
                Theme.Hairline(g, PastRule, row.X, row.Bottom, row.Right);
                y += rowHigh;
            }
            return plate.Bottom + Theme.S(8);
        }

        // A sentence on a plate, top left, from top down: an amber dot before
        // it, as the plate of the last one heard has a red one.
        private void DrawNote(Graphics g, string text, int top)
        {
            int pad = Theme.S(10), dot = Theme.S(10), gap = Theme.S(8);
            int wide = Math.Min(Width - Theme.S(20), pad + dot + gap + Theme.Measure(text, Theme.Small).Width + pad);
            var plate = new Rectangle(Theme.S(10), top, wide, Theme.Small.Height + Theme.S(12));
            Theme.Smooth(g);
            Theme.FillRound(g, PlateFace, plate, Theme.Corner);
            Theme.StrokeRound(g, Theme.LineStrong, plate, Theme.Corner, Theme.EdgeWidth);
            using (var fill = new SolidBrush(Theme.Amber))
            {
                g.FillEllipse(fill, plate.X + pad, plate.Y + (plate.Height - dot) / 2f, dot, dot);
            }
            int x = plate.X + pad + dot + gap;
            Theme.Draw(g, text, Theme.Small, new Rectangle(x, plate.Y, Math.Max(0, plate.Right - pad - x), plate.Height), Theme.Text,
                       Theme.OneLine | TextFormatFlags.EndEllipsis);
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
            Cursor = (over != null || creditBox.Contains(e.Location) || latestBox.Contains(e.Location) || TrackDotAt(e.Location) >= 0) ? Cursors.Hand : Cursors.Default;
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
            if (p == null)
            {
                int dot = TrackDotAt(e.Location);
                if (dot >= 0)
                {
                    TrackClicked?.Invoke(dot);
                    return;
                }
            }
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
                    if (EscapePressed != null)
                    {
                        EscapePressed();
                    }
                    else
                    {
                        MarkClicked?.Invoke(null);
                    }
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
}
