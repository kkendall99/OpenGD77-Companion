// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Maps page's arithmetic and where its pictures come from, with no
// Windows types (MapView.cs draws, MapTiles.cs in app fetches). A map on the
// web is made of square pictures, "tiles", 256 pixels a side: at zoom 0 one
// tile is the whole world, and each zoom step doubles the world's width, so
// zoom z is 2^z tiles across. A latitude and longitude fall on that world by
// the "Web Mercator" projection every web map uses (OpenStreetMap, Google,
// Leaflet), so the tiles of any of them line up with the same arithmetic.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace OpenGD77Companion.Core
{
    // One kind of map: its name on the page, where its tiles are fetched from
    // and kept, how far in it goes, and the credit its makers ask for.
    public sealed class MapLayer
    {
        public MapLayer(int index, string name, string folder, string urlPattern, string subdomains, int maxZoom, string credit, string creditUrl, bool night = false)
        {
            Index = index;
            Night = night;
            Name = name;
            Folder = folder;
            UrlPattern = urlPattern;
            Subdomains = subdomains ?? "";
            MaxZoom = maxZoom;
            Credit = credit;
            CreditUrl = creditUrl;
        }

        public int Index { get; }
        public string Name { get; }         // Street, Topo, Dark
        public string Folder { get; }       // its folder under map\ in the program's folder
        public string UrlPattern { get; }   // {s} a server's letter, {z} {x} {y} the tile
        public string Subdomains { get; }   // the letters {s} can be, "" when there is one server
        public int MaxZoom { get; }
        public string Credit { get; }       // shown on the map, as the makers' terms require
        public string CreditUrl { get; }    // where a click on the credit goes
        public bool Night { get; }          // another map's tiles, its colours turned to a dark map's

        // A tile's address. The same tile always from the same server, so
        // that the server's own cache serves it.
        public string Url(int z, int x, int y)
        {
            string s = (Subdomains.Length > 0) ? Subdomains[(x + y) % Subdomains.Length].ToString() : "";
            return UrlPattern.Replace("{s}", s)
                             .Replace("{z}", z.ToString(CultureInfo.InvariantCulture))
                             .Replace("{x}", x.ToString(CultureInfo.InvariantCulture))
                             .Replace("{y}", y.ToString(CultureInfo.InvariantCulture));
        }
    }

    public static class MapLayers
    {
        // OpenStreetMap's own map. Its terms: credit shown, a program that
        // names itself, tiles kept and not fetched again for days, no more
        // than two fetches at once, no fetching ahead of what is looked at.
        public static readonly MapLayer Street = new MapLayer(0, "Street", "street",
            "https://tile.openstreetmap.org/{z}/{x}/{y}.png", "", 19,
            "© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright");

        // The same data drawn with contour lines and hill shading.
        public static readonly MapLayer Topo = new MapLayer(1, "Topo", "topo",
            "https://{s}.tile.opentopomap.org/{z}/{x}/{y}.png", "abc", 17,
            "© OpenStreetMap contributors, SRTM. Style © OpenTopoMap (CC-BY-SA)", "https://opentopomap.org/about");

        // OpenStreetMap's own tiles again, the same files on disk, with their
        // colours turned round on this PC: light land dark, dark words light,
        // and the hues put back (water stays blue). CARTO's dark map was the
        // first choice; it answers a program without an account's key with a
        // picture that says so (the user's screen, 7 December 2026).
        public static readonly MapLayer Dark = new MapLayer(2, "Dark", "street",
            "https://tile.openstreetmap.org/{z}/{x}/{y}.png", "", 19,
            "© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright", night: true);

        public static readonly MapLayer[] All = { Street, Topo, Dark };

        public static MapLayer At(int index)
        {
            return (index >= 0 && index < All.Length) ? All[index] : Street;
        }
    }

    public static class MapMath
    {
        public const double MaxLatitude = 85.0511287798;   // where the square world ends, north and south
        public const int MinZoom = 2;                       // the whole world, about a thousand pixels across

        // The world's width (and height) in pixels at zoom, tiles of side pixels.
        public static double WorldSize(int zoom, int side)
        {
            return side * Math.Pow(2, zoom);
        }

        // Where lat, lon is in a world of world pixels: x from the date line
        // eastward, y from the top (85 N) down.
        public static void ToWorld(double lat, double lon, double world, out double x, out double y)
        {
            lat = Math.Max(-MaxLatitude, Math.Min(MaxLatitude, lat));
            double sin = Math.Sin(lat * Math.PI / 180.0);
            x = (lon + 180.0) / 360.0 * world;
            y = (0.5 - Math.Log((1 + sin) / (1 - sin)) / (4 * Math.PI)) * world;
        }

        public static void FromWorld(double x, double y, double world, out double lat, out double lon)
        {
            lon = x / world * 360.0 - 180.0;
            double n = Math.PI * (1 - 2 * y / world);
            lat = Math.Atan(Math.Sinh(n)) * 180.0 / Math.PI;
        }

        // How many metres one pixel covers at latitude lat.
        public static double MetresPerPixel(double lat, double world)
        {
            const double EarthCircumference = 40075016.686;
            return EarthCircumference * Math.Cos(lat * Math.PI / 180.0) / world;
        }

        // The largest 1, 2 or 5 times a power of ten that is not above most:
        // a length a scale bar can be labelled with.
        public static double RoundDown(double most)
        {
            if (!(most > 0))
            {
                return 0;
            }
            double ten = Math.Pow(10, Math.Floor(Math.Log10(most)));
            foreach (double step in new[] { 5.0, 2.0, 1.0 })
            {
                if (step * ten <= most * (1 + 1e-9))
                {
                    return step * ten;
                }
            }
            return ten;
        }

        // The highest zoom (at most most) at which the box from south-west
        // to north-east fits in width by height pixels.
        public static int ZoomToFit(double south, double west, double north, double east, int width, int height, int side, int most)
        {
            for (int z = most; z > MinZoom; z--)
            {
                double world = WorldSize(z, side);
                double x1, y1, x2, y2;
                ToWorld(north, west, world, out x1, out y1);
                ToWorld(south, east, world, out x2, out y2);
                if (x2 - x1 <= width && y2 - y1 <= height)
                {
                    return z;
                }
            }
            return MinZoom;
        }

        // The tiles across at zoom, and x taken round the world into 0..n-1.
        public static int Wrap(int x, int zoom)
        {
            int n = 1 << zoom;
            return ((x % n) + n) % n;
        }
    }

    // The tiles kept on this PC: map\<layer>\<z>\<x>\<y>.png in the program's folder.
    public static class TileFiles
    {
        public const string FolderName = "map";

        public static string PathOf(string dataFolder, MapLayer layer, int z, int x, int y)
        {
            return Path.Combine(dataFolder, FolderName, layer.Folder, z.ToString(CultureInfo.InvariantCulture),
                                x.ToString(CultureInfo.InvariantCulture), y.ToString(CultureInfo.InvariantCulture) + ".png");
        }

        // When the tiles kept come to more than most bytes, the ones fetched
        // longest ago go until they are down to keep. Returns how many went.
        public static int Trim(string dataFolder, long most, long keep)
        {
            string root = Path.Combine(dataFolder, FolderName);
            if (!Directory.Exists(root))
            {
                return 0;
            }
            var files = new List<FileInfo>();
            long total = 0;
            foreach (string path in Directory.EnumerateFiles(root, "*.png", SearchOption.AllDirectories))
            {
                var f = new FileInfo(path);
                files.Add(f);
                total += f.Length;
            }
            if (total <= most)
            {
                return 0;
            }
            files.Sort((a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
            int gone = 0;
            foreach (FileInfo f in files)
            {
                if (total <= keep)
                {
                    break;
                }
                try
                {
                    long length = f.Length;
                    f.Delete();
                    total -= length;
                    gone++;
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
            return gone;
        }
    }
}
