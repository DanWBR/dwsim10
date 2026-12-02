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

namespace DWSIM.Extensions.SolidCraft
{
    // The shapes of the process equipment that the first templates don't cover: basins and
    // clarifiers, kilns and drum dryers, cyclones, membrane racks, cell stacks, package units,
    // power sources and instruments. Every length is in mm, the item stands on Z = 0 and its
    // nozzles go on the envelope.
    public static partial class EquipmentTemplates
    {
        public const string Refractory = "#9a5b44";
        public const string WaterSurface = "#3f7fb0";
        public const string Stainless = "#d5d9de";
        public const string CellBody = "#6a7f9a";
        public const string SolarCell = "#1f3a5f";
        public const string Membrane = "#5d8aa8";
        public const string Digester = "#7f8c6a";
        public const string Shelter = "#d9d4c7";
        public const string White = "#eef0f2";

        /// <summary>A vertical vessel with an agitator drive on the top head.</summary>
        public static EquipmentItem AgitatedVessel(double d, double tangent, string color)
        {
            var item = VerticalVessel(d, tangent, 1000 + d / 4, color, 0.5);
            var top = item.Envelope.ZTop;
            item.Parts.Add(Primitive.Cylinder("agitator drive", new Vec3(0, 0, top - 0.05 * d), "Z", Math.Min(1500, 0.25 * d), Math.Min(2000, 0.35 * d), Motor));
            return item;
        }

        /// <summary>
        /// An open concrete basin (an aeration tank, a flotation cell, a filter bed): floor, four walls
        /// 300 mm thick and the water surface 300 mm below the top.
        /// </summary>
        public static EquipmentItem Basin(double lx, double ly, double depth)
        {
            var item = new EquipmentItem();
            const double t = 300;
            var h = depth + 300;
            item.Parts.Add(Primitive.Box("floor", new Vec3(0, 0, t / 2), lx, ly, t, Concrete));
            item.Parts.Add(Primitive.Box("wall A", new Vec3(-(lx - t) / 2, 0, h / 2), t, ly, h, Concrete));
            item.Parts.Add(Primitive.Box("wall B", new Vec3((lx - t) / 2, 0, h / 2), t, ly, h, Concrete));
            item.Parts.Add(Primitive.Box("wall C", new Vec3(0, -(ly - t) / 2, h / 2), lx - 2 * t, t, h, Concrete));
            item.Parts.Add(Primitive.Box("wall D", new Vec3(0, (ly - t) / 2, h / 2), lx - 2 * t, t, h, Concrete));
            var water = Primitive.Box("water", new Vec3(0, 0, t + (depth - t) / 2), lx - 2 * t, ly - 2 * t, depth - t, WaterSurface);
            water.NoClash = true;
            water.Material = null;
            item.Parts.Add(water);
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = lx / 2, HalfY = ly / 2, ZBottom = 0, ZTop = h };
            return item;
        }

