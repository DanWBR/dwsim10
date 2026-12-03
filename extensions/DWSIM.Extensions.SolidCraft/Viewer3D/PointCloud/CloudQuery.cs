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

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// Looks for points in the cache of a cloud without loading it: the points near a place, round
    /// a line, or under a ray of the view. The coordinates are in the frame of the file, counted
    /// from the origin of the cloud (<see cref="CloudIndex.Origin"/>), so that site coordinates
    /// keep their millimetres; <see cref="ToFile"/> and <see cref="FromFile"/> go back and forth.
    /// A search over a wide place reads the thinned nodes of the tree instead of its leaves, so
    /// its cost goes with the points it asks for and not with the size of the place.
    /// </summary>
    public sealed class CloudQuery
    {
        readonly CloudOctree _tree;
        readonly Dictionary<int, float[]> _nodes = new Dictionary<int, float[]>();
        readonly Queue<int> _order = new Queue<int>();
        const int Kept = 96;

        public CloudQuery(CloudOctree tree) { _tree = tree; }

        public CloudOctree Tree => _tree;

        public double[] FromFile(double[] p) => new[] { p[0] - _tree.Index.Origin[0], p[1] - _tree.Index.Origin[1], p[2] - _tree.Index.Origin[2] };
        public double[] ToFile(double[] p) => new[] { p[0] + _tree.Index.Origin[0], p[1] + _tree.Index.Origin[1], p[2] + _tree.Index.Origin[2] };

        /// <summary>The distance between the points of a node, as the builder thinned it.</summary>
        public double Spacing(int node) => _tree.Index.Side / CloudOctreeBuilder.SampleGrid / (1 << Math.Min(30, _tree.Nodes[node].Level));

        /// <summary>The points of a node, from its centre; the last nodes read are kept.</summary>
        float[] Points(int node)
        {
            lock (_nodes)
            {
                float[] xyz;
                if (_nodes.TryGetValue(node, out xyz)) return xyz;
                byte[] rgba = null;
                xyz = null;
                _tree.ReadNode(node, ref xyz, ref rgba);
                _nodes[node] = xyz;
                _order.Enqueue(node);
                while (_order.Count > Kept) _nodes.Remove(_order.Dequeue());
                return xyz;
            }
        }

        static double BoxDistance2(CloudNode n, double x, double y, double z)
        {
            double dx = x < n.Min[0] ? n.Min[0] - x : x > n.Max[0] ? x - n.Max[0] : 0;
            double dy = y < n.Min[1] ? n.Min[1] - y : y > n.Max[1] ? y - n.Max[1] : 0;
            double dz = z < n.Min[2] ? n.Min[2] - z : z > n.Max[2] ? z - n.Max[2] : 0;
            return dx * dx + dy * dy + dz * dz;
        }

        /// <summary>
        /// The nodes that hold the points of a ball at a spacing: a node is taken when its points
        /// are at least that close together or it is a leaf; otherwise its children are looked at.
        /// </summary>
        void Nodes(double[] c, double radius, double spacing, List<int> into)
        {
            var stack = new Stack<int>();
            stack.Push(_tree.Index.Root);
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                var n = _tree.Nodes[i];
                if (n.Count == 0 || BoxDistance2(n, c[0], c[1], c[2]) > radius * radius) continue;
                if (n.Leaf || Spacing(i) <= spacing) { into.Add(i); continue; }
                foreach (var k in n.Children) if (k >= 0) stack.Push(k);
            }
        }

        /// <summary>
        /// Adds the points within a radius of a place to a list (x, y, z after each other), read at
        /// a spacing (0 for every point of the cloud). Returns how many it added.
        /// </summary>
        public int Sphere(double[] centre, double radius, double spacing, List<double> into)
        {
            var nodes = new List<int>();
            Nodes(centre, radius, spacing, nodes);
            var r2 = radius * radius;
            var added = 0;
            foreach (var i in nodes)
            {
                var n = _tree.Nodes[i];
                var xyz = Points(i);
                double ox = n.Centre[0] - centre[0], oy = n.Centre[1] - centre[1], oz = n.Centre[2] - centre[2];
                for (int k = 0, at = 0; k < n.Count; k++, at += 3)
                {
                    double x = xyz[at] + ox, y = xyz[at + 1] + oy, z = xyz[at + 2] + oz;
                    if (x * x + y * y + z * z > r2) continue;
                    into.Add(x + centre[0]); into.Add(y + centre[1]); into.Add(z + centre[2]);
                    added++;
                }
            }
            return added;
        }

        /// <summary>
        /// Adds the points round a stretch of a line: between the planes across it at a and at b, and
        /// between two distances from it. Read at a spacing, as <see cref="Sphere"/>.
        /// </summary>
        public int Tube(double[] a, double[] b, double near, double far, double spacing, List<double> into)
        {
            double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2];
            var length = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            if (!(length > 0)) return 0;
            ux /= length; uy /= length; uz /= length;
            var mid = new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 };
            var nodes = new List<int>();
            Nodes(mid, Math.Sqrt(length * length / 4 + far * far), spacing, nodes);
            double near2 = near * near, far2 = far * far;
            var added = 0;
            foreach (var i in nodes)
            {
                var n = _tree.Nodes[i];
                var xyz = Points(i);
                double ox = n.Centre[0] - a[0], oy = n.Centre[1] - a[1], oz = n.Centre[2] - a[2];
                for (int k = 0, at = 0; k < n.Count; k++, at += 3)
                {
                    double x = xyz[at] + ox, y = xyz[at + 1] + oy, z = xyz[at + 2] + oz;
                    var t = x * ux + y * uy + z * uz;
                    if (t < 0 || t > length) continue;
                    var d2 = x * x + y * y + z * z - t * t;
                    if (d2 < near2 || d2 > far2) continue;
                    into.Add(x + a[0]); into.Add(y + a[1]); into.Add(z + a[2]);
                    added++;
                }
            }
            return added;
        }

        /// <summary>
        /// The point of the cloud a ray of the view lands on: the first place along the ray where
        /// at least three points lie within the ray's width (a width at the eye plus a widening
        /// with the distance, as a pixel of a perspective view has), and there the point closest
        /// to the ray. A lone point in front of a surface (noise, dust) does not catch the ray.
        /// keep, when given, says which points count (the cuts of the window). Null when the ray
        /// misses the cloud.
        /// </summary>
        public double[] Pick(double[] origin, double[] direction, double width, double widening, Func<double, double, double, bool> keep = null)
        {
            double dl = Math.Sqrt(direction[0] * direction[0] + direction[1] * direction[1] + direction[2] * direction[2]);
            if (!(dl > 0)) return null;
            double ux = direction[0] / dl, uy = direction[1] / dl, uz = direction[2] / dl;
            // the leaves the ray goes through, the nearest first
            var hits = new List<KeyValuePair<double, int>>();
            var stack = new Stack<int>();
            stack.Push(_tree.Index.Root);
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                var n = _tree.Nodes[i];
                if (n.Count == 0) continue;
                // the ray against the node's box, made larger by the ray's width at the far side of the box
                double cx = (n.Min[0] + n.Max[0]) / 2 - origin[0], cy = (n.Min[1] + n.Max[1]) / 2 - origin[1], cz = (n.Min[2] + n.Max[2]) / 2 - origin[2];
                double hx = (n.Max[0] - n.Min[0]) / 2.0, hy = (n.Max[1] - n.Min[1]) / 2.0, hz = (n.Max[2] - n.Min[2]) / 2.0;
                var reach = Math.Sqrt(cx * cx + cy * cy + cz * cz) + Math.Sqrt(hx * hx + hy * hy + hz * hz);
                var grow = width + widening * reach;
                double t0 = double.NegativeInfinity, t1 = double.PositiveInfinity;
                if (!Slab(cx, hx + grow, ux, ref t0, ref t1) || !Slab(cy, hy + grow, uy, ref t0, ref t1) || !Slab(cz, hz + grow, uz, ref t0, ref t1) || t1 < 0) continue;
                if (n.Leaf) { hits.Add(new KeyValuePair<double, int>(Math.Max(t0, 0), i)); continue; }
                foreach (var k in n.Children) if (k >= 0) stack.Push(k);
            }
            hits.Sort((p, q) => p.Key.CompareTo(q.Key));
            var found = new List<double[]>();   // t, distance from the ray, x, y, z
            var best = double.PositiveInfinity;
            foreach (var hit in hits)
            {
                // the leaves further than a landing already found cannot change it
                if (hit.Key > best) break;
                var n = _tree.Nodes[hit.Value];
                var xyz = Points(hit.Value);
                double ox = n.Centre[0] - origin[0], oy = n.Centre[1] - origin[1], oz = n.Centre[2] - origin[2];
                for (int k = 0, at = 0; k < n.Count; k++, at += 3)
                {
                    double x = xyz[at] + ox, y = xyz[at + 1] + oy, z = xyz[at + 2] + oz;
                    var t = x * ux + y * uy + z * uz;
                    if (t < 0) continue;
                    var d2 = x * x + y * y + z * z - t * t;
                    var w = width + widening * t;
                    if (d2 > w * w) continue;
                    if (keep != null && !keep(x + origin[0], y + origin[1], z + origin[2])) continue;
                    found.Add(new[] { t, Math.Sqrt(Math.Max(d2, 0)), x + origin[0], y + origin[1], z + origin[2] });
                }
                var landing = Landing(found, width, widening);
                if (landing != null) best = Math.Min(best, landing[0] + 4 * (width + widening * landing[0]));
            }
            var at2 = Landing(found, width, widening);
            return at2 == null ? null : new[] { at2[2], at2[3], at2[4] };
        }

        static bool Slab(double centre, double half, double u, ref double t0, ref double t1)
        {
            if (Math.Abs(u) < 1e-12) return Math.Abs(centre) <= half;
            double a = (centre - half) / u, b = (centre + half) / u;
            if (a > b) { var s = a; a = b; b = s; }
            if (a > t0) t0 = a;
            if (b < t1) t1 = b;
            return t0 <= t1;
        }

        /// <summary>Among the points near a ray, the first three that lie close together along it, and of those the one nearest the ray.</summary>
        static double[] Landing(List<double[]> found, double width, double widening)
        {
            if (found.Count == 0) return null;
            found.Sort((p, q) => p[0].CompareTo(q[0]));
            for (var i = 0; i < found.Count; i++)
            {
                var depth = Math.Max(4 * (width + widening * found[i][0]), 0.02);
                var last = i;
                while (last + 1 < found.Count && found[last + 1][0] - found[i][0] <= depth) last++;
                if (last - i + 1 < 3 && found.Count >= 3) continue;
                var best = found[i];
                for (var k = i; k <= last; k++) if (found[k][1] < best[1]) best = found[k];
                return best;
            }
            // fewer than three points anywhere near the ray: the first one
            return found[0];
        }
    }
}
