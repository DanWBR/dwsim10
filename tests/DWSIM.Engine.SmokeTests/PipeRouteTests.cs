using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Drawing.SkiaSharp.PlantDesigner;
using DWSIM.GlobalSettings;
using DWSIM.UnitOperations.UnitOperations.Auxiliary.Pipe;
using NUnit.Framework;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// The route of a pipe segment in the 2.5D profile designer: the profile drawn as legs and fittings, and the drawing
    /// back to the profile.
    /// </summary>
    [TestFixture]
    public class PipeRouteTests
    {
        [OneTimeSetUp]
        public void Setup()
        {
            Settings.AutomationMode = true;
            Settings.InspectorEnabled = false;
            Settings.CultureInfo = "en";
        }

        static PipeSection Straight(double length, double rise, int quantity = 1, int increments = 10, double azimuth = 0.0)
        {
            return new PipeSection { TipoSegmento = "Tubulaosimples", Quantidade = quantity, Incrementos = increments, Material = "Carbon Steel", Comprimento = length, Elevacao = rise, DE = 4.5, DI = 4.026, Azimuth = azimuth, PipeWallRugosity = 1e-4 };
        }

        static PipeSection Fitting(string type)
        {
            return new PipeSection { TipoSegmento = type, Quantidade = 1, Incrementos = 1, Material = "Carbon Steel", DE = 4.5, DI = 4.026 };
        }

        /// <summary>A profile as older versions wrote it: no directions, a change of slope without a bend, a vertical run
        /// of two repetitions and a fixed pressure drop, which the profile keeps in the inner diameter (Pa).</summary>
        static void FillOldProfile(PipeProfile p)
        {
            p.Sections.Clear();
            var list = new List<PipeSection>
            {
                Straight(10.0, 0.0),
                Fitting("Elbow 90 dg [0]"),
                Straight(5.0, 5.0, 2),
                Fitting("Gate Valve (Open) [6]"),
                Straight(20.0, -2.0, 1, 25),
                Straight(8.0, 0.0),
                new PipeSection { TipoSegmento = "Fixed Delta-P [27]", Quantidade = 1, Incrementos = 1, Material = "Carbon Steel", DE = 0.0, DI = 1234.0 },
            };
            int k = 1;
            foreach (var s in list) { s.Indice = k; p.Sections.Add(k++, s); }
            p.Status = PipeEditorStatus.OK;
        }

        static string Describe(PipeProfile p)
        {
            return string.Join(" | ", p.Sections.Values.Select(s => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} x{1} L={2:R} dz={3:R} az={4:R} n={5} DE={6:R}", s.TipoSegmento, s.Quantidade, s.Comprimento, s.Elevacao, s.Azimuth, s.Incrementos, s.DE)));
        }

        [Test]
        public void AnOldProfileComesBackUnchanged()
        {
            var p = new PipeProfile();
            FillOldProfile(p);
            string before = Describe(p);

            var d = p.ToDrawing();
            // 1 + 2 + 1 + 1 legs, three fittings, the inlet and the outlet tagged
            Assert.That(d.Legs.Count, Is.EqualTo(5));
            Assert.That(d.Items.Count, Is.EqualTo(3));
            Assert.That(d.Vertices.Count(v => v.Tag == PipeRoute.InletTag), Is.EqualTo(1));
            Assert.That(d.Vertices.Count(v => v.Tag == PipeRoute.OutletTag), Is.EqualTo(1));
            // along X with the elevations: 10 + 0 + 0 + sqrt(400 - 4) + 8 m in plan, 10 - 2 m up
            V3 min, max;
            d.Bounds(out min, out max);
            Assert.That(max.X - min.X, Is.EqualTo(18.0 + Math.Sqrt(396.0)).Within(1e-9));
            Assert.That(max.Z - min.Z, Is.EqualTo(10.0).Within(1e-9));

            var rep = new RouteReport();
            Assert.That(p.ApplyDrawing(d, rep), Is.True, rep.ToString());
            Assert.That(rep.ElbowsAdded, Is.EqualTo(0), "the corners the profile had keep their fittings as they were");
            Assert.That(Describe(p), Is.EqualTo(before));
            Assert.That(p.Sections[7].DI, Is.EqualTo(1234.0), "the fixed pressure drop keeps its drop");
            Assert.That(p.Sections[1].PipeWallRugosity, Is.EqualTo(1e-4), "a section keeps the data the route doesn't carry");
        }

        [Test]
        public void ARouteDrawnFromScratchBecomesSectionsWithElbows()
        {
            // drawn as a user would: 10 m east, 3 m up, 4 m north, then a valve on the last point
            var d = new PlantDrawing();
            d.Pen = new PipePen { OuterDiameterM = 0.1143, InnerDiameterM = 0.1023, Material = "Stainless Steel" };
            var a = d.AddVertex(new V3(2, 3, 1));
            var b = d.AddVertex(new V3(12, 3, 1));
            var c = d.AddVertex(new V3(12, 3, 4));
            var e = d.AddVertex(new V3(12, 7, 4));
            d.AddLeg(a.Id, b.Id); d.AddLeg(b.Id, c.Id); d.AddLeg(c.Id, e.Id);
            d.AddItem(e.Id, "Globe Valve [7]");

            var p = new PipeProfile();
            var rep = new RouteReport();
            Assert.That(p.ApplyDrawing(d, rep), Is.True, rep.ToString());
            TestContext.Out.WriteLine(Describe(p));
            Assert.That(rep.ElbowsAdded, Is.EqualTo(2));
            var s = p.Sections.Values.ToList();
            Assert.That(s.Select(x => x.TipoSegmento), Is.EqualTo(new[] { "Tubulaosimples", "Elbow 90 dg [0]", "Tubulaosimples", "Elbow 90 dg [0]", "Tubulaosimples", "Globe Valve [7]" }));
            Assert.That(s[0].Comprimento, Is.EqualTo(10.0)); Assert.That(s[0].Azimuth, Is.EqualTo(0.0)); Assert.That(s[0].Incrementos, Is.EqualTo(10));
            Assert.That(s[2].Comprimento, Is.EqualTo(3.0)); Assert.That(s[2].Elevacao, Is.EqualTo(3.0)); Assert.That(s[2].Incrementos, Is.EqualTo(5));
            Assert.That(s[4].Comprimento, Is.EqualTo(4.0)); Assert.That(s[4].Azimuth, Is.EqualTo(90.0));
            Assert.That(s[0].DE, Is.EqualTo(4.5).Within(1e-9)); Assert.That(s[0].Material, Is.EqualTo("Stainless Steel"));
            Assert.That(new[] { p.StartX, p.StartY, p.StartZ }, Is.EqualTo(new[] { 2.0, 3.0, 1.0 }));

            // and the drawing of the new profile has the same points
            var again = p.ToDrawing();
            var pts = again.Vertices.Select(v => v.P.ToString()).OrderBy(x => x).ToList();
            Assert.That(pts, Is.EqualTo(new[] { a, b, c, e }.Select(v => v.P.ToString()).OrderBy(x => x).ToList()));
        }

        [Test]
        public void ADrawingThatIsNotOneLineLeavesTheProfileAsItWas()
        {
            var p = new PipeProfile();
            FillOldProfile(p);
            string before = Describe(p);

            var tee = p.ToDrawing();
            var v = tee.Vertices.First(x => x.Tag == PipeRoute.OutletTag);
            var w = tee.AddVertex(new V3(v.P.X, v.P.Y + 5, v.P.Z));
            var u = tee.Vertices.First(x => tee.Degree(x.Id) == 2);
            tee.AddLeg(u.Id, w.Id);
            var rep = new RouteReport();
            Assert.That(p.ApplyDrawing(tee, rep), Is.False);
            Assert.That(rep.Errors.Single(), Does.Contain("branches"));
            Assert.That(Describe(p), Is.EqualTo(before));

            var apart = p.ToDrawing();
            apart.RemoveLeg(apart.Legs[2]);
            rep = new RouteReport();
            Assert.That(p.ApplyDrawing(apart, rep), Is.False);
            Assert.That(rep.Errors.Single(), Does.Contain("more than one piece"));
            Assert.That(Describe(p), Is.EqualTo(before));
        }

        [Test]
        public void AMovedPointChangesOnlyItsSections()
        {
            var p = new PipeProfile();
            FillOldProfile(p);
            var d = p.ToDrawing();
            // the outlet goes 6 m north: the last straight turns and keeps its length in plan plus the move
            var outlet = d.Vertices.First(x => x.Tag == PipeRoute.OutletTag);
            outlet.P = new V3(outlet.P.X, outlet.P.Y + 6.0, outlet.P.Z);
            var rep = new RouteReport();
            Assert.That(p.ApplyDrawing(d, rep), Is.True, rep.ToString());
            TestContext.Out.WriteLine(Describe(p));
            var last = p.Sections.Values.Where(s => s.TipoSegmento == "Tubulaosimples").Last();
            Assert.That(last.Comprimento, Is.EqualTo(10.0).Within(1e-9));
            Assert.That(last.Azimuth, Is.EqualTo(Math.Atan2(6.0, 8.0) * 180.0 / Math.PI).Within(1e-6));
            Assert.That(rep.ElbowsAdded, Is.EqualTo(0), "the corner between two sections that already followed each other stays as it was");
            Assert.That(p.Sections.Values.First(s => s.TipoSegmento == "Tubulaosimples" && s.Quantidade == 2).Comprimento, Is.EqualTo(5.0));
        }

        [Test]
        public void TheDirectionsAndTheStartAreSavedWithTheProfile()
        {
            var p = new PipeProfile();
            FillOldProfile(p);
            p.Sections[1].Azimuth = 135.0;
            p.StartX = 4.0; p.StartY = -2.5; p.StartZ = 7.0;
            var q = p.CloneXML();
            Assert.That(q.Sections[1].Azimuth, Is.EqualTo(135.0));
            Assert.That(new[] { q.StartX, q.StartY, q.StartZ }, Is.EqualTo(new[] { 4.0, -2.5, 7.0 }));
            Assert.That(Describe(q), Is.EqualTo(Describe(p)));
        }

        [Test]
        public void TheCalculationIsTheSameAfterTheRouteGoesThroughTheDesigner()
        {
            var fs = Flowsheet.Create("PipeRoute").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("feed").At(300.0.Kelvin(), 5e5.Pascal()).WithMassFlow(20.0.KgPerSecond());
            var outlet = fs.AddMaterialStream("out");
            var pipe = fs.AddPipe("LINE").ConnectFeed(feed, 0).ConnectProduct(outlet, 0);
            FillOldProfile(pipe.HydraulicProfile);
            // the fixed pressure drop of the old profile would hide the rest: a small one
            pipe.HydraulicProfile.Sections[7].DI = 100.0;
            Assert.That(fs.TrySolve(), Is.Empty);
            double dp = pipe.Object.DeltaP.GetValueOrDefault();
            Assert.That(dp, Is.Not.EqualTo(0.0));

            var rep = new RouteReport();
            Assert.That(pipe.HydraulicProfile.ApplyDrawing(pipe.HydraulicProfile.ToDrawing(), rep), Is.True, rep.ToString());
            Assert.That(fs.TrySolve(), Is.Empty);
            Assert.That(pipe.Object.DeltaP.GetValueOrDefault(), Is.EqualTo(dp).Within(1e-9 * Math.Abs(dp)));
        }
        [Test]
        public void DirectionsInWordsGiveTheirAzimuths()
        {
            double az; int v;
            Assert.That(PipeRouteText.ParseDirection("E", out az, out v) && az == 0 && v == 0);
            Assert.That(PipeRouteText.ParseDirection("north-east", out az, out v) && Math.Abs(az - 45) < 1e-9);
            Assert.That(PipeRouteText.ParseDirection("SW", out az, out v) && Math.Abs(az - 225) < 1e-9);
            Assert.That(PipeRouteText.ParseDirection("-Y", out az, out v) && Math.Abs(az - 270) < 1e-9);
            Assert.That(PipeRouteText.ParseDirection("30", out az, out v) && Math.Abs(az - 30) < 1e-9);
            Assert.That(PipeRouteText.ParseDirection("up", out az, out v) && v == 1);
            Assert.That(PipeRouteText.ParseDirection("down", out az, out v) && v == -1);
            Assert.That(PipeRouteText.ParseDirection("sideways", out az, out v), Is.False);
            Assert.That(PipeRouteText.Compass(90), Is.EqualTo("north"));
            Assert.That(PipeRouteText.Compass(-45), Is.EqualTo("south-east"));
            Assert.That(PipeRouteText.Compass(30), Is.EqualTo("azimuth 30 deg"));
        }

        static RouteSection Leg(double length, double rise, double azimuth, int key = 0)
        {
            return new RouteSection { Key = key, Length = length, Rise = rise, Azimuth = azimuth, OuterDiameter = 0.1143, InnerDiameter = 0.10226 };
        }

        [Test]
        public void ElbowsGoOnlyAtTheNewCornersWithoutABend()
        {
            var route = new List<RouteSection>
            {
                Leg(3, 0, 0), Leg(4, 4, 0), new RouteSection { Type = "Gate Valve (Open) [6]" }, Leg(20, 0, 90), Leg(5, 0, 90),
                new RouteSection { Type = "Elbow 45 dg [1]" }, Leg(2, 0, 45), Leg(6, 0, 0),
            };
            Assert.That(PipeRouteText.AddElbows(route, null), Is.EqualTo(3));
            Assert.That(string.Join(",", route.Select(s => s.IsStraight ? "S" : PipeRoute.ShortName(s.Type))),
                Is.EqualTo("S,Elbow 90 dg,S,Gate Valve (Open),Elbow 90 dg,S,S,Elbow 45 dg,S,Elbow 45 dg,S"));
            Assert.That(route[1].InnerDiameter, Is.EqualTo(0.10226));

            // a corner the profile already had (an old profile that changes slope without a bend) stays as it was
            var old = new List<RouteSection> { Leg(10, 0, 0, 1), Leg(5, 5, 0, 2) };
            var again = old.Select(s => s.Clone()).ToList();
            Assert.That(PipeRouteText.AddElbows(again, PipeRouteText.Corners(old)), Is.EqualTo(0));
        }

        [Test]
        public void TheWalkGivesTheEndAndTheLevelRuns()
        {
            var route = new List<RouteSection> { Leg(3, 0, 0), Leg(4, 4, 0), Leg(10, 0, 90, 0), Leg(10, 0, 90), Leg(3, -3, 90), Leg(5, 0, 0) };
            route[3].Quantity = 2;
            var runs = PipeRouteText.Walk(route, new V3(10, 5, 1));
            Assert.That(runs.Count, Is.EqualTo(7));
            Assert.That(V3.Distance(runs.Last().To, new V3(18, 35, 2)), Is.LessThan(1e-9));
            Assert.That(runs[1].Heading, Is.EqualTo("up"));
            var levels = PipeRouteText.LevelRuns(runs, 1);
            Assert.That(levels.Count, Is.EqualTo(3));
            Assert.That(levels[1].Elevation, Is.EqualTo(4).Within(1e-9));
            Assert.That(levels[1].Length, Is.EqualTo(30).Within(1e-9));
            Assert.That(PipeRouteText.Check(route), Is.Empty);
            route[0].Rise = 4;
            Assert.That(PipeRouteText.Check(route).Single(), Does.Contain("can't be larger than the length"));
        }
    }
}
