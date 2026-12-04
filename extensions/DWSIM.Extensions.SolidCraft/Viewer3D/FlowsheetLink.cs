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
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using Newtonsoft.Json.Linq;
using ObjectType = DWSIM.Interfaces.Enums.GraphicObjects.ObjectType;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// Keeps a flowsheet and the DWSIM 3D window in step over a local connection (see
    /// <see cref="SceneProtocol"/>). The link listens on 127.0.0.1 at a free port, lets in one
    /// window that knows its token, sends it the scene and then every change, and carries out the
    /// window's commands on the flowsheet with the same calls the 2D drawing uses.
    /// </summary>
    /// <remarks>
    /// The link reads the flowsheet only on the interface thread (through
    /// <see cref="IFlowsheet.RunCodeOnUIThread"/>), and one lock keeps the reading of changes and
    /// the commands apart, so a headless flowsheet, which runs that code in place, is safe too.
    /// Topology (objects, connections, tags, selection) is the same in both views; each view keeps
    /// its own positions, and the 3D ones live in the saved layout (see <see cref="PlantLayout"/>).
    /// </remarks>
    public sealed class FlowsheetLink : IDisposable
    {
        readonly IFlowsheet fs;
        readonly object gate = new object();
        readonly object sendLock = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Dictionary<string, TaskCompletionSource<byte[]>> captures = new Dictionary<string, TaskCompletionSource<byte[]>>();

        TcpListener listener;
        Thread acceptThread, pollThread;
        TcpClient client;
        StreamWriter writer;
        volatile bool running;

        JObject scene;
        PlantModel model;
        string fingerprint, results, selection;
        int nextRef;

        /// <summary>
        /// Opens the editor of an object for the window (see <see cref="EditorHost"/>); called on
        /// the interface thread, false when it could not. Null: the window cannot open editors.
        /// </summary>
        public Func<string, bool> EditHandler;

        /// <summary>
        /// Asks the DWSIM Assistant about an object (its id, or "" for the plant) with a question (""
        /// for the object's own error); called on the interface thread, false when the assistant isn't
        /// there. Null: the window can't ask it.
        /// </summary>
        public Func<string, string, bool> AskHandler;

        /// <summary>Whether the DWSIM Assistant is there to ask; the welcome tells the window, which shows its button then.</summary>
        public Func<bool> AskAvailable;

        /// <summary>The longest question the window may send, characters.</summary>
        public const int MaxAskLength = 2000;

        /// <summary>
        /// The address of the DWSIM Assistant's chat and the language to answer in, {url, language}:
        /// called off the interface thread, it may take seconds and throws when the assistant doesn't
        /// start. Null: the window can't talk to the assistant itself.
        /// </summary>
        public Func<JObject> AssistantEndpoint;

        /// <summary>How often the link looks for changes, ms.</summary>
        public int PollInterval = 500;

        /// <summary>How long a call on the interface thread may take before the link gives up on it, ms.</summary>
        public int UiTimeout = 30000;

        public FlowsheetLink(IFlowsheet flowsheet)
        {
            fs = flowsheet ?? throw new ArgumentNullException(nameof(flowsheet));
            Token = NewToken();
            // a flowsheet saved before the summary existed gets one for the TEA and the LCA
            SiteLayout.UpdateSummary(fs);
            FieldStationHost.Changed += OnStationChanged;
            ViewHost.Changed += OnScreensChanged;
        }

        /// <summary>
        /// A link for a window on another computer: it listens on every network address of this
        /// computer at a set port, and the window must say hello with the password. A field station
        /// (role "field") only turns valves in the field, selects and looks; nothing it sends edits the
        /// flowsheet.
        /// </summary>
        public FlowsheetLink(IFlowsheet flowsheet, string password, string role, int port) : this(flowsheet)
        {
            Token = password ?? throw new ArgumentNullException(nameof(password));
            Role = role ?? RoleWindow;
            ListenAddress = IPAddress.Any;
            ListenPort = port;
        }

        public const string RoleWindow = "window", RoleField = "field", RoleView = "view";

        /// <summary>
        /// "window" for the 3D window of this computer, "field" for a field station on the network, "view" for a
        /// read-only screen of the control room (it looks, selects and asks for trends; nothing it sends changes anything).
        /// </summary>
        public string Role { get; } = RoleWindow;

        /// <summary>When set, the link speaks TLS with this certificate (a window on another computer).</summary>
        public X509Certificate2 Certificate;

        /// <summary>The name the field station gave when it said hello, or null.</summary>
        public string StationName { get; private set; }

        /// <summary>Where the link listens (this computer only, unless it is a station) and on which port (0: any free one).</summary>
        public IPAddress ListenAddress { get; } = IPAddress.Loopback;
        public int ListenPort { get; }

        public IFlowsheet Flowsheet => fs;

        /// <summary>The port the link listens on (0 until started).</summary>
        public int Port { get; private set; }

        /// <summary>The secret the window must send first; it gets it on its command line.</summary>
        public string Token { get; }

        public bool IsConnected => client != null;

        /// <summary>The scene the window has now (the last one sent).</summary>
        public JObject Scene { get { lock (gate) return scene; } }

        public event Action<string> Log;

        /// <summary>Every message the link sends, connected window or not (for tests and logs).</summary>
        public event Action<JObject> MessageSent;
        public event EventHandler Connected, Disconnected;

        /// <summary>Starts listening and looking for changes.</summary>
        public void Start()
        {
            if (running) return;
            listener = new TcpListener(ListenAddress, ListenPort);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            running = true;
            acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "DWSIM 3D link" };
            acceptThread.Start();
            pollThread = new Thread(PollLoop) { IsBackground = true, Name = "DWSIM 3D sync" };
            pollThread.Start();
        }

        public void Stop()
        {
            FieldStationHost.Changed -= OnStationChanged;
            ViewHost.Changed -= OnScreensChanged;
            if (!running) return;
            running = false;
            try { Send(SceneProtocol.Message(SceneProtocol.Bye)); } catch (Exception) { }
            try { listener?.Stop(); } catch (Exception) { }
            DropClient();
            Task.Run(() => CloseClouds());
            wake.Set();
            lock (captures)
            {
                foreach (var tcs in captures.Values) tcs.TrySetCanceled();
                captures.Clear();
            }
        }

        public void Dispose() => Stop();

        #region Connection

        /// <summary>
        /// Serves a window that already connected to someone else's listener (the screens of the control room
        /// share one port): it says hello with the password like any other, and the link looks for changes for it.
        /// </summary>
        public void Adopt(TcpClient accepted)
        {
            if (!running)
            {
                running = true;
                pollThread = new Thread(PollLoop) { IsBackground = true, Name = "DWSIM 3D sync" };
                pollThread.Start();
            }
            var t = new Thread(() => Serve(accepted)) { IsBackground = true, Name = "DWSIM 3D screen" };
            t.Start();
        }

        void AcceptLoop()
        {
            while (running)
            {
                TcpClient candidate;
                try { candidate = listener.AcceptTcpClient(); }
                catch (Exception) { break; }

                if (client != null)
                {
                    // one window at a time
                    candidate.Close();
                    continue;
                }
                var t = new Thread(() => Serve(candidate)) { IsBackground = true, Name = "DWSIM 3D window" };
                t.Start();
            }
        }

        void Serve(TcpClient c)
        {
            try
            {
                c.NoDelay = true;
                c.ReceiveTimeout = 10000;
                Stream stream = c.GetStream();
                var cert = Certificate;
                if (cert != null)
                {
                    // the window checks this certificate's fingerprint; the system picks the TLS version
                    var ssl = new SslStream(stream, false);
                    ssl.AuthenticateAsServer(cert, false, SslProtocols.None, false);
                    stream = ssl;
                }
                var reader = new StreamReader(stream, new UTF8Encoding(false));
                var w = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

                var hello = SceneProtocol.Decode(reader.ReadLine());
                if (hello == null || SceneProtocol.TypeOf(hello) != SceneProtocol.Hello || !SameSecret((string)hello["token"], Token))
                {
                    // a guess at the password of a station waits a second, so guessing is slow
                    if (Role != RoleWindow) Thread.Sleep(1000);
                    Write(w, Error(Role == RoleWindow ? "the window did not say hello with the right token" : "the password is not right", SceneProtocol.Hello));
                    w.Flush();
                    c.Close();
                    return;
                }
                if ((int?)hello["version"] != SceneProtocol.Version)
                {
                    Write(w, Error("the window speaks version " + hello["version"] + ", DWSIM speaks " + SceneProtocol.Version, SceneProtocol.Hello));
                    c.Close();
                    return;
                }
                c.ReceiveTimeout = 0;

                lock (sendLock)
                {
                    client = c;
                    writer = w;
                }
                if (Role != RoleWindow)
                {
                    var given = ((string)hello["name"] ?? "").Trim();
                    StationName = given.Length == 0 ? (Role == RoleView ? "Screen" : "Field") : given.Length > 40 ? given.Substring(0, 40) : given;
                }
                var welcome = SceneProtocol.Message(SceneProtocol.Welcome);
                welcome["version"] = SceneProtocol.Version;
                welcome["role"] = Role;
                if (StationName != null) welcome["station"] = StationName;
                welcome["name"] = PlantModelExtender.ModelName(fs);
                welcome["file"] = fs.FlowsheetOptions?.FilePath ?? "";
                welcome["palette"] = PaletteWithExtensions();
                welcome["assistant"] = Role == RoleWindow && CanAsk();
                welcome["assistant_chat"] = Role == RoleWindow && AssistantEndpoint != null;
                SiteLayout.Site loaded = null;
                try { OnUi(() => loaded = SiteLayout.LoadSite(fs)); }
                catch (Exception) { }
                welcome["site"] = SiteCatalog.ToJson(loaded);
                Send(welcome);
                Refresh();
                Connected?.Invoke(this, EventArgs.Empty);

                string line;
                while (running && (line = reader.ReadLine()) != null)
                {
                    var message = SceneProtocol.Decode(line);
                    if (message == null)
                    {
                        Send(Error("not a message: " + Shorten(line), null));
                        continue;
                    }
                    if (SceneProtocol.TypeOf(message) == SceneProtocol.Bye) break;
                    Handle(message);
                }
            }
            catch (Exception ex)
            {
                if (running) Report("the 3D window connection dropped: " + ex.Message);
            }
            finally
            {
                var was = client == c;
                if (was) DropClient();
                else try { c.Close(); } catch (Exception) { }
                if (was) Disconnected?.Invoke(this, EventArgs.Empty);
            }
        }

        void DropClient()
        {
            lock (sendLock)
            {
                try { client?.Close(); } catch (Exception) { }
                client = null;
                writer = null;
            }
        }

        /// <summary>Sends a message to the window, when one is connected.</summary>
        public void Send(JObject message)
        {
            try { MessageSent?.Invoke(message); } catch (Exception) { }
            lock (sendLock)
            {
                if (writer == null) return;
                try { Write(writer, message); }
                catch (Exception ex) { Report("could not send to the 3D window: " + ex.Message); }
            }
        }

        static void Write(StreamWriter w, JObject message) => w.Write(SceneProtocol.Encode(message));

        #endregion

        #region Changes from the flowsheet

        /// <summary>
        /// How often the window is brought up to date, ms: the flowsheet's "Plant3DValuesIntervalMs" extra
        /// property when it has one (100 to 10000), else <see cref="PollInterval"/>.
        /// </summary>
        int ValuesInterval()
        {
            try
            {
                var ep = fs.ExtraProperties as IDictionary<string, object>;
                if (ep != null && ep.TryGetValue("Plant3DValuesIntervalMs", out var v) && v != null
                    && int.TryParse(v.ToString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var ms))
                    return Math.Max(100, Math.Min(10000, ms));
            }
            catch (Exception) { }
            return PollInterval;
        }

        void PollLoop()
        {
            while (running)
            {
                wake.WaitOne(ValuesInterval());
                if (!running) break;
                if (client == null) continue;
                try { Sync(); }
                catch (Exception ex) { Report("could not bring the 3D scene up to date: " + ex.Message); }
            }
        }

        /// <summary>
        /// Brings the window up to date now: sends what changed, when anything did. It waits for the
        /// interface thread, so it must not be called from it (see <see cref="Refresh"/>).
        /// </summary>
        public void Sync()
        {
            JObject delta = null, select = null, values = null;
            OnUi(() =>
            {
                lock (gate)
                {
                    // While a dynamic simulation runs only the values change: they go without the
                    // geometry. Otherwise new results may resize the equipment and the lines, so the
                    // scene is built again.
                    var dynamic = false;
                    try { dynamic = fs.DynamicMode; } catch (Exception) { }
                    var now = FlowsheetFingerprint.Structure(fs);
                    var res = FlowsheetFingerprint.Results(fs);
                    if (scene == null || now != fingerprint || !dynamic && res != results)
                    {
                        var m = SceneBuilder.Model(fs);
                        var next = SceneBuilder.FromModel(m, fs);
                        delta = scene == null ? Full(next) : SceneDiff.Delta(scene, next);
                        scene = next;
                        model = m;
                        fingerprint = now;
                        results = res;
                        values = SceneBuilder.Values(fs, next);
                        // the window takes the properties of the new scene: everything goes again
                        sentValues.Clear();
                    }
                    else if (res != results)
                    {
                        values = SceneBuilder.Values(fs, scene);
                        results = res;
                    }
                    // a digital twin's view changes with the plant even when the model doesn't
                    var twin = TwinJson();
                    if (twin != lastTwin)
                    {
                        lastTwin = twin;
                        if (values == null && scene != null) values = SceneBuilder.Values(fs, scene);
                    }
                    if (values != null && twin != null)
                    {
                        try { values["twin"] = JObject.Parse(twin); } catch (Exception) { }
                    }
                    var sel = string.Join("\n", Selection.Get(fs));
                    if (sel != selection)
                    {
                        selection = sel;
                        select = SceneProtocol.Message(SceneProtocol.Select);
                        select["ids"] = new JArray(Selection.Get(fs));
                    }
                }
            });
            if (delta != null) Send(delta);
            if (delta != null && (string)delta["type"] == SceneProtocol.SceneFull)
            {
                var mark = CurrentHighlight;
                if (mark != null) Send(mark);
                var pins = CurrentMarkers;
                if (pins != null) Send(pins);
                var effect = CurrentHazard;
                if (effect != null) Send(effect);
            }
            if (values != null)
            {
                var sim = (double?)values["t"]?["sim"] ?? 0.0;
                trends.Record(values, sim > 0 ? sim : clock.Elapsed.TotalSeconds);
                Prune(values);
                Send(values);
            }
            if (select != null) Send(select);
            if (delta != null || ModelCheckEverySync || (DateTime.UtcNow - lastModelCheck).TotalSeconds >= 5) CheckModelFile();
            if (delta != null || (DateTime.UtcNow - lastCloudCheck).TotalSeconds >= 5) CheckCloudFiles();
        }

        /// <summary>What each item and line was last sent, so that values only carry what changed.</summary>
        readonly Dictionary<string, string> sentValues = new Dictionary<string, string>();
        readonly TrendStore trends = new TrendStore();
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        string lastTwin;

        /// <summary>The digital twin's view of the flowsheet, when an extension gives one.</summary>
        string TwinJson()
        {
            var provider = DWSIM.GlobalSettings.Settings.TwinValuesProvider;
            if (provider == null) return null;
            try { return provider(fs); } catch (Exception) { return null; }
        }

        /// <summary>
        /// A request about the digital twin (twin.*), answered by the twin extension. Every window may ask
        /// for the twin's values at a time, its span and its notes; a screen of the control room cannot
        /// send a field reading, and the window and a field station can.
        /// </summary>
        JObject TwinRequest(string type, JObject m)
        {
            JObject r;
            var handler = DWSIM.GlobalSettings.Settings.TwinRequestHandler;
            if (handler == null) r = Error("this flowsheet doesn't have a digital twin", type);
            else if (Role == RoleView && TwinWrites.Contains(type)) r = Error("a screen of the control room looks; it cannot " + type, type);
            else
            {
                var request = (JObject)m.DeepClone();
                request["who"] = Role == RoleWindow ? (string)m["who"] ?? "3D window" : StationName;
                request["role"] = Role;
                try
                {
                    var s = handler(fs, request.ToString(Newtonsoft.Json.Formatting.None));
                    r = string.IsNullOrEmpty(s) ? Error("this flowsheet doesn't have a digital twin", type) : JObject.Parse(s);
                    if (r["type"] == null) r["type"] = type;
                }
                catch (Exception ex)
                {
                    r = Error(ex.GetBaseException().Message, type);
                }
            }
            if (m["ref"] != null) r["ref"] = m["ref"].DeepClone();
            // the twin's view changes at once (a reading, a new round): the next sync sends it
            if (TwinWrites.Contains(type)) lastTwin = null;
            return r;
        }

        /// <summary>The twin requests that change something: a screen of the control room can't send them.</summary>
        static readonly HashSet<string> TwinWrites = new HashSet<string> { SceneProtocol.TwinRead, SceneProtocol.TwinRound };

        /// <summary>Leaves out of a values message the items and lines whose values the window already has.</summary>
        void Prune(JObject values)
        {
            foreach (var group in new[] { "items", "lines" })
            {
                if (!(values[group] is JObject objects)) continue;
                foreach (var o in objects.Properties().ToList())
                {
                    var key = group + ":" + o.Name;
                    var json = o.Value.ToString(Newtonsoft.Json.Formatting.None);
                    if (sentValues.TryGetValue(key, out var before) && before == json) o.Remove();
                    else sentValues[key] = json;
                }
            }
        }

        /// <summary>The trend of an object: its recorded properties and, with a digital twin, the plant and model values of its tags.</summary>
        JObject TrendReply(JObject m)
        {
            var id = (string)m["id"];
            var r = SceneProtocol.Message(SceneProtocol.Trend);
            r["id"] = id;
            r["series"] = trends.Get(id);
            var provider = DWSIM.GlobalSettings.Settings.TwinTrendProvider;
            if (provider != null && id != null)
            {
                try
                {
                    var s = provider(fs, id);
                    if (!string.IsNullOrEmpty(s)) r["twin"] = JObject.Parse(s);
                }
                catch (Exception) { }
            }
            return r;
        }

        /// <summary>
        /// Sends the whole scene and the selection again (a window that just came in, or one that
        /// asks), from the link's own thread. Safe to call from the interface thread, unlike
        /// <see cref="Sync"/>, which waits for that thread.
        /// </summary>
        public void Refresh()
        {
            lock (gate)
            {
                scene = null;
                selection = null;
            }
            wake.Set();
        }

        /// <summary>The mark of each flowsheet, kept apart from the links so that a window opened later shows it too.</summary>
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IFlowsheet, JObject[]> highlights =
            new System.Runtime.CompilerServices.ConditionalWeakTable<IFlowsheet, JObject[]>();

        /// <summary>
        /// Marks objects in the window in a colour of their own ("#rrggbb") until the next call;
        /// with no ids the mark is cleared. The window gets the mark again whenever it loads the
        /// whole scene, so the mark stays when the window is opened again, also when it was set
        /// before any window was open.
        /// </summary>
        public void Highlight(IEnumerable<string> ids, string color = "#e8590c") => Send(Keep(fs, ids, color));

        /// <summary>
        /// Marks objects of a flowsheet in the 3D window, as <see cref="Highlight"/> does, whether a
        /// window is open or not: an open window shows the mark now, and one opened later shows it
        /// when it loads the scene.
        /// </summary>
        public static void HighlightFor(IFlowsheet flowsheet, IEnumerable<string> ids, string color = "#e8590c")
        {
            var m = Keep(flowsheet, ids, color);
            Viewer3DSession.Of(flowsheet)?.Link?.Send(m);
        }

        static JObject Keep(IFlowsheet flowsheet, IEnumerable<string> ids, string color)
        {
            var m = SceneProtocol.Message(SceneProtocol.Highlight);
            var list = new JArray((ids ?? Enumerable.Empty<string>()).Where(i => !string.IsNullOrEmpty(i)).Distinct());
            m["ids"] = list;
            m["color"] = string.IsNullOrWhiteSpace(color) ? "#e8590c" : color;
            var slot = highlights.GetValue(flowsheet, _ => new JObject[1]);
            lock (slot) slot[0] = list.Count == 0 ? null : m;
            return m;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IFlowsheet, JObject[]> markers =
            new System.Runtime.CompilerServices.ConditionalWeakTable<IFlowsheet, JObject[]>();

        /// <summary>
        /// Puts labelled pins over objects of a flowsheet in the 3D window ({id, text, color}), now
        /// when a window is open and when one loads the scene later; an empty list clears them.
        /// </summary>
        public static void MarkersFor(IFlowsheet flowsheet, IEnumerable<JObject> items)
        {
            var m = SceneProtocol.Message(SceneProtocol.Markers);
            var list = new JArray((items ?? Enumerable.Empty<JObject>()).Where(i => !string.IsNullOrEmpty((string)i?["id"])));
            m["items"] = list;
            var slot = markers.GetValue(flowsheet, _ => new JObject[1]);
            lock (slot) slot[0] = list.Count == 0 ? null : m;
            Viewer3DSession.Of(flowsheet)?.Link?.Send(m);
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IFlowsheet, JObject[]> hazards =
            new System.Runtime.CompilerServices.ConditionalWeakTable<IFlowsheet, JObject[]>();

        /// <summary>
        /// Shows the physical effect of a release in the 3D window (see <see cref="SceneProtocol.Hazard"/>),
        /// now when a window is open and when one loads the scene later; null or a message without
        /// items clears it.
        /// </summary>
        public static void HazardFor(IFlowsheet flowsheet, JObject message)
        {
            var m = SceneProtocol.Message(SceneProtocol.Hazard);
            if (message != null)
                foreach (var p in message.Properties())
                    if (p.Name != "type") m[p.Name] = p.Value.DeepClone();
            if (!(m["items"] is JArray)) m["items"] = new JArray();
            var slot = hazards.GetValue(flowsheet, _ => new JObject[1]);
            lock (slot) slot[0] = ((JArray)m["items"]).Count == 0 ? null : m;
            Viewer3DSession.Of(flowsheet)?.Link?.Send(m);
        }

        /// <summary>The effect the window shows now (see <see cref="HazardFor"/>), or null.</summary>
        public JObject CurrentHazard
        {
            get
            {
                JObject[] slot;
                if (!hazards.TryGetValue(fs, out slot)) return null;
                lock (slot) return slot[0] == null ? null : (JObject)slot[0].DeepClone();
            }
        }

        readonly object uiStateLock = new object();
        JObject uiState;
        DateTime uiStateAt;

        /// <summary>
        /// What the user does in the window, as its last <see cref="SceneProtocol.UiState"/> said, with
        /// "age_s", the seconds since; null before the first one.
        /// </summary>
        public JObject UiState
        {
            get
            {
                lock (uiStateLock)
                {
                    if (uiState == null) return null;
                    var s = (JObject)uiState.DeepClone();
                    s["age_s"] = Math.Round((DateTime.UtcNow - uiStateAt).TotalSeconds, 1);
                    return s;
                }
            }
        }

        /// <summary>The pins the window shows now (see <see cref="MarkersFor"/>), or null.</summary>
        public JObject CurrentMarkers
        {
            get
            {
                JObject[] slot;
                if (!markers.TryGetValue(fs, out slot)) return null;
                lock (slot) return slot[0] == null ? null : (JObject)slot[0].DeepClone();
            }
        }

        /// <summary>The mark the window shows now (see <see cref="Highlight"/>), or null.</summary>
        public JObject CurrentHighlight
        {
            get
            {
                JObject[] slot;
                if (!highlights.TryGetValue(fs, out slot)) return null;
                lock (slot) return slot[0] == null ? null : (JObject)slot[0].DeepClone();
            }
        }

        static JObject Full(JObject s)
        {
            var m = SceneProtocol.Message(SceneProtocol.SceneFull);
            m["scene"] = s;
            return m;
        }

        #region Plant model

        int importing;

        /// <summary>{state, message}: how an import goes, for the window's status line.</summary>
        void ModelStatus(string state, string message)
        {
            var m = SceneProtocol.Message(SceneProtocol.ModelStatus);
            m["state"] = state;
            m["message"] = message;
            Send(m);
        }

        /// <summary>True while a plant model is read in the background.</summary>
        public bool ImportingModel => Volatile.Read(ref importing) != 0;

        /// <summary>
        /// Imports a plant model off the interface thread; once it is read, the flowsheet takes it
        /// (one step of the window's undo) and the window gets it with the scene.
        /// </summary>
        JObject StartImport(JObject m)
        {
            var path = (string)m["path"];
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Error("the model file '" + path + "' was not found", SceneProtocol.ModelImport);
            if (Interlocked.CompareExchange(ref importing, 1, 0) != 0) return Error("a plant model is being imported already", SceneProtocol.ModelImport);
            string flowsheetPath = null;
            try { flowsheetPath = fs.FilePath; } catch (Exception) { }
            ModelStatus("importing", "Reading " + Path.GetFileName(path) + "...");
            Task.Run(() =>
            {
                try
                {
                    var r = ModelImport.ModelImporter.Import(path, null, flowsheetPath);
                    var stored = new ModelImport.PlantModelImport { Model = r.Reference };
                    List<ModelImport.SegmentGroup> segments;
                    stored.Groups = ModelImport.ModelAnalysis.Analyze(null, r, FlowsheetUnits(), out segments);
                    OnUi(() =>
                    {
                        lock (gate)
                        {
                            Remember();
                            ModelImport.ModelStore.Save(fs, stored);
                        }
                    });
                    wake.Set();
                    ModelStatus("done", Summary(r) + " " + ModelImport.ModelAnalysis.Summary(stored.Groups, segments));
                }
                catch (Exception ex)
                {
                    ModelStatus("failed", "DWSIM could not import " + Path.GetFileName(path) + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally { Interlocked.Exchange(ref importing, 0); }
            });
            return null;
        }

        /// <summary>The flowsheet's unit operations as the matching sees them, read on the interface thread.</summary>
        List<ModelImport.FlowsheetUnit> FlowsheetUnits()
        {
            List<ModelImport.FlowsheetUnit> units = null;
            OnUi(() =>
            {
                lock (gate) units = ModelImport.ModelMatching.Units(fs, SceneBuilder.Model(fs));
            });
            return units ?? new List<ModelImport.FlowsheetUnit>();
        }

        /// <summary>
        /// Proposes again, for the equipment groups of the flowsheet's plant model, the objects
        /// they stand for (after the flowsheet changed); the objects the user chose stay.
        /// </summary>
        JObject StartSuggest()
        {
            if (Interlocked.CompareExchange(ref importing, 1, 0) != 0) return Error("the plant model is busy", SceneProtocol.ModelSuggest);
            ModelImport.PlantModelImport stored = null;
            try { OnUi(() => stored = ModelImport.ModelStore.Load(fs)); }
            catch (Exception) { }
            if (stored == null)
            {
                Interlocked.Exchange(ref importing, 0);
                return Error("the flowsheet does not have a plant model", SceneProtocol.ModelSuggest);
            }
            var index = ModelImport.ModelImporter.Cached(stored.Model);
            if (index == null)
            {
                Interlocked.Exchange(ref importing, 0);
                return Error("the plant model is not ready yet", SceneProtocol.ModelSuggest);
            }
            ModelStatus("importing", "Matching the plant model with the flowsheet...");
            Task.Run(() =>
            {
                try
                {
                    List<ModelImport.SegmentGroup> segments;
                    var groups = ModelImport.ModelAnalysis.Analyze(stored, index, FlowsheetUnits(), out segments);
                    OnUi(() =>
                    {
                        lock (gate)
                        {
                            Remember();
                            stored.Groups = groups;
                            ModelImport.ModelStore.Save(fs, stored);
                        }
                    });
                    wake.Set();
                    ModelStatus("done", ModelImport.ModelAnalysis.Summary(groups, segments));
                }
                catch (Exception ex)
                {
                    ModelStatus("failed", "DWSIM could not match the plant model: " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally { Interlocked.Exchange(ref importing, 0); }
            });
            return null;
        }

        static readonly HashSet<string> ModelEdits = new HashSet<string>
        {
            SceneProtocol.ModelGroups, SceneProtocol.ModelAssign, SceneProtocol.ModelRole,
            SceneProtocol.ModelMerge, SceneProtocol.ModelSplit, SceneProtocol.ModelCreate
        };

        /// <summary>Set by a test: the model edits run on the calling thread, so the test sees their end.</summary>
        public bool ModelEditsInline;

        /// <summary>
        /// The window's review of the plant model: sends the groups, or changes them (an object for a
        /// group, a role, a join, a split, a new flowsheet object) as one step of the window's undo,
        /// matches again keeping the choices, and sends the groups again.
        /// </summary>
        JObject StartModelEdit(string type, JObject m)
        {
            if (Interlocked.CompareExchange(ref importing, 1, 0) != 0) return Error("the plant model is busy", type);
            ModelImport.PlantModelImport stored = null;
            try { OnUi(() => stored = ModelImport.ModelStore.Load(fs)); }
            catch (Exception) { }
            var index = stored == null ? null : ModelImport.ModelImporter.Cached(stored.Model);
            if (index == null)
            {
                Interlocked.Exchange(ref importing, 0);
                return Error(stored == null ? "the flowsheet does not have a plant model" : "the plant model is not ready yet", type);
            }
            Action work = () =>
            {
                try
                {
                    var units = FlowsheetUnits();
                    List<ModelImport.SegmentGroup> segments;
                    var groups = ModelImport.ModelAnalysis.Analyze(stored, index, units, out segments);
                    string problem = null;
                    var changed = true;
                    var id = (string)m["group"];
                    switch (type)
                    {
                        case SceneProtocol.ModelGroups:
                            changed = false;
                            break;
                        case SceneProtocol.ModelAssign:
                            {
                                var obj = (string)m["object"];
                                if ((bool?)m["accept"] == true) problem = ModelImport.ModelAnalysis.Accept(groups, segments, id);
                                else if (obj != null && !units.Any(u => u.Name == obj)) problem = "there is no flowsheet object '" + obj + "' to choose";
                                else problem = ModelImport.ModelAnalysis.Assign(groups, segments, id, obj, (bool?)m["add"] == true);
                                break;
                            }
                        case SceneProtocol.ModelRole:
                            problem = ModelImport.ModelAnalysis.SetRole(groups, segments, id, (string)m["role"]);
                            break;
                        case SceneProtocol.ModelMerge:
                            problem = ModelImport.ModelAnalysis.Merge(groups, segments, (m["groups"] as JArray ?? new JArray()).Select(t => (string)t).ToList());
                            break;
                        case SceneProtocol.ModelSplit:
                            problem = ModelImport.ModelAnalysis.Split(groups, segments, id, (m["islands"] as JArray ?? new JArray()).Select(t => (int)t).ToList());
                            break;
                        case SceneProtocol.ModelCreate:
                            {
                                var seg = segments.FirstOrDefault(x => x.Id == id);
                                if (seg == null) { problem = "there is no group '" + id + "'"; break; }
                                var tag = seg.Tag;
                                if (tag != null && units.Any(u => string.Equals(u.Tag, tag, StringComparison.OrdinalIgnoreCase))) tag = null;
                                var add = new JObject
                                {
                                    ["objectType"] = (string)m["objectType"] ?? ModelImport.ModelAnalysis.ObjectTypeFor(seg.Category),
                                    ["tag"] = tag,
                                    ["x"] = Math.Round(seg.Center[0] * 1000),
                                    ["y"] = Math.Round(seg.Center[1] * 1000)
                                };
                                OnUi(() =>
                                {
                                    lock (gate)
                                    {
                                        // the new object and the group's choice are one step of the undo
                                        var answer = Add(add);
                                        if (SceneProtocol.TypeOf(answer) == SceneProtocol.Error) { problem = (string)answer["message"]; return; }
                                        var made = (string)answer["id"];
                                        units = ModelImport.ModelMatching.Units(fs, SceneBuilder.Model(fs));
                                        problem = ModelImport.ModelAnalysis.Assign(groups, segments, id, made);
                                        if (problem == null)
                                        {
                                            stored.Groups = groups;
                                            stored.Groups = ModelImport.ModelAnalysis.Analyze(stored, index, units, out segments);
                                            ModelImport.ModelStore.Save(fs, stored);
                                            PlaceFromModel(stored);
                                        }
                                    }
                                });
                                changed = false;
                                if (problem == null) wake.Set();
                                break;
                            }
                        default:
                            problem = "unknown command '" + type + "'";
                            break;
                    }
                    if (problem != null)
                    {
                        var e = Error(problem, type);
                        Send(e);
                    }
                    else if (changed)
                    {
                        stored.Groups = groups;
                        var again = ModelImport.ModelAnalysis.Analyze(stored, index, units, out segments);
                        OnUi(() =>
                        {
                            lock (gate)
                            {
                                Remember();
                                stored.Groups = again;
                                ModelImport.ModelStore.Save(fs, stored);
                                PlaceFromModel(stored);
                            }
                        });
                        groups = again;
                        wake.Set();
                    }
                    else if (type == SceneProtocol.ModelCreate)
                        groups = stored.Groups;
                    Send(ModelImport.ModelAnalysis.Payload(segments, groups, units));
                }
                catch (Exception ex)
                {
                    Send(Error("the plant model could not be changed: " + (ex.InnerException?.Message ?? ex.Message), type));
                }
                finally { Interlocked.Exchange(ref importing, 0); }
            };
            if (ModelEditsInline) work();
            else Task.Run(work);
            return null;
        }

        /// <summary>
        /// Cuts islands of the plant model by a plane: the cut goes with the model's reference (one
        /// step of the window's undo), the model is read again with it, off the interface thread,
        /// and the groups are found again keeping the user's.
        /// </summary>
        JObject StartCut(JObject m)
        {
            var type = SceneProtocol.ModelCut;
            var cut = new ModelImport.SurfaceCut
            {
                Islands = (m["islands"] as JArray ?? new JArray()).Select(t => (int)t).Distinct().ToList(),
                Point = (m["point"] as JArray)?.Select(t => (double)t).ToArray(),
                Normal = (m["normal"] as JArray)?.Select(t => (double)t).ToArray()
            };
            if (cut.Islands.Count == 0) return Error("pick the islands to cut", type);
            if (cut.Point == null || cut.Point.Length != 3 || cut.Normal == null || cut.Normal.Length != 3 || cut.Normal.All(x => x == 0))
                return Error("the cut needs a point and a normal of the plane", type);
            if (Interlocked.CompareExchange(ref importing, 1, 0) != 0) return Error("the plant model is busy", type);
            ModelImport.PlantModelImport stored = null;
            string flowsheetPath = null;
            try
            {
                OnUi(() =>
                {
                    stored = ModelImport.ModelStore.Load(fs);
                    flowsheetPath = fs.FilePath;
                });
            }
            catch (Exception) { }
            var index = stored == null ? null : ModelImport.ModelImporter.Cached(stored.Model);
            var file = stored == null ? null : ModelImport.ModelImporter.Locate(stored.Model, flowsheetPath);
            string problem = null;
            if (stored == null) problem = "the flowsheet does not have a plant model";
            else if (index == null) problem = "the plant model is not ready yet";
            else if (file == null) problem = "the model file is not found, so it cannot be cut";
            else if (cut.Islands.Any(i => i < 0 || i >= index.Islands.Count)) problem = "the model does not have those islands";
            if (problem != null)
            {
                Interlocked.Exchange(ref importing, 0);
                return Error(problem, type);
            }
            // the box of the islands cut, where the cut is made again if the model file changes
            cut.Min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            cut.Max = new[] { double.MinValue, double.MinValue, double.MinValue };
            foreach (var i in cut.Islands)
                for (var d = 0; d < 3; d++)
                {
                    cut.Min[d] = Math.Min(cut.Min[d], Math.Round(index.Islands[i].Min[d], 3));
                    cut.Max[d] = Math.Max(cut.Max[d], Math.Round(index.Islands[i].Max[d], 3));
                }
            Action work = () =>
            {
                try
                {
                    ModelStatus("importing", "Cutting the plant model...");
                    var reference = Newtonsoft.Json.JsonConvert.DeserializeObject<ModelImport.ModelReference>(Newtonsoft.Json.JsonConvert.SerializeObject(stored.Model));
                    reference.Cuts = (reference.Cuts ?? new List<ModelImport.SurfaceCut>()).Concat(new[] { cut }).ToList();
                    var r = ModelImport.ModelImporter.Import(file, reference, flowsheetPath);
                    if (r.Reference.Sha256 != stored.Model.Sha256) throw new InvalidOperationException("the model file changed; import it again");
                    var made = r.Islands.Count - index.Islands.Count;
                    if (made <= 0) throw new InvalidOperationException("the plane does not cross those islands");
                    stored.Model = r.Reference;
                    var units = FlowsheetUnits();
                    List<ModelImport.SegmentGroup> segments;
                    var groups = ModelImport.ModelAnalysis.Analyze(stored, ModelImport.ModelImporter.Cached(r.Reference) ?? r, units, out segments);
                    OnUi(() =>
                    {
                        lock (gate)
                        {
                            Remember();
                            stored.Groups = groups;
                            ModelImport.ModelStore.Save(fs, stored);
                            PlaceFromModel(stored);
                        }
                    });
                    wake.Set();
                    ModelStatus("done", "The plane cut " + made + (made == 1 ? " new island" : " new islands") + " off the model.");
                    Send(ModelImport.ModelAnalysis.Payload(segments, groups, units));
                }
                catch (Exception ex)
                {
                    ModelStatus("failed", "DWSIM could not cut the plant model: " + (ex.InnerException?.Message ?? ex.Message));
                    Send(Error("the plant model could not be cut: " + (ex.InnerException?.Message ?? ex.Message), type));
                }
                finally { Interlocked.Exchange(ref importing, 0); }
            };
            if (ModelEditsInline) work();
            else Task.Run(work);
            return null;
        }

        int propBusy;

        /// <summary>The triangles above which a prop is heavy enough to say so when it comes in.</summary>
        public const int HeavyProp = 300000;

        /// <summary>True while a prop is read in the background.</summary>
        public bool ImportingProp => Volatile.Read(ref propBusy) != 0;

        void PropStatus(string state, string message, string kind = null)
        {
            var m = SceneProtocol.Message(SceneProtocol.PropStatus);
            m["state"] = state;
            m["message"] = message;
            if (kind != null) m["kind"] = kind;
            Send(m);
        }

        /// <summary>The catalog again, with the library as it is now and the site's own props, and the scene again so the site's props are drawn anew.</summary>
        void SendCatalog()
        {
            SiteLayout.Site site = null;
            try
            {
                OnUi(() =>
                {
                    lock (gate)
                    {
                        site = SiteLayout.LoadSite(fs);
                        // the flowsheet keeps the props it uses as the library has them now
                        if (site.Items.Any(b => PropLibrary.IsUser(b.Kind))) SiteLayout.SaveSite(fs, site);
                    }
                });
            }
            catch (Exception) { }
            var m = SceneProtocol.Message(SceneProtocol.SiteCatalogMessage);
            m["site"] = SiteCatalog.ToJson(site);
            Send(m);
            Refresh();
        }

        /// <summary>
        /// A change of the user's library of props: a model brought in (read off the interface
        /// thread, as a plant model is), a prop changed, or one taken out. The library is the user's
        /// and not the flowsheet's, so the change is not a step of the window's undo.
        /// </summary>
        JObject StartProp(string type, JObject m)
        {
            if (type == SceneProtocol.PropImport)
            {
                var path = (string)m["path"];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Error("the file '" + path + "' was not found", type);
            }
            else if (PropLibrary.Find((string)m["kind"]) == null) return Error("there is no prop '" + m["kind"] + "' in the library", type);
            double? cost = null, height = null;
            double v;
            if (m["cost"] != null && m["cost"].Type != JTokenType.Null)
            {
                if (!Finite(m["cost"], out v) || v < 0) return Error("a cost must be a number of 0 or more", type);
                cost = v;
            }
            if (m["height"] != null && m["height"].Type != JTokenType.Null)
            {
                if (!Finite(m["height"], out v) || v <= 0 || v > 500) return Error("a height must lie between 0 and 500 m", type);
                height = v;
            }
            if (type == SceneProtocol.PropRemove)
            {
                var name = PropLibrary.Find((string)m["kind"]).Name;
                if (!PropLibrary.Remove((string)m["kind"])) return Error("the prop could not be taken out of the library", type);
                PropStatus("done", name + " was taken out of the library.");
                SendCatalog();
                return null;
            }
            if (Interlocked.CompareExchange(ref propBusy, 1, 0) != 0) return Error("a prop is being read already", type);
            Action work = () =>
            {
                try
                {
                    PropInfo p;
                    if (type == SceneProtocol.PropImport)
                    {
                        var path = (string)m["path"];
                        PropStatus("importing", "Reading " + Path.GetFileName(path) + "...");
                        p = PropLibrary.Import(path, (string)m["name"], (string)m["cat"], cost, height);
                        var text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "{0} is in My objects: {1:0.##} m by {2:0.##} m, {3:0.##} m high, {4:N0} triangles.", p.Name, p.W, p.D, p.H, p.Triangles);
                        if (p.Triangles > HeavyProp)
                            text += " It is a heavy model: close up, many copies of it slow the 3D window down (far away they show as pictures).";
                        PropStatus("done", text, p.Kind);
                    }
                    else
                    {
                        p = PropLibrary.Edit((string)m["kind"], (string)m["name"], (string)m["cat"], cost, height);
                        PropStatus("done", p.Name + " was changed.", p.Kind);
                    }
                    SendCatalog();
                }
                catch (Exception ex)
                {
                    PropStatus("failed", "DWSIM could not " + (type == SceneProtocol.PropImport ? "read the prop" : "change the prop") + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally { Interlocked.Exchange(ref propBusy, 0); }
            };
            if (ModelEditsInline) work();
            else Task.Run(work);
            return null;
        }

        /// <summary>
        /// Puts the objects the plant model's groups stand for where their groups are (the 3D layout):
        /// the middle of the group's plan and its bottom. Their turn stays.
        /// </summary>
        void PlaceFromModel(ModelImport.PlantModelImport stored)
        {
            var places = ModelImport.ModelAnalysis.Placements(stored?.Groups);
            if (places.Count == 0) return;
            var layout = PlantLayout.Load(fs);
            foreach (var kv in places)
            {
                if (!fs.SimulationObjects.ContainsKey(kv.Key)) continue;
                Placement before;
                layout.TryGetValue(kv.Key, out before);
                layout[kv.Key] = new Placement { X = kv.Value[0], Y = kv.Value[1], Z = kv.Value[2], Rot = before?.Rot ?? 0 };
            }
            PlantLayout.Save(fs, layout);
        }

        static string Summary(ModelImport.ModelImportResult r)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var text = Path.GetFileName(r.Reference.Path) + ": " + r.Triangles.ToString("N0", inv) + " triangles in " + r.Parts.ToString("N0", inv) + " parts.";
            if (r.Warnings.Count > 0) text += " " + string.Join(" ", r.Warnings);
            return text;
        }

        /// <summary>When the model file was last looked at, and the file and time not to look at again: found unchanged by their hash, or already read (so an undo of the update holds until the window opens again).</summary>
        DateTime lastModelCheck = DateTime.MinValue;
        string sameModelStamp;

        /// <summary>Set by a test: the model file is looked at on every sync.</summary>
        public bool ModelCheckEverySync;

        /// <summary>
        /// Keeps the flowsheet's plant model in step with its file. When the cache is missing
        /// (another computer, a cleaned folder, a newer DWSIM) and the file is found, the cache is
        /// made again. When the file changed (a new revision saved over it), the model is read again
        /// and its groups, choices and cuts are carried over (one step of the window's undo), and
        /// the status line says what was kept. The file is looked at every few seconds at most: its
        /// size and time first, and its hash only when they changed.
        /// </summary>
        void CheckModelFile()
        {
            // the window of this computer looks after the model file; a field station only draws
            if (Role != RoleWindow) return;
            JObject info;
            lock (gate) info = scene?["model"] as JObject;
            if (info == null || (bool?)info["found"] != true) return;
            var missing = info["glb"]?.Type != JTokenType.String;
            if (!missing && !ModelCheckEverySync && (DateTime.UtcNow - lastModelCheck).TotalSeconds < 5) return;
            lastModelCheck = DateTime.UtcNow;
            if (Interlocked.CompareExchange(ref importing, 1, 0) != 0) return;
            ModelImport.PlantModelImport stored = null;
            string flowsheetPath = null;
            try
            {
                OnUi(() =>
                {
                    stored = ModelImport.ModelStore.Load(fs);
                    flowsheetPath = fs.FilePath;
                });
            }
            catch (Exception) { }
            var file = stored == null ? null : ModelImport.ModelImporter.Locate(stored.Model, flowsheetPath);
            string stamp = null;
            var looksChanged = false;
            if (file != null)
            {
                var fi = new FileInfo(file);
                stamp = fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                looksChanged = stamp != sameModelStamp && ModelImport.ModelImporter.LooksChanged(stored.Model, file);
            }
            if (file == null || !missing && !looksChanged) { Interlocked.Exchange(ref importing, 0); return; }
            Action work = () =>
            {
                try
                {
                    var changed = looksChanged && ModelImport.ModelImporter.Hash(file) != stored.Model.Sha256;
                    if (looksChanged && !changed) sameModelStamp = stamp;
                    if (changed)
                    {
                        ModelStatus("importing", "The plant model " + Path.GetFileName(file) + " changed; reading it again...");
                        ModelImport.RevisionReport report;
                        var r = ModelImport.ModelRevision.Update(file, stored, flowsheetPath, out report);
                        var units = FlowsheetUnits();
                        List<ModelImport.SegmentGroup> segments;
                        var index = ModelImport.ModelImporter.Cached(r.Reference) ?? r;
                        var groups = ModelImport.ModelAnalysis.Analyze(stored, index, units, out segments);
                        OnUi(() =>
                        {
                            lock (gate)
                            {
                                Remember();
                                stored.Groups = groups;
                                ModelImport.ModelStore.Save(fs, stored);
                                PlaceFromModel(stored);
                            }
                        });
                        // this file is done with for the session: an undo of the update holds
                        sameModelStamp = stamp;
                        wake.Set();
                        ModelStatus("done", report.Text(Path.GetFileName(file)));
                        Send(ModelImport.ModelAnalysis.Payload(segments, groups, units));
                    }
                    else if (missing)
                    {
                        ModelStatus("importing", "Preparing " + Path.GetFileName(file) + "...");
                        var r = ModelImport.ModelImporter.Import(file, stored.Model, flowsheetPath);
                        Refresh();
                        ModelStatus("done", Summary(r));
                    }
                }
                catch (Exception ex)
                {
                    ModelStatus("failed", "DWSIM could not read the plant model " + Path.GetFileName(file) + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally { Interlocked.Exchange(ref importing, 0); }
            };
            if (ModelEditsInline) work();
            else Task.Run(work);
        }

        #endregion

        #region Point clouds

        int indexing;

        /// <summary>{state, message, progress}: how the indexing of a point cloud goes, for the window's status line.</summary>
        void CloudStatus(string state, string message, double progress = -1)
        {
            var m = SceneProtocol.Message(SceneProtocol.CloudStatus);
            m["state"] = state;
            m["message"] = message;
            if (progress >= 0) m["progress"] = Math.Round(progress, 3);
            Send(m);
        }

        /// <summary>True while a point cloud is indexed in the background.</summary>
        public bool ImportingCloud => Volatile.Read(ref indexing) != 0;

        /// <summary>A file the plant model import hands over to the point clouds: a PLY that only has points.</summary>
        static bool IsCloud(string path)
        {
            try { return !string.IsNullOrWhiteSpace(path) && File.Exists(path) && Path.GetExtension(path).Equals(".ply", StringComparison.OrdinalIgnoreCase) && PointCloud.PointCloudReader.Handles(path); }
            catch (Exception) { return false; }
        }

        /// <summary>What the window is told while a cloud is indexed, a few times a second at most.</summary>
        Action<string, double> CloudProgress(string name)
        {
            var last = DateTime.MinValue;
            return (what, done) =>
            {
                var now = DateTime.UtcNow;
                if ((now - last).TotalMilliseconds < 250) return;
                last = now;
                CloudStatus("importing", name + ": " + what.Substring(0, 1).ToLowerInvariant() + what.Substring(1) + "...", done);
            };
        }

        /// <summary>
        /// Adds a point cloud to the flowsheet off the interface thread: the file is indexed into
        /// its cache (once for each file), the flowsheet takes the reference (one step of the
        /// window's undo) and the window gets it with the scene.
        /// </summary>
        JObject StartCloudImport(JObject m)
        {
            var path = (string)m["path"];
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Error("the point cloud file '" + path + "' was not found", SceneProtocol.CloudImport);
            if (!PointCloud.PointCloudReader.Handles(path))
                return Error("DWSIM does not read '" + Path.GetExtension(path) + "' as a point cloud; it reads " + string.Join(", ", PointCloud.PointCloudReader.Extensions) + " (export E57 from the scanner's program)", SceneProtocol.CloudImport);
            if (Interlocked.CompareExchange(ref indexing, 1, 0) != 0) return Error("a point cloud is being indexed already", SceneProtocol.CloudImport);
            string flowsheetPath = null;
            try { flowsheetPath = fs.FilePath; } catch (Exception) { }
            var name = Path.GetFileName(path);
            CloudStatus("importing", "Reading " + name + "...", 0);
            Task.Run(() =>
            {
                try
                {
                    var r = PointCloud.CloudStore.Reference(path, flowsheetPath);
                    PointCloud.PlantClouds have = null;
                    ModelImport.PlantModelImport model = null;
                    OnUi(() =>
                    {
                        have = PointCloud.CloudStore.Load(fs);
                        model = ModelImport.ModelStore.Load(fs);
                    });
                    if (have.Clouds.Any(c => c.Fingerprint == r.Fingerprint))
                    {
                        CloudStatus("failed", "The flowsheet has the point cloud " + name + " already.");
                        return;
                    }
                    PointCloud.CloudIndex index;
                    using (var tree = PointCloud.CloudStore.Import(r, path, CloudProgress(name))) index = tree.Index;
                    if (index.Count == 0) throw new InvalidDataException("the file does not have any points");
                    r.Place = PointCloud.CloudScene.Place(index, model);
                    OnUi(() =>
                    {
                        lock (gate)
                        {
                            Remember();
                            var clouds = PointCloud.CloudStore.Load(fs);
                            clouds.Clouds.Add(r);
                            PointCloud.CloudStore.Save(fs, clouds);
                        }
                    });
                    wake.Set();
                    CloudStatus("done", PointCloud.CloudScene.Summary(r, index));
                }
                catch (Exception ex)
                {
                    CloudStatus("failed", "DWSIM could not read the point cloud " + name + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally { Interlocked.Exchange(ref indexing, 0); }
            });
            return null;
        }

        CancellationTokenSource extracting;

        /// <summary>True while the plant is looked for in a point cloud in the background.</summary>
        public bool ExtractingCloud => Volatile.Read(ref extracting) != null;

        /// <summary>True when a plant model is what an extraction made from a point cloud.</summary>
        static bool FromCloud(ModelImport.PlantModelImport model) =>
            (model?.Model?.Path ?? "").EndsWith(PointCloud.CloudExtraction.Extension, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Looks for the plant in a point cloud off the interface thread: the extraction reads the
        /// cache, its result is saved beside it and read as a plant model that lies on the cloud,
        /// and the flowsheet takes that model with the proposals for its equipment (one step of the
        /// window's undo). The simulation is not changed: the user accepts each piece in the review.
        /// </summary>
        JObject StartCloudExtract(JObject m)
        {
            const string type = SceneProtocol.CloudExtract;
            if ((bool?)m["cancel"] ?? false)
            {
                var running = Volatile.Read(ref extracting);
                if (running == null) return Error("an extraction is not running", type);
                try { running.Cancel(); } catch (ObjectDisposedException) { }
                return null;
            }
            var clouds = PointCloud.CloudStore.Load(fs);
            var id = (string)m["id"];
            var cloud = id == null && clouds.Clouds.Count == 1 ? clouds.Clouds[0] : clouds.Clouds.FirstOrDefault(c => c.Id == id);
            if (cloud == null) return Error(id == null ? "the extraction needs the id of a point cloud" : "the flowsheet does not have the point cloud '" + id + "'", type);
            var folder = PointCloud.CloudStore.CacheFolder(cloud);
            if (!PointCloud.CloudOctree.Exists(folder)) return Error("the point cloud is not indexed on this computer yet", type);
            var had = ModelImport.ModelStore.Load(fs);
            if (had?.Model != null && !FromCloud(had) && !((bool?)m["replace"] ?? false))
                return Error("the flowsheet has a plant model already, and the extraction would take its place; send replace to go on", type);
            if (Volatile.Read(ref importing) != 0) return Error("the plant model is busy", type);
            var source = new CancellationTokenSource();
            if (Interlocked.CompareExchange(ref extracting, source, null) != null)
            {
                source.Dispose();
                return Error("an extraction is running already", type);
            }
            Interlocked.Exchange(ref importing, 1);
            var name = Path.GetFileName(cloud.Path ?? "");
            var place = cloud.Place;
            CloudStatus("extracting", name + ": reading the points...", 0);
            Task.Run(() =>
            {
                try
                {
                    var last = DateTime.MinValue;
                    Action<string, double> progress = (what, done) =>
                    {
                        var now = DateTime.UtcNow;
                        if ((now - last).TotalMilliseconds < 250) return;
                        last = now;
                        CloudStatus("extracting", name + ": " + what.Substring(0, 1).ToLowerInvariant() + what.Substring(1), done);
                    };
                    PointCloud.CloudExtraction x;
                    var file = Path.Combine(folder, PointCloud.CloudExtraction.FileName);
                    // its own handle on the cache: the measuring keeps working meanwhile
                    using (var tree = PointCloud.CloudOctree.Open(folder))
                    {
                        x = PointCloud.CloudExtract.Run(new PointCloud.CloudQuery(tree), new PointCloud.ExtractOptions { Progress = (what, done) => progress(what, 0.9 * done), Cancel = source.Token });
                        x.WriteClasses(tree, done => progress("Writing the class of each point...", 0.9 + 0.08 * done), source.Token);
                    }
                    source.Token.ThrowIfCancellationRequested();
                    x.Save(file);
                    var reference = ModelImport.ModelImporter.Reference(file, x.ToModel(file));
                    reference.Sha256 = null;
                    reference.Place = x.Placement(place);
                    var r = ModelImport.ModelImporter.Import(file, reference);
                    var stored = new ModelImport.PlantModelImport { Model = r.Reference };
                    List<ModelImport.SegmentGroup> segments;
                    stored.Groups = ModelImport.ModelAnalysis.Analyze(null, r, FlowsheetUnits(), out segments);
                    source.Token.ThrowIfCancellationRequested();
                    OnUi(() =>
                    {
                        lock (gate)
                        {
                            Remember();
                            ModelImport.ModelStore.Save(fs, stored);
                        }
                    });
                    wake.Set();
                    CloudStatus("extracted", x.Summary() + " " + ModelImport.ModelAnalysis.Summary(stored.Groups, segments), 1);
                }
                catch (OperationCanceledException)
                {
                    CloudStatus("cancelled", "The extraction of " + name + " was cancelled.");
                }
                catch (Exception ex)
                {
                    CloudStatus("failed", "DWSIM could not find the plant in " + name + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally
                {
                    Interlocked.Exchange(ref importing, 0);
                    Interlocked.Exchange(ref extracting, null);
                    source.Dispose();
                }
            });
            return null;
        }

        /// <summary>{id}: takes a cloud out of the flowsheet (its file and its cache stay), as one step of the window's undo.</summary>
        JObject CloudRemove(JObject m)
        {
            var id = (string)m["id"];
            var clouds = PointCloud.CloudStore.Load(fs);
            if (clouds.Clouds.All(c => c.Id != id)) return Error("the flowsheet does not have the point cloud '" + id + "'", SceneProtocol.CloudRemove);
            Remember();
            clouds.Clouds.RemoveAll(c => c.Id == id);
            clouds.Fits?.RemoveAll(f => f.Cloud == id);
            PointCloud.CloudStore.Save(fs, clouds);
            // the cache may be deleted now: the measuring lets go of it
            Task.Run(() => CloseClouds(id));
            return null;
        }

        /// <summary>{id, hidden}: hides or shows a cloud; the flowsheet keeps the choice.</summary>
        JObject CloudShow(JObject m)
        {
            var id = (string)m["id"];
            var clouds = PointCloud.CloudStore.Load(fs);
            var cloud = clouds.Clouds.FirstOrDefault(c => c.Id == id);
            if (cloud == null) return Error("the flowsheet does not have the point cloud '" + id + "'", SceneProtocol.CloudShow);
            var hidden = (bool?)m["hidden"] ?? false;
            if (cloud.Hidden == hidden) return null;
            Remember();
            cloud.Hidden = hidden;
            PointCloud.CloudStore.Save(fs, clouds);
            return null;
        }

        // ---- an existing plant: hidden volumes, clashes and the deviation map ----

        /// <summary>{id, box, name}: hides the points of a cloud inside a box of the plant, as one step of the window's undo.</summary>
        JObject CloudHide(JObject m)
        {
            const string type = SceneProtocol.CloudHide;
            var id = (string)m["id"];
            var clouds = PointCloud.CloudStore.Load(fs);
            var cloud = clouds.Clouds.FirstOrDefault(c => c.Id == id);
            if (cloud == null) return Error("the flowsheet does not have the point cloud '" + id + "'", type);
            var box = PointCloud.CloudMeasure.Numbers(m["box"], 6);
            if (box == null) return Error("a hidden volume is a box: its two corners, six lengths", type);
            var min = new[] { Math.Min(box[0], box[3]), Math.Min(box[1], box[4]), Math.Min(box[2], box[5]) };
            var max = new[] { Math.Max(box[0], box[3]), Math.Max(box[1], box[4]), Math.Max(box[2], box[5]) };
            if (max[0] - min[0] < 1e-3 || max[1] - min[1] < 1e-3 || max[2] - min[2] < 1e-3) return Error("the box of a hidden volume needs a size along its three axes", type);
            if (min.Concat(max).Any(v => Math.Abs(v) > 1e7)) return Error("the box of a hidden volume is too far away", type);
            if (cloud.Hides != null && cloud.Hides.Count >= PointCloud.CloudCheck.MostHides)
                return Error("a point cloud takes " + PointCloud.CloudCheck.MostHides + " hidden volumes at most; restore one first", type);
            Remember();
            if (cloud.Hides == null) cloud.Hides = new List<PointCloud.CloudHide>();
            var name = ((string)m["name"] ?? "").Trim();
            if (name.Length == 0)
            {
                var n = cloud.Hides.Count + 1;
                while (cloud.Hides.Any(h => h.Name == "Volume " + n)) n++;
                name = "Volume " + n;
            }
            cloud.Hides.Add(PointCloud.CloudHide.FromPlant(cloud.Place, min, max, name));
            PointCloud.CloudStore.Save(fs, clouds);
            return null;
        }

        /// <summary>{id, index}: shows a hidden volume of a cloud again, or all of them without index, as one step of the window's undo.</summary>
        JObject CloudRestore(JObject m)
        {
            const string type = SceneProtocol.CloudRestore;
            var id = (string)m["id"];
            var clouds = PointCloud.CloudStore.Load(fs);
            var cloud = clouds.Clouds.FirstOrDefault(c => c.Id == id);
            if (cloud == null) return Error("the flowsheet does not have the point cloud '" + id + "'", type);
            if (cloud.Hides == null || cloud.Hides.Count == 0) return Error("the point cloud does not have hidden volumes", type);
            var index = (int?)m["index"];
            if (index.HasValue && (index.Value < 0 || index.Value >= cloud.Hides.Count)) return Error("the point cloud does not have the hidden volume " + index.Value, type);
            Remember();
            if (index.HasValue) cloud.Hides.RemoveAt(index.Value);
            else cloud.Hides.Clear();
            if (cloud.Hides.Count == 0) cloud.Hides = null;
            PointCloud.CloudStore.Save(fs, clouds);
            return null;
        }

        /// <summary>
        /// Looks for the objects of the flowsheet that have points of the clouds inside them, off
        /// the interface thread, and sends the list when it has it.
        /// </summary>
        JObject StartCloudClash(JObject m)
        {
            const string type = SceneProtocol.CloudClash;
            double tolerance = 0.05;
            if (m["tolerance"] != null && (!Finite(m["tolerance"], out tolerance) || tolerance < 0 || tolerance > 5))
                return Error("the tolerance of the clash list is a length from 0 to 5 m", type);
            var named = (m["objects"] as JArray)?.Select(t => (string)t).Where(t => !string.IsNullOrEmpty(t)).ToList();
            var only = (string)m["id"];
            Task.Run(() =>
            {
                var answer = SceneProtocol.Message(SceneProtocol.CloudClashes);
                answer["tolerance"] = tolerance;
                try
                {
                    PointCloud.PlantClouds clouds = null;
                    List<KeyValuePair<string, PointCloud.ScanShape>> solids = null;
                    HashSet<string> objects = null;
                    var tags = new Dictionary<string, string>();
                    OnUi(() =>
                    {
                        clouds = PointCloud.CloudStore.Load(fs);
                        var model = SceneBuilder.Model(fs);
                        solids = PointCloud.CloudCheck.Solids(model);
                        objects = named != null && named.Count > 0
                            ? new HashSet<string>(named)
                            : PointCloud.CloudCheck.New(fs, model, PointCloud.CloudCheck.Scanned(clouds, ModelImport.ModelStore.Load(fs)?.Groups));
                        foreach (var o in fs.SimulationObjects.Values) tags[o.Name] = o.GraphicObject?.Tag ?? o.Name;
                    });
                    var items = new List<PointCloud.CloudClash>();
                    int tested = 0, read = 0;
                    lock (cloudWork)
                    {
                        foreach (var c in clouds.Clouds.Where(c => !c.Hidden && (only == null || c.Id == only)))
                        {
                            var q = QueryOf(c);
                            if (q == null) continue;
                            read++;
                            int n;
                            items.AddRange(PointCloud.CloudCheck.Clashes(solids, c, q, new PointCloud.ClashOptions { Tolerance = tolerance, Objects = objects }, out n));
                            tested = Math.Max(tested, n);
                        }
                    }
                    if (read == 0)
                    {
                        answer["ok"] = false;
                        answer["text"] = "The flowsheet does not have a point cloud that is shown and indexed on this computer.";
                    }
                    else
                    {
                        answer["ok"] = true;
                        answer["tested"] = tested;
                        answer["items"] = new JArray(items.OrderByDescending(i => i.Points).Select(i =>
                        {
                            string tag;
                            return new JObject
                            {
                                ["id"] = i.Object, ["tag"] = tags.TryGetValue(i.Object, out tag) ? tag : i.Tag ?? i.Object, ["line"] = i.IsLine,
                                ["points"] = i.Points, ["depth"] = Math.Round(i.Depth, 3), ["at"] = PointCloud.CloudMeasure.Array(i.At), ["cloud"] = i.Cloud
                            };
                        }));
                        var mm = (1000 * tolerance).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                        var found = items.Select(i => i.Object).Distinct().Count();
                        var what = tested == 1 ? "The object that was tested" : "The " + tested + " objects that were tested";
                        answer["text"] = tested == 0
                            ? "The flowsheet does not have new equipment or lines to test against the point cloud."
                            : found == 0
                                ? what + (tested == 1 ? " is" : " are") + " clear of the point cloud (tolerance " + mm + " mm)."
                                : tested == 1
                                    ? what + " has points of the cloud inside it (tolerance " + mm + " mm)."
                                    : found + " of the " + tested + " objects that were tested " + (found == 1 ? "has" : "have") + " points of the cloud inside (tolerance " + mm + " mm).";
                    }
                }
                catch (Exception ex)
                {
                    answer["ok"] = false;
                    answer["text"] = "DWSIM could not test the flowsheet against the point cloud: " + (ex.InnerException?.Message ?? ex.Message);
                }
                if (m["ref"] != null) answer["ref"] = m["ref"].DeepClone();
                Send(answer);
            });
            return null;
        }

        int comparing;

        /// <summary>True while a deviation map is written in the background.</summary>
        public bool ComparingCloud => Volatile.Read(ref comparing) != 0;

        /// <summary>
        /// Writes the deviation map of a cloud off the interface thread: the distance of each of
        /// its points to the equipment of the flowsheet or to the plant model. The window is told
        /// how it goes, and colours the cloud by the map when it is there.
        /// </summary>
        JObject StartCloudDeviation(JObject m)
        {
            const string type = SceneProtocol.CloudDeviation;
            var clouds = PointCloud.CloudStore.Load(fs);
            var id = (string)m["id"];
            var cloud = id == null && clouds.Clouds.Count == 1 ? clouds.Clouds[0] : clouds.Clouds.FirstOrDefault(c => c.Id == id);
            if (cloud == null) return Error(id == null ? "the deviation map needs the id of a point cloud" : "the flowsheet does not have the point cloud '" + id + "'", type);
            var folder = PointCloud.CloudStore.CacheFolder(cloud);
            if (!PointCloud.CloudOctree.Exists(folder)) return Error("the point cloud is not indexed on this computer yet", type);
            if ((bool?)m["clear"] ?? false)
            {
                if (Volatile.Read(ref comparing) != 0) return Error("a deviation map is being written", type);
                try { PointCloud.CloudCheck.ClearDeviation(folder); }
                catch (Exception ex) { return Error("the deviation map could not be taken away: " + ex.Message, type); }
                Refresh();
                return null;
            }
            double range = 0.1;
            if (m["range"] != null && (!Finite(m["range"], out range) || range < 0.005 || range > 10))
                return Error("the range of the deviation map is a length from 5 mm to 10 m", type);
            var stored = ModelImport.ModelStore.Load(fs);
            var hasModel = stored?.Model != null && !FromCloud(stored);
            var against = (string)m["against"] ?? (hasModel ? "model" : "flowsheet");
            if (against != "model" && against != "flowsheet") return Error("a deviation map is made against the flowsheet or the model", type);
            if (against == "model" && !hasModel)
                return Error(stored?.Model == null ? "the flowsheet does not have a plant model" : "the plant model of the flowsheet came from the cloud itself; compare with the flowsheet", type);
            string modelFile = null;
            if (against == "model")
            {
                modelFile = ModelImport.ModelImporter.Locate(stored.Model, fs.FilePath);
                if (modelFile == null) return Error("the file of the plant model was not found", type);
            }
            if (Interlocked.CompareExchange(ref comparing, 1, 0) != 0) return Error("a deviation map is being written already", type);
            var name = Path.GetFileName(cloud.Path ?? "");
            CloudStatus("comparing", name + ": reading the " + (against == "model" ? "plant model" : "equipment of the flowsheet") + "...", 0);
            Task.Run(() =>
            {
                try
                {
                    var reference = new PointCloud.CheckReference(range);
                    if (against == "model") reference.Add(ModelImport.ModelImporter.ReadPlaced(modelFile, stored.Model));
                    else
                    {
                        List<KeyValuePair<string, PointCloud.ScanShape>> solids = null;
                        OnUi(() => solids = PointCloud.CloudCheck.Solids(SceneBuilder.Model(fs)));
                        foreach (var s in solids) reference.Add(s.Value);
                    }
                    if (reference.Empty) throw new InvalidOperationException(against == "model" ? "the plant model does not have triangles" : "the flowsheet does not have equipment in the plant");
                    var last = DateTime.MinValue;
                    PointCloud.DeviationInfo info;
                    // its own handle on the cache: the measuring keeps working meanwhile
                    using (var tree = PointCloud.CloudOctree.Open(folder))
                        info = PointCloud.CloudCheck.WriteDeviation(tree, cloud, reference, against, done =>
                        {
                            var now = DateTime.UtcNow;
                            if ((now - last).TotalMilliseconds < 250) return;
                            last = now;
                            CloudStatus("comparing", name + ": measuring the distance of each point...", done);
                        });
                    Refresh();
                    CloudStatus("compared", info.Summary(), 1);
                }
                catch (Exception ex)
                {
                    CloudStatus("failed", "DWSIM could not compare " + name + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally
                {
                    Interlocked.Exchange(ref comparing, 0);
                }
            });
            return null;
        }

        // ---- measuring on a cloud ----

        /// <summary>One search of the caches at a time: a fit reads many nodes, and the caches are shared files.</summary>
        readonly object cloudWork = new object();
        readonly Dictionary<string, PointCloud.CloudQuery> cloudQueries = new Dictionary<string, PointCloud.CloudQuery>();

        /// <summary>The open cache of a cloud, or null when the cache is not made yet. Called under <see cref="cloudWork"/>.</summary>
        PointCloud.CloudQuery QueryOf(PointCloud.CloudReference r)
        {
            PointCloud.CloudQuery q;
            if (cloudQueries.TryGetValue(r.Id, out q)) return q;
            var folder = PointCloud.CloudStore.CacheFolder(r);
            if (!PointCloud.CloudOctree.Exists(folder)) return null;
            q = new PointCloud.CloudQuery(PointCloud.CloudOctree.Open(folder));
            cloudQueries[r.Id] = q;
            return q;
        }

        /// <summary>Closes the caches the measuring opened (one cloud's, or all of them).</summary>
        void CloseClouds(string id = null)
        {
            lock (cloudWork)
            {
                foreach (var key in cloudQueries.Keys.Where(k => id == null || k == id).ToList())
                {
                    try { cloudQueries[key].Tree.Dispose(); } catch (Exception) { }
                    cloudQueries.Remove(key);
                }
            }
        }

        /// <summary>
        /// Looks for the point under a click, or fits a shape round a point, off the interface
        /// thread, and sends the answer when it has it.
        /// </summary>
        JObject StartCloudMeasure(string type, JObject m)
        {
            var pick = type == SceneProtocol.CloudPick;
            if (pick && (PointCloud.CloudMeasure.Numbers(m["origin"]) == null || PointCloud.CloudMeasure.Numbers(m["dir"]) == null))
                return Error("a click on the cloud needs the origin and the direction of its ray", type);
            var point = pick ? null : PointCloud.CloudMeasure.Numbers(m["point"]);
            if (!pick && point == null) return Error("a fit needs the point it starts from", type);
            Task.Run(() =>
            {
                var answer = SceneProtocol.Message(pick ? SceneProtocol.CloudPicked : SceneProtocol.CloudFitted);
                try
                {
                    PointCloud.PlantClouds clouds = null;
                    OnUi(() => clouds = PointCloud.CloudStore.Load(fs));
                    JObject result;
                    lock (cloudWork)
                    {
                        if (pick)
                        {
                            var open = new List<KeyValuePair<PointCloud.CloudReference, PointCloud.CloudQuery>>();
                            foreach (var c in clouds.Clouds.Where(c => !c.Hidden))
                            {
                                var q = QueryOf(c);
                                if (q != null) open.Add(new KeyValuePair<PointCloud.CloudReference, PointCloud.CloudQuery>(c, q));
                            }
                            result = PointCloud.CloudMeasure.Pick(open, m);
                        }
                        else
                        {
                            var id = (string)m["id"];
                            var kind = (string)m["kind"] ?? "cylinder";
                            var cloud = clouds.Clouds.FirstOrDefault(c => c.Id == id);
                            var q = cloud == null ? null : QueryOf(cloud);
                            result = q == null
                                ? new JObject { ["ok"] = false, ["kind"] = kind, ["message"] = "The flowsheet does not have that point cloud, or its cache is not made yet." }
                                : PointCloud.CloudMeasure.Fit(cloud, q, kind, point);
                        }
                    }
                    foreach (var p in result.Properties()) answer[p.Name] = p.Value;
                }
                catch (Exception ex)
                {
                    answer["ok"] = false;
                    answer["point"] = JValue.CreateNull();
                    answer["message"] = "DWSIM could not read the point cloud: " + (ex.InnerException?.Message ?? ex.Message);
                }
                if (m["ref"] != null) answer["ref"] = m["ref"].DeepClone();
                Send(answer);
            });
            return null;
        }

        /// <summary>{id, off, rot}: moves and turns a cloud in the plant (metres, degrees), as one step of the window's undo.</summary>
        JObject CloudPlace(JObject m)
        {
            var id = (string)m["id"];
            var clouds = PointCloud.CloudStore.Load(fs);
            var cloud = clouds.Clouds.FirstOrDefault(c => c.Id == id);
            if (cloud == null) return Error("the flowsheet does not have the point cloud '" + id + "'", SceneProtocol.CloudPlace);
            var off = m["off"] == null ? (double[])cloud.Place.Offset.Clone() : PointCloud.CloudMeasure.Numbers(m["off"]);
            double rot = cloud.Place.Rotation;
            if (off == null || m["rot"] != null && !Finite(m["rot"], out rot)) return Error("the place of a point cloud is three lengths and a turn", SceneProtocol.CloudPlace);
            if (off.Any(v => Math.Abs(v) > 1e7)) return Error("a point cloud cannot be moved that far", SceneProtocol.CloudPlace);
            rot = ((rot % 360) + 360) % 360;
            if (off.SequenceEqual(cloud.Place.Offset) && rot == cloud.Place.Rotation) return null;
            Remember();
            cloud.Place.Offset = off;
            cloud.Place.Rotation = rot;
            PointCloud.CloudStore.Save(fs, clouds);
            return null;
        }

        /// <summary>
        /// {fit, objectType, tag} or {fit, id}: a fitted cylinder or sphere becomes a new unit
        /// operation, or an object of the flowsheet takes its place and its size. A vessel added
        /// here takes the diameter and the length of the shell as its dimensions; the 3D model
        /// keeps the size of any other object, and the flowsheet keeps what was measured with the
        /// object for the sizes to be checked against later. One step of the window's undo.
        /// </summary>
        JObject CloudCreate(JObject m)
        {
            const string type = SceneProtocol.CloudCreate;
            var fit = m["fit"] as JObject;
            var kind = (string)fit?["kind"];
            double radius;
            if (fit == null || !Finite(fit["radius"], out radius) || !(radius > 0)) return Error("an object is made from a fitted cylinder or sphere", type);
            // the shell in the plant, mm: where it stands, its diameter, its length, its top and its bottom
            double x, y, top, bottom, length, turn = 0;
            var d = 2000 * radius;
            var horizontal = false;
            double[] a, b = null;
            if (kind == "cylinder")
            {
                a = PointCloud.CloudMeasure.Numbers(fit["a"]);
                b = PointCloud.CloudMeasure.Numbers(fit["b"]);
                if (a == null || b == null) return Error("a fitted cylinder has two ends", type);
                double dx = b[0] - a[0], dy = b[1] - a[1], dz = b[2] - a[2];
                length = 1000 * Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (!(length > 0)) return Error("a fitted cylinder has two ends", type);
                horizontal = Math.Abs(dz) * 1000 < 0.7071 * length;
                x = 500 * (a[0] + b[0]);
                y = 500 * (a[1] + b[1]);
                if (horizontal)
                {
                    top = 500 * (a[2] + b[2]) + d / 2;
                    bottom = top - d;
                    turn = Math.Atan2(dy, dx) * 180 / Math.PI;
                }
                else
                {
                    top = 1000 * Math.Max(a[2], b[2]);
                    bottom = 1000 * Math.Min(a[2], b[2]);
                }
            }
            else if (kind == "sphere")
            {
                a = PointCloud.CloudMeasure.Numbers(fit["centre"]);
                if (a == null) return Error("a fitted sphere has a centre", type);
                x = 1000 * a[0];
                y = 1000 * a[1];
                top = 1000 * a[2] + d / 2;
                bottom = top - d;
                length = d;
            }
            else return Error("an object is made from a fitted cylinder or sphere", type);
            if (Math.Min(d, length) < PlantModelBuilder.MinSize || Math.Max(d, length) > PlantModelBuilder.MaxSize)
                return Error("a size must lie between " + PlantModelBuilder.MinSize / 1000 + " and " + PlantModelBuilder.MaxSize / 1000 + " m", type);
            if (!(top > PlantModelBuilder.MinSize)) return Error("the shape lies below the ground of the plant; move the point cloud first", type);

            var id = (string)m["id"];
            ISimulationObject obj;
            var created = id == null;
            var from3D = true;
            var sizes = PlantSizes.Load(fs);
            if (created)
            {
                var requested = (string)m["objectType"] ?? (kind == "sphere" || d > 4000 && length < 2 * d ? "Tank" : "Vessel");
                var added = Add(new JObject { ["objectType"] = requested, ["tag"] = m["tag"], ["x"] = Math.Round(x), ["y"] = Math.Round(y), ["z"] = 0 });
                if (SceneProtocol.TypeOf(added) == SceneProtocol.Error) return added;
                id = (string)added["id"];
                if (!fs.SimulationObjects.TryGetValue(id, out obj)) return Error("DWSIM did not add the object", type);
                sizes = PlantSizes.Load(fs);
            }
            else
            {
                if (!fs.SimulationObjects.TryGetValue(id, out obj)) return Error("there is no object '" + id + "'", type);
                if (ModelImport.ModelAnalysis.Placements(ModelImport.ModelStore.Load(fs)?.Groups).ContainsKey(id))
                    return Error((obj.GraphicObject?.Tag ?? id) + " stands where the plant model puts it; clear its group in the review to give it a fit", type);
                ItemSize old;
                from3D = sizes.TryGetValue(id, out old) && old.From3D;
                Remember(from3D);
            }
            var tag = obj.GraphicObject?.Tag ?? id;
            // a vessel of the 3D window takes the shell as its dimensions, and its item is drawn from them
            var shell = from3D && kind == "cylinder" && PlantModelBuilder.ApplyShell(obj, d, length, horizontal);
            var natural = PlantModelBuilder.NaturalSize(obj);
            double z;
            ItemSize size = null;
            if (natural.X > 0)
            {
                if (shell)
                {
                    // the item keeps its own shape and is lifted until its top is where the scan has it
                    z = Math.Max(0, Math.Round(top - natural.Z));
                    size = new ItemSize { L = Math.Round(natural.X), W = Math.Round(natural.Y), H = Math.Round(top - z), From3D = true };
                }
                else
                {
                    // the item is stretched over the shape; one high above the ground stands on a structure
                    z = bottom > 3000 ? Math.Round(bottom - 1000) : 0;
                    size = new ItemSize { L = Math.Round(horizontal ? length : d), W = Math.Round(d), H = Math.Round(top - z), From3D = from3D };
                    if (from3D)
                        try { PlantModelBuilder.ApplySize(obj, size); }
                        catch (Exception) { }
                }
            }
            else z = Math.Max(0, Math.Round(bottom));
            if (z > MaxElevation) return Error("an elevation must lie between " + MinElevation / 1000 + " and " + MaxElevation / 1000 + " m", type);
            var layout = PlantLayout.Load(fs);
            layout[id] = new Placement { X = Math.Round(x), Y = Math.Round(y), Z = z, Rot = QuarterTurn(turn) };
            PlantLayout.Save(fs, layout);
            if (size != null)
            {
                sizes[id] = size;
                PlantSizes.Save(fs, sizes);
            }
            // what was measured stays with the object, in the frame of the cloud's file
            var clouds = PointCloud.CloudStore.Load(fs);
            var cloud = clouds.Clouds.FirstOrDefault(c => c.Id == (string)fit["id"]);
            if (cloud != null)
            {
                if (clouds.Fits == null) clouds.Fits = new List<PointCloud.CloudFitRecord>();
                clouds.Fits.RemoveAll(f => f.Object == id);
                var scale = cloud.Place.Scale > 0 ? cloud.Place.Scale : 1;
                clouds.Fits.Add(new PointCloud.CloudFitRecord
                {
                    Object = id, Cloud = cloud.Id, Kind = kind, Radius = radius / scale,
                    A = PointCloud.CloudMeasure.FromPlant(cloud.Place, a),
                    B = b == null ? null : PointCloud.CloudMeasure.FromPlant(cloud.Place, b)
                });
                PointCloud.CloudStore.Save(fs, clouds);
            }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var text = tag + (created ? " was made from the " : " took the ") + (kind == "sphere" ? "sphere" : "cylinder") + ": " + (d / 1000).ToString("0.###", inv) + " m across"
                + (kind == "cylinder" ? ", " + (length / 1000).ToString("0.###", inv) + " m long" : "") + ".";
            if (size == null) text += " The 3D model does not size this kind of object, so it only took the place.";
            else if (!from3D) text += " It came from the flowsheet, so the 3D model took the size and the unit operation keeps its own.";
            if (horizontal)
            {
                var skew = Math.Abs(((turn % 90) + 90) % 90);
                if (Math.Min(skew, 90 - skew) > 5) text += " The 3D model turns an item by quarter turns, so it does not lie along the scan.";
            }
            var answer = SceneProtocol.Message(SceneProtocol.CloudCreated);
            answer["id"] = id;
            answer["tag"] = tag;
            answer["created"] = created;
            answer["text"] = text;
            return answer;
        }

        /// <summary>
        /// The cloud a bridge message speaks of (the one named, else the one that has an extraction)
        /// and its extraction, which is null when the plant was not looked for in it yet.
        /// </summary>
        PointCloud.CloudReference BridgeCloud(JObject m, PointCloud.PlantClouds clouds, out PointCloud.CloudExtraction x)
        {
            x = null;
            var id = (string)m["id"];
            Func<PointCloud.CloudReference, string> file = c => Path.Combine(PointCloud.CloudStore.CacheFolder(c), PointCloud.CloudExtraction.FileName);
            var cloud = id != null ? clouds.Clouds.FirstOrDefault(c => c.Id == id)
                : clouds.Clouds.FirstOrDefault(c => File.Exists(file(c))) ?? clouds.Clouds.FirstOrDefault();
            if (cloud == null) return null;
            try { if (File.Exists(file(cloud))) x = PointCloud.CloudExtraction.Load(file(cloud)); }
            catch (Exception) { x = null; }
            return cloud;
        }

        static JArray Numbers(IEnumerable<double> values, int digits = 3) => new JArray(values.Select(v => Math.Round(v, digits)));

        /// <summary>What the extraction of a cloud says to the simulation: the lines with their profiles and the table of the equipment.</summary>
        JObject CloudBridgeInfo(JObject m)
        {
            const string type = SceneProtocol.CloudBridge;
            var clouds = PointCloud.CloudStore.Load(fs);
            PointCloud.CloudExtraction x;
            var cloud = BridgeCloud(m, clouds, out x);
            if (cloud == null) return Error("the flowsheet does not have a point cloud", type);
            var groups = ModelImport.ModelStore.Load(fs)?.Groups;
            var answer = SceneProtocol.Message(SceneProtocol.CloudBridged);
            answer["id"] = cloud.Id;
            answer["extracted"] = x != null;
            var lines = new JArray();
            if (x != null)
            {
                var field = PointCloud.CloudBridge.Lines(x, cloud.Place);
                PointCloud.CloudBridge.Associate(field, x, cloud.Place, groups);
                var proposals = PointCloud.CloudBridge.Proposals(fs, field).ToDictionary(p => p.Line);
                foreach (var l in field.Where(q => q.Length >= 0.5).OrderByDescending(q => proposals.ContainsKey(q)).ThenByDescending(q => q.Length))
                {
                    PointCloud.LineProposal p;
                    proposals.TryGetValue(l, out p);
                    var profile = PointCloud.CloudBridge.Profile(l, new PointCloud.ProfileOptions { Schedule = (string)m["schedule"] ?? "40", Reversed = p != null && p.Reversed });
                    var o = new JObject
                    {
                        ["name"] = l.Name, ["length"] = Math.Round(profile.Length, 2), ["rise"] = Math.Round(profile.Rise, 2),
                        ["from"] = l.From, ["to"] = l.To, ["elbows90"] = profile.Elbows90, ["elbows45"] = profile.Elbows45, ["tees"] = profile.Tees,
                        ["reducers"] = profile.Reducers, ["fittings"] = l.Fittings, ["notes"] = new JArray(profile.Notes),
                        ["path"] = new JArray(l.Path.Select(q => Numbers(q))),
                        ["sizes"] = new JArray(profile.Sizes.Select(s => new JObject
                        {
                            ["text"] = s.Text(), ["nominal"] = s.Nominal, ["schedule"] = s.Schedule, ["measured"] = Math.Round(s.Measured, 1),
                            ["od"] = Math.Round(1000 * s.OD, 2), ["id"] = Math.Round(1000 * s.ID, 2), ["insulation"] = s.Insulation
                        })),
                        ["schedules"] = new JArray(profile.Sizes.Count > 0 ? IsometricImport.Schedules(profile.Sizes[0].Nominal) : new List<string>())
                    };
                    if (p != null)
                    {
                        o["target"] = p.Target; o["targetTag"] = p.TargetTag; o["targetKind"] = p.TargetKind; o["reversed"] = p.Reversed;
                        o["fromTag"] = p.FromTag; o["toTag"] = p.ToTag;
                        if (p.Length.HasValue)
                            o["now"] = new JObject { ["length"] = Math.Round(p.Length.Value, 2), ["rise"] = Math.Round(p.Rise ?? 0, 2), ["diameter"] = Math.Round(p.Diameter ?? 0, 1) };
                    }
                    lines.Add(o);
                }
            }
            answer["lines"] = lines;
            var table = PointCloud.CloudBridge.Compare(fs, x, cloud.Place, groups, clouds.Fits, f => clouds.Clouds.FirstOrDefault(c => c.Id == f.Cloud)?.Place);
            answer["equipment"] = new JArray(table.Select(c => new JObject
            {
                ["id"] = c.Object, ["tag"] = c.Tag, ["equipment"] = c.Equipment, ["source"] = c.Source, ["note"] = c.Note,
                ["rows"] = new JArray(c.Rows.Select(r => new JObject
                {
                    ["name"] = r.Name, ["unit"] = r.Unit, ["simulation"] = r.Simulation, ["field"] = r.Field,
                    ["simulationText"] = r.SimulationText, ["fieldText"] = r.FieldText, ["writable"] = r.Writable, ["differs"] = r.Differs
                }))
            }));
            answer["pipes"] = new JArray(fs.SimulationObjects.Values.Where(o => o is DWSIM.UnitOperations.UnitOperations.Pipe).OrderBy(o => o.GraphicObject?.Tag)
                .Select(o => new JObject { ["id"] = o.Name, ["tag"] = o.GraphicObject?.Tag ?? o.Name }));
            return answer;
        }

        /// <summary>Writes the profile of a line of the field to a Pipe Segment, or to a new one in the place of a stream.</summary>
        JObject CloudLineApply(JObject m)
        {
            const string type = SceneProtocol.CloudLineApply;
            var clouds = PointCloud.CloudStore.Load(fs);
            PointCloud.CloudExtraction x;
            var cloud = BridgeCloud(m, clouds, out x);
            if (cloud == null || x == null) return Error("find the plant in the point cloud first", type);
            var name = (string)m["line"];
            var line = PointCloud.CloudBridge.Lines(x, cloud.Place).FirstOrDefault(l => l.Name == name);
            if (line == null) return Error("the extraction does not have the line '" + name + "'", type);
            var target = (string)m["target"];
            ISimulationObject obj;
            if (target == null || !fs.SimulationObjects.TryGetValue(target, out obj)) return Error("there is no object '" + target + "'", type);
            var stream = obj.GraphicObject != null && obj.GraphicObject.ObjectType == ObjectType.MaterialStream;
            if (!(obj is DWSIM.UnitOperations.UnitOperations.Pipe) && !stream) return Error("a profile goes to a Pipe Segment or to a material stream", type);
            double insulation = 0;
            if (m["insulation"] != null && m["insulation"].Type != JTokenType.Null && (!Finite(m["insulation"], out insulation) || insulation < 0 || insulation > 500))
                return Error("the insulation is a thickness between 0 and 500 mm", type);
            var options = new PointCloud.ProfileOptions
            {
                Schedule = (string)m["schedule"] ?? "40", Nominal = (string)m["nominal"], Reversed = (bool?)m["reversed"] ?? false, Tees = (bool?)m["tees"] ?? true,
                Insulation = m["insulation"] != null && m["insulation"].Type != JTokenType.Null ? insulation : (double?)null
            };
            var profile = PointCloud.CloudBridge.Profile(line, options);
            if (!profile.Route.Any(r => r.IsStraight)) return Error("the line does not have a leg to make a profile from", type);

            Remember(true);
            Snapshot(stream ? SnapshotType.ObjectAddedOrRemoved : SnapshotType.ObjectData, stream ? null : obj);
            var pipe = PointCloud.CloudBridge.Apply(fs, profile, target, (string)m["tag"]);
            // the item of the Pipe Segment goes to where the scan has the line
            var where = PlantModelBuilder.RoutePlacement(pipe);
            if (where != null && where.Z >= MinElevation && where.Z <= MaxElevation)
            {
                var layout = PlantLayout.Load(fs);
                layout[pipe.Name] = where;
                PlantLayout.Save(fs, layout);
            }
            if (clouds.Lines == null) clouds.Lines = new List<PointCloud.CloudLineRecord>();
            clouds.Lines.RemoveAll(r => r.Object == pipe.Name);
            var first = profile.Sizes[0];
            clouds.Lines.Add(new PointCloud.CloudLineRecord
            {
                Object = pipe.Name, Cloud = cloud.Id, Lines = line.Lines.ToList(), Nominal = first.Nominal, Schedule = first.Schedule,
                Insulation = profile.Sizes.Max(s => s.Insulation), Reversed = options.Reversed
            });
            PointCloud.CloudStore.Save(fs, clouds);

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var tag = pipe.GraphicObject?.Tag ?? pipe.Name;
            var bends = profile.Elbows90 + profile.Elbows45;
            var text = tag + (stream ? " was made in the place of " + (obj.GraphicObject.Tag ?? target) + " with" : " took") + " the profile of " + line.Name + ": "
                + profile.Length.ToString("0.##", inv) + " m of " + string.Join(" and ", profile.Sizes.Select(s => s.Text()).Distinct()) + ", " + profile.Rise.ToString("0.##", inv) + " m of rise, "
                + bends + (bends == 1 ? " elbow" : " elbows") + (profile.Tees > 0 ? ", " + profile.Tees + (profile.Tees == 1 ? " tee" : " tees") : "") + ". Solve the flowsheet to see its pressure drop.";
            var answer = SceneProtocol.Message(SceneProtocol.CloudApplied);
            answer["id"] = pipe.Name;
            answer["tag"] = tag;
            answer["created"] = stream;
            answer["text"] = text;
            answer["notes"] = new JArray(profile.Notes);
            return answer;
        }

        /// <summary>Writes to an object the field values the user accepted in the table of the equipment.</summary>
        JObject CloudAccept(JObject m)
        {
            const string type = SceneProtocol.CloudAccept;
            var clouds = PointCloud.CloudStore.Load(fs);
            PointCloud.CloudExtraction x;
            var cloud = BridgeCloud(m, clouds, out x);
            if (cloud == null) return Error("the flowsheet does not have a point cloud", type);
            var id = (string)m["object"];
            var table = PointCloud.CloudBridge.Compare(fs, x, cloud.Place, ModelImport.ModelStore.Load(fs)?.Groups, clouds.Fits, f => clouds.Clouds.FirstOrDefault(c => c.Id == f.Cloud)?.Place);
            var row = table.FirstOrDefault(c => c.Object == id);
            ISimulationObject obj;
            if (row == null || !fs.SimulationObjects.TryGetValue(id ?? "", out obj)) return Error("the field does not have a shape for the object '" + id + "'", type);
            var accept = (m["accept"] as JArray ?? new JArray()).Select(t => (string)t).Where(t => t != null).ToList();
            if (!accept.Any(a => row.Row(a) != null && row.Row(a).Writable)) return Error(row.Tag + " does not keep any of the quantities that were accepted", type);
            Remember(true);
            Snapshot(SnapshotType.ObjectData, obj);
            var written = PointCloud.CloudBridge.Accept(fs, row, accept);
            if (written.Count == 0) return Error(row.Tag + " did not take the field values", type);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var parts = written.Select(w =>
            {
                var r = row.Row(w);
                return w + " " + (r.FieldText ?? r.Field.GetValueOrDefault().ToString("0.###", inv) + " " + r.Unit);
            });
            var answer = SceneProtocol.Message(SceneProtocol.CloudApplied);
            answer["id"] = id;
            answer["tag"] = row.Tag;
            answer["created"] = false;
            answer["text"] = row.Tag + " took from the field: " + string.Join(", ", parts) + ".";
            return answer;
        }

        DateTime lastCloudCheck = DateTime.MinValue;
        /// <summary>The clouds whose cache could not be made in this session, so that they are not tried over and over.</summary>
        readonly HashSet<string> cloudsFailed = new HashSet<string>();

        /// <summary>
        /// Makes the cache of a cloud again when it is missing and the file is found (the flowsheet
        /// came from another computer, the cache folder was cleaned, or a newer DWSIM keeps it in
        /// another way). One cloud at a time, in the background.
        /// </summary>
        void CheckCloudFiles()
        {
            if (Role != RoleWindow) return;
            lastCloudCheck = DateTime.UtcNow;
            JArray info;
            lock (gate) info = scene?["clouds"] as JArray;
            if (info == null) return;
            string id = null;
            lock (cloudsFailed)
                id = info.OfType<JObject>().Where(c => (string)c["folder"] == null && (bool?)c["found"] == true)
                    .Select(c => (string)c["id"]).FirstOrDefault(c => !cloudsFailed.Contains(c));
            if (id == null || Interlocked.CompareExchange(ref indexing, 1, 0) != 0) return;
            PointCloud.CloudReference r = null;
            string flowsheetPath = null;
            try
            {
                OnUi(() =>
                {
                    r = PointCloud.CloudStore.Load(fs).Clouds.FirstOrDefault(c => c.Id == id);
                    flowsheetPath = fs.FilePath;
                });
            }
            catch (Exception) { }
            var file = PointCloud.CloudStore.Locate(r, flowsheetPath);
            if (file == null) { Interlocked.Exchange(ref indexing, 0); return; }
            var name = Path.GetFileName(file);
            Task.Run(() =>
            {
                try
                {
                    // the file under that name may be another one now: the cache goes by what the file is
                    if (PointCloud.CloudStore.Fingerprint(file) != r.Fingerprint)
                        throw new InvalidDataException("the file changed since the flowsheet took it; remove the cloud and import it again");
                    CloudStatus("importing", "Preparing " + name + "...", 0);
                    PointCloud.CloudIndex index;
                    using (var tree = PointCloud.CloudStore.Import(r, file, CloudProgress(name))) index = tree.Index;
                    Refresh();
                    CloudStatus("done", PointCloud.CloudScene.Summary(r, index));
                }
                catch (Exception ex)
                {
                    lock (cloudsFailed) cloudsFailed.Add(id);
                    CloudStatus("failed", "DWSIM could not read the point cloud " + name + ": " + (ex.InnerException?.Message ?? ex.Message));
                }
                finally { Interlocked.Exchange(ref indexing, 0); }
            });
        }

        #endregion

        /// <summary>Asks the window for a picture of a view ("IsoSE", "Plan" and so on); the task ends with the PNG.</summary>
        public Task<byte[]> Capture(string view, int width = 1280, int height = 800, int timeoutMs = 30000)
            => Capture(view, width, height, timeoutMs, true);

        /// <summary>
        /// Asks the window for a picture; with <paramref name="fit"/> false it is what the user sees
        /// now, at the window's size, and the view, the width and the height are not used.
        /// </summary>
        public Task<byte[]> Capture(string view, int width, int height, int timeoutMs, bool fit)
        {
            var tcs = new TaskCompletionSource<byte[]>();
            string id;
            lock (captures)
            {
                id = "cap" + (++nextRef);
                captures[id] = tcs;
            }
            var m = SceneProtocol.Message(SceneProtocol.Capture);
            m["ref"] = id;
            m["view"] = view;
            m["width"] = width;
            m["height"] = height;
            if (!fit) m["fit"] = false;
            Send(m);
            var cts = new CancellationTokenSource(timeoutMs);
            cts.Token.Register(() =>
            {
                lock (captures) captures.Remove(id);
                tcs.TrySetException(new TimeoutException("the 3D window sent no picture of " + view));
            });
            return tcs.Task;
        }

        #endregion

        #region Commands from the window

        /// <summary>Carries out one command of the window and answers it. Public so a test can drive the link without a socket.</summary>
        public JObject Handle(JObject message)
        {
            var type = SceneProtocol.TypeOf(message);
            JObject answer;
            if (type == SceneProtocol.CaptureResult)
            {
                Captured(message);
                return null;
            }
            if (type == SceneProtocol.UiState)
            {
                var state = (JObject)message.DeepClone();
                state.Remove("type");
                lock (uiStateLock)
                {
                    uiState = state;
                    uiStateAt = DateTime.UtcNow;
                }
                return null;
            }
            if (type == SceneProtocol.FileInfo || type == SceneProtocol.FileGet)
            {
                answer = ServeFile(type, message);
                if (answer != null) Send(answer);
                return answer;
            }
            if (type == SceneProtocol.StationStart || type == SceneProtocol.StationStop || type == SceneProtocol.StationStatus)
            {
                answer = Role == RoleWindow ? Station(type, message) : Error("only the 3D window of DWSIM's computer starts a field station", type);
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.ViewStart || type == SceneProtocol.ViewStop || type == SceneProtocol.ViewStatus)
            {
                answer = Role == RoleWindow ? Screens(type, message) : Error("only the 3D window of DWSIM's computer starts the screens", type);
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.AssistantConnect)
            {
                // the assistant takes seconds to start: the address comes when it is up
                if (Role != RoleWindow || AssistantEndpoint == null)
                {
                    answer = Error("the DWSIM Assistant can't be reached from this window", type);
                    Send(answer);
                    return answer;
                }
                ConnectAssistant();
                return null;
            }
            if (type.StartsWith(SceneProtocol.TwinPrefix, StringComparison.Ordinal))
            {
                answer = TwinRequest(type, message);
                Send(answer);
                return answer;
            }
            if (Role == RoleView && !ViewAllowed.Contains(type))
            {
                answer = Error("a screen of the control room looks, selects and shows trends; it cannot " + type, type);
                Send(answer);
                return answer;
            }
            if (Role == RoleField)
            {
                if (!FieldAllowed.Contains(type))
                {
                    answer = Error("a field station turns valves in the field, selects and looks; it cannot " + type, type);
                    Send(answer);
                    return answer;
                }
                // the station's name goes into the journal, whatever the message says
                if (type == SceneProtocol.FieldOperate || type == SceneProtocol.FieldRead || type == SceneProtocol.FieldRadio || type == SceneProtocol.FieldPosition
                    || type == SceneProtocol.FieldPpe || type == SceneProtocol.FieldTouch)
                    message["who"] = StationName;
            }
            if (type == SceneProtocol.PropImport || type == SceneProtocol.PropEdit || type == SceneProtocol.PropRemove)
            {
                answer = StartProp(type, message) ?? SceneProtocol.Message(SceneProtocol.Ack);
                if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
                if (answer["for"] == null) answer["for"] = type;
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.CloudImport || type == SceneProtocol.ModelImport && IsCloud((string)message["path"]))
            {
                // indexing a point cloud takes from seconds to minutes: it runs apart, and the window hears of it
                answer = StartCloudImport(message) ?? SceneProtocol.Message(SceneProtocol.Ack);
                if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
                if (answer["for"] == null) answer["for"] = type;
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.CloudExtract)
            {
                // an extraction takes from seconds to minutes: it runs apart, and the window hears of it
                answer = StartCloudExtract(message) ?? SceneProtocol.Message(SceneProtocol.Ack);
                if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
                if (answer["for"] == null) answer["for"] = type;
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.CloudClash || type == SceneProtocol.CloudDeviation)
            {
                // both read the cache of the cloud from end to end: they run apart
                answer = (type == SceneProtocol.CloudClash ? StartCloudClash(message) : StartCloudDeviation(message)) ?? SceneProtocol.Message(SceneProtocol.Ack);
                if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
                if (answer["for"] == null) answer["for"] = type;
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.CloudPick || type == SceneProtocol.CloudFit)
            {
                // a fit reads the cache of the cloud: it runs apart, and its answer comes when it is found
                answer = StartCloudMeasure(type, message);
                if (answer == null) return null;
                if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
                Send(answer);
                return answer;
            }
            if (type == SceneProtocol.ModelImport || type == SceneProtocol.ModelSuggest || type == SceneProtocol.ModelCut || ModelEdits.Contains(type))
            {
                // reading a plant model takes seconds: it runs apart, and the window hears of it
                answer = (type == SceneProtocol.ModelImport ? StartImport(message) : type == SceneProtocol.ModelSuggest ? StartSuggest()
                    : type == SceneProtocol.ModelCut ? StartCut(message) : StartModelEdit(type, message))
                    ?? SceneProtocol.Message(SceneProtocol.Ack);
                if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
                if (answer["for"] == null) answer["for"] = type;
                Send(answer);
                return answer;
            }
            try
            {
                answer = null;
                OnUi(() =>
                {
                    lock (gate) answer = Execute(type, message);
                });
            }
            catch (Exception ex)
            {
                answer = Error(ex.InnerException?.Message ?? ex.Message, type);
            }
            if (answer == null) answer = SceneProtocol.Message(SceneProtocol.Ack);
            if (message["ref"] != null) answer["ref"] = message["ref"].DeepClone();
            if (answer["for"] == null) answer["for"] = type;
            Send(answer);
            if (SceneProtocol.TypeOf(answer) != SceneProtocol.Error) wake.Set();
            return answer;
        }

        JObject Execute(string type, JObject m)
        {
            switch (type)
            {
                case SceneProtocol.Place: return Place(m);
                case SceneProtocol.HazardMove: return MoveHazard(m);
                case SceneProtocol.LayoutReset: return ResetLayout(m);
                case SceneProtocol.Size: return Size(m);
                case SceneProtocol.Undo: return Undo(true);
                case SceneProtocol.Redo: return Undo(false);
                case SceneProtocol.Add: return Add(m);
                case SceneProtocol.Connect: return Connect(m);
                case SceneProtocol.Disconnect: return Disconnect(m);
                case SceneProtocol.Delete: return Delete(m);
                case SceneProtocol.Rename: return Rename(m);
                case SceneProtocol.Select: return Select(m);
                case SceneProtocol.Edit: return Edit(m);
                case SceneProtocol.Ask: return Ask(m);
                case SceneProtocol.Flyby: return FlybyPlan();
                case SceneProtocol.TrendGet: return TrendReply(m);
                case SceneProtocol.SiteAdd: return SiteAdd(m);
                case SceneProtocol.FieldOperate:
                    {
                        double target;
                        if (!Finite(m["target"], out target)) return Error("the opening is not a number", type);
                        var problem = FieldOperations.Operate(fs, (string)m["id"], (string)m["kind"] ?? FieldOperations.Valve, target, (string)m["who"]);
                        if (problem != null) return Error(problem, type);
                        // the walk from the control-room door to the valve, when the operator came from there
                        double walkS, walkM;
                        if (Finite(m["walk_s"], out walkS) && walkS > 0)
                            FieldOperations.RecordWalk(fs, (string)m["id"], walkS, Finite(m["walk_m"], out walkM) ? walkM : 0.0, (string)m["who"]);
                        // the window sees the new opening at once, without waiting for the next values
                        var readings = SceneProtocol.Message(SceneProtocol.FieldReadings);
                        readings["field"] = FieldOperations.Readings(fs);
                        Send(readings);
                        return null;
                    }
                case SceneProtocol.FieldRead:
                    {
                        double value;
                        if (!Finite(m["value"], out value)) return Error("the reading is not a number", type);
                        var problem = FieldOperations.Report(fs, (string)m["gauge"], value, (string)m["who"]);
                        return problem != null ? Error(problem, type) : null;
                    }
                case SceneProtocol.FieldRadio:
                    {
                        var problem = FieldOperations.Radio(fs, (string)m["text"], (string)m["who"]);
                        return problem != null ? Error(problem, type) : null;
                    }
                case SceneProtocol.SiteDoors:
                    {
                        var doors = (m["doors"] as JArray ?? new JArray()).OfType<JArray>()
                            .Where(d => d.Count >= 3).Select(d => new[] { (double)d[0], (double)d[1], (double)d[2] }).ToList();
                        FieldOperations.SaveDoors(fs, doors);
                        return null;
                    }
                case SceneProtocol.FieldPosition:
                    {
                        double x, y, z;
                        if (!Finite(m["x"], out x) || !Finite(m["y"], out y)) return Error("the position is not a number", type);
                        if (!Finite(m["z"], out z)) z = 0;
                        JObject current;
                        lock (gate) current = scene;
                        FieldOperations.Position(fs, x, y, z, (string)m["who"], current?["items"] as JArray);
                        return null;
                    }
                case SceneProtocol.FieldPpe:
                    FieldOperations.Ppe(fs, (m["items"] as JArray ?? new JArray()).Select(t => (string)t).ToList(), (string)m["who"]);
                    return null;
                case SceneProtocol.FieldTouch:
                    {
                        var warning = FieldOperations.Touch(fs, (string)m["id"], (string)m["who"]);
                        if (warning != null)
                        {
                            var safety = SceneProtocol.Message(SceneProtocol.FieldSafety);
                            safety["text"] = warning;
                            safety["level"] = "hot";
                            Send(safety);
                        }
                        return null;
                    }
                case SceneProtocol.SiteRemove: return SiteRemove(m);
                case SceneProtocol.SiteAdopt: return SiteAdopt(m);
                case SceneProtocol.Terrain: return SetTerrain(m);
                case SceneProtocol.SiteMascot: return SetMascot(m);
                case SceneProtocol.ModelRemove:
                    Remember();
                    ModelImport.ModelStore.Save(fs, null);
                    return null;
                case SceneProtocol.CloudRemove: return CloudRemove(m);
                case SceneProtocol.CloudShow: return CloudShow(m);
                case SceneProtocol.CloudPlace: return CloudPlace(m);
                case SceneProtocol.CloudCreate: return CloudCreate(m);
                case SceneProtocol.CloudBridge: return CloudBridgeInfo(m);
                case SceneProtocol.CloudLineApply: return CloudLineApply(m);
                case SceneProtocol.CloudAccept: return CloudAccept(m);
                case SceneProtocol.CloudHide: return CloudHide(m);
                case SceneProtocol.CloudRestore: return CloudRestore(m);
                case SceneProtocol.SceneFull:
                    scene = null;
                    selection = null;
                    return null;
                default: return Error("unknown command '" + type + "'", type);
            }
        }

        /// <summary>
        /// Moves or turns items: one item (id, x, y, z, rot) or several at once ("items", an array
        /// of those), which undo as one step. Lengths in mm, the turn in degrees (quarter turns).
        /// </summary>
        JObject Place(JObject m)
        {
            var list = m["items"] as JArray ?? new JArray(m.DeepClone());
            var places = new List<KeyValuePair<string, Placement>>();
            var site = SiteLayout.Load(fs);
            var held = ModelImport.ModelAnalysis.Placements(ModelImport.ModelStore.Load(fs)?.Groups);
            foreach (var t in list.OfType<JObject>())
            {
                var hid = (string)t["id"];
                if (hid != null && held.ContainsKey(hid))
                {
                    ISimulationObject o;
                    fs.SimulationObjects.TryGetValue(hid, out o);
                    return Error((o?.GraphicObject?.Tag ?? hid) + " stands where the plant model puts it; clear its group in the review to move it", SceneProtocol.Place);
                }
            }
            var siteRot = new Dictionary<string, int>();
            foreach (var t in list.OfType<JObject>())
            {
                var id = (string)t["id"];
                var isSite = SiteLayout.IsSite(id) && site.Any(b => b.Id == id);
                if (id == null || !isSite && !fs.SimulationObjects.ContainsKey(id)) return Error("there is no object '" + id + "'", SceneProtocol.Place);
                double x, y, z;
                if (!Finite(t["x"], out x) || !Finite(t["y"], out y) || !Finite(t["z"] ?? 0, out z))
                    return Error("the place of '" + id + "' is not a number", SceneProtocol.Place);
                if (z < MinElevation || z > MaxElevation)
                    return Error("an elevation must lie between " + MinElevation / 1000 + " and " + MaxElevation / 1000 + " m", SceneProtocol.Place);
                if (isSite) siteRot[id] = Turn((double?)t["rot"] ?? 0);
                places.Add(new KeyValuePair<string, Placement>(id, new Placement
                {
                    X = Math.Round(x),
                    Y = Math.Round(y),
                    Z = Math.Round(z),
                    Rot = QuarterTurn((double?)t["rot"] ?? 0)
                }));
            }
            if (places.Count == 0) return Error("nothing to place", SceneProtocol.Place);
            var layout = PlantLayout.Load(fs);
            var sizes = PlantSizes.Load(fs);
            Remember();
            foreach (var kv in places)
            {
                var building = site.FirstOrDefault(b => b.Id == kv.Key);
                if (building != null) SiteLayout.MoveTo(building, kv.Value.X, kv.Value.Y, kv.Value.Z, siteRot[kv.Key]);
                else
                {
                    layout[kv.Key] = kv.Value;
                    // once placed in the 3D model, the item keeps the size it has now: the unit
                    // operation gave the first one, and only the user changes it from here on
                    if (!sizes.ContainsKey(kv.Key)) Keep(sizes, kv.Key, false);
                }
            }
            PlantLayout.Save(fs, layout);
            PlantSizes.Save(fs, sizes);
            SiteLayout.Save(fs, site);
            return null;
        }

        JObject ResetLayout(JObject m)
        {
            var layout = PlantLayout.Load(fs);
            var ids = m["ids"] as JArray;
            Remember();
            if (ids == null) layout.Clear();
            else foreach (var id in ids) layout.Remove((string)id);
            PlantLayout.Save(fs, layout);
            return null;
        }

        /// <summary>Keeps the size the unit operation gives an item now (when it can be sized).</summary>
        void Keep(Dictionary<string, ItemSize> sizes, string id, bool from3D)
        {
            ISimulationObject obj;
            if (!fs.SimulationObjects.TryGetValue(id, out obj)) return;
            var n = PlantModelBuilder.NaturalSize(obj);
            if (n.X > 0) sizes[id] = new ItemSize { L = Math.Round(n.X), W = Math.Round(n.Y), H = Math.Round(n.Z), From3D = from3D };
        }

        /// <summary>
        /// Sizes items in the 3D model: "items", an array of {id, l, w, h} (mm, in the item's own
        /// frame, see <see cref="ItemSize"/>) or {id, flowsheet: true}, which takes the size the unit
        /// operation gives now. The sizes stay in the 3D model; a unit operation added in the window
        /// also takes them as its dimensions (<see cref="PlantModelBuilder.ApplySize"/>). One undo step.
        /// </summary>
        JObject Size(JObject m)
        {
            var list = m["items"] as JArray ?? new JArray(m.DeepClone());
            var sizes = PlantSizes.Load(fs);
            var changes = new List<KeyValuePair<ISimulationObject, ItemSize>>();
            foreach (var t in list.OfType<JObject>())
            {
                var id = (string)t["id"];
                ISimulationObject obj;
                if (id == null || !fs.SimulationObjects.TryGetValue(id, out obj)) return Error("there is no object '" + id + "'", SceneProtocol.Size);
                var tag = obj.GraphicObject?.Tag ?? id;
                ItemSize old;
                sizes.TryGetValue(id, out old);
                var size = new ItemSize { From3D = old != null && old.From3D };
                if ((bool?)t["flowsheet"] == true)
                {
                    var n = PlantModelBuilder.NaturalSize(obj);
                    if (!(n.X > 0)) return Error(tag + " has no size to take from the flowsheet", SceneProtocol.Size);
                    size.L = Math.Round(n.X);
                    size.W = Math.Round(n.Y);
                    size.H = Math.Round(n.Z);
                }
                else
                {
                    double l, w, h;
                    if (!Finite(t["l"], out l) || !Finite(t["w"], out w) || !Finite(t["h"], out h))
                        return Error("the size of " + tag + " is not a number", SceneProtocol.Size);
                    if (Math.Min(l, Math.Min(w, h)) < PlantModelBuilder.MinSize || Math.Max(l, Math.Max(w, h)) > PlantModelBuilder.MaxSize)
                        return Error("a size must lie between " + PlantModelBuilder.MinSize / 1000 + " and " + PlantModelBuilder.MaxSize / 1000 + " m", SceneProtocol.Size);
                    if (!(PlantModelBuilder.NaturalSize(obj).X > 0)) return Error(tag + " cannot be sized", SceneProtocol.Size);
                    size.L = Math.Round(l);
                    size.W = Math.Round(w);
                    size.H = Math.Round(h);
                }
                changes.Add(new KeyValuePair<ISimulationObject, ItemSize>(obj, size));
            }
            if (changes.Count == 0) return Error("nothing to size", SceneProtocol.Size);
            Remember(changes.Any(c => c.Value.From3D));
            foreach (var c in changes)
            {
                sizes[c.Key.Name] = c.Value;
                // Execute runs on the interface thread already
                if (c.Value.From3D)
                    try { PlantModelBuilder.ApplySize(c.Key, c.Value); }
                    catch (Exception) { }
            }
            PlantSizes.Save(fs, sizes);
            return null;
        }

        /// <summary>The lowest and highest elevation an item may be placed at, mm.</summary>
        public const double MinElevation = -50000, MaxElevation = 300000;

        // The window's Ctrl+Z takes back the last change made in the window: a move (the 3D layout
        // before it) or a change of the flowsheet (the objects and connections before it, taken
        // with the snapshot the 2D undo uses, and the layout). It keeps its own history; the 2D
        // drawing keeps its own too, since the commands also register their 2D snapshots.
        const int UndoDepth = 100;

        sealed class Step
        {
            public string Layout;
            public string Sizes;
            public string Site;
            public string Terrain;
            public string Model;
            public string Clouds;
            public System.Xml.Linq.XDocument Flowsheet;
        }

        readonly List<Step> undo = new List<Step>(), redo = new List<Step>();

        void Remember(bool flowsheet = false)
        {
            undo.Add(Capture(flowsheet));
            if (undo.Count > UndoDepth) undo.RemoveAt(0);
            redo.Clear();
        }

        Step Capture(bool flowsheet)
        {
            var step = new Step { Layout = LayoutText(), Sizes = PlantSizes.Text(fs), Site = SiteLayout.Text(fs), Terrain = SiteLayout.TerrainText(fs), Model = ModelImport.ModelStore.Text(fs), Clouds = PointCloud.CloudStore.Text(fs) };
            if (flowsheet)
                try { step.Flowsheet = fs.GetSnapshot(SnapshotType.ObjectAddedOrRemoved); }
                catch (Exception) { step.Flowsheet = null; }
            return step;
        }

        JObject Undo(bool back)
        {
            var from = back ? undo : redo;
            var to = back ? redo : undo;
            if (from.Count == 0) return Error(back ? "there is nothing to undo" : "there is nothing to redo", back ? SceneProtocol.Undo : SceneProtocol.Redo);
            var step = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add(Capture(step.Flowsheet != null));
            if (step.Flowsheet != null)
            {
                fs.RestoreSnapshot(step.Flowsheet, SnapshotType.ObjectAddedOrRemoved);
                try { fs.UpdateInterface(); } catch (Exception) { }
            }
            var props = fs.ExtraProperties as IDictionary<string, object>;
            if (props != null)
            {
                if (step.Layout == null) props.Remove(LayoutKey);
                else props[LayoutKey] = step.Layout;
            }
            PlantSizes.SetText(fs, step.Sizes);
            SiteLayout.SetText(fs, step.Site);
            SiteLayout.SetTerrainText(fs, step.Terrain);
            ModelImport.ModelStore.SetText(fs, step.Model);
            PointCloud.CloudStore.SetText(fs, step.Clouds);
            return null;
        }

        const string LayoutKey = "SolidCraftLayout";

        string LayoutText()
        {
            var props = fs.ExtraProperties as IDictionary<string, object>;
            object value;
            return props != null && props.TryGetValue(LayoutKey, out value) && value != null ? value.ToString() : null;
        }

        static bool Finite(JToken t, out double value)
        {
            value = 0;
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return false;
            value = (double)t;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>The built-in palette and, after it, the unit operations of the extensions DWSIM loaded.</summary>
        public JArray PaletteWithExtensions()
        {
            var palette = Palette.ToJson();
            JArray extra = null;
            OnUi(() =>
            {
                extra = new JArray();
                var available = fs.AvailableExternalUnitOperations;
                if (available == null) return;
                foreach (var kv in available.OrderBy(k => k.Value?.Name ?? k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    if (kv.Value == null) continue;
                    string name;
                    try { name = string.IsNullOrWhiteSpace(kv.Value.Name) ? kv.Key : kv.Value.Name; }
                    catch (Exception) { name = kv.Key; }
                    SimulationObjectClass? cls = null;
                    try { cls = (kv.Value as ISimulationObject)?.ObjectClass; }
                    catch (Exception) { }
                    var entry = new JObject { ["group"] = Palette.GroupOf(cls), ["name"] = name, ["objectType"] = "External", ["external"] = kv.Key };
                    Palette.AddLook(entry, Palette.LookOf(kv.Key, kv.Value as ISimulationObject));
                    extra.Add(entry);
                }
            });
            foreach (var e in extra) palette.Add(e);
            return palette;
        }

        /// <summary>
        /// Adds a unit operation of an extension, known by its key in AvailableExternalUnitOperations:
        /// a new instance of its class, placed through the drawing surface the way each interface's
        /// palette does it (FlowsheetBase.AddObjectToSurface, or the Windows surface's own).
        /// </summary>
        ISimulationObject AddExternal(string key, int x, int y, string tag)
        {
            IExternalUnitOperation template;
            if (fs.AvailableExternalUnitOperations == null || !fs.AvailableExternalUnitOperations.TryGetValue(key, out template) || template == null)
                throw new InvalidOperationException("there is no extension unit operation '" + key + "'");
            var instance = (IExternalUnitOperation)Activator.CreateInstance(template.GetType());
            var before = new HashSet<string>(fs.SimulationObjects.Keys);
            var target = (object)fs;
            var method = FindAdd(target.GetType());
            if (method == null)
            {
                var type = fs.GetType();
                target = type.GetField("FormSurface")?.GetValue(fs) ?? type.GetProperty("FormSurface")?.GetValue(fs);
                method = target == null ? null : FindAdd(target.GetType());
            }
            if (method == null) throw new InvalidOperationException("this interface cannot add extension unit operations from the 3D view");
            var args = method.GetParameters().Select(p =>
            {
                switch (p.Name)
                {
                    case "type": return (object)ObjectType.External;
                    case "x": return x;
                    case "y": return y;
                    case "tag": return tag ?? "";
                    case "id": return "";
                    case "uoobj": return instance;
                    default: return p.HasDefaultValue ? p.DefaultValue : (p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null);
                }
            }).ToArray();
            method.Invoke(target, args);
            return fs.SimulationObjects.Values.FirstOrDefault(o => !before.Contains(o.Name));
        }

        static System.Reflection.MethodInfo FindAdd(Type t) => t.GetMethods().FirstOrDefault(mi =>
            mi.Name == "AddObjectToSurface" && mi.GetParameters().Any(p => p.Name == "uoobj"));

        JObject Add(JObject m)
        {
            var requested = (string)m["objectType"] ?? "";
            if (SiteLayout.IsSite(requested)) return AddSite(requested.Substring(SiteLayout.Prefix.Length), m);
            ObjectType type;
            var external = (string)m["external"];
            if (external != null) type = ObjectType.External;
            else if (!Enum.TryParse((string)m["objectType"] ?? "", true, out type) || type == ObjectType.Nenhum || type == ObjectType.External)
                return Error("unknown object type '" + m["objectType"] + "'", SceneProtocol.Add);

            var x = (double?)m["x"] ?? 0;
            var y = (double?)m["y"] ?? 0;
            var z = (double?)m["z"] ?? 0;
            // a logical block dropped on the ground floats at the badge height
            if (SceneBuilder.Floats(type) && z == 0) z = SceneBuilder.BadgeHeight;
            double cx, cy;
            if (model != null) SceneBuilder.ToCanvas(model, x, y, out cx, out cy);
            else { cx = 100; cy = 100; }
            FreeSpot(ref cx, ref cy);

            Remember(true);
            var obj = external != null
                ? AddExternal(external, (int)Math.Round(cx), (int)Math.Round(cy), (string)m["tag"])
                : fs.AddObject(type, (int)Math.Round(cx), (int)Math.Round(cy), (string)m["tag"] ?? "");
            if (obj == null) return Error("DWSIM did not add a " + type, SceneProtocol.Add);

            if (m["z"] != null || m["rot"] != null || m["x"] != null)
            {
                var layout = PlantLayout.Load(fs);
                layout[obj.Name] = new Placement { X = Math.Round(x), Y = Math.Round(y), Z = Math.Round(z), Rot = QuarterTurn((double?)m["rot"] ?? 0) };
                PlantLayout.Save(fs, layout);
                // added in the 3D window: the unit operation takes the sizes the user gives it there
                var sizes = PlantSizes.Load(fs);
                Keep(sizes, obj.Name, true);
                PlantSizes.Save(fs, sizes);
            }
            var answer = SceneProtocol.Message(SceneProtocol.Added);
            answer["id"] = obj.Name;
            answer["tag"] = obj.GraphicObject?.Tag;
            return answer;
        }

        JObject Connect(JObject m)
        {
            var from = Graphic((string)m["from"]);
            var to = Graphic((string)m["to"]);
            var fromPort = (int?)m["fromPort"];
            var toPort = (int?)m["toPort"];
            if (m["from"] != null && from == null || m["to"] != null && to == null || from == null && to == null)
                return Error("the ends must be objects of the flowsheet", SceneProtocol.Connect);
            if (from == to) return Error("an object cannot connect to itself", SceneProtocol.Connect);
            if ((bool?)m["energy"] == true) return ConnectEnergy(from, fromPort, to, toPort, (string)m["tag"]);
            if (from == null || to == null) return Open(from, fromPort, to, toPort, (string)m["tag"]);

            var fromStream = IsStream(from);
            var toStream = IsStream(to);
            Remember(true);
            Snapshot(SnapshotType.ObjectAddedOrRemoved);

            if (fromStream || toStream)
            {
                var fp = fromPort ?? FreePort(from.OutputConnectors);
                var tp = toPort ?? FreePort(to.InputConnectors);
                if (fp < 0) return Error(from.Tag + " has no free outlet", SceneProtocol.Connect);
                if (tp < 0) return Error(to.Tag + " has no free inlet", SceneProtocol.Connect);
                fs.ConnectObjects(from, to, fp, tp);
                return null;
            }

            // two unit operations: a new material stream between them, as the 2D drawing does
            var outlet = fromPort ?? FreePort(from.OutputConnectors);
            var inlet = toPort ?? FreePort(to.InputConnectors);
            if (outlet < 0) return Error(from.Tag + " has no free outlet", SceneProtocol.Connect);
            if (inlet < 0) return Error(to.Tag + " has no free inlet", SceneProtocol.Connect);
            var sx = (from.X + from.Width / 2.0 + to.X + to.Width / 2.0) / 2 - 10;
            var sy = (from.Y + from.Height / 2.0 + to.Y + to.Height / 2.0) / 2 - 10;
            var stream = fs.AddObject(ObjectType.MaterialStream, (int)Math.Round(sx), (int)Math.Round(sy), (string)m["tag"] ?? "");
            if (stream?.GraphicObject == null) return Error("DWSIM did not add the stream", SceneProtocol.Connect);
            fs.ConnectObjects(from, stream.GraphicObject, outlet, 0);
            fs.ConnectObjects(stream.GraphicObject, to, 0, inlet);
            var answer = SceneProtocol.Message(SceneProtocol.Added);
            answer["id"] = stream.Name;
            answer["tag"] = stream.GraphicObject.Tag;
            return answer;
        }

        /// <summary>
        /// A stream from a nozzle to the battery limit: a product stream on an outlet (from), or a
        /// feed stream on an inlet (to), drawn next to the icon in 2D.
        /// </summary>
        JObject Open(IGraphicObject from, int? fromPort, IGraphicObject to, int? toPort, string tag)
        {
            var unit = from ?? to;
            if (IsStream(unit)) return Error("a stream needs a unit operation at its other end", SceneProtocol.Connect);
            var list = from != null ? from.OutputConnectors : to.InputConnectors;
            var port = (from != null ? fromPort : toPort) ?? FreePort(list);
            if (port < 0) return Error(unit.Tag + (from != null ? " has no free outlet" : " has no free inlet"), SceneProtocol.Connect);
            if (port >= list.Count || list[port].IsAttached) return Error("that nozzle of " + unit.Tag + " is taken", SceneProtocol.Connect);
            double sx = from != null ? unit.X + unit.Width + 40 : unit.X - 60;
            double sy = unit.Y + unit.Height / 2.0 - 10;
            FreeSpot(ref sx, ref sy);
            Remember(true);
            Snapshot(SnapshotType.ObjectAddedOrRemoved);
            var stream = fs.AddObject(ObjectType.MaterialStream, (int)Math.Round(sx), (int)Math.Round(sy), tag ?? "");
            if (stream?.GraphicObject == null) return Error("DWSIM did not add the stream", SceneProtocol.Connect);
            if (from != null) fs.ConnectObjects(from, stream.GraphicObject, port, 0);
            else fs.ConnectObjects(stream.GraphicObject, to, 0, port);
            var answer = SceneProtocol.Message(SceneProtocol.Added);
            answer["id"] = stream.Name;
            answer["tag"] = stream.GraphicObject.Tag;
            return answer;
        }

        /// <summary>
        /// An energy stream: from an energy outlet of a unit (an outlet connector of the energy kind,
        /// or its energy connector, port -1) to an energy inlet of another, or from either to the
        /// battery limit. DWSIM's own connection rules decide which units give or take energy.
        /// </summary>
        JObject ConnectEnergy(IGraphicObject from, int? fromPort, IGraphicObject to, int? toPort, string tag)
        {
            if (from != null && IsStream(from) || to != null && IsStream(to)) return Error("an energy stream joins unit operations", SceneProtocol.Connect);
            if (from != null)
            {
                var fp = fromPort ?? -1;
                var cp = fp < 0 ? from.EnergyConnector : (fp < from.OutputConnectors.Count ? from.OutputConnectors[fp] : null);
                if (cp == null || cp.IsAttached) return Error(from.Tag + " has no free energy outlet there", SceneProtocol.Connect);
            }
            if (to != null)
            {
                var tp = toPort ?? FreePort(to.InputConnectors, true);
                if (tp < 0 || tp >= to.InputConnectors.Count || to.InputConnectors[tp].IsAttached) return Error(to.Tag + " has no free energy inlet there", SceneProtocol.Connect);
                toPort = tp;
            }
            var a = from ?? to;
            var b = to ?? from;
            double sx = (a.X + a.Width / 2.0 + b.X + b.Width / 2.0) / 2 - 10;
            double sy = Math.Max(a.Y + a.Height, b.Y + b.Height) + 30;
            if (from == null) sx = to.X - 60;
            if (to == null) sx = from.X + from.Width + 40;
            FreeSpot(ref sx, ref sy);
            Remember(true);
            Snapshot(SnapshotType.ObjectAddedOrRemoved);
            var es = fs.AddObject(ObjectType.EnergyStream, (int)Math.Round(sx), (int)Math.Round(sy), tag ?? "");
            if (es?.GraphicObject == null) return Error("DWSIM did not add the energy stream", SceneProtocol.Connect);
            try
            {
                if (from != null) fs.ConnectObjects(from, es.GraphicObject, fromPort ?? -1, 0);
                if (to != null) fs.ConnectObjects(es.GraphicObject, to, 0, toPort.Value);
            }
            catch (Exception ex)
            {
                // DWSIM refused one end: take the stream back out, as nothing was made
                try { fs.DeleteSelectedObject(this, EventArgs.Empty, es.GraphicObject, false, false); } catch (Exception) { }
                undo.RemoveAt(undo.Count - 1);
                return Error(ex.InnerException?.Message ?? ex.Message, SceneProtocol.Connect);
            }
            var answer = SceneProtocol.Message(SceneProtocol.Added);
            answer["id"] = es.Name;
            answer["tag"] = es.GraphicObject.Tag;
            return answer;
        }

        JObject Disconnect(JObject m)
        {
            var from = Graphic((string)m["from"]);
            var to = Graphic((string)m["to"]);
            if (from == null || to == null) return Error("both ends must be objects of the flowsheet", SceneProtocol.Disconnect);
            Remember(true);
            Snapshot(SnapshotType.ObjectAddedOrRemoved);
            fs.DisconnectObjects(from, to);
            return null;
        }

        JObject Delete(JObject m)
        {
            var ids = (m["ids"] as JArray)?.Select(t => (string)t).ToList() ?? new List<string>();
            var siteIds = ids.Where(SiteLayout.IsSite).ToList();
            if (siteIds.Count > 0)
            {
                var site = SiteLayout.Load(fs);
                var gone = siteIds.Where(id => !site.Any(b => b.Id == id)).ToList();
                if (gone.Count > 0) return Error("there is no building '" + string.Join("', '", gone) + "'", SceneProtocol.Delete);
                Remember(ids.Count > siteIds.Count);
                site.RemoveAll(b => siteIds.Contains(b.Id));
                SiteLayout.Save(fs, site);
                ids = ids.Where(id => !SiteLayout.IsSite(id)).ToList();
                if (ids.Count == 0) return null;
                foreach (var id in ids)
                {
                    var go = Graphic(id);
                    if (go != null) fs.DeleteSelectedObject(this, EventArgs.Empty, go, false, false);
                }
                var lay = PlantLayout.Load(fs);
                if (ids.Count(id => lay.Remove(id)) > 0) PlantLayout.Save(fs, lay);
                return null;
            }
            var missing = ids.Where(id => Graphic(id) == null).ToList();
            if (missing.Count > 0) return Error("there is no object '" + string.Join("', '", missing) + "'", SceneProtocol.Delete);
            if (ids.Count == 0) return Error("nothing to delete", SceneProtocol.Delete);
            Remember(true);
            foreach (var id in ids)
            {
                var go = Graphic(id);
                if (go != null) fs.DeleteSelectedObject(this, EventArgs.Empty, go, false, false);
            }
            var layout = PlantLayout.Load(fs);
            if (ids.Count(id => layout.Remove(id)) > 0) PlantLayout.Save(fs, layout);
            return null;
        }

        JObject Rename(JObject m)
        {
            var go = Graphic((string)m["id"]);
            var tag = ((string)m["tag"] ?? "").Trim();
            if (go == null) return Error("there is no object '" + m["id"] + "'", SceneProtocol.Rename);
            if (tag.Length == 0) return Error("a tag cannot be empty", SceneProtocol.Rename);
            if (fs.GraphicObjects.Values.Any(g => g != go && g != null && !g.IsConnector && string.Equals(g.Tag, tag, StringComparison.Ordinal)))
                return Error("another object is already called " + tag, SceneProtocol.Rename);
            Remember(true);
            Snapshot(SnapshotType.ObjectData, go.Owner);
            go.Tag = tag;
            return null;
        }

        /// <summary>An object of the site asked through "add" with objectType "site:kind" (the palette's control room).</summary>
        JObject AddSite(string kind, JObject m)
        {
            var e = SiteCatalog.Find(kind);
            if (e == null || e.Shape != SiteCatalog.Shape.Point) return Error("unknown building '" + kind + "'", SceneProtocol.Add);
            var t = new JObject { ["kind"] = kind, ["x"] = m["x"] ?? 0, ["y"] = m["y"] ?? 0, ["rot"] = m["rot"] ?? 0 };
            var answer = SiteAdd(t);
            if (SceneProtocol.TypeOf(answer) == SceneProtocol.Error) answer["for"] = SceneProtocol.Add;
            return answer;
        }

        /// <summary>A turn of an object of the site, whole degrees from 0 to 359.</summary>
        static int Turn(double degrees)
        {
            var d = (int)Math.Round(degrees);
            return ((d % 360) + 360) % 360;
        }

        /// <summary>One object of the site read from a command; the message says what is wrong with it, or is null.</summary>
        static string ReadSite(JObject t, out SiteLayout.Building b)
        {
            b = null;
            var kind = (string)t["kind"];
            var e = SiteCatalog.Find(kind);
            if (e == null) return "unknown site object '" + kind + "'";
            var r = new SiteLayout.Building { Kind = kind, Variant = (string)t["variant"] };
            double scale = 1, z = 0;
            if (t["scale"] != null && (!Finite(t["scale"], out scale) || scale < 0.1 || scale > 10)) return "a scale must lie between 0.1 and 10";
            r.Scale = scale;
            if (!Finite(t["z"] ?? 0, out z) || z < MinElevation || z > MaxElevation)
                return "an elevation must lie between " + MinElevation / 1000 + " and " + MaxElevation / 1000 + " m";
            if (e.Shape == SiteCatalog.Shape.Point)
            {
                double x, y;
                if (!Finite(t["x"], out x) || !Finite(t["y"], out y)) return "the place of the " + e.Name.ToLowerInvariant() + " is not a number";
                if (Math.Abs(x) > SiteLayout.Reach || Math.Abs(y) > SiteLayout.Reach) return "the place lies too far away";
                r.X = Math.Round(x);
                r.Y = Math.Round(y);
                r.Z = Math.Round(z);
                r.Rot = Turn((double?)t["rot"] ?? 0);
                b = r;
                return null;
            }
            var list = t["points"] as JArray;
            if (list == null) return "a " + e.Name.ToLowerInvariant() + " needs points";
            var pts = new List<double[]>();
            foreach (var p in list)
            {
                var pa = p as JArray;
                double px, py;
                if (pa == null || pa.Count < 2 || !Finite(pa[0], out px) || !Finite(pa[1], out py)) return "a point is not a pair of numbers";
                if (Math.Abs(px) > SiteLayout.Reach || Math.Abs(py) > SiteLayout.Reach) return "a point lies too far away";
                var q = new[] { Math.Round(px), Math.Round(py) };
                if (pts.Count == 0 || pts[pts.Count - 1][0] != q[0] || pts[pts.Count - 1][1] != q[1]) pts.Add(q);
            }
            if (pts.Count > SiteLayout.MaxPoints) return "an object of the site may have at most " + SiteLayout.MaxPoints + " points";
            if (e.Shape == SiteCatalog.Shape.Line)
            {
                if (pts.Count < 2 || SiteLayout.Length(pts) < 100) return "a " + e.Name.ToLowerInvariant() + " needs two points apart";
            }
            else
            {
                if (pts.Count > 3 && pts[0][0] == pts[pts.Count - 1][0] && pts[0][1] == pts[pts.Count - 1][1]) pts.RemoveAt(pts.Count - 1);
                if (pts.Count < 3 || SiteLayout.Area(pts) < 1e6) return "an area of " + e.Name.ToLowerInvariant() + " needs three points round at least 1 m2";
            }
            r.Points = pts;
            r.X = pts[0][0];
            r.Y = pts[0][1];
            r.Z = Math.Round(z);
            b = r;
            return null;
        }

        static string ReadSites(JArray list, out List<SiteLayout.Building> result)
        {
            result = new List<SiteLayout.Building>();
            foreach (var t in list.OfType<JObject>())
            {
                SiteLayout.Building b;
                var wrong = ReadSite(t, out b);
                if (wrong != null) return wrong;
                result.Add(b);
            }
            return null;
        }

        JObject SiteAdd(JObject m)
        {
            List<SiteLayout.Building> added;
            var wrong = ReadSites(m["items"] as JArray ?? new JArray(m.DeepClone()), out added);
            if (wrong != null) return Error(wrong, SceneProtocol.SiteAdd);
            if (added.Count == 0) return Error("nothing to build", SceneProtocol.SiteAdd);
            var site = SiteLayout.LoadSite(fs);
            Remember();
            foreach (var b in added)
            {
                b.Id = SiteLayout.NewId(site.Items, b.Kind);
                site.Items.Add(b);
            }
            SiteLayout.SaveSite(fs, site);
            var answer = SceneProtocol.Message(SceneProtocol.Added);
            answer["id"] = added[0].Id;
            answer["ids"] = new JArray(added.Select(b => b.Id));
            answer["tag"] = SiteLayout.NameOf(added[0].Kind);
            return answer;
        }

        JObject SiteRemove(JObject m)
        {
            var ids = (m["ids"] as JArray)?.Select(t => (string)t).ToList() ?? new List<string>();
            var rect = m["rect"] as JArray;
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            if (rect != null && (rect.Count != 4 || !Finite(rect[0], out x0) || !Finite(rect[1], out y0) || !Finite(rect[2], out x1) || !Finite(rect[3], out y1)))
                return Error("the rectangle must be four numbers: x0, y0, x1, y1", SceneProtocol.SiteRemove);
            var site = SiteLayout.LoadSite(fs);
            var missing = ids.Where(id => !site.Items.Any(b => b.Id == id)).ToList();
            if (missing.Count > 0) return Error("there is no object of the site '" + string.Join("', '", missing) + "'", SceneProtocol.SiteRemove);
            var gone = site.Items.Where(b => ids.Contains(b.Id) || rect != null && SiteLayout.Touches(b, x0, y0, x1, y1)).ToList();
            var answer = SceneProtocol.Message(SceneProtocol.Ack);
            answer["removed"] = new JArray(gone.Select(b => b.Id));
            if (gone.Count == 0) return answer;
            Remember();
            site.Items.RemoveAll(b => gone.Contains(b));
            SiteLayout.SaveSite(fs, site);
            return answer;
        }

        JObject SiteAdopt(JObject m)
        {
            var site = SiteLayout.LoadSite(fs);
            if (site.Adopted) return Error("the site is already made of objects", SceneProtocol.SiteAdopt);
            List<SiteLayout.Building> added;
            var wrong = ReadSites(m["items"] as JArray ?? new JArray(), out added);
            if (wrong != null) return Error(wrong, SceneProtocol.SiteAdopt);
            Remember();
            foreach (var b in added)
            {
                b.Id = SiteLayout.NewId(site.Items, b.Kind);
                site.Items.Add(b);
            }
            site.Adopted = true;
            SiteLayout.SaveSite(fs, site);
            var answer = SceneProtocol.Message(SceneProtocol.Ack);
            answer["ids"] = new JArray(added.Select(b => b.Id));
            return answer;
        }

        JObject SetMascot(JObject m)
        {
            var id = ((string)m["id"] ?? "").Trim();
            var name = ((string)m["name"] ?? "").Trim();
            if (id.Length > 40 || name.Length > 40) return Error("the mascot's id and name may have at most 40 characters", SceneProtocol.SiteMascot);
            var mascot = id == "" ? null : new JObject { ["id"] = id, ["name"] = name, ["ppe"] = m["ppe"] == null || (bool)m["ppe"] };
            var site = SiteLayout.LoadSite(fs);
            if (JToken.DeepEquals(site.Mascot, mascot)) return null;
            Remember();
            site.Mascot = mascot;
            SiteLayout.SaveSite(fs, site);
            return null;
        }

        JObject SetTerrain(JObject m)
        {
            var t = m["terrain"];
            if (t == null || t.Type == JTokenType.Null)
            {
                if (SiteLayout.TerrainText(fs) == null) return null;
                Remember();
                SiteLayout.SetTerrainText(fs, null);
                return null;
            }
            SiteLayout.Terrain terrain;
            try { terrain = t.ToObject<SiteLayout.Terrain>(); }
            catch (Exception) { return Error("the terrain does not read", SceneProtocol.Terrain); }
            var wrong = SiteLayout.Check(terrain);
            if (wrong != null) return Error(wrong, SceneProtocol.Terrain);
            Remember();
            SiteLayout.SetTerrainText(fs, Newtonsoft.Json.JsonConvert.SerializeObject(terrain));
            return null;
        }

        /// <summary>The items of the scene the flyby visits, in process order.</summary>
        JObject FlybyPlan()
        {
            var shown = new HashSet<string>((scene?["items"] as JArray ?? new JArray()).OfType<JObject>()
                .Where(i => (bool?)i["badge"] != true && (bool?)i["inst"] != true).Select(i => (string)i["id"]));
            var plan = SceneProtocol.Message(SceneProtocol.FlybyPlan);
            plan["ids"] = new JArray(ProcessOrder.Of(fs, shown));
            return plan;
        }

        JObject Edit(JObject m)
        {
            var id = (string)m["id"];
            if (SiteLayout.IsSite(id)) return Error("a building of the site has no editor", SceneProtocol.Edit);
            if (id == null || !fs.SimulationObjects.ContainsKey(id)) return Error("there is no object '" + id + "'", SceneProtocol.Edit);
            var handler = EditHandler;
            if (handler == null || !handler(id)) return Error("DWSIM cannot open this editor from the 3D view", SceneProtocol.Edit);
            return null;
        }

        bool CanAsk()
        {
            if (AskHandler == null) return false;
            try { return AskAvailable == null || AskAvailable(); }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// The question of the window to the DWSIM Assistant. Without a question, the assistant is
        /// asked about the object's error when it has one (the assistant reads it itself), or about the
        /// object, or the plant, as the 3D window shows it.
        /// </summary>
        JObject Ask(JObject m)
        {
            if (!CanAsk()) return Error("the DWSIM Assistant isn't installed in this DWSIM", SceneProtocol.Ask);
            var id = ((string)m["id"] ?? "").Trim();
            ISimulationObject obj = null;
            if (id.Length > 0 && !SiteLayout.IsSite(id)) fs.SimulationObjects.TryGetValue(id, out obj);
            if (obj == null) id = "";
            var text = ((string)m["text"] ?? "").Trim();
            if (text.Length > MaxAskLength) text = text.Substring(0, MaxAskLength);
            if (text.Length == 0)
            {
                if (obj == null)
                    text = "I'm looking at the plant in the DWSIM 3D window. Give me an overview of the plant and tell me what I should check.";
                else if (string.IsNullOrWhiteSpace(obj.ErrorMessage))
                    text = "I'm looking at " + (obj.GraphicObject?.Tag ?? id) + " in the DWSIM 3D window. Tell me what it does in the process, "
                        + "how it is doing in the simulation and what I should check about it.";
            }
            if (!AskHandler(id, text)) return Error("the DWSIM Assistant isn't installed in this DWSIM", SceneProtocol.Ask);
            return null;
        }

        /// <summary>
        /// Starts the DWSIM Assistant off the interface thread and sends the window the address of its
        /// chat, or what went wrong. The address carries the session's token: it goes to the window
        /// only, and isn't written to the log.
        /// </summary>
        void ConnectAssistant()
        {
            var get = AssistantEndpoint;
            Task.Run(() =>
            {
                var answer = SceneProtocol.Message(SceneProtocol.AssistantEndpoint);
                try
                {
                    var e = get();
                    answer["url"] = (string)e?["url"] ?? "";
                    answer["language"] = (string)e?["language"] ?? "en";
                    if (((string)answer["url"]).Length == 0) answer["error"] = "the DWSIM Assistant didn't give its address";
                }
                catch (Exception ex)
                {
                    answer.Remove("url");
                    answer["error"] = ex.InnerException?.Message ?? ex.Message;
                }
                Send(answer);
            });
        }

        JObject Select(JObject m)
        {
            var ids = (m["ids"] as JArray)?.Select(t => (string)t).Where(id => id != null && fs.GraphicObjects.ContainsKey(id)).ToList() ?? new List<string>();
            Selection.Set(fs, ids);
            selection = string.Join("\n", Selection.Get(fs));
            return null;
        }

        void Captured(JObject m)
        {
            var id = (string)m["ref"];
            TaskCompletionSource<byte[]> tcs;
            lock (captures)
            {
                if (id == null || !captures.TryGetValue(id, out tcs)) return;
                captures.Remove(id);
            }
            try { tcs.TrySetResult(Convert.FromBase64String((string)m["png"] ?? "")); }
            catch (FormatException ex) { tcs.TrySetException(ex); }
        }

        #endregion

        #region Helpers

        IGraphicObject Graphic(string id)
        {
            IGraphicObject go;
            return id != null && fs.GraphicObjects.TryGetValue(id, out go) && go != null && !go.IsConnector ? go : null;
        }

        static bool IsStream(IGraphicObject go) => go.ObjectType == ObjectType.MaterialStream || go.ObjectType == ObjectType.EnergyStream;

        static int FreePort(IEnumerable<IConnectionPoint> ports, bool energy = false)
        {
            if (ports == null) return -1;
            var k = 0;
            foreach (var cp in ports)
            {
                if (cp != null && !cp.IsAttached && (cp.Type == DWSIM.Interfaces.Enums.GraphicObjects.ConType.ConEn) == energy) return k;
                k++;
            }
            return -1;
        }

        /// <summary>Moves a canvas point right until no icon covers it, so a new object does not land on another one.</summary>
        void FreeSpot(ref double cx, ref double cy)
        {
            var boxes = fs.GraphicObjects.Values.Where(g => g != null && !g.IsConnector)
                .Select(g => new { g.X, g.Y, g.Width, g.Height }).ToList();
            for (var tries = 0; tries < 200; tries++)
            {
                var x = cx;
                var y = cy;
                if (!boxes.Any(b => x + 20 > b.X - 10 && x - 20 < b.X + b.Width + 10 && y + 20 > b.Y - 10 && y - 20 < b.Y + b.Height + 10)) return;
                cx += 40;
            }
        }

        static int QuarterTurn(double degrees)
        {
            var q = (int)Math.Round(degrees / 90.0) * 90;
            return ((q % 360) + 360) % 360;
        }

        /// <summary>
        /// Raised on the UI thread when the user drags the movable item of the hazard message (a flare stack) in
        /// the window: the flowsheet, the item's id and its new base, m in the plant's frame (X east, Y north).
        /// The study or the tool that drew the item keeps the place (with its undo) and sends the effect again.
        /// </summary>
        public static event Action<IFlowsheet, string, double, double> HazardMoved;

        JObject MoveHazard(JObject m)
        {
            var id = (string)m["id"];
            var at = m["at"] as JArray;
            double x, y;
            if (string.IsNullOrEmpty(id) || at == null || at.Count < 2 || !Finite(at[0], out x) || !Finite(at[1], out y))
                return Error("a hazard.move needs an id and a place", SceneProtocol.HazardMove);
            var handlers = HazardMoved;
            if (handlers == null) return Error("nothing in DWSIM moves '" + id + "'", SceneProtocol.HazardMove);
            handlers(fs, id, x / 1000.0, y / 1000.0);
            return null;
        }

        void Snapshot(SnapshotType type, ISimulationObject obj = null)
        {
            try { fs.RegisterSnapshot(type, obj); }
            catch (Exception) { /* a headless flowsheet keeps no undo */ }
        }

        static JObject Error(string message, string forType)
        {
            var e = SceneProtocol.Message(SceneProtocol.Error);
            e["message"] = message;
            if (forType != null) e["for"] = forType;
            return e;
        }

        /// <summary>
        /// Runs code on the interface thread and waits for it. A headless flowsheet runs it in place;
        /// the desktop ones post it, so the link waits on an event.
        /// </summary>
        void OnUi(Action act)
        {
            Exception error = null;
            using (var done = new ManualResetEventSlim(false))
            {
                fs.RunCodeOnUIThread(() =>
                {
                    try { act(); }
                    catch (Exception ex) { error = ex; }
                    finally { done.Set(); }
                });
                if (!done.Wait(UiTimeout)) throw new TimeoutException("the interface thread did not answer");
            }
            if (error != null) throw new InvalidOperationException(error.Message, error);
        }

        void Report(string text)
        {
            try { Log?.Invoke(text); } catch (Exception) { }
        }

        static string Shorten(string s) => s.Length > 80 ? s.Substring(0, 80) + "..." : s;

        /// <summary>What a field station may send: field operations, selection, the scene again and pictures.</summary>
        static readonly HashSet<string> FieldAllowed = new HashSet<string>
        {
            SceneProtocol.FieldOperate, SceneProtocol.FieldRead, SceneProtocol.FieldRadio, SceneProtocol.FieldPosition,
            SceneProtocol.FieldPpe, SceneProtocol.FieldTouch, SceneProtocol.Select, SceneProtocol.SceneFull, SceneProtocol.CaptureResult, SceneProtocol.Flyby, SceneProtocol.SiteDoors, SceneProtocol.TrendGet
        };

        /// <summary>What a screen of the control room may send: selection, the scene again, pictures, flybys and trends.</summary>
        static readonly HashSet<string> ViewAllowed = new HashSet<string>
        {
            SceneProtocol.Select, SceneProtocol.SceneFull, SceneProtocol.CaptureResult, SceneProtocol.Flyby, SceneProtocol.SiteDoors, SceneProtocol.TrendGet
        };

        /// <summary>Two secrets compared in a time that does not depend on where they differ.</summary>
        static bool SameSecret(string a, string b)
        {
            if (a == null || b == null) return false;
            var x = Encoding.UTF8.GetBytes(a);
            var y = Encoding.UTF8.GetBytes(b);
            var diff = x.Length ^ y.Length;
            for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
                diff |= (i < x.Length ? x[i] : 0) ^ (i < y.Length ? y[i] : 0);
            return diff == 0;
        }

        /// <summary>The size of a part of a file, bytes, before base 64.</summary>
        public const int FilePartBytes = 512 * 1024;

        /// <summary>
        /// The files a window may ask for: those the scene and the catalog name (the plant model's
        /// view and islands, the models of the props in the library), and no other.
        /// </summary>
        bool MayServe(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            Func<string, string> norm = p => p == null ? null : Path.GetFullPath(p.Replace('/', Path.DirectorySeparatorChar)).ToLowerInvariant();
            string wanted;
            try { wanted = norm(path); }
            catch (Exception) { return false; }
            var allowed = new List<string>();
            JObject info;
            lock (gate) info = scene?["model"] as JObject;
            if (info != null)
            {
                if (info["glb"]?.Type == JTokenType.String) allowed.Add((string)info["glb"]);
                if (info["islands"]?.Type == JTokenType.String) allowed.Add((string)info["islands"]);
            }
            allowed.AddRange(PropLibrary.All().Select(PropLibrary.GlbPath));
            return allowed.Any(a => { try { return norm(a) == wanted; } catch (Exception) { return false; } });
        }

        /// <summary>A file the scene names, for a window on another computer: its size and hash, or its parts.</summary>
        JObject ServeFile(string type, JObject m)
        {
            var path = (string)m["path"];
            if (!MayServe(path) || !File.Exists(path))
            {
                var no = Error("DWSIM does not give the file '" + path + "'", type);
                no["path"] = path;
                return no;
            }
            if (type == SceneProtocol.FileInfo)
            {
                var info = SceneProtocol.Message(SceneProtocol.FileInfo);
                info["path"] = path;
                info["size"] = new FileInfo(path).Length;
                info["sha"] = ModelImport.ModelImporter.Hash(path);
                return info;
            }
            Task.Run(() =>
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    var n = Math.Max(1, (bytes.Length + FilePartBytes - 1) / FilePartBytes);
                    for (var i = 0; i < n && running; i++)
                    {
                        var part = SceneProtocol.Message(SceneProtocol.FilePart);
                        part["path"] = path;
                        part["i"] = i;
                        part["n"] = n;
                        var len = Math.Min(FilePartBytes, bytes.Length - i * FilePartBytes);
                        part["data"] = Convert.ToBase64String(bytes, i * FilePartBytes, Math.Max(0, len));
                        Send(part);
                    }
                }
                catch (Exception ex)
                {
                    var no = Error("the file '" + path + "' could not be sent: " + ex.Message, SceneProtocol.FileGet);
                    no["path"] = path;
                    Send(no);
                }
            });
            return null;
        }

        /// <summary>The field station: started, stopped or asked about by the window of this computer.</summary>
        JObject Station(string type, JObject m)
        {
            if (type == SceneProtocol.StationStart)
            {
                double port;
                var password = ((string)m["password"] ?? "").Trim();
                if (!Finite(m["port"] ?? FieldStationHost.DefaultPort, out port) || port < 1024 || port > 65535 || port != Math.Floor(port))
                    return Error("a port must be a whole number from 1024 to 65535", type);
                if (password.Length < 4) return Error("the password of the station must have at least 4 characters", type);
                try { FieldStationHost.Start(fs, (int)port, password, (bool?)m["tls"] == true); }
                catch (Exception ex) { return Error("the field station could not start: " + ex.Message, type); }
            }
            else if (type == SceneProtocol.StationStop) FieldStationHost.Stop(fs);
            return FieldStationHost.Status(fs);
        }

        void OnStationChanged(IFlowsheet changed)
        {
            if (changed == fs && Role == RoleWindow) Send(FieldStationHost.Status(fs));
        }

        /// <summary>The screens of the control room: started, stopped or asked about by the window of this computer.</summary>
        JObject Screens(string type, JObject m)
        {
            if (type == SceneProtocol.ViewStart)
            {
                double port;
                if (!Finite(m["port"] ?? ViewHost.DefaultPort, out port) || port < 1024 || port > 65535 || port != Math.Floor(port))
                    return Error("the port of the screens must be a whole number from 1024 to 65535", type);
                var password = ((string)m["password"] ?? "").Trim();
                if (password.Length < 4) return Error("the password of the screens must have at least 4 characters", type);
                double max;
                if (!Finite(m["max"] ?? 8, out max)) max = 8;
                try { ViewHost.Start(fs, (int)port, password, (bool?)m["tls"] == true, (int)Math.Max(1, Math.Min(32, max))); }
                catch (Exception ex) { return Error("the screens could not start: " + ex.Message, type); }
            }
            else if (type == SceneProtocol.ViewStop) ViewHost.Stop(fs);
            return ViewHost.Status(fs);
        }

        void OnScreensChanged(IFlowsheet changed)
        {
            if (changed == fs && Role == RoleWindow) Send(ViewHost.Status(fs));
        }

        static string NewToken()
        {
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return string.Concat(bytes.Select(b => b.ToString("x2")));
        }

        #endregion

        /// <summary>
        /// The selection of the 2D drawing, read and set through the drawing surface the flowsheet
        /// hands out (its SelectedObjects and SelectedObject members). A flowsheet without a surface
        /// has an empty selection.
        /// </summary>
        public static class Selection
        {
            public static List<string> Get(IFlowsheet fs)
            {
                var result = new List<string>();
                var surface = Surface(fs);
                var dict = surface?.GetType().GetProperty("SelectedObjects")?.GetValue(surface) as IDictionary;
                if (dict == null) return result;
                foreach (var v in dict.Values)
                {
                    var go = v as IGraphicObject;
                    if (go != null && !go.IsConnector && go.Name != null) result.Add(go.Name);
                }
                result.Sort(StringComparer.Ordinal);
                return result;
            }

            public static void Set(IFlowsheet fs, IList<string> ids)
            {
                var surface = Surface(fs);
                if (surface == null) return;
                var type = surface.GetType();
                var dict = type.GetProperty("SelectedObjects")?.GetValue(surface) as IDictionary;
                if (dict == null) return;
                dict.Clear();
                IGraphicObject first = null;
                foreach (var id in ids)
                {
                    IGraphicObject go;
                    if (!fs.GraphicObjects.TryGetValue(id, out go) || go == null) continue;
                    dict[go.Name] = go;
                    if (first == null) first = go;
                }
                var single = type.GetProperty("SelectedObject");
                if (single != null && single.CanWrite) single.SetValue(surface, first);
                try { fs.UpdateInterface(); } catch (Exception) { }
            }

            static object Surface(IFlowsheet fs)
            {
                try { return fs.GetSurface(); }
                catch (Exception) { return null; }
            }
        }
    }
}
