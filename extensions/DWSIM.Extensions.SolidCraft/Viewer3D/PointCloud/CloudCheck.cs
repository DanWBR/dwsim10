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
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// What a cloud is measured against: the solids of the flowsheet's equipment and lines, and
    /// the triangles of a plant model, in metres in the frame of the plant. A grid over them
    /// gives the pieces near a point without going through all of them.
    /// </summary>
    public sealed class CheckReference
    {
        public readonly List<ScanShape> Shapes = new List<ScanShape>();
        /// <summary>Nine numbers for each triangle.</summary>
        readonly List<float> _triangles = new List<float>();
        /// <summary>How far from a piece a point still gets a distance, metres.</summary>
        public readonly double Far;
        readonly double _cell;
        Dictionary<long, List<int>> _building = new Dictionary<long, List<int>>();
        Dictionary<long, int[]> _cells;
        public readonly double[] Min = { double.MaxValue, double.MaxValue, double.MaxValue };
        public readonly double[] Max = { double.MinValue, double.MinValue, double.MinValue };

        public CheckReference(double far)
        {
            Far = Math.Max(far, 0.001);
            _cell = Math.Max(0.5, 2 * Far);
        }

        public int Triangles => _triangles.Count / 9;
        public bool Empty => Shapes.Count == 0 && _triangles.Count == 0;

        long Key(int i, int j, int k) => ((long)(i & 0x1FFFFF) << 42) | ((long)(j & 0x1FFFFF) << 21) | (long)(k & 0x1FFFFF);

        void Put(double[] min, double[] max, int item)
        {
            int i0 = (int)Math.Floor((min[0] - Far) / _cell), i1 = (int)Math.Floor((max[0] + Far) / _cell);
            int j0 = (int)Math.Floor((min[1] - Far) / _cell), j1 = (int)Math.Floor((max[1] + Far) / _cell);
            int k0 = (int)Math.Floor((min[2] - Far) / _cell), k1 = (int)Math.Floor((max[2] + Far) / _cell);
            for (var i = i0; i <= i1; i++)
                for (var j = j0; j <= j1; j++)
                    for (var k = k0; k <= k1; k++)
                    {
                        var key = Key(i, j, k);
                        List<int> list;
                        if (!_building.TryGetValue(key, out list)) _building[key] = list = new List<int>(2);
                        list.Add(item);
                    }
            for (var a = 0; a < 3; a++)
            {
                if (min[a] < Min[a]) Min[a] = min[a];
                if (max[a] > Max[a]) Max[a] = max[a];
            }
            _cells = null;
        }

        public void Add(ScanShape shape)
        {
            if (shape.Kind == ScanShapeKind.Ground) return;
            shape.Bound();
            Shapes.Add(shape);
            Put(shape.Min, shape.Max, Shapes.Count - 1);
        }

        /// <summary>Adds the triangles of a plant model that is in the frame of the plant already.</summary>
        public void Add(ImportedModel model)
        {
            foreach (var part in model.Parts)
            {
                if (part.Indices == null) continue;
                for (var t = 0; t + 2 < part.Indices.Length; t += 3)
                {
                    var min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
                    var max = new[] { double.MinValue, double.MinValue, double.MinValue };
                    for (var c = 0; c < 3; c++)
                    {
                        var v = 3 * part.Indices[t + c];
                        for (var a = 0; a < 3; a++)
                        {
                            var p = part.Positions[v + a];
                            _triangles.Add(p);
                            if (p < min[a]) min[a] = p;
                            if (p > max[a]) max[a] = p;
                        }
                    }
                    Put(min, max, -(_triangles.Count / 9));
                }
            }
        }

        void Finish()
        {
            var cells = new Dictionary<long, int[]>(_building.Count);
            foreach (var kv in _building) cells[kv.Key] = kv.Value.ToArray();
            _cells = cells;
        }

        /// <summary>
        /// The distance from a point of the plant to the nearest piece, metres: negative inside a
        /// solid, and never negative for a plant model, whose triangles do not say which side is
        /// the inside. double.MaxValue when there is not any piece within <see cref="Far"/>.
        /// shape is the solid the distance is to, or -1.
        /// </summary>
        public double Distance(double x, double y, double z, out int shape)
        {
            shape = -1;
            if (_cells == null) lock (_building) { if (_cells == null) Finish(); }
            int[] items;
            if (!_cells.TryGetValue(Key((int)Math.Floor(x / _cell), (int)Math.Floor(y / _cell), (int)Math.Floor(z / _cell)), out items)) return double.MaxValue;
            var best = double.MaxValue;
            foreach (var item in items)
            {
                if (item >= 0)
                {
                    var d = Shapes[item].Distance(x, y, z);
                    if (d < best) { best = d; shape = item; }
                }
                else
                {
                    var d = Triangle(9 * (-item - 1), x, y, z);
                    if (d < best) { best = d; shape = -1; }
                }
            }
            return best <= Far ? best : double.MaxValue;
        }

        /// <summary>The distance from a point to a triangle (the closest point is found by the regions of the triangle).</summary>
        double Triangle(int at, double px, double py, double pz)
        {
            var t = _triangles;
            double ax = t[at], ay = t[at + 1], az = t[at + 2];
            double abx = t[at + 3] - ax, aby = t[at + 4] - ay, abz = t[at + 5] - az;
            double acx = t[at + 6] - ax, acy = t[at + 7] - ay, acz = t[at + 8] - az;
            double apx = px - ax, apy = py - ay, apz = pz - az;
            double d1 = abx * apx + aby * apy + abz * apz, d2 = acx * apx + acy * apy + acz * apz;
            double qx, qy, qz;
            if (d1 <= 0 && d2 <= 0) { qx = ax; qy = ay; qz = az; }
            else
            {
                double bpx = apx - abx, bpy = apy - aby, bpz = apz - abz;
                double d3 = abx * bpx + aby * bpy + abz * bpz, d4 = acx * bpx + acy * bpy + acz * bpz;
                if (d3 >= 0 && d4 <= d3) { qx = ax + abx; qy = ay + aby; qz = az + abz; }
                else
                {
                    var vc = d1 * d4 - d3 * d2;
                    if (vc <= 0 && d1 >= 0 && d3 <= 0)
                    {
                        var v = d1 / (d1 - d3);
                        qx = ax + v * abx; qy = ay + v * aby; qz = az + v * abz;
                    }
                    else
                    {
                        double cpx = apx - acx, cpy = apy - acy, cpz = apz - acz;
                        double d5 = abx * cpx + aby * cpy + abz * cpz, d6 = acx * cpx + acy * cpy + acz * cpz;
                        if (d6 >= 0 && d5 <= d6) { qx = ax + acx; qy = ay + acy; qz = az + acz; }
                        else
                        {
                            var vb = d5 * d2 - d1 * d6;
                            if (vb <= 0 && d2 >= 0 && d6 <= 0)
                            {
                                var w = d2 / (d2 - d6);
                                qx = ax + w * acx; qy = ay + w * acy; qz = az + w * acz;
                            }
                            else
                            {
                                var va = d3 * d6 - d5 * d4;
                                if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                                {
                                    var w = (d4 - d3) / (d4 - d3 + d5 - d6);
                                    qx = ax + abx + w * (acx - abx); qy = ay + aby + w * (acy - aby); qz = az + abz + w * (acz - abz);
                                }
                                else
                                {
                                    var sum = va + vb + vc;
                                    if (Math.Abs(sum) < 1e-30) { qx = ax; qy = ay; qz = az; }
                                    else
                                    {
                                        double v = vb / sum, w = vc / sum;
                                        qx = ax + abx * v + acx * w; qy = ay + aby * v + acy * w; qz = az + abz * v + acz * w;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            double ex = px - qx, ey = py - qy, ez = pz - qz;
            return Math.Sqrt(ex * ex + ey * ey + ez * ez);
        }
    }

    /// <summary>An object of the flowsheet that has points of a cloud inside it.</summary>
    public class CloudClash
    {
        /// <summary>The name (id) of the object: a unit operation, or the stream of a line.</summary>
        public string Object;
        public string Tag;
        public bool IsLine;
        /// <summary>The points of the cloud inside the object, read at the spacing of the check.</summary>
        public int Points;
        /// <summary>How deep the deepest of them lies under the surface, metres.</summary>
        public double Depth;
        /// <summary>The middle of those points, in the plant.</summary>
        public double[] At = new double[3];
        public string Cloud;
    }

    public class ClashOptions
    {
        /// <summary>A point counts when it lies deeper than this under the surface of an object, metres.</summary>
        public double Tolerance = 0.05;
        /// <summary>The spacing the cloud is read at, metres: the count of an object goes with it.</summary>
        public double Spacing = 0.03;
        /// <summary>An object with fewer points inside is left out of the list: stray points do not make a clash.</summary>
        public int MinPoints = 8;
        /// <summary>The objects to test (names); null for the new ones (see <see cref="CloudCheck.Scanned"/>).</summary>
        public ICollection<string> Objects;
    }

    /// <summary>What a deviation map says, kept beside it (deviation.json).</summary>
    public class DeviationInfo
    {
        /// <summary>The distance the colours go over, metres: a point farther than this from the reference is not coloured.</summary>
        [JsonProperty("range")] public double Range;
        /// <summary>flowsheet (the solids of the equipment and the lines) or model (the triangles of the plant model).</summary>
        [JsonProperty("against")] public string Against;
        [JsonProperty("points")] public long Points;
        /// <summary>The points within the range of the reference.</summary>
        [JsonProperty("near")] public long Near;
        [JsonProperty("mean")] public double Mean;
        /// <summary>The distance 95 % of the near points stay under.</summary>
        [JsonProperty("p95")] public double P95;

        public string Summary()
        {
            var inv = CultureInfo.InvariantCulture;
            if (Near == 0) return "The point cloud does not have points within " + (1000 * Range).ToString("0", inv) + " mm of the " + What() + ".";
            return Near.ToString("N0", inv) + " points within " + (1000 * Range).ToString("0", inv) + " mm of the " + What() + ": " +
                (1000 * Mean).ToString("0", inv) + " mm away on average, and 95 % of them within " + (1000 * P95).ToString("0", inv) + " mm.";
        }

        string What() => Against == "model" ? "plant model" : "equipment of the flowsheet";
    }

    /// <summary>
    /// The checks of an existing plant against its scan: the objects of the flowsheet that have
    /// points of the cloud inside them (clashes), and the distance of every point to the
    /// equipment or to the plant model (the deviation map, for an as-built check).
    /// </summary>
    public static class CloudCheck
    {
        public const string DeviationName = "deviation.bin";
        public const string DeviationInfoName = "deviation.json";
        /// <summary>The hidden volumes a cloud takes: the window hands them to its shader as a list of this length.</summary>
        public const int MostHides = 16;

        /// <summary>The solids of the flowsheet's 3D model, each with the name of its object.</summary>
        public static List<KeyValuePair<string, ScanShape>> Solids(PlantModel model)
        {
            // the scan names a solid by the tag of its owner; the names (ids) come from the model
            var names = new Dictionary<string, string>();
            var lines = new HashSet<string>();
            foreach (var e in model.Equipment) if (e.Name != null) names[e.Tag ?? e.Name] = e.Name;
            foreach (var p in model.Pipes)
                if (p.Name != null) { names[p.Tag ?? p.Name] = p.Name; lines.Add(p.Tag ?? p.Name); }
            var list = new List<KeyValuePair<string, ScanShape>>();
            foreach (var s in SyntheticScan.FromModel(model).Shapes)
            {
                string name;
                if (s.Owner == null || !names.TryGetValue(s.Owner, out name)) continue;
                list.Add(new KeyValuePair<string, ScanShape>(name, s));
            }
            return list;
        }

        /// <summary>
        /// The objects the scan saw: those the review of the extraction gave a piece of the cloud,
        /// those that took a fit, and the Pipe Segments that took a line of the field. They are in
        /// the cloud, so they are not tested for clashes with it.
        /// </summary>
        public static HashSet<string> Scanned(PlantClouds clouds, IEnumerable<ModelGroup> groups)
        {
            var set = new HashSet<string>();
            if (groups != null)
                foreach (var g in groups)
                {
                    if (!string.IsNullOrEmpty(g.Object)) set.Add(g.Object);
                    if (g.Also != null) foreach (var a in g.Also) if (!string.IsNullOrEmpty(a)) set.Add(a);
                }
            if (clouds?.Fits != null) foreach (var f in clouds.Fits) if (!string.IsNullOrEmpty(f.Object)) set.Add(f.Object);
            if (clouds?.Lines != null) foreach (var l in clouds.Lines) if (!string.IsNullOrEmpty(l.Object)) set.Add(l.Object);
            return set;
        }

        static string End(DWSIM.Interfaces.IGraphicObject stream, bool inlet)
        {
            try
            {
                var list = inlet ? stream.InputConnectors : stream.OutputConnectors;
                if (list == null || list.Count == 0 || !list[0].IsAttached) return null;
                var other = inlet ? list[0].AttachedConnector?.AttachedFrom : list[0].AttachedConnector?.AttachedTo;
                return other?.Name;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// The new objects of the flowsheet: the equipment the scan did not see, and the lines that
        /// start or end at one of them. A line between two pieces of equipment the scan saw is in
        /// the cloud already, on a route the flowsheet does not know.
        /// </summary>
        public static HashSet<string> New(DWSIM.Interfaces.IFlowsheet fs, PlantModel model, HashSet<string> scanned)
        {
            var set = new HashSet<string>();
            foreach (var e in model.Equipment) if (e.Name != null && !scanned.Contains(e.Name)) set.Add(e.Name);
            foreach (var p in model.Pipes)
            {
                if (p.Name == null) continue;
                DWSIM.Interfaces.ISimulationObject stream;
                if (!fs.SimulationObjects.TryGetValue(p.Name, out stream) || stream?.GraphicObject == null) { set.Add(p.Name); continue; }
                string from = End(stream.GraphicObject, true), to = End(stream.GraphicObject, false);
                if (scanned.Count == 0 || from != null && !scanned.Contains(from) || to != null && !scanned.Contains(to)) set.Add(p.Name);
            }
            return set;
        }

        /// <summary>
        /// The objects that have points of a cloud inside them, the one with the most points
        /// first. The points of the hidden volumes of the cloud are left out. tested gets the
        /// number of objects that were looked at.
        /// </summary>
        public static List<CloudClash> Clashes(IList<KeyValuePair<string, ScanShape>> solids, CloudReference cloud, CloudQuery q, ClashOptions options, out int tested, CancellationToken cancel = default(CancellationToken))
        {
            options = options ?? new ClashOptions();
            var place = cloud.Place;
            var scale = place.Scale > 0 ? place.Scale : 1;
            var result = new List<CloudClash>();
            tested = 0;
            var points = new List<double>();
            foreach (var group in solids.Where(s => options.Objects == null || options.Objects.Contains(s.Key)).GroupBy(s => s.Key))
            {
                cancel.ThrowIfCancellationRequested();
                tested++;
                var seen = new HashSet<long>();
                var clash = new CloudClash { Object = group.Key, Cloud = cloud.Id };
                double sx = 0, sy = 0, sz = 0;
                foreach (var kv in group)
                {
                    var s = kv.Value;
                    if (s.Kind == ScanShapeKind.Ground) continue;
                    clash.Tag = s.Owner;
                    clash.IsLine = group.All(g => g.Value.IsPipe);
                    s.Bound();
                    var centre = new[] { (s.Min[0] + s.Max[0]) / 2, (s.Min[1] + s.Max[1]) / 2, (s.Min[2] + s.Max[2]) / 2 };
                    double hx = (s.Max[0] - s.Min[0]) / 2, hy = (s.Max[1] - s.Min[1]) / 2, hz = (s.Max[2] - s.Min[2]) / 2;
                    var radius = Math.Sqrt(hx * hx + hy * hy + hz * hz);
                    points.Clear();
                    q.Sphere(q.FromFile(CloudMeasure.FromPlant(place, centre)), radius / scale, options.Spacing / scale, points);
                    for (var i = 0; i + 2 < points.Count; i += 3)
                    {
                        var f = q.ToFile(new[] { points[i], points[i + 1], points[i + 2] });
                        var p = CloudScene.ToPlant(place, f[0], f[1], f[2]);
                        var d = s.Distance(p[0], p[1], p[2]);
                        if (d >= -options.Tolerance) continue;
                        if (cloud.IsHidden(f[0], f[1], f[2])) continue;
                        // a point inside two solids of the object counts once
                        var key = ((long)Math.Round(p[0] * 1000) * 73856093L) ^ ((long)Math.Round(p[1] * 1000) * 19349663L) ^ ((long)Math.Round(p[2] * 1000) * 83492791L);
                        if (!seen.Add(key)) continue;
                        clash.Points++;
                        sx += p[0]; sy += p[1]; sz += p[2];
                        if (-d > clash.Depth) clash.Depth = -d;
                    }
                }
                if (clash.Points < Math.Max(1, options.MinPoints)) continue;
                clash.At = new[] { sx / clash.Points, sy / clash.Points, sz / clash.Points };
                result.Add(clash);
            }
            return result.OrderByDescending(c => c.Points).ToList();
        }

        /// <summary>The time (ticks) of the deviation map of a cache, or 0 when it does not have one.</summary>
        public static long DeviationStamp(string folder)
        {
            try
            {
                if (folder == null) return 0;
                var file = Path.Combine(folder, DeviationName);
                return File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks : 0;
            }
            catch (Exception) { return 0; }
        }

        public static DeviationInfo ReadDeviation(string folder)
        {
            try
            {
                var file = Path.Combine(folder, DeviationInfoName);
                return File.Exists(file) ? JsonConvert.DeserializeObject<DeviationInfo>(File.ReadAllText(file)) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Takes the deviation map of a cache away; false when it does not have one.</summary>
        public static bool ClearDeviation(string folder)
        {
            var had = false;
            foreach (var name in new[] { DeviationName, DeviationInfoName })
            {
                var file = Path.Combine(folder, name);
                if (!File.Exists(file)) continue;
                Retry(() => File.Delete(file));
                had = true;
            }
            return had;
        }

        /// <summary>
        /// Writes the deviation map of a cloud (deviation.bin beside points.bin: one byte for each
        /// point, in the order of points.bin): the distance of the point to the reference over the
        /// range, 0 to 254, and 255 for a point that is farther than the range, or hidden. The
        /// distance does not have a sign: a point inside a solid is as far from its surface as one
        /// outside it.
        /// </summary>
        public static DeviationInfo WriteDeviation(CloudOctree tree, CloudReference cloud, CheckReference reference, string against, Action<double> progress = null, CancellationToken cancel = default(CancellationToken))
        {
            var range = reference.Far;
            var place = cloud.Place;
            var path = Path.Combine(tree.Folder, DeviationName);
            var temp = path + ".tmp";
            long total = 0;
            foreach (var n in tree.Nodes) total = Math.Max(total, n.Offset / 16 + n.Count);
            var histogram = new long[255];
            long leaves = 0;
            var origin = tree.Index.Origin;
            using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                f.SetLength(total);
                float[] xyz = null;
                byte[] rgba = null;
                long done = 0;
                for (var i = 0; i < tree.Nodes.Length; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var n = tree.Nodes[i];
                    if (n.Count == 0) continue;
                    var bytes = new byte[n.Count];
                    // only the leaves hold every point once
                    if (n.Leaf) leaves += n.Count;
                    if (reference.Empty || !Near(reference, place, origin, n))
                    {
                        for (var k = 0; k < bytes.Length; k++) bytes[k] = 255;
                    }
                    else
                    {
                        var count = tree.ReadNode(i, ref xyz, ref rgba);
                        var from = xyz;
                        Parallel.For(0, count, k =>
                        {
                            double x = from[3 * k] + n.Centre[0] + origin[0], y = from[3 * k + 1] + n.Centre[1] + origin[1], z = from[3 * k + 2] + n.Centre[2] + origin[2];
                            if (cloud.IsHidden(x, y, z)) { bytes[k] = 255; return; }
                            var p = CloudScene.ToPlant(place, x, y, z);
                            int shape;
                            var d = Math.Abs(reference.Distance(p[0], p[1], p[2], out shape));
                            bytes[k] = d > range ? (byte)255 : (byte)Math.Min(254, Math.Round(d / range * 254));
                        });
                        if (n.Leaf) foreach (var b in bytes) if (b < 255) histogram[b]++;
                    }
                    f.Position = n.Offset / 16;
                    f.Write(bytes, 0, bytes.Length);
                    done += n.Count;
                    if (i % 16 == 0) progress?.Invoke(done / (double)Math.Max(1, total));
                }
            }
            var info = new DeviationInfo { Range = range, Against = against, Points = leaves };
            double sum = 0;
            for (var b = 0; b < 255; b++) { info.Near += histogram[b]; sum += histogram[b] * (b / 254.0 * range); }
            if (info.Near > 0)
            {
                info.Mean = sum / info.Near;
                long under = 0;
                for (var b = 0; b < 255; b++)
                {
                    under += histogram[b];
                    if (under >= 0.95 * info.Near) { info.P95 = b / 254.0 * range; break; }
                }
            }
            File.WriteAllText(Path.Combine(tree.Folder, DeviationInfoName), JsonConvert.SerializeObject(info));
            Retry(() =>
            {
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            });
            return info;
        }

        /// <summary>The 3D window reads the map a node at a time: a file it has open for a moment is tried again.</summary>
        static void Retry(Action act)
        {
            for (var tries = 0; ; tries++)
            {
                try { act(); return; }
                catch (IOException) when (tries < 30) { Thread.Sleep(100); }
                catch (UnauthorizedAccessException) when (tries < 30) { Thread.Sleep(100); }
            }
        }

        /// <summary>Whether the box of a node of the cache comes within the range of the reference.</summary>
        static bool Near(CheckReference reference, Placement3D place, double[] origin, CloudNode n)
        {
            var min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            var max = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (var k = 0; k < 8; k++)
            {
                var p = CloudScene.ToPlant(place,
                    origin[0] + ((k & 1) == 0 ? n.Min[0] : n.Max[0]),
                    origin[1] + ((k & 2) == 0 ? n.Min[1] : n.Max[1]),
                    origin[2] + ((k & 4) == 0 ? n.Min[2] : n.Max[2]));
                for (var a = 0; a < 3; a++) { if (p[a] < min[a]) min[a] = p[a]; if (p[a] > max[a]) max[a] = p[a]; }
            }
            for (var a = 0; a < 3; a++)
                if (max[a] < reference.Min[a] - reference.Far || min[a] > reference.Max[a] + reference.Far) return false;
            return true;
        }
    }
}
