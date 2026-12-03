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
using DWSIM.Drawing.SkiaSharp.PlantDesigner;
using DWSIM.UnitOperations.UnitOperations;

namespace DWSIM.Extensions.SolidCraft
{
    public static partial class PlantModelBuilder
    {
        /// <summary>
        /// When the route of a profile spans more than this (m), the pipe segment is drawn as a short spool, because the
        /// route would be larger than the plant around it (a pipeline).
        /// </summary>
        public const double RouteMaxExtent = 250;

        /// <summary>
        /// A pipe segment drawn along its hydraulic profile (the route of the 2.5D designer): the item's own line follows
        /// the legs, the fittings sit on their points, posts hold up the legs above the ground, and the streams join the
        /// line at its real inlet and outlet. The route is turned by quarter turns only, so that its inlet-to-outlet
        /// chord runs as close to +X as it can (the flowsheet reads from left to right), and legs that run along the
        /// plant's axes stay on them. Returns null (the short spool of earlier versions) when the profile doesn't carry a
        /// plan route (see <see cref="HasPlanRoute"/>), or when the route is too large for the plant (see
        /// <see cref="RouteMaxExtent"/>).
        /// </summary>
        static EquipmentItem RoutedPipeSegment(Pipe pipe)
        {
            if (!HasPlanRoute(pipe?.Profile)) return null;
            PlantDrawing d;
            try { d = pipe.Profile.ToDrawing(1.0); }
            catch (Exception) { return null; }
            if (d.Legs.Count == 0) return null;

            // the chain of points from the inlet, and the pipe of each leg
            var pts = new List<V3> { d.P(d.Legs[0].A) };
            var vertexIndex = new Dictionary<int, int> { [d.Legs[0].A] = 0 };
            foreach (var leg in d.Legs)
            {
                vertexIndex[leg.B] = pts.Count;
                pts.Add(d.P(leg.B));
            }

            double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
            double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
            double minZ = pts.Min(p => p.Z), maxZ = pts.Max(p => p.Z);
            if (Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ)) > RouteMaxExtent) return null;

            var odMax = d.Legs.Max(l => l.Pen.OuterDiameterM) * 1000;
            if (!(odMax > 0)) odMax = 114.3;
            var zBase = Math.Max(1500, odMax / 2 + 800);

            // a quarter turn that brings the chord nearest to +X
            var chord = pts[pts.Count - 1] - pts[0];
            var turn = 0;
            if (Math.Sqrt(chord.X * chord.X + chord.Y * chord.Y) > 1e-3)
            {
                var deg = Math.Atan2(chord.Y, chord.X) * 180 / Math.PI;
                turn = ((int)Math.Round(-deg / 90.0) * 90 % 360 + 360) % 360;
            }
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            Func<V3, Vec3> local = p => new Vec3((p.X - cx) * 1000, (p.Y - cy) * 1000, zBase + (p.Z - minZ) * 1000).TurnedZ(turn);
            var path = pts.Select(local).ToList();

            var item = new EquipmentItem { Routed = true };
            var inlet = InletStream(pipe.GraphicObject);

            // the item's own line: one run per stretch of the same pipe
            var start = 0;
            for (var i = 1; i <= d.Legs.Count; i++)
            {
                if (i < d.Legs.Count && d.Legs[i].Pen.OuterDiameterM == d.Legs[start].Pen.OuterDiameterM && d.Legs[i].Pen.InnerDiameterM == d.Legs[start].Pen.InnerDiameterM) continue;
                item.InternalPipes.Add(RouteRun(d.Legs[start].Pen, path.GetRange(start, i - start + 1), inlet, item.InternalPipes.Count));
                start = i;
            }

