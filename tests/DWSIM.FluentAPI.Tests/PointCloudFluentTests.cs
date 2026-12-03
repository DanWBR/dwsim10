using System;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>The point clouds of the 3D plant through the Fluent API (fs.Plant3D().Clouds).</summary>
    [TestFixture]
    public class PointCloudFluentTests
    {
        string _dir, _cacheRoot;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-cloud-fluent-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _cacheRoot = CloudStore.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "clouds");
        }

        [TearDown]
        public void TearDown()
        {
            System.Threading.Thread.Sleep(300);
            CloudStore.CacheRoot = _cacheRoot;
            try { Directory.Delete(_dir, true); } catch (Exception) { }
        }

        [Test]
        public void AScanIsImportedMeasuredCheckedAndExtractedFromTheFluentAPI()
        {
            PipeBuilder pipe;
            var fs = PointCloudBridgeTests.Plant(out pipe);
            fs.AddSeparator("V-9");
            fs.Solve();
            fs.AutoLayout();
            var p = fs.Plant3D();
            var c = p.Clouds;

            Assert.That(c.List(), Is.Empty);
            Assert.That(c.Busy(), Is.Null);
            Assert.Throws<Plant3DException>(() => c.IdOf(), "the flowsheet does not have a cloud yet");
            Assert.Throws<Plant3DException>(() => c.Import(Path.Combine(_dir, "missing.e57")));
            Assert.Throws<Plant3DException>(() => c.WriteSynthetic(Path.Combine(_dir, "scan.obj")));

            // ---- a synthetic scan of the plant, and its import ----
            var path = Path.Combine(_dir, "scan.e57");
            var written = c.WriteSynthetic(path, 0.15, 0.002, 10);
            Assert.That(written, Is.GreaterThan(100000));
            var info = c.Import(path);
            var id = (string)info["id"];
            Assert.That((string)info["name"], Is.EqualTo("scan.e57"));
            Assert.That((long)info["count"], Is.EqualTo(written));
            Assert.That(info["folder"].Type, Is.Not.EqualTo(JTokenType.Null), "the cloud is indexed");
            Assert.That(c.IdOf(), Is.EqualTo(id));
            Assert.That(c.IdOf("scan.e57"), Is.EqualTo(id));
            Assert.That(c.IdOf("SCAN"), Is.EqualTo(id));
            Assert.Throws<Plant3DException>(() => c.IdOf("other.e57"));
            Assert.Throws<Plant3DException>(() => c.Import(path), "the flowsheet has this file already");
            // a new cloud is centred on the plant: this one goes back to where the flowsheet has what was scanned
            c.Place(null, 0, 0, 0, 0);
            Assert.That(c.Info()["off"].Select(t => (double)t), Is.EqualTo(new[] { 0.0, 0, 0 }));
            c.Show(null, false);
            Assert.That((bool)c.Info()["hidden"], Is.True);
            c.Show();
            Assert.That((bool)c.Info()["hidden"], Is.False);

            // ---- measuring: the line of the Pipe Segment ----
            var solids = CloudCheck.Solids(SceneBuilder.Model(fs.Inner));
            var leg = solids.Where(s => s.Key == pipe.Object.Name && s.Value.Kind == ScanShapeKind.Cylinder).OrderByDescending(s => s.Value.Height).First().Value;
            var at = new[] { leg.Point[0] + leg.Axis[0] * leg.Height / 2, leg.Point[1] + leg.Axis[1] * leg.Height / 2, leg.Point[2] + leg.Axis[2] * leg.Height / 2 };
            var point = c.PointBelow(at[0], at[1], at[2] + 1.2);
            Assert.That(point, Is.Not.Null);
            Assert.That(point[2], Is.EqualTo(at[2]).Within(0.1), "the ray lands on the line");
            Assert.That(c.PointBelow(at[0] + 5000, at[1]), Is.Null, "a ray away from the plant misses");
            // a click from the side of the line, as the user would make it
            var side = new[] { -leg.Axis[1], leg.Axis[0], 0.0 };
            var seen = c.Pick(new[] { at[0] + 3 * side[0], at[1] + 3 * side[1], at[2] }, new[] { -side[0], -side[1], 0.0 })
                ?? c.Pick(new[] { at[0] - 3 * side[0], at[1] - 3 * side[1], at[2] }, new[] { side[0], side[1], 0.0 });
            Assert.That(seen, Is.Not.Null);
            var fit = c.Fit("cylinder", seen[0], seen[1], seen[2]);
            TestContext.Progress.WriteLine(fit.ToString(Newtonsoft.Json.Formatting.None));
            Assert.That((bool)fit["ok"], Is.True, (string)fit["message"]);
            Assert.That((double)fit["radius"], Is.EqualTo(leg.Radius).Within(0.01));
            Assert.Throws<Plant3DException>(() => c.Create(new JObject { ["ok"] = false }, "Vessel"));

            // ---- an existing plant: hidden volumes, clashes and the deviation map ----
            c.HideVolume(new[] { at[0] - 1, at[1] - 1, at[2] - 1.5 }, new[] { at[0] + 1, at[1] + 1, at[2] + 1.5 }, "Old line");
            Assert.That((string)c.Info()["hides"][0]["name"], Is.EqualTo("Old line"));
            var hidden = c.PointBelow(at[0], at[1], at[2] + 1.2);
            Assert.That(hidden == null || Math.Abs(hidden[2] - at[2]) > 0.3, Is.True, "the hidden points are not found");
            c.RestoreVolume(0);
            Assert.That(c.Info()["hides"], Is.Null);
            Assert.Throws<Plant3DException>(() => c.RestoreVolume());

            var clear = c.Clashes(0.05, "V-9");
            Assert.That((int)clear["tested"], Is.EqualTo(1));
            Assert.That((JArray)clear["items"], Is.Empty, "the drum stands where the scan has it");
            p.Place("V-9", at[0], at[1], at[2] - 1);
            var clash = c.Clashes(0.03, "V-9");
            TestContext.Progress.WriteLine((string)clash["text"]);
            var item = (JObject)((JArray)clash["items"]).Single();
            Assert.That((string)item["tag"], Is.EqualTo("V-9"));
            Assert.That((int)item["points"], Is.GreaterThan(8));
            Assert.Throws<Plant3DException>(() => c.Clashes(-1));
            Assert.Throws<Plant3DException>(() => c.Clashes(0.05, "XX-404"));

            Assert.Throws<Plant3DException>(() => c.Deviation(null, 0.05, "model"), "the flowsheet does not have a plant model");
            var map = c.Deviation(null, 0.05);
            TestContext.Progress.WriteLine((string)map["deviationText"]);
            Assert.That((double)map["deviationRange"], Is.EqualTo(0.05));
            Assert.That((string)map["deviationAgainst"], Is.EqualTo("flowsheet"));
            Assert.That((string)map["deviationText"], Is.Not.Empty);
            c.ClearDeviation();
            Assert.That(c.Info()["deviation"], Is.Null);

            // ---- the plant in the cloud, and what it says to the simulation ----
            Assert.That((bool)c.Bridge()["extracted"], Is.False);
            var found = c.Extract();
            TestContext.Progress.WriteLine((string)found["message"]);
            Assert.That((string)found["state"], Is.EqualTo("extracted"));
            Assert.That(p.Model.Info(), Is.Not.Null, "the extraction is the plant model of the flowsheet");
            var bridge = c.Bridge();
            Assert.That((bool)bridge["extracted"], Is.True);
            Assert.That((JArray)bridge["lines"], Is.Not.Empty);
            Assert.That(((JArray)bridge["pipes"]).Select(x => (string)x["tag"]), Does.Contain("PIPE-1"));
            Assert.Throws<Plant3DException>(() => c.ApplyLine("a line that is not there", "PIPE-1"));

            c.Remove();
            Assert.That(c.List(), Is.Empty);
        }
    }
}
