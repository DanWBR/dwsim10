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
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.UnitOperations.Reactors;
using DWSIM.UnitOperations.UnitOperations;
using ObjectType = DWSIM.Interfaces.Enums.GraphicObjects.ObjectType;

namespace DWSIM.Extensions.SolidCraft
{
    /// <summary>
    /// Turns a flowsheet into a <see cref="PlantModel"/>: each unit operation becomes equipment sized
    /// from its own data (or estimated from its streams when it has none), placed where its icon is
    /// on the canvas, and each material stream becomes a pipe between the nozzles of the items it
    /// connects, sized for a typical velocity of its phase.
    /// </summary>
    public static partial class PlantModelBuilder
    {
        public static PlantModel Build(IFlowsheet fs, string name, IDictionary<string, Placement> layout = null, ExportOptions options = null)
        {
            var model = new PlantModel { Name = name, Options = options ?? new ExportOptions(), Compounds = fs.SelectedCompounds.Keys.ToList() };
            Options = model.Options;
            var byGraphic = new Dictionary<string, EquipmentItem>();
            var placements = new Dictionary<EquipmentItem, Placement>();
            ControlledValves = Instruments.ControlledValves(fs);
            // the sizes kept in the 3D window replace the ones the unit operations give
            var sizes = PlantSizes.Load(fs);

            foreach (var obj in fs.SimulationObjects.Values.OrderBy(o => o.GraphicObject?.Tag))
            {
                var go = obj.GraphicObject;
                if (go == null || IsSkipped(go.ObjectType) || IsLogicalExtension(obj)) continue;

                EquipmentItem item;
                try
                {
                    item = CreateItem(obj, go.ObjectType, model.Warnings);
                }
                catch (Exception ex)
                {
                    model.Warnings.Add(go.Tag + ": " + ex.Message + "; drawn as a block.");
                    item = EquipmentTemplates.Block(2000, 2000, 2500);
                }

                item.Name = obj.Name;
                item.Tag = go.Tag;
                item.Description = SafeDisplayName(obj);
                AddOperatingData(item, obj);
                item.CanvasX = go.X + go.Width / 2.0;
                item.CanvasY = go.Y + go.Height / 2.0;
                if (item.FootprintX <= 0) item.FootprintX = item.Envelope.HalfX;
                if (item.FootprintY <= 0) item.FootprintY = item.Envelope.HalfY;
                item.NaturalSize = SizeOf(item);
                ItemSize kept;
                if (item.NaturalSize.X > 0 && sizes.TryGetValue(obj.Name, out kept))
                {
                    Stretch(item, kept);
                    item.SizeKept = true;
                    item.Properties["Size in the 3D model (m)"] = Fmt(kept.L / 1000, "0.##") + " x " + Fmt(kept.W / 1000, "0.##") + " x " + Fmt(kept.H / 1000, "0.##");
                }

                // an item placed in SolidCraft before keeps its place and turn
                if (layout != null && layout.TryGetValue(obj.Name, out var placed)) placements.Add(item, placed);

                model.Equipment.Add(item);
                byGraphic[go.Name] = item;
            }

            // The compact layout packs the items into the flowsheet's columns and rows, so the
            // unplaced items are packed together with the placed ones, as if none had a place. That
            // way, when the user moves one item, the others stay where they stood. When every item
            // has a place, the layout only maps the stream icons, as before.
            if (placements.Count == model.Equipment.Count)
            {
                PlaceSaved(placements);
                Layout(model);
            }
            else
            {
                Layout(model);
                PlaceSaved(placements);
            }

            foreach (var item in model.Equipment)
            {
                foreach (var p in item.InternalPipes)
                {
                    p.Tag = item.Tag + " " + p.Tag;
                    p.From = p.To = item.Tag;
                    p.Path = p.Path.Select(v => v + item.Origin).ToList();
                    p.Flanges = p.Flanges.Select(f => Tuple.Create(f.Item1 + item.Origin, f.Item2)).ToList();
                    model.Pipes.Add(p);
                }
            }

            var index = 0;
            foreach (var obj in fs.SimulationObjects.Values.OrderBy(o => o.GraphicObject?.Tag))
            {
                var go = obj.GraphicObject;
                if (go == null || go.ObjectType != ObjectType.MaterialStream) continue;
                try
                {
                    var run = RouteStream(model, byGraphic, obj as IMaterialStream, go, index);
                    if (run != null)
                    {
                        run.Name = obj.Name;
                        model.Pipes.Add(run);
                        index++;
                    }
                }
                catch (Exception ex)
                {
                    model.Warnings.Add(go.Tag + ": no pipe (" + ex.Message + ").");
                }
            }

            if (!model.Options.Insulation)
                foreach (var run in model.Pipes)
                {
                    run.Insulation = 0;
                    run.InsulationService = "";
                    run.Properties.Remove("Insulation (mm)");
                }

            LayOutRack(model);
            BridgeLowLines(model);
            model.Pipes.RemoveAll(r => r.Path.Count < 2);
            PlaceSupports(model);

            // the hydraulics along each route, kept with the line in SolidCraft too
            foreach (var run in model.Pipes)
            {
                var h = run.Hydraulics = LineHydraulics.Compute(run);
                run.Properties["Length (m)"] = Fmt(h.Length, "0.#");
                run.Properties["Bends"] = h.Bends.ToString(CultureInfo.InvariantCulture);
                if (!double.IsNaN(h.Total))
                {
                    run.Properties["Pressure drop (bar)"] = Fmt(h.Total, "0.####") + " (friction and fittings " + Fmt(h.Friction, "0.####") + ", static " + Fmt(h.Static, "0.####") + ")";
                    if (h.Check.Length > 0) run.Properties["Check"] = h.Check;
                }
            }

            // transmitters and indicators where the controllers and gauges measure
            if (model.Options.Instruments)
                try { Instruments.Add(model, fs); }
            catch (Exception ex) { model.Warnings.Add("instruments left out (" + ex.Message + ")."); }

            return model;
        }

        static bool IsSkipped(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.MaterialStream:
                case ObjectType.EnergyStream:
                case ObjectType.NodeEn:
                case ObjectType.EnergyMixer:
                case ObjectType.OT_Adjust:
                case ObjectType.OT_Spec:
                case ObjectType.OT_EnergyRecycle:
                case ObjectType.Switch:
                case ObjectType.Input:
                case ObjectType.AnalogGauge:
                case ObjectType.DigitalGauge:
                case ObjectType.LevelGauge:
                case ObjectType.Nenhum:
                    return true;
            }
            var s = t.ToString();
            return s.StartsWith("GO_") || s.StartsWith("Controller_");
        }

        static string SafeDisplayName(ISimulationObject obj)
        {
            try { return obj.GetDisplayName(); } catch { return obj.GetType().Name; }
        }

        #region Equipment

        /// <summary>The valves a controller moves, set for the build in progress.</summary>
        [ThreadStatic] static Dictionary<string, string> ControlledValves;

        /// <summary>What the build in progress draws.</summary>
        [ThreadStatic] static ExportOptions Options;

