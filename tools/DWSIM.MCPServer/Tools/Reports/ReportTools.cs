using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using DWSIM.MCPServer.Sessions;
using DWSIM.Reports;

namespace DWSIM.MCPServer.Tools.Reports
{
    /// <summary>The report of the simulation: what a flowsheet can report and the file of the report.</summary>
    public class ReportTools
    {
        private readonly SessionManager _sessions;

        public ReportTools(SessionManager sessions) { _sessions = sessions; }

        [McpTool("dwsim_report_options", "List what the report of a flowsheet can have: the templates, the sections that apply to the flowsheet (with their options) and the reports saved in the simulation. Call it before dwsim_report_generate to pick a template or sections.")]
        public JObject Options(
            [McpParam("Flowsheet handle")] string flowsheet_id)
        {
            var fs = _sessions.GetFlowsheet(flowsheet_id).Inner;
            var templates = new JArray();
            foreach (var t in ReportTemplates.All())
                templates.Add(new JObject { ["id"] = t.BuiltIn ? t.Id : t.Name, ["name"] = t.Name, ["description"] = t.Description, ["built_in"] = t.BuiltIn });
            var sections = new JArray();
            foreach (var entry in ReportGenerator.CreateDefault(fs).Sections)
            {
                var section = ReportSectionRegistry.Get(entry.Section);
                if (section == null) continue;
                var item = new JObject { ["id"] = section.Id, ["name"] = section.DisplayName, ["description"] = section.Description };
                try
                {
                    var schema = section.Describe(fs);
                    item["objects"] = schema.Objects.Count;
                    var options = new JArray();
                    foreach (var o in schema.Options)
                    {
                        var option = new JObject { ["name"] = o.Name, ["label"] = o.Label, ["kind"] = o.Kind.ToString(), ["default"] = o.Default };
                        if (o.Choices != null && o.Choices.Count > 0) option["choices"] = new JArray(o.Choices.ToArray());
                        options.Add(option);
                    }
                    item["options"] = options;
                }
                catch { }
                sections.Add(item);
            }
            return new JObject
            {
                ["formats"] = new JArray(ReportGenerator.Formats),
                ["templates"] = templates,
                ["sections"] = sections,
                ["saved_reports"] = new JArray(ReportStore.Load(fs).Select(d => d.Name).ToArray())
            };
        }

