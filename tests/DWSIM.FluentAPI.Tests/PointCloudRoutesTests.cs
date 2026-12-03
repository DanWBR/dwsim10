using System;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Extensions.SolidCraft.Assistant;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>The assistant's routes for the point clouds of the 3D plant (<c>/api/ext/plant3d/cloud_*</c>).</summary>
    [TestFixture]
    public class PointCloudRoutesTests
    {
        string _dir, _cacheRoot;
        double _wait;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-cloud-routes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _cacheRoot = CloudStore.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "clouds");
            _wait = Plant3DRoutes.CloudWait;
        }

        [TearDown]
        public void TearDown()
        {
            System.Threading.Thread.Sleep(300);
            Plant3DRoutes.CloudWait = _wait;
            CloudStore.CacheRoot = _cacheRoot;
            try { Directory.Delete(_dir, true); } catch (Exception) { }
        }

        static JObject Call(Flowsheet fs, string route, object body = null)
        {
            var text = body == null ? "" : JObject.FromObject(body).ToString();
            return JObject.Parse(Plant3DRoutes.Handle(fs.Inner, "POST", route, text, () => { }));
        }

        static bool Ok(JObject a) => (bool?)a["success"] == true;

        /// <summary>Asks for the clouds until the job that runs has ended, as the model does.</summary>
        static JObject Ended(Flowsheet fs, JObject started)
        {
            var a = started;
            var until = DateTime.UtcNow.AddMinutes(4);
            while ((bool?)a["running"] == true && DateTime.UtcNow < until)
            {
                var clouds = Call(fs, "clouds");
                Assert.That(Ok(clouds), Is.True, clouds.ToString());
                a = (JObject)clouds["job"] ?? a;
            }
            return a;
        }

        [Test]
        public void TheAssistantImportsMeasuresExtractsAndChecksAScan()
        {
            PipeBuilder pipe;
            var fs = PointCloudBridgeTests.Plant(out pipe);
            fs.AddSeparator("V-9");
            fs.Solve();
            fs.AutoLayout();
            var p = fs.Plant3D();

            var none = Call(fs, "clouds");
            Assert.That(Ok(none), Is.True, none.ToString());
            Assert.That((JArray)none["clouds"], Is.Empty);
            Assert.That((string)none["message"], Does.Contain("does not have a point cloud"));
            Assert.That((int)Call(fs, "inspect")["point_clouds"], Is.EqualTo(0));
            foreach (var route in new[] { "cloud_measure", "cloud_extract", "cloud_field", "cloud_clashes", "cloud_deviation" })
            {
                var refused = Call(fs, route, new { x = 0, y = 0 });
                Assert.That(Ok(refused), Is.False, route);
                Assert.That((string)refused["message"], Does.Contain("does not have a point cloud"), route);
            }
            Assert.That((string)Call(fs, "cloud_import")["error"], Is.EqualTo("invalid_argument"));
            var missing = Ended(fs, Call(fs, "cloud_import", new { path = Path.Combine(_dir, "missing.e57") }));
            Assert.That(Ok(missing), Is.False);
            Assert.That((string)missing["message"], Does.Contain("was not found"));

            // ---- the import: the first answer may come before the end, and the clouds route follows it ----
            var path = Path.Combine(_dir, "scan.e57");
            p.Clouds.WriteSynthetic(path, 0.15, 0.002, 10);
            Plant3DRoutes.CloudWait = 0.05;
            var started = Call(fs, "cloud_import", new { path });
            Assert.That(Ok(started), Is.True, started.ToString());
            if ((bool?)started["running"] == true)
            {
                Assert.That((string)started["message"], Does.Contain("dwsim_3d_clouds"));
                Assert.That((string)Call(fs, "cloud_extract")["error"], Is.Not.Null, "a job runs, or the cloud is not there yet");
            }
            Plant3DRoutes.CloudWait = 20;
            var imported = Ended(fs, started);
            Assert.That(Ok(imported), Is.True, imported.ToString());
            Assert.That((string)imported["job"], Is.EqualTo("import"));
            Assert.That((string)imported["cloud"]["file"], Is.EqualTo("scan.e57"));
            Assert.That((long)imported["cloud"]["points"], Is.GreaterThan(100000));
            var listed = Call(fs, "clouds");
            Assert.That(listed["job"], Is.Null, "the end of a job is told once");
            Assert.That((bool)listed["clouds"][0]["indexed_here"], Is.True);
            Assert.That((int)Call(fs, "inspect")["point_clouds"], Is.EqualTo(1));
            // a new cloud is centred on the plant: this one goes back to where the flowsheet has what was scanned
            p.Clouds.Place(null, 0, 0, 0, 0);

            // ---- measuring the line of the Pipe Segment ----
            var solids = CloudCheck.Solids(SceneBuilder.Model(fs.Inner));
            var leg = solids.Where(s => s.Key == pipe.Object.Name && s.Value.Kind == ScanShapeKind.Cylinder).OrderByDescending(s => s.Value.Height).First().Value;
            var at = new[] { leg.Point[0] + leg.Axis[0] * leg.Height / 2, leg.Point[1] + leg.Axis[1] * leg.Height / 2, leg.Point[2] + leg.Axis[2] * leg.Height / 2 };
            var measured = Call(fs, "cloud_measure", new { x = at[0], y = at[1], z = at[2] });
            TestContext.Progress.WriteLine(measured.ToString(Newtonsoft.Json.Formatting.None));
            Assert.That(Ok(measured), Is.True, measured.ToString());
            Assert.That((bool)measured["fitted"], Is.True, (string)measured["message"]);
            Assert.That((double)measured["shape"]["diameter_mm"], Is.EqualTo(2000 * leg.Radius).Within(15));
            Assert.That((string)measured["shape"]["nominal_size"], Is.Not.Empty);
            Assert.That((string)measured["message"], Does.StartWith("A horizontal cylinder"));
            var top = Call(fs, "cloud_measure", new { x = at[0], y = at[1], kind = "point" });
            Assert.That((double)top["point_m"][2], Is.EqualTo(at[2]).Within(0.15), "the first point from above the line is on the line");
            var below = Call(fs, "cloud_measure", new { x = at[0], y = at[1] });
            Assert.That((double)below["shape"]["diameter_mm"], Is.EqualTo(2000 * leg.Radius).Within(15), "a fit that starts under the line looks at it from the sides too");
            var ray = Call(fs, "cloud_measure", new { from = new[] { at[0] - 3, at[1], at[2] }, direction = new[] { 1, 0, 0 }, kind = "line" });
            Assert.That((bool)ray["fitted"], Is.True, ray.ToString());
            Assert.That((double)ray["shape"]["length_m"], Is.GreaterThan(leg.Height));
            Assert.That((string)Call(fs, "cloud_measure", new { x = at[0] + 5000, y = at[1] })["error"], Is.EqualTo("no_points"));
            Assert.That((string)Call(fs, "cloud_measure", new { x = 1 })["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)Call(fs, "cloud_measure", new { x = 1, y = 1, kind = "cone" })["error"], Is.EqualTo("invalid_argument"));

            // ---- clashes and the deviation map ----
            var clear = Call(fs, "cloud_clashes", new { tags = new[] { "V-9" } });
            Assert.That(Ok(clear), Is.True, clear.ToString());
            Assert.That((JArray)clear["clashes"], Is.Empty);
            p.Place("V-9", at[0], at[1], at[2] - 1);
            var clash = Call(fs, "cloud_clashes", new { tags = new[] { "V-9" }, tolerance_mm = 30 });
            TestContext.Progress.WriteLine(clash.ToString(Newtonsoft.Json.Formatting.None));
            Assert.That((string)clash["clashes"][0]["tag"], Is.EqualTo("V-9"));
            Assert.That((string)clash["clashes"][0]["what"], Is.EqualTo("equipment"));
            Assert.That((string)Call(fs, "cloud_clashes", new { tags = new[] { "XX-404" } })["error"], Is.EqualTo("plant3d"));
            Assert.That((string)Call(fs, "cloud_deviation", new { range_mm = 1 })["error"], Is.EqualTo("invalid_argument"));
            var map = Ended(fs, Call(fs, "cloud_deviation", new { range_mm = 50 }));
            Assert.That(Ok(map), Is.True, map.ToString());
            Assert.That((string)map["says"], Is.Not.Empty);
            Assert.That((double)Call(fs, "clouds")["clouds"][0]["deviation_map"]["range_mm"], Is.EqualTo(50));
            Assert.That(Ok(Call(fs, "cloud_deviation", new { clear = true })), Is.True);
            Assert.That(Call(fs, "clouds")["clouds"][0]["deviation_map"], Is.Null);

            // ---- the plant in the cloud, and the field against the simulation ----
            var before = Call(fs, "cloud_field");
            Assert.That(Ok(before), Is.True, before.ToString());
            Assert.That((bool)before["extracted"], Is.False);
            var found = Ended(fs, Call(fs, "cloud_extract"));
            TestContext.Progress.WriteLine(found.ToString(Newtonsoft.Json.Formatting.None));
            Assert.That(Ok(found), Is.True, found.ToString());
            Assert.That((string)found["found"], Is.Not.Empty);
            var field = Call(fs, "cloud_field");
            TestContext.Progress.WriteLine((string)field["message"]);
            Assert.That((bool)field["extracted"], Is.True);
            Assert.That((JArray)field["lines"], Is.Not.Empty);
            Assert.That(field["lines"][0]["length_m"], Is.Not.Null);
            Assert.That(field["pipe_segments"].Select(t => (string)t), Does.Contain("PIPE-1"));
            Assert.That((string)Call(fs, "cloud_nothing")["error"], Is.EqualTo("unknown_route"));
        }
    }
}