        internal static EquipmentItem CreateItem(ISimulationObject obj, ObjectType type, List<string> warnings)
        {
            var tag = obj.GraphicObject.Tag;

            // a relief valve comes from the external catalogue: recognised by its class
            if (obj.GetType().Name == "ReliefValve") return EquipmentTemplates.ReliefValve();

            switch (type)
            {
                case ObjectType.Vessel:
                    return CreateVessel(obj, tag, warnings);

                case ObjectType.Tank:
                    {
                        var v = (obj as Tank)?.Volume ?? 0;
                        var estimated = !(v > 0);
                        if (estimated) v = Math.Max(5, LiquidInletFlow(obj) * 1800);
                        v = Clamp(v, 2, 50000);
                        var d = Math.Pow(4 * v / Math.PI, 1.0 / 3) * 1000;
                        var item = EquipmentTemplates.StorageTank(d, d);
                        Describe(item, "Volume (m3)", v, estimated);
                        if (estimated) warnings.Add(tag + ": volume estimated for 30 min of the inlet liquid.");
                        return item;
                    }

                case ObjectType.DistillationColumn:
                case ObjectType.AbsorptionColumn:
                case ObjectType.RefluxedAbsorber:
                case ObjectType.ReboiledAbsorber:
                case ObjectType.ShortcutColumn:
                    return CreateColumn(obj, type, tag, warnings);

                case ObjectType.HeatExchanger:
                    return CreateExchanger(obj as HeatExchanger, tag, warnings);

                case ObjectType.Heater:
                case ObjectType.Cooler:
                case ObjectType.HeaterCooler:
                    {
                        double q = 0;
                        if (obj is Heater h) q = Math.Abs(h.DeltaQ.GetValueOrDefault());
                        if (obj is Cooler c) q = Math.Abs(c.DeltaQ.GetValueOrDefault());
                        if (type == ObjectType.Heater && q > 5000)
                        {
                            var fired = EquipmentTemplates.FiredHeater(Clamp(Math.Pow(q / 10000, 1.0 / 3), 0.7, 2.5));
                            fired.Style = "fired";
                            Describe(fired, "Duty (kW)", q, false);
                            return fired;
                        }
                        // area for a typical U of 500 W/m2.K and 30 K of mean temperature difference
                        var area = q > 0 ? q * 1000 / (500 * 30) : 10;
                        return ExchangerFromArea(Clamp(area, 2, 2000), tag + " (from duty)", warnings);
                    }

                case ObjectType.AirCooler2:
                    return EquipmentTemplates.AirCooler(1);

                case ObjectType.Pump:
                    {
                        var p = Math.Abs((obj as Pump)?.DeltaQ.GetValueOrDefault() ?? 0);
                        var item = EquipmentTemplates.Pump(Clamp(Math.Pow(Math.Max(p, 1) / 15, 1.0 / 3), 0.6, 2.5));
                        Describe(item, "Power (kW)", p, false);
                        return item;
                    }

                case ObjectType.Compressor:
                case ObjectType.Expander:
                case ObjectType.CompressorExpander:
                    {
                        double p = 0;
                        if (obj is Compressor c) p = Math.Abs(c.DeltaQ);
                        if (obj is Expander e) p = Math.Abs(e.DeltaQ);
                        var item = EquipmentTemplates.Machine(Clamp(Math.Pow(Math.Max(p, 10) / 500, 1.0 / 3), 0.6, 3), type == ObjectType.Expander);
                        Describe(item, "Power (kW)", p, false);
                        return item;
                    }

                case ObjectType.Valve:
                    if (ControlledValves != null && ControlledValves.TryGetValue(obj.Name, out var loop))
                    {
                        var cv = EquipmentTemplates.ControlValve();
                        cv.Properties["Service"] = "Control valve (" + loop + "V)";
                        return cv;
                    }
                    return EquipmentTemplates.InlineValve(false);

                case ObjectType.OrificePlate:
                    return EquipmentTemplates.InlineValve(true);

                case ObjectType.NodeIn:
                case ObjectType.NodeOut:
                case ObjectType.Mixer:
                case ObjectType.Splitter:
                    return EquipmentTemplates.Header();

                case ObjectType.OT_Recycle:
                    return EquipmentTemplates.Node();

                case ObjectType.Pipe:
                    return CreatePipeSegment(obj as Pipe);

                case ObjectType.RCT_CSTR:
                    {
                        var v = (obj as Reactor_CSTR)?.Volume ?? 0;
                        var estimated = !(v > 0);
                        if (estimated) v = 1;
                        var d = Clamp(Math.Pow(4 * v / (1.5 * Math.PI), 1.0 / 3), 0.5, 8) * 1000;
                        var item = EquipmentTemplates.VerticalVessel(d, 1.5 * d, 1000 + d / 2, EquipmentTemplates.Reactor, 0.5);
                        var top = item.Envelope.ZTop;
                        item.Parts.Add(Primitive.Cylinder("agitator drive", new Vec3(0, 0, top - 0.05 * d), "Z", 0.25 * d, 0.35 * d, EquipmentTemplates.Motor));
                        Describe(item, "Volume (m3)", v, estimated);
                        return item;
                    }

                case ObjectType.RCT_PFR:
                    {
                        var pfr = obj as Reactor_PFR;
                        var n = Math.Max(1, pfr?.NumberOfTubes ?? 1);
                        var l = (pfr?.Length ?? 1) * 1000;
                        var dt = (pfr?.Diameter ?? 0.1) * 1000;
                        EquipmentItem item;
                        if (n > 1)
                        {
                            var ds = Clamp(1.3 * dt * Math.Sqrt(n) + 100, 300, 6000);
                            item = EquipmentTemplates.VerticalVessel(ds, Clamp(l, 1000, 30000), 2000 + ds / 2, EquipmentTemplates.Reactor, 0.5);
                        }
                        else if (dt > 1500)
                        {
                            // one tube wider than a pipe is a vessel; a wide reactor given as one tube stays within the vessel sizes
                            var dv = Clamp(dt, 300, 6000);
                            item = EquipmentTemplates.VerticalVessel(dv, Clamp(l, 1000, 30000), 2000 + dv / 2, EquipmentTemplates.Reactor, 0.5);
                        }
                        else
                        {
                            item = EquipmentTemplates.PipeSpool(Math.Max(50, dt), Clamp(l, 1000, 30000), EquipmentTemplates.Reactor);
                        }
                        item.Properties["Tubes"] = n.ToString(CultureInfo.InvariantCulture);
                        Describe(item, "Tube length (m)", l / 1000, false);
                        Describe(item, "Tube diameter (mm)", dt, false);
                        return item;
                    }

                case ObjectType.RCT_Conversion:
                case ObjectType.RCT_Equilibrium:
                case ObjectType.RCT_Gibbs:
                case ObjectType.RCT_GibbsReaktoro:
                    {
                        var v = DimensionValue(obj, DimensionName.Volume);
                        var estimated = !(v > 0);
                        if (estimated) v = Clamp(InletVolumetricFlow(obj) * 600, 1, 500);
                        var d = Clamp(Math.Pow(4 * v / (3 * Math.PI), 1.0 / 3), 0.6, 8) * 1000;
                        var item = EquipmentTemplates.VerticalVessel(d, 3 * d, 1000 + d / 2, EquipmentTemplates.Reactor, 0.5);
                        Describe(item, "Volume (m3)", v, estimated);
                        if (estimated) warnings.Add(tag + ": volume estimated for 10 min of the inlet flow.");
                        return item;
                    }

                case ObjectType.CapeOpenUO:
                    if (IsCapeOpenColumn(obj)) return CapeOpenColumn(obj, tag, warnings);
                    return FromFamily(obj, type, tag, warnings);

                default:
                    return SelfDrawn(obj, tag, warnings) ?? FromFamily(obj, type, tag, warnings);
            }
        }

        /// <summary>
        /// A unit operation that draws itself, such as a pipe network: it has a method
        /// BuildPlant3DModel() that returns a <see cref="PlantModel"/> of its own (mm, centred on
        /// it, the ground at zero), and this method finds it by reflection, so the extension does
        /// not need this one to load. The model's items become the solids of one item and its lines
        /// become the item's own lines, so they move and turn with the item and nothing in them is
        /// edited here: the extension's editor changes them. Null when the operation doesn't draw
        /// itself or has nothing to draw.
        /// </summary>
        static EquipmentItem SelfDrawn(ISimulationObject obj, string tag, List<string> warnings)
        {
            var method = obj?.GetType().GetMethod("BuildPlant3DModel", Type.EmptyTypes);
            if (method == null) return null;
            PlantModel own;
            try { own = method.Invoke(obj, null) as PlantModel; }
            catch (Exception ex)
            {
                warnings.Add(tag + ": its own 3D model failed (" + (ex.InnerException?.Message ?? ex.Message) + "); drawn as a block.");
                return null;
            }
            if (own == null || own.Equipment.Count == 0 && own.Pipes.Count == 0) return null;

            var item = new EquipmentItem();
            foreach (var e in own.Equipment)
                foreach (var p in e.Parts)
                    item.Parts.Add(p.Moved(e.Origin));
            foreach (var r in own.Pipes)
                if (r.Path != null && r.Path.Count > 1) item.InternalPipes.Add(r);

            // the box round the solids and the lines, for the layout and the nozzles
            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue, top = 0;
            void Take(Vec3 v, double r)
            {
                x0 = Math.Min(x0, v.X - r); x1 = Math.Max(x1, v.X + r);
                y0 = Math.Min(y0, v.Y - r); y1 = Math.Max(y1, v.Y + r);
                top = Math.Max(top, v.Z + r);
            }
            foreach (var p in item.Parts)
                Take(p.Point, Math.Max(Math.Max(p.Diameter, p.Height), Math.Max(p.SizeX, Math.Max(p.SizeY, p.SizeZ))) / 2);
            foreach (var r in item.InternalPipes)
                foreach (var v in r.Path)
                    Take(v, r.OuterDiameter / 2);
            if (x0 > x1) return null;
            item.Envelope = new Envelope
            {
                Kind = EnvelopeKind.Box,
                HalfX = Math.Max(Math.Abs(x0), Math.Abs(x1)),
                HalfY = Math.Max(Math.Abs(y0), Math.Abs(y1)),
                ZBottom = 0,
                ZTop = Math.Max(top, 1000)
            };
            item.FootprintX = (x1 - x0) / 2;
            item.FootprintY = (y1 - y0) / 2;
            item.FootprintOffsetX = (x0 + x1) / 2;
            item.FootprintOffsetY = (y0 + y1) / 2;
            item.Properties["Own 3D model"] = own.Equipment.Count + " items, " + item.InternalPipes.Count + " lines (read-only; its editor changes them)";
            return item;
        }

        /// <summary>A CAPE-OPEN unit that is a column: ChemSep, or one whose name or description says column.</summary>
        static bool IsCapeOpenColumn(ISimulationObject obj)
        {
            var info = (obj as CapeOpenUO)?._seluo;
            if (info == null) return false;
            var text = (info.TypeName + " " + info.Name + " " + info.Description).ToLowerInvariant();
            return text.Contains("chemsep") || text.Contains("column") || text.Contains("distill") || text.Contains("absorber");
        }

        /// <summary>
        /// A CAPE-OPEN column (ChemSep) as a tower. Its stages are not published to DWSIM, so the
        /// diameter comes from the feed: a vapour traffic of 1.5 times the molar feed at the mean feed
        /// temperature and pressure, through the F-factor of <see cref="ColumnDiameterFromVapor"/>; the
        /// height is that of 25 stages, the diameter is at least 1 m (a small trayed column), and the
        /// column gets a condenser and a reboiler.
        /// </summary>
        static EquipmentItem CapeOpenColumn(ISimulationObject obj, string tag, List<string> warnings)
        {
            const double R = 8.314, mw = 0.05;
            double n = 0, t = 0, p = 0;
            foreach (var s in InletStreams(obj))
            {
                var f = Finite(s.GetMolarFlow());
                if (f <= 0) continue;
                n += f;
                t += f * Finite(s.GetTemperature());
                p += f * Finite(s.GetPressure());
            }
            double d = 1500;
            if (n > 0 && t > 0 && p > 0)
            {
                t /= n;
                p /= n;
                var q = 1.5 * n * R * t / p;
                var rho = p * mw / (R * t);
                d = Clamp(Math.Sqrt(4 * (q * Math.Sqrt(rho) / 2 / 0.85) / Math.PI), 1.0, 6) * 1000;
            }
            const int stages = 25;
            var h = Math.Max(stages * 600 + 2000, 3 * d);
            var item = EquipmentTemplates.VerticalVessel(d, h, 3000, EquipmentTemplates.ColumnShell, 0.5);
            EquipmentTemplates.AddColumnAuxiliaries(item, d, true, true);
            if (Options == null || Options.Platforms) EquipmentTemplates.AddPlatforms(item, d);
            Describe(item, "Diameter (mm)", d, true);
            Describe(item, "Height T/T (mm)", h, true);
            warnings.Add(tag + ": CAPE-OPEN column drawn from its feed (25 stages, vapour 1.5 times the feed).");
            return item;
        }

