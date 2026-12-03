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
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// The point clouds of the 3D window, phase N2: the click on a point, and the plane, the sphere
    /// and the cylinder fitted round it, on a synthetic scan of a small yard (a vessel, a drum, a
    /// spherical tank, four lines of a rack from 2" to 16" and a 6" line with two bends) taken from
    /// two scanner positions with 2 mm of noise. The yard is scanned and indexed once.
    /// </summary>
    [TestFixture]
    public class PointCloudFitTests
    {
        string _dir;
        CloudOctree _tree;
        CloudQuery _q;

        static readonly double[] Station1 = { 0.0, -7, 1.8 };
        static readonly double[] Station2 = { 2.0, 8, 1.8 };

        /// <summary>The lines of the rack: the name, the outside diameter (mm), and where the line runs (y, z).</summary>
        static readonly object[][] Rack =
        {
            new object[] { "2\"", 60.3, 3.0, 1.2 },
            new object[] { "4\"", 114.3, 3.4, 1.8 },
            new object[] { "8\"", 219.1, 3.9, 2.6 },
            new object[] { "16\"", 406.4, 4.7, 3.6 }
        };

        public static SyntheticScan Yard()
        {
            var scan = new SyntheticScan { AngleStep = 0.06, Noise = 0.002, MaxRange = 30, ElevationMin = -40, ElevationMax = 55 };
            scan.AddCylinder("V-100", new[] { 0.0, 0, 0.5 }, new[] { 0.0, 0, 6.5 }, 1.0);
            scan.AddCylinder("H-200", new[] { 4.0, -3, 1.5 }, new[] { 8.0, -3, 1.5 }, 0.75);
            scan.Shapes.Add(new ScanShape { Kind = ScanShapeKind.Sphere, Owner = "T-300", Point = new[] { -7.0, -3, 2.5 }, Radius = 2.0 });
            foreach (var line in Rack)
                scan.AddCylinder("L-" + line[0], new[] { -6.0, (double)line[2], (double)line[3] }, new[] { 6.0, (double)line[2], (double)line[3] }, (double)line[1] / 2000, true);
            // a 6" line that goes up, turns east and turns north
            const double r6 = 0.16830 / 2;
            scan.AddCylinder("L-6", new[] { -3.5, -2.5, 0.3 }, new[] { -3.5, -2.5, 3.0 }, r6, true);
            scan.AddCylinder("L-6", new[] { -3.5, -2.5, 3.0 }, new[] { -1.0, -2.5, 3.0 }, r6, true);
            scan.AddCylinder("L-6", new[] { -1.0, -2.5, 3.0 }, new[] { -1.0, -5.5, 3.0 }, r6, true);
            scan.Stations.Add(Station1);
            scan.Stations.Add(Station2);
            return scan;
        }

        [OneTimeSetUp]
        public void Scan()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-cloud-fit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            var folder = Path.Combine(_dir, "tree");
            new CloudOctreeBuilder().Build(Yard(), folder);
            _tree = CloudOctree.Open(folder);
            _q = new CloudQuery(_tree);
        }

        [OneTimeTearDown]
        public void Clean()
        {
            _tree?.Dispose();
            try { Directory.Delete(_dir, true); } catch { }
        }

        /// <summary>A click: the ray from a scanner position toward a place, as the query takes it (from the origin of the cloud).</summary>
        double[] Click(double[] from, double[] toward, double width = 0.01)
        {
            var o = _q.FromFile(from);
            var d = new[] { toward[0] - from[0], toward[1] - from[1], toward[2] - from[2] };
            var p = _q.Pick(o, d, width, 0);
            Assert.That(p, Is.Not.Null, "the ray lands on the cloud");
            return p;
        }

        [Test]
        public void AClickLandsOnTheNearSideOfTheShell()
        {
            var p = _q.ToFile(Click(Station1, new[] { 0.0, 0, 3.0 }));
            // the vessel's shell is 1 m from its axis, and the ray comes from the south
            Assert.That(Math.Sqrt(p[0] * p[0] + p[1] * p[1]), Is.EqualTo(1.0).Within(0.01));
            Assert.That(p[1], Is.LessThan(-0.9));
            // the ray meets the shell six sevenths of the way to the axis
            Assert.That(p[2], Is.EqualTo(1.8 + 1.2 * 6 / 7).Within(0.03));

            // a ray that goes over everything lands nowhere
            Assert.That(_q.Pick(_q.FromFile(Station1), new[] { 0.0, 0.2, 1 }, 0.01, 0), Is.Null);
            // the cut of the window takes the vessel away: the ray goes on to what is behind it, or nowhere
            var behind = _q.Pick(_q.FromFile(Station1), new[] { 0.0, 7, 1.2 }, 0.01, 0, (x, y, z) => Math.Sqrt(Math.Pow(x + _tree.Index.Origin[0], 2) + Math.Pow(y + _tree.Index.Origin[1], 2)) > 1.2);
            if (behind != null) Assert.That(_q.ToFile(behind)[1], Is.GreaterThan(1.0));
        }

        [Test]
        public void TheLinesOfTheRackAreMeasuredWithinThreeMillimetresOrTwoPerCent()
        {
            foreach (var line in Rack)
            {
                var od = (double)line[1];
                double y = (double)line[2], z = (double)line[3];
                var seed = Click(Station2, new[] { 1.0, y, z }, 0.004);
                var fit = CloudFit.Cylinder(_q, seed);
                Assert.That(fit, Is.Not.Null, "the " + line[0] + " line is a cylinder");
                var measured = 2000 * fit.Radius;
                Assert.That(Math.Abs(measured - od), Is.LessThanOrEqualTo(Math.Max(3, 0.02 * od)), line[0] + ": measured " + measured.ToString("F1") + " mm for " + od + " mm");
                Assert.That(Math.Abs(fit.Axis[0]), Is.GreaterThan(0.9995), line[0] + " runs east");
                Assert.That(fit.Length, Is.EqualTo(12).Within(0.5), line[0] + " is followed to both ends");
                var a = _q.ToFile(fit.A);
                Assert.That(a[1], Is.EqualTo(y).Within(0.01));
                Assert.That(a[2], Is.EqualTo(z).Within(0.01));
                var nominal = CloudFit.Nominal(measured);
                Assert.That(nominal.Name, Is.EqualTo((string)line[0]));
                Assert.That(nominal.Insulated, Is.False);
            }
        }

        [Test]
        public void AVesselADrumATankAndTheGroundAreMeasured()
        {
            var shell = CloudFit.Cylinder(_q, Click(Station1, new[] { 0.0, 0, 3.0 }));
            Assert.That(shell, Is.Not.Null);
            Assert.That(shell.Radius, Is.EqualTo(1.0).Within(0.02));
            Assert.That(shell.Lean, Is.LessThan(0.5), "the vessel stands upright");
            Assert.That(shell.Length, Is.EqualTo(6.0).Within(0.3));
            Assert.That(_q.ToFile(shell.A)[2], Is.EqualTo(0.5).Within(0.15), "the lower end, as far as the scanner saw it");
            Assert.That(shell.Coverage, Is.GreaterThan(0.6), "seen from both sides");

            var drum = CloudFit.Cylinder(_q, Click(Station1, new[] { 6.0, -3, 1.5 }));
            Assert.That(drum, Is.Not.Null);
            Assert.That(drum.Radius, Is.EqualTo(0.75).Within(0.015));
            Assert.That(drum.Lean, Is.GreaterThan(89.5), "the drum lies down");
            Assert.That(drum.Length, Is.EqualTo(4.0).Within(0.3));

            var tank = CloudFit.Sphere(_q, Click(Station1, new[] { -7.0, -3, 2.5 }));
            Assert.That(tank, Is.Not.Null);
            Assert.That(tank.Radius, Is.EqualTo(2.0).Within(0.02));
            var c = _q.ToFile(tank.Centre);
            Assert.That(c[0], Is.EqualTo(-7).Within(0.02));
            Assert.That(c[1], Is.EqualTo(-3).Within(0.02));
            Assert.That(c[2], Is.EqualTo(2.5).Within(0.02));

            var ground = CloudFit.Plane(_q, Click(Station1, new[] { 3.0, -5, 0.0 }));
            Assert.That(ground, Is.Not.Null);
            Assert.That(ground.Tilt, Is.LessThan(0.3));
            Assert.That(_q.ToFile(ground.Point)[2], Is.EqualTo(0).Within(0.005));
            Assert.That(ground.Rms, Is.LessThan(0.004));

            // a click on the ground is not a cylinder, and one on the shell is not a sphere
            Assert.That(CloudFit.Cylinder(_q, Click(Station1, new[] { 3.0, -5, 0.0 })), Is.Null);
            Assert.That(CloudFit.Sphere(_q, Click(Station1, new[] { 0.0, 0, 3.0 })), Is.Null);
        }

        [Test]
        public void ALineIsFollowedThroughItsBends()
        {
            var seed = Click(Station1, new[] { -2.2, -2.5, 3.0 }, 0.004);
            var line = CloudFit.Follow(_q, seed);
            Assert.That(line, Is.Not.Null);
            Assert.That(line.Runs, Has.Count.EqualTo(3), "up, east and south");
            Assert.That(2000 * line.Radius, Is.EqualTo(168.3).Within(3.4));
            Assert.That(CloudFit.Nominal(2000 * line.Radius).Name, Is.EqualTo("6\""));
            // 2.7 m up, 2.5 m east and 3 m south, less what the scanner did not see at the ends
            Assert.That(line.Length, Is.EqualTo(8.2).Within(0.35));
            Assert.That(line.Path, Has.Count.EqualTo(4));
            var corners = line.Path.Select(p => _q.ToFile(p)).ToList();
            // the path may come out from either end
            if (corners[0][2] > 2) corners.Reverse();
            Assert.That(corners[1][0], Is.EqualTo(-3.5).Within(0.03));
            Assert.That(corners[1][1], Is.EqualTo(-2.5).Within(0.03));
            Assert.That(corners[1][2], Is.EqualTo(3.0).Within(0.03));
            Assert.That(corners[2][0], Is.EqualTo(-1.0).Within(0.03));
            Assert.That(corners[2][1], Is.EqualTo(-2.5).Within(0.03));
            Assert.That(corners[2][2], Is.EqualTo(3.0).Within(0.03));
        }

        [Test]
        public void AMeasuredDiameterGivesItsNominalSizeOrAsksForTheInsulation()
        {
            Assert.That(CloudFit.Nominal(168.9).Name, Is.EqualTo("6\""));
            Assert.That(CloudFit.Nominal(59.1).Name, Is.EqualTo("2\""));
            Assert.That(CloudFit.Nominal(21.0).Name, Is.EqualTo("1/2\""));
            Assert.That(CloudFit.Nominal(1221).Name, Is.EqualTo("48\""));
            Assert.That(CloudFit.Nominal(168.9).Insulated, Is.False);

            // 4" with 50 mm of insulation measures 214.3 mm, which is no bare size
            var m = CloudFit.Nominal(214.3);
            Assert.That(m.Insulated, Is.True);
            Assert.That(m.Name, Is.EqualTo("4\""));
            Assert.That(m.Insulation, Is.EqualTo(50));
            Assert.That(m.Text(), Is.EqualTo("4\" with 50 mm of insulation"));
            // 248 mm is 6" with 40 mm, and also 3" with 80 mm: the other is offered
            m = CloudFit.Nominal(248.3);
            Assert.That(m.Insulated, Is.True);
            Assert.That(m.Name, Is.EqualTo("6\""));
            Assert.That(m.Insulation, Is.EqualTo(40));
            Assert.That(m.Others.Select(x => x.Text()), Does.Contain("3\" with 80 mm of insulation"));
            // 8" with 50 mm measures 319 mm, which is within 2 % of a bare 12": the bare size wins
            Assert.That(CloudFit.Nominal(319.1).Name, Is.EqualTo("12\""));
        }

        // ---- the link of the 3D window ----

        static JObject Wait(List<JObject> sent, string type, int seconds = 120)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    var m = sent.LastOrDefault(x => (string)x["type"] == type && (string)x["state"] != "importing");
                    if (m != null) return m;
                }
                System.Threading.Thread.Sleep(20);
            }
            return null;
        }

        /// <summary>Sends a command whose answer comes later, and waits for that answer.</summary>
        static JObject Ask(FlowsheetLink link, List<JObject> sent, JObject message, string answer)
        {
            lock (sent) sent.Clear();
            link.Handle(message);
            var m = Wait(sent, answer);
            Assert.That(m, Is.Not.Null, "DWSIM answers " + (string)message["type"] + " with " + answer);
            return m;
        }

        static JObject Do(FlowsheetLink link, JObject message)
        {
            var answer = link.Handle(message);
            Assert.That((string)answer["type"], Is.Not.EqualTo(SceneProtocol.Error), (string)answer["message"]);
            return answer;
        }

        [Test]
        public void TheWindowClicksMeasuresAndMakesObjectsFromTheCloud()
        {
            var root = CloudStore.CacheRoot;
            CloudStore.CacheRoot = Path.Combine(_dir, "cache");
            var fs = Flowsheet.Create("cloud measure");
            var link = new FlowsheetLink(fs.Inner);
            try
            {
                var path = Path.Combine(_dir, "yard.e57");
                PointCloudWriter.Write(path, Yard());
                var sent = new List<JObject>();
                link.MessageSent += m => { lock (sent) sent.Add(m); };
                var status = Ask(link, sent, new JObject { ["type"] = SceneProtocol.CloudImport, ["path"] = path }, SceneProtocol.CloudStatus);
                Assert.That((string)status["state"], Is.EqualTo("done"), (string)status["message"]);
                var cloud = CloudStore.Load(fs.Inner).Clouds.Single();
                // the yard was moved to the origin of the plant: a place of the yard in the plant
                Func<double[], double[]> plant = p => CloudScene.ToPlant(cloud.Place, p[0], p[1], p[2]);
                Func<double[], double[], JObject> click = (from, toward) =>
                {
                    double[] o = plant(from), t = plant(toward);
                    return Ask(link, sent, new JObject
                    {
                        ["type"] = SceneProtocol.CloudPick, ["ref"] = "c1",
                        ["origin"] = new JArray(o[0], o[1], o[2]), ["dir"] = new JArray(t[0] - o[0], t[1] - o[1], t[2] - o[2]),
                        ["width"] = 0.01, ["widening"] = 0
                    }, SceneProtocol.CloudPicked);
                };
                Func<string, JObject, JObject> fit = (kind, picked) => Ask(link, sent, new JObject
                {
                    ["type"] = SceneProtocol.CloudFit, ["id"] = picked["id"], ["kind"] = kind, ["point"] = picked["point"]
                }, SceneProtocol.CloudFitted);

                // a click on the vessel
                var hit = click(Station1, new[] { 0.0, 0, 3.0 });
                Assert.That((string)hit["ref"], Is.EqualTo("c1"));
                Assert.That((string)hit["id"], Is.EqualTo(cloud.Id));
                var at = hit["point"].Select(v => (double)v).ToArray();
                var axis = plant(new[] { 0.0, 0, 0 });
                Assert.That(Math.Sqrt(Math.Pow(at[0] - axis[0], 2) + Math.Pow(at[1] - axis[1], 2)), Is.EqualTo(1.0).Within(0.01));

                // the cut of the window hides the vessel: the same click lands behind it, or nowhere
                var o1 = plant(Station1);
                var cut = Ask(link, sent, new JObject
                {
                    ["type"] = SceneProtocol.CloudPick, ["origin"] = new JArray(o1[0], o1[1], o1[2]), ["dir"] = new JArray(0.0, 7, 1.2),
                    ["width"] = 0.01, ["low"] = axis[2] + 20
                }, SceneProtocol.CloudPicked);
                Assert.That(cut["point"].Type, Is.EqualTo(JTokenType.Null));

                // the shell, and a vessel made from it
                var shell = fit("cylinder", hit);
                Assert.That((bool)shell["ok"], Is.True, (string)shell["message"]);
                Assert.That((double)shell["radius"], Is.EqualTo(1.0).Within(0.02));
                Assert.That((double)shell["length"], Is.EqualTo(6.0).Within(0.3));
                Assert.That((double)shell["lean"], Is.LessThan(0.5));
                var made = Do(link, new JObject { ["type"] = SceneProtocol.CloudCreate, ["fit"] = shell, ["objectType"] = "Vessel", ["tag"] = "V-100" });
                Assert.That((string)made["type"], Is.EqualTo(SceneProtocol.CloudCreated));
                Assert.That((bool)made["created"], Is.True);
                Assert.That((string)made["text"], Does.Contain("V-100 was made from the cylinder"));
                var id = (string)made["id"];
                var vessel = (DWSIM.UnitOperations.UnitOperations.Vessel)fs.Inner.SimulationObjects[id];
                Assert.That(vessel.GraphicObject.Tag, Is.EqualTo("V-100"));
                Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(2000).Within(40), "the diameter, mm");
                Assert.That(vessel.Dimensions[1].Value, Is.EqualTo(6.0).Within(0.3), "the length, m");
                Assert.That(Convert.ToInt32(vessel.GetDynamicProperty("Vessel Orientation")), Is.EqualTo(0));
                var place = PlantLayout.Load(fs.Inner)[id];
                Assert.That(place.X, Is.EqualTo(1000 * axis[0]).Within(20));
                Assert.That(place.Y, Is.EqualTo(1000 * axis[1]).Within(20));
                var size = PlantSizes.Load(fs.Inner)[id];
                Assert.That(size.From3D, Is.True);
                Assert.That(place.Z + size.H, Is.EqualTo(1000 * plant(new[] { 0.0, 0, 6.5 })[2]).Within(150), "the top of the item is where the scan has the top of the shell");
                var kept = CloudStore.Load(fs.Inner).Fits.Single();
                Assert.That(kept.Object, Is.EqualTo(id));
                Assert.That(kept.Cloud, Is.EqualTo(cloud.Id));
                // what is kept is in the frame of the file, where the vessel stands on the origin
                Assert.That(kept.A[0], Is.EqualTo(0).Within(0.02));
                Assert.That(kept.Radius, Is.EqualTo(1.0).Within(0.02));

                // one undo takes the vessel and what was kept away
                Do(link, new JObject { ["type"] = SceneProtocol.Undo });
                Assert.That(fs.Inner.SimulationObjects.ContainsKey(id), Is.False);
                Assert.That(CloudStore.Load(fs.Inner).Fits, Is.Null);
                Assert.That(CloudStore.Load(fs.Inner).Clouds, Has.Count.EqualTo(1));

                // the drum lies down: the vessel made without a type lies down as well
                var drum = fit("cylinder", click(Station1, new[] { 6.0, -3, 1.5 }));
                Assert.That((bool)drum["ok"], Is.True, (string)drum["message"]);
                made = Do(link, new JObject { ["type"] = SceneProtocol.CloudCreate, ["fit"] = drum });
                vessel = (DWSIM.UnitOperations.UnitOperations.Vessel)fs.Inner.SimulationObjects[(string)made["id"]];
                Assert.That(Convert.ToInt32(vessel.GetDynamicProperty("Vessel Orientation")), Is.EqualTo(1));
                Assert.That(vessel.Dimensions[0].Value, Is.EqualTo(1500).Within(30));
                Assert.That(vessel.Dimensions[1].Value, Is.EqualTo(4.0).Within(0.3));
                place = PlantLayout.Load(fs.Inner)[(string)made["id"]];
                var middle = plant(new[] { 6.0, -3, 1.5 });
                Assert.That(place.X, Is.EqualTo(1000 * middle[0]).Within(150));
                Assert.That(place.Y, Is.EqualTo(1000 * middle[1]).Within(20));
                Assert.That(place.Rot % 180, Is.EqualTo(0), "it lies east to west");
                size = PlantSizes.Load(fs.Inner)[(string)made["id"]];
                Assert.That(place.Z + size.H, Is.EqualTo(1000 * (middle[2] + 0.75)).Within(30));

                // the spherical tank goes to a tank the window added before
                var tankId = (string)Do(link, new JObject { ["type"] = SceneProtocol.Add, ["objectType"] = "Tank", ["tag"] = "T-300", ["x"] = 0, ["y"] = 0, ["z"] = 0 })["id"];
                var ball = fit("sphere", click(Station1, new[] { -7.0, -3, 2.5 }));
                Assert.That((bool)ball["ok"], Is.True, (string)ball["message"]);
                Assert.That((double)ball["radius"], Is.EqualTo(2.0).Within(0.02));
                made = Do(link, new JObject { ["type"] = SceneProtocol.CloudCreate, ["fit"] = ball, ["id"] = tankId });
                Assert.That((bool)made["created"], Is.False);
                Assert.That((string)made["text"], Does.Contain("T-300 took the sphere"));
                place = PlantLayout.Load(fs.Inner)[tankId];
                middle = plant(new[] { -7.0, -3, 2.5 });
                Assert.That(place.X, Is.EqualTo(1000 * middle[0]).Within(20));
                Assert.That(place.Y, Is.EqualTo(1000 * middle[1]).Within(20));
                size = PlantSizes.Load(fs.Inner)[tankId];
                Assert.That(size.L, Is.EqualTo(4000).Within(40));
                Assert.That(size.W, Is.EqualTo(4000).Within(40));
                Assert.That(place.Z + size.H, Is.EqualTo(1000 * (middle[2] + 2)).Within(40));
                Assert.That(CloudStore.Load(fs.Inner).Fits, Has.Count.EqualTo(2));

                // a line of the rack, with its nominal size, and the line with bends
                var pipe = fit("cylinder", click(Station2, new[] { 1.0, 3.9, 2.6 }));
                Assert.That((bool)pipe["ok"], Is.True, (string)pipe["message"]);
                Assert.That((string)pipe["nominal"]["name"], Is.EqualTo("8\""));
                Assert.That((bool)pipe["nominal"]["insulated"], Is.False);
                var line = fit("line", click(Station1, new[] { -2.2, -2.5, 3.0 }));
                Assert.That((bool)line["ok"], Is.True, (string)line["message"]);
                Assert.That((JArray)line["path"], Has.Count.EqualTo(4));
                Assert.That((string)line["nominal"]["name"], Is.EqualTo("6\""));
                Assert.That((double)line["length"], Is.EqualTo(8.2).Within(0.35));

                // the ground, and a click that is not on a cylinder
                var ground = fit("plane", click(Station1, new[] { 3.0, -5, 0.0 }));
                Assert.That((bool)ground["ok"], Is.True, (string)ground["message"]);
                Assert.That((double)ground["tilt"], Is.LessThan(0.3));
                Assert.That((double)ground["point"][2], Is.EqualTo(axis[2]).Within(0.005));
                var none = fit("cylinder", click(Station1, new[] { 3.0, -5, 0.0 }));
                Assert.That((bool)none["ok"], Is.False);
                Assert.That((string)none["message"], Does.Contain("do not make a cylinder"));

                // the cloud is moved 10 m east and turned a quarter: the same shell is found where it went
                var off = cloud.Place.Offset;
                Do(link, new JObject { ["type"] = SceneProtocol.CloudPlace, ["id"] = cloud.Id, ["off"] = new JArray(off[0] + 10, off[1], off[2]), ["rot"] = 90 });
                cloud = CloudStore.Load(fs.Inner).Clouds.Single();
                Assert.That(cloud.Place.Rotation, Is.EqualTo(90));
                var movedAxis = plant(new[] { 0.0, 0, 0 });
                Assert.That(movedAxis[0], Is.EqualTo(axis[0] + 10).Within(1e-6));
                shell = fit("cylinder", click(Station1, new[] { 0.0, 0, 3.0 }));
                Assert.That((bool)shell["ok"], Is.True, (string)shell["message"]);
                Assert.That((double)shell["a"][0], Is.EqualTo(movedAxis[0]).Within(0.03));
                Assert.That((double)shell["a"][1], Is.EqualTo(movedAxis[1]).Within(0.03));
                Do(link, new JObject { ["type"] = SceneProtocol.Undo });
                Assert.That(CloudStore.Load(fs.Inner).Clouds.Single().Place.Rotation, Is.EqualTo(0));
            }
            finally
            {
                link.Dispose();
                System.Threading.Thread.Sleep(300);
                CloudStore.CacheRoot = root;
            }
        }
    }
}