        /// <summary>
        /// A circular clarifier or thickener: the concrete wall, the water surface, the centre drive
        /// and a bridge to it. With arms instead of the bridge it is a trickling filter.
        /// </summary>
        public static EquipmentItem Clarifier(double d, double wall, bool distributor = false)
        {
            var item = new EquipmentItem();
            item.Parts.Add(Primitive.Cylinder("wall", new Vec3(0, 0, 0), "Z", d, wall, Concrete));
            var water = Primitive.Cylinder("water", new Vec3(0, 0, wall), "Z", d - 600, 20, distributor ? "#6d6a5c" : WaterSurface);
            water.NoClash = true;
            water.Material = null;
            item.Parts.Add(water);
            var drive = Math.Max(800, 0.06 * d);
            item.Parts.Add(Primitive.Cylinder("centre drive", new Vec3(0, 0, wall), "Z", drive, 1200, Motor));
            if (distributor)
            {
                item.Parts.Add(Primitive.Box("distributor arm A", new Vec3(0, 0, wall + 400), d - 800, 250, 250, Steel, true));
                item.Parts.Add(Primitive.Box("distributor arm B", new Vec3(0, 0, wall + 400), 250, d - 800, 250, Steel, true));
            }
            else
            {
                var bridge = Primitive.Box("bridge", new Vec3(d / 4, 0, wall + 600), d / 2, 1200, 300, SafetyYellow);
                bridge.NoClash = true;
                item.Parts.Add(bridge);
            }
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = d / 2, HalfY = d / 2, ZBottom = 0, ZTop = wall };
            return item;
        }

        /// <summary>
        /// A rotary drum on piers (a kiln, a drum dryer): the shell along X, two riding tyres, the girth
        /// gear and its drive, a feed housing at the -X end and, when fired, the burner hood at +X.
        /// </summary>
        public static EquipmentItem RotaryDrum(double d, double length, bool fired)
        {
            var item = new EquipmentItem();
            var zc = 2500 + d / 2;
            item.Parts.Add(Primitive.Cylinder("shell", new Vec3(-length / 2, 0, zc), "X", d, length, fired ? Refractory : Steel, !fired));
            foreach (var f in new[] { -0.3, 0.3 })
            {
                var x = f * length;
                item.Parts.Add(Primitive.Cylinder("tyre " + (f < 0 ? "A" : "B"), new Vec3(x - 300, 0, zc), "X", d + 400, 600, Skid));
                item.Parts.Add(Primitive.Box("pier " + (f < 0 ? "A" : "B"), new Vec3(x, 0, (zc - d / 2) / 2), 1500, d + 1000, zc - d / 2, Concrete));
            }
            item.Parts.Add(Primitive.Cylinder("girth gear", new Vec3(-150, 0, zc), "X", d + 700, 300, Skid));
            item.Parts.Add(Primitive.Box("drive", new Vec3(0, d / 2 + 1200, 1000), 1500, 1500, 2000, Motor));
            var hood = Math.Max(2500, 1.4 * d);
            item.Parts.Add(Primitive.Box("feed housing", new Vec3(-length / 2 - 1000, 0, zc), 2000, hood, hood + 1500, Steel));
            if (fired)
                item.Parts.Add(Primitive.Box("burner hood", new Vec3(length / 2 + 1250, 0, zc), 2500, hood, hood, Refractory));
            var halfX = length / 2 + (fired ? 2500 : 2000);
            item.Envelope = new Envelope { Kind = EnvelopeKind.HorizontalCylinder, HalfX = halfX, HalfY = d / 2, ZBottom = zc - d / 2, ZTop = zc + d / 2 };
            item.FootprintX = halfX;
            item.FootprintY = d / 2 + 2000;
            return item;
        }

        /// <summary>A cyclone on legs: the barrel, the cone below it and the gas outlet on top.</summary>
        public static EquipmentItem Cyclone(double d, string color)
        {
            var item = new EquipmentItem();
            var barrel = 1.5 * d;
            var cone = 2 * d;
            var z0 = 1500 + cone;
            item.Parts.Add(Primitive.Cylinder("shell", new Vec3(0, 0, z0), "Z", d, barrel, color, true));
            item.Parts.Add(new Primitive { Kind = PrimitiveKind.Head, Name = "cone", Point = new Vec3(0, 0, z0), AxisVector = Vec3.MinusZ, Diameter = d, Depth = cone, Color = color, Metallic = true });
            item.Parts.Add(Primitive.Cylinder("gas outlet", new Vec3(0, 0, z0 + barrel), "Z", 0.5 * d, 0.6 * d, color, true));
            foreach (var a in new[] { 45.0, 135.0, 225.0, 315.0 })
            {
                var r = 0.5 * d;
                var x = r * Math.Cos(a * Math.PI / 180);
                var y = r * Math.Sin(a * Math.PI / 180);
                item.Parts.Add(Primitive.Box("leg " + a, new Vec3(x, y, z0 / 2), 150, 150, z0, Skirt));
            }
            item.Envelope = new Envelope { Kind = EnvelopeKind.VerticalCylinder, HalfX = d / 2, HalfY = d / 2, ZBottom = z0, ZTop = z0 + barrel };
            return item;
        }

        /// <summary>
        /// A cyclone preheater tower: a steel structure with one cyclone stage per level, the stages
        /// alternating sides, and a riser up the middle.
        /// </summary>
        public static EquipmentItem PreheaterTower(int stages, double d)
        {
            var item = new EquipmentItem();
            var level = Math.Max(12000, 3.5 * d + 2000);
            var height = stages * level + 4000;
            var w = 2 * d + 4000;
            foreach (var x in new[] { -1, 1 })
                foreach (var y in new[] { -1, 1 })
                    item.Parts.Add(Primitive.Box("column " + (x < 0 ? "A" : "B") + (y < 0 ? "1" : "2"), new Vec3(x * w / 2, y * w / 2, height / 2), 800, 800, height, Concrete));
            for (var k = 0; k < stages; k++)
            {
                var z = 4000 + k * level;
                var floor = Primitive.Box("floor " + (k + 1), new Vec3(0, 0, z), w, w, 300, Grating);
                floor.NoClash = true;
                item.Parts.Add(floor);
                var x = (k % 2 == 0 ? -1 : 1) * (d / 2 + 600);
                var cone = 1.5 * d;
                item.Parts.Add(Primitive.Cylinder("cyclone " + (stages - k) + " barrel", new Vec3(x, 0, z + 300 + cone), "Z", d, 1.2 * d, Steel, true));
                item.Parts.Add(new Primitive { Kind = PrimitiveKind.Head, Name = "cyclone " + (stages - k) + " cone", Point = new Vec3(x, 0, z + 300 + cone), AxisVector = Vec3.MinusZ, Diameter = d, Depth = cone, Color = Steel, Metallic = true });
            }
            item.Parts.Add(Primitive.Cylinder("riser", new Vec3(0, 0, 0), "Z", 0.45 * d, height, Refractory));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = w / 2, HalfY = w / 2, ZBottom = 0, ZTop = height };
            return item;
        }

        /// <summary>A body on a slab or on legs: a box with an optional elevation (a grate cooler, an extractor, a cold box).</summary>
        public static EquipmentItem BoxUnit(double lx, double ly, double h, double elevation, string color)
        {
            var item = new EquipmentItem();
            if (elevation > 0)
            {
                foreach (var x in new[] { -1, 1 })
                    foreach (var y in new[] { -1, 1 })
                        item.Parts.Add(Primitive.Box("leg " + (x < 0 ? "A" : "B") + (y < 0 ? "1" : "2"), new Vec3(x * (lx / 2 - 150), y * (ly / 2 - 150), elevation / 2), 300, 300, elevation, Skirt));
            }
            else
            {
                item.Parts.Add(Primitive.Box("slab", new Vec3(0, 0, 75), lx + 400, ly + 400, 150, Concrete));
                elevation = 150;
            }
            item.Parts.Add(Primitive.Box("body", new Vec3(0, 0, elevation + h / 2), lx, ly, h, color));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = lx / 2, HalfY = ly / 2, ZBottom = elevation, ZTop = elevation + h };
            return item;
        }

        /// <summary>A mechanical draft cooling tower: cells side by side along X, each with its fan stack, over the cold water basin.</summary>
        public static EquipmentItem CoolingTower(int cells, double cell)
        {
            var item = new EquipmentItem();
            var lx = cells * cell;
            var h = 0.9 * cell;
            item.Parts.Add(Primitive.Box("basin", new Vec3(0, 0, 500), lx + 1000, cell + 1000, 1000, Concrete));
            item.Parts.Add(Primitive.Box("casing", new Vec3(0, 0, 1000 + h / 2), lx, cell, h, "#9fb3c2"));
            for (var k = 0; k < cells; k++)
            {
                var x = -lx / 2 + (k + 0.5) * cell;
                item.Parts.Add(Primitive.Cylinder("fan stack " + (k + 1), new Vec3(x, 0, 1000 + h), "Z", 0.7 * cell, 0.3 * cell, "#7f97a8"));
            }
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = lx / 2, HalfY = cell / 2, ZBottom = 1000, ZTop = 1000 + h };
            item.Style = "coolingtower";
            return item;
        }

        /// <summary>A plate heat exchanger: the fixed frame plate, the plate pack, the pressure plate and the carrying bar to the support column.</summary>
        public static EquipmentItem PlateExchanger(double s)
        {
            var item = new EquipmentItem();
            double w = 900 * s, h = 1900 * s, pack = 1200 * s, z = 300 + h / 2;
            item.Parts.Add(Primitive.Box("frame plate", new Vec3(-pack / 2 - 100, 0, z), 200, w, h, ExchangerHead));
            item.Parts.Add(Primitive.Box("plate pack", new Vec3(0, 0, z), pack, 0.9 * w, 0.95 * h, Stainless, true));
            item.Parts.Add(Primitive.Box("pressure plate", new Vec3(pack / 2 + 75, 0, z), 150, w, h, ExchangerHead));
            item.Parts.Add(Primitive.Box("carrying bar", new Vec3(pack / 2 + 500, 0, 300 + h - 60), pack + 800, 120, 120, Skid));
            item.Parts.Add(Primitive.Box("support column", new Vec3(pack + 400, 0, (300 + h) / 2), 150, 200, 300 + h, Skid));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = pack / 2 + 200, HalfY = w / 2, ZBottom = 300, ZTop = 300 + h };
            item.FootprintX = pack + 500;
            return item;
        }

        /// <summary>
        /// A vertical heating body with its vapour separator beside it on the +X side (an evaporator
        /// effect), joined by the vapour duct.
        /// </summary>
        public static EquipmentItem Evaporator(double d, double tubes)
        {
            var item = new EquipmentItem();
            const double skirt = 2000;
            item.Parts.Add(Primitive.Cylinder("skirt", new Vec3(0, 0, 0), "Z", d, skirt, Skirt));
            item.Parts.Add(Primitive.Cylinder("shell", new Vec3(0, 0, skirt), "Z", d, tubes, ExchangerShell));
            item.Parts.Add(Head("top head", new Vec3(0, 0, skirt + tubes), d, 0.5, Vec3.PlusZ, ExchangerHead));
            var ds = 1.4 * d;
            var x = d / 2 + 1000 + ds / 2;
            var hs = 2 * ds;
            item.Parts.Add(Primitive.Cylinder("separator skirt", new Vec3(x, 0, 0), "Z", ds, skirt, Skirt));
            item.Parts.Add(Primitive.Cylinder("separator shell", new Vec3(x, 0, skirt), "Z", ds, hs, Steel, true));
            item.Parts.Add(Head("separator top head", new Vec3(x, 0, skirt + hs), ds, 0.5, Vec3.PlusZ, Steel));
            item.Parts.Add(Primitive.Cylinder("vapour duct", new Vec3(0, 0, skirt + 0.5 * d), "X", 0.4 * d, x, Steel, true));
            item.Envelope = new Envelope { Kind = EnvelopeKind.VerticalCylinder, HalfX = d / 2, HalfY = d / 2, ZBottom = skirt, ZTop = skirt + tubes + d / 4, HeadedTop = true, HeadDepth = d / 4 };
            item.FootprintX = x + ds / 2;
            item.FootprintOffsetX = 0;
            return item;
        }

        /// <summary>A refrigeration or chiller package on its skid: condenser and evaporator shells one over the other, the compressor and the panel.</summary>
        public static EquipmentItem ChillerPackage(double s)
        {
            var item = new EquipmentItem();
            double l = 4000 * s, w = 1800 * s, skid = 250, ds = 600 * s;
            item.Parts.Add(Primitive.Box("skid", new Vec3(0, 0, skid / 2), l, w, skid, Skid));
            item.Parts.Add(Primitive.Cylinder("evaporator", new Vec3(-0.4 * l, -0.2 * w, skid + ds / 2 + 100), "X", ds, 0.8 * l, ExchangerShell));
            item.Parts.Add(Primitive.Cylinder("condenser", new Vec3(-0.4 * l, -0.2 * w, skid + 1.5 * ds + 250), "X", ds, 0.8 * l, ExchangerShell));
            item.Parts.Add(Primitive.Box("compressor", new Vec3(0, 0.25 * w, skid + 0.4 * w), 0.4 * l, 0.4 * w, 0.8 * w, MachineCasing));
            item.Parts.Add(Primitive.Box("panel", new Vec3(0.42 * l, 0.3 * w, skid + 900), 0.12 * l, 0.35 * w, 1800, "#c8ccd0"));
            var top = skid + 2 * ds + 250;
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = l / 2, HalfY = w / 2, ZBottom = skid, ZTop = Math.Max(top, skid + 0.8 * w) };
            return item;
        }

        /// <summary>A packaged engine (a CHP gas engine, a generator set): the enclosure, the radiator on top and the exhaust stack.</summary>
        public static EquipmentItem Genset(double s)
        {
            var item = new EquipmentItem();
            double l = 9000 * s, w = 2600 * s, h = 2900 * s;
            item.Parts.Add(Primitive.Box("slab", new Vec3(0, 0, 100), l + 600, w + 600, 200, Concrete));
            item.Parts.Add(Primitive.Box("enclosure", new Vec3(0, 0, 200 + h / 2), l, w, h, "#3f6b4f"));
            item.Parts.Add(Primitive.Box("radiator", new Vec3(0.3 * l, 0, 200 + h + 400 * s), 0.3 * l, 0.9 * w, 800 * s, Skid));
            item.Parts.Add(Primitive.Cylinder("exhaust stack", new Vec3(-0.35 * l, 0, 200 + h), "Z", 400 * s, 4000 * s, Steel, true));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = l / 2, HalfY = w / 2, ZBottom = 200, ZTop = 200 + h };
            return item;
        }

        /// <summary>A packaged fire-tube boiler: the horizontal shell on its saddles, the burner on the -X end and the stack at +X.</summary>
        public static EquipmentItem PackagedBoiler(double d)
        {
            var item = HorizontalVessel(d, 3 * d, 600, "#b0463c", 0);
            var zc = 600 + d / 2;
            item.Parts.Add(Primitive.Box("burner", new Vec3(-1.5 * d - 700, 0, zc), 1000, 0.6 * d, 0.6 * d, Motor));
            item.Parts.Add(Primitive.Cylinder("stack", new Vec3(1.2 * d, 0, 600 + d), "Z", Math.Max(300, 0.3 * d), Math.Max(6000, 3 * d), Steel, true));
            item.Style = "fired";
            return item;
        }

        /// <summary>A flare: a ground (enclosed) flare when <paramref name="enclosed"/>, else an elevated stack with its tip.</summary>
        public static EquipmentItem Flare(double d, double h, bool enclosed)
        {
            var item = new EquipmentItem();
            if (enclosed)
            {
                item.Parts.Add(Primitive.Box("base", new Vec3(0, 0, 150), d + 1000, d + 1000, 300, Concrete));
                item.Parts.Add(Primitive.Cylinder("combustion chamber", new Vec3(0, 0, 300), "Z", d, h, Steel, true));
                item.Parts.Add(Primitive.Cylinder("top", new Vec3(0, 0, 300 + h), "Z", 1.05 * d, 300, Refractory));
            }
            else
            {
                item.Parts.Add(Primitive.Cylinder("stack", new Vec3(0, 0, 0), "Z", d, h, Steel, true));
                item.Parts.Add(Primitive.Cylinder("tip", new Vec3(0, 0, h), "Z", 1.6 * d, 1500, Refractory));
            }
            item.Envelope = new Envelope { Kind = EnvelopeKind.VerticalCylinder, HalfX = d / 2, HalfY = d / 2, ZBottom = 300, ZTop = 300 + h };
            item.Style = "flare";
            return item;
        }

        /// <summary>A double-membrane gas holder: a low concrete ring and the dome over it.</summary>
        public static EquipmentItem GasHolder(double d)
        {
            var item = new EquipmentItem();
            item.Parts.Add(Primitive.Cylinder("ring", new Vec3(0, 0, 0), "Z", d * 1.04, 600, Concrete));
            item.Parts.Add(new Primitive { Kind = PrimitiveKind.Head, Name = "dome", Point = new Vec3(0, 0, 600), AxisVector = Vec3.PlusZ, Diameter = d, Depth = 0.6 * d, Color = White });
            item.Envelope = new Envelope { Kind = EnvelopeKind.VerticalCylinder, HalfX = d / 2, HalfY = d / 2, ZBottom = 600, ZTop = 600 + 0.6 * d };
            return item;
        }

        /// <summary>
        /// A rack of membrane pressure vessels: horizontal tubes along X in a grid of columns (Y) and
        /// levels (Z), on a steel frame.
        /// </summary>
        public static EquipmentItem MembraneRack(int vessels, double tube, double length)
        {
            var item = new EquipmentItem();
            var levels = Math.Min(8, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(vessels / 2.0))));
            var columns = (int)Math.Ceiling(vessels / (double)levels);
            var pitch = tube + 150;
            var w = columns * pitch + 400;
            var h = levels * pitch + 600;
            foreach (var x in new[] { -1, 1 })
                foreach (var y in new[] { -1, 1 })
                    item.Parts.Add(Primitive.Box("post " + (x < 0 ? "A" : "B") + (y < 0 ? "1" : "2"), new Vec3(x * (length / 2 - 300), y * (w / 2 - 50), h / 2), 100, 100, h, Skid));
            var n = 0;
            for (var j = 0; j < levels && n < vessels; j++)
                for (var i = 0; i < columns && n < vessels; i++, n++)
                {
                    var y = -w / 2 + 200 + (i + 0.5) * pitch;
                    var z = 500 + (j + 0.5) * pitch;
                    item.Parts.Add(Primitive.Cylinder("pressure vessel " + (n + 1), new Vec3(-length / 2, y, z), "X", tube, length, n == 0 ? Membrane : White));
                }
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = length / 2, HalfY = w / 2, ZBottom = 0, ZTop = h };
            return item;
        }

        /// <summary>
        /// Cell stacks in filter-press form (an electrolyzer, a fuel cell): each stack between two end
        /// plates along X, the stacks side by side along Y on a common skid, with a gas separator.
        /// </summary>
        public static EquipmentItem CellStacks(int stacks, double stackLength, double s)
        {
            var item = new EquipmentItem();
            double w = 1200 * s, h = 1600 * s, pitch = w + 1200, skid = 300;
            var ly = stacks * pitch;
            var lx = stackLength + 2400;
            item.Parts.Add(Primitive.Box("skid", new Vec3(0, 0, skid / 2), lx, ly, skid, Skid));
            for (var k = 0; k < stacks; k++)
            {
                var y = -ly / 2 + (k + 0.5) * pitch;
                var z = skid + 300 + h / 2;
                item.Parts.Add(Primitive.Box("stack " + (k + 1), new Vec3(0, y, z), stackLength, w, h, CellBody));
                item.Parts.Add(Primitive.Box("stack " + (k + 1) + " end plate A", new Vec3(-stackLength / 2 - 100, y, z), 200, 1.1 * w, 1.1 * h, Motor));
                item.Parts.Add(Primitive.Box("stack " + (k + 1) + " end plate B", new Vec3(stackLength / 2 + 100, y, z), 200, 1.1 * w, 1.1 * h, Motor));
            }
            var ds = Math.Max(600, 0.5 * h);
            item.Parts.Add(Primitive.Cylinder("gas separator", new Vec3(lx / 2 - ds / 2 - 200, -ly / 2 + ds / 2 + 200, skid), "Z", ds, 2.5 * ds, Stainless, true));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = lx / 2, HalfY = ly / 2, ZBottom = skid, ZTop = skid + 300 + 1.1 * h };
            return item;
        }

        /// <summary>A wind turbine facing -Y: the tower, the nacelle, the hub and three blades in the X-Z plane.</summary>
        public static EquipmentItem WindTurbine(double rotor)
        {
            var item = new EquipmentItem();
            var r = rotor / 2;
            var hub = Math.Max(r + 15000, 0.8 * rotor);
            var tower = Clamp(rotor / 25, 2000, 6000);
            item.Parts.Add(Primitive.Cylinder("foundation", new Vec3(0, 0, 0), "Z", 3 * tower, 500, Concrete));
            item.Parts.Add(Primitive.Cylinder("tower", new Vec3(0, 0, 500), "Z", tower, hub - 500, White));
            var nl = Math.Max(4000, 0.12 * rotor);
            item.Parts.Add(Primitive.Box("nacelle", new Vec3(0, nl / 2 - 0.15 * nl, hub + 0.3 * tower), 0.4 * nl, nl, 0.4 * nl, White));
            var hy = -0.15 * nl - 0.1 * nl;
            item.Parts.Add(Primitive.Sphere("hub", new Vec3(0, hy, hub + 0.3 * tower), Math.Max(1500, 0.05 * rotor), White));
            for (var k = 0; k < 3; k++)
            {
                var a = (90 + 120 * k) * Math.PI / 180;
                var blade = new Primitive { Kind = PrimitiveKind.Cylinder, Name = "blade " + (k + 1), Point = new Vec3(0, hy, hub + 0.3 * tower), AxisVector = new Vec3(Math.Cos(a), 0, Math.Sin(a)), Diameter = Math.Max(600, 0.03 * rotor), Height = r, Color = White, NoClash = true };
                item.Parts.Add(blade);
            }
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = tower, HalfY = tower, ZBottom = 500, ZTop = 3000 };
            item.FootprintX = r;
            item.FootprintY = Math.Max(1.5 * tower, nl);
            return item;
        }

        /// <summary>A ground-mounted solar array: rows of panels along X on posts, as many rows as the area needs.</summary>
        public static EquipmentItem SolarArray(double area)
        {
            var item = new EquipmentItem();
            const double rowWidth = 2000, pitch = 4500, z = 1200;
            var side = Math.Sqrt(Math.Max(area, 10) * 1e6 * pitch / rowWidth);
            var rows = Math.Max(1, Math.Min(30, (int)Math.Ceiling(side / pitch)));
            var length = Clamp(area * 1e6 / (rows * rowWidth), 2000, 400000);
            var ly = rows * pitch;
            for (var k = 0; k < rows; k++)
            {
                var y = -ly / 2 + (k + 0.5) * pitch;
                item.Parts.Add(Primitive.Box("panel row " + (k + 1), new Vec3(0, y, z + 50), length, rowWidth, 100, SolarCell));
                item.Parts.Add(Primitive.Box("row " + (k + 1) + " post A", new Vec3(-length / 2 + 300, y, z / 2), 120, 120, z, Steel));
                item.Parts.Add(Primitive.Box("row " + (k + 1) + " post B", new Vec3(length / 2 - 300, y, z / 2), 120, 120, z, Steel));
            }
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = length / 2, HalfY = ly / 2, ZBottom = 0, ZTop = z + 100 };
            return item;
        }

        /// <summary>A hydraulic turbine set: the spiral casing at grade, the generator over it and the draft tube outlet.</summary>
        public static EquipmentItem HydroTurbine(double s)
        {
            var item = new EquipmentItem();
            var R = 2000 * s;
            item.Parts.Add(Primitive.Box("foundation", new Vec3(0, 0, 400), 3 * R + 2000, 3 * R + 2000, 800, Concrete));
            item.Parts.Add(Primitive.Torus("spiral casing", new Vec3(0, 0, 800 + 0.5 * R), R, 0.45 * R, MachineCasing));
            item.Parts[item.Parts.Count - 1].NoClash = false;
            item.Parts.Add(Primitive.Cylinder("generator", new Vec3(0, 0, 800 + R), "Z", 1.5 * R, 1.2 * R, Motor));
            item.Parts.Add(Primitive.Cylinder("draft tube", new Vec3(0, 0, 800 + 0.2 * R), "X", 0.8 * R, 2 * R, MachineCasing));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = 1.5 * R, HalfY = 1.5 * R, ZBottom = 800, ZTop = 800 + 2.2 * R };
            return item;
        }

        /// <summary>A rotary drum filter or drum washer: the vat, the drum turning in it and its drive.</summary>
        public static EquipmentItem DrumFilter(double d, double length)
        {
            var item = new EquipmentItem();
            var zc = 1500 + d / 2;
            item.Parts.Add(Primitive.Box("vat", new Vec3(0, 0, (zc + 200) / 2), length + 600, d + 600, zc + 200, Steel, true));
            item.Parts.Add(Primitive.Cylinder("drum", new Vec3(-length / 2, 0, zc), "X", d, length, "#6c7a89"));
            item.Parts.Add(Primitive.Box("drive", new Vec3(length / 2 + 800, 0, zc), 1000, 800, 800, Motor));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = length / 2 + 300, HalfY = d / 2 + 300, ZBottom = 0, ZTop = zc + d / 2 };
            item.FootprintX = length / 2 + 1300;
            return item;
        }

        /// <summary>A decanter or disc stack centrifuge on its skid: the bowl along X under its cover and the motor.</summary>
        public static EquipmentItem Centrifuge(double s)
        {
            var item = new EquipmentItem();
            double l = 3500 * s, skid = 400, d = 700 * s;
            item.Parts.Add(Primitive.Box("frame", new Vec3(0, 0, skid / 2), l, 1.6 * d, skid, Skid));
            var zc = skid + 0.7 * d;
            item.Parts.Add(Primitive.Cylinder("bowl", new Vec3(-0.45 * l, 0, zc), "X", d, 0.7 * l, Stainless, true));
            item.Parts.Add(Primitive.Box("cover", new Vec3(-0.1 * l, 0, zc + 0.25 * d), 0.72 * l, 1.25 * d, 0.6 * d, "#c8ccd0"));
            item.Parts.Add(Primitive.Cylinder("motor", new Vec3(0.3 * l, 0, zc), "X", 0.7 * d, 0.2 * l, Motor));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = l / 2, HalfY = 0.8 * d, ZBottom = skid, ZTop = zc + 0.55 * d };
            return item;
        }

        /// <summary>A freeze dryer: the product chamber with its door on the -X face, the condenser vessel behind it and the skid.</summary>
        public static EquipmentItem Lyophilizer(double s)
        {
            var item = new EquipmentItem();
            double c = 2200 * s;
            item.Parts.Add(Primitive.Box("skid", new Vec3(0.6 * c, 0, 150), 2.6 * c, 1.4 * c, 300, Skid));
            item.Parts.Add(Primitive.Box("chamber", new Vec3(0, 0, 300 + c / 2), c, c, c, Stainless, true));
            item.Parts.Add(Primitive.Cylinder("door", new Vec3(-c / 2 - 150, 0, 300 + c / 2), "X", 0.8 * c, 150, Stainless, true));
            item.Parts.Add(Primitive.Cylinder("condenser", new Vec3(c / 2 + 200, 0, 300 + c / 2), "X", 0.7 * c, 1.1 * c, Stainless, true));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = c / 2, HalfY = c / 2, ZBottom = 300, ZTop = 300 + c };
            item.FootprintX = 2 * c;
            return item;
        }

        /// <summary>A steam ejector at pipe level: the motive nozzle, the suction chamber and the diffuser along X.</summary>
        public static EquipmentItem Ejector(double d)
        {
            var item = new EquipmentItem();
            const double z = 1500;
            item.Parts.Add(Primitive.Cylinder("motive nozzle", new Vec3(-3 * d, 0, z), "X", 0.4 * d, d, Steel, true));
            item.Parts.Add(Primitive.Cylinder("suction chamber", new Vec3(-2 * d, 0, z), "X", 1.2 * d, 1.5 * d, Steel, true));
            item.Parts.Add(Primitive.Cylinder("suction inlet", new Vec3(-1.25 * d, 0, z), "Z", 0.7 * d, d, Steel, true));
            item.Parts.Add(Primitive.Cylinder("diffuser", new Vec3(-0.5 * d, 0, z), "X", 0.8 * d, 3.5 * d, Steel, true));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = 3 * d, HalfY = 0.6 * d, ZBottom = z - 0.6 * d, ZTop = z + 0.6 * d };
            return item;
        }

        /// <summary>A field transmitter or sensor: a 2" stand with the instrument head on top.</summary>
        public static EquipmentItem FieldInstrument()
        {
            var item = new EquipmentItem();
            item.Parts.Add(Primitive.Box("base plate", new Vec3(0, 0, 10), 300, 300, 20, Skid));
            item.Parts.Add(Primitive.Cylinder("stand", new Vec3(0, 0, 20), "Z", 60, 1200, Steel, true));
            item.Parts.Add(Primitive.Box("head", new Vec3(0, 0, 1320), 200, 160, 200, "#4a6fa5"));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = 150, HalfY = 150, ZBottom = 1200, ZTop = 1420 };
            return item;
        }

        /// <summary>An analyser shelter: a small walk-in house with its roof.</summary>
        public static EquipmentItem AnalyzerShelter()
        {
            var item = new EquipmentItem();
            item.Parts.Add(Primitive.Box("slab", new Vec3(0, 0, 75), 3000, 2600, 150, Concrete));
            item.Parts.Add(Primitive.Box("shelter", new Vec3(0, 0, 150 + 1300), 2500, 2000, 2600, Shelter));
            item.Parts.Add(Primitive.Box("roof", new Vec3(0, 0, 150 + 2650), 2900, 2400, 100, Skid));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = 1250, HalfY = 1000, ZBottom = 150, ZTop = 2750 };
            return item;
        }

        /// <summary>A skid-mounted package for a unit that doesn't say what it is: a vertical vessel, a pump and a panel on a skid.</summary>
        public static EquipmentItem PackageUnit(double s)
        {
            var item = new EquipmentItem();
            double l = 4000 * s, w = 2400 * s, skid = 250, d = 1000 * s;
            item.Parts.Add(Primitive.Box("skid", new Vec3(0, 0, skid / 2), l, w, skid, Skid));
            item.Parts.Add(Primitive.Cylinder("vessel", new Vec3(-0.2 * l, 0, skid), "Z", d, 2.2 * d, Steel, true));
            item.Parts.Add(Head("vessel top head", new Vec3(-0.2 * l, 0, skid + 2.2 * d), d, 0.5, Vec3.PlusZ, Steel));
            item.Parts.Add(Primitive.Cylinder("pump", new Vec3(0.15 * l, -0.2 * w, skid + 250 * s), "X", 400 * s, 900 * s, PumpCasing));
            item.Parts.Add(Primitive.Box("panel", new Vec3(0.4 * l, 0.3 * w, skid + 900), 0.15 * l, 0.25 * w, 1800, "#c8ccd0"));
            item.Envelope = new Envelope { Kind = EnvelopeKind.Box, HalfX = l / 2, HalfY = w / 2, ZBottom = skid, ZTop = skid + 2.2 * d + d / 4 };
            return item;
        }

        /// <summary>
        /// Adds the solids and lines of another item to <paramref name="host"/>, moved by an offset and
        /// named "unit (label) ...", and widens the host's footprint to cover them. The host keeps its
        /// envelope, so the lines of the flowsheet still connect to it.
        /// </summary>
        public static void Attach(EquipmentItem host, EquipmentItem other, Vec3 offset, string label)
        {
            foreach (var p in other.Parts)
            {
                var q = p.Moved(offset);
                q.Name = "unit " + label + " " + p.Name;
                host.Parts.Add(q);
            }
            foreach (var r in other.InternalPipes)
            {
                var path = new List<Vec3>();
                foreach (var v in r.Path) path.Add(v + offset);
                r.Path = path;
                host.InternalPipes.Add(r);
            }
            var env = other.Envelope;
            var fx = Math.Max(other.FootprintX, env.HalfX);
            var fy = Math.Max(other.FootprintY, env.HalfY);
            host.FootprintX = Math.Max(Math.Max(host.FootprintX, host.Envelope.HalfX), Math.Abs(offset.X) + fx);
            host.FootprintY = Math.Max(Math.Max(host.FootprintY, host.Envelope.HalfY), Math.Abs(offset.Y) + fy);
        }

        static double Clamp(double x, double a, double b) => x < a ? a : (x > b ? b : x);
    }
}
