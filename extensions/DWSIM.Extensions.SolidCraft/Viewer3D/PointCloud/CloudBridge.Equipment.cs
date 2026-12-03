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
using DWSIM.Interfaces;
using DWSIM.UnitOperations.UnitOperations;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>One line of the table of a piece of equipment: what the simulation has and what the field has.</summary>
    public class FieldQuantity
    {
        /// <summary>diameter (mm), length (m), orientation or elevation (m).</summary>
        public string Name;
        public string Unit;
        public double? Simulation, Field;
        /// <summary>The two values as words, for the orientation.</summary>
        public string SimulationText, FieldText;
        /// <summary>True when the object keeps this quantity, so that the field value can be written to it.</summary>
        public bool Writable;

        /// <summary>True when the two sides differ by more than a scan can tell: 2 % or 2 cm.</summary>
        public bool Differs
        {
            get
            {
                if (SimulationText != null || FieldText != null) return SimulationText != null && FieldText != null && SimulationText != FieldText;
                if (!Simulation.HasValue || !Field.HasValue) return false;
                var metres = Unit == "mm" ? 0.001 : 1.0;
                return Math.Abs(Simulation.Value - Field.Value) * metres > Math.Max(0.02, 0.02 * Math.Abs(Field.Value) * metres);
            }
        }
    }

    /// <summary>A flowsheet object beside the equipment of the field it stands for.</summary>
    public class EquipmentComparison
    {
        public string Object, Tag;
        /// <summary>The name of the equipment in the extraction, or null for a shape fitted by a click.</summary>
        public string Equipment;
        /// <summary>extraction or fit.</summary>
        public string Source;
        public List<FieldQuantity> Rows = new List<FieldQuantity>();
        public string Note;

        public FieldQuantity Row(string name) => Rows.FirstOrDefault(r => r.Name == name);
    }

    public static partial class CloudBridge
    {
        public const string Diameter = "diameter", Length = "length", Orientation = "orientation", Elevation = "elevation";

        class Shell
        {
            /// <summary>Diameter and length in metres, and the height of the lowest point of the shell.</summary>
            public double D, L, Bottom;
            public bool Horizontal;
        }

        /// <summary>The shell of a piece of equipment of the extraction in the frame of the plant: its longest cylinder, as long as all of them together.</summary>
        static Shell FieldShell(ExtractedEquipment e, CloudExtraction x, Placement3D place)
        {
            var scale = place.Scale > 0 ? place.Scale : 1;
            if (e.Sphere != null && (e.Cylinders == null || e.Cylinders.Count == 0))
            {
                var c = CloudScene.ToPlant(place, e.Sphere.Centre[0] + x.Origin[0], e.Sphere.Centre[1] + x.Origin[1], e.Sphere.Centre[2] + x.Origin[2]);
                var r = e.Sphere.Radius * scale;
                return new Shell { D = 2 * r, L = 2 * r, Bottom = c[2] - r };
            }
            if (e.Cylinders == null || e.Cylinders.Count == 0) return null;
            var main = e.Cylinders.OrderByDescending(c => CloudFit.Distance(c.A, c.B)).First();
            var axis = Direction(main.A, main.B);
            double low = double.MaxValue, high = double.MinValue, bottom = double.MaxValue;
            var horizontal = Math.Abs(axis[2]) < 0.5;
            foreach (var c in e.Cylinders)
                foreach (var p in new[] { c.A, c.B })
                {
                    var t = (p[0] - main.A[0]) * axis[0] + (p[1] - main.A[1]) * axis[1] + (p[2] - main.A[2]) * axis[2];
                    low = Math.Min(low, t);
                    high = Math.Max(high, t);
                    var z = CloudScene.ToPlant(place, p[0] + x.Origin[0], p[1] + x.Origin[1], p[2] + x.Origin[2])[2];
                    bottom = Math.Min(bottom, horizontal ? z - c.Radius * scale : z);
                }
            return new Shell { D = 2 * main.Radius * scale, L = (high - low) * scale, Bottom = bottom, Horizontal = horizontal };
        }

        static Shell FieldShell(CloudFitRecord f, Placement3D place)
        {
            var scale = place.Scale > 0 ? place.Scale : 1;
            var a = CloudScene.ToPlant(place, f.A[0], f.A[1], f.A[2]);
            var r = f.Radius * scale;
            if (f.Kind == "sphere" || f.B == null) return new Shell { D = 2 * r, L = 2 * r, Bottom = a[2] - r };
            var b = CloudScene.ToPlant(place, f.B[0], f.B[1], f.B[2]);
            var horizontal = Math.Abs(Direction(a, b)[2]) < 0.5;
            return new Shell { D = 2 * r, L = CloudFit.Distance(a, b), Horizontal = horizontal, Bottom = horizontal ? Math.Min(a[2], b[2]) - r : Math.Min(a[2], b[2]) };
        }

        /// <summary>The shell the simulation gives an object: the dimensions of a vessel, or the shape its item is drawn with.</summary>
        static Shell SimulationShell(ISimulationObject obj)
        {
            var vessel = obj as Vessel;
            if (vessel != null && vessel.Dimensions != null && vessel.Dimensions.Count >= 2 && vessel.Dimensions[0].Value > 0 && vessel.Dimensions[1].Value > 0)
            {
                var lying = false;
                try { lying = Convert.ToInt32(vessel.GetDynamicProperty("Vessel Orientation")) == 1; } catch (Exception) { }
                return new Shell { D = vessel.Dimensions[0].Value / 1000, L = vessel.Dimensions[1].Value, Horizontal = lying };
            }
            try
            {
                var go = obj.GraphicObject;
                var e = PlantModelBuilder.CreateItem(obj, go.ObjectType, new List<string>())?.Envelope;
                if (e == null || e.Kind == EnvelopeKind.Box || e.Kind == EnvelopeKind.Point) return null;
                var horizontal = e.Kind == EnvelopeKind.HorizontalCylinder;
                var d = horizontal ? Math.Min(2 * e.HalfY, Math.Max(0, e.ZTop - e.ZBottom)) : 2 * Math.Min(e.HalfX, e.HalfY);
                var l = horizontal ? 2 * e.HalfX : Math.Max(0, e.ZTop - e.ZBottom);
                return d > 0 && l > 0 ? new Shell { D = d / 1000, L = l / 1000, Horizontal = horizontal } : null;
            }
            catch (Exception) { return null; }
        }

        static EquipmentComparison Compare(ISimulationObject obj, Shell field, string equipment, string source)
        {
            var sim = SimulationShell(obj);
            var keeps = obj is Vessel || obj is Tank;
            var c = new EquipmentComparison { Object = obj.Name, Tag = obj.GraphicObject?.Tag ?? obj.Name, Equipment = equipment, Source = source };
            c.Rows.Add(new FieldQuantity { Name = Diameter, Unit = "mm", Simulation = sim == null ? (double?)null : Math.Round(1000 * sim.D), Field = Math.Round(1000 * field.D), Writable = keeps });
            c.Rows.Add(new FieldQuantity { Name = Length, Unit = "m", Simulation = sim == null ? (double?)null : Math.Round(sim.L, 3), Field = Math.Round(field.L, 3), Writable = keeps });
            c.Rows.Add(new FieldQuantity { Name = Orientation, SimulationText = sim == null ? null : sim.Horizontal ? "horizontal" : "vertical", FieldText = field.Horizontal ? "horizontal" : "vertical", Writable = obj is Vessel });
            // the simulation does not keep an elevation for a piece of equipment: the field one is there to be read
            c.Rows.Add(new FieldQuantity { Name = Elevation, Unit = "m", Field = Math.Round(field.Bottom, 3) });
            if (obj is Tank) c.Note = "A tank keeps its volume, which is written from the diameter and the length.";
            else if (!keeps) c.Note = "The simulation does not keep a shell for this object, so the table is only to be read.";
            return c;
        }

        /// <summary>
        /// The table "simulation and field" of every flowsheet object that stands for a piece of
        /// equipment of the extraction (by the groups of the plant model review) or that was made
        /// from a shape fitted by a click (the fits kept with the clouds).
        /// </summary>
        public static List<EquipmentComparison> Compare(IFlowsheet fs, CloudExtraction x, Placement3D place, IEnumerable<ModelGroup> groups, IEnumerable<CloudFitRecord> fits = null, Func<CloudFitRecord, Placement3D> placeOf = null)
        {
            var list = new List<EquipmentComparison>();
            var held = (groups ?? new List<ModelGroup>()).Where(g => g.Min != null && g.Max != null && g.Objects().Any()).ToList();
            if (x != null)
                foreach (var g in held)
                {
                    // the equipment of the extraction inside the box of the group, the largest one first
                    ExtractedEquipment best = null;
                    Shell shell = null;
                    foreach (var e in x.Equipment)
                    {
                        var c = CloudScene.ToPlant(place, (e.Min[0] + e.Max[0]) / 2 + x.Origin[0], (e.Min[1] + e.Max[1]) / 2 + x.Origin[1], (e.Min[2] + e.Max[2]) / 2 + x.Origin[2]);
                        var inside = true;
                        for (var k = 0; k < 3; k++) if (c[k] < g.Min[k] - 0.3 || c[k] > g.Max[k] + 0.3) inside = false;
                        if (!inside) continue;
                        var s = FieldShell(e, x, place);
                        if (s == null || shell != null && s.D * s.L <= shell.D * shell.L) continue;
                        best = e;
                        shell = s;
                    }
                    if (best == null) continue;
                    foreach (var id in g.Objects())
                    {
                        ISimulationObject obj;
                        if (fs.SimulationObjects.TryGetValue(id, out obj) && list.All(q => q.Object != id)) list.Add(Compare(obj, shell, best.Name, "extraction"));
                    }
                }
            foreach (var f in fits ?? new List<CloudFitRecord>())
            {
                ISimulationObject obj;
                var where = placeOf?.Invoke(f);
                if (where == null || f.A == null || !fs.SimulationObjects.TryGetValue(f.Object ?? "", out obj) || list.Any(q => q.Object == f.Object)) continue;
                list.Add(Compare(obj, FieldShell(f, where), null, "fit"));
            }
            return list.OrderBy(c => c.Tag, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Writes to an object the field values the user accepted (<see cref="Diameter"/>,
        /// <see cref="Length"/>, <see cref="Orientation"/>); the others keep what the simulation
        /// has. Returns the names of the quantities written.
        /// </summary>
        public static List<string> Accept(IFlowsheet fs, EquipmentComparison c, IEnumerable<string> accepted)
        {
            var written = new List<string>();
            ISimulationObject obj;
            if (c == null || !fs.SimulationObjects.TryGetValue(c.Object ?? "", out obj)) return written;
            var take = new HashSet<string>((accepted ?? new string[0]).Where(n => c.Row(n) != null && c.Row(n).Writable));
            if (take.Count == 0) return written;
            Func<string, double> value = name =>
            {
                var r = c.Row(name);
                return (take.Contains(name) || !r.Simulation.HasValue ? r.Field : r.Simulation) ?? 0;
            };
            var o = c.Row(Orientation);
            var horizontal = (take.Contains(Orientation) || o.SimulationText == null ? o.FieldText : o.SimulationText) == "horizontal";
            double d = value(Diameter), l = value(Length);
            var vessel = obj as Vessel;
            if (vessel != null)
            {
                // only what was accepted is written, so that a dimension DWSIM works out stays its own
                if (vessel.Dimensions == null || vessel.Dimensions.Count < 2) vessel.CreateDimensionsList();
                if (take.Contains(Diameter)) { vessel.Dimensions[0].Value = Math.Round(d); vessel.Dimensions[0].IsUserDefined = true; }
                if (take.Contains(Length)) { vessel.Dimensions[1].Value = Math.Round(l, 3); vessel.Dimensions[1].IsUserDefined = true; }
                if (take.Contains(Orientation)) vessel.SetDynamicProperty("Vessel Orientation", horizontal ? 1 : 0);
            }
            else
            {
                var tank = obj as Tank;
                if (tank == null || !(d > 0 && l > 0)) return written;
                tank.Volume = Math.PI / 4 * Math.Pow(d / 1000, 2) * l;
                tank.UpdateDimensionsList();
                take.Remove(Orientation);
            }
            written.AddRange(new[] { Diameter, Length, Orientation }.Where(take.Contains));
            return written;
        }
    }
}
