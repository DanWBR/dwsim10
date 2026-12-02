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
using ObjectType = DWSIM.Interfaces.Enums.GraphicObjects.ObjectType;

namespace DWSIM.Extensions.SolidCraft
{
    // The unit operations that have no drawing of their own in CreateItem: the Plus units, the
    // filters and solids separators, the polymerization reactor, scripts, spreadsheets and
    // CAPE-OPEN units. Each one belongs to a family of equipment (a tower, an agitated reactor, a
    // basin, a kiln, a membrane rack...), found from its class, from words in its name or, at
    // last, from its object class, and is drawn with the family's shape. The size comes from the
    // dimensions the unit publishes and, when it doesn't publish them, from its streams.
    public static partial class PlantModelBuilder
    {
        internal enum Family
        {
            Node, Instrument, Analyzer, Header, Orifice, Ejector,
            Tower, TowerCondenser, Absorber, TwinColumns, PrillTower, SmallColumn,
            Vessel, ReactorVessel, AgitatedReactor, Fermenter, TallVessel, TrayDryer, VesselTrain, TwinBeds,
            FixedBed, Reformer, Fcc, CokeDrums, Claus, HorizontalReactor, Riser, Crystallizer,
            Basin, Channel, Pond, Clarifier, ClarifierTrain, TricklingFilter, Digester, Uasb, StorageTank, GasHolder, Dosing,
            Kiln, Dryer, PaddleDryer, Cyclone, PreheaterTower, GrateCooler, Extractor,
            FiredHeater, RecoveryBoiler, PackagedBoiler, Flare, Genset,
            ShellTube, VerticalExchanger, AirCooler, CoolingTower, PlateExchanger, ColdBox, Evaporator, EvaporatorTrain, Chiller,
            Membrane, Centrifuge, DrumFilter, Homogenizer, Lyophilizer,
            Wind, Solar, Hydro, CellStack, FuelCell,
            Package
        }

