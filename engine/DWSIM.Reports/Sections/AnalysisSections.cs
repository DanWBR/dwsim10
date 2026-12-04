using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.SharedClasses.Flowsheet.Optimization;
using DWSIM.SharedClasses.SystemsOfUnits;

namespace DWSIM.Reports.Sections
{
    /// <summary>What the sensitivity analysis and the optimization sections share: the cases of a flowsheet and the names of their variables.</summary>
    static class AnalysisTools
    {
        /// <summary>
        /// The cases of a flowsheet. The engine flowsheet keeps them in a field, and the classic
        /// flowsheet window keeps them in its collections, so both places are read by name.
        /// </summary>
        public static List<T> Cases<T>(IFlowsheet flowsheet, string field, string classicField) where T : class
        {
            try
            {
                var type = flowsheet.GetType();
                var direct = type.GetField(field)?.GetValue(flowsheet) as IEnumerable<T>;
                if (direct != null && direct.Any()) return direct.Where(c => c != null).ToList();
                var holder = type.GetProperty("Collections")?.GetValue(flowsheet, null) ?? type.GetField("Collections")?.GetValue(flowsheet);
                var classic = holder?.GetType().GetField(classicField)?.GetValue(holder) as IEnumerable<T>;
                if (classic != null) return classic.Where(c => c != null).ToList();
            }
            catch { }
            return new List<T>();
        }

        public static List<T> Chosen<T>(ReportContext context, ReportSectionEntry entry, List<T> cases, Func<T, string> name)
        {
            if (entry.Objects == null || entry.Objects.Count == 0) return cases;
            var chosen = new List<T>();
            foreach (var wanted in entry.Objects)
            {
                var found = cases.FirstOrDefault(c => string.Equals(name(c), wanted, StringComparison.OrdinalIgnoreCase));
                if (found == null) context.Warnings.Add(L10n.T("The case '{0}' was not found in the flowsheet.", wanted));
                else if (!chosen.Contains(found)) chosen.Add(found);
            }
            return chosen;
        }

        /// <summary>The name of a variable of a case: the object and the property, without the unit.</summary>
        public static string Label(ReportContext context, string objectId, string objectTag, string propertyId)
        {
            if (string.IsNullOrEmpty(objectId) && string.IsNullOrEmpty(propertyId)) return "";
            if (objectId == "SpreadsheetCell") return ReportL10n.T("Spreadsheet cell {0}", propertyId);
            if (objectId == "FlowsheetResult") return propertyId ?? "";
            if (objectId == "ReactionProperty") return "Reaction: " + (propertyId ?? "").Replace("|", " - ");
            var tag = objectTag;
            if (context.Flowsheet.SimulationObjects.TryGetValue(objectId ?? "", out var obj) && obj != null) tag = SectionTools.Tag(obj);
            return (string.IsNullOrEmpty(tag) ? "" : tag + " - ") + context.Translate(propertyId);
        }

        public static string WithUnit(string label, string unit) => string.IsNullOrEmpty(unit) ? label : label + " (" + unit + ")";

        public static double FromSI(string unit, double value)
        {
            if (string.IsNullOrEmpty(unit) || double.IsNaN(value)) return value;
            try { return Converter.ConvertFromSI(unit, value); }
            catch { return value; }
        }
    }

    /// <summary>The sensitivity analysis cases of the flowsheet: their variables, the points of the last run and the charts of them.</summary>
    public sealed class SensitivitySection : IReportSection
    {
        public const string SectionId = "analysis.sensitivity";

        public string Id => SectionId;
        public string DisplayName => "Sensitivity Analysis";
        public string Description => "The sensitivity analysis cases with the points of their last run, as tables and charts.";

        static List<SensitivityAnalysisCase> Cases(IFlowsheet flowsheet) => AnalysisTools.Cases<SensitivityAnalysisCase>(flowsheet, "SensAnalysisCollection", "OPT_SensAnalysisCollection");

