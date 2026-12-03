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
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    public class ExtractedCylinder
    {
        [JsonProperty("a")] public double[] A;
        [JsonProperty("b")] public double[] B;
        [JsonProperty("r")] public double Radius;
        [JsonProperty("rms")] public double Rms;
        /// <summary>The share of the way round that the scan saw.</summary>
        [JsonProperty("coverage")] public double Coverage;
    }

    public class ExtractedSphere
    {
        [JsonProperty("c")] public double[] Centre;
        [JsonProperty("r")] public double Radius;
        [JsonProperty("rms")] public double Rms;
    }

    /// <summary>A flat patch: the ground, a wall, a platform. A rectangle round its points.</summary>
    public class ExtractedPlane
    {
        /// <summary>ground, wall, platform, or plane for a leaning one.</summary>
        [JsonProperty("kind")] public string Kind;
        /// <summary>The middle of the rectangle.</summary>
        [JsonProperty("point")] public double[] Point;
        [JsonProperty("normal")] public double[] Normal;
        /// <summary>The direction of the long side.</summary>
        [JsonProperty("u")] public double[] U;
        /// <summary>Half of the long side and half of the short one.</summary>
        [JsonProperty("half")] public double[] Half;
        [JsonProperty("area")] public double Area;
        [JsonProperty("rms")] public double Rms;
    }

    public class ExtractedBox
    {
        [JsonProperty("min")] public double[] Min;
        [JsonProperty("max")] public double[] Max;
    }

    /// <summary>
    /// A piece of equipment: the shell of a vessel, of a drum or of a column (one cylinder for
    /// each section), a spherical tank, or a body, which only has its box.
    /// </summary>
    public class ExtractedEquipment
    {
        [JsonProperty("name")] public string Name;
        /// <summary>vessel, drum (a horizontal vessel), column, sphere or body.</summary>
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("cylinders")] public List<ExtractedCylinder> Cylinders = new List<ExtractedCylinder>();
        /// <summary>The short pipes that stand on the shell: nozzles and legs.</summary>
        [JsonProperty("nozzles")] public List<ExtractedCylinder> Nozzles = new List<ExtractedCylinder>();
        [JsonProperty("sphere", NullValueHandling = NullValueHandling.Ignore)] public ExtractedSphere Sphere;
        /// <summary>The boxes round the clusters of points that do not have a shape: the whole of a body, or the saddles and the skid of a small shell.</summary>
        [JsonProperty("boxes")] public List<ExtractedBox> Boxes = new List<ExtractedBox>();
        /// <summary>True for a shell as thin as a pipe (a small exchanger, the motor of a pump), told from a pipe by being short and alone.</summary>
        [JsonProperty("minor", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Minor;
        [JsonProperty("min")] public double[] Min;
        [JsonProperty("max")] public double[] Max;
    }

    /// <summary>A line: the centre line of its pipe through the bends, from one end to the other.</summary>
    public class ExtractedLine
    {
        [JsonProperty("name")] public string Name;
        /// <summary>The outside radius, as the scan sees it (over the insulation when there is one).</summary>
        [JsonProperty("r")] public double Radius;
        [JsonProperty("nominal", NullValueHandling = NullValueHandling.Ignore)] public string Nominal;
        [JsonProperty("path")] public List<double[]> Path = new List<double[]>();
        [JsonProperty("length")] public double Length;
        [JsonProperty("runs")] public int Runs;
        [JsonProperty("bends")] public int Bends;
        /// <summary>The clusters of points along the line that are not pipe: valves, flanges, supports.</summary>
        [JsonProperty("fittings")] public int Fittings;
        /// <summary>The equipment each end reaches, when it reaches one.</summary>
        [JsonProperty("from", NullValueHandling = NullValueHandling.Ignore)] public string From;
        [JsonProperty("to", NullValueHandling = NullValueHandling.Ignore)] public string To;
        /// <summary>The lines this one branches from.</summary>
        [JsonProperty("tees")] public List<string> Tees = new List<string>();
        [JsonIgnore] internal List<int> TeeRuns;
    }

    /// <summary>The classes the extraction gives to the points of a cloud (one byte for each point in classes.bin).</summary>
    public static class CloudClass
    {
        public const byte None = 0, Ground = 1, Structure = 2, Pipe = 3, Shell = 4, Sphere = 5, Body = 6, Fitting = 7;
    }

    /// <summary>
    /// What an extraction found in a cloud (see <see cref="CloudExtract"/>), in the frame of the
    /// cloud's file from the origin of its cache, in metres. It is kept as a file beside the cache
    /// (extraction.dwcloud), which the plant model import reads as a model of plain solids: the
    /// review of a plant model then serves for it.
    /// </summary>
    public class CloudExtraction
    {
        public const string FileName = "extraction.dwcloud";
        public const string ClassesName = "classes.bin";
        public const string Extension = ".dwcloud";

        [JsonProperty("v")] public int Version = 1;
        [JsonProperty("fingerprint", NullValueHandling = NullValueHandling.Ignore)] public string Fingerprint;
        [JsonProperty("origin")] public double[] Origin = new double[3];
        /// <summary>The points the extraction worked on, their spacing and the noise across a surface.</summary>
        [JsonProperty("points")] public long Points;
        [JsonProperty("voxel")] public double Voxel;
        [JsonProperty("noise")] public double Noise;
        [JsonProperty("seconds")] public double Seconds;
        /// <summary>The seconds each step took, and the places a cylinder or a sphere was tried at.</summary>
        [JsonProperty("phases")] public Dictionary<string, double> Phases = new Dictionary<string, double>();
        [JsonProperty("tried")] public int Tried;
        [JsonProperty("ground", NullValueHandling = NullValueHandling.Ignore)] public ExtractedPlane Ground;
        [JsonProperty("groundPoints")] public long GroundPoints;
        [JsonProperty("planes")] public List<ExtractedPlane> Planes = new List<ExtractedPlane>();
        [JsonProperty("equipment")] public List<ExtractedEquipment> Equipment = new List<ExtractedEquipment>();
        [JsonProperty("lines")] public List<ExtractedLine> Lines = new List<ExtractedLine>();
        /// <summary>The thin upright runs left out of the lines because they stand on the ground alone: posts, legs, ladder rails.</summary>
        [JsonProperty("posts")] public int Posts;
        /// <summary>The points the extraction worked on with their classes, while it is in memory.</summary>
        [JsonIgnore] internal object Labels;

        public double PipeLength => Lines.Sum(l => l.Length);

        public string Summary()
        {
            var shells = Equipment.Count(e => e.Kind != "body");
            var bodies = Equipment.Count - shells;
            var inv = CultureInfo.InvariantCulture;
            return "The extraction found " + shells + (shells == 1 ? " vessel" : " vessels") + ", " + bodies + (bodies == 1 ? " body" : " bodies") + ", "
                + Lines.Count + (Lines.Count == 1 ? " line" : " lines") + " (" + PipeLength.ToString("0.#", inv) + " m of pipe) and "
                + Planes.Count + (Planes.Count == 1 ? " wall or platform" : " walls and platforms") + " in " + Seconds.ToString("0.#", inv) + " s.";
        }

        public void Save(string path)
        {
            File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
        }

        public static CloudExtraction Load(string path)
        {
            var x = JsonConvert.DeserializeObject<CloudExtraction>(File.ReadAllText(path));
            if (x == null || x.Version != 1) throw new InvalidDataException("The file is not an extraction of a point cloud that this DWSIM reads.");
            return x;
        }

        // ---- the extraction as a model of solids ----

        static double[] Unit(double[] a)
        {
            var l = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
            return l < 1e-12 ? new[] { 0.0, 0, 1 } : new[] { a[0] / l, a[1] / l, a[2] / l };
        }

        static void Cylinder(PartBuilder b, double[] p, double[] q, double radius, int sides)
        {
            var axis = Unit(new[] { q[0] - p[0], q[1] - p[1], q[2] - p[2] });
            double[] u, v;
            CloudExtract.Across(axis, out u, out v);
            var low = new int[sides];
            var high = new int[sides];
            for (var i = 0; i < sides; i++)
            {
                var a = 2 * Math.PI * i / sides;
                double c = radius * Math.Cos(a), s = radius * Math.Sin(a);
                double ox = c * u[0] + s * v[0], oy = c * u[1] + s * v[1], oz = c * u[2] + s * v[2];
                low[i] = b.Add(p[0] + ox, p[1] + oy, p[2] + oz);
                high[i] = b.Add(q[0] + ox, q[1] + oy, q[2] + oz);
            }
            for (var i = 0; i < sides; i++)
            {
                var j = (i + 1) % sides;
                b.Triangle(low[i], low[j], high[j]);
                b.Triangle(low[i], high[j], high[i]);
            }
            b.Polygon(low.Reverse().ToList());
            b.Polygon(high);
        }

        static void Ball(PartBuilder b, double[] c, double radius)
        {
            const int around = 20, up = 12;
            var rings = new int[up + 1][];
            for (var j = 0; j <= up; j++)
            {
                var lat = -Math.PI / 2 + Math.PI * j / up;
                rings[j] = new int[around];
                for (var i = 0; i < around; i++)
                {
                    var lon = 2 * Math.PI * i / around;
                    // one vertex at each pole
                    if ((j == 0 || j == up) && i > 0) { rings[j][i] = rings[j][0]; continue; }
                    rings[j][i] = b.Add(c[0] + radius * Math.Cos(lat) * Math.Cos(lon), c[1] + radius * Math.Cos(lat) * Math.Sin(lon), c[2] + radius * Math.Sin(lat));
                }
            }
            for (var j = 0; j < up; j++)
                for (var i = 0; i < around; i++)
                {
                    var k = (i + 1) % around;
                    b.Triangle(rings[j][i], rings[j][k], rings[j + 1][k]);
                    b.Triangle(rings[j][i], rings[j + 1][k], rings[j + 1][i]);
                }
        }

        static void Box(PartBuilder b, double[] min, double[] max)
        {
            var c = new int[8];
            for (var i = 0; i < 8; i++) c[i] = b.Add((i & 1) == 0 ? min[0] : max[0], (i & 2) == 0 ? min[1] : max[1], (i & 4) == 0 ? min[2] : max[2]);
            b.Polygon(new[] { c[0], c[2], c[3], c[1] });
            b.Polygon(new[] { c[4], c[5], c[7], c[6] });
            b.Polygon(new[] { c[0], c[1], c[5], c[4] });
            b.Polygon(new[] { c[2], c[6], c[7], c[3] });
            b.Polygon(new[] { c[0], c[4], c[6], c[2] });
            b.Polygon(new[] { c[1], c[3], c[7], c[5] });
        }

        static void Sheet(PartBuilder b, ExtractedPlane p)
        {
            var n = Unit(p.Normal);
            var u = Unit(p.U);
            var v = new[] { n[1] * u[2] - n[2] * u[1], n[2] * u[0] - n[0] * u[2], n[0] * u[1] - n[1] * u[0] };
            var c = new int[4];
            for (var i = 0; i < 4; i++)
            {
                double su = (i == 0 || i == 3 ? -1 : 1) * p.Half[0], sv = (i < 2 ? -1 : 1) * p.Half[1];
                c[i] = b.Add(p.Point[0] + su * u[0] + sv * v[0], p.Point[1] + su * u[1] + sv * v[1], p.Point[2] + su * u[2] + sv * v[2]);
            }
            b.Polygon(c);
        }

        /// <summary>
        /// The extraction as a model for the plant model import: one part for each piece of
        /// equipment, each line, each wall or platform and the ground, with the branch of the tree
        /// and the role that the segmentation groups them by.
        /// </summary>
        public ImportedModel ToModel(string sourcePath = null)
        {
            var m = new ImportedModel { SourcePath = sourcePath, Format = "cloud", Up = UpAxis.Z, Units = ModelUnits.Meters };
            var equipment = m.AddMaterial(new ModelMaterial { Name = "Equipment", Color = new[] { 0.56f, 0.64f, 0.74f, 1f } });
            var piping = m.AddMaterial(new ModelMaterial { Name = "Piping", Color = new[] { 0.30f, 0.62f, 0.42f, 1f } });
            var structure = m.AddMaterial(new ModelMaterial { Name = "Structure", Color = new[] { 0.62f, 0.62f, 0.60f, 1f }, DoubleSided = true });
            var ground = m.AddMaterial(new ModelMaterial { Name = "Ground", Color = new[] { 0.50f, 0.46f, 0.40f, 1f }, DoubleSided = true });
            Action<PartBuilder, string, int, string, string> add = (b, name, material, branch, role) =>
            {
                if (b.Empty) return;
                var part = b.Build(name, material);
                part.Path = new[] { branch, name };
                part.Role = role;
                m.Parts.Add(part);
            };
            foreach (var e in Equipment)
            {
                var b = new PartBuilder();
                foreach (var c in e.Cylinders) Cylinder(b, c.A, c.B, c.Radius, 28);
                foreach (var c in e.Nozzles) Cylinder(b, c.A, c.B, c.Radius, 12);
                if (e.Sphere != null) Ball(b, e.Sphere.Centre, e.Sphere.Radius);
                foreach (var box in e.Boxes) Box(b, box.Min, box.Max);
                add(b, e.Name, equipment, "Equipment", "equipment");
            }
            foreach (var l in Lines)
            {
                var b = new PartBuilder();
                for (var i = 0; i + 1 < l.Path.Count; i++)
                    if (CloudFit.Distance(l.Path[i], l.Path[i + 1]) > 1e-6) Cylinder(b, l.Path[i], l.Path[i + 1], l.Radius, 12);
                add(b, l.Name, piping, "Piping", "piping");
            }
            int walls = 0, platforms = 0, others = 0;
            foreach (var p in Planes)
            {
                var b = new PartBuilder();
                Sheet(b, p);
                var name = p.Kind == "wall" ? "Wall " + ++walls : p.Kind == "platform" ? "Platform " + ++platforms : "Plane " + ++others;
                add(b, name, structure, "Structure", "structure");
            }
            if (Ground != null)
            {
                var b = new PartBuilder();
                Sheet(b, Ground);
                add(b, "Ground", ground, "Civil", "scenery");
            }
            if (m.Parts.Count == 0) m.Warnings.Add("The extraction did not find anything in the point cloud.");
            return m;
        }

        /// <summary>
        /// How the model of the extraction is put in the plant so that it lies on its cloud: the
        /// cloud's own placement, with the origin of the cache added to the move.
        /// </summary>
        public Placement3D Placement(Placement3D cloud)
        {
            return new Placement3D { Scale = cloud.Scale, Up = UpAxis.Z, Rotation = cloud.Rotation, Offset = CloudScene.ToPlant(cloud, Origin[0], Origin[1], Origin[2]) };
        }

        // ---- the class of each point ----

        /// <summary>
        /// Writes the class of every point of the cache (classes.bin beside points.bin: one byte for
        /// each point, in the order of points.bin), for the window to colour the cloud by. Only an
        /// extraction that has just run can write it.
        /// </summary>
        public void WriteClasses(CloudOctree tree, Action<double> progress = null, CancellationToken cancel = default(CancellationToken))
        {
            if (Labels == null) throw new InvalidOperationException("The classes are written by the extraction that has just run.");
            var path = Path.Combine(tree.Folder, ClassesName);
            var temp = path + ".tmp";
            long total = 0;
            foreach (var n in tree.Nodes) total = Math.Max(total, n.Offset / 16 + n.Count);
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
                    var count = tree.ReadNode(i, ref xyz, ref rgba);
                    var kinds = new byte[count];
                    var from = xyz;
                    System.Threading.Tasks.Parallel.For(0, count, k =>
                    {
                        kinds[k] = CloudExtract.ClassAt(Labels, from[3 * k] + n.Centre[0], from[3 * k + 1] + n.Centre[1], from[3 * k + 2] + n.Centre[2]);
                    });
                    f.Position = n.Offset / 16;
                    f.Write(kinds, 0, count);
                    done += count;
                    if (i % 16 == 0) progress?.Invoke(done / (double)Math.Max(1, total));
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }
    }
}
