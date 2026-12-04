using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;

namespace DWSIM.Reports.Sections
{
    /// <summary>
    /// The utilities attached to the objects (phase envelopes, sizing, critical point, hydrates):
    /// one table per utility with its settings and its results.
    /// </summary>
    public sealed class UtilitiesSection : IReportSection
    {
        public const string SectionId = "utilities";

        public string Id => SectionId;
        public string DisplayName => "Utilities";
        public string Description => "The utilities attached to the objects, with their settings and results.";

        static List<IAttachedUtility> Utilities(ISimulationObject o)
        {
            try { return (o.AttachedUtilities ?? new List<IAttachedUtility>()).Where(u => u != null).ToList(); }
            catch { return new List<IAttachedUtility>(); }
        }

        static bool HasUtilities(ISimulationObject o) => Utilities(o).Count > 0;

        public bool IsAvailable(IFlowsheet flowsheet) => flowsheet.SimulationObjects.Values.Any(o => o?.GraphicObject != null && HasUtilities(o));

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            foreach (var o in flowsheet.SimulationObjects.Values.Where(o => o?.GraphicObject != null && HasUtilities(o)).OrderBy(SectionTools.Tag, SectionTools.NaturalOrder))
                schema.Objects.Add(new ReportChoice(SectionTools.Tag(o), SectionTools.Tag(o), string.Join(", ", Utilities(o).Select(u => u.Name))));
            schema.Options.Add(new ReportOptionInfo("Lists", L10n.T("Tables of the results that are lists of numbers"), ReportOptionKind.Flag, "True"));
            schema.Options.Add(new ReportOptionInfo("Update", L10n.T("Calculate the utilities before the report"), ReportOptionKind.Flag, "False"));
            return schema;
        }

        static string Kind(IAttachedUtility utility)
        {
            try
            {
                var s = utility.GetUtilityType().ToString();
                return System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-z])(?=[A-Z])", " ");
            }
            catch { return "Utility"; }
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var objects = SectionTools.Objects(context, entry, HasUtilities);
            if (objects.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have utilities attached to its objects."), true);
                return;
            }
            var lists = entry.Flag("Lists", true);
            var update = entry.Flag("Update");
            foreach (var o in objects)
            {
                foreach (var utility in Utilities(o))
                {
                    if (update)
                    {
                        try { utility.Update(); }
                        catch (Exception ex) { context.Warnings.Add(L10n.T("The utility '{0}' of {1} failed to calculate: {2}", utility.Name, SectionTools.Tag(o), ex.Message)); }
                    }
                    List<string> names;
                    try { names = utility.GetPropertyList() ?? new List<string>(); }
                    catch { names = new List<string>(); }

                    var scalars = new Table { Small = true }.Column(ReportL10n.T("Property"), 3.2).Column(ReportL10n.T("Value"), 2.4, CellAlign.Right).Column(ReportL10n.T("Unit"), 1.2);
                    // the results that are lists with the same number of items go side by side in one table
                    var series = new List<(string name, string unit, List<object> items)>();
                    foreach (var name in names.Where(n => !string.IsNullOrEmpty(n) && n != "Name" && n != "AutoUpdate"))
                    {
                        object value;
                        string unit;
                        try { value = utility.GetPropertyValue(name); } catch { continue; }
                        try { unit = utility.GetPropertyUnits(name) ?? ""; } catch { unit = ""; }
                        if (value == null) continue;
                        if (!(value is string) && value is IEnumerable list)
                        {
                            var items = list.Cast<object>().ToList();
                            if (items.Count > 0 && items.All(i => i == null || SectionTools.IsNumber(i, out _) || i is string)) series.Add((name, unit, items));
                            continue;
                        }
                        var cell = SectionTools.ValueCell(context, value);
                        if (string.IsNullOrEmpty(cell.Text)) continue;
                        scalars.Row(context.Translate(name), cell, unit);
                    }
                    if (scalars.Rows.Count == 0 && series.Count == 0) continue;

                    document.Heading(SectionTools.Tag(o) + ": " + utility.Name + " (" + Kind(utility) + ")", 2);
                    if (scalars.Rows.Count > 0) document.Table(scalars);
                    if (!lists) continue;
                    foreach (var group in series.GroupBy(s => s.items.Count).OrderBy(g => g.Key))
                    {
                        var columns = group.ToList();
                        // a page takes about eight columns of numbers
                        for (var start = 0; start < columns.Count; start += 8)
                        {
                            var part = columns.Skip(start).Take(8).ToList();
                            var t = new Table { Small = true };
                            foreach (var c in part) t.Column(AnalysisTools.WithUnit(context.Translate(c.name), c.unit), 1, CellAlign.Right);
                            for (var i = 0; i < group.Key; i++)
                                t.Rows.Add(part.Select(c => SectionTools.ValueCell(context, c.items[i])).ToList());
                            document.Table(t);
                        }
                    }
                }
            }
        }
    }
}
