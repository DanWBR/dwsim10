using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Interfaces;

namespace DWSIM.Reports
{
    /// <summary>
    /// A kind of report section (the stream table, the equipment summaries, the mass and energy
    /// balance). The engine registers the basic ones, and an extension registers its own in
    /// <see cref="ReportSectionRegistry"/>.
    /// </summary>
    public interface IReportSection
    {
        /// <summary>The identifier that a <see cref="ReportSectionEntry"/> refers to. It does not change between versions.</summary>
        string Id { get; }

        /// <summary>The name that the report window lists, which is also the default heading.</summary>
        string DisplayName { get; }

        string Description { get; }

        /// <summary>When false, the section does not apply to this flowsheet and the report window leaves it out.</summary>
        bool IsAvailable(IFlowsheet flowsheet);

        /// <summary>The entry that a new report receives for this section.</summary>
        ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet);

        /// <summary>What the report window may edit in an entry of this section: the objects, the properties and the options.</summary>
        ReportSectionSchema Describe(IFlowsheet flowsheet);

        /// <summary>Adds the blocks of the section to the document. The heading is already there.</summary>
        void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document);
    }

    /// <summary>What a section receives to build its blocks.</summary>
    public sealed class ReportContext
    {
        public IFlowsheet Flowsheet;
        public ReportDefinition Definition;
        public IUnitsOfMeasure Units;
        public string NumberFormat = "N4";
        public string FractionNumberFormat = "N4";
        public CultureInfo Culture = CultureInfo.CurrentCulture;
        /// <summary>The language of the texts of the report (see <see cref="ReportDefinition.Language"/>).</summary>
        public string Language = "";
        /// <summary>What went wrong while the report was built, for the window to show.</summary>
        public List<string> Warnings = new List<string>();

        /// <summary>The name of a property or the text of a label in the language of the report.</summary>
        public string Translate(string text)
        {
            if (string.IsNullOrEmpty(text) || Flowsheet == null) return text ?? "";
            try
            {
                var s = string.IsNullOrEmpty(Language) ? Flowsheet.GetTranslatedString(text) : Flowsheet.GetTranslatedString(text, Language);
                return string.IsNullOrEmpty(s) ? text : s;
            }
            catch { return text; }
        }

        public string Format(double value) => double.IsNaN(value) || double.IsInfinity(value) ? "" : value.ToString(NumberFormat, Culture);

        public string FormatFraction(double value) => double.IsNaN(value) || double.IsInfinity(value) ? "" : value.ToString(FractionNumberFormat, Culture);

        /// <summary>A numeric cell with the number format of the report.</summary>
        public Cell Number(double value) => double.IsNaN(value) || double.IsInfinity(value) ? new Cell("") : Cell.Num(value, Format(value));
    }

    /// <summary>The report sections that the running program knows.</summary>
    public static class ReportSectionRegistry
    {
        static readonly object Gate = new object();
        // the basic sections, in the order of a new report
        static readonly List<IReportSection> Items = new List<IReportSection>
        {
            new Sections.FlowsheetDiagramSection(),
            new Sections.SimulationBasisSection(),
            new Sections.StreamTableSection(),
            new Sections.EquipmentSection(),
            new Sections.BalanceSection(),
            new Sections.ProfilesSection(),
            new Sections.UtilitiesSection(),
            new Sections.SensitivitySection(),
            new Sections.OptimizationSection(),
            new Sections.DynamicsSection(),
            new Sections.DiagnosticsSection()
        };

        /// <summary>Registers a section. A section with the same identifier replaces the one already there.</summary>
        public static void Register(IReportSection section)
        {
            if (section == null || string.IsNullOrEmpty(section.Id)) return;
            lock (Gate)
            {
                var i = Items.FindIndex(s => string.Equals(s.Id, section.Id, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) Items[i] = section;
                else Items.Add(section);
            }
        }

        public static IReportSection Get(string id)
        {
            lock (Gate) return Items.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The sections in the order they were registered, which is the order of a new report.</summary>
        public static List<IReportSection> All()
        {
            lock (Gate) return Items.ToList();
        }
    }
}