        /// <summary>
        /// A unit operation with no model of its own (Plus units, CAPE-OPEN, scripts), drawn from the
        /// dimensions it publishes: a horizontal drum when it gives a length and no height (a kiln, a
        /// drum washer), a flat tank when its diameter is larger than its height (a thickener), a box
        /// when it gives a plan area and a height without a diameter (a boiler), a vertical vessel when
        /// it gives a diameter, a height or a volume, and otherwise a block. With a number of sections
        /// above one, the item is a train of that many identical bodies. Null when it doesn't publish a
        /// size.
        /// </summary>
        static EquipmentItem Generic(ISimulationObject obj, List<string> warnings)
        {
            var d = DimensionValue(obj, DimensionName.Diameter);
            var h = DimensionValue(obj, DimensionName.Height);
            var l = DimensionValue(obj, DimensionName.Length);
            var v = DimensionValue(obj, DimensionName.Volume);
            var area = DimensionValue(obj, DimensionName.Area);
            var n = (int)Math.Round(DimensionValue(obj, DimensionName.NumberOfSections));
            // diameters, heights and lengths come in m (the DWSIM unit) or mm
            if (d > 0 && d < 200) d *= 1000;
            if (h > 0 && h < 500) h *= 1000;
            if (l > 0 && l < 500) l *= 1000;

            EquipmentItem item = null;
            if (l > 0 && !(h > 0))
            {
                if (!(d > 0)) d = v > 0 ? Math.Sqrt(4 * v / (Math.PI * l / 1000)) * 1000 : l / 4;
                item = EquipmentTemplates.HorizontalVessel(Clamp(d, 300, 8000), Clamp(l, 500, 200000), 1000, EquipmentTemplates.Generic, 0.5);
                Describe(item, "Diameter (mm)", d, false);
                Describe(item, "Length T/T (mm)", l, false);
            }
            else if (!(d > 0) && area > 0 && h > 0)
            {
                var side = Math.Sqrt(area) * 1000;
                item = EquipmentTemplates.Block(Clamp(side, 1000, 60000), Clamp(side, 1000, 60000), Clamp(h, 1000, 120000));
                Describe(item, "Plan area (m2)", area, false);
                Describe(item, "Height (mm)", h, false);
            }
            else
            {
                if (!(h > 0)) h = l;
                if (!(d > 0) && v > 0) d = Math.Pow(4 * v / (3 * Math.PI), 1.0 / 3) * 1000;
                if (d > 0)
                {
                    if (!(h > 0)) h = v > 0 ? v / (Math.PI * Math.Pow(d / 1000, 2) / 4) * 1000 : 3 * d;
                    item = d > h
                        ? EquipmentTemplates.StorageTank(Clamp(d, 1000, 120000), Clamp(h, 500, 30000))
                        : EquipmentTemplates.VerticalVessel(Clamp(d, 300, 20000), Clamp(h, 500, 80000), 1000 + d / 4, EquipmentTemplates.Generic, 0.5);
                    Describe(item, "Diameter (mm)", d, false);
                    Describe(item, "Height (mm)", h, false);
                }
            }
            if (item == null) return null;
            if (v > 0) Describe(item, "Volume (m3)", v, false);
            if (n > 1) Train(item, Math.Min(n, 64), Options?.LayoutKind == PlantLayoutKind.Compact);
            return item;
        }

        /// <summary>
        /// Repeats the body of an item: in the compact layout as a matrix of N x N bodies (the
        /// closest arrangement), otherwise in a row towards the front of the plant (-Y). The first
        /// body keeps the envelope and the nozzles and stands at the corner on the pipe rack side
        /// (+Y) and the upstream side (-X); the footprint covers the whole train. The copies are
        /// named "unit k ...", so the general arrangement drawing shows one body.
        /// </summary>
        static void Train(EquipmentItem item, int count, bool matrix)
        {
            var env = item.Envelope;
            var body = item.Parts.ToList();
            // whole millimetres: SolidCraft refuses some solids at fractional coordinates far from the origin
            double Pitch(double half) => Math.Round(2 * half + Math.Max(2000, 0.5 * half));
            var pitchX = Pitch(env.HalfX);
            var pitchY = Pitch(env.HalfY);
            var cols = matrix ? (int)Math.Ceiling(Math.Sqrt(count)) : 1;
            var rows = (int)Math.Ceiling(count / (double)cols);
            for (var k = 1; k < count; k++)
            {
                var offset = new Vec3((k % cols) * pitchX, -(k / cols) * pitchY, 0);
                foreach (var p in body)
                {
                    var copy = p.Moved(offset);
                    copy.Name = "unit " + (k + 1) + " " + p.Name;
                    item.Parts.Add(copy);
                }
            }
            item.FootprintX = Math.Max(item.FootprintX, env.HalfX) + (cols - 1) * pitchX / 2;
            item.FootprintY = Math.Max(item.FootprintY, env.HalfY) + (rows - 1) * pitchY / 2;
            item.FootprintOffsetX = (cols - 1) * pitchX / 2;
            item.FootprintOffsetY = -(rows - 1) * pitchY / 2;
            item.Properties["Number of units"] = count.ToString(CultureInfo.InvariantCulture);
        }

        static EquipmentItem CreateVessel(ISimulationObject obj, string tag, List<string> warnings)
        {
            var horizontal = false;
            try { horizontal = Convert.ToInt32(obj.GetDynamicProperty("Vessel Orientation")) == 1; } catch { }

            double d = 0, l = 0;
            var uo = obj as IUnitOperation;
            if (uo?.Dimensions != null && uo.Dimensions.Count >= 2)
            {
                d = uo.Dimensions[0].Value;          // mm
                l = uo.Dimensions[1].Value * 1000;   // m
            }

            var estimated = !(d > 0 && l > 0);
            if (estimated)
            {
                EstimateSeparator(obj, out d, out l);
                warnings.Add(tag + ": diameter and length estimated from the outlet streams (Souders-Brown, 5 min of liquid).");
            }

            var heads = EquipmentTemplates.HeadRatio((obj as Vessel)?.HeadType);
            var item = horizontal
                ? EquipmentTemplates.HorizontalVessel(d, l, 1000, EquipmentTemplates.Steel, heads)
                : EquipmentTemplates.VerticalVessel(d, l, 1000 + d / 2, EquipmentTemplates.Steel, heads);
            if (Options == null || Options.Platforms) EquipmentTemplates.AddPlatforms(item, d);
            item.Properties["Heads"] = (obj as Vessel)?.HeadType ?? "Hemispherical";
            item.Properties["Orientation"] = horizontal ? "Horizontal" : "Vertical";
            Describe(item, "Diameter (mm)", d, estimated);
            Describe(item, "Length T/T (mm)", l, estimated);
            return item;
        }

        /// <summary>Vertical separator sized by Souders-Brown (K = 0.107 m/s) and 5 min of liquid holdup.</summary>
        static void EstimateSeparator(ISimulationObject obj, out double d, out double l)
        {
            var go = obj.GraphicObject;
            var vapor = OutletStream(go, 0);
            double qv = 0, rhov = 0, ql = 0, rhol = 0;
            if (vapor != null)
            {
                qv = Finite(vapor.GetVolumetricFlow());
                rhov = Finite(vapor.Phases[0].Properties.density.GetValueOrDefault());
            }
            for (var i = 1; i < go.OutputConnectors.Count; i++)
            {
                var liq = OutletStream(go, i);
                if (liq == null) continue;
                ql += Finite(liq.GetVolumetricFlow());
                rhol = Math.Max(rhol, Finite(liq.Phases[0].Properties.density.GetValueOrDefault()));
            }

            var dm = 1.0;
            if (qv > 0 && rhov > 0 && rhol > rhov)
            {
                var vmax = 0.107 * Math.Sqrt((rhol - rhov) / rhov);
                dm = Math.Sqrt(4 * qv / vmax / Math.PI);
            }
            dm = Clamp(dm, 0.6, 6);

            var vliq = ql * 300;
            var h = Math.Max(3 * dm, vliq / (Math.PI * dm * dm / 4) + 1.5 * dm);
            while (h > 5 * dm && dm < 6)
            {
                dm *= 1.1;
                h = Math.Max(3 * dm, vliq / (Math.PI * dm * dm / 4) + 1.5 * dm);
            }

            d = dm * 1000;
            l = Math.Min(h, 5 * dm) * 1000;
        }

        static EquipmentItem CreateColumn(ISimulationObject obj, ObjectType type, string tag, List<string> warnings)
        {
            double d = 0, h = 0;
            var stages = 10;
            var condenser = type == ObjectType.DistillationColumn || type == ObjectType.RefluxedAbsorber || type == ObjectType.ShortcutColumn;
            var reboiler = type == ObjectType.DistillationColumn || type == ObjectType.ReboiledAbsorber || type == ObjectType.ShortcutColumn;

            if (obj is Column col)
            {
                if (col.EstimatedDiameter > 0) d = col.EstimatedDiameter * 1000;
                if (col.EstimatedHeight > 0) h = col.EstimatedHeight * 1000;
                if (col.Stages != null && col.Stages.Count > 0) stages = col.Stages.Count;
                if (!(h > 0)) h = (stages * col.TraySpacing + col.TopSpacing + col.BottomSpacing) * 1000 + 2000;
                if (col is DistillationColumn dc)
                {
                    if (dc.ReboiledAbsorber) condenser = false;
                    if (dc.RefluxedAbsorber) reboiler = false;
                }
            }

            var estimated = !(d > 0);
            if (estimated)
            {
                d = obj is Column c2 ? ColumnDiameterFromVapor(c2) : 0;
                if (d > 0)
                {
                    warnings.Add(tag + ": diameter estimated from the stage vapor flows (F-factor 2 Pa^0.5); run the column sizing for a better one.");
                }
                else
                {
                    d = 1500;
                    warnings.Add(tag + ": no diameter on the column and no stage vapor flows; drawn at 1.5 m.");
                }
            }
            if (!(h > 0)) h = stages * 600 + 2000;
            h = Math.Max(h, 3 * d);

            var item = EquipmentTemplates.VerticalVessel(d, h, 3000, EquipmentTemplates.ColumnShell, 0.5);
            EquipmentTemplates.AddColumnAuxiliaries(item, d, condenser, reboiler);
            if (Options == null || Options.Platforms) EquipmentTemplates.AddPlatforms(item, d);
            item.Properties["Stages"] = stages.ToString(CultureInfo.InvariantCulture);
            Describe(item, "Diameter (mm)", d, estimated);
            Describe(item, "Height T/T (mm)", h, false);
            return item;
        }

