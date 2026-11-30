using System;
using System.IO;
using System.Linq;
using System.Threading;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft.Assistant;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// The assistant's routes for the field operator and the flyby of the DWSIM 3D window
    /// (<c>/api/ext/plant3d/field_*</c>, <c>walks</c>, <c>radio_to_field</c> and <c>flyby*</c>), on a
    /// pump, a manual valve and a pressure indicator. The flyby only records in
    /// <see cref="AShortFlybyIsRecordedAndAnotherOneStopped"/>, when DWSIM_GODOT names a Godot console build.
    /// </summary>
    [TestFixture]
    public class Plant3DFieldRoutesTests
    {
        static Flowsheet PumpAndValve()
        {
            var fs = Flowsheet.Create("3D field routes").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("1").At(300.Kelvin(), 101325.0.Pascal()).WithMassFlow(10.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3");
            fs.AddPump("P-1").ConnectFeed(feed, 0).ConnectProduct(s2, 0);
            fs.AddValve("V-1").WithPressureDrop(100000.0.Pascal()).WithOpeningPercent(60).ConnectFeed(s2, 0).ConnectProduct(s3, 0);
            fs.AddIndicator("PI-1").Reads("2", "PROP_MS_1", "bar").WithRange(0, 10);
            fs.AutoLayout();
            fs.Solve();
            return fs;
        }

        static JObject Call(Flowsheet fs, string route, object body = null)
        {
            var text = body == null ? "" : JObject.FromObject(body).ToString();
            return JObject.Parse(Plant3DRoutes.Handle(fs.Inner, "POST", route, text, () => { }));
        }

        static bool Ok(JObject a) => (bool?)a["success"] == true;

        [Test]
        public void TheFieldIsDeclaredAndRead()
        {
            var fs = PumpAndValve();

            var a = Call(fs, "field_items");
            Assert.That(Ok(a), Is.True, a.ToString());
            var valve = a["flowsheet_valves"].Single(v => (string)v["tag"] == "V-1");
            Assert.That((string)valve["kind"], Does.StartWith("manual"));
            Assert.That((double)valve["opening_pct"], Is.EqualTo(60).Within(1e-6));
            var pi = a["flowsheet_gauges"].Single(g => (string)g["tag"] == "PI-1");
            Assert.That((string)pi["on"], Is.EqualTo("2"));
            Assert.That((double)pi["shows"], Is.GreaterThan(0), pi.ToString());

            // a drain valve beside the pump, which opens the pump's outlet pressure range
            a = Call(fs, "field_add_valve", new { tag = "HV-9", stands_by = "P-1", size_mm = 25 });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That((string)a["field_valves"][0]["stands_by"], Is.EqualTo("P-1"));
            Assert.That((string)a["field_valves"][0]["note"], Does.Contain("field_valve_effect"));
            a = Call(fs, "field_valve_effect", new { valve = "HV-9", @object = "P-1", property = "PROP_PU_0", closed = 0.0, open = 200000.0 });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That(a["field_valves"][0]["effects"].Count(), Is.EqualTo(1));
            Assert.That((string)a["field_valves"][0]["effects"][0]["object"], Is.EqualTo("P-1"));

            // a gauge that exists only in the field, on the valve outlet
            a = Call(fs, "field_add_gauge", new { tag = "PG-3", @object = "3", property = "PROP_MS_1", units = "kPa", min = 0, max = 1000, x = 5, y = 2 });
            Assert.That(Ok(a), Is.True, a.ToString());
            var pg = a["field_gauges"].Single(g => (string)g["tag"] == "PG-3");
            Assert.That((double)pg["place_m"][0], Is.EqualTo(5).Within(1e-6));
            Assert.That((string)a["message"], Does.Contain("shows"));

            // the property as DWSIM names it reads the same as its id
            a = Call(fs, "field_add_gauge", new { tag = "PG-4", @object = "3", property = "Pressure", units = "kPa", min = 0, max = 1000, x = 6, y = 2 });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That((string)a["message"], Does.Contain("PROP_MS_1").And.Contain("shows"));

            // a noise area round the pump that asks for ear protection and gloves
            a = Call(fs, "field_add_area", new { name = "Pump noise", kind = "noise", around = "P-1", radius = 8, ppe = new[] { "ears", "gloves" } });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That(a["ppe_areas"][0]["asks_for"].Select(t => (string)t), Is.EquivalentTo(new[] { "ears", "gloves" }));
            a = Call(fs, "field_area_needs", new { name = "Pump noise", ppe = new[] { "ears" } });
            Assert.That(a["ppe_areas"][0]["asks_for"].Select(t => (string)t), Is.EqualTo(new[] { "ears" }));

            // the readings by tag, in the units of each dial
            var r = Call(fs, "field_readings");
            Assert.That(Ok(r), Is.True, r.ToString());
            Assert.That((double)r["valve_opening_pct"]["V-1"], Is.EqualTo(60).Within(1e-6));
            Assert.That((double)r["field_valve_opening_pct"]["HV-9"], Is.EqualTo(0));
            var outlet = fs.Inner.GetFlowsheetSimulationObject("3") as DWSIM.Interfaces.IMaterialStream;
            Assert.That((double)r["gauges_in_dial_units"]["PG-3"], Is.EqualTo(outlet.GetPressure() / 1000.0).Within(0.01));
            Assert.That((double)r["gauges_in_dial_units"]["PI-1"], Is.GreaterThan(0));

            // the items stay in the simulation, and they go away by tag
            Assert.That(Plant3D.Of(fs.Inner).Field.Items().Valves.Select(v => v.Tag), Is.EqualTo(new[] { "HV-9" }));
            a = Call(fs, "field_remove", new { tag = "PG-3" });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That(a["field_gauges"].Select(g => (string)g["tag"]), Is.EqualTo(new[] { "PG-4" }));
        }

        [Test]
        public void TheWalksTheRadioAndTheStationAreReported()
        {
            var fs = PumpAndValve();
            var w = Call(fs, "walks");
            Assert.That(Ok(w), Is.True);
            Assert.That(w["timed_walks"].Count(), Is.EqualTo(0));
            Assert.That((string)w["note"], Does.Contain("stopwatch"));

            var pump = fs.Inner.GetFlowsheetSimulationObject("P-1").Name;
            FieldOperations.RecordWalk(fs.Inner, pump, 48.0, 61.5, "Ana");
            FieldOperations.RecordWalk(fs.Inner, pump, 40.0, 60.0, "Bia");
            w = Call(fs, "walks", new { tag = "P-1" });
            var row = w["timed_walks"].Single();
            Assert.That((string)row["item"], Is.EqualTo("P-1"));
            Assert.That((int)row["walks"], Is.EqualTo(2));
            Assert.That((double)row["fastest_s"], Is.EqualTo(40.0));
            Assert.That((double)row["mean_s"], Is.EqualTo(44.0));

            var s = Call(fs, "station_status");
            Assert.That(Ok(s), Is.True);
            Assert.That((bool)s["station"]["running"], Is.False);

            // with the window closed and the station stopped, nobody hears the radio
            var radio = Call(fs, "radio_to_field", new { text = "Read PI-1, please" });
            Assert.That((string)radio["error"], Is.EqualTo("nobody_listens"), radio.ToString());
        }

        [Test]
        public void WrongFieldCallsComeBackWithAReason()
        {
            var fs = PumpAndValve();
            Assert.That((string)Call(fs, "field_add_valve", new { tag = "HV-1" })["error"], Is.EqualTo("invalid_argument"), "no place");
            Assert.That((string)Call(fs, "field_add_valve", new { tag = "V-1", stands_by = "P-1" })["error"], Is.EqualTo("invalid_argument"), "a flowsheet tag");
            Assert.That((string)Call(fs, "field_add_valve", new { tag = "HV-1", stands_by = "X-9" })["error"], Is.EqualTo("plant3d"), "an unknown object");
            Assert.That((string)Call(fs, "field_valve_effect", new { valve = "HV-77", @object = "P-1", property = "PROP_PU_0", closed = 0, open = 1 })["error"], Is.EqualTo("plant3d"));
            Assert.That((string)Call(fs, "field_add_gauge", new { tag = "PG-1", @object = "3", property = "PROP_MS_1", min = 5, max = 1 })["error"], Is.EqualTo("invalid_argument"));
            var unknown = Call(fs, "field_add_gauge", new { tag = "PG-1", @object = "3", property = "Discharge mood", min = 0, max = 1 });
            Assert.That((string)unknown["error"], Is.EqualTo("invalid_argument"), "an unknown property");
            Assert.That((string)unknown["message"], Does.Contain("PROP_MS_"), "the answer lists some ids");
            Assert.That((string)Call(fs, "field_add_area", new { name = "A", kind = "radiation", around = "P-1" })["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)Call(fs, "field_add_area", new { name = "A", kind = "h2s", around = "P-1", ppe = new[] { "parachute" } })["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)Call(fs, "field_remove", new { tag = "V-1" })["error"], Is.EqualTo("invalid_argument"), "the flowsheet's own valve stays");
            Assert.That((string)Call(fs, "radio_to_field", new { text = "" })["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)Call(fs, "flyby", new { seconds_per_unit = 90 })["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)Call(fs, "flyby", new { fps = 25 })["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)Call(fs, "flyby_status", new { run_id = "nope" })["error"], Is.EqualTo("no_run"));
            Assert.That((string)Call(fs, "operate")["error"], Is.EqualTo("unknown_route"), "the assistant does not turn valves");
        }

        static string Project()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "ui", "DWSIM.Viewer3D");
                if (File.Exists(Path.Combine(p, "project.godot"))) return p;
                dir = dir.Parent;
            }
            return null;
        }

        static JObject WaitDone(Flowsheet fs, string run, int seconds)
        {
            JObject s = null;
            var until = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < until)
            {
                s = Call(fs, "flyby_status", new { run_id = run });
                if ((bool?)s["done"] == true) return s;
                Thread.Sleep(1000);
            }
            return s;
        }

        [Test]
        public void AShortFlybyIsRecordedAndAnotherOneStopped()
        {
            var godot = Environment.GetEnvironmentVariable(ViewerLauncher.GodotVariable);
            var project = Project();
            if (string.IsNullOrWhiteSpace(godot) || !File.Exists(godot) || project == null)
                Assert.Ignore("DWSIM_GODOT does not name a Godot console build, so the flyby cannot record here");
            var oldPath = Environment.GetEnvironmentVariable(ViewerLauncher.PathVariable);
            Environment.SetEnvironmentVariable(ViewerLauncher.PathVariable, project);
            var folder = Path.Combine(Path.GetTempPath(), "plant3d-flyby-route-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            var fs = PumpAndValve();
            try
            {
                var a = Call(fs, "flyby", new { seconds_per_unit = 1, fps = 24, folder });
                Assert.That(Ok(a), Is.True, a.ToString());
                var run = (string)a["run_id"];
                Assert.That((int)a["units_in_tour"], Is.EqualTo(2));
                Assert.That((string)Call(fs, "flyby")["error"], Is.EqualTo("busy"), "one flyby at a time");

                var s = WaitDone(fs, run, 300);
                Assert.That((bool)s["done"], Is.True, "the flyby finished: " + s);
                Assert.That(Ok(s), Is.True, s.ToString());
                var video = (string)s["video_file"];
                Assert.That(File.Exists(video), Is.True, video);
                Assert.That(new FileInfo(video).Length, Is.GreaterThan(10000));
                Assert.That((string)s["format"], Is.EqualTo(FlybyRecorder.FindFfmpeg() != null ? "mp4" : "avi"));
                TestContext.WriteLine("flyby: " + video + ", " + s["size_mb"] + " MB, " + s["elapsed_s"] + " s");

                // a second flyby, stopped after a few seconds
                a = Call(fs, "flyby", new { seconds_per_unit = 10, fps = 24, folder = Path.Combine(folder, "stopped") });
                Assert.That(Ok(a), Is.True, a.ToString());
                run = (string)a["run_id"];
                Thread.Sleep(6000);
                Assert.That(Ok(Call(fs, "flyby_abort", new { run_id = run })), Is.True);
                s = WaitDone(fs, run, 60);
                Assert.That((bool)s["done"], Is.True, s.ToString());
                Assert.That((bool?)s["aborted"], Is.True, s.ToString());
                Assert.That(Directory.Exists(Path.Combine(folder, "stopped")) ? Directory.GetFiles(Path.Combine(folder, "stopped"), "*flyby*") : new string[0], Is.Empty, "the partial video was deleted");
            }
            finally
            {
                Environment.SetEnvironmentVariable(ViewerLauncher.PathVariable, oldPath);
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PLANT3D_ROUTES_OUT")))
                    try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }
    }
}