        public bool IsAvailable(IFlowsheet flowsheet) => Cases(flowsheet).Count > 0;

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            foreach (var c in Cases(flowsheet)) schema.Objects.Add(new ReportChoice(c.name ?? "", c.name ?? ""));
            schema.Options.Add(new ReportOptionInfo("Charts", L10n.T("Charts of the dependent variables"), ReportOptionKind.Flag, "True"));
            schema.Options.Add(new ReportOptionInfo("Tables", L10n.T("Table of the points"), ReportOptionKind.Flag, "True"));
            return schema;
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var cases = AnalysisTools.Chosen(context, entry, Cases(context.Flowsheet), c => c.name ?? "");
            if (cases.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have sensitivity analysis cases."), true);
                return;
            }
            foreach (var c in cases)
            {
                document.Heading(string.IsNullOrEmpty(c.name) ? ReportL10n.T("Case") : c.name, 2);
                if (!string.IsNullOrWhiteSpace(c.description)) document.Paragraph(c.description.Trim());

                var two = c.numvar == 2;
                var expression = c.depvartype == SADependentVariableType.Expression;
                var dependents = expression ? new List<SAVariable>() : (c.depvariables?.Values.Where(v => v != null).ToList() ?? new List<SAVariable>());
                var iv1 = AnalysisTools.Label(context, c.iv1.objectID, c.iv1.objectTAG, c.iv1.propID);
                var iv2 = AnalysisTools.Label(context, c.iv2.objectID, c.iv2.objectTAG, c.iv2.propID);

                var setup = new Table { Small = true }.Columns((ReportL10n.T("Variable"), 1.6), (ReportL10n.T("Object and property"), 4), (ReportL10n.T("Unit"), 1), (ReportL10n.T("Points"), 0.8));
                setup.Row("Independent 1", iv1, c.iv1.unit ?? "", c.iv1.points.ToString());
                if (two) setup.Row("Independent 2", iv2, c.iv2.unit ?? "", c.iv2.points.ToString());
                if (expression) setup.Row("Dependent", "Expression: " + (c.expression ?? ""), "", "");
                else foreach (var v in dependents) setup.Row("Dependent", AnalysisTools.Label(context, v.objectID, v.objectTAG, v.propID), v.unit ?? "", "");
                document.Table(setup);

                // the columns of a point: the independent variables and then the dependent ones
                var titles = new List<string> { AnalysisTools.WithUnit(iv1, c.iv1.unit), AnalysisTools.WithUnit(iv2, c.iv2.unit) };
                var units = new List<string> { c.iv1.unit, c.iv2.unit };
                if (expression) { titles.Add(ReportL10n.T("Expression")); units.Add(""); }
                else foreach (var v in dependents) { titles.Add(AnalysisTools.WithUnit(AnalysisTools.Label(context, v.objectID, v.objectTAG, v.propID), v.unit)); units.Add(v.unit); }

                var points = new List<double[]>();
                foreach (var item in c.results ?? new ArrayList())
                {
                    var row = item as double[];
                    if (row == null || row.Length < 3) continue;
                    points.Add(row.Take(titles.Count).Select((v, i) => AnalysisTools.FromSI(units[i], v)).ToArray());
                }
                if (points.Count == 0)
                {
                    document.Paragraph(ReportL10n.T("This case does not have results. They are saved with the simulation once the case is run."), true);
                    continue;
                }

                var columns = Enumerable.Range(0, titles.Count).Where(i => i != 1 || two).ToList();
                if (entry.Flag("Tables", true))
                {
                    var t = new Table { Small = true };
                    foreach (var i in columns) t.Column(titles[i], 1, CellAlign.Right);
                    foreach (var p in points) t.Rows.Add(columns.Select(i => i < p.Length ? context.Number(p[i]) : new Cell("")).ToList());
                    document.Table(t);
                }
                if (!entry.Flag("Charts", true)) continue;
                for (var k = 2; k < titles.Count; k++)
                {
                    var chart = new Chart { Title = titles[k], XTitle = titles[0], YTitle = titles[k], Culture = context.Culture };
                    if (two)
                    {
                        foreach (var group in points.Where(p => p.Length > k).GroupBy(p => p[1]).OrderBy(g => g.Key))
                            chart.Add(titles[1] + " = " + context.Format(group.Key), group.Select(p => p[0]), group.Select(p => p[k]), true);
                    }
                    else
                    {
                        var rows = points.Where(p => p.Length > k).ToList();
                        chart.Add(titles[k], rows.Select(p => p[0]), rows.Select(p => p[k]), true);
                    }
                    if (chart.HasData) document.Chart(chart, 0.5, 0.8);
                }
            }
        }
    }

    /// <summary>The optimization cases of the flowsheet: their settings, their variables and the objective function along the last run.</summary>
    public sealed class OptimizationSection : IReportSection
    {
        public const string SectionId = "analysis.optimization";

        public string Id => SectionId;
        public string DisplayName => "Optimization";
        public string Description => "The optimization cases with their variables and the objective function along the last run.";

        static List<OptimizationCase> Cases(IFlowsheet flowsheet) => AnalysisTools.Cases<OptimizationCase>(flowsheet, "OptimizationCollection", "OPT_OptimizationCollection");

        public bool IsAvailable(IFlowsheet flowsheet) => Cases(flowsheet).Count > 0;

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            foreach (var c in Cases(flowsheet)) schema.Objects.Add(new ReportChoice(c.name ?? "", c.name ?? ""));
            schema.Options.Add(new ReportOptionInfo("Chart", L10n.T("Chart of the objective function"), ReportOptionKind.Flag, "True"));
            return schema;
        }

        static string Kind(OPTVariableType type)
        {
            switch (type)
            {
                case OPTVariableType.Independent: return ReportL10n.T("Independent");
                case OPTVariableType.Dependent: return ReportL10n.T("Objective");
                case OPTVariableType.Constraint: return ReportL10n.T("Constraint");
                default: return ReportL10n.T("Auxiliary");
            }
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var cases = AnalysisTools.Chosen(context, entry, Cases(context.Flowsheet), c => c.name ?? "");
            if (cases.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have optimization cases."), true);
                return;
            }
            foreach (var c in cases)
            {
                document.Heading(string.IsNullOrEmpty(c.name) ? ReportL10n.T("Case") : c.name, 2);
                if (!string.IsNullOrWhiteSpace(c.description)) document.Paragraph(c.description.Trim());

                var history = new List<double>();
                foreach (var item in c.results ?? new ArrayList())
                {
                    try { history.Add(Convert.ToDouble(item, CultureInfo.InvariantCulture)); } catch { }
                }

                var setup = new Table { Small = true }.Columns((ReportL10n.T("Item"), 2), (ReportL10n.T("Value"), 4));
                setup.Row(ReportL10n.T("Goal"), c.type == OPTType.Maximization ? ReportL10n.T("Maximize") : ReportL10n.T("Minimize"));
                setup.Row("Objective function", c.objfunctype == OPTObjectiveFunctionType.Expression ? "Expression: " + (c.expression ?? "") : "Variable");
                setup.Row(ReportL10n.T("Method"), c.solvm.ToString());
                setup.Row(ReportL10n.T("Maximum iterations"), c.maxits.ToString());
                setup.Row(ReportL10n.T("Tolerance"), c.tolerance.ToString("G6", context.Culture));
                if (history.Count > 0)
                {
                    setup.Row(ReportL10n.T("Iterations of the last run"), history.Count.ToString());
                    setup.Row(ReportL10n.T("Objective function at the end"), context.Format(history[history.Count - 1]));
                }
                document.Table(setup);

                var variables = c.variables?.Values.Where(v => v != null).OrderBy(v => v.type == OPTVariableType.Independent ? 0 : v.type == OPTVariableType.Dependent ? 1 : 2).ToList() ?? new List<OPTVariable>();
                if (variables.Count > 0)
                {
                    var t = new Table { Small = true };
                    t.Column(ReportL10n.T("Name"), 1).Column(ReportL10n.T("Role"), 1.1).Column(ReportL10n.T("Object and property"), 3.2).Column(ReportL10n.T("Unit"), 0.9)
                        .Column(ReportL10n.T("Lower limit"), 1.1, CellAlign.Right).Column(ReportL10n.T("Upper limit"), 1.1, CellAlign.Right).Column(ReportL10n.T("Initial value"), 1.1, CellAlign.Right).Column(ReportL10n.T("Current value"), 1.1, CellAlign.Right);
                    foreach (var v in variables)
                    {
                        Cell Value(double? si) => si.HasValue ? context.Number(AnalysisTools.FromSI(v.unit, si.Value)) : new Cell("");
                        var independent = v.type == OPTVariableType.Independent;
                        t.Row(v.name ?? "", Kind(v.type), AnalysisTools.Label(context, v.objectID, v.objectTAG, v.propID), v.unit ?? "",
                            Value(v.lowerlimit), Value(v.upperlimit), independent ? Value(v.initialvalue) : new Cell(""), Value(v.currentvalue));
                    }
                    document.Table(t);
                }

                if (history.Count == 0)
                {
                    document.Paragraph(ReportL10n.T("This case does not have results. They are saved with the simulation once the case is run."), true);
                    continue;
                }
                if (!entry.Flag("Chart", true) || history.Count < 2) continue;
                var chart = new Chart { Title = ReportL10n.T("Objective function"), XTitle = ReportL10n.T("Iteration"), YTitle = ReportL10n.T("Objective function"), Culture = context.Culture };
                chart.Add(ReportL10n.T("Objective function"), Enumerable.Range(1, history.Count).Select(i => (double)i), history, history.Count <= 40);
                document.Chart(chart, 0.5, 0.8);
            }
        }
    }
}