            // the fittings of a point, stacked along the leg after it (or before it, at the outlet)
            foreach (var g in d.Items.GroupBy(it => it.Vertex))
            {
                if (!vertexIndex.TryGetValue(g.Key, out var k)) continue;
                var inDir = k > 0 ? (path[k] - path[k - 1]).Normalized() : (path[1] - path[0]).Normalized();
                var outDir = k < path.Count - 1 ? (path[k + 1] - path[k]).Normalized() : inDir;
                var legOd = d.Legs[Math.Min(k, d.Legs.Count - 1)].Pen.OuterDiameterM * 1000;
                if (!(legOd > 0)) legOd = odMax;
                var run = item.InternalPipes.FirstOrDefault(r => r.Path.Contains(path[k])) ?? item.InternalPipes[0];
                var others = g.Where(it => !PipeRoute.IsBend(it.Kind)).ToList();
                var room = k < path.Count - 1 ? (path[k + 1] - path[k]).Length : (path[k] - path[k - 1]).Length;
                var along = k < path.Count - 1 ? outDir : inDir * -1;
                var gap = Math.Min(Math.Max(3 * legOd, 400), room / (others.Count + 1));
                for (var j = 0; j < others.Count; j++)
                {
                    var at = path[k] + along * (gap * (j + 1));
                    AddFitting(item, run, PipeRoute.GlyphOf(others[j].Kind), PipeRoute.ShortName(others[j].Kind), at, k < path.Count - 1 ? outDir : inDir, legOd);
                }
            }

            // posts under the legs that run level above the ground, at most 6 m apart
            for (var i = 0; i < path.Count - 1; i++)
            {
                var a = path[i];
                var b = path[i + 1];
                if (Math.Abs(b.Z - a.Z) > 1) continue;
                var od = d.Legs[i].Pen.OuterDiameterM * 1000;
                var under = Math.Min(a.Z, b.Z) - od / 2;
                if (under < 300) continue;
                var len = (b - a).Length;
                var n = Math.Max(1, (int)Math.Ceiling(len / 6000.0));
                for (var j = 0; j < n; j++)
                {
                    var p = a + (b - a) * ((j + 0.5) / n);
                    item.Parts.Add(Primitive.Box("support", new Vec3(p.X, p.Y, under / 2), 200, 200, under, EquipmentTemplates.Skirt));
                }
            }

