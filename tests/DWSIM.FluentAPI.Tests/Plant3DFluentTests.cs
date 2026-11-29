using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Valve = DWSIM.UnitOperations.UnitOperations.Valve;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>The DWSIM 3D plant through the Fluent API (fs.Plant3D()).</summary>
    [TestFixture]
    public class Plant3DFluentTests
    {
        string _dir, _cacheRoot, _propRoot;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim_plant3d_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _cacheRoot = ModelImporter.CacheRoot;
            ModelImporter.CacheRoot = Path.Combine(_dir, "cache");
            _propRoot = PropLibrary.Root;
        }

        [TearDown]
        public void TearDown()
        {
            ModelImporter.CacheRoot = _cacheRoot;
            PropLibrary.Root = _propRoot;
            PropLibrary.Reload();
            try { Directory.Delete(_dir, true); } catch (Exception) { }
        }

        static Flowsheet Plant()
        {
            var fs = Flowsheet.Create("plant3d").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var s1 = fs.AddMaterialStream("1").At(300.Kelvin(), 500000.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3").At(300.Kelvin(), 500000.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s4 = fs.AddMaterialStream("4");
            fs.AddValve("V-1").ConnectFeed(s1, 0).ConnectProduct(s2, 0).WithOpeningPercent(100);
            fs.AddValve("FV-2").ConnectFeed(s3, 0).ConnectProduct(s4, 0).WithOpeningPercent(50);
            fs.AddPIDController("FIC-2").Controls("4", "PROP_MS_2", "kg/s").Manipulates("FV-2", "PROP_VA_5", "").WithSetPoint(1.0);
            return fs;
        }

        [Test]
        public void TheLayoutAndTheFlowsheetChangeFromThe3DPlant()
        {
            var fs = Plant();
            var p = fs.Plant3D();
            Assert.That(Plant3D.Of(fs.Inner), Is.SameAs(p), "one 3D plant per flowsheet");

            p.Place("V-1", 10, 5, 0, 90);
            var at = p.Where("V-1");
            Assert.That(at.X, Is.EqualTo(10).Within(1e-6));
            Assert.That(at.Y, Is.EqualTo(5).Within(1e-6));
            Assert.That(at.Rotation, Is.EqualTo(90));
            p.Move("V-1", 2.5, 0);
            Assert.That(p.Where("V-1").X, Is.EqualTo(12.5).Within(1e-6));
            p.Undo();
            Assert.That(p.Where("V-1").X, Is.EqualTo(10).Within(1e-6), "the move undoes");
            p.Redo();
            Assert.That(p.Where("V-1").X, Is.EqualTo(12.5).Within(1e-6));
            p.Turn("V-1", 90);
            Assert.That(p.Where("V-1").Rotation, Is.EqualTo(180));
            Assert.That(p.Locations().Select(l => l.Tag), Is.SupersetOf(new[] { "V-1", "FV-2" }));
            Assert.Throws<Plant3DException>(() => p.Place("V-1", double.NaN, 0), "a place must be a number");
            Assert.Throws<Plant3DException>(() => p.Place("XX-404", 0, 0));
            p.ResetLayout("V-1");
            Assert.That(p.Where("V-1").X, Is.Not.EqualTo(12.5).Within(1e-3), "back where the drawing puts it");

            var tag = p.Add("Vessel", "D-9", 20, 0);
            Assert.That(tag, Is.EqualTo("D-9"));
            Assert.That(fs.Inner.GetFlowsheetSimulationObject("D-9"), Is.Not.Null);
            Assert.That(p.Where("D-9").X, Is.EqualTo(20).Within(1e-6));
            var feed = p.Feed("D-9", streamTag: "F-9");
            Assert.That(feed, Is.EqualTo("F-9"));
            var product = p.Product("D-9");
            Assert.That(fs.Inner.GetFlowsheetSimulationObject(product), Is.Not.Null);
            p.Rename("D-9", "D-10");
            Assert.That(fs.Inner.GetFlowsheetSimulationObject("D-10"), Is.Not.Null);
            p.Delete("D-10");
            Assert.That(fs.Inner.GetFlowsheetSimulationObject("D-10"), Is.Null);
            Assert.That(p.ProcessOrder(), Does.Contain("V-1"));
            Assert.That(p.Palette().Count, Is.GreaterThan(10));
            Assert.That(p.Scene()["items"].Count(), Is.GreaterThan(0));
            var file = Path.Combine(_dir, "scene.json");
            p.SaveScene(file);
            Assert.That(JObject.Parse(File.ReadAllText(file))["items"], Is.Not.Null);
            Assert.Throws<Plant3DException>(() => p.Capture(), "a picture of the window needs the window open");
        }

        [Test]
        public void PinsOverObjectsStayForTheWindowAndTheSavedScene()
        {
            var fs = Plant();
            var p = fs.Plant3D();
            var v1 = fs.Inner.GetFlowsheetSimulationObject("V-1").Name;
            var s1 = fs.Inner.GetFlowsheetSimulationObject("1").Name;
            Assert.That(p.Link.CurrentMarkers, Is.Null);
            p.Pin("V-1", "More pressure", "#c92a2a").Pin("1", "Cause");
            var items = (JArray)p.Link.CurrentMarkers["items"];
            Assert.That(items.Select(i => (string)i["id"]), Is.EquivalentTo(new[] { v1, s1 }));
            Assert.That((string)items.First(i => (string)i["id"] == v1)["text"], Is.EqualTo("More pressure"));
            p.Pin("V-1", "Relief 1200 kg/h", "#e67700");
            items = (JArray)p.Link.CurrentMarkers["items"];
            Assert.That(items.Count, Is.EqualTo(2), "a new pin on an object takes the place of the old one");
            Assert.That((string)items.First(i => (string)i["id"] == v1)["color"], Is.EqualTo("#e67700"));

            // a window opened later gets them, and so does the scene saved for pictures
            Assert.That(((JArray)new FlowsheetLink(fs.Inner).CurrentMarkers["items"]).Count, Is.EqualTo(2));
            var file = Path.Combine(Path.GetTempPath(), "dwsim_pins_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                p.SaveScene(file);
                Assert.That(((JArray)JObject.Parse(File.ReadAllText(file))["markers"]).Count, Is.EqualTo(2));
            }
            finally { File.Delete(file); }

            p.Pin("1", null);
            Assert.That(((JArray)p.Link.CurrentMarkers["items"]).Single()["id"].ToString(), Is.EqualTo(v1));
            p.ClearPins();
            Assert.That(p.Link.CurrentMarkers, Is.Null);
        }

        [Test]
        public void AMarkInAColourOfItsOwnStaysForTheWindow()
        {
            var fs = Plant();
            var p = fs.Plant3D();
            var v1 = fs.Inner.GetFlowsheetSimulationObject("V-1").Name;
            Assert.That(p.Highlighted(), Is.Empty);
            p.Highlight("#1971c2", "V-1", "1");
            Assert.That(p.Highlighted(), Is.EquivalentTo(new[] { v1, fs.Inner.GetFlowsheetSimulationObject("1").Name }));
            Assert.That((string)p.Link.CurrentHighlight["color"], Is.EqualTo("#1971c2"));

            // a link made later for the same flowsheet (a window opened afterwards) has the mark too
            var later = new FlowsheetLink(fs.Inner);
            Assert.That(later.CurrentHighlight["ids"].Select(t => (string)t), Does.Contain(v1));

            // the scene saved for pictures carries the mark
            var file = Path.Combine(Path.GetTempPath(), "dwsim_mark_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                p.SaveScene(file);
                var saved = JObject.Parse(File.ReadAllText(file));
                Assert.That((string)saved["highlight"]["color"], Is.EqualTo("#1971c2"));
            }
            finally { File.Delete(file); }

            p.Highlight(null);
            Assert.That(p.Highlighted(), Is.Empty, "no tags clear the mark");
            Assert.That(later.CurrentHighlight, Is.Null);
        }

        [Test]
        public void TheSiteTheTerrainAndTheBudget()
        {
            var fs = Plant();
            var site = fs.Plant3D().Site;
            Assert.That(site.Catalog().Select(e => (string)e["kind"]), Is.SupersetOf(new[] { "workshop", "road", "concrete" }));
            var shop = site.Add("workshop", 40, 40, 90);
            var road = site.AddLine("road", 0, -30, 60, -30);
            var slab = site.AddArea("concrete", 30, 60, 50, 60, 50, 80, 30, 80);
            Assert.That(site.Objects().Select(b => b.Id), Is.EquivalentTo(new[] { shop, road, slab }));
            Assert.That(site.Objects().Single(b => b.Id == shop).Rot, Is.EqualTo(90));
            site.Place(shop, 45, 40, 0, 90);
            Assert.That(site.Objects().Single(b => b.Id == shop).X, Is.EqualTo(45000));
            var budget = site.Budget();
            Assert.That((double)budget["total"], Is.GreaterThan(0));
            Assert.That(site.RemoveInside(-5, -35, 65, -25), Is.EquivalentTo(new[] { road }), "the bulldozer takes the road");
            site.Remove(slab);
            Assert.That(site.Objects().Select(b => b.Id), Is.EquivalentTo(new[] { shop }));
            Assert.Throws<Plant3DException>(() => site.Add("no-such-kind", 0, 0));

            site.NewTerrain(-20, -20, 40, 40, 1).Raise(0, 0, 10, 3).Water(12, 12, 3).Apply();
            var t = site.Terrain();
            Assert.That(t, Is.Not.Null);
            Assert.That(t.Nx, Is.EqualTo(41));
            Assert.That(t.Water, Is.Not.Null);
            Assert.That(SiteCatalog.EarthworksVolume(t), Is.GreaterThan(100), "a 3 m hill of 10 m radius");
            Assert.That(site.EditTerrain().HeightAt(0, 0), Is.EqualTo(3).Within(0.01));
            Assert.That((double)site.Budget()["items"].Single(i => (string)i["cat"] == SiteCatalog.Earthworks)["cost"], Is.GreaterThan(0));
            site.ClearTerrain();
            Assert.That(site.Terrain(), Is.Null);
        }

        [Test]
        public void TheFieldOperatorsItemsAndOperations()
        {
            var fs = Plant();
            var field = fs.Plant3D().Field;
            string v1 = fs.Inner.GetFlowsheetSimulationObject("V-1").Name, fv2 = fs.Inner.GetFlowsheetSimulationObject("FV-2").Name;
            field.AddValve("XV-7", standsBy: "V-1", size: 80).ValveEffect("XV-7", "V-1", "OpeningPct", 0, 100);
            field.AddGauge("TI-7", "1", "PROP_MS_0", "C", 0, 100);
            field.AddArea("H2S at V-1", "h2s", "V-1", 5);
            field.AddAreaAt("Yard", "other", 30, 30, 8).AreaNeeds("Yard", "gloves", "ears");
            var items = field.Items();
            Assert.That(items.Valves.Single().Size, Is.EqualTo(80));
            Assert.That(items.Gauges.Single().Object, Is.EqualTo(fs.Inner.GetFlowsheetSimulationObject("1").Name));
            Assert.That(items.Areas.Single(a => a.Name == "H2S at V-1").Needs(), Is.EqualTo(new[] { "h2s" }));
            Assert.That(items.Areas.Single(a => a.Name == "Yard").Needs(), Is.EqualTo(new[] { "gloves", "ears" }));
            Assert.That(items.Areas.Single(a => a.Name == "Yard").Place, Is.EqualTo(new[] { 30000.0, 30000.0, 0.0 }));

            var before = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            DWSIM.GlobalSettings.Settings.FieldOperationHandler = null;
            try
            {
                field.Operate("XV-7", 40);
                Assert.That(((Valve)fs.Inner.SimulationObjects[v1]).OpeningPct, Is.EqualTo(40).Within(1e-9), "the field valve moves V-1");
                field.Operate("V-1", 70);
                Assert.That(((Valve)fs.Inner.SimulationObjects[v1]).OpeningPct, Is.EqualTo(70).Within(1e-9), "a manual valve");
                field.Operate("FV-2", 30);
                Assert.That(Convert.ToDouble(fs.Inner.SimulationObjects[fv2].GetDynamicProperty(FieldOperations.BypassOpening)), Is.EqualTo(30), "a control valve: its bypass");
                Assert.That((double)field.Readings()["fieldValves"]["XV-7"], Is.EqualTo(40));
                Assert.That(field.GaugeValue("TI-7"), Is.EqualTo(300 - 273.15).Within(1e-6));
                Assert.That(field.SurfaceTemperature("V-1"), Is.EqualTo(300 - 273.15).Within(1e-6));
                Assert.That(field.Touch("V-1"), Is.Null, "27 C is not hot");
                Assert.Throws<Plant3DException>(() => field.Operate("XV-7", 140));

                var taken = new List<string>();
                DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => { taken.Add(json); return true; };
                field.Read("TI-7", 27, "Ana").Radio("On my way.", "Ana").Ppe("Ana", "helmet", "gloves").Position(1, 2, "Ana");
                Assert.That(taken.Select(j => (string)JObject.Parse(j)["kind"]), Is.EqualTo(new[] { "read", "radio", "ppe", "position" }));
            }
            finally { DWSIM.GlobalSettings.Settings.FieldOperationHandler = before; }

            field.Remove("TI-7");
            Assert.That(field.Items().Gauges, Is.Empty);
            var port = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            port.Start();
            var free = ((System.Net.IPEndPoint)port.LocalEndpoint).Port;
            port.Stop();
            try
            {
                var status = field.StartStation("valve-42", free);
                Assert.That((bool)status["running"], Is.True);
                Assert.That((int)field.StationStatus()["port"], Is.EqualTo(free));
            }
            finally { field.StopStation(); }
            Assert.That((bool)field.StationStatus()["running"], Is.False);
            Assert.Throws<ArgumentException>(() => field.StartStation("ab"));
        }

        static MeshPart Box(string name, double[] min, double[] max)
        {
            var pos = new List<float>();
            var idx = new List<int>();
            Action<double[][]> face = q =>
            {
                var at = pos.Count / 3;
                foreach (var pt in q) pos.AddRange(pt.Select(x => (float)x));
                idx.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
            };
            double x0 = min[0], y0 = min[1], z0 = min[2], x1 = max[0], y1 = max[1], z1 = max[2];
            face(new[] { new[] { x0, y0, z0 }, new[] { x0, y1, z0 }, new[] { x1, y1, z0 }, new[] { x1, y0, z0 } });
            face(new[] { new[] { x0, y0, z1 }, new[] { x1, y0, z1 }, new[] { x1, y1, z1 }, new[] { x0, y1, z1 } });
            face(new[] { new[] { x0, y0, z0 }, new[] { x1, y0, z0 }, new[] { x1, y0, z1 }, new[] { x0, y0, z1 } });
            face(new[] { new[] { x0, y1, z0 }, new[] { x0, y1, z1 }, new[] { x1, y1, z1 }, new[] { x1, y1, z0 } });
            face(new[] { new[] { x0, y0, z0 }, new[] { x0, y0, z1 }, new[] { x0, y1, z1 }, new[] { x0, y1, z0 } });
            face(new[] { new[] { x1, y0, z0 }, new[] { x1, y1, z0 }, new[] { x1, y1, z1 }, new[] { x1, y0, z1 } });
            return new MeshPart { Name = name, Material = 0, Positions = pos.ToArray(), Indices = idx.ToArray() };
        }

        [Test]
        public void PropsAndThePlantModel()
        {
            var fs = Plant();
            var p = fs.Plant3D();
            p.Props.Folder = Path.Combine(_dir, "library");
            var shed = new ImportedModel { Format = "test", Up = UpAxis.Z, Units = ModelUnits.Meters };
            shed.Materials.Add(new ModelMaterial { Name = "wood", Color = new[] { 0.5f, 0.35f, 0.2f, 1f } });
            shed.Parts.Add(Box("shed", new[] { 0.0, 0, 0 }, new[] { 4.0, 3, 2.5 }));
            var shedFile = Path.Combine(_dir, "Garden shed.glb");
            GlbWriter.WriteParts(shed, shedFile);
            var prop = p.Props.Import(shedFile, cost: 2500);
            Assert.That(prop.Name, Is.EqualTo("Garden shed"));
            Assert.That(prop.H, Is.EqualTo(2.5).Within(0.01));
            Assert.That(p.Props.All().Select(x => x.Id), Is.EqualTo(new[] { prop.Id }));
            p.Props.Edit(prop.Id, height: 5);
            Assert.That(p.Props.Find(prop.Id).H, Is.EqualTo(5).Within(0.01));
            var placed = p.Site.Add(prop.Kind, 30, 30);
            Assert.That(p.Site.Objects().Single(b => b.Id == placed).Kind, Is.EqualTo(prop.Kind));
            Assert.That(p.Props.Remove(prop.Id), Is.True);

            // a plant model of two drums and a box
            var model = new ImportedModel { Format = "test", Up = UpAxis.Z, Units = ModelUnits.Meters };
            model.Materials.Add(new ModelMaterial { Name = "steel", Color = new[] { 0.6f, 0.6f, 0.62f, 1f } });
            model.Parts.Add(Box("D-1", new[] { 0.0, 0, 0 }, new[] { 2.0, 2, 4 }));
            model.Parts.Add(Box("D-2", new[] { 10.0, 0, 0 }, new[] { 12.0, 2, 4 }));
            var file = Path.Combine(_dir, "plant.glb");
            GlbWriter.WriteParts(model, file);
            var info = p.Model.Import(file);
            Assert.That(info, Is.Not.Null);
            Assert.That((string)info["name"], Is.EqualTo("plant.glb"));
            var groups = p.Model.Groups();
            Assert.That(groups["groups"].Count(), Is.GreaterThanOrEqualTo(2));
            var first = (string)groups["groups"][0]["id"];
            var after = p.Model.Role(first, "hidden");
            // the group the user changed becomes a group of the user's, with an id of its own
            Assert.That(after["groups"].Count(g => (string)g["role"] == "hidden"), Is.EqualTo(1));
            Assert.Throws<Plant3DException>(() => p.Model.Role(first, "no-such-role"));
            p.Model.Remove();
            Assert.That(p.Model.Info(), Is.Null);
        }
    }
}
