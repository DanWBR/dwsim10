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
using DWSIM.Drawing.SkiaSharp.PlantDesigner;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.UnitOperations.UnitOperations;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Assistant
{
    /// <summary>
    /// The route of a Pipe Segment over the assistant's HTTP API: <c>/api/ext/pipe_route/&lt;route&gt;</c>. The
    /// assistant reads the route of a pipe segment and writes it from a description in words, so that the profile, the
    /// 2.5D view and the 3D model follow. The AI Assistant extension finds this class by its <see cref="RoutePrefix"/>
    /// field and its <see cref="Handle"/> signature, as it finds <see cref="Plant3DRoutes"/>.
    /// </summary>
    /// <remarks>
    /// Routes: <c>get</c> (one pipe segment's route, or the list of pipe segments), <c>set</c> (the whole route),
    /// <c>edit</c> (insert, remove or change sections), <c>picture</c> (the 2.5D view as a picture) and
    /// <c>fittings</c> (the fitting names a profile takes). Lengths, rises and coordinates are in m, diameters in mm,
    /// and the azimuth in degrees from east (+X) towards north (+Y). The calculation reads the lengths, the rises and the
    /// fittings, and it doesn't read the azimuth or the start point.
    /// </remarks>
    public static class PipeRouteRoutes
    {
        public static string RoutePrefix = "pipe_route";

        /// <summary>The most sections a route written as text may have.</summary>
        public const int MaxSections = 400;

        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public static string Handle(IFlowsheet fs, string method, string subPath, string body, Action refreshCanvas)
        {
            var segments = (subPath ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var route = segments.Length > 0 ? segments[0].ToLowerInvariant() : "";
            JObject payload = null;
            if (!string.IsNullOrWhiteSpace(body))
            {
                try { payload = JObject.Parse(body); }
                catch (Exception ex) { return Fail("invalid_json", ex.Message); }
            }
            if (payload == null) payload = new JObject();
            if (fs == null) return Fail("no_flowsheet", "No flowsheet is open.");
            try
            {
                switch (route)
                {
                    case "get": return Json(Get(fs, payload));
                    case "set": return Json(Set(fs, payload, refreshCanvas));
                    case "edit": return Json(Edit(fs, payload, refreshCanvas));
                    case "picture": return Json(Picture(fs, payload));
                    case "fittings": return Json(Fittings());
                    default:
                        return Fail("unknown_route", "No pipe route named '" + route + "'. Routes: get, set, edit, picture, fittings.");
                }
            }
            catch (ArgumentException ex) { return Fail("invalid_argument", ex.Message); }
            catch (Exception ex) { return Fail("error", ex.Message); }
        }

        // --- helpers ------------------------------------------------------------------------------------

        static string Json(JObject o) => o.ToString(Formatting.None);

        static string Fail(string code, string message) => Json(new JObject { ["success"] = false, ["error"] = code, ["message"] = message });

        static double? Num(JObject p, params string[] keys)
        {
            foreach (var key in keys)
            {
                var t = p[key];
                if (t == null || t.Type == JTokenType.Null) continue;
                if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
                double v;
                if (double.TryParse(((string)t ?? "").Trim(), NumberStyles.Float, Ci, out v)) return v;
                throw new ArgumentException("'" + key + "' is not a number: " + t + ".");
            }
            return null;
        }

        static string Str(JObject p, params string[] keys)
        {
            foreach (var key in keys)
            {
                var t = p[key];
                if (t == null || t.Type == JTokenType.Null) continue;
                var s = ((string)t ?? "").Trim();
                if (s.Length > 0) return s;
            }
            return null;
        }

        static bool Flag(JObject p, string key, bool def)
        {
            var t = p[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            var s = ((string)t ?? "").Trim().ToLowerInvariant();
            return s == "true" || s == "1" || s == "yes";
        }

        static double R(double v, int digits = 3) => Math.Round(v, digits);

        static JObject Point(V3 p) => new JObject { ["x"] = R(p.X), ["y"] = R(p.Y), ["z"] = R(p.Z) };

        /// <summary>The pipe segment named in the payload ("pipe", by tag or id).</summary>
        static Pipe PipeOf(IFlowsheet fs, JObject p)
        {
            var name = Str(p, "pipe", "tag", "name", "id");
            if (name == null) throw new ArgumentException("Give the pipe segment's tag in 'pipe'.");
            var obj = fs.GetFlowsheetSimulationObject(name);
            if (obj == null && fs.SimulationObjects.ContainsKey(name)) obj = fs.SimulationObjects[name];
            if (obj == null) throw new ArgumentException("There isn't any object named '" + name + "' in the flowsheet." + PipeNames(fs));
            var pipe = obj as Pipe;
            if (pipe == null) throw new ArgumentException("'" + name + "' isn't a Pipe Segment." + PipeNames(fs));
            return pipe;
        }

        static string PipeNames(IFlowsheet fs)
        {
            var tags = fs.SimulationObjects.Values.OfType<Pipe>().Select(x => x.GraphicObject?.Tag ?? x.Name).OrderBy(t => t).ToList();
            return tags.Count == 0 ? " The flowsheet doesn't have any Pipe Segment." : " Pipe Segments: " + string.Join(", ", tags) + ".";
        }

        static string TagOf(Pipe pipe) => pipe.GraphicObject?.Tag ?? pipe.Name;

        static V3 StartOf(Pipe pipe) => new V3(pipe.Profile.StartX, pipe.Profile.StartY, pipe.Profile.StartZ);

        // --- reading ------------------------------------------------------------------------------------

        static JObject Get(IFlowsheet fs, JObject p)
        {
            if (Str(p, "pipe", "tag", "name", "id") == null)
            {
                var list = new JArray();
                foreach (var x in fs.SimulationObjects.Values.OfType<Pipe>().OrderBy(TagOf))
                {
                    var route = x.Profile.ToRoute();
                    list.Add(new JObject
                    {
                        ["pipe"] = TagOf(x),
                        ["sections"] = route.Count,
                        ["length_m"] = R(PipeRouteText.Walk(route, StartOf(x)).Sum(r => r.Length), 2),
                        ["plan_route"] = PlantModelBuilder.HasPlanRoute(x.Profile),
                    });
                }
                return new JObject
                {
                    ["success"] = true,
                    ["pipes"] = list,
                    ["message"] = list.Count == 0 ? "The flowsheet doesn't have any Pipe Segment." : "Give one of these in 'pipe' to read its route.",
                };
            }
            var pipe = PipeOf(fs, p);
            var o = Describe(pipe);
            o["success"] = true;
            return o;
        }

        /// <summary>A section of a route as the tools give it.</summary>
        static JObject SectionJson(RouteSection s, int position)
        {
            var o = new JObject { ["position"] = position, ["key"] = s.Key };
            if (s.IsStraight)
            {
                var rise = Math.Max(-s.Length, Math.Min(s.Length, s.Rise));
                var run = new RouteRun { Length = s.Length, Rise = rise, Azimuth = s.Azimuth };
                o["type"] = "straight";
                o["length_m"] = R(s.Length);
                o["rise_m"] = R(rise);
                o["azimuth_deg"] = R(PipeRouteText.Normal(s.Azimuth), 1);
                o["heading"] = run.Heading;
                if (s.Quantity != 1) o["quantity"] = s.Quantity;
                o["increments"] = s.Increments;
                o["od_mm"] = R(s.OuterDiameter * 1000, 2);
                o["id_mm"] = R(s.InnerDiameter * 1000, 2);
                o["material"] = s.Material;
            }
            else
            {
                o["type"] = "fitting";
                o["fitting"] = s.Type;
                o["name"] = PipeRoute.ShortName(s.Type);
                if (s.Quantity != 1) o["quantity"] = s.Quantity;
                if (PipeRoute.IsFixedDeltaP(s.Type)) o["delta_p_pa"] = R(s.InnerDiameter / 0.0254, 1);
                else o["id_mm"] = R(s.InnerDiameter * 1000, 2);
            }
            return o;
        }

        /// <summary>A pipe segment's route: the start, the sections, the walk and a paragraph that says it in words.</summary>
        static JObject Describe(Pipe pipe)
        {
            var route = pipe.Profile.ToRoute();
            var start = StartOf(pipe);
            var runs = PipeRouteText.Walk(route, start);
            var end = runs.Count > 0 ? runs[runs.Count - 1].To : start;
            var levels = PipeRouteText.LevelRuns(runs, start.Z);
            var sections = new JArray();
            for (int i = 0; i < route.Count; i++) sections.Add(SectionJson(route[i], i + 1));
            var fittings = new JObject();
            foreach (var g in route.Where(s => !s.IsStraight).GroupBy(s => PipeRoute.ShortName(s.Type)))
                fittings[g.Key] = g.Sum(s => Math.Max(1, s.Quantity));
            var length = runs.Sum(r => r.Length);
            var planRoute = PlantModelBuilder.HasPlanRoute(pipe.Profile);
            var extent = Extent(runs, start);

            var o = new JObject
            {
                ["pipe"] = TagOf(pipe),
                ["start"] = Point(start),
                ["end"] = Point(end),
                ["length_m"] = R(length, 2),
                ["net_rise_m"] = R(end.Z - start.Z, 2),
                ["sections"] = sections,
                ["fittings"] = fittings,
                ["level_runs"] = new JArray(levels.Select(l => new JObject
                {
                    ["elevation_m"] = R(l.Elevation, 2), ["z_m"] = R(l.Z, 2), ["length_m"] = R(l.Length, 2),
                    ["from_position"] = l.First + 1, ["to_position"] = l.Last + 1,
                })),
                ["plan_route"] = planRoute,
                ["drawn_in_3d_as"] = !planRoute ? "spool" : extent > PlantModelBuilder.RouteMaxExtent ? "spool (the route spans more than 250 m)" : "route",
                ["text"] = Words(pipe, route, runs, levels, start, end),
            };
            var session = Viewer3DSession.Of(pipe.GetFlowsheet());
            o["window_3d_open"] = session != null && session.Link != null && session.Link.IsConnected;
            return o;
        }

        static double Extent(IList<RouteRun> runs, V3 start)
        {
            if (runs.Count == 0) return 0;
            var pts = new List<V3> { start };
            pts.AddRange(runs.Select(r => r.To));
            return Math.Max(pts.Max(q => q.X) - pts.Min(q => q.X), Math.Max(pts.Max(q => q.Y) - pts.Min(q => q.Y), pts.Max(q => q.Z) - pts.Min(q => q.Z)));
        }

        /// <summary>The route in one paragraph, for a model that reads it to the user.</summary>
        static string Words(Pipe pipe, IList<RouteSection> route, IList<RouteRun> runs, IList<LevelRun> levels, V3 start, V3 end)
        {
            if (route.Count == 0) return TagOf(pipe) + " doesn't have a hydraulic profile yet.";
            var parts = new List<string>();
            for (int i = 0; i < route.Count; i++)
            {
                var s = route[i];
                if (s.IsStraight)
                {
                    var rise = Math.Max(-s.Length, Math.Min(s.Length, s.Rise));
                    var run = new RouteRun { Length = s.Length, Rise = rise, Azimuth = s.Azimuth };
                    var q = s.Quantity > 1 ? s.Quantity.ToString(Ci) + " x " : "";
                    var txt = q + s.Length.ToString("0.##", Ci) + " m " + run.Heading;
                    if (Math.Abs(rise) > 1e-6 && run.Horizontal > 1e-6) txt += " (rise " + rise.ToString("+0.##;-0.##", Ci) + " m)";
                    parts.Add(txt);
                }
                else parts.Add((s.Quantity > 1 ? s.Quantity.ToString(Ci) + " x " : "") + PipeRoute.ShortName(s.Type));
            }
            var text = string.Format(Ci, "{0}: {1:0.##} m of pipe from ({2:0.##}; {3:0.##}; {4:0.##}) to ({5:0.##}; {6:0.##}; {7:0.##}) m, net rise {8:+0.##;-0.##;0} m. From the inlet: {9}.",
                TagOf(pipe), runs.Sum(r => r.Length), start.X, start.Y, start.Z, end.X, end.Y, end.Z, end.Z - start.Z, string.Join(", ", parts));
            var raised = levels.Where(l => Math.Abs(l.Elevation) > 1e-3).ToList();
            if (raised.Count > 0)
                text += " Level runs off level 0: " + string.Join(", ", raised.Select(l => string.Format(Ci, "EL {0:+0.00;-0.00} m ({1:0.##} m long)", l.Elevation, l.Length))) + ".";
            return text;
        }

        static JObject Fittings()
        {
            var list = IsometricImport.PipeFittings();
            return new JObject
            {
                ["success"] = true,
                ["fittings"] = new JArray(list.Select(f => new JObject { ["fitting"] = f, ["name"] = PipeRoute.ShortName(f) })),
                ["message"] = "A section's 'fitting' takes one of these, by its full or its short name, or words such as 'gate valve', "
                    + "'check valve', 'elbow 45' or 'reducer'. Fixed Delta-P takes 'delta_p_pa'.",
            };
        }

        // --- writing ------------------------------------------------------------------------------------

        /// <summary>The fitting of the profile for a name: the full or the short name, a unique part of one, or words such as "gate valve".</summary>
        static string FittingOf(string text)
        {
            var list = IsometricImport.PipeFittings();
            var t = (text ?? "").Trim();
            var hit = list.FirstOrDefault(f => string.Equals(f, t, StringComparison.OrdinalIgnoreCase))
                ?? list.FirstOrDefault(f => string.Equals(PipeRoute.ShortName(f), t, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
            var some = list.Where(f => PipeRoute.ShortName(f).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (some.Count == 1) return some[0];
            var mapped = IsometricImport.PipeFitting(t);
            if (mapped != null && list.Contains(mapped)) return mapped;
            // "exit" or "inlet": the normal one of the border and the normal kinds
            var normal = some.Where(f => f.StartsWith("Normal ", StringComparison.OrdinalIgnoreCase)).ToList();
            if (normal.Count == 1) return normal[0];
            if (some.Count > 1)
                throw new ArgumentException("'" + t + "' matches several fittings: " + string.Join("; ", some.Select(PipeRoute.ShortName)) + ". Give one of them.");
            throw new ArgumentException("'" + t + "' isn't a fitting a pipe segment knows. Call the fittings tool for the list.");
        }

        /// <summary>The wall material for a name: the built-in names in any language, or words such as "stainless" or "PVC".</summary>
        static string MaterialOf(string text)
        {
            var known = Pipe.KnownWallMaterial(text);
            if (known != null) return known;
            var t = (text ?? "").ToLowerInvariant();
            var guess = IsometricImport.Material(text);
            if (guess != "CarbonSteel" || t.Contains("carbon") || t == "cs" || t.Contains("a106") || t.Contains("a53")) return guess;
            if (t == "steel") return "Steel";
            throw new ArgumentException("'" + text + "' isn't a wall material. Materials: Steel, CarbonSteel, CastIron, StainlessSteel, PVC, PVC+PFRV, CommercialCopper.");
        }

        /// <summary>The outer and inner diameters, m, written in a section: a nominal size, or the outer diameter with the inner one or the wall.</summary>
        static bool DiametersOf(JObject j, out double od, out double id)
        {
            od = id = 0;
            var size = Str(j, "size", "nominal_size");
            var odmm = Num(j, "od_mm");
            var idmm = Num(j, "id_mm");
            var wall = Num(j, "wall_mm");
            if (odmm.HasValue)
            {
                if (!idmm.HasValue && wall.HasValue) idmm = odmm - 2 * wall;
                if (!idmm.HasValue) throw new ArgumentException("With 'od_mm', give 'id_mm' or 'wall_mm' too.");
                od = odmm.Value / 1000; id = idmm.Value / 1000;
                return true;
            }
            if (size == null) return false;
            var r = new IsoReading { Size = size, Schedule = Str(j, "schedule") ?? "" };
            double de, di; string how;
            if (!IsometricImport.Diameters(r, out de, out di, out how))
                throw new ArgumentException("The size '" + size + "' isn't in the pipe table. Give a nominal size such as '4 in' or 'DN 100', or 'od_mm' with 'id_mm'.");
            od = de * 0.0254; id = di * 0.0254;
            return true;
        }

        /// <summary>
        /// Reads one section. <paramref name="basis"/> is the section it changes (null for a new one), whose values stay
        /// where the text doesn't give others. <paramref name="heading"/> is the azimuth of the last horizontal leg
        /// before it, which a leg without a direction keeps; <paramref name="pen"/> is the straight section before it,
        /// whose size and material a new section takes. <paramref name="sized"/> says whether the text gave a size.
        /// </summary>
        static RouteSection ParseSection(JObject j, RouteSection basis, ref double heading, RouteSection pen, out bool sized)
        {
            var fittingText = Str(j, "fitting");
            var typeText = Str(j, "type");
            bool straight;
            if (fittingText != null) straight = false;
            else if (typeText == null) straight = basis == null || basis.IsStraight;
            else
            {
                var tt = typeText.ToLowerInvariant();
                straight = tt == "straight" || tt == "pipe" || tt == "leg" || tt == "run" || PipeRoute.IsStraight(typeText);
                if (!straight) fittingText = typeText;
            }

            var s = basis != null ? basis.Clone() : new RouteSection();
            if (basis == null)
            {
                s.Key = 0;
                if (pen != null)
                {
                    s.OuterDiameter = pen.OuterDiameter; s.InnerDiameter = pen.InnerDiameter; s.Material = pen.Material;
                    s.CopyOf = pen.Key > 0 ? pen.Key : pen.CopyOf;
                }
            }

            var quantity = Num(j, "quantity", "count");
            if (quantity.HasValue) s.Quantity = (int)Math.Round(quantity.Value);
            var material = Str(j, "material");
            if (material != null) s.Material = MaterialOf(material);
            double od, id;
            sized = DiametersOf(j, out od, out id);
            if (sized) { s.OuterDiameter = od; s.InnerDiameter = id; }

            if (!straight)
            {
                if (fittingText != null) s.Type = FittingOf(fittingText);
                else if (basis == null || basis.IsStraight) throw new ArgumentException("A fitting section needs its 'fitting'.");
                s.Length = 0; s.Rise = 0; s.Azimuth = 0;
                if (basis == null) s.Increments = 1;
                var dp = Num(j, "delta_p_pa");
                if (PipeRoute.IsFixedDeltaP(s.Type))
                {
                    if (dp.HasValue) { s.InnerDiameter = dp.Value * 0.0254; s.OuterDiameter = 0; sized = true; }
                    else if (basis == null || !PipeRoute.IsFixedDeltaP(basis.Type)) throw new ArgumentException("A Fixed Delta-P fitting needs its 'delta_p_pa'.");
                    else sized = true;
                }
                return s;
            }

            s.Type = PipeRoute.Straight;
            bool wasVertical = basis != null && basis.IsStraight && basis.Length > 0 && Math.Abs(Math.Abs(basis.Rise) - basis.Length) < 1e-9;
            var length = Num(j, "length", "length_m");
            if (length.HasValue) s.Length = length.Value;
            else if (basis == null) throw new ArgumentException("A straight section needs its 'length' (m).");

            var rise = Num(j, "rise", "rise_m");
            var azimuth = Num(j, "azimuth", "azimuth_deg");
            var direction = Str(j, "direction", "heading");
            int vertical = 0;
            if (direction != null)
            {
                double az;
                if (!PipeRouteText.ParseDirection(direction, out az, out vertical))
                    throw new ArgumentException("'" + direction + "' isn't a direction. Use E, NE, N, NW, W, SW, S, SE, up, down, or 'azimuth' in degrees.");
                if (vertical == 0) s.Azimuth = az;
                else s.Azimuth = heading;
            }
            else if (azimuth.HasValue) s.Azimuth = PipeRouteText.Normal(azimuth.Value);
            else if (basis == null) s.Azimuth = heading;
            if (direction != null && azimuth.HasValue && vertical == 0) s.Azimuth = PipeRouteText.Normal(azimuth.Value);

            if (vertical != 0) s.Rise = vertical * s.Length;
            else if (rise.HasValue) s.Rise = rise.Value;
            else if (basis == null || direction != null) s.Rise = 0;
            else if (wasVertical && length.HasValue) s.Rise = Math.Sign(basis.Rise) * s.Length;

            var inc = Num(j, "increments");
            if (inc.HasValue) s.Increments = (int)Math.Round(inc.Value);
            else if (basis == null || !basis.IsStraight) s.Increments = Math.Max(5, Math.Min(50, (int)Math.Ceiling(s.Length)));

            bool inPlan = s.Length > 0 && Math.Abs(Math.Abs(s.Rise) - s.Length) > 1e-9;
            if (inPlan) heading = s.Azimuth;
            return s;
        }

        /// <summary>The heading of the last leg that runs in plan before a position of a route (east when there isn't one).</summary>
        static double HeadingBefore(IList<RouteSection> route, int index)
        {
            for (int i = Math.Min(index, route.Count) - 1; i >= 0; i--)
            {
                var s = route[i];
                if (s.IsStraight && s.Length > 0 && Math.Abs(Math.Abs(s.Rise) - s.Length) > 1e-9) return s.Azimuth;
            }
            return 0;
        }

        static RouteSection PenBefore(IList<RouteSection> route, int index)
        {
            for (int i = Math.Min(index, route.Count) - 1; i >= 0; i--) if (route[i].IsStraight) return route[i];
            return null;
        }

        /// <summary>Gives the fittings that the text didn't size the diameters of the straight section before them (after them, for the first).</summary>
        static void SizeFittings(List<RouteSection> route, HashSet<RouteSection> unsized)
        {
            for (int i = 0; i < route.Count; i++)
            {
                var s = route[i];
                if (s.IsStraight || !unsized.Contains(s)) continue;
                var pen = PenBefore(route, i) ?? route.Skip(i + 1).FirstOrDefault(x => x.IsStraight);
                if (pen == null) continue;
                s.OuterDiameter = pen.OuterDiameter; s.InnerDiameter = pen.InnerDiameter; s.Material = pen.Material;
            }
        }

        static RouteSection DefaultPen(Pipe pipe, IList<RouteSection> old)
        {
            var first = old.FirstOrDefault(s => s.IsStraight);
            if (first != null) return new RouteSection { OuterDiameter = first.OuterDiameter, InnerDiameter = first.InnerDiameter, Material = first.Material, Key = 0, CopyOf = first.Key };
            return new RouteSection { Material = "CarbonSteel" };
        }

        static V3 StartFrom(JToken t, V3 current)
        {
            var o = t as JObject;
            if (o == null)
            {
                var a = t as JArray;
                if (a != null && a.Count >= 2)
                    return new V3((double)a[0], (double)a[1], a.Count > 2 ? (double)a[2] : current.Z);
                if (t == null || t.Type == JTokenType.Null) return current;
                throw new ArgumentException("'start' takes {\"x\", \"y\", \"z\"} in m.");
            }
            return new V3(Num(o, "x") ?? current.X, Num(o, "y") ?? current.Y, Num(o, "z") ?? current.Z);
        }

        static JObject Set(IFlowsheet fs, JObject p, Action refresh)
        {
            var pipe = PipeOf(fs, p);
            var arr = p["sections"] as JArray;
            if (arr == null || arr.Count == 0) throw new ArgumentException("Give the route in 'sections', from the inlet to the outlet.");
            if (arr.Count > MaxSections) throw new ArgumentException("A route can have at most " + MaxSections + " sections.");
            var old = pipe.Profile.ToRoute();
            var byKey = old.Where(s => s.Key > 0).ToDictionary(s => s.Key);
            var route = new List<RouteSection>();
            var unsized = new HashSet<RouteSection>();
            double heading = 0;
            var pen = DefaultPen(pipe, old);
            for (int i = 0; i < arr.Count; i++)
            {
                var j = arr[i] as JObject;
                if (j == null) throw new ArgumentException("Section " + (i + 1) + " isn't an object.");
                RouteSection basis = null;
                var key = Num(j, "key");
                if (key.HasValue && key.Value > 0)
                {
                    if (!byKey.TryGetValue((int)key.Value, out basis)) throw new ArgumentException("Section " + (i + 1) + ": the profile doesn't have a section with key " + key.Value + ".");
                }
                bool sized;
                RouteSection s;
                try { s = ParseSection(j, basis, ref heading, PenBefore(route, route.Count) ?? pen, out sized); }
                catch (ArgumentException ex) { throw new ArgumentException("Section " + (i + 1) + ": " + ex.Message); }
                if (!sized && !s.IsStraight && basis == null) unsized.Add(s);
                route.Add(s);
            }
            SizeFittings(route, unsized);
            var start = StartFrom(p["start"], StartOf(pipe));
            return Write(fs, pipe, old, route, start, p, refresh, "The route of " + TagOf(pipe) + " was written.");
        }

        static int IndexOfKey(IList<RouteSection> route, int key, string op)
        {
            for (int i = 0; i < route.Count; i++) if (route[i].Key == key) return i;
            throw new ArgumentException(op + ": the profile doesn't have a section with key " + key + ".");
        }

        /// <summary>The place of an operation: "after" a key (0 for the inlet), or "position" from 1 in the route as it is at that moment.</summary>
        static int PlaceOf(JObject op, IList<RouteSection> route, string name)
        {
            var after = Num(op, "after", "after_key");
            if (after.HasValue) return after.Value <= 0 ? 0 : IndexOfKey(route, (int)after.Value, name) + 1;
            var pos = Num(op, "position");
            if (pos.HasValue) return Math.Max(0, Math.Min(route.Count, (int)pos.Value - 1));
            return route.Count;
        }

        static int TargetOf(JObject op, IList<RouteSection> route, string name)
        {
            var key = Num(op, "key");
            if (key.HasValue) return IndexOfKey(route, (int)key.Value, name);
            var pos = Num(op, "position");
            if (pos.HasValue && pos.Value >= 1 && pos.Value <= route.Count) return (int)pos.Value - 1;
            throw new ArgumentException(name + " needs the 'key' (or the 'position', from 1) of the section.");
        }

        static JObject Edit(IFlowsheet fs, JObject p, Action refresh)
        {
            var pipe = PipeOf(fs, p);
            var ops = p["ops"] as JArray ?? p["operations"] as JArray;
            var old = pipe.Profile.ToRoute();
            var route = old.Select(s => s.Clone()).ToList();
            var unsized = new HashSet<RouteSection>();
            var start = StartFrom(p["start"], StartOf(pipe));
            if ((ops == null || ops.Count == 0) && p["start"] == null) throw new ArgumentException("Give the changes in 'ops'.");
            var pen = DefaultPen(pipe, old);
            int n = 0;
            foreach (var t in ops ?? new JArray())
            {
                n++;
                var op = t as JObject;
                if (op == null) throw new ArgumentException("Change " + n + " isn't an object.");
                var name = (Str(op, "op", "action") ?? "").ToLowerInvariant();
                var label = "Change " + n + " (" + name + ")";
                try
                {
                    switch (name)
                    {
                        case "insert":
                        case "add":
                        case "add_fitting":
                            {
                                var at = PlaceOf(op, route, label);
                                var specs = op["sections"] as JArray;
                                if (specs == null)
                                {
                                    var one = (JObject)op.DeepClone();
                                    if (name == "add_fitting" && one["fitting"] == null) one["fitting"] = one["type"];
                                    specs = new JArray(one);
                                }
                                var heading = HeadingBefore(route, at);
                                foreach (var sp in specs.OfType<JObject>())
                                {
                                    var spec = sp;
                                    if (spec["op"] != null) { spec = (JObject)spec.DeepClone(); spec.Remove("op"); }
                                    bool sized;
                                    var s = ParseSection(spec, null, ref heading, PenBefore(route, at) ?? pen, out sized);
                                    if (!sized && !s.IsStraight) unsized.Add(s);
                                    route.Insert(at++, s);
                                }
                                break;
                            }
                        case "remove":
                        case "delete":
                            route.RemoveAt(TargetOf(op, route, label));
                            break;
                        case "change":
                        case "set":
                            {
                                var i = TargetOf(op, route, label);
                                var heading = HeadingBefore(route, i);
                                bool sized;
                                route[i] = ParseSection(op, route[i], ref heading, PenBefore(route, i) ?? pen, out sized);
                                break;
                            }
                        case "start":
                        case "move_start":
                            start = StartFrom(op, start);
                            break;
                        default:
                            throw new ArgumentException("the operations are insert, add_fitting, remove, change and start.");
                    }
                }
                catch (ArgumentException ex) { throw new ArgumentException(label + ": " + ex.Message); }
            }
            SizeFittings(route, unsized);
            return Write(fs, pipe, old, route, start, p, refresh, "The route of " + TagOf(pipe) + " was changed.");
        }

        /// <summary>
        /// Puts a route in the profile: the elbows at the new corners, the checks, the undo step, the sections and the
        /// start, then the calculation and the windows. The answer carries the route as it was before.
        /// </summary>
        static JObject Write(IFlowsheet fs, Pipe pipe, List<RouteSection> old, List<RouteSection> route, V3 start, JObject p, Action refresh, string done)
        {
            int elbows = 0;
            if (Flag(p, "elbows", true)) elbows = PipeRouteText.AddElbows(route, PipeRouteText.Corners(old));
            if (route.Count > MaxSections) throw new ArgumentException("A route can have at most " + MaxSections + " sections.");
            var errors = PipeRouteText.Check(route);
            if (errors.Count > 0)
                return new JObject { ["success"] = false, ["error"] = "invalid_route", ["message"] = "The profile didn't change. " + string.Join(" ", errors), ["problems"] = new JArray(errors) };

            var previous = new JObject
            {
                ["start"] = Point(StartOf(pipe)),
                ["sections"] = new JArray(old.Select((s, i) => SectionJson(s, i + 1))),
            };
            try { fs.RegisterSnapshot(SnapshotType.ObjectData, (ISimulationObject)(object)pipe); }
            catch (Exception) { /* a headless flowsheet keeps no undo */ }
            pipe.Profile.ApplyRoute(route, start.X, start.Y, start.Z);

            var o = Describe(pipe);
            o["success"] = true;
            o["message"] = done + (elbows == 1 ? " An elbow was added at a corner without a bend." : elbows > 1 ? " " + elbows + " elbows were added at corners without a bend." : "");
            o["elbows_added"] = elbows;

            if (Flag(p, "calculate", true))
            {
                List<Exception> problems = null;
                try { problems = fs.RequestCalculationAndWait(); }
                catch (Exception ex) { problems = new List<Exception> { ex }; }
                var calc = new JObject { ["converged"] = problems == null || problems.Count == 0 };
                if (problems != null && problems.Count > 0) calc["errors"] = new JArray(problems.Take(5).Select(ex => ex.Message));
                // the pipe keeps the outlet pressure less the inlet one
                if (pipe.DeltaP.HasValue) calc["pressure_drop_kpa"] = R(-pipe.DeltaP.Value / 1000, 3);
                if (pipe.DeltaT.HasValue) calc["temperature_change_k"] = R(pipe.DeltaT.Value, 3);
                if (!string.IsNullOrEmpty(pipe.ErrorMessage)) calc["pipe_error"] = pipe.ErrorMessage;
                o["calculation"] = calc;
            }
            else o["calculation"] = "not run (calculate was false)";

            try { fs.RunCodeOnUIThread(() => { fs.UpdateOpenEditForms(); fs.UpdateInterface(); }); }
            catch (Exception) { }
            try { refresh?.Invoke(); }
            catch (Exception) { }
            o["previous"] = previous;
            return o;
        }

        // --- the picture --------------------------------------------------------------------------------

        static JObject Picture(IFlowsheet fs, JObject p)
        {
            var pipe = PipeOf(fs, p);
            var route = pipe.Profile.ToRoute();
            if (route.Count == 0) throw new ArgumentException(TagOf(pipe) + " doesn't have a hydraulic profile yet.");
            var viewName = Str(p, "view") ?? "IsoSE";
            CameraView view;
            if (!Enum.TryParse(viewName.Replace(" ", "").Replace("-", ""), true, out view))
                throw new ArgumentException("'" + viewName + "' isn't a view. Views: " + string.Join(", ", Enum.GetNames(typeof(CameraView))) + ".");
            int width = (int)Math.Max(400, Math.Min(2400, Num(p, "width") ?? 1200));
            int height = (int)Math.Max(300, Math.Min(1800, Num(p, "height") ?? 800));
            var png = Render(pipe, view, width, height, Flag(p, "elevations", true), Flag(p, "labels", true), Flag(p, "sizes", false));
            var o = Describe(pipe);
            o["success"] = true;
            o["view"] = view.ToString();
            o["_images"] = new JArray(new JObject
            {
                ["png_base64"] = Convert.ToBase64String(png),
                ["caption"] = TagOf(pipe) + ": the route in the 2.5D view (" + view + ")",
            });
            o["picture"] = "The picture shows the route of " + TagOf(pipe) + " in the 2.5D view, " + view + ", with its fittings on the pipe"
                + (Flag(p, "elevations", true) ? " and the elevation of each level run off level 0" : "") + ". " + (string)o["text"];
            return o;
        }

        /// <summary>The 2.5D view of a pipe segment's route as a PNG, drawn offscreen as Export PNG draws it.</summary>
        public static byte[] Render(Pipe pipe, CameraView view, int width, int height, bool elevations = true, bool labels = true, bool sizes = false)
        {
            var v = new PlantView();
            v.Drawing = pipe.Profile.ToDrawing(1.0);
            foreach (var f in IsometricImport.PipeFittings())
                if (!PipeRoute.IsStraight(f)) v.Kinds.Add(new PlantKind { Id = f, Name = PipeRoute.ShortName(f), Inline = false });
            v.GlyphOf = PipeRoute.GlyphOf;
            v.Options.DashOffAxis = false;
            v.Options.ShowElevations = elevations;
            v.Options.ShowLabels = labels;
            v.Options.ShowSizes = sizes;
            v.Options.ShowCard = false;
            v.Options.ShowCardButton = false;
            v.Options.ShowMinimap = false;
            v.Camera.Width = width;
            v.Camera.Height = height;
            v.Camera.SetView(view);
            v.FitAll();
            return PlantRenderer.RenderPng(v, width, height);
        }
    }
}
