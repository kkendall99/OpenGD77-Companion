// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Satellites tab's arithmetic (core/Orbit.cs, core/SatPasses.cs), checked
// three ways (docs/satellites.md 5.2):
//
//  1. SGP4 against the reference code's own published results: the near-Earth
//     cases of SGP4-VER.TLE and the places tcppver.out gives for them
//     ("Revisiting Spacetrack Report #3", Vallado and others, 2006).
//  2. Passes, azimuth, elevation and range rate against Skyfield 1.x
//     (Rhodes), worked out on 16 December 2026 for three satellites over
//     Phoenix with the elements CelesTrak published the day before.
//  3. Against the radio: the firmware's own satellite.c, built for this PC as
//     satcheck (make satcheck), asked for the same passes and frequencies.
//     It uses another method (PLAN-13, in single precision), so it is held to
//     what the handheld's screen shows, not to the metre.
//
// Then the list of satellites: the built-in table, its file, adding,
// changing, removing and putting back.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenGD77Companion.Core;

namespace OpenGD77Companion.Tests
{
    public static partial class Program
    {
        private sealed class Vector
        {
            public readonly string Line1, Line2;
            public readonly double[][] Rows;   // minutes, x, y, z (km), vx, vy, vz (km/s)

            public Vector(string line1, string line2, params double[][] rows)
            {
                Line1 = line1;
                Line2 = line2;
                Rows = rows;
            }
        }

        private sealed class RefPass
        {
            public readonly int Sat;
            public readonly DateTime Rise, Top, Set;
            public readonly double Max;

            public RefPass(int sat, string rise, string top, string set, double max)
            {
                Sat = sat;
                Rise = Utc(rise);
                Top = Utc(top);
                Set = Utc(set);
                Max = max;
            }
        }

        private sealed class RefPoint
        {
            public readonly DateTime At;
            public readonly double Azimuth, Elevation, Range, RangeRate;

            public RefPoint(string at, double azimuth, double elevation, double range, double rangeRate)
            {
                At = Utc(at);
                Azimuth = azimuth;
                Elevation = elevation;
                Range = range;
                RangeRate = rangeRate;
            }
        }

        private static DateTime Utc(string iso)
        {
            return DateTime.SpecifyKind(DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal), DateTimeKind.Utc);
        }

        private static readonly Vector[] Vallado =
        {
            new Vector("1 00005U 58002B   00179.78495062  .00000023  00000-0  28098-4 0  4753", "2 00005  34.2682 348.7242 1859667 331.7664  19.3264 10.82419157413667",
                new[] { 0.0, 7022.46529266, -1400.08296755, 0.03995155, 1.893841015, 6.405893759, 4.53480725 }, new[] { 2160.0, 190.19796988, 7746.96653614, 5110.00675412, -6.112325142, 1.527008184, -0.139152358 }, new[] { 4320.0, -9060.47373569, 4658.70952502, 813.68673153, -2.232832783, -4.11045349, -3.157345433 }),
            new Vector("1 06251U 62025E   06176.82412014  .00008885  00000-0  12808-3 0  3985", "2 06251  58.0579  54.0425 0030035 139.1568 221.1854 15.56387291  6774",
                new[] { 0.0, 3988.31022699, 5498.96657235, 0.90055879, -3.290032738, 2.35765282, 6.496623475 }, new[] { 1440.0, -2777.14682335, -5663.16031708, -2462.54889123, 4.915493146, 0.123328992, -5.896495091 }, new[] { 2880.0, 1159.27802897, 5056.60175495, 4353.49418579, -5.968060341, -2.314790406, 4.230722669 }),
            new Vector("1 22312U 93002D   06094.46235912  .99999999  81888-5  49949-3 0  3953", "2 22312  62.1486  77.4698 0308723 267.9229  88.7392 15.95744531 98783",
                new[] { 0.0, 1442.10132912, 6510.23625449, 8.83145885, -3.475714837, 0.997262768, 6.835860345 }, new[] { 254.2028672, 3269.5434181, 3029.00081083, -4704.67969713, -0.526711345, 6.81215795, 3.929825087 }, new[] { 474.2028672, -3181.54698042, -3831.29976506, 4096.80242787, 1.11415997, -6.104773578, -4.8299674 }),
            new Vector("1 28057U 03049A   06177.78615833  .00000060  00000-0  35940-4 0  1836", "2 28057  98.4283 247.6961 0000884  88.1964 271.9322 14.35478080140550",
                new[] { 0.0, -2715.28237486, -6619.26436889, -0.01341443, -1.008587273, 0.422782003, 7.385272942 }, new[] { 1440.0, 688.16056594, 4124.87618964, 5794.55994449, 2.810973665, 5.479585563, -4.224866316 }, new[] { 2880.0, 1788.4233458, 1990.50530957, -6640.59337725, -2.074169091, -6.683381288, -2.562777776 }),
            new Vector("1 28350U 04020A   06167.21788666  .16154492  76267-5  18678-3 0  8894", "2 28350  64.9977 345.6130 0024870 260.7578  99.9590 16.47856722116490",
                new[] { 0.0, 6333.08123128, -1580.82852326, 90.6935572, 0.714634423, 3.22424655, 7.083128132 }, new[] { 720.0, -446.42460916, 2932.28872588, 5759.19389757, -7.561000245, 1.550975493, -1.374970885 }, new[] { 1440.0, -4527.90871828, -723.29199041, -4527.44608319, 5.121674217, -3.909895427, -4.500218556 }),
            new Vector("1 28872U 05037B   05333.02012661  .25992681  00000-0  24476-3 0  1534", "2 28872  96.4736 157.9986 0303955 244.0492 110.6523 16.46015938 10708",
                new[] { 0.0, -6131.82730456, 2446.52815528, -253.64211033, -0.144920228, 0.995100963, 7.658645067 }, new[] { 25.0, 896.73799533, 447.12357305, 6607.22400507, 6.983396282, -2.925846168, -0.872655207 }, new[] { 50.0, 5548.43325922, -2480.16469245, -1979.24314527, -2.763269534, 0.199691915, -7.482796996 }),
            new Vector("1 29141U 85108AA  06170.26783845  .99999999  00000-0  13519-0 0   718", "2 29141  82.4288 273.4882 0015848 277.2124  83.9133 15.93343074  6828",
                new[] { 0.0, 423.99295524, -6658.12256149, 136.13040356, 1.006373613, 0.217309983, 7.662587892 }, new[] { 220.0, -104.0249097, 6304.31821405, 1960.08739882, -1.108873823, 2.259522809, -7.35114771 }, new[] { 420.0, -852.93910071, 192.65232023, -6322.47054784, 0.396006194, -7.882964919, -0.289331517 }),
            new Vector("1 29238U 06022G   06177.28732010  .00766286  10823-4  13334-2 0   101", "2 29238  51.5595 213.7903 0202579  95.2503 267.9010 15.73823839  1061",
                new[] { 0.0, -5566.59512819, -3789.75991159, 67.60382245, 2.873759367, -3.825340523, 6.023253926 }, new[] { 720.0, -5776.81371622, -118.64155319, -3641.22052418, -2.539917207, -5.622701582, 4.403125405 }, new[] { 1440.0, -2629.55011449, 3400.98040158, -5344.38217129, -6.368548448, -3.998963509, 0.577253064 }),
            new Vector("1 88888U          80275.98708465  .00073094  13844-3  66816-4 0    87", "2 88888  72.8435 115.9689 0086731  52.6988 110.5714 16.05824518  1058",
                new[] { 0.0, 2328.96975262, -5995.22051338, 1719.97297192, 2.912073281, -0.983417956, -7.09081621 }, new[] { 720.0, 2567.56229695, -6112.50383922, 713.96374435, 2.440245751, 0.098109002, -7.319959258 }, new[] { 1440.0, 2742.55398832, -6079.67009123, -326.39012649, 1.948497651, 1.211072678, -7.356193131 }),
        };

