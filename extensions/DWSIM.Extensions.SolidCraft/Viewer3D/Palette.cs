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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using ObjectType = DWSIM.Interfaces.Enums.GraphicObjects.ObjectType;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// The objects the DWSIM 3D window can add, by group: the built-in unit operations, which have
    /// a body in the plant model, and the logical blocks, which float as badges. Streams come from
    /// connecting nozzles; the unit operations of extensions join the catalog at run time (see
    /// <see cref="FlowsheetLink"/>); gauges and annotations stay in the 2D drawing.
    /// </summary>
    public static class Palette
    {
        public static readonly (string Group, string Name, ObjectType Type)[] Entries =
        {
            ("Pressure changers", "Pump", ObjectType.Pump),
            ("Pressure changers", "Compressor", ObjectType.Compressor),
            ("Pressure changers", "Expander (Turbine)", ObjectType.Expander),
            ("Pressure changers", "Valve", ObjectType.Valve),
            ("Pressure changers", "Orifice Plate", ObjectType.OrificePlate),
            ("Exchangers", "Heater", ObjectType.Heater),
            ("Exchangers", "Cooler", ObjectType.Cooler),
            ("Exchangers", "Heat Exchanger", ObjectType.HeatExchanger),
            ("Separators", "Gas-Liquid Separator", ObjectType.Vessel),
            ("Separators", "Tank", ObjectType.Tank),
            ("Separators", "Filter", ObjectType.Filter),
            ("Separators", "Compound Separator", ObjectType.ComponentSeparator),
            ("Mixers and splitters", "Stream Mixer", ObjectType.NodeIn),
            ("Mixers and splitters", "Stream Splitter", ObjectType.NodeOut),
            ("Columns", "Distillation Column", ObjectType.DistillationColumn),
            ("Columns", "Absorption Column", ObjectType.AbsorptionColumn),
            ("Columns", "Refluxed Absorber", ObjectType.RefluxedAbsorber),
            ("Columns", "Reboiled Absorber", ObjectType.ReboiledAbsorber),
            ("Columns", "Shortcut Column", ObjectType.ShortcutColumn),
            ("Reactors", "Conversion Reactor", ObjectType.RCT_Conversion),
            ("Reactors", "Equilibrium Reactor", ObjectType.RCT_Equilibrium),
            ("Reactors", "Gibbs Reactor", ObjectType.RCT_Gibbs),
            ("Reactors", "CSTR", ObjectType.RCT_CSTR),
            ("Reactors", "PFR", ObjectType.RCT_PFR),
            ("Lines", "Pipe Segment", ObjectType.Pipe),
            ("Logical blocks", "Adjust", ObjectType.OT_Adjust),
            ("Logical blocks", "Specification", ObjectType.OT_Spec),
            ("Logical blocks", "Recycle", ObjectType.OT_Recycle),
            ("Logical blocks", "Energy Recycle", ObjectType.OT_EnergyRecycle),
            ("Logical blocks", "PID Controller", ObjectType.Controller_PID),
        };

        /// <summary>The side of the square the palette icons are sent at, in pixels.</summary>
        public const int IconSize = 48;

        // the classes of DWSIM.UnitOperations behind the entries, for their icons and descriptions
        static readonly Dictionary<ObjectType, string> Classes = new Dictionary<ObjectType, string>
        {
            { ObjectType.Pump, "Pump" }, { ObjectType.Compressor, "Compressor" }, { ObjectType.Expander, "Expander" },
            { ObjectType.Valve, "Valve" }, { ObjectType.OrificePlate, "OrificePlate" }, { ObjectType.Heater, "Heater" },
            { ObjectType.Cooler, "Cooler" }, { ObjectType.HeatExchanger, "HeatExchanger" }, { ObjectType.Vessel, "Vessel" },
            { ObjectType.Tank, "Tank" }, { ObjectType.Filter, "Filter" }, { ObjectType.ComponentSeparator, "ComponentSeparator" },
            { ObjectType.NodeIn, "Mixer" }, { ObjectType.NodeOut, "Splitter" },
            { ObjectType.DistillationColumn, "DistillationColumn" }, { ObjectType.AbsorptionColumn, "AbsorptionColumn" },
            // the refluxed and reboiled absorbers do not have a class of their own: the absorber's icon
            { ObjectType.RefluxedAbsorber, "AbsorptionColumn" }, { ObjectType.ReboiledAbsorber, "AbsorptionColumn" },
            { ObjectType.ShortcutColumn, "ShortcutColumn" }, { ObjectType.RCT_Conversion, "Reactor_Conversion" },
            { ObjectType.RCT_Equilibrium, "Reactor_Equilibrium" }, { ObjectType.RCT_Gibbs, "Reactor_Gibbs" },
            { ObjectType.RCT_CSTR, "Reactor_CSTR" }, { ObjectType.RCT_PFR, "Reactor_PFR" }, { ObjectType.Pipe, "Pipe" },
            { ObjectType.OT_Adjust, "Adjust" }, { ObjectType.OT_Spec, "Spec" }, { ObjectType.OT_Recycle, "Recycle" },
            { ObjectType.OT_EnergyRecycle, "EnergyRecycle" }, { ObjectType.Controller_PID, "PIDController" },
        };

        // icon and description by entry, made once: the icons are decoded and scaled down
        static readonly ConcurrentDictionary<string, Tuple<string, string>> looks = new ConcurrentDictionary<string, Tuple<string, string>>();

        /// <summary>The catalog as the window gets it in the welcome message, the buildings of the site last.</summary>
        public static JArray ToJson()
        {
            var list = new JArray(Entries.Select(e =>
            {
                var entry = new JObject
                {
                    ["group"] = e.Group,
                    ["name"] = e.Name,
                    ["objectType"] = e.Type.ToString()
                };
                AddLook(entry, LookOf(e.Type));
                return entry;
            }));
            var room = SiteCatalog.Find("controlroom");
            list.Add(new JObject { ["group"] = "Site", ["name"] = room.Name, ["objectType"] = SiteLayout.Prefix + room.Kind });
            return list;
        }

        /// <summary>
        /// The group of the window's palette for a unit operation of an extension, from the class the 2D
        /// palette files it under: the classes of the built-in groups join them, the others get a group
        /// of their own, and an extension without a class goes to "Other".
        /// </summary>
        public static string GroupOf(DWSIM.Interfaces.Enums.SimulationObjectClass? cls)
        {
            switch (cls)
            {
                case DWSIM.Interfaces.Enums.SimulationObjectClass.PressureChangers: return "Pressure changers";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Exchangers: return "Exchangers";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Separators: return "Separators";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.MixersSplitters: return "Mixers and splitters";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Columns: return "Columns";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Reactors: return "Reactors";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Streams: return "Lines";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Logical:
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Indicators:
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Controllers:
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Switches:
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Inputs: return "Logical blocks";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Solids: return "Solids";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.CleanPowerSources:
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Electrolyzers: return "Clean energy";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Refinery: return "Refining";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Bio: return "Biochemical";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.Premium: return "Premium";
                case DWSIM.Interfaces.Enums.SimulationObjectClass.CAPEOPEN:
                case DWSIM.Interfaces.Enums.SimulationObjectClass.UserModels: return "User models";
                default: return "Other";
            }
        }

        /// <summary>Puts an icon ("icon", a base64 PNG) and a description ("tip") on a palette entry, when there are.</summary>
        public static void AddLook(JObject entry, Tuple<string, string> look)
        {
            if (look == null) return;
            if (!string.IsNullOrEmpty(look.Item1)) entry["icon"] = look.Item1;
            if (!string.IsNullOrWhiteSpace(look.Item2)) entry["tip"] = look.Item2;
        }

        /// <summary>The icon and description of a built-in unit operation, as the 2D palette shows them; null when it has none.</summary>
        public static Tuple<string, string> LookOf(ObjectType type)
        {
            string name;
            if (!Classes.TryGetValue(type, out name)) return null;
            return looks.GetOrAdd("type:" + type, _ =>
            {
                try
                {
                    var t = UnitOperationTypes.Value.FirstOrDefault(x => x.Name == name);
                    if (t == null) return null;
                    var look = Look((ISimulationObject)Activator.CreateInstance(t));
                    // the absorber's description would not describe them
                    var borrowed = type == ObjectType.RefluxedAbsorber || type == ObjectType.ReboiledAbsorber;
                    return borrowed ? Tuple.Create(look.Item1, (string)null) : look;
                }
                catch (Exception) { return null; }
            });
        }

        /// <summary>The icon and description of the unit operation of an extension, known by its key.</summary>
        public static Tuple<string, string> LookOf(string key, ISimulationObject template) =>
            template == null ? null : looks.GetOrAdd("ext:" + key, _ => Look(template));

        static Tuple<string, string> Look(ISimulationObject obj)
        {
            string icon = null, tip = null;
            try { icon = Small(obj.GetIconBitmapBytes()); } catch (Exception) { }
            try { tip = obj.GetDisplayDescription(); } catch (Exception) { }
            return Tuple.Create(icon, tip);
        }

        static readonly Lazy<Type[]> UnitOperationTypes = new Lazy<Type[]>(() =>
        {
            Type[] types;
            try { types = typeof(UnitOperations.UnitOperations.Vessel).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            return types.Where(t => !t.IsAbstract && typeof(ISimulationObject).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null).ToArray();
        });

        /// <summary>An icon scaled to fit <see cref="IconSize"/> square, keeping its shape, as a base64 PNG.</summary>
        static string Small(byte[] png)
        {
            if (png == null || png.Length == 0) return null;
            using (var src = SKBitmap.Decode(png))
            {
                if (src == null || src.Width <= 0 || src.Height <= 0) return null;
                var info = new SKImageInfo(IconSize, IconSize, SKColorType.Rgba8888, SKAlphaType.Premul);
                using (var dst = new SKBitmap(info))
                using (var canvas = new SKCanvas(dst))
                using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
                {
                    canvas.Clear(SKColors.Transparent);
                    var s = Math.Min(IconSize / (float)src.Width, IconSize / (float)src.Height);
                    float w = src.Width * s, h = src.Height * s;
                    canvas.DrawBitmap(src, SKRect.Create((IconSize - w) / 2, (IconSize - h) / 2, w, h), paint);
                    canvas.Flush();
                    using (var image = SKImage.FromBitmap(dst))
                    using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                        return Convert.ToBase64String(data.ToArray());
                }
            }
        }
    }
}
