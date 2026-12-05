using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;

namespace DWSIM.Reports
{
    /// <summary>
    /// What a report window does, without the window: the reports of a simulation, the one being
    /// edited, its sections, the preview pages and the export. The classic and the cross-platform
    /// windows are both a view of this.
    /// </summary>
    public sealed class ReportEditor : IDisposable
    {
        public IFlowsheet Flowsheet { get; }

        /// <summary>The reports of the simulation. The changes reach the simulation with <see cref="Save"/>.</summary>
        public List<ReportDefinition> Definitions { get; }

        public ReportDefinition Current { get; private set; }

        /// <summary>The pages of the last <see cref="Preview"/>.</summary>
        public List<ReportPage> Pages { get; } = new List<ReportPage>();

        /// <summary>What went wrong in the last <see cref="Preview"/> or <see cref="Export"/>.</summary>
        public List<string> Warnings { get; private set; } = new List<string>();

        public ReportEditor(IFlowsheet flowsheet)
        {
            Flowsheet = flowsheet ?? throw new ArgumentNullException(nameof(flowsheet));
            Definitions = ReportStore.Load(flowsheet);
            if (Definitions.Count == 0) Definitions.Add(Fresh());
            Current = Definitions[0];
        }

        /// <summary>A report with every section that applies to the flowsheet and the default branding of the user.</summary>
        ReportDefinition Fresh()
        {
            var d = ReportGenerator.CreateDefault(Flowsheet);
            ReportTemplates.ApplyDefaultBranding(d);
            return d;
        }

        public void Select(int index)
        {
            if (index >= 0 && index < Definitions.Count) Current = Definitions[index];
        }

        /// <summary>A new report with every section that applies to the flowsheet.</summary>
        public ReportDefinition New(string name = null)
        {
            var d = Fresh();
            d.Name = ReportStore.FreeName(Definitions, string.IsNullOrWhiteSpace(name) ? L10n.T("Report") : name);
            Definitions.Add(d);
            return Current = d;
        }

        /// <summary>The templates that a new report may start from.</summary>
        public List<ReportTemplate> Templates => ReportTemplates.All();

        /// <summary>A new report from a template, with the default branding of the user in the fields that the template leaves empty.</summary>
        public ReportDefinition New(ReportTemplate template)
        {
            var d = ReportTemplates.Create(Flowsheet, template);
            ReportTemplates.ApplyDefaultBranding(d);
            d.Name = ReportStore.FreeName(Definitions, string.IsNullOrWhiteSpace(d.Name) ? template.Name : d.Name);
            Definitions.Add(d);
            return Current = d;
        }

        /// <summary>Saves the current report as a template of the user, which the list of templates shows from then on.</summary>
        public string SaveUserTemplate(string name) => ReportTemplates.SaveUserTemplate(Current, name);

        /// <summary>Makes the company, the author, the logo, the colour and the footer note of the current report the ones of every new report.</summary>
        public void SaveBrandingAsDefault() => ReportTemplates.SaveDefaultBranding(Current.Branding);

        public ReportDefinition Duplicate()
        {
            var d = Current.Clone();
            d.Name = ReportStore.FreeName(Definitions, Current.Name + " copy");
            Definitions.Add(d);
            return Current = d;
        }

        /// <summary>Removes the current report. The last one is replaced with a new report, so the list is never empty.</summary>
        public void Delete()
        {
            var i = Definitions.IndexOf(Current);
            Definitions.Remove(Current);
            if (Definitions.Count == 0) Definitions.Add(Fresh());
            Current = Definitions[Math.Max(0, Math.Min(i, Definitions.Count - 1))];
        }

        /// <summary>Renames the current report. It returns false when the name is empty or another report has it.</summary>
        public bool Rename(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return false;
            if (Definitions.Any(d => d != Current && string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))) return false;
            Current.Name = name;
            return true;
        }

        /// <summary>Stores the reports in the simulation, which saves them with its file.</summary>
        public void Save() => ReportStore.Save(Flowsheet, Definitions);

