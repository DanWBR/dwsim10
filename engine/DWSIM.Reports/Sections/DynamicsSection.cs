using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;

namespace DWSIM.Reports.Sections
{
    /// <summary>
    /// The dynamic simulation: its schedules, integrators and events, and the monitored variables
    /// along the last run.
    /// </summary>
    public sealed class DynamicsSection : IReportSection
    {
        public const string SectionId = "dynamics";

        public string Id => SectionId;
        public string DisplayName => "Dynamic Simulation";
        public string Description => "The schedules, the integrators and the events of the dynamic mode, and the monitored variables along the last run.";

        static IDynamicsManager Manager(IFlowsheet flowsheet)
        {
            try { return flowsheet.DynamicsManager; }
            catch { return null; }
        }

        public bool IsAvailable(IFlowsheet flowsheet)
        {
            var m = Manager(flowsheet);
            if (m == null) return false;
            return flowsheet.DynamicMode || (m.IntegratorList?.Values.Any(i => i != null && (i.MonitoredVariables?.Count > 0 || i.MonitoredVariableValues?.Count > 0)) ?? false)
                || (m.EventSetList?.Values.Any(e => e?.Events != null && e.Events.Count > 0) ?? false);
        }

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            var m = Manager(flowsheet);
            if (m?.IntegratorList != null)
                foreach (var i in m.IntegratorList.Values.Where(i => i != null))
                    schema.Objects.Add(new ReportChoice(i.Description ?? i.ID, i.Description ?? i.ID, "Integrator"));
            schema.Options.Add(new ReportOptionInfo("Charts", L10n.T("Charts of the monitored variables"), ReportOptionKind.Flag, "True"));
            schema.Options.Add(new ReportOptionInfo("Events", L10n.T("Tables of the events"), ReportOptionKind.Flag, "True"));
            schema.Options.Add(new ReportOptionInfo("Tables", L10n.T("Table of the monitored variables along the run"), ReportOptionKind.Flag, "False"));
            schema.Options.Add(new ReportOptionInfo("TableRows", L10n.T("Most rows of that table"), ReportOptionKind.Number, "60"));
            return schema;
        }

        static string Span(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"hh\:mm\:ss") : t.TotalSeconds >= 60 ? t.ToString(@"mm\:ss") + " min" : t.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";

        string ObjectTag(ReportContext context, string id)
        {
            return context.Flowsheet.SimulationObjects.TryGetValue(id ?? "", out var o) && o != null ? SectionTools.Tag(o) : id ?? "";
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var m = Manager(context.Flowsheet);
            if (m == null)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have a dynamic simulation."), true);
                return;
            }
            var integrators = (m.IntegratorList?.Values.Where(i => i != null) ?? Enumerable.Empty<IDynamicsIntegrator>()).ToList();
            var schedules = (m.ScheduleList?.Values.Where(s => s != null) ?? Enumerable.Empty<IDynamicsSchedule>()).ToList();
            var eventSets = (m.EventSetList?.Values.Where(s => s != null) ?? Enumerable.Empty<IDynamicsEventSet>()).ToList();
            string Name<T>(IEnumerable<T> items, Func<T, string> id, Func<T, string> description, string wanted)
            {
                var item = items.FirstOrDefault(x => id(x) == wanted);
                return item == null ? "" : (string.IsNullOrEmpty(description(item)) ? id(item) : description(item));
            }

            if (schedules.Count > 0)
            {
                var t = new Table { Small = true }.Columns((ReportL10n.T("Schedule"), 2), (ReportL10n.T("Integrator"), 2), (ReportL10n.T("Event set"), 2), (ReportL10n.T("Initial state"), 2), (ReportL10n.T("Current"), 0.8));
                foreach (var s in schedules)
                    t.Row(string.IsNullOrEmpty(s.Description) ? s.ID : s.Description, Name(integrators, i => i.ID, i => i.Description, s.CurrentIntegrator),
                        s.UsesEventList ? Name(eventSets, e => e.ID, e => e.Description, s.CurrentEventList) : "",
                        s.UseCurrentStateAsInitial ? "Current state" : (s.InitialFlowsheetStateID ?? ""), s.ID == m.CurrentSchedule ? "Yes" : "");
                document.Heading(ReportL10n.T("Schedules"), 2).Table(t);
            }

            if (integrators.Count > 0)
            {
                var t = new Table { Small = true }.Columns((ReportL10n.T("Integrator"), 2.4), (ReportL10n.T("Method"), 1.6), (ReportL10n.T("Step"), 1.2), (ReportL10n.T("Duration"), 1.2), (ReportL10n.T("Real time"), 0.9), (ReportL10n.T("Monitored variables"), 1.2));
                foreach (var i in integrators)
                    t.Row(string.IsNullOrEmpty(i.Description) ? i.ID : i.Description, i.IntegrationMethod.ToString(), Span(i.IntegrationStep), Span(i.Duration), i.RealTime ? ReportL10n.T("Yes") : ReportL10n.T("No"), (i.MonitoredVariables?.Count ?? 0).ToString());
                document.Heading(ReportL10n.T("Integrators"), 2).Table(t);
            }

