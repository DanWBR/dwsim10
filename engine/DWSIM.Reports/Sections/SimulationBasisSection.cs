using System;
using System.IO;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.SharedClasses.SystemsOfUnits;

namespace DWSIM.Reports.Sections
{
    /// <summary>What the simulation is built on: its identification, compounds, property packages, reactions and reaction sets.</summary>
    public sealed class SimulationBasisSection : IReportSection
    {
        public const string SectionId = "simulation.basis";

        public string Id => SectionId;
        public string DisplayName => "Simulation Basis";
        public string Description => "The identification of the simulation, its compounds, property packages and reactions.";

        public bool IsAvailable(IFlowsheet flowsheet) => true;

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = false };

        public ReportSectionSchema Describe(IFlowsheet flowsheet) => new ReportSectionSchema();

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var fs = context.Flowsheet;
            var options = fs.FlowsheetOptions;
            var objects = fs.SimulationObjects.Values.Where(o => o?.GraphicObject != null).ToList();
            var streams = objects.Count(o => SectionTools.TypeOf(o) == ObjectType.MaterialStream);
            var energy = objects.Count(o => SectionTools.TypeOf(o) == ObjectType.EnergyStream);

            var info = new Table().Columns((ReportL10n.T("Item"), 1), (ReportL10n.T("Value"), 3));
            void Item(string name, string value) { if (!string.IsNullOrWhiteSpace(value)) info.Row(new Cell(name, null, true), value); }
            Item(ReportL10n.T("Simulation"), options.SimulationName);
            Item(ReportL10n.T("Author"), options.SimulationAuthor);
            Item(ReportL10n.T("Comments"), options.SimulationComments);
            Item(ReportL10n.T("File"), string.IsNullOrEmpty(options.FilePath) ? "" : Path.GetFileName(options.FilePath));
            Item(ReportL10n.T("System of units"), context.Units?.Name);
            Item(ReportL10n.T("Material streams"), streams.ToString());
            Item(ReportL10n.T("Energy streams"), energy.ToString());
            Item(ReportL10n.T("Unit operations and other objects"), (objects.Count - streams - energy).ToString());
            document.Table(info);

            var compounds = fs.SelectedCompounds?.Values.Where(c => c != null).ToList();
            if (compounds != null && compounds.Count > 0)
            {
                string tu = context.Units?.temperature ?? "K", pu = context.Units?.pressure ?? "Pa", mu = context.Units?.molecularWeight ?? "kg/kmol";
                Cell Converted(string unit, double si) => double.IsNaN(si) || si == 0 ? new Cell("") : context.Number(Converter.ConvertFromSI(unit, si));
                var t = new Table();
                t.Column(ReportL10n.T("Compound"), 3).Column(ReportL10n.T("Formula"), 1.6).Column(ReportL10n.T("CAS number"), 1.4)
                    .Column(ReportL10n.T("Molar weight ({0})", mu), 1.4, CellAlign.Right).Column(ReportL10n.T("Normal boiling point ({0})", tu), 1.4, CellAlign.Right)
                    .Column(ReportL10n.T("Critical temperature ({0})", tu), 1.4, CellAlign.Right).Column(ReportL10n.T("Critical pressure ({0})", pu), 1.4, CellAlign.Right)
                    .Column(ReportL10n.T("Acentric factor"), 1.2, CellAlign.Right);
                foreach (var c in compounds)
                    t.Row(c.Name ?? "", c.Formula ?? "", c.CAS_Number ?? "", Converted(mu, c.Molar_Weight), Converted(tu, c.Normal_Boiling_Point),
                        Converted(tu, c.Critical_Temperature), Converted(pu, c.Critical_Pressure), c.Acentric_Factor == 0 ? new Cell("") : context.Number(c.Acentric_Factor));
                document.Heading(ReportL10n.T("Compounds"), 2).Table(t);
            }

            var packages = fs.PropertyPackages?.Values.Where(p => p != null).ToList();
            if (packages != null && packages.Count > 0)
            {
                var t = new Table().Columns((ReportL10n.T("Tag"), 1), (ReportL10n.T("Model"), 2), (ReportL10n.T("Objects"), 3));
                var withPackage = objects.Count(o => { try { return o.PropertyPackage != null; } catch { return false; } });
                foreach (var p in packages)
                {
                    var users = objects.Where(o => { try { return o.PropertyPackage != null && o.PropertyPackage.UniqueID == p.UniqueID; } catch { return false; } })
                        .Select(SectionTools.Tag).OrderBy(s => s, SectionTools.NaturalOrder).ToList();
                    var model = p.Name;
                    if (string.IsNullOrEmpty(model)) { try { model = p.DisplayName; } catch { } }
                    if (string.IsNullOrEmpty(model)) model = p.GetType().Name;
                    t.Row(p.Tag ?? "", model, users.Count > 0 && users.Count == withPackage ? ReportL10n.T("All") : string.Join(", ", users));
                }
                document.Heading(ReportL10n.T("Property Packages"), 2).Table(t);
            }

            var reactions = fs.Reactions?.Values.Where(r => r != null).ToList();
            if (reactions != null && reactions.Count > 0)
            {
                var t = new Table().Columns((ReportL10n.T("Reaction"), 2), (ReportL10n.T("Type"), 1.2), (ReportL10n.T("Phase"), 1), (ReportL10n.T("Base compound"), 1.4), (ReportL10n.T("Equation"), 4));
                foreach (var r in reactions) t.Row(r.Name ?? "", r.ReactionType.ToString(), r.ReactionPhase.ToString(), r.BaseReactant ?? "", r.Equation ?? "");
                document.Heading(ReportL10n.T("Reactions"), 2).Table(t);

                var sets = fs.ReactionSets?.Values.Where(s => s != null && s.Reactions != null && s.Reactions.Count > 0).ToList();
                if (sets != null && sets.Count > 0)
                {
                    var st = new Table().Columns((ReportL10n.T("Reaction set"), 2), (ReportL10n.T("Reactions"), 6));
                    foreach (var s in sets)
                    {
                        var names = s.Reactions.Values.Where(x => x != null && x.IsActive).OrderBy(x => x.Rank)
                            .Select(x => fs.Reactions.TryGetValue(x.ReactionID ?? "", out var r) && r != null ? r.Name : x.ReactionID);
                        st.Row(s.Name ?? "", string.Join(", ", names));
                    }
                    document.Heading(ReportL10n.T("Reaction Sets"), 2).Table(st);
                }
            }
        }
    }
}