        private static readonly string[] SatCsvLines =
        {
            "ISS (ZARYA),1998-067A,2026-12-15T20:06:22.086432,15.49886674,.00070697,51.6313,121.0569,132.6454,227.5132,0,U,25544,999,59991,.96993912E-4,.5063E-4,0",
            "SAUDISAT 1C (SO-50),2002-058C,2026-12-15T06:11:10.915008,14.83403491,.0065333,64.5528,288.6148,228.7991,130.7472,0,U,27607,999,29131,.85368E-4,.572E-5,0",
            "ASRTU-1 (AO-123),2024-199AY,2026-12-15T22:44:28.897152,15.38285862,.00137807,97.2711,216.9766,22.0566,338.1270,0,U,61781,999,16184,.19052296E-3,.7128E-4,0",
        };

        private static readonly string[][] SatTleLines =
        {
            new[] { "1 25544U 98067A   26349.83775563  .00005063  00000-0  96994-4 0  9993", "2 25544  51.6313 121.0569 0007070 132.6454 227.5132 15.49886674599917" },
            new[] { "1 27607U 02058C   26349.25776522  .00000572  00000-0  85368-4 0  9995", "2 27607  64.5528 288.6148 0065333 228.7991 130.7472 14.83403491291316" },
            new[] { "1 61781U 24199AY  26349.94755668  .00007128  00000-0  19052-3 0  9990", "2 61781  97.2711 216.9766 0013781  22.0566 338.1270 15.38285862161842" },
        };

        private static readonly RefPass[] SkyfieldPasses =
        {
            new RefPass(0, "2026-12-16T10:06:33.538079", "2026-12-16T10:10:12.781066", "2026-12-16T10:13:51.934656", 6.069),
            new RefPass(0, "2026-12-16T11:40:59.730520", "2026-12-16T11:46:25.357722", "2026-12-16T11:51:51.575345", 88.077),
            new RefPass(0, "2026-12-16T13:19:05.106926", "2026-12-16T13:23:35.844061", "2026-12-16T13:28:06.873370", 11.457),
            new RefPass(0, "2026-12-16T14:59:02.259792", "2026-12-16T15:01:46.539810", "2026-12-16T15:04:30.792028", 2.740),
            new RefPass(0, "2026-12-16T16:37:04.967534", "2026-12-16T16:40:18.768776", "2026-12-16T16:43:32.132644", 4.104),
            new RefPass(0, "2026-12-16T18:13:14.371686", "2026-12-16T18:18:12.530721", "2026-12-16T18:23:08.782946", 18.773),
            new RefPass(0, "2026-12-16T19:49:46.791565", "2026-12-16T19:55:02.947163", "2026-12-16T20:00:17.228942", 37.102),
            new RefPass(0, "2026-12-17T09:20:31.965128", "2026-12-17T09:22:11.168815", "2026-12-17T09:23:50.462141", 0.964),
            new RefPass(0, "2026-12-17T10:52:51.302172", "2026-12-17T10:58:11.410876", "2026-12-17T11:03:32.378679", 44.391),
            new RefPass(0, "2026-12-17T12:30:11.692179", "2026-12-17T12:35:05.799536", "2026-12-17T12:40:00.446097", 17.138),
            new RefPass(0, "2026-12-17T14:09:54.475097", "2026-12-17T14:13:02.697331", "2026-12-17T14:16:11.065933", 3.809),
            new RefPass(0, "2026-12-17T15:48:46.860984", "2026-12-17T15:51:35.553532", "2026-12-17T15:54:23.805445", 2.915),
            new RefPass(0, "2026-12-17T17:25:07.398128", "2026-12-17T17:29:43.322441", "2026-12-17T17:34:17.846721", 12.452),
            new RefPass(0, "2026-12-17T19:01:25.524341", "2026-12-17T19:06:50.045695", "2026-12-17T19:12:12.261529", 78.276),
            new RefPass(0, "2026-12-17T20:39:42.569804", "2026-12-17T20:42:58.650173", "2026-12-17T20:46:14.736416", 4.563),
            new RefPass(1, "2026-12-16T00:09:17.751767", "2026-12-16T00:13:51.593251", "2026-12-16T00:18:26.483894", 6.180),
            new RefPass(1, "2026-12-16T05:20:08.069999", "2026-12-16T05:23:59.544543", "2026-12-16T05:27:47.326409", 4.155),
            new RefPass(1, "2026-12-16T06:58:23.402738", "2026-12-16T07:05:08.004607", "2026-12-16T07:11:36.857496", 41.238),
            new RefPass(1, "2026-12-16T08:38:52.837304", "2026-12-16T08:44:37.621915", "2026-12-16T08:50:13.603798", 15.694),
            new RefPass(1, "2026-12-16T21:03:41.529410", "2026-12-16T21:10:17.786524", "2026-12-16T21:16:58.915831", 31.108),
            new RefPass(1, "2026-12-16T22:43:38.620116", "2026-12-16T22:50:11.623617", "2026-12-16T22:56:48.382358", 25.444),
            new RefPass(1, "2026-12-17T00:29:18.707433", "2026-12-17T00:31:45.394346", "2026-12-17T00:34:12.494333", 1.433),
            new RefPass(1, "2026-12-17T05:36:25.003545", "2026-12-17T05:41:44.181456", "2026-12-17T05:46:55.337684", 10.237),
            new RefPass(1, "2026-12-17T07:15:25.559817", "2026-12-17T07:22:17.511957", "2026-12-17T07:28:52.492877", 85.908),
            new RefPass(1, "2026-12-17T08:57:17.133466", "2026-12-17T09:01:19.854862", "2026-12-17T09:05:19.210916", 5.300),
            new RefPass(1, "2026-12-17T19:44:22.709557", "2026-12-17T19:48:14.477602", "2026-12-17T19:52:07.306957", 4.422),
            new RefPass(1, "2026-12-17T21:20:18.070776", "2026-12-17T21:27:15.729504", "2026-12-17T21:34:19.073456", 70.949),
            new RefPass(1, "2026-12-17T23:01:51.985499", "2026-12-17T23:07:39.677639", "2026-12-17T23:13:29.653653", 13.303),
            new RefPass(2, "2026-12-16T03:58:32.115746", "2026-12-16T04:03:43.925682", "2026-12-16T04:08:54.622730", 26.389),
            new RefPass(2, "2026-12-16T05:31:43.488717", "2026-12-16T05:36:13.220306", "2026-12-16T05:40:43.315602", 12.428),
            new RefPass(2, "2026-12-16T14:28:31.221524", "2026-12-16T14:31:26.872352", "2026-12-16T14:34:23.038807", 3.673),
            new RefPass(2, "2026-12-16T15:58:14.979327", "2026-12-16T16:03:34.494110", "2026-12-16T16:08:57.510342", 74.451),
            new RefPass(2, "2026-12-16T17:35:46.228177", "2026-12-16T17:36:50.921852", "2026-12-16T17:37:55.694946", 0.402),
            new RefPass(2, "2026-12-17T03:24:49.656992", "2026-12-17T03:28:57.727784", "2026-12-17T03:33:04.744509", 8.554),
            new RefPass(2, "2026-12-17T04:56:33.776523", "2026-12-17T05:01:51.430644", "2026-12-17T05:07:08.903797", 35.938),
            new RefPass(2, "2026-12-17T15:23:58.439446", "2026-12-17T15:29:04.077418", "2026-12-17T15:34:12.826940", 29.670),
            new RefPass(2, "2026-12-17T16:57:42.999242", "2026-12-17T17:01:55.255287", "2026-12-17T17:06:09.836082", 9.752),
        };

