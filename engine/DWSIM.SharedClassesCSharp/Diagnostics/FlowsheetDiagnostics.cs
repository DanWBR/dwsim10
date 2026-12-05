using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.Localization;

namespace DWSIM.Automation.FluentAPI.Diagnostics
{
    /// <summary>
    /// Checks a flowsheet before it is solved, and explains what went wrong after it is.
    /// </summary>
    /// <remarks>
    /// The rules encode the mistakes that keep a freshly assembled flowsheet from solving: a feed
    /// with no composition, a port left dangling, a recycle with nothing to start from, a loop with
    /// nothing to tear it. After a solve they also look at the result the way an instructor would:
    /// a heater that cooled its stream, a pump that lowered the pressure, an exchanger whose outlets
    /// crossed. Each finding carries a fix, so a caller can act on it without having read the model,
    /// and <see cref="FindingExplanations"/> carries the longer story for whoever wants it.
    ///
    /// Checking is cheap and solving is not, so <see cref="Check"/> is worth running first every
    /// time. What it cannot know it does not guess: a rule fires only when it is certain, because a
    /// false blocker sends a caller chasing a problem that is not there.
    /// </remarks>
    public static class FlowsheetDiagnostics
    {
        /// <summary>Objects that legitimately have no material ports.</summary>
        private static readonly HashSet<ObjectType> PortlessTypes = new HashSet<ObjectType>
        {
            ObjectType.OT_Adjust, ObjectType.OT_Spec, ObjectType.Controller_PID,
            ObjectType.AnalogGauge, ObjectType.DigitalGauge, ObjectType.LevelGauge,
            ObjectType.Controller_Python, ObjectType.Controller_MPC,
            ObjectType.Input, ObjectType.Switch, ObjectType.OT_InformationCarrier
        };

        /// <summary>
        /// Everything wrong with the flowsheet as it stands, worst first.
        /// </summary>
        /// <param name="flowsheet">The flowsheet to check.</param>
        /// <returns>
        /// Findings ordered blockers first. An empty list means nothing known to be wrong; it is
        /// not a promise that the solve will converge.
        /// </returns>
        public static IReadOnlyList<Finding> Check(IFlowsheet flowsheet)
        {
            if (flowsheet == null) throw new ArgumentNullException(nameof(flowsheet));

            var findings = new List<Finding>();

            CheckSetup(flowsheet, findings);
            if (findings.Any(f => f.Code == FlowsheetCodes.EmptyFlowsheet)) return Order(findings);

            CheckConnectivity(flowsheet, findings);
            CheckFeeds(flowsheet, findings);
            CheckSpecifications(flowsheet, findings);
            CheckLogicalObjects(flowsheet, findings);
            CheckStaleResults(flowsheet, findings);
            CheckPropertyPackageConsistency(flowsheet, findings);

            return Order(findings);
        }

        /// <summary>
        /// Explains a solve that failed, or that finished with objects left unconverged, and
        /// points out results that a physical process could not produce.
        /// </summary>
        /// <param name="flowsheet">The flowsheet that was solved.</param>
        /// <param name="errors">The exceptions the solver returned; may be null or empty.</param>
        public static IReadOnlyList<Finding> Diagnose(IFlowsheet flowsheet, IEnumerable<Exception> errors)
        {
            if (flowsheet == null) throw new ArgumentNullException(nameof(flowsheet));

            var findings = new List<Finding>();
            var raised = (errors ?? Enumerable.Empty<Exception>()).Where(e => e != null).ToList();

            DiagnoseExceptions(flowsheet, raised, findings);
            DiagnoseUnconverged(flowsheet, findings);
            DiagnoseResults(flowsheet, findings);
            DiagnoseIneffectiveUnits(flowsheet, findings);
            DiagnosePlausibility(flowsheet, findings);

            // Whatever stopped the solve, the flowsheet's own faults belong in the report with it:
            // a solver exception is usually the symptom, and a setup fault the cause.
            findings.AddRange(Check(flowsheet).Where(f => f.Severity == DiagnosticSeverity.Blocker));

            return Order(findings);
        }

        // ── Before solving ────────────────────────────────────────────────────

        private static void CheckSetup(IFlowsheet flowsheet, List<Finding> findings)
        {
            if (flowsheet.SimulationObjects.Count == 0)
            {
                findings.Add(new Finding(FlowsheetCodes.EmptyFlowsheet, DiagnosticSeverity.Blocker, "",
                    L10n.T("The flowsheet doesn't have any objects."),
                    L10n.T("Add streams and unit operations before solving.")));
                return;
            }

            if (flowsheet.SelectedCompounds.Count == 0)
            {
                findings.Add(new Finding(FlowsheetCodes.NoCompounds, DiagnosticSeverity.Blocker, "",
                    L10n.T("The flowsheet doesn't have any compounds, so the streams can't carry anything."),
                    L10n.T("Add compounds before setting any composition.")));
            }

            if (flowsheet.PropertyPackages.Count == 0)
            {
                findings.Add(new Finding(FlowsheetCodes.NoPropertyPackage, DiagnosticSeverity.Blocker, "",
                    L10n.T("The flowsheet doesn't have a property package, so streams can't be flashed."),
                    L10n.T("Add one, chosen for the compounds and the pressure range in play.")));
            }

            var tags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var tag = TagOf(obj);
                if (string.IsNullOrEmpty(tag)) continue;
                int seen;
                tags[tag] = tags.TryGetValue(tag, out seen) ? seen + 1 : 1;
            }

            foreach (var duplicate in tags.Where(t => t.Value > 1))
            {
                findings.Add(new Finding(FlowsheetCodes.DuplicateTag, DiagnosticSeverity.Warning, duplicate.Key,
                    L10n.T("{0} objects share this tag, so addressing one of them by tag is ambiguous.", duplicate.Value),
                    L10n.T("Rename all but one.")));
            }
        }

        /// <summary>
        /// Results that belong to a property package the object no longer uses.
        /// </summary>
        /// <remarks>
        /// Replacing a package does not clear anything: every object keeps Calculated and its
        /// numbers until the next solve, and a student comparing packages reads the old ones.
        /// Objects saved before this check exist carry no record and are left alone.
        /// </remarks>
        private static void CheckStaleResults(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active || !obj.Calculated) continue;

