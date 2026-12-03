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
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>What the 3D window is told about the point clouds of a flowsheet, and where a new cloud goes in the plant.</summary>
    public static class CloudScene
    {
        /// <summary>
        /// The clouds of the flowsheet for the window to draw, or null when it does not have any:
        /// for each one its id, the name of its file, the folder of its cache ("folder", null until
        /// the cache is made on this computer), whether the file is found, the number of points,
        /// whether it is hidden, and its placement (scale, the turn "rot" in degrees and the move
        /// "off" in metres, in the frame of the plant, Z up). The window reads the cache itself.
        /// A cloud with hidden volumes has them in "hides" (name, the centre "c" and half the sizes
        /// "h" in metres, the turn "rot" in degrees, in the plant); one whose file has the places of
        /// the scanner has them in "stations" (name, at, points); one with a deviation map has its
        /// time in "deviation", its range in metres and what it says.
        /// </summary>
        public static JArray Info(DWSIM.Interfaces.IFlowsheet fs)
        {
            var clouds = CloudStore.Load(fs).Clouds;
            if (clouds.Count == 0) return null;
            string flowsheetPath = null;
            try { flowsheetPath = fs.FilePath; } catch (Exception) { }
            var list = new JArray();
            foreach (var c in clouds)
            {
                string folder = null, file = null;
                try { folder = CloudStore.CacheFolder(c); if (!CloudOctree.Exists(folder)) folder = null; } catch (Exception) { folder = null; }
                try { file = CloudStore.Locate(c, flowsheetPath); } catch (Exception) { }
                var o = new JObject
                {
                    ["id"] = c.Id,
                    ["name"] = Path.GetFileName(c.Path ?? ""),
                    ["folder"] = folder == null ? JValue.CreateNull() : new JValue(folder.Replace(Path.DirectorySeparatorChar, '/')),
                    ["found"] = file != null,
                    ["classes"] = Classes(folder),
                    ["count"] = c.Count,
                    ["hidden"] = c.Hidden,
                    ["scale"] = c.Place.Scale,
                    ["rot"] = c.Place.Rotation,
                    ["off"] = new JArray(c.Place.Offset[0], c.Place.Offset[1], c.Place.Offset[2])
                };
                if (c.Hides != null && c.Hides.Count > 0)
                {
                    var hides = new JArray();
                    foreach (var h in c.Hides)
                    {
                        double[] centre, half;
                        double rot;
                        h.ToPlant(c.Place, out centre, out half, out rot);
                        hides.Add(new JObject { ["name"] = h.Name, ["c"] = CloudMeasure.Array(centre), ["h"] = CloudMeasure.Array(half), ["rot"] = Math.Round(rot, 4) });
                    }
                    o["hides"] = hides;
                }
                var extras = Extras(folder);
                if (extras.Stations.Count > 0)
                    o["stations"] = new JArray(extras.Stations.Select(s => new JObject
                    {
                        ["name"] = s.Name, ["points"] = s.Points,
                        ["at"] = CloudMeasure.Array(ToPlant(c.Place, s.Position[0], s.Position[1], s.Position[2]))
                    }));
                if (extras.Deviation != 0)
                {
                    o["deviation"] = extras.Deviation;
                    o["deviationRange"] = extras.Info?.Range ?? 0.1;
                    o["deviationAgainst"] = extras.Info?.Against;
                    o["deviationText"] = extras.Info?.Summary();
                }
                list.Add(o);
            }
            return list;
        }

        /// <summary>What the cache of a cloud says beside its points: the places of the scanner and the deviation map.</summary>
        class CacheExtras
        {
            public long IndexTime, Deviation;
            public List<ScanStation> Stations = new List<ScanStation>();
            public DeviationInfo Info;
        }

        static readonly Dictionary<string, CacheExtras> extrasOf = new Dictionary<string, CacheExtras>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The scene is built again and again, so the files are read only when their time changes.</summary>
        static CacheExtras Extras(string folder)
        {
            var none = new CacheExtras();
            if (folder == null) return none;
            try
            {
                CacheExtras e;
                lock (extrasOf) if (!extrasOf.TryGetValue(folder, out e)) extrasOf[folder] = e = new CacheExtras();
                lock (e)
                {
                    var index = CloudOctree.IndexPath(folder);
                    var time = File.Exists(index) ? File.GetLastWriteTimeUtc(index).Ticks : 0;
                    if (time != e.IndexTime)
                    {
                        e.IndexTime = time;
                        e.Stations = new List<ScanStation>();
                        if (time != 0)
                        {
                            var read = Newtonsoft.Json.JsonConvert.DeserializeObject<CloudIndex>(File.ReadAllText(index));
                            if (read?.Stations != null) e.Stations = read.Stations.Where(s => s?.Position != null && s.Position.Length == 3).ToList();
                        }
                    }
                    var stamp = CloudCheck.DeviationStamp(folder);
                    if (stamp != e.Deviation)
                    {
                        e.Deviation = stamp;
                        e.Info = stamp == 0 ? null : CloudCheck.ReadDeviation(folder);
                    }
                    return e;
                }
            }
            catch (Exception) { return none; }
        }

        /// <summary>
        /// The time (ticks) of the file with the class of each point, which an extraction writes
        /// beside the cache; 0 when there is none. The window colours the cloud by it, and reads it
        /// again when the time changes.
        /// </summary>
        static long Classes(string folder)
        {
            try
            {
                if (folder == null) return 0;
                var file = Path.Combine(folder, CloudExtraction.ClassesName);
                return File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks : 0;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>A point of the file in the frame of the plant (metres, Z up).</summary>
        public static double[] ToPlant(Placement3D place, double x, double y, double z)
        {
            var a = place.Rotation * Math.PI / 180.0;
            double c = Math.Cos(a), s = Math.Sin(a);
            x *= place.Scale; y *= place.Scale; z *= place.Scale;
            return new[] { c * x - s * y + place.Offset[0], s * x + c * y + place.Offset[1], z + place.Offset[2] };
        }

        /// <summary>The box of the cloud in the frame of the plant.</summary>
        public static void Box(Placement3D place, CloudIndex index, out double[] min, out double[] max)
        {
            min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            max = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (var k = 0; k < 8; k++)
            {
                var p = ToPlant(place, (k & 1) == 0 ? index.Min[0] : index.Max[0], (k & 2) == 0 ? index.Min[1] : index.Max[1], (k & 4) == 0 ? index.Min[2] : index.Max[2]);
                for (var i = 0; i < 3; i++) { if (p[i] < min[i]) min[i] = p[i]; if (p[i] > max[i]) max[i] = p[i]; }
            }
        }

        /// <summary>
        /// Where a cloud that was just read goes. A survey and the 3D model of the same plant
        /// usually share the site's coordinates: when the flowsheet has a plant model and its turn
        /// and move put the cloud over the model, the cloud takes them, so that both land together.
        /// Otherwise the centre of the cloud's base goes to the origin of the plant, as the plant
        /// model does, because site coordinates may be kilometres away from it.
        /// </summary>
        public static Placement3D Place(CloudIndex index, PlantModelImport model)
        {
            if (model?.Model?.Place != null && model.Groups != null)
            {
                var boxes = model.Groups.Where(g => g.Min != null && g.Max != null && g.Min.Length == 3 && g.Max.Length == 3).ToList();
                if (boxes.Count > 0)
                {
                    var same = new Placement3D { Up = UpAxis.Z, Rotation = model.Model.Place.Rotation, Offset = (double[])(model.Model.Place.Offset ?? new double[3]).Clone() };
                    double[] min, max;
                    Box(same, index, out min, out max);
                    const double margin = 2;
                    var over = true;
                    for (var i = 0; i < 3; i++)
                        if (max[i] < boxes.Min(g => g.Min[i]) - margin || min[i] > boxes.Max(g => g.Max[i]) + margin) over = false;
                    if (over) return same;
                }
            }
            return new Placement3D
            {
                Up = UpAxis.Z,
                Offset = new[] { -Math.Round((index.Min[0] + index.Max[0]) / 2, 3), -Math.Round((index.Min[1] + index.Max[1]) / 2, 3), -Math.Round(index.Min[2], 3) }
            };
        }

        /// <summary>What the status line says of a cloud that was read.</summary>
        public static string Summary(CloudReference r, CloudIndex index)
        {
            var inv = CultureInfo.InvariantCulture;
            var text = Path.GetFileName(r.Path) + ": " + index.Count.ToString("N0", inv) + " points";
            if (index.Stations.Count > 1) text += " from " + index.Stations.Count.ToString(inv) + " scanner positions";
            text += index.HasColor ? ", with colour." : index.HasIntensity ? ", with intensity." : ".";
            if (index.Warnings.Count > 0) text += " " + string.Join(" ", index.Warnings);
            return text;
        }
    }
}
