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
using System.Threading;
using DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.Fluent
{
    /// <summary>
    /// The point clouds of the plant (laser scans): the files the flowsheet points to, their place
    /// in the plant, the shapes fitted to their points, the plant that DWSIM finds in them, what
    /// the field says to the simulation, and the checks of an existing plant (hidden volumes,
    /// clashes and the deviation map). Lengths are in metres, in the frame of the plant, Z up.
    /// The flowsheet keeps the path of each file and never its points.
    /// </summary>
    public sealed class Plant3DCloud
    {
        readonly Plant3D plant;

        internal Plant3DCloud(Plant3D owner)
        {
            plant = owner;
        }

        DWSIM.Interfaces.IFlowsheet Fs => plant.Flowsheet;

        // --- the clouds of the flowsheet --------------------------------------------------------

        /// <summary>
        /// The clouds of the flowsheet as the scene has them: id, name, count, hidden, the place
        /// (off, rot), the hidden volumes, the places of the scanner and the deviation map.
        /// </summary>
        public JArray List()
        {
            return CloudScene.Info(Fs) ?? new JArray();
        }

        /// <summary>One cloud of <see cref="List"/>, by its id or its file name; the only one without a name.</summary>
        public JObject Info(string cloud = null)
        {
            var id = IdOf(cloud);
            return List().OfType<JObject>().First(c => (string)c["id"] == id);
        }

        /// <summary>The id of a cloud, by its id or its file name; the only cloud of the flowsheet without a name.</summary>
        public string IdOf(string cloud = null)
        {
            var list = CloudStore.Load(Fs).Clouds;
            if (list.Count == 0) throw new Plant3DException("the flowsheet does not have a point cloud");
            if (string.IsNullOrWhiteSpace(cloud))
            {
                if (list.Count == 1) return list[0].Id;
                throw new Plant3DException("the flowsheet has " + list.Count + " point clouds: say which one by its id or its file name");
            }
            var found = list.FirstOrDefault(c => c.Id == cloud)
                ?? list.FirstOrDefault(c => string.Equals(Path.GetFileName(c.Path ?? ""), cloud, StringComparison.OrdinalIgnoreCase))
                ?? list.FirstOrDefault(c => string.Equals(Path.GetFileNameWithoutExtension(c.Path ?? ""), cloud, StringComparison.OrdinalIgnoreCase));
            if (found == null) throw new Plant3DException("the flowsheet does not have the point cloud '" + cloud + "'");
            return found.Id;
        }

        /// <summary>What runs in the background now: importing, extracting, comparing, or null.</summary>
        public string Busy()
        {
            var link = plant.Link;
            return link.ImportingCloud ? "importing" : link.ExtractingCloud ? "extracting" : link.ComparingCloud ? "comparing" : null;
        }

        /// <summary>
        /// Adds a point cloud file (E57, LAS, PTS, PTX, XYZ, a PLY of points) and waits until DWSIM
        /// has indexed it; returns its info. The index is made once for each file and kept in the
        /// cache of this computer.
        /// </summary>
        public JObject Import(string path, int timeoutSeconds = 3600)
        {
            var had = new HashSet<string>(CloudStore.Load(Fs).Clouds.Select(c => c.Id));
            var status = Run(SceneProtocol.CloudImport, new JObject { ["path"] = path }, SceneProtocol.CloudStatus, timeoutSeconds, m => Ended(m, "done"));
            Check(status, "the point cloud was not read");
            var made = CloudStore.Load(Fs).Clouds.FirstOrDefault(c => !had.Contains(c.Id));
            if (made == null) throw new Plant3DException("the point cloud was not added to the flowsheet");
            return Info(made.Id);
        }

        /// <summary>Takes a cloud out of the flowsheet; its file and its cache stay.</summary>
        public Plant3DCloud Remove(string cloud = null)
        {
            plant.Send(SceneProtocol.CloudRemove, new JObject { ["id"] = IdOf(cloud) });
            return this;
        }

        /// <summary>Shows or hides a cloud.</summary>
        public Plant3DCloud Show(string cloud = null, bool shown = true)
        {
            plant.Send(SceneProtocol.CloudShow, new JObject { ["id"] = IdOf(cloud), ["hidden"] = !shown });
            return this;
        }

        /// <summary>Puts the origin of a cloud at a place of the plant, metres, and turns it about the vertical, degrees.</summary>
        public Plant3DCloud Place(string cloud, double x, double y, double z = 0, double rotation = 0)
        {
            plant.Send(SceneProtocol.CloudPlace, new JObject { ["id"] = IdOf(cloud), ["off"] = new JArray(x, y, z), ["rot"] = rotation });
            return this;
        }

        // --- measuring --------------------------------------------------------------------------

        /// <summary>
        /// The first point of the clouds along a ray (what a click of the window finds): its
        /// origin and its direction, metres, and the width of the ray. Null when the ray misses.
        /// </summary>
        public double[] Pick(double[] origin, double[] direction, double width = 0.03, int timeoutSeconds = 120)
        {
            if (origin == null || origin.Length != 3 || direction == null || direction.Length != 3) throw new Plant3DException("a ray has an origin and a direction of three numbers each");
            var key = Guid.NewGuid().ToString("N");
            var answer = Run(SceneProtocol.CloudPick, new JObject { ["origin"] = new JArray(origin), ["dir"] = new JArray(direction), ["width"] = width, ["ref"] = key },
                SceneProtocol.CloudPicked, timeoutSeconds, m => (string)m["ref"] == key);
            var point = answer["point"];
            if (point == null || point.Type == JTokenType.Null)
            {
                if (answer["ok"] != null && !(bool)answer["ok"] && answer["message"] != null) throw new Plant3DException((string)answer["message"]);
                return null;
            }
            return CloudMeasure.Numbers(point);
        }

        /// <summary>The point of the clouds straight below a place of the plant (a ray that goes down from the height given); null without one.</summary>
        public double[] PointBelow(double x, double y, double fromZ = 1000)
        {
            return Pick(new[] { x, y, fromZ }, new[] { 0.0, 0, -1 });
        }

        /// <summary>
        /// Fits a shape to the points round a point of a cloud: cylinder (a pipe or a shell), line
        /// (a pipe followed through its bends), plane or sphere. The answer has ok, kind and the
        /// sizes of the shape (see the protocol); ok is false, with a message, when the points do
        /// not make the shape.
        /// </summary>
        public JObject Fit(string kind, double x, double y, double z, string cloud = null, int timeoutSeconds = 300)
        {
            var key = Guid.NewGuid().ToString("N");
            return Run(SceneProtocol.CloudFit, new JObject { ["id"] = IdOf(cloud), ["kind"] = kind ?? "cylinder", ["point"] = new JArray(x, y, z), ["ref"] = key },
                SceneProtocol.CloudFitted, timeoutSeconds, m => (string)m["ref"] == key);
        }

        /// <summary>Makes a unit operation from a fitted cylinder or sphere, where the scan has it; returns id, tag and what was done.</summary>
        public JObject Create(JObject fit, string objectType, string tag = null)
        {
            var m = new JObject { ["fit"] = Fitted(fit), ["objectType"] = objectType };
            if (tag != null) m["tag"] = tag;
            return plant.Send(SceneProtocol.CloudCreate, m);
        }

        /// <summary>Gives an object of the flowsheet the place and the size of a fitted cylinder or sphere.</summary>
        public JObject Adopt(JObject fit, string tag)
        {
            return plant.Send(SceneProtocol.CloudCreate, new JObject { ["fit"] = Fitted(fit), ["id"] = plant.IdOf(tag) });
        }

        static JObject Fitted(JObject fit)
        {
            if (fit == null || !((bool?)fit["ok"] ?? false)) throw new Plant3DException("an object is made from a shape that was fitted to the cloud");
            return (JObject)fit.DeepClone();
        }

        // --- the plant in the cloud ---------------------------------------------------------------

        /// <summary>
        /// Finds the plant in a cloud (the ground, walls and platforms, pipes joined into lines,
        /// shells, spheres and the bodies that are left) and waits for it. The result takes the
        /// place of the flowsheet's plant model, to be reviewed with <see cref="Plant3D.Model"/>;
        /// when the flowsheet has a model that did not come from a cloud, replace has to be true.
        /// The simulation is not changed. Returns what was found, in words, under "message".
        /// </summary>
        public JObject Extract(string cloud = null, bool replace = false, int timeoutSeconds = 3600)
        {
            var status = Run(SceneProtocol.CloudExtract, new JObject { ["id"] = IdOf(cloud), ["replace"] = replace }, SceneProtocol.CloudStatus, timeoutSeconds,
                m => Ended(m, "extracted", "cancelled"));
            Check(status, "the plant was not found in the point cloud");
            return status;
        }

        /// <summary>Stops the extraction that runs.</summary>
        public Plant3DCloud CancelExtract()
        {
            plant.Send(SceneProtocol.CloudExtract, new JObject { ["cancel"] = true });
            return this;
        }

        /// <summary>
        /// What the extraction says to the simulation: the lines of the field with their hydraulic
        /// profiles and the Pipe Segment or stream each would go to, the table "simulation and
        /// field" of each piece of equipment, and the Pipe Segments of the flowsheet.
        /// </summary>
        public JObject Bridge(string cloud = null, string schedule = null)
        {
            var m = new JObject();
            if (cloud != null) m["id"] = IdOf(cloud);
            if (schedule != null) m["schedule"] = schedule;
            return plant.Send(SceneProtocol.CloudBridge, m);
        }

        /// <summary>
        /// Writes the profile of a line of the field (its name in <see cref="Bridge"/>) to a Pipe
        /// Segment, or to a new one put in the place of a material stream. The scan only gives the
        /// outside diameter, so the schedule is given here. The insulation is a thickness in mm.
        /// </summary>
        public JObject ApplyLine(string line, string target, string schedule = "40", string nominal = null, double? insulation = null,
            bool reversed = false, bool tees = true, string newTag = null, string cloud = null)
        {
            var m = new JObject { ["line"] = line, ["target"] = plant.IdOf(target), ["schedule"] = schedule, ["reversed"] = reversed, ["tees"] = tees };
            if (cloud != null) m["id"] = IdOf(cloud);
            if (nominal != null) m["nominal"] = nominal;
            if (insulation.HasValue) m["insulation"] = insulation.Value;
            if (newTag != null) m["tag"] = newTag;
            return plant.Send(SceneProtocol.CloudLineApply, m);
        }

        /// <summary>Writes to an object the field values of the quantities named (diameter, length, orientation).</summary>
        public JObject Accept(string tag, params string[] quantities)
        {
            return plant.Send(SceneProtocol.CloudAccept, new JObject { ["object"] = plant.IdOf(tag), ["accept"] = new JArray(quantities ?? new string[0]) });
        }

        // --- an existing plant ----------------------------------------------------------------------

        /// <summary>
        /// Hides the points of a cloud inside a box of the plant (its two corners, metres): what
        /// was demolished, or what is in the way. The clicks, the clash list and the deviation map
        /// leave those points out.
        /// </summary>
        public Plant3DCloud HideVolume(double[] min, double[] max, string name = null, string cloud = null)
        {
            if (min == null || min.Length != 3 || max == null || max.Length != 3) throw new Plant3DException("a volume has two corners of three numbers each");
            var m = new JObject { ["id"] = IdOf(cloud), ["box"] = new JArray(min[0], min[1], min[2], max[0], max[1], max[2]) };
            if (name != null) m["name"] = name;
            plant.Send(SceneProtocol.CloudHide, m);
            return this;
        }

        /// <summary>Shows the points of a hidden volume again (its place in the list, from 0), or of all of them without index.</summary>
        public Plant3DCloud RestoreVolume(int? index = null, string cloud = null)
        {
            var m = new JObject { ["id"] = IdOf(cloud) };
            if (index.HasValue) m["index"] = index.Value;
            plant.Send(SceneProtocol.CloudRestore, m);
            return this;
        }

        /// <summary>
        /// The objects of the flowsheet that have points of the clouds inside them, deeper than the
        /// tolerance (metres). Without tags the new ones are tested: the equipment the scan did not
        /// see, and the lines that start or end at one of them. The answer has tested, text and
        /// items (tag, line, points, depth, at). The simulation is not changed.
        /// </summary>
        public JObject Clashes(double tolerance = 0.05, params string[] tags)
        {
            var key = Guid.NewGuid().ToString("N");
            var m = new JObject { ["tolerance"] = tolerance, ["ref"] = key };
            if (tags != null && tags.Length > 0) m["objects"] = new JArray(tags.Select(t => plant.IdOf(t)));
            var answer = Run(SceneProtocol.CloudClash, m, SceneProtocol.CloudClashes, 1800, x => (string)x["ref"] == key);
            if (!((bool?)answer["ok"] ?? false)) throw new Plant3DException((string)answer["text"] ?? "the flowsheet was not tested against the point cloud");
            return answer;
        }

        /// <summary>
        /// Writes the deviation map of a cloud and waits for it: the distance of each point to the
        /// equipment and the lines of the flowsheet (against "flowsheet") or to the plant model
        /// (against "model"), up to the range in metres. Returns the info of the cloud, whose
        /// deviationText says what the map shows.
        /// </summary>
        public JObject Deviation(string cloud = null, double range = 0.1, string against = "flowsheet", int timeoutSeconds = 3600)
        {
            var id = IdOf(cloud);
            var status = Run(SceneProtocol.CloudDeviation, new JObject { ["id"] = id, ["range"] = range, ["against"] = against }, SceneProtocol.CloudStatus, timeoutSeconds,
                m => Ended(m, "compared"));
            Check(status, "the deviation map was not written");
            return Info(id);
        }

        /// <summary>Takes the deviation map of a cloud away.</summary>
        public Plant3DCloud ClearDeviation(string cloud = null)
        {
            plant.Send(SceneProtocol.CloudDeviation, new JObject { ["id"] = IdOf(cloud), ["clear"] = true });
            return this;
        }

        // --- a scan made by DWSIM -------------------------------------------------------------------

        /// <summary>
        /// Writes a synthetic laser scan of the plant as the 3D window draws it (E57, LAS, PLY, PTS
        /// or XYZ, by the extension of the path): scanner stations spread over the plant, each one
        /// seeing what is not hidden from it, with the noise of a real instrument. It serves to try
        /// the point cloud tools without a scan. The angle step is in degrees, the noise and the
        /// distance between stations in metres. Returns the number of points.
        /// </summary>
        public long WriteSynthetic(string path, double angleStep = 0.25, double noise = 0.002, double stationSpacing = 12, double maxRange = 40)
        {
            if (!(angleStep >= 0.02 && angleStep <= 5)) throw new Plant3DException("the angle step of a synthetic scan is between 0.02 and 5 degrees");
            var scan = SyntheticScan.FromModel(SceneBuilder.Model(Fs));
            if (scan.Shapes.Count == 0) throw new Plant3DException("the flowsheet does not have equipment to scan");
            scan.AngleStep = angleStep;
            scan.Noise = Math.Max(0, noise);
            scan.StationSpacing = Math.Max(2, stationSpacing);
            scan.MaxRange = Math.Max(5, maxRange);
            try { return PointCloudWriter.Write(path, scan).Count; }
            catch (NotSupportedException ex) { throw new Plant3DException(ex.Message); }
        }

        // --- waiting --------------------------------------------------------------------------------

        static bool Ended(JObject status, params string[] states)
        {
            var s = (string)status["state"];
            return s == "failed" || states.Contains(s);
        }

        static void Check(JObject status, string otherwise)
        {
            var s = status == null ? null : (string)status["state"];
            if (s == "failed") throw new Plant3DException((string)status["message"] ?? otherwise);
            if (s == "cancelled") throw new Plant3DException((string)status["message"] ?? "it was cancelled");
        }

        /// <summary>Sends a command that answers later, and waits for the message that tells how it went.</summary>
        JObject Run(string type, JObject m, string waitFor, int timeoutSeconds, Func<JObject, bool> final)
        {
            var link = plant.Link;
            JObject got = null, error = null;
            using (var done = new ManualResetEventSlim(false))
            {
                Action<JObject> seen = x =>
                {
                    if (done.IsSet) return;
                    var t = SceneProtocol.TypeOf(x);
                    if (t == SceneProtocol.Error && (string)x["for"] == type) { error = x; done.Set(); }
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
}