        /// <summary>Adds a report from a template file, under a name that is free.</summary>
        public ReportDefinition Import(string path)
        {
            var d = ReportDefinition.Load(path);
            ReportTemplates.Fit(Flowsheet, d);
            d.Name = ReportStore.FreeName(Definitions, string.IsNullOrWhiteSpace(d.Name) ? Path.GetFileNameWithoutExtension(path) : d.Name);
            Definitions.Add(d);
            return Current = d;
        }

        public void ExportTemplate(string path) => Current.Save(path);

        // ----- sections

        public static IReportSection SectionOf(ReportSectionEntry entry) => entry == null ? null : ReportSectionRegistry.Get(entry.Section);

        /// <summary>The heading of an entry: its own title, or the name of its section.</summary>
        public static string TitleOf(ReportSectionEntry entry)
        {
            if (entry == null) return "";
            if (!string.IsNullOrEmpty(entry.Title)) return entry.Title;
            // the window lists the sections in the language of the interface
            var section = SectionOf(entry);
            return section != null ? L10n.T(section.DisplayName) : entry.Section;
        }

        /// <summary>The sections that apply to the flowsheet, for the window to offer.</summary>
        public List<IReportSection> AvailableSections()
        {
            return ReportSectionRegistry.All().Where(s => { try { return s.IsAvailable(Flowsheet); } catch { return false; } }).ToList();
        }

        public ReportSectionSchema SchemaOf(ReportSectionEntry entry)
        {
            try { return SectionOf(entry)?.Describe(Flowsheet) ?? new ReportSectionSchema(); }
            catch { return new ReportSectionSchema(); }
        }

        /// <summary>Adds a section at the end of the current report. A report may have the same section more than once.</summary>
        public ReportSectionEntry AddSection(string id)
        {
            var section = ReportSectionRegistry.Get(id);
            if (section == null) return null;
            var entry = section.CreateDefaultEntry(Flowsheet) ?? new ReportSectionEntry();
            entry.Section = section.Id;
            Current.Sections.Add(entry);
            return entry;
        }

        public void RemoveSection(int index)
        {
            if (index >= 0 && index < Current.Sections.Count) Current.Sections.RemoveAt(index);
        }

        /// <summary>Moves a section up (-1) or down (+1). It returns the new position.</summary>
        public int MoveSection(int index, int delta)
        {
            var target = index + delta;
            if (index < 0 || index >= Current.Sections.Count || target < 0 || target >= Current.Sections.Count) return index;
            var e = Current.Sections[index];
            Current.Sections.RemoveAt(index);
            Current.Sections.Insert(target, e);
            return target;
        }

        /// <summary>The names of the systems of units of the simulation, for the report to pick one.</summary>
        public List<string> UnitSystems()
        {
            return (Flowsheet.AvailableSystemsOfUnits ?? new List<IUnitsOfMeasure>()).Where(u => u != null && !string.IsNullOrEmpty(u.Name)).Select(u => u.Name).Distinct().ToList();
        }

        // ----- preview and export

        /// <summary>
        /// Builds the current report and renders its pages. It draws the flowsheet, so the caller
        /// runs it on the thread of the interface.
        /// </summary>
        public List<ReportPage> Preview()
        {
            var doc = ReportGenerator.Build(Flowsheet, Current, out var warnings);
            List<ReportPage> pages;
            using (ReportL10n.Use(Current.Language)) pages = PageRenderer.Render(doc);
            ClearPages();
            Pages.AddRange(pages);
            Warnings = warnings;
            return Pages;
        }

        /// <summary>Writes the current report, in the format of the extension of the file name.</summary>
        public void Export(string path)
        {
            Warnings = ReportGenerator.Generate(Flowsheet, Current, path);
        }

        /// <summary>The file filter of a save dialog, in the form "PDF (*.pdf)|*.pdf|...".</summary>
        public static string FileFilter => L10n.T(
            "PDF document (*.pdf)|*.pdf|Word document (*.docx)|*.docx|Excel workbook (*.xlsx)|*.xlsx|Web page (*.html)|*.html|Comma separated values (*.csv)|*.csv|Plain text (*.txt)|*.txt");

        void ClearPages()
        {
            foreach (var p in Pages) p.Dispose();
            Pages.Clear();
        }

        public void Dispose() => ClearPages();
    }
}
