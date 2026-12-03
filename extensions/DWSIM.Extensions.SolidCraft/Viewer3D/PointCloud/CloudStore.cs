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
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using DWSIM.Extensions.SolidCraft.Viewer3D.ModelImport;
using Newtonsoft.Json;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// A point cloud file a flowsheet uses and how it is put in the plant. The flowsheet keeps the
    /// reference (key Plant3DCloud, see <see cref="CloudStore"/>) and never the points.
    /// </summary>
    public class CloudReference
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("path")] public string Path;
        /// <summary>The path from the flowsheet's folder, for a project folder that is moved.</summary>
        [JsonProperty("rel", NullValueHandling = NullValueHandling.Ignore)] public string RelativePath;
        /// <summary>What tells the file from another one (see <see cref="CloudStore.Fingerprint"/>).</summary>
        [JsonProperty("fingerprint")] public string Fingerprint;
        [JsonProperty("size")] public long Size;
        [JsonProperty("modified")] public DateTime Modified;
        [JsonProperty("format")] public string Format;
        [JsonProperty("count")] public long Count;
        /// <summary>
        /// The unit, the up axis, the turn and the move that put the cloud in the plant. The cache
        /// is kept in the frame of the file, so a change of the placement does not make it again.
        /// </summary>
        [JsonProperty("place")] public Placement3D Place = new Placement3D { Up = UpAxis.Z };
        [JsonProperty("hidden", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Hidden;
        /// <summary>The volumes of the cloud that are left out: what was demolished, or what is in the way.</summary>
        [JsonProperty("hides", NullValueHandling = NullValueHandling.Ignore)] public List<CloudHide> Hides;

        /// <summary>Whether a point of the file lies in one of the hidden volumes.</summary>
        public bool IsHidden(double x, double y, double z)
        {
            if (Hides == null) return false;
            foreach (var h in Hides) if (h.Holds(x, y, z)) return true;
            return false;
        }
    }

    /// <summary>
    /// A box of a cloud whose points are left out of the drawing, of the clicks, of the clash list
    /// and of the deviation map. It is kept in the frame of the cloud's file, so it stays on the
    /// same points when the cloud is moved in the plant.
    /// </summary>
    public class CloudHide
    {
        [JsonProperty("name", NullValueHandling = NullValueHandling.Ignore)] public string Name;
        [JsonProperty("c")] public double[] Centre = new double[3];
        /// <summary>Half the sizes of the box along its own X, Y and Z, in the unit of the file.</summary>
        [JsonProperty("h")] public double[] Half = new double[3];
        /// <summary>The turn of the box about Z, degrees.</summary>
        [JsonProperty("rot", DefaultValueHandling = DefaultValueHandling.Ignore)] public double Rotation;

        double _cos = 1, _sin;
        double _for = double.NaN;

        public bool Holds(double x, double y, double z)
        {
            if (Centre == null || Half == null || Centre.Length != 3 || Half.Length != 3) return false;
            if (_for != Rotation)
            {
                var a = Rotation * Math.PI / 180.0;
                _cos = Math.Cos(a); _sin = Math.Sin(a);
                _for = Rotation;
            }
            z -= Centre[2];
            if (z < -Half[2] || z > Half[2]) return false;
            x -= Centre[0]; y -= Centre[1];
            double u = _cos * x + _sin * y, v = -_sin * x + _cos * y;
            return u >= -Half[0] && u <= Half[0] && v >= -Half[1] && v <= Half[1];
        }

        /// <summary>A box of the plant (its two corners, metres, sides along the axes of the plant) as a hidden volume of a cloud.</summary>
        public static CloudHide FromPlant(Placement3D place, double[] min, double[] max, string name = null)
        {
            var scale = place.Scale > 0 ? place.Scale : 1;
            var centre = CloudMeasure.FromPlant(place, new[] { (min[0] + max[0]) / 2, (min[1] + max[1]) / 2, (min[2] + max[2]) / 2 });
            return new CloudHide
            {
                Name = name, Centre = centre, Rotation = -place.Rotation,
                Half = new[] { Math.Abs(max[0] - min[0]) / 2 / scale, Math.Abs(max[1] - min[1]) / 2 / scale, Math.Abs(max[2] - min[2]) / 2 / scale }
            };
        }

        /// <summary>The box in the plant: its centre and half its sizes in metres, and its turn about Z in degrees.</summary>
        public void ToPlant(Placement3D place, out double[] centre, out double[] half, out double rotation)
        {
            var scale = place.Scale > 0 ? place.Scale : 1;
            centre = CloudScene.ToPlant(place, Centre[0], Centre[1], Centre[2]);
            half = new[] { Half[0] * scale, Half[1] * scale, Half[2] * scale };
            rotation = Rotation + place.Rotation;
        }
    }

    /// <summary>
    /// A shape measured on a cloud that an object of the flowsheet took: what the scan says of
    /// that object. The numbers are in the frame of the cloud's file, so they stay right when the
    /// cloud is moved in the plant.
    /// </summary>
    public class CloudFitRecord
    {
        [JsonProperty("object")] public string Object;
        [JsonProperty("cloud")] public string Cloud;
        /// <summary>cylinder or sphere.</summary>
        [JsonProperty("kind")] public string Kind;
        /// <summary>The two ends of the axis of a cylinder, or the centre of a sphere in <see cref="A"/>.</summary>
        [JsonProperty("a")] public double[] A;
        [JsonProperty("b", NullValueHandling = NullValueHandling.Ignore)] public double[] B;
        [JsonProperty("r")] public double Radius;
    }

    /// <summary>
    /// A line of the field whose profile a Pipe Segment took: the lines of the extraction, the pipe
    /// the user chose and the insulation the scan saw on it.
    /// </summary>
    public class CloudLineRecord
    {
        [JsonProperty("object")] public string Object;
        [JsonProperty("cloud")] public string Cloud;
        [JsonProperty("lines")] public List<string> Lines = new List<string>();
        [JsonProperty("nominal")] public string Nominal;
        [JsonProperty("schedule")] public string Schedule;
        /// <summary>The thickness of the insulation, mm.</summary>
        [JsonProperty("insulation")] public double Insulation;
        [JsonProperty("reversed", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Reversed;
    }

    /// <summary>The point clouds of a flowsheet.</summary>
    public class PlantClouds
    {
        [JsonProperty("v")] public int Version = 1;
        [JsonProperty("clouds")] public List<CloudReference> Clouds = new List<CloudReference>();
        [JsonProperty("fits", NullValueHandling = NullValueHandling.Ignore)] public List<CloudFitRecord> Fits;
        [JsonProperty("lines", NullValueHandling = NullValueHandling.Ignore)] public List<CloudLineRecord> Lines;
    }

    /// <summary>
    /// Keeps the point clouds of a flowsheet in its extra properties (key Plant3DCloud) and their
    /// caches in the user's data folder.
    /// </summary>
    public static class CloudStore
    {
        public const string Key = "Plant3DCloud";

        /// <summary>Where the caches go; tests point it somewhere else.</summary>
        public static string CacheRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DWSIM", "Plant3DClouds");

        static IDictionary<string, object> Props(DWSIM.Interfaces.IFlowsheet fs) => fs?.ExtraProperties as IDictionary<string, object>;

        /// <summary>The clouds of the flowsheet; an empty list when it has none or its text does not read.</summary>
        public static PlantClouds Load(DWSIM.Interfaces.IFlowsheet fs)
        {
            var text = Text(fs);
            if (text == null) return new PlantClouds();
            try
            {
                var c = JsonConvert.DeserializeObject<PlantClouds>(text) ?? new PlantClouds();
                if (c.Clouds == null) c.Clouds = new List<CloudReference>();
                c.Clouds.RemoveAll(x => x == null);
                c.Fits?.RemoveAll(x => x == null);
                if (c.Fits != null && c.Fits.Count == 0) c.Fits = null;
                foreach (var r in c.Clouds)
                {
                    if (r.Place == null) r.Place = new Placement3D { Up = UpAxis.Z };
                    if (r.Place.Offset == null || r.Place.Offset.Length != 3) r.Place.Offset = new double[3];
                    r.Hides?.RemoveAll(h => h == null || h.Centre == null || h.Half == null || h.Centre.Length != 3 || h.Half.Length != 3);
                    if (r.Hides != null && r.Hides.Count == 0) r.Hides = null;
                }
                return c;
            }
            catch { return new PlantClouds(); }
        }

        /// <summary>The key's text as it is kept, or null: what the undo of the 3D window keeps.</summary>
        public static string Text(DWSIM.Interfaces.IFlowsheet fs)
        {
            var props = Props(fs);
            object value;
            return props != null && props.TryGetValue(Key, out value) && value != null ? value.ToString() : null;
        }

        public static void SetText(DWSIM.Interfaces.IFlowsheet fs, string text)
        {
            var props = Props(fs);
            if (props == null) return;
            if (text == null) props.Remove(Key);
            else props[Key] = text;
        }

        /// <summary>Keeps the clouds, or takes the key away when the list is empty.</summary>
        public static void Save(DWSIM.Interfaces.IFlowsheet fs, PlantClouds clouds)
        {
            var props = Props(fs);
            if (props == null) return;
            if (clouds == null || clouds.Clouds.Count == 0) props.Remove(Key);
            else props[Key] = JsonConvert.SerializeObject(clouds, new Newtonsoft.Json.Converters.StringEnumConverter());
        }

        /// <summary>
        /// What tells a cloud file from another one: its length and the SHA-256 of its first and last
        /// 4 MB. A cloud has many GB, so hashing all of it would take minutes on every opening.
        /// </summary>
        public static string Fingerprint(string path)
        {
            const int part = 4 << 20;
            using (var sha = SHA256.Create())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var length = BitConverter.GetBytes(f.Length);
                sha.TransformBlock(length, 0, length.Length, null, 0);
                var buf = new byte[part];
                var n = PointCloudReader.Fill(f, buf, part);
                sha.TransformBlock(buf, 0, n, null, 0);
                if (f.Length > 2L * part)
                {
                    f.Position = f.Length - part;
                    n = PointCloudReader.Fill(f, buf, part);
                    sha.TransformBlock(buf, 0, n, null, 0);
                }
                else if (f.Length > part)
                {
                    n = PointCloudReader.Fill(f, buf, part);
                    sha.TransformBlock(buf, 0, n, null, 0);
                }
                sha.TransformFinalBlock(buf, 0, 0);
                return string.Concat(sha.Hash.Select(b => b.ToString("x2")));
            }
        }

        /// <summary>A reference to a cloud file, as a first import starts from.</summary>
        public static CloudReference Reference(string path, string flowsheetPath = null)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("The point cloud file was not found.", path);
            return new CloudReference
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Path = info.FullName,
                RelativePath = ModelImporter.Relative(flowsheetPath, info.FullName),
                Fingerprint = Fingerprint(info.FullName),
                Size = info.Length,
                Modified = info.LastWriteTimeUtc,
                Format = info.Extension.TrimStart('.').ToLowerInvariant()
            };
        }

        /// <summary>The folder of a cloud's cache.</summary>
        public static string CacheFolder(CloudReference r)
            => Path.Combine(CacheRoot, r.Fingerprint.Substring(0, Math.Min(24, r.Fingerprint.Length)) + "-v" + CloudOctree.Version);

        /// <summary>
        /// The cloud file of a reference: the absolute path, else the relative one next to the
        /// flowsheet (a project folder that was moved), else null.
        /// </summary>
        public static string Locate(CloudReference r, string flowsheetPath)
        {
            if (r == null) return null;
            if (!string.IsNullOrEmpty(r.Path) && File.Exists(r.Path)) return r.Path;
            if (!string.IsNullOrEmpty(r.RelativePath) && !string.IsNullOrWhiteSpace(flowsheetPath))
            {
                var p = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(flowsheetPath)) ?? "", r.RelativePath));
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>Whether the file differs from the one the reference was made from, by its size and its time.</summary>
        public static bool LooksChanged(CloudReference r, string path)
        {
            if (r == null || path == null || !File.Exists(path)) return false;
            var info = new FileInfo(path);
            return info.Length != r.Size || Math.Abs((info.LastWriteTimeUtc - r.Modified.ToUniversalTime()).TotalSeconds) > 2;
        }

        /// <summary>
        /// Opens the cache of a cloud, and makes it first when it is not there: the file is read in
        /// passes and its octree is written to the cache folder. The reference gets the count and
        /// the format the file has.
        /// </summary>
        public static CloudOctree Import(CloudReference r, string path = null, Action<string, double> progress = null, CancellationToken cancel = default(CancellationToken))
        {
            var folder = CacheFolder(r);
            if (!CloudOctree.Exists(folder))
            {
                path = path ?? r.Path;
                if (path == null || !File.Exists(path)) throw new FileNotFoundException("The point cloud file was not found.", path ?? "");
                var builder = new CloudOctreeBuilder { Progress = progress, Cancel = cancel };
                try { builder.Build(PointCloudReader.Open(path), folder, r.Fingerprint); }
                catch
                {
                    // a cache that was not finished is taken away, so that the next import starts again
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
                    throw;
                }
            }
            var tree = CloudOctree.Open(folder);
            r.Count = tree.Index.Count;
            if (!string.IsNullOrEmpty(tree.Index.Format)) r.Format = tree.Index.Format;
            return tree;
        }
    }
}
