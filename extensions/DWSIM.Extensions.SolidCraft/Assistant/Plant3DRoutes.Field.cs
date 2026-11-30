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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DWSIM.Extensions.SolidCraft.Viewer3D;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Assistant
{
    /// <summary>
    /// The field operator and the flyby video over the assistant's HTTP API, under the same
    /// <c>/api/ext/plant3d/</c> prefix as the rest of the 3D window.
    /// </summary>
    /// <remarks>
    /// Field routes: <c>field_items</c>, <c>field_add_valve</c>, <c>field_valve_effect</c>,
    /// <c>field_add_gauge</c>, <c>field_add_area</c>, <c>field_area_needs</c>, <c>field_remove</c>,
    /// <c>field_readings</c>, <c>walks</c>, <c>radio_to_field</c> and <c>station_status</c>. The
    /// routes declare the field and read it, and they never turn a valve: the trainee and the
    /// instructor operate the plant. Flyby routes: <c>flyby</c> starts a recording in the background
    /// and returns a run id, and <c>flyby_status</c> and <c>flyby_abort</c> follow it.
    /// </remarks>
    public static partial class Plant3DRoutes
    {
        /// <summary>The kinds of a PPE area.</summary>
        public static readonly string[] AreaKinds = { "h2s", "noise", "other" };

        /// <summary>The protective equipment the field operator can take.</summary>
        public static readonly string[] PpeItems = { "helmet", "glasses", "vest", "gloves", "h2s", "ears" };

        static string FieldRoute(Plant3D plant, string route, JObject p)
        {
            switch (route)
            {
                case "field_items": return Json(FieldItemsOf(plant));
                case "field_add_valve": return FieldAddValve(plant, p);
                case "field_valve_effect": return FieldValveEffect(plant, p);
                case "field_add_gauge": return FieldAddGauge(plant, p);
                case "field_add_area": return FieldAddArea(plant, p);
                case "field_area_needs": return FieldAreaNeeds(plant, p);
                case "field_remove": return FieldRemove(plant, p);
                case "field_readings": return Json(FieldReadings(plant));
                case "walks": return Json(WalksOf(plant, Str(p, "tag", null)));
                case "radio_to_field": return RadioToField(plant, p);
                case "station_status": return Json(new JObject { ["success"] = true, ["station"] = StationOf(plant) });
                case "flyby": return FlybyStart(plant, p);
                case "flyby_status": return FlybyStatus(Str(p, "run_id", ""));
                case "flyby_abort": return FlybyAbort(Str(p, "run_id", ""));
                default: return null;
            }
        }

        static readonly string[] FieldRouteNames =
        {
            "field_items", "field_add_valve", "field_valve_effect", "field_add_gauge", "field_add_area", "field_area_needs", "field_remove",
            "field_readings", "walks", "radio_to_field", "station_status", "flyby", "flyby_status", "flyby_abort"
        };

        // --- the field items ------------------------------------------------------------------------

        static string FieldTag(JObject p)
        {
            var tag = (Str(p, "tag", "") ?? "").Trim();
            if (tag == "") throw new ArgumentException("give the tag of the field item ('tag')");
            return tag;
        }

        /// <summary>A dial value with the digits a dial shows (4 significant decimals at most), or the token as it is.</summary>
        static JToken Dial(JToken t)
        {
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return t;
            var v = (double)t;
            if (double.IsNaN(v) || double.IsInfinity(v)) return null;
            var digits = Math.Abs(v) >= 1000 ? 1 : Math.Abs(v) >= 10 ? 2 : Math.Abs(v) >= 1 ? 3 : 4;
            return Math.Round(v, digits);
        }

        static JArray PlaceM(double[] mm) => mm != null && mm.Length >= 2 ? new JArray(R(mm[0] / 1000.0), R(mm[1] / 1000.0)) : null;

        static JObject FieldItemsOf(Plant3D plant)
        {
            var fs = plant.Flowsheet;
            var items = plant.Field.Items();
            var readings = FieldOperations.Readings(fs);
            var scene = FieldOperations.SceneInfo(fs);

            var flowsheetValves = new JArray(scene["valves"].OfType<JObject>().Select(v => (JToken)new JObject
            {
                ["tag"] = (string)v["tag"],
                ["kind"] = (string)v["kind"] == "control" ? "control valve: in the field only its hand bypass turns" : "manual valve: it turns in the field",
                ["opening_pct"] = readings["valves"]?[(string)v["id"]],
                ["bypass_pct"] = readings["bypass"]?[(string)v["id"]]
            }));
            var flowsheetGauges = new JArray(scene["gauges"].OfType<JObject>().Where(g => (string)g["kind"] != "field").Select(g => (JToken)new JObject
            {
                ["tag"] = (string)g["tag"],
                ["kind"] = (string)g["kind"],
                ["on"] = Tag(plant, (string)g["at"]),
                ["units"] = (string)g["units"],
                ["scale"] = new JArray(g["min"], g["max"]),
                ["shows"] = Dial(readings["gauges"]?[(string)g["id"]])
            }));

            var valves = new JArray(items.Valves.Select(v => (JToken)new JObject
            {
                ["tag"] = v.Tag ?? v.Id,
                ["stands_by"] = v.At != null ? Tag(plant, v.At) : null,
                ["place_m"] = PlaceM(v.Place),
                ["size_mm"] = v.Size,
                ["opening_pct"] = v.Opening,
                ["effects"] = new JArray(v.Effects.Select(e => (JToken)new JObject
                {
                    ["object"] = Tag(plant, e.Object), ["property"] = e.Property, ["closed_si"] = e.Closed, ["open_si"] = e.Open
                })),
                ["note"] = v.Effects.Count == 0 ? "this valve does not move anything yet: give it an effect with dwsim_3d_field_valve_effect" : null
            }));
            var gauges = new JArray(items.Gauges.Select(g => (JToken)new JObject
            {
                ["tag"] = g.Tag ?? g.Id,
                ["reads"] = Tag(plant, g.Object) + " / " + g.Property,
                ["units"] = g.Units,
                ["scale"] = new JArray(g.Min, g.Max),
                ["divisions"] = g.Divisions,
                ["place_m"] = PlaceM(g.Place),
                ["shows"] = Dial(readings["gauges"]?[g.Id])
            }));
            var areas = new JArray(items.Areas.Select(a => (JToken)new JObject
            {
                ["name"] = a.Name ?? a.Id,
                ["kind"] = a.Kind,
                ["around"] = a.At != null ? Tag(plant, a.At) : null,
                ["place_m"] = PlaceM(a.Place),
                ["radius_m"] = a.Radius,
                ["asks_for"] = new JArray(a.Needs())
            }));

            return new JObject
            {
                ["success"] = true,
                ["window_open"] = plant.IsOpen,
                ["flowsheet_valves"] = flowsheetValves,
                ["flowsheet_gauges"] = flowsheetGauges,
                ["field_valves"] = valves,
                ["field_gauges"] = gauges,
                ["ppe_areas"] = areas,
                ["ppe_items"] = new JArray(PpeItems),
                ["note"] = "The field operator turns the flowsheet's manual valves, the hand bypass of its control valves and the field valves, and reads the flowsheet's "
                    + "indicators and the field gauges. The field valves, gauges and PPE areas exist only in the field and are kept in the simulation file."
            };
        }

        static string FieldAddValve(Plant3D plant, JObject p)
        {
            var tag = FieldTag(p);
            var by = Str(p, "stands_by", null);
            var x = Num(p, "x");
            var y = Num(p, "y");
            if (by == null && !(x.HasValue && y.HasValue)) throw new ArgumentException("give the object the valve stands by (stands_by), or its place (x and y, m)");
            if (plant.Flowsheet.GetFlowsheetSimulationObject(tag) != null)
                throw new ArgumentException("'" + tag + "' is the tag of an object of the flowsheet; a field valve needs a tag of its own");
            var size = Num(p, "size_mm") ?? 50;
            if (!(size > 0) || size > 2000) throw new ArgumentException("the size of a field valve lies between 1 and 2000 mm");
            plant.Field.AddValve(tag, by, x, y, size);
            var a = FieldItemsOf(plant);
            a["message"] = "The field valve " + tag + " stands " + (by != null ? "by " + by : "at (" + R(x.Value) + ", " + R(y.Value) + ") m")
                + ". It does not move anything until it gets an effect (dwsim_3d_field_valve_effect).";
            return Json(a);
        }

        static string FieldValveEffect(Plant3D plant, JObject p)
        {
            var valve = Str(p, "valve", null);
            if (string.IsNullOrWhiteSpace(valve)) throw new ArgumentException("name the field valve (valve)");
            var obj = Str(p, "object", null);
            var property = Str(p, "property", null);
            var closed = Num(p, "closed");
            var open = Num(p, "open");
            if (string.IsNullOrWhiteSpace(obj) || string.IsNullOrWhiteSpace(property) || !closed.HasValue || !open.HasValue)
                throw new ArgumentException("give the object, its property and its values closed and fully open (SI)");
            property = PropertyId(plant, obj, property);
            var target = plant.Flowsheet.SimulationObjects[plant.IdOf(obj)];
            var now = FieldOperations.Read(target, property);
            plant.Field.ValveEffect(valve, obj, property, closed.Value, open.Value);
            var a = FieldItemsOf(plant);
            a["message"] = "Turning " + valve + " from closed to fully open moves " + obj + " / " + property + " from " + closed.Value + " to " + open.Value + " (SI)."
                + (double.IsNaN(now) ? " The property does not read as a number now: check its name with the object's properties." : " It is " + Math.Round(now, 6) + " now.");
            return Json(a);
        }

        /// <summary>
        /// The property id a field item reads (such as PROP_MS_1), from the id itself or from its
        /// name as DWSIM shows it (such as "Pressure"). When neither one matches, the call fails
        /// with some of the object's ids.
        /// </summary>
        static string PropertyId(Plant3D plant, string obj, string property)
        {
            var o = plant.Flowsheet.SimulationObjects[plant.IdOf(obj)];
            string[] ids;
            try { ids = o.GetProperties(DWSIM.Interfaces.Enums.PropertyType.ALL) ?? new string[0]; }
            catch (Exception) { ids = new string[0]; }
            if (ids.Contains(property)) return property;
            var extra = o.ExtraProperties as IDictionary<string, object>;
            if (extra != null && extra.ContainsKey(property)) return property;
            Func<string, string, string> name = (id, locale) =>
            {
                try { return locale == null ? plant.Flowsheet.GetTranslatedString(id) : plant.Flowsheet.GetTranslatedString(id, locale); }
                catch (Exception) { return id; }
            };
            var wanted = property.Trim();
            var match = ids.Where(id => string.Equals(name(id, "en"), wanted, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name(id, null), wanted, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
            if (match.Count == 1) return match[0];
            var some = ids.Take(12).Select(id => id + " (" + name(id, "en") + ")");
            throw new ArgumentException("'" + property + "' isn't a property of " + obj
                + (match.Count > 1 ? " that names one property" : "") + "; give its id, such as " + string.Join(", ", some)
                + (ids.Length > 12 ? ", and " + (ids.Length - 12) + " more" : ""));
        }

        static string FieldAddGauge(Plant3D plant, JObject p)
        {
            var tag = FieldTag(p);
            var obj = Str(p, "object", null);
            var property = Str(p, "property", null);
            if (string.IsNullOrWhiteSpace(obj) || string.IsNullOrWhiteSpace(property)) throw new ArgumentException("give the object and the property the gauge reads");
            property = PropertyId(plant, obj, property);
            if (plant.Flowsheet.GetFlowsheetSimulationObject(tag) != null)
                throw new ArgumentException("'" + tag + "' is the tag of an object of the flowsheet; a field gauge needs a tag of its own");
            var min = Num(p, "min") ?? 0;
            var max = Num(p, "max") ?? 100;
            if (!(max > min)) throw new ArgumentException("the top of the scale (max) must lie above its bottom (min)");
            var divisions = (int)Math.Round(Num(p, "divisions") ?? 10);
            if (divisions < 2 || divisions > 50) throw new ArgumentException("a dial has between 2 and 50 divisions");
            var units = Str(p, "units", "") ?? "";
            plant.Field.AddGauge(tag, obj, property, units, min, max, divisions, Num(p, "x"), Num(p, "y"));
            var shows = plant.Field.GaugeValue(tag);
            var a = FieldItemsOf(plant);
            a["message"] = "The field gauge " + tag + " reads " + obj + " / " + property + (units != "" ? " in " + units : " in SI") + ", on a scale of " + min + " to " + max + ". "
                + (double.IsNaN(shows) ? "It does not read a number now: check the property name and the units." : "It shows " + Math.Round(shows, 3) + " now"
                    + (shows < min || shows > max ? ", which lies off its scale." : "."));
            return Json(a);
        }

        static string FieldAddArea(Plant3D plant, JObject p)
        {
            var name = Str(p, "name", null);
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("give the area a name");
            var kind = Pick(AreaKinds, Str(p, "kind", "other"));
            if (kind == null) throw new ArgumentException("the kind of a PPE area is h2s, noise or other");
            var radius = Num(p, "radius") ?? 5;
            if (!(radius > 0) || radius > 200) throw new ArgumentException("the radius of an area lies between 0 and 200 m");
            var around = Str(p, "around", null);
            var x = Num(p, "x");
            var y = Num(p, "y");
            if (around != null) plant.Field.AddArea(name, kind, around, radius);
            else if (x.HasValue && y.HasValue) plant.Field.AddAreaAt(name, kind, x.Value, y.Value, radius);
            else throw new ArgumentException("give the object the area lies around (around), or its centre (x and y, m)");
            var ppe = List(p["ppe"]);
            if (ppe.Count > 0) plant.Field.AreaNeeds(name, CheckPpe(ppe));
            var a = FieldItemsOf(plant);
            var made = plant.Field.Items().Areas.First(r => r.Name == name);
            a["message"] = "The PPE area " + name + " (" + kind + ", " + radius + " m) asks for " + (made.Needs().Count > 0 ? string.Join(", ", made.Needs()) : "only the basic equipment") + ".";
            return Json(a);
        }

        static string[] CheckPpe(List<string> ppe)
        {
            var bad = ppe.Where(i => Pick(PpeItems, i) == null).ToList();
            if (bad.Count > 0) throw new ArgumentException("unknown protective equipment: " + string.Join(", ", bad) + ". Items: " + string.Join(", ", PpeItems) + ".");
            return ppe.Select(i => Pick(PpeItems, i)).ToArray();
        }

        static string FieldAreaNeeds(Plant3D plant, JObject p)
        {
            var name = Str(p, "name", null);
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("name the PPE area");
            plant.Field.AreaNeeds(name, CheckPpe(List(p["ppe"])));
            var a = FieldItemsOf(plant);
            var area = plant.Field.Items().Areas.First(r => r.Name == name || r.Id == name);
            a["message"] = "The PPE area " + (area.Name ?? area.Id) + " asks for " + (area.Needs().Count > 0 ? string.Join(", ", area.Needs()) : "only the basic equipment") + ".";
            return Json(a);
        }

        static string FieldRemove(Plant3D plant, JObject p)
        {
            var tag = FieldTag(p);
            var items = plant.Field.Items();
            var known = items.Valves.Any(v => v.Id == tag || v.Tag == tag) || items.Gauges.Any(g => g.Id == tag || g.Tag == tag) || items.Areas.Any(r => r.Id == tag || r.Name == tag);
            if (!known) throw new ArgumentException("there is no field valve, field gauge or PPE area '" + tag + "' (the flowsheet's own valves and indicators stay)");
            plant.Field.Remove(tag);
            var a = FieldItemsOf(plant);
            a["message"] = tag + " is no longer in the field.";
            return Json(a);
        }

        static JObject FieldReadings(Plant3D plant)
        {
            var fs = plant.Flowsheet;
            var r = plant.Field.Readings();
            var items = plant.Field.Items();
            Func<JObject, Func<string, string>, JObject> byTag = (o, tagOf) =>
            {
                var a = new JObject();
                foreach (var kv in o ?? new JObject()) a[tagOf(kv.Key)] = Dial(kv.Value);
                return a;
            };
            Func<string, string> fieldOrObject = id =>
            {
                var g = items.Gauges.FirstOrDefault(x => x.Id == id);
                if (g != null) return g.Tag ?? g.Id;
                var v = items.Valves.FirstOrDefault(x => x.Id == id);
                if (v != null) return v.Tag ?? v.Id;
                return Tag(plant, id);
            };
            return new JObject
            {
                ["success"] = true,
                ["valve_opening_pct"] = byTag(r["valves"] as JObject, id => Tag(plant, id)),
                ["bypass_opening_pct"] = byTag(r["bypass"] as JObject, id => Tag(plant, id)),
                ["field_valve_opening_pct"] = byTag(r["fieldValves"] as JObject, fieldOrObject),
                ["gauges_in_dial_units"] = byTag(r["gauges"] as JObject, fieldOrObject),
                ["note"] = "These are the values the dials show now, which the field operator reads in the window; they come from the last calculation of the flowsheet."
            };
        }

        static JObject WalksOf(Plant3D plant, string tag)
        {
            var walks = plant.Walks();
            var rows = new JArray();
            foreach (var g in walks.GroupBy(w => w.Item))
            {
                var name = Tag(plant, g.Key);
                if (tag != null && !string.Equals(name, tag, StringComparison.OrdinalIgnoreCase) && g.Key != tag) continue;
                var last = g.OrderByDescending(w => w.When).First();
                rows.Add(new JObject
                {
                    ["item"] = name,
                    ["walks"] = g.Count(),
                    ["last_s"] = last.Seconds,
                    ["last_m"] = last.Meters,
                    ["last_by"] = last.Who,
                    ["last_when"] = last.When.ToString("yyyy-MM-dd HH:mm"),
                    ["fastest_s"] = g.Min(w => w.Seconds),
                    ["mean_s"] = Math.Round(g.Average(w => w.Seconds), 1)
                });
            }
            return new JObject
            {
                ["success"] = true,
                ["timed_walks"] = rows,
                ["doors"] = FieldOperations.Doors(plant.Flowsheet).Count,
                ["note"] = rows.Count == 0
                    ? "Nobody has timed a walk yet: in the window, the field operator starts the stopwatch at the control-room door and stops it at the item."
                    : "Each walk goes from the control-room door to the item; the HAZOP isolation times can use them."
            };
        }

        static JObject StationOf(Plant3D plant)
        {
            var s = plant.Field.StationStatus();
            var a = new JObject { ["running"] = s["running"] };
            if ((bool?)s["running"] == true)
            {
                a["port"] = s["port"];
                a["addresses"] = s["addresses"];
                a["field_operator_connected"] = s["connected"];
                if (s["name"] != null) a["field_operator"] = s["name"];
            }
            return a;
        }

        static string RadioToField(Plant3D plant, JObject p)
        {
            var text = (Str(p, "text", "") ?? "").Trim();
            if (text.Length == 0) throw new ArgumentException("a radio message needs some text");
            if (text.Length > 300) throw new ArgumentException("keep a radio message under 300 characters");
            var who = Str(p, "who", "Board") ?? "Board";
            var station = StationOf(plant);
            var reached = new JArray();
            if ((bool?)station["field_operator_connected"] == true)
            {
                plant.Field.RadioToField(text, who);
                reached.Add("the field station" + (station["field_operator"] != null ? " (" + station["field_operator"] + ")" : ""));
            }
            if (plant.IsOpen)
            {
                var m = SceneProtocol.Message(SceneProtocol.FieldRadio);
                m["text"] = text;
                m["who"] = who;
                plant.Link.Send(m);
                reached.Add("the 3D window on this computer");
            }
            if (reached.Count == 0)
                return Fail("nobody_listens", "Nobody is on the radio: the 3D window is closed and a field operator isn't connected to the field station.");
            return Json(new JObject
            {
                ["success"] = true,
                ["reached"] = reached,
                ["message"] = "\"" + text + "\" went out on the radio from " + who + " to " + string.Join(" and ", reached) + "."
            });
        }

        // --- the flyby ------------------------------------------------------------------------------

        sealed class FlybyRun
        {
            public readonly string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            public readonly DateTime Started = DateTime.Now;
            public string Avi;
            public string Video;
            public volatile bool Done;
            public volatile bool Aborted;
            public string Error;
            public Process Window;
            public int Units;
            public double Hold;
        }

        static readonly ConcurrentDictionary<string, FlybyRun> Flybys = new ConcurrentDictionary<string, FlybyRun>();

        static string FlybyStart(Plant3D plant, JObject p)
        {
            var busy = Flybys.Values.FirstOrDefault(r => !r.Done);
            if (busy != null) return Fail("busy", "A flyby is being recorded (run " + busy.Id + "); follow it with dwsim_3d_flyby_status or stop it with dwsim_3d_flyby_abort.");
            var hold = Num(p, "seconds_per_unit");
            if (hold.HasValue && (hold.Value < 1 || hold.Value > 30)) throw new ArgumentException("the camera stays between 1 and 30 s on each unit");
            var fps = (int)Math.Round(Num(p, "fps") ?? 30);
            if (fps != 24 && fps != 30 && fps != 60) throw new ArgumentException("a flyby is recorded at 24, 30 or 60 frames per second");
            var units = 0;
            try { units = ProcessOrder.Of(plant.Flowsheet).Count; } catch (Exception) { units = 0; }
            if (units == 0) return Fail("nothing_to_fly", "The flowsheet doesn't have unit operations for the camera to visit.");

            var run = new FlybyRun { Units = units, Hold = hold ?? 4.0 };
            var options = new FlybyRecorder.Options { Fps = fps, Hold = hold, Folder = Str(p, "folder", null), Started = w => run.Window = w };
            Flybys[run.Id] = run;
            try
            {
                run.Avi = FlybyRecorder.Record(plant.Flowsheet, options, file =>
                {
                    if (run.Aborted)
                    {
                        // the window was killed: the AVI and the MP4 made from it are both broken
                        foreach (var f in new[] { file, run.Avi, run.Avi == null ? null : Path.ChangeExtension(run.Avi, ".mp4") })
                            try { if (f != null && File.Exists(f)) File.Delete(f); } catch (Exception) { }
                        run.Video = null;
                    }
                    else
                    {
                        run.Video = file;
                        if (file == null) run.Error = "The recording window closed without a video; open the 3D window once to check that it starts on this computer.";
                    }
                    run.Done = true;
                });
            }
            catch (Exception ex)
            {
                run.Error = ex.Message;
                run.Done = true;
                return Fail("flyby", "The flyby did not start: " + ex.Message);
            }
            var expected = Math.Round(units * run.Hold + 15);
            return Json(new JObject
            {
                ["success"] = true,
                ["run_id"] = run.Id,
                ["units_in_tour"] = units,
                ["seconds_per_unit"] = hold.HasValue ? (JToken)hold.Value : "the window's own setting (4 s unless the user changed it)",
                ["video_length_s_about"] = expected,
                ["ffmpeg"] = FlybyRecorder.FindFfmpeg() != null,
                ["message"] = "The flyby is recording in a window of its own (the user should leave it alone until it closes). The video lasts about " + expected
                    + " s, and the recording takes about as long or longer. Follow it with dwsim_3d_flyby_status."
                    + (FlybyRecorder.FindFfmpeg() == null ? " ffmpeg is not on the PATH, so the video stays an AVI." : " It becomes an MP4 at the end.")
            });
        }

        static string FlybyStatus(string id)
        {
            FlybyRun run;
            if (string.IsNullOrEmpty(id)) run = Flybys.Values.OrderByDescending(r => r.Started).FirstOrDefault();
            else Flybys.TryGetValue(id, out run);
            if (run == null) return Fail("no_run", "There is no flyby run '" + id + "'." + (Flybys.Count > 0 ? " Runs: " + string.Join(", ", Flybys.Keys) + "." : ""));
            var a = new JObject
            {
                ["success"] = true,
                ["run_id"] = run.Id,
                ["done"] = run.Done,
                ["elapsed_s"] = Math.Round((DateTime.Now - run.Started).TotalSeconds),
                ["units_in_tour"] = run.Units
            };
            if (!run.Done)
            {
                long size = 0;
                try { if (run.Avi != null && File.Exists(run.Avi)) size = new FileInfo(run.Avi).Length; } catch (Exception) { }
                a["recorded_mb"] = Math.Round(size / 1048576.0, 1);
                a["message"] = "Still recording" + (size > 0 ? " (" + Math.Round(size / 1048576.0, 1) + " MB so far)." : ".") + " Ask again.";
                return Json(a);
            }
            if (run.Aborted)
            {
                a["aborted"] = true;
                a["message"] = "The flyby was stopped before the end, and its partial file was deleted.";
                return Json(a);
            }
            if (run.Video == null)
            {
                a["success"] = false;
                a["error"] = "flyby";
                a["message"] = run.Error ?? "The flyby did not produce a video.";
                return Json(a);
            }
            if (!File.Exists(run.Video))
            {
                a["success"] = false;
                a["error"] = "flyby";
                a["message"] = "The video of this flyby was at " + run.Video + ", and it isn't there any more; record a new one.";
                return Json(a);
            }
            long bytes = 0;
            try { bytes = new FileInfo(run.Video).Length; } catch (Exception) { }
            a["video_file"] = run.Video;
            a["format"] = Path.GetExtension(run.Video).TrimStart('.').ToLowerInvariant();
            a["size_mb"] = Math.Round(bytes / 1048576.0, 1);
            a["message"] = "The flyby video is ready: " + run.Video + ".";
            return Json(a);
        }

        static string FlybyAbort(string id)
        {
            FlybyRun run;
            if (string.IsNullOrEmpty(id)) run = Flybys.Values.FirstOrDefault(r => !r.Done);
            else Flybys.TryGetValue(id, out run);
            if (run == null) return Fail("no_run", "There is no flyby run '" + id + "'.");
            if (run.Done) return Json(new JObject { ["success"] = true, ["run_id"] = run.Id, ["message"] = "The flyby had finished already." });
            run.Aborted = true;
            try { if (run.Window != null && !run.Window.HasExited) run.Window.Kill(); } catch (Exception) { }
            return Json(new JObject { ["success"] = true, ["run_id"] = run.Id, ["message"] = "The recording window was closed; the partial video is deleted." });
        }
    }
}
