//    Copyright 2026 Daniel Wagner O. de Medeiros
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>A plane fitted to the points round a place.</summary>
    public class PlaneFit
    {
        public double[] Point = new double[3];
        /// <summary>The normal, turned upward.</summary>
        public double[] Normal = { 0, 0, 1 };
        /// <summary>The root mean square distance of the points from the plane.</summary>
        public double Rms;
        public int Count;
        /// <summary>How far the points reach from <see cref="Point"/> over the plane.</summary>
        public double Reach;
        /// <summary>The angle between the plane and the horizontal, degrees (0 for a floor, 90 for a wall).</summary>
        public double Tilt => Math.Acos(Math.Min(1, Math.Abs(Normal[2]))) * 180 / Math.PI;
    }

    /// <summary>A sphere fitted to the points round a place.</summary>
    public class SphereFit
    {
        public double[] Centre = new double[3];
        public double Radius, Rms;
        public int Count;
    }

    /// <summary>A cylinder fitted to a pipe or to the shell of a vessel.</summary>
    public class CylinderFit
    {
        /// <summary>The two ends of the axis, as far as the points go.</summary>
        public double[] A = new double[3], B = new double[3];
        public double Radius, Rms;
        public int Count;
        /// <summary>The part of the turn about the axis that has points (0 to 1); a pipe seen from one side has about a half.</summary>
        public double Coverage;

        public double Length => CloudFit.Distance(A, B);
        public double[] Axis
        {
            get
            {
                var l = Length;
                return l > 0 ? new[] { (B[0] - A[0]) / l, (B[1] - A[1]) / l, (B[2] - A[2]) / l } : new[] { 0.0, 0, 1 };
            }
        }
        /// <summary>The angle between the axis and the vertical, degrees.</summary>
        public double Lean => Math.Acos(Math.Min(1, Math.Abs(Axis[2]))) * 180 / Math.PI;
    }

    /// <summary>The nominal size a measured outside diameter stands for.</summary>
    public class PipeMatch
    {
        public string Name;
        /// <summary>The outside diameter of the bare pipe, mm.</summary>
        public double OD;
        /// <summary>The measured diameter less the nominal one, mm (with the insulation counted, when there is one).</summary>
        public double Off;
        /// <summary>The thickness of the insulation that explains the measure, mm; 0 for a bare pipe.</summary>
        public double Insulation;
        /// <summary>The measure fits no bare size: the line is probably insulated, and the sizes given are guesses.</summary>
        public bool Insulated;
        /// <summary>The other sizes that explain the measure as well, each with its insulation.</summary>
        public List<PipeMatch> Others = new List<PipeMatch>();

        public string Text()
        {
            var inv = CultureInfo.InvariantCulture;
            return Insulation > 0 ? Name + " with " + Insulation.ToString("0", inv) + " mm of insulation" : Name;
        }
    }

    /// <summary>A line followed through its bends: its straight runs, and the corners of its centre line.</summary>
    public class LineFit
    {
        public List<CylinderFit> Runs = new List<CylinderFit>();
        /// <summary>The centre line: the first end, the corner of each bend and the last end.</summary>
        public List<double[]> Path = new List<double[]>();
        public double Radius;
        /// <summary>The length along the centre line, the bends taken as sharp corners.</summary>
        public double Length
        {
            get
            {
                var sum = 0.0;
                for (var i = 1; i < Path.Count; i++) sum += CloudFit.Distance(Path[i - 1], Path[i]);
                return sum;
            }
        }
    }

    /// <summary>
    /// Fits planes, spheres and cylinders to the points round a place the user clicked, and follows
    /// a pipe through its bends. The coordinates are those of <see cref="CloudQuery"/>. A fit
    /// starts from the points near the click and widens until it holds the whole section of the
    /// shape, so the same click measures a 2" line and a 30 m tank.
    /// </summary>
    public static class CloudFit
    {
        /// <summary>How far a point may lie from a shape and still belong to it: the noise of a scanner, and a part of the radius for a large shell that is not quite round.</summary>
        public static double Tolerance(double radius) => Math.Max(0.006, 0.012 * radius);

        public static double Distance(double[] a, double[] b)
        {
            double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2];
            return Math.Sqrt(x * x + y * y + z * z);
        }

        // ---- nominal sizes ----

        static readonly string[] NpsNames = { "1/2\"", "3/4\"", "1\"", "1 1/4\"", "1 1/2\"", "2\"", "2 1/2\"", "3\"", "3 1/2\"", "4\"", "5\"", "6\"", "8\"", "10\"", "12\"", "14\"", "16\"", "18\"", "20\"", "22\"", "24\"", "26\"", "28\"", "30\"", "32\"", "34\"", "36\"", "40\"", "42\"", "48\"" };
        static readonly double[] NpsOD = { 21.3, 26.7, 33.4, 42.2, 48.3, 60.3, 73.0, 88.9, 101.6, 114.3, 141.3, 168.3, 219.1, 273.1, 323.9, 355.6, 406.4, 457, 508, 559, 610, 660, 711, 762, 813, 864, 914, 1016, 1067, 1219 };
        static readonly double[] InsulationThickness = { 25, 40, 50, 65, 80, 100 };

        /// <summary>
        /// The nominal size of a pipe from its measured outside diameter (mm). When the measure is
        /// within 3 mm or 2 % of a size, that is the size. Otherwise the line is taken as
        /// insulated: the answer is the size and the usual insulation thickness that come closest,
        /// with the other pairs that explain the measure, and the user says which one it is.
        /// </summary>
        public static PipeMatch Nominal(double diameter)
        {
            var best = 0;
            for (var i = 1; i < NpsOD.Length; i++) if (Math.Abs(NpsOD[i] - diameter) < Math.Abs(NpsOD[best] - diameter)) best = i;
            var off = diameter - NpsOD[best];
            if (Math.Abs(off) <= Math.Max(3, 0.02 * NpsOD[best]))
                return new PipeMatch { Name = NpsNames[best], OD = NpsOD[best], Off = off };
            var guesses = new List<PipeMatch>();
            for (var i = 0; i < NpsOD.Length; i++)
                foreach (var t in InsulationThickness)
                {
                    var d = diameter - (NpsOD[i] + 2 * t);
                    if (Math.Abs(d) <= Math.Max(4, 0.02 * diameter))
                        guesses.Add(new PipeMatch { Name = NpsNames[i], OD = NpsOD[i], Off = d, Insulation = t, Insulated = true });
                }
            if (guesses.Count == 0)
                return new PipeMatch { Name = NpsNames[best], OD = NpsOD[best], Off = off, Insulated = diameter > NpsOD[0] + 40 };
            // a fit is good to a couple of millimetres: the guesses that are as close as that
            // come with the thinner insulation first
            guesses = guesses.OrderBy(g => Math.Floor(Math.Abs(g.Off) / 2)).ThenBy(g => g.Insulation).ToList();
            var first = guesses[0];
            first.Others = guesses.Skip(1).Take(4).ToList();
            return first;
        }

        /// <summary>The nominal size whose bare pipe is nearest to a diameter (mm).</summary>
        public static string Nearest(double diameter)
        {
            var best = 0;
            for (var i = 1; i < NpsOD.Length; i++) if (Math.Abs(NpsOD[i] - diameter) < Math.Abs(NpsOD[best] - diameter)) best = i;
            return NpsNames[best];
        }

        // ---- small linear algebra ----

        /// <summary>The eigenvalues (smallest first) and eigenvectors (in the columns) of a symmetric 3 x 3 matrix, by Jacobi turns.</summary>
        internal static void Eigen(double[,] m, double[] values, double[,] vectors)
        {
            var a = (double[,])m.Clone();
            var v = new double[3, 3];
            v[0, 0] = v[1, 1] = v[2, 2] = 1;
            for (var sweep = 0; sweep < 60; sweep++)
            {
                var offDiagonal = Math.Abs(a[0, 1]) + Math.Abs(a[0, 2]) + Math.Abs(a[1, 2]);
                if (offDiagonal < 1e-300) break;
                for (var p = 0; p < 2; p++)
                    for (var q = p + 1; q < 3; q++)
                    {
                        if (Math.Abs(a[p, q]) < 1e-300) continue;
                        var theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                        var t = (theta >= 0 ? 1 : -1) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                        var c = 1 / Math.Sqrt(t * t + 1);
                        var s = t * c;
                        for (var k = 0; k < 3; k++)
                        {
                            double akp = a[k, p], akq = a[k, q];
                            a[k, p] = c * akp - s * akq;
                            a[k, q] = s * akp + c * akq;
                        }
                        for (var k = 0; k < 3; k++)
                        {
                            double apk = a[p, k], aqk = a[q, k];
                            a[p, k] = c * apk - s * aqk;
                            a[q, k] = s * apk + c * aqk;
                        }
                        for (var k = 0; k < 3; k++)
                        {
                            double vkp = v[k, p], vkq = v[k, q];
                            v[k, p] = c * vkp - s * vkq;
                            v[k, q] = s * vkp + c * vkq;
                        }
                    }
            }
            var order = new[] { 0, 1, 2 };
            Array.Sort(order, (i, j) => a[i, i].CompareTo(a[j, j]));
            for (var i = 0; i < 3; i++)
            {
                values[i] = a[order[i], order[i]];
                for (var k = 0; k < 3; k++) vectors[k, i] = v[k, order[i]];
            }
        }

        /// <summary>Solves a small system by elimination with pivoting; false when it has no single answer.</summary>
        internal static bool Solve(double[,] a, double[] b, int n)
        {
            for (var c = 0; c < n; c++)
            {
                var p = c;
                for (var r = c + 1; r < n; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[p, c])) p = r;
                if (Math.Abs(a[p, c]) < 1e-14) return false;
                if (p != c)
                {
                    for (var k = 0; k < n; k++) { var s = a[c, k]; a[c, k] = a[p, k]; a[p, k] = s; }
                    var sb = b[c]; b[c] = b[p]; b[p] = sb;
                }
                for (var r = c + 1; r < n; r++)
                {
                    var f = a[r, c] / a[c, c];
                    if (f == 0) continue;
                    for (var k = c; k < n; k++) a[r, k] -= f * a[c, k];
                    b[r] -= f * b[c];
                }
            }
            for (var r = n - 1; r >= 0; r--)
            {
                var s = b[r];
                for (var k = r + 1; k < n; k++) s -= a[r, k] * b[k];
                b[r] = s / a[r, r];
            }
            return true;
        }

        static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double[] Unit(double[] a)
        {
            var l = Math.Sqrt(Dot(a, a));
            return l > 0 ? new[] { a[0] / l, a[1] / l, a[2] / l } : null;
        }

        /// <summary>Two directions across a direction, the three at right angles.</summary>
        static void Across(double[] u, out double[] e1, out double[] e2)
        {
            var other = Math.Abs(u[2]) < 0.9 ? new[] { 0.0, 0, 1 } : new[] { 1.0, 0, 0 };
            e1 = Unit(Cross(u, other));
            e2 = Cross(u, e1);
        }

        // ---- plane ----

        /// <summary>The plane through a set of points (x, y, z after each other) by least squares; null for fewer than three.</summary>
        public static PlaneFit Plane(List<double> p)
        {
            var n = p.Count / 3;
            if (n < 3) return null;
            double cx = 0, cy = 0, cz = 0;
            for (var i = 0; i < p.Count; i += 3) { cx += p[i]; cy += p[i + 1]; cz += p[i + 2]; }
            cx /= n; cy /= n; cz /= n;
            var m = new double[3, 3];
            for (var i = 0; i < p.Count; i += 3)
            {
                double x = p[i] - cx, y = p[i + 1] - cy, z = p[i + 2] - cz;
                m[0, 0] += x * x; m[0, 1] += x * y; m[0, 2] += x * z; m[1, 1] += y * y; m[1, 2] += y * z; m[2, 2] += z * z;
            }
            m[1, 0] = m[0, 1]; m[2, 0] = m[0, 2]; m[2, 1] = m[1, 2];
            var w = new double[3];
            var v = new double[3, 3];
            Eigen(m, w, v);
            var normal = new[] { v[0, 0], v[1, 0], v[2, 0] };
            if (normal[2] < 0) { normal[0] = -normal[0]; normal[1] = -normal[1]; normal[2] = -normal[2]; }
            return new PlaneFit { Point = new[] { cx, cy, cz }, Normal = normal, Rms = Math.Sqrt(Math.Max(w[0], 0) / n), Count = n };
        }

        /// <summary>
        /// The plane round a clicked point: the points near it give a first plane, and the plane
        /// widens while the points keep to it (up to 4 m from the click), so a floor or a wall is
        /// measured over a wide patch and a small plate over itself.
        /// </summary>
        public static PlaneFit Plane(CloudQuery q, double[] seed)
        {
            PlaneFit best = null;
            for (var reach = 0.15; reach <= 4.01; reach *= 2)
            {
                var pts = new List<double>();
                q.Sphere(seed, reach, reach / 40, pts);
                if (pts.Count < 30) continue;
                var fit = Plane(pts);
                if (fit == null) continue;
                // the points that keep to the plane, and the plane through them
                for (var pass = 0; pass < 2; pass++)
                {
                    var tol = Math.Max(0.006, 2.5 * fit.Rms);
                    var kept = new List<double>();
                    for (var i = 0; i < pts.Count; i += 3)
                    {
                        var d = (pts[i] - fit.Point[0]) * fit.Normal[0] + (pts[i + 1] - fit.Point[1]) * fit.Normal[1] + (pts[i + 2] - fit.Point[2]) * fit.Normal[2];
                        if (Math.Abs(d) <= tol) { kept.Add(pts[i]); kept.Add(pts[i + 1]); kept.Add(pts[i + 2]); }
                    }
                    var again = kept.Count >= 30 ? Plane(kept) : null;
                    if (again == null) break;
                    fit = again;
                }
                // the plane has to pass by the click and hold most of what is near it
                var off = Math.Abs((seed[0] - fit.Point[0]) * fit.Normal[0] + (seed[1] - fit.Point[1]) * fit.Normal[1] + (seed[2] - fit.Point[2]) * fit.Normal[2]);
                if (off > 0.02 || fit.Rms > 0.01 || fit.Count * 3 < pts.Count * 0.5)
                {
                    if (best != null) break;
                    continue;
                }
                fit.Reach = reach;
                best = fit;
            }
            return best;
        }

        // ---- sphere ----

        /// <summary>The sphere through a set of points by least squares; null when they do not make one.</summary>
        public static SphereFit Sphere(List<double> p)
        {
            var n = p.Count / 3;
            if (n < 4) return null;
            double mx = 0, my = 0, mz = 0;
            for (var i = 0; i < p.Count; i += 3) { mx += p[i]; my += p[i + 1]; mz += p[i + 2]; }
            mx /= n; my /= n; mz /= n;
            // x2 + y2 + z2 = 2 a x + 2 b y + 2 c z + d, from the mean of the points
            var a = new double[4, 4];
            var b = new double[4];
            var row = new double[4];
            for (var i = 0; i < p.Count; i += 3)
            {
                double x = p[i] - mx, y = p[i + 1] - my, z = p[i + 2] - mz;
                row[0] = 2 * x; row[1] = 2 * y; row[2] = 2 * z; row[3] = 1;
                var rhs = x * x + y * y + z * z;
                for (var r = 0; r < 4; r++)
                {
                    for (var c = 0; c < 4; c++) a[r, c] += row[r] * row[c];
                    b[r] += row[r] * rhs;
                }
            }
            if (!Solve(a, b, 4)) return null;
            var r2 = b[3] + b[0] * b[0] + b[1] * b[1] + b[2] * b[2];
            if (!(r2 > 0)) return null;
            var fit = new SphereFit { Centre = new[] { b[0] + mx, b[1] + my, b[2] + mz }, Radius = Math.Sqrt(r2), Count = n };
            var sum = 0.0;
            for (var i = 0; i < p.Count; i += 3)
            {
                var d = Math.Sqrt((p[i] - fit.Centre[0]) * (p[i] - fit.Centre[0]) + (p[i + 1] - fit.Centre[1]) * (p[i + 1] - fit.Centre[1]) + (p[i + 2] - fit.Centre[2]) * (p[i + 2] - fit.Centre[2])) - fit.Radius;
                sum += d * d;
            }
            fit.Rms = Math.Sqrt(sum / n);
            return fit;
        }

        /// <summary>
        /// The sphere round a clicked point (a spherical tank, a head): the points near the click
        /// give a first sphere, and the search widens to the size it finds until the two agree.
        /// </summary>
        public static SphereFit Sphere(CloudQuery q, double[] seed)
        {
            SphereFit best = null;
            var reach = 0.3;
            for (var pass = 0; pass < 8 && reach < 80; pass++)
            {
                var pts = new List<double>();
                q.Sphere(seed, reach, reach / 40, pts);
                var fit = pts.Count >= 40 ? Sphere(pts) : null;
                if (fit == null) { reach *= 2; continue; }
                for (var again = 0; again < 3; again++)
                {
                    var tol = Tolerance(fit.Radius);
                    var kept = new List<double>();
                    for (var i = 0; i < pts.Count; i += 3)
                    {
                        var d = Math.Sqrt((pts[i] - fit.Centre[0]) * (pts[i] - fit.Centre[0]) + (pts[i + 1] - fit.Centre[1]) * (pts[i + 1] - fit.Centre[1]) + (pts[i + 2] - fit.Centre[2]) * (pts[i + 2] - fit.Centre[2])) - fit.Radius;
                        if (Math.Abs(d) <= tol) { kept.Add(pts[i]); kept.Add(pts[i + 1]); kept.Add(pts[i + 2]); }
                    }
                    var next = kept.Count >= 40 ? Sphere(kept) : null;
                    if (next == null) break;
                    fit = next;
                }
                var onIt = Math.Abs(Distance(seed, fit.Centre) - fit.Radius) <= 2 * Tolerance(fit.Radius) + 0.01;
                if (onIt && fit.Rms <= Tolerance(fit.Radius)) best = fit;
                // the search holds a good part of the sphere once it reaches past its centre
                if (best != null && reach >= 1.2 * fit.Radius) break;
                var wanted = 1.5 * fit.Radius;
                reach = wanted > reach * 1.3 ? Math.Min(wanted, reach * 4) : reach * 1.6;
            }
            if (best == null) return null;
            // On a sphere, what lies round the click is on it. A sphere laid on a patch of a shell
            // or of a wall leaves most of it within a short way.
            var near = new List<double>();
            q.Sphere(seed, 0.5 * best.Radius, best.Radius / 60, near);
            var tolerance = Tolerance(best.Radius);
            var onIt2 = 0;
            for (var i = 0; i < near.Count; i += 3)
            {
                var d = Math.Sqrt((near[i] - best.Centre[0]) * (near[i] - best.Centre[0]) + (near[i + 1] - best.Centre[1]) * (near[i + 1] - best.Centre[1]) + (near[i + 2] - best.Centre[2]) * (near[i + 2] - best.Centre[2])) - best.Radius;
                if (Math.Abs(d) <= tolerance) onIt2++;
            }
            return near.Count >= 120 && onIt2 * 3 >= 0.7 * near.Count ? best : null;
        }

        // ---- cylinder ----

        /// <summary>The normals of some of the points of a set, each from the points near it; the point nearest the seed comes first.</summary>
        static void Normals(List<double> p, double[] seed, double near, int most, List<int> which, List<double[]> normals)
        {
            var n = p.Count / 3;
            var cells = new Dictionary<long, List<int>>();
            Func<double, long> cell = v => (long)Math.Floor(v / near) & 0x1FFFFF;
            for (var i = 0; i < n; i++)
            {
                var key = cell(p[3 * i]) | cell(p[3 * i + 1]) << 21 | cell(p[3 * i + 2]) << 42;
                List<int> list;
                if (!cells.TryGetValue(key, out list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
            var first = 0;
            var firstD = double.MaxValue;
            for (var i = 0; i < n; i++)
            {
                double x = p[3 * i] - seed[0], y = p[3 * i + 1] - seed[1], z = p[3 * i + 2] - seed[2];
                var d = x * x + y * y + z * z;
                if (d < firstD) { firstD = d; first = i; }
            }
            var step = Math.Max(1, n / most);
            var m = new double[3, 3];
            var w = new double[3];
            var v3 = new double[3, 3];
            for (var s = -1; s * step < n; s++)
            {
                var i = s < 0 ? first : s * step;
                double px = p[3 * i], py = p[3 * i + 1], pz = p[3 * i + 2];
                double cx = 0, cy = 0, cz = 0;
                var count = 0;
                Array.Clear(m, 0, 9);
                long ix = (long)Math.Floor(px / near), iy = (long)Math.Floor(py / near), iz = (long)Math.Floor(pz / near);
                // two passes over the cells round the point: the mean, then the spread
                for (var pass = 0; pass < 2; pass++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                        for (var dy = -1; dy <= 1; dy++)
                            for (var dz = -1; dz <= 1; dz++)
                            {
                                var key = ((ix + dx) & 0x1FFFFF) | ((iy + dy) & 0x1FFFFF) << 21 | ((iz + dz) & 0x1FFFFF) << 42;
                                List<int> list;
                                if (!cells.TryGetValue(key, out list)) continue;
                                foreach (var k in list)
                                {
                                    double x = p[3 * k] - px, y = p[3 * k + 1] - py, z = p[3 * k + 2] - pz;
                                    if (x * x + y * y + z * z > near * near) continue;
                                    if (pass == 0) { cx += x; cy += y; cz += z; count++; }
                                    else
                                    {
                                        x -= cx; y -= cy; z -= cz;
                                        m[0, 0] += x * x; m[0, 1] += x * y; m[0, 2] += x * z; m[1, 1] += y * y; m[1, 2] += y * z; m[2, 2] += z * z;
                                    }
                                }
                            }
                    if (pass == 0)
                    {
                        if (count < 6) break;
                        cx /= count; cy /= count; cz /= count;
                    }
                }
                if (count < 6) continue;
                m[1, 0] = m[0, 1]; m[2, 0] = m[0, 2]; m[2, 1] = m[1, 2];
                Eigen(m, w, v3);
                // a patch of a surface is thin one way and wide the two others
                if (!(w[1] > 0) || w[0] > 0.2 * w[1]) continue;
                which.Add(i);
                normals.Add(new[] { v3[0, 0], v3[1, 0], v3[2, 0] });
            }
        }

        /// <summary>
        /// A first cylinder through the seed from a set of points: the axis is the direction most
        /// normals are across (tried from pairs of normals, the seed's among them), and the circle
        /// is the one through the seed that most points lie on, so the neighbours of the pipe (the
        /// ground, other lines of the rack) do not pull it.
        /// </summary>
        static bool Start(List<double> p, double[] seed, double near, double expected, out double[] axis, out double[] centre, out double radius)
        {
            axis = centre = null;
            radius = 0;
            var which = new List<int>();
            var normals = new List<double[]>();
            Normals(p, seed, near, 700, which, normals);
            if (normals.Count < 12 || which.Count == 0) return false;
            // the seed's own normal is the first one when the seed's patch gave one
            var seedIndex = which[0];
            var seedPoint = new[] { p[3 * seedIndex], p[3 * seedIndex + 1], p[3 * seedIndex + 2] };
            if (Distance(seedPoint, seed) > 2 * near) return false;
            var n0 = normals[0];
            var rnd = new Random(12345);
            double[] bestAxis = null;
            var bestScore = -1;
            for (var t = 0; t < 300; t++)
            {
                var a = t % 2 == 0 ? n0 : normals[rnd.Next(normals.Count)];
                var b = normals[rnd.Next(normals.Count)];
                var u = Unit(Cross(a, b));
                if (u == null || Math.Sqrt(Dot(Cross(a, b), Cross(a, b))) < 0.2) continue;
                if (Math.Abs(Dot(u, n0)) > 0.12) continue;
                var score = 0;
                foreach (var nn in normals) if (Math.Abs(Dot(nn, u)) < 0.1) score++;
                if (score > bestScore) { bestScore = score; bestAxis = u; }
            }
            if (bestAxis == null || bestScore < 10) return false;
            // the axis again, from the normals that agree with it: the direction they are least along
            var m = new double[3, 3];
            foreach (var nn in normals)
            {
                if (Math.Abs(Dot(nn, bestAxis)) >= 0.15) continue;
                for (var r = 0; r < 3; r++) for (var c = 0; c < 3; c++) m[r, c] += nn[r] * nn[c];
            }
            var w = new double[3];
            var v = new double[3, 3];
            Eigen(m, w, v);
            axis = new[] { v[0, 0], v[1, 0], v[2, 0] };
            if (Math.Abs(Dot(axis, bestAxis)) < 0.9) axis = bestAxis;

            // across the axis the cylinder is a circle through the seed, its centre on the seed's normal
            double[] e1, e2;
            Across(axis, out e1, out e2);
            Func<double[], double[]> flat = x => new[] { (x[0] - seedPoint[0]) * e1[0] + (x[1] - seedPoint[1]) * e1[1] + (x[2] - seedPoint[2]) * e1[2], (x[0] - seedPoint[0]) * e2[0] + (x[1] - seedPoint[1]) * e2[1] + (x[2] - seedPoint[2]) * e2[2] };
            var s0 = new[] { Dot(n0, e1), Dot(n0, e2) };
            var sl = Math.Sqrt(s0[0] * s0[0] + s0[1] * s0[1]);
            if (sl < 0.5) return false;
            s0[0] /= sl; s0[1] /= sl;
            var count = p.Count / 3;
            var sample = Math.Max(1, count / 4000);
            var px = new List<double>();
            var py = new List<double>();
            for (var i = 0; i < count; i += sample)
            {
                var f = flat(new[] { p[3 * i], p[3 * i + 1], p[3 * i + 2] });
                px.Add(f[0]); py.Add(f[1]);
            }
            var bestR = 0.0;
            var bestSign = 0.0;
            var bestOn = -1;
            for (var k = 1; k < which.Count; k++)
            {
                var nk = normals[k];
                if (Math.Abs(Dot(nk, axis)) > 0.15) continue;
                var i = which[k];
                var f = flat(new[] { p[3 * i], p[3 * i + 1], p[3 * i + 2] });
                // the point of the seed's normal that is as far from the seed as from this point
                var along = f[0] * s0[0] + f[1] * s0[1];
                if (Math.Abs(along) < 1e-6) continue;
                var r = (f[0] * f[0] + f[1] * f[1]) / (2 * along);
                var ar = Math.Abs(r);
                if (ar < 0.008 || ar > 60) continue;
                if (expected > 0 && Math.Abs(ar - expected) > 0.25 * expected) continue;
                // this point's normal has to point at that centre as well
                var toCentre = new[] { r * s0[0] - f[0], r * s0[1] - f[1] };
                var tl = Math.Sqrt(toCentre[0] * toCentre[0] + toCentre[1] * toCentre[1]);
                var nf = new[] { Dot(nk, e1), Dot(nk, e2) };
                if (tl > 0 && Math.Abs(nf[0] * toCentre[0] + nf[1] * toCentre[1]) / tl < 0.9) continue;
                var tol = Tolerance(ar);
                double ccx = r * s0[0], ccy = r * s0[1];
                var on = 0;
                for (var j = 0; j < px.Count; j++)
                {
                    double x = px[j] - ccx, y = py[j] - ccy;
                    if (Math.Abs(Math.Sqrt(x * x + y * y) - ar) <= tol) on++;
                }
                if (on > bestOn) { bestOn = on; bestR = ar; bestSign = r; }
            }
            if (bestOn < 20) return false;
            radius = bestR;
            centre = new[] { seedPoint[0] + bestSign * (s0[0] * e1[0] + s0[1] * e2[0]), seedPoint[1] + bestSign * (s0[0] * e1[1] + s0[1] * e2[1]), seedPoint[2] + bestSign * (s0[0] * e1[2] + s0[1] * e2[2]) };
            return true;
        }

        /// <summary>The points of a set that lie on a cylinder, within its tolerance.</summary>
        static List<double> On(List<double> p, double[] axis, double[] centre, double radius, double tol)
        {
            var kept = new List<double>();
            for (var i = 0; i < p.Count; i += 3)
            {
                double x = p[i] - centre[0], y = p[i + 1] - centre[1], z = p[i + 2] - centre[2];
                var t = x * axis[0] + y * axis[1] + z * axis[2];
                var d = Math.Sqrt(Math.Max(x * x + y * y + z * z - t * t, 0));
                if (Math.Abs(d - radius) <= tol) { kept.Add(p[i]); kept.Add(p[i + 1]); kept.Add(p[i + 2]); }
            }
            return kept;
        }

        static double Residuals(List<double> p, int step, double[] axis, double[] centre, double radius, double[] into)
        {
            var sum = 0.0;
            var k = 0;
            for (var i = 0; i < p.Count; i += 3 * step, k++)
            {
                double x = p[i] - centre[0], y = p[i + 1] - centre[1], z = p[i + 2] - centre[2];
                var t = x * axis[0] + y * axis[1] + z * axis[2];
                var d = Math.Sqrt(Math.Max(x * x + y * y + z * z - t * t, 0)) - radius;
                if (into != null) into[k] = d;
                sum += d * d;
            }
            return sum;
        }

        /// <summary>
        /// Moves a cylinder to the least squares of the distances of the points from it (the turn of
        /// the axis two ways, the move of the axis two ways, the radius), by damped Gauss-Newton
        /// steps. With keepRadius the radius stays. Returns the root mean square distance.
        /// </summary>
        static double Refine(List<double> p, ref double[] axis, ref double[] centre, ref double radius, bool keepRadius = false)
        {
            var n = p.Count / 3;
            var step = Math.Max(1, n / 3000);
            var used = (n + step - 1) / step;
            var np = keepRadius ? 4 : 5;
            var r0 = new double[used];
            var r1 = new double[used];
            var jac = new double[np][];
            for (var k = 0; k < np; k++) jac[k] = new double[used];
            var cost = Residuals(p, step, axis, centre, radius, r0);
            var damping = 1e-3;
            for (var iter = 0; iter < 25; iter++)
            {
                double[] e1, e2;
                Across(axis, out e1, out e2);
                var h = new[] { 1e-5, 1e-5, 1e-6 * Math.Max(radius, 0.01) + 1e-7, 1e-6 * Math.Max(radius, 0.01) + 1e-7, 1e-6 * Math.Max(radius, 0.01) + 1e-7 };
                for (var k = 0; k < np; k++)
                {
                    double[] ax, c;
                    double rad;
                    Step(axis, centre, radius, e1, e2, k, h[k], out ax, out c, out rad);
                    Residuals(p, step, ax, c, rad, r1);
                    for (var i = 0; i < used; i++) jac[k][i] = (r1[i] - r0[i]) / h[k];
                }
                var a = new double[np, np];
                var g = new double[np];
                for (var r = 0; r < np; r++)
                {
                    for (var c = r; c < np; c++)
                    {
                        var s = 0.0;
                        for (var i = 0; i < used; i++) s += jac[r][i] * jac[c][i];
                        a[r, c] = a[c, r] = s;
                    }
                    var sg = 0.0;
                    for (var i = 0; i < used; i++) sg += jac[r][i] * r0[i];
                    g[r] = -sg;
                }
                var moved = false;
                for (var tries = 0; tries < 8; tries++)
                {
                    var m = (double[,])a.Clone();
                    var d = (double[])g.Clone();
                    for (var k = 0; k < np; k++) m[k, k] *= 1 + damping;
                    if (!Solve(m, d, np)) { damping *= 10; continue; }
                    var ax = axis;
                    var c = centre;
                    var rad = radius;
                    for (var k = 0; k < np; k++)
                    {
                        double[] ax2, c2;
                        double rad2;
                        Step(ax, c, rad, e1, e2, k, d[k], out ax2, out c2, out rad2);
                        ax = ax2; c = c2; rad = rad2;
                    }
                    if (!(rad > 0)) { damping *= 10; continue; }
                    var next = Residuals(p, step, ax, c, rad, r1);
                    if (next < cost)
                    {
                        var gain = (cost - next) / Math.Max(cost, 1e-300);
                        axis = ax; centre = c; radius = rad; cost = next;
                        var swap = r0; r0 = r1; r1 = swap;
                        damping = Math.Max(damping / 5, 1e-9);
                        moved = gain > 1e-10;
                        break;
                    }
                    damping *= 10;
                }
                if (!moved) break;
            }
            return Math.Sqrt(cost / Math.Max(used, 1));
        }

        /// <summary>One parameter of a cylinder moved by an amount: 0 and 1 turn the axis, 2 and 3 move it, 4 is the radius.</summary>
        static void Step(double[] axis, double[] centre, double radius, double[] e1, double[] e2, int k, double by, out double[] ax, out double[] c, out double rad)
        {
            ax = axis; c = centre; rad = radius;
            if (k == 0) ax = Unit(new[] { axis[0] + by * e1[0], axis[1] + by * e1[1], axis[2] + by * e1[2] });
            else if (k == 1) ax = Unit(new[] { axis[0] + by * e2[0], axis[1] + by * e2[1], axis[2] + by * e2[2] });
            else if (k == 2) c = new[] { centre[0] + by * e1[0], centre[1] + by * e1[1], centre[2] + by * e1[2] };
            else if (k == 3) c = new[] { centre[0] + by * e2[0], centre[1] + by * e2[1], centre[2] + by * e2[2] };
            else rad = radius + by;
        }

        /// <summary>
        /// How far the points of a cylinder bend away from the flat: the rise of the arc they
        /// cover to each side of the seed. The radius of a fit is only known when this is well
        /// above the noise.
        /// </summary>
        static double Bend(List<double> on, double[] axis, double[] centre, double radius, double[] seed)
        {
            double[] e1, e2;
            Across(axis, out e1, out e2);
            double sx = seed[0] - centre[0], sy = seed[1] - centre[1], sz = seed[2] - centre[2];
            var seedAngle = Math.Atan2(sx * e2[0] + sy * e2[1] + sz * e2[2], sx * e1[0] + sy * e1[1] + sz * e1[2]);
            var angles = new List<double>();
            var step = Math.Max(1, on.Count / 3 / 2000);
            for (var i = 0; i < on.Count; i += 3 * step)
            {
                double x = on[i] - centre[0], y = on[i + 1] - centre[1], z = on[i + 2] - centre[2];
                var a = Math.Atan2(x * e2[0] + y * e2[1] + z * e2[2], x * e1[0] + y * e1[1] + z * e1[2]) - seedAngle;
                while (a > Math.PI) a -= 2 * Math.PI;
                while (a < -Math.PI) a += 2 * Math.PI;
                angles.Add(Math.Abs(a));
            }
            if (angles.Count == 0) return 0;
            angles.Sort();
            var half = Math.Min(angles[(int)(0.9 * (angles.Count - 1))], Math.PI / 2);
            return radius * (1 - Math.Cos(half));
        }

        /// <summary>The ends of a cylinder along its axis as far as its points go, its angular coverage and the count.</summary>
        static CylinderFit Finish(List<double> on, double[] axis, double[] centre, double radius, double rms)
        {
            double[] e1, e2;
            Across(axis, out e1, out e2);
            double lo = double.MaxValue, hi = double.MinValue;
            var bins = new bool[36];
            for (var i = 0; i < on.Count; i += 3)
            {
                double x = on[i] - centre[0], y = on[i + 1] - centre[1], z = on[i + 2] - centre[2];
                var t = x * axis[0] + y * axis[1] + z * axis[2];
                if (t < lo) lo = t;
                if (t > hi) hi = t;
                var angle = Math.Atan2(x * e2[0] + y * e2[1] + z * e2[2], x * e1[0] + y * e1[1] + z * e1[2]);
                bins[(int)Math.Min(35, Math.Floor((angle + Math.PI) / (2 * Math.PI) * 36))] = true;
            }
            return new CylinderFit
            {
                A = new[] { centre[0] + lo * axis[0], centre[1] + lo * axis[1], centre[2] + lo * axis[2] },
                B = new[] { centre[0] + hi * axis[0], centre[1] + hi * axis[1], centre[2] + hi * axis[2] },
                Radius = radius, Rms = rms, Count = on.Count / 3, Coverage = bins.Count(b => b) / 36.0
            };
        }

        /// <summary>
        /// The cylinder round a clicked point of a pipe or of a shell. The points near the click give
        /// a first cylinder; the search widens to its size until it holds the whole section; then the
        /// cylinder grows along its axis, a stretch at a time, while the points go on, and is fitted
        /// once more to all of them. expected, when given, is the radius it should have (a line that
        /// is being followed), within a quarter. skip, when given, says which points are left out
        /// (the extraction leaves out the ground and the walls it has found, which a low pipe would
        /// otherwise be fitted together with). Null when the click is not on a cylinder.
        /// </summary>
        public static CylinderFit Cylinder(CloudQuery q, double[] seed, double expected = 0, Func<double, double, double, bool> skip = null)
        {
            double[] axis = null, centre = null;
            var radius = 0.0;
            var reach = expected > 0 ? Math.Max(3 * expected, 0.1) : 0.12;
            var found = false;
            for (var pass = 0; pass < 9 && reach < 60; pass++)
            {
                var pts = new List<double>();
                var spacing = reach / 45;
                q.Sphere(seed, reach, spacing, pts);
                Drop(pts, skip);
                double[] ax, c;
                double r;
                if (pts.Count < 60 || !Start(pts, seed, Math.Max(3.2 * spacing, 0.012), expected, out ax, out c, out r)) { reach *= 1.8; continue; }
                var on = On(pts, ax, c, r, 1.5 * Tolerance(r));
                if (on.Count < 60) { reach *= 1.8; continue; }
                var rms = Refine(on, ref ax, ref c, ref r);
                on = On(pts, ax, c, r, Tolerance(r));
                if (on.Count < 60 || rms > Tolerance(r)) { reach *= 1.8; continue; }
                // a patch that is flat within the noise fits any large radius: look wider
                if (Bend(on, ax, c, r, seed) < Math.Max(0.004, 3 * rms)) { reach *= 1.8; continue; }
                if (expected > 0 && Math.Abs(r - expected) > 0.25 * expected) { reach *= 1.8; continue; }
                axis = ax; centre = c; radius = r;
                found = true;
                // the search holds the whole section once it reaches well past the far side of the cylinder
                if (reach >= 2.4 * r) break;
                reach = Math.Min(Math.Max(2.6 * r, reach * 1.5), reach * 5);
            }
            if (!found) return null;
            return Grow(q, seed, axis, centre, radius, skip);
        }

        /// <summary>Takes out of a list of points (x, y, z in a row) those that are to be left out.</summary>
        static void Drop(List<double> p, Func<double, double, double, bool> skip)
        {
            if (skip == null) return;
            var n = 0;
            for (var i = 0; i + 2 < p.Count; i += 3)
            {
                if (skip(p[i], p[i + 1], p[i + 2])) continue;
                p[n] = p[i]; p[n + 1] = p[i + 1]; p[n + 2] = p[i + 2];
                n += 3;
            }
            p.RemoveRange(n, p.Count - n);
        }

        /// <summary>
        /// How much of the way round a cylinder a set of points covers, in 36ths. The points of a
        /// stretch of a pipe cover an arc (60 degrees at least is asked for); those of a plane that
        /// the cylinder cuts through or touches (the ground under it) lie at one or two places
        /// round it.
        /// </summary>
        static int Arc(List<double> p, double[] axis, double[] centre)
        {
            double[] e1, e2;
            Across(axis, out e1, out e2);
            var bins = new bool[36];
            var n = 0;
            for (var i = 0; i < p.Count; i += 3)
            {
                double x = p[i] - centre[0], y = p[i + 1] - centre[1], z = p[i + 2] - centre[2];
                var angle = Math.Atan2(x * e2[0] + y * e2[1] + z * e2[2], x * e1[0] + y * e1[1] + z * e1[2]);
                var k = (int)Math.Min(35, Math.Floor((angle + Math.PI) / (2 * Math.PI) * 36));
                if (!bins[k]) { bins[k] = true; n++; }
            }
            return n;
        }

        /// <summary>
        /// Grows a cylinder along its axis from the place of the seed, a stretch at a time both ways,
        /// while each stretch has points on the cylinder, and fits it to the points of all the
        /// stretches.
        /// </summary>
        static CylinderFit Grow(CloudQuery q, double[] seed, double[] axis, double[] centre, double radius, Func<double, double, double, bool> skip = null)
        {
            var tol = Tolerance(radius);
            var spacing = Math.Min(Math.Max(radius / 20, 0.004), 0.12);
            var stretch = Math.Max(3 * radius, 0.3);
            // the place on the axis beside the seed
            var ts = (seed[0] - centre[0]) * axis[0] + (seed[1] - centre[1]) * axis[1] + (seed[2] - centre[2]) * axis[2];
            var mid = new[] { centre[0] + ts * axis[0], centre[1] + ts * axis[1], centre[2] + ts * axis[2] };
            var all = new List<double>();
            Func<double, double, List<double>> take = (from, to) =>
            {
                var a = new[] { mid[0] + from * axis[0], mid[1] + from * axis[1], mid[2] + from * axis[2] };
                var b = new[] { mid[0] + to * axis[0], mid[1] + to * axis[1], mid[2] + to * axis[2] };
                var got = new List<double>();
                q.Tube(a, b, Math.Max(radius - 2 * tol, 0), radius + 2 * tol, spacing, got);
                Drop(got, skip);
                return On(got, axis, mid, radius, 1.5 * tol);
            };
            var first = take(-stretch / 2, stretch / 2);
            if (first.Count < 60 || Arc(first, axis, mid) < 6) return null;
            // The axis is walked in bins a few points wide. A bin without points is a gap; the
            // cylinder goes on past a gap (a pipe that crosses in front, a platform) only when
            // what comes after is as long as the gap, so the ring a shell draws on the ground
            // below it, or a flange further on, does not lengthen it.
            var density = Math.Sqrt(Math.PI * radius * stretch / (first.Count / 3));
            var bin = Math.Max(Math.Max(radius / 8, 0.01), 5 * density);
            var bins = (int)Math.Ceiling(stretch / bin);
            stretch = bins * bin;
            // two points make a bin count: a long line gets sparse away from the scanner
            const int least = 2;
            var gapMost = Math.Max(Math.Min(Math.Max(2.5 * radius, 0.1), 1.5), 3 * bin);
            var lists = new List<double>[bins];
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? 1.0 : -1.0;
                int gap = 0, run = 0;
                var held = new List<double>();
                var stop = false;
                for (var steps = 0; steps < 2000 && !stop; steps++)
                {
                    var from = steps * stretch;
                    var got = side == 0 ? take(from, from + stretch) : take(-from - stretch, -from);
                    // a stretch whose points lie at one or two places round the cylinder is not pipe
                    if (got.Count > 0 && Arc(got, axis, mid) < 6) got.Clear();
                    Array.Clear(lists, 0, bins);
                    for (var i = 0; i < got.Count; i += 3)
                    {
                        var t = sign * ((got[i] - mid[0]) * axis[0] + (got[i + 1] - mid[1]) * axis[1] + (got[i + 2] - mid[2]) * axis[2]);
                        var k = Math.Min(bins - 1, Math.Max(0, (int)((t - from) / bin)));
                        if (lists[k] == null) lists[k] = new List<double>();
                        lists[k].Add(got[i]); lists[k].Add(got[i + 1]); lists[k].Add(got[i + 2]);
                    }
                    for (var k = 0; k < bins; k++)
                    {
                        var occupied = lists[k] != null && lists[k].Count / 3 >= least;
                        if (gap == 0)
                        {
                            if (occupied) all.AddRange(lists[k]); else gap = 1;
                        }
                        else if (occupied)
                        {
                            run++;
                            held.AddRange(lists[k]);
                            if (run >= Math.Max(4, gap))
                            {
                                all.AddRange(held);
                                held.Clear();
                                gap = run = 0;
                            }
                        }
                        else
                        {
                            if (run > 0 || (gap + 1) * bin > gapMost) { stop = true; break; }
                            gap++;
                        }
                    }
                    // a long cylinder leans away from a short first fit: fit it again as it grows
                    if (!stop && steps % 4 == 3 && all.Count >= 60)
                    {
                        var c2 = mid;
                        var ax2 = axis;
                        var r2 = radius;
                        var rmsNow = Refine(all, ref ax2, ref c2, ref r2);
                        if (rmsNow <= tol && Math.Abs(r2 - radius) < 0.1 * radius && Dot(ax2, axis) > 0.99)
                        {
                            // the axis moved: the place beside the seed again, so that the walk keeps its place
                            var shift = (mid[0] - c2[0]) * ax2[0] + (mid[1] - c2[1]) * ax2[1] + (mid[2] - c2[2]) * ax2[2];
                            mid = new[] { c2[0] + shift * ax2[0], c2[1] + shift * ax2[1], c2[2] + shift * ax2[2] };
                            axis = ax2; radius = r2;
                        }
                    }
                }
            }
            if (all.Count < 60) return null;
            var rms = Refine(all, ref axis, ref mid, ref radius);
            var on = On(all, axis, mid, radius, Tolerance(radius));
            if (on.Count < 20) return null;
            rms = Refine(on, ref axis, ref mid, ref radius);
            // the axis points up, or east, so that the same cylinder always reads the same way
            if (axis[2] < -0.5 || Math.Abs(axis[2]) <= 0.5 && (axis[0] < -0.5 || Math.Abs(axis[0]) <= 0.5 && axis[1] < 0))
                axis = new[] { -axis[0], -axis[1], -axis[2] };
            var fit = Finish(on, axis, mid, radius, rms);
            return Bend(on, axis, mid, radius, seed) >= Math.Max(0.004, 3 * rms) ? fit : null;
        }

        // ---- following a line ----

        /// <summary>
        /// Follows a pipe from a clicked point through its bends, both ways: past each end of a
        /// straight run it looks for the next run of the same diameter whose axis meets this one
        /// (a bend), or that goes on along it after a gap (a valve, a flange), until the points end.
        /// The centre line it returns has the corner of each bend.
        /// </summary>
        public static LineFit Follow(CloudQuery q, double[] seed, int mostRuns = 60)
        {
            var first = Cylinder(q, seed);
            if (first == null) return null;
            var line = new LineFit { Radius = first.Radius };
            line.Runs.Add(first);
            for (var side = 0; side < 2; side++)
            {
                var run = first;
                // the end we leave from, and the direction we leave it in
                var forward = side == 0;
                while (line.Runs.Count < mostRuns)
                {
                    var end = forward ? run.B : run.A;
                    var axis = run.Axis;
                    var dir = forward ? axis : new[] { -axis[0], -axis[1], -axis[2] };
                    var next = Next(q, run, end, dir, line.Radius, line.Runs);
                    if (next == null) break;
                    // the new run is walked away from the end it was reached at
                    var nearA = Distance(next.A, end) <= Distance(next.B, end);
                    if (side == 0) line.Runs.Add(next); else line.Runs.Insert(0, next);
                    run = next;
                    forward = nearA;
                }
            }
            // the centre line: the outer ends, and between two runs the place where their axes pass closest
            var runs = line.Runs;
            var ends = new List<double[][]>();
            foreach (var r in runs) ends.Add(new[] { r.A, r.B });
            // each run is turned so that it ends where the next one starts
            for (var i = 0; i + 1 < runs.Count; i++)
            {
                var a = ends[i];
                var b = ends[i + 1];
                var best = double.MaxValue;
                int ba = 1, bb = 0;
                for (var x = 0; x < 2; x++)
                    for (var y = 0; y < 2; y++)
                    {
                        var d = Distance(a[x], b[y]);
                        if (d < best) { best = d; ba = x; bb = y; }
                    }
                if (i == 0 && ba == 0) ends[i] = new[] { a[1], a[0] };
                if (bb == 1) ends[i + 1] = new[] { b[1], b[0] };
            }
            line.Path.Add(ends[0][0]);
            for (var i = 0; i + 1 < runs.Count; i++) line.Path.Add(Corner(ends[i][0], ends[i][1], ends[i + 1][0], ends[i + 1][1]));
            line.Path.Add(ends[ends.Count - 1][1]);
            line.Radius = runs.Select(r => r.Radius).OrderBy(r => r).ElementAt(runs.Count / 2);
            return line;
        }

        /// <summary>Where two axes pass closest: the middle of the shortest stretch between them, or the middle between the two ends for lines that run along each other.</summary>
        static double[] Corner(double[] a0, double[] a1, double[] b0, double[] b1)
        {
            var u = Unit(new[] { a1[0] - a0[0], a1[1] - a0[1], a1[2] - a0[2] });
            var v = Unit(new[] { b1[0] - b0[0], b1[1] - b0[1], b1[2] - b0[2] });
            var mid = new[] { (a1[0] + b0[0]) / 2, (a1[1] + b0[1]) / 2, (a1[2] + b0[2]) / 2 };
            if (u == null || v == null) return mid;
            var w = new[] { a1[0] - b0[0], a1[1] - b0[1], a1[2] - b0[2] };
            double b = Dot(u, v), d = Dot(u, w), e = Dot(v, w);
            var den = 1 - b * b;
            if (den < 0.03) return mid;
            double s = (b * e - d) / den, t = (e - b * d) / den;
            return new[] { (a1[0] + s * u[0] + b0[0] + t * v[0]) / 2, (a1[1] + s * u[1] + b0[1] + t * v[1]) / 2, (a1[2] + s * u[2] + b0[2] + t * v[2]) / 2 };
        }

        /// <summary>The run after the end of a run: the cylinder of the same size that starts near that end and is not one already found.</summary>
        static CylinderFit Next(CloudQuery q, CylinderFit run, double[] end, double[] dir, double radius, List<CylinderFit> have)
        {
            var tol = Tolerance(radius);
            // the points past the end, out to where a long-radius bend or a valve would let the next run start
            var reach = Math.Max(9 * radius, 0.45);
            var centre = new[] { end[0] + dir[0] * reach * 0.45, end[1] + dir[1] * reach * 0.45, end[2] + dir[2] * reach * 0.45 };
            var pts = new List<double>();
            q.Sphere(centre, reach, Math.Min(Math.Max(radius / 12, 0.004), 0.05), pts);
            // the candidates: points that are not on a run already found, tried from the nearest to the end
            var seeds = new List<KeyValuePair<double, int>>();
            for (var i = 0; i < pts.Count; i += 3)
            {
                var p = new[] { pts[i], pts[i + 1], pts[i + 2] };
                var d = Distance(p, end);
                if (d < 2.2 * radius) continue;
                var taken = false;
                foreach (var h in have) if (OnRun(h, p, 2 * tol + 0.01)) { taken = true; break; }
                if (!taken) seeds.Add(new KeyValuePair<double, int>(d, i));
            }
            seeds.Sort((a, b) => a.Key.CompareTo(b.Key));
            var tried = new List<double[]>();
            foreach (var s in seeds)
            {
                var p = new[] { pts[s.Value], pts[s.Value + 1], pts[s.Value + 2] };
                var close = false;
                foreach (var t in tried) if (Distance(t, p) < 2.5 * radius) { close = true; break; }
                if (close) continue;
                tried.Add(p);
                if (tried.Count > 14) break;
                var fit = Cylinder(q, p, radius);
                if (fit == null || Math.Abs(fit.Radius - radius) > Math.Max(0.004, 0.1 * radius)) continue;
                if (fit.Length < 3 * radius) continue;
                // not a run we have (found again from its other side)
                var mid = new[] { (fit.A[0] + fit.B[0]) / 2, (fit.A[1] + fit.B[1]) / 2, (fit.A[2] + fit.B[2]) / 2 };
                var same = false;
                foreach (var h in have) if (OnRun(h, mid, radius) && Math.Abs(Dot(h.Axis, fit.Axis)) > 0.97) { same = true; break; }
                if (same) continue;
                // it starts near the end, and its axis passes by the axis we came along
                var nearEnd = Math.Min(Distance(fit.A, end), Distance(fit.B, end));
                if (nearEnd > reach * 1.2) continue;
                if (AxisGap(end, dir, fit) > Math.Max(1.5 * radius, 0.05)) continue;
                return fit;
            }
            return null;
        }

        /// <summary>Whether a point lies on a run (on its surface or inside it, between its ends).</summary>
        static bool OnRun(CylinderFit run, double[] p, double slack)
        {
            var axis = run.Axis;
            double x = p[0] - run.A[0], y = p[1] - run.A[1], z = p[2] - run.A[2];
            var t = x * axis[0] + y * axis[1] + z * axis[2];
            if (t < -slack || t > run.Length + slack) return false;
            return Math.Sqrt(Math.Max(x * x + y * y + z * z - t * t, 0)) <= run.Radius + slack;
        }

        /// <summary>The shortest distance between the line we came along and the axis of a run.</summary>
        static double AxisGap(double[] end, double[] dir, CylinderFit fit)
        {
            var v = fit.Axis;
            var w = new[] { end[0] - fit.A[0], end[1] - fit.A[1], end[2] - fit.A[2] };
            var n = Cross(dir, v);
            var nl = Math.Sqrt(Dot(n, n));
            if (nl < 0.05)
            {
                // along each other: the distance of the end from the other axis
                var t = Dot(w, v);
                return Math.Sqrt(Math.Max(Dot(w, w) - t * t, 0));
            }
            return Math.Abs(Dot(w, n)) / nl;
        }
    }
}