        private static readonly RefPoint[] SkyfieldPoints =
        {
            new RefPoint("2026-12-16T10:07:03", 162.3615, 1.2071, 2215.2204, -4.219530),
            new RefPoint("2026-12-16T10:08:03", 152.2200, 3.4909, 1990.2623, -3.222659),
            new RefPoint("2026-12-16T10:09:03", 139.8827, 5.2495, 1835.5282, -1.878495),
            new RefPoint("2026-12-16T10:10:03", 125.9181, 6.0522, 1770.4261, -0.261147),
            new RefPoint("2026-12-16T10:11:03", 111.7017, 5.6349, 1805.1245, 1.401653),
            new RefPoint("2026-12-16T10:12:03", 98.7616, 4.1409, 1934.2692, 2.851955),
            new RefPoint("2026-12-16T10:13:03", 87.9443, 1.9832, 2140.4795, 3.963378),
            new RefPoint("2026-12-16T11:41:29", 225.8170, 1.9059, 2144.9710, -6.903728),
            new RefPoint("2026-12-16T11:42:29", 226.0237, 6.5376, 1731.7100, -6.862368),
            new RefPoint("2026-12-16T11:43:29", 226.3010, 12.8914, 1323.1946, -6.732673),
            new RefPoint("2026-12-16T11:44:29", 226.7477, 23.1504, 928.5754, -6.349540),
            new RefPoint("2026-12-16T11:45:29", 227.8838, 44.4554, 580.3343, -4.925894),
            new RefPoint("2026-12-16T11:46:29", 18.9295, 85.7942, 420.2905, 0.453232),
            new RefPoint("2026-12-16T11:47:29", 44.5071, 40.6875, 618.4304, 5.236544),
            new RefPoint("2026-12-16T11:48:29", 45.4921, 21.5455, 976.3710, 6.423997),
            new RefPoint("2026-12-16T11:49:29", 45.9399, 11.9972, 1373.5718, 6.755296),
            new RefPoint("2026-12-16T11:50:29", 46.2519, 5.9352, 1782.8726, 6.868525),
            new RefPoint("2026-12-16T11:51:29", 46.5125, 1.4483, 2196.2618, 6.902673),
        };

        private static readonly DateTime SatFrom = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
        private static readonly Observer Phoenix = new Observer(33.6522, -112.0982);

        internal static void SatChecks(string root)
        {
            SatModelChecks();
            SatFileChecks();
            SatSkyChecks();
            SatDopplerChecks();
            SatListChecks();
            if (root == null)
            {
                Console.WriteLine("  (the firmware's source was not found: its satellite figures were not compared)");
            }
            else
            {
                SatFirmwareChecks(root);
            }
        }

        // 1. The reference code's own results, to the metre and the millimetre a second.
        private static void SatModelChecks()
        {
            foreach (Vector t in Vallado)
            {
                OrbitElements e = OrbitFile.FromTwoLines("", t.Line1, t.Line2, false);
                if (e == null)
                {
                    Check(false, "SGP4 test case " + t.Line1.Substring(2, 5) + ": its elements were not read");
                    continue;
                }
                var model = new Sgp4(e);
                double worstR = 0, worstV = 0;
                bool all = true;
                foreach (double[] row in t.Rows)
                {
                    Vec3 r, v;
                    if (!model.Propagate(row[0], out r, out v))
                    {
                        all = false;
                        continue;
                    }
                    worstR = Math.Max(worstR, new Vec3(r.X - row[1], r.Y - row[2], r.Z - row[3]).Length);
                    worstV = Math.Max(worstV, new Vec3(v.X - row[4], v.Y - row[5], v.Z - row[6]).Length);
                }
                Check(all && worstR < 0.001 && worstV < 0.000001, "SGP4 test case " + e.Catalogue + ": as the reference code, within a metre and a millimetre a second (" +
                      (worstR * 1000).ToString("0.######", CultureInfo.InvariantCulture) + " m, " + (worstV * 1e6).ToString("0.######", CultureInfo.InvariantCulture) + " mm/s)");
            }
            var deep = new OrbitElements { Name = "DEEP", Catalogue = 1, EpochUtc = SatFrom, MeanMotion = 2.0, Eccentricity = 0.5, Inclination = 26 };
            Check(new Sgp4(deep).Error == 7 && Sky.Passes(new Sgp4(deep), Phoenix, SatFrom, SatFrom.AddDays(1)).Count == 0,
                  "a deep-space orbit (12 h) is refused, not worked out wrongly");
        }

