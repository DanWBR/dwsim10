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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// The messages between DWSIM and the DWSIM 3D window. Each message is one JSON object on one
    /// line (UTF-8, ended by a line feed) with a "type". A message may carry a "ref", which the
    /// answer to it repeats, so the sender can match the two.
    /// </summary>
    /// <remarks>
    /// The window opens the connection and sends <see cref="Hello"/> with the token it got on its
    /// command line. DWSIM answers <see cref="Welcome"/>, then the whole scene
    /// (<see cref="SceneFull"/>) and, from then on, only what changed (<see cref="SceneDelta"/>).
    /// Lengths are in mm, in a frame with Z up and Y toward the back of the plot plan.
    /// </remarks>
    public static class SceneProtocol
    {
        /// <summary>The version of the messages; a window that speaks another one is turned away.</summary>
        public const int Version = 1;

        // the window to DWSIM

        /// <summary>{token, version}: the first message of the window.</summary>
        public const string Hello = "hello";

        /// <summary>
        /// {id, x, y, z, rot}, or {items: [those]}: the window moved or turned items (rot in degrees,
        /// quarter turns); several items at once undo as one step.
        /// </summary>
        public const string Place = "place";

        /// <summary>Takes back the last change of the 3D layout (place or layout.reset).</summary>
        public const string Undo = "undo";

        /// <summary>Makes again the change the last undo took back.</summary>
        public const string Redo = "redo";

        /// <summary>{ids}: the items go back to the place the flowsheet drawing gives them; no ids for all of them.</summary>
        public const string LayoutReset = "layout.reset";

        /// <summary>
        /// {items: [{id, l, w, h} or {id, flowsheet: true}]}: the sizes of items in the 3D model (mm, in
        /// the item's own frame: length along X, width along Y, height of the top), kept with the
        /// simulation; flowsheet takes the size the unit operation gives now. Only a unit operation
        /// added in the window takes the sizes as its dimensions. The item's "size" in the scene
        /// carries {kind (v, h, box), l, w, h, l0, w0, h0 (the unit operation's), kept}.
        /// </summary>
        public const string Size = "size";

        /// <summary>
        /// {objectType, tag, x, y, z, rot}, or {external, ...} for a unit operation of an extension
        /// (its key in the palette): a new object, placed in 3D; DWSIM answers <see cref="Added"/>.
        /// </summary>
        public const string Add = "add";

        /// <summary>
        /// {from, to, fromPort, toPort, energy}: joins two objects; between two unit operations DWSIM
        /// puts a new stream (an energy stream with energy: true). With one end only, the stream goes
        /// to the battery limit: a feed or a product.
        /// </summary>
        public const string Connect = "connect";

        /// <summary>{from, to}: takes the connection between two objects apart.</summary>
        public const string Disconnect = "disconnect";

        /// <summary>Asks for the tour of a flyby; DWSIM answers <see cref="FlybyPlan"/>.</summary>
        public const string Flyby = "flyby";

        /// <summary>{ids}: the items of the scene in the order the material goes through them (see <see cref="ProcessOrder"/>).</summary>
        public const string FlybyPlan = "flyby.plan";

        /// <summary>{id}: opens the object's editor in a floating window of DWSIM.</summary>
        public const string Edit = "edit";

        /// <summary>
        /// {id, text}: asks the DWSIM Assistant about an object of the plant, or about the plant when
        /// "id" is empty, with the question in "text" (empty for the usual one). DWSIM opens the
        /// assistant's panel with the question. The welcome says in "assistant" whether DWSIM has it.
        /// </summary>
        public const string Ask = "ask";

        /// <summary>
        /// {}: asks DWSIM for the address of the DWSIM Assistant's chat, to talk to it from the 3D
        /// window. DWSIM starts the assistant when it isn't running yet, which takes seconds, and answers
        /// with <see cref="AssistantEndpoint"/>. The welcome says in "assistant_chat" whether it can.
        /// </summary>
        public const string AssistantConnect = "assistant.connect";

        /// <summary>
        /// DWSIM to the window: {url, language} of the assistant's chat (a ws:// URL on this computer
        /// with the session's token, and the language of DWSIM's interface), or {error}.
        /// </summary>
        public const string AssistantEndpoint = "assistant.endpoint";

        /// <summary>
        /// {kind, x, y, z, rot, variant, scale} for a point object of the site, {kind, points: [[x, y], ...]}
        /// for a line or an area (see <see cref="SiteCatalog"/>), or {items: [those]} for several at
        /// once, which undo as one step; DWSIM answers <see cref="Added"/> with "id" and "ids".
        /// </summary>
        public const string SiteAdd = "site.add";

        /// <summary>
        /// {path, name, cat, cost, height}: brings a 3D model file in as a prop of the user's library
        /// (name, category, cost and height optional), off the interface thread; DWSIM answers with
        /// <see cref="PropStatus"/> and sends the catalog again.
        /// </summary>
        public const string PropImport = "prop.import";

        /// <summary>
        /// {id, kind, target, who}: the field operator turns a valve to an opening, %: a valve of the
        /// flowsheet without a controller (kind "valve"), the hand bypass of a control valve ("bypass")
        /// or a valve that exists only in the field ("field"). With an operator training session on
        /// the flowsheet it goes to the session's journal; otherwise DWSIM writes it itself. It is not
        /// a step of the window's undo.
        /// </summary>
        public const string FieldOperate = "field.operate";

        /// <summary>
        /// {field: {valves, bypass, fieldValves, gauges}}: the readings of the field (DWSIM to the
        /// window) right after a field operation; the "values" message carries them too.
        /// </summary>
        public const string FieldReadings = "field.readings";

        /// <summary>
        /// {gauge, value, who}: the field operator wrote down what a dial shows, in the units of the
        /// dial. With an operator training session on the flowsheet it goes to the session's journal,
        /// next to what the dial showed; otherwise DWSIM only checks it.
        /// </summary>
        public const string FieldRead = "field.read";

        /// <summary>
        /// {text, who}: a radio message. From the window, the field operator speaks to the board (it goes
        /// to the training session's journal); from DWSIM, the board or the instructor speaks to the field.
        /// </summary>
        public const string FieldRadio = "field.radio";

        /// <summary>
        /// {x, y, z}: where the field operator stands, mm (DWSIM's frame), sent by the window as the
        /// operator walks; the training session judges the arrival at a place by it.
        /// </summary>
        public const string FieldPosition = "field.position";

        /// <summary>{items, who}: the protective equipment the field operator takes from the control room (helmet, glasses, vest, gloves, h2s, ears).</summary>
        public const string FieldPpe = "field.ppe";

        /// <summary>
        /// {id, who}: the field operator bumped into a piece of equipment. DWSIM answers with a
        /// field.safety message when its surface is hot, and the training session judges the gloves.
        /// </summary>
        public const string FieldTouch = "field.touch";

        /// <summary>
        /// {doors: [[x, y, z], ...]}: the doors of the control rooms of the window's site (its own
        /// or the surroundings it makes), mm in the plant's frame. DWSIM keeps them for the
        /// estimates of the walking times (a HAZOP's manual isolation, for example).
        /// </summary>
        public const string SiteDoors = "site.doors";

        /// <summary>
        /// {items: [{id, text, color}]}: pins with a label over objects (the place of a consequence
        /// in a HAZOP study), until the next markers message; no items clears them.
        /// </summary>
        public const string Markers = "markers";

        /// <summary>
        /// {title, wind: {to: [x, y, 0], speed}, items: [...]}: the physical effect of a release
        /// (a process safety study), until the next hazard message; no items clears it. Lengths in mm
        /// in the plant's frame. The items are:
        /// flame {shape: "frustum", a, b, r1, r2} (a jet fire from a to b, radii at each end);
        /// flame {shape: "cylinder", a, b, r} (a pool fire, its base circle on the ground);
        /// pool {at, d}; fireball {at, d, t} (centre, diameter, duration in s);
        /// cloud {color, sections: [[x, y, z, half width, height], ...], puff} (the body of a cloud
        /// along its axis on the ground; a puff moves along it); contour {color, text, points: [[x, y], ...]}
        /// (a closed outline on the ground); ring {at, r, color, text} (a circle on the ground);
        /// blast {at, r} (a shock that grows to r); spray {at, dir} (the jet of a leak);
        /// zone {at, r, zone, heavy} (a hazardous area: 0, 1 or 2, a sphere round the source or a
        /// low cylinder on the ground for a heavy gas); building {at, w, d, h, rot, color, label} (a building
        /// of the site wrapped in a translucent box of its colour, for the siting of the occupied buildings);
        /// route {color, text, points: [[x, y], ...]} (an open line on the ground, an escape route);
        /// stack {at, h, d, tip_d, label, id, movable} (a flare stack at its real size; when movable, the user
        /// can drag it and the window sends "hazard.move"); flare {a, b, w} (the flame of a flare from the tip
        /// to the end of its axis); heatmap {x0, y0, dx, dy, nx, ny, z, values, levels, colors, alpha} and
        /// section {at, dir, s0, ds, ns, z0, dz, nz, values, levels, colors, alpha} (a field in bands on the
        /// ground and on a vertical plane); polyline {points, closed, normal, color, text}; label {at, text,
        /// color, size}. A "legend" {title, items: [{color, text}]} draws the colours in a corner.
        /// </summary>
        public const string Hazard = "hazard";

        /// <summary>
        /// {id, at: [x, y, z]} (window to DWSIM): the user dragged the movable item of the hazard message (a
        /// flare stack) to a new base, mm in the plant's frame. DWSIM hands it to whoever drew the item
        /// (<see cref="FlowsheetLink.HazardMoved"/>), which keeps the new place and sends the effect again.
        /// </summary>
        public const string HazardMove = "hazard.move";

        /// <summary>{text, level}: a safety warning for the field operator (DWSIM to the window).</summary>
        public const string FieldSafety = "field.safety";

        /// <summary>
        /// {port, password}: the 3D window of this computer starts the field station, a second link
        /// that listens on the network for the 3D window of the field operator (role "field"); DWSIM
        /// answers <see cref="StationStatus"/>, and sends it again when the station connects or goes.
        /// </summary>
        public const string StationStart = "station.start";

        /// <summary>Stops the field station.</summary>
        public const string StationStop = "station.stop";

        /// <summary>
        /// {running, port, addresses, connected, name}: the state of the field station (asked with no
        /// fields, or sent by DWSIM); "addresses" are this computer's network addresses to type in the field.
        /// </summary>
        public const string StationStatus = "station.status";

        /// <summary>
        /// {port, password, tls, max}: the 3D window of this computer starts the control room's screens, a
        /// link that listens on the network for read-only 3D windows (role "view"), up to max of them, over
        /// TLS when tls is true; DWSIM answers <see cref="ViewStatus"/>, and sends it again when a screen comes or goes.
        /// </summary>
        public const string ViewStart = "view.start";

        /// <summary>Stops the screens.</summary>
        public const string ViewStop = "view.stop";

        /// <summary>
        /// {running, port, addresses, tls, fingerprint, screens}: the state of the screens; "fingerprint" is
        /// the SHA-256 of the TLS certificate, for the screens to check, and "screens" their names.
        /// </summary>
        public const string ViewStatus = "view.status";

        /// <summary>{path}: the window on another computer asks for a file the scene names (the plant model, a prop); DWSIM answers {path, size, sha}.</summary>
        public const string FileInfo = "file.info";

        /// <summary>{path}: sends the file in parts (<see cref="FilePart"/>).</summary>
        public const string FileGet = "file.get";

        /// <summary>{path, i, n, data}: part i of n of a file, in base 64 (DWSIM to the window).</summary>
        public const string FilePart = "file.part";

        /// <summary>{kind, name, cat, cost, height}: changes a prop of the library (the fields given).</summary>
        public const string PropEdit = "prop.edit";

        /// <summary>{kind}: takes a prop out of the library; the sites that use it draw a box in its place.</summary>
        public const string PropRemove = "prop.remove";

        /// <summary>{state: importing, done or failed, message, kind}: how a change of the library goes (DWSIM to the window).</summary>
        public const string PropStatus = "prop.status";

        /// <summary>{site: [as in welcome]}: the catalog of the site again, after the library changed (DWSIM to the window).</summary>
        public const string SiteCatalogMessage = "site.catalog";

        /// <summary>
        /// {ids} and/or {rect: [x0, y0, x1, y1]}: the bulldozer takes away objects of the site, by id
        /// or all those that touch the rectangle; the answer lists them in "removed". Equipment stays.
        /// </summary>
        public const string SiteRemove = "site.remove";

        /// <summary>
        /// {items: [as in site.add]}: the site the window drew by itself round the plant becomes
        /// objects of the site, once; from then on the window draws the site from its objects.
        /// </summary>
        public const string SiteAdopt = "site.adopt";

        /// <summary>
        /// DWSIM to the window, no fields: the site is about to change by other means than the build
        /// bar, so the window sends the site it drew by itself as <see cref="SiteAdopt"/>, if it has not yet.
        /// </summary>
        public const string SiteAdoptAsk = "site.adopt.ask";

        /// <summary>
        /// The window to DWSIM, no answer: what the user does in it, sent when it changes
        /// {focused, view, mode (view, field, build, flyby), selected (ids), hour, weather, effect, builder_tool,
        /// editing (true in edit mode; the window opens in simulation mode, with the layout locked)}.
        /// </summary>
        public const string UiState = "ui.state";

        /// <summary>{terrain: {x0, y0, cell, nx, ny, h, w}} or {terrain: null}: the relief of the ground (see <see cref="SiteLayout.Terrain"/>).</summary>
        public const string Terrain = "terrain";

        /// <summary>
        /// The window to DWSIM, {id, name, ppe}: the mascot of the plant chosen in the window ("" for
        /// none), kept in the site of the flowsheet; the scene sends it back in site.mascot.
        /// </summary>
        public const string SiteMascot = "site.mascot";

        /// <summary>
        /// {path}: imports a 3D model of the plant (glTF, FBX, OBJ, STL, PLY, 3D DWF) as the scenery of
        /// the flowsheet; DWSIM reads it in the background, answers at once and tells how it went with
        /// <see cref="ModelStatus"/>.
        /// </summary>
        public const string ModelImport = "model.import";

        /// <summary>
        /// Proposes again the flowsheet objects for the equipment groups of the plant model (after the
        /// flowsheet changed); runs apart, like <see cref="ModelImport"/>.
        /// </summary>
        public const string ModelSuggest = "model.suggest";

        /// <summary>
        /// Asks for every group of the plant model (window to DWSIM, no fields), or brings them (DWSIM
        /// to the window: {groups: [{id, name, tag, role, kind, islands, c, length, diameter, user,
        /// object, suggested, score, why}], units: [{name, tag, kind}]}); DWSIM sends them again after
        /// each change of the groups.
        /// </summary>
        public const string ModelGroups = "model.groups";

        /// <summary>{group, object}: the group stands for the flowsheet object (null for none); {group, accept: true} takes the proposal.</summary>
        public const string ModelAssign = "model.assign";

        /// <summary>{group, role}: equipment, piping, structure, scenery or hidden.</summary>
        public const string ModelRole = "model.role";

        /// <summary>{groups}: the groups become one.</summary>
        public const string ModelMerge = "model.merge";

        /// <summary>{group, islands}: those islands of the group become a group of their own.</summary>
        public const string ModelSplit = "model.split";

        /// <summary>
        /// {islands, point, normal} (metres, Z up): the faces of those islands in front of the plane
        /// become new islands. DWSIM keeps the cut with the model, reads the model again with it
        /// and sends the scene and the groups again.
        /// </summary>
        public const string ModelCut = "model.cut";

        /// <summary>{group, objectType}: DWSIM adds a flowsheet object for the group (by default of the group's kind), where the group stands, and the group stands for it.</summary>
        public const string ModelCreate = "model.create";

        /// <summary>The flowsheet stops using its 3D model of the plant (the file and the cache stay).</summary>
        public const string ModelRemove = "model.remove";

        /// <summary>{ids}: removes objects from the simulation.</summary>
        public const string Delete = "delete";

        /// <summary>{id, tag}: gives an object a new tag.</summary>
        public const string Rename = "rename";

        /// <summary>{view, png}: the picture asked with <see cref="Capture"/>, PNG in base 64.</summary>
        public const string CaptureResult = "capture.result";

        // DWSIM to the window, and both ways

        /// <summary>{version, name, palette, site}: the window was let in; "site" is the catalog of <see cref="SiteCatalog"/>.</summary>
        public const string Welcome = "welcome";

        /// <summary>{scene}: the whole scene (see <see cref="SceneBuilder"/>).</summary>
        public const string SceneFull = "scene.full";

        /// <summary>{upsert, remove, lines, rack, name, warnings}: what changed in the scene (see <see cref="SceneDiff"/>).</summary>
        public const string SceneDelta = "scene.delta";

        /// <summary>
        /// {items, lines, alarms, errors}: new values without new geometry, sent while a dynamic
        /// simulation runs (see <see cref="SceneBuilder.Values"/>).
        /// </summary>
        public const string Values = "values";

        /// <summary>window: the recent history of an object (id), answered with <see cref="Trend"/>.</summary>
        public const string TrendGet = "trend.get";

        /// <summary>DWSIM: the history of an object: id, series (property to [[t, value]]) and, with a digital twin, twin.</summary>
        public const string Trend = "trend";

        /// <summary>
        /// window: a request about the digital twin; every type that starts with this prefix goes to
        /// <c>GlobalSettings.Settings.TwinRequestHandler</c>, and its answer comes back with the same type.
        /// </summary>
        public const string TwinPrefix = "twin.";

        /// <summary>window: {t} the twin's values at a plant time (ISO, UTC): recorded before now, forecast after it.</summary>
        public const string TwinAt = "twin.at";

        /// <summary>window: the plant times the twin can show: from the start of its history to the end of its forecast.</summary>
        public const string TwinSpan = "twin.span";

        /// <summary>window or field station: {tag, value, units?, note?} a reading taken in the field, for the reconciliation.</summary>
        public const string TwinRead = "twin.read";

        /// <summary>window or field station: {action: start|done|cancel, id?} the round the twin proposes.</summary>
        public const string TwinRound = "twin.round";

        /// <summary>window: the maintenance notes of the tracked parameters (health trend and the date to clean).</summary>
        public const string TwinMaint = "twin.maint";

        /// <summary>{ids}: the selection, both ways.</summary>
        public const string Select = "select";

        /// <summary>
        /// {ids, color "#rrggbb"}: marks objects in a colour of their own (a HAZOP node, for
        /// example) until the next highlight; no ids clears the mark.
        /// </summary>
        public const string Highlight = "highlight";

        /// <summary>
        /// {view, width, height, fit}: asks the window for a picture of a view. With fit false the
        /// window takes what the user sees now, at its own size, without moving the camera.
        /// </summary>
        public const string Capture = "capture";

        /// <summary>
        /// {view, focus, fit, zoom}: moves the camera of the open window, to a fixed view, then onto
        /// the whole plant (fit) or one object (focus, its id), then zooms (above 1 shows more).
        /// </summary>
        public const string Camera = "camera";

        /// <summary>
        /// {hour, weather, quality, labels}: the hour of the day (0 to 24), the weather (Clear, Cloudy,
        /// Rain, Storm, Snow, Fog), the quality (Low, Medium, High) and the tags of every item.
        /// </summary>
        public const string Env = "env";

        /// <summary>{id}: the object a <see cref="Add"/> or <see cref="Connect"/> made.</summary>
        public const string Added = "added";

        /// <summary>{state: importing, done or failed, message}: how an import of a 3D model of the plant goes.</summary>
        public const string ModelStatus = "model.status";

        /// <summary>
        /// {path}: adds a point cloud (E57, LAS, PTS, PTX, XYZ, a PLY of points) to the flowsheet as
        /// the scenery the plant is checked against. DWSIM indexes the file in the background (its
        /// cache is made once for each file), answers at once and tells how it goes with
        /// <see cref="CloudStatus"/>. The flowsheet keeps the path of the file and never its points.
        /// </summary>
        public const string CloudImport = "cloud.import";

        /// <summary>{id}: takes a point cloud out of the flowsheet; its file and its cache stay.</summary>
        public const string CloudRemove = "cloud.remove";

        /// <summary>{id, hidden}: hides or shows a point cloud; the flowsheet keeps the choice.</summary>
        public const string CloudShow = "cloud.show";

        /// <summary>
        /// {state: importing, done or failed, message, progress}: how the indexing of a point cloud
        /// goes; progress (0 to 1) is there while it runs. The extraction (<see cref="CloudExtract"/>)
        /// tells of itself the same way, with the states extracting, extracted, failed and cancelled,
        /// and the deviation map (<see cref="CloudDeviation"/>) with comparing, compared and failed.
        /// </summary>
        public const string CloudStatus = "cloud.status";

        /// <summary>
        /// {origin, dir, width, widening, low, high, clip, ref}: the point of the clouds under a
        /// click, from the ray of the view (metres, in the frame of the plant, Z up). DWSIM looks
        /// in the cache at its full detail and answers with <see cref="CloudPicked"/>.
        /// </summary>
        public const string CloudPick = "cloud.pick";

        /// <summary>{ref, id, point}: the answer to <see cref="CloudPick"/>; the point is null when the click misses the clouds.</summary>
        public const string CloudPicked = "cloud.picked";

        /// <summary>
        /// {id, kind, point, ref}: fits a shape to the points round a point of a cloud; kind is
        /// cylinder (a pipe or a shell), line (a pipe followed through its bends), plane or
        /// sphere. The answer is <see cref="CloudFitted"/>.
        /// </summary>
        public const string CloudFit = "cloud.fit";

        /// <summary>{ref, ok, kind, ...}: the fitted shape (see PointCloud.CloudMeasure.Fit), or ok false with a message.</summary>
        public const string CloudFitted = "cloud.fitted";

        /// <summary>
        /// {fit, objectType, tag} or {fit, id}: makes a unit operation from a fitted cylinder or
        /// sphere, or gives an object of the flowsheet the place and the size of the fit. The
        /// answer is <see cref="CloudCreated"/>. One step of the window's undo.
        /// </summary>
        public const string CloudCreate = "cloud.create";

        /// <summary>{id, tag, created, text}: the object that took a fit.</summary>
        public const string CloudCreated = "cloud.created";

        /// <summary>
        /// {id, replace} or {cancel: true}: finds the plant in a point cloud without a click (the
        /// ground, walls and platforms, pipes joined into lines, shells, spheres and the bodies
        /// that are left) and hands the result to the review of the plant model, where the user
        /// accepts what each piece of equipment stands for. It runs in the background and tells
        /// how it goes with <see cref="CloudStatus"/> (state extracting, then extracted, failed or
        /// cancelled). The result takes the place of the flowsheet's plant model: when the
        /// flowsheet has one that did not come from a cloud, replace has to be true. The
        /// simulation is not changed. One step of the window's undo.
        /// </summary>
        public const string CloudExtract = "cloud.extract";

        /// <summary>
        /// {id, schedule}: asks what the extraction of a point cloud says to the simulation. The
        /// answer is <see cref="CloudBridged"/>. The simulation is not changed.
        /// </summary>
        public const string CloudBridge = "cloud.bridge";

        /// <summary>
        /// {id, lines, equipment, pipes}: the lines of the field, each with its hydraulic profile
        /// (length, rise, pipe, elbows, tees, notes), the Pipe Segment or the stream it would go to
        /// when the flowsheet joins the same two pieces of equipment, and what that Pipe Segment has
        /// now; the table "simulation and field" of each piece of equipment (rows with name, unit,
        /// simulation, field, writable, differs); and the Pipe Segments of the flowsheet.
        /// </summary>
        public const string CloudBridged = "cloud.bridged";

        /// <summary>
        /// {id, line, target, schedule, nominal, insulation, reversed, tees}: writes the profile of
        /// a line of the field to a Pipe Segment, or to a new one put in the place of a stream. The
        /// scan only gives the outside diameter, so the schedule comes from the user. The answer is
        /// <see cref="CloudApplied"/>. One step of the window's undo.
        /// </summary>
        public const string CloudLineApply = "cloud.line.apply";

        /// <summary>
        /// {id, object, accept}: writes to an object the field values of the quantities named in
        /// accept (diameter, length, orientation). The answer is <see cref="CloudApplied"/>. One
        /// step of the window's undo.
        /// </summary>
        public const string CloudAccept = "cloud.accept";

        /// <summary>{id, tag, created, text}: the object that took a profile or the sizes of the field.</summary>
        public const string CloudApplied = "cloud.applied";

        /// <summary>{id, off, rot}: moves and turns a point cloud in the plant (metres and degrees).</summary>
        public const string CloudPlace = "cloud.place";

        /// <summary>
        /// {id, box, name}: hides the points of a cloud inside a box of the plant (its two corners,
        /// six lengths in metres, Z up): what was demolished, or what is in the way. The flowsheet
        /// keeps the box with the cloud, and the clicks, the clash list and the deviation map
        /// leave those points out. One step of the window's undo.
        /// </summary>
        public const string CloudHide = "cloud.hide";

        /// <summary>{id, index}: shows the points of a hidden volume of a cloud again, or of all of them without index. One step of the window's undo.</summary>
        public const string CloudRestore = "cloud.restore";

        /// <summary>
        /// {id, tolerance, objects, ref}: looks for the objects of the flowsheet that have points of
        /// the clouds inside them. Without objects (names) the new ones are tested: the equipment
        /// the scan did not see, and the lines that start or end at one of them. A point counts when
        /// it lies deeper than the tolerance (metres) under the surface. The answer is
        /// <see cref="CloudClashes"/>. The simulation is not changed.
        /// </summary>
        public const string CloudClash = "cloud.clash";

        /// <summary>{ref, ok, tolerance, tested, text, items}: the clashes, each with id, tag, line, points, depth and at (the middle of its points, in the plant).</summary>
        public const string CloudClashes = "cloud.clashes";

        /// <summary>
        /// {id, range, against} or {id, clear: true}: writes the deviation map of a cloud, which is
        /// the distance of each point to the equipment and the lines of the flowsheet (against:
        /// flowsheet) or to the plant model (against: model), up to the range in metres; the window
        /// colours the cloud by it. It runs in the background and tells how it goes with
        /// <see cref="CloudStatus"/> (state comparing, then compared or failed).
        /// </summary>
        public const string CloudDeviation = "cloud.deviation";

        /// <summary>The command went through.</summary>
        public const string Ack = "ack";

        /// <summary>{message, for}: the command did not go through.</summary>
        public const string Error = "error";

        /// <summary>The other side is closing the connection.</summary>
        public const string Bye = "bye";

        public static JObject Message(string type) => new JObject { ["type"] = type };

        /// <summary>The message as one line of text, line feed included.</summary>
        public static string Encode(JObject message) => message.ToString(Formatting.None) + "\n";

        /// <summary>One line read back as a message; null when the line holds no message with a type.</summary>
        public static JObject Decode(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            try
            {
                var o = JToken.Parse(line) as JObject;
                return o != null && o["type"]?.Type == JTokenType.String ? o : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public static string TypeOf(JObject message) => (string)message?["type"] ?? "";
    }
}
