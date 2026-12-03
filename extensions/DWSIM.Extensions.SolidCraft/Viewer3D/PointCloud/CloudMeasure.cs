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
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// What the 3D window asks of a point cloud when the user measures on it: the point under a
    /// click, and the plane, the sphere, the cylinder or the line fitted round a point. The window
    /// speaks in the frame of the plant (metres, Z up); the cloud is searched in the frame of its
    /// file, so every answer goes through the placement of the cloud.
    /// </summary>
    public static class CloudMeasure
    {
        /// <summary>A point of the plant in the frame of the file: <see cref="CloudScene.ToPlant"/> backwards.</summary>
        public static double[] FromPlant(Placement3D place, double[] p)
        {
            var a = place.Rotation * Math.PI / 180.0;
            double c = Math.Cos(a), s = Math.Sin(a);
            var scale = place.Scale > 0 ? place.Scale : 1;
            double x = p[0] - place.Offset[0], y = p[1] - place.Offset[1], z = p[2] - place.Offset[2];
            return new[] { (c * x + s * y) / scale, (-s * x + c * y) / scale, z / scale };
        }

        /// <summary>A direction of the plant in the frame of the file, or the other way with back.</summary>
        public static double[] Turn(Placement3D place, double[] d, bool back = false)
        {
            var a = (back ? 1 : -1) * place.Rotation * Math.PI / 180.0;
            double c = Math.Cos(a), s = Math.Sin(a);
            return new[] { c * d[0] - s * d[1], s * d[0] + c * d[1], d[2] };
        }

        static double[] Plant(CloudReference r, CloudQuery q, double[] local)
        {
            var f = q.ToFile(local);
            return CloudScene.ToPlant(r.Place, f[0], f[1], f[2]);
        }

        static double[] Local(CloudReference r, CloudQuery q, double[] plant) => q.FromFile(FromPlant(r.Place, plant));

        static double Scale(CloudReference r) => r.Place.Scale > 0 ? r.Place.Scale : 1;

        public static JArray Array(double[] p) => new JArray(Math.Round(p[0], 4), Math.Round(p[1], 4), Math.Round(p[2], 4));

        /// <summary>Three numbers of a message, or null when they are not there.</summary>
        public static double[] Numbers(JToken t, int count = 3)
        {
            var a = t as JArray;
            if (a == null || a.Count != count) return null;
            var p = new double[count];
            for (var i = 0; i < count; i++)
            {
                if (a[i].Type != JTokenType.Float && a[i].Type != JTokenType.Integer) return null;
                p[i] = (double)a[i];
                if (double.IsNaN(p[i]) || double.IsInfinity(p[i])) return null;
            }
            return p;
        }

        /// <summary>
        /// The point under a click: {origin, dir} are the ray of the view, {width, widening} its
        /// width at the origin and how it widens with the distance (a few pixels of the view),
        /// {low, high} the height cut of the window and {clip} its clip box (six numbers, the low
        /// corner and the high one), when they are on. The answer has the cloud ("id") and the
        /// "point", or a null point when the ray misses every cloud.
        /// </summary>
        public static JObject Pick(IList<KeyValuePair<CloudReference, CloudQuery>> clouds, JObject m)
        {
            var origin = Numbers(m["origin"]);
            var dir = Numbers(m["dir"]);
            var answer = new JObject { ["point"] = JValue.CreateNull() };
            if (origin == null || dir == null) return answer;
            var dl = Math.Sqrt(dir[0] * dir[0] + dir[1] * dir[1] + dir[2] * dir[2]);
            if (!(dl > 0)) return answer;
            dir = new[] { dir[0] / dl, dir[1] / dl, dir[2] / dl };
            var width = Math.Max((double?)m["width"] ?? 0.01, 1e-4);
            var widening = Math.Max((double?)m["widening"] ?? 0, 0);
            var low = (double?)m["low"];
            var high = (double?)m["high"];
            var clip = Numbers(m["clip"], 6);
            var best = double.MaxValue;
            foreach (var kv in clouds)
            {
                var r = kv.Key;
                var q = kv.Value;
                var scale = Scale(r);
                Func<double, double, double, bool> keep = null;
                var hides = r.Hides != null && r.Hides.Count > 0;
                if (low.HasValue || high.HasValue || clip != null || hides)
                    keep = (x, y, z) =>
                    {
                        if (hides)
                        {
                            var f = q.ToFile(new[] { x, y, z });
                            if (r.IsHidden(f[0], f[1], f[2])) return false;
                        }
                        var p = Plant(r, q, new[] { x, y, z });
                        if (low.HasValue && p[2] < low.Value || high.HasValue && p[2] > high.Value) return false;
                        return clip == null || p[0] >= clip[0] && p[1] >= clip[1] && p[2] >= clip[2] && p[0] <= clip[3] && p[1] <= clip[4] && p[2] <= clip[5];
                    };
                var hit = q.Pick(Local(r, q, origin), Turn(r.Place, dir), width / scale, widening, keep);
                if (hit == null) continue;
                var at = Plant(r, q, hit);
                var t = (at[0] - origin[0]) * dir[0] + (at[1] - origin[1]) * dir[1] + (at[2] - origin[2]) * dir[2];
                if (t >= best) continue;
                best = t;
                answer["id"] = r.Id;
                answer["point"] = Array(at);
            }
            return answer;
        }

        static JObject Failed(string kind, string message) => new JObject { ["ok"] = false, ["kind"] = kind, ["message"] = message };

        static JObject Nominal(double radius)
        {
            var match = CloudFit.Nominal(2000 * radius);
            return new JObject
            {
                ["name"] = match.Name,
                ["od"] = match.OD,
                ["insulated"] = match.Insulated,
                ["insulation"] = match.Insulation,
                ["text"] = match.Text(),
                ["others"] = new JArray(match.Others.Select(o => o.Text()))
            };
        }

        static void Cylinder(JObject into, CloudReference r, CloudQuery q, CylinderFit fit)
        {
            var scale = Scale(r);
            into["a"] = Array(Plant(r, q, fit.A));
            into["b"] = Array(Plant(r, q, fit.B));
            into["radius"] = Math.Round(fit.Radius * scale, 5);
            into["length"] = Math.Round(fit.Length * scale, 4);
            into["rms"] = Math.Round(fit.Rms * scale, 5);
            into["lean"] = Math.Round(fit.Lean, 2);
            into["coverage"] = Math.Round(fit.Coverage, 2);
            into["count"] = fit.Count;
        }

        /// <summary>
        /// The shape round a point of a cloud: kind is "cylinder" (a pipe or a shell: its two ends
        /// "a" and "b", the radius, the length, the lean from the vertical, the part of the turn
        /// that has points and the nominal size the diameter stands for), "plane" (a point, the
        /// normal, the tilt from the horizontal), "sphere" (the centre and the radius) or "line"
        /// (a pipe followed through its bends: the "path" of its centre line, the radius, the
        /// length and the straight "runs"). Lengths in metres, in the frame of the plant. "ok" is
        /// false, with a "message", when the points do not make the shape.
        /// </summary>
        public static JObject Fit(CloudReference r, CloudQuery q, string kind, double[] point)
        {
            var seed = Local(r, q, point);
            var scale = Scale(r);
            var answer = new JObject { ["ok"] = true, ["kind"] = kind, ["id"] = r.Id };
            switch (kind)
            {
                case "cylinder":
                    {
                        var fit = CloudFit.Cylinder(q, seed);
                        if (fit == null) return Failed(kind, "The points round the click do not make a cylinder. Click on the side of a pipe or of a shell.");
                        Cylinder(answer, r, q, fit);
                        answer["nominal"] = Nominal(fit.Radius * scale);
                        return answer;
                    }
                case "line":
                    {
                        var line = CloudFit.Follow(q, seed);
                        if (line == null) return Failed(kind, "The points round the click do not make a pipe. Click on the side of a straight stretch of the line.");
                        answer["path"] = new JArray(line.Path.Select(p => Array(Plant(r, q, p))));
                        answer["radius"] = Math.Round(line.Radius * scale, 5);
                        answer["length"] = Math.Round(line.Length * scale, 4);
                        var runs = new JArray();
                        foreach (var run in line.Runs)
                        {
                            var one = new JObject();
                            Cylinder(one, r, q, run);
                            runs.Add(one);
                        }
                        answer["runs"] = runs;
                        answer["nominal"] = Nominal(line.Radius * scale);
                        return answer;
                    }
                case "plane":
                    {
                        var fit = CloudFit.Plane(q, seed);
                        if (fit == null) return Failed(kind, "The points round the click do not make a plane.");
                        answer["point"] = Array(Plant(r, q, fit.Point));
                        answer["normal"] = Array(Turn(r.Place, fit.Normal, true));
                        answer["tilt"] = Math.Round(fit.Tilt, 2);
                        answer["reach"] = Math.Round(fit.Reach * scale, 3);
                        answer["rms"] = Math.Round(fit.Rms * scale, 5);
                        answer["count"] = fit.Count;
                        return answer;
                    }
                case "sphere":
                    {
                        var fit = CloudFit.Sphere(q, seed);
                        if (fit == null) return Failed(kind, "The points round the click do not make a sphere.");
                        answer["centre"] = Array(Plant(r, q, fit.Centre));
                        answer["radius"] = Math.Round(fit.Radius * scale, 5);
                        answer["rms"] = Math.Round(fit.Rms * scale, 5);
                        answer["count"] = fit.Count;
                        return answer;
                    }
                default:
                    return Failed(kind, "DWSIM fits a cylinder, a line, a plane or a sphere.");
            }
        }
    }
}