        /// <summary>
        /// Tray column diameter (mm) for the largest stage vapor flow: an F-factor of 2 Pa^0.5 on an
        /// active area of 85 % of the section, with an ideal gas of molar mass 50. Zero without flows.
        /// </summary>
        static double ColumnDiameterFromVapor(Column col)
        {
            const double R = 8.314, mw = 0.05;
            double area = 0;
            foreach (var st in col.Stages)
            {
                var v = Finite(st.Vout?.Value ?? 0);   // mol/s
                if (v <= 0 || st.T <= 0 || st.P <= 0) continue;
                var q = v * R * st.T / st.P;          // m3/s
                var rho = st.P * mw / (R * st.T);     // kg/m3
                area = Math.Max(area, q * Math.Sqrt(rho) / 2 / 0.85);
            }
            return area > 0 ? Clamp(Math.Sqrt(4 * area / Math.PI), 0.4, 10) * 1000 : 0;
        }

        static EquipmentItem CreateExchanger(HeatExchanger hx, string tag, List<string> warnings)
        {
            if (hx == null) return ExchangerFromArea(50, tag, warnings);

            var st = hx.STProperties;
            var defaults = st == null || (st.Shell_Di == 500.0 && st.Tube_Length == 5.0);
            var area = hx.Area.GetValueOrDefault();

            if (defaults && area > 0) return ExchangerFromArea(area, null, warnings);

            var d = st != null && st.Shell_Di > 0 ? st.Shell_Di : 500;
            var l = st != null && st.Tube_Length > 0 ? st.Tube_Length * 1000 : 5000;
            var item = EquipmentTemplates.ShellAndTube(d, l);
            Describe(item, "Shell diameter (mm)", d, false);
            Describe(item, "Tube length (mm)", l, false);
            return item;
        }

        /// <summary>
        /// A shell-and-tube exchanger for an area: 3/4" tubes 6 m long (12 m for large areas), bundle
        /// diameter from the tube count for a triangular 1" pitch and two passes.
        /// </summary>
        static EquipmentItem ExchangerFromArea(double area, string estimatedFor, List<string> warnings)
        {
            const double dt = 19.05;
            double l = 6000, ds = 0;
            for (var pass = 0; pass < 2; pass++)
            {
                var n = Math.Max(10, area / (Math.PI * dt / 1000 * l / 1000));
                ds = dt * Math.Pow(n / 0.249, 1 / 2.207) + 60;
                if (ds <= 2000) break;
                l = 12000;
            }
            ds = Clamp(ds, 250, 2500);
            var item = EquipmentTemplates.ShellAndTube(ds, l);
            Describe(item, "Area (m2)", area, estimatedFor != null);
            Describe(item, "Shell diameter (mm)", ds, true);
            if (estimatedFor != null) warnings.Add(estimatedFor + ": exchanger size estimated (U = 500 W/m2.K, 30 K).");
            return item;
        }

        static EquipmentItem CreatePipeSegment(Pipe pipe)
        {
            var routed = RoutedPipeSegment(pipe);
            if (routed != null) return routed;
            double od = 168.3, length = 0;
            if (pipe?.Profile?.Sections != null)
            {
                foreach (var s in pipe.Profile.Sections.Values)
                {
                    if (s.DE > 0 && od == 168.3) od = s.DE * 25.4;
                    length += s.Comprimento * Math.Max(1, s.Quantidade);
                }
            }
            var item = EquipmentTemplates.PipeSpool(od, Clamp(length * 1000, 1000, 20000), EquipmentTemplates.Steel);
            Describe(item, "Total length (m)", length, false);
            Describe(item, "Outside diameter (mm)", od, false);
            return item;
        }

        /// <summary>
        /// The operating conditions of an item, from its first outlet stream (its first inlet when it
        /// has none): saved as properties and shown on its label.
        /// </summary>
        internal static void AddOperatingData(EquipmentItem item, ISimulationObject obj)
        {
            item.Label = item.Tag;
            var go = obj.GraphicObject;
            IMaterialStream ms = null;
            for (var i = 0; i < go.OutputConnectors.Count && ms == null; i++) ms = OutletStream(go, i);
            if (ms == null) ms = InletStreams(obj).FirstOrDefault();
            if (ms == null) return;

            var t = Finite(ms.GetTemperature()) - 273.15;
            var p = Finite(ms.GetPressure()) / 1e5;
            if (!(p > 0)) return;
            item.Properties["Operating temperature (C)"] = Fmt(t, "0.0");
            item.Properties["Operating pressure (bar)"] = Fmt(p, "0.###");
            item.Label = item.Tag + "\n" + Fmt(t, "0.#") + " °C  " + Fmt(p, "0.##") + " bar";
        }

        static string Fmt(double x, string format) => x.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>
        /// The stream's overall composition on the line, mol %, as <see cref="PipeRun.Composition"/>
        /// and one property per compound (largest first), with the compounds below the minimum or
        /// past the count added up as other compounds.
        /// </summary>
        static void AddComposition(PipeRun run, IMaterialStream ms)
        {
            var fractions = ms.Phases[0].Compounds.Values
                .Select(c => new KeyValuePair<string, double>(c.Name, 100 * Finite(c.MoleFraction.GetValueOrDefault())))
                .Where(c => c.Value > 0)
                .OrderByDescending(c => c.Value)
                .ToList();
            var shown = fractions.Where(c => c.Value >= PipeRun.CompositionMinimum).Take(PipeRun.CompositionCount).ToList();
            var other = fractions.Sum(c => c.Value) - shown.Sum(c => c.Value);
            run.Composition = shown;
            foreach (var c in shown) run.Properties[PipeRun.CompositionKey(c.Key)] = Percent(c.Value);
            if (other >= 0.001)
            {
                run.Composition.Add(new KeyValuePair<string, double>(PipeRun.OtherCompounds, other));
                run.Properties[PipeRun.CompositionKey(PipeRun.OtherCompounds)] = Percent(other);
            }
        }

        /// <summary>A percentage with three significant figures or so: 82.1, 9.34, 0.215.</summary>
        static string Percent(double x) => Fmt(x, x >= 10 ? "0.0" : x >= 1 ? "0.00" : "0.000");

        static void Describe(EquipmentItem item, string key, double value, bool estimated)
        {
            item.Properties[key] = value.ToString("0.###", CultureInfo.InvariantCulture) + (estimated ? " (estimated)" : "");
        }

        static double DimensionValue(ISimulationObject obj, DimensionName name)
        {
            var uo = obj as IUnitOperation;
            if (uo?.Dimensions == null) return 0;
            foreach (var d in uo.Dimensions)
                if (d.Name == name) return Finite(d.Value);
            return 0;
        }

        #endregion

        #region Streams

        static IMaterialStream OutletStream(IGraphicObject go, int index)
        {
            if (index >= go.OutputConnectors.Count) return null;
            var cp = go.OutputConnectors[index];
            if (!cp.IsAttached || cp.AttachedConnector?.AttachedTo == null) return null;
            return go.Flowsheet?.SimulationObjects.TryGetValue(cp.AttachedConnector.AttachedTo.Name, out var s) == true ? s as IMaterialStream : null;
        }

        static IEnumerable<IMaterialStream> InletStreams(ISimulationObject obj)
        {
            var go = obj.GraphicObject;
            foreach (var cp in go.InputConnectors)
            {
                if (!cp.IsAttached || cp.AttachedConnector?.AttachedFrom == null) continue;
                if (go.Flowsheet?.SimulationObjects.TryGetValue(cp.AttachedConnector.AttachedFrom.Name, out var s) == true && s is IMaterialStream ms)
                    yield return ms;
            }
        }

        static double InletVolumetricFlow(ISimulationObject obj) => InletStreams(obj).Sum(s => Finite(s.GetVolumetricFlow()));

        static double LiquidInletFlow(ISimulationObject obj)
        {
            double q = 0;
            foreach (var s in InletStreams(obj))
            {
                var vf = Finite(s.Phases[2].Properties.molarfraction.GetValueOrDefault());
                q += Finite(s.GetVolumetricFlow()) * (1 - vf);
            }
            return q;
        }

