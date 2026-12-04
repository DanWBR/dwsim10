using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums;
using DWSIM.Interfaces.Enums.GraphicObjects;

namespace DWSIM.Reports.Sections
{
    /// <summary>
    /// The unit operations and the other objects that are not streams, one table per kind of object
    /// with the objects in columns. Every kind of object is covered, because the properties come
    /// from the object itself.
    /// </summary>
    public sealed class EquipmentSection : IReportSection
    {
        public const string SectionId = "equipment.summary";

        public string Id => SectionId;
        public string DisplayName => "Equipment Summary";
        public string Description => "The unit operations by kind, with the objects in columns and their properties in rows.";

        static bool IsEquipment(ISimulationObject o)
        {
            var t = SectionTools.TypeOf(o);
            return t != ObjectType.MaterialStream && t != ObjectType.EnergyStream && t != ObjectType.Nenhum;
        }

        public bool IsAvailable(IFlowsheet flowsheet) => flowsheet.SimulationObjects.Values.Any(IsEquipment);

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = true };

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema();
            foreach (var o in flowsheet.SimulationObjects.Values.Where(o => o != null && o.GraphicObject != null && IsEquipment(o)).OrderBy(Kind, SectionTools.NaturalOrder).ThenBy(SectionTools.Tag, SectionTools.NaturalOrder))
                schema.Objects.Add(new ReportChoice(SectionTools.Tag(o), SectionTools.Tag(o), Kind(o)));
            schema.Options.Add(new ReportOptionInfo("AllProperties", L10n.T("Every property of each object"), ReportOptionKind.Flag, "False"));
            schema.Options.Add(new ReportOptionInfo("DynamicProperties", L10n.T("Properties of the dynamic mode"), ReportOptionKind.Flag, "False"));
            return schema;
        }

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

        /// <summary>
        /// The properties of an object for the report: its default ones, or all of them when it does
        /// not name any or the entry asks for all. The properties of the dynamic mode enter when the
        /// flowsheet is in dynamic mode or the entry asks for them.
        /// </summary>
        static List<string> Properties(ISimulationObject o, bool all, bool dynamic)
        {
            string[] list = null;
            if (!all)
            {
                try { list = o.GetDefaultProperties(); } catch { }
            }
            if (list == null || list.Length == 0)
            {
                try { list = o.GetProperties(PropertyType.ALL); } catch { }
            }
            var ids = (list ?? new string[0]).Where(p => !string.IsNullOrEmpty(p)).Distinct();
            if (!dynamic)
            {
                // the extra properties of an object are the ones of the dynamic mode, which a steady state report leaves out
                ICollection<string> extra = null;
                try { extra = (o.ExtraProperties as IDictionary<string, object>)?.Keys; } catch { }
                if (extra != null && extra.Count > 0) ids = ids.Where(p => !extra.Contains(p));
            }
            return ids.ToList();
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var objects = SectionTools.Objects(context, entry, IsEquipment);
            if (objects.Count == 0)
            {
                document.Paragraph(ReportL10n.T("The flowsheet does not have unit operations."), true);
                return;
            }
            var all = entry.Flag("AllProperties");
            var dynamic = context.Flowsheet.DynamicMode || entry.Flag("DynamicProperties");
            foreach (var kind in objects.GroupBy(Kind).OrderBy(g => g.Key, SectionTools.NaturalOrder))
            {
                var items = kind.ToList();
                // the rows are the properties of the objects of this kind, in the order the first object that has each one lists it
                var ids = new List<string>();
                var own = items.ToDictionary(o => o, o => new HashSet<string>(Properties(o, all, dynamic)));
                foreach (var o in items)
                    foreach (var p in Properties(o, all, dynamic))
                        if (!ids.Contains(p)) ids.Add(p);
                if (entry.Properties != null && entry.Properties.Count > 0) ids = entry.Properties.Where(ids.Contains).ToList();

                var table = SectionTools.ColumnTable(ReportL10n.T("Property"), items.Select(SectionTools.Tag), 170, 58, 76);
                foreach (var id in ids)
                {
                    var owner = items.First(o => own[o].Contains(id));
                    var values = items.Select(o => own[o].Contains(id) ? SectionTools.ValueCell(context, SectionTools.Value(o, id, context.Units)) : new Cell("")).ToList();
                    SectionTools.AddRow(table, context.Translate(id), SectionTools.Unit(owner, id, context.Units), values);
                }
                if (table.Rows.Count == 0) continue;
                document.Heading(kind.Key, 2).Table(table);
            }
        }
    }
}