        // The same elements from CelesTrak's CSV and from two-line text.
        private static void SatFileChecks()
        {
            List<OrbitElements> csv = OrbitFile.Read(OrbitFile.CsvHeading + "\r\n" + string.Join("\r\n", SatCsvLines) + "\r\n");
            var text = new List<string>();
            string[] names = { "ISS (ZARYA)", "SAUDISAT 1C (SO-50)", "ASRTU-1 (AO-123)" };
            for (int i = 0; i < SatTleLines.Length; i++)
            {
                text.Add(names[i]);
                text.Add(SatTleLines[i][0]);
                text.Add(SatTleLines[i][1]);
            }
            List<OrbitElements> tle = OrbitFile.Read(string.Join("\n", text));
            Check(csv.Count == 3 && tle.Count == 3, "three satellites read from the CSV and from three-line text (" + csv.Count + ", " + tle.Count + ")");
            if (csv.Count == 3 && tle.Count == 3)
            {
                bool same = true;
                for (int i = 0; i < 3; i++)
                {
                    OrbitElements a = csv[i], b = tle[i];
                    same &= a.Catalogue == b.Catalogue && a.Name == b.Name && Math.Abs((a.EpochUtc - b.EpochUtc).TotalMilliseconds) < 1 &&
                            a.Inclination == b.Inclination && a.Raan == b.Raan && Math.Abs(a.Eccentricity - b.Eccentricity) < 1e-7 &&
                            a.ArgPerigee == b.ArgPerigee && a.MeanAnomaly == b.MeanAnomaly && Math.Abs(a.MeanMotion - b.MeanMotion) < 1e-8 &&
                            Math.Abs(a.BStar - b.BStar) < 1e-8 && a.MeanMotionDot == b.MeanMotionDot;
                }
                Check(same, "both say the same: names, catalogue numbers, epochs, elements");
                Check(csv[0].Catalogue == 25544 && csv[0].EpochUtc == new DateTime(2026, 12, 15, 20, 6, 22, DateTimeKind.Utc).AddTicks(864320),
                      "the ISS's epoch to the microsecond: " + csv[0].EpochUtc.ToString("o", CultureInfo.InvariantCulture));
                List<OrbitElements> again = OrbitFile.Read(OrbitFile.WriteCsv(csv));
                Check(again.Count == 3 && again[2].Name == "ASRTU-1 (AO-123)" && again[2].EpochUtc == csv[2].EpochUtc && again[2].BStar == csv[2].BStar &&
                      again[2].MeanMotion == csv[2].MeanMotion, "the kept file reads back as written");
            }
            Check(OrbitFile.CatalogueNumber("A0001") == 100001 && OrbitFile.CatalogueNumber("Z9999") == 339999 && OrbitFile.CatalogueNumber("25544") == 25544,
                  "catalogue numbers past 99,999 in the two-line form (A0001 is 100001)");
            string broken = SatTleLines[0][1].Substring(0, 68) + ((SatTleLines[0][1][68] - '0' + 1) % 10).ToString(CultureInfo.InvariantCulture);
            Check(OrbitFile.ReadTle("ISS\n" + SatTleLines[0][0] + "\n" + broken).Count == 0, "a line whose check digit is wrong is not taken");
            Check(OrbitFile.ReadTle(SatTleLines[1][0] + "\n" + SatTleLines[1][1])[0].Name == "27607", "two-line text without names: the catalogue number names it");
            Check(OrbitFile.Read("<html>Too many requests</html>").Count == 0 && OrbitFile.Read("").Count == 0, "an answer that holds no elements gives none");
        }

