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
using DWSIM.Interfaces;
using DWSIM.UnitOperations.UnitOperations;

namespace DWSIM.Extensions.SolidCraft
{
    // The sizes the 3D window keeps (PlantSizes): the item a unit operation gives is stretched to them.
    public static partial class PlantModelBuilder
    {
        /// <summary>The smallest and largest length, width or height an item may be given, mm.</summary>
        public const double MinSize = 100, MaxSize = 500000;

        /// <summary>
        /// The size of an item's envelope in its own frame (length along X, width along Y, height of
        /// the top above the ground, mm); zero for an item that cannot be sized (a point node).
        /// </summary>
        public static Vec3 SizeOf(EquipmentItem item)
        {
            var e = item?.Envelope;
            if (e == null || e.Kind == EnvelopeKind.Point || !item.Visible || item.Routed) return default(Vec3);
            var top = e.ZTop > 0 ? e.ZTop : item.Parts.Max(p => p.Point.Z + Math.Max(p.SizeZ / 2, p.Height));
            if (!(e.HalfX > 0 && e.HalfY > 0 && top > 0)) return default(Vec3);
            return new Vec3(2 * e.HalfX, 2 * e.HalfY, top);
        }

        /// <summary>
        /// The size the unit operation gives its item now, as the 3D model would draw it without a
        /// kept size; zero when it has no item or the item cannot be sized.
        /// </summary>
        public static Vec3 NaturalSize(ISimulationObject obj)
        {
            var go = obj?.GraphicObject;
            if (go == null || IsSkipped(go.ObjectType) || IsLogicalExtension(obj)) return default(Vec3);
            try { return SizeOf(CreateItem(obj, go.ObjectType, new List<string>())); }
            catch (Exception) { return default(Vec3); }
        }

        /// <summary>
        /// Stretches an item, still in its own frame, to a size (see <see cref="SizeOf"/>): its
        /// solids, envelope, footprint and own lines. A round part stays round: its diameter takes the
        /// mean of the two stretches across its axis.
        /// </summary>
        internal static void Stretch(EquipmentItem item, ItemSize size)
        {
            var now = SizeOf(item);
            if (now.X <= 0 || size == null || !size.Valid) return;
            double sx = size.L / now.X, sy = size.W / now.Y, sz = size.H / now.Z;
            if (Math.Abs(sx - 1) < 1e-6 && Math.Abs(sy - 1) < 1e-6 && Math.Abs(sz - 1) < 1e-6) return;
            Func<Vec3, Vec3> at = v => new Vec3(v.X * sx, v.Y * sy, v.Z * sz);
            var volume = Math.Pow(sx * sy * sz, 1.0 / 3);
            foreach (var p in item.Parts)
            {
                p.Point = at(p.Point);
                var axis = p.AxisVector ?? (p.Axis == "X" ? Vec3.PlusX : p.Axis == "Y" ? new Vec3(0, 1, 0) : Vec3.PlusZ);
                var along = at(axis).Length;
                var across = Math.Sqrt(sx * sy * sz / along);
                switch (p.Kind)
                {
                    case PrimitiveKind.Cylinder:
                        p.Height *= along;
                        p.Diameter *= across;
                        if (p.AxisVector.HasValue) p.AxisVector = at(axis).Normalized();
                        break;
                    case PrimitiveKind.Head:
                        p.Depth *= along;
                        p.Diameter *= across;
                        if (p.AxisVector.HasValue) p.AxisVector = at(axis).Normalized();
                        break;
                    case PrimitiveKind.Box:
                        p.SizeX *= sx;
                        p.SizeY *= sy;
                        p.SizeZ *= sz;
                        break;
                    case PrimitiveKind.Sphere:
                        p.Diameter *= volume;
                        break;
                    case PrimitiveKind.Torus:
                        p.Major *= Math.Sqrt(sx * sy);
                        p.Minor *= volume;
                        break;
                }
            }
            var e = item.Envelope;
            e.HalfX *= sx;
            e.HalfY *= sy;
            e.ZBottom *= sz;
            e.ZTop *= sz;
            e.HeadDepth *= e.Kind == EnvelopeKind.HorizontalCylinder ? sx : sz;
            item.FootprintX *= sx;
            item.FootprintY *= sy;
            item.FootprintOffsetX *= sx;
            item.FootprintOffsetY *= sy;
            foreach (var run in item.InternalPipes) run.Path = run.Path.Select(at).ToList();
        }

        /// <summary>
        /// Gives a vessel the shell that was measured on the plant: its diameter and its length (mm)
        /// and whether it lies down. False for an object that is not a vessel.
        /// </summary>
        public static bool ApplyShell(ISimulationObject obj, double diameter, double length, bool horizontal)
        {
            var vessel = obj as Vessel;
            if (vessel == null || !(diameter > 0 && length > 0)) return false;
            vessel.SetDynamicProperty("Vessel Orientation", horizontal ? 1 : 0);
            if (vessel.Dimensions == null || vessel.Dimensions.Count < 2) vessel.CreateDimensionsList();
            vessel.Dimensions[0].Value = Math.Round(diameter);
            vessel.Dimensions[0].IsUserDefined = true;
            vessel.Dimensions[1].Value = Math.Round(length) / 1000;
            vessel.Dimensions[1].IsUserDefined = true;
            return true;
        }

        /// <summary>
        /// Gives a unit operation added in the 3D window the dimensions of its item at a size, when it
        /// has dimensions that can be set: a vessel (diameter and length, kept as the user's) or a
        /// tank (volume). False when it has none.
        /// </summary>
        public static bool ApplySize(ISimulationObject obj, ItemSize size)
        {
            var go = obj?.GraphicObject;
            if (go == null || size == null || !size.Valid) return false;
            var vessel = obj as Vessel;
            var tank = obj as Tank;
            if (vessel == null && tank == null) return false;
            var item = CreateItem(obj, go.ObjectType, new List<string>());
            Stretch(item, size);
            var e = item.Envelope;
            var horizontal = e.Kind == EnvelopeKind.HorizontalCylinder;
            // the shell: the diameter across the axis and the length along it, mm
            var d = horizontal ? Math.Min(2 * e.HalfY, Math.Max(0, e.ZTop - e.ZBottom)) : 2 * Math.Min(e.HalfX, e.HalfY);
            var l = horizontal ? 2 * e.HalfX : Math.Max(0, e.ZTop - e.ZBottom);
            if (!(d > 0 && l > 0)) return false;
            if (vessel != null)
            {
                if (vessel.Dimensions == null || vessel.Dimensions.Count < 2) vessel.CreateDimensionsList();
                vessel.Dimensions[0].Value = Math.Round(d);
                vessel.Dimensions[0].IsUserDefined = true;
                vessel.Dimensions[1].Value = Math.Round(l) / 1000;
                vessel.Dimensions[1].IsUserDefined = true;
                return true;
            }
            tank.Volume = Math.PI / 4 * Math.Pow(d / 1000, 2) * l / 1000;
            tank.UpdateDimensionsList();
            return true;
        }
    }
}
