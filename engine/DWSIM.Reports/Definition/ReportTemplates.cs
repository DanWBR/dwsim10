using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Interfaces;
using Newtonsoft.Json;
using DWSIM.Localization;

namespace DWSIM.Reports
{
    /// <summary>A starting point for a new report: one that the program brings, or a file that the user saved.</summary>
    public sealed class ReportTemplate
    {
        public string Id = "";
        public string Name = "";
        public string Description = "";
        /// <summary>The file of a template that the user saved. A template of the program does not have one.</summary>
        public string Path = "";

        public bool BuiltIn => string.IsNullOrEmpty(Path);

        public override string ToString() => Name;
    }

    /// <summary>
    /// The report templates and what a user keeps between simulations: the templates that they
    /// saved and the branding that their new reports start with.
    /// </summary>
    public static class ReportTemplates
    {
        public const string Extension = ".dwrpt";

        public const string Complete = "complete", StreamSummary = "streams", HeatAndMaterialBalance = "balance", Equipment = "equipment", Troubleshooting = "troubleshooting";

        static string folder;

        /// <summary>
        /// The folder of the user for templates and for the default branding. It is created when
        /// something is saved to it.
        /// </summary>
        public static string UserFolder
        {
            get => folder ?? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DWSIM", "Reports");
            set => folder = value;
        }

        static string BrandingFile => System.IO.Path.Combine(UserFolder, "branding.json");

        static readonly List<ReportTemplate> Own = new List<ReportTemplate>
        {
            new ReportTemplate { Id = Complete, Name = L10n.T("Complete Report"), Description = L10n.T("Every section that applies to the simulation.") },
            new ReportTemplate { Id = StreamSummary, Name = L10n.T("Stream Summary"), Description = L10n.T("The flowsheet diagram and the stream table.") },
            new ReportTemplate { Id = HeatAndMaterialBalance, Name = L10n.T("Heat and Material Balance"), Description = L10n.T("The diagram, the simulation basis, the stream table and the mass and energy balance.") },
            new ReportTemplate { Id = Equipment, Name = L10n.T("Equipment Report"), Description = L10n.T("The diagram, every property of each unit operation, its profiles and its utilities.") },
            new ReportTemplate { Id = Troubleshooting, Name = L10n.T("Troubleshooting"), Description = L10n.T("The diagnostics and the mass and energy balance, without a cover.") }
        };

        /// <summary>The templates of the program and then the ones in the folder of the user, by name.</summary>
        public static List<ReportTemplate> All()
        {
            var list = Own.ToList();
            try
            {
                if (Directory.Exists(UserFolder))
                    foreach (var file in Directory.GetFiles(UserFolder, "*" + Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                        list.Add(new ReportTemplate { Id = file, Name = System.IO.Path.GetFileNameWithoutExtension(file), Description = L10n.T("A template that you saved."), Path = file });
            }
            catch { }
            return list;
        }

        public static ReportTemplate Get(string id) => All().FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase) || string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// A new report from a template, for a flowsheet. The sections that do not apply to the
        /// flowsheet are left out, and so are the objects that it does not have.
        /// </summary>
        public static ReportDefinition Create(IFlowsheet flowsheet, ReportTemplate template)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            ReportDefinition d;
            if (!template.BuiltIn)
            {
                d = ReportDefinition.Load(template.Path);
                Fit(flowsheet, d);
                return d;
            }
            d = ReportGenerator.CreateDefault(flowsheet);
            void Keep(params string[] sections)
            {
                d.Sections = sections.Select(id => d.Sections.FirstOrDefault(e => e.Section == id)).Where(e => e != null).ToList();
            }
            switch (template.Id)
            {
                case StreamSummary:
                    Keep(Sections.FlowsheetDiagramSection.SectionId, Sections.StreamTableSection.SectionId);
                    d.IncludeTableOfContents = false;
                    break;
                case HeatAndMaterialBalance:
                    Keep(Sections.FlowsheetDiagramSection.SectionId, Sections.SimulationBasisSection.SectionId, Sections.StreamTableSection.SectionId, Sections.BalanceSection.SectionId);
                    break;
                case Equipment:
                    Keep(Sections.FlowsheetDiagramSection.SectionId, Sections.EquipmentSection.SectionId, Sections.ProfilesSection.SectionId, Sections.UtilitiesSection.SectionId);
                    foreach (var e in d.Sections.Where(e => e.Section == Sections.EquipmentSection.SectionId)) e.Set("AllProperties", true);
                    foreach (var e in d.Sections.Where(e => e.Section == Sections.ProfilesSection.SectionId)) e.Set("Tables", true);
                    break;
                case Troubleshooting:
                    Keep(Sections.DiagnosticsSection.SectionId, Sections.BalanceSection.SectionId);
                    foreach (var e in d.Sections.Where(e => e.Section == Sections.DiagnosticsSection.SectionId)) e.Set("Explanations", true);
                    d.IncludeCover = false;
                    d.IncludeTableOfContents = false;
                    break;
            }
            d.Name = template.Name;
            return d;
        }