        // 2. Skyfield's passes and places.
        private static void SatSkyChecks()
        {
            List<OrbitElements> csv = OrbitFile.ReadCsv(OrbitFile.CsvHeading + "\n" + string.Join("\n", SatCsvLines));
            for (int s = 0; s < 3; s++)
            {
                var model = new Sgp4(csv[s]);
                List<SatPass> mine = Sky.Passes(model, Phoenix, SatFrom, SatFrom.AddHours(48));
                RefPass[] theirs = SkyfieldPasses.Where(p => p.Sat == s).ToArray();
                double worstEnds = 0, worstTop = 0, worstMax = 0;
                bool count = mine.Count == theirs.Length;
                for (int i = 0; count && i < theirs.Length; i++)
                {
                    worstEnds = Math.Max(worstEnds, Math.Max(Math.Abs((mine[i].Rise - theirs[i].Rise).TotalSeconds), Math.Abs((mine[i].Set - theirs[i].Set).TotalSeconds)));
                    worstTop = Math.Max(worstTop, Math.Abs((mine[i].Top - theirs[i].Top).TotalSeconds));
                    worstMax = Math.Max(worstMax, Math.Abs(mine[i].MaxElevation - theirs[i].Max));
                }
                Check(count && worstEnds < 1.0 && worstTop < 5.0 && worstMax < 0.05,
                      csv[s].Name + ": " + mine.Count + " passes in 48 hours as Skyfield finds " + theirs.Length + "; rise and set within " +
                      worstEnds.ToString("0.00", CultureInfo.InvariantCulture) + " s, top within " + worstTop.ToString("0.0", CultureInfo.InvariantCulture) +
                      " s, highest within " + worstMax.ToString("0.000", CultureInfo.InvariantCulture) + " degrees");
            }

            var iss = new Sgp4(csv[0]);
            double worstSky = 0, worstRate = 0, worstRange = 0;
            foreach (RefPoint p in SkyfieldPoints)
            {
                SkyPoint q;
                Sky.Look(iss, Phoenix, p.At, out q);
                worstSky = Math.Max(worstSky, Apart(q.Azimuth, q.Elevation, p.Azimuth, p.Elevation));
                worstRate = Math.Max(worstRate, Math.Abs(q.RangeRate - p.RangeRate));
                worstRange = Math.Max(worstRange, Math.Abs(q.RangeKm - p.Range));
            }
            Check(worstSky < 0.02 && worstRate < 0.001 && worstRange < 0.2,
                  "the ISS's place in the sky through two passes as Skyfield: within " + worstSky.ToString("0.0000", CultureInfo.InvariantCulture) + " degrees, range within " +
                  (worstRange * 1000).ToString("0", CultureInfo.InvariantCulture) + " m, range rate within " + (worstRate * 1000).ToString("0.00", CultureInfo.InvariantCulture) + " m/s");

            // A pass under way: given whole, its rise found by looking back.
            List<SatPass> during = Sky.Passes(iss, Phoenix, new DateTime(2026, 12, 16, 11, 46, 0, DateTimeKind.Utc), new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
            Check(during.Count == 1 && Math.Abs((during[0].Rise - SkyfieldPasses[1].Rise).TotalSeconds) < 1 && during[0].IsUp(new DateTime(2026, 12, 16, 11, 46, 0, DateTimeKind.Utc)),
                  "a pass under way at the start is given whole, from its rise");
            Check(Sky.Compass(0) == "N" && Sky.Compass(22.4) == "N" && Sky.Compass(22.6) == "NE" && Sky.Compass(225.8) == "SW" && Sky.Compass(359) == "N",
                  "azimuths in compass words");
        }

        // How far apart two points of the sky are, degrees.
        private static double Apart(double az1, double el1, double az2, double el2)
        {
            double r = Math.PI / 180.0;
            double c = Math.Sin(el1 * r) * Math.Sin(el2 * r) + Math.Cos(el1 * r) * Math.Cos(el2 * r) * Math.Cos((az1 - az2) * r);
            return Math.Acos(Math.Max(-1.0, Math.Min(1.0, c))) / r;
        }

        private static void SatDopplerChecks()
        {
            Check(Doppler.Shift(437800000, 7.0) == 10222 && Doppler.Receive(437800000, 7.0) == 437789778 && Doppler.Transmit(145990000, 7.0) == 145993409,
                  "going away at 7 km/s: heard 10.2 kHz low on 437.8 MHz; sent 3.4 kHz high on 145.99 MHz");
            Check(Doppler.Receive(437800000, -7.0) == 437810222 && Doppler.Transmit(145990000, -7.0) == 145986591, "coming closer: the other way");
            Check(Doppler.Receive(0, 5) == 0 && Doppler.Transmit(0, 5) == 0, "no frequency stays none");
            SatRadioChecks();
        }

        // What the radio is set to for a satellite (SatRadio), and the ISS's
        // 88-degree pass followed second by second by its rules.
        private static void SatRadioChecks()
        {
            SatelliteEntry issEntry = SatelliteList.BuiltIn().Find(e => e.Catalogue == 25544), so50 = SatelliteList.BuiltIn().Find(e => e.Catalogue == 27607);
            long down, up, rx, tx;
            int tone;
            SatRadio.Nominal(issEntry, SatRadio.Voice, out down, out up, out tone);
            bool voice = down == 437800000 && up == 145990000 && tone == 670;
            SatRadio.Nominal(issEntry, SatRadio.Aprs, out down, out up, out tone);
            Check(voice && down == 145825000 && up == 145825000 && tone == 0 && SatRadio.PairFor(issEntry, SatRadio.Aprs) == SatRadio.Aprs &&
                  SatRadio.PairFor(so50, SatRadio.Aprs) == SatRadio.Voice && SatRadio.PairFor(new SatelliteEntry(), SatRadio.Voice) == -1 &&
                  SatRadio.ToneText(670) == "670" && SatRadio.ToneText(0) == "0",
                  "the ISS's voice pair with its tone and its APRS pair without one; a satellite without APRS gets its voice pair; one without frequencies none");
            SatRadio.Frequencies(437800000, 145990000, -7.0, out rx, out tx);
            bool both = rx == 437810220 && tx == 145986590;
            SatRadio.Frequencies(437550000, 0, 0, out rx, out tx);
            Check(both && rx == 437550000 && tx == 437550000, "set in tens of hertz, corrected both ways; a pair with one frequency receives and transmits on it");

            List<OrbitElements> csv = OrbitFile.ReadCsv(OrbitFile.CsvHeading + "\n" + string.Join("\n", SatCsvLines));
            var model = new Sgp4(csv[0]);
            SatPass pass = Sky.Passes(model, Phoenix, new DateTime(2026, 12, 16, 11, 30, 0, DateTimeKind.Utc), new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc))[0];
            Check(SatRadio.Moment(pass, pass.Rise.AddMinutes(-20)) == pass.Rise && SatRadio.Moment(pass, pass.Set.AddSeconds(20)) == pass.Set &&
                  SatRadio.Moment(pass, pass.Top) == pass.Top, "before the pass the radio is set for the rise, after it for the set");
            SatRadio.Nominal(issEntry, SatRadio.Voice, out down, out up, out tone);
            // A click 20 minutes before: the radio waits on what the pass
            // rises on, then is set again as the shift moves.
            SkyPoint at;
            Sky.Look(model, Phoenix, pass.Rise, out at);
            double setFor = at.RangeRate;
            SatRadio.Frequencies(down, up, setFor, out rx, out tx);
            long firstRx = rx;
            int sets = 0;
            long worstRx = 0, worstTx = 0;
            bool early = false;
            for (DateTime t = pass.Rise.AddMinutes(-20); t <= pass.Set.AddSeconds(30); t = t.AddSeconds(1))
            {
                Sky.Look(model, Phoenix, SatRadio.Moment(pass, t), out at);
                if (SatRadio.IsOff(down, up, setFor, at.RangeRate))
                {
                    early |= t < pass.Rise;
                    setFor = SatRadio.Next(down, up, setFor, at.RangeRate);
                    SatRadio.Frequencies(down, up, setFor, out rx, out tx);
                    sets++;
                }
                worstRx = Math.Max(worstRx, Math.Abs(rx - Doppler.Receive(down, at.RangeRate)));
                worstTx = Math.Max(worstTx, Math.Abs(tx - Doppler.Transmit(up, at.RangeRate)));
            }
            Check(!early && firstRx > 437809000 && sets >= 6 && sets <= 10 && worstRx <= SatRadio.StepHz / 2 + 250 && worstTx <= SatRadio.StepHz / 2,
                  "the ISS's 88-degree pass followed: rises on " + (firstRx / 1e6).ToString("0.00000", CultureInfo.InvariantCulture) + " MHz, set again " + sets +
                  " times, never more than " + worstRx + " Hz off on receive and " + worstTx + " Hz on transmit");

            // The same pass with firmware that follows (TRACK): steps of 500 Hz.
            Sky.Look(model, Phoenix, pass.Rise, out at);
            setFor = at.RangeRate;
            SatRadio.Frequencies(down, up, setFor, out rx, out tx);
            sets = 0;
            worstRx = worstTx = 0;
            long fine = SatRadio.Step(true);
            for (DateTime t = pass.Rise; t <= pass.Set; t = t.AddSeconds(1))
            {
                Sky.Look(model, Phoenix, t, out at);
                if (SatRadio.IsOff(down, up, setFor, at.RangeRate, fine))
                {
                    setFor = SatRadio.Next(down, up, setFor, at.RangeRate, fine);
                    SatRadio.Frequencies(down, up, setFor, out rx, out tx);
                    sets++;
                }
                worstRx = Math.Max(worstRx, Math.Abs(rx - Doppler.Receive(down, at.RangeRate)));
                worstTx = Math.Max(worstTx, Math.Abs(tx - Doppler.Transmit(up, at.RangeRate)));
            }
            Check(fine == 500 && SatRadio.Step(false) == SatRadio.StepHz && sets >= 30 && sets <= 50 && worstRx <= 350 && worstTx <= 350,
                  "followed in 500 Hz steps: set again " + sets + " times, never more than " + worstRx + " Hz off on receive and " + worstTx + " Hz on transmit");

            // APRS through it: the path its packets carry, and what came through it.
            var mine = new SatelliteEntry { Name = "MINE", AprsPath = " rs0iss ", AprsCalls = "" };
            Check(SatRadio.Path(issEntry) == "ARISS" && SatRadio.Path(new SatelliteEntry()) == "ARISS" && SatRadio.Path(mine) == "RS0ISS" &&
                  string.Join(" ", SatRadio.Names(issEntry)) == "RS0ISS NA1SS ARISS",
                  "packets through a satellite go via ARISS unless My satellites says otherwise; the ISS repeats as " + string.Join(", ", SatRadio.Names(issEntry)));
            Func<string, int, string, bool, Ax25Frame> packet = (from, ssid, via, repeated) => new Ax25Frame(Ax25Address.Parse(Aprs.ToCall), new Ax25Address(from, ssid),
                (via == null) ? new List<Ax25Address>() : new List<Ax25Address> { new Ax25Address(via, 0, repeated) }, System.Text.Encoding.ASCII.GetBytes(">test"));
            Check(SatRadio.Through(packet("W6ABC", 7, "RS0ISS", true), issEntry) == "RS0ISS" && SatRadio.Through(packet("W6ABC", 7, "ARISS", true), issEntry) == "ARISS" &&
                  SatRadio.Through(packet("W6ABC", 7, "ARISS", false), issEntry) == null && SatRadio.Through(packet("W6ABC", 7, "WIDE1", true), issEntry) == null &&
                  SatRadio.Through(packet("W6ABC", 7, null, false), issEntry) == null && SatRadio.Through(packet("W6ABC", 7, "RS0ISS", true), so50) == null,
                  "a packet came through the satellite when one of its names repeated it: not one still to be repeated, nor one a ground station repeated");
            Check(SatRadio.IsFrom(packet("RS0ISS", 0, null, false), issEntry) && SatRadio.IsFrom(packet("NA1SS", 1, null, false), issEntry) &&
                  !SatRadio.IsFrom(packet("W6ABC", 7, "RS0ISS", true), issEntry), "the satellite's own packets are known by its callsigns");
        }