        internal static PipeRun SizePipe(IMaterialStream ms, string tag)
        {
            double q = 0, vf = 0;
            if (ms != null)
            {
                q = Finite(ms.GetVolumetricFlow());
                vf = Finite(ms.Phases[2].Properties.molarfraction.GetValueOrDefault());
            }

            string phase;
            double velocity;
            if (vf > 0.995) { phase = "Vapor"; velocity = 20; }
            else if (vf < 0.005) { phase = "Liquid"; velocity = 2; }
            else { phase = "Two-phase"; velocity = 10; }

            var size = q > 0
                ? PipeSizes.ForInsideDiameter(Math.Sqrt(4 * q / (Math.PI * velocity)) * 1000)
                : PipeSizes.Table[1];   // 3" when the stream has no flow yet

            var run = new PipeRun
            {
                Tag = tag,
                Phase = phase,
                Size = size.Name,
                OuterDiameter = size.OD,
                Wall = size.Wall,
                Color = PipeSizes.ColorFor(phase),
                Velocity = q > 0 ? q / (Math.PI * Math.Pow(size.ID / 1000, 2) / 4) : 0,
                Label = tag + " " + size.Name
            };

            run.Properties["Size"] = size.Name;
            run.Properties["Phase"] = phase;
            if (ms != null)
            {
                var t = Finite(ms.GetTemperature()) - 273.15;
                var p = Finite(ms.GetPressure()) / 1e5;
                run.Properties["Temperature (C)"] = Fmt(t, "0.0");
                run.Properties["Pressure (bar)"] = Fmt(p, "0.###");
                run.Properties["Mass flow (kg/h)"] = Fmt(Finite(ms.GetMassFlow()) * 3600, "0.##");
                run.Properties["Volumetric flow (m3/h)"] = Fmt(q * 3600, "0.###");
                run.Properties["Vapor fraction"] = Fmt(vf, "0.####");
                run.Properties["Velocity (m/s)"] = Fmt(run.Velocity, "0.##");
                run.Flow = PhaseFlow.Of(ms, size.ID);
                if (run.Flow.Flows)
                {
                    run.Properties["Phases"] = run.Flow.Description;
                    var phases = (run.Flow.Gas > 0 ? 1 : 0) + (run.Flow.Liquid + run.Flow.HeavyLiquid > 0 ? 1 : 0) + (run.Flow.Solid > 0 ? 1 : 0);
                    if (phases > 1)
                    {
                        if (run.Flow.Gas > 0)
                        {
                            run.Properties["Gas holdup"] = Fmt(run.Flow.Gas, "0.###");
                            run.Properties["Gas velocity (m/s)"] = Fmt(run.Flow.GasVelocity, "0.##");
                        }
                        if (run.Flow.Liquid + run.Flow.HeavyLiquid > 0)
                        {
                            run.Properties["Liquid holdup"] = Fmt(run.Flow.Liquid + run.Flow.HeavyLiquid, "0.###");
                            run.Properties["Liquid velocity (m/s)"] = Fmt(run.Flow.LiquidVelocity, "0.##");
                        }
                        if (run.Flow.Solid > 0)
                        {
                            run.Properties["Solid holdup"] = Fmt(run.Flow.Solid, "0.####");
                            run.Properties["Solid velocity (m/s)"] = Fmt(run.Flow.SolidVelocity, "0.##");
                        }
                    }
                }
                AddComposition(run, ms);
                if (p > 0) run.Label += "  " + Fmt(t, "0.#") + " °C  " + Fmt(p, "0.##") + " bar";

                // the fluid for the line hydraulics: homogeneous density from the flows, and the
                // viscosity of the phase present (mass-weighted between the phases when both are)
                run.Temperature = Finite(ms.GetTemperature());
                run.Pressure = Finite(ms.GetPressure());
                run.MassFlow = Finite(ms.GetMassFlow());
                run.Density = q > 0 ? run.MassFlow / q : 0;
                var mul = Finite(ms.Phases[1].Properties.viscosity.GetValueOrDefault());
                var muv = Finite(ms.Phases[2].Properties.viscosity.GetValueOrDefault());
                var x = Finite(ms.Phases[2].Properties.massfraction.GetValueOrDefault());
                run.Viscosity = vf > 0.995 ? muv : vf < 0.005 ? mul : x * muv + (1 - x) * mul;

                // insulation for heat conservation above 60 C and against heat gain and condensation
                // below 0 C, thicker the further from ambient (typical thicknesses for small lines)
                if (t > 60)
                {
                    run.InsulationService = "hot";
                    run.Insulation = t < 150 ? 40 : t < 250 ? 65 : 90;
                }
                else if (t < 0)
                {
                    run.InsulationService = "cold";
                    run.Insulation = t > -50 ? 50 : t > -100 ? 80 : 120;
                }
                if (run.Insulation > 0)
                    run.Properties["Insulation (mm)"] = Fmt(run.Insulation, "0") + " (" + run.InsulationService + ")";
            }
            return run;
        }

        static PipeRun RouteStream(PlantModel model, Dictionary<string, EquipmentItem> items, IMaterialStream ms, IGraphicObject sgo, int index)
        {
            EquipmentItem from = null, to = null;
            Vec3 pa = default, da = default, pb = default, db = default;

            var inCp = sgo.InputConnectors.Count > 0 ? sgo.InputConnectors[0] : null;
            if (inCp != null && inCp.IsAttached && inCp.AttachedConnector?.AttachedFrom != null)
            {
                var src = inCp.AttachedConnector.AttachedFrom;
                var i = inCp.AttachedConnector.AttachedFromConnectorIndex;
                if (items.TryGetValue(src.Name, out from) && i >= 0 && i < src.OutputConnectors.Count)
                    Nozzle(from, src, src.OutputConnectors[i], i, src.OutputConnectors.Count, true, out pa, out da);
                else from = null;
            }

            var outCp = sgo.OutputConnectors.Count > 0 ? sgo.OutputConnectors[0] : null;
            if (outCp != null && outCp.IsAttached && outCp.AttachedConnector?.AttachedTo != null)
            {
                var dst = outCp.AttachedConnector.AttachedTo;
                var i = outCp.AttachedConnector.AttachedToConnectorIndex;
                if (items.TryGetValue(dst.Name, out to) && i >= 0 && i < dst.InputConnectors.Count)
                    Nozzle(to, dst, dst.InputConnectors[i], i, dst.InputConnectors.Count, false, out pb, out db);
                else to = null;
            }

            if (from == null && to == null) return null;

            var run = SizePipe(ms, sgo.Tag);
            if (from != null) run.From = from.Tag;
            if (to != null) run.To = to.Tag;
            var stub = Math.Max(800, 4 * run.OuterDiameter);
            var path = new List<Vec3>();

            // the flanged nozzles where the line meets its items
            if (from != null) run.Flanges.Add(Tuple.Create(pa + da * NozzleNeck(run), da));
            if (to != null) run.Flanges.Add(Tuple.Create(pb + db * NozzleNeck(run), db));

            if (from != null && to != null)
            {
                var a1 = Lift(pa + da * stub, run);
                var b1 = Lift(pb + db * stub, run);
                run.CanRack = true;
                run.A = pa; run.A1 = a1; run.B = pb; run.B1 = b1;
                // a top or bottom nozzle sits over the item: on the rack the line first steps clear of it
                if (Math.Abs(da.Z) > 0.5) run.AClearY = from.FootprintCentre.Y + from.FootprintY + 800 + run.OuterDiameter / 2 + run.Insulation;
                if (Math.Abs(db.Z) > 0.5) run.BClearY = to.FootprintCentre.Y + to.FootprintY + 800 + run.OuterDiameter / 2 + run.Insulation;
                if (da.X > 0.5 && db.X < -0.5 && b1.X > a1.X + 1)
                {
                    // facing nozzles, the common left-to-right flow: a Z-shaped run at nozzle height
                    var mx = (a1.X + b1.X) / 2;
                    path.Add(pa);
                    path.Add(a1);
                    path.Add(new Vec3(mx, a1.Y, a1.Z));
                    path.Add(new Vec3(mx, b1.Y, a1.Z));
                    path.Add(new Vec3(mx, b1.Y, b1.Z));
                    path.Add(b1);
                    path.Add(pb);
                }
                else
                {
                    // otherwise on the pipe rack, laid out once every rack line is known
                    run.OnRack = true;
                    return run;
                }
            }
            else
            {
                // a feed or a product: from the nozzle to the stream icon, at the battery limit
                var p = from != null ? pa : pb;
                var d = from != null ? da : db;
                var p1 = Lift(p + d * stub, run);
                var end = ToWorld(model, sgo.X + sgo.Width / 2.0, sgo.Y + sgo.Height / 2.0);
                end.Z = p1.Z;
                if (Math.Abs(end.X - p1.X) < 1500 && Math.Abs(end.Y - p1.Y) < 1500)
                {
                    var dir = Math.Abs(d.X) > 0.5 ? d.X : (from != null ? 1 : -1);
                    end.X = p1.X + Math.Sign(dir) * 1500;
                }
                // a side nozzle whose stream icon lies behind the item: the line would cross the
                // item to get there, so it ends straight out of the nozzle instead
                var flat = new Vec3(d.X, d.Y, 0);
                if (flat.Length > 0.5 && Vec3.Dot(end - p1, flat) < 500)
                    end = p1 + flat.Normalized() * 1500;
                path.Add(p);
                path.Add(p1);
                path.Add(new Vec3(end.X, p1.Y, p1.Z));
                path.Add(end);
                if (to != null) path.Reverse();

                // a blind flange at the battery limit, facing out of the line
                var last = Simplify(from != null ? path : Enumerable.Reverse(path).ToList());
                if (last.Count >= 2)
                    run.Flanges.Add(Tuple.Create(last[last.Count - 1], (last[last.Count - 1] - last[last.Count - 2]).Normalized()));
            }

            run.Path = Simplify(path);
            return run.Path.Count >= 2 ? run : null;
        }

        /// <summary>Distance from the shell to the nozzle flange face, mm.</summary>
        static double NozzleNeck(PipeRun run) => Math.Max(150, 1.5 * run.OuterDiameter);

