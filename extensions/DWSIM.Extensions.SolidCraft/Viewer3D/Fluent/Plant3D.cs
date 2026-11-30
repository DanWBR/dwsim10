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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using DWSIM.Interfaces;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.Fluent
{
    /// <summary>The 3D plant refused a command; the message says why, as the window would show it.</summary>
    public class Plant3DException : InvalidOperationException
    {
        public Plant3DException(string message) : base(message) { }
    }

    /// <summary>The entry to the DWSIM 3D plant from a Fluent API flowsheet.</summary>
    public static class Plant3DExtensions
    {
        /// <summary>The 3D plant of the flowsheet: <c>fs.Plant3D().Place("V-100", 10, 5)</c>.</summary>
        public static Plant3D Plant3D(this DWSIM.Automation.FluentAPI.Flowsheet flowsheet)
        {
            if (flowsheet == null) throw new ArgumentNullException(nameof(flowsheet));
            return Fluent.Plant3D.Of(flowsheet.Inner);
        }
    }

    /// <summary>Where an item of the 3D plant stands: metres (x east, y north, z up) and its turn about z, degrees.</summary>
    public sealed class Location3D
    {
        public string Tag;
        public double X, Y, Z;
        public int Rotation;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} at ({1:0.###}, {2:0.###}, {3:0.###}) m, {4} deg", Tag, X, Y, Z, Rotation);
        }
    }

    /// <summary>
    /// The 3D plant of a flowsheet, as the DWSIM 3D window shows it: the arrangement of the
    /// equipment, the flowsheet built in 3D, the site around the plant, the user's own 3D objects,
    /// an imported 3D model of the plant, the field operator's items, the window itself and offline
    /// pictures. Lengths are in metres (x east, y north, z up) and turns in degrees, in quarter turns.
    /// Every change goes through the same link the window uses, so it is checked the same way, it
    /// lands in the window when one is open, and the 3D layout changes undo with <see cref="Undo"/>.
    /// A refused change throws <see cref="Plant3DException"/>.
    /// </summary>
    public sealed class Plant3D
    {
        static readonly ConditionalWeakTable<IFlowsheet, Plant3D> All = new ConditionalWeakTable<IFlowsheet, Plant3D>();

        readonly IFlowsheet fs;
        FlowsheetLink own;

        /// <summary>The 3D plant of a flowsheet (one per flowsheet).</summary>
        public static Plant3D Of(IFlowsheet flowsheet)
        {
            if (flowsheet == null) throw new ArgumentNullException(nameof(flowsheet));
            return All.GetValue(flowsheet, f => new Plant3D(f));
        }

        Plant3D(IFlowsheet flowsheet)
        {
            fs = flowsheet;
            Site = new Plant3DSite(this);
            Props = new Plant3DProps(this);
            Model = new Plant3DModel(this);
            Field = new Plant3DField(this);
        }

        public IFlowsheet Flowsheet => fs;

        /// <summary>The site around the plant: buildings, roads, fences, nature, the terrain and the budget.</summary>
        public Plant3DSite Site { get; }

        /// <summary>The user's own 3D objects (the Mine category of the build bar).</summary>
        public Plant3DProps Props { get; }

        /// <summary>A 3D model of the plant imported from a design program, an IFC or STEP file or a scan.</summary>
        public Plant3DModel Model { get; }

        /// <summary>The field operator: field valves, gauges, PPE areas, operations, readings and the field station.</summary>
        public Plant3DField Field { get; }

        /// <summary>
        /// The link of the open 3D window, or a link of this object's own when no window is open. The
        /// link answers the same messages in both cases (see <see cref="SceneProtocol"/>).
        /// </summary>
        public FlowsheetLink Link
        {
            get
            {
                var session = Viewer3DSession.Of(fs);
                if (session != null && session.Link != null) return session.Link;
                if (own == null) own = new FlowsheetLink(fs) { ModelEditsInline = true };
                return own;
            }
        }

        /// <summary>Sends a message of the protocol and returns the answer; throws when the 3D plant refuses it.</summary>
        public JObject Send(JObject message)
        {
            var answer = Link.Handle(message);
            if (answer != null && SceneProtocol.TypeOf(answer) == SceneProtocol.Error)
                throw new Plant3DException((string)answer["message"] ?? "the 3D plant refused " + SceneProtocol.TypeOf(message));
            return answer;
        }

        internal JObject Send(string type, JObject fields = null)
        {
            var m = fields ?? new JObject();
            m["type"] = type;
            return Send(m);
        }

        internal static double Mm(double metres) => Math.Round(metres * 1000.0);

        internal static double M(double mm) => mm / 1000.0;

        /// <summary>The id (object name) of a flowsheet object, by its tag or its id.</summary>
        internal string IdOf(string tagOrId)
        {
            if (string.IsNullOrWhiteSpace(tagOrId)) throw new ArgumentException("an object tag is needed");
            if (fs.SimulationObjects.ContainsKey(tagOrId)) return tagOrId;
            var o = fs.GetFlowsheetSimulationObject(tagOrId);
            if (o == null) throw new Plant3DException("the flowsheet does not have an object tagged '" + tagOrId + "'");
            return o.Name;
        }

        internal string TagOf(string id)
        {
            ISimulationObject o;
            return id != null && fs.SimulationObjects.TryGetValue(id, out o) ? (o.GraphicObject?.Tag ?? id) : id;
        }

        // --- the scene ------------------------------------------------------------------------

        /// <summary>The scene the window gets: items, lines, rack, site, terrain, plant model, field (lengths in mm).</summary>
        public JObject Scene()
        {
            Link.Sync();
            var scene = Link.Scene;
            return scene == null ? new JObject() : (JObject)scene.DeepClone();
        }

        /// <summary>
        /// Writes the scene to a file the window draws on its own (<c>DWSIM3D --dwsim-scene=file</c>),
        /// with the objects marked by <see cref="Highlight"/>, the pins and the effect of a release.
        /// </summary>
        public Plant3D SaveScene(string path)
        {
            var scene = Scene();
            var mark = Link.CurrentHighlight;
            if (mark != null) scene["highlight"] = new JObject { ["ids"] = mark["ids"], ["color"] = mark["color"] };
            var pins = Link.CurrentMarkers;
            if (pins != null) scene["markers"] = pins["items"];
            var effect = Link.CurrentHazard;
            if (effect != null) scene["hazard"] = effect;
            File.WriteAllText(path, scene.ToString(Formatting.Indented));
            return this;
        }

        // --- the arrangement of the equipment ----------------------------------------------------

        /// <summary>Puts a unit operation (or a site object, by its id) at a place, m, turned by quarter turns, degrees.</summary>
        public Plant3D Place(string tag, double x, double y, double z = 0, int rotation = 0)
        {
            var id = Site.IsSiteId(tag) ? tag : IdOf(tag);
            Send(SceneProtocol.Place, new JObject { ["id"] = id, ["x"] = Mm(x), ["y"] = Mm(y), ["z"] = Mm(z), ["rot"] = rotation });
            return this;
        }

        /// <summary>Moves a unit operation by a distance, m.</summary>
        public Plant3D Move(string tag, double dx, double dy, double dz = 0)
        {
            var at = Where(tag);
            return Place(tag, at.X + dx, at.Y + dy, at.Z + dz, at.Rotation);
        }

        /// <summary>Turns a unit operation by quarter turns (90, 180, 270 degrees).</summary>
        public Plant3D Turn(string tag, int degrees)
        {
            var at = Where(tag);
            return Place(tag, at.X, at.Y, at.Z, at.Rotation + degrees);
        }

        /// <summary>Where an item stands in the 3D plant (a unit operation by its tag, or a site object by its id).</summary>
        public Location3D Where(string tag)
        {
            var id = Site.IsSiteId(tag) ? tag : IdOf(tag);
            var item = (Scene()["items"] as JArray ?? new JArray()).OfType<JObject>().FirstOrDefault(i => (string)i["id"] == id);
            var o = item?["o"] as JArray;
            if (o == null || o.Count < 3) throw new Plant3DException("'" + tag + "' does not stand in the 3D plant");
            return new Location3D { Tag = (string)item["tag"] ?? tag, X = M((double)o[0]), Y = M((double)o[1]), Z = M((double)o[2]), Rotation = (int?)item["rot"] ?? 0 };
        }

        /// <summary>Where every unit operation stands.</summary>
        public List<Location3D> Locations()
        {
            var list = new List<Location3D>();
            foreach (var item in (Scene()["items"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var id = (string)item["id"];
                var o = item["o"] as JArray;
                if (id == null || o == null || o.Count < 3 || !fs.SimulationObjects.ContainsKey(id) || (bool?)item["inst"] == true) continue;
                list.Add(new Location3D { Tag = (string)item["tag"] ?? id, X = M((double)o[0]), Y = M((double)o[1]), Z = M((double)o[2]), Rotation = (int?)item["rot"] ?? 0 });
            }
            return list;
        }

        /// <summary>Puts the items (or all of them, without tags) back where the flowsheet drawing places them.</summary>
        public Plant3D ResetLayout(params string[] tags)
        {
            var m = new JObject();
            if (tags != null && tags.Length > 0) m["ids"] = new JArray(tags.Select(IdOf));
            Send(SceneProtocol.LayoutReset, m);
            return this;
        }

        /// <summary>Takes back the last change of the 3D layout or the site.</summary>
        public Plant3D Undo()
        {
            Send(SceneProtocol.Undo);
            return this;
        }

        /// <summary>Makes again the change the last undo took back.</summary>
        public Plant3D Redo()
        {
            Send(SceneProtocol.Redo);
            return this;
        }

        // --- building the flowsheet in 3D --------------------------------------------------------

        /// <summary>
        /// Adds a unit operation where it stands in 3D (the flowsheet drawing places it near its
        /// neighbours), and returns its tag. The type is a DWSIM object type, such as "Vessel",
        /// "Pump" or "HeatExchanger".
        /// </summary>
        public string Add(string objectType, string tag, double x, double y, double z = 0, int rotation = 0)
        {
            var a = Send(SceneProtocol.Add, new JObject { ["objectType"] = objectType, ["tag"] = tag, ["x"] = Mm(x), ["y"] = Mm(y), ["z"] = Mm(z), ["rot"] = rotation });
            return TagOf((string)a?["id"]);
        }

        /// <summary>Adds a unit operation of an extension, by its key in the palette (see <see cref="Palette"/>), and returns its tag.</summary>
        public string AddExtension(string paletteKey, string tag, double x, double y, double z = 0, int rotation = 0)
        {
            var a = Send(SceneProtocol.Add, new JObject { ["external"] = paletteKey, ["tag"] = tag, ["x"] = Mm(x), ["y"] = Mm(y), ["z"] = Mm(z), ["rot"] = rotation });
            return TagOf((string)a?["id"]);
        }

        /// <summary>The palette of the window: the object types and the extension keys <see cref="Add"/> takes.</summary>
        public JArray Palette()
        {
            return Link.PaletteWithExtensions();
        }

        /// <summary>
        /// Joins two unit operations with a new material stream (ports by index, -1 for the first
        /// free one) and returns the tag of the stream.
        /// </summary>
        public string Connect(string from, string to, int fromPort = -1, int toPort = -1, string streamTag = null)
        {
            return Join(from, to, fromPort, toPort, streamTag, false);
        }

        /// <summary>Joins two unit operations with a new energy stream and returns its tag.</summary>
        public string ConnectEnergy(string from, string to, int fromPort = -1, int toPort = -1, string streamTag = null)
        {
            return Join(from, to, fromPort, toPort, streamTag, true);
        }

        /// <summary>Gives a unit operation a feed stream from the battery limit, and returns its tag.</summary>
        public string Feed(string to, int toPort = -1, string streamTag = null)
        {
            return Join(null, to, -1, toPort, streamTag, false);
        }

        /// <summary>Takes a product stream of a unit operation to the battery limit, and returns its tag.</summary>
        public string Product(string from, int fromPort = -1, string streamTag = null)
        {
            return Join(from, null, fromPort, -1, streamTag, false);
        }

        string Join(string from, string to, int fromPort, int toPort, string streamTag, bool energy)
        {
            var m = new JObject();
            if (from != null) m["from"] = IdOf(from);
            if (to != null) m["to"] = IdOf(to);
            if (fromPort >= 0) m["fromPort"] = fromPort;
            if (toPort >= 0) m["toPort"] = toPort;
            if (energy) m["energy"] = true;
            if (!string.IsNullOrWhiteSpace(streamTag)) m["tag"] = streamTag;
            var a = Send(SceneProtocol.Connect, m);
            return TagOf((string)a?["id"]);
        }

        /// <summary>Takes the connection between two objects apart.</summary>
        public Plant3D Disconnect(string from, string to)
        {
            Send(SceneProtocol.Disconnect, new JObject { ["from"] = IdOf(from), ["to"] = IdOf(to) });
            return this;
        }

        /// <summary>Removes objects from the simulation.</summary>
        public Plant3D Delete(params string[] tags)
        {
            Send(SceneProtocol.Delete, new JObject { ["ids"] = new JArray(tags.Select(IdOf)) });
            return this;
        }

        /// <summary>Gives an object a new tag.</summary>
        public Plant3D Rename(string tag, string newTag)
        {
            Send(SceneProtocol.Rename, new JObject { ["id"] = IdOf(tag), ["tag"] = newTag });
            return this;
        }

        /// <summary>The unit operations in the order the material goes through them (the tour of a flyby).</summary>
        public List<string> ProcessOrder()
        {
            var a = Send(SceneProtocol.Flyby);
            return (a?["ids"] as JArray ?? new JArray()).Select(t => TagOf((string)t)).ToList();
        }

        // --- the window ----------------------------------------------------------------------------

        /// <summary>Whether the DWSIM 3D window of this flowsheet is open and connected.</summary>
        public bool IsOpen
        {
            get
            {
                var s = Viewer3DSession.Of(fs);
                return s != null && s.Link != null && s.Link.IsConnected;
            }
        }

        /// <summary>
        /// Opens the DWSIM 3D window of the flowsheet (a separate program) and waits until it is
        /// connected. The compatibility renderer (OpenGL) serves computers without Vulkan; with
        /// <paramref name="mute"/>, the window plays no sound.
        /// </summary>
        public Plant3D Open(bool compatibilityRenderer = false, bool mute = false, int timeoutSeconds = 90)
        {
            if (IsOpen) return this;
            var s = Viewer3DSession.Open(fs, Viewer3DSession.GuiOf(fs), compatibilityRenderer, mute ? "--mute" : "");
            if (s == null) throw new Plant3DException("the DWSIM 3D window did not start (see the flowsheet's messages)");
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < timeoutSeconds && (s.Link == null || !s.Link.IsConnected)) Thread.Sleep(200);
            if (s.Link == null || !s.Link.IsConnected) throw new Plant3DException("the DWSIM 3D window did not connect within " + timeoutSeconds + " s");
            return this;
        }

        /// <summary>Closes the DWSIM 3D window of the flowsheet.</summary>
        public Plant3D Close()
        {
            var s = Viewer3DSession.Of(fs);
            if (s != null) s.Close();
            return this;
        }

        /// <summary>Selects objects in the flowsheet and in the open window, by tag.</summary>
        public Plant3D Select(params string[] tags)
        {
            var ids = new JArray((tags ?? new string[0]).Select(IdOf));
            Send(SceneProtocol.Select, new JObject { ["ids"] = ids });
            if (IsOpen)
            {
                var m = SceneProtocol.Message(SceneProtocol.Select);
                m["ids"] = ids;
                Link.Send(m);
            }
            return this;
        }

        /// <summary>
        /// Marks objects, by tag, in a colour of their own ("#rrggbb") in the window, now or when it
        /// opens, until the next call; with no tags the mark is cleared.
        /// </summary>
        public Plant3D Highlight(string color, params string[] tags)
        {
            Link.Highlight((tags ?? new string[0]).Select(IdOf), color);
            return this;
        }

        /// <summary>Puts a labelled pin over an object, by tag (with the pins already there); a null text takes the object's pin away.</summary>
        public Plant3D Pin(string tag, string text, string color = "#c92a2a")
        {
            var id = IdOf(tag);
            var now = (Link.CurrentMarkers?["items"] as JArray ?? new JArray()).OfType<JObject>().Where(i => (string)i["id"] != id).ToList();
            if (text != null) now.Add(new JObject { ["id"] = id, ["text"] = text, ["color"] = color });
            FlowsheetLink.MarkersFor(fs, now);
            return this;
        }

        /// <summary>Takes every pin away.</summary>
        public Plant3D ClearPins()
        {
            FlowsheetLink.MarkersFor(fs, null);
            return this;
        }

        /// <summary>The walks measured in the field from the control-room door to each item (see the field operator).</summary>
        public List<FieldOperations.WalkRecord> Walks() => FieldOperations.Walks(fs);

        /// <summary>The ids of the objects the window marks now (see <see cref="Highlight"/>).</summary>
        public List<string> Highlighted()
        {
            var m = Link.CurrentHighlight;
            return m == null ? new List<string>() : (m["ids"] as JArray ?? new JArray()).Select(t => (string)t).ToList();
        }

        /// <summary>
        /// A picture of the open window, PNG: a fixed view ("IsoSE", "IsoSW", "IsoNW", "IsoNE", "Plan",
        /// "Front", "Back", "Left", "Right"), or "" for the view the window shows.
        /// </summary>
        public byte[] Capture(string view = "IsoSE", int width = 1280, int height = 800, int timeoutSeconds = 60)
        {
            if (!IsOpen) throw new Plant3DException("the DWSIM 3D window is not open: call Open() first, or Render() for a picture without the window");
            return Link.Capture(view ?? "", width, height, timeoutSeconds * 1000).GetAwaiter().GetResult();
        }

        /// <summary>A picture of what the open window shows now, at its own size, PNG; the camera stays where the user left it.</summary>
        public byte[] CaptureCurrent(int timeoutSeconds = 60)
        {
            if (!IsOpen) throw new Plant3DException("the DWSIM 3D window is not open: call Open() first");
            return Link.Capture("", 0, 0, timeoutSeconds * 1000, false).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Moves the camera of the open window: to a fixed view ("IsoSE", "Plan" and so on, or null to
        /// keep the angle), onto one object by tag (or onto the whole plant when a view is given), then
        /// zoomed (above 1 shows more, below 1 comes closer).
        /// </summary>
        public Plant3D View(string view, string focusTag = null, double zoom = 1.0)
        {
            if (!IsOpen) throw new Plant3DException("the DWSIM 3D window is not open: call Open() first");
            var m = SceneProtocol.Message(SceneProtocol.Camera);
            if (!string.IsNullOrWhiteSpace(view)) m["view"] = view;
            if (!string.IsNullOrWhiteSpace(focusTag)) m["focus"] = IdOf(focusTag);
            if (zoom > 0 && Math.Abs(zoom - 1.0) > 1e-9) m["zoom"] = zoom;
            Link.Send(m);
            return this;
        }

        /// <summary>
        /// Sets the open window's hour (0 to 24), weather (Clear, Cloudy, Rain, Storm, Snow, Fog),
        /// quality (Low, Medium, High) and whether it shows the tags of every item; a null keeps it.
        /// </summary>
        public Plant3D Environment(double? hour = null, string weather = null, string quality = null, bool? allLabels = null)
        {
            if (!IsOpen) throw new Plant3DException("the DWSIM 3D window is not open: call Open() first");
            var m = SceneProtocol.Message(SceneProtocol.Env);
            if (hour.HasValue) m["hour"] = hour.Value;
            if (!string.IsNullOrWhiteSpace(weather)) m["weather"] = weather;
            if (!string.IsNullOrWhiteSpace(quality)) m["quality"] = quality;
            if (allLabels.HasValue) m["labels"] = allLabels.Value;
            Link.Send(m);
            return this;
        }

        /// <summary>Saves a picture of the open window to a PNG file.</summary>
        public Plant3D CaptureTo(string path, string view = "IsoSE", int width = 1280, int height = 800)
        {
            File.WriteAllBytes(path, Capture(view, width, height));
            return this;
        }

        /// <summary>
        /// Records a flyby video: the camera goes through the units in the order of the process and
        /// shows a card for each. Returns the video (MP4 when ffmpeg is found, else AVI), or null when
        /// the recording failed. It opens a window of its own and waits for it.
        /// </summary>
        public string RecordFlyby(string folder = null, int fps = 30, double? secondsPerUnit = null, int timeoutMinutes = 30)
        {
            string result = null;
            using (var done = new ManualResetEventSlim(false))
            {
                var avi = FlybyRecorder.Record(fs, new FlybyRecorder.Options { Folder = folder, Fps = fps, Hold = secondsPerUnit }, file =>
                {
                    result = file;
                    done.Set();
                });
                if (avi == null) return null;
                if (!done.Wait(TimeSpan.FromMinutes(timeoutMinutes))) throw new Plant3DException("the flyby did not finish within " + timeoutMinutes + " min");
            }
            return result;
        }

        /// <summary>Pictures of the plant drawn by the window on its own, without opening it for the user (see <see cref="Plant3DRender"/>).</summary>
        public Plant3DRender Render()
        {
            return new Plant3DRender(this);
        }
    }

    /// <summary>
    /// Pictures of the plant from the DWSIM 3D window started on its own with a saved scene: it
    /// draws the views asked for, saves them and closes. The window shows on the screen while it draws.
    /// </summary>
    public sealed class Plant3DRender
    {
        readonly Plant3D plant;
        readonly List<string> views = new List<string>();
        readonly List<string> options = new List<string>();
        int width = 1600, height = 1000;

        internal Plant3DRender(Plant3D owner)
        {
            plant = owner;
        }

        /// <summary>The views: "IsoSE" (the default), "IsoSW", "IsoNW", "IsoNE", "Plan", "Front", "Back", "Left", "Right".</summary>
        public Plant3DRender Views(params string[] names)
        {
            views.AddRange(names);
            return this;
        }

        public Plant3DRender Size(int w, int h)
        {
            width = w;
            height = h;
            return this;
        }

        /// <summary>The hour of the day, 0 to 24 (the sun, the shadows and the lights at night).</summary>
        public Plant3DRender Time(double hour)
        {
            options.Add("--time=" + hour.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        /// <summary>Clear, Cloudy, Rain, Storm, Snow or Fog.</summary>
        public Plant3DRender Weather(string weather)
        {
            options.Add("--weather=" + weather);
            return this;
        }

        /// <summary>Low, Medium or High.</summary>
        public Plant3DRender Quality(string quality)
        {
            options.Add("--quality=" + quality);
            return this;
        }

        /// <summary>The view this many times wider (above 1) or closer (below 1).</summary>
        public Plant3DRender Zoom(double factor)
        {
            options.Add("--capture-zoom=" + factor.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        /// <summary>The views frame one unit operation.</summary>
        public Plant3DRender Focus(string tag)
        {
            options.Add("--capture-focus=" + tag);
            return this;
        }

        /// <summary>Without the panels of the window.</summary>
        public Plant3DRender Clean()
        {
            options.Add("--capture-clean");
            return this;
        }

        /// <summary>With the labels of every item.</summary>
        public Plant3DRender AllLabels()
        {
            options.Add("--all-labels");
            return this;
        }

        /// <summary>The plant model alone, without the equipment DWSIM draws.</summary>
        public Plant3DRender HideEquipment()
        {
            options.Add("--hide-equipment");
            return this;
        }

        /// <summary>Waits this long before the pictures (for the people, the vehicles and the weather to move).</summary>
        public Plant3DRender After(double seconds)
        {
            options.Add("--capture-after=" + seconds.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        /// <summary>Draws the views into a folder and returns the PNG of each view, by its name.</summary>
        public Dictionary<string, string> SaveTo(string folder, int timeoutSeconds = 300)
        {
            Directory.CreateDirectory(folder);
            var scene = Path.Combine(folder, "scene.json");
            plant.SaveScene(scene);
            string exe, prefix;
            if (!ViewerLauncher.Resolve(out exe, out prefix)) throw new Plant3DException("the DWSIM 3D window was not found next to DWSIM (folder " + ViewerLauncher.FolderName + ")");
            var list = views.Count > 0 ? views.Distinct().ToList() : new List<string> { "IsoSE" };
            var args = prefix + "--audio-driver Dummy -- --mute"
                + " \"--dwsim-scene=" + scene + "\" \"--capture-dir=" + folder + "\" --views=" + string.Join(",", list)
                + " --size=" + width + "x" + height
                + string.Concat(options.Select(o => " \"" + o + "\""));
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true }))
            {
                if (!p.WaitForExit(timeoutSeconds * 1000))
                {
                    try { p.Kill(); } catch (Exception) { }
                    throw new Plant3DException("the DWSIM 3D window did not finish the pictures within " + timeoutSeconds + " s");
                }
            }
            var result = new Dictionary<string, string>();
            foreach (var v in list)
            {
                var png = Path.Combine(folder, v + ".png");
                if (File.Exists(png)) result[v] = png;
            }
            if (result.Count == 0) throw new Plant3DException("the DWSIM 3D window did not save any picture");
            return result;
        }
    }
}