        // The VFO followed for a satellite's Doppler shift, by the firmware's
        // own code (radiosim): TRACK, link version 17.
        private static void SatConversation(SimRig r)
        {
            var sets = new List<string>();
            r.Link.SetFinished += (what, value, result) => sets.Add(what + " " + value + " " + result);
            Func<int, bool> answered = n => r.RunUntil(() => sets.Count == n, 3000);
            Func<string> all = () => string.Join(", ", sets);
            Func<RadioStatus> radio = () => r.Link.Radio;
            Func<long, long, string, bool> on = (rx, tx, tone) => r.RunUntil(() => radio().IsVfo && radio().FrequencyHz == rx && radio().TxHz == tx && radio().TxTone == tone, 500);

            Check(r.RunUntil(() => r.Link.State == LinkPhase.Connected && radio() != null && radio().Channel == 1 && !radio().IsVfo, 30000), "connected for the satellite tests");
            Check(radio().KnowsTrack && radio().Version >= 17, "the firmware says it follows a satellite for the PC: link version " + radio().Version);

            // On a stored channel there is nothing to follow.
            Check(r.Link.Track(437810000, 145986500, null) && answered(1) && sets[0] == "TRACK 437810000 145986500 not VFO" && radio().FrequencyHz == 144390000,
                  "on a stored channel the radio refuses in its own words, and stays: " + all());
            Check(details.Contains("The radio refused TRACK rx=437810000 tx=145986500: not VFO."), "Details has the refusal");

            // The ISS's voice pair as the pass rises, then followed.
            r.Link.Tune(437810000, "FM", 0, 145986500, "670", "0");
            Check(answered(2) && sets[1] == "TUNE 437810000 ok" && on(437810000, 145986500, "670"), "the VFO put on the satellite's pair with its tone: " + radio().Text);
            int said = details.Count;
            r.Link.Track(437809500, 145986670, null);
            Check(answered(3) && sets[2] == "TRACK 437809500 145986670 ok" && on(437809500, 145986670, "670"),
                  "500 Hz on: receive and transmit both moved, the tone kept, and INFO says so: " + radio().Text);
            Check(!details.Skip(said).Any(d => d.Contains("did as asked")), "Details is not filled with a line for every step");
            r.Link.Track(437809500, 145986670, null);
            Check(answered(4) && sets[3].EndsWith(" ok") && on(437809500, 145986670, "670"), "asked again for where it is (every five seconds): obeyed, nothing changed");

            // With a menu open on the radio it still follows; TUNE would not.
            r.Sim.Set("menu=1");
            r.Link.Track(437809000, 145986840, null);
            r.Link.Tune(437809000, "FM", 0, 145986840, "670", "0");
            Check(answered(6) && sets[4] == "TRACK 437809000 145986840 ok" && sets[5] == "TUNE 437809000 menu open" && on(437809000, 145986840, "670"),
                  "with a menu open on the radio it follows on, where TUNE is refused: " + all());
            r.Sim.Set("menu=0");

            // SO-50's arm tone, and its access tone back.
            r.Link.Track(437809000, 145986840, "744");
            Check(answered(7) && sets[6].EndsWith(" ok") && on(437809000, 145986840, "744"), "the tone sent changed for arming: " + radio().Text);
            r.Link.Track(437809000, 145986840, "670");
            Check(answered(8) && sets[7].EndsWith(" ok") && on(437809000, 145986840, "670"), "and put back: " + radio().Text);

            // What the radio refuses, in its own words, without moving.
            r.Link.Track(300000000, 145986840, null);
            bool band = answered(9);
            r.Link.Track(437809000, 145986840, "9999");
            Check(band && answered(10) && sets[8] == "TRACK 300000000 145986840 out of band" && sets[9] == "TRACK 437809000 145986840 bad request" && on(437809000, 145986840, "670"),
                  "a frequency the radio cannot tune, and a tone it does not have: " + all());
            // Two steps asked for at once: the one still waiting gives way to the newer.
            r.Link.Track(437808900, 145986880, null);
            r.Link.Track(437808800, 145986920, null);
            r.Link.Track(437809000, 145986840, null);
            r.Run(1500);
            Check(sets.Count <= 12 && on(437809000, 145986840, "670"), "steps asked for faster than the radio answers give way to the newest: " + all());
            sets.RemoveRange(10, sets.Count - 10);
            r.Sim.Set("vfoscan=1");
            r.Run(300);
            r.Link.Track(437808500, 145987010, null);
            Check(answered(11) && sets[10] == "TRACK 437808500 145987010 scanning", "while the VFO scans: " + all());
            r.Sim.Set("vfoscan=0");
            r.Run(300);
            Check(!r.Link.Track(0, 145990000, null) && !r.Link.Track(437800000, 0, null) && !r.Link.Track(3000000000L, 145990000, null) && sets.Count == 11,
                  "what is not a frequency is not sent");

            // A packet of ours waits for a busy channel: the radio is still
            // followed, and the packet goes out where the radio then is.
            r.Link.Tune(145826000, "FM", 0, 145824000, "0", "0");
            Check(answered(12) && on(145826000, 145824000, "0"), "on the satellite's APRS pair: " + radio().Text);
            r.Finished.Clear();
            r.Sim.Set("busy=1");
            r.Link.Send(Ax25Frame.Build(radio().Address, Aprs.ToCall, "ARISS", ">through the satellite"));
            r.Run(500);
            r.Link.Track(145825500, 145824500, null);
            Check(answered(13) && sets[12] == "TRACK 145825500 145824500 ok" && r.Finished.Count == 0 && on(145825500, 145824500, "0"),
                  "with a packet of ours waiting the radio follows on: " + all());
            r.Sim.Set("busy=0");
            Check(r.RunUntil(() => r.Finished.Count == 1, 12000) && r.Finished[0].Value == "ok", "and the packet goes when the channel is quiet");

            r.Link.Select(0, 1);
            Check(r.RunUntil(() => radio().Channel == 1 && !radio().IsVfo, 5000), "back on the APRS channel");
        }

