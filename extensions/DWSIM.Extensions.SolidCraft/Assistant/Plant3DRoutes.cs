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
using System.IO;
using System.Linq;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using DWSIM.Interfaces;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Assistant
{
    /// <summary>
    /// The DWSIM 3D window over the assistant's HTTP API: <c>/api/ext/plant3d/&lt;route&gt;</c>. The AI
    /// Assistant extension finds this class by its <see cref="RoutePrefix"/> field and its
    /// <see cref="Handle"/> signature, so nothing here references the assistant assembly.
    /// </summary>
    /// <remarks>
    /// Routes: <c>inspect</c> (the window, the equipment with its place, the site, the field items,
    /// the walks, the marks and the pins), <c>open</c> and <c>close</c>, <c>look</c> (a picture for
    /// the model: of the open window, or drawn on its own when it asks for several views, another
    /// hour or another weather), <c>view</c> and <c>env</c> (the camera and the surroundings of the
    /// open window), <c>select</c>, <c>highlight</c>, <c>pin</c> and <c>clear_pins</c>; the point clouds
    /// have their routes in Plant3DRoutes.Clouds.cs. A picture
    /// comes back under <c>_images</c>, which the assistant hands to the model as an image; every
    /// answer also says in words what the picture shows, for a model that can't see it.
    /// </remarks>
    public static partial class Plant3DRoutes
    {
        public static string RoutePrefix = "plant3d";

        /// <summary>The fixed views of the window.</summary>
        public static readonly string[] Views = { "IsoSE", "IsoSW", "IsoNW", "IsoNE", "Plan", "Front", "Back", "Left", "Right" };

        public static readonly string[] Weathers = { "Clear", "Cloudy", "Rain", "Storm", "Snow", "Fog" };

        public static readonly string[] Qualities = { "Low", "Medium", "High" };

        /// <summary>The most views one <c>look</c> draws.</summary>
        public const int MaxViews = 4;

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
                var plant = Plant3D.Of(fs);
                switch (route)
                {
                    case "inspect": return Json(Inspect(plant));
                    case "ui_context": return Json(UiContext(plant));
                    case "open": return Open(plant, payload);
                    case "close": return Close(plant);
                    case "look": return Look(plant, payload);
                    case "view": return View(plant, payload);
                    case "env": return Env(plant, payload);
                    case "select": return Select(plant, payload);
                    case "highlight": return Highlight(plant, payload);
                    case "pin": return Pin(plant, payload);
                    case "clear_pins": return ClearPins(plant);
                    case "place": return Place(plant, payload);
                    case "move": return Move(plant, payload);
                    case "turn": return Turn(plant, payload);
                    case "reset_layout": return ResetLayout(plant, payload);
                    case "undo": plant.Undo(); return Json(Changed(plant, "The last change of the 3D layout or the site was taken back."));
                    case "redo": plant.Redo(); return Json(Changed(plant, "The change the last undo took back was made again."));
                    case "palette": return Palette(plant);
                    case "add": return Add(plant, payload);
                    case "catalog": return Catalog(plant, payload);
                    case "site_add": return SiteAdd(plant, payload);
                    case "site_remove": return SiteRemove(plant, payload);
                    case "site_place": return SitePlace(plant, payload);
                    case "site_list": return SiteList(plant, payload);
                    case "budget": return Json(new JObject { ["success"] = true, ["budget"] = plant.Site.Budget() });
                    case "terrain": return Terrain(plant, payload);
                    default:
                        var field = FieldRoute(plant, route, payload);
                        if (field != null) return field;
                        var cloud = CloudRoute(plant, route, payload);
                        if (cloud != null) return cloud;
                        return Fail("unknown_route", "No 3D route named '" + route + "'. Routes: inspect, open, close, look, view, env, select, highlight, pin, clear_pins, "
                            + "place, move, turn, reset_layout, undo, redo, palette, add, catalog, site_add, site_remove, site_place, site_list, budget, terrain, ui_context, "
                            + string.Join(", ", FieldRouteNames) + ", " + string.Join(", ", CloudRouteNames) + ".");
                }
            }
            catch (Plant3DException ex) { return Fail("plant3d", ex.Message); }
            catch (ArgumentException ex) { return Fail("invalid_argument", ex.Message); }
            catch (Exception ex) { return Fail("error", ex.Message); }
        }

        // --- helpers ------------------------------------------------------------------------------------

        static string Json(JObject o) => o.ToString(Formatting.None);

        static string Fail(string code, string message) => Json(new JObject { ["success"] = false, ["error"] = code, ["message"] = message });

        static string Str(JObject p, string key, string def) => p[key] == null || p[key].Type == JTokenType.Null ? def : (string)p[key];

        static double? Num(JObject p, string key)
        {
            var t = p[key];
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
            double v;
            return double.TryParse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : (double?)null;
        }

        static bool? Bool(JObject p, string key)
        {
            var t = p[key];
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            var s = ((string)t ?? "").Trim().ToLowerInvariant();
            return s == "true" || s == "1" || s == "yes";
        }

        static List<string> List(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return new List<string>();
            if (token.Type == JTokenType.Array) return token.Select(t => ((string)t ?? "").Trim()).Where(s => s != "").ToList();
            return ((string)token ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s != "").ToList();
        }

        /// <summary>A name of a list, matched without case, or null when it is not one of them.</summary>
        static string Pick(string[] names, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var v = value.Trim();
            return names.FirstOrDefault(n => string.Equals(n, v, StringComparison.OrdinalIgnoreCase));
        }

        static string ViewOf(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var v = Pick(Views, value.Replace(" ", "").Replace("-", ""));
            if (v == null) throw new ArgumentException("'" + value + "' is not a view. Views: " + string.Join(", ", Views) + ".");
            return v;
        }

        static string Tag(Plant3D plant, string id)
        {
            ISimulationObject o;
            return id != null && plant.Flowsheet.SimulationObjects.TryGetValue(id, out o) ? (o.GraphicObject?.Tag ?? id) : id;
        }

        static double R(double v) => Math.Round(v, 2);

        // --- inspect -------------------------------------------------------------------------------------

        static JObject Inspect(Plant3D plant)
        {
            var fs = plant.Flowsheet;
            var equipment = new JArray();
            foreach (var at in plant.Locations())
            {
                var o = fs.GetFlowsheetSimulationObject(at.Tag);
                equipment.Add(new JObject
                {
                    ["tag"] = at.Tag,
                    ["type"] = o != null ? o.GetDisplayName() : "",
                    ["x_m"] = R(at.X),
                    ["y_m"] = R(at.Y),
                    ["z_m"] = R(at.Z),
                    ["rotation_deg"] = at.Rotation
                });
            }

            var siteItems = plant.Site.Objects();
            var byCategory = new JObject();
            foreach (var g in siteItems.GroupBy(b => SiteCatalog.Find(b.Kind)?.Category ?? "Other").OrderBy(g => g.Key))
            {
                byCategory[g.Key] = new JArray(g.GroupBy(b => SiteCatalog.NameOf(b.Kind)).OrderBy(k => k.Key)
                    .Select(k => (JToken)(k.Count() > 1 ? k.Key + " x" + k.Count() : k.Key)));
            }
            JObject budget = null;
            try { budget = plant.Site.Budget(); } catch (Exception) { budget = null; }

            var field = plant.Field.Items();
            var walks = plant.Walks();
            var pins = new JArray();
            foreach (var i in (plant.Link.CurrentMarkers?["items"] as JArray ?? new JArray()).OfType<JObject>())
                pins.Add(new JObject { ["tag"] = Tag(plant, (string)i["id"]), ["text"] = (string)i["text"] ?? "" });

            return new JObject
            {
                ["success"] = true,
                ["window_open"] = plant.IsOpen,
                ["units"] = "metres on the plant plan: x east, y north, z up; rotation in degrees about z",
                ["equipment"] = equipment,
                ["site"] = new JObject
                {
                    ["objects"] = siteItems.Count,
                    ["automatic"] = !SiteLayout.LoadSite(fs).Adopted,
                    ["automatic_means"] = "while true, the window draws a site of its own (fence, road, control room, cars, trees) that is not among these objects; the first change of the site asks the open window to hand it over",
                    ["by_category"] = byCategory,
                    ["list"] = siteItems.Count <= InspectListMax ? new JArray(siteItems.Select(o => (JToken)SiteRow(o))) : null,
                    ["list_note"] = siteItems.Count <= InspectListMax ? null
                        : "The site has " + siteItems.Count + " objects: find the ones you need with dwsim_3d_site_list (by category, kind, near a place or inside a rectangle).",
                    ["budget_usd_2026"] = budget?["total"],
                    ["embodied_co2e_kg"] = budget?["co2e_kg"],
                    ["terrain"] = plant.Site.Terrain() != null ? "shaped" : "flat"
                },
                ["field"] = new JObject
                {
                    ["valves"] = new JArray(field.Valves.Select(v => (JToken)(v.Tag ?? ""))),
                    ["gauges"] = new JArray(field.Gauges.Select(g => (JToken)(g.Tag ?? ""))),
                    ["ppe_areas"] = new JArray(field.Areas.Select(a => (JToken)((a.Name ?? "") + " (" + a.Kind + ")"))),
                    ["timed_walks"] = walks.Count
                },
                ["point_clouds"] = plant.Clouds.List().Count,
                ["highlighted"] = new JArray(plant.Highlighted().Select(id => (JToken)Tag(plant, id))),
                ["pins"] = pins,
                ["views"] = new JArray(Views.Select(v => (JToken)v)),
                ["weathers"] = new JArray(Weathers.Select(v => (JToken)v)),
                ["qualities"] = new JArray(Qualities.Select(v => (JToken)v))
            };
        }

        /// <summary>
        /// What the user does in the open window, for the assistant's screen context: it reads only
        /// what the window last reported (no scene is built), since the bridge asks every 2 s.
        /// </summary>
        static JObject UiContext(Plant3D plant)
        {
            if (!plant.IsOpen) return new JObject { ["success"] = true, ["open"] = false };
            var a = new JObject { ["success"] = true, ["open"] = true };
            var st = plant.Link.UiState;
            if (st == null) return a;
            foreach (var key in new[] { "focused", "view", "mode", "hour", "weather", "effect", "builder_tool", "editing", "age_s" })
                if (st[key] != null) a[key] = st[key];
            var selected = new JArray();
            foreach (var t in (st["selected"] as JArray ?? new JArray()).Take(12))
            {
                var id = (string)t;
                if (string.IsNullOrEmpty(id)) continue;
                ISimulationObject o;
                if (plant.Flowsheet.SimulationObjects.TryGetValue(id, out o) && o?.GraphicObject != null)
                    selected.Add(new JObject { ["name"] = id, ["tag"] = o.GraphicObject.Tag, ["type"] = o.GraphicObject.ObjectType.ToString(), ["kind"] = o.GetDisplayName() });
                else if (SiteLayout.IsSite(id))
                {
                    var b = plant.Site.Objects().FirstOrDefault(x => x.Id == id);
                    selected.Add(new JObject { ["name"] = id, ["tag"] = b != null ? SiteCatalog.NameOf(b.Kind) : id, ["type"] = "site" });
                }
            }
            a["selected"] = selected;
            return a;
        }

        /// <summary>A sentence of what the plant holds, for the answers with a picture.</summary>
        static string Facts(Plant3D plant)
        {
            var n = plant.Locations().Count;
            var site = plant.Site.Objects().Count;
            return n + " items of equipment" + (site > 0 ? " and " + site + " site objects" : "") + " stand in the 3D plant.";
        }

        // --- window --------------------------------------------------------------------------------------

        static string Open(Plant3D plant, JObject p)
        {
            var was = plant.IsOpen;
            if (!was) plant.Open(Bool(p, "compatibility") ?? false, Bool(p, "mute") ?? false);
            return Json(new JObject
            {
                ["success"] = true,
                ["window_open"] = true,
                ["message"] = was ? "The 3D window was open already." : "The 3D window is open and follows the flowsheet."
            });
        }

        static string Close(Plant3D plant)
        {
            var was = plant.IsOpen;
            plant.Close();
            return Json(new JObject { ["success"] = true, ["window_open"] = false, ["message"] = was ? "The 3D window is closed." : "The 3D window was not open." });
        }

        // --- look ----------------------------------------------------------------------------------------

        static string Look(Plant3D plant, JObject p)
        {
            var views = List(p["views"]).Select(ViewOf).ToList();
            var one = ViewOf(Str(p, "view", ""));
            if (one != null && !views.Contains(one)) views.Insert(0, one);
            if (views.Count > MaxViews) throw new ArgumentException("A look draws at most " + MaxViews + " views.");
            var hour = Num(p, "hour");
            var weather = Str(p, "weather", "");
            var quality = Str(p, "quality", "");
            if (weather != "" && Pick(Weathers, weather) == null) throw new ArgumentException("'" + weather + "' is not a weather. Weathers: " + string.Join(", ", Weathers) + ".");
            if (quality != "" && Pick(Qualities, quality) == null) throw new ArgumentException("'" + quality + "' is not a quality. Qualities: " + string.Join(", ", Qualities) + ".");
            var zoom = Num(p, "zoom");
            var focus = Str(p, "focus", "");
            var labels = Bool(p, "labels") ?? false;
            var width = (int)Math.Max(320, Math.Min(1920, Num(p, "width") ?? 1280));
            var height = (int)Math.Max(240, Math.Min(1200, Num(p, "height") ?? 800));

            var images = new JArray();
            string source, said;
            var drawn = hour.HasValue || weather != "" || quality != "" || views.Count > 1 || zoom.HasValue || focus != "" || labels;
            if (plant.IsOpen && !drawn)
            {
                if (views.Count == 0)
                {
                    images.Add(Image(plant.CaptureCurrent(), "The DWSIM 3D window as the user sees it now"));
                    said = "the window as the user sees it now";
                }
                else
                {
                    images.Add(Image(plant.Capture(views[0], width, height), "The 3D plant, " + views[0] + " view"));
                    said = "the " + views[0] + " view of the open window, which then went back to the user's view";
                }
                source = "window";
            }
            else
            {
                if (views.Count == 0) views.Add("IsoSE");
                var r = plant.Render().Views(views.ToArray()).Size(width, height).Clean();
                if (hour.HasValue) r.Time(hour.Value);
                if (weather != "") r.Weather(Pick(Weathers, weather));
                if (quality != "") r.Quality(Pick(Qualities, quality));
                if (zoom.HasValue && zoom.Value > 0) r.Zoom(zoom.Value);
                if (focus != "") r.Focus(focus);
                if (labels) r.AllLabels();
                var folder = Path.Combine(Path.GetTempPath(), "dwsim3d_look_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    var files = r.SaveTo(folder);
                    foreach (var v in views)
                    {
                        string f;
                        if (!files.TryGetValue(v, out f)) continue;
                        var caption = "The 3D plant, " + v + " view"
                            + (hour.HasValue ? string.Format(CultureInfo.InvariantCulture, ", at {0:0.#} h", hour.Value) : "")
                            + (weather != "" ? ", " + Pick(Weathers, weather).ToLowerInvariant() + " weather" : "")
                            + (focus != "" ? ", framed on " + focus : "");
                        images.Add(Image(File.ReadAllBytes(f), caption));
                    }
                }
                finally
                {
                    try { Directory.Delete(folder, true); } catch (Exception) { }
                }
                source = "render";
                said = "drawn on its own from the saved scene, so the user's window did not change";
            }

            return Json(new JObject
            {
                ["success"] = true,
                ["source"] = source,
                ["picture"] = said,
                ["facts"] = Facts(plant),
                ["_images"] = images
            });
        }

        static JObject Image(byte[] png, string caption)
        {
            return new JObject { ["png_base64"] = Convert.ToBase64String(png), ["caption"] = caption };
        }

        // --- the open window -----------------------------------------------------------------------------

        static string View(Plant3D plant, JObject p)
        {
            var view = ViewOf(Str(p, "view", ""));
            var focus = Str(p, "focus", "");
            var zoom = Num(p, "zoom") ?? 1.0;
            if (view == null && focus == "" && Math.Abs(zoom - 1.0) < 1e-9) throw new ArgumentException("Give a view, an object to focus on or a zoom.");
            plant.View(view, focus == "" ? null : focus, zoom);
            return Json(new JObject
            {
                ["success"] = true,
                ["message"] = "The camera of the 3D window moved" + (view != null ? " to the " + view + " view" : "")
                    + (focus != "" ? ", framed on " + focus : "") + (Math.Abs(zoom - 1.0) > 1e-9 ? string.Format(CultureInfo.InvariantCulture, ", zoom x{0:0.##}", zoom) : "") + "."
            });
        }

        static string Env(Plant3D plant, JObject p)
        {
            var hour = Num(p, "hour");
            if (hour.HasValue && (hour.Value < 0 || hour.Value > 24)) throw new ArgumentException("The hour goes from 0 to 24.");
            var weather = Str(p, "weather", "");
            var quality = Str(p, "quality", "");
            string w = null, q = null;
            if (weather != "" && (w = Pick(Weathers, weather)) == null) throw new ArgumentException("'" + weather + "' is not a weather. Weathers: " + string.Join(", ", Weathers) + ".");
            if (quality != "" && (q = Pick(Qualities, quality)) == null) throw new ArgumentException("'" + quality + "' is not a quality. Qualities: " + string.Join(", ", Qualities) + ".");
            var labels = Bool(p, "labels");
            if (!hour.HasValue && w == null && q == null && !labels.HasValue) throw new ArgumentException("Give an hour, a weather, a quality or labels.");
            plant.Environment(hour, w, q, labels);
            var parts = new List<string>();
            if (hour.HasValue) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.#} h", hour.Value));
            if (w != null) parts.Add(w.ToLowerInvariant() + " weather");
            if (q != null) parts.Add(q.ToLowerInvariant() + " quality");
            if (labels.HasValue) parts.Add(labels.Value ? "the tags of every item" : "the tags of the selected items only");
            return Json(new JObject { ["success"] = true, ["message"] = "The 3D window now shows " + string.Join(", ", parts) + "." });
        }

        static string Select(Plant3D plant, JObject p)
        {
            var tags = List(p["tags"]);
            plant.Select(tags.ToArray());
            return Json(new JObject
            {
                ["success"] = true,
                ["message"] = tags.Count == 0 ? "The selection is clear." : "Selected " + string.Join(", ", tags) + " in the flowsheet" + (plant.IsOpen ? " and in the 3D window." : ".")
            });
        }

        static string Highlight(Plant3D plant, JObject p)
        {
            var tags = List(p["tags"]);
            var color = Str(p, "color", "#e8590c");
            plant.Highlight(color, tags.ToArray());
            return Json(new JObject
            {
                ["success"] = true,
                ["message"] = tags.Count == 0 ? "The 3D window does not mark any object now." : "The 3D window marks " + string.Join(", ", tags) + " in " + color + " until the next mark."
            });
        }

        static string Pin(Plant3D plant, JObject p)
        {
            var tag = Str(p, "tag", "").Trim();
            if (tag == "") throw new ArgumentException("Give the tag of the object to pin.");
            var text = Str(p, "text", null);
            var remove = Bool(p, "remove") ?? false;
            plant.Pin(tag, remove ? null : (text ?? tag), Str(p, "color", "#c92a2a"));
            return Json(new JObject
            {
                ["success"] = true,
                ["message"] = remove ? "The pin over " + tag + " is gone." : "A pin over " + tag + " reads '" + (text ?? tag) + "'" + (plant.IsOpen ? "." : "; the 3D window shows it when it opens.")
            });
        }

        static string ClearPins(Plant3D plant)
        {
            plant.ClearPins();
            return Json(new JObject { ["success"] = true, ["message"] = "All pins are gone." });
        }

        // --- the arrangement of the equipment ------------------------------------------------------------

        /// <summary>A footprint on the plant plan, mm: what it is and its rectangle.</summary>
        sealed class Footprint
        {
            public string Tag;
            public double X0, Y0, X1, Y1;

            public bool Overlaps(Footprint o) => X0 < o.X1 && o.X0 < X1 && Y0 < o.Y1 && o.Y0 < Y1;
        }

        /// <summary>The footprint of every item of equipment, from the plant model (its envelope turned with it).</summary>
        static List<Footprint> Footprints(Plant3D plant)
        {
            var list = new List<Footprint>();
            var model = SceneBuilder.Model(plant.Flowsheet);
            foreach (var e in model.Equipment)
            {
                if (e.IsInstrument || e.Envelope == null) continue;
                var quarter = ((e.Rotation % 180) + 180) % 180 == 90;
                var hx = quarter ? e.Envelope.HalfY : e.Envelope.HalfX;
                var hy = quarter ? e.Envelope.HalfX : e.Envelope.HalfY;
                if (hx <= 0 || hy <= 0) continue;
                list.Add(new Footprint { Tag = e.Tag ?? e.Name, X0 = e.Origin.X - hx, Y0 = e.Origin.Y - hy, X1 = e.Origin.X + hx, Y1 = e.Origin.Y + hy });
            }
            return list;
        }

        /// <summary>The items of equipment that overlap another one, as "A overlaps B".</summary>
        static JArray EquipmentClashes(List<Footprint> prints, string only = null)
        {
            var found = new JArray();
            for (var i = 0; i < prints.Count; i++)
                for (var j = i + 1; j < prints.Count; j++)
                {
                    if (only != null && prints[i].Tag != only && prints[j].Tag != only) continue;
                    if (prints[i].Overlaps(prints[j])) found.Add(prints[i].Tag + " overlaps " + prints[j].Tag);
                }
            return found;
        }

        /// <summary>The equipment an object of the site stands on or crosses.</summary>
        static JArray SiteClashes(List<Footprint> prints, SiteLayout.Building b)
        {
            var found = new JArray();
            foreach (var f in prints)
                if (SiteLayout.Touches(b, f.X0, f.Y0, f.X1, f.Y1)) found.Add(SiteCatalog.NameOf(b.Kind) + " " + b.Id + " touches " + f.Tag);
            return found;
        }

        static JObject Location(Plant3D plant, string tag)
        {
            var at = plant.Where(tag);
            return new JObject { ["tag"] = at.Tag, ["x_m"] = R(at.X), ["y_m"] = R(at.Y), ["z_m"] = R(at.Z), ["rotation_deg"] = at.Rotation };
        }

        /// <summary>An answer to a change, with the overlaps of the equipment that the change left.</summary>
        static JObject Changed(Plant3D plant, string message, string tag = null)
        {
            var a = new JObject { ["success"] = true, ["message"] = message };
            string only = null;
            if (tag != null)
            {
                a["now"] = Location(plant, tag);
                only = (string)a["now"]["tag"];
            }
            var clashes = EquipmentClashes(Footprints(plant), only);
            if (clashes.Count > 0)
            {
                a["overlaps"] = clashes;
                a["warning"] = "Some equipment overlaps: move it apart, or undo.";
            }
            return a;
        }

        static int Quarter(double degrees)
        {
            var q = (int)Math.Round(degrees / 90.0) * 90;
            return ((q % 360) + 360) % 360;
        }

        static double Need(JObject p, string key, string what)
        {
            var v = Num(p, key);
            if (!v.HasValue) throw new ArgumentException("Give " + what + " ('" + key + "').");
            return v.Value;
        }

        static string NeedTag(JObject p)
        {
            var tag = Str(p, "tag", "").Trim();
            if (tag == "") throw new ArgumentException("Give the tag of the equipment ('tag').");
            return tag;
        }

        static string Place(Plant3D plant, JObject p)
        {
            var tag = NeedTag(p);
            var at = plant.Where(tag);
            var rot = Num(p, "rotation").HasValue ? Quarter(Num(p, "rotation").Value) : at.Rotation;
            plant.Place(tag, Need(p, "x", "the place east, m"), Need(p, "y", "the place north, m"), Num(p, "z") ?? at.Z, rot);
            return Json(Changed(plant, "Moved " + tag + ".", tag));
        }

        static string Move(Plant3D plant, JObject p)
        {
            var tag = NeedTag(p);
            double dx = Num(p, "dx") ?? 0, dy = Num(p, "dy") ?? 0, dz = Num(p, "dz") ?? 0;
            if (dx == 0 && dy == 0 && dz == 0) throw new ArgumentException("Give a distance: dx (east), dy (north) or dz (up), m.");
            plant.Move(tag, dx, dy, dz);
            return Json(Changed(plant, string.Format(CultureInfo.InvariantCulture, "Moved {0} by {1:0.##} m east, {2:0.##} m north and {3:0.##} m up.", tag, dx, dy, dz), tag));
        }

        static string Turn(Plant3D plant, JObject p)
        {
            var tag = NeedTag(p);
            var deg = Quarter(Num(p, "degrees") ?? 90);
            if (deg == 0) throw new ArgumentException("The equipment turns by quarter turns: 90, 180 or 270 degrees.");
            plant.Turn(tag, deg);
            return Json(Changed(plant, "Turned " + tag + " by " + deg + " degrees.", tag));
        }

        static string ResetLayout(Plant3D plant, JObject p)
        {
            var tags = List(p["tags"]);
            plant.ResetLayout(tags.ToArray());
            return Json(Changed(plant, tags.Count == 0
                ? "Every item of equipment is back where the flowsheet drawing places it."
                : string.Join(", ", tags) + " went back where the flowsheet drawing places them."));
        }

        static string Palette(Plant3D plant)
        {
            var list = new JArray();
            foreach (var e in plant.Palette().OfType<JObject>())
            {
                var type = (string)e["objectType"] ?? "";
                if (type.StartsWith(SiteLayout.Prefix, StringComparison.Ordinal)) continue;
                var row = new JObject { ["group"] = e["group"], ["name"] = e["name"], ["type"] = type };
                if (e["external"] != null) row["type"] = (string)e["external"];
                list.Add(row);
            }
            return Json(new JObject { ["success"] = true, ["units"] = list });
        }

        static string Add(Plant3D plant, JObject p)
        {
            var type = Str(p, "type", "").Trim();
            var tag = Str(p, "tag", "").Trim();
            if (type == "") throw new ArgumentException("Give the type of the unit operation ('type', from the palette route).");
            if (tag == "") throw new ArgumentException("Give the tag of the new unit operation ('tag').");
            var x = Need(p, "x", "the place east, m");
            var y = Need(p, "y", "the place north, m");
            var rot = Quarter(Num(p, "rotation") ?? 0);
            var palette = plant.Palette().OfType<JObject>().ToList();
            var external = palette.FirstOrDefault(e => e["external"] != null
                && (string.Equals((string)e["external"], type, StringComparison.OrdinalIgnoreCase) || string.Equals((string)e["name"], type, StringComparison.OrdinalIgnoreCase)));
            var builtin = palette.FirstOrDefault(e => e["external"] == null
                && (string.Equals((string)e["objectType"], type, StringComparison.OrdinalIgnoreCase) || string.Equals((string)e["name"], type, StringComparison.OrdinalIgnoreCase)));
            string made;
            if (external != null) made = plant.AddExtension((string)external["external"], tag, x, y, 0, rot);
            else if (builtin != null && !((string)builtin["objectType"] ?? "").StartsWith(SiteLayout.Prefix, StringComparison.Ordinal)) made = plant.Add((string)builtin["objectType"], tag, x, y, 0, rot);
            else throw new ArgumentException("'" + type + "' is not a unit operation of the palette (see the palette route).");
            return Json(Changed(plant, "Added " + made + ". Connect its streams in the flowsheet before solving it.", made));
        }

        // --- the site ------------------------------------------------------------------------------------

        /// <summary>The most site objects inspect lists; a larger site is found with site_list.</summary>
        const int InspectListMax = 20;

        /// <summary>The most rows one site_list returns.</summary>
        const int SiteListMax = 60;

        /// <summary>One object of the site, short: id, name, category, place (m) and, for a line or an area, its bounds.</summary>
        static JObject SiteRow(SiteLayout.Building o)
        {
            var row = new JObject
            {
                ["id"] = o.Id,
                ["name"] = SiteCatalog.NameOf(o.Kind),
                ["category"] = SiteCatalog.Find(o.Kind)?.Category ?? "",
                ["x_m"] = R(o.X / 1000.0),
                ["y_m"] = R(o.Y / 1000.0)
            };
            if (o.Points != null && o.Points.Count > 1)
                row["bounds_m"] = new JArray(R(o.Points.Min(q => q[0]) / 1000.0), R(o.Points.Min(q => q[1]) / 1000.0),
                    R(o.Points.Max(q => q[0]) / 1000.0), R(o.Points.Max(q => q[1]) / 1000.0));
            else if (o.Rot != 0) row["rotation_deg"] = o.Rot;
            return row;
        }

        /// <summary>The rectangle an object of the site covers on the plan, mm: its turned footprint, or the bounds of its points.</summary>
        static double[] Bounds(SiteLayout.Building b)
        {
            if (b.Points != null && b.Points.Count > 0)
                return new[] { b.Points.Min(q => q[0]), b.Points.Min(q => q[1]), b.Points.Max(q => q[0]), b.Points.Max(q => q[1]) };
            var e = SiteCatalog.Find(b.Kind);
            var k = 500.0 * (b.Scale > 0 ? b.Scale : 1);
            double w = (e?.W ?? 1) * k, d = (e?.D ?? 1) * k, a = b.Rot * Math.PI / 180.0;
            double hx = Math.Abs(Math.Cos(a)) * w + Math.Abs(Math.Sin(a)) * d;
            double hy = Math.Abs(Math.Sin(a)) * w + Math.Abs(Math.Cos(a)) * d;
            return new[] { b.X - hx, b.Y - hy, b.X + hx, b.Y + hy };
        }

        /// <summary>
        /// Adds to an answer the other objects of the site that a new or moved one covers (trees on
        /// a new parking lot, a car on a new road), with their ids, so they can be taken away.
        /// </summary>
        static void AddSiteOverlaps(Plant3D plant, SiteLayout.Building b, JObject answer)
        {
            var r = Bounds(b);
            var others = plant.Site.Objects().Where(o => o.Id != b.Id && SiteLayout.Touches(o, r[0], r[1], r[2], r[3])).ToList();
            if (others.Count == 0) return;
            answer["overlaps_site"] = new JArray(others.Take(40).Select(o => (JToken)new JObject { ["id"] = o.Id, ["name"] = SiteCatalog.NameOf(o.Kind) }));
            if (others.Count > 40) answer["overlaps_site_more"] = others.Count - 40;
            answer["overlaps_note"] = "These objects of the site lie on the new one (a road meeting another road is expected). Take away the ones in the way with site_remove by their ids, or move them with site_place; site_remove with a rectangle would take the new object too.";
        }

        static string SiteList(Plant3D plant, JObject p)
        {
            var cat = Str(p, "category", "").Trim();
            var kind = Str(p, "kind", "").Trim();
            var name = Str(p, "name", "").Trim();
            var near = p["near"] as JArray;
            var radius = Num(p, "radius") ?? 20.0;
            var rect = p["rect"] as JArray;
            IEnumerable<SiteLayout.Building> list = plant.Site.Objects();
            if (cat != "") list = list.Where(o => string.Equals(SiteCatalog.Find(o.Kind)?.Category, cat, StringComparison.OrdinalIgnoreCase));
            if (kind != "") list = list.Where(o => string.Equals(o.Kind, kind, StringComparison.OrdinalIgnoreCase));
            if (name != "") list = list.Where(o => SiteCatalog.NameOf(o.Kind).IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            if (near != null)
            {
                if (near.Count != 2) throw new ArgumentException("'near' is [x, y], m.");
                double nx = (double)near[0] * 1000.0, ny = (double)near[1] * 1000.0, rr = radius * 1000.0;
                list = list.Where(o => SiteLayout.Touches(o, nx - rr, ny - rr, nx + rr, ny + rr));
            }
            if (rect != null)
            {
                if (rect.Count != 4) throw new ArgumentException("A rectangle is [x0, y0, x1, y1], m.");
                double x0 = (double)rect[0] * 1000.0, y0 = (double)rect[1] * 1000.0, x1 = (double)rect[2] * 1000.0, y1 = (double)rect[3] * 1000.0;
                list = list.Where(o => SiteLayout.Touches(o, x0, y0, x1, y1));
            }
            var found = list.ToList();
            return Json(new JObject
            {
                ["success"] = true,
                ["count"] = found.Count,
                ["objects"] = new JArray(found.Take(SiteListMax).Select(o => (JToken)SiteRow(o))),
                ["more"] = found.Count > SiteListMax ? found.Count - SiteListMax : 0
            });
        }

        /// <summary>
        /// Until the site is first changed, the window draws a site of its own; this asks the open
        /// window for it as objects, so a change keeps it. A closed window can't, so the change waits.
        /// </summary>
        static void EnsureAdopted(Plant3D plant)
        {
            var fs = plant.Flowsheet;
            if (SiteLayout.LoadSite(fs).Adopted) return;
            if (!plant.IsOpen)
                throw new Plant3DException("The site around this plant is still the one the 3D window draws by itself. Open the 3D window first (dwsim_3d_open), so it hands that site over as objects you can change.");
            plant.Link.Send(SceneProtocol.Message(SceneProtocol.SiteAdoptAsk));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 15 && !SiteLayout.LoadSite(fs).Adopted) System.Threading.Thread.Sleep(200);
            if (!SiteLayout.LoadSite(fs).Adopted) throw new Plant3DException("The 3D window did not hand its site over within 15 s; try again.");
        }

        static string Catalog(Plant3D plant, JObject p)
        {
            var cat = Str(p, "category", "").Trim();
            var shape = Str(p, "shape", "").Trim().ToLowerInvariant();
            var rows = new JArray();
            foreach (var e in plant.Site.Catalog().OfType<JObject>())
            {
                if (cat != "" && !string.Equals((string)e["cat"], cat, StringComparison.OrdinalIgnoreCase)) continue;
                if (shape != "" && (string)e["shape"] != shape) continue;
                rows.Add(new JObject
                {
                    ["kind"] = e["kind"], ["name"] = e["name"], ["category"] = e["cat"], ["shape"] = e["shape"],
                    ["size_m"] = new JArray(e["w"], e["d"], e["h"]), ["cost_usd"] = e["cost"], ["per"] = e["unit"]
                });
            }
            return Json(new JObject
            {
                ["success"] = true,
                ["categories"] = new JArray(SiteCatalog.Categories.Select(c => (JToken)c)),
                ["shapes"] = "point objects take x and y; lines (roads, fences, hedges) and areas (paving, grass, woods, parking lots) take points",
                ["kinds"] = rows
            });
        }

        static List<double[]> Points(JToken token)
        {
            var list = new List<double[]>();
            var arr = token as JArray;
            if (arr == null) return list;
            foreach (var t in arr)
            {
                var pa = t as JArray;
                if (pa == null || pa.Count < 2) throw new ArgumentException("Each point is [x, y], m.");
                list.Add(new[] { (double)pa[0], (double)pa[1] });
            }
            return list;
        }

        static SiteLayout.Building SiteObject(Plant3D plant, string id)
        {
            return plant.Site.Objects().FirstOrDefault(b => b.Id == id);
        }

        static string SiteAdd(Plant3D plant, JObject p)
        {
            var kind = Str(p, "kind", "").Trim();
            var e = SiteCatalog.Find(kind);
            if (e == null) throw new ArgumentException("'" + kind + "' is not a kind of the site catalog (see the catalog route).");
            EnsureAdopted(plant);
            var before = (double?)plant.Site.Budget()["total"] ?? 0;
            string id;
            if (e.Shape == SiteCatalog.Shape.Point)
            {
                id = plant.Site.Add(kind, Need(p, "x", "the place east, m"), Need(p, "y", "the place north, m"),
                    (int)Math.Round(Num(p, "rotation") ?? 0), Num(p, "scale") ?? 1.0, Str(p, "variant", null));
            }
            else
            {
                var flat = Points(p["points"]).SelectMany(q => q).ToArray();
                id = e.Shape == SiteCatalog.Shape.Line ? plant.Site.AddLine(kind, flat) : plant.Site.AddArea(kind, flat);
            }
            var b = SiteObject(plant, id);
            var budget = plant.Site.Budget();
            var a = new JObject
            {
                ["success"] = true,
                ["id"] = id,
                ["message"] = "Built " + e.Name.ToLowerInvariant() + " " + id + ".",
                ["cost_usd"] = b != null ? Math.Round(SiteCatalog.CostOf(b)) : 0,
                ["site_budget_usd"] = budget["total"],
                ["budget_change_usd"] = Math.Round(((double?)budget["total"] ?? 0) - before)
            };
            if (b != null)
            {
                AddSiteOverlaps(plant, b, a);
                var clashes = SiteClashes(Footprints(plant), b);
                if (clashes.Count > 0)
                {
                    a["touches"] = clashes;
                    a["warning"] = e.Shape == SiteCatalog.Shape.Point
                        ? "The object stands on equipment: move it (site_place) or take it away (site_remove)."
                        : "The line or area crosses equipment. Paving under the plant is fine, but a fence or a road through it is not.";
                }
            }
            return Json(a);
        }

        static string SiteRemove(Plant3D plant, JObject p)
        {
            var ids = List(p["ids"]);
            var rect = p["rect"] as JArray;
            if (ids.Count == 0 && rect == null) throw new ArgumentException("Give the ids of the site objects ('ids') or a rectangle ('rect': [x0, y0, x1, y1], m).");
            EnsureAdopted(plant);
            var gone = new List<string>();
            if (ids.Count > 0)
            {
                plant.Site.Remove(ids.ToArray());
                gone.AddRange(ids);
            }
            if (rect != null)
            {
                if (rect.Count != 4) throw new ArgumentException("A rectangle is [x0, y0, x1, y1], m.");
                gone.AddRange(plant.Site.RemoveInside((double)rect[0], (double)rect[1], (double)rect[2], (double)rect[3]));
            }
            var n = gone.Distinct().Count();
            return Json(new JObject
            {
                ["success"] = true,
                ["removed"] = new JArray(gone.Distinct().Select(i => (JToken)i)),
                ["message"] = n == 0 ? "The rectangle did not touch any object of the site; the equipment always stays." : "Took " + n + " objects of the site away.",
                ["site_budget_usd"] = plant.Site.Budget()["total"]
            });
        }

        static string SitePlace(Plant3D plant, JObject p)
        {
            var id = Str(p, "id", "").Trim();
            var b = SiteObject(plant, id);
            if (b == null) throw new ArgumentException("There is no object of the site '" + id + "' (see inspect for the ids).");
            var x = Num(p, "x") ?? b.X / 1000.0;
            var y = Num(p, "y") ?? b.Y / 1000.0;
            var rot = Num(p, "rotation").HasValue ? (int)Math.Round(Num(p, "rotation").Value) : b.Rot;
            plant.Site.Place(id, x, y, Num(p, "z") ?? b.Z / 1000.0, rot);
            var now = SiteObject(plant, id);
            var a = new JObject { ["success"] = true, ["message"] = "Moved " + id + "." };
            if (now != null)
            {
                a["now"] = new JObject { ["id"] = id, ["x_m"] = R(now.X / 1000.0), ["y_m"] = R(now.Y / 1000.0), ["rotation_deg"] = now.Rot };
                AddSiteOverlaps(plant, now, a);
                var clashes = SiteClashes(Footprints(plant), now);
                if (clashes.Count > 0) a["touches"] = clashes;
            }
            return Json(a);
        }

        /// <summary>A flat terrain over the plant and its site with 40 m all round, at the finest cell that fits.</summary>
        static Plant3DTerrain NewTerrain(Plant3D plant)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            Action<double, double> take = (x, y) => { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); };
            foreach (var f in Footprints(plant)) { take(f.X0, f.Y0); take(f.X1, f.Y1); }
            foreach (var b in plant.Site.Objects())
            {
                take(b.X, b.Y);
                if (b.Points != null) foreach (var q in b.Points) take(q[0], q[1]);
            }
            if (x0 > x1) { x0 = -50000; y0 = -50000; x1 = 50000; y1 = 50000; }
            var margin = 40000.0;
            double w = (x1 - x0 + 2 * margin) / 1000.0, d = (y1 - y0 + 2 * margin) / 1000.0;
            foreach (var cell in new[] { 1.0, 2.0, 5.0, 10.0 })
                if ((w / cell + 1) * (d / cell + 1) <= SiteLayout.MaxTerrainCells)
                    return plant.Site.NewTerrain((x0 - margin) / 1000.0, (y0 - margin) / 1000.0, w, d, cell);
            throw new Plant3DException("The site is too large for a terrain.");
        }

        static string Terrain(Plant3D plant, JObject p)
        {
            var action = Str(p, "action", "").Trim().ToLowerInvariant();
            if (action == "clear")
            {
                plant.Site.ClearTerrain();
                return Json(new JObject { ["success"] = true, ["message"] = "The ground is flat again.", ["site_budget_usd"] = plant.Site.Budget()["total"] });
            }
            if (action != "raise" && action != "lower" && action != "level" && action != "water")
                throw new ArgumentException("The action is raise, lower, level, water or clear.");
            var x = Need(p, "x", "the centre east, m");
            var y = Need(p, "y", "the centre north, m");
            var radius = Need(p, "radius", "the radius, m");
            if (radius <= 0 || radius > 500) throw new ArgumentException("The radius goes from above 0 to 500 m.");
            var t = plant.Site.EditTerrain() ?? NewTerrain(plant);
            if (action == "raise") t.Raise(x, y, radius, Need(p, "height", "how much to raise, m"));
            else if (action == "lower") t.Lower(x, y, radius, Need(p, "height", "how much to lower, m"));
            else if (action == "level") t.Level(x, y, radius, Num(p, "height") ?? 0);
            else t.Water(x, y, radius);
            t.Apply();
            var budget = plant.Site.Budget();
            var earth = (budget["items"] as JArray ?? new JArray()).OfType<JObject>().FirstOrDefault(i => (string)i["cat"] == SiteCatalog.Earthworks);
            return Json(new JObject
            {
                ["success"] = true,
                ["message"] = "The terrain changed (" + action + string.Format(CultureInfo.InvariantCulture, " round {0:0.#}, {1:0.#} m, radius {2:0.#} m).", x, y, radius),
                ["earthworks_m3"] = earth?["count"],
                ["site_budget_usd"] = budget["total"]
            });
        }
    }
}
