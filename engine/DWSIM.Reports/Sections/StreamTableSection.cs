using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums.GraphicObjects;

namespace DWSIM.Reports.Sections
{
    /// <summary>The phases that group the rows of the stream table.</summary>
    public enum StreamPhase { Overall, Vapor, OverallLiquid, Liquid1, Liquid2, Aqueous, Solid }

    /// <summary>
    /// The material stream properties by their identifiers (PROP_MS_n), which do not change between
    /// versions: the phase each one belongs to, which ones are fractions and which ones exist per compound.
    /// </summary>
    public static class StreamProperties
    {
        public const string Prefix = "PROP_MS_";

        static readonly (int from, int to, StreamPhase phase)[] Ranges =
        {
            (0, 11, StreamPhase.Overall), (126, 130, StreamPhase.Overall), (154, 154, StreamPhase.Overall), (205, 210, StreamPhase.Overall), (232, 232, StreamPhase.Overall), (239, 239, StreamPhase.Overall),
            (12, 29, StreamPhase.Vapor), (155, 161, StreamPhase.Vapor), (211, 213, StreamPhase.Vapor), (233, 233, StreamPhase.Vapor), (240, 240, StreamPhase.Vapor), (250, 250, StreamPhase.Vapor), (255, 255, StreamPhase.Vapor), (260, 260, StreamPhase.Vapor),
            (30, 47, StreamPhase.OverallLiquid), (162, 168, StreamPhase.OverallLiquid), (214, 216, StreamPhase.OverallLiquid), (234, 234, StreamPhase.OverallLiquid), (241, 241, StreamPhase.OverallLiquid), (253, 253, StreamPhase.OverallLiquid), (258, 258, StreamPhase.OverallLiquid), (261, 261, StreamPhase.OverallLiquid),
            (48, 65, StreamPhase.Liquid1), (153, 153, StreamPhase.Liquid1), (169, 175, StreamPhase.Liquid1), (217, 219, StreamPhase.Liquid1), (235, 235, StreamPhase.Liquid1), (242, 242, StreamPhase.Liquid1), (246, 249, StreamPhase.Liquid1), (251, 251, StreamPhase.Liquid1), (256, 256, StreamPhase.Liquid1), (262, 262, StreamPhase.Liquid1),
            (66, 83, StreamPhase.Liquid2), (176, 182, StreamPhase.Liquid2), (220, 222, StreamPhase.Liquid2), (236, 236, StreamPhase.Liquid2), (243, 243, StreamPhase.Liquid2), (252, 252, StreamPhase.Liquid2), (257, 257, StreamPhase.Liquid2), (263, 263, StreamPhase.Liquid2),
            (84, 101, StreamPhase.Aqueous), (183, 196, StreamPhase.Aqueous), (223, 228, StreamPhase.Aqueous), (237, 237, StreamPhase.Aqueous), (244, 244, StreamPhase.Aqueous),
            (131, 148, StreamPhase.Solid), (198, 204, StreamPhase.Solid), (229, 231, StreamPhase.Solid), (238, 238, StreamPhase.Solid), (245, 245, StreamPhase.Solid), (254, 254, StreamPhase.Solid), (259, 259, StreamPhase.Solid), (264, 264, StreamPhase.Solid)
        };