        /// <summary>The family of each unit operation class (the type name, without the namespace).</summary>
        static readonly Dictionary<string, Family> FamilyByClass = new Dictionary<string, Family>(StringComparer.Ordinal)
        {
            // columns
            ["DividedWallColumnUnitOperation"] = Family.Tower,
            ["QuasiSteadyColumn"] = Family.Tower,
            ["AmineRegenerator"] = Family.Tower,
            ["AmineContactor"] = Family.Absorber,
            ["CausticWashTowerUnitOperation"] = Family.Absorber,
            ["StrongAcidTowerUnitOperation"] = Family.Absorber,
            ["AmineUnitOperation"] = Family.TwinColumns,
            ["ShortcutCDUUnitOperation"] = Family.TowerCondenser,
            ["EssenceRecoveryUnitOperation"] = Family.TowerCondenser,
            ["UreaStripperUnitOperation"] = Family.VerticalExchanger,
            ["UnitOp_Chromatography"] = Family.SmallColumn,
            ["PrillTowerUnitOperation"] = Family.PrillTower,

            // heat transfer
            ["AdvancedHeatExchanger"] = Family.ShellTube,
            ["ExchangerLink"] = Family.ShellTube,
            ["FlowThroughExchanger"] = Family.ShellTube,
            ["AirCooler2"] = Family.AirCooler,
            ["FanBank"] = Family.AirCooler,
            ["BiogasBoilerUnitOperation"] = Family.PackagedBoiler,
            ["CalandriaEvaporatorUO"] = Family.Evaporator,
            ["FallingFilmEvaporator"] = Family.Evaporator,
            ["EvaporatorTrainUnitOperation"] = Family.EvaporatorTrain,
            ["LiquorEvaporatorUnitOperation"] = Family.EvaporatorTrain,
            ["TasteEvaporatorUnitOperation"] = Family.EvaporatorTrain,
            ["CoolingTowerUO"] = Family.CoolingTower,
            ["CyclonePreheaterUnitOperation"] = Family.PreheaterTower,
            ["FiredHeaterUnitOperation"] = Family.FiredHeater,
            ["GrateCoolerUnitOperation"] = Family.GrateCooler,
            ["MultiStreamHeatExchangerUO"] = Family.ColdBox,
            ["PlateHeatExchangerUO"] = Family.PlateExchanger,
            ["RefrigerationSystem"] = Family.Chiller,
            ["VaporCompressionChillerUnitOperation"] = Family.Chiller,

            // instruments and logical blocks
            ["Transmitter"] = Family.Instrument,
            ["WastewaterSensorUnitOperation"] = Family.Instrument,
            ["VaporPressureAnalyzer"] = Family.Analyzer,
            ["EffluentMonitorUnitOperation"] = Family.Analyzer,
            ["EthanolWaterIndicator"] = Family.Node,
            ["PipeSizingIndicator"] = Family.Node,
            ["Psychrometric"] = Family.Node,
            ["ActivatedSludgeDesignerUnitOperation"] = Family.Node,
            ["EnergyStreamSwitch"] = Family.Node,
            ["MaterialStreamMapper"] = Family.Node,
            ["MaterialStreamSwitch"] = Family.Node,
            ["ThermoPropertyEditor"] = Family.Node,
            ["EnergyMixer"] = Family.Node,
            ["EnergySplitter"] = Family.Node,
            ["InfluentCharacterizationUnitOperation"] = Family.Node,

            // mixing, storage and gas handling
            ["BiogasHolderUnitOperation"] = Family.GasHolder,
            ["EqualizationTankUnitOperation"] = Family.StorageTank,
            ["BlenderUnitOperation"] = Family.Header,
            ["BiogasFlareUnitOperation"] = Family.Flare,
            ["BiogasChpUnitOperation"] = Family.Genset,
            ["RestrictionOrifice"] = Family.Orifice,
            ["SteamEjector"] = Family.Ejector,

            // reactors
            ["AmmoniumNitrateNeutralizerUnitOperation"] = Family.AgitatedReactor,
            ["BayerCausticizerUnitOperation"] = Family.AgitatedReactor,
            ["NeutralizerUnitOperation"] = Family.AgitatedReactor,
            ["CausticizerUnitOperation"] = Family.AgitatedReactor,
            ["PrecipitationReactorUnitOperation"] = Family.AgitatedReactor,
            ["NeutralizationReactorUnitOperation"] = Family.AgitatedReactor,
            ["NeutralizationUnitOperation"] = Family.AgitatedReactor,
            ["PhosphoricAcidDigesterUnitOperation"] = Family.AgitatedReactor,
            ["StarchLiquefactionUnitOperation"] = Family.AgitatedReactor,
            ["OxalateRemovalUnitOperation"] = Family.AgitatedReactor,
            ["BleacherUnitOperation"] = Family.AgitatedReactor,
            ["DegummerUnitOperation"] = Family.AgitatedReactor,
            ["ChemicalDosingUnitOperation"] = Family.Dosing,
            ["AlcoholicFermenterUnitOperation"] = Family.Fermenter,
            ["Reactor_BioReactor"] = Family.Fermenter,
            ["SsfFermenterUnitOperation"] = Family.Fermenter,
            ["Reactor_ReaktoroGibbs"] = Family.ReactorVessel,
            ["Reactor_Pretreatment"] = Family.ReactorVessel,
            ["ConverterBedUnitOperation"] = Family.ReactorVessel,
            ["EthanolDehydrationReactorUnitOperation"] = Family.FixedBed,
            ["HDSUnitOperation"] = Family.FixedBed,
            ["HCRUnitOperation"] = Family.FixedBed,
            ["IsomerizationUnitOperation"] = Family.FixedBed,
            ["ReformerUnitOperation"] = Family.Reformer,
            ["FCCUnitOperation"] = Family.Fcc,
            ["CokerUnitOperation"] = Family.CokeDrums,
            ["ClausUnitOperation"] = Family.Claus,
            ["AlkylationUnitOperation"] = Family.HorizontalReactor,
            ["Reactor_CFBFastPyrolysis"] = Family.Riser,
            ["CalcinerUnitOperation"] = Family.Riser,
            ["HydrateCalcinerUnitOperation"] = Family.Riser,
            ["BleachingStageUnitOperation"] = Family.TallVessel,
            ["KraftDigesterUnitOperation"] = Family.TallVessel,
            ["UreaReactorUnitOperation"] = Family.TallVessel,
            ["DeodorizerUnitOperation"] = Family.TallVessel,
            ["BauxiteDigesterUnitOperation"] = Family.VesselTrain,
            ["PrecipitatorTrainUnitOperation"] = Family.VesselTrain,
            ["RecoveryBoilerUnitOperation"] = Family.RecoveryBoiler,
            ["RotaryKilnUnitOperation"] = Family.Kiln,
            ["LimeKilnUnitOperation"] = Family.Kiln,
            ["MembraneElectrolyzerUnitOperation"] = Family.CellStack,

            // wastewater
            ["ActivatedSludgeUnitOperation"] = Family.Basin,
            ["DeammonificationUnitOperation"] = Family.Basin,
            ["MembraneAeratedBiofilmReactorUnitOperation"] = Family.Basin,
            ["MovingBedBiofilmReactorUnitOperation"] = Family.Basin,
            ["SequencingBatchReactorUnitOperation"] = Family.Basin,
            ["OilWaterSeparatorUnitOperation"] = Family.Basin,
            ["FlotationUnitOperation"] = Family.Basin,
            ["TertiaryFilterUnitOperation"] = Family.Basin,
            ["ChlorineContactUnitOperation"] = Family.Channel,
            ["UvDisinfectionUnitOperation"] = Family.Channel,
            ["StabilizationPondUnitOperation"] = Family.Pond,
            ["PrimaryClarifierUnitOperation"] = Family.Clarifier,
            ["SecondaryClarifierUnitOperation"] = Family.Clarifier,
            ["SludgeThickenerUnitOperation"] = Family.Clarifier,
            ["MudSettlerUnitOperation"] = Family.Clarifier,
            ["MudWasherTrainUnitOperation"] = Family.ClarifierTrain,
            ["TricklingFilterUnitOperation"] = Family.TricklingFilter,
            ["Reactor_AnaerobicDigester"] = Family.Digester,
            ["SludgeDigesterUnitOperation"] = Family.Digester,
            ["UasbReactorUnitOperation"] = Family.Uasb,

            // separators and solids
            ["UnitOp_BiogasUpgrader"] = Family.TwinColumns,
            ["UnitOp_CellLysis"] = Family.Homogenizer,
            ["UnitOp_Centrifuge"] = Family.Centrifuge,
            ["PeelOilRecoveryUnitOperation"] = Family.Centrifuge,
            ["SludgeDewateringUnitOperation"] = Family.Centrifuge,
            ["ContactDryerUnitOperation"] = Family.PaddleDryer,
            ["CopperBedMercuryAdsorberUnitOperation"] = Family.Vessel,
            ["UnitOp_CrossflowUF"] = Family.Membrane,
            ["GasPermeationMembrane"] = Family.Membrane,
            ["ReverseOsmosisUnitOperation"] = Family.Membrane,
            ["UnitOp_Crystallizer"] = Family.Crystallizer,
            ["IonExchangeUnitOperation"] = Family.TwinBeds,
            ["MolecularSieveRigorous"] = Family.TwinBeds,
            ["MolecularSieve"] = Family.TwinBeds,
            ["ZeoliteAdsorberUnitOperation"] = Family.TwinBeds,
            ["LyophilizerUnitOperation"] = Family.Lyophilizer,
            ["PulpWasherUnitOperation"] = Family.DrumFilter,
            ["PhosphogypsumFilterUnitOperation"] = Family.DrumFilter,
            ["DdgDryerUnitOperation"] = Family.Dryer,
            ["DesolventizerToasterUnitOperation"] = Family.TrayDryer,
            ["DryerCoolerUnitOperation"] = Family.TrayDryer,
            ["PercolationExtractorUnitOperation"] = Family.Extractor,

            // power
            ["HydroelectricTurbine"] = Family.Hydro,
            ["PEMFC_Amphlett"] = Family.FuelCell,
            ["SolarPanel"] = Family.Solar,
            ["WaterElectrolyzer"] = Family.CellStack,
            ["WindTurbine"] = Family.Wind,

            // models with no equipment of their own; a pipe network draws itself and is a node while it is empty
            ["NeuralNetworkUnitOperation"] = Family.Package,
            ["PipeNetworkUnitOperation"] = Family.Node,
        };

