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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>What an extraction is run with.</summary>
    public class ExtractOptions
    {
        /// <summary>The distance between the points the extraction works on, metres.</summary>
        public double Voxel = 0.015;
        /// <summary>The most points it holds in memory; a larger cloud is read at a coarser level.</summary>
        public int MostPoints = 4000000;
        /// <summary>A cylinder up to this radius is a pipe, and a larger one is the shell of a vessel.</summary>
        public double PipeRadiusMax = 0.35;
        public Action<string, double> Progress;
        public CancellationToken Cancel = CancellationToken.None;
    }

    /// <summary>
    /// Finds the plant in a point cloud without a click: the ground, the large planes (walls and
    /// platforms), the cylinders and the spheres, the lines the pipes make and the bodies that are
    /// left. It works on the points of one level of the cache, thinned to a voxel, for the
    /// ground, the planes and the places to look at; each cylinder and sphere is then fitted on
    /// the cache at its full detail, as a click of the measuring tools is (see <see cref="CloudFit"/>).
    /// Everything is in the frame of the query: the file's, from the origin of the cache, in metres
    /// with Z up.
    /// </summary>
    public static class CloudExtract
    {
        internal const byte None = 0, Ground = 1, Plane = 2, Pipe = 3, Shell = 4, Ball = 5, Body = 6, Fitting = 7;

        // ---- vectors ----

        static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        static double[] Along(double[] a, double[] d, double t) => new[] { a[0] + t * d[0], a[1] + t * d[1], a[2] + t * d[2] };
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        static double Len(double[] a) => Math.Sqrt(Dot(a, a));
        static double[] Unit(double[] a)
        {
            var l = Len(a);
            return l < 1e-12 ? new[] { 0.0, 0, 1 } : new[] { a[0] / l, a[1] / l, a[2] / l };
        }

        /// <summary>Two unit vectors across a direction.</summary>
        internal static void Across(double[] n, out double[] u, out double[] v)
        {
            var other = Math.Abs(n[2]) < 0.9 ? new[] { 0.0, 0, 1 } : new[] { 1.0, 0, 0 };
            u = Unit(Cross(other, n));
            v = Cross(n, u);
        }

        /// <summary>The distance from a point to a stretch of a line, and where along it (0 at a, 1 at b) the nearest place is.</summary>
        internal static double ToSegment(double[] p, double[] a, double[] b, out double t)
        {
            var d = Sub(b, a);
            var l2 = Dot(d, d);
            t = l2 < 1e-18 ? 0 : Dot(Sub(p, a), d) / l2;
            var c = Math.Max(0, Math.Min(1, t));
            return Len(Sub(p, Along(a, d, c)));
        }

        /// <summary>The eigenvalues (ascending) and eigenvectors (v[3 * k + i] is component i of vector k) of a symmetric 3 x 3 matrix.</summary>
        static void Eigen3(double xx, double xy, double xz, double yy, double yz, double zz, double[] a, double[] w, double[] v)
        {
            a[0] = xx; a[1] = xy; a[2] = xz; a[3] = xy; a[4] = yy; a[5] = yz; a[6] = xz; a[7] = yz; a[8] = zz;
            var e = new double[9];
            e[0] = e[4] = e[8] = 1;
            for (var sweep = 0; sweep < 12; sweep++)
            {
                var off = a[1] * a[1] + a[2] * a[2] + a[5] * a[5];
                if (off < 1e-24) break;
                for (var p = 0; p < 2; p++)
                    for (var q = p + 1; q < 3; q++)
                    {
                        var apq = a[3 * p + q];
                        if (Math.Abs(apq) < 1e-300) continue;
                        var theta = (a[3 * q + q] - a[3 * p + p]) / (2 * apq);
                        var t = (theta >= 0 ? 1 : -1) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                        var c = 1 / Math.Sqrt(t * t + 1);
                        var s = t * c;
                        for (var k = 0; k < 3; k++)
                        {
                            double akp = a[3 * k + p], akq = a[3 * k + q];
                            a[3 * k + p] = c * akp - s * akq; a[3 * k + q] = s * akp + c * akq;
                        }
                        for (var k = 0; k < 3; k++)
                        {
                            double apk = a[3 * p + k], aqk = a[3 * q + k];
                            a[3 * p + k] = c * apk - s * aqk; a[3 * q + k] = s * apk + c * aqk;
                        }
                        for (var k = 0; k < 3; k++)
                        {
                            double ekp = e[3 * k + p], ekq = e[3 * k + q];
                            e[3 * k + p] = c * ekp - s * ekq; e[3 * k + q] = s * ekp + c * ekq;
                        }
                    }
            }
            var order = new[] { 0, 1, 2 };
            Array.Sort(order, (i, j) => a[4 * i].CompareTo(a[4 * j]));
            for (var k = 0; k < 3; k++)
            {
                w[k] = a[4 * order[k]];
                for (var i = 0; i < 3; i++) v[3 * k + i] = e[3 * i + order[k]];
            }
        }

        // ---- the points in memory ----

        static long Key(int ix, int iy, int iz) => ((long)(ix + (1 << 20)) << 42) | ((long)(iy + (1 << 20)) << 21) | (long)(iz + (1 << 20));

        /// <summary>The points sorted into the cells of a grid.</summary>
        sealed class Grid
        {
            public readonly double Cell;
            public readonly int[] Order;
            readonly long[] _keys;
            readonly Dictionary<long, int> _start = new Dictionary<long, int>();

            public Grid(Work w, double cell)
            {
                Cell = cell;
                _keys = new long[w.N];
                Order = new int[w.N];
                for (var i = 0; i < w.N; i++)
                {
                    _keys[i] = Key(At(w.X[i]), At(w.Y[i]), At(w.Z[i]));
                    Order[i] = i;
                }
                Array.Sort(_keys, Order);
                for (var i = 0; i < w.N; i++)
                    if (i == 0 || _keys[i] != _keys[i - 1]) _start[_keys[i]] = i;
            }

            public int At(double v) => (int)Math.Floor(v / Cell);

            /// <summary>The places in Order of the points of a cell.</summary>
            public bool Range(int ix, int iy, int iz, out int from, out int to)
            {
                var key = Key(ix, iy, iz);
                to = 0;
                if (!_start.TryGetValue(key, out from)) return false;
                to = from;
                while (to < _keys.Length && _keys[to] == key) to++;
                return true;
            }
        }

        sealed class Work
        {
            public int N;
            public float[] X, Y, Z, NX, NY, NZ, Sigma;
            public byte[] Kind;
            public int[] Id;
            /// <summary>The distance between the points, and the noise across a surface.</summary>
            public double H, Noise;
            public Grid Near;

            public bool HasNormal(int i) => NX[i] != 0 || NY[i] != 0 || NZ[i] != 0;
        }

        static Work Read(CloudQuery q, ExtractOptions o)
        {
            var tree = q.Tree;
            var level = 0;
            while (level < tree.Index.Depth && tree.Index.Side / CloudOctreeBuilder.SampleGrid / (1 << level) > o.Voxel) level++;
            List<int> nodes;
            while (true)
            {
                nodes = tree.Cut(level).ToList();
                long total = 0;
                foreach (var i in nodes) total += tree.Nodes[i].Count;
                if (total <= 3L * o.MostPoints || level == 0) break;
                level--;
            }
            var h = Math.Max(o.Voxel, tree.Index.Side / CloudOctreeBuilder.SampleGrid / (1 << Math.Min(30, level)));
            // A leaf above the level holds every point it has: one point for each voxel is kept. When
            // the whole cloud still has more points than the most it may hold, the voxel is made
            // larger and the cloud is read again, so that every part of the plant is looked at.
            List<float> xs;
            float[] xyz = null;
            byte[] rgba = null;
            while (true)
            {
                var seen = new HashSet<long>();
                xs = new List<float>();
                var over = false;
                foreach (var i in nodes)
                {
                    o.Cancel.ThrowIfCancellationRequested();
                    var n = tree.Nodes[i];
                    var count = tree.ReadNode(i, ref xyz, ref rgba);
                    for (int k = 0, at = 0; k < count; k++, at += 3)
                    {
                        double x = xyz[at] + n.Centre[0], y = xyz[at + 1] + n.Centre[1], z = xyz[at + 2] + n.Centre[2];
                        if (!seen.Add(Key((int)Math.Floor(x / h), (int)Math.Floor(y / h), (int)Math.Floor(z / h)))) continue;
                        xs.Add((float)x); xs.Add((float)y); xs.Add((float)z);
                    }
                    if (xs.Count / 3 > o.MostPoints) { over = true; break; }
                }
                if (!over) break;
                h *= 1.25;
            }
            var w = new Work { N = xs.Count / 3, H = h };
            w.X = new float[w.N]; w.Y = new float[w.N]; w.Z = new float[w.N];
            for (int i = 0, at = 0; i < w.N; i++, at += 3) { w.X[i] = xs[at]; w.Y[i] = xs[at + 1]; w.Z[i] = xs[at + 2]; }
            w.NX = new float[w.N]; w.NY = new float[w.N]; w.NZ = new float[w.N]; w.Sigma = new float[w.N];
            w.Kind = new byte[w.N];
            w.Id = new int[w.N];
            return w;
        }

        /// <summary>The normal of each point, from the points within three spacings of it, and how far those lie from their plane.</summary>
        static void Normals(Work w, ExtractOptions o)
        {
            var reach = 3 * w.H;
            w.Near = new Grid(w, reach);
            var g = w.Near;
            var r2 = reach * reach;
            Parallel.For(0, w.N, new ParallelOptions { CancellationToken = o.Cancel }, () => new[] { new double[9], new double[3], new double[9] }, (i, state, buf) =>
            {
                double x = w.X[i], y = w.Y[i], z = w.Z[i];
                int cx = g.At(x), cy = g.At(y), cz = g.At(z);
                double sx = 0, sy = 0, sz = 0, xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
                var n = 0;
                for (var ix = cx - 1; ix <= cx + 1; ix++)
                    for (var iy = cy - 1; iy <= cy + 1; iy++)
                        for (var iz = cz - 1; iz <= cz + 1; iz++)
                        {
                            int from, to;
                            if (!g.Range(ix, iy, iz, out from, out to)) continue;
                            for (var k = from; k < to; k++)
                            {
                                var j = g.Order[k];
                                double dx = w.X[j] - x, dy = w.Y[j] - y, dz = w.Z[j] - z;
                                if (dx * dx + dy * dy + dz * dz > r2) continue;
                                n++;
                                sx += dx; sy += dy; sz += dz;
                                xx += dx * dx; xy += dx * dy; xz += dx * dz; yy += dy * dy; yz += dy * dz; zz += dz * dz;
                            }
                        }
                if (n < 6) return buf;
                sx /= n; sy /= n; sz /= n;
                Eigen3(xx / n - sx * sx, xy / n - sx * sy, xz / n - sx * sz, yy / n - sy * sy, yz / n - sy * sz, zz / n - sz * sz, buf[0], buf[1], buf[2]);
                // points along one line (the edge of a scan line) do not say where the surface faces
                if (buf[1][1] < 0.02 * buf[1][2]) return buf;
                w.NX[i] = (float)buf[2][0]; w.NY[i] = (float)buf[2][1]; w.NZ[i] = (float)buf[2][2];
                w.Sigma[i] = (float)Math.Sqrt(Math.Max(buf[1][0], 0));
                return buf;
            }, buf => { });
            var sample = new List<float>();
            for (var i = 0; i < w.N; i += Math.Max(1, w.N / 20000))
                if (w.HasNormal(i)) sample.Add(w.Sigma[i]);
            sample.Sort();
            w.Noise = sample.Count > 0 ? sample[sample.Count / 2] : 0.002;
        }

        // ---- the ground ----

        /// <summary>
        /// The ground: the lowest point of each square metre of the plan, the squares that go on
        /// from one another without a step (the largest such patch), and the points that lie a few
        /// centimetres above them and face up. A plane is fitted to the squares.
        /// </summary>
        static void FindGround(Work w, CloudExtraction x)
        {
            const double cell = 1.0;
            var low = new Dictionary<long, double>();
            for (var i = 0; i < w.N; i++)
            {
                var key = Key((int)Math.Floor(w.X[i] / cell), (int)Math.Floor(w.Y[i] / cell), 0);
                double z;
                if (!low.TryGetValue(key, out z) || w.Z[i] < z) low[key] = w.Z[i];
            }
            if (low.Count == 0) return;
            // the squares that follow one another with less than 25 cm between them, the largest patch
            var patch = new Dictionary<long, int>();
            var sizes = new List<int>();
            foreach (var start in low.Keys)
            {
                if (patch.ContainsKey(start)) continue;
                var id = sizes.Count;
                var size = 0;
                var stack = new Stack<long>();
                stack.Push(start);
                patch[start] = id;
                while (stack.Count > 0)
                {
                    var k = stack.Pop();
                    size++;
                    int ix = (int)((k >> 42) & 0x1FFFFF) - (1 << 20), iy = (int)((k >> 21) & 0x1FFFFF) - (1 << 20);
                    for (var dx = -1; dx <= 1; dx++)
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            var nk = Key(ix + dx, iy + dy, 0);
                            double nz;
                            if (patch.ContainsKey(nk) || !low.TryGetValue(nk, out nz) || Math.Abs(nz - low[k]) > 0.25) continue;
                            patch[nk] = id;
                            stack.Push(nk);
                        }
                }
                sizes.Add(size);
            }
            // the largest patch, and of two of about the same size the lower one
            var best = 0;
            var height = new double[sizes.Count];
            foreach (var kv in patch) height[kv.Value] += low[kv.Key] / sizes[kv.Value];
            for (var i = 1; i < sizes.Count; i++)
                if (sizes[i] > 1.5 * sizes[best] || sizes[i] > 0.67 * sizes[best] && height[i] < height[best]) best = i;
            if (sizes[best] < 4) return;
            var pts = new List<double>();
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var kv in patch)
            {
                if (kv.Value != best) continue;
                int ix = (int)((kv.Key >> 42) & 0x1FFFFF) - (1 << 20), iy = (int)((kv.Key >> 21) & 0x1FFFFF) - (1 << 20);
                pts.Add((ix + 0.5) * cell); pts.Add((iy + 0.5) * cell); pts.Add(low[kv.Key]);
                minX = Math.Min(minX, ix * cell); maxX = Math.Max(maxX, (ix + 1) * cell);
                minY = Math.Min(minY, iy * cell); maxY = Math.Max(maxY, (iy + 1) * cell);
            }
            var band = Math.Max(0.06, 6 * w.Noise);
            long count = 0;
            for (var i = 0; i < w.N; i++)
            {
                var key = Key((int)Math.Floor(w.X[i] / cell), (int)Math.Floor(w.Y[i] / cell), 0);
                int id;
                if (!patch.TryGetValue(key, out id) || id != best) continue;
                if (w.Z[i] > low[key] + band) continue;
                // a point without a normal this low is the ground too (the far, thin edge of the scan)
                if (w.HasNormal(i) && Math.Abs(w.NZ[i]) < 0.7) continue;
                w.Kind[i] = Ground;
                count++;
            }
            var fit = CloudFit.Plane(pts);
            if (fit == null) return;
            x.Ground = new ExtractedPlane
            {
                Kind = "ground", Point = fit.Point, Normal = fit.Normal, Rms = fit.Rms, Area = sizes[best] * cell * cell,
                U = new[] { 1.0, 0, 0 }, Half = new[] { (maxX - minX) / 2, (maxY - minY) / 2 }
            };
            // the middle of the box of the patch, on the plane
            double mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
            var mz = fit.Point[2] - (fit.Normal[0] * (mx - fit.Point[0]) + fit.Normal[1] * (my - fit.Point[1])) / Math.Max(fit.Normal[2], 0.2);
            x.Ground.Point = new[] { mx, my, mz };
            x.GroundPoints = count;
        }

        // ---- the large planes ----

        /// <summary>
        /// The walls and the platforms, by RANSAC: a point and its normal propose a plane, a sample
        /// of the points scores it, and the best plane of a round takes the points that lie on it
        /// and face as it does. Its points are split into the patches that hold together, and a
        /// patch is kept when it is at least 4 m by 1 m. A narrow patch on a side of a large shell
        /// is told from a wall by fitting a cylinder there.
        /// </summary>
        static void FindPlanes(Work w, CloudQuery q, CloudExtraction x, ExtractOptions o)
        {
            var rnd = new Random(7);
            var tol = Math.Min(0.03, Math.Max(0.008, 3 * w.Noise));
            var tested = new bool[w.N];
            var fails = 0;
            while (fails < 6 && x.Planes.Count < 500)
            {
                o.Cancel.ThrowIfCancellationRequested();
                var free = new List<int>();
                for (var i = 0; i < w.N; i++)
                    if (w.Kind[i] == None && w.HasNormal(i)) free.Add(i);
                if (free.Count < 500) break;
                var sample = new int[Math.Min(60000, free.Count)];
                for (var i = 0; i < sample.Length; i++) sample[i] = free[rnd.Next(free.Count)];
                var cands = new List<int>();
                for (var tries = 0; tries < 6000 && cands.Count < 300; tries++)
                {
                    var i = free[rnd.Next(free.Count)];
                    if (!tested[i] && w.Sigma[i] <= 2 * w.Noise + 0.002) cands.Add(i);
                }
                if (cands.Count == 0) break;
                // 4 m2 seen at a third of the points a full surface would have
                var need = Math.Max(30, (int)(0.33 * 4.0 / (w.H * w.H) * sample.Length / free.Count));
                var scores = new int[cands.Count];
                Parallel.For(0, cands.Count, c =>
                {
                    var i = cands[c];
                    double px = w.X[i], py = w.Y[i], pz = w.Z[i], nx = w.NX[i], ny = w.NY[i], nz = w.NZ[i];
                    var s = 0;
                    foreach (var j in sample)
                    {
                        var d = (w.X[j] - px) * nx + (w.Y[j] - py) * ny + (w.Z[j] - pz) * nz;
                        if (d > tol || d < -tol) continue;
                        if (Math.Abs(w.NX[j] * nx + w.NY[j] * ny + w.NZ[j] * nz) >= 0.85) s++;
                    }
                    scores[c] = s;
                });
                var best = 0;
                for (var c = 1; c < cands.Count; c++) if (scores[c] > scores[best]) best = c;
                foreach (var c in cands) tested[c] = true;
                if (scores[best] < need) { fails++; continue; }
                var seed = cands[best];
                var point = new double[] { w.X[seed], w.Y[seed], w.Z[seed] };
                var normal = new double[] { w.NX[seed], w.NY[seed], w.NZ[seed] };
                List<int> on = null;
                for (var pass = 0; pass < 2; pass++)
                {
                    on = new List<int>();
                    foreach (var j in free)
                    {
                        var d = (w.X[j] - point[0]) * normal[0] + (w.Y[j] - point[1]) * normal[1] + (w.Z[j] - point[2]) * normal[2];
                        if (Math.Abs(d) <= tol && Math.Abs(w.NX[j] * normal[0] + w.NY[j] * normal[1] + w.NZ[j] * normal[2]) >= 0.8) on.Add(j);
                    }
                    if (pass == 1 || on.Count < 10) break;
                    var pts = new List<double>(on.Count * 3);
                    foreach (var j in on) { pts.Add(w.X[j]); pts.Add(w.Y[j]); pts.Add(w.Z[j]); }
                    var fit = CloudFit.Plane(pts);
                    if (fit == null) break;
                    point = fit.Point; normal = fit.Normal;
                }
                foreach (var j in on) tested[j] = true;
                double[] u, v;
                Across(normal, out u, out v);
                const double cell = 0.25;
                var cells = new Dictionary<long, List<int>>();
                foreach (var j in on)
                {
                    var d = new double[] { w.X[j] - point[0], w.Y[j] - point[1], w.Z[j] - point[2] };
                    var key = Key((int)Math.Floor(Dot(d, u) / cell), (int)Math.Floor(Dot(d, v) / cell), 0);
                    List<int> list;
                    if (!cells.TryGetValue(key, out list)) cells[key] = list = new List<int>();
                    list.Add(j);
                }
                var done = new HashSet<long>();
                var kept = false;
                foreach (var start in cells.Keys.ToList())
                {
                    if (done.Contains(start)) continue;
                    var comp = new List<long>();
                    var stack = new Stack<long>();
                    stack.Push(start);
                    done.Add(start);
                    while (stack.Count > 0)
                    {
                        var k = stack.Pop();
                        comp.Add(k);
                        int iu = (int)((k >> 42) & 0x1FFFFF) - (1 << 20), iv = (int)((k >> 21) & 0x1FFFFF) - (1 << 20);
                        for (var du = -1; du <= 1; du++)
                            for (var dv = -1; dv <= 1; dv++)
                            {
                                var nk = Key(iu + du, iv + dv, 0);
                                if (cells.ContainsKey(nk) && done.Add(nk)) stack.Push(nk);
                            }
                    }
                    // a platform is level and may be small; a wall or a sloping plane has to be large
                    var level = Math.Abs(normal[2]) > 0.95;
                    if (comp.Count * cell * cell < (level ? 2 : 3)) continue;
                    // the sides of the patch along its own long direction
                    double mu = 0, mv = 0, suu = 0, suv = 0, svv = 0;
                    var centres = comp.Select(k => new[] { ((int)((k >> 42) & 0x1FFFFF) - (1 << 20) + 0.5) * cell, ((int)((k >> 21) & 0x1FFFFF) - (1 << 20) + 0.5) * cell }).ToList();
                    foreach (var c in centres) { mu += c[0]; mv += c[1]; }
                    mu /= centres.Count; mv /= centres.Count;
                    foreach (var c in centres) { suu += (c[0] - mu) * (c[0] - mu); suv += (c[0] - mu) * (c[1] - mv); svv += (c[1] - mv) * (c[1] - mv); }
                    var angle = 0.5 * Math.Atan2(2 * suv, suu - svv);
                    double ca = Math.Cos(angle), sa = Math.Sin(angle);
                    double lo1 = double.MaxValue, hi1 = double.MinValue, lo2 = double.MaxValue, hi2 = double.MinValue;
                    foreach (var c in centres)
                    {
                        double a = (c[0] - mu) * ca + (c[1] - mv) * sa, b = -(c[0] - mu) * sa + (c[1] - mv) * ca;
                        lo1 = Math.Min(lo1, a); hi1 = Math.Max(hi1, a); lo2 = Math.Min(lo2, b); hi2 = Math.Max(hi2, b);
                    }
                    double e1 = hi1 - lo1 + cell, e2 = hi2 - lo2 + cell;
                    var area = comp.Count * cell * cell;
                    if (e1 < (level ? 1.5 : 4) || e2 < 1 || area < 0.3 * e1 * e2) continue;
                    var dir = new[] { ca * u[0] + sa * v[0], ca * u[1] + sa * v[1], ca * u[2] + sa * v[2] };
                    double m1 = (lo1 + hi1) / 2, m2 = (lo2 + hi2) / 2;
                    double cu = mu + m1 * ca - m2 * sa, cv = mv + m1 * sa + m2 * ca;
                    var centre = new[] { point[0] + cu * u[0] + cv * v[0], point[1] + cu * u[1] + cv * v[1], point[2] + cu * u[2] + cv * v[2] };
                    if (e2 < 3)
                    {
                        // the point of the patch nearest its middle: a cylinder there says it is a shell
                        var nearest = -1;
                        var d2 = double.MaxValue;
                        foreach (var k in comp)
                            foreach (var j in cells[k])
                            {
                                var d = (w.X[j] - centre[0]) * (w.X[j] - centre[0]) + (w.Y[j] - centre[1]) * (w.Y[j] - centre[1]) + (w.Z[j] - centre[2]) * (w.Z[j] - centre[2]);
                                if (d < d2) { d2 = d; nearest = j; }
                            }
                        var shell = nearest < 0 ? null : CloudFit.Cylinder(q, new double[] { w.X[nearest], w.Y[nearest], w.Z[nearest] });
                        if (shell != null && shell.Radius > o.PipeRadiusMax) continue;
                    }
                    var id = x.Planes.Count;
                    foreach (var k in comp)
                        foreach (var j in cells[k]) { w.Kind[j] = Plane; w.Id[j] = id; }
                    if (level)
                    {
                        // the rim and the other face of a platform go with it: what lies within 8 cm of the
                        // plane, over the patch or beside it
                        var over = new HashSet<long>();
                        foreach (var k in comp)
                        {
                            int iu = (int)((k >> 42) & 0x1FFFFF) - (1 << 20), iv = (int)((k >> 21) & 0x1FFFFF) - (1 << 20);
                            for (var du = -1; du <= 1; du++)
                                for (var dv = -1; dv <= 1; dv++) over.Add(Key(iu + du, iv + dv, 0));
                        }
                        foreach (var j in free)
                        {
                            if (w.Kind[j] != None) continue;
                            var d = new double[] { w.X[j] - point[0], w.Y[j] - point[1], w.Z[j] - point[2] };
                            if (Math.Abs(Dot(d, normal)) > 0.08) continue;
                            if (over.Contains(Key((int)Math.Floor(Dot(d, u) / cell), (int)Math.Floor(Dot(d, v) / cell), 0))) { w.Kind[j] = Plane; w.Id[j] = id; }
                        }
                    }
                    x.Planes.Add(new ExtractedPlane
                    {
                        Kind = Math.Abs(normal[2]) > 0.9 ? "platform" : Math.Abs(normal[2]) < 0.2 ? "wall" : "plane",
                        Point = centre, Normal = normal, U = dir, Half = new[] { e1 / 2, e2 / 2 }, Area = area, Rms = tol / 3
                    });
                    kept = true;
                }
                fails = kept ? 0 : fails + 1;
            }
        }

        // ---- cylinders and spheres ----

        sealed class Seed
        {
            public List<int> Points = new List<int>(4);
            public int Count;
            public double NX, NY, NZ, Spread;
            public bool Flat, Wide, Round;
            /// <summary>The sum of the products of the normals (xx, xy, xz, yy, yz, zz): how many ways the surface faces.</summary>
            public double[] Faces = new double[6];
        }

        static void Mark(Work w, double[] a, double[] b, double radius, byte kind, int id)
        {
            var axis = Unit(Sub(b, a));
            var length = Len(Sub(b, a));
            var band = 2 * CloudFit.Tolerance(radius) + 1.5 * w.H;
            // the head of a shell is up to 0.6 of the radius deep (an elliptical one is half of it)
            var ends = kind == Shell ? 0.6 * radius : w.H;
            var reach = radius + band + ends;
            double minX = Math.Min(a[0], b[0]) - reach, maxX = Math.Max(a[0], b[0]) + reach;
            double minY = Math.Min(a[1], b[1]) - reach, maxY = Math.Max(a[1], b[1]) + reach;
            double minZ = Math.Min(a[2], b[2]) - reach, maxZ = Math.Max(a[2], b[2]) + reach;
            Parallel.For(0, w.N, i =>
            {
                if (w.Kind[i] != None) return;
                double px = w.X[i], py = w.Y[i], pz = w.Z[i];
                if (px < minX || px > maxX || py < minY || py > maxY || pz < minZ || pz > maxZ) return;
                double dx = px - a[0], dy = py - a[1], dz = pz - a[2];
                var t = dx * axis[0] + dy * axis[1] + dz * axis[2];
                if (t < -ends || t > length + ends) return;
                double rx = dx - t * axis[0], ry = dy - t * axis[1], rz = dz - t * axis[2];
                var d = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                if (t < -w.H || t > length + w.H)
                {
                    // past the end of a shell: its head, or the flat end of a drum
                    if (d > radius + band) return;
                }
                else if (Math.Abs(d - radius) > band) return;
                w.Kind[i] = kind;
                w.Id[i] = id;
            });
        }

        static void MarkBall(Work w, double[] c, double radius, int id)
        {
            var band = 2 * CloudFit.Tolerance(radius) + 1.5 * w.H;
            Parallel.For(0, w.N, i =>
            {
                if (w.Kind[i] != None) return;
                double dx = w.X[i] - c[0], dy = w.Y[i] - c[1], dz = w.Z[i] - c[2];
                if (Math.Abs(dx) > radius + band || Math.Abs(dy) > radius + band || Math.Abs(dz) > radius + band) return;
                if (Math.Abs(Math.Sqrt(dx * dx + dy * dy + dz * dz) - radius) > band) return;
                w.Kind[i] = Ball;
                w.Id[i] = id;
            });
        }

        /// <summary>
        /// The share of the surface of a cylinder that has points on it: the surface is cut into
        /// patches along the axis and round it, and a patch counts when a point lies on it. A shell
        /// that two scanner positions saw has a third of it or more; a cylinder laid through the
        /// scan lines of the ground, or through the points of several things, has very little.
        /// facing gets the share of those points whose surface faces away from the axis, as the
        /// surface of a cylinder does: the points of the flat faces of a box that a cylinder was
        /// laid through its corners face other ways.
        /// </summary>
        static double Occupied(Work w, double[] a, double[] b, double radius, out double facing, out int arc, out double flat)
        {
            int on = 0, radial = 0;
            facing = 1;
            flat = 0;
            var bins = new int[36];
            // where round the cylinder, and how far from the axis, each point that faces outward lies
            var angles = new List<float>();
            var far = new List<float>();
            var axis = Unit(Sub(b, a));
            var length = Len(Sub(b, a));
            double[] u, v;
            Across(axis, out u, out v);
            var patch = Math.Max(3 * w.H, radius / 10);
            var around = Math.Max(8, (int)Math.Ceiling(2 * Math.PI * radius / patch));
            var along = Math.Max(1, (int)Math.Ceiling(length / patch));
            arc = 36;
            if ((long)around * along > 4000000) return 1;
            var seen = new bool[around * along];
            var band = 2 * CloudFit.Tolerance(radius) + 1.5 * w.H;
            var reach = radius + band;
            double minX = Math.Min(a[0], b[0]) - reach, maxX = Math.Max(a[0], b[0]) + reach;
            double minY = Math.Min(a[1], b[1]) - reach, maxY = Math.Max(a[1], b[1]) + reach;
            double minZ = Math.Min(a[2], b[2]) - reach, maxZ = Math.Max(a[2], b[2]) + reach;
            for (var i = 0; i < w.N; i++)
            {
                if (w.Kind[i] == Ground || w.Kind[i] == Plane) continue;
                double px = w.X[i], py = w.Y[i], pz = w.Z[i];
                if (px < minX || px > maxX || py < minY || py > maxY || pz < minZ || pz > maxZ) continue;
                double dx = px - a[0], dy = py - a[1], dz = pz - a[2];
                var t = dx * axis[0] + dy * axis[1] + dz * axis[2];
                if (t < 0 || t >= length) continue;
                double rx = dx - t * axis[0], ry = dy - t * axis[1], rz = dz - t * axis[2];
                var d = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                if (Math.Abs(d - radius) > band) continue;
                var angle = Math.Atan2(rx * v[0] + ry * v[1] + rz * v[2], rx * u[0] + ry * u[1] + rz * u[2]);
                if (w.HasNormal(i) && d > 1e-9)
                {
                    on++;
                    if (Math.Abs(w.NX[i] * rx + w.NY[i] * ry + w.NZ[i] * rz) / d >= 0.8)
                    {
                        radial++;
                        bins[Math.Min(35, (int)((angle + Math.PI) / (2 * Math.PI) * 36))]++;
                        if (angles.Count < 200000) { angles.Add((float)angle); far.Add((float)d); }
                    }
                }
                var k = Math.Min(around - 1, (int)((angle + Math.PI) / (2 * Math.PI) * around));
                seen[Math.Min(along - 1, (int)(t / length * along)) * around + k] = true;
            }
            if (on >= 20) facing = radial / (double)on;
            // the longest run of tenths of a turn that each hold a fair share of the points that face outward
            var least = Math.Max(3, radial / 100);
            arc = 0;
            for (var k = 0; k < 36 && arc < 36; k++)
            {
                var run = 0;
                while (run < 36 && bins[(k + run) % 36] >= least) run++;
                arc = Math.Max(arc, run);
            }
            // the share of those points that lie on the plane that touches the cylinder where most of them are
            var most = 0;
            for (var k = 1; k < 36; k++) if (bins[k] > bins[most]) most = k;
            var middle = (most + 0.5) / 36 * 2 * Math.PI - Math.PI;
            var near = Math.Min(band, Math.Max(0.03 * radius, 2.5 * w.Noise));
            var touching = 0;
            for (var k = 0; k < angles.Count; k++)
                if (Math.Abs(far[k] * Math.Cos(angles[k] - middle) - radius) <= near) touching++;
            if (angles.Count >= 20) flat = touching / (double)angles.Count;
            return seen.Count(x => x) / (double)seen.Length;
        }

        /// <summary>
        /// True when a fitted cylinder holds on the points the extraction works on: enough of its
        /// surface has points, they face as its surface does, those that do go round it for 90
        /// degrees without a break, and most of them do not lie on one plane. A flat face (a round platform, a saddle) takes a wide cylinder that
        /// touches it along a strip, and the two rails of a ladder take one between them: both
        /// have their points at one or two places round the cylinder. The normal of a point comes
        /// from the points within three spacings of it, so on a pipe thinner than that it says
        /// little, and less is asked of it.
        /// </summary>
        static bool Sound(Work w, CylinderFit fit)
        {
            double facing, flat;
            int arc;
            if (Occupied(w, fit.A, fit.B, fit.Radius, out facing, out arc, out flat) < 0.12) return false;
            // the points of a cylinder lie on it as closely as the noise lets them; those of the corner
            // of a box or of a bar fill the whole band they were taken from
            if (fit.Rms > Math.Max(0.47 * CloudFit.Tolerance(fit.Radius), 3.2 * w.Noise)) return false;
            if (fit.Radius >= 6 * w.H) return facing >= 0.6 && arc >= 9 && flat < 0.7;
            if (fit.Radius >= 3 * w.H) return facing >= 0.4 && flat < 0.7;
            return facing >= 0.2;
        }

        /// <summary>
        /// True when an end of a cylinder is closed: points lie across it (a cover, a head), within
        /// 0.8 of the radius of the axis and up to 0.9 of the radius past the end (a bend that starts
        /// there is still farther from the axis than that). The end of a
        /// length of pipe is open, or goes on as a thinner pipe that covers little of it.
        /// </summary>
        static bool Closed(Work w, double[] end, double[] outward, double radius, double density)
        {
            var inside = 0.8 * radius;
            var deep = Math.Max(0.9 * radius, 3 * w.H);
            var reach = radius + deep;
            var count = 0;
            for (var i = 0; i < w.N; i++)
            {
                if (w.Kind[i] == Ground) continue;
                double dx = w.X[i] - end[0], dy = w.Y[i] - end[1], dz = w.Z[i] - end[2];
                if (Math.Abs(dx) > reach || Math.Abs(dy) > reach || Math.Abs(dz) > reach) continue;
                var t = dx * outward[0] + dy * outward[1] + dz * outward[2];
                if (t < -2 * w.H || t > deep) continue;
                double rx = dx - t * outward[0], ry = dy - t * outward[1], rz = dz - t * outward[2];
                if (rx * rx + ry * ry + rz * rz <= inside * inside) count++;
            }
            // a quarter of the points a whole cover would have, at the density of the points on the cylinder
            return count >= Math.Max(8, 0.25 * Math.PI * inside * inside * density);
        }

        /// <summary>The points on a cylinder for each square metre of the half of it that a scanner sees.</summary>
        static double Density(Work w, double[] a, double[] b, double radius)
        {
            var axis = Unit(Sub(b, a));
            var length = Len(Sub(b, a));
            var band = 2 * CloudFit.Tolerance(radius) + 1.5 * w.H;
            var reach = radius + band;
            double minX = Math.Min(a[0], b[0]) - reach, maxX = Math.Max(a[0], b[0]) + reach;
            double minY = Math.Min(a[1], b[1]) - reach, maxY = Math.Max(a[1], b[1]) + reach;
            double minZ = Math.Min(a[2], b[2]) - reach, maxZ = Math.Max(a[2], b[2]) + reach;
            var count = 0;
            for (var i = 0; i < w.N; i++)
            {
                if (w.Kind[i] == Ground) continue;
                double px = w.X[i], py = w.Y[i], pz = w.Z[i];
                if (px < minX || px > maxX || py < minY || py > maxY || pz < minZ || pz > maxZ) continue;
                double dx = px - a[0], dy = py - a[1], dz = pz - a[2];
                var t = dx * axis[0] + dy * axis[1] + dz * axis[2];
                if (t < 0 || t > length) continue;
                double rx = dx - t * axis[0], ry = dy - t * axis[1], rz = dz - t * axis[2];
                if (Math.Abs(Math.Sqrt(rx * rx + ry * ry + rz * rz) - radius) <= band) count++;
            }
            return count / Math.Max(Math.PI * radius * length, 1e-9);
        }

        /// <summary>True when two cylinders are one: the same radius and axis, and the one's middle within the other.</summary>
        static bool Same(ExtractedCylinder a, CylinderFit b)
        {
            if (Math.Abs(a.Radius - b.Radius) > 0.15 * Math.Max(a.Radius, b.Radius)) return false;
            var axis = Unit(Sub(a.B, a.A));
            if (Math.Abs(Dot(axis, b.Axis)) < 0.98) return false;
            var mid = new[] { (b.A[0] + b.B[0]) / 2, (b.A[1] + b.B[1]) / 2, (b.A[2] + b.B[2]) / 2 };
            double t;
            return ToSegment(mid, a.A, a.B, out t) < 0.5 * a.Radius && t > -0.05 && t < 1.05;
        }

        /// <summary>The two points of four that are furthest apart along an axis.</summary>
        static void Ends(double[] axis, double[] origin, IEnumerable<double[]> points, out double[] a, out double[] b)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var p in points)
            {
                var t = Dot(Sub(p, origin), axis);
                lo = Math.Min(lo, t); hi = Math.Max(hi, t);
            }
            a = Along(origin, axis, lo);
            b = Along(origin, axis, hi);
        }

        /// <summary>
        /// Looks at the points that are still free, one place for each half metre: a cylinder is
        /// fitted there as a click would fit it, and when there is none, a sphere. What is found
        /// takes its points, so the places on it are not looked at again. A place on a wide flat
        /// patch (a face of a box, a very large tank) waits, and only one in eight of them is tried.
        /// </summary>
        static void FindRounds(Work w, CloudQuery q, CloudExtraction x, List<ExtractedCylinder> cylinders, List<ExtractedSphere> spheres, ExtractOptions o, double from, double to)
        {
            const double cell = 0.5;
            var seeds = new Dictionary<long, Seed>();
            for (var i = 0; i < w.N; i++)
            {
                if (w.Kind[i] != None || !w.HasNormal(i)) continue;
                var key = Key((int)Math.Floor(w.X[i] / cell), (int)Math.Floor(w.Y[i] / cell), (int)Math.Floor(w.Z[i] / cell));
                Seed s;
                if (!seeds.TryGetValue(key, out s)) seeds[key] = s = new Seed();
                // a few points of the cell, spread over it
                if (s.Points.Count < 4 || s.Count % 37 == 0) { if (s.Points.Count < 12) s.Points.Add(i); }
                double nx = w.NX[i], ny = w.NY[i], nz = w.NZ[i];
                if (s.Count > 0 && nx * s.NX + ny * s.NY + nz * s.NZ < 0) { nx = -nx; ny = -ny; nz = -nz; }
                s.NX += nx; s.NY += ny; s.NZ += nz;
                s.Faces[0] += nx * nx; s.Faces[1] += nx * ny; s.Faces[2] += nx * nz; s.Faces[3] += ny * ny; s.Faces[4] += ny * nz; s.Faces[5] += nz * nz;
                s.Count++;
            }
            foreach (var s in seeds.Values)
            {
                var l = Math.Sqrt(s.NX * s.NX + s.NY * s.NY + s.NZ * s.NZ);
                s.Spread = 1 - l / s.Count;
                if (l > 0) { s.NX /= l; s.NY /= l; s.NZ /= l; }
                s.Flat = s.Spread < 0.012;
            }
            // A surface that faces three ways round a place (over a metre and a half) is a sphere or
            // a head, and the sphere is tried first there: the normals of a cylinder lie in a plane.
            var buf = new[] { new double[9], new double[3], new double[9] };
            foreach (var kv in seeds)
            {
                int ix = (int)((kv.Key >> 42) & 0x1FFFFF) - (1 << 20), iy = (int)((kv.Key >> 21) & 0x1FFFFF) - (1 << 20), iz = (int)(kv.Key & 0x1FFFFF) - (1 << 20);
                var f = new double[6];
                var n = 0;
                for (var dx = -1; dx <= 1; dx++)
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dz = -1; dz <= 1; dz++)
                        {
                            Seed near;
                            if (!seeds.TryGetValue(Key(ix + dx, iy + dy, iz + dz), out near)) continue;
                            for (var k = 0; k < 6; k++) f[k] += near.Faces[k];
                            n += near.Count;
                        }
                if (n < 30) continue;
                Eigen3(f[0] / n, f[1] / n, f[2] / n, f[3] / n, f[4] / n, f[5] / n, buf[0], buf[1], buf[2]);
                kv.Value.Round = buf[1][1] >= 0.004 && buf[1][0] >= 0.35 * buf[1][1];
            }
            foreach (var kv in seeds)
            {
                var s = kv.Value;
                if (!s.Flat) continue;
                int ix = (int)((kv.Key >> 42) & 0x1FFFFF) - (1 << 20), iy = (int)((kv.Key >> 21) & 0x1FFFFF) - (1 << 20), iz = (int)(kv.Key & 0x1FFFFF) - (1 << 20);
                int around = 0, alike = 0;
                for (var dx = -1; dx <= 1; dx++)
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dz = -1; dz <= 1; dz++)
                        {
                            Seed n;
                            if (dx == 0 && dy == 0 && dz == 0 || !seeds.TryGetValue(Key(ix + dx, iy + dy, iz + dz), out n) || n.Count < 8) continue;
                            around++;
                            if (n.Flat && Math.Abs(n.NX * s.NX + n.NY * s.NY + n.NZ * s.NZ) > 0.99) alike++;
                        }
                s.Wide = around >= 3 && alike == around;
            }
            // the places on a pipe or on a shell first: what they find takes the ends and the edges beside it
            var order = seeds.Where(kv => kv.Value.Count >= 8).OrderBy(kv => kv.Value.Wide ? 2 : kv.Value.Round ? 1 : 0).ThenByDescending(kv => kv.Value.Spread).ToList();
            // The fits of a batch run side by side (each reads the cache on its own) and are taken
            // one after the other, so that what the first finds is not taken twice.
            var tried = new bool[w.N];
            var size = Math.Max(1, Math.Min(Environment.ProcessorCount - 1, 16));
            var at = 0;
            while (at < order.Count)
            {
                o.Cancel.ThrowIfCancellationRequested();
                o.Progress?.Invoke("Fitting pipes and shells (" + cylinders.Count + " found)...", from + (to - from) * at / order.Count);
                var batch = new List<Seed>();
                var places = new List<int>();
                while (at < order.Count && batch.Count < size)
                {
                    var kv = order[at++];
                    var s = kv.Value;
                    if (s.Wide && (kv.Key * 2654435761L >> 7 & 7) != 0) continue;
                    var i = -1;
                    foreach (var p in s.Points) if (w.Kind[p] == None && !tried[p]) { i = p; break; }
                    if (i < 0) continue;
                    batch.Add(s);
                    places.Add(i);
                }
                var fits = new CylinderFit[batch.Count];
                var balls = new SphereFit[batch.Count];
                // the ground and the walls are left out of a fit: a pipe that runs low would be fitted with the ground under it
                Func<double, double, double, bool> settled = (px, py, pz) =>
                {
                    var kind = ClassAt(w, px, py, pz);
                    return kind == Ground || kind == Plane;
                };
                Parallel.For(0, batch.Count, new ParallelOptions { CancellationToken = o.Cancel }, k =>
                {
                    var s = batch[k];
                    var i = places[k];
                    var seed = new double[] { w.X[i], w.Y[i], w.Z[i] };
                    if (s.Round && (balls[k] = BallAt(w, q, seed)) != null) return;
                    var fit = CloudFit.Cylinder(q, seed, 0, settled);
                    if (fit != null && fit.Radius >= 0.008 && fit.Radius <= 60 && fit.Length >= Math.Max(1.5 * fit.Radius, 0.15) && fit.Coverage >= 0.12 && Sound(w, fit))
                    {
                        fits[k] = fit;
                        return;
                    }
                    if (!(s.Flat && s.Wide) && !s.Round) balls[k] = BallAt(w, q, seed);
                });
                for (var k = 0; k < batch.Count; k++)
                {
                    var i = places[k];
                    x.Tried++;
                    // one of the batch before it took the place
                    if (w.Kind[i] != None) continue;
                    var fit = fits[k];
                    var ball = balls[k];
                    if (fit != null)
                    {
                        var old = cylinders.FindIndex(c => Same(c, fit));
                        if (old >= 0)
                        {
                            var c = cylinders[old];
                            var axis = Unit(Sub(c.B, c.A));
                            double[] a, b;
                            Ends(axis, c.A, new[] { c.A, c.B, fit.A, fit.B }, out a, out b);
                            c.A = a; c.B = b;
                            Mark(w, c.A, c.B, c.Radius, c.Radius <= o.PipeRadiusMax ? Pipe : Shell, old);
                        }
                        else
                        {
                            cylinders.Add(new ExtractedCylinder { A = fit.A, B = fit.B, Radius = fit.Radius, Rms = fit.Rms, Coverage = fit.Coverage });
                            Mark(w, fit.A, fit.B, fit.Radius, fit.Radius <= o.PipeRadiusMax ? Pipe : Shell, cylinders.Count - 1);
                        }
                        // the seed itself, when the band did not reach it
                        if (w.Kind[i] == None) { w.Kind[i] = fit.Radius <= o.PipeRadiusMax ? Pipe : Shell; w.Id[i] = old >= 0 ? old : cylinders.Count - 1; }
                    }
                    else if (ball != null)
                    {
                        var known = spheres.FindIndex(b => CloudFit.Distance(b.Centre, ball.Centre) < 0.3 * b.Radius && Math.Abs(b.Radius - ball.Radius) < 0.2 * b.Radius);
                        if (known < 0)
                        {
                            spheres.Add(new ExtractedSphere { Centre = ball.Centre, Radius = ball.Radius, Rms = ball.Rms });
                            known = spheres.Count - 1;
                        }
                        MarkBall(w, spheres[known].Centre, spheres[known].Radius, known);
                        if (w.Kind[i] == None) { w.Kind[i] = Ball; w.Id[i] = known; }
                    }
                    else
                    {
                        // nothing round here: the places within 40 cm are not looked at again
                        double px = w.X[i], py = w.Y[i], pz = w.Z[i];
                        Parallel.For(0, w.N, j =>
                        {
                            double dx = w.X[j] - px, dy = w.Y[j] - py, dz = w.Z[j] - pz;
                            if (dx * dx + dy * dy + dz * dz <= 0.16) tried[j] = true;
                        });
                    }
                }
            }
        }

        /// <summary>The sphere at a place, fitted once more on all the free points that lie near it; null when there is none.</summary>
        static SphereFit BallAt(Work w, CloudQuery q, double[] seed)
        {
            var ball = CloudFit.Sphere(q, seed);
            if (ball == null || ball.Radius < 0.3 || ball.Radius > 40) return null;
            // a click fits what is round the click
            for (var pass = 0; pass < 3; pass++)
            {
                var band = pass == 0 ? 0.08 * ball.Radius : 2 * CloudFit.Tolerance(ball.Radius) + w.H;
                var reach = ball.Radius + band;
                var pts = new List<double>();
                for (var k = 0; k < w.N; k++)
                {
                    if (w.Kind[k] != None) continue;
                    double dx = w.X[k] - ball.Centre[0], dy = w.Y[k] - ball.Centre[1], dz = w.Z[k] - ball.Centre[2];
                    if (Math.Abs(dx) > reach || Math.Abs(dy) > reach || Math.Abs(dz) > reach) continue;
                    if (Math.Abs(Math.Sqrt(dx * dx + dy * dy + dz * dz) - ball.Radius) > band) continue;
                    pts.Add(w.X[k]); pts.Add(w.Y[k]); pts.Add(w.Z[k]);
                }
                var again = pts.Count >= 300 ? CloudFit.Sphere(pts) : null;
                if (again == null || Math.Abs(again.Radius - ball.Radius) > 0.15 * ball.Radius) break;
                ball = again;
            }
            return ball;
        }

        /// <summary>
        /// Takes out the cylinders that cannot be: one that lies inside a shell (a scanner does not
        /// see into a vessel; it is a strip of the shell fitted with too small a radius), and of two
        /// of different radius along one axis, the one that fits its points worse.
        /// </summary>
        static void Weed(Work w, List<ExtractedCylinder> cylinders, ExtractOptions o)
        {
            var drop = new int[cylinders.Count];
            for (var i = 0; i < drop.Length; i++) drop[i] = -1;
            for (var i = 0; i < cylinders.Count; i++)
                for (var j = 0; j < cylinders.Count; j++)
                {
                    if (i == j || drop[i] >= 0 || drop[j] >= 0) continue;
                    ExtractedCylinder c = cylinders[i], s = cylinders[j];
                    double ta, tb, tm;
                    // two of about one radius that run through each other: the one that fits worse goes
                    if (i < j && Math.Abs(c.Radius - s.Radius) <= 0.15 * Math.Max(c.Radius, s.Radius) && Math.Abs(Dot(Unit(Sub(c.B, c.A)), Unit(Sub(s.B, s.A)))) > 0.95)
                    {
                        var middle = new[] { (c.A[0] + c.B[0]) / 2, (c.A[1] + c.B[1]) / 2, (c.A[2] + c.B[2]) / 2 };
                        if (ToSegment(middle, s.A, s.B, out tm) < 0.8 * Math.Max(c.Radius, s.Radius) && tm > 0 && tm < 1)
                        {
                            if (c.Rms > s.Rms) drop[i] = j; else drop[j] = i;
                            continue;
                        }
                    }
                    if (c.Radius >= s.Radius) continue;
                    var mid = new[] { (c.A[0] + c.B[0]) / 2, (c.A[1] + c.B[1]) / 2, (c.A[2] + c.B[2]) / 2 };
                    double da = ToSegment(c.A, s.A, s.B, out ta), db = ToSegment(c.B, s.A, s.B, out tb), dm = ToSegment(mid, s.A, s.B, out tm);
                    if (tm < 0 || tm > 1) continue;
                    var along = Math.Abs(Dot(Unit(Sub(c.B, c.A)), Unit(Sub(s.B, s.A)))) > 0.95;
                    // inside a shell, end to end
                    if (s.Radius > o.PipeRadiusMax && Math.Max(da, Math.Max(db, dm)) + c.Radius <= 1.2 * s.Radius + 0.02 && ta > -0.05 && ta < 1.05 && tb > -0.05 && tb < 1.05) { drop[i] = j; continue; }
                    // Two of different radius along one axis. A scanner does not see a pipe through
                    // a larger one round it: when the thin one goes all the way, the thick one is a
                    // poor fit of it (or a flange, a valve), and when the thin one is a short piece
                    // inside a long thick one, it is the thin one that is wrong.
                    if (!along || Math.Max(da, db) > 0.5 * s.Radius || c.Radius > 0.85 * s.Radius) continue;
                    double sa, sb;
                    ToSegment(s.A, c.A, c.B, out sa);
                    ToSegment(s.B, c.A, c.B, out sb);
                    if (sa > -0.2 && sa < 1.2 && sb > -0.2 && sb < 1.2) drop[j] = i;
                    else if (ta > -0.1 && ta < 1.1 && tb > -0.1 && tb < 1.1) drop[i] = j;
                }
            if (drop.All(d => d < 0)) return;
            // the numbers of the cylinders that stay, and the points of the others go to what took their place
            var number = new int[cylinders.Count];
            var n = 0;
            for (var i = 0; i < cylinders.Count; i++) number[i] = drop[i] < 0 ? n++ : -1;
            for (var i = 0; i < w.N; i++)
            {
                if (w.Kind[i] != Pipe && w.Kind[i] != Shell) continue;
                var id = w.Id[i];
                var guard = 0;
                while (drop[id] >= 0 && guard++ < 8) id = drop[id];
                if (drop[id] >= 0) { w.Kind[i] = None; continue; }
                w.Kind[i] = cylinders[id].Radius <= o.PipeRadiusMax ? Pipe : Shell;
                w.Id[i] = number[id];
            }
            for (var i = cylinders.Count - 1; i >= 0; i--) if (drop[i] >= 0) cylinders.RemoveAt(i);
        }

        // ---- lines ----

        sealed class Stretch
        {
            public double[] A, B;
            public double Radius;
            public double Length => Len(Sub(B, A));
            public double[] Axis => Unit(Sub(B, A));
            /// <summary>What each end goes to: a bend to another run (and which end of it), or nothing.</summary>
            public int[] To = { -1, -1 }, ToEnd = { -1, -1 };
            public double[][] Corner = new double[2][];
            /// <summary>The run each end branches from (a tee), and where on its axis.</summary>
            public int[] Tee = { -1, -1 };
            public double[] End(int e) => e == 0 ? A : B;
        }

        /// <summary>The nearest places of two lines (p + s d and q + t e).</summary>
        static double Meet(double[] p, double[] d, double[] q, double[] e, out double s, out double t)
        {
            var r = Sub(p, q);
            double a = Dot(d, d), b = Dot(d, e), c = Dot(e, e), f = Dot(d, r), g = Dot(e, r);
            var den = a * c - b * b;
            if (Math.Abs(den) < 1e-12) { s = 0; t = g / c; }
            else { s = (b * g - c * f) / den; t = (a * g - b * f) / den; }
            return Len(Sub(Along(p, d, s), Along(q, e, t)));
        }

        /// <summary>
        /// Makes lines of the pipes: the runs of one diameter that follow one another along an axis
        /// are joined; two runs of one diameter whose axes cross near an end of each make a bend,
        /// with the corner where the axes cross; a run that ends beside the middle of another one
        /// branches from it.
        /// </summary>
        static List<ExtractedLine> Lines(List<Stretch> runs)
        {
            // runs along one axis
            for (var again = true; again;)
            {
                again = false;
                for (var i = 0; i < runs.Count && !again; i++)
                    for (var j = i + 1; j < runs.Count && !again; j++)
                    {
                        Stretch a = runs[i], b = runs[j];
                        var r = Math.Max(a.Radius, b.Radius);
                        if (Math.Abs(a.Radius - b.Radius) > 0.15 * r) continue;
                        var axis = a.Length >= b.Length ? a.Axis : b.Axis;
                        var other = a.Length >= b.Length ? b : a;
                        var main = a.Length >= b.Length ? a : b;
                        if (Math.Abs(Dot(axis, other.Axis)) < 0.995) continue;
                        var side = Math.Max(0.5 * r, 0.03);
                        double t0 = Dot(Sub(other.A, main.A), axis), t1 = Dot(Sub(other.B, main.A), axis);
                        double d0 = Len(Sub(other.A, Along(main.A, axis, t0))), d1 = Len(Sub(other.B, Along(main.A, axis, t1)));
                        if (d0 > side || d1 > side) continue;
                        double lo = Math.Min(t0, t1), hi = Math.Max(t0, t1), length = main.Length;
                        var gap = lo > length ? lo - length : hi < 0 ? -hi : 0;
                        if (gap > Math.Max(8 * r, 0.8)) continue;
                        double[] p, q;
                        Ends(axis, main.A, new[] { main.A, main.B, other.A, other.B }, out p, out q);
                        var total = a.Length + b.Length;
                        main.Radius = (a.Radius * a.Length + b.Radius * b.Length) / total;
                        main.A = p; main.B = q;
                        runs.Remove(other);
                        again = true;
                    }
            }
            // bends: the pairs of ends, the nearest first
            var pairs = new List<Tuple<double, int, int, int, int, double[]>>();
            for (var i = 0; i < runs.Count; i++)
                for (var j = i + 1; j < runs.Count; j++)
                {
                    Stretch a = runs[i], b = runs[j];
                    var r = Math.Max(a.Radius, b.Radius);
                    if (Math.Abs(a.Radius - b.Radius) > 0.2 * r || Math.Abs(Dot(a.Axis, b.Axis)) > 0.985) continue;
                    double s, t;
                    if (Meet(a.A, a.Axis, b.A, b.Axis, out s, out t) > Math.Max(r, 0.03)) continue;
                    var corner = Along(a.A, a.Axis, s);
                    var cb = Along(b.A, b.Axis, t);
                    corner = new[] { (corner[0] + cb[0]) / 2, (corner[1] + cb[1]) / 2, (corner[2] + cb[2]) / 2 };
                    var ea = s < a.Length / 2 ? 0 : 1;
                    var eb = t < b.Length / 2 ? 0 : 1;
                    double da = ea == 0 ? -s : s - a.Length, db = eb == 0 ? -t : t - b.Length;
                    var reach = Math.Max(8 * r, 0.5);
                    // the corner lies past the end of each run, or just inside it
                    if (da > reach || db > reach || da < -2 * r || db < -2 * r) continue;
                    pairs.Add(Tuple.Create(Math.Abs(da) + Math.Abs(db), i, ea, j, eb, corner));
                }
            foreach (var p in pairs.OrderBy(p => p.Item1))
            {
                Stretch a = runs[p.Item2], b = runs[p.Item4];
                if (a.To[p.Item3] >= 0 || b.To[p.Item5] >= 0) continue;
                a.To[p.Item3] = p.Item4; a.ToEnd[p.Item3] = p.Item5; a.Corner[p.Item3] = p.Item6;
                b.To[p.Item5] = p.Item2; b.ToEnd[p.Item5] = p.Item3; b.Corner[p.Item5] = p.Item6;
            }
            // tees: a free end beside the middle of another run
            for (var i = 0; i < runs.Count; i++)
                for (var e = 0; e < 2; e++)
                {
                    var a = runs[i];
                    if (a.To[e] >= 0) continue;
                    for (var j = 0; j < runs.Count; j++)
                    {
                        var b = runs[j];
                        if (j == i || b.Radius < 0.8 * a.Radius || Math.Abs(Dot(a.Axis, b.Axis)) > 0.87) continue;
                        double t;
                        var d = ToSegment(a.End(e), b.A, b.B, out t);
                        var margin = b.Radius / Math.Max(b.Length, 1e-9);
                        if (t <= margin || t >= 1 - margin || d > b.Radius + Math.Max(6 * a.Radius, 0.4)) continue;
                        double s, u;
                        if (Meet(a.A, a.Axis, b.A, b.Axis, out s, out u) > b.Radius) continue;
                        a.Tee[e] = j;
                        a.Corner[e] = Along(b.A, b.Axis, u);
                        break;
                    }
                }
            // lines: the runs that bends join, walked from a free end
            var lines = new List<ExtractedLine>();
            var used = new bool[runs.Count];
            var lineOf = new int[runs.Count];
            for (var pass = 0; pass < 2; pass++)
                for (var i = 0; i < runs.Count; i++)
                {
                    if (used[i]) continue;
                    var free = runs[i].To[0] < 0 ? 0 : runs[i].To[1] < 0 ? 1 : -1;
                    // the second pass takes the loops, which do not have a free end
                    if (free < 0 && pass == 0) continue;
                    var line = new ExtractedLine { Name = "Line " + (lines.Count + 1) };
                    var run = i;
                    var enter = free < 0 ? 0 : free;
                    double radius = 0, weight = 0;
                    var tees = new List<int>();
                    line.Path.Add(runs[i].Tee[enter] >= 0 ? runs[i].Corner[enter] : runs[i].End(enter));
                    while (run >= 0 && !used[run])
                    {
                        used[run] = true;
                        lineOf[run] = lines.Count;
                        var r = runs[run];
                        radius += r.Radius * r.Length; weight += r.Length;
                        line.Runs++;
                        for (var e = 0; e < 2; e++) if (r.Tee[e] >= 0) tees.Add(r.Tee[e]);
                        var leave = 1 - enter;
                        if (r.To[leave] >= 0)
                        {
                            line.Path.Add(r.Corner[leave]);
                            enter = r.ToEnd[leave];
                            run = r.To[leave];
                        }
                        else
                        {
                            line.Path.Add(r.Tee[leave] >= 0 ? r.Corner[leave] : r.End(leave));
                            run = -1;
                        }
                    }
                    line.Radius = weight > 0 ? radius / weight : 0;
                    for (var k = 0; k + 1 < line.Path.Count; k++) line.Length += CloudFit.Distance(line.Path[k], line.Path[k + 1]);
                    line.Bends = Math.Max(0, line.Path.Count - 2);
                    line.TeeRuns = tees;
                    var match = CloudFit.Nominal(2000 * line.Radius);
                    if (match != null) line.Nominal = match.Text();
                    lines.Add(line);
                }
            // the tees name the line they branch from
            foreach (var line in lines)
            {
                line.Tees = line.TeeRuns.Select(r => lines[lineOf[r]].Name).Distinct().ToList();
                line.TeeRuns = null;
            }
            return lines;
        }

        // ---- the whole extraction ----

        /// <summary>The distance from a point to the surface of a piece of equipment (negative inside a shell).</summary>
        static double ToEquipment(ExtractedEquipment e, double[] p)
        {
            var best = double.MaxValue;
            foreach (var c in e.Cylinders)
            {
                double t;
                best = Math.Min(best, ToSegment(p, c.A, c.B, out t) - c.Radius);
            }
            if (e.Sphere != null) best = Math.Min(best, CloudFit.Distance(p, e.Sphere.Centre) - e.Sphere.Radius);
            foreach (var b in e.Boxes)
            {
                double dx = Math.Max(Math.Max(b.Min[0] - p[0], p[0] - b.Max[0]), 0), dy = Math.Max(Math.Max(b.Min[1] - p[1], p[1] - b.Max[1]), 0), dz = Math.Max(Math.Max(b.Min[2] - p[2], p[2] - b.Max[2]), 0);
                best = Math.Min(best, Math.Sqrt(dx * dx + dy * dy + dz * dz));
            }
            return best;
        }

        static void Box(ExtractedEquipment e)
        {
            var min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            var max = new[] { double.MinValue, double.MinValue, double.MinValue };
            Action<double[], double> take = (p, r) =>
            {
                for (var k = 0; k < 3; k++) { min[k] = Math.Min(min[k], p[k] - r); max[k] = Math.Max(max[k], p[k] + r); }
            };
            foreach (var c in e.Cylinders)
            {
                var axis = Unit(Sub(c.B, c.A));
                foreach (var p in new[] { c.A, c.B })
                    for (var k = 0; k < 3; k++)
                    {
                        // the rim of an end reaches radius * sqrt(1 - axis[k]^2) along each direction
                        var r = c.Radius * Math.Sqrt(Math.Max(0, 1 - axis[k] * axis[k]));
                        min[k] = Math.Min(min[k], p[k] - r); max[k] = Math.Max(max[k], p[k] + r);
                    }
            }
            if (e.Sphere != null) take(e.Sphere.Centre, e.Sphere.Radius);
            foreach (var b in e.Boxes)
                for (var k = 0; k < 3; k++) { min[k] = Math.Min(min[k], b.Min[k]); max[k] = Math.Max(max[k], b.Max[k]); }
            e.Min = min; e.Max = max;
        }

        /// <summary>Runs the extraction on a cloud.</summary>
        public static CloudExtraction Run(CloudQuery q, ExtractOptions o = null)
        {
            o = o ?? new ExtractOptions();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var x = new CloudExtraction { Origin = (double[])q.Tree.Index.Origin.Clone(), Fingerprint = q.Tree.Index.Fingerprint };
            o.Progress?.Invoke("Reading the points...", 0);
            var w = Read(q, o);
            x.Points = w.N;
            x.Voxel = w.H;
            if (w.N < 1000) throw new InvalidOperationException("The point cloud has too few points for an extraction.");
            var lap = clock.Elapsed.TotalSeconds;
            Action<string> took = name =>
            {
                x.Phases[name] = Math.Round(clock.Elapsed.TotalSeconds - lap, 2);
                lap = clock.Elapsed.TotalSeconds;
            };
            took("read");
            o.Progress?.Invoke("Finding where the surfaces face...", 0.08);
            Normals(w, o);
            x.Noise = w.Noise;
            took("normals");
            o.Progress?.Invoke("Finding the ground...", 0.2);
            FindGround(w, x);
            took("ground");
            o.Progress?.Invoke("Finding walls and platforms...", 0.25);
            FindPlanes(w, q, x, o);
            took("planes");
            var cylinders = new List<ExtractedCylinder>();
            var spheres = new List<ExtractedSphere>();
            FindRounds(w, q, x, cylinders, spheres, o, 0.35, 0.9);
            took("rounds");
            o.Progress?.Invoke("Putting the lines together...", 0.9);
            Weed(w, cylinders, o);

            // shells along one axis are one piece of equipment (the sections of a column)
            var shells = cylinders.Where(c => c.Radius > o.PipeRadiusMax).ToList();
            var owner = new Dictionary<ExtractedCylinder, ExtractedEquipment>();
            foreach (var c in shells.OrderByDescending(c => c.Radius * Len(Sub(c.B, c.A))))
            {
                ExtractedEquipment home = null;
                var axis = Unit(Sub(c.B, c.A));
                foreach (var e in x.Equipment)
                {
                    var m = e.Cylinders[0];
                    var r = Math.Max(m.Radius, c.Radius);
                    var ma = Unit(Sub(m.B, m.A));
                    if (Math.Abs(Dot(axis, ma)) < 0.98) continue;
                    double s, t;
                    if (Meet(m.A, ma, c.A, axis, out s, out t) > 0.3 * r) continue;
                    double t0 = Dot(Sub(c.A, m.A), ma), t1 = Dot(Sub(c.B, m.A), ma), length = Len(Sub(m.B, m.A));
                    var gap = Math.Min(t0, t1) > length ? Math.Min(t0, t1) - length : Math.Max(t0, t1) < 0 ? -Math.Max(t0, t1) : 0;
                    if (gap > r) continue;
                    home = e;
                    break;
                }
                if (home == null) x.Equipment.Add(home = new ExtractedEquipment());
                home.Cylinders.Add(c);
                owner[c] = home;
            }
            // a sphere at the end of a shell is its head; the others are spherical tanks
            foreach (var s in spheres)
            {
                var head = false;
                foreach (var c in shells)
                {
                    double t;
                    var d = ToSegment(s.Centre, c.A, c.B, out t);
                    var ca = Unit(Sub(c.B, c.A));
                    var axisOff = Len(Sub(s.Centre, Along(c.A, ca, Dot(Sub(s.Centre, c.A), ca))));
                    if (axisOff < 0.5 * c.Radius && d < s.Radius + 0.5 * c.Radius && s.Radius < 4 * c.Radius) { head = true; break; }
                }
                if (head)
                {
                    // its points are the shell's
                    var index = spheres.IndexOf(s);
                    for (var i = 0; i < w.N; i++)
                        if (w.Kind[i] == Ball && w.Id[i] == index) w.Kind[i] = Shell;
                }
                if (head || s.Radius < 0.75) continue;
                x.Equipment.Add(new ExtractedEquipment { Sphere = s });
            }
            // the pipes; a short one that stands on a shell is a nozzle or a leg of it
            var runs = cylinders.Where(c => c.Radius <= o.PipeRadiusMax).Select(c => new Stretch { A = c.A, B = c.B, Radius = c.Radius }).ToList();
            var lines = Lines(runs);
            // A run of 8" or more that is short for its diameter (40 diameters), alone (no bend to a
            // run of its size), that does not branch from a line, and that has an end closed is the
            // shell of something small: an exchanger, a filter, the motor of a pump. One that three
            // lines or more branch from is a header (a manifold with a cap).
            lines.RemoveAll(l => l.Length < Math.Max(3 * l.Radius, 0.1));
            var branches = lines.SelectMany(l => l.Tees).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
            var headers = new HashSet<string>(branches.Keys);
            var manifolds = new HashSet<string>(branches.Where(kv => kv.Value >= 3).Select(kv => kv.Key));
            var left = new List<ExtractedLine>();
            var shells2 = new HashSet<string>();
            foreach (var line in lines)
            {
                var small = false;
                if (line.Runs == 1 && line.Radius >= 0.09 && line.Length <= 80 * line.Radius && line.Tees.Count == 0 && !manifolds.Contains(line.Name))
                {
                    var along = Unit(Sub(line.Path[1], line.Path[0]));
                    var density = Density(w, line.Path[0], line.Path[1], line.Radius);
                    small = Closed(w, line.Path[1], along, line.Radius, density) || Closed(w, line.Path[0], new[] { -along[0], -along[1], -along[2] }, line.Radius, density);
                }
                if (small)
                {
                    var e = new ExtractedEquipment { Minor = true };
                    e.Cylinders.Add(new ExtractedCylinder { A = line.Path[0], B = line.Path[1], Radius = line.Radius });
                    x.Equipment.Add(e);
                    shells2.Add(line.Name);
                }
                else left.Add(line);
            }
            foreach (var e in x.Equipment) Box(e);
            // small shells that touch are one thing (the casing and the motor of a pump)
            for (var again = true; again;)
            {
                again = false;
                for (var i = 0; i < x.Equipment.Count && !again; i++)
                    for (var j = i + 1; j < x.Equipment.Count && !again; j++)
                    {
                        ExtractedEquipment a = x.Equipment[i], b = x.Equipment[j];
                        if (!a.Minor || !b.Minor) continue;
                        var apart = 0.0;
                        for (var k = 0; k < 3; k++) apart = Math.Max(apart, Math.Max(a.Min[k] - b.Max[k], b.Min[k] - a.Max[k]));
                        if (apart > 0.15) continue;
                        a.Cylinders.AddRange(b.Cylinders);
                        x.Equipment.RemoveAt(j);
                        Box(a);
                        again = true;
                    }
            }
            foreach (var line in left)
            {
                var nozzle = false;
                // what it branched from is not a line any more
                line.Tees.RemoveAll(t => shells2.Contains(t));
                if (line.Runs == 1 && line.Tees.Count == 0 && !headers.Contains(line.Name) && line.Length <= Math.Max(1.2, 20 * line.Radius))
                    foreach (var e in x.Equipment)
                        if (ToEquipment(e, line.Path[0]) < 0.25 + line.Radius || ToEquipment(e, line.Path[line.Path.Count - 1]) < 0.25 + line.Radius)
                        {
                            e.Nozzles.Add(new ExtractedCylinder { A = line.Path[0], B = line.Path[1], Radius = line.Radius });
                            nozzle = true;
                            break;
                        }
                if (!nozzle) x.Lines.Add(line);
            }

            o.Progress?.Invoke("Gathering what is left into bodies...", 0.93);
            Bodies(w, x, o);

            // names, and what each line ends at
            int vessels = 0, columns = 0, drums = 0, balls = 0, bodies = 0;
            foreach (var e in x.Equipment)
            {
                Box(e);
                // a small shell with a larger body round it (the motor on the skid of a pump) is a body
                var shaped = e.Cylinders.Count > 0 && (!e.Minor || e.Boxes.Count == 0
                    || e.Cylinders.Max(c => Len(Sub(c.B, c.A))) >= 0.6 * Math.Max(e.Max[0] - e.Min[0], Math.Max(e.Max[1] - e.Min[1], e.Max[2] - e.Min[2])));
                if (e.Sphere != null) { e.Kind = "sphere"; e.Name = "Sphere " + ++balls; }
                else if (shaped)
                {
                    var c = e.Cylinders[0];
                    var axis = Unit(Sub(c.B, c.A));
                    double length = 0, radius = 0;
                    foreach (var k in e.Cylinders) { length += Len(Sub(k.B, k.A)); radius = Math.Max(radius, k.Radius); }
                    if (Math.Abs(axis[2]) < 0.5) { e.Kind = "drum"; e.Name = "Horizontal vessel " + ++drums; }
                    else if (length >= 10 * radius) { e.Kind = "column"; e.Name = "Column " + ++columns; }
                    else { e.Kind = "vessel"; e.Name = "Vessel " + ++vessels; }
                }
                else { e.Kind = "body"; e.Name = "Body " + ++bodies; }
            }
            var ground = x.Ground == null ? double.NaN : x.Ground.Point[2];
            var posts = new List<ExtractedLine>();
            foreach (var line in x.Lines)
            {
                var ends = new[] { line.Path[0], line.Path[line.Path.Count - 1] };
                for (var k = 0; k < 2; k++)
                {
                    ExtractedEquipment near = null;
                    var best = Math.Max(0.6, 4 * line.Radius);
                    foreach (var e in x.Equipment)
                    {
                        var d = ToEquipment(e, ends[k]);
                        if (d < best) { best = d; near = e; }
                    }
                    if (near == null) continue;
                    // The line reaches the equipment when its last run leads into it, and then it goes
                    // on to it; or when it ends on it. A line that only passes beside it does not.
                    var at = k == 0 ? 0 : line.Path.Count - 1;
                    var before = k == 0 ? 1 : line.Path.Count - 2;
                    var dir = Unit(Sub(line.Path[at], line.Path[before]));
                    var reach = Math.Max(best, 0) + 0.08;
                    var further = Along(line.Path[at], dir, reach);
                    if (ToEquipment(near, further) < 0.03)
                    {
                        line.Length += reach;
                        line.Path[at] = further;
                    }
                    else if (best > 0.15) continue;
                    if (k == 0) line.From = near.Name; else line.To = near.Name;
                }
                // A thin upright run that stands on the ground and does not go on to anything is a
                // post, a leg or the rail of a ladder: a pipe does not end open at the floor.
                if (line.Runs == 1 && line.Tees.Count == 0 && !headers.Contains(line.Name) && line.From == null && line.To == null && !double.IsNaN(ground))
                {
                    var up = Unit(Sub(line.Path[1], line.Path[0]));
                    var low = Math.Min(line.Path[0][2], line.Path[1][2]);
                    if (Math.Abs(up[2]) > 0.95 && low - ground < 0.25) posts.Add(line);
                }
            }
            foreach (var post in posts) x.Lines.Remove(post);
            x.Posts = posts.Count;
            // the lines that stay are numbered again, and the branches follow
            var renamed = new Dictionary<string, string>();
            for (var i = 0; i < x.Lines.Count; i++) renamed[x.Lines[i].Name] = "Line " + (i + 1);
            foreach (var line in x.Lines)
            {
                line.Name = renamed[line.Name];
                line.Tees = line.Tees.Where(t => renamed.ContainsKey(t)).Select(t => renamed[t]).Distinct().ToList();
            }
            took("lines and bodies");
            x.Seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
            x.Labels = w;
            o.Progress?.Invoke("Done.", 1);
            return x;
        }

        /// <summary>
        /// The points that are still free, gathered by nearness (cells of 10 cm that touch). A
        /// cluster beside a shell is part of it (a head, a skirt, a saddle), one beside a pipe is a
        /// fitting of the line (a bend, a valve, a flange), and another one of at least 40 cm is a
        /// body: a pump, a compressor, a box that does not have a primitive.
        /// </summary>
        static void Bodies(Work w, CloudExtraction x, ExtractOptions o)
        {
            const double cell = 0.1;
            var cells = new Dictionary<long, List<int>>();
            for (var i = 0; i < w.N; i++)
            {
                if (w.Kind[i] != None) continue;
                var key = Key((int)Math.Floor(w.X[i] / cell), (int)Math.Floor(w.Y[i] / cell), (int)Math.Floor(w.Z[i] / cell));
                List<int> list;
                if (!cells.TryGetValue(key, out list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
            var done = new HashSet<long>();
            var shells = x.Equipment.Where(e => e.Cylinders.Count > 0 || e.Sphere != null).ToList();
            foreach (var start in cells.Keys.ToList())
            {
                if (!done.Add(start)) continue;
                o.Cancel.ThrowIfCancellationRequested();
                var comp = new List<long>();
                var stack = new Stack<long>();
                stack.Push(start);
                while (stack.Count > 0)
                {
                    var k = stack.Pop();
                    comp.Add(k);
                    int ix = (int)((k >> 42) & 0x1FFFFF) - (1 << 20), iy = (int)((k >> 21) & 0x1FFFFF) - (1 << 20), iz = (int)(k & 0x1FFFFF) - (1 << 20);
                    for (var dx = -1; dx <= 1; dx++)
                        for (var dy = -1; dy <= 1; dy++)
                            for (var dz = -1; dz <= 1; dz++)
                            {
                                var nk = Key(ix + dx, iy + dy, iz + dz);
                                if (cells.ContainsKey(nk) && done.Add(nk)) stack.Push(nk);
                            }
                }
                var min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
                var max = new[] { double.MinValue, double.MinValue, double.MinValue };
                var count = 0;
                foreach (var k in comp)
                    foreach (var i in cells[k])
                    {
                        count++;
                        min[0] = Math.Min(min[0], w.X[i]); max[0] = Math.Max(max[0], w.X[i]);
                        min[1] = Math.Min(min[1], w.Y[i]); max[1] = Math.Max(max[1], w.Y[i]);
                        min[2] = Math.Min(min[2], w.Z[i]); max[2] = Math.Max(max[2], w.Z[i]);
                    }
                var big = Math.Max(max[0] - min[0], Math.Max(max[1] - min[1], max[2] - min[2]));
                var mid = new[] { (min[0] + max[0]) / 2, (min[1] + max[1]) / 2, (min[2] + max[2]) / 2 };
                byte kind = None;
                var id = -1;
                for (var e = 0; e < shells.Count && kind == None; e++)
                {
                    var s = shells[e];
                    if (s.Minor)
                    {
                        // what touches a small shell is its own: the saddles, the skid, the casing
                        if (big > 3 || ToEquipment(s, mid) > 0.5 * big + 0.15) continue;
                        s.Boxes.Add(new ExtractedBox { Min = min, Max = max });
                        kind = Body; id = e;
                        continue;
                    }
                    var size = s.Sphere != null ? s.Sphere.Radius : s.Cylinders.Max(c => c.Radius);
                    // beside it and small; or round it, under it or over it (a platform, a saddle, a skirt): its middle is within the plan of the shell
                    var within = mid[0] >= s.Min[0] && mid[0] <= s.Max[0] && mid[1] >= s.Min[1] && mid[1] <= s.Max[1] && mid[2] >= s.Min[2] - 0.5 * big - 0.3 && mid[2] <= s.Max[2] + 0.5 * big + 0.3;
                    if (big <= 3 * size && ToEquipment(s, mid) <= 0.5 * big + 0.3 || within && big <= 12 * size) { kind = s.Sphere != null ? Ball : Shell; id = e; }
                }
                for (var l = 0; l < x.Lines.Count && kind == None; l++)
                {
                    var line = x.Lines[l];
                    if (big > Math.Max(10 * line.Radius, 0.8)) continue;
                    for (var k = 0; k + 1 < line.Path.Count; k++)
                    {
                        double t;
                        if (ToSegment(mid, line.Path[k], line.Path[k + 1], out t) > line.Radius + 0.5 * big + 0.15) continue;
                        kind = Fitting; id = l;
                        line.Fittings++;
                        break;
                    }
                }
                if (kind == None && big <= 2)
                {
                    // a short loop or a pair of bends between two lines: the ends of two lines lie in it
                    var ends = 0;
                    var first = -1;
                    for (var l = 0; l < x.Lines.Count; l++)
                        foreach (var end in new[] { x.Lines[l].Path[0], x.Lines[l].Path[x.Lines[l].Path.Count - 1] })
                            if (Enumerable.Range(0, 3).All(k => end[k] >= min[k] - 0.2 && end[k] <= max[k] + 0.2)) { ends++; if (first < 0) first = l; }
                    if (ends >= 2) { kind = Fitting; id = first; x.Lines[first].Fittings++; }
                }
                // a body has two sides of some size: a bar, a rail or a cable is not equipment
                var sides = new[] { max[0] - min[0], max[1] - min[1], max[2] - min[2] }.OrderBy(v => v).ToArray();
                if (kind == None && big >= 0.4 && sides[1] >= 0.3 && count >= 80)
                {
                    kind = Body;
                    id = x.Equipment.Count;
                    var body = new ExtractedEquipment();
                    body.Boxes.Add(new ExtractedBox { Min = min, Max = max });
                    x.Equipment.Add(body);
                }
                if (kind == None) continue;
                foreach (var k in comp)
                    foreach (var i in cells[k]) { w.Kind[i] = kind; w.Id[i] = id; }
            }
        }

        /// <summary>
        /// What a point of the cloud is, by the extraction (see the kinds of <see cref="CloudClass"/>):
        /// the class of the nearest point the extraction worked on, within three spacings.
        /// </summary>
        internal static byte ClassAt(object labels, double x, double y, double z)
        {
            var w = (Work)labels;
            var g = w.Near;
            int cx = g.At(x), cy = g.At(y), cz = g.At(z);
            var best = double.MaxValue;
            byte kind = None;
            for (var ix = cx - 1; ix <= cx + 1; ix++)
                for (var iy = cy - 1; iy <= cy + 1; iy++)
                    for (var iz = cz - 1; iz <= cz + 1; iz++)
                    {
                        int from, to;
                        if (!g.Range(ix, iy, iz, out from, out to)) continue;
                        for (var k = from; k < to; k++)
                        {
                            var j = g.Order[k];
                            double dx = w.X[j] - x, dy = w.Y[j] - y, dz = w.Z[j] - z;
                            var d = dx * dx + dy * dy + dz * dz;
                            if (d < best) { best = d; kind = w.Kind[j]; }
                        }
                    }
            return kind;
        }
    }
}
