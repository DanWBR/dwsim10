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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// The point clouds of the 3D window, phase N0: the readers (E57, LAS, PLY and the text
    /// formats), the octree cache built in passes, the Plant3DCloud key and the synthetic scan.
    /// Every cloud is made here. Its points sit on a lattice of 1 mm, so a point read back is told
    /// from its neighbours by rounding and the clouds are compared point by point.
    /// </summary>
    [TestFixture]
    public class PointCloudTests
    {
        string _dir;
        string _cacheRoot;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-point-cloud-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _cacheRoot = CloudStore.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "cache");
        }

        [TearDown]
        public void TearDown()
        {
            CloudStore.CacheRoot = _cacheRoot;
            try { Directory.Delete(_dir, true); } catch { }
        }

        // ---- the clouds ----

        sealed class ArraySource : ICloudSource
        {
            readonly CloudPoint[] _points;
            public ArraySource(CloudPoint[] points) { _points = points; }

            public CloudInfo Read(CloudSink sink)
            {
                var info = new CloudInfo { Format = "test", HasColor = true, HasIntensity = true };
                var block = new CloudPoint[4096];
                for (var at = 0; at < _points.Length; at += block.Length)
                {
                    var n = Math.Min(block.Length, _points.Length - at);
                    Array.Copy(_points, at, block, 0, n);
                    Fold(info, block, n);
                    sink?.Invoke(block, n);
                }
                return info;
            }
        }

        static void Fold(CloudInfo info, CloudPoint[] block, int n)
        {
            for (var i = 0; i < n; i++)
            {
                var p = block[i];
                info.Min[0] = Math.Min(info.Min[0], p.X); info.Min[1] = Math.Min(info.Min[1], p.Y); info.Min[2] = Math.Min(info.Min[2], p.Z);
                info.Max[0] = Math.Max(info.Max[0], p.X); info.Max[1] = Math.Max(info.Max[1], p.Y); info.Max[2] = Math.Max(info.Max[2], p.Z);
                info.IntensityMin = Math.Min(info.IntensityMin, p.Intensity);
                info.IntensityMax = Math.Max(info.IntensityMax, p.Intensity);
            }
            info.Count += n;
        }

        /// <summary>
        /// Points on a lattice of 1 mm, each one used once: a floor, a wall and a dense clump. The
        /// offset puts them where a survey would (hundreds of kilometres from the origin).
        /// </summary>
        static CloudPoint[] Lattice(int count, double ox = 0, double oy = 0, double oz = 0, int seed = 7)
        {
            var rnd = new Random(seed);
            var used = new HashSet<long>();
            var points = new List<CloudPoint>(count);
            while (points.Count < count)
            {
                int x, y, z;
                var kind = rnd.Next(10);
                if (kind < 5) { x = rnd.Next(40000); y = rnd.Next(30000); z = rnd.Next(20); }             // the floor, 40 m by 30 m
                else if (kind < 8) { x = rnd.Next(40000); y = 12000 + rnd.Next(20); z = rnd.Next(9000); } // a wall
                else { x = 5000 + rnd.Next(400); y = 5000 + rnd.Next(400); z = 1000 + rnd.Next(400); }    // a clump of 0.4 m
                var key = ((long)x << 42) | ((long)y << 21) | (long)z;
                if (!used.Add(key)) continue;
                points.Add(new CloudPoint
                {
                    X = ox + x * 0.001, Y = oy + y * 0.001, Z = oz + z * 0.001,
                    R = (byte)(x & 255), G = (byte)(y & 255), B = (byte)(z & 255),
                    Intensity = (x % 1000) / 1000f
                });
            }
            return points.ToArray();
        }

        static long Key(CloudPoint p, double ox, double oy, double oz)
            => ((long)Math.Round((p.X - ox) * 1000) << 42) | ((long)Math.Round((p.Y - oy) * 1000) << 21) | (long)Math.Round((p.Z - oz) * 1000);

        static List<CloudPoint> ReadAll(string path, out CloudInfo info)
        {
            var list = new List<CloudPoint>();
            info = PointCloudReader.Read(path, (block, n) => { for (var i = 0; i < n; i++) list.Add(block[i]); });
            return list;
        }

        /// <summary>The points read are the points written: the same places and colours, and the intensity within a tolerance.</summary>
        static void AssertSame(CloudPoint[] expected, List<CloudPoint> got, double ox, double oy, double oz, double intensityTolerance, bool colour = true)
        {
            Assert.That(got.Count, Is.EqualTo(expected.Length));
            var byKey = expected.ToDictionary(p => Key(p, ox, oy, oz));
            var seen = new HashSet<long>();
            foreach (var p in got)
            {
                var key = Key(p, ox, oy, oz);
                CloudPoint e;
                Assert.That(byKey.TryGetValue(key, out e), Is.True, "a point that was not written came back");
                Assert.That(seen.Add(key), Is.True, "a point came back twice");
                Assert.That(Math.Abs(p.X - e.X) + Math.Abs(p.Y - e.Y) + Math.Abs(p.Z - e.Z), Is.LessThan(2e-4));
                if (colour) Assert.That(new[] { p.R, p.G, p.B }, Is.EqualTo(new[] { e.R, e.G, e.B }));
                if (intensityTolerance >= 0) Assert.That(p.Intensity, Is.EqualTo(e.Intensity).Within(intensityTolerance));
            }
        }

        // ---- the readers ----

        [Test]
        public void TextFilesAreReadByTheirColumns()
        {
            var points = Lattice(5000, 500000, 7400000, 12);
            foreach (var ext in new[] { ".pts", ".xyz" })
            {
                var path = Path.Combine(_dir, "cloud" + ext);
                PointCloudWriter.Write(path, new ArraySource(points));
                CloudInfo info;
                var got = ReadAll(path, out info);
                Assert.That(info.HasColor && info.HasIntensity, Is.True, ext);
                AssertSame(points, got, 500000, 7400000, 12, 1e-3);
            }

            // a header, commas, and normals where the colour would be: the normals are not a colour
            var csv = Path.Combine(_dir, "normals.csv");
            File.WriteAllText(csv, "x,y,z,nx,ny,nz\n1.5,2.5,3.5,0.000000,0.000000,1.000000\n-4,5e-1,6,1.0,0.0,0.0\n\n");
            CloudInfo ci;
            var rows = ReadAll(csv, out ci);
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(ci.HasColor, Is.False);
            Assert.That(new[] { rows[1].X, rows[1].Y, rows[1].Z }, Is.EqualTo(new[] { -4, 0.5, 6.0 }));

            var xyz = Path.Combine(_dir, "plain.txt");
            File.WriteAllText(xyz, "1 2 3\r\n4\t5\t6\r\n");
            Assert.That(ReadAll(xyz, out ci).Count, Is.EqualTo(2));
            Assert.That(ci.HasColor || ci.HasIntensity, Is.False);
        }

        [Test]
        public void APtxFilePutsEachScanInPlaceAndLeavesOutTheEmptyPoints()
        {
            // two scans of a 2 x 2 grid; the second one is turned a quarter turn about Z and moved
            var text = new StringBuilder();
            text.Append("2\n2\n0 0 0\n1 0 0\n0 1 0\n0 0 1\n1 0 0 0\n0 1 0 0\n0 0 1 0\n0 0 0 1\n");
            text.Append("1 0 0 0.5\n0 0 0 0.5\n0 2 0 0.25\n0 0 3 0.75\n");
            text.Append("2\n2\n10 20 30\n0 1 0\n-1 0 0\n0 0 1\n0 1 0 0\n-1 0 0 0\n0 0 1 0\n10 20 30 1\n");
            text.Append("1 0 0 0.5 255 128 0\n0 0 0 0.5 0 0 0\n0 1 0 0.5 1 2 3\n0 0 1 0.5 4 5 6\n");
            var path = Path.Combine(_dir, "scan.ptx");
            File.WriteAllText(path, text.ToString());
            CloudInfo info;
            var got = ReadAll(path, out info);
            Assert.That(got.Count, Is.EqualTo(6));
            Assert.That(info.Stations.Count, Is.EqualTo(2));
            Assert.That(info.Stations[1].Position, Is.EqualTo(new[] { 10.0, 20, 30 }));
            Assert.That(info.Stations.Select(s => s.Points), Is.EqualTo(new long[] { 3, 3 }));
            // x of the second scan goes along +Y, y along -X
            Assert.That(new[] { got[3].X, got[3].Y, got[3].Z }, Is.EqualTo(new[] { 10.0, 21, 30 }));
            Assert.That(new[] { got[4].X, got[4].Y, got[4].Z }, Is.EqualTo(new[] { 9.0, 20, 30 }));
            Assert.That(new[] { got[3].R, got[3].G, got[3].B }, Is.EqualTo(new byte[] { 255, 128, 0 }));
        }

        [Test]
        public void LasIsReadWithItsScaleItsOffsetAndItsColour()
        {
            var points = Lattice(20000, 500000, 7400000, 12);
            var path = Path.Combine(_dir, "cloud.las");
            PointCloudWriter.Write(path, new ArraySource(points));
            CloudInfo info;
            var got = ReadAll(path, out info);
            Assert.That(info.HasColor, Is.True);
            AssertSame(points, got, 500000, 7400000, 12, -1);
            // the intensity is spread over 16 bits: its order is kept
            var byKey = points.ToDictionary(p => Key(p, 500000, 7400000, 12));
            foreach (var p in got.Take(500))
                Assert.That(p.Intensity / 65535.0, Is.EqualTo(byKey[Key(p, 500000, 7400000, 12)].Intensity / 0.999).Within(1e-3));

            // LAS 1.4, point format 7: a longer header, the count in 64 bits, the colour after the GPS time,
            // and 8 bit colours written as they are
            var las14 = Path.Combine(_dir, "v14.las");
            using (var w = new BinaryWriter(File.Create(las14)))
            {
                var h = new byte[375];
                Encoding.ASCII.GetBytes("LASF").CopyTo(h, 0);
                h[24] = 1; h[25] = 4;
                BitConverter.GetBytes((ushort)375).CopyTo(h, 94);
                BitConverter.GetBytes((uint)375).CopyTo(h, 96);
                h[104] = 7;
                BitConverter.GetBytes((ushort)36).CopyTo(h, 105);
                for (var k = 0; k < 3; k++)
                {
                    BitConverter.GetBytes(0.001).CopyTo(h, 131 + 8 * k);
                    BitConverter.GetBytes(100.0 * (k + 1)).CopyTo(h, 155 + 8 * k);
                }
                BitConverter.GetBytes((ulong)2).CopyTo(h, 247);
                w.Write(h);
                for (var i = 0; i < 2; i++)
                {
                    var r = new byte[36];
                    BitConverter.GetBytes(1000 * (i + 1)).CopyTo(r, 0);
                    BitConverter.GetBytes(-2000).CopyTo(r, 4);
                    BitConverter.GetBytes(3000).CopyTo(r, 8);
                    BitConverter.GetBytes((ushort)(700 + i)).CopyTo(r, 12);
                    BitConverter.GetBytes((ushort)10).CopyTo(r, 30);
                    BitConverter.GetBytes((ushort)20).CopyTo(r, 32);
                    BitConverter.GetBytes((ushort)(30 + i)).CopyTo(r, 34);
                    w.Write(r);
                }
            }
            got = ReadAll(las14, out info);
            Assert.That(got.Count, Is.EqualTo(2));
            Assert.That(new[] { got[1].X, got[1].Y, got[1].Z }, Is.EqualTo(new[] { 102.0, 198, 303 }).Within(1e-9));
            Assert.That(new[] { got[1].R, got[1].G, got[1].B }, Is.EqualTo(new byte[] { 10, 20, 31 }));
            Assert.That(got[1].Intensity, Is.EqualTo(701));
        }

        [Test]
        public void APlyFileWithoutFacesIsACloud()
        {
            var points = Lattice(20000, 100, 200, 0);
            var path = Path.Combine(_dir, "cloud.ply");
            PointCloudWriter.Write(path, new ArraySource(points));
            Assert.That(PointCloudReader.Handles(path), Is.True);
            CloudInfo info;
            AssertSame(points, ReadAll(path, out info), 100, 200, 0, 1e-6);

            var ascii = Path.Combine(_dir, "ascii.ply");
            File.WriteAllText(ascii, "ply\nformat ascii 1.0\nelement vertex 2\nproperty float x\nproperty float y\nproperty float z\nproperty uchar red\nproperty uchar green\nproperty uchar blue\nend_header\n1 2 3 10 20 30\n4 5 6 40 50 60\n");
            var got = ReadAll(ascii, out info);
            Assert.That(got.Count, Is.EqualTo(2));
            Assert.That(new[] { got[1].X, got[1].Y, got[1].Z }, Is.EqualTo(new[] { 4.0, 5, 6 }));
            Assert.That(got[1].B, Is.EqualTo(60));

            // big-endian floats
            var big = Path.Combine(_dir, "big.ply");
            using (var f = File.Create(big))
            {
                var head = Encoding.ASCII.GetBytes("ply\nformat binary_big_endian 1.0\nelement vertex 1\nproperty float x\nproperty float y\nproperty float z\nend_header\n");
                f.Write(head, 0, head.Length);
                foreach (var v in new[] { 1.5f, -2.25f, 1024f })
                {
                    var b = BitConverter.GetBytes(v);
                    Array.Reverse(b);
                    f.Write(b, 0, 4);
                }
            }
            got = ReadAll(big, out info);
            Assert.That(new[] { got[0].X, got[0].Y, got[0].Z }, Is.EqualTo(new[] { 1.5, -2.25, 1024 }));

            // a mesh is not a cloud
            var mesh = Path.Combine(_dir, "mesh.ply");
            File.WriteAllText(mesh, "ply\nformat ascii 1.0\nelement vertex 3\nproperty float x\nproperty float y\nproperty float z\nelement face 1\nproperty list uchar int vertex_indices\nend_header\n0 0 0\n1 0 0\n0 1 0\n3 0 1 2\n");
            Assert.That(PointCloudReader.Handles(mesh), Is.False);
            Assert.That(PointCloudReader.Handles(Path.Combine(_dir, "cloud.e57")), Is.True);
            Assert.That(PointCloudReader.Handles(Path.Combine(_dir, "plant.glb")), Is.False);
        }

        [Test]
        public void E57IsReadWithPackedIntegersAndWithDoubles()
        {
            Assert.That(PointCloudWriter.Crc32C(Encoding.ASCII.GetBytes("123456789"), 9), Is.EqualTo(0xE3069283u), "the CRC-32C check value");
            // more points than a packet holds, so that the bits of one packet go on in the next
            var points = Lattice(30000, 500000, 7400000, 12);
            foreach (var scaled in new[] { true, false })
            {
                var path = Path.Combine(_dir, scaled ? "scaled.e57" : "double.e57");
                PointCloudWriter.WriteE57(path, new[] { new E57ScanOut { Name = "one", Source = new ArraySource(points) } }, scaled);
                Assert.That(new FileInfo(path).Length % 1024, Is.EqualTo(0), "an E57 file is made of whole pages");
                CloudInfo info;
                var got = ReadAll(path, out info);
                Assert.That(info.Warnings, Is.Empty);
                Assert.That(info.Stations.Single().Name, Is.EqualTo("one"));
                AssertSame(points, got, 500000, 7400000, 12, 1e-6);
            }
        }

        [Test]
        public void E57PutsEachScanInTheFileFrameByItsPose()
        {
            var a = Lattice(3000, 0, 0, 0, 1);
            var b = Lattice(3000, 0, 0, 0, 2);
            var path = Path.Combine(_dir, "two.e57");
            var s = Math.Sqrt(0.5);
            PointCloudWriter.WriteE57(path, new[]
            {
                new E57ScanOut { Name = "a", Source = new ArraySource(a) },
                // a quarter turn about Z, then a move
                new E57ScanOut { Name = "b", Source = new ArraySource(b), Rotation = new[] { s, 0, 0, s }, Translation = new[] { 100.0, 200, 5 } }
            }, true);
            CloudInfo info;
            var got = ReadAll(path, out info);
            Assert.That(info.Stations.Select(x => x.Points), Is.EqualTo(new long[] { 3000, 3000 }));
            Assert.That(info.Stations[1].Position, Is.EqualTo(new[] { 100.0, 200, 5 }));
            AssertSame(a, got.Take(3000).ToList(), 0, 0, 0, 1e-6);
            var turned = b.Select(p => new CloudPoint { X = 100 - p.Y, Y = 200 + p.X, Z = 5 + p.Z, R = p.R, G = p.G, B = p.B, Intensity = p.Intensity }).ToArray();
            AssertSame(turned, got.Skip(3000).ToList(), 100 - 30, 200, 5, 1e-6);
        }

        [Test]
        public void FormatsDWSIMDoesNotReadSayWhatToDo()
        {
            foreach (var name in new[] { "cloud.laz", "cloud.rcp", "cloud.docx" })
            {
                var path = Path.Combine(_dir, name);
                File.WriteAllText(path, "x");
                var e = Assert.Throws<NotSupportedException>(() => PointCloudReader.Read(path, null));
                Assert.That(e.Message, Does.Contain("E57"));
            }
        }

        // ---- the octree ----

        /// <summary>The leaves hold the cloud once; an inner node holds some of the points below it; every node's points are in its cube.</summary>
        static void AssertTree(CloudOctree tree, CloudPoint[] points, double ox, double oy, double oz)
        {
            var index = tree.Index;
            Assert.That(index.Count, Is.EqualTo(points.Length));
            Assert.That(tree.Nodes[index.Root].Subtree, Is.EqualTo(points.Length));
            Assert.That(tree.Nodes[index.Root].Level, Is.EqualTo(0));
            var leaves = new List<CloudPoint>();
            foreach (var leaf in tree.Leaves()) tree.ReadNode(leaf, (block, n) => { for (var i = 0; i < n; i++) leaves.Add(block[i]); });
            // the cache keeps the intensity in a byte
            AssertSame(points, leaves, ox, oy, oz, 1.0 / 254);

            var keys = new HashSet<long>(points.Select(p => Key(p, ox, oy, oz)));
            float[] xyz = null;
            byte[] rgba = null;
            for (var i = 0; i < tree.Nodes.Length; i++)
            {
                var node = tree.Nodes[i];
                var half = index.Side / (1 << node.Level) / 2 + 1e-4;
                var n = tree.ReadNode(i, ref xyz, ref rgba);
                Assert.That(n, Is.GreaterThan(0));
                for (var k = 0; k < 3 * n; k++) Assert.That(Math.Abs(xyz[k]), Is.LessThanOrEqualTo(half), "a point outside its node's cube");
                if (node.Leaf) { Assert.That(node.Subtree, Is.EqualTo(node.Count)); continue; }
                Assert.That(node.Count, Is.LessThanOrEqualTo(node.Subtree));
                Assert.That(node.Subtree, Is.EqualTo(node.Children.Where(c => c >= 0).Sum(c => tree.Nodes[c].Subtree)));
                foreach (var c in node.Children.Where(c => c >= 0)) Assert.That(tree.Nodes[c].Level, Is.EqualTo(node.Level + 1));
                tree.ReadNode(i, (block, m) =>
                {
                    for (var j = 0; j < m; j++) Assert.That(keys.Contains(Key(block[j], ox, oy, oz)), Is.True, "an inner node has a point that is not in the cloud");
                });
            }
            // a cut through the tree is the whole cloud, thinner
            var cut = tree.Cut(1).ToList();
            Assert.That(cut.Sum(i => tree.Nodes[i].Subtree), Is.EqualTo(points.Length));
            if (tree.Nodes.Any(n => n.Level > 1)) Assert.That(cut.Sum(i => (long)tree.Nodes[i].Count), Is.LessThan(points.Length));
        }

        [Test]
        public void ACloudThatFitsInMemoryIsIndexedInOnePass()
        {
            var points = Lattice(150000, 500000, 7400000, 12);
            var folder = Path.Combine(_dir, "tree");
            var passes = 0;
            var source = new Counting(new ArraySource(points), () => passes++);
            var index = new CloudOctreeBuilder { LeafMax = 5000 }.Build(source, folder, "abc");
            Assert.That(passes, Is.EqualTo(1));
            Assert.That(index.Fingerprint, Is.EqualTo("abc"));
            Assert.That(index.HasColor && index.HasIntensity, Is.True);
            Assert.That(Directory.Exists(Path.Combine(folder, "tmp")), Is.False);
            using (var tree = CloudOctree.Open(folder))
            {
                Assert.That(tree.Nodes.Length, Is.GreaterThan(30));
                Assert.That(tree.Nodes.Where(n => n.Leaf).Max(n => n.Count), Is.LessThanOrEqualTo(5000));
                AssertTree(tree, points, 500000, 7400000, 12);
            }
        }

        sealed class Counting : ICloudSource
        {
            readonly ICloudSource _inner;
            readonly Action _read;
            public Counting(ICloudSource inner, Action read) { _inner = inner; _read = read; }
            public CloudInfo Read(CloudSink sink) { _read(); return _inner.Read(sink); }
        }

        [Test]
        public void ACloudLargerThanAChunkIsIndexedThroughFilesOnDisk()
        {
            // the clump has more points than a chunk in one cell of the grid, so that cell is split again on disk
            var points = Lattice(150000, 500000, 7400000, 12);
            var folder = Path.Combine(_dir, "tree");
            var passes = 0;
            var steps = new List<string>();
            var builder = new CloudOctreeBuilder { ChunkMax = 12000, LeafMax = 1500, Progress = (what, done) => { if (steps.LastOrDefault() != what) steps.Add(what); } };
            builder.Build(new Counting(new ArraySource(points), () => passes++), folder);
            Assert.That(passes, Is.EqualTo(3), "the box, the counts and the sorting");
            Assert.That(steps, Does.Contain("Sorting the points"));
            Assert.That(Directory.Exists(Path.Combine(folder, "tmp")), Is.False, "the chunk files are taken away");
            using (var tree = CloudOctree.Open(folder))
            {
                Assert.That(tree.Nodes.Where(n => n.Leaf).Max(n => n.Count), Is.LessThanOrEqualTo(1500));
                AssertTree(tree, points, 500000, 7400000, 12);
            }
        }

        [Test]
        public void ACloudWithoutColourIsKeptInGreyByItsIntensity()
        {
            var path = Path.Combine(_dir, "grey.xyz");
            File.WriteAllText(path, "0 0 0 10\n1 0 0 20\n0 1 0 30\n");
            var folder = Path.Combine(_dir, "tree");
            var index = new CloudOctreeBuilder().Build(PointCloudReader.Open(path), folder);
            Assert.That(index.HasColor, Is.False);
            Assert.That(index.IntensityRange, Is.EqualTo(new[] { 10.0, 30 }));
            using (var tree = CloudOctree.Open(folder))
            {
                float[] xyz = null;
                byte[] rgba = null;
                Assert.That(tree.ReadNode(index.Root, ref xyz, ref rgba), Is.EqualTo(3));
                Assert.That(rgba.Take(12), Is.EqualTo(new byte[] { 0, 0, 0, 0, 128, 128, 128, 128, 255, 255, 255, 255 }));
            }
        }

        // ---- the flowsheet's key and the cache ----

        [Test]
        public void TheFlowsheetKeepsTheReferenceAndTheCacheIsMadeOnce()
        {
            var points = Lattice(20000, 500000, 7400000, 12);
            var path = Path.Combine(_dir, "site.e57");
            PointCloudWriter.Write(path, new ArraySource(points));
            var reference = CloudStore.Reference(path, Path.Combine(_dir, "case.dwxmz"));
            Assert.That(reference.RelativePath, Is.EqualTo("site.e57"));
            Assert.That(reference.Place.Up, Is.EqualTo(UpAxis.Z));
            Assert.That(CloudStore.Fingerprint(path), Is.EqualTo(reference.Fingerprint));

            using (var tree = CloudStore.Import(reference))
            {
                Assert.That(reference.Count, Is.EqualTo(20000));
                Assert.That(reference.Format, Is.EqualTo("e57"));
                AssertTree(tree, points, 500000, 7400000, 12);
            }
            var written = File.GetLastWriteTimeUtc(CloudOctree.IndexPath(CloudStore.CacheFolder(reference)));
            using (CloudStore.Import(reference)) { }
            Assert.That(File.GetLastWriteTimeUtc(CloudOctree.IndexPath(CloudStore.CacheFolder(reference))), Is.EqualTo(written), "the second import opens the cache");

            var fs = Flowsheet.Create("point cloud");
            var clouds = new PlantClouds();
            reference.Place.Rotation = 30;
            reference.Place.Offset = new[] { 1.0, 2, 3 };
            clouds.Clouds.Add(reference);
            CloudStore.Save(fs.Inner, clouds);
            var back = CloudStore.Load(fs.Inner).Clouds.Single();
            Assert.That(back.Fingerprint, Is.EqualTo(reference.Fingerprint));
            Assert.That(back.Place.Rotation, Is.EqualTo(30));
            Assert.That(back.Place.Offset, Is.EqualTo(new[] { 1.0, 2, 3 }));
            Assert.That(CloudStore.CacheFolder(back), Is.EqualTo(CloudStore.CacheFolder(reference)), "moving the cloud in the plant keeps its cache");
            Assert.That(CloudStore.Locate(back, Path.Combine(_dir, "case.dwxmz")), Is.EqualTo(Path.GetFullPath(path)));
            Assert.That(CloudStore.LooksChanged(back, path), Is.False);

            // another file has another fingerprint
            var other = Path.Combine(_dir, "other.e57");
            PointCloudWriter.Write(other, new ArraySource(Lattice(20000, 500000, 7400000, 12, 8)));
            Assert.That(CloudStore.Fingerprint(other), Is.Not.EqualTo(reference.Fingerprint));

            CloudStore.Save(fs.Inner, new PlantClouds());
            Assert.That(CloudStore.Text(fs.Inner), Is.Null);
            Assert.That(CloudStore.Load(fs.Inner).Clouds, Is.Empty);
        }

        [Test]
        public void AnImportThatFailsDoesNotLeaveACache()
        {
            var path = Path.Combine(_dir, "empty.xyz");
            File.WriteAllText(path, "nothing here\n");
            var reference = CloudStore.Reference(path);
            Assert.Throws<InvalidDataException>(() => CloudStore.Import(reference));
            Assert.That(Directory.Exists(CloudStore.CacheFolder(reference)), Is.False);
        }

        // ---- the synthetic scan ----

        static SyntheticScan Yard()
        {
            var scan = new SyntheticScan { AngleStep = 0.5, Noise = 0.002 };
            scan.AddCylinder("V-100", new[] { 0.0, 0, 0.5 }, new[] { 0.0, 0, 6.5 }, 1.0);
            scan.AddCylinder("L-1", new[] { -8.0, 3, 2.5 }, new[] { 8.0, 3, 2.5 }, 0.0841, true);
            scan.Shapes.Add(new ScanShape { Kind = ScanShapeKind.Box, Owner = "P-100", Point = new[] { 5.0, -3, 0.4 }, Half = new[] { 0.6, 0.3, 0.4 } });
            scan.Shapes.Add(new ScanShape { Kind = ScanShapeKind.Sphere, Owner = "T-100", Point = new[] { -6.0, -5, 2.0 }, Radius = 2.0 });
            scan.Shapes.Add(new ScanShape { Kind = ScanShapeKind.Head, Owner = "V-100", Part = "top head", Point = new[] { 0.0, 0, 6.5 }, Axis = new[] { 0.0, 0, 1 }, Radius = 1.0, Height = 0.5 });
            scan.Stations.Add(new[] { 6.0, 8, 1.8 });
            scan.Stations.Add(new[] { -7.0, 6, 1.8 });
            return scan;
        }

        [Test]
        public void ASyntheticScanPutsItsPointsOnTheSolidsTheScannerSees()
        {
            var scan = Yard();
            var points = new List<CloudPoint>();
            var labels = new List<int>();
            scan.Labels = (ids, n) => { for (var i = 0; i < n; i++) labels.Add(ids[i]); };
            var info = scan.Read((block, n) => { for (var i = 0; i < n; i++) points.Add(block[i]); });
            Assert.That(labels.Count, Is.EqualTo(points.Count));
            Assert.That(info.Count, Is.EqualTo(points.Count));
            Assert.That(info.Stations.Count, Is.EqualTo(2));
            Assert.That(info.Stations.Sum(s => s.Points), Is.EqualTo(points.Count));
            Assert.That(points.Count, Is.GreaterThan(100000));

            // each point lies on the solid it says, within the noise of the range
            const double tol = 0.012;
            var perShape = new int[scan.Shapes.Count];
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (labels[i] < 0) { Assert.That(Math.Abs(p.Z), Is.LessThan(0.05), "a ground point"); continue; }
                var s = scan.Shapes[labels[i]];
                perShape[labels[i]]++;
                double dx = p.X - s.Point[0], dy = p.Y - s.Point[1], dz = p.Z - s.Point[2];
                switch (s.Kind)
                {
                    case ScanShapeKind.Cylinder:
                        {
                            var along = dx * s.Axis[0] + dy * s.Axis[1] + dz * s.Axis[2];
                            var radial = Math.Sqrt(Math.Max(0, dx * dx + dy * dy + dz * dz - along * along));
                            var onSide = Math.Abs(radial - s.Radius) < tol && along > -tol && along < s.Height + tol;
                            var onEnd = radial < s.Radius + tol && (Math.Abs(along) < tol || Math.Abs(along - s.Height) < tol);
                            Assert.That(onSide || onEnd, Is.True, "a point off its cylinder");
                            break;
                        }
                    case ScanShapeKind.Sphere:
                        Assert.That(Math.Sqrt(dx * dx + dy * dy + dz * dz), Is.EqualTo(s.Radius).Within(tol));
                        break;
                    case ScanShapeKind.Head:
                        {
                            var radial = Math.Sqrt(dx * dx + dy * dy);
                            Assert.That(radial * radial / (s.Radius * s.Radius) + dz * dz / (s.Height * s.Height), Is.EqualTo(1).Within(0.08));
                            break;
                        }
                    case ScanShapeKind.Box:
                        Assert.That(Math.Abs(dx) < s.Half[0] + tol && Math.Abs(dy) < s.Half[1] + tol && Math.Abs(dz) < s.Half[2] + tol, Is.True);
                        break;
                }
            }
            Assert.That(perShape.All(c => c > 20), Is.True, "every solid is seen: " + string.Join(",", perShape));

            // the same scan again gives the same points
            var again = new List<CloudPoint>();
            scan.Labels = null;
            scan.Read((block, n) => { for (var i = 0; i < n; i++) again.Add(block[i]); });
            Assert.That(again.Count, Is.EqualTo(points.Count));
            for (var i = 0; i < points.Count; i += 97)
                Assert.That(new[] { again[i].X, again[i].Y, again[i].Z }, Is.EqualTo(new[] { points[i].X, points[i].Y, points[i].Z }));
        }

        [Test]
        public void ASyntheticScanSeesOneSideOfAVesselAndNotWhatIsBehindIt()
        {
            var scan = new SyntheticScan { AngleStep = 0.25, Noise = 0 };
            scan.AddCylinder("V-100", new[] { 0.0, 0, 0 }, new[] { 0.0, 0, 6 }, 1.0);
            // a pipe that runs behind the vessel, as the scanner at +X sees it
            scan.AddCylinder("L-1", new[] { -3.0, -6, 1.8 }, new[] { -3.0, 6, 1.8 }, 0.1, true);
            scan.Stations.Add(new[] { 10.0, 0, 1.8 });
            var vessel = new List<CloudPoint>();
            var pipe = new List<CloudPoint>();
            var labels = new List<int>();
            scan.Labels = (ids, n) => { labels.Clear(); for (var i = 0; i < n; i++) labels.Add(ids[i]); };
            scan.Read((block, n) =>
            {
                for (var i = 0; i < n; i++)
                    if (labels[i] == 0) vessel.Add(block[i]);
                    else if (labels[i] == 1) pipe.Add(block[i]);
            });
            Assert.That(vessel.Count, Is.GreaterThan(1000));
            // the half of the shell that faces the scanner, and none of the other
            Assert.That(vessel.Where(p => p.Z > 0.01 && p.Z < 5.99).All(p => p.X > 0.09), Is.True);
            // the pipe is hidden where the vessel stands in front of it (the shadow is wider than the vessel), and seen at its ends
            Assert.That(pipe.Count, Is.GreaterThan(50));
            Assert.That(pipe.Any(p => Math.Abs(p.Y) < 1.2), Is.False, "the pipe is seen through the vessel");
            Assert.That(pipe.Any(p => p.Y > 3) && pipe.Any(p => p.Y < -3), Is.True);

            // twice as far, about a quarter of the points on the same wall
            var wall = new SyntheticScan { AngleStep = 0.25, Noise = 0, Ground = false };
            wall.Shapes.Add(new ScanShape { Kind = ScanShapeKind.Box, Point = new[] { 0.0, 0, 1.8 }, Half = new[] { 0.01, 0.5, 0.5 } });
            wall.Stations.Add(new[] { 5.0, 0, 1.8 });
            var near = wall.Read(null).Count;
            wall.Stations[0] = new[] { 10.0, 0, 1.8 };
            var far = wall.Read(null).Count;
            Assert.That((double)near / far, Is.EqualTo(4).Within(0.6));
        }

        [Test]
        public void ASyntheticScanIsMadeFromAPlantModel()
        {
            var model = new PlantModel { Name = "plant" };
            var drum = new EquipmentItem { Name = "id1", Tag = "V-100", Origin = new Vec3(10000, 5000, 0) };
            drum.Parts.Add(Primitive.Cylinder("shell", new Vec3(-2000, 0, 1500), "X", 1200, 4000, "#3366CC", true));
            drum.Parts.Add(new Primitive { Kind = PrimitiveKind.Head, Name = "head", Point = new Vec3(2000, 0, 1500), AxisVector = Vec3.PlusX, Diameter = 1200, Depth = 300 });
            drum.Parts.Add(Primitive.Box("saddle", new Vec3(0, 0, 450), 300, 1000, 900, "#808080"));
            drum.Parts.Add(Primitive.Torus("ring", new Vec3(0, 0, 1500), 700, 20, "#808080"));
            model.Equipment.Add(drum);
            var line = new PipeRun { Name = "s1", Tag = "L-1", OuterDiameter = 168.3, Insulation = 50 };
            line.Path.AddRange(new[] { new Vec3(10000, 5000, 2100), new Vec3(10000, 5000, 4000), new Vec3(20000, 5000, 4000) });
            model.Pipes.Add(line);

            var scan = SyntheticScan.FromModel(model);
            // the shell, the head and the saddle (the ring is left out), then two lengths of pipe and the ball at the turn
            Assert.That(scan.Shapes.Select(s => s.Kind), Is.EqualTo(new[] { ScanShapeKind.Cylinder, ScanShapeKind.Head, ScanShapeKind.Box, ScanShapeKind.Cylinder, ScanShapeKind.Cylinder, ScanShapeKind.Sphere }));
            var shell = scan.Shapes[0];
            Assert.That(shell.Owner, Is.EqualTo("V-100"));
            Assert.That(shell.Point, Is.EqualTo(new[] { 8.0, 5, 1.5 }).Within(1e-9));
            Assert.That(shell.Axis, Is.EqualTo(new[] { 1.0, 0, 0 }));
            Assert.That(new[] { shell.Radius, shell.Height }, Is.EqualTo(new[] { 0.6, 4.0 }).Within(1e-9));
            Assert.That(new[] { shell.R, shell.G, shell.B }, Is.EqualTo(new byte[] { 0x33, 0x66, 0xCC }));
            var pipe = scan.Shapes[4];
            Assert.That(pipe.IsPipe && pipe.Owner == "L-1", Is.True);
            Assert.That(pipe.Radius, Is.EqualTo(0.13415).Within(1e-9), "the insulation is part of what the scanner sees");
            Assert.That(pipe.Height, Is.EqualTo(10).Within(1e-9));

            // the grid of stations stands round the plant, and its scan goes through the octree as a file does
            scan.AngleStep = 1;
            scan.StationSpacing = 10;
            Assert.That(scan.StationList().Count, Is.GreaterThanOrEqualTo(4));
            var folder = Path.Combine(_dir, "tree");
            var index = new CloudOctreeBuilder { LeafMax = 4000 }.Build(scan, folder);
            Assert.That(index.Count, Is.GreaterThan(20000));
            Assert.That(index.Stations.Count, Is.EqualTo(scan.StationList().Count));
            // the scanner stands below the line, so it sees up to near the top of the insulation and not above it
            Assert.That(index.Max[2], Is.InRange(3.95, 4.15));
        }

        // ---- the size the phase promises ----

        /// <summary>Points made on the fly, without holding them: flat floors, one above the other, with a little relief.</summary>
        sealed class Endless : ICloudSource
        {
            readonly long _count;
            public Endless(long count) { _count = count; }

            public CloudInfo Read(CloudSink sink)
            {
                var info = new CloudInfo { Format = "test", HasColor = true, HasIntensity = true };
                var block = new CloudPoint[1 << 16];
                ulong state = 88172645463325252UL;
                for (long done = 0; done < _count;)
                {
                    var n = (int)Math.Min(block.Length, _count - done);
                    for (var i = 0; i < n; i++)
                    {
                        state ^= state << 13; state ^= state >> 7; state ^= state << 17;
                        var x = (state & 0xFFFFF) / 1048576.0 * 300;
                        var y = ((state >> 20) & 0xFFFFF) / 1048576.0 * 200;
                        var floor = (int)((state >> 40) & 7);
                        block[i].X = 500000 + x; block[i].Y = 7400000 + y;
                        block[i].Z = floor * 4 + 0.05 * Math.Sin(x) * Math.Cos(y) + ((state >> 44) & 0xFF) / 25600.0;
                        block[i].R = (byte)(state >> 52); block[i].G = (byte)(floor * 30); block[i].B = 90;
                        block[i].Intensity = (float)(x / 300);
                    }
                    Fold(info, block, n);
                    sink?.Invoke(block, n);
                    done += n;
                }
                return info;
            }
        }

        // ---- the link of the 3D window (phase N1) ----

        static JObject Wait(List<JObject> sent, string type, int seconds = 60)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    var m = sent.LastOrDefault(x => (string)x["type"] == type && (string)x["state"] != "importing");
                    if (m != null) return m;
                }
                System.Threading.Thread.Sleep(50);
            }
            return null;
        }

        static JObject Import(FlowsheetLink link, List<JObject> sent, string path, string type = SceneProtocol.CloudImport)
        {
            lock (sent) sent.Clear();
            var answer = link.Handle(new JObject { ["type"] = type, ["path"] = path });
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);
            var status = Wait(sent, SceneProtocol.CloudStatus);
            Assert.That(status, Is.Not.Null, "DWSIM tells how the import went");
            return status;
        }

        [Test]
        public void TheLinkAddsACloudForTheWindowHidesItRemovesItAndUndoes()
        {
            // a survey in site coordinates, kilometres from the origin of the plant
            var points = Lattice(30000, 500000, 7400000, 12);
            var path = Path.Combine(_dir, "site.e57");
            PointCloudWriter.Write(path, new ArraySource(points));
            var fs = Flowsheet.Create("cloud link");
            var link = new FlowsheetLink(fs.Inner);
            var sent = new List<JObject>();
            link.MessageSent += m => { lock (sent) sent.Add(m); };

            var status = Import(link, sent, path);
            Assert.That((string)status["state"], Is.EqualTo("done"), (string)status["message"]);
            Assert.That((string)status["message"], Does.Contain("site.e57").And.Contain("30,000 points"));
            lock (sent) Assert.That(sent.Any(m => (string)m["type"] == SceneProtocol.CloudStatus && (string)m["state"] == "importing" && m["progress"] != null), "the window hears how far the indexing is");

            var stored = CloudStore.Load(fs.Inner).Clouds.Single();
            Assert.That(stored.Count, Is.EqualTo(30000));
            var clouds = (JArray)SceneBuilder.Build(fs.Inner)["clouds"];
            var info = (JObject)clouds.Single();
            Assert.That((string)info["id"], Is.EqualTo(stored.Id));
            Assert.That((string)info["name"], Is.EqualTo("site.e57"));
            Assert.That((bool)info["found"], Is.True);
            Assert.That((bool)info["hidden"], Is.False);
            Assert.That(CloudOctree.Exists((string)info["folder"]), Is.True, "the window reads the cache from this folder");
            // the centre of the cloud's base goes to the origin of the plant
            using (var tree = CloudOctree.Open((string)info["folder"]))
            {
                double[] min, max;
                CloudScene.Box(stored.Place, tree.Index, out min, out max);
                Assert.That((min[0] + max[0]) / 2, Is.EqualTo(0).Within(0.002));
                Assert.That((min[1] + max[1]) / 2, Is.EqualTo(0).Within(0.002));
                Assert.That(min[2], Is.EqualTo(0).Within(0.002));
            }
            Assert.That((double)info["off"][0], Is.EqualTo(stored.Place.Offset[0]));

            // the same file again is refused
            status = Import(link, sent, path);
            Assert.That((string)status["state"], Is.EqualTo("failed"));
            Assert.That((string)status["message"], Does.Contain("already"));
            Assert.That(CloudStore.Load(fs.Inner).Clouds, Has.Count.EqualTo(1));

            // hidden, and shown again by the undo
            var answer = link.Handle(new JObject { ["type"] = SceneProtocol.CloudShow, ["id"] = stored.Id, ["hidden"] = true });
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);
            Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Hidden, Is.True);
            Assert.That((bool)SceneBuilder.Build(fs.Inner)["clouds"][0]["hidden"], Is.True);
            link.Handle(new JObject { ["type"] = SceneProtocol.Undo });
            Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Hidden, Is.False);

            // removed: the flowsheet forgets it and the cache stays; the undo brings it back
            answer = link.Handle(new JObject { ["type"] = SceneProtocol.CloudRemove, ["id"] = stored.Id });
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);
            Assert.That(CloudStore.Load(fs.Inner).Clouds, Is.Empty);
            Assert.That(SceneBuilder.Build(fs.Inner)["clouds"].Type, Is.EqualTo(JTokenType.Null));
            Assert.That(CloudOctree.Exists(CloudStore.CacheFolder(stored)), Is.True);
            link.Handle(new JObject { ["type"] = SceneProtocol.Undo });
            Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Id, Is.EqualTo(stored.Id));
            // and the undo of the import takes it away
            link.Handle(new JObject { ["type"] = SceneProtocol.Undo });
            Assert.That(CloudStore.Load(fs.Inner).Clouds, Is.Empty);

            answer = link.Handle(new JObject { ["type"] = SceneProtocol.CloudRemove, ["id"] = "nope" });
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Error));
            answer = link.Handle(new JObject { ["type"] = SceneProtocol.CloudImport, ["path"] = Path.Combine(_dir, "scan.rcp") });
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Error));
            File.WriteAllText(Path.Combine(_dir, "scan.rcp"), "x");
            answer = link.Handle(new JObject { ["type"] = SceneProtocol.CloudImport, ["path"] = Path.Combine(_dir, "scan.rcp") });
            Assert.That((string)answer["message"], Does.Contain("E57"), "a format DWSIM does not read says what to export");
        }

        [Test]
        public void APlyOfPointsGivenAsAPlantModelBecomesACloud()
        {
            var points = Lattice(5000, 10, 20, 3);
            var path = Path.Combine(_dir, "points.ply");
            PointCloudWriter.Write(path, new ArraySource(points));
            var fs = Flowsheet.Create("ply cloud");
            var link = new FlowsheetLink(fs.Inner);
            var sent = new List<JObject>();
            link.MessageSent += m => { lock (sent) sent.Add(m); };
            var status = Import(link, sent, path, SceneProtocol.ModelImport);
            Assert.That((string)status["state"], Is.EqualTo("done"), (string)status["message"]);
            Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Count, Is.EqualTo(5000));
            Assert.That(ModelStore.Load(fs.Inner), Is.Null, "it is not taken as a plant model");
        }

        [Test]
        public void ACloudOfTheSameSiteLandsOverThePlantModel()
        {
            var index = new CloudIndex { Min = new[] { 1000.0, 2000, 60 }, Max = new[] { 1030.0, 2020, 75 } };
            // the plant model was moved from its site coordinates to the origin of the plant
            var model = new PlantModelImport { Model = new ModelReference { Place = new Placement3D { Up = UpAxis.Z, Scale = 0.001, Offset = new[] { -1015.0, -2010, -60 } } } };
            model.Groups.Add(new ModelGroup { Id = "g1", Min = new[] { -10.0, -8, 0 }, Max = new[] { 12.0, 9, 14 } });
            var place = CloudScene.Place(index, model);
            Assert.That(place.Offset, Is.EqualTo(new[] { -1015.0, -2010, -60 }), "the cloud takes the model's move");
            Assert.That(place.Scale, Is.EqualTo(1), "a cloud is in metres whatever the unit of the model's file");

            // a cloud from somewhere else goes to the origin by its own box
            var other = new CloudIndex { Min = new[] { 5000.0, 100, 3 }, Max = new[] { 5040.0, 160, 9 } };
            place = CloudScene.Place(other, model);
            Assert.That(place.Offset, Is.EqualTo(new[] { -5020.0, -130, -3 }));
            Assert.That(CloudScene.Place(other, null).Offset, Is.EqualTo(new[] { -5020.0, -130, -3 }));
            var p = CloudScene.ToPlant(new Placement3D { Up = UpAxis.Z, Rotation = 90, Offset = new[] { 1.0, 2, 3 } }, 10, 0, 5);
            Assert.That(p[0], Is.EqualTo(1).Within(1e-9));
            Assert.That(p[1], Is.EqualTo(12).Within(1e-9));
            Assert.That(p[2], Is.EqualTo(8).Within(1e-9));
        }

        [Test]
        public void ACacheThatIsGoneIsMadeAgainWhenTheWindowOpens()
        {
            var points = Lattice(20000, 0, 0, 0);
            var path = Path.Combine(_dir, "yard.pts");
            PointCloudWriter.Write(path, new ArraySource(points));
            var fs = Flowsheet.Create("cloud cache");
            var link = new FlowsheetLink(fs.Inner);
            var sent = new List<JObject>();
            link.MessageSent += m => { lock (sent) sent.Add(m); };
            Assert.That((string)Import(link, sent, path)["state"], Is.EqualTo("done"));
            var stored = CloudStore.Load(fs.Inner).Clouds.Single();
            var folder = CloudStore.CacheFolder(stored);

            // the flowsheet opens on a computer that does not have the cache
            Directory.Delete(folder, true);
            Assert.That(SceneBuilder.Build(fs.Inner)["clouds"][0]["folder"].Type, Is.EqualTo(JTokenType.Null));
            var link2 = new FlowsheetLink(fs.Inner);
            var sent2 = new List<JObject>();
            link2.MessageSent += m => { lock (sent2) sent2.Add(m); };
            link2.Sync();
            var status = Wait(sent2, SceneProtocol.CloudStatus);
            Assert.That(status, Is.Not.Null);
            Assert.That((string)status["state"], Is.EqualTo("done"), (string)status["message"]);
            Assert.That(CloudOctree.Exists(folder), Is.True);
            Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Place.Offset, Is.EqualTo(stored.Place.Offset), "the placement stays");
            link2.Sync();
            Assert.That((string)SceneBuilder.Build(fs.Inner)["clouds"][0]["folder"], Is.Not.Null);
        }


        /// <summary>
        /// 200 million points go through the octree in less than 1 GB of memory. It writes about 8 GB
        /// to the temp folder and takes minutes, so it runs only when DWSIM_CLOUD_POINTS says how many
        /// points to use (200000000 for the size the phase promises).
        /// </summary>
        [Test]
        public void TwoHundredMillionPointsFitInOneGigabyte()
        {
            var asked = Environment.GetEnvironmentVariable("DWSIM_CLOUD_POINTS");
            if (string.IsNullOrEmpty(asked)) Assert.Ignore("Set DWSIM_CLOUD_POINTS=200000000 to run it: it writes about 8 GB to the temp folder and takes minutes.");
            var count = long.Parse(asked);
            var folder = Path.Combine(_dir, "tree");
            var process = Process.GetCurrentProcess();
            var before = GC.GetTotalMemory(true);
            var watch = Stopwatch.StartNew();
            long peakManaged = 0;
            var builder = new CloudOctreeBuilder
            {
                Progress = (what, done) => { var m = GC.GetTotalMemory(false); if (m > peakManaged) peakManaged = m; }
            };
            var index = builder.Build(new Endless(count), folder);
            watch.Stop();
            process.Refresh();
            var peak = process.PeakWorkingSet64;
            TestContext.Out.WriteLine("points {0:N0}, nodes {1:N0}, depth {2}, time {3:F0} s, peak working set {4:F0} MB, peak managed {5:F0} MB (start {6:F0} MB), points.bin {7:F2} GB",
                index.Count, index.Nodes, index.Depth, watch.Elapsed.TotalSeconds, peak / 1048576.0, peakManaged / 1048576.0, before / 1048576.0,
                new FileInfo(CloudOctree.PointsPath(folder)).Length / 1073741824.0);
            Assert.That(index.Count, Is.EqualTo(count));
            using (var tree = CloudOctree.Open(folder))
            {
                Assert.That(tree.Nodes[index.Root].Subtree, Is.EqualTo(count));
                Assert.That(tree.Leaves().Sum(i => (long)tree.Nodes[i].Count), Is.EqualTo(count));
            }
            Assert.That(peak, Is.LessThan(1L << 30), "the peak working set");
        }
    }
}
