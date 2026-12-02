# Simulation Reports

A flowsheet writes its own report: the process flow diagram, the simulation basis, the stream
table, the equipment results, the mass and energy balance, the profiles and curves of the
equipment, the utilities, the sensitivity and optimization studies, the dynamic run and the
diagnostics. The extension of the file name picks the format.

```csharp
var fs = Flowsheet.Load("plant.dwxmz");
fs.Solve();

var warnings = fs.GenerateReport("plant.pdf");
foreach (var w in warnings) Console.WriteLine(w);
```

`GenerateReport` returns what went wrong along the way, and the list is empty when all went
well. A section that fails is reported there and the other sections are still written.

| Extension | What is written |
|-----------|-----------------|
| `.pdf` | The paged report, with cover, table of contents, headers and footers |
| `.docx` | The same report as an editable Word document |
| `.xlsx` | One worksheet per table, with the numbers as numbers |
| `.html` | One self-contained page, with the pictures embedded |
| `.csv` | The tables, one after the other |
| `.txt` | The tables as plain text |

## Choosing what goes in

Without a definition, the report has every section that applies to the flowsheet. To choose,
start from `CreateReportDefinition()` and change it before you generate:

```csharp
using DWSIM.Reports;
using DWSIM.Reports.Sections;

var d = fs.CreateReportDefinition();
d.Title = "Gas Plant, Case 3";
d.IncludeTableOfContents = false;
d.UnitSystem = "SI";
d.NumberFormat = "N2";

// keep three sections, in this order
d.Sections = new[] { FlowsheetDiagramSection.SectionId, StreamTableSection.SectionId, EquipmentSection.SectionId }
    .Select(id => d.Sections.First(e => e.Section == id)).ToList();

// only two streams in the stream table, and every property of each unit operation
d.Sections[1].Objects.AddRange(new[] { "FEED", "PRODUCT" });
d.Sections[2].Set("AllProperties", true);

fs.GenerateReport("case3.docx", d);
```

Each entry of `Sections` is a `ReportSectionEntry`:

| Member | Meaning |
|--------|---------|
| `Section` | The id of the section |
| `Title` | The heading of the section. When it is empty, the section uses its own name |
| `Enabled` | When it is false, the section is skipped |
| `Landscape` | The orientation of the pages of the section. When it is null, the section follows the report |
| `PageBreakBefore` | When it is true, the section starts on a new page |
| `Objects` | The tags of the objects to report. When it is empty, the section reports every object |
| `Properties` | The properties to report. When it is empty, the section reports its default properties |
| `Options` | The options of the section, set with `Set(name, value)` |

## Sections

| Id | Section | Options |
|----|---------|---------|
| `flowsheet.diagram` | Process Flow Diagram | `Rotation` (`auto`, `left`, `none`), `Caption` |
| `simulation.basis` | Simulation Basis | |
| `streams.table` | Stream Table | `EnergyStreams`, `ColumnWidth` |
| `equipment.summary` | Equipment Summary | `AllProperties`, `DynamicProperties` |
| `balance.mass-energy` | Mass and Energy Balance | `Tolerance`, `Units`, `Chart` |
| `equipment.profiles` | Profiles and Curves | `Tables`, `Size` (`Small`, `Medium`, `Large`) |
| `utilities` | Utilities | `Lists`, `Update` |
| `analysis.sensitivity` | Sensitivity Analysis | `Charts`, `Tables` |
| `analysis.optimization` | Optimization | `Chart` |
| `dynamics` | Dynamic Simulation | `Charts`, `Events`, `Tables`, `TableRows` |
| `diagnostics` | Diagnostics | `Severity`, `Explanations` |

A section applies to a flowsheet when the flowsheet has what it reports, so a flowsheet without
a sensitivity study doesn't get the Sensitivity Analysis section. The sensitivity and
optimization sections report the results of the last run of each study, which the simulation
file keeps.

The Patreon edition adds the sections of its tools when the flowsheet has their studies and the
subscription allows them: `plus.safety.hazop`, `plus.safety.lopa`, `plus.safety.moc`, `plus.economics.tea` and
`plus.environment.lca`.

To see what a section offers for one flowsheet, ask the section:

```csharp
var schema = ReportSectionRegistry.Get(StreamTableSection.SectionId).Describe(fs.Inner);
foreach (var o in schema.Objects) Console.WriteLine(o.Id);
foreach (var p in schema.Properties) Console.WriteLine(p.Id + ": " + p.Label);
foreach (var o in schema.Options) Console.WriteLine(o.Name + " (" + o.Kind + "), default " + o.Default);
```

## Templates

A template is a starting point for a report. The program brings five, and a report saved as a
template in the Report window becomes one more.

| Id | Template | Sections |
|----|----------|----------|
| `complete` | Complete Report | Every section that applies to the simulation |
| `streams` | Stream Summary | The diagram and the stream table |
| `balance` | Heat and Material Balance | The diagram, the basis, the stream table and the balance |
| `equipment` | Equipment Report | The diagram, every property of each unit operation, its profiles and its utilities |
| `troubleshooting` | Troubleshooting | The diagnostics and the balance, without a cover |

```csharp
var d = ReportTemplates.Create(fs.Inner, ReportTemplates.Get(ReportTemplates.HeatAndMaterialBalance));
fs.GenerateReport("hmb.xlsx", d);
```

When a template comes from another simulation, `Create` leaves out the sections that don't
apply to this flowsheet and the objects that it doesn't have.

## Branding

`ReportDefinition.Branding` carries what identifies the document: `Company`, `Project`,
`DocumentNumber`, `Revision`, `Author`, the `Logo` (the bytes of a PNG or JPEG picture), the
`AccentColor` of the headings and of the table headers (`#RRGGBB`), the `FontFamily` of the
text and a `FooterNote` that goes next to the date on every page.

```csharp
d.Branding.Company = "ACME Engineering";
d.Branding.DocumentNumber = "RP-1000-001";
d.Branding.Revision = "B";
d.Branding.AccentColor = "#7A1F1F";
d.Branding.FontFamily = "Georgia";
d.Branding.FooterNote = "Confidential";
d.Branding.Logo = File.ReadAllBytes("logo.png");
```

When `FontFamily` is empty, the report uses Calibri. The PDF is drawn with the font when the
computer that writes the report has it, and with the usual font when it doesn't. The Word, Excel
and HTML files carry the name of the font, so the computer that opens them needs to have it.
`ReportStyle.InstalledFonts()` lists the fonts of the computer.

## Reports saved in the simulation

The Report window saves its reports in the simulation file. A script reads them by name and
can save its own:

```csharp
foreach (var saved in fs.ReportDefinitions) Console.WriteLine(saved.Name);

fs.GenerateReport("monthly.pdf", "Monthly Report");

d.Name = "Case 3";
ReportStore.Put(fs.Inner, d);
fs.Save("plant.dwxmz");
```

A definition is also a file: `d.Save("case3.dwrpt")` writes it and
`ReportDefinition.Load("case3.dwrpt")` reads it back, so that one layout serves many
simulations.