                // A material stream resolves its package by ID behind a property that shadows the
                // base one, so the base property may be empty; ask the stream for its own.
                var stream = obj as IMaterialStream;
                var package = (stream != null ? stream.GetPropertyPackageObject() as IPropertyPackage : null) ?? obj.PropertyPackage;
                var solvedWith = obj.LastSolvedPropertyPackageID;
                if (package == null || string.IsNullOrEmpty(solvedWith) || solvedWith == package.UniqueID) continue;

                findings.Add(new Finding(FlowsheetCodes.PropertyPackageChanged, DiagnosticSeverity.Warning, TagOf(obj),
                    L10n.T("Its results were computed with a property package that has since been replaced by {0}.", package.Tag),
                    L10n.T("Solve the flowsheet again before reading them.")));
            }
        }

        /// <summary>Units whose material streams all belong to one fluid, flashed with the unit's package.</summary>
        private static readonly HashSet<ObjectType> SingleFluidTypes = new HashSet<ObjectType>
        {
            ObjectType.NodeIn, ObjectType.NodeOut, ObjectType.Mixer, ObjectType.Splitter,
            ObjectType.Pump, ObjectType.Compressor, ObjectType.Expander, ObjectType.CompressorExpander,
            ObjectType.Heater, ObjectType.Cooler, ObjectType.HeaterCooler, ObjectType.AirCooler2,
            ObjectType.Valve, ObjectType.Pipe, ObjectType.OrificePlate,
            ObjectType.Tank, ObjectType.Vessel, ObjectType.TPVessel,
            ObjectType.ComponentSeparator, ObjectType.SolidSeparator, ObjectType.Filter,
            ObjectType.RCT_Conversion, ObjectType.RCT_Equilibrium, ObjectType.RCT_Gibbs, ObjectType.RCT_GibbsReaktoro,
            ObjectType.RCT_CSTR, ObjectType.RCT_PFR, ObjectType.RCT_Polymerization,
            ObjectType.ShortcutColumn, ObjectType.DistillationColumn, ObjectType.AbsorptionColumn,
            ObjectType.RefluxedAbsorber, ObjectType.ReboiledAbsorber
        };

        /// <summary>
        /// One fluid carried through a unit on more than one property package.
        /// </summary>
        /// <remarks>
        /// Enthalpy is relative to a reference state, and every package has its own. A unit hands
        /// its outlet an enthalpy, and the outlet reads it on its own package, so where the package
        /// changes energy appears or vanishes: a fan with no power cools the air, a water stream
        /// takes up heat the hot side never gave. A heat exchanger carries two
        /// fluids and flashes each side with its inlet's package, so only the inlet and the outlet
        /// of one side are compared there. Units not listed (sub-flowsheets, CAPE-OPEN, scripts,
        /// extensions) can hold several fluids and are left alone.
        /// </remarks>
        private static void CheckPropertyPackageConsistency(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;

                var type = graphic.ObjectType;
                var tag = TagOf(obj);

                if (type == ObjectType.HeatExchanger)
                {
                    // Port i in feeds port i out.
                    var inlets = AttachedStreams(flowsheet, graphic.InputConnectors, ConType.ConIn).Take(2).ToList();
                    var outlets = AttachedStreams(flowsheet, graphic.OutputConnectors, ConType.ConOut).Take(2).ToList();
                    for (int i = 0; i < Math.Min(inlets.Count, outlets.Count); i++)
                    {
                        var members = new List<ISimulationObject> { (ISimulationObject)inlets[i], (ISimulationObject)outlets[i] };
                        ReportMixedPackages(members, tag, L10n.T("the inlet and the outlet of one side"), findings);
                    }
                    continue;
                }

                if (!SingleFluidTypes.Contains(type)) continue;

                var around = new List<ISimulationObject> { obj };
                around.AddRange(AttachedStreams(flowsheet, graphic.InputConnectors, ConType.ConIn).Cast<ISimulationObject>());
                around.AddRange(AttachedStreams(flowsheet, graphic.OutputConnectors, ConType.ConOut).Cast<ISimulationObject>());
                ReportMixedPackages(around, tag, L10n.T("this unit and its streams"), findings);
            }
        }

        private static void ReportMixedPackages(List<ISimulationObject> members, string tag, string scope, List<Finding> findings)
        {
            var packages = new List<KeyValuePair<string, IPropertyPackage>>();
            foreach (var member in members)
            {
                var package = PackageOf(member);
                if (package != null) packages.Add(new KeyValuePair<string, IPropertyPackage>(TagOf(member), package));
            }
            if (packages.Select(p => p.Value.UniqueID).Distinct().Count() < 2) return;

            var detail = string.Join(", ", packages.Select(p => p.Key + " on " + p.Value.Tag));
            findings.Add(new Finding(FlowsheetCodes.PropertyPackagesMixed, DiagnosticSeverity.Warning, tag,
                L10n.T("The property package changes between {0} ({1}). Each package measures enthalpy from its own reference, so energy appears or disappears where it changes.", scope, detail),
                L10n.T("Assign one property package to every stream of this fluid and to the unit, then solve again.")));
        }

        private static IPropertyPackage PackageOf(ISimulationObject obj)
        {
            // A material stream resolves its package by ID behind a property that shadows the base
            // one, so the base property may be empty; ask the stream for its own.
            var stream = obj as IMaterialStream;
            if (stream != null) return stream.GetPropertyPackageObject() as IPropertyPackage;
            try { return obj.PropertyPackage; }
            catch (Exception) { return null; }
        }

        private static void CheckConnectivity(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;

                var type = graphic.ObjectType;
                var tag = TagOf(obj);

                if (type == ObjectType.MaterialStream || type == ObjectType.EnergyStream)
                {
                    var attachedIn = graphic.InputConnectors.Any(c => c.IsAttached);
                    var attachedOut = graphic.OutputConnectors.Any(c => c.IsAttached);

                    // A stream attached at neither end is in the flowsheet but not in the process. An
                    // energy stream attached at one end is the normal case: the duty of a heater, the
                    // power of a pump or a compressor, the heat a cooler removes.
                    if (!attachedIn && !attachedOut)
                    {
                        findings.Add(new Finding(FlowsheetCodes.StreamDangling, DiagnosticSeverity.Blocker, tag,
                            L10n.T("This stream isn't connected to anything at either end."),
                            L10n.T("Connect it to a unit operation, or remove it.")));
                    }
                    continue;
                }

                if (PortlessTypes.Contains(type)) continue;

                var materialIn = graphic.InputConnectors.Count(c => c.IsAttached && c.Type == ConType.ConIn);
                var materialOut = graphic.OutputConnectors.Count(c => c.IsAttached && c.Type == ConType.ConOut);

                if (materialIn == 0 && materialOut == 0)
                {
                    findings.Add(new Finding(FlowsheetCodes.UnitUnconnected, DiagnosticSeverity.Blocker, tag,
                        L10n.T("This unit operation doesn't have anything connected to it."),
                        L10n.T("Connect a feed and a product, or remove it.")));
                }
                else if (materialIn == 0)
                {
                    findings.Add(new Finding(FlowsheetCodes.UnitNoFeed, DiagnosticSeverity.Blocker, tag,
                        L10n.T("This unit operation doesn't have a feed, so it doesn't have anything to process."),
                        L10n.T("Connect a material stream to one of its inlet ports.")));
                }
                else if (materialOut == 0)
                {
                    findings.Add(new Finding(FlowsheetCodes.UnitNoProduct, DiagnosticSeverity.Blocker, tag,
                        L10n.T("This unit operation doesn't have a product, so its result can't go anywhere."),
                        L10n.T("Connect a material stream to one of its outlet ports.")));
                }
            }
        }

        private static void CheckFeeds(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;
                if (graphic.ObjectType != ObjectType.MaterialStream) continue;

                // Only a boundary feed is specified by hand. Everything downstream is computed, and
                // reporting a computed stream as empty before the solve would be noise.
                if (graphic.InputConnectors.Any(c => c.IsAttached)) continue;

                var stream = obj as IMaterialStream;
                if (stream == null) continue;
                var tag = TagOf(obj);

                CheckFeedConditions(stream, tag, findings);
                CheckFeedComposition(stream, tag, findings);
            }
        }

        private static void CheckFeedConditions(IMaterialStream stream, string tag, List<Finding> findings)
        {
            double temperature, pressure, massFlow, molarFlow;

            try
            {
                temperature = stream.GetTemperature();
                pressure = stream.GetPressure();
                massFlow = stream.GetMassFlow();
                molarFlow = stream.GetMolarFlow();
            }
            catch (Exception)
            {
                // A stream too incomplete to answer is covered by the composition rules below.
                return;
            }

            var spec = stream.SpecType;
            var needsPressure = spec != StreamSpec.Temperature_and_VaporFraction
                && spec != StreamSpec.Volume_and_Temperature
                && spec != StreamSpec.Volume_and_Enthalpy
                && spec != StreamSpec.Volume_and_Entropy;
            var needsTemperature = spec == StreamSpec.Temperature_and_Pressure
                || spec == StreamSpec.Temperature_and_VaporFraction
                || spec == StreamSpec.Volume_and_Temperature;

            if (needsPressure && (pressure <= 0.0 || double.IsNaN(pressure)))
            {
                findings.Add(new Finding(FlowsheetCodes.FeedNoPressure, DiagnosticSeverity.Blocker, tag,
                    L10n.T("This feed doesn't have a pressure, so it cannot be flashed."),
                    L10n.T("Set its pressure.")));
            }

            if (needsTemperature && (temperature <= 0.0 || double.IsNaN(temperature)))
            {
                findings.Add(new Finding(FlowsheetCodes.FeedNoTemperature, DiagnosticSeverity.Blocker, tag,
                    L10n.T("This feed doesn't have a temperature, so it cannot be flashed."),
                    L10n.T("Set its temperature, or specify a vapour fraction instead.")));
            }

            if (spec == StreamSpec.Pressure_and_VaporFraction || spec == StreamSpec.Temperature_and_VaporFraction)
            {
                double? vf = null;
                try { vf = stream.Phases[2].Properties.molarfraction; } catch (Exception) { }
                if (vf.HasValue && (vf.Value < 0.0 || vf.Value > 1.0))
                {
                    findings.Add(new Finding(FlowsheetCodes.VaporFractionOutOfRange, DiagnosticSeverity.Blocker, tag,
                        L10n.T("This feed is specified by a vapour fraction of {0}, which is outside 0 to 1.", vf.Value.ToString("G4", CultureInfo.InvariantCulture)),
                        L10n.T("A vapour fraction is a mole fraction: 0 for a saturated liquid, 1 for a saturated vapour.")));
                }
            }

            if (massFlow <= 0.0 && molarFlow <= 0.0)
            {
                findings.Add(new Finding(FlowsheetCodes.FeedNoFlow, DiagnosticSeverity.Warning, tag,
                    L10n.T("This feed doesn't carry any flow, so everything downstream of it will be empty."),
                    L10n.T("Set a mass or a molar flow.")));
            }
        }

        private static void CheckFeedComposition(IMaterialStream stream, string tag, List<Finding> findings)
        {
            double total;
            try
            {
                total = stream.Phases[0].Compounds.Values.Sum(c => c.MoleFraction.GetValueOrDefault());
            }
            catch (Exception)
            {
                return;
            }

            if (total <= 0.0)
            {
                findings.Add(new Finding(FlowsheetCodes.FeedNoComposition, DiagnosticSeverity.Blocker, tag,
                    L10n.T("Every compound in this feed is at zero, so it doesn't carry anything."),
                    L10n.T("Set its composition.")));
            }
            else if (Math.Abs(total - 1.0) > 1e-4)
            {
                findings.Add(new Finding(FlowsheetCodes.FeedCompositionNotNormalised, DiagnosticSeverity.Warning, tag,
                    L10n.T("The mole fractions of this feed sum to {0}, not 1.", total.ToString("G6", CultureInfo.InvariantCulture)),
                    L10n.T("Set the composition again; the fractions are normalised on the way in.")));
            }
        }

        /// <summary>
        /// The specifications each unit's calculation mode reads, and whether they have a value.
        /// </summary>
        /// <remarks>
        /// Feeds are left to <see cref="CheckFeeds"/>, which names each missing value with its own
        /// code. Here a unit with a hole in its specification gets one finding listing the holes,
        /// which is what a student needs to see: "this heater is in outlet-temperature mode and has
        /// no outlet temperature".
        /// </remarks>
        private static void CheckSpecifications(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;

                var type = graphic.ObjectType;
                if (type == ObjectType.MaterialStream || type == ObjectType.EnergyStream) continue;
                if (type == ObjectType.OT_Adjust || type == ObjectType.OT_Spec || type == ObjectType.OT_Recycle) continue;

                var tag = TagOf(obj);

                CheckEfficiencies(obj, tag, type, findings);
                CheckSplitter(obj, tag, type, findings);
                CheckReactor(flowsheet, obj, tag, type, findings);

                var dof = DegreesOfFreedomAnalysis.Analyze(flowsheet, obj);
                if (dof == null || !dof.Supported || dof.Remaining == 0) continue;

                // The reactor rule above already covers an empty reaction set with its own code.
                var missing = dof.Missing.Where(s => s.Property != "ReactionSetID").Select(s => s.Name).ToList();
                if (missing.Count == 0) continue;

                var mode = string.IsNullOrEmpty(dof.Mode) ? "" : L10n.T(" in mode {0}", dof.Mode);
                findings.Add(new Finding(FlowsheetCodes.SpecMissing, DiagnosticSeverity.Warning, tag,
                    L10n.T("This {0}{1} doesn't have a value for: {2}.", dof.ObjectType, mode, string.Join(", ", missing)),
                    L10n.T("Open its editor and fill those in, or switch to a calculation mode whose specifications you have.")));
            }
        }

        private static void CheckEfficiencies(ISimulationObject obj, string tag, ObjectType type, List<Finding> findings)
        {
            string[] properties;
            switch (type)
            {
                case ObjectType.Pump:
                case ObjectType.Heater:
                case ObjectType.Cooler:
                    properties = new[] { "Eficiencia" };
                    break;
                case ObjectType.Compressor:
                case ObjectType.Expander:
                    properties = new[] { Text(obj, "ProcessPath") == "Polytropic" ? "PolytropicEfficiency" : "AdiabaticEfficiency" };
                    break;
                default:
                    return;
            }

            foreach (var property in properties)
            {
                var value = Num(obj, property);
                if (!value.HasValue) continue;
                if (value.Value >= 1.0 && value.Value <= 100.0) continue;

                var shown = value.Value.ToString("G4", CultureInfo.InvariantCulture);
                if (value.Value > 0.0 && value.Value < 1.0)
                {
                    // Nobody builds a machine at half a percent; 0.75 is 75 % typed as a fraction.
                    findings.Add(new Finding(FlowsheetCodes.EfficiencyOutOfRange, DiagnosticSeverity.Warning, tag,
                        L10n.T("The efficiency of this {0} is {1} %, which looks like a fraction typed where a percentage was expected.", type, shown),
                        L10n.T("Efficiencies are entered in percent: 75 means 75 %, not 0.75.")));
                    continue;
                }

                findings.Add(new Finding(FlowsheetCodes.EfficiencyOutOfRange, DiagnosticSeverity.Warning, tag,
                    L10n.T("The efficiency of this {0} is {1} %, outside 0 to 100 %.", type, shown),
                    L10n.T("Efficiencies are entered in percent, above 0 and at most 100. Zero would divide the duty by zero.")));
            }
        }

        private static void CheckSplitter(ISimulationObject obj, string tag, ObjectType type, List<Finding> findings)
        {
            if (type != ObjectType.Splitter) return;
            if (Text(obj, "OperationMode") != "SplitRatios") return;

            var outlets = obj.GraphicObject.OutputConnectors.Count(c => c.IsAttached && c.Type == ConType.ConOut);
            if (outlets == 0) return;

            var ratios = new List<double>();
            var list = Prop(obj, "Ratios") as IEnumerable;
            if (list == null) return;
            foreach (var item in list)
            {
                double value;
                if (TryDouble(item, out value)) ratios.Add(value);
            }

            var sum = ratios.Take(outlets).Sum();
            if (Math.Abs(sum - 1.0) < 1e-6 && ratios.Take(outlets).All(r => r >= 0.0)) return;

            findings.Add(new Finding(FlowsheetCodes.SplitterRatiosNotNormalised, DiagnosticSeverity.Warning, tag,
                L10n.T("The split ratios of the {0} connected outlet(s) sum to {1}, not 1.", outlets, sum.ToString("G4", CultureInfo.InvariantCulture)),
                L10n.T("Set one ratio per outlet, between 0 and 1, adding up to 1; the outlet flows are the feed times each ratio.")));
        }

        private static void CheckReactor(IFlowsheet flowsheet, ISimulationObject obj, string tag, ObjectType type, List<Finding> findings)
        {
            switch (type)
            {
                case ObjectType.RCT_Conversion:
                case ObjectType.RCT_Equilibrium:
                case ObjectType.RCT_CSTR:
                case ObjectType.RCT_PFR:
                    break;
                default:
                    return;
            }

            var setId = Text(obj, "ReactionSetID");
            var active = 0;
            try
            {
                IReactionSet set;
                if (!string.IsNullOrEmpty(setId) && flowsheet.ReactionSets.TryGetValue(setId, out set) && set != null)
                    active = set.Reactions.Values.Count(r => r.IsActive && flowsheet.Reactions.ContainsKey(r.ReactionID));
            }
            catch (Exception) { return; }

            if (active > 0) return;

            findings.Add(new Finding(FlowsheetCodes.ReactorNoReactions, DiagnosticSeverity.Blocker, tag,
                L10n.T("This reactor doesn't have an active reaction to compute, so it can only pass its feed through."),
                L10n.T("Create the reactions in the reaction manager, put them in a reaction set, and select that set on the reactor.")));
        }

        private static void CheckLogicalObjects(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;

                var tag = TagOf(obj);

                if (graphic.ObjectType == ObjectType.OT_Recycle)
                {
                    CheckRecycle(flowsheet, obj, tag, findings);
                }
                else if (graphic.ObjectType == ObjectType.OT_Adjust)
                {
                    CheckSpecOrAdjust(obj, tag, "adjust", "ManipulatedObjectData", "ControlledObjectData", findings);
                }
                else if (graphic.ObjectType == ObjectType.OT_Spec)
                {
                    CheckSpecOrAdjust(obj, tag, "specification", "SourceObjectData", "TargetObjectData", findings);
                }
            }
        }

        private static void CheckRecycle(IFlowsheet flowsheet, ISimulationObject recycle, string tag, List<Finding> findings)
        {
            // A recycle tears the loop and iterates from the values on its outlet stream. Starting
            // from nothing is legal, but it converges slowly, and on a tight loop it may not
            // converge at all.
            var outlet = FirstAttached(flowsheet, recycle.GraphicObject.OutputConnectors, ConType.ConOut);
            if (outlet == null) return;

            double flow;
            try { flow = outlet.GetMassFlow(); } catch (Exception) { return; }

            if (flow <= 0.0)
            {
                findings.Add(new Finding(FlowsheetCodes.RecycleNoEstimate, DiagnosticSeverity.Info, tag,
                    L10n.T("This recycle starts from a zero estimate, which converges slowly on a tight loop."),
                    L10n.T("Set the outlet stream of the recycle to a rough guess of the converged values.")));
            }
        }

        private static void CheckSpecOrAdjust(ISimulationObject obj, string tag, string what,
            string sourceProperty, string targetProperty, List<Finding> findings)
        {
            // Both address a source and a target object by id. Either one left empty makes the
            // object a no-op, and the solver reports no error about it.
            if (ObjectInfoIsSet(Prop(obj, sourceProperty)) && ObjectInfoIsSet(Prop(obj, targetProperty))) return;

            findings.Add(new Finding(FlowsheetCodes.LogicalTargetMissing, DiagnosticSeverity.Warning, tag,
                L10n.T("This {0} does not name both the object it reads and the one it writes, so it doesn't do anything.", what),
                L10n.T("Set its source and target objects and properties.")));
        }

        private static bool ObjectInfoIsSet(object info)
        {
            if (info == null) return false;
            return !string.IsNullOrEmpty(Text(info, "ID")) && !string.IsNullOrEmpty(Text(info, "PropertyName"));
        }

        // ── After solving ─────────────────────────────────────────────────────

        private static void DiagnoseExceptions(IFlowsheet flowsheet, List<Exception> errors, List<Finding> findings)
        {
            foreach (var error in errors)
            {
                var message = Innermost(error).Message ?? "";

                // The solver reports a cycle it could not order as an infinite loop. That is a
                // topology fault rather than a numerical one, and the fix is a different one.
                // the solver throws its message in the language of the interface
                if (message.IndexOf("Infinite loop", StringComparison.OrdinalIgnoreCase) >= 0
                    || message.Contains(L10n.T("Infinite loop detected while obtaining flowsheet object calculation order. Please insert recycle blocks where needed.")))
                {
                    findings.Add(new Finding(FlowsheetCodes.InfiniteLoop, DiagnosticSeverity.Blocker, "",
                        L10n.T("The solver found a cycle it cannot order, which means a loop without a recycle to tear it."),
                        L10n.T("Put a Recycle block on one stream of the loop.")));
                    continue;
                }

                // The pump refuses a feed with no liquid in it. That is a process fault with a
                // remedy of its own, so it gets its own code.
                if (message.IndexOf("doesn't have anything to move", StringComparison.OrdinalIgnoreCase) >= 0
                    || message.Contains(L10n.T("The inlet stream doesn't carry any liquid, so the pump doesn't have anything to move. Cool or pressurise the feed until it condenses, or use a compressor if it is a gas.")))
                {
                    findings.Add(new Finding(FlowsheetCodes.PumpVaporInlet, DiagnosticSeverity.Blocker,
                        OwnerOf(flowsheet, error), message,
                        L10n.T("Feed the pump from a liquid stream, or use a compressor for a gas.")));
                    continue;
                }

                findings.Add(new Finding(FlowsheetCodes.SolverException, DiagnosticSeverity.Blocker,
                    OwnerOf(flowsheet, error), message,
                    L10n.T("Check that object's specification, and its feed.")));
            }
        }

        private static void DiagnoseUnconverged(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;
                if (graphic.ObjectType == ObjectType.MaterialStream) continue;
                if (graphic.ObjectType == ObjectType.EnergyStream) continue;
                if (PortlessTypes.Contains(graphic.ObjectType)) continue;

                if (obj.Calculated) continue;

                var tag = TagOf(obj);
                var reason = string.IsNullOrEmpty(obj.ErrorMessage)
                    ? L10n.T("This unit operation was never solved.")
                    : obj.ErrorMessage;

                findings.Add(new Finding(FlowsheetCodes.NotConverged, DiagnosticSeverity.Blocker, tag, reason,
                    L10n.T("Check its specification, and that everything upstream of it solved.")));
            }
        }

        /// <summary>Equipment that is supposed to change the stream passing through it.</summary>
        private static readonly HashSet<ObjectType> ShouldChangeSomething = new HashSet<ObjectType>
        {
            ObjectType.Heater, ObjectType.Cooler, ObjectType.Pump,
            ObjectType.Compressor, ObjectType.Expander, ObjectType.Valve
        };

        /// <summary>
        /// Reports equipment whose outlet came out the same as its inlet.
        /// </summary>
        /// <remarks>
        /// This catches the most expensive mistake a caller can make with DWSIM: setting a target
        /// without setting the calculation mode that reads it. A cooler is born in heat-duty mode,
        /// so giving it an outlet temperature and nothing else leaves it with a duty of zero. It
        /// solves, reports no error, and does nothing, which is far worse than failing.
        /// </remarks>
        private static void DiagnoseIneffectiveUnits(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active || !obj.Calculated) continue;
                if (!ShouldChangeSomething.Contains(graphic.ObjectType)) continue;

                var inlet = FirstAttached(flowsheet, graphic.InputConnectors, ConType.ConIn);
                var outlet = FirstAttached(flowsheet, graphic.OutputConnectors, ConType.ConOut);
                if (inlet == null || outlet == null) continue;

                double tIn, tOut, pIn, pOut;
                try
                {
                    tIn = inlet.GetTemperature(); tOut = outlet.GetTemperature();
                    pIn = inlet.GetPressure(); pOut = outlet.GetPressure();
                }
                catch (Exception) { continue; }

                if (pIn <= 0.0 || tIn <= 0.0) continue;

                // Relative, because a hundredth of a degree matters on a cryogenic duty and not at
                // all on a furnace. A tenth of a percent is below anything deliberate.
                var changedT = Math.Abs(tOut - tIn) / tIn > 1e-3;
                var changedP = Math.Abs(pOut - pIn) / pIn > 1e-3;

                if (changedT || changedP) continue;

                // An evaporator or a condenser sitting on the saturation line does its whole job at
                // constant temperature and pressure: what moves is the vapour fraction. Reporting
                // one of those as ineffective would be exactly wrong.
                if (ChangedPhase(inlet, outlet)) continue;

                findings.Add(new Finding(FlowsheetCodes.UnitHadNoEffect, DiagnosticSeverity.Warning,
                    TagOf(obj),
                    L10n.T("This {0} left its outlet at the same temperature and pressure as its inlet, so it didn't do anything.", graphic.ObjectType),
                    L10n.T("Its calculation mode probably does not read the specification you set: a cooler given an outlet temperature still needs CalcMode = OutletTemperature. Check the mode, then the value.")));
            }
        }

        /// <summary>
        /// Results that a real process could not produce: heat flowing the wrong way, pressure
        /// moving the wrong way, a column below its minimum reflux.
        /// </summary>
        /// <remarks>
        /// The solver is happy to compute a heater with a negative duty; it is arithmetic. A
        /// student is not, and these findings say so before the report is handed in. They are
        /// warnings: the numbers are consistent, they are just not what the equipment is for.
        /// </remarks>
        private static void DiagnosePlausibility(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active || !obj.Calculated) continue;

                var tag = TagOf(obj);

                switch (graphic.ObjectType)
                {
                    case ObjectType.Heater:
                    case ObjectType.Cooler:
                        CheckHeatDirection(flowsheet, obj, tag, graphic.ObjectType == ObjectType.Heater, findings);
                        break;
                    case ObjectType.Pump:
                        CheckPumpInlet(flowsheet, obj, tag, findings);
                        CheckPressureDirection(flowsheet, obj, tag, graphic.ObjectType, findings);
                        break;
                    case ObjectType.Compressor:
                    case ObjectType.Expander:
                    case ObjectType.Valve:
                        CheckPressureDirection(flowsheet, obj, tag, graphic.ObjectType, findings);
                        break;
                    case ObjectType.HeatExchanger:
                        CheckHeatExchanger(flowsheet, obj, tag, findings);
                        break;
                    case ObjectType.ShortcutColumn:
                        CheckShortcutReflux(obj, tag, findings);
                        break;
                    case ObjectType.Mixer:
                        CheckMixerPressures(flowsheet, obj, tag, findings);
                        break;
                    case ObjectType.MaterialStream:
                        CheckFreezing(obj as IMaterialStream, tag, findings);
                        break;
                }
            }
        }

        private static void CheckHeatDirection(IFlowsheet flowsheet, ISimulationObject obj, string tag, bool heater, List<Finding> findings)
        {
            var inlet = FirstAttached(flowsheet, obj.GraphicObject.InputConnectors, ConType.ConIn);
            var outlet = FirstAttached(flowsheet, obj.GraphicObject.OutputConnectors, ConType.ConOut);
            if (inlet == null || outlet == null) return;

            double tIn, tOut;
            try { tIn = inlet.GetTemperature(); tOut = outlet.GetTemperature(); }
            catch (Exception) { return; }
            if (tIn <= 0.0 || tOut <= 0.0) return;

            // A phase change at constant temperature is not a wrong direction; only a real drop or
            // rise counts, and a hundredth of a percent is below anything deliberate.
            if (Math.Abs(tOut - tIn) / tIn < 1e-4) return;

            var wrong = heater ? tOut < tIn : tOut > tIn;
            if (!wrong) return;

            var change = (tOut - tIn).ToString("G4", CultureInfo.InvariantCulture);
            if (heater)
            {
                findings.Add(new Finding(FlowsheetCodes.HeaterCooled, DiagnosticSeverity.Warning, tag,
                    L10n.T("This heater lowered the temperature of its stream by {0} K.", change.TrimStart('-')),
                    L10n.T("A heater adds heat, so its duty is positive and its outlet temperature is above its inlet. A negative duty, or an outlet temperature below the inlet, calls for a cooler.")));
            }
            else
            {
                findings.Add(new Finding(FlowsheetCodes.CoolerHeated, DiagnosticSeverity.Warning, tag,
                    L10n.T("This cooler raised the temperature of its stream by {0} K.", change),
                    L10n.T("A cooler removes heat, so its duty is positive and its outlet temperature is below its inlet. An outlet temperature above the inlet calls for a heater.")));
            }
        }

        /// <summary>
        /// A pump whose feed is partly vapour. A feed with no liquid at all stops the solve and is
        /// reported from the exception instead.
        /// </summary>
        private static void CheckPumpInlet(IFlowsheet flowsheet, ISimulationObject obj, string tag, List<Finding> findings)
        {
            var inlet = FirstAttached(flowsheet, obj.GraphicObject.InputConnectors, ConType.ConIn);
            if (inlet == null) return;

            double vapour;
            try { vapour = inlet.GetPhase("Vapor").Properties.molarfraction.GetValueOrDefault(); }
            catch (Exception) { return; }
            if (double.IsNaN(vapour) || vapour <= 0.001) return;

            findings.Add(new Finding(FlowsheetCodes.PumpVaporInlet, DiagnosticSeverity.Warning, tag,
                L10n.T("Its feed is {0} mol% vapour; the head and the power were computed from the liquid part alone.", (vapour * 100.0).ToString("0.#")),
                L10n.T("Cool or pressurise the feed until it is all liquid, or take the pump feed from the liquid product of a separator.")));
        }

        private static void CheckPressureDirection(IFlowsheet flowsheet, ISimulationObject obj, string tag, ObjectType type, List<Finding> findings)
        {
            var inlet = FirstAttached(flowsheet, obj.GraphicObject.InputConnectors, ConType.ConIn);
            var outlet = FirstAttached(flowsheet, obj.GraphicObject.OutputConnectors, ConType.ConOut);
            if (inlet == null || outlet == null) return;

            double pIn, pOut;
            try { pIn = inlet.GetPressure(); pOut = outlet.GetPressure(); }
            catch (Exception) { return; }
            if (pIn <= 0.0 || pOut <= 0.0) return;
            if (Math.Abs(pOut - pIn) / pIn < 1e-4) return;

            var raises = type == ObjectType.Pump || type == ObjectType.Compressor;
            var wrong = raises ? pOut < pIn : pOut > pIn;
            if (!wrong) return;

            var what = type.ToString().ToLowerInvariant();
            var fix = raises
                ? L10n.T("A {0} raises the pressure; its outlet pressure or pressure increase must be above the inlet pressure. To lower a pressure, use a valve or an expander.", what)
                : "A " + (type == ObjectType.Valve ? "valve" : "expander") + " lowers the pressure; its outlet pressure or pressure drop " +
                  "must leave the outlet below the inlet. To raise a pressure, use a pump or a compressor.";

            findings.Add(new Finding(FlowsheetCodes.PressureWrongDirection, DiagnosticSeverity.Warning, tag,
                L10n.T("This {0} took the pressure from {1} Pa to {2} Pa, the wrong way for this equipment.", what, pIn.ToString("G5", CultureInfo.InvariantCulture), pOut.ToString("G5", CultureInfo.InvariantCulture)),
                fix));
        }

        private static void CheckHeatExchanger(IFlowsheet flowsheet, ISimulationObject obj, string tag, List<Finding> findings)
        {
            var graphic = obj.GraphicObject;
            var inlets = AttachedStreams(flowsheet, graphic.InputConnectors, ConType.ConIn).Take(2).ToList();
            var outlets = AttachedStreams(flowsheet, graphic.OutputConnectors, ConType.ConOut).Take(2).ToList();
            if (inlets.Count < 2 || outlets.Count < 2) return;

            double t1In, t2In, t1Out, t2Out;
            try
            {
                t1In = inlets[0].GetTemperature(); t2In = inlets[1].GetTemperature();
                t1Out = outlets[0].GetTemperature(); t2Out = outlets[1].GetTemperature();
            }
            catch (Exception) { return; }
            if (t1In <= 0.0 || t2In <= 0.0 || t1Out <= 0.0 || t2Out <= 0.0) return;

            // Port i in feeds port i out. The hotter inlet is the hot side.
            var hotIn = t1In >= t2In ? t1In : t2In;
            var hotOut = t1In >= t2In ? t1Out : t2Out;
            var coldIn = t1In >= t2In ? t2In : t1In;
            var coldOut = t1In >= t2In ? t2Out : t1Out;

            const double tolerance = 0.01;

            if (hotOut > hotIn + tolerance || coldOut < coldIn - tolerance)
            {
                findings.Add(new Finding(FlowsheetCodes.HeatExchangerHeatFlowReversed, DiagnosticSeverity.Warning, tag,
                    L10n.T("The hot side left hotter than it came in, or the cold side left colder: heat flowed from the cold side to the hot side."),
                    L10n.T("Heat flows from hot to cold on its own. Check which outlet temperature you specified and on which side; a specified duty must be positive.")));
                return;
            }

            if (hotOut < coldIn - tolerance || coldOut > hotIn + tolerance)
            {
                findings.Add(new Finding(FlowsheetCodes.HeatExchangerTemperatureCross, DiagnosticSeverity.Warning, tag,
                    L10n.T("An outlet crossed the other side's inlet: hot outlet {0} K against cold inlet {1} K, cold outlet {2} K against hot inlet {3} K.", hotOut.ToString("G5", CultureInfo.InvariantCulture), coldIn.ToString("G5", CultureInfo.InvariantCulture), coldOut.ToString("G5", CultureInfo.InvariantCulture), hotIn.ToString("G5", CultureInfo.InvariantCulture)),
                    L10n.T("An exchanger can't cool the hot side below the cold inlet, or heat the cold side above the hot inlet. Relax the specified outlet temperature or the duty, or check the flow rates.")));
            }
        }

        private static void CheckShortcutReflux(ISimulationObject obj, string tag, List<Finding> findings)
        {
            var rMin = FieldNum(obj, "m_Rmin");
            var r = FieldNum(obj, "m_refluxratio");
            if (!rMin.HasValue || !r.HasValue) return;
            if (rMin.Value <= 0.0 || double.IsNaN(rMin.Value) || double.IsInfinity(rMin.Value)) return;
            if (r.Value >= rMin.Value) return;

            findings.Add(new Finding(FlowsheetCodes.ColumnRefluxBelowMinimum, DiagnosticSeverity.Warning, tag,
                L10n.T("The reflux ratio {0} is below the minimum of {1} that Underwood computes for this separation.", r.Value.ToString("G4", CultureInfo.InvariantCulture), rMin.Value.ToString("G4", CultureInfo.InvariantCulture)),
                L10n.T("Below the minimum reflux the separation is impossible with any number of stages. Use 1.2 to 1.5 times the minimum.")));
        }

        private static void CheckMixerPressures(IFlowsheet flowsheet, ISimulationObject obj, string tag, List<Finding> findings)
        {
            var pressures = new List<double>();
            foreach (var inlet in AttachedStreams(flowsheet, obj.GraphicObject.InputConnectors, ConType.ConIn))
            {
                double p, w;
                try { p = inlet.GetPressure(); w = inlet.GetMassFlow(); } catch (Exception) { continue; }
                if (p > 0.0 && w > 0.0) pressures.Add(p);
            }
            if (pressures.Count < 2) return;

            var min = pressures.Min();
            var max = pressures.Max();
            if ((max - min) / max < 0.10) return;

            findings.Add(new Finding(FlowsheetCodes.MixerPressureMismatch, DiagnosticSeverity.Info, tag,
                L10n.T("The inlets arrive between {0} Pa and {1} Pa; the outlet takes the {2}.", min.ToString("G5", CultureInfo.InvariantCulture), max.ToString("G5", CultureInfo.InvariantCulture), Text(obj, "PressureCalculation").ToLowerInvariant()),
                L10n.T("Streams mix at one pressure. If the drop surprises you, put a valve on the high-pressure inlet or a pump on the low-pressure one, so the mixing pressure is a decision and not an accident.")));
        }

        private static void CheckFreezing(IMaterialStream stream, string tag, List<Finding> findings)
        {
            if (stream == null) return;

            double t, liquidFraction, solidFraction, massFlow;
            try
            {
                t = stream.GetTemperature();
                massFlow = stream.GetMassFlow();
                liquidFraction = stream.Phases[1].Properties.molarfraction.GetValueOrDefault();
                solidFraction = stream.Phases[7].Properties.molarfraction.GetValueOrDefault();
            }
            catch (Exception) { return; }

            if (t <= 0.0 || massFlow <= 0.0) return;
            if (liquidFraction < 0.5 || solidFraction > 1e-6) return;

            // The main liquid compound, by mole fraction in the liquid.
            ICompound main = null;
            try
            {
                main = stream.Phases[1].Compounds.Values
                    .OrderByDescending(c => c.MoleFraction.GetValueOrDefault())
                    .FirstOrDefault();
            }
            catch (Exception) { return; }
            if (main == null || main.MoleFraction.GetValueOrDefault() < 0.5) return;

            double fusion;
            try { fusion = main.ConstantProperties.TemperatureOfFusion; } catch (Exception) { return; }
            if (fusion <= 0.0 || double.IsNaN(fusion)) return;

            // Freezing-point depression by the other compounds is real; only a clear margin counts.
            if (t > fusion - 1.0) return;

            findings.Add(new Finding(FlowsheetCodes.TemperatureBelowFreezing, DiagnosticSeverity.Info, tag,
                L10n.T("This liquid is at {0} K, below the melting point of {1} ({2} K).", t.ToString("G5", CultureInfo.InvariantCulture), main.ConstantProperties.Name, fusion.ToString("G5", CultureInfo.InvariantCulture)),
                L10n.T("The property package does not model solids, so it reports a supercooled liquid where ice or a solid would form. Check the temperature, or expect a solid there.")));
        }

        /// <summary>Whether the vapour fraction moved between the two streams.</summary>
        private static bool ChangedPhase(IMaterialStream inlet, IMaterialStream outlet)
        {
            try
            {
                var vIn = inlet.Phases[2].Properties.molarfraction.GetValueOrDefault();
                var vOut = outlet.Phases[2].Properties.molarfraction.GetValueOrDefault();
                return Math.Abs(vOut - vIn) > 1e-4;
            }
            catch (Exception)
            {
                // No vapour phase to read is not evidence either way, and a false blocker costs
                // more than a missed warning.
                return true;
            }
        }

        /// <summary>The stream attached to the first port of the given kind.</summary>
        private static IMaterialStream FirstAttached(IFlowsheet flowsheet,
            IEnumerable<IConnectionPoint> ports, ConType kind)
        {
            return AttachedStreams(flowsheet, ports, kind).FirstOrDefault();
        }

        /// <summary>The material streams attached to ports of the given kind, in port order.</summary>
        private static IEnumerable<IMaterialStream> AttachedStreams(IFlowsheet flowsheet,
            IEnumerable<IConnectionPoint> ports, ConType kind)
        {
            foreach (var port in ports.Where(p => p.IsAttached && p.Type == kind))
            {
                var connector = port.AttachedConnector;
                if (connector == null) continue;

                var other = kind == ConType.ConIn ? connector.AttachedFrom : connector.AttachedTo;
                if (other == null) continue;

                ISimulationObject stream;
                if (!flowsheet.SimulationObjects.TryGetValue(other.Name, out stream)) continue;

                var material = stream as IMaterialStream;
                if (material != null) yield return material;
            }
        }

        private static void DiagnoseResults(IFlowsheet flowsheet, List<Finding> findings)
        {
            foreach (var obj in flowsheet.SimulationObjects.Values)
            {
                var graphic = obj.GraphicObject;
                if (graphic == null || !graphic.Active) continue;
                if (graphic.ObjectType != ObjectType.MaterialStream) continue;

                var stream = obj as IMaterialStream;
                if (stream == null || !obj.Calculated) continue;

                double massFlow;
                try { massFlow = stream.GetMassFlow(); }
                catch (Exception) { continue; }

                var tag = TagOf(obj);

                if (double.IsNaN(massFlow) || double.IsInfinity(massFlow))
                {
                    findings.Add(new Finding(FlowsheetCodes.StreamNotFinite, DiagnosticSeverity.Blocker, tag,
                        L10n.T("This stream carries a flow that is not a finite number."),
                        L10n.T("Something upstream produced an invalid result; start at the first unconverged unit.")));
                    continue;
                }

                if (massFlow < 0.0)
                {
                    // Mass cannot flow backwards. A negative rate means a specification is taking
                    // more out of a unit than goes into it.
                    findings.Add(new Finding(FlowsheetCodes.NegativeFlow, DiagnosticSeverity.Warning, tag,
                        L10n.T("This stream carries a negative flow of {0} kg/s.", massFlow.ToString("G4", CultureInfo.InvariantCulture)),
                        L10n.T("A split ratio or a component recovery upstream is taking out more than comes in.")));
                    continue;
                }

                if (massFlow <= 0.0) continue;

                double t, p;
                try { t = stream.GetTemperature(); p = stream.GetPressure(); }
                catch (Exception) { continue; }

                if (t <= 0.0 || p <= 0.0 || double.IsNaN(t) || double.IsNaN(p))
                {
                    findings.Add(new Finding(FlowsheetCodes.StateNotPhysical, DiagnosticSeverity.Blocker, tag,
                        L10n.T("This stream was solved to {0} K and {1} Pa.", t.ToString("G5", CultureInfo.InvariantCulture), p.ToString("G5", CultureInfo.InvariantCulture)),
                        L10n.T("Absolute temperature and pressure are positive. A pressure drop larger than the inlet pressure, or a duty the stream cannot absorb, drives the state below zero; check the unit upstream.")));
                }
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static IReadOnlyList<Finding> Order(List<Finding> findings)
        {
            return findings
                .OrderByDescending(f => (int)f.Severity)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.ObjectTag, StringComparer.Ordinal)
                .ToList()
                .AsReadOnly();
        }

        private static string TagOf(ISimulationObject obj)
        {
            return obj.GraphicObject != null && !string.IsNullOrEmpty(obj.GraphicObject.Tag)
                ? obj.GraphicObject.Tag
                : obj.Name;
        }

        private static object Prop(object target, string name)
        {
            if (target == null) return null;
            var property = target.GetType().GetProperty(name,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
            if (property == null) return null;
            try { return property.GetValue(target, null); } catch (Exception) { return null; }
        }

        private static string Text(object target, string name)
        {
            var value = Prop(target, name);
            return value == null ? "" : value.ToString();
        }

        private static double? Num(object target, string name)
        {
            double value;
            return TryDouble(Prop(target, name), out value) ? value : (double?)null;
        }

        private static double? FieldNum(object target, string name)
        {
            if (target == null) return null;
            var field = target.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
            if (field == null) return null;
            double value;
            try { return TryDouble(field.GetValue(target), out value) ? value : (double?)null; }
            catch (Exception) { return null; }
        }

        private static bool TryDouble(object value, out double result)
        {
            result = 0;
            if (value == null || value is string) return false;
            try { result = Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch (Exception) { return false; }
            return !double.IsNaN(result) && !double.IsInfinity(result);
        }

        private static Exception Innermost(Exception error)
        {
            while (error.InnerException != null) error = error.InnerException;
            return error;
        }

        /// <summary>The tag of the object an exception names, empty when it names none.</summary>
        private static string OwnerOf(IFlowsheet flowsheet, Exception error)
        {
            var text = error.ToString();

            // Solver exceptions are raised inside an object's own Calculate and carry its tag in
            // the message. Matching longest-first keeps "V-01" from claiming "V-011"'s error.
            var candidates = flowsheet.SimulationObjects.Values
                .Select(TagOf)
                .Where(t => !string.IsNullOrEmpty(t))
                .OrderByDescending(t => t.Length);

            foreach (var tag in candidates)
            {
                if (text.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0) return tag;
            }

            return "";
        }
    }
}