        /// <summary>The phase of each property that exists per compound.</summary>
        static readonly Dictionary<int, StreamPhase> Compound = new Dictionary<int, StreamPhase>
        {
            { 102, StreamPhase.Overall }, { 103, StreamPhase.Overall }, { 104, StreamPhase.Overall }, { 105, StreamPhase.Overall },
            { 106, StreamPhase.Vapor }, { 111, StreamPhase.Vapor }, { 116, StreamPhase.Vapor }, { 121, StreamPhase.Vapor },
            { 107, StreamPhase.OverallLiquid }, { 112, StreamPhase.OverallLiquid }, { 117, StreamPhase.OverallLiquid }, { 122, StreamPhase.OverallLiquid },
            { 108, StreamPhase.Liquid1 }, { 113, StreamPhase.Liquid1 }, { 118, StreamPhase.Liquid1 }, { 123, StreamPhase.Liquid1 },
            { 109, StreamPhase.Liquid2 }, { 114, StreamPhase.Liquid2 }, { 119, StreamPhase.Liquid2 }, { 124, StreamPhase.Liquid2 },
            { 110, StreamPhase.Aqueous }, { 115, StreamPhase.Aqueous }, { 120, StreamPhase.Aqueous }, { 125, StreamPhase.Aqueous },
            { 149, StreamPhase.Solid }, { 150, StreamPhase.Solid }, { 151, StreamPhase.Solid }, { 152, StreamPhase.Solid }
        };

        static readonly HashSet<int> Fractions = new HashSet<int>
        {
            27, 28, 29, 45, 46, 47, 63, 64, 65, 81, 82, 83, 99, 100, 101, 146, 147, 148, 260, 261, 262, 263, 264,
            102, 103, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 149, 150
        };

        /// <summary>The molar fraction of each phase in the stream, which tells whether the phase is there.</summary>
        static readonly Dictionary<StreamPhase, int> Presence = new Dictionary<StreamPhase, int>
        {
            { StreamPhase.Vapor, 27 }, { StreamPhase.OverallLiquid, 45 }, { StreamPhase.Liquid1, 63 }, { StreamPhase.Liquid2, 81 }, { StreamPhase.Aqueous, 99 }, { StreamPhase.Solid, 146 }
        };

        /// <summary>The number of an identifier (PROP_MS_102/Water gives 102 and Water), or -1 when it is not a stream property.</summary>
        public static int Number(string id, out string compound)
        {
            compound = null;
            if (string.IsNullOrEmpty(id) || !id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return -1;
            var rest = id.Substring(Prefix.Length);
            var slash = rest.IndexOf('/');
            if (slash >= 0) { compound = rest.Substring(slash + 1); rest = rest.Substring(0, slash); }
            return int.TryParse(rest, out var n) ? n : -1;
        }

        public static string Id(int number, string compound = null) => Prefix + number + (string.IsNullOrEmpty(compound) ? "" : "/" + compound);

        public static bool IsPerCompound(int number) => Compound.ContainsKey(number);

        public static bool IsFraction(int number) => Fractions.Contains(number);

        public static StreamPhase PhaseOf(int number)
        {
            if (Compound.TryGetValue(number, out var p)) return p;
            // how much of the stream each phase is belongs with the conditions of the stream
            if (Fractions.Contains(number)) return StreamPhase.Overall;
            foreach (var r in Ranges) if (number >= r.from && number <= r.to) return r.phase;
            return StreamPhase.Overall;
        }

        /// <summary>The identifier of the molar fraction of a phase, or null for the stream as a whole.</summary>
        public static string PresenceOf(StreamPhase phase) => Presence.TryGetValue(phase, out var n) ? Id(n) : null;

        public static string Title(StreamPhase phase)
        {
            switch (phase)
            {
                // the caller translates: the document in the language of the report, the window in the one of the interface
                case StreamPhase.Vapor: return "Vapor Phase";
                case StreamPhase.OverallLiquid: return "Overall Liquid Phase";
                case StreamPhase.Liquid1: return "Liquid Phase 1";
                case StreamPhase.Liquid2: return "Liquid Phase 2";
                case StreamPhase.Aqueous: return "Aqueous Phase";
                case StreamPhase.Solid: return "Solid Phase";
                default: return "Overall";
            }
        }

        /// <summary>Every property that a stream table may show, in the order of the phases. A composition is one entry for all the compounds.</summary>
        public static List<int> All()
        {
            var numbers = new List<int>();
            foreach (StreamPhase phase in Enum.GetValues(typeof(StreamPhase)))
            {
                foreach (var r in Ranges.Where(r => r.phase == phase))
                    for (var n = r.from; n <= r.to; n++) numbers.Add(n);
                numbers.AddRange(Compound.Where(c => c.Value == phase).Select(c => c.Key).OrderBy(n => n));
            }
            return numbers;
        }

        /// <summary>The properties of a new stream table: conditions, phase fractions, the main properties of each phase and the overall composition.</summary>
        public static List<string> Default()
        {
            var numbers = new[]
            {
                0, 1, 2, 3, 4, 7, 8, 154, 6, 5, 27, 28,
                23, 24, 25, 12, 13, 14, 21, 20, 18, 26,
                59, 60, 61, 48, 49, 50, 57, 56, 54,
                77, 78, 79, 66, 67, 68, 75, 74, 72,
                142, 143, 131, 132,
                102, 103
            };
            return numbers.Select(n => Id(n)).ToList();
        }
    }