            var all = path.ToList();
            item.Parts.ForEach(p => all.Add(p.Point));
            var hx = Math.Max(300, all.Max(p => Math.Abs(p.X)) + odMax);
            var hy = Math.Max(300, all.Max(p => Math.Abs(p.Y)) + odMax);
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = hx, HalfY = hy, ZBottom = path.Min(p => p.Z) - odMax / 2, ZTop = path.Max(p => p.Z) + odMax / 2 };

            item.Inlet = new ItemPort { At = path[0], Direction = (path[0] - path[1]).Normalized() };
            item.Outlet = new ItemPort { At = path[path.Count - 1], Direction = (path[path.Count - 1] - path[path.Count - 2]).Normalized() };

            var length = d.Legs.Sum(l => d.Length(l));
            Describe(item, "Total length (m)", length, false);
            Describe(item, "Outside diameter (mm)", odMax, false);
            Describe(item, "Height change (m)", pts[pts.Count - 1].Z - pts[0].Z, false);
            item.Properties["Route"] = d.Legs.Count + (d.Legs.Count == 1 ? " leg, " : " legs, ") + d.Items.Count + (d.Items.Count == 1 ? " fitting" : " fittings") + " (from the hydraulic profile)";
            return item;
        }

        /// <summary>
        /// Where the item of a routed Pipe Segment has to stand so that its pipe runs where the
        /// profile says (see <see cref="RoutedPipeSegment"/>, which draws the route round its own
        /// middle); null when the Pipe Segment is not drawn along its route.
        /// </summary>
        public static Placement RoutePlacement(Pipe pipe)
        {
            if (RoutedPipeSegment(pipe) == null) return null;
            var d = pipe.Profile.ToDrawing(1.0);
            var pts = new List<V3> { d.P(d.Legs[0].A) };
            foreach (var leg in d.Legs) pts.Add(d.P(leg.B));
            var odMax = d.Legs.Max(l => l.Pen.OuterDiameterM) * 1000;
            if (!(odMax > 0)) odMax = 114.3;
            var zBase = Math.Max(1500, odMax / 2 + 800);
            var chord = pts[pts.Count - 1] - pts[0];
            var turn = 0;
            if (Math.Sqrt(chord.X * chord.X + chord.Y * chord.Y) > 1e-3)
                turn = ((int)Math.Round(-Math.Atan2(chord.Y, chord.X) * 180 / Math.PI / 90.0) * 90 % 360 + 360) % 360;
            return new Placement
            {
                X = Math.Round((pts.Min(p => p.X) + pts.Max(p => p.X)) / 2 * 1000), Y = Math.Round((pts.Min(p => p.Y) + pts.Max(p => p.Y)) / 2 * 1000),
                Z = Math.Round(pts.Min(p => p.Z) * 1000 - zBase), Rot = (360 - turn) % 360
            };
        }

        /// <summary>
        /// True when a profile says where its pipe runs in the plant: a straight section with an azimuth, or a start
        /// point. A profile of an earlier version has neither (its legs only have lengths and rises), and its pipe
        /// segment keeps the spool it had.
        /// </summary>
        internal static bool HasPlanRoute(DWSIM.UnitOperations.UnitOperations.Auxiliary.Pipe.PipeProfile profile)
        {
            if (profile?.Sections == null || profile.Sections.Count == 0) return false;
            if (profile.StartX != 0 || profile.StartY != 0 || profile.StartZ != 0) return true;
            return profile.Sections.Values.Any(s => PipeRoute.IsStraight(s.TipoSegmento) && Math.Abs(Math.IEEERemainder(s.Azimuth, 360.0)) > 1e-6);
        }

        /// <summary>The material stream that feeds a pipe segment, or null.</summary>
        static DWSIM.Interfaces.IMaterialStream InletStream(DWSIM.Interfaces.IGraphicObject go)
        {
            if (go?.InputConnectors == null) return null;
            foreach (var cp in go.InputConnectors)
            {
                if (!cp.IsAttached || cp.AttachedConnector?.AttachedFrom == null) continue;
                if (go.Flowsheet?.SimulationObjects.TryGetValue(cp.AttachedConnector.AttachedFrom.Name, out var s) == true && s is DWSIM.Interfaces.IMaterialStream ms)
                    return ms;
            }
            return null;
        }

        /// <summary>A stretch of the item's own line, sized and coloured from the stream it carries.</summary>
        static PipeRun RouteRun(PipePen pen, List<Vec3> path, DWSIM.Interfaces.IMaterialStream inlet, int index)
        {
            var od = pen.OuterDiameterM * 1000;
            var id = pen.InnerDiameterM * 1000;
            if (!(od > 0)) od = 114.3;
            if (!(id > 0) || id >= od) id = od * 0.9;
            var run = SizePipe(inlet, index == 0 ? "route" : "route " + (index + 1));
            var nominal = PipeSizes.NearestByOuterDiameter(od);
            run.Size = Math.Abs(nominal.OD - od) < 1 ? nominal.Name : od.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mm OD";
            run.OuterDiameter = od;
            run.Wall = (od - id) / 2;
            run.Path = path;
            if (inlet != null)
            {
                var q = Finite(inlet.GetVolumetricFlow());
                run.Velocity = q > 0 ? q / (Math.PI * Math.Pow(id / 1000, 2) / 4) : 0;
                run.Flow = PhaseFlow.Of(inlet, id);
            }
            run.Properties["Size"] = run.Size;
            if (pen.Material != null) run.Properties["Material"] = pen.Material;
            return run;
        }

        /// <summary>A vector across a direction: horizontal when the direction isn't vertical, else along +X.</summary>
        static Vec3 Across(Vec3 dir)
        {
            var h = new Vec3(-dir.Y, dir.X, 0);
            return h.Length > 1e-6 ? h.Normalized() : Vec3.PlusX;
        }

        /// <summary>The way a valve's stem points: up from a pipe that isn't vertical, sideways from one that is.</summary>
        static Vec3 StemOf(Vec3 dir)
        {
            return Math.Abs(dir.Z) > 0.9 ? Across(dir) * -1 : Vec3.PlusZ;
        }

        static Primitive Along(string name, Vec3 centre, Vec3 dir, double diameter, double length, string color, bool metallic = true)
        {
            var c = Primitive.Cylinder(name, centre - dir * (length / 2), "X", diameter, length, color, metallic);
            c.AxisVector = dir;
            return c;
        }

        /// <summary>The solids of one fitting on the line at a point, with its flanges on the run.</summary>
        static void AddFitting(EquipmentItem item, PipeRun run, ItemGlyph glyph, string name, Vec3 at, Vec3 dir, double od)
        {
            var valve = EquipmentTemplates.Valve;
            var stem = StemOf(dir);
            Action<double> flanges = half =>
            {
                run.Flanges.Add(Tuple.Create(at - dir * half, dir * -1));
                run.Flanges.Add(Tuple.Create(at + dir * half, dir));
            };
            Action<double, bool> handwheel = (height, wheel) =>
            {
                var top = at + stem * height;
                item.Parts.Add(Along(name + " stem", at + stem * (height / 2), stem, Math.Max(20, 0.18 * od), height, EquipmentTemplates.Skid));
                if (!wheel)
                {
                    item.Parts.Add(Along(name + " lever", top + dir * (0.8 * od), dir, Math.Max(25, 0.15 * od), 1.6 * od, EquipmentTemplates.Skid));
                }
                else if (stem.Z > 0.9)
                {
                    item.Parts.Add(Primitive.Torus(name + " handwheel", top, Math.Max(60, 0.8 * od), Math.Max(10, 0.07 * od), valve));
                }
                else
                {
                    item.Parts.Add(Along(name + " handwheel", top, stem, Math.Max(120, 1.6 * od), Math.Max(15, 0.12 * od), valve, false));
                }
            };
            switch (glyph)
            {
                case ItemGlyph.GateValve:
                case ItemGlyph.GlobeValve:
                    item.Parts.Add(Primitive.Sphere(name + " body", at, 1.55 * od, valve, true));
                    item.Parts.Add(Along(name + " bonnet", at + stem * (0.9 * od), stem, 0.75 * od, 0.9 * od, valve));
                    handwheel(Math.Max(250, 2.6 * od), true);
                    flanges(0.95 * od);
                    break;
                case ItemGlyph.BallValve:
                    item.Parts.Add(Primitive.Sphere(name + " body", at, 1.6 * od, valve, true));
                    handwheel(Math.Max(120, 1.1 * od), false);
                    flanges(0.95 * od);
                    break;
                case ItemGlyph.ButterflyValve:
                    item.Parts.Add(Along(name + " body", at, dir, 1.75 * od, Math.Max(40, 0.45 * od), valve));
                    handwheel(Math.Max(150, 1.4 * od), false);
                    flanges(Math.Max(30, 0.35 * od));
                    break;
                case ItemGlyph.CheckValve:
                    item.Parts.Add(Along(name + " body", at, dir, 1.35 * od, 1.8 * od, valve));
                    item.Parts.Add(Along(name + " cover", at + stem * (0.75 * od), stem, 0.9 * od, Math.Max(30, 0.3 * od), valve));
                    flanges(0.95 * od);
                    break;
                case ItemGlyph.AngleValve:
                case ItemGlyph.Fitting:
                    item.Parts.Add(Primitive.Sphere(name + " body", at, 1.5 * od, valve, true));
                    handwheel(Math.Max(220, 2.2 * od), true);
                    flanges(0.9 * od);
                    break;
                case ItemGlyph.Reducer:
                case ItemGlyph.Expander:
                    item.Parts.Add(Along(name, at, dir, 1.15 * od, 1.5 * od, EquipmentTemplates.Steel));
                    break;
                case ItemGlyph.Tee:
                    {
                        var side = Across(dir);
                        item.Parts.Add(Along(name + " branch", at + side * (0.75 * od), side, od, 1.5 * od, EquipmentTemplates.Steel));
                        run.Flanges.Add(Tuple.Create(at + side * (1.5 * od), side));
                        break;
                    }
                case ItemGlyph.Restriction:
                    flanges(Math.Max(20, 0.15 * od));
                    item.Parts.Add(Primitive.Box(name + " tab", at + stem * (1.1 * od), Math.Max(10, 0.05 * od), Math.Max(40, 0.3 * od), Math.Max(60, 0.5 * od), EquipmentTemplates.Skid));
                    break;
                case ItemGlyph.Entrance:
                case ItemGlyph.Exit:
                    run.Flanges.Add(Tuple.Create(at, dir));
                    break;
            }
        }
    }

    /// <summary>Where a line joins an item that sets its own nozzles: the point (item frame, mm) and the outward direction.</summary>
    public class ItemPort
    {
        public Vec3 At;
        public Vec3 Direction;
    }
}
