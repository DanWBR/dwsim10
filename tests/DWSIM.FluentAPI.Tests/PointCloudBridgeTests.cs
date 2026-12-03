using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Drawing.SkiaSharp.PlantDesigner;
using DWSIM.Extensions.SolidCraft;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    [TestFixture]
    public class PointCloudBridgeTests
    {
        string _dir;

        [OneTimeSetUp]
        public void Folder()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-cloud-bridge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [OneTimeTearDown]
        public void Clean()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        /// <summary>Two drums joined by a 4 inch line with five legs and four elbows, which climbs 2 m.</summary>
        public static Flowsheet Plant(out PipeBuilder pipe)
        {
            var fs = Flowsheet.Create("pipe").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("1").At(300.Kelvin(), 500000.0.Pascal()).WithMassFlow(20.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3");
            var s4 = fs.AddMaterialStream("4");
            var s5 = fs.AddMaterialStream("5");
            var s6 = fs.AddMaterialStream("6");
            fs.AddSeparator("V-1").ConnectFeed(feed, 0).ConnectProduct(s2, 0).ConnectProduct(s3, 1);
            pipe = fs.AddPipe("PIPE-1").ConnectFeed(s3, 0).ConnectProduct(s4, 0);
            fs.AddSeparator("V-2").ConnectFeed(s4, 0).ConnectProduct(s5, 0).ConnectProduct(s6, 1);
            const double od = 0.1143, id = 0.1022604;
            var route = new List<RouteSection>
            {
                new RouteSection { Length = 6, Azimuth = 0, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Type = PipeRoute.Elbow90, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Length = 3, Rise = 3, Azimuth = 0, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Type = PipeRoute.Elbow90, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Length = 12, Azimuth = 90, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Type = PipeRoute.Elbow90, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Length = 8, Azimuth = 0, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Type = PipeRoute.Elbow90, OuterDiameter = od, InnerDiameter = id },
                new RouteSection { Length = 1, Rise = -1, Azimuth = 0, OuterDiameter = od, InnerDiameter = id },
            };
            pipe.HydraulicProfile.ApplyRoute(route, 0, 0, 0);
            pipe.HydraulicProfile.Status = DWSIM.UnitOperations.UnitOperations.Auxiliary.Pipe.PipeEditorStatus.OK;
            return fs;
        }

        CloudExtraction _found;
        Placement3D _place = new Placement3D { Scale = 1, Up = UpAxis.Z };

        /// <summary>The plant of <see cref="Plant"/> scanned and extracted, once for the fixture.</summary>
        CloudExtraction Found()
        {
            if (_found != null) return _found;
            PipeBuilder pipe;
            var fs = Plant(out pipe);
            fs.Solve();
            fs.AutoLayout();
            var scan = SyntheticScan.FromModel(SceneBuilder.Model(fs.Inner));
            scan.AngleStep = 0.15; scan.Noise = 0.002; scan.StationSpacing = 10; scan.MaxRange = 40;
            var folder = Path.Combine(_dir, "pipe");
            new CloudOctreeBuilder().Build(scan, folder);
            using (var tree = CloudOctree.Open(folder))
                _found = CloudExtract.Run(new CloudQuery(tree));
            return _found;
        }

        [Test]
        public void TheProfileOfAnExtractedLineGivesThePressureDropOfTheOriginal()
        {
            PipeBuilder pipe;
            var fs = Plant(out pipe);
            fs.Solve();
            var original = pipe.Object.DeltaP.GetValueOrDefault();
            Assert.That(Math.Abs(original), Is.GreaterThan(10000), "the example has a pressure drop worth comparing");

            // the streams at the two ends are drawn as pipes too, so the lines are taken one by one
            var lines = CloudBridge.Lines(Found(), _place, false);
            // joined, they are the line from one drum to the other, over the stretch the scan did not see
            var whole = CloudBridge.Lines(Found(), _place).OrderByDescending(l => l.Length).First();
            TestContext.Progress.WriteLine("joined: " + whole.Name + " from " + whole.From + " to " + whole.To + ", " + whole.Length.ToString("0.00") + " m, " + whole.Gaps.ToString("0.00") + " m not seen");
            Assert.That(whole.From, Is.Not.Null);
            Assert.That(whole.To, Is.Not.Null);
            Assert.That(whole.From, Is.Not.EqualTo(whole.To));
            Assert.That(whole.Lines.Count, Is.GreaterThanOrEqualTo(3));
            if (whole.Gaps > 0) Assert.That(string.Join(" ", CloudBridge.Profile(whole).Notes), Does.Contain("not seen by the scan"));
            var line = lines.Where(l => l.Lines.Count == 1 && Math.Abs(l.Radii[0] - 0.05715) < 0.003).OrderByDescending(l => l.Length).First();
            var profile = CloudBridge.Profile(line, new ProfileOptions { Schedule = "40" });
            TestContext.Progress.WriteLine(line.Name + ": " + profile.Length.ToString("0.00") + " m, rise " + profile.Rise.ToString("0.00") + " m, " + profile.Elbows90 + " elbows, " + profile.Sizes[0].Text());
            Assert.That(profile.Sizes.Count, Is.EqualTo(1));
            Assert.That(profile.Sizes[0].Nominal, Is.EqualTo("4"));
            Assert.That(profile.Sizes[0].ID, Is.EqualTo(4.026 * 0.0254).Within(1e-6));
            Assert.That(profile.Length, Is.EqualTo(30).Within(0.3));
            Assert.That(Math.Abs(profile.Rise), Is.EqualTo(2).Within(0.05));
            Assert.That(profile.Elbows90, Is.EqualTo(4));
            Assert.That(profile.Elbows45, Is.EqualTo(0));

            // the scan does not say which way the fluid goes: the profile is taken in the way that climbs, as the original does
            if (profile.Rise < 0) profile = CloudBridge.Profile(line, new ProfileOptions { Schedule = "40", Reversed = true });
            var filled = CloudBridge.Apply(fs.Inner, profile, pipe.Object.Name);
            Assert.That(filled, Is.SameAs(pipe.Object));
            fs.Solve();
            var now = pipe.Object.DeltaP.GetValueOrDefault();
            TestContext.Progress.WriteLine("pressure drop: " + original.ToString("0") + " Pa in the original, " + now.ToString("0") + " Pa from the scan (" + (100 * (now - original) / original).ToString("0.00") + " %)");
            Assert.That(now, Is.EqualTo(original).Within(0.05 * Math.Abs(original)));
        }

        static JObject End(List<JObject> sent, params string[] states)
        {
            var until = DateTime.UtcNow.AddMinutes(5);
            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    var end = sent.LastOrDefault(m => (string)m["type"] == SceneProtocol.CloudStatus && states.Contains((string)m["state"]));
                    if (end != null) { sent.Clear(); return end; }
                }
                System.Threading.Thread.Sleep(100);
            }
            Assert.Fail("DWSIM did not tell how the work on the point cloud ended");
            return null;
        }

        [Test]
        public void TheWindowTakesTheLinesAndTheSizesOfTheFieldToTheSimulation()
        {
            var clouds = CloudStore.CacheRoot;
            var models = ModelImporter.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "link-clouds");
            ModelImporter.CacheRoot = Path.Combine(_dir, "link-models");
            PipeBuilder pipe;
            var fs = Plant(out pipe);
            fs.Solve();
            fs.AutoLayout();
            var model = SceneBuilder.Model(fs.Inner);
            var scan = SyntheticScan.FromModel(model);
            scan.AngleStep = 0.15; scan.Noise = 0.002; scan.StationSpacing = 10; scan.MaxRange = 40;
            var link = new FlowsheetLink(fs.Inner);
            try
            {
                var path = Path.Combine(_dir, "pipe.e57");
                PointCloudWriter.Write(path, scan);
                var sent = new List<JObject>();
                link.MessageSent += m => { lock (sent) sent.Add(m); };
                link.Handle(new JObject { ["type"] = SceneProtocol.CloudImport, ["path"] = path });
                Assert.That((string)End(sent, "done", "failed")["state"], Is.EqualTo("done"));
                var cloud = CloudStore.Load(fs.Inner).Clouds.Single();

                // before the extraction there is not a line to speak of
                var empty = link.Handle(new JObject { ["type"] = SceneProtocol.CloudBridge });
                Assert.That((string)empty["type"], Is.EqualTo(SceneProtocol.CloudBridged));
                Assert.That((bool)empty["extracted"], Is.False);
                Assert.That(((JArray)empty["lines"]).Count, Is.EqualTo(0));

                link.Handle(new JObject { ["type"] = SceneProtocol.CloudExtract });
                var end = End(sent, "extracted", "failed", "cancelled");
                Assert.That((string)end["state"], Is.EqualTo("extracted"), (string)end["message"]);

                // the review: the user says which drum of the scan is which separator
                var stored = ModelStore.Load(fs.Inner);
                foreach (var tag in new[] { "V-1", "V-2" })
                {
                    var item = model.Equipment.First(e => e.Tag == tag);
                    var at = CloudScene.ToPlant(cloud.Place, item.Origin.X / 1000, item.Origin.Y / 1000, 4);
                    var group = stored.Groups.First(g => g.Role == "equipment" && g.Min != null && Enumerable.Range(0, 3).All(k => at[k] >= g.Min[k] - 0.2 && at[k] <= g.Max[k] + 0.2));
                    group.Object = fs.Inner.GetFlowsheetSimulationObject(tag).Name;
                }
                ModelStore.Save(fs.Inner, stored);

                var info = link.Handle(new JObject { ["type"] = SceneProtocol.CloudBridge });
                var lines = ((JArray)info["lines"]).Cast<JObject>().ToList();
                var line = lines[0];
                Assert.That((string)line["target"], Is.EqualTo(pipe.Object.Name), "the line between the two drums goes to the Pipe Segment between them");
                Assert.That((string)line["targetKind"], Is.EqualTo("pipe"));
                Assert.That((string)line["fromTag"], Is.EqualTo("V-1"));
                Assert.That((string)line["toTag"], Is.EqualTo("V-2"));
                Assert.That((double)line["now"]["length"], Is.EqualTo(30).Within(0.01));
                Assert.That((double)line["now"]["rise"], Is.EqualTo(2).Within(0.01));
                Assert.That(((JArray)line["sizes"]).Count, Is.EqualTo(3), "the pipes of the two streams and the Pipe Segment between them");
                Assert.That(((JArray)line["schedules"]).Select(t => (string)t), Does.Contain("80"));
                Assert.That(lines.Skip(1).All(l => l["target"] == null), Is.True, "only one line joins two pieces of equipment");
                Assert.That(((JArray)info["pipes"]).Select(t => (string)t["tag"]), Is.EqualTo(new[] { "PIPE-1" }));

                // the table of the equipment: the simulation is only read
                var table = ((JArray)info["equipment"]).Cast<JObject>().ToList();
                Assert.That(table.Select(t => (string)t["tag"]), Is.EqualTo(new[] { "V-1", "V-2" }));
                var v1 = table[0];
                Func<JObject, string, JObject> row = (t, name) => ((JArray)t["rows"]).Cast<JObject>().First(r => (string)r["name"] == name);
                var diameter = (double)row(v1, "diameter")["field"];
                var length = (double)row(v1, "length")["field"];
                TestContext.Progress.WriteLine("V-1: field " + diameter + " mm by " + length + " m, simulation " + row(v1, "diameter")["simulation"] + " mm by " + row(v1, "length")["simulation"] + " m");
                Assert.That(diameter, Is.InRange(500, 2000));
                Assert.That(length, Is.InRange(2, 10));
                Assert.That((string)row(v1, "orientation")["fieldText"], Is.EqualTo("vertical"));
                Assert.That((bool)row(v1, "diameter")["writable"], Is.True);
                Assert.That((bool)row(v1, "elevation")["writable"], Is.False);
                var vessel = (DWSIM.UnitOperations.UnitOperations.Vessel)fs.Inner.GetFlowsheetSimulationObject("V-1");
                var before = vessel.Dimensions[1].Value;

                // the user accepts the diameter and leaves the length
                var refused = link.Handle(new JObject { ["type"] = SceneProtocol.CloudAccept, ["object"] = vessel.Name, ["accept"] = new JArray("elevation") });
                Assert.That((string)refused["type"], Is.EqualTo(SceneProtocol.Error));
                var accepted = link.Handle(new JObject { ["type"] = SceneProtocol.CloudAccept, ["object"] = vessel.Name, ["accept"] = new JArray("diameter") });
                Assert.That((string)accepted["type"], Is.EqualTo(SceneProtocol.CloudApplied), (string)accepted["message"]);
                Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(diameter));
                Assert.That(vessel.Dimensions[0].IsUserDefined, Is.True);
                Assert.That(vessel.Dimensions[1].Value, Is.EqualTo(before));

                // the profile of the line, with the schedule the user chose
                var applied = link.Handle(new JObject { ["type"] = SceneProtocol.CloudLineApply, ["line"] = line["name"], ["target"] = line["target"], ["schedule"] = "80", ["reversed"] = line["reversed"] });
                Assert.That((string)applied["type"], Is.EqualTo(SceneProtocol.CloudApplied), (string)applied["message"]);
                Assert.That((bool)applied["created"], Is.False);
                TestContext.Progress.WriteLine((string)applied["text"]);
                var sections = pipe.HydraulicProfile.Sections.Values.ToList();
                var straight = sections.Where(q => PipeRoute.IsStraight(q.TipoSegmento)).ToList();
                Assert.That(straight.First().DI, Is.EqualTo(5.761).Within(1e-6), "6 inch schedule 80 at the start");
                Assert.That(straight.Any(q => Math.Abs(q.DI - 3.826) < 1e-6), Is.True, "4 inch schedule 80 in the middle");
                Assert.That(sections.Count(q => q.TipoSegmento.Contains("Reduction")), Is.EqualTo(1));
                Assert.That(sections.Count(q => q.TipoSegmento.Contains("Expansion")), Is.EqualTo(1));
                Assert.That(straight.Sum(q => q.Comprimento), Is.EqualTo((double)line["length"]).Within(0.05));
                var record = CloudStore.Load(fs.Inner).Lines.Single();
                Assert.That(record.Object, Is.EqualTo(pipe.Object.Name));
                Assert.That(record.Schedule, Is.EqualTo("XS"));
                Assert.That(record.Lines, Is.EqualTo(((string)line["name"]).Split(new[] { " + " }, StringSplitOptions.None)));
                // the item of the Pipe Segment lies where the scan has the line
                var where = PlantLayout.Load(fs.Inner)[pipe.Object.Name];
                var route = SceneBuilder.Model(fs.Inner).Equipment.First(e => e.Tag == "PIPE-1");
                var start = ((JArray)line["path"])[0].Select(t => (double)t).ToArray();
                var inlet = route.Inlet.At.TurnedZ(where.Rot);
                Assert.That(new[] { (inlet.X + where.X) / 1000, (inlet.Y + where.Y) / 1000, (inlet.Z + where.Z) / 1000 }, Is.EqualTo(start).Within(0.01));
                fs.Solve();
                Assert.That(Math.Abs(pipe.Object.DeltaP.GetValueOrDefault()), Is.GreaterThan(10000));

                // a line that goes to a stream: a new Pipe Segment takes its place
                var feed = fs.Inner.GetFlowsheetSimulationObject("1");
                var other = lines.First(l => l["target"] == null);
                var made = link.Handle(new JObject { ["type"] = SceneProtocol.CloudLineApply, ["line"] = other["name"], ["target"] = feed.Name, ["schedule"] = "40" });
                Assert.That((string)made["type"], Is.EqualTo(SceneProtocol.CloudApplied), (string)made["message"]);
                Assert.That((bool)made["created"], Is.True);
                var added = (DWSIM.UnitOperations.UnitOperations.Pipe)fs.Inner.SimulationObjects[(string)made["id"]];
                Assert.That(added.GraphicObject.InputConnectors[0].AttachedConnector.AttachedFrom, Is.SameAs(feed.GraphicObject));
                var outlet = added.GraphicObject.OutputConnectors[0].AttachedConnector.AttachedTo;
                Assert.That(outlet.ObjectType, Is.EqualTo(DWSIM.Interfaces.Enums.GraphicObjects.ObjectType.MaterialStream));
                Assert.That(outlet.OutputConnectors[0].AttachedConnector.AttachedTo, Is.SameAs(vessel.GraphicObject));
                fs.Solve();
                Assert.That(Math.Abs(added.DeltaP.GetValueOrDefault()), Is.GreaterThan(0));
                Assert.That(Math.Abs(pipe.Object.DeltaP.GetValueOrDefault()), Is.GreaterThan(10000), "the flowsheet still solves through the new Pipe Segment");

                var unknown = link.Handle(new JObject { ["type"] = SceneProtocol.CloudLineApply, ["line"] = "Line 99", ["target"] = feed.Name });
                Assert.That((string)unknown["type"], Is.EqualTo(SceneProtocol.Error));

                // each of them is one step of the undo
                var count = fs.Inner.SimulationObjects.Count;
                link.Handle(new JObject { ["type"] = SceneProtocol.Undo });
                TestContext.Progress.WriteLine("undo: " + count + " objects before, " + fs.Inner.SimulationObjects.Count + " after, lines kept " + (CloudStore.Load(fs.Inner).Lines?.Count ?? 0));
                Assert.That(fs.Inner.SimulationObjects.ContainsKey((string)made["id"]), Is.False, "the undo takes the new Pipe Segment away");
                Assert.That(CloudStore.Load(fs.Inner).Lines.Count, Is.EqualTo(1));
            }
            finally
            {
                link.Dispose();
                System.Threading.Thread.Sleep(300);
                CloudStore.CacheRoot = clouds;
                ModelImporter.CacheRoot = models;
            }
        }

        [Test]
        public void ASchedulePicksTheWallAndInsulationIsTakenOff()
        {
            var std = CloudBridge.Size(114.3, new ProfileOptions { Schedule = "40" });
            var heavy = CloudBridge.Size(114.3, new ProfileOptions { Schedule = "80" });
            Assert.That(std.Nominal, Is.EqualTo("4"));
            Assert.That(std.ID, Is.EqualTo(4.026 * 0.0254).Within(1e-6));
            Assert.That(heavy.ID, Is.EqualTo(3.826 * 0.0254).Within(1e-6));
            // 4 inch under 50 mm of insulation measures 214.3 mm, which is not 8 inch (219.1 mm) when the user says so
            var covered = CloudBridge.Size(214.3, new ProfileOptions { Schedule = "40", Insulation = 50 });
            Assert.That(covered.Nominal, Is.EqualTo("4"));
            Assert.That(covered.Insulation, Is.EqualTo(50));
            var named = CloudBridge.Size(170, new ProfileOptions { Schedule = "STD", Nominal = "6\"" });
            Assert.That(named.Nominal, Is.EqualTo("6"));
            Assert.That(named.OD, Is.EqualTo(6.625 * 0.0254).Within(1e-6));
        }
    }
}
