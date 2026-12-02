using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Interfaces;

namespace DWSIM.Reports
{
    /// <summary>
    /// Builds the document of a simulation report from a <see cref="ReportDefinition"/> and writes
    /// it in the format of the file name.
    /// </summary>
    public static class ReportGenerator
    {
        /// <summary>The file extensions that <see cref="Write"/> accepts.</summary>
        public static readonly string[] Formats = { ".pdf", ".docx", ".xlsx", ".html", ".csv", ".txt" };

        /// <summary>A definition with every section that applies to the flowsheet, in the order of the registry.</summary>
        public static ReportDefinition CreateDefault(IFlowsheet flowsheet)
        {
            var d = new ReportDefinition();
            foreach (var s in ReportSectionRegistry.All())
            {
                bool available;
                try { available = s.IsAvailable(flowsheet); } catch { available = false; }
                if (!available) continue;
                var entry = s.CreateDefaultEntry(flowsheet) ?? new ReportSectionEntry();
                entry.Section = s.Id;
                d.Sections.Add(entry);
            }
            return d;
        }

        public static ReportContext CreateContext(IFlowsheet flowsheet, ReportDefinition definition)
        {
            var options = flowsheet.FlowsheetOptions;
            var c = new ReportContext { Flowsheet = flowsheet, Definition = definition, Units = options.SelectedUnitSystem };
            if (!string.IsNullOrEmpty(definition.UnitSystem))
            {
                var su = (flowsheet.AvailableSystemsOfUnits ?? new List<IUnitsOfMeasure>()).FirstOrDefault(u => u != null && string.Equals(u.Name, definition.UnitSystem, StringComparison.OrdinalIgnoreCase));
                if (su != null) c.Units = su;
                else c.Warnings.Add("The system of units '" + definition.UnitSystem + "' was not found, so the report uses the one of the simulation.");
            }
            c.NumberFormat = First(definition.NumberFormat, options.NumberFormat, "N4");
            c.FractionNumberFormat = First(definition.FractionNumberFormat, options.FractionNumberFormat, "N4");
            return c;
        }

        static string First(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";

        public static ReportDocument Build(IFlowsheet flowsheet, ReportDefinition definition) => Build(flowsheet, definition, out _);

        /// <summary>
        /// The document of the report. If a section fails, the document says so in its place and
        /// the other sections are still built.
        /// </summary>
        public static ReportDocument Build(IFlowsheet flowsheet, ReportDefinition definition, out List<string> warnings)
        {
            var context = CreateContext(flowsheet, definition);
            warnings = context.Warnings;
            var options = flowsheet.FlowsheetOptions;
            var b = definition.Branding ?? new ReportBranding();
            var title = First(definition.Title, options.SimulationName, "Simulation Report");
            var doc = new ReportDocument
            {
                Title = title,
                Subtitle = definition.Subtitle ?? "",
                PageSize = definition.PageSize,
                Landscape = definition.Landscape,
                TableOfContents = definition.IncludeTableOfContents,
                Logo = b.Logo,
                HeaderLeft = string.Join("  |  ", new[] { b.Company, b.Project }.Where(s => !string.IsNullOrEmpty(s))),
                HeaderRight = string.Join("  |  ", new[] { b.DocumentNumber, string.IsNullOrEmpty(b.Revision) ? "" : "Rev. " + b.Revision }.Where(s => !string.IsNullOrEmpty(s))),
                Style = ReportStyle.FromAccent(b.AccentColor).WithFont(b.FontFamily),
                FooterLeft = string.IsNullOrWhiteSpace(b.FooterNote) ? "{date}" : "{date}  |  " + b.FooterNote.Trim(),
                FooterRight = "{title}, page {page} of {pages}",
                WordHeaderAndFooter = true
            };
            if (definition.IncludeCover)
            {
                doc.Cover = new ReportCover { Title = title, Subtitle = definition.Subtitle ?? "", Logo = b.Logo }
                    .Field("Company", b.Company)
                    .Field("Project", b.Project)
                    .Field("Document", b.DocumentNumber)
                    .Field("Revision", b.Revision)
                    .Field("Author", First(b.Author, options.SimulationAuthor))
                    .Field("Date", DateTime.Now.ToString("d", context.Culture))
                    .Field("Simulation file", string.IsNullOrEmpty(options.FilePath) ? "" : Path.GetFileName(options.FilePath));
            }

            foreach (var entry in definition.Sections.Where(e => e != null && e.Enabled))
            {
                var section = ReportSectionRegistry.Get(entry.Section);
                if (section == null)
                {
                    context.Warnings.Add("The section '" + entry.Section + "' is not available in this installation.");
                    continue;
                }
                var landscape = entry.Landscape ?? definition.Landscape;
                if (doc.Blocks.Count == 0 || entry.PageBreakBefore || landscape != Orientation(doc)) doc.Section(landscape);
                var heading = First(entry.Title, section.DisplayName);
                doc.Heading(heading);
                try { section.Build(context, entry, doc); }
                catch (Exception ex)
                {
                    context.Warnings.Add(heading + ": " + ex.Message);
                    doc.Paragraph("This section could not be built: " + ex.Message, true);
                }
            }
            return doc;
        }

        /// <summary>The orientation in force at the end of the document.</summary>
        static bool Orientation(ReportDocument doc)
        {
            var last = doc.Blocks.OfType<SectionBreak>().LastOrDefault();
            return last != null ? last.Landscape : doc.Landscape;
        }

        /// <summary>Writes a document as PDF, Word, Excel, HTML, CSV or plain text, by the extension of the file name.</summary>
        public static void Write(ReportDocument document, string path)
        {
            switch ((Path.GetExtension(path) ?? "").ToLowerInvariant())
            {
                case ".pdf": PdfWriter.Write(document, path); break;
                case ".docx": DocxWriter.Write(document, path); break;
                case ".xlsx": XlsxWriter.Write(document, path); break;
                case ".html":
                case ".htm": HtmlWriter.Write(document, path); break;
                case ".csv": CsvWriter.Write(document, path); break;
                case ".txt": TextWriter.Write(document, path); break;
                default: throw new NotSupportedException("The report format '" + Path.GetExtension(path) + "' is not supported. Use .pdf, .docx, .xlsx, .html, .csv or .txt.");
            }
        }

        /// <summary>Builds the report of a flowsheet and writes it. It returns what went wrong along the way.</summary>
        public static List<string> Generate(IFlowsheet flowsheet, ReportDefinition definition, string path)
        {
            var doc = Build(flowsheet, definition, out var warnings);
            Write(doc, path);
            return warnings;
        }
    }
}
