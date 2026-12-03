using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Extensions.SolidCraft;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// An existing plant against its scan: hidden volumes, the deviation map, the clash list and
    /// the places of the scanner.
    /// </summary>
    [TestFixture]
    public class PointCloudCheckTests
    {
        string _dir, _folder;
        Flowsheet _fs;
        PipeBuilder _pipe;
        PlantModel _model;
        List<KeyValuePair<string, ScanShape>> _solids;
        readonly CloudReference _cloud = new CloudReference { Id = "c1", Place = new Placement3D { Scale = 1, Up = UpAxis.Z } };

        [OneTimeSetUp]
        public void Scan()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-cloud-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _fs = PointCloudBridgeTests.Plant(out _pipe);
            _fs.Solve();
            _fs.AutoLayout();
            _model = SceneBuilder.Model(_fs.Inner);
            _solids = CloudCheck.Solids(_model);
            _folder = Path.Combine(_dir, "plant");
            new CloudOctreeBuilder().Build(Scanner(_model), _folder);
        }

        static SyntheticScan Scanner(PlantModel model)
        {
            var scan = SyntheticScan.FromModel(model);
            scan.AngleStep = 0.15; scan.Noise = 0.002; scan.StationSpacing = 10; scan.MaxRange = 40;
            return scan;
        }

        [OneTimeTearDown]
        public void Clean()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        string Id(string tag) => _fs.Inner.GetFlowsheetSimulationObject(tag).Name;

        /// <summary>The longest straight stretch of the line of the Pipe Segment.</summary>
        static ScanShape LongLeg(IEnumerable<KeyValuePair<string, ScanShape>> solids, string pipe)
            => solids.Where(s => s.Key == pipe && s.Value.Kind == ScanShapeKind.Cylinder).Select(s => s.Value).OrderByDescending(s => s.Height).First();

        static double[] Middle(ScanShape s) => new[] { s.Point[0] + s.Axis[0] * s.Height / 2, s.Point[1] + s.Axis[1] * s.Height / 2, s.Point[2] + s.Axis[2] * s.Height / 2 };

        static ScanShape Copy(ScanShape s, double dx = 0)
            => new ScanShape
            {
                Kind = s.Kind, Owner = s.Owner, Part = s.Part, IsPipe = s.IsPipe, OpenEnds = s.OpenEnds, Radius = s.Radius, Height = s.Height,
                Point = new[] { s.Point[0] + dx, s.Point[1], s.Point[2] }, Axis = (double[])s.Axis.Clone(), Half = (double[])s.Half.Clone()
            };

        /// <summary>The mean of the deviation of the points of the map inside a box of the plant and outside it, metres, and how many there are of each.</summary>
        static void Means(CloudOctree tree, string file, double range, double[] min, double[] max, out double inside, out double outside, out long nIn, out long nOut, out long blank)
        {
            var bytes = File.ReadAllBytes(file);
            double sIn = 0, sOut = 0;
            nIn = nOut = blank = 0;
            float[] xyz = null;
            byte[] rgba = null;
            foreach (var i in tree.Leaves())
            {
                var n = tree.Nodes[i];
                var count = tree.ReadNode(i, ref xyz, ref rgba);
                for (var k = 0; k < count; k++)
                {
                    var b = bytes[n.Offset / 16 + k];
                    double x = xyz[3 * k] + n.Centre[0] + tree.Index.Origin[0], y = xyz[3 * k + 1] + n.Centre[1] + tree.Index.Origin[1], z = xyz[3 * k + 2] + n.Centre[2] + tree.Index.Origin[2];
                    var within = x >= min[0] && x <= max[0] && y >= min[1] && y <= max[1] && z >= min[2] && z <= max[2];
                    if (b == 255) { if (within) blank++; continue; }
                    var d = b / 254.0 * range;
                    if (within) { sIn += d; nIn++; } else { sOut += d; nOut++; }
                }
            }
            inside = nIn > 0 ? sIn / nIn : 0;
            outside = nOut > 0 ? sOut / nOut : 0;
        }

        [Test]
        public void TheDistanceToASolidIsNegativeInsideIt()
        {
            var cylinder = new ScanShape { Kind = ScanShapeKind.Cylinder, Point = new[] { 1.0, 2, 3 }, Axis = new[] { 0.0, 0, 1 }, Radius = 0.5, Height = 4 };
            Assert.That(cylinder.Distance(1, 2, 5), Is.EqualTo(-0.5).Within(1e-9));
            Assert.That(cylinder.Distance(2, 2, 5), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(cylinder.Distance(1, 2, 7.25), Is.EqualTo(0.25).Within(1e-9));
            Assert.That(cylinder.Distance(1, 2, 3.1), Is.EqualTo(-0.1).Within(1e-9));
            var box = new ScanShape { Kind = ScanShapeKind.Box, Point = new[] { 0.0, 0, 0 }, Half = new[] { 1.0, 2, 3 } };
            Assert.That(box.Distance(0, 0, 0), Is.EqualTo(-1).Within(1e-9));
            Assert.That(box.Distance(4, 6, 0), Is.EqualTo(5).Within(1e-9));
            var sphere = new ScanShape { Kind = ScanShapeKind.Sphere, Point = new[] { 0.0, 0, 0 }, Radius = 2 };
            Assert.That(sphere.Distance(0, 0, 0.5), Is.EqualTo(-1.5).Within(1e-9));
            // a 2:1 head: on its dome the distance is zero, at its tip and at its rim
            var head = new ScanShape { Kind = ScanShapeKind.Head, Point = new[] { 0.0, 0, 0 }, Axis = new[] { 0.0, 0, 1 }, Radius = 1, Height = 0.5 };
            Assert.That(head.Distance(0, 0, 0.5), Is.EqualTo(0).Within(1e-9));
            Assert.That(head.Distance(1, 0, 0), Is.EqualTo(0).Within(1e-9));
            Assert.That(head.Distance(0, 0, 0.7), Is.EqualTo(0.2).Within(1e-9));
            Assert.That(head.Distance(0, 0, 0.2), Is.LessThan(0));

            // a triangle of a plant model does not have an inside
            var mesh = new ImportedModel();
            mesh.Parts.Add(new MeshPart { Positions = new float[] { 0, 0, 0, 2, 0, 0, 0, 2, 0 }, Indices = new[] { 0, 1, 2 } });
            var reference = new CheckReference(0.5);
            reference.Add(mesh);
            int shape;
            Assert.That(reference.Distance(0.5, 0.5, 0.3, out shape), Is.EqualTo(0.3).Within(1e-6));
            Assert.That(reference.Distance(0.5, 0.5, -0.3, out shape), Is.EqualTo(0.3).Within(1e-6));
            Assert.That(reference.Distance(-0.3, -0.4, 0, out shape), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(reference.Distance(0.5, 0.5, 0.8, out shape), Is.EqualTo(double.MaxValue), "farther than the range");
        }

        [Test]
        public void TheDeviationMapShowsTheVesselThatIsNotWhereTheScanHasIt()
        {
            const double range = 0.1;
            var v2 = Id("V-2");
            using (var tree = CloudOctree.Open(_folder))
            {
                // the plant as it was scanned: every point lies on its solid, within the noise of the scanner
                var same = new CheckReference(range);
                foreach (var s in _solids) same.Add(s.Value);
                var info = CloudCheck.WriteDeviation(tree, _cloud, same, "flowsheet");
                TestContext.Progress.WriteLine("as scanned: " + info.Summary());
                Assert.That(info.Near, Is.GreaterThan(100000), "the ground of the scan is far from the equipment, and the rest is on it");
                Assert.That(info.Mean, Is.LessThan(0.004));
                Assert.That(info.P95, Is.LessThan(0.008));
                Assert.That(CloudCheck.DeviationStamp(_folder), Is.Not.EqualTo(0));
                Assert.That(CloudCheck.ReadDeviation(_folder).Range, Is.EqualTo(range));

                // the flowsheet has V-2 40 mm from where it was built
                var moved = new CheckReference(range);
                var min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
                var max = new[] { double.MinValue, double.MinValue, double.MinValue };
                foreach (var s in _solids)
                {
                    var mine = s.Key == v2 && !s.Value.IsPipe;
                    moved.Add(mine ? Copy(s.Value, 0.04) : s.Value);
                    if (!mine) continue;
                    var c = Copy(s.Value);
                    var solo = new CheckReference(range);
                    solo.Add(c);
                    for (var k = 0; k < 3; k++) { min[k] = Math.Min(min[k], solo.Min[k] - 0.02); max[k] = Math.Max(max[k], solo.Max[k] + 0.02); }
                }
                info = CloudCheck.WriteDeviation(tree, _cloud, moved, "flowsheet");
                double inside, outside;
                long nIn, nOut, blank;
                Means(tree, Path.Combine(_folder, CloudCheck.DeviationName), range, min, max, out inside, out outside, out nIn, out nOut, out blank);
                TestContext.Progress.WriteLine("V-2 moved 40 mm: " + (1000 * inside).ToString("0.0") + " mm on its " + nIn + " points, " + (1000 * outside).ToString("0.0") + " mm on the other " + nOut);
                Assert.That(nIn, Is.GreaterThan(500));
                // round a shell moved sideways the distance goes from nothing to the whole move
                Assert.That(inside, Is.InRange(0.012, 0.04));
                Assert.That(outside, Is.LessThan(0.004));

                // a hidden volume over V-2: its points are left out of the map
                var hidden = new CloudReference { Id = "c1", Place = _cloud.Place, Hides = new List<CloudHide> { CloudHide.FromPlant(_cloud.Place, min, max, "V-2") } };
                CloudCheck.WriteDeviation(tree, hidden, moved, "flowsheet");
                Means(tree, Path.Combine(_folder, CloudCheck.DeviationName), range, min, max, out inside, out outside, out nIn, out nOut, out blank);
                Assert.That(nIn, Is.EqualTo(0));
                Assert.That(blank, Is.GreaterThan(500));
                Assert.That(nOut, Is.GreaterThan(1000));

                Assert.That(CloudCheck.ClearDeviation(_folder), Is.True);
                Assert.That(CloudCheck.DeviationStamp(_folder), Is.EqualTo(0));
            }
        }

        [Test]
        public void AHiddenVolumeFollowsTheCloudWhenItIsMoved()
        {
            var place = new Placement3D { Scale = 0.001, Up = UpAxis.Z, Rotation = 30, Offset = new[] { 100.0, -50, 2 } };
            var hide = CloudHide.FromPlant(place, new[] { 10.0, 20, 0 }, new[] { 14.0, 22, 3 });
            Func<double, double, double, bool> holds = (x, y, z) =>
            {
                var f = CloudMeasure.FromPlant(place, new[] { x, y, z });
                return hide.Holds(f[0], f[1], f[2]);
            };
            Assert.That(holds(12, 21, 1.5), Is.True);
            Assert.That(holds(10.05, 20.05, 0.05), Is.True);
            Assert.That(holds(13.95, 21.95, 2.95), Is.True);
            Assert.That(holds(9.95, 21, 1.5), Is.False);
            Assert.That(holds(12, 22.05, 1.5), Is.False);
            Assert.That(holds(12, 21, 3.05), Is.False);
            double[] centre, half;
            double rot;
            hide.ToPlant(place, out centre, out half, out rot);
            Assert.That(centre, Is.EqualTo(new[] { 12.0, 21, 1.5 }).Within(1e-9));
            Assert.That(half, Is.EqualTo(new[] { 2.0, 1, 1.5 }).Within(1e-9));
            Assert.That(rot, Is.EqualTo(0).Within(1e-9));
            // the cloud is turned a quarter more: the box turns with it
            place.Rotation = 120;
            hide.ToPlant(place, out centre, out half, out rot);
            Assert.That(rot, Is.EqualTo(90).Within(1e-9));
        }

        [Test]
        public void ANewVesselAcrossALineOfTheScanIsAClash()
        {
            var leg = LongLeg(_solids, _pipe.Object.Name);
            var at = Middle(leg);
            var across = new ScanShape { Kind = ScanShapeKind.Cylinder, Owner = "V-9", Point = new[] { at[0], at[1], at[2] - 1 }, Axis = new[] { 0.0, 0, 1 }, Radius = 0.6, Height = 2 };
            var clear = new ScanShape { Kind = ScanShapeKind.Cylinder, Owner = "V-8", Point = new[] { at[0], at[1], at[2] + 30 }, Axis = new[] { 0.0, 0, 1 }, Radius = 0.6, Height = 2 };
            var solids = new List<KeyValuePair<string, ScanShape>>
            {
                new KeyValuePair<string, ScanShape>("new-9", across),
                new KeyValuePair<string, ScanShape>("new-8", clear)
            };
            using (var tree = CloudOctree.Open(_folder))
            {
                var q = new CloudQuery(tree);
                int tested;
                var clashes = CloudCheck.Clashes(solids, _cloud, q, new ClashOptions(), out tested);
                Assert.That(tested, Is.EqualTo(2));
                Assert.That(clashes.Select(c => c.Object), Is.EqualTo(new[] { "new-9" }));
                var clash = clashes[0];
                TestContext.Progress.WriteLine("V-9 across the line: " + clash.Points + " points inside, the deepest " + (1000 * clash.Depth).ToString("0") + " mm, at " + string.Join(", ", clash.At.Select(v => v.ToString("0.00"))));
                Assert.That(clash.Tag, Is.EqualTo("V-9"));
                Assert.That(clash.IsLine, Is.False);
                Assert.That(clash.Points, Is.GreaterThan(20));
                // the line goes through the axis of the vessel, a pipe radius from it at most
                Assert.That(clash.Depth, Is.InRange(0.45, 0.6));
                Assert.That(clash.At, Is.EqualTo(at).Within(0.15));

                // the plant as it was scanned lies on its own points: it does not clash with them
                var own = CloudCheck.Clashes(_solids, _cloud, q, new ClashOptions(), out tested);
                TestContext.Progress.WriteLine("the scanned plant against its scan: " + own.Count + " of " + tested + " (" + string.Join(", ", own.Select(c => c.Tag + " " + c.Points)) + ")");
                Assert.That(own.Where(c => !c.IsLine), Is.Empty);

                // the stretch of the line was demolished: its points are hidden, and the vessel is clear
                var hidden = new CloudReference
                {
                    Id = "c1", Place = _cloud.Place,
                    Hides = new List<CloudHide> { CloudHide.FromPlant(_cloud.Place, new[] { at[0] - 1, at[1] - 1, at[2] - 1.5 }, new[] { at[0] + 1, at[1] + 1, at[2] + 1.5 }) }
                };
                Assert.That(CloudCheck.Clashes(solids, hidden, q, new ClashOptions(), out tested), Is.Empty);

                // only the objects that are named
                Assert.That(CloudCheck.Clashes(solids, _cloud, q, new ClashOptions { Objects = new[] { "new-8" } }, out tested), Is.Empty);
                Assert.That(tested, Is.EqualTo(1));
            }
        }

        [Test]
        public void TheNewObjectsAreThoseTheScanDidNotSee()
        {
            var clouds = new PlantClouds();
            Assert.That(CloudCheck.Scanned(clouds, null), Is.Empty);
            var all = CloudCheck.New(_fs.Inner, _model, new HashSet<string>());
            Assert.That(all, Does.Contain(Id("V-1")));
            Assert.That(all, Does.Contain(Id("3")), "without a scanned object every line is new");

            // the two drums are in the scan: one by a fit, the other by the review of the extraction
            clouds.Fits = new List<CloudFitRecord> { new CloudFitRecord { Object = Id("V-1"), Cloud = "c1", Kind = "cylinder" } };
            var groups = new List<ModelGroup> { new ModelGroup { Id = "g1", Object = Id("V-2") } };
            var scanned = CloudCheck.Scanned(clouds, groups);
            Assert.That(scanned, Is.EquivalentTo(new[] { Id("V-1"), Id("V-2") }));
            var fresh = CloudCheck.New(_fs.Inner, _model, scanned);
            Assert.That(fresh, Does.Not.Contain(Id("V-1")));
            Assert.That(fresh, Does.Not.Contain(Id("V-2")));
            Assert.That(fresh, Does.Contain(_pipe.Object.Name), "the Pipe Segment did not take a line of the field");
            Assert.That(fresh, Does.Contain(Id("3")), "the line from V-1 to the new Pipe Segment");
            Assert.That(fresh, Does.Not.Contain(Id("1")), "the feed of V-1 only touches a scanned drum");

            // the Pipe Segment took a line of the field: what is left joins scanned objects only
            clouds.Lines = new List<CloudLineRecord> { new CloudLineRecord { Object = _pipe.Object.Name, Cloud = "c1" } };
            fresh = CloudCheck.New(_fs.Inner, _model, CloudCheck.Scanned(clouds, groups));
            Assert.That(fresh, Is.Empty);
        }

        static JObject Wait(List<JObject> sent, string type, params string[] states)
        {
            var until = DateTime.UtcNow.AddMinutes(3);
            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    var m = sent.LastOrDefault(x => (string)x["type"] == type && (states.Length == 0 || states.Contains((string)x["state"])));
                    if (m != null) { sent.Clear(); return m; }
                }
                System.Threading.Thread.Sleep(50);
            }
            Assert.Fail("DWSIM did not answer with " + type);
            return null;
        }

        static JObject Do(FlowsheetLink link, JObject message)
        {
            var answer = link.Handle(message);
            Assert.That((string)answer["type"], Is.Not.EqualTo(SceneProtocol.Error), (string)answer["message"]);
            return answer;
        }

        [Test]
        public void TheWindowHidesVolumesListsTheClashesAndAsksForTheDeviationMap()
        {
            var cacheRoot = CloudStore.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "link-clouds");
            PipeBuilder pipe;
            var fs = PointCloudBridgeTests.Plant(out pipe);
            // a drum that is not built yet: the flowsheet has it, and the scan does not
            fs.AddSeparator("V-9");
            fs.Solve();
            fs.AutoLayout();
            var model = SceneBuilder.Model(fs.Inner);
            var link = new FlowsheetLink(fs.Inner);
            try
            {
                var path = Path.Combine(_dir, "link.e57");
                var scanner = Scanner(model);
                scanner.Shapes.RemoveAll(s => s.Owner == "V-9");
                PointCloudWriter.Write(path, scanner);
                var sent = new List<JObject>();
                link.MessageSent += m => { lock (sent) sent.Add(m); };
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudImport, ["path"] = path });
                Assert.That((string)Wait(sent, SceneProtocol.CloudStatus, "done", "failed")["state"], Is.EqualTo("done"));
                var cloud = CloudStore.Load(fs.Inner).Clouds.Single();
                // a new cloud is centred on the plant: this one is put back where the flowsheet has what was scanned
                Do(link, new JObject { ["type"] = SceneProtocol.CloudPlace, ["id"] = cloud.Id, ["off"] = new JArray(0, 0, 0), ["rot"] = 0 });
                cloud = CloudStore.Load(fs.Inner).Clouds.Single();
                Func<JObject> info = () => (JObject)SceneBuilder.Build(fs.Inner)["clouds"][0];
                Assert.That(info()["hides"], Is.Null);
                Assert.That(info()["deviation"], Is.Null);

                // ---- hidden volumes ----
                var solids = CloudCheck.Solids(model);
                var at = Middle(LongLeg(solids, pipe.Object.Name));
                // the plant of the scan is where the cloud's placement puts it
                var origin = CloudScene.ToPlant(cloud.Place, 0, 0, 0);
                var here = new[] { at[0] + origin[0], at[1] + origin[1], at[2] + origin[2] };
                var box = new JArray(here[0] - 1, here[1] - 1, here[2] - 1.5, here[0] + 1, here[1] + 1, here[2] + 1.5);
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.CloudHide, ["id"] = cloud.Id, ["box"] = new JArray(0, 0, 0, 1, 1) })["type"], Is.EqualTo(SceneProtocol.Error));
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.CloudRestore, ["id"] = cloud.Id })["type"], Is.EqualTo(SceneProtocol.Error));
                Do(link, new JObject { ["type"] = SceneProtocol.CloudHide, ["id"] = cloud.Id, ["box"] = box });
                var hides = (JArray)info()["hides"];
                Assert.That(hides.Count, Is.EqualTo(1));
                Assert.That((string)hides[0]["name"], Is.EqualTo("Volume 1"));
                Assert.That(hides[0]["c"].Select(t => (double)t), Is.EqualTo(here).Within(1e-3));
                Assert.That(hides[0]["h"].Select(t => (double)t), Is.EqualTo(new[] { 1.0, 1, 1.5 }).Within(1e-3));
                // a click that goes down on the hidden stretch of the line does not land on it
                var click = new JObject { ["type"] = SceneProtocol.CloudPick, ["origin"] = new JArray(here[0], here[1], here[2] + 1.2), ["dir"] = new JArray(0, 0, -1), ["width"] = 0.03 };
                link.Handle(click);
                var picked = Wait(sent, SceneProtocol.CloudPicked);
                Assert.That(picked["point"].Type == JTokenType.Null || Math.Abs((double)picked["point"][2] - here[2]) > 0.3, Is.True, "the hidden points are not clicked");
                Do(link, new JObject { ["type"] = SceneProtocol.Undo });
                Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Hides, Is.Null, "hiding a volume is one step of the undo");
                link.Handle(click);
                picked = Wait(sent, SceneProtocol.CloudPicked);
                Assert.That((double)picked["point"][2], Is.EqualTo(here[2]).Within(0.1), "shown again, the line is clicked");
                Do(link, new JObject { ["type"] = SceneProtocol.CloudHide, ["id"] = cloud.Id, ["box"] = box, ["name"] = "Old line" });
                Do(link, new JObject { ["type"] = SceneProtocol.CloudHide, ["id"] = cloud.Id, ["box"] = new JArray(100, 100, 0, 101, 101, 1) });
                Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Hides.Select(h => h.Name), Is.EqualTo(new[] { "Old line", "Volume 2" }));
                Do(link, new JObject { ["type"] = SceneProtocol.CloudRestore, ["id"] = cloud.Id, ["index"] = 1 });
                Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Hides.Select(h => h.Name), Is.EqualTo(new[] { "Old line" }));
                Do(link, new JObject { ["type"] = SceneProtocol.CloudRestore, ["id"] = cloud.Id });
                Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Hides, Is.Null);

                // ---- clashes ----
                // the plant as it was scanned does not clash with its own scan
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudClash, ["ref"] = 7 });
                var clashes = Wait(sent, SceneProtocol.CloudClashes);
                TestContext.Progress.WriteLine((string)clashes["text"]);
                Assert.That((bool)clashes["ok"], Is.True, (string)clashes["text"]);
                Assert.That((int)clashes["ref"], Is.EqualTo(7));
                Assert.That((int)clashes["tested"], Is.GreaterThanOrEqualTo(3));
                Assert.That(((JArray)clashes["items"]).Where(i => !(bool)i["line"]), Is.Empty);

                // the two drums are known to be in the scan, and a new drum is put across the line
                var store = CloudStore.Load(fs.Inner);
                store.Fits = new[] { "V-1", "V-2" }.Select(t => new CloudFitRecord { Object = fs.Inner.GetFlowsheetSimulationObject(t).Name, Cloud = cloud.Id, Kind = "cylinder", A = new double[3], B = new double[3], Radius = 0.5 }).ToList();
                store.Lines = new List<CloudLineRecord> { new CloudLineRecord { Object = pipe.Object.Name, Cloud = cloud.Id } };
                CloudStore.Save(fs.Inner, store);
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudClash });
                clashes = Wait(sent, SceneProtocol.CloudClashes);
                Assert.That((int)clashes["tested"], Is.EqualTo(1), "all but the new drum is in the scan");
                Assert.That((JArray)clashes["items"], Is.Empty, "the new drum stands clear of the plant");
                var before = model.Equipment.First(e => e.Tag == "V-1").Origin;
                var id = fs.Inner.GetFlowsheetSimulationObject("V-9").Name;
                var where = PlantLayout.Load(fs.Inner);
                where[id] = new Placement { X = 1000 * here[0], Y = 1000 * here[1], Z = 1000 * (here[2] - 1) };
                PlantLayout.Save(fs.Inner, where);
                link.Refresh();
                var after = SceneBuilder.Model(fs.Inner).Equipment.First(e => e.Tag == "V-1").Origin;
                Assert.That(new[] { after.X, after.Y, after.Z }, Is.EqualTo(new[] { before.X, before.Y, before.Z }), "moving the new drum does not move the plant");
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudClash, ["tolerance"] = 0.03 });
                clashes = Wait(sent, SceneProtocol.CloudClashes);
                TestContext.Progress.WriteLine((string)clashes["text"] + " " + clashes["items"].ToString(Newtonsoft.Json.Formatting.None));
                Assert.That((int)clashes["tested"], Is.EqualTo(1));
                var item = (JObject)((JArray)clashes["items"]).Single();
                Assert.That((string)item["id"], Is.EqualTo(id));
                Assert.That((string)item["tag"], Is.EqualTo("V-9"));
                Assert.That((int)item["points"], Is.GreaterThan(8));
                Assert.That(item["at"].Select(t => (double)t), Is.EqualTo(here).Within(0.5));
                Assert.That((string)clashes["text"], Does.StartWith("The object that was tested has points of the cloud inside it"));
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.CloudClash, ["tolerance"] = -1 })["type"], Is.EqualTo(SceneProtocol.Error));

                // ---- the deviation map ----
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.CloudDeviation, ["against"] = "model" })["type"], Is.EqualTo(SceneProtocol.Error), "the flowsheet does not have a plant model");
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.CloudDeviation, ["range"] = 0.0001 })["type"], Is.EqualTo(SceneProtocol.Error));
                Do(link, new JObject { ["type"] = SceneProtocol.CloudDeviation, ["id"] = cloud.Id, ["range"] = 0.05 });
                var end = Wait(sent, SceneProtocol.CloudStatus, "compared", "failed");
                TestContext.Progress.WriteLine((string)end["message"]);
                Assert.That((string)end["state"], Is.EqualTo("compared"), (string)end["message"]);
                var told = info();
                Assert.That((long)told["deviation"], Is.Not.EqualTo(0));
                Assert.That((double)told["deviationRange"], Is.EqualTo(0.05));
                Assert.That((string)told["deviationAgainst"], Is.EqualTo("flowsheet"));
                Assert.That((string)told["deviationText"], Is.EqualTo((string)end["message"]));
                var folder = CloudStore.CacheFolder(cloud);
                long points = 0;
                using (var tree = CloudOctree.Open(folder))
                    foreach (var n in tree.Nodes) points = Math.Max(points, n.Offset / 16 + n.Count);
                Assert.That(new FileInfo(Path.Combine(folder, CloudCheck.DeviationName)).Length, Is.EqualTo(points), "one byte for each point of the cache");
                Do(link, new JObject { ["type"] = SceneProtocol.CloudDeviation, ["id"] = cloud.Id, ["clear"] = true });
                Assert.That(info()["deviation"], Is.Null);
                Assert.That(File.Exists(Path.Combine(folder, CloudCheck.DeviationName)), Is.False);
            }
            finally
            {
                link.Dispose();
                System.Threading.Thread.Sleep(300);
                CloudStore.CacheRoot = cacheRoot;
            }
        }

        sealed class Points : ICloudSource
        {
            readonly CloudPoint[] _points;
            public Points(CloudPoint[] points) { _points = points; }

            public CloudInfo Read(CloudSink sink)
            {
                var info = new CloudInfo { Format = "test", HasColor = true, HasIntensity = true, Count = _points.Length };
                foreach (var p in _points)
                    for (var k = 0; k < 3; k++)
                    {
                        var v = k == 0 ? p.X : k == 1 ? p.Y : p.Z;
                        info.Min[k] = Math.Min(info.Min[k], v);
                        info.Max[k] = Math.Max(info.Max[k], v);
                    }
                sink?.Invoke(_points, _points.Length);
                return info;
            }
        }

        [Test]
        public void TheWindowIsToldWhereTheScannerStood()
        {
            var cacheRoot = CloudStore.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "station-clouds");
            try
            {
                var random = new Random(3);
                Func<CloudPoint[]> ball = () => Enumerable.Range(0, 2000).Select(i => new CloudPoint
                {
                    X = 10 * random.NextDouble() - 5, Y = 10 * random.NextDouble() - 5, Z = 3 * random.NextDouble() - 1.5, R = 200, G = 200, B = 200, Intensity = 0.5f
                }).ToArray();
                var path = Path.Combine(_dir, "stations.e57");
                PointCloudWriter.WriteE57(path, new[]
                {
                    new E57ScanOut { Name = "North gate", Source = new Points(ball()), Translation = new[] { 1000.0, 2000, 101.5 } },
                    new E57ScanOut { Name = "Rack", Source = new Points(ball()), Translation = new[] { 1020.0, 2000, 101.5 } }
                }, true);
                var fs = Flowsheet.Create("stations").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
                var r = CloudStore.Reference(path);
                using (var tree = CloudStore.Import(r, path)) r.Place = CloudScene.Place(tree.Index, null);
                CloudStore.Save(fs.Inner, new PlantClouds { Clouds = { r } });
                var stations = (JArray)SceneBuilder.Build(fs.Inner)["clouds"][0]["stations"];
                Assert.That(stations.Select(s => (string)s["name"]), Is.EqualTo(new[] { "North gate", "Rack" }));
                Assert.That(stations.Select(s => (long)s["points"]), Is.EqualTo(new long[] { 2000, 2000 }));
                var a = stations[0]["at"].Select(t => (double)t).ToArray();
                var b = stations[1]["at"].Select(t => (double)t).ToArray();
                TestContext.Progress.WriteLine("stations in the plant: " + string.Join(", ", a) + " and " + string.Join(", ", b));
                // the cloud was centred on the plant: the two places are 20 m apart, 1.5 m above the lowest point
                Assert.That(b[0] - a[0], Is.EqualTo(20).Within(1e-3));
                Assert.That(a[0], Is.EqualTo(-10).Within(0.3));
                Assert.That(a[1], Is.EqualTo(0).Within(0.3));
                Assert.That(a[2], Is.EqualTo(1.5).Within(0.1));

                // the cloud is turned a quarter and moved: the places go with it
                r.Place.Rotation += 90;
                r.Place.Offset[2] += 5;
                CloudStore.Save(fs.Inner, new PlantClouds { Clouds = { r } });
                var turned = ((JArray)SceneBuilder.Build(fs.Inner)["clouds"][0]["stations"])[1]["at"].Select(t => (double)t).ToArray();
                Assert.That(turned[2], Is.EqualTo(b[2] + 5).Within(1e-3));
                Assert.That(Math.Abs(turned[0] - b[0]) + Math.Abs(turned[1] - b[1]), Is.GreaterThan(1));
            }
            finally
            {
                CloudStore.CacheRoot = cacheRoot;
            }
        }
    }
}
