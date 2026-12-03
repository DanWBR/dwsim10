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
using System.Threading.Tasks;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    public enum ScanShapeKind { Cylinder, Box, Sphere, Head, Ground }

    /// <summary>
    /// One solid of the plant a synthetic scan is made from, in metres with Z up. It is also the
    /// answer a fit or an extraction is checked against: every point of the scan says which shape
    /// it lies on.
    /// </summary>
    public class ScanShape
    {
        public ScanShapeKind Kind;
        /// <summary>The tag of the equipment, or the name of the line.</summary>
        public string Owner;
        public string Part;
        public bool IsPipe;
        /// <summary>A cylinder without its two flat ends: a length of pipe, which is a tube and not a closed shell.</summary>
        public bool OpenEnds;
        /// <summary>Cylinder and head: the centre of the base. Box and sphere: the centre.</summary>
        public double[] Point = new double[3];
        /// <summary>Cylinder and head: the unit axis.</summary>
        public double[] Axis = { 0, 0, 1 };
        public double Radius;
        /// <summary>Cylinder: the length along the axis. Head: its depth.</summary>
        public double Height;
        /// <summary>Box: half its sizes along X, Y and Z.</summary>
        public double[] Half = new double[3];
        public byte R = 160, G = 160, B = 160;

        internal double[] Min = new double[3], Max = new double[3];

        internal void Bound()
        {
            switch (Kind)
            {
                case ScanShapeKind.Box:
                    for (var k = 0; k < 3; k++) { Min[k] = Point[k] - Half[k]; Max[k] = Point[k] + Half[k]; }
                    break;
                case ScanShapeKind.Sphere:
                    for (var k = 0; k < 3; k++) { Min[k] = Point[k] - Radius; Max[k] = Point[k] + Radius; }
                    break;
                case ScanShapeKind.Ground:
                    Min = new[] { double.MinValue, double.MinValue, Point[2] };
                    Max = new[] { double.MaxValue, double.MaxValue, Point[2] };
                    break;
                default:
                    for (var k = 0; k < 3; k++)
                    {
                        var end = Point[k] + Axis[k] * Height;
                        // a disc of the radius, square to the axis, reaches this far along k
                        var reach = Radius * Math.Sqrt(Math.Max(0, 1 - Axis[k] * Axis[k]));
                        Min[k] = Math.Min(Point[k], end) - reach;
                        Max[k] = Math.Max(Point[k], end) + reach;
                    }
                    break;
            }
        }

        /// <summary>
        /// The distance from a point to the surface of the solid, metres: negative inside it. A
        /// length of pipe counts as a solid bar, and the distance to a head is taken along the
        /// line to its centre, which is within a few percent of the true one for the usual heads.
        /// </summary>
        public double Distance(double x, double y, double z)
        {
            double cx = x - Point[0], cy = y - Point[1], cz = z - Point[2];
            switch (Kind)
            {
                case ScanShapeKind.Ground:
                    return cz;
                case ScanShapeKind.Sphere:
                    return Math.Sqrt(cx * cx + cy * cy + cz * cz) - Radius;
                case ScanShapeKind.Box:
                    {
                        double qx = Math.Abs(cx) - Half[0], qy = Math.Abs(cy) - Half[1], qz = Math.Abs(cz) - Half[2];
                        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0), oz = Math.Max(qz, 0);
                        return Math.Sqrt(ox * ox + oy * oy + oz * oz) + Math.Min(Math.Max(qx, Math.Max(qy, qz)), 0);
                    }
                case ScanShapeKind.Cylinder:
                    {
                        var a = cx * Axis[0] + cy * Axis[1] + cz * Axis[2];
                        var rho = Math.Sqrt(Math.Max(0, cx * cx + cy * cy + cz * cz - a * a));
                        double dr = rho - Radius, da = Math.Max(-a, a - Height);
                        double or = Math.Max(dr, 0), oa = Math.Max(da, 0);
                        return Math.Sqrt(or * or + oa * oa) + Math.Min(Math.Max(dr, da), 0);
                    }
                default:
                    {
                        var a = cx * Axis[0] + cy * Axis[1] + cz * Axis[2];
                        var rho = Math.Sqrt(Math.Max(0, cx * cx + cy * cy + cz * cz - a * a));
                        if (a < 0 || Height <= 0 || Radius <= 0)
                        {
                            var or = Math.Max(rho - Radius, 0);
                            return Math.Sqrt(or * or + a * a);
                        }
                        var length = Math.Sqrt(rho * rho + a * a);
                        if (length < 1e-9) return 0;
                        var f = Math.Sqrt(rho * rho / (Radius * Radius) + a * a / (Height * Height));
                        // inside, the flat base of the head may be nearer than its dome
                        return Math.Max(length * (1 - 1 / f), -a);
                    }
            }
        }

        /// <summary>The distance along a ray to the shape, and the surface normal there; false when the ray misses it.</summary>
        internal bool Hit(double ox, double oy, double oz, double dx, double dy, double dz, out double t, out double nx, out double ny, out double nz)
        {
            t = double.MaxValue; nx = ny = 0; nz = 1;
            const double eps = 1e-6;
            switch (Kind)
            {
                case ScanShapeKind.Ground:
                    {
                        if (Math.Abs(dz) < 1e-12) return false;
                        var tg = (Point[2] - oz) / dz;
                        if (tg <= eps) return false;
                        t = tg;
                        return true;
                    }
                case ScanShapeKind.Sphere:
                    {
                        double cx = ox - Point[0], cy = oy - Point[1], cz = oz - Point[2];
                        var b = cx * dx + cy * dy + cz * dz;
                        var c = cx * cx + cy * cy + cz * cz - Radius * Radius;
                        var disc = b * b - c;
                        if (disc < 0) return false;
                        var ts = -b - Math.Sqrt(disc);
                        if (ts <= eps) return false;
                        t = ts;
                        nx = (cx + ts * dx) / Radius; ny = (cy + ts * dy) / Radius; nz = (cz + ts * dz) / Radius;
                        return true;
                    }
                case ScanShapeKind.Box:
                    {
                        double t0 = eps, t1 = double.MaxValue;
                        var axis = -1;
                        var sign = 0.0;
                        var o = new[] { ox, oy, oz };
                        var d = new[] { dx, dy, dz };
                        for (var k = 0; k < 3; k++)
                        {
                            double lo = Point[k] - Half[k], hi = Point[k] + Half[k];
                            if (Math.Abs(d[k]) < 1e-12) { if (o[k] < lo || o[k] > hi) return false; continue; }
                            double ta = (lo - o[k]) / d[k], tb = (hi - o[k]) / d[k];
                            var s = -1.0;
                            if (ta > tb) { var x = ta; ta = tb; tb = x; s = 1; }
                            if (ta > t0) { t0 = ta; axis = k; sign = s; }
                            if (tb < t1) t1 = tb;
                            if (t0 > t1) return false;
                        }
                        if (axis < 0) return false; // the ray starts inside the box
                        t = t0;
                        nx = axis == 0 ? sign : 0; ny = axis == 1 ? sign : 0; nz = axis == 2 ? sign : 0;
                        return true;
                    }
                case ScanShapeKind.Cylinder:
                    {
                        double cx = ox - Point[0], cy = oy - Point[1], cz = oz - Point[2];
                        var da = dx * Axis[0] + dy * Axis[1] + dz * Axis[2];
                        var oa = cx * Axis[0] + cy * Axis[1] + cz * Axis[2];
                        double px = cx - oa * Axis[0], py = cy - oa * Axis[1], pz = cz - oa * Axis[2];
                        double qx = dx - da * Axis[0], qy = dy - da * Axis[1], qz = dz - da * Axis[2];
                        var a = qx * qx + qy * qy + qz * qz;
                        var found = false;
                        if (a > 1e-14)
                        {
                            var b = px * qx + py * qy + pz * qz;
                            var c = px * px + py * py + pz * pz - Radius * Radius;
                            var disc = b * b - a * c;
                            if (disc >= 0)
                            {
                                var ts = (-b - Math.Sqrt(disc)) / a;
                                var along = oa + ts * da;
                                if (ts > eps && along >= 0 && along <= Height)
                                {
                                    t = ts;
                                    nx = (px + ts * qx) / Radius; ny = (py + ts * qy) / Radius; nz = (pz + ts * qz) / Radius;
                                    found = true;
                                }
                            }
                        }
                        if (Math.Abs(da) > 1e-12 && !OpenEnds)
                        {
                            // the two flat ends
                            for (var end = 0; end < 2; end++)
                            {
                                var te = ((end == 0 ? 0 : Height) - oa) / da;
                                if (te <= eps || te >= t) continue;
                                double rx = px + te * qx, ry = py + te * qy, rz = pz + te * qz;
                                if (rx * rx + ry * ry + rz * rz > Radius * Radius) continue;
                                t = te;
                                var s = end == 0 ? -1 : 1;
                                nx = s * Axis[0]; ny = s * Axis[1]; nz = s * Axis[2];
                                found = true;
                            }
                        }
                        return found;
                    }
                default:
                    {
                        // a half spheroid: stretched along the axis by radius / depth it is a sphere
                        if (Height <= 0 || Radius <= 0) return false;
                        var k = Radius / Height;
                        double cx = ox - Point[0], cy = oy - Point[1], cz = oz - Point[2];
                        var da = dx * Axis[0] + dy * Axis[1] + dz * Axis[2];
                        var oa = cx * Axis[0] + cy * Axis[1] + cz * Axis[2];
                        double sx = cx + (k - 1) * oa * Axis[0], sy = cy + (k - 1) * oa * Axis[1], sz = cz + (k - 1) * oa * Axis[2];
                        double ex = dx + (k - 1) * da * Axis[0], ey = dy + (k - 1) * da * Axis[1], ez = dz + (k - 1) * da * Axis[2];
                        var a = ex * ex + ey * ey + ez * ez;
                        var b = sx * ex + sy * ey + sz * ez;
                        var c = sx * sx + sy * sy + sz * sz - Radius * Radius;
                        var disc = b * b - a * c;
                        if (disc < 0) return false;
                        var root = Math.Sqrt(disc);
                        foreach (var ts in new[] { (-b - root) / a, (-b + root) / a })
                        {
                            if (ts <= eps || oa + ts * da < 0) continue;
                            t = ts;
                            // the normal of the stretched sphere, taken back: the part along the axis gains the factor again
                            double hx = sx + ts * ex, hy = sy + ts * ey, hz = sz + ts * ez;
                            var ha = hx * Axis[0] + hy * Axis[1] + hz * Axis[2];
                            nx = hx + (k - 1) * ha * Axis[0]; ny = hy + (k - 1) * ha * Axis[1]; nz = hz + (k - 1) * ha * Axis[2];
                            var len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                            if (len > 0) { nx /= len; ny /= len; nz /= len; }
                            return true;
                        }
                        return false;
                    }
            }
        }
    }

    /// <summary>
    /// A laser scan of a plant made of simple solids, as a scanner on a tripod would take it: from
    /// each station, one ray for each step of angle, and a point where the ray first meets a solid.
    /// So the points are dense near the scanner and sparse far from it, each pipe is seen from the
    /// sides the stations look at, and what stands behind something is not there. The range of
    /// each point carries noise. Reading it twice gives the same points.
    /// </summary>
    public class SyntheticScan : ICloudSource
    {
        public List<ScanShape> Shapes = new List<ScanShape>();
        /// <summary>Where the scanner stands for each scan, metres. Empty for a grid of stations over the plant.</summary>
        public List<double[]> Stations = new List<double[]>();
        /// <summary>The distance between the stations of the grid, and the height of the scanner.</summary>
        public double StationSpacing = 15, StationHeight = 1.8;
        /// <summary>The angle between two rays, degrees.</summary>
        public double AngleStep = 0.1;
        /// <summary>The lowest and the highest elevation of the rays, degrees.</summary>
        public double ElevationMin = -60, ElevationMax = 90;
        public double MaxRange = 60;
        /// <summary>The standard deviation of the range, metres.</summary>
        public double Noise = 0.002;
        public int Seed = 1;
        /// <summary>The ground at Z = 0 is scanned too.</summary>
        public bool Ground = true;
        /// <summary>Gets, before each block of points, the shape (an index of <see cref="Shapes"/>, or -1 for the ground) each point lies on.</summary>
        public Action<int[], int> Labels;

        // the tree of boxes over the shapes
        int[] _left, _right, _first, _count, _order;
        double[] _min, _max;
        int _nodes;
        ScanShape _ground;

        public void AddCylinder(string owner, double[] a, double[] b, double radius, bool pipe = false, string part = null)
        {
            var axis = new[] { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
            var len = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
            if (len <= 0 || radius <= 0) return;
            Shapes.Add(new ScanShape { Kind = ScanShapeKind.Cylinder, Owner = owner, Part = part, IsPipe = pipe, OpenEnds = pipe, Point = (double[])a.Clone(), Axis = new[] { axis[0] / len, axis[1] / len, axis[2] / len }, Radius = radius, Height = len });
        }

        /// <summary>
        /// The solids of a plant model (which is in mm): the parts of each equipment item and its own
        /// lines, and each line as cylinders between the points of its route with a ball at each turn.
        /// A line is as thick as its insulation makes it, as a scanner would see it.
        /// </summary>
        public static SyntheticScan FromModel(PlantModel model)
        {
            var scan = new SyntheticScan();
            const double mm = 0.001;
            foreach (var item in model.Equipment)
            {
                foreach (var p in item.Parts)
                {
                    var at = item.Origin + p.Point;
                    var shape = new ScanShape { Owner = item.Tag ?? item.Name, Part = p.Name, Point = new[] { at.X * mm, at.Y * mm, at.Z * mm } };
                    Colour(shape, p.Color);
                    var axis = p.AxisVector ?? (p.Axis == "X" ? Vec3.PlusX : p.Axis == "Y" ? new Vec3(0, 1, 0) : Vec3.PlusZ);
                    axis = axis.Normalized();
                    switch (p.Kind)
                    {
                        case PrimitiveKind.Cylinder:
                            shape.Kind = ScanShapeKind.Cylinder;
                            shape.Axis = new[] { axis.X, axis.Y, axis.Z };
                            shape.Radius = p.Diameter / 2 * mm; shape.Height = p.Height * mm;
                            break;
                        case PrimitiveKind.Head:
                            shape.Kind = ScanShapeKind.Head;
                            shape.Axis = new[] { axis.X, axis.Y, axis.Z };
                            shape.Radius = p.Diameter / 2 * mm; shape.Height = p.Depth * mm;
                            break;
                        case PrimitiveKind.Sphere:
                            shape.Kind = ScanShapeKind.Sphere;
                            shape.Radius = p.Diameter / 2 * mm;
                            break;
                        case PrimitiveKind.Box:
                            shape.Kind = ScanShapeKind.Box;
                            shape.Half = new[] { p.SizeX / 2 * mm, p.SizeY / 2 * mm, p.SizeZ / 2 * mm };
                            break;
                        default:
                            continue; // a torus (a ring round a body) is left out
                    }
                    if (shape.Kind != ScanShapeKind.Box && shape.Radius <= 0) continue;
                    scan.Shapes.Add(shape);
                }
                foreach (var run in item.InternalPipes) scan.AddRun(run, item.Origin, item.Tag ?? item.Name);
            }
            foreach (var run in model.Pipes) scan.AddRun(run, new Vec3(0, 0, 0), run.Tag ?? run.Name);
            return scan;
        }

        void AddRun(PipeRun run, Vec3 origin, string owner)
        {
            const double mm = 0.001;
            var r = (run.OuterDiameter / 2 + run.Insulation) * mm;
            if (r <= 0 || run.Path.Count < 2) return;
            var first = Shapes.Count;
            for (var i = 0; i + 1 < run.Path.Count; i++)
            {
                Vec3 a = origin + run.Path[i], b = origin + run.Path[i + 1];
                AddCylinder(owner, new[] { a.X * mm, a.Y * mm, a.Z * mm }, new[] { b.X * mm, b.Y * mm, b.Z * mm }, r, true);
                if (i > 0) Shapes.Add(new ScanShape { Kind = ScanShapeKind.Sphere, Owner = owner, Part = "turn", IsPipe = true, Point = new[] { a.X * mm, a.Y * mm, a.Z * mm }, Radius = r });
            }
            for (var i = first; i < Shapes.Count; i++) Colour(Shapes[i], run.Color);
        }

        static void Colour(ScanShape s, string colour)
        {
            if (string.IsNullOrEmpty(colour)) return;
            var hex = colour.TrimStart('#');
            int v;
            if (hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
            {
                s.R = (byte)(v >> 16); s.G = (byte)(v >> 8); s.B = (byte)v;
            }
        }

        /// <summary>The box round the solids (the ground left out); false when there are none.</summary>
        public bool Bounds(out double[] min, out double[] max)
        {
            min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            max = new[] { double.MinValue, double.MinValue, double.MinValue };
            foreach (var s in Shapes)
            {
                s.Bound();
                for (var k = 0; k < 3; k++) { min[k] = Math.Min(min[k], s.Min[k]); max[k] = Math.Max(max[k], s.Max[k]); }
            }
            return Shapes.Count > 0;
        }

        /// <summary>The stations the scan is taken from: the given ones, or a grid over the plant that leaves out the places inside a solid.</summary>
        public List<double[]> StationList()
        {
            if (Stations.Count > 0) return Stations;
            var list = new List<double[]>();
            double[] min, max;
            if (!Bounds(out min, out max)) return list;
            var step = Math.Max(1, StationSpacing);
            for (var y = min[1] - step / 2; y <= max[1] + step / 2 + 1e-9; y += step)
                for (var x = min[0] - step / 2; x <= max[0] + step / 2 + 1e-9; x += step)
                {
                    var inside = false;
                    foreach (var s in Shapes)
                        if (x > s.Min[0] - 0.5 && x < s.Max[0] + 0.5 && y > s.Min[1] - 0.5 && y < s.Max[1] + 0.5 && StationHeight > s.Min[2] - 0.5 && StationHeight < s.Max[2] + 0.5) { inside = true; break; }
                    if (!inside) list.Add(new[] { x, y, StationHeight });
                }
            return list;
        }

        void BuildTree()
        {
            var n = Shapes.Count;
            foreach (var s in Shapes) s.Bound();
            _order = Enumerable.Range(0, n).ToArray();
            var cap = Math.Max(1, 2 * n);
            _left = new int[cap]; _right = new int[cap]; _first = new int[cap]; _count = new int[cap];
            _min = new double[3 * cap]; _max = new double[3 * cap];
            _nodes = 0;
            if (n > 0) Node(0, n);
            _ground = Ground ? new ScanShape { Kind = ScanShapeKind.Ground, Owner = "ground", R = 122, G = 120, B = 114 } : null;
        }

        int Node(int start, int count)
        {
            var node = _nodes++;
            for (var k = 0; k < 3; k++) { _min[3 * node + k] = double.MaxValue; _max[3 * node + k] = double.MinValue; }
            for (var i = start; i < start + count; i++)
            {
                var s = Shapes[_order[i]];
                for (var k = 0; k < 3; k++)
                {
                    if (s.Min[k] < _min[3 * node + k]) _min[3 * node + k] = s.Min[k];
                    if (s.Max[k] > _max[3 * node + k]) _max[3 * node + k] = s.Max[k];
                }
            }
            if (count <= 4)
            {
                _left[node] = -1; _first[node] = start; _count[node] = count;
                return node;
            }
            // split at the middle shape along the longest side
            var axis = 0;
            for (var k = 1; k < 3; k++)
                if (_max[3 * node + k] - _min[3 * node + k] > _max[3 * node + axis] - _min[3 * node + axis]) axis = k;
            Array.Sort(_order, start, count, Comparer<int>.Create((a, b) => (Shapes[a].Min[axis] + Shapes[a].Max[axis]).CompareTo(Shapes[b].Min[axis] + Shapes[b].Max[axis])));
            var half = count / 2;
            _left[node] = Node(start, half);
            _right[node] = Node(start + half, count - half);
            return node;
        }

        /// <summary>The first solid a ray meets within the range: its index (-1 for the ground), or -2 for none.</summary>
        int Cast(double ox, double oy, double oz, double dx, double dy, double dz, int[] stack, out double t, out double nx, out double ny, out double nz)
        {
            t = MaxRange; nx = ny = 0; nz = 1;
            var hit = -2;
            double ht, hx, hy, hz;
            if (_ground != null && _ground.Hit(ox, oy, oz, dx, dy, dz, out ht, out hx, out hy, out hz) && ht < t) { t = ht; hit = -1; nx = 0; ny = 0; nz = 1; }
            if (_nodes == 0) return hit;
            double ix = 1 / dx, iy = 1 / dy, iz = 1 / dz;
            var top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                var node = stack[--top];
                // the ray against the node's box, no farther than the nearest hit so far
                double t0 = 0, t1 = t;
                double a = (_min[3 * node] - ox) * ix, b = (_max[3 * node] - ox) * ix;
                if (a > b) { var x = a; a = b; b = x; }
                if (a > t0) t0 = a; if (b < t1) t1 = b;
                if (t0 > t1) continue;
                a = (_min[3 * node + 1] - oy) * iy; b = (_max[3 * node + 1] - oy) * iy;
                if (a > b) { var x = a; a = b; b = x; }
                if (a > t0) t0 = a; if (b < t1) t1 = b;
                if (t0 > t1) continue;
                a = (_min[3 * node + 2] - oz) * iz; b = (_max[3 * node + 2] - oz) * iz;
                if (a > b) { var x = a; a = b; b = x; }
                if (a > t0) t0 = a; if (b < t1) t1 = b;
                if (t0 > t1) continue;
                if (_left[node] < 0)
                {
                    for (var i = _first[node]; i < _first[node] + _count[node]; i++)
                    {
                        var s = _order[i];
                        if (Shapes[s].Hit(ox, oy, oz, dx, dy, dz, out ht, out hx, out hy, out hz) && ht < t) { t = ht; hit = s; nx = hx; ny = hy; nz = hz; }
                    }
                }
                else { stack[top++] = _left[node]; stack[top++] = _right[node]; }
            }
            return hit;
        }

        static ulong Next(ref ulong state)
        {
            state ^= state << 13; state ^= state >> 7; state ^= state << 17;
            return state;
        }

        static double Uniform(ref ulong state) => ((Next(ref state) >> 11) + 0.5) / 9007199254740992.0;

        public CloudInfo Read(CloudSink sink)
        {
            BuildTree();
            var info = new CloudInfo { Format = "synthetic", HasColor = true, HasIntensity = true };
            var stations = StationList();
            var step = Math.Max(1e-3, AngleStep) * Math.PI / 180;
            var cols = Math.Max(1, (int)Math.Round(2 * Math.PI / step));
            var rows = Math.Max(1, (int)Math.Round((ElevationMax - ElevationMin) * Math.PI / 180 / step));
            const int batch = 32;
            var rowPoints = new CloudPoint[batch][];
            var rowLabels = new int[batch][];
            var rowCount = new int[batch];
            for (var r = 0; r < batch; r++) { rowPoints[r] = new CloudPoint[cols]; rowLabels[r] = new int[cols]; }
            var block = new CloudPoint[CloudBlock.Size];
            var labels = new int[CloudBlock.Size];
            var filled = 0;
            Action flush = () =>
            {
                if (filled == 0) return;
                info.Add(block, filled);
                Labels?.Invoke(labels, filled);
                sink?.Invoke(block, filled);
                filled = 0;
            };

            for (var s = 0; s < stations.Count; s++)
            {
                var st = stations[s];
                var station = new ScanStation { Name = "Scan " + (s + 1), Position = (double[])st.Clone() };
                info.Stations.Add(station);
                for (var row0 = 0; row0 < rows; row0 += batch)
                {
                    var n = Math.Min(batch, rows - row0);
                    var stationIndex = s;
                    var firstRow = row0;
                    Parallel.For(0, n, r =>
                    {
                        var row = firstRow + r;
                        var state = (ulong)Seed * 0x9E3779B97F4A7C15UL ^ ((ulong)(stationIndex + 1) << 32) ^ (ulong)(row + 1);
                        if (state == 0) state = 1;
                        for (var w = 0; w < 4; w++) Next(ref state);
                        var el = (ElevationMin * Math.PI / 180) + (row + 0.5) * step;
                        double ce = Math.Cos(el), se = Math.Sin(el);
                        var stack = new int[64];
                        var points = rowPoints[r];
                        var ids = rowLabels[r];
                        var count = 0;
                        for (var c = 0; c < cols; c++)
                        {
                            var az = (c + 0.5) * step;
                            double dx = ce * Math.Cos(az), dy = ce * Math.Sin(az), dz = se;
                            // a ray along an axis would divide by zero in the box test
                            if (Math.Abs(dx) < 1e-12) dx = 1e-12;
                            if (Math.Abs(dy) < 1e-12) dy = 1e-12;
                            if (Math.Abs(dz) < 1e-12) dz = 1e-12;
                            double t, nx, ny, nz;
                            var hit = Cast(st[0], st[1], st[2], dx, dy, dz, stack, out t, out nx, out ny, out nz);
                            if (hit == -2) continue;
                            var range = t;
                            if (Noise > 0)
                            {
                                double u1 = Uniform(ref state), u2 = Uniform(ref state);
                                range += Noise * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
                            }
                            var shape = hit >= 0 ? Shapes[hit] : _ground;
                            var facing = Math.Abs(dx * nx + dy * ny + dz * nz);
                            var shade = 0.45 + 0.55 * facing;
                            points[count].X = st[0] + range * dx;
                            points[count].Y = st[1] + range * dy;
                            points[count].Z = st[2] + range * dz;
                            points[count].R = (byte)(shape.R * shade);
                            points[count].G = (byte)(shape.G * shade);
                            points[count].B = (byte)(shape.B * shade);
                            points[count].Intensity = (float)(facing / (1 + t * t / 900));
                            ids[count] = hit;
                            count++;
                        }
                        rowCount[r] = count;
                    });
                    for (var r = 0; r < n; r++)
                    {
                        station.Points += rowCount[r];
                        for (var i = 0; i < rowCount[r]; i++)
                        {
                            block[filled] = rowPoints[r][i];
                            labels[filled] = rowLabels[r][i];
                            if (++filled == block.Length) flush();
                        }
                    }
                }
            }
            flush();
            return info;
        }
    }
}