        /// <summary>
        /// Lays the rack lines out: the rack runs along X behind the plant (on its +Y side, away from
        /// the iso view), each line on its own lane on top of the beams. A line rises (or drops) from
        /// its nozzle to a transfer level over the rack, crosses to its lane, drops onto the rack,
        /// runs along it and leaves the same way. A direct line that runs through an item goes on the
        /// rack too, and each rack line tries other transfer levels and other places to rise and
        /// drop until its route keeps clear of the items and of the lines already laid.
        /// </summary>
        static void LayOutRack(PlantModel model)
        {
            var solids = ClashCheck.Solids(model);
            foreach (var run in model.Pipes.Where(r => r.CanRack && !r.OnRack))
                if (solids.Sum(kv => ClashCheck.Inside(run, run.Path, kv.Key, kv.Value, out _)) > 0) run.OnRack = true;

            var lines = model.Pipes.Where(r => r.OnRack).ToList();
            if (lines.Count == 0) return;

            const double gap = 150;
            var top = model.Options.RackHeight * 1000;
            var visible = model.Equipment.Where(e => e.Visible).ToList();
            var y0 = (visible.Count > 0 ? visible.Max(e => e.FootprintCentre.Y + e.FootprintY) : 0) + 3000;
            // lanes as wide as the line with its insulation
            var width = Math.Max(2000, lines.Sum(r => r.OuterDiameter + 2 * r.Insulation + gap) + 2 * gap);
            var biggest = lines.Max(r => r.OuterDiameter + 2 * r.Insulation);
            var transfer = top + Math.Max(900, biggest + 600);
            var tierStep = biggest + 300;

            // the candidates in order of preference: the plain route first, then other levels and shifts
            var shifts = new[] { 0.0, 1500, -1500, 3000, -3000 };
            var candidates = (from tier in new[] { 0, 1, 2 }
                              from dxa in shifts
                              from dxb in shifts
                              orderby Math.Abs(dxa) + Math.Abs(dxb) + tier * 1000.0
                              select new { tier, dxa, dxb }).ToList();

            var laid = model.Pipes.Where(r => !r.OnRack).ToList();
            var y = y0 + gap;
            foreach (var run in lines)
            {
                var lane = y + run.OuterDiameter / 2 + run.Insulation;
                y += run.OuterDiameter + 2 * run.Insulation + gap;
                var zl = top + run.OuterDiameter / 2;

                List<Vec3> best = null;
                var bestPenalty = double.MaxValue;
                foreach (var c in candidates)
                {
                    var path = RackPath(run, lane, zl, transfer + c.tier * tierStep, c.dxa, c.dxb);
                    var penalty = ClashCheck.Penalty(run, path, solids, laid);
                    if (penalty < bestPenalty)
                    {
                        best = path;
                        bestPenalty = penalty;
                    }
                    if (penalty <= 0) break;
                }
                run.Path = best;
                laid.Add(run);
            }

            var xs = lines.SelectMany(r => r.Path.Where(v => v.Z >= top - 1).Select(v => v.X)).ToList();
            model.Rack = new PipeRack
            {
                X0 = xs.Min() - 1500,
                X1 = xs.Max() + 1500,
                Y0 = y0,
                Width = width,
                Top = top
            };
        }

        /// <summary>
        /// A rack route: off the nozzle, aside to rise <paramref name="dxa"/> along X (and clear of the
        /// item for a top or bottom nozzle), up to the transfer level, across to the lane, down onto
        /// it, along it, and back the same way to the other nozzle.
        /// </summary>
        static List<Vec3> RackPath(PipeRun run, double lane, double zl, double zt, double dxa, double dxb)
        {
            var ya = double.IsNaN(run.AClearY) ? run.A1.Y : run.AClearY;
            var yb = double.IsNaN(run.BClearY) ? run.B1.Y : run.BClearY;
            double xa = run.A1.X + dxa, xb = run.B1.X + dxb;
            return Simplify(new List<Vec3>
            {
                run.A, run.A1,
                new Vec3(run.A1.X, ya, run.A1.Z),
                new Vec3(xa, ya, run.A1.Z),
                new Vec3(xa, ya, zt),
                new Vec3(xa, lane, zt),
                new Vec3(xa, lane, zl),
                new Vec3(xb, lane, zl),
                new Vec3(xb, lane, zt),
                new Vec3(xb, yb, zt),
                new Vec3(xb, yb, run.B1.Z),
                new Vec3(run.B1.X, yb, run.B1.Z),
                run.B1, run.B
            });
        }

        /// <summary>Keeps a pipe off the ground.</summary>
        static Vec3 Lift(Vec3 p, PipeRun run)
        {
            var min = run.OuterDiameter / 2 + 300;
            if (p.Z < min) p.Z = min;
            return p;
        }