        /// <summary>
        /// Makes a report that came from a file fit a flowsheet: it leaves out the sections that
        /// do not apply to it and the objects that it does not have. The sections that this
        /// installation does not know stay, so that the report says that they are missing.
        /// </summary>
        public static void Fit(IFlowsheet flowsheet, ReportDefinition definition)
        {
            foreach (var entry in definition.Sections.ToList())
            {
                var section = ReportSectionRegistry.Get(entry.Section);
                if (section == null) continue;
                bool available;
                try { available = section.IsAvailable(flowsheet); } catch { available = false; }
                if (!available) { definition.Sections.Remove(entry); continue; }
                if (entry.Objects == null || entry.Objects.Count == 0) continue;
                List<ReportChoice> choices;
                try { choices = section.Describe(flowsheet).Objects; } catch { continue; }
                entry.Objects = entry.Objects.Where(o => choices.Any(c => string.Equals(c.Id, o, StringComparison.OrdinalIgnoreCase))).ToList();
            }
        }

        /// <summary>Saves a report as a template of the user, and returns its file. A template with the same name is replaced.</summary>
        public static string SaveUserTemplate(ReportDefinition definition, string name)
        {
            name = string.Concat((name ?? "").Trim().Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            if (name.Length == 0) throw new ArgumentException(L10n.T("The template needs a name."), nameof(name));
            Directory.CreateDirectory(UserFolder);
            var copy = definition.Clone();
            copy.Name = name;
            // the objects belong to one simulation, so a template of the user does not carry them
            foreach (var entry in copy.Sections) entry.Objects.Clear();
            var path = System.IO.Path.Combine(UserFolder, name + Extension);
            copy.Save(path);
            return path;
        }

        /// <summary>The branding that the new reports of this user start with. It is empty until the user saves one.</summary>
        public static ReportBranding DefaultBranding()
        {
            try
            {
                if (File.Exists(BrandingFile)) return JsonConvert.DeserializeObject<ReportBranding>(File.ReadAllText(BrandingFile)) ?? new ReportBranding();
            }
            catch { }
            return new ReportBranding();
        }

        /// <summary>
        /// Saves the branding that the new reports of this user start with. The project, the
        /// document number and the revision belong to one report, so they are not kept.
        /// </summary>
        public static void SaveDefaultBranding(ReportBranding branding)
        {
            var b = branding ?? new ReportBranding();
            var kept = new ReportBranding { Company = b.Company, Author = b.Author, AccentColor = b.AccentColor, FontFamily = b.FontFamily, FooterNote = b.FooterNote, Logo = b.Logo };
            Directory.CreateDirectory(UserFolder);
            File.WriteAllText(BrandingFile, JsonConvert.SerializeObject(kept, Formatting.Indented));
        }

        /// <summary>Gives a report the default branding of the user in the fields that it left empty.</summary>
        public static void ApplyDefaultBranding(ReportDefinition definition)
        {
            var d = DefaultBranding();
            var b = definition.Branding ?? (definition.Branding = new ReportBranding());
            if (string.IsNullOrEmpty(b.Company)) b.Company = d.Company ?? "";
            if (string.IsNullOrEmpty(b.Author)) b.Author = d.Author ?? "";
            if (string.IsNullOrEmpty(b.AccentColor)) b.AccentColor = d.AccentColor ?? "";
            if (string.IsNullOrEmpty(b.FontFamily)) b.FontFamily = d.FontFamily ?? "";
            if (string.IsNullOrEmpty(b.FooterNote)) b.FooterNote = d.FooterNote ?? "";
            if ((b.Logo == null || b.Logo.Length == 0) && d.Logo != null && d.Logo.Length > 0) b.Logo = d.Logo;
        }
    }
}