        [McpTool("dwsim_report_generate", "Write the report of a flowsheet to a file. The extension of the file name picks the format: .pdf, .docx, .xlsx, .html, .csv or .txt. Without a template and without a saved report, the report has every section that applies to the flowsheet. Solve the flowsheet first, so that the report has results.")]
        public JObject Generate(
            [McpParam("Flowsheet handle")] string flowsheet_id,
            [McpParam("Full path of the report file, with the extension of the format")] string filepath,
            [McpParam("Template id or name from dwsim_report_options (complete, streams, balance, equipment, troubleshooting, or a template that the user saved)", Required = false)] string template = null,
            [McpParam("Name of a report saved in the simulation, used instead of a template", Required = false)] string saved_report = null,
            [McpParam("Comma-separated section ids to keep, in the order given (for example 'flowsheet.diagram,streams.table'). The other sections are left out", Required = false)] string sections = null,
            [McpParam("Comma-separated tags of the streams and unit operations to report. Without it, every object is reported", Required = false)] string objects = null,
            [McpParam("Section options as 'section.id:Option=value' pairs separated by semicolons (for example 'equipment.summary:AllProperties=true;equipment.profiles:Tables=true')", Required = false)] string options = null,
            [McpParam("Title of the report. Without it, the name of the simulation is the title", Required = false)] string title = null,
            [McpParam("Whether the report has a cover page", Required = false, JsonType = "boolean")] bool? cover = null,
            [McpParam("Whether the report has a table of contents", Required = false, JsonType = "boolean")] bool? contents = null,
            [McpParam("Font family of the text of the report (for example 'Georgia'). Without it, the report uses its own font", Required = false)] string font = null)
        {
            if (string.IsNullOrWhiteSpace(filepath)) throw new ArgumentException("The report needs a file path.");
            var extension = Path.GetExtension(filepath).ToLowerInvariant();
            if (!ReportGenerator.Formats.Contains(extension))
                throw new ArgumentException("The report format '" + extension + "' is not supported. Use one of: " + string.Join(", ", ReportGenerator.Formats) + ".");
            var fs = _sessions.GetFlowsheet(flowsheet_id).Inner;

            ReportDefinition definition;
            if (!string.IsNullOrWhiteSpace(saved_report))
            {
                definition = ReportStore.Find(fs, saved_report.Trim());
                if (definition == null) throw new ArgumentException("The simulation does not have a report named '" + saved_report + "'.");
                definition = definition.Clone();
            }
            else if (!string.IsNullOrWhiteSpace(template))
            {
                var found = ReportTemplates.Get(template.Trim());
                if (found == null) throw new ArgumentException("The report template '" + template + "' was not found. Call dwsim_report_options to list the templates.");
                definition = ReportTemplates.Create(fs, found);
            }
            else definition = ReportGenerator.CreateDefault(fs);

            var all = ReportGenerator.CreateDefault(fs);
            if (!string.IsNullOrWhiteSpace(sections))
            {
                var kept = new List<ReportSectionEntry>();
                foreach (var id in Split(sections, ','))
                {
                    var entry = definition.Sections.FirstOrDefault(e => string.Equals(e.Section, id, StringComparison.OrdinalIgnoreCase))
                        ?? all.Sections.FirstOrDefault(e => string.Equals(e.Section, id, StringComparison.OrdinalIgnoreCase));
                    if (entry == null) throw new ArgumentException("The section '" + id + "' does not apply to this flowsheet. Call dwsim_report_options to list the sections.");
                    if (!kept.Contains(entry)) kept.Add(entry);
                }
                definition.Sections = kept;
            }
            if (!string.IsNullOrWhiteSpace(objects))
            {
                var tags = Split(objects, ',');
                foreach (var entry in definition.Sections)
                {
                    var section = ReportSectionRegistry.Get(entry.Section);
                    if (section == null) continue;
                    List<ReportChoice> choices;
                    try { choices = section.Describe(fs).Objects; } catch { continue; }
                    if (choices.Count == 0) continue;
                    entry.Objects = tags.Where(t => choices.Any(c => string.Equals(c.Id, t, StringComparison.OrdinalIgnoreCase))).ToList();
                }
                // a section that reports objects and has none of the given ones is left out
                definition.Sections = definition.Sections.Where(e =>
                {
                    var section = ReportSectionRegistry.Get(e.Section);
                    if (section == null) return true;
                    try { return section.Describe(fs).Objects.Count == 0 || e.Objects.Count > 0; } catch { return true; }
                }).ToList();
            }
            if (!string.IsNullOrWhiteSpace(options))
            {
                foreach (var pair in Split(options, ';'))
                {
                    var colon = pair.IndexOf(':');
                    var equal = pair.IndexOf('=');
                    if (colon <= 0 || equal <= colon + 1) throw new ArgumentException("The option '" + pair + "' is not in the form 'section.id:Option=value'.");
                    var id = pair.Substring(0, colon).Trim();
                    var entry = definition.Sections.FirstOrDefault(e => string.Equals(e.Section, id, StringComparison.OrdinalIgnoreCase));
                    if (entry == null) throw new ArgumentException("The report does not have the section '" + id + "' that the option '" + pair + "' names.");
                    entry.Options[pair.Substring(colon + 1, equal - colon - 1).Trim()] = pair.Substring(equal + 1).Trim();
                }
            }
            if (!string.IsNullOrWhiteSpace(title)) definition.Title = title.Trim();
            if (cover.HasValue) definition.IncludeCover = cover.Value;
            if (contents.HasValue) definition.IncludeTableOfContents = contents.Value;
            if (!string.IsNullOrWhiteSpace(font)) (definition.Branding ?? (definition.Branding = new ReportBranding())).FontFamily = ReportStyle.CleanFont(font);
            if (definition.Sections.Count == 0) throw new ArgumentException("The report does not have any section left to write.");

            var folder = Path.GetDirectoryName(Path.GetFullPath(filepath));
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            var warnings = ReportGenerator.Generate(fs, definition, filepath);
            return new JObject
            {
                ["saved"] = filepath,
                ["format"] = extension.TrimStart('.'),
                ["size_bytes"] = new FileInfo(filepath).Length,
                ["sections"] = new JArray(definition.Sections.Where(e => e.Enabled).Select(e => e.Section).ToArray()),
                ["warnings"] = new JArray(warnings.ToArray())
            };
        }

        static List<string> Split(string text, char separator) =>
            text.Split(separator).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
    }
}
