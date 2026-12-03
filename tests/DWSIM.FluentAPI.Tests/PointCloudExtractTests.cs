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
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// The point clouds of the 3D window, phase N3: the extraction without a click. A synthetic
    /// scan knows the solids it was made from, so what the extraction finds is counted against
    /// them: the share of the pipe length found, the vessels found, and what was found that is
    /// not there.
    /// </summary>
    [TestFixture]
    public class PointCloudExtractTests
    {
        string _dir;

        [OneTimeSetUp]
        public void Folder()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-cloud-extract-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [OneTimeTearDown]
        public void Clean()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        /// <summary>How an extraction did against the solids of the scan.</summary>
        public class Score
        {
            /// <summary>The length of the pipes of the scan, and the part of it that a line of about that radius lies on.</summary>
            public double PipeLength, PipeFound;
            /// <summary>The length of the lines found, and the part of it that is not on a pipe of the scan.</summary>
            public double LineLength, LineFalse;
            /// <summary>The owners of the shells and spheres of the scan, and those that a shell or a sphere of the same size was found for.</summary>
            public List<string> Vessels = new List<string>(), VesselsFound = new List<string>();
            /// <summary>The pieces of equipment found, and those that do not lie on anything of the scan.</summary>
            public int Equipment, EquipmentFalse;
            public double PipeShare => PipeLength > 0 ? PipeFound / PipeLength : 1;
            public double LineFalseShare => LineLength > 0 ? LineFalse / LineLength : 0;
            public override string ToString() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "pipe {0:0.0} of {1:0.0} m ({2:0%}), false line {3:0.0} of {4:0.0} m ({5:0%}), vessels {6} of {7}, false equipment {8} of {9}",
                PipeFound, PipeLength, PipeShare, LineFalse, LineLength, LineFalseShare, VesselsFound.Count, Vessels.Count, EquipmentFalse, Equipment);
        }

        static double ToSegment(double[] p, double[] a, double[] b)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1], dz = b[2] - a[2];
            var l2 = dx * dx + dy * dy + dz * dz;
            var t = l2 < 1e-18 ? 0 : ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy + (p[2] - a[2]) * dz) / l2;
            t = Math.Max(0, Math.Min(1, t));
            double x = a[0] + t * dx - p[0], y = a[1] + t * dy - p[1], z = a[2] + t * dz - p[2];
            return Math.Sqrt(x * x + y * y + z * z);
        }

        static double[] End(ScanShape s) => new[] { s.Point[0] + s.Height * s.Axis[0], s.Point[1] + s.Height * s.Axis[1], s.Point[2] + s.Height * s.Axis[2] };

        /// <summary>Counts an extraction (in the frame of the cache) against the solids of the scan (in the frame of the file).</summary>
        public static Score Count(SyntheticScan scan, CloudExtraction x)
        {
            var score = new Score();
            Func<double[], double[]> file = p => new[] { p[0] + x.Origin[0], p[1] + x.Origin[1], p[2] + x.Origin[2] };
            var pipes = scan.Shapes.Where(s => s.Kind == ScanShapeKind.Cylinder && s.IsPipe).ToList();
            var lines = x.Lines.Select(l => new { l.Radius, Path = l.Path.Select(file).ToList() }).ToList();
            const double step = 0.05;
            foreach (var p in pipes)
            {
                var end = End(p);
                var n = Math.Max(1, (int)Math.Round(p.Height / step));
                for (var i = 0; i < n; i++)
                {
                    var t = (i + 0.5) / n;
                    var at = new[] { p.Point[0] + t * (end[0] - p.Point[0]), p.Point[1] + t * (end[1] - p.Point[1]), p.Point[2] + t * (end[2] - p.Point[2]) };
                    var found = lines.Any(l => Math.Abs(l.Radius - p.Radius) <= 0.2 * p.Radius
                        && Enumerable.Range(0, l.Path.Count - 1).Any(k => ToSegment(at, l.Path[k], l.Path[k + 1]) <= Math.Max(0.5 * p.Radius, 0.03)));
                    score.PipeLength += p.Height / n;
                    if (found) score.PipeFound += p.Height / n;
                }
            }
            foreach (var l in lines)
                for (var k = 0; k + 1 < l.Path.Count; k++)
                {
                    double[] a = l.Path[k], b = l.Path[k + 1];
                    var length = Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]) + (b[2] - a[2]) * (b[2] - a[2]));
                    var n = Math.Max(1, (int)Math.Round(length / step));
                    for (var i = 0; i < n; i++)
                    {
                        var t = (i + 0.5) / n;
                        var at = new[] { a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]), a[2] + t * (b[2] - a[2]) };
                        // a line goes on to the corner of a bend, a pipe radius or two past the end of the straight
                        var real = pipes.Any(p => Math.Abs(l.Radius - p.Radius) <= 0.2 * p.Radius && ToSegment(at, p.Point, End(p)) <= Math.Max(0.5 * p.Radius, 0.03));
                        score.LineLength += length / n;
                        if (!real) score.LineFalse += length / n;
                    }
                }
            // the vessels: the owners of a cylinder or of a sphere that is not a pipe, over 35 cm of radius
            // (a flange or a round platform is a cylinder too, a short one: a shell is at least as long as it is wide)
            var shells = scan.Shapes.Where(s => !s.IsPipe && s.Radius > 0.35 && (s.Kind == ScanShapeKind.Cylinder && s.Height >= 2 * s.Radius || s.Kind == ScanShapeKind.Sphere)).ToList();
            // a sphere on something that has a shell is its head, and the shell is what is asked for
            shells.RemoveAll(s => s.Kind == ScanShapeKind.Sphere && shells.Any(o => o.Owner == s.Owner && o.Kind == ScanShapeKind.Cylinder));
            score.Vessels = shells.Select(s => s.Owner).Distinct().ToList();
            foreach (var owner in score.Vessels)
            {
                var all = true;
                foreach (var s in shells.Where(s => s.Owner == owner))
                {
                    bool found;
                    if (s.Kind == ScanShapeKind.Sphere)
                        found = x.Equipment.Any(e => e.Sphere != null && Math.Abs(e.Sphere.Radius - s.Radius) <= 0.1 * s.Radius && ToSegment(file(e.Sphere.Centre), s.Point, s.Point) <= 0.2 * s.Radius);
                    else
                    {
                        var mid = new[] { s.Point[0] + s.Height / 2 * s.Axis[0], s.Point[1] + s.Height / 2 * s.Axis[1], s.Point[2] + s.Height / 2 * s.Axis[2] };
                        found = x.Equipment.Any(e => e.Cylinders.Any(c => Math.Abs(c.Radius - s.Radius) <= 0.1 * s.Radius && ToSegment(mid, file(c.A), file(c.B)) <= 0.2 * s.Radius));
                    }
                    all = all && found;
                }
                if (all) score.VesselsFound.Add(owner);
            }
            // a piece of equipment found is real when its middle lies in the box of an owner of the scan that is not a line
            var boxes = new Dictionary<string, double[][]>();
            foreach (var s in scan.Shapes.Where(s => !s.IsPipe && s.Kind != ScanShapeKind.Ground))
            {
                double[][] box;
                if (!boxes.TryGetValue(s.Owner ?? "", out box)) boxes[s.Owner ?? ""] = box = new[] { new[] { 1e9, 1e9, 1e9 }, new[] { -1e9, -1e9, -1e9 } };
                var reach = s.Kind == ScanShapeKind.Box ? Math.Sqrt(s.Half[0] * s.Half[0] + s.Half[1] * s.Half[1] + s.Half[2] * s.Half[2]) : s.Radius;
                foreach (var p in s.Kind == ScanShapeKind.Cylinder ? new[] { s.Point, End(s) } : new[] { s.Point })
                    for (var k = 0; k < 3; k++) { box[0][k] = Math.Min(box[0][k], p[k] - reach); box[1][k] = Math.Max(box[1][k], p[k] + reach); }
            }
            foreach (var e in x.Equipment)
            {
                score.Equipment++;
                if (e.Min == null) { score.EquipmentFalse++; continue; }
                var mid = file(new[] { (e.Min[0] + e.Max[0]) / 2, (e.Min[1] + e.Max[1]) / 2, (e.Min[2] + e.Max[2]) / 2 });
                if (!boxes.Values.Any(b => Enumerable.Range(0, 3).All(k => mid[k] >= b[0][k] - 0.1 && mid[k] <= b[1][k] + 0.1))) score.EquipmentFalse++;
            }
            return score;
        }

        CloudExtraction Extract(SyntheticScan scan, string name, out CloudOctree tree)
        {
            var folder = Path.Combine(_dir, name);
            new CloudOctreeBuilder().Build(scan, folder);
            tree = CloudOctree.Open(folder);
            var x = CloudExtract.Run(new CloudQuery(tree));
            TestContext.Progress.WriteLine(name + ": " + x.Points + " points at " + x.Voxel.ToString("0.000") + " m, noise " + x.Noise.ToString("0.0000") + ". " + x.Summary()
                + " " + string.Join(", ", x.Phases.Select(kv => kv.Key + " " + kv.Value)) + ", tried " + x.Tried);
            foreach (var e in x.Equipment)
                TestContext.Progress.WriteLine("  " + e.Name + (e.Cylinders.Count > 0 ? " r " + e.Cylinders[0].Radius.ToString("0.000") + " L " + CloudFit.Distance(e.Cylinders[0].A, e.Cylinders[0].B).ToString("0.00") : e.Sphere != null ? " r " + e.Sphere.Radius.ToString("0.000") : "")
                    + " box " + string.Join(" ", e.Min.Select(v => v.ToString("0.0"))) + " / " + string.Join(" ", e.Max.Select(v => v.ToString("0.0"))) + " nozzles " + e.Nozzles.Count);
            foreach (var l in x.Lines)
                TestContext.Progress.WriteLine("  " + l.Name + " r " + l.Radius.ToString("0.0000") + " (" + l.Nominal + ") L " + l.Length.ToString("0.00") + " bends " + l.Bends + " fittings " + l.Fittings + " from " + l.From + " to " + l.To + " tees " + string.Join(",", l.Tees)
                    + " path " + string.Join(" > ", l.Path.Select(p => string.Join(" ", p.Select((v, k) => (v + x.Origin[k]).ToString("0.00"))))));
            foreach (var p in x.Planes)
                TestContext.Progress.WriteLine("  " + p.Kind + " " + (2 * p.Half[0]).ToString("0.0") + " x " + (2 * p.Half[1]).ToString("0.0"));
            return x;
        }

        /// <summary>The 3D model of a flowsheet as a scanner would see it, from positions 10 m apart round the plant.</summary>
        static SyntheticScan ScanOf(Flowsheet fs, out PlantModel model)
        {
            fs.AutoLayout();
            model = SceneBuilder.Model(fs.Inner);
            var scan = SyntheticScan.FromModel(model);
            scan.AngleStep = 0.15;
            scan.Noise = 0.002;
            scan.StationSpacing = 10;
            scan.MaxRange = 40;
            return scan;
        }

        /// <summary>
        /// The extraction of a cloud goes through the plant model import, and the matching proposes
        /// for each piece of equipment found the object of the flowsheet it stands for.
        /// </summary>
        void Check(Flowsheet fs, string name, string[] vessels)
        {
            PlantModel model;
            var scan = ScanOf(fs, out model);
            CloudOctree tree;
            var x = Extract(scan, name, out tree);
            try
            {
                var score = Count(scan, x);
                TestContext.Progress.WriteLine("  " + score);
                var file = Path.Combine(tree.Folder, CloudExtraction.FileName);
                x.Save(file);
                var reference = ModelImporter.Reference(file, x.ToModel(file));
                reference.Sha256 = null;
                reference.Place = x.Placement(new Placement3D { Up = UpAxis.Z });
                var old = ModelImporter.CacheRoot;
                ModelImporter.CacheRoot = Path.Combine(_dir, "models");
                try
                {
                    var result = ModelImporter.Import(file, reference);
                    var units = ModelMatching.Units(fs.Inner, model);
                    List<SegmentGroup> segments;
                    var groups = ModelAnalysis.Analyze(null, result, units, out segments);
                    foreach (var g in groups)
                        TestContext.Progress.WriteLine("  group " + g.Name + " " + g.Role + " " + g.Class + " -> " + (units.FirstOrDefault(u => u.Name == g.Suggested)?.Tag ?? "-") + " " + g.Score + " " + g.Why);
                    foreach (var tag in vessels)
                    {
                        var unit = units.Single(u => u.Tag == tag);
                        Assert.That(groups.Any(g => g.Role == "equipment" && g.Suggested == unit.Name), Is.True, tag + " is proposed for a piece of equipment found in the cloud");
                    }
                }
                finally { ModelImporter.CacheRoot = old; }
                Assert.That(score.PipeShare, Is.GreaterThanOrEqualTo(0.8), score.ToString());
                Assert.That(score.VesselsFound, Is.EquivalentTo(score.Vessels));
                Assert.That(score.LineFalseShare, Is.LessThan(0.1), score.ToString());
                Assert.That(score.EquipmentFalse, Is.LessThan(0.1 * Math.Max(1, score.Equipment)), score.ToString());
            }
            finally { tree.Dispose(); }
        }

        [Test]
        public void AFlashPlantIsExtractedAndMatchedWithItsFlowsheet()
        {
            var fs = Flowsheet.Create("flash").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("1").At(300.Kelvin(), 101325.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3");
            var s4 = fs.AddMaterialStream("4");
            var s5 = fs.AddMaterialStream("5");
            fs.AddPump("P-1").ConnectFeed(feed, 0).ConnectProduct(s2, 0);
            fs.AddHeater("E-1").ConnectFeed(s2, 0).ConnectProduct(s3, 0);
            fs.AddSeparator("V-1").ConnectFeed(s3, 0).ConnectProduct(s4, 0).ConnectProduct(s5, 1);
            Check(fs, "flash", new[] { "V-1" });
        }

        [Test]
        public void ADistillationPlantIsExtractedAndMatchedWithItsFlowsheet()
        {
            var fs = Flowsheet.Create("distillation").WithCompounds("Water", "Ethanol").WithPropertyPackage(PropertyPackages.NRTL);
            var feed = fs.AddMaterialStream("1").At(300.Kelvin(), 101325.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3");
            var distillate = fs.AddMaterialStream("4");
            var bottoms = fs.AddMaterialStream("5");
            var s6 = fs.AddMaterialStream("6");
            var s7 = fs.AddMaterialStream("7");
            var condenser = fs.AddEnergyStream("Qc");
            var reboiler = fs.AddEnergyStream("Qr");
            fs.AddPump("P-101").ConnectFeed(feed, 0).ConnectProduct(s2, 0);
            fs.AddHeater("E-101").ConnectFeed(s2, 0).ConnectProduct(s3, 0);
            fs.AddDistillationColumn("T-101").WithNumberOfStages(20).WithFeed(s3, 10).WithDistillate(distillate).WithBottoms(bottoms)
                .WithCondenserDuty(condenser).WithReboilerDuty(reboiler);
            fs.AddSeparator("V-101").ConnectFeed(distillate, 0).ConnectProduct(s6, 0).ConnectProduct(s7, 1);
            Check(fs, "distillation", new[] { "T-101", "V-101" });
        }

        [Test]
        public void TheYardIsExtractedWithoutAClick()
        {
            var scan = PointCloudFitTests.Yard();
            CloudOctree tree;
            var x = Extract(scan, "yard", out tree);
            try
            {
                var score = Count(scan, x);
                TestContext.Progress.WriteLine("  " + score);
                Assert.That(x.Ground, Is.Not.Null);
                Assert.That(x.Ground.Point[2] + x.Origin[2], Is.EqualTo(0).Within(0.02), "the ground of the yard is at zero");
                Assert.That(score.PipeShare, Is.GreaterThanOrEqualTo(0.8), score.ToString());
                Assert.That(score.VesselsFound, Is.EquivalentTo(score.Vessels));
                Assert.That(score.LineFalseShare, Is.LessThan(0.1), score.ToString());
                Assert.That(score.EquipmentFalse, Is.LessThan(0.1 * Math.Max(1, score.Equipment)), score.ToString());
            }
            finally { tree.Dispose(); }
        }

        /// <summary>Waits for the cloud status that ends an extraction (or an import), and gives it.</summary>
        static JObject End(List<JObject> sent, params string[] states)
        {
            var until = DateTime.UtcNow.AddSeconds(180);
            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    var m = sent.FirstOrDefault(q => (string)q["type"] == SceneProtocol.CloudStatus && states.Contains((string)q["state"]));
                    if (m != null) { sent.Clear(); return m; }
                }
                System.Threading.Thread.Sleep(20);
            }
            Assert.Fail("DWSIM did not tell how the work on the point cloud ended");
            return null;
        }

        [Test]
        public void TheWindowAsksForTheExtractionAndReviewsWhatItFound()
        {
            var clouds = CloudStore.CacheRoot;
            var models = ModelImporter.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "link-clouds");
            ModelImporter.CacheRoot = Path.Combine(_dir, "link-models");
            var fs = Flowsheet.Create("cloud extract");
            var link = new FlowsheetLink(fs.Inner);
            try
            {
                var path = Path.Combine(_dir, "yard.e57");
                PointCloudWriter.Write(path, PointCloudFitTests.Yard());
                var sent = new List<JObject>();
                link.MessageSent += m => { lock (sent) sent.Add(m); };
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudImport, ["path"] = path });
                Assert.That((string)End(sent, "done", "failed")["state"], Is.EqualTo("done"));
                var cloud = CloudStore.Load(fs.Inner).Clouds.Single();
                Assert.That((long)CloudScene.Info(fs.Inner)[0]["classes"], Is.EqualTo(0), "a cloud does not have classes before an extraction");

                // an extraction that is cancelled leaves the flowsheet as it was
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract, ["id"] = cloud.Id });
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract, ["id"] = cloud.Id })["type"], Is.EqualTo(SceneProtocol.Error), "one extraction at a time");
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract, ["cancel"] = true });
                Assert.That((string)End(sent, "extracted", "failed", "cancelled")["state"], Is.EqualTo("cancelled"));
                Assert.That(ModelStore.Load(fs.Inner)?.Model, Is.Null);

                // the extraction: its result is the plant model of the flowsheet, on the cloud
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract });
                var end = End(sent, "extracted", "failed", "cancelled");
                Assert.That((string)end["state"], Is.EqualTo("extracted"), (string)end["message"]);
                var stored = ModelStore.Load(fs.Inner);
                Assert.That(stored.Model.Path, Does.EndWith(CloudExtraction.Extension));
                Assert.That(stored.Groups.Count(g => g.Role == "equipment"), Is.EqualTo(3), "the vessel, the drum and the sphere");
                Assert.That((string)end["message"], Does.Contain("5 lines"), "the lines of the yard are told with the result");
                // the vessel of the yard stands at the origin of the file: its group is where the cloud puts that point
                var at = CloudScene.ToPlant(cloud.Place, 0, 0, 3);
                var result = ModelImporter.Cached(stored.Model);
                Assert.That(result, Is.Not.Null, "the model of the extraction has its cache");
                Assert.That(result.Islands.Any(i => at[0] >= i.Min[0] && at[0] <= i.Max[0] && at[1] >= i.Min[1] && at[1] <= i.Max[1] && at[2] >= i.Min[2] && at[2] <= i.Max[2]),
                    Is.True, "the extracted vessel lies on its points");
                // the class of each point, for the window to colour the cloud by
                var folder = CloudStore.CacheFolder(cloud);
                using (var tree = CloudOctree.Open(folder))
                    Assert.That(new FileInfo(Path.Combine(folder, CloudExtraction.ClassesName)).Length, Is.EqualTo(tree.Nodes.Max(n => n.Offset / 16 + n.Count)));
                Assert.That((long)CloudScene.Info(fs.Inner)[0]["classes"], Is.GreaterThan(0));
                var classes = File.ReadAllBytes(Path.Combine(folder, CloudExtraction.ClassesName));
                foreach (var kind in new[] { CloudClass.Ground, CloudClass.Pipe, CloudClass.Shell })
                    Assert.That(classes.Count(c => c == kind), Is.GreaterThan(1000), "points of class " + kind);

                // one step of the undo
                link.Handle(new JObject { ["type"] = SceneProtocol.Undo });
                Assert.That(ModelStore.Load(fs.Inner)?.Model, Is.Null);

                // a plant model that did not come from a cloud is kept until the user says so
                ModelStore.Save(fs.Inner, new PlantModelImport { Model = new ModelReference { Path = Path.Combine(_dir, "plant.glb"), Sha256 = "0" } });
                var refused = link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract, ["id"] = cloud.Id });
                Assert.That((string)refused["type"], Is.EqualTo(SceneProtocol.Error));
                Assert.That((string)refused["message"], Does.Contain("replace"));
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract, ["id"] = cloud.Id, ["replace"] = true });
                Assert.That((string)End(sent, "extracted", "failed", "cancelled")["state"], Is.EqualTo("extracted"));
                Assert.That(ModelStore.Load(fs.Inner).Model.Path, Does.EndWith(CloudExtraction.Extension));
            }
            finally
            {
                link.Dispose();
                System.Threading.Thread.Sleep(300);
                CloudStore.CacheRoot = clouds;
                ModelImporter.CacheRoot = models;
            }
        }
    }
}
