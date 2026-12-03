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
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Assistant
{
    /// <summary>
    /// The point clouds of the 3D plant (laser scans) over the assistant's API: <c>clouds</c> (the
    /// clouds and the job that runs), <c>cloud_import</c>, <c>cloud_measure</c> (a point and the
    /// shape round it), <c>cloud_extract</c> (the plant found in a cloud), <c>cloud_field</c> (what
    /// the field says against the simulation), <c>cloud_clashes</c> and <c>cloud_deviation</c>.
    /// These routes read the clouds and never change the simulation; the user accepts in the
    /// window what goes from the field to the flowsheet.
    /// </summary>
    public static partial class Plant3DRoutes
    {
        static readonly string[] CloudRouteNames =
        {
            "clouds", "cloud_import", "cloud_measure", "cloud_extract", "cloud_field", "cloud_clashes", "cloud_deviation"
        };

        /// <summary>How long a route waits for a job that runs in the background, s.</summary>
        public static double CloudWait = 40;

        static string CloudRoute(Plant3D plant, string route, JObject p)
        {
            switch (route)
            {
                case "clouds": return Json(CloudsOf(plant));
                case "cloud_import": return CloudImport(plant, p);
                case "cloud_measure": return CloudMeasure(plant, p);
                case "cloud_extract": return CloudExtract(plant, p);
                case "cloud_field": return CloudField(plant, p);
                case "cloud_clashes": return CloudClashes(plant, p);
                case "cloud_deviation": return CloudDeviation(plant, p);
                default: return null;
            }
        }

        // --- the job that runs ----------------------------------------------------------------------

        sealed class CloudJob
        {
            public string Kind, What;
            public Task<JObject> Work;
            public DateTime Started = DateTime.UtcNow;
            public bool Told;
        }

        sealed class CloudJobs
        {
            public CloudJob Last;
        }

        static readonly ConditionalWeakTable<IFlowsheet, CloudJobs> Jobs = new ConditionalWeakTable<IFlowsheet, CloudJobs>();

        static readonly Dictionary<string, string> JobVerbs = new Dictionary<string, string>
        {
            ["import"] = "DWSIM is indexing", ["extract"] = "DWSIM is looking for the plant in", ["deviation"] = "DWSIM is writing the deviation map of"
        };

        /// <summary>Starts a job in the background and waits a while for its end.</summary>
        static string StartJob(Plant3D plant, string kind, string what, Func<JObject> work)
        {
            var jobs = Jobs.GetOrCreateValue(plant.Flowsheet);
            lock (jobs)
            {
                var busy = plant.Clouds.Busy();
                if ((jobs.Last != null && !jobs.Last.Work.IsCompleted) || busy != null)
                    return Fail("busy", "DWSIM is still " + (busy ?? "working on a point cloud") + ". Follow it with dwsim_3d_clouds and ask again when it ends.");
                jobs.Last = new CloudJob { Kind = kind, What = what, Work = Task.Run(work) };
            }
            return Json(Follow(jobs.Last));
        }

        /// <summary>The answer of a job: its result when it ended, or the word that it still runs.</summary>
        static JObject Follow(CloudJob job)
        {
            bool ended;
            try { ended = job.Work.Wait(TimeSpan.FromSeconds(CloudWait)); }
            catch (AggregateException) { ended = true; }
            if (!ended)
            {
                var seconds = Math.Round((DateTime.UtcNow - job.Started).TotalSeconds);
                return new JObject
                {
                    ["success"] = true, ["running"] = true, ["job"] = job.Kind, ["seconds_so_far"] = seconds,
                    ["message"] = JobVerbs[job.Kind] + " " + job.What + " (" + seconds.ToString("0", CultureInfo.InvariantCulture) + " s so far). A large scan takes minutes. "
                        + "Call dwsim_3d_clouds to follow it: each call waits up to " + CloudWait.ToString("0", CultureInfo.InvariantCulture) + " s for the end."
                };
            }
            job.Told = true;
            if (job.Work.IsFaulted)
            {
                var ex = job.Work.Exception?.GetBaseException();
                return new JObject { ["success"] = false, ["error"] = ex is Plant3DException ? "plant3d" : "error", ["job"] = job.Kind, ["message"] = ex?.Message ?? "the job failed" };
            }
            var answer = job.Work.Result;
            answer["job"] = job.Kind;
            return answer;
        }

        // --- the clouds -----------------------------------------------------------------------------

        static JArray Metres(JToken a) => a is JArray list ? new JArray(list.Select(t => (JToken)Math.Round((double)t, 3))) : null;

        static JObject CloudRow(JObject c)
        {
            var o = new JObject
            {
                ["id"] = (string)c["id"],
                ["file"] = (string)c["name"],
                ["points"] = (long?)c["count"] ?? 0,
                ["shown"] = !((bool?)c["hidden"] ?? false),
                ["indexed_here"] = c["folder"] != null && c["folder"].Type != JTokenType.Null,
                ["file_found"] = (bool?)c["found"] ?? false,
                ["origin_m"] = Metres(c["off"]),
                ["rotation_deg"] = c["rot"]
            };
            if (c["hides"] is JArray hides)
                o["hidden_volumes"] = new JArray(hides.OfType<JObject>().Select(h => (JToken)new JObject { ["name"] = (string)h["name"], ["centre_m"] = Metres(h["c"]), ["half_size_m"] = Metres(h["h"]) }));
            if (c["stations"] is JArray stations)
                o["scanner_stations"] = new JArray(stations.OfType<JObject>().Take(60).Select(s => (JToken)new JObject { ["name"] = (string)s["name"], ["at_m"] = Metres(s["at"]) }));
            if (c["deviation"] != null)
                o["deviation_map"] = new JObject
                {
                    ["range_mm"] = Math.Round(1000 * ((double?)c["deviationRange"] ?? 0.1)), ["against"] = (string)c["deviationAgainst"], ["says"] = (string)c["deviationText"]
                };
            return o;
        }

        static JObject CloudsOf(Plant3D plant)
        {
            CloudJobs jobs;
            JObject job = null;
            if (Jobs.TryGetValue(plant.Flowsheet, out jobs) && jobs.Last != null && !jobs.Last.Told) job = Follow(jobs.Last);
            var list = plant.Clouds.List();
            var a = new JObject
            {
                ["success"] = true,
                ["units"] = "metres in the frame of the plant: x east, y north, z up",
                ["clouds"] = new JArray(list.OfType<JObject>().Select(c => (JToken)CloudRow(c))),
                ["busy"] = plant.Clouds.Busy()
            };
            if (job != null) a["job"] = job;
            if (list.Count == 0)
                a["message"] = "The flowsheet does not have a point cloud. The user adds one in the 3D window (Settings > Point cloud > Import), or you add it with dwsim_3d_cloud_import when they give you the path of the file.";
            else if (list.OfType<JObject>().Any(c => c["folder"] == null || c["folder"].Type == JTokenType.Null))
                a["message"] = "A cloud that is not indexed here came with a flowsheet from another computer: DWSIM indexes it again when it finds the file.";
            return a;
        }

        static string CloudName(JObject p) => Str(p, "cloud", null);

        static string CloudImport(Plant3D plant, JObject p)
        {
            var path = (Str(p, "path", "") ?? "").Trim().Trim('"');
            if (path == "") throw new ArgumentException("give the path of the point cloud file ('path')");
            return StartJob(plant, "import", System.IO.Path.GetFileName(path), () =>
            {
                var info = plant.Clouds.Import(path);
                var row = CloudRow(info);
                return new JObject
                {
                    ["success"] = true,
                    ["cloud"] = row,
                    ["message"] = (string)row["file"] + " is in the flowsheet with " + ((long)row["points"]).ToString("N0", CultureInfo.InvariantCulture)
                        + " points, centred on the plant. The flowsheet keeps the path of the file and not its points. The user aligns the cloud with the plant in the 3D window "
                        + "(three pairs of points, or the place and the turn)."
                };
            });
        }

        // --- measuring ------------------------------------------------------------------------------

        static double[] Three(JObject p, string key)
        {
            var a = p[key] as JArray;
            if (a == null) return null;
            if (a.Count != 3) throw new ArgumentException("'" + key + "' is three numbers");
            return a.Select(t => (double)t).ToArray();
        }

        static readonly string[] FitKinds = { "point", "cylinder", "line", "plane", "sphere" };

        static double Far(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

        /// <summary>The distance of a point to the stretch between two points.</summary>
        static double Far(double[] p, double[] a, double[] b)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1], dz = b[2] - a[2];
            var l2 = dx * dx + dy * dy + dz * dz;
            var t = l2 > 0 ? ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy + (p[2] - a[2]) * dz) / l2 : 0;
            t = Math.Max(0, Math.Min(1, t));
            return Far(p, new[] { a[0] + t * dx, a[1] + t * dy, a[2] + t * dz });
        }

        /// <summary>
        /// The points of the clouds round a place, the nearest first: what rays that come to it
        /// from above and from the four sides find within the reach. A scanner on the ground does
        /// not see the top of a line, and a fit that starts on the side of a pipe is the good one,
        /// so the place is looked at from every side.
        /// </summary>
        static List<double[]> PointsNear(Plant3D plant, double[] place, double reach)
        {
            var hits = new List<double[]>();
            var rays = new[] { new[] { 0.0, 0, -1 }, new[] { 1.0, 0, 0 }, new[] { -1.0, 0, 0 }, new[] { 0.0, 1, 0 }, new[] { 0.0, -1, 0 } };
            foreach (var d in rays)
            {
                var hit = plant.Clouds.Pick(new[] { place[0] - reach * d[0], place[1] - reach * d[1], place[2] - reach * d[2] }, d, 0.05);
                if (hit != null && Far(hit, place) <= reach) hits.Add(hit);
            }
            return hits.OrderBy(h => Far(h, place)).ToList();
        }

        /// <summary>How far a fitted shape is from the place that was asked for: the distance to its axis, its centre or its path.</summary>
        static double Away(JObject fit, double[] place, double[] seed)
        {
            Func<JToken, double[]> at = t => Viewer3D.PointCloud.CloudMeasure.Numbers(t);
            switch ((string)fit["kind"])
            {
                case "cylinder": return Far(place, at(fit["a"]), at(fit["b"]));
                case "sphere": return Far(place, at(fit["centre"]));
                case "line":
                    {
                        var path = (fit["path"] as JArray ?? new JArray()).Select(at).Where(q => q != null).ToList();
                        var least = double.MaxValue;
                        for (var i = 0; i + 1 < path.Count; i++) least = Math.Min(least, Far(place, path[i], path[i + 1]));
                        return least;
                    }
                default: return Far(place, seed);
            }
        }

        static string CloudMeasure(Plant3D plant, JObject p)
        {
            var kind = (Str(p, "kind", "cylinder") ?? "cylinder").Trim().ToLowerInvariant();
            if (!FitKinds.Contains(kind)) throw new ArgumentException("'kind' is one of: " + string.Join(", ", FitKinds));
            plant.Clouds.IdOf(CloudName(p));
            double[] from = Three(p, "from"), dir = Three(p, "direction");
            double? x = Num(p, "x"), y = Num(p, "y"), z = Num(p, "z");
            var reach = Math.Min(5, Math.Max(0.2, Num(p, "reach") ?? 1.5));
            // the points a fit may start from; with a ray, only the point it finds
            var seeds = new List<double[]>();
            double[] place = null;
            if (from != null && dir != null)
            {
                var hit = plant.Clouds.Pick(from, dir);
                if (hit != null) seeds.Add(hit);
            }
            else if (x.HasValue && y.HasValue && z.HasValue)
            {
                place = new[] { x.Value, y.Value, z.Value };
                seeds = PointsNear(plant, place, reach);
            }
            else if (x.HasValue && y.HasValue)
            {
                var hit = plant.Clouds.PointBelow(x.Value, y.Value);
                if (hit != null)
                {
                    place = hit;
                    seeds.Add(hit);
                    if (kind != "point") seeds.AddRange(PointsNear(plant, hit, reach));
                }
            }
            else throw new ArgumentException("say where to measure: 'x', 'y' and 'z' (a place near the thing), 'x' and 'y' (the first point from above), or a ray with 'from' and 'direction'");
            if (seeds.Count == 0)
                return Fail("no_points", "The shown clouds do not have points there. Check the place against dwsim_3d_inspect and the origin of the cloud in dwsim_3d_clouds.");
            var point = seeds[0];
            var a = new JObject { ["success"] = true, ["point_m"] = new JArray(point.Select(v => (JToken)Math.Round(v, 3))) };
            if (kind == "point")
            {
                a["message"] = "The cloud has a point at " + Place(point) + ".";
                return Json(a);
            }
            JObject fit = null;
            var least = double.MaxValue;
            foreach (var seed in seeds)
            {
                var one = plant.Clouds.Fit(kind, seed[0], seed[1], seed[2], CloudName(p));
                if (fit == null) fit = one;
                if (!((bool?)one["ok"] ?? false)) continue;
                var away = place == null ? 0 : Away(one, place, seed);
                if (away < least) { least = away; fit = one; point = seed; }
            }
            a["point_m"] = new JArray(point.Select(v => (JToken)Math.Round(v, 3)));
            if (!((bool?)fit["ok"] ?? false))
            {
                a["fitted"] = false;
                a["message"] = ((string)fit["message"] ?? "The points there do not make that shape.") + " The point of the cloud is at " + Place(point) + ".";
                return Json(a);
            }
            a["fitted"] = true;
            a["shape"] = Shape(fit);
            a["message"] = Says(fit);
            return Json(a);
        }

        static string Place(double[] at) => "x " + N(at[0], "0.00") + ", y " + N(at[1], "0.00") + ", z " + N(at[2], "0.00") + " m";

        static string N(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

        static JObject Shape(JObject fit)
        {
            var kind = (string)fit["kind"];
            var o = new JObject { ["kind"] = kind };
            if (fit["radius"] != null) o["diameter_mm"] = Math.Round(2000 * (double)fit["radius"], 1);
            if (fit["length"] != null) o["length_m"] = Math.Round((double)fit["length"], 3);
            if (kind == "cylinder")
            {
                o["end_a_m"] = Metres(fit["a"]);
                o["end_b_m"] = Metres(fit["b"]);
                o["lean_from_vertical_deg"] = fit["lean"];
                o["part_of_the_turn_with_points"] = fit["coverage"];
            }
            else if (kind == "line")
            {
                o["path_m"] = new JArray((fit["path"] as JArray ?? new JArray()).Select(q => (JToken)Metres(q)));
                o["straight_runs"] = (fit["runs"] as JArray)?.Count ?? 0;
            }
            else if (kind == "plane")
            {
                o["point_m"] = Metres(fit["point"]);
                o["normal"] = Metres(fit["normal"]);
                o["tilt_from_horizontal_deg"] = fit["tilt"];
            }
            else if (kind == "sphere") o["centre_m"] = Metres(fit["centre"]);
            if (fit["rms"] != null) o["rms_mm"] = Math.Round(1000 * (double)fit["rms"], 1);
            if (fit["count"] != null) o["points"] = fit["count"];
            if (fit["nominal"] is JObject nominal)
            {
                o["nominal_size"] = (string)nominal["text"];
                if (nominal["others"] is JArray others && others.Count > 0) o["could_also_be"] = others;
            }
            return o;
        }

        static string Says(JObject fit)
        {
            var kind = (string)fit["kind"];
            var d = fit["radius"] != null ? N(2000 * (double)fit["radius"], "0") + " mm" : "";
            var nominal = (string)(fit["nominal"] as JObject)?["text"];
            switch (kind)
            {
                case "cylinder":
                    {
                        var lean = (double?)fit["lean"] ?? 0;
                        var lies = lean < 10 ? "vertical" : lean > 80 ? "horizontal" : "leaning " + N(lean, "0") + " degrees from the vertical";
                        return "A " + lies + " cylinder " + d + " in diameter and " + N((double)fit["length"], "0.00") + " m long" + (nominal != null ? ", which reads as " + nominal : "")
                            + ". The scan gives the outside diameter: the insulation, when there is one, is part of it.";
                    }
                case "line":
                    return "A line " + d + " in diameter, followed for " + N((double)fit["length"], "0.00") + " m through " + ((fit["runs"] as JArray)?.Count ?? 0) + " straight runs"
                        + (nominal != null ? ", which reads as " + nominal : "") + ".";
                case "plane":
                    {
                        var tilt = (double?)fit["tilt"] ?? 0;
                        return tilt < 5 ? "A level surface at z " + N((double)fit["point"][2], "0.00") + " m." : tilt > 85 ? "A vertical surface (a wall)." : "A surface tilted " + N(tilt, "0") + " degrees from the horizontal.";
                    }
                default:
                    return "A sphere " + d + " in diameter.";
            }
        }

        // --- the plant in the cloud -----------------------------------------------------------------

        static string CloudExtract(Plant3D plant, JObject p)
        {
            var id = plant.Clouds.IdOf(CloudName(p));
            var replace = Bool(p, "replace") ?? false;
            var name = (string)plant.Clouds.Info(id)["name"];
            return StartJob(plant, "extract", name, () =>
            {
                var status = plant.Clouds.Extract(id, replace);
                return new JObject
                {
                    ["success"] = true,
                    ["found"] = (string)status["message"],
                    ["message"] = "The plant found in " + name + " is now the plant model of the flowsheet, to be reviewed by the user in the 3D window (Review), where they accept what each "
                        + "piece of equipment stands for. The simulation was not changed. dwsim_3d_cloud_field says what the field has against the simulation."
                };
            });
        }

        const int FieldRowsMax = 40;

        static string CloudField(Plant3D plant, JObject p)
        {
            plant.Clouds.IdOf(CloudName(p));
            var bridge = plant.Clouds.Bridge(CloudName(p), Str(p, "schedule", null));
            var extracted = (bool?)bridge["extracted"] ?? false;
            var lines = new JArray();
            foreach (var l in (bridge["lines"] as JArray ?? new JArray()).OfType<JObject>().Take(FieldRowsMax))
            {
                var o = new JObject
                {
                    ["line"] = (string)l["name"],
                    ["length_m"] = l["length"], ["rise_m"] = l["rise"],
                    ["pipe"] = new JArray((l["sizes"] as JArray ?? new JArray()).Select(s => (JToken)(string)s["text"]).Distinct()),
                    ["elbows_90"] = l["elbows90"], ["elbows_45"] = l["elbows45"], ["tees"] = l["tees"], ["reducers"] = l["reducers"],
                    ["from"] = (string)l["fromTag"] ?? (string)l["from"], ["to"] = (string)l["toTag"] ?? (string)l["to"]
                };
                if (l["notes"] is JArray notes && notes.Count > 0) o["notes"] = notes;
                if (l["targetTag"] != null)
                {
                    o["goes_to"] = (string)l["targetTag"];
                    o["goes_to_kind"] = (string)l["targetKind"];
                    if (l["now"] is JObject now)
                        o["simulation_has"] = new JObject { ["length_m"] = now["length"], ["rise_m"] = now["rise"], ["diameter_mm"] = now["diameter"] };
                }
                lines.Add(o);
            }
            var equipment = new JArray();
            var differing = 0;
            foreach (var e in (bridge["equipment"] as JArray ?? new JArray()).OfType<JObject>().Take(FieldRowsMax))
            {
                var rows = new JArray();
                foreach (var r in (e["rows"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    var differs = (bool?)r["differs"] ?? false;
                    if (differs) differing++;
                    rows.Add(new JObject
                    {
                        ["quantity"] = (string)r["name"], ["unit"] = (string)r["unit"],
                        ["simulation"] = r["simulationText"] != null && r["simulationText"].Type != JTokenType.Null ? r["simulationText"] : r["simulation"],
                        ["field"] = r["fieldText"] != null && r["fieldText"].Type != JTokenType.Null ? r["fieldText"] : r["field"],
                        ["differs"] = differs, ["the_object_keeps_it"] = (bool?)r["writable"] ?? false
                    });
                }
                var row = new JObject { ["tag"] = (string)e["tag"], ["field_shape"] = (string)e["equipment"], ["from"] = (string)e["source"], ["rows"] = rows };
                if (e["note"] != null && e["note"].Type != JTokenType.Null) row["note"] = e["note"];
                equipment.Add(row);
            }
            var total = (bridge["lines"] as JArray)?.Count ?? 0;
            var a = new JObject
            {
                ["success"] = true,
                ["extracted"] = extracted,
                ["lines"] = lines,
                ["equipment"] = equipment,
                ["pipe_segments"] = new JArray((bridge["pipes"] as JArray ?? new JArray()).Select(x => (JToken)(string)x["tag"])),
                ["message"] = !extracted && equipment.Count == 0
                    ? "The plant was not looked for in the cloud yet, and no object took a shape measured on it: run dwsim_3d_cloud_extract, or the user fits shapes in the 3D window (Settings > Point cloud > Measure)."
                    : lines.Count + (lines.Count == 1 ? " line" : " lines") + " of the field" + (total > lines.Count ? " (the longest of " + total + ")" : "") + " and " + equipment.Count
                        + (equipment.Count == 1 ? " piece" : " pieces") + " of equipment with a shape of the field; " + differing + (differing == 1 ? " quantity differs" : " quantities differ")
                        + " from the simulation. The user accepts what goes to the flowsheet in the 3D window (Settings > Field data > To the simulation); these tools don't write it."
            };
            return Json(a);
        }

        // --- an existing plant ----------------------------------------------------------------------

        static string CloudClashes(Plant3D plant, JObject p)
        {
            plant.Clouds.IdOf();
            var mm = Num(p, "tolerance_mm") ?? 50;
            var tags = (p["tags"] as JArray)?.Select(t => (string)t).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray() ?? new string[0];
            var found = plant.Clouds.Clashes(mm / 1000.0, tags);
            var items = new JArray((found["items"] as JArray ?? new JArray()).OfType<JObject>().Take(FieldRowsMax).Select(i => (JToken)new JObject
            {
                ["tag"] = (string)i["tag"], ["what"] = ((bool?)i["line"] ?? false) ? "line" : "equipment",
                ["points_inside"] = i["points"], ["deepest_mm"] = Math.Round(1000 * ((double?)i["depth"] ?? 0)), ["at_m"] = Metres(i["at"])
            }));
            return Json(new JObject
            {
                ["success"] = true,
                ["tested"] = found["tested"],
                ["tolerance_mm"] = mm,
                ["clashes"] = items,
                ["message"] = (string)found["text"] + (tags.Length == 0
                    ? " Without tags, the objects tested are the new ones: the equipment the scan did not see, and the lines that start or end at one of them."
                    : "") + (items.Count > 0 ? " Show one to the user with dwsim_3d_pin or dwsim_3d_highlight." : "")
            });
        }

        static string CloudDeviation(Plant3D plant, JObject p)
        {
            var id = plant.Clouds.IdOf(CloudName(p));
            var name = (string)plant.Clouds.Info(id)["name"];
            if (Bool(p, "clear") ?? false)
            {
                plant.Clouds.ClearDeviation(id);
                return Json(new JObject { ["success"] = true, ["message"] = "The deviation map of " + name + " was taken away." });
            }
            var mm = Num(p, "range_mm") ?? 100;
            var against = (Str(p, "against", "flowsheet") ?? "flowsheet").Trim().ToLowerInvariant();
            if (against != "flowsheet" && against != "model") throw new ArgumentException("'against' is flowsheet (the equipment and lines of the flowsheet) or model (the plant model)");
            if (!(mm >= 5 && mm <= 10000)) throw new ArgumentException("the range of the deviation map is between 5 mm and 10 m");
            return StartJob(plant, "deviation", name, () =>
            {
                var info = plant.Clouds.Deviation(id, mm / 1000.0, against);
                return new JObject
                {
                    ["success"] = true,
                    ["range_mm"] = mm, ["against"] = against,
                    ["says"] = (string)info["deviationText"],
                    ["message"] = (string)info["deviationText"] + " In the 3D window the cloud can be coloured by this distance (Settings > Cloud colour > Deviation): blue on the reference, red at the range."
                };
            });
        }
    }
}
