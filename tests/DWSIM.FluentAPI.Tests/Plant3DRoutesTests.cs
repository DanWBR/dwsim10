using System;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft.Assistant;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// The assistant's routes for the DWSIM 3D window (<c>/api/ext/plant3d/...</c>), called the way
    /// the assistant extension calls them. The window itself only opens in
    /// <see cref="TheWindowOpensMovesAndShowsWhatTheModelAsks"/>, when DWSIM_GODOT names a Godot
    /// console build (the project folder of the window is found from the repository).
    /// </summary>
    [TestFixture]
    public class Plant3DRoutesTests
    {
        static Flowsheet PumpAndHeater()
        {
            var fs = Flowsheet.Create("3D routes").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("1").At(300.Kelvin(), 101325.0.Pascal()).WithMassFlow(10.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            var s3 = fs.AddMaterialStream("3");
            fs.AddPump("P-1").ConnectFeed(feed, 0).ConnectProduct(s2, 0);
            fs.AddHeater("E-1").ConnectFeed(s2, 0).ConnectProduct(s3, 0);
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
        public void TheAssistantExtensionFindsTheRoutes()
        {
            // the assistant scans the loaded extenders for a public static RoutePrefix and Handle(IFlowsheet, string, string, string, Action)
            Assert.That(Plant3DRoutes.RoutePrefix, Is.EqualTo("plant3d"));
            var m = typeof(Plant3DRoutes).GetMethod("Handle", new[] { typeof(DWSIM.Interfaces.IFlowsheet), typeof(string), typeof(string), typeof(string), typeof(Action) });
            Assert.That(m, Is.Not.Null);
            Assert.That(m.ReturnType, Is.EqualTo(typeof(string)));
            Assert.That(typeof(Plant3DRoutes).Assembly.GetName().Name, Does.Contain("Extensions"), "the assistant only scans assemblies named *Extensions*");
        }

        [Test]
        public void InspectListsTheEquipmentWithItsPlaceInMetres()
        {
            var fs = PumpAndHeater();
            var a = Call(fs, "inspect");
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That((bool)a["window_open"], Is.False);
            var tags = a["equipment"].Select(e => (string)e["tag"]).ToList();
            Assert.That(tags, Is.SupersetOf(new[] { "P-1", "E-1" }));
            var p1 = Plant3D.Of(fs.Inner).Where("P-1");
            var row = a["equipment"].First(e => (string)e["tag"] == "P-1");
            Assert.That((double)row["x_m"], Is.EqualTo(p1.X).Within(0.01));
            Assert.That((double)row["y_m"], Is.EqualTo(p1.Y).Within(0.01));
            Assert.That((string)row["type"], Is.Not.Empty);
            Assert.That(a["views"].Count(), Is.EqualTo(9));
            Assert.That((string)a["site"]["terrain"], Is.EqualTo("flat"));
        }

        [Test]
        public void PinsAndMarksAreKeptForTheWindow()
        {
            var fs = PumpAndHeater();
            Assert.That(Ok(Call(fs, "pin", new { tag = "E-1", text = "Check the outlet" })), Is.True);
            Assert.That(Ok(Call(fs, "pin", new { tag = "P-1" })), Is.True);
            var pins = Call(fs, "inspect")["pins"];
            Assert.That(pins.Select(p => (string)p["tag"] + "=" + (string)p["text"]), Is.EquivalentTo(new[] { "E-1=Check the outlet", "P-1=P-1" }));
            Assert.That(Ok(Call(fs, "pin", new { tag = "P-1", remove = true })), Is.True);
            Assert.That(Call(fs, "inspect")["pins"].Select(p => (string)p["tag"]), Is.EquivalentTo(new[] { "E-1" }));
            Assert.That(Ok(Call(fs, "clear_pins")), Is.True);
            Assert.That(Call(fs, "inspect")["pins"].Count(), Is.EqualTo(0));

            Assert.That(Ok(Call(fs, "highlight", new { tags = new[] { "E-1" }, color = "#1971c2" })), Is.True);
            Assert.That(Call(fs, "inspect")["highlighted"].Select(t => (string)t), Is.EquivalentTo(new[] { "E-1" }));
            Assert.That(Ok(Call(fs, "highlight", new { tags = new string[0] })), Is.True);
            Assert.That(Call(fs, "inspect")["highlighted"].Count(), Is.EqualTo(0));

            Assert.That(Ok(Call(fs, "select", new { tags = new[] { "P-1" } })), Is.True);
        }

        [Test]
        public void WrongCallsComeBackWithAReason()
        {
            var fs = PumpAndHeater();
            var a = Call(fs, "fly");
            Assert.That((string)a["error"], Is.EqualTo("unknown_route"));
            a = Call(fs, "pin", new { tag = "X-9" });
            Assert.That((string)a["error"], Is.EqualTo("plant3d"));
            Assert.That((string)a["message"], Does.Contain("X-9"));
            a = Call(fs, "look", new { view = "Sideways" });
            Assert.That((string)a["error"], Is.EqualTo("invalid_argument"));
            Assert.That((string)a["message"], Does.Contain("IsoSE"));
            a = Call(fs, "look", new { views = new[] { "IsoSE", "IsoSW", "IsoNW", "IsoNE", "Plan" } });
            Assert.That((string)a["error"], Is.EqualTo("invalid_argument"));
            a = Call(fs, "env", new { weather = "Hail" });
            Assert.That((string)a["error"], Is.EqualTo("invalid_argument"));
            a = Call(fs, "env", new { hour = 21 });
            Assert.That((string)a["error"], Is.EqualTo("plant3d"), "the hour of a closed window");
            a = Call(fs, "view", new { view = "Plan" });
            Assert.That((string)a["error"], Is.EqualTo("plant3d"), "the camera of a closed window");
            Assert.That(JObject.Parse(Plant3DRoutes.Handle(fs.Inner, "POST", "look", "{nope", () => { }))["error"]?.ToString(), Is.EqualTo("invalid_json"));
        }

        static JObject Now(JObject a) => (JObject)a["now"];

        [Test]
        public void TheEquipmentMovesTurnsAndComesBackWithUndo()
        {
            var fs = PumpAndHeater();
            var before = Call(fs, "inspect")["equipment"];
            var start = before.First(e => (string)e["tag"] == "P-1");
            var heater = before.First(e => (string)e["tag"] == "E-1");

            var a = Call(fs, "place", new { tag = "P-1", x = 20.0, y = 5.0 });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That((double)Now(a)["x_m"], Is.EqualTo(20.0).Within(0.01));
            Assert.That((double)Now(a)["y_m"], Is.EqualTo(5.0).Within(0.01));
            Assert.That(a["overlaps"], Is.Null, "P-1 stands alone at 20, 5");

            // the heater keeps its place when the pump moves away
            var still = Plant3D.Of(fs.Inner).Where("E-1");
            Assert.That(still.X, Is.EqualTo((double)heater["x_m"]).Within(0.01), "E-1 east");
            Assert.That(still.Y, Is.EqualTo((double)heater["y_m"]).Within(0.01), "E-1 north");

            a = Call(fs, "move", new { tag = "P-1", dx = 2.0 });
            Assert.That((double)Now(a)["x_m"], Is.EqualTo(22.0).Within(0.01));

            a = Call(fs, "turn", new { tag = "P-1", degrees = 90 });
            Assert.That((int)Now(a)["rotation_deg"], Is.EqualTo(90));
            Assert.That((string)Call(fs, "turn", new { tag = "P-1", degrees = 30 })["error"], Is.EqualTo("invalid_argument"), "30 degrees rounds to no turn");

            Assert.That(Ok(Call(fs, "undo")), Is.True);
            var p1 = Plant3D.Of(fs.Inner).Where("P-1");
            Assert.That(p1.Rotation, Is.EqualTo(0), "the undo took the turn back");
            Assert.That(p1.X, Is.EqualTo(22.0).Within(0.01));
            Assert.That(Ok(Call(fs, "redo")), Is.True);
            Assert.That(Plant3D.Of(fs.Inner).Where("P-1").Rotation, Is.EqualTo(90));

            // on top of the heater, the answer says so
            var e1 = Plant3D.Of(fs.Inner).Where("E-1");
            a = Call(fs, "place", new { tag = "P-1", x = e1.X, y = e1.Y });
            Assert.That(a["overlaps"]?.Select(t => (string)t), Has.Some.Contains("E-1"), a.ToString());

            a = Call(fs, "reset_layout", new { tags = new[] { "P-1" } });
            Assert.That(Ok(a), Is.True);
            p1 = Plant3D.Of(fs.Inner).Where("P-1");
            Assert.That(p1.X, Is.EqualTo((double)start["x_m"]).Within(0.01));
            Assert.That(p1.Y, Is.EqualTo((double)start["y_m"]).Within(0.01));
        }

        [Test]
        public void ANewUnitOperationStandsWhereTheModelPutsIt()
        {
            var fs = PumpAndHeater();
            var units = Call(fs, "palette")["units"];
            Assert.That(units.Select(u => (string)u["type"]), Has.Some.EqualTo("Pump"));
            Assert.That(units.Select(u => (string)u["type"]), Has.None.StartsWith("site:"), "site rooms are built with site_add");
            var a = Call(fs, "add", new { type = "Pump", tag = "P-2", x = 0.0, y = 15.0 });
            Assert.That(Ok(a), Is.True, a.ToString());
            Assert.That((string)Now(a)["tag"], Is.EqualTo("P-2"));
            Assert.That((double)Now(a)["y_m"], Is.EqualTo(15.0).Within(0.01));
            Assert.That(fs.Inner.GetFlowsheetSimulationObject("P-2"), Is.Not.Null, "the pump is in the flowsheet too");
            Assert.That((string)Call(fs, "add", new { type = "Teleporter", tag = "T-1", x = 0.0, y = 0.0 })["error"], Is.EqualTo("invalid_argument"));
        }

        [Test]
        public void TheSiteWaitsForTheWindowUntilItIsMadeOfObjects()
        {
            var fs = PumpAndHeater();
            Assert.That((bool)Call(fs, "inspect")["site"]["automatic"], Is.True);
            var a = Call(fs, "site_add", new { kind = "parking", points = new[] { new[] { 0.0, 20.0 }, new[] { 20.0, 20.0 }, new[] { 20.0, 35.0 }, new[] { 0.0, 35.0 } } });
            Assert.That((string)a["error"], Is.EqualTo("plant3d"));
            Assert.That((string)a["message"], Does.Contain("Open the 3D window"));
            Assert.That(Plant3D.Of(fs.Inner).Site.Objects(), Is.Empty, "nothing was built");
        }

        [Test]
        public void TheSiteIsBuiltMovedTakenAwayAndShapedAndTheFileKeepsIt()
        {
            var fs = PumpAndHeater();
            // what the window does when the build bar first opens, with an empty site of its own
            Plant3D.Of(fs.Inner).Send(new JObject { ["type"] = SceneProtocol.SiteAdopt, ["items"] = new JArray() });

            var cat = Call(fs, "catalog", new { shape = "area" });
            var areaKinds = cat["kinds"].Select(k => (string)k["kind"]).ToList();
            Assert.That(areaKinds, Is.Not.Empty);
            Assert.That(cat["kinds"].All(k => (string)k["shape"] == "area"), Is.True);
            var road = Call(fs, "catalog", new { category = "Roads and paving", shape = "line" })["kinds"].Select(k => (string)k["kind"]).First();
            var building = Call(fs, "catalog", new { category = "Buildings", shape = "point" })["kinds"].Select(k => (string)k["kind"]).First();
            var paving = areaKinds.Contains("parking") ? "parking" : areaKinds.First();
            var treeKind = Call(fs, "catalog", new { category = "Nature", shape = "point" })["kinds"].Select(k => (string)k["kind"]).First();
            var tree = Call(fs, "site_add", new { kind = treeKind, x = 10.0, y = 47.0 });
            Assert.That(Ok(tree), Is.True, tree.ToString());

            var lot = Call(fs, "site_add", new { kind = paving, points = new[] { new[] { 0.0, 40.0 }, new[] { 20.0, 40.0 }, new[] { 20.0, 55.0 }, new[] { 0.0, 55.0 } } });
            Assert.That(Ok(lot), Is.True, lot.ToString());
            Assert.That((double)lot["cost_usd"], Is.GreaterThan(0));
            Assert.That((double)lot["budget_change_usd"], Is.EqualTo((double)lot["cost_usd"]).Within(1.0));
            Assert.That(lot["touches"], Is.Null, "the lot is clear of the plant");
            Assert.That(lot["overlaps_site"]?.Select(o => (string)o["id"]), Is.EquivalentTo(new[] { (string)tree["id"] }), "the tree stands on the new lot");

            var way = Call(fs, "site_add", new { kind = road, points = new[] { new[] { 10.0, 40.0 }, new[] { 10.0, 25.0 } } });
            Assert.That(Ok(way), Is.True, way.ToString());

            var p1 = Plant3D.Of(fs.Inner).Where("P-1");
            var onTop = Call(fs, "site_add", new { kind = building, x = p1.X, y = p1.Y });
            Assert.That(Ok(onTop), Is.True);
            Assert.That(onTop["touches"]?.Select(t => (string)t), Has.Some.Contains("P-1"), onTop.ToString());

            var moved = Call(fs, "site_place", new { id = (string)onTop["id"], x = 40.0, y = 40.0, rotation = 45 });
            Assert.That((double)moved["now"]["x_m"], Is.EqualTo(40.0).Within(0.01));
            Assert.That((int)moved["now"]["rotation_deg"], Is.EqualTo(45));
            Assert.That(moved["touches"], Is.Null);

            var list = Call(fs, "inspect")["site"]["list"].Select(o => (string)o["id"]).ToList();
            Assert.That(list, Is.EquivalentTo(new[] { (string)tree["id"], (string)lot["id"], (string)way["id"], (string)onTop["id"] }));

            var near = Call(fs, "site_list", new { near = new[] { 10.0, 47.0 }, radius = 2.0 });
            Assert.That(near["objects"].Select(o => (string)o["id"]), Is.SupersetOf(new[] { (string)tree["id"], (string)lot["id"] }));
            Assert.That(near["objects"].Select(o => (string)o["id"]), Has.No.Member((string)onTop["id"]));
            var nature = Call(fs, "site_list", new { category = "Nature" });
            Assert.That(nature["objects"].Select(o => (string)o["id"]), Is.EquivalentTo(new[] { (string)tree["id"] }));
            Assert.That(nature["objects"][0]["category"]?.ToString(), Is.EqualTo("Nature"));
            var lotRow = Call(fs, "site_list", new { kind = paving })["objects"].Single();
            Assert.That(lotRow["bounds_m"].Select(v => (double)v), Is.EqualTo(new[] { 0.0, 40.0, 20.0, 55.0 }));

            var t = Call(fs, "terrain", new { action = "raise", x = 60.0, y = 0.0, radius = 10.0, height = 3.0 });
            Assert.That(Ok(t), Is.True, t.ToString());
            Assert.That((double?)t["earthworks_m3"] ?? 0, Is.GreaterThan(0));
            Assert.That((string)Call(fs, "inspect")["site"]["terrain"], Is.EqualTo("shaped"));
            Assert.That(Ok(Call(fs, "terrain", new { action = "water", x = 60.0, y = 30.0, radius = 6.0 })), Is.True);

            // the file keeps it
            var path = Path.Combine(Path.GetTempPath(), "plant3d_routes_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".dwxmz");
            try
            {
                fs.Save(path);
                var back = Flowsheet.Load(path);
                var again = Call(back, "inspect");
                Assert.That(again["site"]["list"].Select(o => (string)o["id"]), Is.EquivalentTo(list));
                Assert.That((string)again["site"]["terrain"], Is.EqualTo("shaped"));
                Assert.That((double)again["site"]["budget_usd_2026"], Is.EqualTo((double)Call(fs, "budget")["budget"]["total"]).Within(1.0));
            }
            finally
            {
                try { File.Delete(path); } catch (Exception) { }
            }

            var gone = Call(fs, "site_remove", new { rect = new[] { -5.0, 38.0, 25.0, 60.0 } });
            Assert.That(gone["removed"].Select(i => (string)i), Is.EquivalentTo(new[] { (string)tree["id"], (string)lot["id"], (string)way["id"] }), gone.ToString());
            Assert.That(Ok(Call(fs, "undo")), Is.True);
            Assert.That(Plant3D.Of(fs.Inner).Site.Objects().Count, Is.EqualTo(4), "the undo brought them back");
            Assert.That(Ok(Call(fs, "site_remove", new { ids = new[] { (string)onTop["id"] } })), Is.True);
            Assert.That(Ok(Call(fs, "terrain", new { action = "clear" })), Is.True);
            Assert.That((string)Call(fs, "inspect")["site"]["terrain"], Is.EqualTo("flat"));
            Assert.That((string)Call(fs, "site_add", new { kind = "castle", x = 0.0, y = 0.0 })["error"], Is.EqualTo("invalid_argument"));
        }

        [Test]
        public void TheWindowsLastStateIsKeptForTheScreenContext()
        {
            var fs = PumpAndHeater();
            var link = Plant3D.Of(fs.Inner).Link;
            Assert.That(link.UiState, Is.Null, "the window has not said anything yet");
            var e1 = fs.Inner.GetFlowsheetSimulationObject("E-1").Name;
            var answer = link.Handle(new JObject
            {
                ["type"] = SceneProtocol.UiState, ["focused"] = true, ["view"] = "IsoSE", ["mode"] = "build",
                ["selected"] = new JArray(e1), ["hour"] = 21.0, ["weather"] = "Rain", ["effect"] = "", ["builder_tool"] = "parking",
                ["editing"] = true
            });
            Assert.That(answer, Is.Null, "ui.state has no answer");
            var st = link.UiState;
            Assert.That((string)st["mode"], Is.EqualTo("build"));
            Assert.That((bool)st["editing"], Is.True);
            Assert.That((string)st["type"], Is.Null);
            Assert.That((double)st["age_s"], Is.LessThan(5));
            Assert.That(st["selected"].Select(t => (string)t), Is.EqualTo(new[] { e1 }));

            // a closed window has no screen context, and the bridge leaves the block out
            var a = Call(fs, "ui_context");
            Assert.That(Ok(a), Is.True);
            Assert.That((bool)a["open"], Is.False);
            var bridge = JObject.Parse(DWSIM.Extensions.AI.Assistant.UIContextRoute.Handle(fs.Inner));
            Assert.That(bridge["viewer3d"], Is.Null, bridge.ToString());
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

        static void Png(JToken image, string what)
        {
            var bytes = Convert.FromBase64String((string)image["png_base64"]);
            Assert.That(bytes.Length, Is.GreaterThan(1000), what);
            Assert.That(bytes.Take(4).ToArray(), Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 }), what + " is a PNG");
            Assert.That((string)image["caption"], Is.Not.Empty, what);
        }

        [Test]
        public void TheWindowOpensMovesAndShowsWhatTheModelAsks()
        {
            var godot = Environment.GetEnvironmentVariable(ViewerLauncher.GodotVariable);
            var project = Project();
            if (string.IsNullOrWhiteSpace(godot) || !File.Exists(godot) || project == null)
                Assert.Ignore("DWSIM_GODOT does not name a Godot console build, so the window cannot open here");
            var oldPath = Environment.GetEnvironmentVariable(ViewerLauncher.PathVariable);
            Environment.SetEnvironmentVariable(ViewerLauncher.PathVariable, project);
            var fs = PumpAndHeater();
            var outDir = Environment.GetEnvironmentVariable("PLANT3D_ROUTES_OUT");
            Action<JObject, string> keep = (a, name) =>
            {
                if (string.IsNullOrEmpty(outDir)) return;
                Directory.CreateDirectory(outDir);
                var i = 0;
                foreach (var im in a["_images"] ?? new JArray())
                    File.WriteAllBytes(Path.Combine(outDir, name + (i++ == 0 ? "" : "_" + i) + ".png"), Convert.FromBase64String((string)im["png_base64"]));
            };
            try
            {
                var a = Call(fs, "open", new { mute = true });
                Assert.That(Ok(a), Is.True, a.ToString());
                Assert.That((bool)Call(fs, "inspect")["window_open"], Is.True);

                Assert.That(Ok(Call(fs, "env", new { hour = 21, weather = "Clear", labels = true })), Is.True);
                Assert.That(Ok(Call(fs, "view", new { view = "IsoNW", focus = "E-1", zoom = 1.5 })), Is.True);
                Assert.That(Ok(Call(fs, "pin", new { tag = "E-1", text = "Heater outlet" })), Is.True);
                System.Threading.Thread.Sleep(1500);

                a = Call(fs, "look");
                Assert.That(Ok(a), Is.True, a.ToString());
                Assert.That((string)a["source"], Is.EqualTo("window"));
                Assert.That(a["_images"].Count(), Is.EqualTo(1));
                Png(a["_images"][0], "what the user sees");
                keep(a, "look_current");

                a = Call(fs, "look", new { view = "Plan", width = 800, height = 500 });
                Assert.That(Ok(a), Is.True, a.ToString());
                Assert.That((string)a["source"], Is.EqualTo("window"));
                Png(a["_images"][0], "the plan of the window");
                keep(a, "look_plan");

                a = Call(fs, "look", new { views = new[] { "IsoSE", "Plan" }, hour = 12, width = 800, height = 500 });
                Assert.That(Ok(a), Is.True, a.ToString());
                Assert.That((string)a["source"], Is.EqualTo("render"));
                Assert.That(a["_images"].Count(), Is.EqualTo(2));
                Png(a["_images"][0], "the drawn IsoSE");
                Png(a["_images"][1], "the drawn plan");
                Assert.That((string)a["_images"][1]["caption"], Does.Contain("Plan").And.Contain("12 h"));
                keep(a, "look_render");

                // the window reports what the user does in it; the bridge adds it to the screen context
                Assert.That(Ok(Call(fs, "select", new { tags = new[] { "E-1" } })), Is.True);
                JObject ui = null;
                for (var i = 0; i < 40; i++)
                {
                    System.Threading.Thread.Sleep(250);
                    ui = Call(fs, "ui_context");
                    if (ui["selected"] != null && ui["selected"].Any(o => (string)o["tag"] == "E-1")) break;
                }
                Assert.That((bool)ui["open"], Is.True);
                Assert.That(ui["selected"].Select(o => (string)o["tag"]), Is.EqualTo(new[] { "E-1" }), ui.ToString());
                Assert.That((string)ui["selected"][0]["type"], Is.EqualTo("Heater"));
                Assert.That((string)ui["view"], Is.EqualTo("IsoNW"), "the view the camera message turned to");
                Assert.That((string)ui["mode"], Is.EqualTo("view"));
                Assert.That((double)ui["hour"], Is.EqualTo(21.0));
                var screen = JObject.Parse(DWSIM.Extensions.AI.Assistant.UIContextRoute.Handle(fs.Inner));
                Assert.That(screen["viewer3d"], Is.Not.Null, screen.ToString());
                Assert.That((string)screen["viewer3d"]["view"], Is.EqualTo("IsoNW"));
                Assert.That(screen["viewer3d"]["age_s"], Is.Null, "the age would change the signature on every poll");
                var sig = (string)screen["sig"];
                Assert.That((string)JObject.Parse(DWSIM.Extensions.AI.Assistant.UIContextRoute.Handle(fs.Inner))["sig"], Is.EqualTo(sig), "the same screen, the same signature");

                // the first change of the site: the open window hands over the site it drew by itself
                Assert.That((bool)Call(fs, "inspect")["site"]["automatic"], Is.True);
                a = Call(fs, "site_add", new { kind = "parking", points = new[] { new[] { -10.0, -40.0 }, new[] { 10.0, -40.0 }, new[] { 10.0, -28.0 }, new[] { -10.0, -28.0 } } });
                Assert.That(Ok(a), Is.True, a.ToString());
                var site = Call(fs, "inspect")["site"];
                Assert.That((bool)site["automatic"], Is.False);
                Assert.That((int)site["objects"], Is.GreaterThan(1), "the window's own site came over with the lot");
                var rooms = Call(fs, "site_list", new { name = "control" });
                Assert.That(rooms["objects"].Select(o => (string)o["name"]), Has.Some.Contains("Control"), rooms.ToString());
                System.Threading.Thread.Sleep(1500);
                a = Call(fs, "look", new { view = "Plan", width = 900, height = 600 });
                Assert.That(Ok(a), Is.True, a.ToString());
                keep(a, "look_site");

                a = Call(fs, "close");
                Assert.That(Ok(a), Is.True);
                Assert.That((bool)Call(fs, "inspect")["window_open"], Is.False);
            }
            finally
            {
                try { Plant3D.Of(fs.Inner).Close(); } catch (Exception) { }
                Environment.SetEnvironmentVariable(ViewerLauncher.PathVariable, oldPath);
            }
        }
    }
}
