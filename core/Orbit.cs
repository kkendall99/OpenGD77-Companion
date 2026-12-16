// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A satellite's orbit: its published elements, read from CelesTrak's CSV (the
// OMM standard's column names) or from the classic two- and three-line text,
// and SGP4, the model those elements are made for, which turns them into the
// satellite's place and speed at any moment.
//
// SGP4 is written here from the equations of Spacetrack Report #3 (Hoots and
// Roehrich, 1980) with the corrections of "Revisiting Spacetrack Report #3"
// (Vallado, Crawford, Hujsak and Kelso, 2006): WGS-72 constants, the
// "improved" mode. Only its near-Earth half: every amateur FM and packet
// satellite goes round in less than 225 minutes. A satellite in a higher
// orbit is read and kept but not worked out (DeepSpace). Checked against the
// reference code's published results (test/SatTests.cs).
//
// Places and speeds come out in the TEME frame (true equator, mean equinox),
// in kilometres and kilometres a second; SatPasses.cs turns them into where
// the satellite is in an observer's sky.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    public struct Vec3
    {
        public double X, Y, Z;

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double Length
        {
            get { return Math.Sqrt(X * X + Y * Y + Z * Z); }
        }
    }

    // One satellite's elements as published: mean elements for SGP4.
    public sealed class OrbitElements
    {
        public string Name = "";           // as the file names it: "ISS (ZARYA)"
        public int Catalogue;              // the NORAD catalogue number
        public string Designator = "";     // the international designator: 1998-067A
        public DateTime EpochUtc;          // the moment the elements are for
        public double MeanMotion;          // revolutions a day
        public double Eccentricity;
        public double Inclination;         // degrees
        public double Raan;                // right ascension of the ascending node, degrees
        public double ArgPerigee;          // degrees
        public double MeanAnomaly;         // degrees
        public double BStar;               // the drag term, per Earth radius
        public double MeanMotionDot;       // as published: half the first derivative, revolutions a day squared
        public double MeanMotionDdot;      // as published: a sixth of the second derivative
        public int RevAtEpoch;
        public int ElementSet;

        public double PeriodMinutes
        {
            get { return (MeanMotion > 0) ? 1440.0 / MeanMotion : 0; }
        }

        // An orbit SGP4's near-Earth half cannot work out: 225 minutes or more.
        public bool DeepSpace
        {
            get { return PeriodMinutes >= 225.0; }
        }

        public double AgeDays(DateTime nowUtc)
        {
            return (nowUtc - EpochUtc).TotalDays;
        }
    }

    // Reading and writing files of elements.
    public static class OrbitFile
    {
        public const string CsvHeading = "OBJECT_NAME,OBJECT_ID,EPOCH,MEAN_MOTION,ECCENTRICITY,INCLINATION,RA_OF_ASC_NODE," +
                                         "ARG_OF_PERICENTER,MEAN_ANOMALY,EPHEMERIS_TYPE,CLASSIFICATION_TYPE,NORAD_CAT_ID," +
                                         "ELEMENT_SET_NO,REV_AT_EPOCH,BSTAR,MEAN_MOTION_DOT,MEAN_MOTION_DDOT";

        // Either kind of file, told apart by its first line.
        public static List<OrbitElements> Read(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new List<OrbitElements>();
            }
            string start = text.TrimStart('﻿', ' ', '\r', '\n', '\t');
            if (start.StartsWith("OBJECT_NAME", StringComparison.OrdinalIgnoreCase))
            {
                return ReadCsv(text);
            }
            return ReadTle(text);
        }

        // CelesTrak's CSV: a heading of the OMM names, then a satellite a line.
        // Columns are found by name, so their order does not matter. A line
        // that does not read is left out.
        public static List<OrbitElements> ReadCsv(string text)
        {
            var list = new List<OrbitElements>();
            string[] lines = text.Replace("\r", "").Split('\n');
            Dictionary<string, int> at = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim('﻿', ' ', '\t');
                if (line.Length == 0)
                {
                    continue;
                }
                List<string> cells = SplitLine(line);
                if (at == null)
                {
                    at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < cells.Count; i++)
                    {
                        at[cells[i].Trim()] = i;
                    }
                    if (!at.ContainsKey("EPOCH") || !at.ContainsKey("MEAN_MOTION") || !at.ContainsKey("NORAD_CAT_ID"))
                    {
                        return list;
                    }
                    continue;
                }
                var e = new OrbitElements();
                try
                {
                    e.Name = Cell(cells, at, "OBJECT_NAME").Trim();
                    e.Designator = Cell(cells, at, "OBJECT_ID").Trim();
                    e.EpochUtc = DateTime.SpecifyKind(DateTime.Parse(Cell(cells, at, "EPOCH").Trim().TrimEnd('Z'), CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal), DateTimeKind.Utc);
                    e.MeanMotion = Number(Cell(cells, at, "MEAN_MOTION"));
                    e.Eccentricity = Number(Cell(cells, at, "ECCENTRICITY"));
                    e.Inclination = Number(Cell(cells, at, "INCLINATION"));
                    e.Raan = Number(Cell(cells, at, "RA_OF_ASC_NODE"));
                    e.ArgPerigee = Number(Cell(cells, at, "ARG_OF_PERICENTER"));
                    e.MeanAnomaly = Number(Cell(cells, at, "MEAN_ANOMALY"));
                    e.Catalogue = (int)Number(Cell(cells, at, "NORAD_CAT_ID"));
                    e.ElementSet = (int)Number(Cell(cells, at, "ELEMENT_SET_NO", "0"));
                    e.RevAtEpoch = (int)Number(Cell(cells, at, "REV_AT_EPOCH", "0"));
                    e.BStar = Number(Cell(cells, at, "BSTAR", "0"));
                    e.MeanMotionDot = Number(Cell(cells, at, "MEAN_MOTION_DOT", "0"));
                    e.MeanMotionDdot = Number(Cell(cells, at, "MEAN_MOTION_DDOT", "0"));
                }
                catch (FormatException)
                {
                    continue;
                }
                catch (OverflowException)
                {
                    continue;
                }
                if (Sane(e))
                {
                    list.Add(e);
                }
            }
            return list;
        }

        // Two lines to a satellite, each starting with its line number, with
        // the name on a line of its own before them when there is one (three-
        // line text; AMSAT's "nasabare" has none, and the catalogue number
        // then names it). A line whose check digit is wrong is left out.
        public static List<OrbitElements> ReadTle(string text)
        {
            var list = new List<OrbitElements>();
            string[] lines = text.Replace("\r", "").Split('\n');
            string name = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].TrimEnd(' ', '\t', '﻿');
                if (l.Length == 0)
                {
                    continue;
                }
                if (l.StartsWith("1 ") && l.Length >= 64 && i + 1 < lines.Length)
                {
                    string l2 = lines[i + 1].TrimEnd(' ', '\t');
                    if (l2.StartsWith("2 ") && l2.Length >= 63)
                    {
                        OrbitElements e = FromTwoLines(name, l, l2);
                        if (e != null)
                        {
                            list.Add(e);
                        }
                        i++;
                        name = null;
                        continue;
                    }
                }
                name = l.StartsWith("0 ") ? l.Substring(2).Trim() : l.Trim();
            }
            return list;
        }

        public static OrbitElements FromTwoLines(string name, string l1, string l2, bool checkDigits = true)
        {
            if (checkDigits && (!CheckDigitOk(l1) || !CheckDigitOk(l2)))
            {
                return null;
            }
            var e = new OrbitElements();
            try
            {
                e.Catalogue = CatalogueNumber(l1.Substring(2, 5));
                if (CatalogueNumber(l2.Substring(2, 5)) != e.Catalogue)
                {
                    return null;
                }
                string designator = l1.Substring(9, 8).Trim();
                e.Designator = Designator(designator);
                int yy = int.Parse(l1.Substring(18, 2), CultureInfo.InvariantCulture);
                double day = Number(l1.Substring(20, 12));
                int year = (yy < 57) ? 2000 + yy : 1900 + yy;
                e.EpochUtc = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks((long)Math.Round((day - 1.0) * TimeSpan.TicksPerDay / 10.0) * 10);
                e.MeanMotionDot = Number(l1.Substring(33, 10));
                e.MeanMotionDdot = Exponent(l1.Substring(44, 8));
                e.BStar = Exponent(l1.Substring(53, 8));
                string set = l1.Substring(64, Math.Min(4, l1.Length - 64)).Trim();
                e.ElementSet = (set.Length > 0 && char.IsDigit(set[set.Length - 1])) ? (int)Number(set) : 0;
                e.Inclination = Number(l2.Substring(8, 8));
                e.Raan = Number(l2.Substring(17, 8));
                e.Eccentricity = Number("0." + l2.Substring(26, 7).Trim());
                e.ArgPerigee = Number(l2.Substring(34, 8));
                e.MeanAnomaly = Number(l2.Substring(43, 8));
                e.MeanMotion = Number(l2.Substring(52, 11));
                string rev = (l2.Length >= 68) ? l2.Substring(63, 5).Trim() : "";
                e.RevAtEpoch = (rev.Length > 0) ? (int)Number(rev) : 0;
            }
            catch (FormatException)
            {
                return null;
            }
            catch (OverflowException)
            {
                return null;
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
            e.Name = string.IsNullOrEmpty(name) ? e.Catalogue.ToString(CultureInfo.InvariantCulture) : name;
            return Sane(e) ? e : null;
        }

        // The file the Companion keeps: CelesTrak's CSV, whatever the
        // elements were read from.
        public static string WriteCsv(IEnumerable<OrbitElements> list)
        {
            var b = new StringBuilder();
            b.Append(CsvHeading).Append("\r\n");
            foreach (OrbitElements e in list)
            {
                b.Append(Field(e.Name)).Append(',')
                 .Append(Field(e.Designator)).Append(',')
                 .Append(e.EpochUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff", CultureInfo.InvariantCulture)).Append(',')
                 .Append(N(e.MeanMotion)).Append(',')
                 .Append(N(e.Eccentricity)).Append(',')
                 .Append(N(e.Inclination)).Append(',')
                 .Append(N(e.Raan)).Append(',')
                 .Append(N(e.ArgPerigee)).Append(',')
                 .Append(N(e.MeanAnomaly)).Append(",0,U,")
                 .Append(e.Catalogue.ToString(CultureInfo.InvariantCulture)).Append(',')
                 .Append(e.ElementSet.ToString(CultureInfo.InvariantCulture)).Append(',')
                 .Append(e.RevAtEpoch.ToString(CultureInfo.InvariantCulture)).Append(',')
                 .Append(N(e.BStar)).Append(',')
                 .Append(N(e.MeanMotionDot)).Append(',')
                 .Append(N(e.MeanMotionDdot)).Append("\r\n");
            }
            return b.ToString();
        }

        // A line of CSV cut into its cells; a cell in quotes may hold commas.
        public static List<string> SplitLine(string line)
        {
            var cells = new List<string>();
            var b = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        b.Append('"');
                        i++;
                    }
                    else if (c == '"')
                    {
                        quoted = false;
                    }
                    else
                    {
                        b.Append(c);
                    }
                }
                else if (c == '"')
                {
                    quoted = true;
                }
                else if (c == ',')
                {
                    cells.Add(b.ToString());
                    b.Length = 0;
                }
                else
                {
                    b.Append(c);
                }
            }
            cells.Add(b.ToString());
            return cells;
        }

        private static string Field(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            return (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0) ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        private static string N(double v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string Cell(List<string> cells, Dictionary<string, int> at, string name, string otherwise = null)
        {
            int i;
            if (at.TryGetValue(name, out i) && i < cells.Count && cells[i].Trim().Length > 0)
            {
                return cells[i];
            }
            if (otherwise != null)
            {
                return otherwise;
            }
            throw new FormatException(name);
        }

        private static double Number(string s)
        {
            return double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // " 12345-4" is 0.12345e-4: the decimal point and the E are understood.
        private static double Exponent(string s)
        {
            s = s.Trim();
            if (s.Length == 0)
            {
                return 0;
            }
            int sign = 1;
            if (s[0] == '-' || s[0] == '+')
            {
                sign = (s[0] == '-') ? -1 : 1;
                s = s.Substring(1);
            }
            int e = s.LastIndexOfAny(new[] { '-', '+' });
            if (e <= 0)
            {
                return sign * Number("0." + s);
            }
            return sign * Number("0." + s.Substring(0, e).Trim()) * Math.Pow(10, Number(s.Substring(e)));
        }

        // Five digits, or since 2026 a letter and four digits ("Alpha-5":
        // A0001 is 100001; I and O are not used).
        public static int CatalogueNumber(string s)
        {
            s = s.Trim();
            if (s.Length == 5 && char.IsLetter(s[0]))
            {
                const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
                int l = letters.IndexOf(char.ToUpperInvariant(s[0]));
                if (l < 0)
                {
                    throw new FormatException(s);
                }
                return (10 + l) * 10000 + int.Parse(s.Substring(1), CultureInfo.InvariantCulture);
            }
            return int.Parse(s, CultureInfo.InvariantCulture);
        }

        // "98067A" in the two-line form is 1998-067A.
        private static string Designator(string d)
        {
            if (d.Length < 5 || !char.IsDigit(d[0]) || !char.IsDigit(d[1]))
            {
                return d;
            }
            int yy = (d[0] - '0') * 10 + (d[1] - '0');
            return ((yy < 57) ? 2000 + yy : 1900 + yy).ToString(CultureInfo.InvariantCulture) + "-" + d.Substring(2);
        }

        // The last digit of each line: the sum of its digits, a minus counting
        // one, modulo ten. A line without it (68 characters) is taken as it is.
        public static bool CheckDigitOk(string line)
        {
            if (line.Length < 69 || !char.IsDigit(line[68]))
            {
                return true;
            }
            int sum = 0;
            for (int i = 0; i < 68; i++)
            {
                char c = line[i];
                if (c >= '0' && c <= '9')
                {
                    sum += c - '0';
                }
                else if (c == '-')
                {
                    sum++;
                }
            }
            return sum % 10 == line[68] - '0';
        }

        private static bool Sane(OrbitElements e)
        {
            return e.Catalogue > 0 && e.MeanMotion > 0.05 && e.MeanMotion < 20 && e.Eccentricity >= 0 && e.Eccentricity < 1 &&
                   e.EpochUtc.Year > 1956;
        }
    }

    // SGP4, near-Earth. Built once from the elements; then Propagate gives the
    // place and speed any number of minutes from the elements' moment.
    public sealed class Sgp4
    {
        // WGS-72, as the elements are made with.
        private const double Mu = 398600.8;                  // km^3/s^2
        public const double EarthRadius = 6378.135;          // km
        private const double J2 = 0.001082616;
        private const double J3 = -0.00000253881;
        private const double J4 = -0.00000165597;
        private const double J3OverJ2 = J3 / J2;
        private const double TwoPi = 2.0 * Math.PI;
        private const double TwoThirds = 2.0 / 3.0;
        private static readonly double Xke = 60.0 / Math.Sqrt(EarthRadius * EarthRadius * EarthRadius / Mu);
        private static readonly double KmPerSecond = EarthRadius * Xke / 60.0;

        public readonly OrbitElements Elements;
        public readonly DateTime EpochUtc;

        // 0 when it can be worked out; otherwise why not: 1 eccentricity out of
        // range, 2 mean motion below zero, 4 semi-latus rectum below zero, 6
        // the satellite has come down, 7 a deep-space orbit, not done here.
        public int Error { get; private set; }

        private readonly double ecco, argpo, inclo, mo, nodeo, bstar, noUnkozai;
        private readonly bool isimp;
        private readonly bool unusable;    // a deep-space orbit, or elements SGP4 refuses
        private readonly double con41, x1mth2, x7thm1, cc1, cc4, cc5, d2, d3, d4, delmo, eta, argpdot, omgcof, sinmao,
                                t2cof, t3cof, t4cof, t5cof, xlcof, aycof, mdot, nodedot, nodecf, xmcof;

        public Sgp4(OrbitElements e)
        {
            Elements = e;
            EpochUtc = e.EpochUtc;
            const double deg = Math.PI / 180.0;
            ecco = e.Eccentricity;
            argpo = e.ArgPerigee * deg;
            inclo = e.Inclination * deg;
            mo = e.MeanAnomaly * deg;
            nodeo = e.Raan * deg;
            bstar = e.BStar;
            double noKozai = e.MeanMotion * TwoPi / 1440.0;   // radians a minute

            double ss = 78.0 / EarthRadius + 1.0;
            double qzms2t = Math.Pow((120.0 - 78.0) / EarthRadius, 4);

            // The mean motion and semi-major axis without Kozai's terms.
            double eccsq = ecco * ecco;
            double omeosq = 1.0 - eccsq;
            double rteosq = Math.Sqrt(omeosq);
            double cosio = Math.Cos(inclo);
            double cosio2 = cosio * cosio;
            double ak = Math.Pow(Xke / noKozai, TwoThirds);
            double d1 = 0.75 * J2 * (3.0 * cosio2 - 1.0) / (rteosq * omeosq);
            double del = d1 / (ak * ak);
            double adel = ak * (1.0 - del * del - del * (1.0 / 3.0 + 134.0 * del * del / 81.0));
            del = d1 / (adel * adel);
            noUnkozai = noKozai / (1.0 + del);
            double ao = Math.Pow(Xke / noUnkozai, TwoThirds);
            double sinio = Math.Sin(inclo);
            double po = ao * omeosq;
            double con42 = 1.0 - 5.0 * cosio2;
            con41 = -con42 - cosio2 - cosio2;
            double posq = po * po;
            double rp = ao * (1.0 - ecco);

            if (2.0 * Math.PI / noUnkozai >= 225.0)
            {
                Error = 7;
                unusable = true;
                return;
            }
            if (omeosq < 0.0 && noUnkozai < 0.0)
            {
                Error = 1;
                unusable = true;
                return;
            }

            isimp = rp < (220.0 / EarthRadius + 1.0);
            double sfour = ss;
            double qzms24 = qzms2t;
            double perige = (rp - 1.0) * EarthRadius;
            if (perige < 156.0)
            {
                sfour = perige - 78.0;
                if (perige < 98.0)
                {
                    sfour = 20.0;
                }
                qzms24 = Math.Pow((120.0 - sfour) / EarthRadius, 4);
                sfour = sfour / EarthRadius + 1.0;
            }
            double pinvsq = 1.0 / posq;
            double tsi = 1.0 / (ao - sfour);
            eta = ao * ecco * tsi;
            double etasq = eta * eta;
            double eeta = ecco * eta;
            double psisq = Math.Abs(1.0 - etasq);
            double coef = qzms24 * Math.Pow(tsi, 4);
            double coef1 = coef / Math.Pow(psisq, 3.5);
            double cc2 = coef1 * noUnkozai * (ao * (1.0 + 1.5 * etasq + eeta * (4.0 + etasq)) +
                         0.375 * J2 * tsi / psisq * con41 * (8.0 + 3.0 * etasq * (8.0 + etasq)));
            cc1 = bstar * cc2;
            double cc3 = 0.0;
            if (ecco > 1.0e-4)
            {
                cc3 = -2.0 * coef * tsi * J3OverJ2 * noUnkozai * sinio / ecco;
            }
            x1mth2 = 1.0 - cosio2;
            cc4 = 2.0 * noUnkozai * coef1 * ao * omeosq *
                  (eta * (2.0 + 0.5 * etasq) + ecco * (0.5 + 2.0 * etasq) -
                   J2 * tsi / (ao * psisq) * (-3.0 * con41 * (1.0 - 2.0 * eeta + etasq * (1.5 - 0.5 * eeta)) +
                                              0.75 * x1mth2 * (2.0 * etasq - eeta * (1.0 + etasq)) * Math.Cos(2.0 * argpo)));
            cc5 = 2.0 * coef1 * ao * omeosq * (1.0 + 2.75 * (etasq + eeta) + eeta * etasq);
            double cosio4 = cosio2 * cosio2;
            double temp1 = 1.5 * J2 * pinvsq * noUnkozai;
            double temp2 = 0.5 * temp1 * J2 * pinvsq;
            double temp3 = -0.46875 * J4 * pinvsq * pinvsq * noUnkozai;
            mdot = noUnkozai + 0.5 * temp1 * rteosq * con41 + 0.0625 * temp2 * rteosq * (13.0 - 78.0 * cosio2 + 137.0 * cosio4);
            argpdot = -0.5 * temp1 * con42 + 0.0625 * temp2 * (7.0 - 114.0 * cosio2 + 395.0 * cosio4) +
                      temp3 * (3.0 - 36.0 * cosio2 + 49.0 * cosio4);
            double xhdot1 = -temp1 * cosio;
            nodedot = xhdot1 + (0.5 * temp2 * (4.0 - 19.0 * cosio2) + 2.0 * temp3 * (3.0 - 7.0 * cosio2)) * cosio;
            omgcof = bstar * cc3 * Math.Cos(argpo);
            xmcof = 0.0;
            if (ecco > 1.0e-4)
            {
                xmcof = -TwoThirds * coef * bstar / eeta;
            }
            nodecf = 3.5 * omeosq * xhdot1 * cc1;
            t2cof = 1.5 * cc1;
            // Not a division by zero at an inclination of 180 degrees.
            if (Math.Abs(cosio + 1.0) > 1.5e-12)
            {
                xlcof = -0.25 * J3OverJ2 * sinio * (3.0 + 5.0 * cosio) / (1.0 + cosio);
            }
            else
            {
                xlcof = -0.25 * J3OverJ2 * sinio * (3.0 + 5.0 * cosio) / 1.5e-12;
            }
            aycof = -0.5 * J3OverJ2 * sinio;
            delmo = Math.Pow(1.0 + eta * Math.Cos(mo), 3);
            sinmao = Math.Sin(mo);
            x7thm1 = 7.0 * cosio2 - 1.0;

            if (!isimp)
            {
                double cc1sq = cc1 * cc1;
                d2 = 4.0 * ao * tsi * cc1sq;
                double temp = d2 * tsi * cc1 / 3.0;
                d3 = (17.0 * ao + sfour) * temp;
                d4 = 0.5 * temp * ao * tsi * (221.0 * ao + 31.0 * sfour) * cc1;
                t3cof = d2 + 2.0 * cc1sq;
                t4cof = 0.25 * (3.0 * d3 + cc1 * (12.0 * d2 + 10.0 * cc1sq));
                t5cof = 0.2 * (3.0 * d4 + 12.0 * cc1 * d3 + 6.0 * d2 * d2 + 15.0 * cc1sq * (2.0 * d2 + cc1sq));
            }

            Vec3 r, v;
            Propagate(0.0, out r, out v);
        }

        public bool At(DateTime utc, out Vec3 r, out Vec3 v)
        {
            return Propagate((utc - EpochUtc).TotalMinutes, out r, out v);
        }

        // Minutes from the elements' moment; false, with Error set, when the
        // model cannot give a place.
        public bool Propagate(double tsince, out Vec3 r, out Vec3 v)
        {
            r = new Vec3();
            v = new Vec3();
            if (unusable)
            {
                return false;
            }
            double t = tsince;

            // The slow changes: gravity and drag.
            double xmdf = mo + mdot * t;
            double argpdf = argpo + argpdot * t;
            double nodedf = nodeo + nodedot * t;
            double argpm = argpdf;
            double mm = xmdf;
            double t2 = t * t;
            double nodem = nodedf + nodecf * t2;
            double tempa = 1.0 - cc1 * t;
            double tempe = bstar * cc4 * t;
            double templ = t2cof * t2;
            if (!isimp)
            {
                double delomg = omgcof * t;
                double delmtemp = 1.0 + eta * Math.Cos(xmdf);
                double delm = xmcof * (delmtemp * delmtemp * delmtemp - delmo);
                double temp = delomg + delm;
                mm = xmdf + temp;
                argpm = argpdf - temp;
                double t3 = t2 * t;
                double t4 = t3 * t;
                tempa = tempa - d2 * t2 - d3 * t3 - d4 * t4;
                tempe = tempe + bstar * cc5 * (Math.Sin(mm) - sinmao);
                templ = templ + t3cof * t3 + t4 * (t4cof + t * t5cof);
            }

            double nm = noUnkozai;
            double em = ecco;
            double inclm = inclo;
            if (nm <= 0.0)
            {
                Error = 2;
                return false;
            }
            double am = Math.Pow(Xke / nm, TwoThirds) * tempa * tempa;
            nm = Xke / Math.Pow(am, 1.5);
            em = em - tempe;
            if (em >= 1.0 || em < -0.001)
            {
                Error = 1;
                return false;
            }
            if (em < 1.0e-6)
            {
                em = 1.0e-6;
            }
            mm = mm + noUnkozai * templ;
            double xlm = mm + argpm + nodem;
            nodem = nodem % TwoPi;
            argpm = argpm % TwoPi;
            xlm = xlm % TwoPi;
            mm = (xlm - argpm - nodem) % TwoPi;

            double sinip = Math.Sin(inclm);
            double cosip = Math.Cos(inclm);
            double ep = em, xincp = inclm, argpp = argpm, nodep = nodem, mp = mm;

            // The long-period terms.
            double axnl = ep * Math.Cos(argpp);
            double tmp = 1.0 / (am * (1.0 - ep * ep));
            double aynl = ep * Math.Sin(argpp) + tmp * aycof;
            double xl = mp + argpp + nodep + tmp * xlcof * axnl;

            // Kepler's equation, by Newton's method.
            double u = (xl - nodep) % TwoPi;
            double eo1 = u;
            double tem5 = 9999.9;
            double sineo1 = 0, coseo1 = 0;
            for (int ktr = 1; Math.Abs(tem5) >= 1.0e-12 && ktr <= 10; ktr++)
            {
                sineo1 = Math.Sin(eo1);
                coseo1 = Math.Cos(eo1);
                tem5 = 1.0 - coseo1 * axnl - sineo1 * aynl;
                tem5 = (u - aynl * coseo1 + axnl * sineo1 - eo1) / tem5;
                if (Math.Abs(tem5) >= 0.95)
                {
                    tem5 = (tem5 > 0.0) ? 0.95 : -0.95;
                }
                eo1 = eo1 + tem5;
            }

            // The short-period terms.
            double ecose = axnl * coseo1 + aynl * sineo1;
            double esine = axnl * sineo1 - aynl * coseo1;
            double el2 = axnl * axnl + aynl * aynl;
            double pl = am * (1.0 - el2);
            if (pl < 0.0)
            {
                Error = 4;
                return false;
            }
            double rl = am * (1.0 - ecose);
            double rdotl = Math.Sqrt(am) * esine / rl;
            double rvdotl = Math.Sqrt(pl) / rl;
            double betal = Math.Sqrt(1.0 - el2);
            tmp = esine / (1.0 + betal);
            double sinu = am / rl * (sineo1 - aynl - axnl * tmp);
            double cosu = am / rl * (coseo1 - axnl + aynl * tmp);
            double su = Math.Atan2(sinu, cosu);
            double sin2u = (cosu + cosu) * sinu;
            double cos2u = 1.0 - 2.0 * sinu * sinu;
            tmp = 1.0 / pl;
            double temp1 = 0.5 * J2 * tmp;
            double temp2 = temp1 * tmp;

            double mrt = rl * (1.0 - 1.5 * temp2 * betal * con41) + 0.5 * temp1 * x1mth2 * cos2u;
            su = su - 0.25 * temp2 * x7thm1 * sin2u;
            double xnode = nodep + 1.5 * temp2 * cosip * sin2u;
            double xinc = xincp + 1.5 * temp2 * cosip * sinip * cos2u;
            double mvt = rdotl - nm * temp1 * x1mth2 * sin2u / Xke;
            double rvdot = rvdotl + nm * temp1 * (x1mth2 * cos2u + 1.5 * con41) / Xke;

            double sinsu = Math.Sin(su), cossu = Math.Cos(su);
            double snod = Math.Sin(xnode), cnod = Math.Cos(xnode);
            double sini = Math.Sin(xinc), cosi = Math.Cos(xinc);
            double xmx = -snod * cosi;
            double xmy = cnod * cosi;
            double ux = xmx * sinsu + cnod * cossu;
            double uy = xmy * sinsu + snod * cossu;
            double uz = sini * sinsu;
            double vx = xmx * cossu - cnod * sinsu;
            double vy = xmy * cossu - snod * sinsu;
            double vz = sini * cossu;

            r = new Vec3(mrt * ux * EarthRadius, mrt * uy * EarthRadius, mrt * uz * EarthRadius);
            v = new Vec3((mvt * ux + rvdot * vx) * KmPerSecond, (mvt * uy + rvdot * vy) * KmPerSecond, (mvt * uz + rvdot * vz) * KmPerSecond);
            if (mrt < 1.0)
            {
                Error = 6;
                return false;
            }
            Error = 0;
            return true;
        }
    }
}