        // The list of satellites and the orbit data kept.
        private static void SatListChecks()
        {
            string folder = Path.Combine(Path.GetTempPath(), "sat-tests-" + Guid.NewGuid().ToString("N"));
            try
            {
                var list = new SatelliteList(folder);
                list.Load();
                Check(list.Items.Count == SatelliteList.BuiltIn().Count && list.Find(25544).Name == "ISS" && list.Find(25544).Uses == "FM APRS" &&
                      list.Find(27607).ArmTone == 744 && list.Items.Count(i => i.Show) == 4,
                      "with no file, the built-in table: " + list.Items.Count + " satellites, ISS, SO-50, AO-123 and AO-91 shown");

                list.Find(27607).Note = "changed";
                list.Items.RemoveAll(i => i.Catalogue == 61781);
                list.Items.Add(new SatelliteEntry { Catalogue = 7530, Name = "AO-7", VoiceDown = 145975000, Note = "mine\twith a tab" });
                list.Save();
                var again = new SatelliteList(folder);
                again.Load();
                Check(again.Items.Count == list.Items.Count && again.Find(27607).Note == "changed" && again.Find(61781) == null &&
                      again.Find(7530).Name == "AO-7" && again.Find(7530).Note == "mine with a tab" && !again.Find(7530).BuiltIn &&
                      again.Find(25544).AprsCalls == "RS0ISS NA1SS" && again.Find(25544).OtherDown == 437550000 && again.Find(25544).Tone == 670,
                      "the list reads back as kept: a change, a satellite removed, one added");

                // The mode the radio is put on it in: FMW unless kept as FMN.
                again.Find(27607).Narrow = true;
                again.Save();
                var narrow = new SatelliteList(folder);
                narrow.Load();
                Check(narrow.Find(27607).Mode == "FMN" && narrow.Find(25544).Mode == "FMW" && narrow.Find(7530).Mode == "FMW",
                      "a satellite's mode reads back as kept, FMW by default");
                again.Find(27607).Narrow = false;

                // Told before a pass, and the radio put on it by itself: one column, 0, 1 or 2.
                again.Find(25544).Alarm = true;
                again.Find(27607).Alarm = again.Find(27607).Go = true;
                again.Save();
                var ticked = new SatelliteList(folder);
                ticked.Load();
                Check(ticked.Find(25544).Alarm && !ticked.Find(25544).Go && ticked.Find(27607).Alarm && ticked.Find(27607).Go &&
                      !ticked.Find(7530).Alarm && !ticked.Find(7530).Go, "the ticks for being told and for the radio going by itself are kept");

                again.PutBackBuiltIn();
                Check(again.Find(27607).Note != "changed" && again.Find(61781) != null && again.Find(7530) != null && again.Items.Count == SatelliteList.BuiltIn().Count + 1,
                      "putting back the built-in list undoes the change and the removal, and keeps the satellite added");

                var orbits = new OrbitStore(folder);
                orbits.Load();
                Check(orbits.Count == 0, "no orbit data at first");
                List<OrbitElements> csv = OrbitFile.ReadCsv(OrbitFile.CsvHeading + "\n" + string.Join("\n", SatCsvLines));
                var older = OrbitFile.ReadCsv(OrbitFile.CsvHeading + "\n" + SatCsvLines[0])[0];
                older.EpochUtc = older.EpochUtc.AddDays(-2);
                older.Name = "OLDER";
                Check(orbits.Merge(csv) == 3 && orbits.Merge(new[] { older }) == 0 && orbits.Find(25544).Name == "ISS (ZARYA)", "orbit data merged: older elements do not replace newer");
                var kept = new OrbitStore(folder);
                kept.Load();
                Check(kept.Count == 3 && kept.Find(61781).EpochUtc == csv[2].EpochUtc, "the orbit data is kept in its file");

                var named = new SatelliteList(null);
                named.Items.Add(new SatelliteEntry { Name = "AO-123", Match = "AO-123", BuiltIn = true });
                Check(named.TakeNumbers(kept) && named.Items[0].Catalogue == 61781, "a satellite with no number takes it from the orbit file by name");

                Check(SatelliteEntry.ShortName("FUNCUBE-1 (AO-73)") == "AO-73" && SatelliteEntry.ShortName("ISS (ZARYA)") == "ISS" &&
                      SatelliteEntry.ShortName("LILACSAT-2") == "LILACSAT-2" && SatelliteEntry.ShortName("RS-44 & BREEZE-KM R/B") == "RS-44 & BREEZE-KM R/B",
                      "names from the orbit file shortened as they are known on the air");

                var three = new SatelliteList(null);
                three.Items.AddRange(SatelliteList.BuiltIn().Where(b => b.Catalogue == 25544 || b.Catalogue == 27607 || b.Catalogue == 61781));
                List<SatellitePass> passes = three.Passes(kept, Phoenix, SatFrom, 48, 0);
                Check(passes.Count == SkyfieldPasses.Length && passes.Zip(passes.Skip(1), (a, b) => a.Pass.Rise <= b.Pass.Rise).All(x => x),
                      "the tab's list: every pass of the three in 48 hours, soonest first (" + passes.Count + ")");
                List<SatellitePass> high = three.Passes(kept, Phoenix, SatFrom, 48, 20);
                Check(high.Count == SkyfieldPasses.Count(p => p.Max >= 20) && high.All(p => p.Pass.MaxElevation >= 20), "passes under 20 degrees left out when asked (" + high.Count + ")");
                Check(three.Passes(kept, Phoenix, SatFrom.AddDays(31), 24, 0).Count == 0, "orbit data over 30 days old gives no passes");
                List<SatellitePass> now = three.Passes(kept, Phoenix, new DateTime(2026, 12, 16, 11, 46, 0, DateTimeKind.Utc), 3, 20);
                Check(now.Count > 0 && now[0].Satellite.Name == "ISS" && now[0].Pass.IsUp(new DateTime(2026, 12, 16, 11, 46, 0, DateTimeKind.Utc)),
                      "a satellite up now comes first");
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException)
                {
                }
            }
        }

        // 3. The radio's own arithmetic.
        private static void SatFirmwareChecks(string root)
        {
            string bin = BuildSatCheck(root);
            if (bin == null)
            {
                Check(false, "satcheck could not be built: the firmware's figures were not compared");
                return;
            }
            List<OrbitElements> csv = OrbitFile.ReadCsv(OrbitFile.CsvHeading + "\n" + string.Join("\n", SatCsvLines));
            long from = (long)(SatFrom - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            for (int s = 0; s < 3; s++)
            {
                var input = new List<string> { "obs 33.6522 -112.0982", "tle", SatTleLines[s][0], SatTleLines[s][1], "freq 43780000 14599000", "passes " + from };
                foreach (RefPoint p in SkyfieldPoints)
                {
                    if (s == 0)
                    {
                        input.Add("at " + (long)(p.At - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
                    }
                }
                List<string> answer = RunSatCheck(bin, input);
                var model = new Sgp4(csv[s]);
                List<SatPass> mine = Sky.Passes(model, Phoenix, SatFrom, SatFrom.AddHours(24));
                var radio = answer.Where(l => l.StartsWith("pass ")).Select(l => l.Split(' ')).ToList();
                // Each pass the radio lists, beside ours that rises nearest it.
                // The radio steps 256 s at a time looking for a rise, so it can
                // miss a pass shorter than that: one that hardly clears the
                // horizon. Ours may have those over; nothing else.
                double worstRise = 0, worstSet = 0, worstMax = 0;
                bool found = answer.Contains("end") && radio.Count > 0;
                var matched = new HashSet<SatPass>();
                foreach (string[] r in radio)
                {
                    DateTime aos = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(long.Parse(r[1], CultureInfo.InvariantCulture));
                    DateTime los = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(long.Parse(r[2], CultureInfo.InvariantCulture));
                    SatPass near = mine.OrderBy(m => Math.Abs((m.Rise - aos).TotalSeconds)).FirstOrDefault();
                    if (near == null || Math.Abs((near.Rise - aos).TotalSeconds) > 120)
                    {
                        found = false;
                        continue;
                    }
                    matched.Add(near);
                    worstRise = Math.Max(worstRise, Math.Abs((aos - near.Rise).TotalSeconds));
                    worstSet = Math.Max(worstSet, Math.Abs((los - near.Set).TotalSeconds));
                    worstMax = Math.Max(worstMax, Math.Abs(int.Parse(r[3], CultureInfo.InvariantCulture) - near.MaxElevation));
                }
                List<SatPass> over = mine.Where(m => !matched.Contains(m)).ToList();
                bool overShort = over.All(m => m.Length.TotalSeconds < 256 && m.MaxElevation < 1.0);
                Check(found && overShort && worstRise <= SatRadioSeconds && worstSet <= SatRadioSeconds && worstMax <= SatRadioDegrees,
                      csv[s].Name + ": the radio's " + radio.Count + " passes in 24 hours are among ours" +
                      ((over.Count > 0) ? " (ours also has " + string.Join(", ", over.Select(m => m.Rise.ToString("HH:mm", CultureInfo.InvariantCulture) + " to " +
                          m.MaxElevation.ToString("0.0", CultureInfo.InvariantCulture) + " degrees for " + m.Length.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s")) + ")" : "") +
                      "; rise within " + worstRise.ToString("0", CultureInfo.InvariantCulture) + " s, set within " + worstSet.ToString("0", CultureInfo.InvariantCulture) +
                      " s, highest within " + worstMax.ToString("0.0", CultureInfo.InvariantCulture) + " degrees");
                if (s != 0)
                {
                    continue;
                }
                double worstSky = 0, worstHz = 0;
                var points = answer.Where(l => l.StartsWith("at ")).Select(l => l.Split(' ')).ToList();
                for (int i = 0; i < points.Count && i < SkyfieldPoints.Length; i++)
                {
                    SkyPoint q;
                    Sky.Look(model, Phoenix, SkyfieldPoints[i].At, out q);
                    double el = double.Parse(points[i][2], CultureInfo.InvariantCulture), az = double.Parse(points[i][3], CultureInfo.InvariantCulture);
                    worstSky = Math.Max(worstSky, Apart(q.Azimuth, q.Elevation, az, el));
                    long rx = long.Parse(points[i][4], CultureInfo.InvariantCulture) * 10, tx = long.Parse(points[i][5], CultureInfo.InvariantCulture) * 10;
                    worstHz = Math.Max(worstHz, Math.Max(Math.Abs(rx - Doppler.Receive(437800000, q.RangeRate)), Math.Abs(tx - Doppler.Transmit(145990000, q.RangeRate))));
                }
                Check(points.Count == SkyfieldPoints.Length && worstSky <= SatRadioDegrees && worstHz <= SatRadioHertz,
                      "the ISS through two passes as the radio places it: within " + worstSky.ToString("0.00", CultureInfo.InvariantCulture) +
                      " degrees; corrected frequencies within " + worstHz.ToString("0", CultureInfo.InvariantCulture) + " Hz");
            }
        }

        // How close the tab must be to the radio (5.2 of the plan: within
        // seconds and a degree). What it is in fact is in the lines above.
        private const double SatRadioSeconds = 15;
        private const double SatRadioDegrees = 2;
        private const double SatRadioHertz = 200;

        private static string BuildSatCheck(string root)
        {
            var start = new ProcessStartInfo("make", "-C \"" + Path.Combine(root, "md9600") + "\" satcheck")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (Process p = Process.Start(start))
            {
                string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                {
                    Console.WriteLine(output);
                    return null;
                }
            }
            string bin = Path.Combine(root, "md9600", "hosttest", "build", "satcheck");
            return File.Exists(bin) ? bin : null;
        }

        private static List<string> RunSatCheck(string bin, List<string> input)
        {
            var start = new ProcessStartInfo(bin)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
            };
            using (Process p = Process.Start(start))
            {
                p.StandardInput.Write(string.Join("\n", input) + "\n");
                p.StandardInput.Close();
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return output.Replace("\r", "").Split('\n').Where(l => l.Length > 0).ToList();
            }
        }
    }
}
