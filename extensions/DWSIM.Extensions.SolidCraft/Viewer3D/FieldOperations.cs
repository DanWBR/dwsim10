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
using System.Globalization;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using ObjectType = DWSIM.Interfaces.Enums.GraphicObjects.ObjectType;
using DWSIM.SharedClasses.SystemsOfUnits;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>What a valve that exists only in the field does to the process at one end of its travel.</summary>
    public class FieldEffect
    {
        /// <summary>The flowsheet object and the property (or dynamic property) the valve moves.</summary>
        [JsonProperty("object")] public string Object;
        [JsonProperty("property")] public string Property;
        /// <summary>The value with the valve closed and fully open, SI; in between it goes in a straight line with the opening.</summary>
        [JsonProperty("closed")] public double Closed;
        [JsonProperty("open")] public double Open;
    }

    /// <summary>
    /// A valve the flowsheet does not have (a block valve, a drain, a vent): the field operator turns
    /// it, and its effects write the properties of the objects it acts on.
    /// </summary>
    public class FieldValve
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("tag")] public string Tag;
        /// <summary>The flowsheet object it stands by (a stream, a vessel), where the window puts it when it does not have a place.</summary>
        [JsonProperty("at", NullValueHandling = NullValueHandling.Ignore)] public string At;
        /// <summary>Its place in the plant, mm (x, y, z), or null.</summary>
        [JsonProperty("place", NullValueHandling = NullValueHandling.Ignore)] public double[] Place;
        /// <summary>The nominal size, mm: a larger valve takes longer to turn.</summary>
        [JsonProperty("size")] public double Size = 50;
        /// <summary>How far it is open, %.</summary>
        [JsonProperty("opening")] public double Opening;
        [JsonProperty("effects")] public List<FieldEffect> Effects = new List<FieldEffect>();
    }

    /// <summary>A local indicator that exists only in the field: it reads a property of a flowsheet object on a dial.</summary>
    public class FieldGauge
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("tag")] public string Tag;
        [JsonProperty("object")] public string Object;
        [JsonProperty("property")] public string Property;
        /// <summary>The units of the dial, and its range.</summary>
        [JsonProperty("units")] public string Units;
        [JsonProperty("min")] public double Min;
        [JsonProperty("max")] public double Max = 100;
        /// <summary>The major divisions of the scale.</summary>
        [JsonProperty("divisions")] public int Divisions = 10;
        [JsonProperty("at", NullValueHandling = NullValueHandling.Ignore)] public string At;
        [JsonProperty("place", NullValueHandling = NullValueHandling.Ignore)] public double[] Place;
    }

    /// <summary>
    /// An area of the plant where the field operator needs more protective equipment: an H2S area
    /// (a gas detector), a noisy area (ear protection), or any other with its list.
    /// </summary>
    public class FieldArea
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        /// <summary>"h2s", "noise" or "other".</summary>
        [JsonProperty("kind")] public string Kind = "other";
        /// <summary>The object it surrounds, or its centre in the plant, mm.</summary>
        [JsonProperty("at", NullValueHandling = NullValueHandling.Ignore)] public string At;
        [JsonProperty("place", NullValueHandling = NullValueHandling.Ignore)] public double[] Place;
        /// <summary>Its radius, m.</summary>
        [JsonProperty("radius")] public double Radius = 5;
        /// <summary>The equipment it asks for beyond the basic one (helmet, glasses, vest and gloves): "h2s", "ears"...</summary>
        [JsonProperty("ppe")] public List<string> Ppe = new List<string>();

        /// <summary>What the area asks for: its list, or what its kind needs.</summary>
        public List<string> Needs()
        {
            var list = (Ppe ?? new List<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().ToLowerInvariant()).ToList();
            if (list.Count == 0 && Kind == "h2s") list.Add("h2s");
            if (list.Count == 0 && Kind == "noise") list.Add("ears");
            return list;
        }
    }

    /// <summary>The valves and indicators of a flowsheet that exist only in the field, and its PPE areas.</summary>
    public class FieldItems
    {
        [JsonProperty("v")] public int Version = 1;
        [JsonProperty("valves")] public List<FieldValve> Valves = new List<FieldValve>();
        [JsonProperty("gauges")] public List<FieldGauge> Gauges = new List<FieldGauge>();
        [JsonProperty("areas")] public List<FieldArea> Areas = new List<FieldArea>();
    }

    /// <summary>
    /// What the field operator of the 3D window does and sees: turns the valves the flowsheet has
    /// without a controller, the hand bypass of a control valve, and the valves that exist only in the
    /// field; reads the local indicators of the flowsheet (analog and level gauges) and those that
    /// exist only in the field. When an operator training session runs on the flowsheet, an operation
    /// goes to it through GlobalSettings.Settings.FieldOperationHandler, so that it lands
    /// in its journal; otherwise DWSIM writes it into the flowsheet itself.
    /// </summary>
    public static class FieldOperations
    {
        public const string Key = "Plant3DField";
        public const string Valve = "valve", Bypass = "bypass", Field = "field", Reading = "read", Talk = "radio", Where = "position";
        /// <summary>How far around the field operator the objects are listed with their distance, m.</summary>
        public const double NearRange = 60;
        public const string Protect = "ppe", Bump = "touch";
        /// <summary>Above this surface temperature, C, a piece of equipment burns a bare hand.</summary>
        public const double HotSurface = 60;
        /// <summary>The dynamic property of a control valve that holds the opening of its hand bypass, % (as the Operator Training extension has it).</summary>
        public const string BypassOpening = "Bypass Opening";

        static IDictionary<string, object> Props(IFlowsheet fs) => fs?.ExtraProperties as IDictionary<string, object>;

        /// <summary>The keys of the doors of the control rooms and of the walks measured in the field.</summary>
        public const string DoorsKey = "Plant3DDoors", WalksKey = "Plant3DWalks";

        /// <summary>A walk of the field operator from the control-room door to an item: when, who, how long (s) and how far (m).</summary>
        public sealed class WalkRecord
        {
            public string Item = "";
            public double Seconds;
            public double Meters;
            public string Who = "";
            public DateTime When = DateTime.Now;
        }

        /// <summary>The doors of the control rooms the 3D window last reported, mm in the plant's frame (empty when it never did).</summary>
        public static List<double[]> Doors(IFlowsheet fs)
        {
            var props = Props(fs);
            object value;
            if (props == null || !props.TryGetValue(DoorsKey, out value) || value == null) return new List<double[]>();
            try { return JsonConvert.DeserializeObject<List<double[]>>(value.ToString()) ?? new List<double[]>(); }
            catch (Exception) { return new List<double[]>(); }
        }

        /// <summary>Keeps the doors the window reports (only when they changed, so the file is not marked for nothing).</summary>
        public static void SaveDoors(IFlowsheet fs, List<double[]> doors)
        {
            var props = Props(fs);
            if (props == null) return;
            var text = JsonConvert.SerializeObject((doors ?? new List<double[]>()).Select(d => d.Select(v => Math.Round(v)).ToArray()).ToList());
            object old;
            if (props.TryGetValue(DoorsKey, out old) && old?.ToString() == text) return;
            if (doors == null || doors.Count == 0) props.Remove(DoorsKey);
            else props[DoorsKey] = text;
        }

        /// <summary>The walks measured in the field, newest first.</summary>
        public static List<WalkRecord> Walks(IFlowsheet fs)
        {
            var props = Props(fs);
            object value;
            if (props == null || !props.TryGetValue(WalksKey, out value) || value == null) return new List<WalkRecord>();
            try { return (JsonConvert.DeserializeObject<List<WalkRecord>>(value.ToString()) ?? new List<WalkRecord>()).OrderByDescending(w => w.When).ToList(); }
            catch (Exception) { return new List<WalkRecord>(); }
        }

        /// <summary>Records a walk from the control-room door to an item (the last 20 per item are kept).</summary>
        public static void RecordWalk(IFlowsheet fs, string item, double seconds, double meters, string who)
        {
            var props = Props(fs);
            if (props == null || string.IsNullOrEmpty(item) || !(seconds > 0)) return;
            var list = Walks(fs);
            list.Insert(0, new WalkRecord { Item = item, Seconds = Math.Round(seconds, 1), Meters = Math.Round(meters, 1), Who = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim() });
            list = list.GroupBy(w => w.Item).SelectMany(g => g.OrderByDescending(w => w.When).Take(20)).ToList();
            props[WalksKey] = JsonConvert.SerializeObject(list);
        }

        /// <summary>The field items of the flowsheet; an empty set when it has none or its text does not read.</summary>
        public static FieldItems Load(IFlowsheet fs)
        {
            var props = Props(fs);
            object value;
            if (props == null || !props.TryGetValue(Key, out value) || value == null) return new FieldItems();
            try
            {
                var f = JsonConvert.DeserializeObject<FieldItems>(value.ToString()) ?? new FieldItems();
                if (f.Valves == null) f.Valves = new List<FieldValve>();
                if (f.Gauges == null) f.Gauges = new List<FieldGauge>();
                if (f.Areas == null) f.Areas = new List<FieldArea>();
                f.Areas.RemoveAll(a => a?.Id == null);
                f.Valves.RemoveAll(v => v?.Id == null);
                f.Gauges.RemoveAll(g => g?.Id == null);
                foreach (var v in f.Valves) if (v.Effects == null) v.Effects = new List<FieldEffect>();
                return f;
            }
            catch (Exception) { return new FieldItems(); }
        }

        /// <summary>Keeps the field items, or takes the key away when there are none.</summary>
        public static void Save(IFlowsheet fs, FieldItems items)
        {
            var props = Props(fs);
            if (props == null) return;
            if (items == null || items.Valves.Count == 0 && items.Gauges.Count == 0 && (items.Areas == null || items.Areas.Count == 0)) props.Remove(Key);
            else props[Key] = JsonConvert.SerializeObject(items);
        }

        static string TagOf(ISimulationObject o) => o?.GraphicObject?.Tag ?? o?.Name;

        static string Fmt(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

        static bool IsValve(ISimulationObject o) => o?.GraphicObject != null && o.GraphicObject.ObjectType == ObjectType.Valve;

        /// <summary>
        /// Turns a valve in the field to an opening, %: a valve of the flowsheet without a controller
        /// ("valve"), the hand bypass of a control valve ("bypass"), or a valve that exists only in
        /// the field ("field", by its id). Returns what is wrong, or null when it is done.
        /// </summary>
        public static string Operate(IFlowsheet fs, string id, string kind, double opening, string who)
        {
            if (double.IsNaN(opening) || opening < 0 || opening > 100) return "an opening must lie between 0 and 100 %";
            who = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim();
            var cmd = new JObject { ["kind"] = kind, ["target"] = id, ["value"] = opening, ["who"] = who };
            ISimulationObject named;
            if (id != null && fs.SimulationObjects.TryGetValue(id, out named)) cmd["tag"] = TagOf(named);
            var writes = new List<FieldEffect>();
            FieldItems items = null;
            FieldValve fv = null;
            switch (kind)
            {
                case Valve:
                case Bypass:
                    {
                        ISimulationObject obj;
                        if (id == null || !fs.SimulationObjects.TryGetValue(id, out obj) || !IsValve(obj)) return "there is no valve '" + id + "'";
                        var controlled = Instruments.ControlledValves(fs).ContainsKey(id);
                        if (kind == Valve && controlled) return TagOf(obj) + " is moved by its controller; in the field, open its bypass";
                        if (kind == Bypass && !controlled) return TagOf(obj) + " does not have a controller, so it does not have a bypass; turn the valve itself";
                        cmd["text"] = kind == Valve ? TagOf(obj) + " opening -> " + Fmt(opening) + " % (field)" : TagOf(obj) + " bypass (field) -> " + Fmt(opening) + " %";
                        break;
                    }
                case Field:
                    {
                        items = Load(fs);
                        fv = items.Valves.FirstOrDefault(v => v.Id == id);
                        if (fv == null) return "there is no field valve '" + id + "'";
                        foreach (var e in fv.Effects)
                        {
                            if (e?.Object == null || !fs.SimulationObjects.ContainsKey(e.Object)) return "the field valve " + (fv.Tag ?? fv.Id) + " acts on '" + e?.Object + "', which the flowsheet does not have";
                            writes.Add(new FieldEffect { Object = e.Object, Property = e.Property, Closed = e.Closed + (e.Open - e.Closed) * opening / 100.0 });
                        }
                        cmd["writes"] = new JArray(writes.Select(w => new JObject { ["object"] = w.Object, ["property"] = w.Property, ["value"] = w.Closed }));
                        cmd["text"] = (fv.Tag ?? fv.Id) + " opening -> " + Fmt(opening) + " % (field)";
                        cmd["tag"] = fv.Tag ?? fv.Id;
                        break;
                    }
                default:
                    return "unknown field operation '" + kind + "'";
            }

            var handler = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            var taken = false;
            if (handler != null)
            {
                try { taken = handler(fs, cmd.ToString(Formatting.None)); }
                catch (Exception ex) { return "the training session did not take the operation: " + ex.Message; }
            }
            if (!taken)
            {
                if (kind == Field) foreach (var w in writes) Write(fs.SimulationObjects[w.Object], w.Property, w.Closed);
                else
                {
                    var obj = fs.SimulationObjects[id];
                    if (kind == Valve)
                    {
                        Write(obj, "OpeningPct", opening);
                        SetDynamic(obj, "Opening Setpoint", opening);
                    }
                    else SetDynamic(obj, BypassOpening, opening);
                }
            }
            if (fv != null)
            {
                fv.Opening = opening;
                Save(fs, items);
            }
            return null;
        }

        /// <summary>
        /// The field operator wrote down what a dial shows (in the units of the dial): the training
        /// session puts it in its journal with what the dial really showed, for the instructor and the
        /// exercise to judge. Returns what is wrong, or null when it is done.
        /// </summary>
        public static string Report(IFlowsheet fs, string id, double value, string who)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "a reading must be a number";
            who = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim();
            string tag, units;
            double min, max;
            int divisions;
            if (!Gauge(fs, id, out tag, out units, out min, out max, out divisions)) return "there is no gauge '" + id + "'";
            var shown = GaugeValue(fs, id);
            var text = tag + " read " + Num(value) + (string.IsNullOrEmpty(units) ? "" : " " + units) + " (field"
                + (double.IsNaN(shown) ? ")" : "; the dial showed " + Num(shown) + ")");
            var cmd = new JObject
            {
                ["kind"] = Reading, ["target"] = id, ["tag"] = tag, ["value"] = value, ["units"] = units, ["min"] = min, ["max"] = max,
                ["divisions"] = divisions, ["who"] = who, ["text"] = text
            };
            if (!double.IsNaN(shown)) cmd["actual"] = shown;
            var handler = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            if (handler != null)
            {
                try { handler(fs, cmd.ToString(Formatting.None)); }
                catch (Exception ex) { return "the training session did not take the reading: " + ex.Message; }
            }
            return null;
        }

        /// <summary>A radio message of the field operator to the board, for the training session's journal.</summary>
        public static string Radio(IFlowsheet fs, string text, string who)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return "a radio message needs some text";
            if (text.Length > 500) text = text.Substring(0, 500);
            who = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim();
            var cmd = new JObject { ["kind"] = Talk, ["text"] = text, ["who"] = who };
            var handler = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            if (handler == null) return null;
            try { handler(fs, cmd.ToString(Formatting.None)); }
            catch (Exception ex) { return "the training session did not take the message: " + ex.Message; }
            return null;
        }

        /// <summary>
        /// Where the field operator stands (mm, DWSIM's frame), with the objects of the scene and the
        /// field items within <see cref="NearRange"/> by their horizontal distance, m: the training
        /// session judges an arrival at a place by it.
        /// </summary>
        public static void Position(IFlowsheet fs, double x, double y, double z, string who, JArray items)
        {
            var handler = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            if (handler == null) return;
            var near = new JObject();
            Action<string, double, double> consider = (id, ox, oy) =>
            {
                if (string.IsNullOrEmpty(id)) return;
                var d = Math.Sqrt((ox - x) * (ox - x) + (oy - y) * (oy - y)) / 1000.0;
                if (d > NearRange) return;
                var known = near[id];
                if (known == null || (double)known > d) near[id] = Math.Round(d, 2);
            };
            foreach (var it in (items ?? new JArray()).OfType<JObject>())
            {
                var id = (string)it["id"];
                var o = it["o"] as JArray;
                if (id == null || id.StartsWith("site:", StringComparison.Ordinal) || o == null || o.Count < 2) continue;
                consider(id, (double)o[0], (double)o[1]);
            }
            var field = Load(fs);
            foreach (var v in field.Valves.Where(v => v.Place != null && v.Place.Length >= 2)) consider(v.Id, v.Place[0], v.Place[1]);
            foreach (var g in field.Gauges.Where(g => g.Place != null && g.Place.Length >= 2)) consider(g.Id, g.Place[0], g.Place[1]);
            // the PPE areas the operator stands in
            var inside = new JArray();
            foreach (var a in field.Areas)
            {
                double ax, ay;
                if (a.Place != null && a.Place.Length >= 2) { ax = a.Place[0]; ay = a.Place[1]; }
                else
                {
                    var item = (items ?? new JArray()).OfType<JObject>().FirstOrDefault(i => (string)i["id"] == a.At);
                    var io = item?["o"] as JArray;
                    if (io == null || io.Count < 2) continue;
                    ax = (double)io[0];
                    ay = (double)io[1];
                }
                var d = Math.Sqrt((ax - x) * (ax - x) + (ay - y) * (ay - y)) / 1000.0;
                if (d <= a.Radius) inside.Add(new JObject { ["id"] = a.Id, ["name"] = a.Name ?? a.Id, ["ppe"] = new JArray(a.Needs()) });
            }
            var cmd = new JObject
            {
                ["kind"] = Where, ["x"] = Math.Round(x), ["y"] = Math.Round(y), ["z"] = Math.Round(z),
                ["who"] = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim(), ["near"] = near, ["areas"] = inside
            };
            try { handler(fs, cmd.ToString(Formatting.None)); }
            catch (Exception) { }
        }

        /// <summary>The protective equipment the field operator took from the control room, for the training session.</summary>
        public static void Ppe(IFlowsheet fs, IList<string> items, string who)
        {
            var handler = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            if (handler == null) return;
            var list = (items ?? new List<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim().ToLowerInvariant()).Distinct().ToList();
            var cmd = new JObject { ["kind"] = Protect, ["items"] = new JArray(list), ["who"] = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim() };
            try { handler(fs, cmd.ToString(Formatting.None)); }
            catch (Exception) { }
        }

        /// <summary>
        /// The hottest stream at an object, C: the object itself when it is a stream, otherwise the
        /// material streams on its ports. NaN when it does not have one.
        /// </summary>
        public static double SurfaceTemperature(IFlowsheet fs, string id)
        {
            ISimulationObject obj;
            if (id == null || !fs.SimulationObjects.TryGetValue(id, out obj)) return double.NaN;
            var hottest = double.NaN;
            Action<object> consider = o =>
            {
                var ms = o as IMaterialStream;
                if (ms == null) return;
                var t = ms.GetTemperature() - 273.15;
                if (!double.IsNaN(t) && !double.IsInfinity(t) && (double.IsNaN(hottest) || t > hottest)) hottest = t;
            };
            consider(obj);
            var go = obj.GraphicObject;
            if (go != null)
            {
                foreach (var c in go.InputConnectors.Where(c => c.IsAttached && c.AttachedConnector != null)) consider(c.AttachedConnector.AttachedFrom?.Owner);
                foreach (var c in go.OutputConnectors.Where(c => c.IsAttached && c.AttachedConnector != null)) consider(c.AttachedConnector.AttachedTo?.Owner);
            }
            return hottest;
        }

        /// <summary>
        /// The field operator bumped into an object: the training session hears it with the surface
        /// temperature, and the operator gets a warning when it is hot. Returns the warning, or null.
        /// </summary>
        public static string Touch(IFlowsheet fs, string id, string who)
        {
            ISimulationObject obj;
            if (id == null || !fs.SimulationObjects.TryGetValue(id, out obj)) return null;
            var t = SurfaceTemperature(fs, id);
            var handler = DWSIM.GlobalSettings.Settings.FieldOperationHandler;
            if (handler != null)
            {
                var cmd = new JObject { ["kind"] = Bump, ["target"] = id, ["tag"] = TagOf(obj), ["who"] = string.IsNullOrWhiteSpace(who) ? "field" : who.Trim() };
                if (!double.IsNaN(t)) cmd["temperature"] = Math.Round(t, 1);
                try { handler(fs, cmd.ToString(Formatting.None)); }
                catch (Exception) { }
            }
            return !double.IsNaN(t) && t > HotSurface ? TagOf(obj) + " is hot (" + Math.Round(t) + " C): keep your hands off without gloves" : null;
        }

        static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>A gauge of the flowsheet (an indicator) or of the field, with the tag, units and scale of its dial.</summary>
        static bool Gauge(IFlowsheet fs, string id, out string tag, out string units, out double min, out double max, out int divisions)
        {
            tag = units = null;
            min = 0; max = 100; divisions = 10;
            ISimulationObject obj;
            if (id != null && fs.SimulationObjects.TryGetValue(id, out obj) && obj is IIndicator g)
            {
                tag = TagOf(obj);
                units = g.SelectedPropertyUnits;
                min = g.MinimumValue;
                max = g.MaximumValue;
                return true;
            }
            var fg = Load(fs).Gauges.FirstOrDefault(x => x.Id == id);
            if (fg == null) return false;
            tag = fg.Tag ?? fg.Id;
            units = fg.Units;
            min = fg.Min;
            max = fg.Max;
            divisions = fg.Divisions;
            return true;
        }

        /// <summary>What a gauge shows now, in the units of its dial (NaN when it does not read).</summary>
        public static double GaugeValue(IFlowsheet fs, string id)
        {
            var v = Readings(fs)["gauges"]?[id];
            return v == null ? double.NaN : (double)v;
        }

        /// <summary>Writes a property of an object, SI: one of its properties, a public member, or a dynamic property.</summary>
        public static void Write(ISimulationObject obj, string property, double value)
        {
            if (obj.GetProperties(PropertyType.ALL).Contains(property))
            {
                obj.SetPropertyValue(property, value);
                return;
            }
            var member = obj.GetType().GetProperty(property);
            if (member != null && member.CanWrite && member.PropertyType == typeof(double))
            {
                member.SetValue(obj, value);
                return;
            }
            SetDynamic(obj, property, value);
        }

        /// <summary>Sets a dynamic property, adding it when the object does not have it yet.</summary>
        static void SetDynamic(ISimulationObject obj, string property, double value) => obj.AddDynamicProperty(property, value);

        static double Number(object o)
        {
            try { return o == null ? double.NaN : Convert.ToDouble(o, CultureInfo.InvariantCulture); }
            catch (Exception) { return double.NaN; }
        }

        /// <summary>A property of an object as a number, SI: one of its properties, or a dynamic property.</summary>
        public static double Read(ISimulationObject obj, string property)
        {
            if (obj == null || property == null) return double.NaN;
            try
            {
                if (obj.GetProperties(PropertyType.ALL).Contains(property)) return Number(obj.GetPropertyValue(property));
            }
            catch (Exception) { }
            try { return Number(obj.GetDynamicProperty(property)); }
            catch (Exception) { return double.NaN; }
        }

        /// <summary>
        /// What the window needs to draw the field: the valves of the flowsheet (manual, or a control
        /// valve with its bypass), the valves and indicators that exist only in the field, and the
        /// local indicators of the flowsheet (analog, level and digital), with their scales.
        /// </summary>
        public static JObject SceneInfo(IFlowsheet fs)
        {
            var controlled = Instruments.ControlledValves(fs);
            var valves = new JArray();
            var gauges = new JArray();
            foreach (var obj in fs.SimulationObjects.Values)
            {
                if (IsValve(obj))
                    valves.Add(new JObject { ["id"] = obj.Name, ["tag"] = TagOf(obj), ["kind"] = controlled.ContainsKey(obj.Name) ? "control" : "manual" });
                else if (obj is IIndicator g && obj.GraphicObject != null && !string.IsNullOrEmpty(g.SelectedObjectID))
                {
                    var t = obj.GraphicObject.ObjectType;
                    var kind = t == ObjectType.LevelGauge ? "level" : t == ObjectType.DigitalGauge ? "digital" : "analog";
                    gauges.Add(new JObject
                    {
                        ["id"] = obj.Name, ["tag"] = TagOf(obj), ["kind"] = kind, ["at"] = g.SelectedObjectID,
                        ["units"] = g.SelectedPropertyUnits, ["min"] = g.MinimumValue, ["max"] = g.MaximumValue, ["divisions"] = 10
                    });
                }
            }
            var items = Load(fs);
            foreach (var fg in items.Gauges)
            {
                var o = new JObject
                {
                    ["id"] = fg.Id, ["tag"] = fg.Tag ?? fg.Id, ["kind"] = "field", ["at"] = fg.At ?? fg.Object,
                    ["units"] = fg.Units, ["min"] = fg.Min, ["max"] = fg.Max, ["divisions"] = fg.Divisions
                };
                if (fg.Place != null) o["place"] = new JArray(fg.Place);
                gauges.Add(o);
            }
            var fieldValves = new JArray(items.Valves.Select(v =>
            {
                var o = new JObject { ["id"] = v.Id, ["tag"] = v.Tag ?? v.Id, ["at"] = v.At, ["size"] = v.Size, ["opening"] = v.Opening };
                if (v.Place != null) o["place"] = new JArray(v.Place);
                return o;
            }));
            var areas = new JArray(items.Areas.Select(a =>
            {
                var o = new JObject { ["id"] = a.Id, ["name"] = a.Name ?? a.Id, ["kind"] = a.Kind ?? "other", ["at"] = a.At, ["radius"] = a.Radius, ["ppe"] = new JArray(a.Needs()) };
                if (a.Place != null) o["place"] = new JArray(a.Place);
                return o;
            }));
            return new JObject { ["valves"] = valves, ["fieldValves"] = fieldValves, ["gauges"] = gauges, ["areas"] = areas };
        }

        /// <summary>
        /// The readings of the field, as numbers: each valve's opening (and a control valve's bypass),
        /// each field valve's opening, and each indicator's value in the units of its dial, computed
        /// here (the drawing of the flowsheet is what sets a gauge's current value otherwise).
        /// </summary>
        public static JObject Readings(IFlowsheet fs)
        {
            var valves = new JObject();
            var bypass = new JObject();
            var gauges = new JObject();
            var controlled = Instruments.ControlledValves(fs);
            foreach (var obj in fs.SimulationObjects.Values)
            {
                try
                {
                    if (IsValve(obj))
                    {
                        valves[obj.Name] = Math.Round(Number(obj.GetType().GetProperty("OpeningPct")?.GetValue(obj)), 2);
                        if (controlled.ContainsKey(obj.Name))
                        {
                            var b = Number(obj.GetDynamicProperty(BypassOpening));
                            bypass[obj.Name] = double.IsNaN(b) ? 0.0 : Math.Round(b, 2);
                        }
                    }
                    else if (obj is IIndicator g && !string.IsNullOrEmpty(g.SelectedObjectID))
                    {
                        ISimulationObject target;
                        if (!fs.SimulationObjects.TryGetValue(g.SelectedObjectID, out target)) continue;
                        var si = Read(target, g.SelectedProperty);
                        if (!double.IsNaN(si)) gauges[obj.Name] = Converter.ConvertFromSI(g.SelectedPropertyUnits, si);
                    }
                }
                catch (Exception) { }
            }
            var items = Load(fs);
            foreach (var fg in items.Gauges)
            {
                ISimulationObject target;
                if (fg.Object == null || !fs.SimulationObjects.TryGetValue(fg.Object, out target)) continue;
                try
                {
                    var si = Read(target, fg.Property);
                    if (!double.IsNaN(si)) gauges[fg.Id] = string.IsNullOrEmpty(fg.Units) ? si : Converter.ConvertFromSI(fg.Units, si);
                }
                catch (Exception) { }
            }
            var fieldValves = new JObject();
            foreach (var v in items.Valves) fieldValves[v.Id] = v.Opening;
            return new JObject { ["valves"] = valves, ["bypass"] = bypass, ["fieldValves"] = fieldValves, ["gauges"] = gauges };
        }
    }
}
