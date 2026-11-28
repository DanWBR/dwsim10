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
using System.Linq;
using System.Threading;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.Fluent
{
    /// <summary>
    /// The site around the plant: point objects (buildings, tanks, vehicles, trees...), lines
    /// (roads, fences, hedges) and areas (paving, gravel, woods), the terrain and the budget. The
    /// kinds are those of <see cref="Catalog"/>, and the user's own props are kinds too.
    /// </summary>
    public sealed class Plant3DSite
    {
        readonly Plant3D plant;

        internal Plant3DSite(Plant3D owner)
        {
            plant = owner;
        }

        internal bool IsSiteId(string id) => id != null && SiteLayout.IsSite(id);

        /// <summary>The kinds of the site: kind, name, category, shape (point, line or area), size and indicative cost.</summary>
        public JArray Catalog()
        {
            return SiteCatalog.ToJson(SiteLayout.LoadSite(plant.Flowsheet));
        }

        /// <summary>Places a point object (a building, a tank, a car, a tree...) and returns its id; lengths in metres.</summary>
        public string Add(string kind, double x, double y, int rotation = 0, double scale = 1.0, string variant = null, double z = 0)
        {
            var m = new JObject { ["kind"] = kind, ["x"] = Plant3D.Mm(x), ["y"] = Plant3D.Mm(y), ["z"] = Plant3D.Mm(z), ["rot"] = rotation, ["scale"] = scale };
            if (variant != null) m["variant"] = variant;
            return (string)plant.Send(SceneProtocol.SiteAdd, m)?["id"];
        }

        /// <summary>Draws a line object (a road, a fence, a hedge) through points given as x1, y1, x2, y2, ... in metres, and returns its id.</summary>
        public string AddLine(string kind, params double[] xy)
        {
            return AddShape(kind, xy, 2);
        }

        /// <summary>Paints an area object (paving, gravel, grass, woods, a parking lot) with corners given as x1, y1, x2, y2, ... in metres, and returns its id.</summary>
        public string AddArea(string kind, params double[] xy)
        {
            return AddShape(kind, xy, 3);
        }

        string AddShape(string kind, double[] xy, int least)
        {
            if (xy == null || xy.Length % 2 != 0 || xy.Length < 2 * least) throw new ArgumentException("give at least " + least + " points as x, y pairs");
            var pts = new JArray();
            for (var i = 0; i < xy.Length; i += 2) pts.Add(new JArray(Plant3D.Mm(xy[i]), Plant3D.Mm(xy[i + 1])));
            return (string)plant.Send(SceneProtocol.SiteAdd, new JObject { ["kind"] = kind, ["points"] = pts })?["id"];
        }

        /// <summary>Takes objects of the site away, by id.</summary>
        public Plant3DSite Remove(params string[] ids)
        {
            plant.Send(SceneProtocol.SiteRemove, new JObject { ["ids"] = new JArray(ids) });
            return this;
        }

        /// <summary>The bulldozer: takes away every object of the site that touches a rectangle, metres, and returns their ids. Equipment stays.</summary>
        public List<string> RemoveInside(double x0, double y0, double x1, double y1)
        {
            var a = plant.Send(SceneProtocol.SiteRemove, new JObject { ["rect"] = new JArray(Plant3D.Mm(x0), Plant3D.Mm(y0), Plant3D.Mm(x1), Plant3D.Mm(y1)) });
            return (a?["removed"] as JArray ?? new JArray()).Select(t => (string)t).ToList();
        }

        /// <summary>Moves or turns an object of the site, metres and degrees.</summary>
        public Plant3DSite Place(string id, double x, double y, double z = 0, int rotation = 0)
        {
            plant.Place(id, x, y, z, rotation);
            return this;
        }

        /// <summary>The objects of the site (kind, place in mm, turn, points, variant, scale).</summary>
        public List<SiteLayout.Building> Objects()
        {
            return SiteLayout.Load(plant.Flowsheet);
        }

        /// <summary>The indicative cost of the site (USD of 2026) by category, with the earthworks of the terrain.</summary>
        public JObject Budget()
        {
            return SiteCatalog.Budget(SiteLayout.Load(plant.Flowsheet), SiteLayout.LoadTerrain(plant.Flowsheet));
        }

        /// <summary>The terrain of the site, or null when the ground is flat.</summary>
        public SiteLayout.Terrain Terrain()
        {
            return SiteLayout.LoadTerrain(plant.Flowsheet);
        }

        /// <summary>Sets the terrain of the site (see <see cref="NewTerrain"/> to shape one).</summary>
        public Plant3DSite SetTerrain(SiteLayout.Terrain terrain)
        {
            plant.Send(SceneProtocol.Terrain, new JObject { ["terrain"] = terrain == null ? null : JObject.FromObject(terrain) });
            return this;
        }

        /// <summary>Makes the ground flat again.</summary>
        public Plant3DSite ClearTerrain()
        {
            return SetTerrain(null);
        }

        /// <summary>
        /// A flat terrain over a rectangle (its corner and size in metres, cells of 0.25 to 10 m) to
        /// shape with <see cref="Plant3DTerrain.Raise"/>, <see cref="Plant3DTerrain.Level"/> and
        /// <see cref="Plant3DTerrain.Water"/>, then <see cref="Plant3DTerrain.Apply"/>.
        /// </summary>
        public Plant3DTerrain NewTerrain(double x0, double y0, double width, double depth, double cell = 1.0)
        {
            return new Plant3DTerrain(this, x0, y0, width, depth, cell);
        }

        /// <summary>The current terrain to shape further, or null when the ground is flat.</summary>
        public Plant3DTerrain EditTerrain()
        {
            var t = Terrain();
            return t == null ? null : new Plant3DTerrain(this, t);
        }
    }

    /// <summary>A terrain being shaped: heights in metres on a grid, and cells under water.</summary>
    public sealed class Plant3DTerrain
    {
        readonly Plant3DSite site;
        readonly double x0, y0, cell;
        readonly int nx, ny;
        readonly double[] h;
        readonly byte[] water;

        internal Plant3DTerrain(Plant3DSite owner, double x0m, double y0m, double width, double depth, double cellm)
        {
            site = owner;
            x0 = x0m;
            y0 = y0m;
            cell = cellm;
            nx = Math.Max(2, (int)Math.Round(width / cellm) + 1);
            ny = Math.Max(2, (int)Math.Round(depth / cellm) + 1);
            if ((long)nx * ny > SiteLayout.MaxTerrainCells) throw new ArgumentException("the terrain is too large for cells of " + cellm + " m");
            h = new double[nx * ny];
            water = new byte[nx * ny];
        }

        internal Plant3DTerrain(Plant3DSite owner, SiteLayout.Terrain t)
        {
            site = owner;
            x0 = t.X0 / 1000.0;
            y0 = t.Y0 / 1000.0;
            cell = t.Cell / 1000.0;
            nx = t.Nx;
            ny = t.Ny;
            h = new double[nx * ny];
            var raw = Convert.FromBase64String(t.Heights);
            for (var i = 0; i < h.Length; i++) h[i] = BitConverter.ToInt16(raw, i * 2) / 100.0;
            water = t.Water != null ? Convert.FromBase64String(t.Water) : new byte[nx * ny];
        }

        /// <summary>The height of the ground at a cell nearest a place, metres.</summary>
        public double HeightAt(double x, double y)
        {
            var i = (int)Math.Round((x - x0) / cell);
            var j = (int)Math.Round((y - y0) / cell);
            if (i < 0 || j < 0 || i >= nx || j >= ny) return 0;
            return h[j * nx + i];
        }

        void Each(double x, double y, double radius, Action<int, double> act)
        {
            for (var j = 0; j < ny; j++)
                for (var i = 0; i < nx; i++)
                {
                    var px = x0 + i * cell;
                    var py = y0 + j * cell;
                    var d = Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                    if (d <= radius) act(j * nx + i, d / Math.Max(radius, 1e-9));
                }
        }

        /// <summary>Raises the ground round a place (a hill), metres; a negative height digs.</summary>
        public Plant3DTerrain Raise(double x, double y, double radius, double height)
        {
            Each(x, y, radius, (k, f) => h[k] += height * 0.5 * (1 + Math.Cos(Math.PI * f)));
            return this;
        }

        /// <summary>Lowers the ground round a place, metres.</summary>
        public Plant3DTerrain Lower(double x, double y, double radius, double depth)
        {
            return Raise(x, y, radius, -depth);
        }

        /// <summary>Levels the ground round a place at a height, metres.</summary>
        public Plant3DTerrain Level(double x, double y, double radius, double height = 0)
        {
            Each(x, y, radius, (k, f) => h[k] = height);
            return this;
        }

        /// <summary>Fills the cells round a place with water (a pond).</summary>
        public Plant3DTerrain Water(double x, double y, double radius)
        {
            Each(x, y, radius, (k, f) => water[k] = 1);
            return this;
        }

        /// <summary>The terrain as the flowsheet keeps it.</summary>
        public SiteLayout.Terrain ToTerrain()
        {
            var raw = new byte[2 * h.Length];
            for (var i = 0; i < h.Length; i++)
            {
                var cm = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(h[i] * 100.0)));
                var b = BitConverter.GetBytes(cm);
                raw[2 * i] = b[0];
                raw[2 * i + 1] = b[1];
            }
            return new SiteLayout.Terrain
            {
                X0 = Math.Round(x0 * 1000.0), Y0 = Math.Round(y0 * 1000.0), Cell = Math.Round(cell * 1000.0), Nx = nx, Ny = ny,
                Heights = Convert.ToBase64String(raw), Water = water.Any(w => w != 0) ? Convert.ToBase64String(water) : null
            };
        }

        /// <summary>Sets the terrain of the site to this one.</summary>
        public Plant3DSite Apply()
        {
            return site.SetTerrain(ToTerrain());
        }
    }

    /// <summary>The user's own 3D objects (bought trees, vehicles, buildings), kept in a library on this computer.</summary>
    public sealed class Plant3DProps
    {
        readonly Plant3D plant;

        internal Plant3DProps(Plant3D owner)
        {
            plant = owner;
        }

        /// <summary>The folder of the library (by default in the user's local application data).</summary>
        public string Folder
        {
            get { return PropLibrary.Root; }
            set
            {
                PropLibrary.Root = value;
                PropLibrary.Reload();
            }
        }

        /// <summary>
        /// Brings a 3D model file in (glTF, GLB, FBX, OBJ, STL, PLY, 3D DWF, IFC; STEP, IGES, Rhino and
        /// FreeCAD through SolidCraft) as a prop: name and category from the file name when not given,
        /// height in metres to scale it, cost in USD. Its kind places it on the site.
        /// </summary>
        public PropInfo Import(string path, string name = null, string category = null, double? cost = null, double? height = null)
        {
            return PropLibrary.Import(path, name, category, cost, height);
        }

        /// <summary>Changes a prop (the values given).</summary>
        public PropInfo Edit(string kindOrId, string name = null, string category = null, double? cost = null, double? height = null)
        {
            return PropLibrary.Edit(kindOrId, name, category, cost, height);
        }

        /// <summary>Takes a prop out of the library; the sites that use it draw a box in its place.</summary>
        public bool Remove(string kindOrId)
        {
            return PropLibrary.Remove(kindOrId);
        }

        public PropInfo Find(string kindOrId)
        {
            return PropLibrary.Find(kindOrId);
        }

        /// <summary>The props of the library.</summary>
        public List<PropInfo> All()
        {
            return PropLibrary.All();
        }
    }

    /// <summary>
    /// A 3D model of the plant (from a plant design program, an IFC or STEP file, or a scan) shown in
    /// the place of the equipment DWSIM draws. DWSIM cuts it into groups, proposes the flowsheet
    /// object each equipment group stands for, and the user confirms, assigns, merges and splits them.
    /// </summary>
    public sealed class Plant3DModel
    {
        readonly Plant3D plant;

        internal Plant3DModel(Plant3D owner)
        {
            plant = owner;
        }

        /// <summary>What the scene says of the model: name, file, groups of equipment proposed and chosen; null without a model.</summary>
        public JObject Info()
        {
            return SceneBuilder.PlantModelInfo(plant.Flowsheet);
        }

        /// <summary>Imports a model file and waits until DWSIM has read and matched it; returns its info.</summary>
        public JObject Import(string path, int timeoutSeconds = 900)
        {
            var status = Run(SceneProtocol.ModelImport, new JObject { ["path"] = path }, SceneProtocol.ModelStatus, timeoutSeconds,
                m => (string)m["state"] == "done" || (string)m["state"] == "failed");
            if (status != null && (string)status["state"] == "failed") throw new Plant3DException((string)status["message"] ?? "the plant model was not read");
            return Info();
        }

        /// <summary>Proposes again the flowsheet objects for the equipment groups (after the flowsheet changed).</summary>
        public Plant3DModel Suggest(int timeoutSeconds = 600)
        {
            Run(SceneProtocol.ModelSuggest, new JObject(), SceneProtocol.ModelStatus, timeoutSeconds,
                m => (string)m["state"] == "done" || (string)m["state"] == "failed");
            return this;
        }

        /// <summary>The groups of the model (id, name, tag, role, kind, islands, object, suggested, score, why) and the units of the flowsheet.</summary>
        public JObject Groups()
        {
            return Edit(SceneProtocol.ModelGroups, new JObject());
        }

        /// <summary>The group stands for a flowsheet object (by tag), or for none with null.</summary>
        public JObject Assign(string group, string tag)
        {
            return Edit(SceneProtocol.ModelAssign, new JObject { ["group"] = group, ["object"] = tag == null ? null : plant.IdOf(tag) });
        }

        /// <summary>Takes DWSIM's proposal for a group.</summary>
        public JObject Accept(string group)
        {
            return Edit(SceneProtocol.ModelAssign, new JObject { ["group"] = group, ["accept"] = true });
        }

        /// <summary>Sets the role of a group: equipment, piping, structure, scenery or hidden.</summary>
        public JObject Role(string group, string role)
        {
            return Edit(SceneProtocol.ModelRole, new JObject { ["group"] = group, ["role"] = role });
        }

        /// <summary>Makes several groups one.</summary>
        public JObject Merge(params string[] groups)
        {
            return Edit(SceneProtocol.ModelMerge, new JObject { ["groups"] = new JArray(groups) });
        }

        /// <summary>Makes some islands of a group a group of their own.</summary>
        public JObject Split(string group, params int[] islands)
        {
            return Edit(SceneProtocol.ModelSplit, new JObject { ["group"] = group, ["islands"] = new JArray(islands) });
        }

        /// <summary>Adds a flowsheet object for a group where it stands (by default of the group's kind); the group stands for it.</summary>
        public JObject Create(string group, string objectType = null)
        {
            var m = new JObject { ["group"] = group };
            if (objectType != null) m["objectType"] = objectType;
            return Edit(SceneProtocol.ModelCreate, m);
        }

        /// <summary>The flowsheet stops using its model (the file and its cache stay).</summary>
        public Plant3DModel Remove()
        {
            plant.Send(SceneProtocol.ModelRemove);
            return this;
        }

        JObject Edit(string type, JObject m)
        {
            return Run(type, m, SceneProtocol.ModelGroups, 600, x => true);
        }

        /// <summary>Sends a command that answers later, and waits for the message of the kind that tells how it went.</summary>
        JObject Run(string type, JObject m, string waitFor, int timeoutSeconds, Func<JObject, bool> final)
        {
            var link = plant.Link;
            JObject got = null, error = null;
            using (var done = new ManualResetEventSlim(false))
            {
                Action<JObject> seen = x =>
                {
                    var t = SceneProtocol.TypeOf(x);
                    if (t == SceneProtocol.Error && ((string)x["for"] == type || (string)x["for"] == null)) { error = x; done.Set(); }
                    else if (t == waitFor && final(x)) { got = x; done.Set(); }
                };
                link.MessageSent += seen;
                try
                {
                    m["type"] = type;
                    var answer = link.Handle(m);
                    if (answer != null && SceneProtocol.TypeOf(answer) == SceneProtocol.Error) throw new Plant3DException((string)answer["message"]);
                    if (!done.Wait(TimeSpan.FromSeconds(timeoutSeconds))) throw new Plant3DException(type + " did not finish within " + timeoutSeconds + " s");
                }
                finally { link.MessageSent -= seen; }
            }
            if (error != null) throw new Plant3DException((string)error["message"] ?? type + " failed");
            return got;
        }
    }

    /// <summary>
    /// The field operator of the 3D window: the valves, gauges and PPE areas that exist only in
    /// the field, the operations and readings of the field (which go to an operator training session
    /// when one runs), and the field station that lets a field operator connect over the network.
    /// </summary>
    public sealed class Plant3DField
    {
        readonly Plant3D plant;

        internal Plant3DField(Plant3D owner)
        {
            plant = owner;
        }

        IFlowsheet Fs => plant.Flowsheet;

        /// <summary>The valves, gauges and PPE areas that exist only in the field.</summary>
        public FieldItems Items()
        {
            return FieldOperations.Load(Fs);
        }

        Plant3DField Change(Action<FieldItems> act)
        {
            var items = FieldOperations.Load(Fs);
            act(items);
            FieldOperations.Save(Fs, items);
            return this;
        }

        static double[] PlaceOf(double? x, double? y)
        {
            return x.HasValue && y.HasValue ? new[] { Plant3D.Mm(x.Value), Plant3D.Mm(y.Value), 0.0 } : null;
        }

        /// <summary>
        /// Declares a valve that exists only in the field (a block valve, a drain, a vent) beside an
        /// object or at a place, metres, with its size, mm. <see cref="ValveEffect"/> says what it moves.
        /// </summary>
        public Plant3DField AddValve(string tag, string standsBy = null, double? x = null, double? y = null, double size = 50)
        {
            if (standsBy == null && !(x.HasValue && y.HasValue)) throw new ArgumentException("give the object the valve stands by, or its place");
            var at = standsBy == null ? null : plant.IdOf(standsBy);
            return Change(items =>
            {
                items.Valves.RemoveAll(v => v.Id == tag);
                items.Valves.Add(new FieldValve { Id = tag, Tag = tag, At = at, Place = PlaceOf(x, y), Size = size });
            });
        }

        /// <summary>What a field valve does: it moves a property of an object (SI) from its value closed to its value fully open.</summary>
        public Plant3DField ValveEffect(string valveTag, string objectTag, string property, double closed, double open)
        {
            var obj = plant.IdOf(objectTag);
            return Change(items =>
            {
                var v = items.Valves.FirstOrDefault(x => x.Id == valveTag || x.Tag == valveTag);
                if (v == null) throw new Plant3DException("there is no field valve '" + valveTag + "'");
                v.Effects.Add(new FieldEffect { Object = obj, Property = property, Closed = closed, Open = open });
            });
        }

        /// <summary>Declares a gauge that exists only in the field: it reads a property of an object on a dial in its units.</summary>
        public Plant3DField AddGauge(string tag, string objectTag, string property, string units, double min, double max, int divisions = 10, double? x = null, double? y = null)
        {
            var obj = plant.IdOf(objectTag);
            return Change(items =>
            {
                items.Gauges.RemoveAll(g => g.Id == tag);
                items.Gauges.Add(new FieldGauge { Id = tag, Tag = tag, Object = obj, At = obj, Property = property, Units = units, Min = min, Max = max, Divisions = divisions, Place = PlaceOf(x, y) });
            });
        }

        /// <summary>
        /// Declares a PPE area round an object: "h2s" (asks for a gas detector), "noise" (ear
        /// protection) or "other" (see <see cref="AreaNeeds"/>), with its radius, metres.
        /// </summary>
        public Plant3DField AddArea(string name, string kind, string around, double radius = 5)
        {
            var at = plant.IdOf(around);
            return Area(name, kind, at, null, radius);
        }

        /// <summary>Declares a PPE area round a place, metres (see <see cref="AddArea"/>).</summary>
        public Plant3DField AddAreaAt(string name, string kind, double x, double y, double radius = 5)
        {
            return Area(name, kind, null, PlaceOf(x, y), radius);
        }

        Plant3DField Area(string name, string kind, string at, double[] place, double radius)
        {
            return Change(items =>
            {
                var old = items.Areas.FirstOrDefault(a => a.Name == name);
                items.Areas.RemoveAll(a => a.Name == name);
                items.Areas.Add(new FieldArea
                {
                    Id = old != null ? old.Id : "AREA-" + Guid.NewGuid().ToString("N").Substring(0, 8), Name = name, Kind = kind, At = at, Place = place, Radius = radius,
                    Ppe = old != null ? old.Ppe : new List<string>()
                });
            });
        }

        /// <summary>The equipment an area asks for (h2s, ears, gloves...); without it, the area asks for what its kind needs.</summary>
        public Plant3DField AreaNeeds(string name, params string[] ppe)
        {
            return Change(items =>
            {
                var a = items.Areas.FirstOrDefault(x => x.Name == name || x.Id == name);
                if (a == null) throw new Plant3DException("there is no PPE area '" + name + "'");
                a.Ppe = (ppe ?? new string[0]).ToList();
            });
        }

        /// <summary>Takes a field valve, gauge or area away, by tag or name.</summary>
        public Plant3DField Remove(string tagOrName)
        {
            return Change(items =>
            {
                items.Valves.RemoveAll(v => v.Id == tagOrName || v.Tag == tagOrName);
                items.Gauges.RemoveAll(g => g.Id == tagOrName || g.Tag == tagOrName);
                items.Areas.RemoveAll(a => a.Id == tagOrName || a.Name == tagOrName);
            });
        }

        string FieldValveId(string tag)
        {
            var v = Items().Valves.FirstOrDefault(x => x.Id == tag || x.Tag == tag);
            return v?.Id;
        }

        /// <summary>
        /// Turns a valve in the field to an opening, %: a valve of the flowsheet without a controller,
        /// the hand bypass of a control valve, or a field valve. With a training session it goes to its journal.
        /// </summary>
        public Plant3DField Operate(string tag, double opening, string who = "field")
        {
            string id, kind;
            var fv = FieldValveId(tag);
            if (fv != null)
            {
                id = fv;
                kind = FieldOperations.Field;
            }
            else
            {
                id = plant.IdOf(tag);
                kind = Instruments.ControlledValves(Fs).ContainsKey(id) ? FieldOperations.Bypass : FieldOperations.Valve;
            }
            var problem = FieldOperations.Operate(Fs, id, kind, opening, who);
            if (problem != null) throw new Plant3DException(problem);
            return this;
        }

        /// <summary>The readings of the field: valves, bypasses, field valves and gauges (in the units of their dials).</summary>
        public JObject Readings()
        {
            return FieldOperations.Readings(Fs);
        }

        /// <summary>What a gauge (a local indicator of the flowsheet or a field gauge) shows now, in the units of its dial.</summary>
        public double GaugeValue(string tag)
        {
            var g = Items().Gauges.FirstOrDefault(x => x.Id == tag || x.Tag == tag);
            return FieldOperations.GaugeValue(Fs, g != null ? g.Id : plant.IdOf(tag));
        }

        /// <summary>Writes down what a dial shows; with a training session it goes to the journal next to what the dial showed.</summary>
        public Plant3DField Read(string gaugeTag, double value, string who = "field")
        {
            var g = Items().Gauges.FirstOrDefault(x => x.Id == gaugeTag || x.Tag == gaugeTag);
            var problem = FieldOperations.Report(Fs, g != null ? g.Id : plant.IdOf(gaugeTag), value, who);
            if (problem != null) throw new Plant3DException(problem);
            return this;
        }

        /// <summary>A radio message of the field operator to the board.</summary>
        public Plant3DField Radio(string text, string who = "field")
        {
            var problem = FieldOperations.Radio(Fs, text, who);
            if (problem != null) throw new Plant3DException(problem);
            return this;
        }

        /// <summary>The protective equipment the field operator takes: helmet, glasses, vest, gloves, h2s, ears.</summary>
        public Plant3DField Ppe(string who, params string[] items)
        {
            FieldOperations.Ppe(Fs, items, who);
            return this;
        }

        /// <summary>Where the field operator stands, metres; the training session judges arrivals and PPE areas by it.</summary>
        public Plant3DField Position(double x, double y, string who = "field")
        {
            plant.Send(SceneProtocol.FieldPosition, new JObject { ["x"] = Plant3D.Mm(x), ["y"] = Plant3D.Mm(y), ["z"] = 0, ["who"] = who });
            return this;
        }

        /// <summary>The field operator bumps into a piece of equipment; returns the hot surface warning, or null.</summary>
        public string Touch(string tag, string who = "field")
        {
            return FieldOperations.Touch(Fs, plant.IdOf(tag), who);
        }

        /// <summary>The temperature of the hottest stream at an object, C.</summary>
        public double SurfaceTemperature(string tag)
        {
            return FieldOperations.SurfaceTemperature(Fs, plant.IdOf(tag));
        }

        /// <summary>
        /// Starts the field station: the 3D window of a field operator on another computer connects
        /// to this simulation at the port with the password (4 characters or more). Returns its state:
        /// running, port, addresses, connected, name.
        /// </summary>
        public JObject StartStation(string password, int port = FieldStationHost.DefaultPort)
        {
            if (string.IsNullOrWhiteSpace(password) || password.Length < 4) throw new ArgumentException("the password needs 4 characters or more");
            FieldStationHost.Start(Fs, port, password);
            return FieldStationHost.Status(Fs);
        }

        public Plant3DField StopStation()
        {
            FieldStationHost.Stop(Fs);
            return this;
        }

        /// <summary>The state of the field station: running, port, addresses, connected, name.</summary>
        public JObject StationStatus()
        {
            return FieldStationHost.Status(Fs);
        }

        /// <summary>Sends a radio message of the board to the connected field operator.</summary>
        public Plant3DField RadioToField(string text, string who = "Board")
        {
            var send = DWSIM.GlobalSettings.Settings.FieldRadioToField;
            if (send != null) send(Fs, text, who);
            return this;
        }
    }
}
