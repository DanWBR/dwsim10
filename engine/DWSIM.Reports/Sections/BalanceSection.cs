using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.SharedClasses.SystemsOfUnits;

namespace DWSIM.Reports.Sections
{
    /// <summary>
    /// The mass and energy balance of the flowsheet: the streams that cross its boundary with their
    /// totals, and the balance around each unit operation.
    /// </summary>
    public sealed class BalanceSection : IReportSection
    {
        public const string SectionId = "balance.mass-energy";

        public string Id => SectionId;
        public string DisplayName => "Mass and Energy Balance";
        public string Description => "The feeds, the products and the energy streams of the flowsheet with their totals, and the balance around each unit operation.";

        static bool IsUnit(ISimulationObject o)
        {
            switch (SectionTools.TypeOf(o))
            {
                case ObjectType.MaterialStream:
                case ObjectType.EnergyStream:
                case ObjectType.OT_Adjust:
                case ObjectType.OT_Spec:
                case ObjectType.OT_Recycle:
                case ObjectType.OT_EnergyRecycle:
                case ObjectType.Nenhum:
                    return false;
            }
            var g = o.GraphicObject;
            return g.InputConnectors.Any(c => c.IsAttached) || g.OutputConnectors.Any(c => c.IsAttached);
        }

        public bool IsAvailable(IFlowsheet flowsheet) => flowsheet.SimulationObjects.Values.Any(o => SectionTools.TypeOf(o) == ObjectType.MaterialStream);

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            schema.Options.Add(new ReportOptionInfo("Tolerance", L10n.T("Highlight a mass difference above (%)"), ReportOptionKind.Number, "0.1"));
            schema.Options.Add(new ReportOptionInfo("Units", L10n.T("Balance around each unit operation"), ReportOptionKind.Flag, "True"));
            schema.Options.Add(new ReportOptionInfo("Chart", L10n.T("Chart of the feeds and the products"), ReportOptionKind.Flag, "True"));
            return schema;
        }

        static double Number(Func<double> read)
        {
            try
            {
                var v = read();
                return double.IsInfinity(v) ? double.NaN : v;
            }
            catch { return double.NaN; }
        }

        /// <summary>The mass flow of a stream in kg/s, read the way the solver reads it for its own balance.</summary>
        static double Mass(ISimulationObject stream)
        {
            return Number(() =>
            {
                if (((IMaterialStream)stream).DefinedFlow == FlowSpec.Mole)
                    return Convert.ToDouble(stream.GetPropertyValue("PROP_MS_3"), CultureInfo.InvariantCulture) / 1000.0 * Convert.ToDouble(stream.GetPropertyValue("PROP_MS_6"), CultureInfo.InvariantCulture);
                return Convert.ToDouble(stream.GetPropertyValue("PROP_MS_2"), CultureInfo.InvariantCulture);
            });
        }

        static double Moles(ISimulationObject stream) => Number(() => Convert.ToDouble(stream.GetPropertyValue("PROP_MS_3"), CultureInfo.InvariantCulture));

        /// <summary>The enthalpy flow of a stream in kW, without the heat of formation.</summary>
        static double Enthalpy(ISimulationObject stream) => Number(() => Mass(stream) * Convert.ToDouble(stream.GetPropertyValue("PROP_MS_7"), CultureInfo.InvariantCulture));

        static double Formation(ISimulationObject stream) => Number(() => ((IMaterialStream)stream).GetOverallHeatOfFormation());

        static double Power(ISimulationObject stream) => Number(() => Convert.ToDouble(stream.GetPropertyValue("PROP_ES_0"), CultureInfo.InvariantCulture));

        static bool Active(ISimulationObject o) => o?.GraphicObject != null && o.GraphicObject.Active;

        static bool HasInlet(ISimulationObject o) => o.GraphicObject.InputConnectors.Any(c => c.IsAttached);

        static bool HasOutlet(ISimulationObject o) => o.GraphicObject.OutputConnectors.Any(c => c.IsAttached);

