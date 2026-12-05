using System;
using System.Collections.Generic;
using DWSIM.Localization;

namespace DWSIM.Automation.FluentAPI.Diagnostics
{
    /// <summary>The longer story behind a diagnostic code, written for someone learning the subject.</summary>
    public sealed class FindingExplanation
    {
        public FindingExplanation(string code, string title, string meaning, string why, string howToFix, string learnMore)
        {
            Code = code;
            Title = title;
            Meaning = meaning;
            Why = why;
            HowToFix = howToFix;
            LearnMore = learnMore ?? "";
        }

        /// <summary>The code this explains, e.g. <c>FEED_NO_TEMPERATURE</c>.</summary>
        public string Code { get; }

        /// <summary>A short human title, e.g. <c>Feed without a temperature</c>.</summary>
        public string Title { get; }

        /// <summary>What the finding means, in one or two sentences.</summary>
        public string Meaning { get; }

        /// <summary>Why it happens: the concept a student is missing, or the habit that causes it.</summary>
        public string Why { get; }

        /// <summary>How to fix it, step by step where it helps.</summary>
        public string HowToFix { get; }

        /// <summary>
        /// A page of the tutorials site, relative to the language root, e.g.
        /// <c>beginner/01-your-first-simulation.html</c>. See <see cref="FindingExplanations.LearnMoreUrl"/>.
        /// </summary>
        public string LearnMore { get; }
    }

    /// <summary>
    /// Explains every diagnostic code in words a student can act on: what it means, why it
    /// happens, how to fix it, and where to read more.
    /// </summary>
    /// <remarks>
    /// The one-line <see cref="Finding.Message"/> says what is wrong with this object right now.
    /// The explanation says what the code means in general, which is what a student needs the
    /// first time they meet it and what an instructor wants to point at. The two are kept apart so
    /// the finding stays short and the explanation can afford a paragraph.
    /// </remarks>
    public static class FindingExplanations
    {
        /// <summary>Where the tutorials site lives; language and page are appended.</summary>
        public const string TutorialsRoot = "https://dwsim.org/tutorials/";

        /// <summary>The page every code is listed on, so a code without a page of its own still links somewhere.</summary>
        public const string CataloguePage = "reference/diagnostics.html";

        /// <summary>
        /// The explanation for a code. Never null: a code without a written explanation gets one
        /// built from its one-line description, so a caller can always render something.
        /// </summary>
        public static FindingExplanation For(string code)
        {
            FindingExplanation explanation;
            if (!string.IsNullOrEmpty(code) && All.TryGetValue(code, out explanation)) return explanation;

            string summary;
            if (string.IsNullOrEmpty(code) || !(FlowsheetCodes.All.TryGetValue(code, out summary) || DiagnosticCodes.All.TryGetValue(code, out summary)))
                summary = L10n.T("A description isn't available for this code.");

            return new FindingExplanation(code ?? "", Titleise(code), summary,
                L10n.T("This code doesn't have a written explanation yet."),
                L10n.T("Follow the fix on the finding itself."),
                CataloguePage + "#" + (code ?? "").ToLowerInvariant());
        }

        /// <summary>The explanation for a finding; see <see cref="For(string)"/>.</summary>
        public static FindingExplanation For(Finding finding)
        {
            return For(finding == null ? "" : finding.Code);
        }

        /// <summary>
        /// The absolute URL of the page to read about a code, in the given language of the
        /// tutorials site (<c>en</c> or <c>pt-BR</c>). A language the site does not have falls
        /// back to English.
        /// </summary>
        public static string LearnMoreUrl(string code, string language = "en")
        {
            var explanation = For(code);
            var page = string.IsNullOrEmpty(explanation.LearnMore)
                ? CataloguePage + "#" + explanation.Code.ToLowerInvariant()
                : explanation.LearnMore;
            return TutorialsRoot + Localise(page, language);
        }

        /// <summary>The URL of the catalogue entry for a code, whatever its own page is.</summary>
        public static string CatalogueUrl(string code, string language = "en")
        {
            return TutorialsRoot + Localise(CataloguePage + "#" + (code ?? "").ToLowerInvariant(), language);
        }

