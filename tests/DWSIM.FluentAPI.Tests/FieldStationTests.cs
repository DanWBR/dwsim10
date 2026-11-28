using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using DWSIM.Automation.FluentAPI;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>The field station: the 3D window of the field operator on another computer, over the network.</summary>
    [TestFixture]
    public class FieldStationTests
    {
        string _dir, _root;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dwsim-station-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _root = PropLibrary.Root;
            PropLibrary.Root = Path.Combine(_dir, "library");
            PropLibrary.Reload();
        }

        [TearDown]
        public void TearDown()
        {
            PropLibrary.Root = _root;
            PropLibrary.Reload();
            try { Directory.Delete(_dir, true); } catch { }
        }

        static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            var port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        /// <summary>A window on "another computer": a socket that speaks the protocol by hand.</summary>
        sealed class Remote : IDisposable
        {
            readonly TcpClient _c;
            readonly StreamReader _r;
            readonly StreamWriter _w;
            public readonly List<JObject> Got = new List<JObject>();

            public Remote(int port)
            {
                _c = new TcpClient();
                _c.Connect(IPAddress.Loopback, port);
                var s = _c.GetStream();
                _r = new StreamReader(s, new UTF8Encoding(false));
                _w = new StreamWriter(s, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                _c.ReceiveTimeout = 15000;
            }

            public void Send(JObject m) => _w.WriteLine(m.ToString(Newtonsoft.Json.Formatting.None));

            /// <summary>Reads until a message of the type comes (null when the line ends or the time runs out).</summary>
            public JObject Until(string type, int seconds = 15)
            {
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < seconds)
                {
                    string line;
                    try { line = _r.ReadLine(); }
                    catch (IOException) { return null; }
                    if (line == null) return null;
                    var m = JObject.Parse(line);
                    Got.Add(m);
                    if ((string)m["type"] == type) return m;
                }
                return null;
            }

            public void Dispose() { try { _c.Close(); } catch { } }
        }

        [Test]
        public void AFieldStationListensWithAPasswordAndOnlyOperatesInTheField()
        {
            var fs = Flowsheet.Create("station").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var s1 = fs.AddMaterialStream("1").At(300.Kelvin(), 500000.0.Pascal()).WithMassFlow(1.KgPerSecond());
            var s2 = fs.AddMaterialStream("2");
            fs.AddValve("V-1").ConnectFeed(s1, 0).ConnectProduct(s2, 0).WithOpeningPercent(100);
            var v1 = fs.Inner.GetFlowsheetSimulationObject("V-1").Name;

            var local = new FlowsheetLink(fs.Inner);
            var sent = new List<JObject>();
            local.MessageSent += m => { lock (sent) sent.Add(m); };
            var port = FreePort();
            var status = local.Handle(new JObject { ["type"] = SceneProtocol.StationStart, ["port"] = port, ["password"] = "ab" });
            Assert.That((string)status["type"], Is.EqualTo(SceneProtocol.Error), "a short password is refused");
            status = local.Handle(new JObject { ["type"] = SceneProtocol.StationStart, ["port"] = port, ["password"] = "valve-42" });
            Assert.That((bool)status["running"], Is.True, (string)status["message"]);
            Assert.That((int)status["port"], Is.EqualTo(port));
            Assert.That(status["addresses"], Is.Not.Null);
            var taken = new List<string>();
            var before = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            try
            {
                using (var wrong = new Remote(port))
                {
                    wrong.Send(new JObject { ["type"] = SceneProtocol.Hello, ["version"] = SceneProtocol.Version, ["token"] = "guess", ["name"] = "Eve" });
                    var refused = wrong.Until(SceneProtocol.Error);
                    Assert.That((string)refused["message"], Does.Contain("password"));
                    Assert.That(wrong.Until(SceneProtocol.Welcome, 3), Is.Null, "the connection closes");
                }

                using (var field = new Remote(port))
                {
                    field.Send(new JObject { ["type"] = SceneProtocol.Hello, ["version"] = SceneProtocol.Version, ["token"] = "valve-42", ["name"] = "Ana" });
                    var welcome = field.Until(SceneProtocol.Welcome);
                    Assert.That((string)welcome["role"], Is.EqualTo(FlowsheetLink.RoleField));
                    Assert.That((string)welcome["station"], Is.EqualTo("Ana"));
                    Assert.That(field.Until(SceneProtocol.SceneFull), Is.Not.Null, "the field window gets the scene");
                    var sw = Stopwatch.StartNew();
                    while (sw.Elapsed.TotalSeconds < 5 && !sent.ToList().Any(m => (string)m["type"] == SceneProtocol.StationStatus && (bool?)m["connected"] == true)) System.Threading.Thread.Sleep(50);
                    var seen = sent.ToList().Last(m => (string)m["type"] == SceneProtocol.StationStatus);
                    Assert.That((bool)seen["connected"], Is.True, "the window of this computer hears that the station came");
                    Assert.That((string)seen["name"], Is.EqualTo("Ana"));
                    Assert.That(DWSIM.GlobalSettings.Settings.FieldStationActive(fs.Inner), Is.True, "an operator training session hears that someone is in the field");
                    DWSIM.GlobalSettings.Settings.FieldRadioToField(fs.Inner, "Open the bypass of FV-2", "Board");
                    var heard = field.Until(SceneProtocol.FieldRadio);
                    Assert.That((string)heard["text"], Is.EqualTo("Open the bypass of FV-2"), "the board speaks to the field");
                    Assert.That((string)heard["who"], Is.EqualTo("Board"));

                    // the operation goes into the journal with the station's name, whatever the message says
                    DWSIM.GlobalSettings.Settings.FieldOperationHandler = (f, json) => { taken.Add(json); return true; };
                    field.Send(new JObject { ["type"] = SceneProtocol.FieldOperate, ["id"] = v1, ["kind"] = "valve", ["target"] = 45, ["who"] = "Bob" });
                    var ack = field.Until(SceneProtocol.Ack);
                    Assert.That(ack, Is.Not.Null);
                    Assert.That((string)JObject.Parse(taken.Single())["who"], Is.EqualTo("Ana"));

                    field.Send(new JObject { ["type"] = SceneProtocol.Delete, ["ids"] = new JArray(v1) });
                    var no = field.Until(SceneProtocol.Error);
                    Assert.That((string)no["message"], Does.Contain("field station"));
                    Assert.That(fs.Inner.SimulationObjects.ContainsKey(v1), Is.True, "a field station does not edit the flowsheet");
                    field.Send(new JObject { ["type"] = SceneProtocol.StationStop });
                    Assert.That((string)field.Until(SceneProtocol.Error)["message"], Does.Contain("cannot"));

                    // files: only those the scene names
                    var tree = Path.Combine(_dir, "tree.glb");
                    var m = new ImportedModel { Format = "test", Up = UpAxis.Z, Units = ModelUnits.Meters };
                    var rnd = new Random(1);
                    var pos = Enumerable.Range(0, 30000).Select(i => (float)(rnd.NextDouble() * 5)).ToArray();
                    m.Parts.Add(new MeshPart { Name = "tree", Positions = pos, Indices = Enumerable.Range(0, 30000 / 3 / 3 * 3).ToArray() });
                    GlbWriter.WriteParts(m, tree);
                    var prop = PropLibrary.Import(tree, "Tree", "Nature");
                    var glb = PropLibrary.GlbPath(prop);
                    field.Send(new JObject { ["type"] = SceneProtocol.FileInfo, ["path"] = typeof(FieldStationTests).Assembly.Location });
                    Assert.That((string)field.Until(SceneProtocol.Error)["message"], Does.Contain("does not give"));
                    field.Send(new JObject { ["type"] = SceneProtocol.FileInfo, ["path"] = glb.Replace('\\', '/') });
                    var info = field.Until(SceneProtocol.FileInfo);
                    Assert.That((long)info["size"], Is.EqualTo(new FileInfo(glb).Length));
                    Assert.That((string)info["sha"], Is.EqualTo(ModelImporter.Hash(glb)));
                    field.Send(new JObject { ["type"] = SceneProtocol.FileGet, ["path"] = glb });
                    var parts = new List<JObject>();
                    JObject part;
                    while ((part = field.Until(SceneProtocol.FilePart)) != null)
                    {
                        parts.Add(part);
                        if ((int)part["i"] == (int)part["n"] - 1) break;
                    }
                    var bytes = parts.OrderBy(p => (int)p["i"]).SelectMany(p => Convert.FromBase64String((string)p["data"])).ToArray();
                    Assert.That(bytes, Is.EqualTo(File.ReadAllBytes(glb)), "the file arrives whole");
                }

                var gone = Stopwatch.StartNew();
                while (gone.Elapsed.TotalSeconds < 5 && DWSIM.GlobalSettings.Settings.FieldStationActive(fs.Inner)) System.Threading.Thread.Sleep(50);
                Assert.That(DWSIM.GlobalSettings.Settings.FieldStationActive(fs.Inner), Is.False, "the field is empty once the window leaves");
                status = local.Handle(new JObject { ["type"] = SceneProtocol.StationStop });
                Assert.That((bool)status["running"], Is.False);
                Assert.Throws<SocketException>(() => new TcpClient().Connect(IPAddress.Loopback, port), "the port is closed");
            }
            finally
            {
                DWSIM.GlobalSettings.Settings.FieldOperationHandler = before;
                FieldStationHost.Stop(fs.Inner);
                local.Stop();
            }
        }
    }
}