        /// <summary>
        /// Drops repeated points and the middle point of straight runs and of runs that double back
        /// (SolidCraft cannot sweep a pipe along a path that turns back on itself).
        /// </summary>
        static List<Vec3> Simplify(List<Vec3> path)
        {
            var pts = new List<Vec3>(path);
            var changed = true;
            while (changed)
            {
                changed = false;
                for (var i = 1; i < pts.Count; i++)
                {
                    if ((pts[i] - pts[i - 1]).Length <= 1)
                    {
                        pts.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
                if (changed) continue;
                for (var i = 1; i < pts.Count - 1; i++)
                {
                    var a = (pts[i] - pts[i - 1]).Normalized();
                    var b = (pts[i + 1] - pts[i]).Normalized();
                    if (Math.Abs(Vec3.Dot(a, b)) > 0.9999)
                    {
                        pts.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
            }
            return pts;
        }

        /// <summary>World position and outward direction of the nozzle for a connector of an icon.</summary>
        internal static void Nozzle(EquipmentItem item, IGraphicObject go, IConnectionPoint cp, int index, int count, bool output, out Vec3 position, out Vec3 direction)
        {
            double u = double.NaN, v = double.NaN;
            if (go.Width > 0 && go.Height > 0)
            {
                double cx = cp.X, cy = cp.Y;
                if (cp.Position != null && (cp.Position.X != 0 || cp.Position.Y != 0))
                {
                    cx = cp.Position.X;
                    cy = cp.Position.Y;
                }
                u = (cx - go.X) / go.Width;
                v = (cy - go.Y) / go.Height;
            }
            if (double.IsNaN(u) || u < -0.3 || u > 1.3 || v < -0.3 || v > 1.3)
            {
                // connector positions not laid out yet: inlets on the left, outlets on the right
                u = output ? 1 : 0;
                v = (index + 1.0) / (count + 1.0);
                if (go.FlippedH) u = 1 - u;
                if (go.FlippedV) v = 1 - v;
            }
            // an item drawn along its route takes its lines at the route's ends (the energy stream still uses the envelope)
            var port = cp.Type == DWSIM.Interfaces.Enums.GraphicObjects.ConType.ConEn ? null : (output ? item.Outlet : item.Inlet);
            if (port != null)
            {
                position = item.Origin + port.At.TurnedZ(item.Rotation);
                direction = port.Direction.TurnedZ(item.Rotation);
                return;
            }
            item.Envelope.Locate(u, v, out var local, out direction);
            position = item.Origin + local.TurnedZ(item.Rotation);
            direction = direction.TurnedZ(item.Rotation);
        }

        #endregion

        #region Layout

        /// <summary>
        /// Places the items on the plot plan in the layout of the options: compact or medium (the
        /// flowsheet's columns and rows, each as wide as its largest item), or sparse (the flowsheet
        /// drawing scaled up).
        /// </summary>
        /// <summary>Gives the items with a saved place their turn and their place.</summary>
        static void PlaceSaved(Dictionary<EquipmentItem, Placement> placements)
        {
            foreach (var kv in placements)
            {
                kv.Key.Turn(kv.Value.Rot);
                kv.Key.Origin = new Vec3(kv.Value.X, kv.Value.Y, kv.Value.Z);
                kv.Key.Placed = true;
            }
        }

        static void Layout(PlantModel model)
        {
            var gap = model.Options.ItemGap * 1000;
            switch (model.Options.LayoutKind)
            {
                case PlantLayoutKind.Compact: Packed(model, Math.Max(gap, Walkway), true); break;
                case PlantLayoutKind.Medium: Packed(model, 3 * gap + 3000, false); break;
                default: Scaled(model, gap); break;
            }
        }

        /// <summary>The least clear space between two items of a compact plant (mm): people, and a forklift, reach every item.</summary>
        const double Walkway = 3000;

        /// <summary>The width of the access lanes through a compact plant (mm), for a fire truck or a mobile crane.</summary>
        const double AccessLane = 6000;

        /// <summary>A compact plant gets one access lane each way per this length of plant (mm), and none under <see cref="LaneFrom"/>.</summary>
        const double LaneEvery = 40000, LaneFrom = 25000;

        /// <summary>Canvas distance under which two items count as one column (or one row) of the flowsheet.</summary>
        const double SameLine = 20;

        /// <summary>
        /// The flowsheet's arrangement without its empty space: the items are grouped into the
        /// columns and rows they form on the canvas, in the same order, and each column (row) is as
        /// wide as the largest item in it plus <paramref name="gap"/>. Items that share a column
        /// and a row stand side by side. Stream icons map between the columns and rows.
        /// </summary>
        static void Packed(PlantModel model, double gap, bool slide)
        {
            var items = model.Equipment.Where(e => !e.Placed).ToList();
            if (items.Count == 0) { Scaled(model, gap); return; }

            List<int> Lines(IEnumerable<double> positions, List<double> starts)
            {
                var sorted = positions.Select((p, i) => (p, i)).OrderBy(t => t.p).ToList();
                var index = new int[sorted.Count];
                foreach (var (p, i) in sorted)
                {
                    if (starts.Count == 0 || p - starts[starts.Count - 1] > SameLine) starts.Add(p);
                    index[i] = starts.Count - 1;
                }
                return index.ToList();
            }
            var colStarts = new List<double>();
            var rowStarts = new List<double>();
            var col = Lines(items.Select(e => e.CanvasX), colStarts);
            var row = Lines(items.Select(e => e.CanvasY), rowStarts);

            // the items of each cell, left to right
            var cells = items.Select((e, i) => (e, c: col[i], r: row[i])).GroupBy(t => (t.c, t.r))
                .ToDictionary(g => g.Key, g => g.Select(t => t.e).OrderBy(e => e.CanvasX).ToList());
            var colWidth = new double[colStarts.Count];
            var rowHeight = new double[rowStarts.Count];
            foreach (var kv in cells)
            {
                var w = kv.Value.Sum(e => 2 * e.FootprintX) + gap * (kv.Value.Count - 1);
                colWidth[kv.Key.c] = Math.Max(colWidth[kv.Key.c], w);
                rowHeight[kv.Key.r] = Math.Max(rowHeight[kv.Key.r], kv.Value.Max(e => 2 * e.FootprintY));
            }

            // the plant centred on the origin; canvas Y grows downwards, world Y towards the back
            var totalX = colWidth.Sum() + gap * (colWidth.Length - 1);
            var totalY = rowHeight.Sum() + gap * (rowHeight.Length - 1);
            var colCentre = new double[colWidth.Length];
            var rowCentre = new double[rowHeight.Length];
            double x = -totalX / 2, y = totalY / 2;
            for (var c = 0; c < colWidth.Length; c++) { colCentre[c] = x + colWidth[c] / 2; x += colWidth[c] + gap; }
            for (var r = 0; r < rowHeight.Length; r++) { rowCentre[r] = y - rowHeight[r] / 2; y -= rowHeight[r] + gap; }

            foreach (var kv in cells)
            {
                var w = kv.Value.Sum(e => 2 * e.FootprintX) + gap * (kv.Value.Count - 1);
                var left = colCentre[kv.Key.c] - w / 2;
                foreach (var e in kv.Value)
                {
                    e.Origin = new Vec3(Math.Round(left + e.FootprintX - e.FootprintOffsetX), Math.Round(rowCentre[kv.Key.r] - e.FootprintOffsetY), 0);
                    left += 2 * e.FootprintX + gap;
                }
            }

            // compact: the grid leaves most of its cells empty on a large flowsheet, so the items
            // slide toward the middle, along X and then along Y, until they meet the items they
            // overlap across; the columns and rows the streams map through follow them
            if (slide && items.Count > 1)
            {
                // small steps on both axes in turn, so the plant shrinks in both and keeps its shape;
                // the gap is at least a walkway, so the free space between the items is a network of
                // aisles that reaches every one of them
                for (var pass = 0; pass < 14; pass++)
                {
                    Slide(items, gap, true, 0.15);
                    Slide(items, gap, false, 0.15);
                }
                // and access lanes across the plant, each way
                model.AccessLanes.Clear();
                Lanes(model, items, true);
                Lanes(model, items, false);
                for (var c = 0; c < colCentre.Length; c++)
                    colCentre[c] = items.Where((e, i) => col[i] == c).Average(e => e.FootprintCentre.X);
                for (var r = 0; r < rowCentre.Length; r++)
                    rowCentre[r] = items.Where((e, i) => row[i] == r).Average(e => e.FootprintCentre.Y);
            }

            // the canvas to plot plan map for the stream icons: through the column and row centres,
            // and on past the outer ones
            double Mean(List<int> index, IEnumerable<double> pos, int k) => pos.Where((p, i) => index[i] == k).Average();
            model.MapCanvasX = Enumerable.Range(0, colCentre.Length).Select(k => Mean(col, items.Select(e => e.CanvasX), k)).ToArray();
            model.MapWorldX = colCentre;
            model.MapHalfX = colWidth.Select(w => w / 2 + gap).ToArray();
            model.MapCanvasY = Enumerable.Range(0, rowCentre.Length).Select(k => Mean(row, items.Select(e => e.CanvasY), k)).ToArray();
            model.MapWorldY = rowCentre.Select(v => -v).ToArray();
            model.MapHalfY = rowHeight.Select(h => h / 2 + gap).ToArray();

            var spanX = items.Max(e => e.CanvasX) - items.Min(e => e.CanvasX);
            model.Scale = spanX > 1 ? totalX / spanX : 15;
            model.CanvasOriginX = (items.Min(e => e.CanvasX) + items.Max(e => e.CanvasX)) / 2;
            model.CanvasOriginY = (items.Min(e => e.CanvasY) + items.Max(e => e.CanvasY)) / 2;
        }

        /// <summary>
        /// Slides the items toward the middle of the plant along X (or Y), the ones nearest the
        /// middle first: each one stops <paramref name="gap"/> short of the items that it overlaps
        /// across (along the other axis) and that lie on its way, so no item passes another and none
        /// moves away from the middle. An item moves at most <paramref name="step"/> of its distance
        /// to the middle.
        /// </summary>
        static void Slide(List<EquipmentItem> items, double gap, bool alongX, double step)
        {
            double C(EquipmentItem e) => alongX ? e.FootprintCentre.X : e.FootprintCentre.Y;
            double H(EquipmentItem e) => alongX ? e.FootprintX : e.FootprintY;
            double OC(EquipmentItem e) => alongX ? e.FootprintCentre.Y : e.FootprintCentre.X;
            double OH(EquipmentItem e) => alongX ? e.FootprintY : e.FootprintX;
            var settled = new List<EquipmentItem>();
            foreach (var e in items.OrderBy(e => Math.Abs(C(e))).ToList())
            {
                var c = C(e);
                var target = 0.0;
                foreach (var o in settled)
                {
                    if (Math.Abs(OC(o) - OC(e)) >= OH(o) + OH(e) + gap) continue;
                    if (c >= 0 && C(o) < c) target = Math.Max(target, C(o) + H(o) + gap + H(e));
                    else if (c < 0 && C(o) > c) target = Math.Min(target, C(o) - H(o) - gap - H(e));
                }
                var moved = c >= 0 ? Math.Min(c, Math.Max(target, c * (1 - step))) : Math.Max(c, Math.Min(target, c * (1 - step)));
                var d = Math.Round(moved - c);
                if (d != 0) e.Origin = e.Origin + (alongX ? new Vec3(d, 0, 0) : new Vec3(0, d, 0));
                settled.Add(e);
            }
        }

        /// <summary>
        /// Opens access lanes <see cref="AccessLane"/> wide across the plant: lanes along Y spread
        /// over the plant's width when <paramref name="acrossX"/>, else lanes along X spread over its
        /// depth, one per <see cref="LaneEvery"/> (none on a plant smaller than <see cref="LaneFrom"/>).
        /// Each lane goes where the fewest items stand across it, near its even place; the items on
        /// either side move apart, and an item that stood across the lane moves wholly to the side of
        /// its centre.
        /// </summary>
        static void Lanes(PlantModel model, List<EquipmentItem> items, bool acrossX)
        {
            double Lo(EquipmentItem e) => acrossX ? e.FootprintCentre.X - e.FootprintX : e.FootprintCentre.Y - e.FootprintY;
            double Hi(EquipmentItem e) => acrossX ? e.FootprintCentre.X + e.FootprintX : e.FootprintCentre.Y + e.FootprintY;
            var min = items.Min(Lo);
            var max = items.Max(Hi);
            var extent = max - min;
            if (extent < LaneFrom) return;
            var n = Math.Max(1, (int)Math.Floor(extent / LaneEvery));
            var lanes = new List<double>();
            for (var k = 1; k <= n; k++)
            {
                var even = min + extent * k / (n + 1);
                var reach = extent / (2.0 * (n + 1));
                var best = even;
                var fewest = int.MaxValue;
                for (var p = even - reach; p <= even + reach; p += 500)
                {
                    var across = items.Count(e => Lo(e) < p && Hi(e) > p);
                    if (across < fewest || across == fewest && Math.Abs(p - even) < Math.Abs(best - even))
                    {
                        fewest = across;
                        best = p;
                    }
                }
                lanes.Add(best);
            }
            // which side of each lane every item is on, for the lane's band once they have moved
            var right = lanes.Select(p => items.Where(e => (Lo(e) + Hi(e)) / 2 >= p).ToList()).ToList();
            foreach (var e in items)
            {
                var c = (Lo(e) + Hi(e)) / 2;
                double shift = 0;
                foreach (var p in lanes)
                    shift += c >= p ? AccessLane / 2 + Math.Max(0, p - Lo(e)) : -(AccessLane / 2 + Math.Max(0, Hi(e) - p));
                shift = Math.Round(shift);
                if (shift != 0) e.Origin = e.Origin + (acrossX ? new Vec3(shift, 0, 0) : new Vec3(0, shift, 0));
            }
            for (var k = 0; k < lanes.Count; k++)
            {
                var r = right[k];
                var left = items.Except(r).ToList();
                if (r.Count == 0 || left.Count == 0) continue;
                model.AccessLanes.Add(Tuple.Create(acrossX, left.Max(Hi), r.Min(Lo)));
            }
        }

        /// <summary>Clear height under a line that crosses a walkway (mm), above the 2.1 m minimum headroom.</summary>
        const double Headroom = 2500;

        /// <summary>Clear height under a line that crosses an access lane (mm), for a fire truck or a crane.</summary>
        const double LaneHeadroom = 5000;

        /// <summary>
        /// Lines off the rack (between neighbouring items, and out to the battery limit) are routed
        /// at nozzle height, across the walkways and lanes between the items. Every stretch that runs
        /// flat below <see cref="Headroom"/> for more than 0.5 m goes up on a pipe bridge: the line
        /// rises at the start of the stretch, crosses at the bridge height (<see cref="Headroom"/>
        /// clear, or <see cref="LaneHeadroom"/> where it crosses an access lane) and drops at its end.
        /// The legs into the nozzles stay as they are, and a battery-limit end stays up, with its
        /// blind flange.
        /// </summary>
        static void BridgeLowLines(PlantModel model)
        {
            foreach (var run in model.Pipes)
            {
                if (run.OnRack || run.From == run.To || run.Path == null || run.Path.Count < 2) continue;
                var nozzleAtStart = run.From != "battery limit";
                var nozzleAtEnd = run.To != "battery limit";
                // the simplified path joins the leg out of a nozzle to the run in line with it: the
                // leg (the stub length) is split off again, so only the run beyond it goes up
                var p = new List<Vec3>(run.Path);
                var stub = Math.Max(800, 4 * run.OuterDiameter);
                if (nozzleAtStart) SplitLeg(p, 0, 1, stub);
                if (nozzleAtEnd) SplitLeg(p, p.Count - 1, p.Count - 2, stub);
                var first = nozzleAtStart ? 1 : 0;
                var last = nozzleAtEnd ? p.Count - 2 : p.Count - 1;
                var cover = run.OuterDiameter / 2 + run.Insulation;
                var output = new List<Vec3>();
                for (var k = 0; k < first; k++) output.Add(p[k]);
                var i = first;
                var changed = false;
                while (i <= last)
                {
                    var j = i;
                    while (j + 1 <= last && Math.Abs(p[j + 1].Z - p[i].Z) < 1) j++;
                    double length = 0;
                    for (var k = i; k < j; k++) length += Math.Sqrt(Math.Pow(p[k + 1].X - p[k].X, 2) + Math.Pow(p[k + 1].Y - p[k].Y, 2));
                    if (j > i && length > 500 && p[i].Z - cover < Headroom)
                    {
                        var h = (CrossesLane(model, p, i, j) ? LaneHeadroom : Headroom) + cover;
                        if (i > 0) output.Add(p[i]);
                        for (var k = i; k <= j; k++) output.Add(new Vec3(p[k].X, p[k].Y, h));
                        if (j < p.Count - 1) output.Add(p[j]);
                        // a battery-limit end that went up takes its blind flange with it
                        foreach (var end in new[] { i == 0 ? 0 : -1, j == p.Count - 1 ? j : -1 })
                        {
                            if (end < 0) continue;
                            var f = run.Flanges.FindIndex(t => (t.Item1 - p[end]).Length < 1);
                            if (f >= 0) run.Flanges[f] = Tuple.Create(new Vec3(p[end].X, p[end].Y, h), run.Flanges[f].Item2);
                        }
                        changed = true;
                    }
                    else
                    {
                        for (var k = i; k <= j; k++) output.Add(p[k]);
                    }
                    i = j + 1;
                }
                for (var k = last + 1; k < p.Count; k++) output.Add(p[k]);
                if (changed) run.Path = Simplify(output);
            }
        }

        /// <summary>Puts a point on the flat segment from the nozzle end to its neighbour, the stub length away from the nozzle, when the segment is longer than that.</summary>
        static void SplitLeg(List<Vec3> p, int nozzle, int next, double stub)
        {
            var a = p[nozzle];
            var b = p[next];
            var d = b - a;
            if (Math.Abs(d.Z) > 1 || d.Length < stub + 500) return;
            var cut = a + d.Normalized() * stub;
            p.Insert(Math.Max(nozzle, next), cut);
        }

        /// <summary>
        /// The supports of the overhead stretches of the lines off the rack. Each flat segment above
        /// head height gets a point on a 6 m grid along its direction (the same grid for the whole
        /// plant, so parallel lines line up), or one at its middle when it is short; the points at
        /// one grid place whose lines lie less than 2 m apart become one frame, a post with a
        /// crossbar under all of them. No support stands on an item, on the rack (its frames hold
        /// those lines) or in an access lane.
        /// </summary>
        static void PlaceSupports(PlantModel model)
        {
            model.Supports.Clear();
            const double every = 6000, join = 2000;
            var rack = model.Rack;
            bool OnRack(double x, double y) => rack != null && x >= rack.X0 && x <= rack.X1 && y >= rack.Y0 - 500 && y <= rack.Y0 + rack.Width + 500;
            bool OnItem(double x, double y) => model.Equipment.Any(e => e.Visible
                && Math.Abs(x - e.FootprintCentre.X) < e.FootprintX + 300 && Math.Abs(y - e.FootprintCentre.Y) < e.FootprintY + 300);
            bool InLane(double x, double y) => model.AccessLanes.Any(l => (l.Item1 ? x : y) > l.Item2 && (l.Item1 ? x : y) < l.Item3);

            // (along X?, grid place) -> the points: across coordinate, pipe bottom
            var points = new Dictionary<Tuple<bool, long>, List<Tuple<double, double>>>();
            foreach (var run in model.Pipes)
            {
                if (run.From == run.To || run.Path == null) continue;
                var cover = run.OuterDiameter / 2 + run.Insulation;
                for (var k = 0; k + 1 < run.Path.Count; k++)
                {
                    var a = run.Path[k];
                    var b = run.Path[k + 1];
                    if (Math.Abs(b.Z - a.Z) > 1 || a.Z - cover < 1500) continue;
                    bool alongX;
                    if (Math.Abs(b.Y - a.Y) < 1 && Math.Abs(b.X - a.X) >= 1) alongX = true;
                    else if (Math.Abs(b.X - a.X) < 1 && Math.Abs(b.Y - a.Y) >= 1) alongX = false;
                    else continue;
                    var lo = Math.Min(alongX ? a.X : a.Y, alongX ? b.X : b.Y);
                    var hi = Math.Max(alongX ? a.X : a.Y, alongX ? b.X : b.Y);
                    var across = alongX ? a.Y : a.X;
                    var places = new List<double>();
                    for (var g = Math.Ceiling((lo + 500) / every) * every; g <= hi - 500; g += every) places.Add(g);
                    if (places.Count == 0) places.Add((lo + hi) / 2);
                    foreach (var g in places)
                    {
                        var x = alongX ? g : across;
                        var y = alongX ? across : g;
                        if (OnRack(x, y) || OnItem(x, y) || InLane(x, y)) continue;
                        var key = Tuple.Create(alongX, (long)Math.Round(g));
                        if (!points.TryGetValue(key, out var list)) points[key] = list = new List<Tuple<double, double>>();
                        list.Add(Tuple.Create(across, a.Z - cover));
                    }
                }
            }

            foreach (var kv in points)
            {
                var alongX = kv.Key.Item1;
                double g = kv.Key.Item2;
                var sorted = kv.Value.OrderBy(t => t.Item1).ToList();
                var start = 0;
                for (var i = 1; i <= sorted.Count; i++)
                {
                    if (i < sorted.Count && sorted[i].Item1 - sorted[i - 1].Item1 < join) continue;
                    var group = sorted.GetRange(start, i - start);
                    var mid = (group.First().Item1 + group.Last().Item1) / 2;
                    var top = group.Min(t => t.Item2);
                    var span = group.Last().Item1 - group.First().Item1 + 600;
                    var at = alongX ? new Vec3(g, mid, top) : new Vec3(mid, g, top);
                    // the direction of the lines, and the width of the crossbar in its length
                    model.Supports.Add(Tuple.Create(at, alongX ? new Vec3(1, 0, span) : new Vec3(0, 1, span)));
                    start = i;
                }
            }
        }

        /// <summary>Whether the flat stretch i..j of a path crosses or runs in an access lane.</summary>
        static bool CrossesLane(PlantModel model, List<Vec3> p, int i, int j)
        {
            for (var k = i; k < j; k++)
                foreach (var lane in model.AccessLanes)
                {
                    var a = lane.Item1 ? p[k].X : p[k].Y;
                    var b = lane.Item1 ? p[k + 1].X : p[k + 1].Y;
                    if (Math.Max(a, b) > lane.Item2 && Math.Min(a, b) < lane.Item3) return true;
                }
            return false;
        }

        /// <summary>A canvas coordinate on the plot plan, between the packed columns (rows) or past the outer ones.</summary>
        static double Map(double[] canvas, double[] world, double[] half, double v)
        {
            const double beyond = 15; // mm per canvas unit past the outer columns
            var n = canvas.Length;
            if (v <= canvas[0]) return world[0] - half[0] - (canvas[0] - v) * beyond;
            if (v >= canvas[n - 1]) return world[n - 1] + half[n - 1] + (v - canvas[n - 1]) * beyond;
            for (var k = 1; k < n; k++)
                if (v <= canvas[k])
                {
                    var t = (v - canvas[k - 1]) / (canvas[k] - canvas[k - 1]);
                    return world[k - 1] + t * (world[k] - world[k - 1]);
                }
            return world[n - 1];
        }

        /// <summary>
        /// Scales the canvas to the plot plan: the smallest scale that keeps every pair of items at
        /// least the item gap of the options apart along X or Y, so the flowsheet arrangement is kept.
        /// </summary>
        static void Scaled(PlantModel model, double gap)
        {
            var items = model.Equipment;
            model.MapCanvasX = model.MapCanvasY = null;
            double scale = 15;
            for (var i = 0; i < items.Count; i++)
            {
                for (var j = i + 1; j < items.Count; j++)
                {
                    var a = items[i];
                    var b = items[j];
                    var dx = Math.Abs(a.CanvasX - b.CanvasX);
                    var dy = Math.Abs(a.CanvasY - b.CanvasY);
                    if (dx < 1 && dy < 1) continue;
                    var sx = dx >= 1 ? (a.FootprintX + b.FootprintX + gap) / dx : double.MaxValue;
                    var sy = dy >= 1 ? (a.FootprintY + b.FootprintY + gap) / dy : double.MaxValue;
                    scale = Math.Max(scale, Math.Min(sx, sy));
                }
            }
            model.Scale = Math.Min(scale, 600);
            if (scale > 600) model.Warnings.Add("Some icons overlap on the flowsheet; their equipment overlaps too.");

            // the plant centred on the origin, so the coordinates stay as small as they can
            model.CanvasOriginX = items.Count > 0 ? (items.Min(e => e.CanvasX) + items.Max(e => e.CanvasX)) / 2 : 0;
            model.CanvasOriginY = items.Count > 0 ? (items.Min(e => e.CanvasY) + items.Max(e => e.CanvasY)) / 2 : 0;

            foreach (var item in items.Where(e => !e.Placed))
                item.Origin = ToWorld(model, item.CanvasX, item.CanvasY) - new Vec3(item.FootprintOffsetX, item.FootprintOffsetY, 0);
        }

        internal static Vec3 ToWorld(PlantModel model, double cx, double cy)
        {
            if (model.MapCanvasX != null && model.MapCanvasX.Length > 0)
                return new Vec3(Math.Round(Map(model.MapCanvasX, model.MapWorldX, model.MapHalfX, cx)),
                    -Math.Round(Map(model.MapCanvasY, model.MapWorldY, model.MapHalfY, cy)), 0);
            return new Vec3(Math.Round((cx - model.CanvasOriginX) * model.Scale), -Math.Round((cy - model.CanvasOriginY) * model.Scale), 0);
        }

        #endregion

        static double Clamp(double x, double a, double b) => x < a ? a : (x > b ? b : x);

        static double Finite(double x) => double.IsNaN(x) || double.IsInfinity(x) ? 0 : x;
    }
}
