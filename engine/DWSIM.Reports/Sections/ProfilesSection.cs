using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums.GraphicObjects;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace DWSIM.Reports.Sections
{
    /// <summary>
    /// The profiles and the curves that the objects publish as charts: the stages of a column, the
    /// length of a pipe or of a plug flow reactor, the curves of a pump or of a compressor.
    /// </summary>
    public sealed class ProfilesSection : IReportSection
    {
        public const string SectionId = "equipment.profiles";

        public string Id => SectionId;
        public string DisplayName => "Profiles and Curves";
        public string Description => "The charts of the objects: column stages, pipe and reactor profiles, pump and compressor curves.";

        static List<string> Names(ISimulationObject o)
        {
            var t = SectionTools.TypeOf(o);
            if (t == ObjectType.MaterialStream || t == ObjectType.EnergyStream || t == ObjectType.Nenhum) return new List<string>();
            try { return (o.GetChartModelNames() ?? new List<string>()).Where(n => !string.IsNullOrEmpty(n)).ToList(); }
            catch { return new List<string>(); }
        }

        static bool HasCharts(ISimulationObject o) => Names(o).Count > 0;

        static string Kind(ISimulationObject o)
        {
            try
            {
                var name = o.GetDisplayName();
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch { }
            return SectionTools.TypeOf(o).ToString();
        }

        public bool IsAvailable(IFlowsheet flowsheet) => flowsheet.SimulationObjects.Values.Any(o => o?.GraphicObject != null && HasCharts(o));

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in flowsheet.SimulationObjects.Values.Where(o => o?.GraphicObject != null && HasCharts(o)).OrderBy(Kind, SectionTools.NaturalOrder).ThenBy(SectionTools.Tag, SectionTools.NaturalOrder))
            {
                schema.Objects.Add(new ReportChoice(SectionTools.Tag(o), SectionTools.Tag(o), Kind(o)));
                foreach (var name in Names(o))
                    if (seen.Add(name)) schema.Properties.Add(new ReportChoice(name, name, Kind(o)));
            }
            schema.Options.Add(new ReportOptionInfo("Tables", L10n.T("Table of the points under each chart"), ReportOptionKind.Flag, "False"));
            schema.Options.Add(new ReportOptionInfo("Size", L10n.T("Chart size"), ReportOptionKind.Choice, "Medium", "Small", "Medium", "Large"));
            return schema;
        }

        /// <summary>
        /// The chart of the report for a chart of an object. Returns null when the object does not
        /// give line or scatter series with points.
        /// </summary>
        public static Chart FromPlotModel(object plot, string fallbackTitle, System.Globalization.CultureInfo culture)
        {
            var model = plot as PlotModel;
            if (model == null) return null;
            var chart = new Chart { Title = string.IsNullOrEmpty(model.Subtitle) ? (string.IsNullOrEmpty(model.Title) ? fallbackTitle ?? "" : model.Title) : model.Subtitle, Culture = culture };
            Axis horizontal = model.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom) ?? model.Axes.FirstOrDefault(a => a.Position == AxisPosition.Top);
            Axis vertical = model.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left) ?? model.Axes.FirstOrDefault(a => a.Position == AxisPosition.Right);
            chart.XTitle = horizontal?.Title ?? "";
            chart.YTitle = vertical?.Title ?? "";
            if (vertical != null && vertical.StartPosition > vertical.EndPosition)
            {
                chart.ReverseY = true;
                chart.IntegerY = vertical is LinearAxis && Math.Abs(vertical.MajorStep - 1.0) < 1e-9;
            }
            var seconds = horizontal is DateTimeAxis;
            var index = 0;
            foreach (var series in model.Series)
            {
                index++;
                var x = new List<double>();
                var y = new List<double>();
                if (series is LineSeries line)
                    foreach (var p in line.Points) { x.Add(p.X); y.Add(p.Y); }
                else if (series is ScatterSeries scatter)
                    foreach (var p in scatter.Points) { x.Add(p.X); y.Add(p.Y); }
                else continue;
                if (x.Count == 0) continue;
                if (seconds)
                {
                    // a time axis becomes the seconds since the first point
                    var start = x.Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Min();
                    x = x.Select(v => (v - start) * 86400.0).ToList();
                }
                var name = string.IsNullOrEmpty(series.Title) ? (model.Series.Count > 1 ? ReportL10n.T("Series {0}", index) : (string.IsNullOrEmpty(chart.YTitle) ? chart.Title : chart.YTitle)) : series.Title;
                chart.Add(name, x, y, series is ScatterSeries || x.Count <= 40);
            }
            if (seconds && string.IsNullOrEmpty(chart.XTitle)) chart.XTitle = ReportL10n.T("Time (s)");
            return chart.HasData ? chart : null;
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var objects = SectionTools.Objects(context, entry, HasCharts);
            if (objects.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have objects with profiles or curves."), true);
                return;
            }
            var tables = entry.Flag("Tables");
            double aspect, width;
            switch (entry.Option("Size", "Medium"))
            {
                case "Small": aspect = 0.5; width = 0.6; break;
                case "Large": aspect = 0.6; width = 1.0; break;
                default: aspect = 0.55; width = 0.8; break;
            }
            // the objects draw their charts in the system of units of the simulation, so it is the one of the report while they do it
            var options = context.Flowsheet.FlowsheetOptions;
            var simulationUnits = options.SelectedUnitSystem;
            var swap = context.Units != null && !ReferenceEquals(context.Units, simulationUnits);
            var drawn = 0;
            try
            {
                if (swap) options.SelectedUnitSystem = context.Units;
                foreach (var o in objects)
                {
                    var names = Names(o);
                    if (entry.Properties != null && entry.Properties.Count > 0) names = names.Where(n => entry.Properties.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
                    var charts = new List<Chart>();
                    foreach (var name in names)
                    {
                        try
                        {
                            var chart = FromPlotModel(o.GetChartModel(name), name, context.Culture);
                            if (chart != null) charts.Add(chart);
                        }
                        catch { }
                    }
                    if (charts.Count == 0) continue;
                    document.Heading(SectionTools.Tag(o) + " (" + Kind(o) + ")", 2);
                    foreach (var chart in charts)
                    {
                        document.Chart(chart, aspect, width);
                        if (tables) document.Table(chart.ToTable());
                        drawn++;
                    }
                }
            }
            finally
            {
                if (swap) options.SelectedUnitSystem = simulationUnits;
            }
            if (drawn == 0) document.Paragraph(ReportL10n.T("The objects do not have results to draw yet. Their profiles appear once the flowsheet is solved."), true);
        }
    }
}