        /// <summary>
        /// The Portuguese site keeps its own page names, so an English path is translated before
        /// the language root is put in front of it. Anchors are the codes, the same on both sites.
        /// </summary>
        private static readonly IReadOnlyDictionary<string, string> PortuguesePages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "beginner/01-your-first-simulation.html", "iniciante/01-sua-primeira-simulacao.html" },
            { "beginner/02-mixer-basics.html", "iniciante/02-misturador-basico.html" },
            { "beginner/03-heater-cooler.html", "iniciante/03-aquecedor-resfriador.html" },
            { "beginner/04-simple-flash-drum.html", "iniciante/04-vaso-flash-simples.html" },
            { "intermediate/01-distillation-column.html", "intermediario/01-coluna-destilacao.html" },
            { "intermediate/02-heat-exchanger-design.html", "intermediario/02-projeto-trocador-calor.html" },
            { "intermediate/03-reaction-systems.html", "intermediario/03-sistemas-reacao.html" },
            { "intermediate/04-recycle-loops.html", "intermediario/04-loops-reciclo.html" },
            { "intermediate/05-phase-envelope.html", "intermediario/05-envelope-fases.html" },
            { "reference/property-packages-guide.html", "referencia/guia-pacotes-termodinamicos.html" },
            { "advanced/01-refrigeration-cycle.html", "avancado/01-ciclo-refrigeracao.html" },
            { "advanced/02-ammonia-synthesis.html", "avancado/02-sintese-amonia.html" },
            { "advanced/03-benzene-toluene-separation.html", "avancado/03-separacao-benzeno-tolueno.html" },
            { "advanced/04-natural-gas-processing.html", "avancado/04-processamento-gas-natural.html" },
            { "advanced/05-ethanol-plant.html", "avancado/05-planta-etanol.html" },
            { "advanced/07-methanol-synthesis.html", "avancado/07-sintese-metanol.html" },
            { "features/index.html", "funcionalidades/index.html" },
            { "fundamentals/index.html", "fundamentos/index.html" },
            { "fundamentals/01-streams-state-and-balances.html", "fundamentos/01-correntes-estado-balancos.html" },
            { "fundamentals/02-degrees-of-freedom.html", "fundamentos/02-graus-de-liberdade.html" },
            { "fundamentals/03-recycles-and-convergence.html", "fundamentos/03-reciclos-e-convergencia.html" },
            { "fundamentals/04-choosing-a-thermodynamic-model.html", "fundamentos/04-escolhendo-o-modelo-termodinamico.html" },
            { "fundamentals/05-units-and-numbers.html", "fundamentos/05-unidades-e-numeros.html" },
            { "fundamentals/06-common-mistakes.html", "fundamentos/06-erros-comuns.html" },
            { "fundamentals/07-the-learning-tools.html", "fundamentos/07-as-ferramentas-de-aprendizado.html" },
            { "reference/troubleshooting.html", "referencia/solucao-problemas.html" },
            { CataloguePage, "referencia/diagnosticos.html" }
        };

        /// <summary>Puts the language root in front of an English page path, translating the path for the Portuguese site.</summary>
        public static string Localise(string page, string language)
        {
            if (string.IsNullOrEmpty(language) || !language.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                return "en/" + page;

            var hash = page.IndexOf('#');
            var path = hash < 0 ? page : page.Substring(0, hash);
            var anchor = hash < 0 ? "" : page.Substring(hash);

            string translated;
            return PortuguesePages.TryGetValue(path, out translated)
                ? "pt-BR/" + translated + anchor
                : "en/" + page;
        }

        private static string Titleise(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            var words = code.ToLowerInvariant().Split('_');
            words[0] = char.ToUpperInvariant(words[0][0]) + words[0].Substring(1);
            return string.Join(" ", words);
        }

        private static FindingExplanation Entry(string code, string title, string meaning, string why, string fix, string learnMore = null)
        {
            return new FindingExplanation(code, title, meaning, why, fix, learnMore ?? CataloguePage + "#" + code.ToLowerInvariant());
        }

        /// <summary>Every written explanation, by code.</summary>
        public static readonly IReadOnlyDictionary<string, FindingExplanation> All = Build();

        private static IReadOnlyDictionary<string, FindingExplanation> Build()
        {
            var list = new List<FindingExplanation>
            {
                // ── Setup ──────────────────────────────────────────────────────
                Entry(FlowsheetCodes.EmptyFlowsheet, L10n.T("Empty flowsheet"),
                    L10n.T("There isn't anything on the flowsheet to solve."),
                    L10n.T("A simulation is a set of streams and unit operations connected in the order the material flows. Until at least one stream exists there isn't anything for the solver to compute."),
                    L10n.T("Add the compounds, choose a property package, then insert a material stream and the first unit operation."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.NoCompounds, L10n.T("No compounds"),
                    L10n.T("The flowsheet doesn't have any chemical compounds, so the streams can't carry any material."),
                    L10n.T("Every stream is a mixture of the compounds selected for the flowsheet. Compositions, flows and properties all refer to that list, so it has to exist before anything else."),
                    L10n.T("Open the simulation settings and add the compounds. Add every species that appears anywhere in the process, including products of reactions."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.NoPropertyPackage, L10n.T("No property package"),
                    L10n.T("The flowsheet doesn't have a thermodynamic model, so streams can't be flashed and properties can't be computed."),
                    L10n.T("A property package is the set of equations that turns temperature, pressure and composition into phases, enthalpies, densities and everything else. Without one the simulator cannot say whether a stream is liquid or vapour."),
                    L10n.T("Add a property package in the simulation settings. The choice depends on the compounds and the conditions: an equation of state such as Peng-Robinson for hydrocarbons and gases, an activity coefficient model such as NRTL or UNIQUAC for polar liquids at low pressure, Steam Tables for water only."),
                    "reference/property-packages-guide.html"),

                Entry(FlowsheetCodes.DuplicateTag, L10n.T("Duplicate tag"),
                    L10n.T("Two or more objects have the same name."),
                    L10n.T("Names are how adjusts, specifications, scripts and the automation tools refer to an object. When two objects share one, whichever is found first wins and the other is unreachable by name."),
                    L10n.T("Rename the objects so every tag is unique. A prefix per equipment type (H-101, P-201) keeps them tidy."),
                    null),

                // ── Connectivity ───────────────────────────────────────────────
                Entry(FlowsheetCodes.StreamDangling, L10n.T("Dangling stream"),
                    L10n.T("A stream is not connected to anything at either end."),
                    L10n.T("A stream only has meaning as the inlet or outlet of a unit operation. One that doesn't touch anything is not part of the process; it is a leftover from an edit, or a stream that was meant to be connected and was not."),
                    L10n.T("Drag the stream onto a port of the unit it belongs to, or delete it. A feed is connected at its outlet only; a product at its inlet only."),
                    "beginner/02-mixer-basics.html"),

                Entry(FlowsheetCodes.UnitUnconnected, L10n.T("Unconnected unit operation"),
                    L10n.T("A unit operation doesn't have a stream attached to any of its ports."),
                    L10n.T("The solver walks from the feeds through the units in flow order. A unit without connections is not on any path, so it never receives anything to compute."),
                    L10n.T("Connect an inlet stream and an outlet stream, or remove the unit."),
                    "beginner/02-mixer-basics.html"),

                Entry(FlowsheetCodes.UnitNoFeed, L10n.T("Unit without a feed"),
                    L10n.T("A unit operation has an outlet but doesn't have an inlet stream."),
                    L10n.T("A unit transforms what enters it. Without an inlet there isn't any material, temperature or composition to work from, so the outlet cannot be computed."),
                    L10n.T("Connect a material stream to one of the inlet ports. If the unit is the first in the process, that stream is a feed and you specify it by hand."),
                    "beginner/02-mixer-basics.html"),

                Entry(FlowsheetCodes.UnitNoProduct, L10n.T("Unit without a product"),
                    L10n.T("A unit operation has an inlet but doesn't have an outlet stream."),
                    L10n.T("The result of the unit is written to its outlet streams. Without one attached the result doesn't have anywhere to go, and the units downstream don't have anything to read."),
                    L10n.T("Connect a material stream to the outlet port. A separator needs one outlet per phase it produces."),
                    "beginner/02-mixer-basics.html"),

                // ── Feeds ──────────────────────────────────────────────────────
                Entry(FlowsheetCodes.FeedNoPressure, L10n.T("Feed without a pressure"),
                    L10n.T("A feed stream doesn't have a pressure, so its state cannot be computed."),
                    L10n.T("A feed is where you tell the simulator what enters the process. Its state needs two intensive variables, and pressure is one of them in almost every specification pair."),
                    L10n.T("Open the stream and enter its pressure. Remember it is absolute: 1 atm is 101325 Pa, and a gauge reading of 0 means 1 atm."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.FeedNoTemperature, L10n.T("Feed without a temperature"),
                    L10n.T("A feed stream is specified by temperature and doesn't have one."),
                    L10n.T("With temperature and pressure the simulator runs a flash and finds the phases, the enthalpy and every other property. Without the temperature it cannot start."),
                    L10n.T("Enter the temperature, or change the specification to pressure and vapour fraction if what you know is that the feed is a saturated liquid or vapour."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.FeedNoFlow, L10n.T("Feed without a flow"),
                    L10n.T("A feed stream doesn't carry any material, so everything downstream of it is empty."),
                    L10n.T("Flow is the extensive variable of a stream. The state (temperature, pressure, composition) says what the material is; the flow says how much of it. Zero flow gives zero duties and zero products everywhere downstream, without any error."),
                    L10n.T("Enter a mass, molar or volumetric flow. One basis is enough; the others follow."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.FeedNoComposition, L10n.T("Feed without a composition"),
                    L10n.T("Every compound in a feed stream is at zero."),
                    L10n.T("The composition says which compounds the stream carries and in what proportion. All zeros means there isn't any material at all, so the flash doesn't have anything to work with."),
                    L10n.T("Open the stream, choose a basis (mole or mass fractions, or flows per compound) and enter the composition. The fractions are normalised to sum to 1."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.FeedCompositionNotNormalised, L10n.T("Composition does not sum to 1"),
                    L10n.T("The mole fractions of a feed do not add up to 1."),
                    L10n.T("Fractions are relative amounts, so they have to sum to one. This usually happens after editing one compound without adjusting the others, or after entering percentages where fractions were expected."),
                    L10n.T("Re-enter the composition and let the editor normalise it, or enter flows per compound instead and let the simulator compute the fractions."),
                    "beginner/01-your-first-simulation.html"),

                Entry(FlowsheetCodes.VaporFractionOutOfRange, L10n.T("Vapour fraction outside 0 to 1"),
                    L10n.T("A feed is specified by a vapour fraction below 0 or above 1."),
                    L10n.T("The vapour fraction is the mole fraction of the stream that is vapour: 0 for a saturated liquid, 1 for a saturated vapour, anything between for a two-phase mixture. Values outside that range don't have any physical meaning, and 50 was probably meant as 0.5."),
                    L10n.T("Enter a value between 0 and 1. If the feed is a subcooled liquid or a superheated vapour, specify temperature and pressure instead."),
                    "beginner/04-simple-flash-drum.html"),

                // ── Specifications ─────────────────────────────────────────────
                Entry(FlowsheetCodes.SpecMissing, L10n.T("Missing specification"),
                    L10n.T("A unit operation is in a calculation mode that reads a value you have not given."),
                    L10n.T("Each unit has degrees of freedom: the number of values you must supply before it can be solved. The calculation mode decides which values those are. A heater in Outlet Temperature mode needs the outlet temperature; the same heater in Heat Added mode needs the duty instead. Setting a value the mode does not read leaves the real specification empty."),
                    L10n.T("Open the editor, look at the calculation mode, and fill in the values listed for it. If you know a different value, change the mode to the one that reads it. The Degrees of Freedom panel lists every slot per object."),
                    "beginner/03-heater-cooler.html"),

                Entry(FlowsheetCodes.EfficiencyOutOfRange, L10n.T("Efficiency outside 0 to 100 %"),
                    L10n.T("A pump, compressor, expander, heater or cooler has an efficiency at or below 0 % or above 100 %."),
                    L10n.T("Efficiency compares the real duty with the ideal one. It is entered in percent, so 75 means 75 %. Entering 0.75 gives an almost useless machine, and 0 makes it divide by zero."),
                    L10n.T("Enter the efficiency as a percentage between 0 and 100. Typical values: 70 to 85 % for pumps and compressors, 100 % for a heater whose losses you ignore."),
                    null),

                Entry(FlowsheetCodes.SplitterRatiosNotNormalised, L10n.T("Split ratios do not sum to 1"),
                    L10n.T("The split ratios of a splitter do not add up to 1 over its connected outlets."),
                    L10n.T("A splitter divides one stream into several with the same state and composition. The ratios are the fractions of the feed flow going to each outlet, so they have to sum to one; otherwise mass is created or lost."),
                    L10n.T("Set one ratio per connected outlet, between 0 and 1, adding up to 1. If you know a flow instead, switch the splitter to a flow specification mode."),
                    "beginner/02-mixer-basics.html"),

                Entry(FlowsheetCodes.ReactorNoReactions, L10n.T("Reactor without reactions"),
                    L10n.T("A reactor doesn't have a reaction set, or its set doesn't have an active reaction."),
                    L10n.T("A reactor is a flash with chemistry. The chemistry lives in the reaction manager: each reaction has stoichiometry and a conversion, an equilibrium constant or a rate. The reactor only points at a set of those reactions. Without the set it is an expensive pipe."),
                    L10n.T("Create the reactions in the reaction manager, add them to a reaction set, and select that set on the reactor. Check that the reaction type matches the reactor type: conversion reactions for a conversion reactor, kinetic ones for a CSTR or PFR."),
                    "intermediate/03-reaction-systems.html"),

                // ── Logical objects ────────────────────────────────────────────
                Entry(FlowsheetCodes.RecycleNoEstimate, L10n.T("Recycle without an estimate"),
                    L10n.T("A recycle block starts iterating from an empty stream."),
                    L10n.T("A recycle breaks a loop: the solver guesses the recycled stream, solves the loop, compares the result with the guess and repeats until they agree. Starting from zero flow is a poor guess, so the loop takes many iterations, and on a sensitive process it may never settle."),
                    L10n.T("Solve the flowsheet once without the recycle stream to see roughly what comes back, then enter those values on the recycle outlet. Even a rough estimate cuts the iterations sharply."),
                    "intermediate/04-recycle-loops.html"),

                Entry(FlowsheetCodes.LogicalTargetMissing, L10n.T("Adjust or specification without a target"),
                    L10n.T("An adjust or a specification block does not name both the variable it reads and the one it writes."),
                    L10n.T("An adjust changes one variable (the manipulated one) until another (the controlled one) reaches a set-point. A specification block copies a value from a source to a target through an expression. Either one with a side missing simply doesn't do anything, and the solver does not complain."),
                    L10n.T("Open the block and select both objects and both properties. For an adjust, also set the set-point and sensible bounds for the manipulated variable."),
                    "intermediate/04-recycle-loops.html"),

                // ── Solve ──────────────────────────────────────────────────────
                Entry(FlowsheetCodes.SolverException, L10n.T("Solver exception"),
                    L10n.T("A unit operation raised an error while being calculated."),
                    L10n.T("The message comes from the unit itself and names what it could not do: a flash that did not converge, a pressure that went negative, a specification it cannot meet. The cause is usually one step upstream, in the feed or the specification of that unit."),
                    L10n.T("Read the message, open the unit it names, and check its specification against its feed. Solve the flowsheet up to that unit and look at the inlet stream: is it in the phase and at the conditions you expected?"),
                    "reference/troubleshooting.html"),

                Entry(FlowsheetCodes.InfiniteLoop, L10n.T("Loop without a recycle"),
                    L10n.T("The solver found a cycle of units it cannot order."),
                    L10n.T("A sequential-modular solver computes units one after another, each from its inlets. When a unit's inlet depends on its own outlet, through a loop, there isn't a first unit to start from. A recycle block tears the loop by supplying a guess for one stream."),
                    L10n.T("Insert a Recycle block on one stream of the loop, usually the one with the smallest flow or the one you can estimate best."),
                    "intermediate/04-recycle-loops.html"),

                Entry(FlowsheetCodes.NotConverged, L10n.T("Unit not solved"),
                    L10n.T("A unit operation finished the run without a converged result."),
                    L10n.T("The unit either never received a solved inlet, because something upstream failed, or its own iteration hit the limit without meeting the tolerance. The first unconverged unit in flow order is the one to look at; the ones after it are usually casualties."),
                    L10n.T("Find the first unit in the list, read its error message, and check its specification and its feed. For a column, look at the initial estimates and the specifications; for a recycle, the tolerances."),
                    "reference/troubleshooting.html"),

                Entry(FlowsheetCodes.StreamNotFinite, L10n.T("Stream with an invalid number"),
                    L10n.T("A solved stream carries a flow that is not a finite number."),
                    L10n.T("NaN or infinity in a result means an operation divided by zero or overflowed somewhere upstream. The stream that shows it is rarely the one that produced it."),
                    L10n.T("Start at the first unconverged unit, or the first stream with zero flow, and work forward."),
                    "reference/troubleshooting.html"),

                Entry(FlowsheetCodes.NegativeFlow, L10n.T("Negative flow"),
                    L10n.T("A solved stream carries a negative mass flow."),
                    L10n.T("Mass does not flow backwards. A negative flow means a specification asked a unit to take more out than came in: a split ratio above 1, a component recovery above 100 %, a product flow on a column above its feed."),
                    L10n.T("Check the split fractions, recoveries and product flow specifications of the unit upstream against its feed flow."),
                    null),

                Entry(FlowsheetCodes.StateNotPhysical, L10n.T("Temperature or pressure at or below zero"),
                    L10n.T("A solved stream has an absolute temperature or pressure at or below zero."),
                    L10n.T("Absolute temperature and pressure are positive quantities. A pressure drop larger than the inlet pressure, or a duty the stream cannot absorb, drives the state out of the physical range."),
                    L10n.T("Look at the unit upstream: compare its pressure drop with the inlet pressure, and its duty with what the stream can give up."),
                    null),

                Entry(FlowsheetCodes.UnitHadNoEffect, L10n.T("Unit had no effect"),
                    L10n.T("A heater, cooler, pump, compressor, expander or valve left its outlet identical to its inlet."),
                    L10n.T("Each unit reads its specification from the field its calculation mode names. A cooler is created in Heat Removed mode, so giving it an outlet temperature and leaving the mode alone leaves the duty at zero: the unit solves, doesn't report an error, and doesn't do anything."),
                    L10n.T("Open the unit, set the calculation mode to the one that reads the value you know, then check the value itself."),
                    "beginner/03-heater-cooler.html"),

                // ── Plausibility ───────────────────────────────────────────────
                Entry(FlowsheetCodes.HeaterCooled, L10n.T("Heater that cooled its stream"),
                    L10n.T("A heater lowered the temperature of the stream passing through it."),
                    L10n.T("A heater adds heat. Its duty is positive and its outlet is hotter than its inlet. The solver does not enforce that: a negative duty, or an outlet temperature below the inlet, gives a heater that behaves as a cooler, with the wrong sign on the energy balance."),
                    L10n.T("If you meant to cool, replace the heater with a cooler. If you meant to heat, check the sign of the duty and the outlet temperature against the inlet."),
                    "beginner/03-heater-cooler.html"),

                Entry(FlowsheetCodes.CoolerHeated, L10n.T("Cooler that heated its stream"),
                    L10n.T("A cooler raised the temperature of the stream passing through it."),
                    L10n.T("A cooler removes heat. Its duty is entered as a positive number and its outlet is colder than its inlet. An outlet temperature above the inlet, or a negative duty, turns it into a heater."),
                    L10n.T("If you meant to heat, use a heater. Otherwise check the outlet temperature and the sign of the duty."),
                    "beginner/03-heater-cooler.html"),

                Entry(FlowsheetCodes.PressureWrongDirection, L10n.T("Pressure moved the wrong way"),
                    L10n.T("A pump or compressor lowered the pressure, or a valve or expander raised it."),
                    L10n.T("Pumps and compressors add work to raise the pressure; valves and expanders let it fall. The simulator computes whatever the specification says, so an outlet pressure below the inlet on a pump gives negative work, and a valve with a negative pressure drop gives free compression."),
                    L10n.T("Check the outlet pressure or the pressure change against the inlet pressure. If the pressure really has to move the other way, use the equipment that does that."),
                    "beginner/03-heater-cooler.html"),

                Entry(FlowsheetCodes.HeatExchangerTemperatureCross, L10n.T("Temperature cross in a heat exchanger"),
                    L10n.T("One outlet of a heat exchanger went past the inlet temperature of the other side."),
                    L10n.T("Heat flows from hot to cold, so the hot outlet can approach the cold inlet and the cold outlet can approach the hot inlet, and they can't pass it. In a real exchanger that limit is the minimum temperature approach; a cross means the specified outlet temperature or duty asks for more heat than the temperature driving force allows."),
                    L10n.T("Relax the outlet temperature or the duty, increase the flow of the side that limits, or check that the streams are on the sides you intended."),
                    "intermediate/02-heat-exchanger-design.html"),

                Entry(FlowsheetCodes.HeatExchangerHeatFlowReversed, L10n.T("Heat flowing from cold to hot"),
                    L10n.T("The hot side of a heat exchanger left hotter, or the cold side left colder, than it came in."),
                    L10n.T("Without work, heat flows only from the hotter stream to the colder one. A reversed flow means a specified outlet temperature was put on the wrong side, or a duty was entered with the wrong sign."),
                    L10n.T("Check which stream is on which side, then the outlet temperature specification and the sign of the duty."),
                    "intermediate/02-heat-exchanger-design.html"),

                Entry(FlowsheetCodes.TemperatureBelowFreezing, L10n.T("Liquid below its freezing point"),
                    L10n.T("A liquid stream is colder than the melting point of its main compound."),
                    L10n.T("Most property packages model vapour and liquid only. Below the freezing point they keep reporting a liquid, with properties extrapolated from above the melting point, where a real process would have ice, wax or a solid deposit."),
                    L10n.T("Check the temperature. If the stream really is that cold, expect a solid there, and use a property package with solids if the solid matters to the result."),
                    "reference/property-packages-guide.html"),

                Entry(FlowsheetCodes.ColumnRefluxBelowMinimum, L10n.T("Reflux below the minimum"),
                    L10n.T("A shortcut column is set to a reflux ratio below the minimum for the separation."),
                    L10n.T("The minimum reflux ratio is the reflux at which the separation would need infinitely many stages. Below it the specified key recoveries can't be achieved with any number of stages. Real columns run at 1.2 to 1.5 times the minimum, trading reflux (energy) against stages (capital)."),
                    L10n.T("Raise the reflux ratio above the minimum the column reports, or loosen the key recoveries."),
                    "intermediate/01-distillation-column.html"),

                Entry(FlowsheetCodes.MixerPressureMismatch, L10n.T("Mixer inlets at different pressures"),
                    L10n.T("The streams entering a mixer arrive at noticeably different pressures."),
                    L10n.T("Streams can only mix at one pressure. The mixer takes the lowest inlet pressure by default, so a high-pressure stream is silently let down to the lowest one, and the pressure drop happens without a valve to account for it."),
                    L10n.T("Put a valve on the high-pressure inlet, or a pump on the low-pressure one, so the mixing pressure is a decision. If the drop is intended, the finding can be ignored."),
                    "beginner/02-mixer-basics.html"),

                Entry(FlowsheetCodes.PumpVaporInlet, L10n.T("Vapour in the pump feed"),
                    L10n.T("The stream feeding a pump carries vapour: part of it, or all of it, in which case the pump cannot be solved."),
                    L10n.T("A pump moves liquid. Its head and power come from the liquid volumetric flow and density, so any vapour in the feed is left out of the calculation, and in a real pump it cavitates or vapour-locks the impeller. A feed that is all vapour doesn't leave anything to pump, and the solver stops."),
                    L10n.T("Cool or pressurise the feed until it is liquid, connect the pump to the liquid product of the separator, or use a compressor if the stream really is a gas."),
                    "beginner/04-simple-flash-drum.html"),

                Entry(FlowsheetCodes.PropertyPackageChanged, L10n.T("Results from a replaced property package"),
                    L10n.T("The object still shows results computed with a property package it doesn't use anymore."),
                    L10n.T("Replacing a property package doesn't clear anything: every object keeps its numbers and its solved status until the flowsheet is solved again, so the table in front of you was computed with the old model."),
                    L10n.T("Solve the flowsheet again before reading or comparing results."),
                    "fundamentals/04-choosing-a-thermodynamic-model.html"),

                Entry(FlowsheetCodes.PropertyPackagesMixed, L10n.T("Different property packages on one fluid"),
                    L10n.T("A unit operation and the streams of one fluid around it don't use the same property package."),
                    L10n.T("Enthalpy is measured from a reference state, and each package has its own. The unit computes the outlet enthalpy from the inlet enthalpy and the duty or the work, and the outlet stream then reads that number on its own package. Where the package changes, the stream lands at a different temperature, and energy appears or disappears without any heat or work behind it: a fan with no power can cool the air, an exchanger can heat more water than the hot side gives. The two sides of a heat exchanger are separate fluids and may use different packages; the inlet and the outlet of one side may not."),
                    L10n.T("Pick one property package for each fluid, for example one for the process gas and one for a cooling water loop, and assign it to every stream of that fluid and to the units it passes through. Then solve the flowsheet again."),
                    "fundamentals/04-choosing-a-thermodynamic-model.html")
            };

            var map = new Dictionary<string, FindingExplanation>(StringComparer.Ordinal);
            foreach (var entry in list) map[entry.Code] = entry;
            return map;
        }
    }
}