        /// <summary>Words in the class or display name of a unit that isn't in the table, first match wins.</summary>
        static readonly (string Word, Family Family)[] FamilyByWord =
        {
            ("switch", Family.Node), ("mapper", Family.Node), ("editor", Family.Node), ("designer", Family.Node), ("indicator", Family.Node),
            ("recycle", Family.Node), ("controller", Family.Node), ("adjust", Family.Node), ("specification", Family.Node), ("energy", Family.Node),
            ("transmitter", Family.Instrument), ("sensor", Family.Instrument), ("analy", Family.Analyzer), ("monitor", Family.Analyzer),
            ("flare", Family.Flare), ("cooling tower", Family.CoolingTower), ("prill", Family.PrillTower),
            ("divided", Family.Tower), ("distill", Family.Tower), ("regenerat", Family.Tower), ("stripper", Family.TowerCondenser),
            ("absorber", Family.Absorber), ("scrubber", Family.Absorber), ("contactor", Family.Absorber), ("wash tower", Family.Absorber),
            ("column", Family.Tower), ("tower", Family.Absorber),
            ("kiln", Family.Kiln), ("calciner", Family.Riser), ("riser", Family.Riser), ("pyrolysis", Family.Riser),
            ("drum dryer", Family.Dryer), ("rotary", Family.Dryer), ("dryer", Family.PaddleDryer), ("toaster", Family.TrayDryer),
            ("evaporator", Family.Evaporator), ("chiller", Family.Chiller), ("refrigerat", Family.Chiller),
            ("plate", Family.PlateExchanger), ("multi-stream", Family.ColdBox), ("air cooler", Family.AirCooler), ("fan", Family.AirCooler),
            ("boiler", Family.PackagedBoiler), ("furnace", Family.FiredHeater), ("fired", Family.FiredHeater),
            ("exchanger", Family.ShellTube), ("heater", Family.ShellTube), ("cooler", Family.ShellTube), ("condenser", Family.ShellTube),
            ("clarifier", Family.Clarifier), ("thickener", Family.Clarifier), ("settler", Family.Clarifier), ("trickling", Family.TricklingFilter),
            ("digester", Family.Digester), ("uasb", Family.Uasb), ("pond", Family.Pond), ("lagoon", Family.Pond), ("basin", Family.Basin),
            ("sludge", Family.Basin), ("aerat", Family.Basin), ("disinfection", Family.Channel), ("contact tank", Family.Channel),
            ("membrane", Family.Membrane), ("osmosis", Family.Membrane), ("permeat", Family.Membrane), ("filtration", Family.Membrane),
            ("centrifuge", Family.Centrifuge), ("decanter", Family.Centrifuge), ("dewater", Family.Centrifuge),
            ("filter", Family.DrumFilter), ("washer", Family.DrumFilter), ("cyclone", Family.Cyclone),
            ("crystalli", Family.Crystallizer), ("adsorb", Family.TwinBeds), ("sieve", Family.TwinBeds), ("ion exchange", Family.TwinBeds),
            ("electroly", Family.CellStack), ("fuel cell", Family.FuelCell), ("wind", Family.Wind), ("solar", Family.Solar), ("hydro", Family.Hydro),
            ("engine", Family.Genset), ("chp", Family.Genset), ("ejector", Family.Ejector), ("orifice", Family.Orifice),
            ("holder", Family.GasHolder), ("tank", Family.StorageTank), ("dosing", Family.Dosing),
            ("fermenter", Family.Fermenter), ("bioreactor", Family.Fermenter), ("fcc", Family.Fcc), ("coker", Family.CokeDrums), ("claus", Family.Claus),
            ("reformer", Family.Reformer), ("hydrotreat", Family.FixedBed), ("cracker", Family.FixedBed), ("converter", Family.ReactorVessel),
            ("reactor", Family.AgitatedReactor), ("neutraliz", Family.AgitatedReactor), ("precipitat", Family.AgitatedReactor),
            ("mixer", Family.Header), ("splitter", Family.Header), ("blender", Family.Header),
            ("separator", Family.Vessel), ("extractor", Family.Extractor),
        };

        /// <summary>The family of a unit operation: by its class, by the words in its names, then by its object class.</summary>
        internal static Family FamilyOf(ISimulationObject obj, ObjectType type)
        {
            switch (type)
            {
                case ObjectType.ComponentSeparator: return Family.Vessel;
                case ObjectType.Filter: return Family.DrumFilter;
                case ObjectType.SolidSeparator: return Family.Cyclone;
                case ObjectType.RCT_Polymerization: return Family.AgitatedReactor;
                case ObjectType.OT_InformationCarrier: return Family.Node;
                case ObjectType.CustomUO:
                case ObjectType.ExcelUO:
                case ObjectType.FlowsheetUO:
                case ObjectType.CapeOpenUO:
                    return Family.Package;
            }

            if (FamilyByClass.TryGetValue(obj.GetType().Name, out var f)) return f;

            string display = "";
            try { display = obj.GetDisplayName() ?? ""; } catch { }
            var words = (SplitCamel(obj.GetType().Name) + " " + display).ToLowerInvariant();
            foreach (var w in FamilyByWord)
                if (words.Contains(w.Word)) return w.Family;

            SimulationObjectClass cls;
            try { cls = obj.ObjectClass; }
            catch { cls = SimulationObjectClass.Other; }
            switch (cls)
            {
                case SimulationObjectClass.Columns: return Family.Tower;
                case SimulationObjectClass.Reactors:
                case SimulationObjectClass.Bio:
                    return Family.AgitatedReactor;
                case SimulationObjectClass.Separators: return Family.Vessel;
                case SimulationObjectClass.Exchangers: return Family.ShellTube;
                case SimulationObjectClass.MixersSplitters: return Family.Header;
                case SimulationObjectClass.Solids: return Family.DrumFilter;
                case SimulationObjectClass.Refinery: return Family.FixedBed;
                case SimulationObjectClass.CleanPowerSources:
                case SimulationObjectClass.Electrolyzers:
                    return Family.CellStack;
                case SimulationObjectClass.Logical:
                case SimulationObjectClass.Indicators:
                case SimulationObjectClass.Controllers:
                case SimulationObjectClass.Switches:
                case SimulationObjectClass.Inputs:
                    return Family.Node;
                case SimulationObjectClass.PressureChangers: return Family.Package;
                default: return Family.Package;
            }
        }

        /// <summary>
        /// A logical block of an extension (a stream switch, an indicator, a property editor) that
        /// isn't on a material line: it has no equipment in the plant, and the 3D window shows it as a
        /// badge, as it does the logical blocks of DWSIM. One on a material line stays a node that the
        /// line passes through.
        /// </summary>
        internal static bool IsLogicalExtension(ISimulationObject obj)
        {
            var go = obj?.GraphicObject;
            if (go == null || go.ObjectType != ObjectType.External) return false;
            if (obj.GetType().GetMethod("BuildPlant3DModel", Type.EmptyTypes) != null) return false;
            if (FamilyOf(obj, go.ObjectType) != Family.Node) return false;
            try
            {
                if (InletStreams(obj).Any()) return false;
                for (var i = 0; i < go.OutputConnectors.Count; i++)
                    if (OutletStream(go, i) != null) return false;
            }
            catch { }
            return true;
        }

