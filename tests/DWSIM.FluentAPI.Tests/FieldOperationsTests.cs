using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using Valve = DWSIM.UnitOperations.UnitOperations.Valve;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>The field operator of the 3D window: valves turned by hand and local indicators read on dials.</summary>
    [TestFixture]
    public class FieldOperationsTests
    {
        /// <summary>
        /// A manual valve V-1 on stream 1, a control valve FV-2 that FIC-2 moves on stream 3, and an
        /// analog indicator TI-1 that reads the temperature of stream 1 in C.
        /// </summary>
        static Flowsheet Plant()
        {
            var fs = Flowsheet.Create("field").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var s1 = fs.AddMaterialStream("1").At(300.Kelvin(), 500000.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3").At(300.Kelvin(), 500000.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s4 = fs.AddMaterialStream("4");
            fs.AddValve("V-1").ConnectFeed(s1, 0).ConnectProduct(s2, 0).WithOpeningPercent(100);
            fs.AddValve("FV-2").ConnectFeed(s3, 0).ConnectProduct(s4, 0).WithOpeningPercent(50);
            fs.AddPIDController("FIC-2").Controls("4", "PROP_MS_2", "kg/s").Manipulates("FV-2", "PROP_VA_5", "").WithSetPoint(1.0);
            fs.AddIndicator("TI-1").Reads("1", "PROP_MS_0", "C").WithRange(0.0, 100.0);
            return fs;
        }

        static string Id(Flowsheet fs, string tag) => fs.Inner.GetFlowsheetSimulationObject(tag).Name;

        static JObject Operate(FlowsheetLink link, string id, string kind, double target, string who = null)
        {
            var m = new JObject { ["type"] = SceneProtocol.FieldOperate, ["id"] = id, ["kind"] = kind, ["target"] = target };
            if (who != null) m["who"] = who;
            return link.Handle(m);
        }

        [Test]
        public void TheFieldOperatorTurnsManualValvesAndBypassesWithoutASession()
        {
            var fs = Plant();
            var link = new FlowsheetLink(fs.Inner);
            var sent = new List<JObject>();
            link.MessageSent += m => { lock (sent) sent.Add(m); };
            string v1 = Id(fs, "V-1"), fv2 = Id(fs, "FV-2");

            var answer = Operate(link, v1, FieldOperations.Valve, 35);
            Assert.That((string)answer["type"], Is.Not.EqualTo(SceneProtocol.Error), (string)answer["message"]);
            var valve = (Valve)fs.Inner.SimulationObjects[v1];
            Assert.That(valve.OpeningPct, Is.EqualTo(35).Within(1e-9));
            Assert.That(Convert.ToDouble(valve.GetDynamicProperty("Opening Setpoint")), Is.EqualTo(35).Within(1e-9), "the actuator goes there in dynamic mode");
            var readings = sent.Last(m => (string)m["type"] == SceneProtocol.FieldReadings);
            Assert.That((double)readings["field"]["valves"][v1], Is.EqualTo(35).Within(1e-9), "the window sees the new opening at once");

            var refused = Operate(link, fv2, FieldOperations.Valve, 80);
            Assert.That((string)refused["type"], Is.EqualTo(SceneProtocol.Error));
            Assert.That((string)refused["message"], Does.Contain("controller").And.Contain("bypass"));
            Assert.That(((Valve)fs.Inner.SimulationObjects[fv2]).OpeningPct, Is.EqualTo(50).Within(1e-9), "the control valve stays where its controller put it");

            Assert.That((string)Operate(link, fv2, FieldOperations.Bypass, 20)["type"], Is.Not.EqualTo(SceneProtocol.Error));
            Assert.That(Convert.ToDouble(fs.Inner.SimulationObjects[fv2].GetDynamicProperty(FieldOperations.BypassOpening)), Is.EqualTo(20).Within(1e-9));
            Assert.That((string)Operate(link, v1, FieldOperations.Bypass, 20)["type"], Is.EqualTo(SceneProtocol.Error), "a manual valve has no bypass");
            Assert.That((string)Operate(link, v1, FieldOperations.Valve, 130)["type"], Is.EqualTo(SceneProtocol.Error));
            Assert.That((string)Operate(link, "nothing", FieldOperations.Valve, 10)["type"], Is.EqualTo(SceneProtocol.Error));

            var r = FieldOperations.Readings(fs.Inner);
            Assert.That((double)r["bypass"][fv2], Is.EqualTo(20).Within(1e-9));
        }

        [Test]
        public void FieldValvesActOnTheProcessAndGaugesReadOnTheirDials()
        {
            var fs = Plant();
            string v1 = Id(fs, "V-1"), s1 = Id(fs, "1"), ti1 = Id(fs, "TI-1");
            // a block valve only in the field, which here throttles V-1, and a local thermometer on stream 1 in F
            FieldOperations.Save(fs.Inner, new FieldItems
            {
                Valves = { new FieldValve { Id = "XV-9", Tag = "XV-9", At = v1, Size = 100, Opening = 100, Effects = { new FieldEffect { Object = v1, Property = "OpeningPct", Closed = 0, Open = 100 } } } },
                Gauges = { new FieldGauge { Id = "TI-9", Tag = "TI-9", Object = s1, Property = "PROP_MS_0", Units = "F", Min = 0, Max = 200, Divisions = 10, At = s1 } }
            });
            var link = new FlowsheetLink(fs.Inner);
            var answer = Operate(link, "XV-9", FieldOperations.Field, 40, "Field 1");
            Assert.That((string)answer["type"], Is.Not.EqualTo(SceneProtocol.Error), (string)answer["message"]);
            Assert.That(((Valve)fs.Inner.SimulationObjects[v1]).OpeningPct, Is.EqualTo(40).Within(1e-9), "40 % of the way from closed to open");
            Assert.That(FieldOperations.Load(fs.Inner).Valves[0].Opening, Is.EqualTo(40), "the flowsheet keeps where the field valve stands");

            var r = FieldOperations.Readings(fs.Inner);
            Assert.That((double)r["gauges"][ti1], Is.EqualTo(300 - 273.15).Within(1e-6), "the analog indicator in C, computed without the drawing");
            Assert.That((double)r["gauges"]["TI-9"], Is.EqualTo((300 - 273.15) * 1.8 + 32).Within(1e-6), "the field thermometer in F");
            Assert.That((double)r["fieldValves"]["XV-9"], Is.EqualTo(40));

            link.Sync();
            var field = (JObject)link.Scene["field"];
            Assert.That(field["valves"].Select(v => (string)v["id"] + ":" + (string)v["kind"]), Is.EquivalentTo(new[] { v1 + ":manual", Id(fs, "FV-2") + ":control" }));
            Assert.That(field["fieldValves"].Single()["size"].Value<double>(), Is.EqualTo(100));
            var gauges = field["gauges"].ToDictionary(g => (string)g["id"]);
            Assert.That((string)gauges[ti1]["kind"], Is.EqualTo("analog"));
            Assert.That((string)gauges[ti1]["at"], Is.EqualTo(s1));
            Assert.That((string)gauges["TI-9"]["units"], Is.EqualTo("F"));

            FieldOperations.Save(fs.Inner, new FieldItems { Valves = { new FieldValve { Id = "XV-10", Effects = { new FieldEffect { Object = "gone", Property = "OpeningPct" } } } } });
            Assert.That((string)Operate(link, "XV-10", FieldOperations.Field, 10)["message"], Does.Contain("gone"));
        }

        [Test]
        public void ATrainingSessionTakesTheOperationForItsJournal()
        {
            var fs = Plant();
            var link = new FlowsheetLink(fs.Inner);
            string v1 = Id(fs, "V-1");
            var taken = new List<string>();
            var before = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => { taken.Add(json); return true; };
            try
            {
                Assert.That((string)Operate(link, v1, FieldOperations.Valve, 60, "Field 2")["type"], Is.Not.EqualTo(SceneProtocol.Error));
                Assert.That(((Valve)fs.Inner.SimulationObjects[v1]).OpeningPct, Is.EqualTo(100).Within(1e-9), "the session moves the valve on its own step");
                var cmd = JObject.Parse(taken.Single());
                Assert.That((string)cmd["kind"], Is.EqualTo("valve"));
                Assert.That((string)cmd["target"], Is.EqualTo(v1));
                Assert.That((double)cmd["value"], Is.EqualTo(60));
                Assert.That((string)cmd["who"], Is.EqualTo("Field 2"));
                Assert.That((string)cmd["text"], Is.EqualTo("V-1 opening -> 60 % (field)"));

                // a flowsheet without a session is left to DWSIM
                DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => false;
                Operate(link, v1, FieldOperations.Valve, 25);
                Assert.That(((Valve)fs.Inner.SimulationObjects[v1]).OpeningPct, Is.EqualTo(25).Within(1e-9));
            }
            finally { DWSIM.GlobalSettings.Settings.FieldOperationHandler = before; }
        }

        [Test]
        public void AReadingGoesToTheJournalBesideWhatTheDialShowed()
        {
            var fs = Plant();
            string s1 = Id(fs, "1"), ti1 = Id(fs, "TI-1");
            FieldOperations.Save(fs.Inner, new FieldItems
            {
                Gauges = { new FieldGauge { Id = "TI-9", Tag = "TI-9", Object = s1, Property = "PROP_MS_0", Units = "F", Min = 0, Max = 200, Divisions = 8, At = s1 } }
            });
            var link = new FlowsheetLink(fs.Inner);
            var taken = new List<string>();
            var before = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => { taken.Add(json); return true; };
            try
            {
                var answer = link.Handle(new JObject { ["type"] = SceneProtocol.FieldRead, ["gauge"] = ti1, ["value"] = 27, ["who"] = "Ana" });
                Assert.That(answer == null || (string)answer["type"] != SceneProtocol.Error, Is.True, (string)answer?["message"]);
                var cmd = JObject.Parse(taken.Single());
                Assert.That((string)cmd["kind"], Is.EqualTo(FieldOperations.Reading));
                Assert.That((string)cmd["target"], Is.EqualTo(ti1));
                Assert.That((double)cmd["value"], Is.EqualTo(27));
                Assert.That((double)cmd["actual"], Is.EqualTo(300 - 273.15).Within(1e-6), "what the dial showed, in its units");
                Assert.That((string)cmd["who"], Is.EqualTo("Ana"));
                Assert.That((string)cmd["text"], Does.StartWith("TI-1 read 27 C (field; the dial showed 26.85"));

                link.Handle(new JObject { ["type"] = SceneProtocol.FieldRead, ["gauge"] = "TI-9", ["value"] = 80.5, ["who"] = "Ana" });
                cmd = JObject.Parse(taken.Last());
                Assert.That((double)cmd["actual"], Is.EqualTo((300 - 273.15) * 1.8 + 32).Within(1e-6));
                Assert.That((int)cmd["divisions"], Is.EqualTo(8));
                Assert.That((string)cmd["units"], Is.EqualTo("F"));

                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.FieldRead, ["gauge"] = "PI-77", ["value"] = 1 })["message"], Does.Contain("no gauge"));
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.FieldRead, ["gauge"] = ti1, ["value"] = "lots" })["message"], Does.Contain("not a number"));
                Assert.That(taken.Count, Is.EqualTo(2));
            }
            finally { DWSIM.GlobalSettings.Settings.FieldOperationHandler = before; }
        }

        [Test]
        public void RadioAndPositionGoToTheSession()
        {
            var fs = Plant();
            string v1 = Id(fs, "V-1");
            FieldOperations.Save(fs.Inner, new FieldItems { Valves = { new FieldValve { Id = "XV-9", Tag = "XV-9", Place = new[] { 500000.0, 500000.0, 0 } } } });
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            var o = (JArray)link.Scene["items"].OfType<JObject>().Single(i => (string)i["id"] == v1)["o"];
            var taken = new List<string>();
            var before = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => { taken.Add(json); return true; };
            try
            {
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldRadio, ["text"] = "  On my way.  ", ["who"] = "Ana" });
                var radio = JObject.Parse(taken.Single());
                Assert.That((string)radio["kind"], Is.EqualTo(FieldOperations.Talk));
                Assert.That((string)radio["text"], Is.EqualTo("On my way."));
                Assert.That((string)radio["who"], Is.EqualTo("Ana"));
                Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.FieldRadio, ["text"] = " " })["message"], Does.Contain("text"));

                // 3 m east of the valve
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldPosition, ["x"] = (double)o[0] + 3000, ["y"] = (double)o[1], ["z"] = 0, ["who"] = "Ana" });
                var where = JObject.Parse(taken.Last());
                Assert.That((string)where["kind"], Is.EqualTo(FieldOperations.Where));
                Assert.That((double)where["near"][v1], Is.EqualTo(3).Within(0.01));
                Assert.That(where["near"]["XV-9"], Is.Null, "the field valve stands far away");
                Assert.That(((JObject)where["near"]).Properties().All(p => !p.Name.StartsWith("site:")), Is.True);

                // the tag of the valve goes with an operation
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldOperate, ["id"] = v1, ["kind"] = FieldOperations.Valve, ["target"] = 30, ["who"] = "Ana" });
                Assert.That((string)JObject.Parse(taken.Last())["tag"], Is.EqualTo("V-1"));
            }
            finally { DWSIM.GlobalSettings.Settings.FieldOperationHandler = before; }
        }

        [Test]
        public void ProtectiveEquipmentHotSurfacesAndAreas()
        {
            var fs = Plant();
            string v1 = Id(fs, "V-1"), s1 = Id(fs, "1"), fv2 = Id(fs, "FV-2");
            ((DWSIM.Interfaces.IMaterialStream)fs.Inner.SimulationObjects[s1]).SetTemperature(380);
            FieldOperations.Save(fs.Inner, new FieldItems { Areas = { new FieldArea { Id = "A1", Name = "H2S at V-1", Kind = "h2s", At = v1, Radius = 5 } } });
            var link = new FlowsheetLink(fs.Inner);
            link.Sync();
            Assert.That((string)link.Scene["field"]["areas"].Single()["ppe"].Single(), Is.EqualTo("h2s"), "an H2S area asks for a detector");
            var sent = new List<JObject>();
            link.MessageSent += m => { lock (sent) sent.Add(m); };
            var taken = new List<string>();
            var before = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => { taken.Add(json); return true; };
            try
            {
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldPpe, ["items"] = new JArray("helmet", "Glasses", "vest", "vest"), ["who"] = "Ana" });
                var ppe = JObject.Parse(taken.Last());
                Assert.That(ppe["items"].Select(t => (string)t), Is.EqualTo(new[] { "helmet", "glasses", "vest" }));

                Assert.That(FieldOperations.SurfaceTemperature(fs.Inner, v1), Is.EqualTo(380 - 273.15).Within(0.01), "the valve is as hot as its hottest stream");
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldTouch, ["id"] = v1, ["who"] = "Ana" });
                var touch = JObject.Parse(taken.Last());
                Assert.That((string)touch["kind"], Is.EqualTo(FieldOperations.Bump));
                Assert.That((double)touch["temperature"], Is.EqualTo(106.9).Within(0.1));
                Assert.That((string)sent.Last(m => (string)m["type"] == SceneProtocol.FieldSafety)["text"], Does.Contain("V-1 is hot"));
                var warnings = sent.Count(m => (string)m["type"] == SceneProtocol.FieldSafety);
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldTouch, ["id"] = fv2, ["who"] = "Ana" });
                Assert.That(sent.Count(m => (string)m["type"] == SceneProtocol.FieldSafety), Is.EqualTo(warnings), "a cold valve does not warn");

                var o = (JArray)link.Scene["items"].OfType<JObject>().Single(i => (string)i["id"] == v1)["o"];
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldPosition, ["x"] = (double)o[0] + 2000, ["y"] = (double)o[1], ["who"] = "Ana" });
                Assert.That((string)JObject.Parse(taken.Last())["areas"].Single()["id"], Is.EqualTo("A1"));
                link.Handle(new JObject { ["type"] = SceneProtocol.FieldPosition, ["x"] = (double)o[0] + 9000, ["y"] = (double)o[1], ["who"] = "Ana" });
                Assert.That(JObject.Parse(taken.Last())["areas"].Count(), Is.EqualTo(0));
            }
            finally { DWSIM.GlobalSettings.Settings.FieldOperationHandler = before; }
        }

        [Test]
        public void TheWindowReportsItsDoorsAndTheWalksToTheValves()
        {
            var fs = Plant();
            var link = new FlowsheetLink(fs.Inner);
            string v1 = Id(fs, "V-1"), fv2 = Id(fs, "FV-2");
            Assert.That(FieldOperations.Doors(fs.Inner), Is.Empty);
            Assert.That(link.Handle(new JObject { ["type"] = SceneProtocol.SiteDoors, ["doors"] = new JArray(new JArray(10000.4, -20000, 0), new JArray(1, 2)) })["type"].ToString(), Is.EqualTo(SceneProtocol.Ack));
            var doors = FieldOperations.Doors(fs.Inner);
            Assert.That(doors.Count, Is.EqualTo(1), "a door needs x, y and z");
            Assert.That(doors[0], Is.EqualTo(new[] { 10000.0, -20000, 0 }));
            Assert.That(link.Handle(new JObject { ["type"] = SceneProtocol.SiteDoors, ["doors"] = new JArray() })["type"].ToString(), Is.EqualTo(SceneProtocol.Ack));
            Assert.That(FieldOperations.Doors(fs.Inner), Is.Empty, "a site without a control room clears them");

            // a turn that comes with the walk from the door records it; one without does not
            var m = new JObject { ["type"] = SceneProtocol.FieldOperate, ["id"] = v1, ["kind"] = FieldOperations.Valve, ["target"] = 0, ["who"] = "Ana", ["walk_s"] = 84.26, ["walk_m"] = 97.04 };
            Assert.That((string)link.Handle(m)["type"], Is.Not.EqualTo(SceneProtocol.Error));
            Operate(link, fv2, FieldOperations.Bypass, 30);
            var walks = FieldOperations.Walks(fs.Inner);
            Assert.That(walks.Count, Is.EqualTo(1));
            Assert.That(walks[0].Item, Is.EqualTo(v1));
            Assert.That(walks[0].Seconds, Is.EqualTo(84.3).Within(1e-9));
            Assert.That(walks[0].Meters, Is.EqualTo(97.0).Within(1e-9));
            Assert.That(walks[0].Who, Is.EqualTo("Ana"));

            // a refused turn does not count, and each item keeps its last 20 walks, newest first
            Assert.That((string)link.Handle(new JObject { ["type"] = SceneProtocol.FieldOperate, ["id"] = fv2, ["kind"] = FieldOperations.Valve, ["target"] = 10, ["walk_s"] = 50 })["type"], Is.EqualTo(SceneProtocol.Error));
            Assert.That(FieldOperations.Walks(fs.Inner).Count, Is.EqualTo(1));
            for (var i = 0; i < 25; i++) FieldOperations.RecordWalk(fs.Inner, fv2, 100 + i, 120, "Bo");
            var all = FieldOperations.Walks(fs.Inner);
            Assert.That(all.Count(w => w.Item == fv2), Is.EqualTo(20));
            Assert.That(all.Count(w => w.Item == v1), Is.EqualTo(1));
            Assert.That(all.First(w => w.Item == fv2).Seconds, Is.EqualTo(124));
        }
    }
}
