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
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// One node of the octree of a cloud. A leaf holds every point of its cube; an inner node holds
    /// a thinned copy of the points below it (one per cell of a grid over its cube), so a cut
    /// through the tree at any depth is the whole cloud at one density, and the leaves are the
    /// cloud itself.
    /// </summary>
    public class CloudNode
    {
        public int Level, Count;
        /// <summary>Where the node's points start in points.bin.</summary>
        public long Offset;
        /// <summary>The points of the cloud inside the node's cube.</summary>
        public long Subtree;
        /// <summary>The centre of the node's cube, from the origin of the cloud. The node's points are kept from this centre.</summary>
        public double[] Centre = new double[3];
        /// <summary>The box round the node's points, from the origin of the cloud.</summary>
        public float[] Min = new float[3], Max = new float[3];
        /// <summary>The nodes of the eight octants (bit 0 is +X, bit 1 is +Y, bit 2 is +Z), or -1.</summary>
        public int[] Children = { -1, -1, -1, -1, -1, -1, -1, -1 };

        public bool Leaf
        {
            get { foreach (var c in Children) if (c >= 0) return false; return true; }
        }
    }

    /// <summary>What index.json of a cloud's cache says.</summary>
    public class CloudIndex
    {
        [JsonProperty("v")] public int Version = CloudOctree.Version;
        [JsonProperty("fingerprint", NullValueHandling = NullValueHandling.Ignore)] public string Fingerprint;
        [JsonProperty("format")] public string Format;
        /// <summary>The points of the cloud (those of the leaves).</summary>
        [JsonProperty("count")] public long Count;
        /// <summary>The centre of the root cube in the frame of the file; every node is placed from it.</summary>
        [JsonProperty("origin")] public double[] Origin = new double[3];
        /// <summary>The side of the root cube.</summary>
        [JsonProperty("side")] public double Side;
        /// <summary>The box round the cloud, in the frame of the file.</summary>
        [JsonProperty("min")] public double[] Min = new double[3];
        [JsonProperty("max")] public double[] Max = new double[3];
        [JsonProperty("color")] public bool HasColor;
        [JsonProperty("intensity")] public bool HasIntensity;
        /// <summary>The range of the file's intensity that the byte of each point goes over.</summary>
        [JsonProperty("intensityRange")] public double[] IntensityRange = { 0, 1 };
        [JsonProperty("root")] public int Root;
        [JsonProperty("nodes")] public int Nodes;
        [JsonProperty("depth")] public int Depth;
        [JsonProperty("stations")] public List<ScanStation> Stations = new List<ScanStation>();
        [JsonProperty("warnings")] public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// The cache of a point cloud on disk: index.json, hierarchy.bin (the nodes) and points.bin
    /// (for each node, its positions as three floats from the node's centre and then one RGBA
    /// value for each point, where A is the intensity). A node is read on its own, so a cloud of
    /// any size is drawn and searched without being loaded.
    /// </summary>
    public sealed class CloudOctree : IDisposable
    {
        public const int Version = 1;
        internal const int NodeBytes = 104;

        public CloudIndex Index { get; private set; }
        public CloudNode[] Nodes { get; private set; }
        public string Folder { get; private set; }
        FileStream _points;

        public static string IndexPath(string folder) => Path.Combine(folder, "index.json");
        public static string HierarchyPath(string folder) => Path.Combine(folder, "hierarchy.bin");
        public static string PointsPath(string folder) => Path.Combine(folder, "points.bin");

        /// <summary>True when the folder holds a finished cache of this version.</summary>
        public static bool Exists(string folder)
        {
            try
            {
                if (!File.Exists(IndexPath(folder)) || !File.Exists(HierarchyPath(folder)) || !File.Exists(PointsPath(folder))) return false;
                var index = JsonConvert.DeserializeObject<CloudIndex>(File.ReadAllText(IndexPath(folder)));
                return index != null && index.Version == Version;
            }
            catch { return false; }
        }

        public static CloudOctree Open(string folder)
        {
            var index = JsonConvert.DeserializeObject<CloudIndex>(File.ReadAllText(IndexPath(folder)));
            if (index == null || index.Version != Version) throw new InvalidDataException("The cache of the point cloud was made by another version of DWSIM.");
            var bytes = File.ReadAllBytes(HierarchyPath(folder));
            var nodes = new CloudNode[bytes.Length / NodeBytes];
            for (var i = 0; i < nodes.Length; i++)
            {
                var at = i * NodeBytes;
                var n = new CloudNode
                {
                    Level = (int)PointCloudReader.U32(bytes, at),
                    Count = (int)PointCloudReader.U32(bytes, at + 4),
                    Offset = (long)PointCloudReader.U64(bytes, at + 8),
                    Subtree = (long)PointCloudReader.U64(bytes, at + 16)
                };
                for (var k = 0; k < 3; k++)
                {
                    n.Centre[k] = PointCloudReader.F64(bytes, at + 24 + 8 * k);
                    n.Min[k] = PointCloudReader.Single(bytes, at + 48 + 4 * k);
                    n.Max[k] = PointCloudReader.Single(bytes, at + 60 + 4 * k);
                }
                for (var k = 0; k < 8; k++) n.Children[k] = (int)PointCloudReader.U32(bytes, at + 72 + 4 * k);
                nodes[i] = n;
            }
            return new CloudOctree
            {
                Index = index,
                Nodes = nodes,
                Folder = folder,
                _points = new FileStream(PointsPath(folder), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess)
            };
        }

        internal static void WriteHierarchy(string folder, List<CloudNode> nodes)
        {
            using (var f = new FileStream(HierarchyPath(folder), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            using (var w = new BinaryWriter(f))
                foreach (var n in nodes)
                {
                    w.Write(n.Level); w.Write(n.Count); w.Write(n.Offset); w.Write(n.Subtree);
                    for (var k = 0; k < 3; k++) w.Write(n.Centre[k]);
                    for (var k = 0; k < 3; k++) w.Write(n.Min[k]);
                    for (var k = 0; k < 3; k++) w.Write(n.Max[k]);
                    for (var k = 0; k < 8; k++) w.Write(n.Children[k]);
                }
        }

        /// <summary>
        /// Reads the points of a node: xyz gets three floats for each point, from the node's centre,
        /// and rgba four bytes (A is the intensity). The arrays are made larger when they are too
        /// small. Returns the number of points.
        /// </summary>
        public int ReadNode(int node, ref float[] xyz, ref byte[] rgba)
        {
            var n = Nodes[node];
            if (xyz == null || xyz.Length < 3 * n.Count) xyz = new float[3 * n.Count];
            if (rgba == null || rgba.Length < 4 * n.Count) rgba = new byte[4 * n.Count];
            var raw = new byte[12 * n.Count];
            lock (_points)
            {
                _points.Position = n.Offset;
                if (PointCloudReader.Fill(_points, raw, raw.Length) < raw.Length || PointCloudReader.Fill(_points, rgba, 4 * n.Count) < 4 * n.Count)
                    throw new InvalidDataException("The cache of the point cloud is cut short.");
            }
            Buffer.BlockCopy(raw, 0, xyz, 0, raw.Length);
            return n.Count;
        }

        /// <summary>The nodes that make the cloud at a depth: those of that level, and the leaves above it.</summary>
        public IEnumerable<int> Cut(int level)
        {
            var stack = new Stack<int>();
            stack.Push(Index.Root);
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                var n = Nodes[i];
                if (n.Level >= level || n.Leaf) { yield return i; continue; }
                foreach (var c in n.Children) if (c >= 0) stack.Push(c);
            }
        }

        /// <summary>The leaves: together they hold every point of the cloud once.</summary>
        public IEnumerable<int> Leaves() => Cut(int.MaxValue);

        /// <summary>Hands over the points of a node in the frame of the file.</summary>
        public void ReadNode(int node, CloudSink sink)
        {
            float[] xyz = null;
            byte[] rgba = null;
            var count = ReadNode(node, ref xyz, ref rgba);
            var n = Nodes[node];
            double ox = Index.Origin[0] + n.Centre[0], oy = Index.Origin[1] + n.Centre[1], oz = Index.Origin[2] + n.Centre[2];
            var lo = Index.IntensityRange[0];
            var span = (Index.IntensityRange[1] - lo) / 255;
            var block = new CloudPoint[Math.Min(count, CloudBlock.Size)];
            for (var done = 0; done < count;)
            {
                var m = Math.Min(block.Length, count - done);
                for (var i = 0; i < m; i++)
                {
                    var k = done + i;
                    block[i].X = ox + xyz[3 * k];
                    block[i].Y = oy + xyz[3 * k + 1];
                    block[i].Z = oz + xyz[3 * k + 2];
                    block[i].R = rgba[4 * k]; block[i].G = rgba[4 * k + 1]; block[i].B = rgba[4 * k + 2];
                    block[i].Intensity = (float)(lo + rgba[4 * k + 3] * span);
                }
                sink(block, m);
                done += m;
            }
        }

        public void Dispose()
        {
            _points?.Dispose();
            _points = null;
        }
    }

    /// <summary>
    /// Builds the octree of a cloud on disk in passes over the source, so that the memory it takes
    /// does not grow with the cloud: a first pass finds the box, a second counts the points in a
    /// grid and splits the box into chunks that fit in memory, a third writes each point to its
    /// chunk's file, and each chunk is then indexed on its own. A cloud that fits in one chunk is
    /// indexed straight from the first pass.
    /// </summary>
    public sealed class CloudOctreeBuilder
    {
        /// <summary>The most points indexed in memory at once.</summary>
        public int ChunkMax = 4000000;
        /// <summary>The most points of a leaf.</summary>
        public int LeafMax = 60000;
        /// <summary>The cells along each side of the grid that thins the points of an inner node.</summary>
        public const int SampleGrid = 128;
        /// <summary>What is being done and how far it is (0 to 1).</summary>
        public Action<string, double> Progress;
        public CancellationToken Cancel = CancellationToken.None;

        const int Grid = 64, GridDepth = 6, MaxLevel = 30;

        delegate void RelSink(double[] xyz, byte[] rgba, int n);

        interface IRelSource { void Read(RelSink sink); }

        sealed class PointSet
        {
            /// <summary>Positions from <see cref="Base"/>, which is from the origin of the cloud.</summary>
            public float[] Xyz;
            public byte[] Rgba;
            public int Count;
            public double[] Base;
        }

        sealed class PlanNode
        {
            public int D, Ix, Iy, Iz, Chunk = -1;
            public long Count;
            public PlanNode[] Children = new PlanNode[8];
        }

        string _folder;
        FileStream _points;
        long _end;
        readonly List<CloudNode> _nodes = new List<CloudNode>();
        readonly ulong[] _bits = new ulong[SampleGrid * SampleGrid * SampleGrid / 64];
        byte[] _out = new byte[1 << 20];
        int[] _picked = new int[1 << 16];
        long _total, _indexed;
        int _depth;

        public CloudIndex Build(ICloudSource source, string folder, string fingerprint = null)
        {
            _folder = folder;
            _nodes.Clear();
            _end = 0;
            _indexed = 0;
            _depth = 0;
            Directory.CreateDirectory(folder);
            foreach (var name in new[] { CloudOctree.IndexPath(folder), CloudOctree.HierarchyPath(folder), CloudOctree.PointsPath(folder) })
                if (File.Exists(name)) File.Delete(name);
            var tmp = Path.Combine(folder, "tmp");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);

            // the first pass: the box, the count and the ranges; the points are kept while they fit in one chunk
            var kept = new List<CloudPoint[]>();
            var keptCounts = new List<int>();
            var keeping = true;
            long seen = 0;
            Progress?.Invoke("Reading the cloud", 0);
            var info = source.Read((block, n) =>
            {
                Cancel.ThrowIfCancellationRequested();
                seen += n;
                if (!keeping) return;
                if (seen > ChunkMax) { keeping = false; kept.Clear(); keptCounts.Clear(); return; }
                var copy = new CloudPoint[n];
                Array.Copy(block, copy, n);
                kept.Add(copy);
                keptCounts.Add(n);
            });
            if (info.Count == 0) throw new InvalidDataException("The point cloud does not have any point.");
            _total = info.Count;

            var index = new CloudIndex
            {
                Fingerprint = fingerprint,
                Format = info.Format,
                Count = info.Count,
                Min = info.Min,
                Max = info.Max,
                HasColor = info.HasColor,
                HasIntensity = info.HasIntensity && info.IntensityMax > info.IntensityMin,
                Stations = info.Stations,
                Warnings = info.Warnings
            };
            var side = 0.0;
            for (var k = 0; k < 3; k++)
            {
                index.Origin[k] = (info.Min[k] + info.Max[k]) / 2;
                side = Math.Max(side, info.Max[k] - info.Min[k]);
            }
            side = Math.Max(side * 1.0001, 1e-3);
            index.Side = side;
            if (index.HasIntensity) index.IntensityRange = new double[] { info.IntensityMin, info.IntensityMax };
            var tone = new Tone(index);

            using (_points = new FileStream(CloudOctree.PointsPath(folder), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20))
            {
                int root;
                if (keeping)
                {
                    var set = new PointSet { Xyz = new float[3 * (int)info.Count], Rgba = new byte[4 * (int)info.Count], Base = new double[3] };
                    for (var b = 0; b < kept.Count; b++)
                    {
                        var block = kept[b];
                        for (var i = 0; i < keptCounts[b]; i++)
                        {
                            var k = set.Count++;
                            set.Xyz[3 * k] = (float)(block[i].X - index.Origin[0]);
                            set.Xyz[3 * k + 1] = (float)(block[i].Y - index.Origin[1]);
                            set.Xyz[3 * k + 2] = (float)(block[i].Z - index.Origin[2]);
                            tone.Set(ref block[i], set.Rgba, 4 * k);
                        }
                        kept[b] = null;
                    }
                    root = InMemory(set, 0, 0, 0, side, 0);
                }
                else
                {
                    root = External(new TopSource(source, index.Origin, tone), new double[3], side, 0, info.Count, tmp);
                }
                index.Root = root;
            }
            _points = null;
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            index.Nodes = _nodes.Count;
            index.Depth = _depth;
            CloudOctree.WriteHierarchy(folder, _nodes);
            // the index goes last: a folder that has it is a finished cache
            File.WriteAllText(CloudOctree.IndexPath(folder), JsonConvert.SerializeObject(index));
            Progress?.Invoke("Done", 1);
            return index;
        }

        /// <summary>The colour and the intensity byte of a point, as the cache keeps them.</summary>
        sealed class Tone
        {
            readonly bool _color, _intensity;
            readonly double _lo, _scale;

            public Tone(CloudIndex index)
            {
                _color = index.HasColor;
                _intensity = index.HasIntensity;
                _lo = index.IntensityRange[0];
                _scale = _intensity ? 255.0 / (index.IntensityRange[1] - _lo) : 0;
            }

            public void Set(ref CloudPoint p, byte[] rgba, int at)
            {
                var a = _intensity ? PointCloudReader.Byte((p.Intensity - _lo) * _scale) : (byte)255;
                if (_color) { rgba[at] = p.R; rgba[at + 1] = p.G; rgba[at + 2] = p.B; }
                else
                {
                    // a cloud without colour is drawn in grey by its intensity
                    var g = _intensity ? a : (byte)200;
                    rgba[at] = g; rgba[at + 1] = g; rgba[at + 2] = g;
                }
                rgba[at + 3] = a;
            }
        }

        sealed class TopSource : IRelSource
        {
            readonly ICloudSource _source;
            readonly double[] _origin;
            readonly Tone _tone;
            public TopSource(ICloudSource source, double[] origin, Tone tone) { _source = source; _origin = origin; _tone = tone; }

            public void Read(RelSink sink)
            {
                var xyz = new double[3 * CloudBlock.Size];
                var rgba = new byte[4 * CloudBlock.Size];
                _source.Read((block, n) =>
                {
                    for (var i = 0; i < n; i++)
                    {
                        xyz[3 * i] = block[i].X - _origin[0];
                        xyz[3 * i + 1] = block[i].Y - _origin[1];
                        xyz[3 * i + 2] = block[i].Z - _origin[2];
                        _tone.Set(ref block[i], rgba, 4 * i);
                    }
                    sink(xyz, rgba, n);
                });
            }
        }

        /// <summary>A chunk's file: records of three floats from the chunk's centre and four bytes.</summary>
        sealed class ChunkSource : IRelSource
        {
            readonly string _path;
            readonly double[] _centre;
            public ChunkSource(string path, double[] centre) { _path = path; _centre = centre; }

            public void Read(RelSink sink)
            {
                const int per = 1 << 16;
                var raw = new byte[16 * per];
                var xyz = new double[3 * per];
                var rgba = new byte[4 * per];
                using (var f = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
                    while (true)
                    {
                        var n = PointCloudReader.Fill(f, raw, raw.Length) / 16;
                        if (n == 0) break;
                        for (var i = 0; i < n; i++)
                        {
                            xyz[3 * i] = _centre[0] + PointCloudReader.Single(raw, 16 * i);
                            xyz[3 * i + 1] = _centre[1] + PointCloudReader.Single(raw, 16 * i + 4);
                            xyz[3 * i + 2] = _centre[2] + PointCloudReader.Single(raw, 16 * i + 8);
                            rgba[4 * i] = raw[16 * i + 12]; rgba[4 * i + 1] = raw[16 * i + 13];
                            rgba[4 * i + 2] = raw[16 * i + 14]; rgba[4 * i + 3] = raw[16 * i + 15];
                        }
                        sink(xyz, rgba, n);
                    }
            }
        }

        static int Cell(double v, double lo, double inv, int cells)
        {
            var c = (int)((v - lo) * inv);
            return c < 0 ? 0 : c >= cells ? cells - 1 : c;
        }

        /// <summary>
        /// Indexes the points of a cube that do not fit in memory: counts them in a grid, splits the
        /// cube into chunks by the counts, writes each point to its chunk's file and indexes the
        /// chunks one at a time. The nodes above the chunks are thinned from their children.
        /// </summary>
        int External(IRelSource source, double[] centre, double side, int level, long total, string tmp)
        {
            Directory.CreateDirectory(tmp);
            double lx = centre[0] - side / 2, ly = centre[1] - side / 2, lz = centre[2] - side / 2;
            var inv = Grid / side;

            // the counts of the grid and of the levels above it
            var sums = new long[GridDepth + 1][];
            for (var d = 0; d <= GridDepth; d++) sums[d] = new long[1 << (3 * d)];
            var counts = sums[GridDepth];
            long counted = 0;
            source.Read((xyz, rgba, n) =>
            {
                Cancel.ThrowIfCancellationRequested();
                for (var i = 0; i < n; i++)
                    counts[(Cell(xyz[3 * i + 2], lz, inv, Grid) * Grid + Cell(xyz[3 * i + 1], ly, inv, Grid)) * Grid + Cell(xyz[3 * i], lx, inv, Grid)]++;
                counted += n;
                if (level == 0) Progress?.Invoke("Counting the points", 0.1 + 0.2 * counted / Math.Max(1, total));
            });
            for (var d = GridDepth - 1; d >= 0; d--)
            {
                var s = 1 << d;
                var s2 = s * 2;
                for (var z = 0; z < s; z++)
                    for (var y = 0; y < s; y++)
                        for (var x = 0; x < s; x++)
                        {
                            long sum = 0;
                            for (var o = 0; o < 8; o++)
                                sum += sums[d + 1][((2 * z + (o >> 2 & 1)) * s2 + 2 * y + (o >> 1 & 1)) * s2 + 2 * x + (o & 1)];
                            sums[d][(z * s + y) * s + x] = sum;
                        }
            }

            // the chunks: the largest cubes that fit in memory
            var chunks = new List<PlanNode>();
            var cellChunk = new int[counts.Length];
            Func<int, int, int, int, PlanNode> plan = null;
            plan = (d, ix, iy, iz) =>
            {
                var s = 1 << d;
                var count = sums[d][(iz * s + iy) * s + ix];
                if (count == 0) return null;
                var node = new PlanNode { D = d, Ix = ix, Iy = iy, Iz = iz, Count = count };
                if ((count <= ChunkMax && d >= 1) || d == GridDepth)
                {
                    node.Chunk = chunks.Count;
                    chunks.Add(node);
                    var span = Grid >> d;
                    for (var z = iz * span; z < (iz + 1) * span; z++)
                        for (var y = iy * span; y < (iy + 1) * span; y++)
                            for (var x = ix * span; x < (ix + 1) * span; x++)
                                cellChunk[(z * Grid + y) * Grid + x] = node.Chunk;
                }
                else
                    for (var o = 0; o < 8; o++)
                        node.Children[o] = plan(d + 1, 2 * ix + (o & 1), 2 * iy + (o >> 1 & 1), 2 * iz + (o >> 2 & 1));
                return node;
            };
            var top = plan(0, 0, 0, 0);

            // each point to its chunk's file, from the chunk's centre
            var chunkCentre = new double[chunks.Count][];
            for (var c = 0; c < chunks.Count; c++)
            {
                var node = chunks[c];
                var cs = side / (1 << node.D);
                chunkCentre[c] = new[] { lx + (node.Ix + 0.5) * cs, ly + (node.Iy + 0.5) * cs, lz + (node.Iz + 0.5) * cs };
            }
            var room = Math.Max(4096, Math.Min(1 << 20, (128 << 20) / Math.Max(1, chunks.Count))) / 16 * 16;
            var buffers = new byte[chunks.Count][];
            var filled = new int[chunks.Count];
            Func<int, string> file = c => Path.Combine(tmp, "chunk" + c + ".bin");
            Action<int> flush = c =>
            {
                if (filled[c] == 0) return;
                using (var f = new FileStream(file(c), FileMode.Append, FileAccess.Write, FileShare.None, 4096))
                    f.Write(buffers[c], 0, filled[c]);
                filled[c] = 0;
            };
            long written = 0;
            source.Read((xyz, rgba, n) =>
            {
                Cancel.ThrowIfCancellationRequested();
                for (var i = 0; i < n; i++)
                {
                    double x = xyz[3 * i], y = xyz[3 * i + 1], z = xyz[3 * i + 2];
                    var c = cellChunk[(Cell(z, lz, inv, Grid) * Grid + Cell(y, ly, inv, Grid)) * Grid + Cell(x, lx, inv, Grid)];
                    var buf = buffers[c] ?? (buffers[c] = new byte[room]);
                    var at = filled[c];
                    var cc = chunkCentre[c];
                    Put(buf, at, (float)(x - cc[0]));
                    Put(buf, at + 4, (float)(y - cc[1]));
                    Put(buf, at + 8, (float)(z - cc[2]));
                    buf[at + 12] = rgba[4 * i]; buf[at + 13] = rgba[4 * i + 1]; buf[at + 14] = rgba[4 * i + 2]; buf[at + 15] = rgba[4 * i + 3];
                    filled[c] = at + 16;
                    if (filled[c] == room) flush(c);
                }
                written += n;
                if (level == 0) Progress?.Invoke("Sorting the points", 0.3 + 0.3 * written / Math.Max(1, total));
            });
            for (var c = 0; c < chunks.Count; c++) { flush(c); buffers[c] = null; }
            buffers = null;

            // index the chunks, then thin their parents from them
            Func<PlanNode, int> finish = null;
            finish = node =>
            {
                var cs = side / (1 << node.D);
                var cc = new[] { lx + (node.Ix + 0.5) * cs, ly + (node.Iy + 0.5) * cs, lz + (node.Iz + 0.5) * cs };
                if (node.Chunk >= 0)
                {
                    Cancel.ThrowIfCancellationRequested();
                    var path = file(node.Chunk);
                    int made;
                    if (node.Count <= ChunkMax || cs < 1e-3 || level + node.D >= MaxLevel)
                        made = InMemory(Load(path, cc, (int)Math.Min(node.Count, ChunkMax)), 0, 0, 0, cs, level + node.D);
                    else
                        made = External(new ChunkSource(path, cc), cc, cs, level + node.D, node.Count, Path.Combine(tmp, "sub" + node.Chunk));
                    File.Delete(path);
                    return made;
                }
                var children = new int[8];
                for (var o = 0; o < 8; o++) children[o] = node.Children[o] == null ? -1 : finish(node.Children[o]);
                return Thin(level + node.D, cc, cs, children);
            };
            var result = finish(top);
            try { Directory.Delete(tmp, true); } catch { }
            return result;
        }

        static void Put(byte[] b, int at, float f)
        {
            var u = PointCloudReader.Bits(f);
            b[at] = (byte)u; b[at + 1] = (byte)(u >> 8); b[at + 2] = (byte)(u >> 16); b[at + 3] = (byte)(u >> 24);
        }

        static PointSet Load(string path, double[] centre, int count)
        {
            var set = new PointSet { Xyz = new float[3 * count], Rgba = new byte[4 * count], Base = centre };
            const int per = 1 << 16;
            var raw = new byte[16 * per];
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
                while (set.Count < count)
                {
                    var n = Math.Min(PointCloudReader.Fill(f, raw, raw.Length) / 16, count - set.Count);
                    if (n == 0) break;
                    for (var i = 0; i < n; i++)
                    {
                        Buffer.BlockCopy(raw, 16 * i, set.Xyz, 12 * (set.Count + i), 12);
                        Buffer.BlockCopy(raw, 16 * i + 12, set.Rgba, 4 * (set.Count + i), 4);
                    }
                    set.Count += n;
                }
            return set;
        }

        /// <summary>Indexes a set of points held in memory; the cube's centre is given from the set's base.</summary>
        int InMemory(PointSet set, double cx, double cy, double cz, double side, int level)
        {
            var idx = new int[set.Count];
            for (var i = 0; i < idx.Length; i++) idx[i] = i;
            return Split(set, idx, new int[set.Count], 0, set.Count, cx, cy, cz, side, level);
        }

        int Split(PointSet set, int[] idx, int[] scratch, int start, int count, double cx, double cy, double cz, double side, int level)
        {
            var children = new[] { -1, -1, -1, -1, -1, -1, -1, -1 };
            if (count <= LeafMax || level >= MaxLevel || side < 1e-4)
            {
                var leaf = Write(set, idx, start, count, cx, cy, cz, level, children, count);
                _indexed += count;
                Progress?.Invoke("Indexing the points", 0.6 + 0.4 * _indexed / Math.Max(1, _total));
                return leaf;
            }
            var xyz = set.Xyz;
            var n = new int[8];
            for (var i = start; i < start + count; i++)
            {
                var p = 3 * idx[i];
                n[(xyz[p] >= cx ? 1 : 0) | (xyz[p + 1] >= cy ? 2 : 0) | (xyz[p + 2] >= cz ? 4 : 0)]++;
            }
            var at = new int[8];
            for (int o = 1; o < 8; o++) at[o] = at[o - 1] + n[o - 1];
            var first = (int[])at.Clone();
            for (var i = start; i < start + count; i++)
            {
                var p = 3 * idx[i];
                var o = (xyz[p] >= cx ? 1 : 0) | (xyz[p + 1] >= cy ? 2 : 0) | (xyz[p + 2] >= cz ? 4 : 0);
                scratch[start + at[o]++] = idx[i];
            }
            Array.Copy(scratch, start, idx, start, count);
            var q = side / 4;
            for (var o = 0; o < 8; o++)
                if (n[o] > 0)
                    children[o] = Split(set, idx, scratch, start + first[o], n[o],
                        cx + ((o & 1) != 0 ? q : -q), cy + ((o & 2) != 0 ? q : -q), cz + ((o & 4) != 0 ? q : -q), side / 2, level + 1);

            // the node's own points: the first one found in each cell of the grid over its cube
            Array.Clear(_bits, 0, _bits.Length);
            if (_picked.Length < count) _picked = new int[count];
            var picked = 0;
            double lx = cx - side / 2, ly = cy - side / 2, lz = cz - side / 2, inv = SampleGrid / side;
            for (var i = start; i < start + count; i++)
            {
                var p = 3 * idx[i];
                var cell = (Cell(xyz[p + 2], lz, inv, SampleGrid) * SampleGrid + Cell(xyz[p + 1], ly, inv, SampleGrid)) * SampleGrid + Cell(xyz[p], lx, inv, SampleGrid);
                var bit = 1UL << (cell & 63);
                if ((_bits[cell >> 6] & bit) != 0) continue;
                _bits[cell >> 6] |= bit;
                _picked[picked++] = idx[i];
            }
            return Write(set, _picked, 0, picked, cx, cy, cz, level, children, count);
        }

        void Room(int points)
        {
            if (_out.Length < 16 * points) _out = new byte[16 * points];
        }

        /// <summary>Writes a node whose points are some of a set: positions from the node's centre, then the colours.</summary>
        int Write(PointSet set, int[] which, int start, int count, double cx, double cy, double cz, int level, int[] children, long subtree)
        {
            Room(count);
            var node = new CloudNode { Level = level, Count = count, Subtree = subtree, Children = children };
            for (var k = 0; k < 3; k++) { node.Min[k] = float.MaxValue; node.Max[k] = float.MinValue; }
            node.Centre[0] = set.Base[0] + cx; node.Centre[1] = set.Base[1] + cy; node.Centre[2] = set.Base[2] + cz;
            var colours = 12 * count;
            for (var i = 0; i < count; i++)
            {
                var p = which[start + i];
                float x = (float)(set.Xyz[3 * p] - cx), y = (float)(set.Xyz[3 * p + 1] - cy), z = (float)(set.Xyz[3 * p + 2] - cz);
                Put(_out, 12 * i, x); Put(_out, 12 * i + 4, y); Put(_out, 12 * i + 8, z);
                Buffer.BlockCopy(set.Rgba, 4 * p, _out, colours + 4 * i, 4);
                Grow(node, (float)(node.Centre[0] + x), (float)(node.Centre[1] + y), (float)(node.Centre[2] + z));
            }
            return Append(node, 16 * count);
        }

        static void Grow(CloudNode node, float x, float y, float z)
        {
            if (x < node.Min[0]) node.Min[0] = x;
            if (y < node.Min[1]) node.Min[1] = y;
            if (z < node.Min[2]) node.Min[2] = z;
            if (x > node.Max[0]) node.Max[0] = x;
            if (y > node.Max[1]) node.Max[1] = y;
            if (z > node.Max[2]) node.Max[2] = z;
        }

        int Append(CloudNode node, int bytes)
        {
            node.Offset = _end;
            _points.Position = _end;
            _points.Write(_out, 0, bytes);
            _end += bytes;
            _nodes.Add(node);
            if (node.Level > _depth) _depth = node.Level;
            return _nodes.Count - 1;
        }

        /// <summary>Makes the node above some nodes already written, with one of their points for each cell of the grid over its cube.</summary>
        int Thin(int level, double[] centre, double side, int[] children)
        {
            var node = new CloudNode { Level = level, Children = children };
            Array.Copy(centre, node.Centre, 3);
            for (var k = 0; k < 3; k++) { node.Min[k] = float.MaxValue; node.Max[k] = float.MinValue; }
            Array.Clear(_bits, 0, _bits.Length);
            var xyz = new List<float>();
            var rgba = new List<byte>();
            double half = side / 2, inv = SampleGrid / side;
            byte[] raw = null;
            foreach (var c in children)
            {
                if (c < 0) continue;
                var child = _nodes[c];
                node.Subtree += child.Subtree;
                for (var k = 0; k < 3; k++)
                {
                    if (child.Min[k] < node.Min[k]) node.Min[k] = child.Min[k];
                    if (child.Max[k] > node.Max[k]) node.Max[k] = child.Max[k];
                }
                var bytes = 16 * child.Count;
                if (raw == null || raw.Length < bytes) raw = new byte[bytes];
                _points.Position = child.Offset;
                PointCloudReader.Fill(_points, raw, bytes);
                double dx = child.Centre[0] - centre[0], dy = child.Centre[1] - centre[1], dz = child.Centre[2] - centre[2];
                for (var i = 0; i < child.Count; i++)
                {
                    double x = dx + PointCloudReader.Single(raw, 12 * i), y = dy + PointCloudReader.Single(raw, 12 * i + 4), z = dz + PointCloudReader.Single(raw, 12 * i + 8);
                    var cell = (Cell(z, -half, inv, SampleGrid) * SampleGrid + Cell(y, -half, inv, SampleGrid)) * SampleGrid + Cell(x, -half, inv, SampleGrid);
                    var bit = 1UL << (cell & 63);
                    if ((_bits[cell >> 6] & bit) != 0) continue;
                    _bits[cell >> 6] |= bit;
                    xyz.Add((float)x); xyz.Add((float)y); xyz.Add((float)z);
                    var a = 12 * child.Count + 4 * i;
                    rgba.Add(raw[a]); rgba.Add(raw[a + 1]); rgba.Add(raw[a + 2]); rgba.Add(raw[a + 3]);
                }
            }
            node.Count = xyz.Count / 3;
            Room(node.Count);
            for (var i = 0; i < xyz.Count; i++) Put(_out, 4 * i, xyz[i]);
            rgba.CopyTo(_out, 12 * node.Count);
            return Append(node, 16 * node.Count);
        }
    }
}
