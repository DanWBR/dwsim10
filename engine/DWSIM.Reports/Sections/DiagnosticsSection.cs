using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Automation.FluentAPI.Diagnostics;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums.GraphicObjects;

namespace DWSIM.Reports.Sections
{
    /// <summary>
    /// The state of the solution: how many objects are calculated, the objects that are not, and
    /// what the flowsheet check finds, with the fix that it suggests.
    /// </summary>
    public sealed class DiagnosticsSection : IReportSection
    {
        public const string SectionId = "diagnostics";

        const string All = "All", Warnings = "Warnings and blockers", Blockers = "Blockers";

        public string Id => SectionId;
        public string DisplayName => "Diagnostics";
        public string Description => "The state of the solution and the findings of the flowsheet check, with the suggested fixes.";

        public bool IsAvailable(IFlowsheet flowsheet) => flowsheet.SimulationObjects.Count > 0;

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            schema.Options.Add(new ReportOptionInfo("Severity", L10n.T("Findings to list"), ReportOptionKind.Choice, All, All, Warnings, Blockers));
            schema.Options.Add(new ReportOptionInfo("Explanations", L10n.T("Explain each kind of finding"), ReportOptionKind.Flag, "False"));
            return schema;
        }

        static string SeverityName(DiagnosticSeverity severity)
        {
            switch (severity)
            {
                case DiagnosticSeverity.Blocker: return ReportL10n.T("Blocker");
                case DiagnosticSeverity.Warning: return ReportL10n.T("Warning");
                default: return ReportL10n.T("Info");
            }
        }

        static string Fill(DiagnosticSeverity severity)
        {
            switch (severity)
            {
                case DiagnosticSeverity.Blocker: return "#FBE3E0";
                case DiagnosticSeverity.Warning: return "#FDF3D8";
                default: return null;
            }
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var fs = context.Flowsheet;
            var objects = fs.SimulationObjects.Values.Where(o => o != null && o.GraphicObject != null).OrderBy(SectionTools.Tag, SectionTools.NaturalOrder).ToList();
            var active = objects.Where(o => o.GraphicObject.Active).ToList();
            var failed = active.Where(o => !string.IsNullOrEmpty(o.ErrorMessage) || o.GraphicObject.Status == Status.ErrorCalculating).ToList();
            var pending = active.Where(o => !o.Calculated && !failed.Contains(o)).ToList();

            var state = new Table().Column(ReportL10n.T("Item"), 3).Column(ReportL10n.T("Value"), 1, CellAlign.Right);
            state.Row(ReportL10n.T("Objects"), objects.Count.ToString());
            state.Row(ReportL10n.T("Calculated"), (active.Count - failed.Count - pending.Count).ToString());
            state.Row(ReportL10n.T("Not calculated"), pending.Count.ToString());
            state.Row(ReportL10n.T("With errors"), failed.Count.ToString());
            state.Row(ReportL10n.T("Inactive"), (objects.Count - active.Count).ToString());
            document.Heading(ReportL10n.T("State of the Solution"), 2).Table(state);

            if (failed.Count + pending.Count > 0)
            {
                var t = new Table { Small = true }.Columns((ReportL10n.T("Object"), 1.5), (ReportL10n.T("Type"), 1.5), (ReportL10n.T("State"), 1.2), (ReportL10n.T("Message"), 4.5));
                foreach (var o in failed.Concat(pending))
                {
                    string kind;
                    try { kind = o.GetDisplayName(); } catch { kind = null; }
                    if (string.IsNullOrEmpty(kind)) kind = SectionTools.TypeOf(o).ToString();
                    var bad = failed.Contains(o);
                    var row = new List<Cell> { SectionTools.Tag(o), kind, bad ? ReportL10n.T("Error") : ReportL10n.T("Not calculated"), o.ErrorMessage ?? "" };
                    if (bad) foreach (var cell in row) cell.Fill = Fill(DiagnosticSeverity.Blocker);
                    t.Rows.Add(row);
                }
                document.Table(t);
            }
            else if (active.Count > 0) document.Paragraph(ReportL10n.T("Every active object is calculated."), true);

            var findings = new List<Finding>();
            try
            {
                findings.AddRange(FlowsheetDiagnostics.Diagnose(fs, fs.ErrorMessages));
                foreach (var f in FlowsheetDiagnostics.Check(fs))
                    if (!findings.Any(x => x.Code == f.Code && x.ObjectTag == f.ObjectTag && x.Message == f.Message)) findings.Add(f);
            }
            catch (Exception ex)
            {
                context.Warnings.Add(L10n.T("The flowsheet check failed: {0}", ex.Message));
            }
            var level = entry.Option("Severity", All);
            if (level == Warnings) findings = findings.Where(f => f.Severity != DiagnosticSeverity.Info).ToList();
            else if (level == Blockers) findings = findings.Where(f => f.Severity == DiagnosticSeverity.Blocker).ToList();
            findings = findings.OrderByDescending(f => f.Severity).ThenBy(f => f.ObjectTag ?? "", SectionTools.NaturalOrder).ThenBy(f => f.Code).ToList();

            document.Heading(ReportL10n.T("Flowsheet Check"), 2);
            if (findings.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet check did not find anything to report."), true);
                return;
            }
            var table = new Table { Small = true }.Columns((ReportL10n.T("Severity"), 0.9), (ReportL10n.T("Object"), 1.2), (ReportL10n.T("Finding"), 3.4), (ReportL10n.T("Suggested fix"), 3.4));
            foreach (var f in findings)
            {
                var row = new List<Cell> { SeverityName(f.Severity), string.IsNullOrEmpty(f.ObjectTag) ? ReportL10n.T("Flowsheet") : f.ObjectTag, f.Message ?? "", f.Fix ?? "" };
                var fill = Fill(f.Severity);
                if (fill != null) foreach (var cell in row) cell.Fill = fill;
                table.Rows.Add(row);
            }
            document.Table(table);

            if (!entry.Flag("Explanations")) return;
            var explained = new Table { Small = true }.Columns((ReportL10n.T("Finding"), 2), (ReportL10n.T("What it means"), 3.2), (ReportL10n.T("Why it matters"), 3.2));
            foreach (var code in findings.Select(f => f.Code).Distinct())
            {
                FindingExplanation e;
                try { e = FindingExplanations.For(code); } catch { e = null; }
                if (e == null || string.IsNullOrEmpty(e.Meaning) && string.IsNullOrEmpty(e.Why)) continue;
                explained.Row(string.IsNullOrEmpty(e.Title) ? code : e.Title, e.Meaning ?? "", e.Why ?? "");
            }
            if (explained.Rows.Count > 0) document.Heading(ReportL10n.T("Explanations"), 2).Table(explained);
        }
    }
}