    /// <summary>
    /// The stream table: the material streams in columns and their properties in rows, grouped by
    /// phase, with the compositions per compound. The properties come by identifier, so a stream with
    /// extra properties reads the same as the others. The energy streams follow in their own table.
    /// </summary>
    public sealed class StreamTableSection : IReportSection
    {
        public const string SectionId = "streams.table";

        public string Id => SectionId;
        public string DisplayName => "Stream Table";
        public string Description => "The material streams in columns, with their properties grouped by phase and their compositions, and the energy streams.";

        public bool IsAvailable(IFlowsheet flowsheet) =>
            flowsheet.SimulationObjects.Values.Any(o => { var t = SectionTools.TypeOf(o); return t == ObjectType.MaterialStream || t == ObjectType.EnergyStream; });

        public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet)
        {
            return new ReportSectionEntry { Landscape = true, Properties = StreamProperties.Default() };
        }

        public ReportSectionSchema Describe(IFlowsheet flowsheet)
        {
            var schema = new ReportSectionSchema { DefaultProperties = StreamProperties.Default() };
            foreach (var o in flowsheet.SimulationObjects.Values.Where(o => SectionTools.TypeOf(o) == ObjectType.MaterialStream).OrderBy(SectionTools.Tag, SectionTools.NaturalOrder))
                schema.Objects.Add(new ReportChoice(SectionTools.Tag(o), SectionTools.Tag(o)));
            foreach (var n in StreamProperties.All())
            {
                var id = StreamProperties.Id(n);
                string name;
                try { name = flowsheet.GetTranslatedString(id); } catch { name = id; }
                // a number without a name is not a property of the stream
                if (string.IsNullOrEmpty(name) || name == id) continue;
                schema.Properties.Add(new ReportChoice(id, StreamProperties.IsPerCompound(n) ? L10n.T("{0}, per compound", name) : name, L10n.T(StreamProperties.Title(StreamProperties.PhaseOf(n)))));
            }
            schema.Options.Add(new ReportOptionInfo("EnergyStreams", L10n.T("Table of the energy streams"), ReportOptionKind.Flag, "True"));
            schema.Options.Add(new ReportOptionInfo("ColumnWidth", L10n.T("Width of a stream column (points)"), ReportOptionKind.Number, "66"));
            return schema;
        }

        public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
        {
            var streams = SectionTools.Objects(context, entry, o => SectionTools.TypeOf(o) == ObjectType.MaterialStream);
            if (streams.Count > 0) document.Table(MaterialTable(context, entry, streams));

            if (entry.Flag("EnergyStreams", true))
            {
                var energy = SectionTools.Objects(context, new ReportSectionEntry(), o => SectionTools.TypeOf(o) == ObjectType.EnergyStream);
                if (energy.Count > 0)
                {
                    const string id = "PROP_ES_0";
                    var t = new Table();
                    t.Column(ReportL10n.T("Energy stream"), 3).Column(context.Translate(id), 2, CellAlign.Right).Column(ReportL10n.T("Unit"), 1);
                    foreach (var e in energy) t.Row(SectionTools.Tag(e), SectionTools.ValueCell(context, SectionTools.Value(e, id, context.Units)), SectionTools.Unit(e, id, context.Units));
                    if (streams.Count > 0) document.Heading(ReportL10n.T("Energy Streams"), 2);
                    document.Table(t);
                }
            }
            else if (streams.Count == 0) document.Paragraph(ReportL10n.T("The flowsheet does not have material streams."), true);
        }