            if (entry.Flag("Events", true))
            {
                foreach (var set in eventSets.Where(s => s.Events != null && s.Events.Count > 0))
                {
                    var t = new Table { Small = true }.Columns((ReportL10n.T("Time"), 1), (ReportL10n.T("Event"), 2.4), (ReportL10n.T("Object"), 1.6), (ReportL10n.T("Property"), 2.4), (ReportL10n.T("Value"), 1.2), (ReportL10n.T("Enabled"), 0.8));
                    foreach (var e in set.Events.Values.Where(e => e != null).OrderBy(e => e.TimeStamp))
                        t.Row(Span(e.TimeStamp - default(DateTime)), e.Description ?? "", ObjectTag(context, e.SimulationObjectID), context.Translate(e.SimulationObjectProperty ?? ""),
                            ((e.SimulationObjectPropertyValue ?? "") + " " + (e.SimulationObjectPropertyUnits ?? "")).Trim(), e.Enabled ? "Yes" : "No");
                    document.Heading(ReportL10n.T("Events: {0}", string.IsNullOrEmpty(set.Description) ? set.ID : set.Description), 2).Table(t);
                }
            }

            var chosen = integrators;
            if (entry.Objects != null && entry.Objects.Count > 0)
                chosen = integrators.Where(i => entry.Objects.Contains(i.Description ?? i.ID, StringComparer.OrdinalIgnoreCase) || entry.Objects.Contains(i.ID, StringComparer.OrdinalIgnoreCase)).ToList();
            int most;
            if (!int.TryParse(entry.Option("TableRows", "60"), NumberStyles.Integer, CultureInfo.InvariantCulture, out most) || most < 2) most = 60;
            var any = false;
            foreach (var integrator in chosen)
            {
                var history = integrator.MonitoredVariableValues;
                var variables = integrator.MonitoredVariables;
                if (history == null || history.Count == 0 || variables == null || variables.Count == 0) continue;
                any = true;
                var keys = history.Keys.OrderBy(k => k).ToList();
                // the history is kept by the ticks of the time, and files of older versions kept it by the number of the step
                var steps = keys[keys.Count - 1] < TimeSpan.TicksPerSecond;
                var times = keys.Select(k => steps ? k * integrator.IntegrationStep.TotalSeconds : (double)k / TimeSpan.TicksPerSecond).ToList();
                var unit = times[times.Count - 1] >= 7200 ? "h" : times[times.Count - 1] >= 300 ? "min" : "s";
                var factor = unit == "h" ? 3600.0 : unit == "min" ? 60.0 : 1.0;
                times = times.Select(t => t / factor).ToList();

                var titles = new List<string>();
                var columns = new List<List<double>>();
                for (var v = 0; v < variables.Count; v++)
                {
                    var meta = variables[v];
                    var values = new List<double>();
                    foreach (var key in keys)
                    {
                        var snapshot = history[key];
                        double value;
                        if (snapshot == null || v >= snapshot.Count || !double.TryParse(snapshot[v].PropertyValue, NumberStyles.Any, CultureInfo.InvariantCulture, out value)) value = double.NaN;
                        values.Add(value);
                    }
                    var label = string.IsNullOrEmpty(meta.Description) ? ObjectTag(context, meta.ObjectID) + " - " + context.Translate(meta.PropertyID ?? "") : meta.Description;
                    titles.Add(AnalysisTools.WithUnit(label, meta.PropertyUnits));
                    columns.Add(values);
                }

                document.Heading(ReportL10n.T("Monitored Variables: {0}", string.IsNullOrEmpty(integrator.Description) ? integrator.ID : integrator.Description), 2);
                if (entry.Flag("Charts", true))
                {
                    for (var v = 0; v < columns.Count; v++)
                    {
                        var chart = new Chart { Title = titles[v], XTitle = ReportL10n.T("Time ({0})", unit), YTitle = titles[v], Culture = context.Culture };
                        chart.Add(titles[v], times, columns[v]);
                        if (chart.HasData) document.Chart(chart, 0.42, 0.85);
                    }
                }
                if (entry.Flag("Tables"))
                {
                    // a long run is shown by rows at regular intervals, with the first and the last one
                    var rows = Enumerable.Range(0, keys.Count).ToList();
                    if (rows.Count > most) rows = Enumerable.Range(0, most).Select(i => (int)Math.Round(i * (keys.Count - 1.0) / (most - 1.0))).Distinct().ToList();
                    for (var start = 0; start < columns.Count; start += 7)
                    {
                        var part = Enumerable.Range(start, Math.Min(7, columns.Count - start)).ToList();
                        var t = new Table { Small = true };
                        t.Column(ReportL10n.T("Time ({0})", unit), 1, CellAlign.Right);
                        foreach (var v in part) t.Column(titles[v], 1.4, CellAlign.Right);
                        foreach (var r in rows)
                        {
                            var row = new List<Cell> { context.Number(times[r]) };
                            row.AddRange(part.Select(v => context.Number(columns[v][r])));
                            t.Rows.Add(row);
                        }
                        document.Table(t);
                    }
                }
            }
            if (!any && chosen.Any(i => i.MonitoredVariables != null && i.MonitoredVariables.Count > 0))
                document.Paragraph(ReportL10n.T("The monitored variables do not have a history. It exists after a dynamic run in this session, because it is not saved with the simulation."), true);
        }
    }
}