        static string SplitCamel(string s)
        {
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsUpper(s[i]) && char.IsLower(s[i - 1])) sb.Append(' ');
                sb.Append(s[i] == '_' ? ' ' : s[i]);
            }
            return sb.ToString();
        }

        /// <summary>What a unit publishes about its size (mm, m3, m2) and its streams carry (m3/s, kg/s, kW).</summary>
        sealed class Sizing
        {
            public double D, H, L, V, A, Power;
            public int Trays, Cells, Sections;
            public double Q, M, Duty;
        }

        static Sizing SizingOf(ISimulationObject obj)
        {
            var s = new Sizing
            {
                D = DimensionValue(obj, DimensionName.Diameter),
                H = DimensionValue(obj, DimensionName.Height),
                L = DimensionValue(obj, DimensionName.Length),
                V = DimensionValue(obj, DimensionName.Volume),
                A = DimensionValue(obj, DimensionName.Area),
                Power = Math.Abs(DimensionValue(obj, DimensionName.Power)),
                Trays = (int)Math.Round(DimensionValue(obj, DimensionName.NumberOfTrays)),
                Cells = (int)Math.Round(DimensionValue(obj, DimensionName.NumberOfCells)),
                Sections = (int)Math.Round(DimensionValue(obj, DimensionName.NumberOfSections)),
            };
            // diameters, heights and lengths come in m (the DWSIM unit) or mm
            if (s.D > 0 && s.D < 200) s.D *= 1000;
            if (s.H > 0 && s.H < 500) s.H *= 1000;
            if (s.L > 0 && s.L < 500) s.L *= 1000;
            try
            {
                foreach (var ms in InletStreams(obj))
                {
                    s.Q += Finite(ms.GetVolumetricFlow());
                    s.M += Finite(ms.GetMassFlow());
                }
            }
            catch { }
            s.Duty = AttachedDuty(obj);
            if (!(s.Duty > 0)) s.Duty = s.Power;
            return s;
        }

        /// <summary>The largest energy flow (kW) of the energy streams connected to a unit; zero without one.</summary>
        static double AttachedDuty(ISimulationObject obj)
        {
            var go = obj.GraphicObject;
            var fs = go?.Flowsheet;
            if (fs == null) return 0;
            double q = 0;
            void Take(IGraphicObject other)
            {
                if (other == null) return;
                if (fs.SimulationObjects.TryGetValue(other.Name, out var o) && o is IEnergyStream es)
                    q = Math.Max(q, Math.Abs(Finite(es.GetEnergyFlow())));
            }
            try
            {
                foreach (var cp in go.InputConnectors) if (cp.IsAttached) Take(cp.AttachedConnector?.AttachedFrom);
                foreach (var cp in go.OutputConnectors) if (cp.IsAttached) Take(cp.AttachedConnector?.AttachedTo);
                if (go.EnergyConnector != null && go.EnergyConnector.IsAttached) Take(go.EnergyConnector.AttachedConnector?.AttachedTo);
            }
            catch { }
            return q;
        }

        /// <summary>A whole number a unit keeps in one of the named properties (a number of effects, of stages), or zero.</summary>
        static int CountProperty(ISimulationObject obj, params string[] names)
        {
            foreach (var n in names)
            {
                try
                {
                    var p = obj.GetType().GetProperty(n);
                    if (p == null) continue;
                    var v = Convert.ToDouble(p.GetValue(obj), CultureInfo.InvariantCulture);
                    if (v >= 1 && v < 1000) return (int)Math.Round(v);
                }
                catch { }
            }
            return 0;
        }

        /// <summary>
        /// The volume of a unit (m3): the one it publishes, else the inlet flow over a residence time,
        /// within limits; says when it is estimated.
        /// </summary>
        static double VolumeOf(Sizing s, double seconds, double min, double max, out bool estimated)
        {
            estimated = !(s.V > 0);
            return Clamp(estimated ? s.Q * seconds : s.V, min, max);
        }

        /// <summary>A unit drawn with its family's shape.</summary>
        static EquipmentItem FromFamily(ISimulationObject obj, ObjectType type, string tag, List<string> warnings)
        {
            var family = FamilyOf(obj, type);
            var s = SizingOf(obj);
            var item = Shape(obj, family, s, tag, warnings);
            if (item.Parts.Count > 0 || family == Family.Node)
                item.Properties["Drawn as"] = Words(family.ToString());
            if (s.Sections > 1 && family != Family.Node && !item.Properties.ContainsKey("Number of units")) Train(item, Math.Min(s.Sections, 64), Options?.LayoutKind == PlantLayoutKind.Compact);
            return item;
        }

        static string Words(string name) => SplitCamel(name).ToLowerInvariant();

        static EquipmentItem Shape(ISimulationObject obj, Family family, Sizing s, string tag, List<string> warnings)
        {
            bool est;
            EquipmentItem item;
            switch (family)
            {
                case Family.Node:
                    return EquipmentTemplates.Node();
                case Family.Instrument:
                    return EquipmentTemplates.FieldInstrument();
                case Family.Analyzer:
                    return EquipmentTemplates.AnalyzerShelter();
                case Family.Header:
                    return EquipmentTemplates.Header();
                case Family.Orifice:
                    return EquipmentTemplates.InlineValve(true);
                case Family.Ejector:
                    return EquipmentTemplates.Ejector(Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 50)) * 1000, 100, 1000));

                case Family.Tower:
                case Family.TowerCondenser:
                case Family.Absorber:
                    return Tower(obj, s, family != Family.Absorber, family == Family.Tower, family == Family.Absorber ? 15 : 25, tag, warnings);

                case Family.TwinColumns:
                    {
                        item = Tower(obj, s, false, false, 15, tag, warnings);
                        var other = Tower(obj, s, true, true, 20, tag, null);
                        var d = item.Envelope.HalfX * 2;
                        EquipmentTemplates.Attach(item, other, new Vec3(d + 6000, 0, 0), "regenerator");
                        return item;
                    }

                case Family.PrillTower:
                    {
                        var tph = s.M * 3.6;
                        var d = Clamp(10000 * Math.Sqrt(Math.Max(tph, 1) / 40), 8000, 25000);
                        item = EquipmentTemplates.VerticalVessel(d, 50000, 8000, EquipmentTemplates.Concrete, 0);
                        foreach (var p in item.Parts) p.Metallic = false;
                        Describe(item, "Diameter (mm)", d, true);
                        return item;
                    }

                case Family.SmallColumn:
                    {
                        var d = s.D > 0 ? s.D : Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 0.001)) * 1000, 300, 2000);
                        var h = s.H > 0 ? s.H : Math.Max(600, 0.8 * d);
                        item = EquipmentTemplates.VerticalVessel(d, h, 700, EquipmentTemplates.Stainless, 0);
                        Describe(item, "Diameter (mm)", d, !(s.D > 0));
                        return item;
                    }

                case Family.Vessel:
                case Family.ReactorVessel:
                case Family.FixedBed:
                case Family.TallVessel:
                case Family.TrayDryer:
                    {
                        double tau, ratio, vmin, vmax;
                        string color;
                        switch (family)
                        {
                            case Family.Vessel: tau = 600; ratio = 3; vmin = 0.5; vmax = 300; color = EquipmentTemplates.Steel; break;
                            case Family.ReactorVessel: tau = 600; ratio = 3; vmin = 1; vmax = 800; color = EquipmentTemplates.Reactor; break;
                            case Family.FixedBed: tau = 1800; ratio = 4; vmin = 2; vmax = 600; color = EquipmentTemplates.Reactor; break;
                            case Family.TrayDryer: tau = 1800; ratio = 2.5; vmin = 5; vmax = 400; color = EquipmentTemplates.Stainless; break;
                            default: tau = 3600; ratio = 5; vmin = 5; vmax = 3000; color = EquipmentTemplates.Reactor; break;
                        }
                        var v = VolumeOf(s, tau, vmin, vmax, out est);
                        item = VerticalFromVolume(s, v, ratio, color, family == Family.TrayDryer);
                        Describe(item, "Volume (m3)", v, est);
                        return item;
                    }

                case Family.AgitatedReactor:
                case Family.Fermenter:
                case Family.Crystallizer:
                    {
                        var fermenter = family == Family.Fermenter;
                        var v = VolumeOf(s, fermenter ? 172800 : 1800, fermenter ? 5 : 1, fermenter ? 3000 : 600, out est);
                        var ratio = fermenter ? 2.0 : 1.5;
                        var d = s.D > 0 ? s.D : Math.Pow(4 * v / (ratio * Math.PI), 1.0 / 3) * 1000;
                        var h = s.H > 0 ? s.H : ratio * d;
                        item = EquipmentTemplates.AgitatedVessel(d, h, family == Family.Crystallizer || fermenter ? EquipmentTemplates.Stainless : EquipmentTemplates.Reactor);
                        Describe(item, "Volume (m3)", v, est);
                        return item;
                    }

                case Family.VesselTrain:
                    {
                        var n = Count(obj, 4, "NumberOfTanks", "NumberOfVessels", "NumberOfDigesters", "NumberOfPrecipitators", "NumberOfStages", "Stages", "NumberOfUnits");
                        var v = VolumeOf(s, 3600, 5, 4000, out est) / n;
                        item = VerticalFromVolume(s, Math.Max(v, 2), 2.5, EquipmentTemplates.Reactor, true);
                        Train(item, n, Options?.LayoutKind == PlantLayoutKind.Compact);
                        Describe(item, "Volume of each (m3)", v, est);
                        return item;
                    }

                case Family.TwinBeds:
                    {
                        var d = s.D > 0 ? s.D : Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 0.25)) * 1000, 600, 4500);
                        var h = s.H > 0 ? s.H : 3 * d + 2000;
                        item = EquipmentTemplates.VerticalVessel(d, h, 1000 + d / 4, EquipmentTemplates.Steel, 0.5);
                        Train(item, 2, false);
                        Describe(item, "Bed diameter (mm)", d, !(s.D > 0));
                        return item;
                    }

                case Family.Reformer:
                    {
                        var v = VolumeOf(s, 1800, 5, 400, out est) / 3;
                        item = VerticalFromVolume(s, v, 2.5, EquipmentTemplates.Reactor, false);
                        Train(item, 3, false);
                        var heater = EquipmentTemplates.FiredHeater(Clamp(Math.Pow(Math.Max(s.Duty, 5000) / 10000, 1.0 / 3), 0.8, 2.5));
                        EquipmentTemplates.Attach(item, heater, new Vec3(0, item.FootprintY + heater.Envelope.HalfY + 5000, 0), "heater");
                        item.Style = "fired";
                        Describe(item, "Volume of each reactor (m3)", v, est);
                        return item;
                    }

                case Family.Fcc:
                    {
                        var v = VolumeOf(s, 600, 20, 2000, out est);
                        var dg = Clamp(Math.Pow(4 * v / Math.PI, 1.0 / 3) * 1000, 4000, 16000);
                        item = EquipmentTemplates.VerticalVessel(0.55 * dg, 2.2 * dg, 0.8 * dg, EquipmentTemplates.Reactor, 0.5);
                        var regen = EquipmentTemplates.VerticalVessel(dg, 1.6 * dg, 6000, EquipmentTemplates.Refractory, 0.5);
                        EquipmentTemplates.Attach(item, regen, new Vec3(0.8 * dg + 3000, 0, 0), "regenerator");
                        item.Parts.Add(Primitive.Cylinder("riser", new Vec3(0.3 * dg, 0, 0), "Z", Math.Max(800, 0.12 * dg), 2.6 * dg, EquipmentTemplates.Refractory));
                        Describe(item, "Regenerator diameter (mm)", dg, true);
                        return item;
                    }

                case Family.CokeDrums:
                    {
                        var d = Clamp(Math.Pow(4 * VolumeOf(s, 86400, 100, 3000, out est) / (3 * Math.PI), 1.0 / 3) * 1000, 5000, 9500);
                        item = EquipmentTemplates.VerticalVessel(d, 3 * d, 12000, EquipmentTemplates.Reactor, 0.5);
                        Train(item, 2, false);
                        Describe(item, "Drum diameter (mm)", d, est);
                        return item;
                    }

                case Family.Claus:
                    {
                        var d = Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 10)) * 1000, 1500, 5000);
                        item = EquipmentTemplates.HorizontalVessel(d, 4 * d, 1000, EquipmentTemplates.Refractory, 0);
                        var converter = EquipmentTemplates.VerticalVessel(1.2 * d, 1.5 * d, 1500, EquipmentTemplates.Reactor, 0.5);
                        Train(converter, 2, false);
                        EquipmentTemplates.Attach(item, converter, new Vec3(-2 * d, -(d + 1.2 * d / 2 + 3000), 0), "converter");
                        Describe(item, "Furnace diameter (mm)", d, true);
                        return item;
                    }

                case Family.HorizontalReactor:
                case Family.PaddleDryer:
                    {
                        var paddle = family == Family.PaddleDryer;
                        var v = VolumeOf(s, paddle ? 1800 : 1200, 1, 400, out est);
                        var d = s.D > 0 ? s.D : Math.Pow(4 * v / (4 * Math.PI), 1.0 / 3) * 1000;
                        var l = s.L > 0 ? s.L : 4 * d;
                        item = EquipmentTemplates.HorizontalVessel(Clamp(d, 600, 6000), Clamp(l, 1500, 40000), 1000, paddle ? EquipmentTemplates.Steel : EquipmentTemplates.Reactor, paddle ? 0 : 0.5);
                        if (paddle) item.Parts.Add(Primitive.Box("drive", new Vec3(l / 2 + 900, 0, 1000 + d / 2), 1200, 900, 900, EquipmentTemplates.Motor));
                        Describe(item, "Volume (m3)", v, est);
                        return item;
                    }

                case Family.Riser:
                    {
                        var d = s.D > 0 ? s.D : Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 5)) * 1000, 800, 8000);
                        var h = s.H > 0 ? s.H : Math.Max(20000, 6 * d);
                        item = EquipmentTemplates.VerticalVessel(d, h, 3000, EquipmentTemplates.Refractory, 0.5);
                        var cyc = EquipmentTemplates.Cyclone(Clamp(1.2 * d, 800, 6000), EquipmentTemplates.Steel);
                        EquipmentTemplates.Attach(item, cyc, new Vec3(d / 2 + cyc.Envelope.HalfX + 2000, 0, 0), "cyclone");
                        Describe(item, "Riser diameter (mm)", d, !(s.D > 0));
                        return item;
                    }

                case Family.Basin:
                case Family.Channel:
                case Family.Pond:
                case Family.Uasb:
                    {
                        double tau, depth, aspect, vmax;
                        switch (family)
                        {
                            case Family.Channel: tau = 1800; depth = 2500; aspect = 8; vmax = 5000; break;
                            case Family.Pond: tau = 20 * 86400; depth = 2000; aspect = 2; vmax = 300000; break;
                            case Family.Uasb: tau = 8 * 3600; depth = 6000; aspect = 1.5; vmax = 20000; break;
                            default: tau = 6 * 3600; depth = 4500; aspect = 2; vmax = 60000; break;
                        }
                        var v = VolumeOf(s, tau, 20, vmax, out est);
                        var area = s.A > 0 ? s.A : v / (depth / 1000);
                        var ly = Math.Sqrt(area / aspect) * 1000;
                        var lx = aspect * ly;
                        item = EquipmentTemplates.Basin(Clamp(lx, 3000, 600000), Clamp(ly, 2000, 300000), depth);
                        if (family == Family.Uasb)
                            for (var k = -1; k <= 1; k++)
                                item.Parts.Add(Primitive.Box("gas hood " + (k + 2), new Vec3(k * lx / 3, 0, depth + 300), lx / 4, ly - 600, 600, EquipmentTemplates.Steel, true));
                        Describe(item, "Volume (m3)", v, est);
                        Describe(item, "Water depth (m)", depth / 1000, false);
                        return item;
                    }

                case Family.Clarifier:
                case Family.ClarifierTrain:
                case Family.TricklingFilter:
                    {
                        var n = family == Family.ClarifierTrain ? Count(obj, 5, "NumberOfWashers", "NumberOfStages", "Stages", "NumberOfUnits") : 1;
                        var load = family == Family.TricklingFilter ? 1.0 : 1.2;   // m3/m2.h
                        var area = s.A > 0 ? s.A : Clamp(s.Q * 3600 / load / n, 20, 4000);
                        var d = s.D > 0 ? s.D : Math.Sqrt(4 * area / Math.PI) * 1000;
                        d = Clamp(d, 5000, 80000);
                        item = EquipmentTemplates.Clarifier(d, family == Family.TricklingFilter ? 3000 : 4500, family == Family.TricklingFilter);
                        if (n > 1) Train(item, n, Options?.LayoutKind == PlantLayoutKind.Compact);
                        Describe(item, "Diameter (mm)", d, !(s.D > 0 || s.A > 0));
                        return item;
                    }

                case Family.Digester:
                    {
                        var v = VolumeOf(s, 20 * 86400, 50, 15000, out est);
                        var d = s.D > 0 ? s.D : Math.Pow(4 * v / Math.PI, 1.0 / 3) * 1000;
                        var h = s.H > 0 ? s.H : d;
                        item = EquipmentTemplates.VerticalVessel(d, h, 300, EquipmentTemplates.Digester, 0.35);
                        foreach (var p in item.Parts) p.Metallic = false;
                        Describe(item, "Volume (m3)", v, est);
                        return item;
                    }

                case Family.StorageTank:
                    {
                        var v = VolumeOf(s, 6 * 3600, 5, 50000, out est);
                        var d = Math.Pow(4 * v / (0.6 * Math.PI), 1.0 / 3) * 1000;
                        item = EquipmentTemplates.StorageTank(d, 0.6 * d);
                        Describe(item, "Volume (m3)", v, est);
                        return item;
                    }

                case Family.GasHolder:
                    {
                        var v = VolumeOf(s, 4 * 3600, 50, 20000, out est);
                        var d = Clamp(Math.Pow(v / 0.38, 1.0 / 3) * 1000, 5000, 40000);
                        item = EquipmentTemplates.GasHolder(d);
                        Describe(item, "Volume (m3)", v, est);
                        return item;
                    }

                case Family.Dosing:
                    {
                        item = EquipmentTemplates.StorageTank(1800, 2000);
                        EquipmentTemplates.Attach(item, EquipmentTemplates.Pump(0.6), new Vec3(2000, 0, 0), "dosing pump");
                        return item;
                    }

                case Family.Kiln:
                case Family.Dryer:
                    {
                        var kiln = family == Family.Kiln;
                        var tph = Math.Max(s.M * 3.6, 1);
                        var d = s.D > 0 ? s.D : Clamp((kiln ? 1.0 : 0.7) * Math.Pow(tph, kiln ? 0.28 : 0.35) * 1000, kiln ? 2000 : 1500, 6500);
                        var l = s.L > 0 ? s.L : (kiln ? 15 : 6) * d;
                        item = EquipmentTemplates.RotaryDrum(d, Clamp(l, 5000, 200000), kiln);
                        if (kiln) item.Style = "fired";
                        Describe(item, "Diameter (mm)", d, !(s.D > 0));
                        Describe(item, "Length (mm)", l, !(s.L > 0));
                        return item;
                    }

                case Family.Cyclone:
                    {
                        var d = s.D > 0 ? s.D : Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 3.5)) * 1000, 300, 4000);
                        item = EquipmentTemplates.Cyclone(d, EquipmentTemplates.Steel);
                        Describe(item, "Diameter (mm)", d, !(s.D > 0));
                        return item;
                    }

                case Family.PreheaterTower:
                    {
                        var n = Count(obj, 4, "NumberOfStages", "Stages", "NumberOfCyclones");
                        var d = Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 4)) * 1000, 2000, 7500);
                        item = EquipmentTemplates.PreheaterTower(Math.Min(n, 6), d);
                        item.Properties["Cyclone stages"] = n.ToString(CultureInfo.InvariantCulture);
                        return item;
                    }

                case Family.GrateCooler:
                case Family.Extractor:
                case Family.ColdBox:
                    {
                        var tph = Math.Max(s.M * 3.6, 1);
                        if (family == Family.ColdBox)
                        {
                            var k = Clamp(Math.Pow(Math.Max(s.Duty, 1000) / 5000, 1.0 / 3), 0.8, 3);
                            return EquipmentTemplates.BoxUnit(3000 * k, 3000 * k, 12000 * k, 0, "#cfd6dd");
                        }
                        var w = Clamp(1500 * Math.Sqrt(tph / 50), 2000, 7000);
                        return family == Family.GrateCooler
                            ? EquipmentTemplates.BoxUnit(6 * w, w + 2000, 4000, 0, EquipmentTemplates.Refractory)
                            : EquipmentTemplates.BoxUnit(4 * w, w, w, 1500, EquipmentTemplates.Steel);
                    }

                case Family.FiredHeater:
                case Family.RecoveryBoiler:
                    {
                        double k;
                        if (family == Family.RecoveryBoiler) k = Clamp(2 * Math.Pow(Math.Max(s.M * 3.6, 10) / 100, 1.0 / 3), 1.5, 4);
                        else k = Clamp(Math.Pow(Math.Max(s.Duty, 1000) / 10000, 1.0 / 3), 0.7, 2.5);
                        item = EquipmentTemplates.FiredHeater(k);
                        item.Style = "fired";
                        if (s.Duty > 0) Describe(item, "Duty (kW)", s.Duty, false);
                        return item;
                    }

                case Family.PackagedBoiler:
                    {
                        var d = Clamp(1500 * Math.Pow(Math.Max(s.Duty, 500) / 3000, 1.0 / 3), 1200, 4000);
                        item = EquipmentTemplates.PackagedBoiler(d);
                        if (s.Duty > 0) Describe(item, "Duty (kW)", s.Duty, false);
                        return item;
                    }

                case Family.Flare:
                    {
                        var d = Clamp(Math.Sqrt(4 * s.Q / (Math.PI * 1.5)) * 1000, 1200, 5000);
                        return EquipmentTemplates.Flare(d, Math.Max(6000, 3.5 * d), true);
                    }

                case Family.Genset:
                    {
                        var p = s.Duty > 0 ? s.Duty : 1000;
                        item = EquipmentTemplates.Genset(Clamp(Math.Pow(p / 1000, 1.0 / 3), 0.6, 1.8));
                        Describe(item, "Power (kW)", p, !(s.Duty > 0));
                        return item;
                    }

                case Family.ShellTube:
                    {
                        var area = s.A > 0 ? s.A : (s.Duty > 0 ? s.Duty * 1000 / (500 * 30) : 50);
                        return ExchangerFromArea(Clamp(area, 2, 3000), s.A > 0 ? null : tag + " (from duty)", warnings);
                    }

                case Family.VerticalExchanger:
                    {
                        var area = s.A > 0 ? s.A : (s.Duty > 0 ? s.Duty * 1000 / (1000 * 20) : 100);
                        var tubes = Math.Max(20, area / (Math.PI * 0.025 * 6));
                        var d = Clamp(25 * 1.25 * Math.Sqrt(tubes / 0.9) + 200, 600, 4000);
                        item = EquipmentTemplates.VerticalVessel(d, 6000, 1500, EquipmentTemplates.ExchangerShell, 0.5);
                        Describe(item, "Area (m2)", area, !(s.A > 0));
                        return item;
                    }

                case Family.AirCooler:
                    return EquipmentTemplates.AirCooler(Clamp(Math.Sqrt(Math.Max(s.Duty, 500) / 5000), 0.6, 2.5));

                case Family.CoolingTower:
                    {
                        var cells = (int)Clamp(Math.Ceiling(s.Q * 3600 / 1500), 1, 12);
                        item = EquipmentTemplates.CoolingTower(cells, 12000);
                        item.Properties["Cells"] = cells.ToString(CultureInfo.InvariantCulture);
                        return item;
                    }

                case Family.PlateExchanger:
                    return EquipmentTemplates.PlateExchanger(Clamp(Math.Pow(Math.Max(s.Duty, 100) / 2000, 1.0 / 3), 0.6, 2.5));

                case Family.Evaporator:
                case Family.EvaporatorTrain:
                    {
                        var n = family == Family.EvaporatorTrain ? Count(obj, 4, "NumberOfEffects", "Effects", "NumberOfStages", "Stages") : 1;
                        var area = s.A > 0 ? s.A : (s.Duty > 0 ? s.Duty * 1000 / (1500 * 10) / n : 200);
                        var tubes = Math.Max(20, area / (Math.PI * 0.038 * 8));
                        var d = Clamp(38 * 1.3 * Math.Sqrt(tubes / 0.9) + 300, 800, 4000);
                        item = EquipmentTemplates.Evaporator(d, 8000);
                        if (n > 1) Train(item, Math.Min(n, 12), Options?.LayoutKind == PlantLayoutKind.Compact);
                        Describe(item, "Heating area of each effect (m2)", area, !(s.A > 0));
                        return item;
                    }

                case Family.Chiller:
                    return EquipmentTemplates.ChillerPackage(Clamp(Math.Pow(Math.Max(s.Duty, 100) / 500, 1.0 / 3), 0.6, 2.5));

                case Family.Membrane:
                    {
                        var n = (int)Clamp(Math.Ceiling(s.Q * 3600 / 10), 4, 96);
                        item = EquipmentTemplates.MembraneRack(n, 210, 6500);
                        item.Properties["Pressure vessels"] = n.ToString(CultureInfo.InvariantCulture) + " (estimated)";
                        return item;
                    }

                case Family.Centrifuge:
                    return EquipmentTemplates.Centrifuge(Clamp(Math.Pow(Math.Max(s.Q * 3600, 1) / 20, 1.0 / 3), 0.6, 2));

                case Family.Homogenizer:
                    return EquipmentTemplates.Pump(Clamp(Math.Pow(Math.Max(s.Q * 3600, 1) / 5, 1.0 / 3), 0.8, 2));

                case Family.DrumFilter:
                    {
                        var k = Clamp(Math.Pow(Math.Max(s.M * 3.6, 1) / 20, 1.0 / 3), 0.6, 2.5);
                        return EquipmentTemplates.DrumFilter(3000 * k, 4000 * k);
                    }

                case Family.Lyophilizer:
                    return EquipmentTemplates.Lyophilizer(s.A > 0 ? Clamp(Math.Sqrt(s.A / 20), 0.5, 2) : 1);

                case Family.Wind:
                    {
                        var rotor = s.D > 0 ? s.D : 100000;
                        item = EquipmentTemplates.WindTurbine(Clamp(rotor, 10000, 250000));
                        Describe(item, "Rotor diameter (m)", rotor / 1000, !(s.D > 0));
                        return item;
                    }

                case Family.Solar:
                    {
                        var area = s.A > 0 ? s.A : 1000;
                        item = EquipmentTemplates.SolarArray(area);
                        Describe(item, "Panel area (m2)", area, !(s.A > 0));
                        return item;
                    }

                case Family.Hydro:
                    {
                        var p = s.Duty > 0 ? s.Duty : 5000;
                        item = EquipmentTemplates.HydroTurbine(Clamp(Math.Pow(p / 5000, 1.0 / 3), 0.5, 4));
                        Describe(item, "Power (kW)", p, !(s.Duty > 0));
                        return item;
                    }

                case Family.CellStack:
                case Family.FuelCell:
                    {
                        var cells = s.Cells > 0 ? s.Cells : Count(obj, 0, "NumberOfCells", "Cells", "NCells");
                        if (cells <= 0) cells = (int)Clamp(s.Duty > 0 ? s.Duty / 2 : 200, 20, 6000);
                        var stacks = (int)Clamp(Math.Ceiling(cells / 150.0), 1, 20);
                        var perStack = (int)Math.Ceiling(cells / (double)stacks);
                        item = EquipmentTemplates.CellStacks(stacks, perStack * 8 + 400, family == Family.FuelCell ? 0.7 : 1);
                        item.Properties["Cells"] = cells.ToString(CultureInfo.InvariantCulture) + (s.Cells > 0 ? "" : " (estimated)");
                        item.Properties["Stacks"] = stacks.ToString(CultureInfo.InvariantCulture);
                        return item;
                    }

                default:
                    {
                        // a unit that doesn't say what it is: the shape of the dimensions it publishes, else a package
                        item = Generic(obj, warnings);
                        if (item != null) return item;
                        var k = Clamp(Math.Pow(Math.Max(s.Q * 3600, 1) / 20, 1.0 / 3), 0.6, 2.5);
                        return EquipmentTemplates.PackageUnit(k);
                    }
            }
        }

        static int Count(ISimulationObject obj, int fallback, params string[] names)
        {
            var n = CountProperty(obj, names);
            return n > 0 ? Math.Min(n, 24) : fallback;
        }

        /// <summary>A vertical vessel of a volume (m3) and a height to diameter ratio, or of the diameter and height the unit publishes.</summary>
        static EquipmentItem VerticalFromVolume(Sizing s, double v, double ratio, string color, bool agitated)
        {
            var d = s.D > 0 ? s.D : Clamp(Math.Pow(4 * v / (ratio * Math.PI), 1.0 / 3) * 1000, 500, 15000);
            var h = s.H > 0 ? s.H : Clamp(ratio * d, 1000, 80000);
            var item = agitated ? EquipmentTemplates.AgitatedVessel(d, h, color) : EquipmentTemplates.VerticalVessel(d, h, 1000 + d / 4, color, 0.5);
            if (h > 8000 && (Options == null || Options.Platforms)) EquipmentTemplates.AddPlatforms(item, d);
            Describe(item, "Diameter (mm)", d, !(s.D > 0));
            Describe(item, "Height T/T (mm)", h, !(s.H > 0));
            return item;
        }

        /// <summary>
        /// A tower drawn as the rigorous column is, from the diameter, height and number of trays the
        /// unit publishes (a divided-wall column after it is calculated); without them, the diameter
        /// comes from the feed as for a CAPE-OPEN column and the height from the trays or a default
        /// count. Warnings go to <paramref name="warnings"/> when it isn't null.
        /// </summary>
        static EquipmentItem Tower(ISimulationObject obj, Sizing s, bool condenser, bool reboiler, int defaultStages, string tag, List<string> warnings)
        {
            var stages = s.Trays > 0 ? s.Trays : defaultStages;
            var d = s.D;
            var estimated = !(d > 0);
            if (estimated)
            {
                const double R = 8.314, mw = 0.05;
                double n = 0, t = 0, p = 0;
                foreach (var ms in InletStreams(obj))
                {
                    var f = Finite(ms.GetMolarFlow());
                    if (f <= 0) continue;
                    n += f;
                    t += f * Finite(ms.GetTemperature());
                    p += f * Finite(ms.GetPressure());
                }
                d = 1500;
                if (n > 0 && t > 0 && p > 0)
                {
                    t /= n;
                    p /= n;
                    var q = 1.5 * n * R * t / p;
                    var rho = p * mw / (R * t);
                    d = Clamp(Math.Sqrt(4 * (q * Math.Sqrt(rho) / 2 / 0.85) / Math.PI), 0.6, 8) * 1000;
                }
                warnings?.Add(tag + ": diameter estimated from the feed, because the column doesn't publish one (the divided-wall column publishes it once calculated).");
            }
            var h = s.H > 0 ? s.H : stages * 610 + 4000;
            h = Math.Max(h, 3 * d);
            var item = EquipmentTemplates.VerticalVessel(d, h, 3000, EquipmentTemplates.ColumnShell, 0.5);
            EquipmentTemplates.AddColumnAuxiliaries(item, d, condenser, reboiler);
            if (Options == null || Options.Platforms) EquipmentTemplates.AddPlatforms(item, d);
            item.Properties["Stages"] = stages.ToString(CultureInfo.InvariantCulture) + (s.Trays > 0 ? "" : " (estimated)");
            Describe(item, "Diameter (mm)", d, estimated);
            Describe(item, "Height T/T (mm)", h, !(s.H > 0));
            return item;
        }
    }
}
