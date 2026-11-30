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
    /// open window), <c>select</c>, <c>highlight</c>, <c>pin</c> and <c>clear_pins</c>. A picture
    /// comes back under <c>_images</c>, which the assistant hands to the model as an image; every
    /// answer also says in words what the picture shows, for a model that can't see it.
    /// </remarks>
    public static class Plant3DRoutes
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
                    case "open": return Open(plant, payload);
                    case "close": return Close(plant);
                    case "look": return Look(plant, payload);
                    case "view": return View(plant, payload);
                    case "env": return Env(plant, payload);
                    case "select": return Select(plant, payload);
                    case "highlight": return Highlight(plant, payload);
                    case "pin": return Pin(plant, payload);
                    case "clear_pins": return ClearPins(plant);
                    default: return Fail("unknown_route", "No 3D route named '" + route + "'. Routes: inspect, open, close, look, view, env, select, highlight, pin, clear_pins.");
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
                    ["built_by_the_user"] = SiteLayout.LoadSite(fs).Adopted,
                    ["by_category"] = byCategory,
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
                ["highlighted"] = new JArray(plant.Highlighted().Select(id => (JToken)Tag(plant, id))),
                ["pins"] = pins,
                ["views"] = new JArray(Views.Select(v => (JToken)v)),
                ["weathers"] = new JArray(Weathers.Select(v => (JToken)v)),
                ["qualities"] = new JArray(Qualities.Select(v => (JToken)v))
            };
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
    }
}