        static double Sum(IEnumerable<double> values) => values.Where(v => !double.IsNaN(v)).Sum();

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var fs = context.Flowsheet;
            string mu = context.Units?.massflow ?? "kg/s", nu = context.Units?.molarflow ?? "mol/s", eu = context.Units?.heatflow ?? "kW";
            Cell Flow(string unit, double si) => double.IsNaN(si) ? new Cell("") : context.Number(Converter.ConvertFromSI(unit, si));
            // a difference at the level of the rounding of the numbers is shown as zero
            double Clean(double difference, double a, double b) => Math.Abs(difference) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b)) ? 0.0 : difference;
            double tolerance;
            if (!double.TryParse(entry.Option("Tolerance", "0.1"), NumberStyles.Float, CultureInfo.InvariantCulture, out tolerance)) tolerance = 0.1;

            var objects = fs.SimulationObjects.Values.Where(o => o != null && o.GraphicObject != null && Active(o)).OrderBy(SectionTools.Tag, SectionTools.NaturalOrder).ToList();
            var material = objects.Where(o => SectionTools.TypeOf(o) == ObjectType.MaterialStream && o is IMaterialStream).ToList();
            var energy = objects.Where(o => SectionTools.TypeOf(o) == ObjectType.EnergyStream).ToList();
            // a stream that nothing feeds enters the flowsheet, and one that feeds nothing leaves it
            var feeds = material.Where(o => !HasInlet(o) && HasOutlet(o)).ToList();
            var products = material.Where(o => HasInlet(o) && !HasOutlet(o)).ToList();
            var supplied = energy.Where(o => !HasInlet(o) && HasOutlet(o)).ToList();
            var removed = energy.Where(o => HasInlet(o) && !HasOutlet(o)).ToList();

            document.Heading(ReportL10n.T("Overall Balance"), 2);
            if (feeds.Count + products.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have feed or product streams."), true);
            }
            else
            {
                var t = new Table { Small = true };
                t.Column(ReportL10n.T("Stream"), 2.4).Column(ReportL10n.T("Mass flow ({0})", mu), 1.5, CellAlign.Right).Column(ReportL10n.T("Molar flow ({0})", nu), 1.5, CellAlign.Right)
                    .Column(ReportL10n.T("Enthalpy flow ({0})", eu), 1.5, CellAlign.Right).Column(ReportL10n.T("Heat of formation ({0})", eu), 1.5, CellAlign.Right);
                void Streams(string title, List<ISimulationObject> list)
                {
                    if (list.Count == 0) return;
                    t.Group(title);
                    foreach (var s in list) t.Row(SectionTools.Tag(s), Flow(mu, Mass(s)), Flow(nu, Moles(s)), Flow(eu, Enthalpy(s)), Flow(eu, Formation(s)));
                    t.Row(new Cell(ReportL10n.T("Total"), null, true), Flow(mu, Sum(list.Select(Mass))), Flow(nu, Sum(list.Select(Moles))), Flow(eu, Sum(list.Select(Enthalpy))), Flow(eu, Sum(list.Select(Formation))));
                }
                Streams(ReportL10n.T("Feeds"), feeds);
                Streams(ReportL10n.T("Products"), products);
                document.Table(t);

                if (supplied.Count + removed.Count > 0)
                {
                    var e = new Table { Small = true };
                    e.Column(ReportL10n.T("Energy stream"), 2.4).Column(ReportL10n.T("Power ({0})", eu), 1.5, CellAlign.Right).Column("", 4.5);
                    void Energy(string title, List<ISimulationObject> list)
                    {
                        if (list.Count == 0) return;
                        e.Group(title);
                        foreach (var s in list) e.Row(SectionTools.Tag(s), Flow(eu, Power(s)), "");
                        e.Row(new Cell(ReportL10n.T("Total"), null, true), Flow(eu, Sum(list.Select(Power))), "");
                    }
                    Energy(ReportL10n.T("Supplied to the flowsheet"), supplied);
                    Energy(ReportL10n.T("Removed from the flowsheet"), removed);
                    document.Table(e);
                }

                double massIn = Sum(feeds.Select(Mass)), massOut = Sum(products.Select(Mass));
                double energyIn = Sum(feeds.Select(Enthalpy)) + Sum(feeds.Select(Formation)) + Sum(supplied.Select(Power));
                double energyOut = Sum(products.Select(Enthalpy)) + Sum(products.Select(Formation)) + Sum(removed.Select(Power));
                var totals = new Table { Small = true };
                totals.Column(ReportL10n.T("Total"), 2.4).Column(ReportL10n.T("In"), 1.5, CellAlign.Right).Column(ReportL10n.T("Out"), 1.5, CellAlign.Right).Column(ReportL10n.T("Difference"), 1.5, CellAlign.Right).Column(ReportL10n.T("Difference (%)"), 1.5, CellAlign.Right);
                Cell Percent(double a, double b)
                {
                    var scale = Math.Max(Math.Abs(a), Math.Abs(b));
                    return scale > 0 ? context.Number(Clean(a - b, a, b) / scale * 100.0) : new Cell("");
                }
                var massOff = massIn > 0 && Math.Abs(massIn - massOut) / Math.Max(massIn, massOut) * 100.0 > tolerance;
                totals.Row(ReportL10n.T("Mass ({0})", mu), Flow(mu, massIn), Flow(mu, massOut), Flow(mu, Clean(massIn - massOut, massIn, massOut)), Percent(massIn, massOut));
                totals.Row(ReportL10n.T("Energy ({0})", eu), Flow(eu, energyIn), Flow(eu, energyOut), Flow(eu, Clean(energyIn - energyOut, energyIn, energyOut)), Percent(energyIn, energyOut));
                document.Table(totals);
                document.Paragraph(ReportL10n.T("The energy total is the enthalpy flow of the streams plus their heat of formation, so that it stays closed when there are reactions, plus the energy streams."), true);
                if (massOff)
                    document.Paragraph(ReportL10n.T("The mass that enters the flowsheet and the mass that leaves it differ by more than {0} %.", tolerance.ToString(context.Culture)));

                if (entry.Flag("Chart", true) && feeds.Count + products.Count <= 24)
                {
                    var chart = new Chart { Kind = ChartKind.Bar, Title = ReportL10n.T("Feeds and products"), YTitle = ReportL10n.T("Mass flow ({0})", mu), Culture = context.Culture };
                    var all = feeds.Concat(products).ToList();
                    chart.Categories.AddRange(all.Select(SectionTools.Tag));
                    chart.Add(ReportL10n.T("Feeds"), null, all.Select(s => feeds.Contains(s) ? Converter.ConvertFromSI(mu, Mass(s)) : double.NaN));
                    chart.Add(ReportL10n.T("Products"), null, all.Select(s => products.Contains(s) ? Converter.ConvertFromSI(mu, Mass(s)) : double.NaN));
                    if (chart.HasData) document.Chart(chart, 0.42, 0.9);
                }
            }

            if (!entry.Flag("Units", true)) return;
            var units = objects.Where(IsUnit).ToList();
            if (units.Count == 0) return;

            var u = new Table { Small = true };
            u.Column(ReportL10n.T("Object"), 2.2).Column(ReportL10n.T("Type"), 2.2).Column(ReportL10n.T("Mass in ({0})", mu), 1.4, CellAlign.Right).Column(ReportL10n.T("Mass out ({0})", mu), 1.4, CellAlign.Right)
                .Column(ReportL10n.T("Difference (%)"), 1.2, CellAlign.Right).Column(ReportL10n.T("Energy difference ({0})", eu), 1.5, CellAlign.Right);
            var off = new List<string>();
            foreach (var o in units)
            {
                var g = o.GraphicObject;
                List<ISimulationObject> Linked(IEnumerable<IConnectionPoint> ports, bool from)
                {
                    var list = new List<ISimulationObject>();
                    foreach (var port in ports.Where(p => p.IsAttached && p.Type != ConType.ConEn && p.AttachedConnector != null))
                    {
                        var other = from ? port.AttachedConnector.AttachedFrom : port.AttachedConnector.AttachedTo;
                        if (other != null && fs.SimulationObjects.TryGetValue(other.Name, out var s) && s is IMaterialStream && Active(s)) list.Add(s);
                    }
                    return list;
                }
                var inlets = Linked(g.InputConnectors, true);
                var outlets = Linked(g.OutputConnectors, false);
                if (inlets.Count + outlets.Count == 0) continue;
                double mi = Sum(inlets.Select(Mass)), mo = Sum(outlets.Select(Mass));
                var scale = Math.Max(Math.Abs(mi), Math.Abs(mo));
                var percent = scale > 0 ? Clean(mi - mo, mi, mo) / scale * 100.0 : 0.0;
                var residual = Number(() => o.GetEnergyBalanceResidual());
                var bad = Math.Abs(percent) > tolerance;
                if (bad) off.Add(SectionTools.Tag(o));
                var fill = bad ? "#FBE3E0" : null;
                string kind;
                try { kind = o.GetDisplayName(); } catch { kind = null; }
                if (string.IsNullOrEmpty(kind)) kind = SectionTools.TypeOf(o).ToString();
                var row = new List<Cell> { SectionTools.Tag(o), kind, Flow(mu, mi), Flow(mu, mo), context.Number(percent), Flow(eu, residual) };
                if (fill != null) foreach (var cell in row) cell.Fill = fill;
                u.Rows.Add(row);
            }
            if (u.Rows.Count == 0) return;
            document.Heading(ReportL10n.T("Balance by Unit Operation"), 2).Table(u);
            document.Paragraph(ReportL10n.T("The energy difference of an object is what leaves it minus what enters it, with the heat of formation of the streams and the energy streams connected to it."), true);
            if (off.Count > 0)
                document.Paragraph(ReportL10n.T("The mass balance differs by more than {0} % around: {1}.", tolerance.ToString(context.Culture), string.Join(", ", off)));
        }
    }
}