        static Table MaterialTable(ReportContext context, ReportSectionEntry entry, List<ISimulationObject> streams)
        {
            var units = context.Units;
            var ids = entry.Properties != null && entry.Properties.Count > 0 ? entry.Properties : StreamProperties.Default();
            var compounds = context.Flowsheet.SelectedCompounds?.Keys.ToList() ?? new List<string>();
            var width = double.TryParse(entry.Option("ColumnWidth"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cw) && cw >= 30 ? cw : 66;
            var table = SectionTools.ColumnTable(ReportL10n.T("Property"), streams.Select(SectionTools.Tag), 150, 58, width);

            // a phase that a stream does not have leaves its cells empty
            var present = new Dictionary<StreamPhase, bool[]>();
            foreach (StreamPhase phase in Enum.GetValues(typeof(StreamPhase)))
            {
                var id = StreamProperties.PresenceOf(phase);
                present[phase] = streams.Select(s => id == null || (SectionTools.IsNumber(SectionTools.Value(s, id, units), out var f) && f > 0)).ToArray();
            }

            foreach (StreamPhase phase in Enum.GetValues(typeof(StreamPhase)))
            {
                if (!present[phase].Any(p => p)) continue;
                var plain = new List<List<Cell>>();
                var perCompound = new List<(string title, List<List<Cell>> rows)>();
                var probe = new Table();

                foreach (var id in ids)
                {
                    var number = StreamProperties.Number(id, out var compound);
                    if (number < 0 || StreamProperties.PhaseOf(number) != phase) continue;
                    var fraction = StreamProperties.IsFraction(number);
                    List<Cell> Values(string property) => streams.Select((s, i) => present[phase][i] ? SectionTools.ValueCell(context, SectionTools.Value(s, property, units), fraction) : new Cell("")).ToList();
                    var name = context.Translate(StreamProperties.Id(number));
                    var unit = SectionTools.Unit(streams[0], StreamProperties.Id(number, StreamProperties.IsPerCompound(number) ? compounds.FirstOrDefault() : null), units);

                    if (!StreamProperties.IsPerCompound(number))
                    {
                        probe.Rows.Clear();
                        if (SectionTools.AddRow(probe, phase == StreamPhase.Overall ? name : SectionTools.WithoutSuffix(name), unit, Values(StreamProperties.Id(number)))) plain.Add(probe.Rows[0]);
                        continue;
                    }
                    // a composition: one row per compound, or the single compound that the identifier names
                    var rows = new List<List<Cell>>();
                    foreach (var c in compound != null ? new List<string> { compound } : compounds)
                    {
                        probe.Rows.Clear();
                        if (SectionTools.AddRow(probe, c, unit, Values(StreamProperties.Id(number, c)))) rows.Add(probe.Rows[0]);
                    }
                    if (rows.Count == 0) continue;
                    var existing = perCompound.FindIndex(g => g.title == name);
                    if (existing >= 0) perCompound[existing].rows.AddRange(rows);
                    else perCompound.Add((name, rows));
                }

                if (plain.Count > 0)
                {
                    table.Group(ReportL10n.T(StreamProperties.Title(phase)));
                    table.Rows.AddRange(plain);
                }
                foreach (var g in perCompound)
                {
                    table.Group(g.title);
                    table.Rows.AddRange(g.rows);
                }
            }
            return table;
        }
    }
}
