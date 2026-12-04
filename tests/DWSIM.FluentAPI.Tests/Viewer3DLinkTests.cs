using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// The link between a flowsheet and the DWSIM 3D window: the scene it builds, the changes it
    /// sends, the commands it carries out on the flowsheet, and the connection itself, with a test
    /// client in place of the window.
    /// </summary>
    [TestFixture]
    public class Viewer3DLinkTests
    {
        static Flowsheet PumpAndHeater()
        {
            var fs = Flowsheet.Create("3D link").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("1").At(300.Kelvin(), 101325.0.Pascal()).WithMassFlow(10.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3");
            fs.AddPump("P-1").ConnectFeed(feed, 0).ConnectProduct(s2, 0);
            fs.AddHeater("E-1").ConnectFeed(s2, 0).ConnectProduct(s3, 0);
            fs.AutoLayout();
            fs.Solve();
            return fs;
        }

        static string Id(Flowsheet fs, string tag) => fs.Inner.GetFlowsheetSimulationObject(tag).Name;

        static JObject Item(JObject scene, string id) => scene["items"].OfType<JObject>().SingleOrDefault(i => (string)i["id"] == id);

        static JObject Command(string type, object fields = null)
        {
            var m = fields == null ? new JObject() : JObject.FromObject(fields);
            m["type"] = type;
            return m;
        }

        [Test]
        public void AMovedHazardItemReachesWhoeverDrewIt()
        {
            // the window sends "hazard.move" when the user drags the movable item of a hazard message (a flare
            // stack); the link hands it to whoever drew the item, in m, on the flowsheet's UI thread
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            string Type(JObject a) => (string)a["type"];
            Assert.That(Type(link.Handle(Command(SceneProtocol.HazardMove, new { id = "flare:N:T", at = new[] { 1000.0, 2000.0, 0.0 } }))),
                Is.EqualTo(SceneProtocol.Error), "nothing in DWSIM listens yet");
            IFlowsheet gotFs = null;
            string gotId = null;
            double gotX = 0, gotY = 0;
            Action<IFlowsheet, string, double, double> handler = (f, id, x, y) => { gotFs = f; gotId = id; gotX = x; gotY = y; };
            FlowsheetLink.HazardMoved += handler;
            try
            {
                var answer = link.Handle(Command(SceneProtocol.HazardMove, new { id = "flare:N:T", at = new[] { 12500.0, -3000.0, 0.0 } }));
                Assert.That(Type(answer), Is.Not.EqualTo(SceneProtocol.Error), (string)answer["message"]);
                Assert.That(gotId, Is.EqualTo("flare:N:T"));
                Assert.That(gotFs, Is.SameAs(fs.Inner));
                Assert.That(gotX, Is.EqualTo(12.5).Within(1e-9), "mm become m");
                Assert.That(gotY, Is.EqualTo(-3.0).Within(1e-9));
                Assert.That(Type(link.Handle(Command(SceneProtocol.HazardMove, new { id = "flare:N:T", at = new object[] { "far", 0 } }))),
                    Is.EqualTo(SceneProtocol.Error), "a place must be a number");
                Assert.That(Type(link.Handle(Command(SceneProtocol.HazardMove, new { at = new[] { 0.0, 0.0 } }))), Is.EqualTo(SceneProtocol.Error), "an id is needed");
            }
            finally { FlowsheetLink.HazardMoved -= handler; }
        }

        [Test]
        public void TheSceneHoldsTheEquipmentAndTheLines()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            var scene = link.Scene;

            Assert.That(scene, Is.Not.Null);
            var pump = Item(scene, Id(fs, "P-1"));
            Assert.That(pump, Is.Not.Null, "the pump is an item");
            Assert.That((string)pump["tag"], Is.EqualTo("P-1"));
            Assert.That((string)pump["type"], Is.EqualTo("Pump"));
            Assert.That(pump["parts"], Is.Not.Empty);
            Assert.That(Item(scene, Id(fs, "E-1")), Is.Not.Null, "the heater is an item");
            Assert.That(Item(scene, Id(fs, "2")), Is.Null, "a stream is a line, not an item");

            var lineIds = scene["lines"].Select(l => (string)l["id"]).ToList();
            Assert.That(lineIds, Does.Contain(Id(fs, "2")), "the stream between the pump and the heater is a line");
        }

        [Test]
        public void NothingIsBuiltAgainWhenNothingChanged()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            var first = link.Scene;
            link.Sync();
            Assert.That(link.Scene, Is.SameAs(first));

            fs.Inner.GetFlowsheetSimulationObject("E-1").GraphicObject.X += 200;
            link.Sync();
            Assert.That(link.Scene, Is.Not.SameAs(first), "an icon moved on the canvas makes a new scene");
        }

        [Test]
        public void PlacingAnItemKeepsItInTheLayout()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            var pumpId = Id(fs, "P-1");

            var answer = link.Handle(Command(SceneProtocol.Place, new { id = pumpId, x = 50000.4, y = 20000, z = 0, rot = 95 }));
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);

            link.Sync();
            var pump = Item(link.Scene, pumpId);
            Assert.That(pump["o"].Select(v => (double)v), Is.EqualTo(new[] { 50000.0, 20000.0, 0.0 }));
            Assert.That((int)pump["rot"], Is.EqualTo(90), "turns are quarter turns");
            Assert.That((bool)pump["placed"], Is.True);
            Assert.That(PlantLayout.Load(fs.Inner).ContainsKey(pumpId), "the place is saved with the flowsheet");

            link.Handle(Command(SceneProtocol.LayoutReset, new { ids = new[] { pumpId } }));
            link.Sync();
            Assert.That((bool)Item(link.Scene, pumpId)["placed"], Is.False, "a reset item follows the drawing again");
        }

        static double[] SizeOf(JObject item, params string[] keys) => keys.Select(k => (double)item["size"][k]).ToArray();

        [Test]
        public void APlacedItemKeepsItsSizeUntilTheUserTakesItFromTheFlowsheet()
        {
            var fs = Flowsheet.Create("3D sizes").WithCompound("Water").WithCompound("Methane").WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("F").At(300.Kelvin(), 2e6.Pascal()).WithMassFlow(2.KgPerSecond()).WithComposition(c => { c.Mole("Water", 0.5); c.Mole("Methane", 0.5); });
            fs.AddSeparator("V-1").ConnectFeed(feed, 0).ConnectProduct(fs.AddMaterialStream("G"), 0).ConnectProduct(fs.AddMaterialStream("L"), 1);
            fs.AutoLayout();
            fs.Solve();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            var id = Id(fs, "V-1");
            var size = Item(link.Scene, id)["size"] as JObject;
            Assert.That(size, Is.Not.Null, "a separator can be sized");
            Assert.That((string)size["kind"], Is.EqualTo("v"));
            Assert.That((bool)size["kept"], Is.False, "an item not placed yet follows its unit operation");
            var natural = SizeOf(Item(link.Scene, id), "l", "w", "h");

            // placing it keeps the size it has: the flowsheet no longer changes it
            Assert.That((string)link.Handle(Command(SceneProtocol.Place, new { id, x = 10000, y = 0, z = 0, rot = 0 }))["type"], Is.EqualTo(SceneProtocol.Ack));
            Assert.That(PlantSizes.Load(fs.Inner).ContainsKey(id), "the size is kept with the simulation");
            var vessel = (DWSIM.UnitOperations.UnitOperations.Vessel)fs.Inner.SimulationObjects[id];
            vessel.Dimensions[0].Value = 3000;
            vessel.Dimensions[0].IsUserDefined = true;
            vessel.Dimensions[1].Value = 9;
            vessel.Dimensions[1].IsUserDefined = true;
            link.Sync();
            Assert.That(SizeOf(Item(link.Scene, id), "l", "w", "h"), Is.EqualTo(natural), "a placed item keeps its size when the flowsheet changes");
            Assert.That(SizeOf(Item(link.Scene, id), "l0"), Is.EqualTo(new[] { 3000.0 }), "the unit operation's size is still sent");

            // the user sizes it in the window: 2.4 m across, 7 m tall
            var answer = link.Handle(Command(SceneProtocol.Size, new { items = new[] { new { id, l = 2400.0, w = 2400.0, h = 7000.0 } } }));
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);
            link.Sync();
            var item = Item(link.Scene, id);
            Assert.That(SizeOf(item, "l", "w", "h"), Is.EqualTo(new[] { 2400.0, 2400.0, 7000.0 }));
            Assert.That((bool)item["size"]["kept"], Is.True);

            Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(3000), "an item placed in the window does not write back to its unit operation");

            // the size is undone with the window's undo
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That(SizeOf(Item(link.Scene, id), "l", "w", "h"), Is.EqualTo(natural));
            link.Handle(Command(SceneProtocol.Redo));

            // taking it from the flowsheet: the vessel's 3 m now
            answer = link.Handle(Command(SceneProtocol.Size, new { items = new[] { new { id, flowsheet = true } } }));
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);
            link.Sync();
            Assert.That(SizeOf(Item(link.Scene, id), "l", "w"), Is.EqualTo(new[] { 3000.0, 3000.0 }));
            Assert.That((bool)Item(link.Scene, id)["size"]["kept"], Is.True, "the size taken from the flowsheet is kept again");

            // the place follows the drawing again, and the size stays
            link.Handle(Command(SceneProtocol.LayoutReset, new { ids = new[] { id } }));
            link.Sync();
            Assert.That(SizeOf(Item(link.Scene, id), "l"), Is.EqualTo(new[] { 3000.0 }));

            Assert.That((string)link.Handle(Command(SceneProtocol.Size, new { items = new[] { new { id, l = 10.0, w = 2400.0, h = 7000.0 } } }))["type"],
                Is.EqualTo(SceneProtocol.Error), "a size below 0.1 m is refused");
        }

        [Test]
        public void AVesselAddedInTheWindowTakesTheSizeGivenThere()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            var added = link.Handle(Command(SceneProtocol.Add, new { objectType = "Vessel", tag = "V-9", x = 30000, y = 0 }));
            var id = (string)added["id"];
            Assert.That(id, Is.Not.Null, (string)added["message"]);
            Assert.That(PlantSizes.Load(fs.Inner)[id].From3D, Is.True);
            var answer = link.Handle(Command(SceneProtocol.Size, new { items = new[] { new { id, l = 1800.0, w = 1800.0, h = 9000.0 } } }));
            Assert.That((string)answer["type"], Is.EqualTo(SceneProtocol.Ack), (string)answer["message"]);
            var vessel = (DWSIM.UnitOperations.UnitOperations.Vessel)fs.Inner.SimulationObjects[id];
            Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(1800).Within(1), "the diameter, mm");
            Assert.That(vessel.Dimensions[1].Value, Is.GreaterThan(4).And.LessThan(9), "the shell length, m (the skirt is below it)");
            Assert.That(vessel.Dimensions[0].IsUserDefined && vessel.Dimensions[1].IsUserDefined, Is.True);
        }

        [Test]
        public void AVesselKeepsTheDimensionsTheUserEntered()
        {
            var fs = Flowsheet.Create("vessel dims").WithCompound("Water").WithCompound("Methane").WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("F").At(300.Kelvin(), 2e6.Pascal()).WithMassFlow(2.KgPerSecond()).WithComposition(c => { c.Mole("Water", 0.5); c.Mole("Methane", 0.5); });
            fs.AddSeparator("V-1").ConnectFeed(feed, 0).ConnectProduct(fs.AddMaterialStream("G"), 0).ConnectProduct(fs.AddMaterialStream("L"), 1);
            var vessel = (DWSIM.UnitOperations.UnitOperations.Vessel)fs.Inner.GetFlowsheetSimulationObject("V-1");
            vessel.Dimensions[0].Value = 1500;
            vessel.Dimensions[0].IsUserDefined = true;
            vessel.Dimensions[1].Value = 5;
            vessel.Dimensions[1].IsUserDefined = true;
            fs.Solve();
            Assert.That(vessel.Calculated, Is.True, vessel.ErrorMessage);
            Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(1500));
            Assert.That(vessel.Dimensions[1].Value, Is.EqualTo(5));

            // the sizing replaces them only where the user has not set them
            vessel.SizeVertical();
            vessel.Dimensions[1].IsUserDefined = false;
            vessel.UpdateDimensionsList();
            Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(1500));
            Assert.That(vessel.Dimensions[1].Value, Is.Not.EqualTo(5).And.GreaterThan(0));
        }

        [Test]
        public void MovesInTheWindowUndoAsOneStepEach()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            var p = Id(fs, "P-1");
            var e = Id(fs, "E-1");
            string Type(JObject a) => (string)a["type"];

            var batch = new JObject
            {
                ["type"] = SceneProtocol.Place,
                ["items"] = new JArray(
                    new JObject { ["id"] = p, ["x"] = 1000, ["y"] = 0, ["z"] = 0, ["rot"] = 0 },
                    new JObject { ["id"] = e, ["x"] = 5000, ["y"] = 0, ["z"] = 2500, ["rot"] = 270 })
            };
            Assert.That(Type(link.Handle(batch)), Is.EqualTo(SceneProtocol.Ack));
            var layout = PlantLayout.Load(fs.Inner);
            Assert.That(layout[e].Z, Is.EqualTo(2500), "the elevation is kept");
            Assert.That(layout[e].Rot, Is.EqualTo(270));

            link.Handle(Command(SceneProtocol.Place, new { id = p, x = 3000, y = 0, z = 0, rot = 0 }));
            Assert.That(PlantLayout.Load(fs.Inner)[p].X, Is.EqualTo(3000));

            Assert.That(Type(link.Handle(Command(SceneProtocol.Undo))), Is.EqualTo(SceneProtocol.Ack));
            Assert.That(PlantLayout.Load(fs.Inner)[p].X, Is.EqualTo(1000), "undo takes back the last move");
            link.Handle(Command(SceneProtocol.Undo));
            Assert.That(PlantLayout.Load(fs.Inner), Is.Empty, "the two items of the batch go back together");
            Assert.That(Type(link.Handle(Command(SceneProtocol.Undo))), Is.EqualTo(SceneProtocol.Error), "nothing is left to undo");

            link.Handle(Command(SceneProtocol.Redo));
            Assert.That(PlantLayout.Load(fs.Inner).Count, Is.EqualTo(2));
            link.Handle(Command(SceneProtocol.Redo));
            Assert.That(PlantLayout.Load(fs.Inner)[p].X, Is.EqualTo(3000));

            link.Handle(Command(SceneProtocol.Undo));
            link.Handle(Command(SceneProtocol.Place, new { id = p, x = 7000, y = 0, z = 0, rot = 0 }));
            Assert.That(Type(link.Handle(Command(SceneProtocol.Redo))), Is.EqualTo(SceneProtocol.Error), "a new move ends what could be redone");

            Assert.That(Type(link.Handle(Command(SceneProtocol.Place, new { id = p, x = 0, y = 0, z = 900000, rot = 0 }))), Is.EqualTo(SceneProtocol.Error), "an elevation of 900 m is refused");
            Assert.That(Type(link.Handle(Command(SceneProtocol.Place, new { id = p, x = "far", y = 0 }))), Is.EqualTo(SceneProtocol.Error), "a place must be a number");
            Assert.That(PlantLayout.Load(fs.Inner)[p].X, Is.EqualTo(7000), "a refused move changes nothing");
        }

        [Test]
        public void TheWindowCanAddConnectRenameAndDelete()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();

            var added = link.Handle(Command(SceneProtocol.Add, new { objectType = "Cooler", tag = "C-1", x = 30000, y = 0 }));
            Assert.That((string)added["type"], Is.EqualTo(SceneProtocol.Added), (string)added["message"]);
            var coolerId = (string)added["id"];
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(coolerId));
            Assert.That(fs.Inner.GraphicObjects[coolerId].Tag, Is.EqualTo("C-1"));

            var heaterId = Id(fs, "E-1");
            var outletId = Id(fs, "3");
            link.Handle(Command(SceneProtocol.Disconnect, new { from = heaterId, to = outletId }));
            var joined = link.Handle(Command(SceneProtocol.Connect, new { from = heaterId, to = coolerId }));
            Assert.That((string)joined["type"], Is.EqualTo(SceneProtocol.Added), (string)joined["message"]);
            var streamId = (string)joined["id"];
            var stream = fs.Inner.GraphicObjects[streamId];
            Assert.That(stream.InputConnectors[0].AttachedConnector.AttachedFrom.Name, Is.EqualTo(heaterId));
            Assert.That(stream.OutputConnectors[0].AttachedConnector.AttachedTo.Name, Is.EqualTo(coolerId));

            link.Sync();
            Assert.That(Item(link.Scene, coolerId), Is.Not.Null);
            Assert.That((bool)Item(link.Scene, coolerId)["placed"], Is.True, "an object added in 3D keeps the place it was dropped at");

            var renamed = link.Handle(Command(SceneProtocol.Rename, new { id = coolerId, tag = "C-101" }));
            Assert.That((string)renamed["type"], Is.EqualTo(SceneProtocol.Ack), (string)renamed["message"]);
            var taken = link.Handle(Command(SceneProtocol.Rename, new { id = coolerId, tag = "P-1" }));
            Assert.That((string)taken["type"], Is.EqualTo(SceneProtocol.Error), "two objects cannot share a tag");

            link.Sync();
            Assert.That((string)Item(link.Scene, coolerId)["tag"], Is.EqualTo("C-101"));

            var deleted = link.Handle(Command(SceneProtocol.Delete, new { ids = new[] { coolerId } }));
            Assert.That((string)deleted["type"], Is.EqualTo(SceneProtocol.Ack), (string)deleted["message"]);
            link.Sync();
            Assert.That(Item(link.Scene, coolerId), Is.Null);
            Assert.That(PlantLayout.Load(fs.Inner).ContainsKey(coolerId), Is.False, "a deleted object leaves the layout");
        }

        [Test]
        public void BuildingInTheWindowUndoesStepByStep()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            string Type(JObject a) => (string)a["type"];

            var added = link.Handle(Command(SceneProtocol.Add, new { objectType = "Cooler", tag = "C-1", x = 30000, y = 0 }));
            var cooler = (string)added["id"];
            var product = link.Handle(Command(SceneProtocol.Connect, new { from = cooler }));
            Assert.That(Type(product), Is.EqualTo(SceneProtocol.Added), (string)product["message"]);
            var feed = link.Handle(Command(SceneProtocol.Connect, new { to = cooler }));
            Assert.That(Type(feed), Is.EqualTo(SceneProtocol.Added), (string)feed["message"]);
            var go = fs.Inner.GraphicObjects[cooler];
            Assert.That(go.InputConnectors[0].IsAttached && go.OutputConnectors[0].IsAttached, "a feed on the inlet and a product on the outlet");
            Assert.That(Type(link.Handle(Command(SceneProtocol.Connect, new { to = cooler }))), Is.EqualTo(SceneProtocol.Error), "the inlet is taken now");

            link.Sync();
            var ports = Item(link.Scene, cooler)["ports"].Where(p => !((string)p["k"]).StartsWith("e")).ToList();
            Assert.That(ports.Select(p => (string)p["k"]), Is.EquivalentTo(new[] { "in", "out" }), "one material inlet and one outlet");
            Assert.That(ports.All(p => (bool)p["used"]), "both material nozzles carry a stream");
            Assert.That(link.Scene["lines"].Select(l => (string)l["id"]), Does.Contain((string)feed["id"]), "the feed is a line to the battery limit");

            link.Handle(Command(SceneProtocol.Undo));
            link.Handle(Command(SceneProtocol.Undo));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey((string)feed["id"]), Is.False, "undo takes the feed back");
            Assert.That(fs.Inner.SimulationObjects.ContainsKey((string)product["id"]), Is.False, "and then the product");
            Assert.That(fs.Inner.GraphicObjects[cooler].OutputConnectors[0].IsAttached, Is.False);
            link.Handle(Command(SceneProtocol.Undo));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(cooler), Is.False, "and then the cooler");
            Assert.That(PlantLayout.Load(fs.Inner).ContainsKey(cooler), Is.False, "with its place");
            link.Handle(Command(SceneProtocol.Redo));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(cooler), Is.True, "redo brings the cooler back");

            var pump = Id(fs, "P-1");
            var feedOfPump = Id(fs, "1");
            Assert.That(Type(link.Handle(Command(SceneProtocol.Delete, new { ids = new[] { pump } }))), Is.EqualTo(SceneProtocol.Ack));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(pump), Is.False);
            link.Handle(Command(SceneProtocol.Undo));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(pump), Is.True, "undo brings a deleted pump back");
            Assert.That(fs.Inner.GraphicObjects[pump].InputConnectors[0].AttachedConnector?.AttachedFrom?.Name, Is.EqualTo(feedOfPump), "with its connections");

            var heater = Id(fs, "E-1");
            link.Handle(Command(SceneProtocol.Rename, new { id = heater, tag = "E-101" }));
            Assert.That(fs.Inner.GraphicObjects[heater].Tag, Is.EqualTo("E-101"));
            link.Handle(Command(SceneProtocol.Undo));
            Assert.That(fs.Inner.GraphicObjects[heater].Tag, Is.EqualTo("E-1"), "undo takes a new tag back");
        }

        [Test]
        public void EnergyStreamsJoinEnergyNozzles()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            string Type(JObject a) => (string)a["type"];
            var heater = Id(fs, "E-1");
            var pump = Id(fs, "P-1");

            var duty = link.Handle(Command(SceneProtocol.Connect, new { to = heater, energy = true }));
            Assert.That(Type(duty), Is.EqualTo(SceneProtocol.Added), (string)duty["message"]);
            var es = fs.Inner.GraphicObjects[(string)duty["id"]];
            Assert.That(es.ObjectType, Is.EqualTo(DWSIM.Interfaces.Enums.GraphicObjects.ObjectType.EnergyStream));
            Assert.That(es.OutputConnectors[0].AttachedConnector.AttachedTo.Name, Is.EqualTo(heater), "the duty feeds the heater");

            // a cooler's duty (its energy connector) to the pump's energy inlet
            var cooler = (string)link.Handle(Command(SceneProtocol.Add, new { objectType = "Cooler", x = 30000, y = 0 }))["id"];
            var work = link.Handle(Command(SceneProtocol.Connect, new { from = cooler, fromPort = -1, to = pump, energy = true }));
            Assert.That(Type(work), Is.EqualTo(SceneProtocol.Added), (string)work["message"]);

            link.Sync();
            var bolt = Item(link.Scene, (string)work["id"]);
            Assert.That(bolt, Is.Not.Null, "an energy stream is an item of the scene");
            Assert.That((bool)bolt["energy"], Is.True);
            Assert.That(bolt["links"].Count(), Is.EqualTo(2), "linked to both nozzles");
            Assert.That(Item(link.Scene, (string)duty["id"])["links"].Count(), Is.EqualTo(1), "a duty from the battery limit has one link");
            var heaterPorts = Item(link.Scene, heater)["ports"];
            Assert.That(heaterPorts.Any(p => (string)p["k"] == "ein" && (bool)p["used"]), "the heater shows its energy inlet in use");
            Assert.That(Item(link.Scene, cooler)["ports"].Any(p => (string)p["k"] == "eout" && (int)p["i"] == -1), "the cooler's energy connector is an energy outlet");

            Assert.That(Type(link.Handle(Command(SceneProtocol.Connect, new { from = pump, fromPort = -1, energy = true }))), Is.EqualTo(SceneProtocol.Error), "a pump gives no energy");
            link.Handle(Command(SceneProtocol.Undo));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey((string)work["id"]), Is.False, "undo takes the energy stream back");
        }

        [Test]
        public void LogicalBlocksAndControllersAreBadges()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            var adjust = (string)link.Handle(Command(SceneProtocol.Add, new { objectType = "OT_Adjust", x = 0, y = 5000 }))["id"];
            var pid = (string)link.Handle(Command(SceneProtocol.Add, new { objectType = "Controller_PID", x = 4000, y = 5000 }))["id"];
            link.Sync();
            var a = Item(link.Scene, adjust);
            var c = Item(link.Scene, pid);
            Assert.That((bool)a["badge"] && (bool)c["badge"], Is.True);
            Assert.That((double)a["o"][2], Is.EqualTo(SceneBuilder.BadgeHeight), "a logical block floats");
            Assert.That((double)c["o"][2], Is.EqualTo(0), "a controller stands on the ground");
            Assert.That(link.PaletteWithExtensions().Select(e => (string)e["objectType"]), Does.Contain("Controller_PID"));
        }

        [Test]
        public void ThePaletteCarriesTheIconsAndDescriptionsOfThe2DPalette()
        {
            var palette = Palette.ToJson();
            var operations = palette.Where(e => !((string)e["objectType"]).StartsWith(SiteLayout.Prefix)).ToList();
            var missing = operations.Where(e => e["icon"] == null).Select(e => (string)e["name"]).ToList();
            Assert.That(missing, Is.Empty, "every unit operation and logical block has an icon");
            foreach (var e in operations)
            {
                using (var bitmap = SkiaSharp.SKBitmap.Decode(Convert.FromBase64String((string)e["icon"])))
                {
                    Assert.That(bitmap, Is.Not.Null, (string)e["name"]);
                    Assert.That(bitmap.Width == Palette.IconSize && bitmap.Height == Palette.IconSize, Is.True, (string)e["name"]);
                }
            }
            var pump = operations.First(e => (string)e["objectType"] == "Pump");
            Assert.That((string)pump["tip"], Is.Not.Empty, "the tooltip of the 2D palette");
            var size = palette.ToString(Newtonsoft.Json.Formatting.None).Length;
            TestContext.Progress.WriteLine("palette with icons: " + size + " characters");
            Assert.That(size, Is.LessThan(400000), "the icons are scaled down before they are sent");
        }

        [Test]
        public void TheWindowAsksForEditorsAndExtensionOperations()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            var pump = Id(fs, "P-1");
            Assert.That((string)link.Handle(Command(SceneProtocol.Edit, new { id = pump }))["type"], Is.EqualTo(SceneProtocol.Error), "without an editor host there is nothing to open");
            string asked = null;
            link.EditHandler = id => { asked = id; return true; };
            Assert.That((string)link.Handle(Command(SceneProtocol.Edit, new { id = pump }))["type"], Is.EqualTo(SceneProtocol.Ack));
            Assert.That(asked, Is.EqualTo(pump));
            Assert.That((string)link.Handle(Command(SceneProtocol.Edit, new { id = "nope" }))["type"], Is.EqualTo(SceneProtocol.Error));

            var extensions = link.PaletteWithExtensions().Where(e => e["external"] != null).ToList();
            TestContext.Progress.WriteLine("extension unit operations in the palette: " + extensions.Count);
            Assume.That(extensions, Is.Not.Empty, "this host loaded no extension unit operations");
            var key = (string)extensions[0]["external"];
            var added = link.Handle(new JObject { ["type"] = SceneProtocol.Add, ["objectType"] = "External", ["external"] = key, ["x"] = 20000, ["y"] = 0 });
            Assert.That((string)added["type"], Is.EqualTo(SceneProtocol.Added), (string)added["message"]);
            Assert.That(fs.Inner.GraphicObjects[(string)added["id"]].ObjectType, Is.EqualTo(DWSIM.Interfaces.Enums.GraphicObjects.ObjectType.External));
        }

        [Test]
        public void ASteadyStatePumpTurnsOnlyWithPower()
        {
            var fs = PumpAndHeater();
            var pump = (DWSIM.UnitOperations.UnitOperations.Pump)fs.Inner.GetFlowsheetSimulationObject("P-1");
            pump.CalcMode = DWSIM.UnitOperations.UnitOperations.Pump.CalculationMode.Delta_P;
            pump.DeltaP = 5e5;
            fs.Solve();
            var scene = SceneBuilder.Build(fs.Inner);
            Assert.That((bool)SceneBuilder.Values(fs.Inner, scene)["items"][pump.Name]["dyn"]["on"], Is.True, "a pump with power runs");
            pump.DeltaP = 0.0;
            fs.Solve();
            Assert.That((bool)SceneBuilder.Values(fs.Inner, scene)["items"][pump.Name]["dyn"]["on"], Is.False, "the default speed of the dynamic model doesn't make a pump without power run");
        }

        [Test]
        public void ADynamicRunSendsValuesWithoutGeometry()
        {
            var fs = PumpAndHeater();
            // a pump with head: it runs before the dynamic run and during it
            var pump = (DWSIM.UnitOperations.UnitOperations.Pump)fs.Inner.GetFlowsheetSimulationObject("P-1");
            pump.CalcMode = DWSIM.UnitOperations.UnitOperations.Pump.CalculationMode.Delta_P;
            pump.DeltaP = 5e5;
            fs.Solve();
            var link = new FlowsheetLink(fs.Inner);
            var sent = new System.Collections.Generic.List<JObject>();
            link.MessageSent += m => sent.Add(m);
            link.Sync();
            Assert.That(sent.Select(m => (string)m["type"]).Where(t => t != SceneProtocol.Select).ToArray(), Is.EqualTo(new[] { SceneProtocol.SceneFull, SceneProtocol.Values }), "the scene, then its values");
            var first = sent.First(m => (string)m["type"] == SceneProtocol.Values);
            Assert.That(first["t"]?["wall"], Is.Not.Null, "values carry the time");
            Assert.That(first["items"][Id(fs, "P-1")]?["props"], Is.Not.Null, "the pump's operating data come along");
            Assert.That(first["items"][Id(fs, "P-1")]?["dyn"]?["on"], Is.Not.Null, "the window learns whether the pump runs");

            fs.Inner.DynamicMode = true;
            sent.Clear();
            var feed = (DWSIM.Interfaces.IMaterialStream)fs.Inner.GetFlowsheetSimulationObject("1");
            ((dynamic)feed).Phases[0].Properties.temperature = 330.0;
            link.Sync();
            Assert.That(sent.Select(m => (string)m["type"]).ToArray(), Is.EqualTo(new[] { SceneProtocol.Values }), "in dynamics a new result sends values only");
            var line = sent[0]["lines"][Id(fs, "1")];
            Assert.That(line, Is.Not.Null);
            Assert.That((string)line["props"]["Temperature (C)"], Does.StartWith("56.9"), "330 K is 56.9 C");
            Assert.That(sent[0]["items"][Id(fs, "P-1")], Is.Null, "the pump's values did not change, so they don't go again");

            // what the window was sent is recorded for its trends
            var trend = link.Handle(Command(SceneProtocol.TrendGet, new { id = Id(fs, "1") }));
            Assert.That((string)trend["type"], Is.EqualTo(SceneProtocol.Trend));
            Assert.That(trend["series"]?["Temperature (C)"] as JArray, Has.Count.EqualTo(2), "two values of the feed temperature");

            sent.Clear();
            link.Sync();
            Assert.That(sent, Is.Empty, "nothing changed, nothing is sent");

            fs.Inner.GetFlowsheetSimulationObject("E-1").GraphicObject.X += 300;
            link.Sync();
            Assert.That(sent.Select(m => (string)m["type"]), Does.Contain(SceneProtocol.SceneDelta), "a move still changes the geometry");
        }

        [Test]
        public void FiredHeatersAndFlaresHaveTheirStyle()
        {
            var fs = PumpAndHeater();
            var heater = (DWSIM.UnitOperations.UnitOperations.Heater)fs.Inner.GetFlowsheetSimulationObject("E-1");
            heater.DeltaQ = 8000;
            var scene = SceneBuilder.Build(fs.Inner);
            Assert.That((string)Item(scene, heater.Name)["style"], Is.EqualTo("fired"), "a heater of 8 MW is a fired heater");
            Assert.That((string)Item(scene, Id(fs, "P-1"))["style"], Is.Null, "a pump has no effect");
        }

        [Test]
        public void EachLineCarriesItsPhasesAndTheirVelocities()
        {
            // water boiled part of the way in the heater: the feed is liquid, the product is
            // vapor and liquid, and the vapor slips past the liquid
            var fs = PumpAndHeater();
            var heater = (DWSIM.UnitOperations.UnitOperations.Heater)fs.Inner.GetFlowsheetSimulationObject("E-1");
            heater.DeltaQ = 9000;
            fs.Solve();
            var product = (IMaterialStream)fs.Inner.GetFlowsheetSimulationObject("3");
            var vf = product.Phases[2].Properties.molarfraction.GetValueOrDefault();
            Assert.That(vf, Is.GreaterThan(0.05).And.LessThan(0.95), "the product boils part of the way");

            var scene = SceneBuilder.Build(fs.Inner);
            JObject Line(string tag) => scene["lines"].OfType<JObject>().Single(l => (string)l["id"] == Id(fs, tag));
            double[] Numbers(JToken t) => t.Select(x => (double)x).ToArray();

            var feed = Line("1");
            Assert.That(Numbers(feed["pf"]), Is.EqualTo(new[] { 0.0, 1.0, 0.0, 0.0 }), "the feed is all liquid");
            Assert.That(Numbers(feed["pv"])[1], Is.EqualTo((double)feed["v"]).Within(0.002), "a single phase moves at the mean velocity");

            var mixed = Line("3");
            var f = Numbers(mixed["pf"]);
            var v = Numbers(mixed["pv"]);
            Assert.That(f[0] + f[1], Is.EqualTo(1.0).Within(1e-3), "gas and liquid fill the section");
            Assert.That(f[0], Is.GreaterThan(0).And.LessThan(1));
            Assert.That(v[0], Is.GreaterThan(v[1]), "the gas moves faster than the liquid");
            var qg = product.Phases[2].Properties.volumetric_flow.GetValueOrDefault();
            var ql = product.Phases[3].Properties.volumetric_flow.GetValueOrDefault();
            Assert.That(f[0], Is.LessThan(qg / (qg + ql)), "with slip the gas takes less of the section than its share of the flow");
            Assert.That((string)mixed["props"]["Phases"], Is.EqualTo("vapor + liquid"));

            // the dynamic values carry the phases too
            var values = SceneBuilder.Values(fs.Inner, scene);
            Assert.That(Numbers(values["lines"][Id(fs, "3")]["pf"]), Is.EqualTo(f));
        }

        [Test]
        public void TheFlybyFollowsTheProcess()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            // a cooler after the heater, fed by its product
            var added = (string)link.Handle(Command(SceneProtocol.Add, new { objectType = "Cooler", tag = "C-1", x = 40000, y = 0 }))["id"];
            link.Handle(Command(SceneProtocol.Connect, new { from = Id(fs, "3"), to = added }));
            Assert.That(ProcessOrder.Of(fs.Inner).Select(id => fs.Inner.SimulationObjects[id].GraphicObject.Tag), Is.EqualTo(new[] { "P-1", "E-1", "C-1" }), "from the feed to the product");
            link.Sync();
            var plan = link.Handle(Command(SceneProtocol.Flyby));
            Assert.That((string)plan["type"], Is.EqualTo(SceneProtocol.FlybyPlan));
            Assert.That(plan["ids"].Select(t => (string)t), Is.EqualTo(new[] { Id(fs, "P-1"), Id(fs, "E-1"), added }));
            Assert.That(FlybyRecorder.Width, Is.EqualTo(1920));
        }

        [Test]
        public void AControlRoomIsABuildingOfTheSite()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            string Type(JObject a) => (string)a["type"];
            Assert.That(link.PaletteWithExtensions().Select(e => (string)e["objectType"]), Does.Contain("site:controlroom"));

            var added = link.Handle(Command(SceneProtocol.Add, new { objectType = "site:controlroom", x = -20000, y = -15000 }));
            Assert.That(Type(added), Is.EqualTo(SceneProtocol.Added), (string)added["message"]);
            var id = (string)added["id"];
            Assert.That(id, Is.EqualTo("site:controlroom:1"));
            link.Sync();
            var room = Item(link.Scene, id);
            Assert.That((string)room["site"], Is.EqualTo("controlroom"));
            Assert.That(room["o"].Select(v => (double)v), Is.EqualTo(new[] { -20000.0, -15000.0, 0.0 }));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(id), Is.False, "no object of the simulation");

            Assert.That(Type(link.Handle(Command(SceneProtocol.Place, new { id, x = -25000, y = -15000, z = 0, rot = 90 }))), Is.EqualTo(SceneProtocol.Ack));
            link.Sync();
            Assert.That((int)Item(link.Scene, id)["rot"], Is.EqualTo(90));
            Assert.That(PlantLayout.Load(fs.Inner).ContainsKey(id), Is.False, "the equipment layout SolidCraft reads stays clean");
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That((double)Item(link.Scene, id)["o"][0], Is.EqualTo(-20000.0), "undo puts it back");

            Assert.That(Type(link.Handle(Command(SceneProtocol.Edit, new { id }))), Is.EqualTo(SceneProtocol.Error), "no editor for a building");
            Assert.That(Type(link.Handle(Command(SceneProtocol.Delete, new { ids = new[] { id } }))), Is.EqualTo(SceneProtocol.Ack));
            link.Sync();
            Assert.That(Item(link.Scene, id), Is.Null);
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That(Item(link.Scene, id), Is.Not.Null, "undo brings a deleted building back");
        }

        static double[][] Points(JObject item) => item["points"].Select(p => new[] { (double)p[0], (double)p[1] }).ToArray();

        [Test]
        public void SiteObjectsOfEveryShapeAreBuiltMovedAndUndone()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            string Type(JObject a) => (string)a["type"];
            var catalog = SiteCatalog.ToJson();
            Assert.That(catalog.Select(e => (string)e["cat"]).Distinct(), Is.EquivalentTo(SiteCatalog.Categories));
            Assert.That((string)catalog.Single(e => (string)e["kind"] == "road")["shape"], Is.EqualTo("line"));

            var tree = link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "tree", x = -30000, y = -20000, rot = 45 }));
            Assert.That(Type(tree), Is.EqualTo(SceneProtocol.Added), (string)tree["message"]);
            Assert.That((string)tree["id"], Is.EqualTo("site:tree:1"));
            var road = link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "road", points = new[] { new[] { -40000, -30000 }, new[] { 0, -30000 }, new[] { 0, -10000 } } }));
            Assert.That(Type(road), Is.EqualTo(SceneProtocol.Added), (string)road["message"]);
            var gravel = link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "gravel", points = new[] { new[] { 0, 0 }, new[] { 10000, 0 }, new[] { 10000, 5000 }, new[] { 0, 5000 }, new[] { 0, 0 } } }));
            Assert.That(Type(gravel), Is.EqualTo(SceneProtocol.Added), (string)gravel["message"]);
            link.Sync();

            var t = Item(link.Scene, "site:tree:1");
            Assert.That((string)t["shape"], Is.EqualTo("point"));
            Assert.That((string)t["cat"], Is.EqualTo(SiteCatalog.Nature));
            Assert.That((int)t["rot"], Is.EqualTo(45), "site objects turn by any angle");
            Assert.That(Points(Item(link.Scene, "site:road:1")), Is.EqualTo(new[] { new[] { -40000.0, -30000.0 }, new[] { 0.0, -30000.0 }, new[] { 0.0, -10000.0 } }));
            Assert.That(Points(Item(link.Scene, "site:gravel:1")).Length, Is.EqualTo(4), "the closing point is dropped");
            Assert.That((bool)link.Scene["site"]["adopted"], Is.False);

            // a batch is one step: one undo takes both hydrants away
            var two = link.Handle(Command(SceneProtocol.SiteAdd, new { items = new[] { new { kind = "hydrant", x = 5000, y = -5000 }, new { kind = "hydrant", x = 9000, y = -5000 } } }));
            Assert.That(two["ids"].Select(i => (string)i), Is.EqualTo(new[] { "site:hydrant:1", "site:hydrant:2" }));
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That(Item(link.Scene, "site:hydrant:1"), Is.Null);
            Assert.That(Item(link.Scene, "site:hydrant:2"), Is.Null);

            // a road moves and turns with all its points, about its first one
            Assert.That(Type(link.Handle(Command(SceneProtocol.Place, new { id = "site:road:1", x = -35000, y = -30000, z = 0, rot = 90 }))), Is.EqualTo(SceneProtocol.Ack));
            link.Sync();
            var moved = Points(Item(link.Scene, "site:road:1"));
            Assert.That(moved[0], Is.EqualTo(new[] { -35000.0, -30000.0 }));
            Assert.That(moved[1], Is.EqualTo(new[] { -35000.0, 10000.0 }));
            Assert.That(moved[2], Is.EqualTo(new[] { -55000.0, 10000.0 }));
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That(Points(Item(link.Scene, "site:road:1"))[1], Is.EqualTo(new[] { 0.0, -30000.0 }));
            Assert.That(PlantLayout.Load(fs.Inner).Keys.Any(SiteLayout.IsSite), Is.False, "the equipment layout stays clean");

            // the budget: a tree, 40 + 20 m of road and 50 m2 of gravel
            var budget = link.Scene["site"]["budget"];
            Assert.That((double)budget["total"], Is.EqualTo(250 + 60 * 450 + 50 * 18).Within(1));
            Assert.That(budget["items"].Select(c => (string)c["cat"]), Is.EqualTo(new[] { SiteCatalog.Roads, SiteCatalog.Nature }), "in the order of the bar");
            Assert.That((double)budget["items"][0]["cost"], Is.EqualTo(60 * 450 + 50 * 18).Within(1));
            Assert.That((int)budget["items"][1]["count"], Is.EqualTo(1));
            Assert.That(SiteCatalog.CostOf(new SiteLayout.Building { Kind = "tree", Scale = 2 }), Is.EqualTo(1000), "twice as big covers four times the ground");
            // the summary the TEA and the LCA read: 60 m of road is 102 t of asphalt
            var summary = Newtonsoft.Json.Linq.JObject.Parse((string)((System.Collections.Generic.IDictionary<string, object>)fs.Inner.ExtraProperties)[SiteLayout.SummaryKey]);
            Assert.That((double)summary["costs"][SiteCatalog.Roads], Is.EqualTo(60 * 450 + 50 * 18).Within(1));
            Assert.That((double)summary["materials"]["asphalt_t"], Is.EqualTo(102).Within(0.01));
            Assert.That((double)summary["co2e_kg"], Is.EqualTo(102 * SiteCatalog.Co2ePerTAsphalt).Within(1));

            Assert.That(Type(link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "castle", x = 0, y = 0 }))), Is.EqualTo(SceneProtocol.Error));
            Assert.That(Type(link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "fence", points = new[] { new[] { 0, 0 } } }))), Is.EqualTo(SceneProtocol.Error), "a line needs two points");
            Assert.That(Type(link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "grass", points = new[] { new[] { 0, 0 }, new[] { 500, 0 }, new[] { 500, 500 } } }))), Is.EqualTo(SceneProtocol.Error), "an area needs 1 m2");
            Assert.That(Type(link.Handle(Command(SceneProtocol.SiteAdd, new { kind = "tree", x = 9e9, y = 0 }))), Is.EqualTo(SceneProtocol.Error), "too far away");
        }

        [Test]
        public void TheMascotIsKeptWithTheSiteAndUndone()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            Assert.That(link.Scene["site"]["mascot"]?.Type ?? JTokenType.Null, Is.EqualTo(JTokenType.Null), "a plant starts without a mascot");
            Assert.That((string)link.Handle(Command(SceneProtocol.SiteMascot, new { id = "luna", name = "Luna", ppe = true }))?["type"], Is.Not.EqualTo(SceneProtocol.Error));
            link.Sync();
            Assert.That((string)link.Scene["site"]["mascot"]["name"], Is.EqualTo("Luna"));
            Assert.That(SiteLayout.LoadSite(fs.Inner).Mascot, Is.Not.Null, "the site keeps the mascot though it has no objects");
            link.Handle(Command(SceneProtocol.SiteMascot, new { id = "luna", name = "Luna", ppe = false }));
            link.Sync();
            Assert.That((bool)link.Scene["site"]["mascot"]["ppe"], Is.False);
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That((bool)link.Scene["site"]["mascot"]["ppe"], Is.True, "undo puts the protective equipment back on");
            link.Handle(Command(SceneProtocol.SiteMascot, new { id = "", name = "" }));
            Assert.That(SiteLayout.LoadSite(fs.Inner).Mascot, Is.Null, "no mascot leaves nothing in the site");
            Assert.That((string)link.Handle(Command(SceneProtocol.SiteMascot, new { id = new string('x', 41) }))["type"], Is.EqualTo(SceneProtocol.Error));
        }

        [Test]
        public void TheBulldozerTakesWhatTheRectangleTouches()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            link.Handle(Command(SceneProtocol.SiteAdd, new
            {
                items = new object[]
                {
                    new { kind = "tree", x = 0, y = -50000 },
                    new { kind = "road", points = new[] { new[] { -10000, -60000 }, new[] { 10000, -60000 } } },
                    new { kind = "grass", points = new[] { new[] { 20000, -70000 }, new[] { 30000, -70000 }, new[] { 30000, -60000 }, new[] { 20000, -60000 } } },
                    new { kind = "hydrant", x = 100000, y = 100000 }
                }
            }));
            var swept = link.Handle(Command(SceneProtocol.SiteRemove, new { rect = new[] { -1000, -61000, 1000, -49000 } }));
            Assert.That(swept["removed"].Select(i => (string)i), Is.EquivalentTo(new[] { "site:tree:1", "site:road:1" }), "the road crosses the rectangle though its ends lie outside");
            var inside = link.Handle(Command(SceneProtocol.SiteRemove, new { rect = new[] { 24000, -66000, 25000, -65000 } }));
            Assert.That(inside["removed"].Select(i => (string)i), Is.EqualTo(new[] { "site:grass:1" }), "a rectangle inside a lawn takes the lawn");
            var nothing = link.Handle(Command(SceneProtocol.SiteRemove, new { rect = new[] { 500000, 500000, 501000, 501000 } }));
            Assert.That(nothing["removed"].Count(), Is.EqualTo(0));
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That(Item(link.Scene, "site:grass:1"), Is.Not.Null, "an empty sweep is not a step: undo brings the lawn back");
            Assert.That(Item(link.Scene, "site:hydrant:1"), Is.Not.Null);
            Assert.That((string)link.Handle(Command(SceneProtocol.SiteRemove, new { ids = new[] { "site:tree:9" } }))["type"], Is.EqualTo(SceneProtocol.Error));
            Assert.That(link.Handle(Command(SceneProtocol.SiteRemove, new { ids = new[] { "site:hydrant:1" } }))["removed"].Select(i => (string)i), Is.EqualTo(new[] { "site:hydrant:1" }));
            Assert.That(fs.Inner.SimulationObjects.Count, Is.GreaterThan(0), "the equipment stays");
        }

        [Test]
        public void TheAutomaticSiteIsAdoptedOnce()
        {
            var fs = PumpAndHeater();
            var props = (System.Collections.Generic.IDictionary<string, object>)fs.Inner.ExtraProperties;
            // a flowsheet saved before kept only the list of buildings
            props[SiteLayout.Key] = "[{\"Id\":\"site:controlroom:1\",\"Kind\":\"controlroom\",\"X\":1000,\"Y\":2000,\"Z\":0,\"Rot\":90}]";
            Assert.That(SiteLayout.Load(fs.Inner).Single().Rot, Is.EqualTo(90));
            Assert.That(SiteLayout.LoadSite(fs.Inner).Adopted, Is.False);

            var link = new FlowsheetLink(fs.Inner);
            var adopt = link.Handle(Command(SceneProtocol.SiteAdopt, new
            {
                items = new object[]
                {
                    new { kind = "fence", points = new[] { new[] { -50000, -50000 }, new[] { 50000, -50000 }, new[] { 50000, 50000 } } },
                    new { kind = "gate", x = 0, y = -50000 },
                    new { kind = "suv", x = 10000, y = -60000, rot = 90, variant = "red" }
                }
            }));
            Assert.That((string)adopt["type"], Is.EqualTo(SceneProtocol.Ack), (string)adopt["message"]);
            Assert.That(adopt["ids"].Count(), Is.EqualTo(3));
            link.Sync();
            Assert.That((bool)link.Scene["site"]["adopted"], Is.True);
            Assert.That(Item(link.Scene, "site:controlroom:1"), Is.Not.Null, "what was built before stays");
            Assert.That((string)Item(link.Scene, "site:suv:1")["variant"], Is.EqualTo("red"));
            Assert.That((string)link.Handle(Command(SceneProtocol.SiteAdopt, new { items = new object[0] }))["type"], Is.EqualTo(SceneProtocol.Error), "only once");

            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That((bool)link.Scene["site"]["adopted"], Is.False);
            Assert.That(Item(link.Scene, "site:fence:1"), Is.Null);
            Assert.That(Item(link.Scene, "site:controlroom:1"), Is.Not.Null);
        }

        [Test]
        public void TheTerrainIsCheckedKeptAndUndone()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            var heights = new byte[3 * 2 * 2];
            heights[2] = 100; // the second height is 1 m
            var terrain = new { x0 = -1000, y0 = -1000, cell = 1000, nx = 3, ny = 2, h = Convert.ToBase64String(heights), w = Convert.ToBase64String(new byte[6]) };
            var before = FlowsheetFingerprint.Structure(fs.Inner);
            Assert.That((string)link.Handle(Command(SceneProtocol.Terrain, new { terrain }))["type"], Is.EqualTo(SceneProtocol.Ack));
            Assert.That(FlowsheetFingerprint.Structure(fs.Inner), Is.Not.EqualTo(before), "a new relief is a change to send");
            link.Sync();
            Assert.That((int)link.Scene["terrain"]["nx"], Is.EqualTo(3));
            Assert.That(Convert.FromBase64String((string)link.Scene["terrain"]["h"])[2], Is.EqualTo(100));
            // one cell 1 m high on cells of 1 m: 1 m3 of earthworks in the budget and the summary
            var earth = link.Scene["site"]["budget"]["items"].Single(c => (string)c["cat"] == SiteCatalog.Earthworks);
            Assert.That((double)earth["count"], Is.EqualTo(1));
            Assert.That((double)earth["cost"], Is.EqualTo(SiteCatalog.EarthworksCostPerM3));
            var summary = Newtonsoft.Json.Linq.JObject.Parse((string)((System.Collections.Generic.IDictionary<string, object>)fs.Inner.ExtraProperties)[SiteLayout.SummaryKey]);
            Assert.That((double)summary["earthworks"]["m3"], Is.EqualTo(1));
            Assert.That((double)summary["materials"]["diesel_kg"], Is.EqualTo(SiteCatalog.DieselPerM3).Within(0.1));

            var bad = new { x0 = 0, y0 = 0, cell = 1000, nx = 3, ny = 2, h = Convert.ToBase64String(new byte[5]) };
            Assert.That((string)link.Handle(Command(SceneProtocol.Terrain, new { terrain = bad }))["type"], Is.EqualTo(SceneProtocol.Error));
            var tiny = new { x0 = 0, y0 = 0, cell = 10, nx = 3, ny = 2, h = Convert.ToBase64String(heights) };
            Assert.That((string)link.Handle(Command(SceneProtocol.Terrain, new { terrain = tiny }))["type"], Is.EqualTo(SceneProtocol.Error), "cells of 1 cm");

            var flat = new JObject { ["type"] = SceneProtocol.Terrain, ["terrain"] = null };
            Assert.That((string)link.Handle(flat)["type"], Is.EqualTo(SceneProtocol.Ack));
            link.Sync();
            Assert.That(link.Scene["terrain"].Type, Is.EqualTo(JTokenType.Null));
            link.Handle(Command(SceneProtocol.Undo));
            link.Sync();
            Assert.That((int)link.Scene["terrain"]["ny"], Is.EqualTo(2), "undo brings the relief back");
        }

        [Test]
        public void BadCommandsAreAnsweredWithAnError()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            Assert.That((string)link.Handle(Command(SceneProtocol.Place, new { id = "nope", x = 0, y = 0 }))["type"], Is.EqualTo(SceneProtocol.Error));
            Assert.That((string)link.Handle(Command("fly"))["type"], Is.EqualTo(SceneProtocol.Error));
            Assert.That((string)link.Handle(Command(SceneProtocol.Add, new { objectType = "Spaceship" }))["type"], Is.EqualTo(SceneProtocol.Error));
            var answer = link.Handle(Command(SceneProtocol.Delete, new { ids = new[] { "nope" }, @ref = "r7" }));
            Assert.That((string)answer["ref"], Is.EqualTo("r7"), "the answer repeats the ref of the command");
        }

        [Test]
        public void SelectionGoesBothWays()
        {
            var fs = PumpAndHeater();
            var link = new FlowsheetLink(fs.Inner);
            var pumpId = Id(fs, "P-1");
            link.Handle(Command(SceneProtocol.Select, new { ids = new[] { pumpId } }));
            Assert.That(FlowsheetLink.Selection.Get(fs.Inner), Is.EqualTo(new[] { pumpId }));
        }

        [Test]
        public void ADeltaTurnsTheOldSceneIntoTheNewOne()
        {
            var fs = PumpAndHeater();
            var before = SceneBuilder.Build(fs.Inner);
            Assert.That(SceneDiff.Delta(before, SceneBuilder.Build(fs.Inner)), Is.Null, "the same flowsheet makes the same scene");

            var layout = PlantLayout.Load(fs.Inner);
            layout[Id(fs, "E-1")] = new Placement { X = 40000, Y = 10000, Z = 0, Rot = 180 };
            PlantLayout.Save(fs.Inner, layout);
            fs.Inner.DeleteSelectedObject(this, EventArgs.Empty, fs.Inner.GetFlowsheetSimulationObject("P-1").GraphicObject, false, false);
            var after = SceneBuilder.Build(fs.Inner);

            var delta = SceneDiff.Delta(before, after);
            Assert.That(delta, Is.Not.Null);
            Assert.That(delta["remove"], Is.Not.Null);
            Assert.That(SceneDiff.Same(SceneDiff.Apply(before, delta), after), Is.True);
        }

        [Test]
        public void TheWindowConnectsWithItsTokenAndGetsTheScene()
        {
            var fs = PumpAndHeater();
            using (var link = new FlowsheetLink(fs.Inner) { PollInterval = 100 })
            {
                link.Start();
                Assert.That(link.Port, Is.GreaterThan(0));

                using (var intruder = Connect(link.Port))
                {
                    intruder.Writer.Write(SceneProtocol.Encode(Command(SceneProtocol.Hello, new { token = "wrong", version = SceneProtocol.Version })));
                    Assert.That((string)intruder.Next()["type"], Is.EqualTo(SceneProtocol.Error));
                    Assert.That(intruder.Reader.ReadLine(), Is.Null, "a window with the wrong token is turned away");
                }

                using (var window = Connect(link.Port))
                {
                    window.Writer.Write(SceneProtocol.Encode(Command(SceneProtocol.Hello, new { token = link.Token, version = SceneProtocol.Version })));
                    var welcome = window.Next();
                    Assert.That((string)welcome["type"], Is.EqualTo(SceneProtocol.Welcome));
                    Assert.That(welcome["palette"].Select(e => (string)e["objectType"]), Does.Contain("DistillationColumn"), "the welcome carries the palette");
                    var full = window.Until(SceneProtocol.SceneFull);
                    var pumpId = Id(fs, "P-1");
                    Assert.That(Item((JObject)full["scene"], pumpId), Is.Not.Null);

                    window.Writer.Write(SceneProtocol.Encode(Command(SceneProtocol.Place, new { id = pumpId, x = 1000, y = 2000, z = 0, rot = 0, @ref = "a1" })));
                    var ack = window.Until(SceneProtocol.Ack);
                    Assert.That((string)ack["ref"], Is.EqualTo("a1"));
                    var delta = window.Until(SceneProtocol.SceneDelta);
                    Assert.That(delta["upsert"].Select(i => (string)i["id"]), Does.Contain(pumpId));
                }
                link.Stop();
            }
        }

        [Test]
        public void TheLauncherPassesThePortAndToken()
        {
            var fs = PumpAndHeater();
            using (var link = new FlowsheetLink(fs.Inner))
            {
                link.Start();
                var args = ViewerLauncher.Arguments(link, compatibilityRenderer: true);
                Assert.That(args, Does.StartWith("--rendering-method gl_compatibility -- "));
                Assert.That(args, Does.Contain("--dwsim-port=" + link.Port));
                Assert.That(args, Does.Contain("--dwsim-token=" + link.Token));

                // the folder of the catalogs goes in quotes, so that a space doesn't split it
                args = ViewerLauncher.Arguments(link, false, @"C:\Program Files\DWSIM\locales\");
                Assert.That(args, Does.EndWith(" \"--locales=C:\\Program Files\\DWSIM\\locales\""));
                Assert.That(ViewerLauncher.Arguments(link, false, ""), Does.Not.Contain("--locales"));
            }
        }

        [Test]
        public void TheLauncherRunsTheProjectFolderInTheGodotEditor()
        {
            var project = Path.Combine(Path.GetTempPath(), "dwsim3d-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(project);
            File.WriteAllText(Path.Combine(project, "project.godot"), "config_version=5\n");
            var editor = Path.Combine(project, "godot.exe");
            File.WriteAllText(editor, "");
            var oldPath = Environment.GetEnvironmentVariable(ViewerLauncher.PathVariable);
            var oldGodot = Environment.GetEnvironmentVariable(ViewerLauncher.GodotVariable);
            try
            {
                Environment.SetEnvironmentVariable(ViewerLauncher.PathVariable, project);
                Environment.SetEnvironmentVariable(ViewerLauncher.GodotVariable, editor);
                string exe, prefix;
                Assert.That(ViewerLauncher.Resolve(out exe, out prefix), Is.True);
                Assert.That(exe, Is.EqualTo(editor));
                Assert.That(prefix, Is.EqualTo("--path \"" + Path.GetFullPath(project) + "\" "));
            }
            finally
            {
                Environment.SetEnvironmentVariable(ViewerLauncher.PathVariable, oldPath);
                Environment.SetEnvironmentVariable(ViewerLauncher.GodotVariable, oldGodot);
                Directory.Delete(project, true);
            }
        }

        static int FreePort()
        {
            var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            l.Start();
            var port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        static TestWindow Screen(int port, string password, string name, string fingerprint = null)
        {
            var c = new TcpClient("127.0.0.1", port) { ReceiveTimeout = 30000 };
            Stream s = c.GetStream();
            if (fingerprint != null)
            {
                // the screen checks the certificate it was told about, by its fingerprint
                var ssl = new System.Net.Security.SslStream(s, false, (o, cert, chain, errors) =>
                    LinkTls.Fingerprint(new System.Security.Cryptography.X509Certificates.X509Certificate2(cert)) == fingerprint);
                ssl.AuthenticateAsClient("DWSIM 3D link");
                s = ssl;
            }
            var w = new TestWindow
            {
                Client = c,
                Reader = new StreamReader(s, new UTF8Encoding(false)),
                Writer = new StreamWriter(s, new UTF8Encoding(false)) { AutoFlush = true }
            };
            w.Writer.Write(SceneProtocol.Encode(new JObject { ["type"] = SceneProtocol.Hello, ["token"] = password, ["version"] = SceneProtocol.Version, ["name"] = name }));
            return w;
        }

        [Test]
        public void ScreensOfTheControlRoomOnlyLook()
        {
            var fs = PumpAndHeater();
            var port = FreePort();
            ViewHost.Start(fs.Inner, port, "room-12", false, 2);
            try
            {
                using (var a = Screen(port, "room-12", "Wall left"))
                using (var b = Screen(port, "room-12", "Wall right"))
                {
                    Assert.That((string)a.Until(SceneProtocol.Welcome)["role"], Is.EqualTo(FlowsheetLink.RoleView));
                    Assert.That((string)b.Until(SceneProtocol.Welcome)["role"], Is.EqualTo(FlowsheetLink.RoleView));
                    a.Until(SceneProtocol.SceneFull);
                    b.Until(SceneProtocol.SceneFull);
                    var names = ViewHost.Connected(fs.Inner);
                    Assert.That(names, Is.EquivalentTo(new[] { "Wall left", "Wall right" }), "both screens are listed by name");
                    Assert.That((int)ViewHost.Status(fs.Inner)["screens"].Count(), Is.EqualTo(2));

                    // a screen can't change the flowsheet
                    var count = fs.Inner.SimulationObjects.Count;
                    a.Writer.Write(SceneProtocol.Encode(Command(SceneProtocol.Add, new { objectType = "Cooler", tag = "C-9", x = 30000, y = 0 })));
                    var refused = a.Until(SceneProtocol.Error);
                    Assert.That((string)refused["message"], Does.Contain("cannot"));
                    Assert.That(fs.Inner.SimulationObjects.Count, Is.EqualTo(count), "nothing was added");

                    // the third one is over the limit
                    using (var c = Screen(port, "room-12", "Third"))
                        { JObject got = null; try { got = c.Next(); } catch (IOException) { } Assert.That(got, Is.Null, "a screen over the limit is turned away"); }
                }
                // once the two have gone (the host notices it a moment later), a wrong password is turned away
                for (var k = 0; k < 50 && ViewHost.Connected(fs.Inner).Count > 0; k++) System.Threading.Thread.Sleep(100);
                // (and not for the limit)
                using (var bad = Screen(port, "nope", "Bad"))
                    Assert.That((string)bad.Until(SceneProtocol.Error)["message"], Does.Contain("password"));
            }
            finally
            {
                ViewHost.Stop(fs.Inner);
            }
        }

        [Test]
        public void ScreensSpeakTlsWithAPinnedCertificate()
        {
            var fs = PumpAndHeater();
            var port = FreePort();
            ViewHost.Start(fs.Inner, port, "room-12", true);
            try
            {
                var status = ViewHost.Status(fs.Inner);
                Assert.That((bool)status["tls"], Is.True);
                var fingerprint = (string)status["fingerprint"];
                Assert.That(File.Exists(LinkTls.CertificateFile), "the public certificate is there to copy to the screens");
                using (var a = Screen(port, "room-12", "Secure", fingerprint))
                {
                    Assert.That((string)a.Until(SceneProtocol.Welcome)["role"], Is.EqualTo(FlowsheetLink.RoleView));
                    a.Until(SceneProtocol.SceneFull);
                }
                // a screen that expects another certificate does not connect
                Assert.Throws(Is.InstanceOf<Exception>(), () => Screen(port, "room-12", "Wrong", "00:11"));
            }
            finally
            {
                ViewHost.Stop(fs.Inner);
            }
        }

        sealed class TestWindow : IDisposable
        {
            public TcpClient Client;
            public StreamReader Reader;
            public StreamWriter Writer;

            public JObject Next() => SceneProtocol.Decode(Reader.ReadLine());

            /// <summary>Reads messages until one of a type comes (others, like the selection, may come first).</summary>
            public JObject Until(string type)
            {
                for (var k = 0; k < 20; k++)
                {
                    var m = Next();
                    Assert.That(m, Is.Not.Null, "the link closed before sending " + type);
                    if ((string)m["type"] == type) return m;
                }
                Assert.Fail("no " + type + " came");
                return null;
            }

            public void Dispose() => Client.Close();
        }

        static TestWindow Connect(int port)
        {
            var c = new TcpClient("127.0.0.1", port) { ReceiveTimeout = 30000 };
            var s = c.GetStream();
            return new TestWindow
            {
                Client = c,
                Reader = new StreamReader(s, new UTF8Encoding(false)),
                Writer = new StreamWriter(s, new UTF8Encoding(false)) { AutoFlush = true }
            };
        }
    }
}
