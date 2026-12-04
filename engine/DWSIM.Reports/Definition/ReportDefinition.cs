using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace DWSIM.Reports
{
    /// <summary>
    /// What a simulation report contains: its sections in order, the objects and the properties
    /// of each one, the units, the number formats and the branding. It is saved as JSON, in the
    /// simulation file or as a template file.
    /// </summary>
    public sealed class ReportDefinition
    {
        public int Version = 1;
        public string Name = "Report";

        /// <summary>The title. When it is empty, the report takes the name of the simulation.</summary>
        public string Title = "";
        public string Subtitle = "";

        public PageSize PageSize = PageSize.A4;
        /// <summary>The orientation of the sections that do not set their own.</summary>
        public bool Landscape;
        public bool IncludeCover = true;
        public bool IncludeTableOfContents = true;

        /// <summary>The name of the system of units. When it is empty, the report uses the one of the simulation.</summary>
        public string UnitSystem = "";
        /// <summary>The number formats. When they are empty, the report uses the ones of the simulation.</summary>
        public string NumberFormat = "";
        public string FractionNumberFormat = "";
        /// <summary>
        /// The language of the texts of the report ("en", "pt-BR"). A new report starts with the
        /// language of the interface. When it is empty (a report saved before the option existed),
        /// the report follows the interface.
        /// </summary>
        public string Language = "";

        public ReportBranding Branding = new ReportBranding();
        public List<ReportSectionEntry> Sections = new List<ReportSectionEntry>();

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        public static ReportDefinition FromJson(string json)
        {
            var d = string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<ReportDefinition>(json);
            d = d ?? new ReportDefinition();
            d.Branding = d.Branding ?? new ReportBranding();
            d.Sections = d.Sections ?? new List<ReportSectionEntry>();
            foreach (var s in d.Sections)
            {
                s.Objects = s.Objects ?? new List<string>();
                s.Properties = s.Properties ?? new List<string>();
                s.Options = s.Options ?? new Dictionary<string, string>();
            }
            return d;
        }

        public void Save(string path) => File.WriteAllText(path, ToJson());

        public static ReportDefinition Load(string path) => FromJson(File.ReadAllText(path));

        public ReportDefinition Clone() => FromJson(ToJson());
    }

    /// <summary>What identifies the report on the cover and on the header of each page.</summary>
    public sealed class ReportBranding
    {
        public string Company = "";
        public string Project = "";
        public string DocumentNumber = "";
        public string Revision = "";
        /// <summary>The author. When it is empty, the report uses the author of the simulation.</summary>
        public string Author = "";
        /// <summary>The colour of the headings and of the table headers, as #RRGGBB. When it is empty, the report uses its own blue.</summary>
        public string AccentColor = "";
        /// <summary>The font family of the text. When it is empty, the report uses its own font.</summary>
        public string FontFamily = "";
        /// <summary>A text for the foot of every page, such as a confidentiality notice.</summary>
        public string FooterNote = "";
        /// <summary>The logo as a PNG. The JSON carries it as base64.</summary>
        public byte[] Logo;
    }

    /// <summary>A section of a report: which <see cref="IReportSection"/> builds it, and with what.</summary>
    public sealed class ReportSectionEntry
    {
        /// <summary>The <see cref="IReportSection.Id"/> of the section.</summary>
        public string Section = "";
        /// <summary>The heading. When it is empty, the section uses its own name.</summary>
        public string Title = "";
        public bool Enabled = true;
        /// <summary>The orientation of the pages of the section. When it is null, the section follows the report.</summary>
        public bool? Landscape;
        public bool PageBreakBefore = true;

        /// <summary>The names of the simulation objects, in the order of the report. An empty list means every object the section covers.</summary>
        public List<string> Objects = new List<string>();
        /// <summary>The property identifiers (PROP_MS_0, PROP_MS_102/Water). An empty list means the default properties of the section.</summary>
        public List<string> Properties = new List<string>();
        /// <summary>The options of the section, by name.</summary>
        public Dictionary<string, string> Options = new Dictionary<string, string>();

        public string Option(string name, string fallback = "")
        {
            return Options != null && Options.TryGetValue(name, out var v) && v != null ? v : fallback;
        }

        public bool Flag(string name, bool fallback = false)
        {
            return bool.TryParse(Option(name, null), out var b) ? b : fallback;
        }

        public ReportSectionEntry Set(string name, object value)
        {
            Options[name] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            return this;
        }
    }
}
