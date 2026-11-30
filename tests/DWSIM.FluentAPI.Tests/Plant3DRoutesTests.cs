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
