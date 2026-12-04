//    The simulation report: its basic sections against a solved flowsheet.
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Localization;
using DWSIM.Reports;
using DWSIM.Reports.Sections;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    [TestFixture]
    public class SimulationReportTests
    {
        string userFolder;

        /// <summary>The templates and the default branding of the user go to a folder of the test, so that the machine does not change the results.</summary>
        [OneTimeSetUp]
        public void UseATestFolderForTheUser()
        {
            userFolder = Path.Combine(Path.GetTempPath(), "dwsim-report-user-" + Guid.NewGuid().ToString("N"));
            ReportTemplates.UserFolder = userFolder;
        }

        [OneTimeTearDown]
        public void RemoveTheTestFolder()
        {
            ReportTemplates.UserFolder = null;
            try { Directory.Delete(userFolder, true); } catch { }
        }

        /// <summary>A separator that splits a wet gas, and a heater on the gas with its energy stream.</summary>
        static Flowsheet Plant()
        {
            var fs = Flowsheet.Create("Report plant").WithCompounds("Methane", "Water").WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("S-1").At(40.0.Celsius(), 2000000.0.Pascal()).WithMassFlow(3.0.KgPerSecond())
                .WithComposition(c => c.Mole("Methane", 0.9).Mole("Water", 0.1));
            var gas = fs.AddMaterialStream("S-2");
            var liquid = fs.AddMaterialStream("S-10");
            var hot = fs.AddMaterialStream("S-3");
            var duty = fs.AddEnergyStream("Q-1");
            fs.AddSeparator("V-1").ConnectFeed(feed, 0).ConnectProduct(gas, 0).ConnectProduct(liquid, 1);
            fs.AddHeater("H-1").WithOutletTemperature(90.0.Celsius()).ConnectFeed(gas).ConnectProduct(hot).ConnectEnergyFeed(duty, 1);
            fs.Solve();
            fs.Inner.FlowsheetOptions.SimulationName = "Report plant";
            fs.Inner.FlowsheetOptions.SimulationAuthor = "The tester";
            return fs;
        }

        static Table StreamTable(ReportDocument doc) => doc.Blocks.OfType<Table>().First(t => t.Header.Count > 2 && t.Header[0] == "Property" && t.Header.Contains("S-1"));

        static List<Cell> Row(Table t, string group, string name)
        {
            var inGroup = false;
            foreach (var row in t.Rows)
            {
                if (Table.IsGroup(row)) { inGroup = row[0].Text == group; continue; }
                if (inGroup && row[0].Text == name) return row;
            }
            return null;
        }

        [Test]
        public void TheDefaultReportHasTheBasicSectionsInOrder()
        {
            var fs = Plant();
            var d = fs.CreateReportDefinition();
            Assert.That(d.Sections.Select(s => s.Section).Take(4), Is.EqualTo(new[] { FlowsheetDiagramSection.SectionId, SimulationBasisSection.SectionId, StreamTableSection.SectionId, EquipmentSection.SectionId }));

            var doc = ReportGenerator.Build(fs.Inner, d, out var warnings);
            Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
            Assert.That(doc.Cover.Title, Is.EqualTo("Report plant"));
            Assert.That(doc.Blocks.OfType<Heading>().Where(h => h.Level == 1).Select(h => h.Text),
                Is.EqualTo(new[] { "Process Flow Diagram", "Simulation Basis", "Stream Table", "Equipment Summary", "Mass and Energy Balance", "Diagnostics" }));
            Assert.That(doc.Blocks.OfType<VectorPicture>().Count(), Is.EqualTo(2), "the diagram and the chart of the feeds and the products");
            Assert.That(doc.Blocks.OfType<Heading>().Select(h => h.Text), Does.Contain("Compounds").And.Contain("Property Packages").And.Contain("Energy Streams"));
        }

        [Test]
        public void TheStreamTableReadsThePropertiesByIdentifier()
        {
            var fs = Plant();
            var su = fs.Inner.FlowsheetOptions.SelectedUnitSystem;
            var doc = ReportGenerator.Build(fs.Inner, fs.CreateReportDefinition(), out _);
            var t = StreamTable(doc);

            // the streams come in the order people read the tags
            Assert.That(t.Header, Is.EqualTo(new[] { "Property", "Unit", "S-1", "S-2", "S-3", "S-10" }));
            Assert.That(t.FixedWidths && t.RepeatColumns == 2);

            var feed = fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "S-1");
            var temperature = t.Rows.First(r => !Table.IsGroup(r) && r[2].Number.HasValue);
            Assert.That(Table.IsGroup(t.Rows[0]) && t.Rows[0][0].Text == "Overall");
            Assert.That(temperature[2].Number.Value, Is.EqualTo(Convert.ToDouble(feed.GetPropertyValue("PROP_MS_0", su))).Within(1e-9));
            Assert.That(temperature[1].Text, Is.EqualTo(su.temperature));
            Assert.That(temperature[4].Number.Value, Is.EqualTo(Convert.ToDouble(fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "S-3").GetPropertyValue("PROP_MS_0", su))).Within(1e-9));

            // the gas does not have a liquid phase and the liquid does not have a vapor one, so those cells are empty
            var vapor = t.Rows.SkipWhile(r => !(Table.IsGroup(r) && r[0].Text == "Vapor Phase")).Skip(1).First();
            Assert.That(vapor[3].Number.HasValue, "S-2 is vapor");
            Assert.That(vapor[5].Text, Is.Empty, "S-10 is liquid");
            var liquid = t.Rows.SkipWhile(r => !(Table.IsGroup(r) && r[0].Text == "Liquid Phase 1")).Skip(1).First();
            Assert.That(liquid[5].Number.HasValue, "S-10 is liquid");
            Assert.That(liquid[3].Text, Is.Empty, "S-2 is vapor");
            Assert.That(t.Rows.Any(r => Table.IsGroup(r) && r[0].Text == "Liquid Phase 2"), Is.False, "a phase that none of the streams has is left out");

            // the molar fractions of the feed, one row per compound
            var group = t.Rows.FindIndex(r => Table.IsGroup(r) && r[0].Text.StartsWith("Molar Fraction"));
            Assert.That(group, Is.GreaterThan(0));
            Assert.That(t.Rows[group + 1][0].Text, Is.EqualTo("Methane"));
            Assert.That(t.Rows[group + 2][0].Text, Is.EqualTo("Water"));
            Assert.That(t.Rows[group + 1][2].Number.Value, Is.EqualTo(0.9).Within(1e-6));
            Assert.That(t.Rows[group + 1][2].Number.Value + t.Rows[group + 2][2].Number.Value, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void AnExtraPropertyOfAStreamDoesNotMoveTheOthers()
        {
            var fs = Plant();
            string Dump() => string.Join("\n", StreamTable(ReportGenerator.Build(fs.Inner, fs.CreateReportDefinition(), out _)).Rows.Select(r => string.Join("|", r.Select(c => c.Text))));
            var before = Dump();
            var feed = fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "S-1");
            ((IDictionary<string, object>)feed.ExtraProperties)["MyNote"] = 12.5;
            ((IDictionary<string, object>)feed.ExtraProperties)["Another"] = "text";
            Assert.That(Dump(), Is.EqualTo(before));
        }

        [Test]
        public void TheEntryChoosesTheStreamsAndTheProperties()
        {
            var fs = Plant();
            var d = fs.CreateReportDefinition();
            var entry = d.Sections.Single(s => s.Section == StreamTableSection.SectionId);
            entry.Objects = new List<string> { "S-10", "S-1", "S-99" };
            entry.Properties = new List<string> { "PROP_MS_1", "PROP_MS_0", "PROP_MS_102/Water" };
            entry.Set("EnergyStreams", false);
            var doc = ReportGenerator.Build(fs.Inner, d, out var warnings);
            var t = StreamTable(doc);
            Assert.That(t.Header.Skip(2), Is.EqualTo(new[] { "S-10", "S-1" }));
            Assert.That(warnings.Single(), Does.Contain("S-99"));
            var rows = t.Rows.Where(r => !Table.IsGroup(r)).ToList();
            Assert.That(rows.Count, Is.EqualTo(3));
            Assert.That(rows[0][1].Text, Is.EqualTo(fs.Inner.FlowsheetOptions.SelectedUnitSystem.pressure), "the pressure comes first, as the entry lists it");
            Assert.That(rows[2][0].Text, Is.EqualTo("Water"));
            Assert.That(doc.Blocks.OfType<Heading>().Select(h => h.Text), Does.Not.Contain("Energy Streams"));
        }

        [Test]
        public void TheEquipmentSummaryCoversEveryKindOfObject()
        {
            var fs = Plant();
            var doc = ReportGenerator.Build(fs.Inner, fs.CreateReportDefinition(), out _);
            var tables = doc.Blocks.OfType<Table>().Where(t => t.Header.Count == 3 && t.Header[0] == "Property" && (t.Header[2] == "V-1" || t.Header[2] == "H-1")).ToList();
            Assert.That(tables.Select(t => t.Header[2]).OrderBy(s => s), Is.EqualTo(new[] { "H-1", "V-1" }));
            var heater = tables.Single(t => t.Header[2] == "H-1");
            Assert.That(heater.Rows.Count, Is.GreaterThan(2));
            Assert.That(heater.Rows.Any(r => r[2].Number.HasValue), "the heater has numeric results");
        }

        [Test]
        public void TheReportIsWrittenInEveryFormat()
        {
            var fs = Plant();
            var folder = Path.Combine(Path.GetTempPath(), "dwsim-report-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var ext in ReportGenerator.Formats)
                {
                    var path = Path.Combine(folder, "plant" + ext);
                    Assert.That(fs.GenerateReport(path), Is.Empty, ext);
                    Assert.That(new FileInfo(path).Length, Is.GreaterThan(2000), ext);
                }
                Assert.That(File.ReadAllText(Path.Combine(folder, "plant.html")), Does.Contain("S-10").And.Contain("Methane").And.Contain("data:image/png;base64,"));
                var pages = PageRenderer.Render(ReportGenerator.Build(fs.Inner, fs.CreateReportDefinition(), out _));
                Assert.That(pages.Count, Is.GreaterThanOrEqualTo(6), "cover, contents and the four sections");
                var dump = Environment.GetEnvironmentVariable("REPORT_DUMP");
                if (!string.IsNullOrEmpty(dump))
                {
                    for (var i = 0; i < pages.Count; i++) File.WriteAllBytes(Path.Combine(dump, "plant-page" + (i + 1) + ".png"), pages[i].ToPng(1.3f));
                    File.Copy(Path.Combine(folder, "plant.pdf"), Path.Combine(dump, "plant.pdf"), true);
                }
                foreach (var p in pages) p.Dispose();
            }
            finally { try { Directory.Delete(folder, true); } catch { } }
        }

        [Test]
        public void TheDefinitionsAreSavedWithTheSimulation()
        {
            var fs = Plant();
            var d = fs.CreateReportDefinition();
            d.Name = "Streams only";
            d.Branding.Company = "ACME";
            d.Sections.RemoveAll(s => s.Section != StreamTableSection.SectionId);
            fs.SaveReportDefinition(d);
            var second = fs.CreateReportDefinition();
            second.Name = "Full";
            fs.SaveReportDefinition(second);
            d.Title = "Changed";
            fs.SaveReportDefinition(d);
            Assert.That(fs.ReportDefinitions.Select(x => x.Name), Is.EqualTo(new[] { "Streams only", "Full" }));

            var path = Path.Combine(Path.GetTempPath(), "dwsim-report-" + Guid.NewGuid().ToString("N") + ".dwxmz");
            try
            {
                fs.Save(path);
                var loaded = Flowsheet.Load(path);
                var saved = loaded.ReportDefinitions;
                Assert.That(saved.Select(x => x.Name), Is.EqualTo(new[] { "Streams only", "Full" }));
                Assert.That(saved[0].Title, Is.EqualTo("Changed"));
                Assert.That(saved[0].Branding.Company, Is.EqualTo("ACME"));
                Assert.That(saved[0].Sections.Single().Properties, Is.EqualTo(StreamProperties.Default()));
                var report = Path.ChangeExtension(path, ".html");
                Assert.That(loaded.GenerateReport(report, "Streams only"), Is.Empty);
                Assert.That(File.ReadAllText(report), Does.Contain("S-10"));
                File.Delete(report);
                Assert.Throws<ArgumentException>(() => loaded.GenerateReport(report, "Missing"));
            }
            finally { try { File.Delete(path); } catch { } }
        }

        [Test]
        public void AWideFlowsheetIsTurnedToTheLeftOnAPortraitPage()
        {
            var fs = Plant();
            VectorPicture Diagram(bool? landscape, string rotation)
            {
                var d = fs.CreateReportDefinition();
                d.Sections.RemoveAll(s => s.Section != FlowsheetDiagramSection.SectionId);
                d.Sections[0].Landscape = landscape;
                if (rotation != null) d.Sections[0].Set("Rotation", rotation);
                return ReportGenerator.Build(fs.Inner, d, out _).Blocks.OfType<VectorPicture>().Single();
            }
            Assert.That(Diagram(true, null).Aspect, Is.LessThan(1), "wide on a landscape page stays upright");
            Assert.That(Diagram(false, null).Aspect, Is.GreaterThan(1), "wide on a portrait page is turned");
            Assert.That(Diagram(false, "none").Aspect, Is.LessThan(1));
            Assert.That(Diagram(true, "left").Aspect, Is.GreaterThan(1));
            var dump = Environment.GetEnvironmentVariable("REPORT_DUMP");
            if (!string.IsNullOrEmpty(dump)) File.WriteAllBytes(Path.Combine(dump, "plant-turned.png"), Diagram(false, null).ToPng(700));
        }

        [Test]
        public void TheEditorKeepsTheReportsOfTheSimulation()
        {
            var fs = Plant();
            using (var editor = new ReportEditor(fs.Inner))
            {
                Assert.That(editor.Definitions.Count, Is.EqualTo(1), "a simulation without reports starts with the default one");
                Assert.That(editor.Current.Sections.Select(s => s.Section), Is.EqualTo(new[] { FlowsheetDiagramSection.SectionId, SimulationBasisSection.SectionId, StreamTableSection.SectionId, EquipmentSection.SectionId, BalanceSection.SectionId, DiagnosticsSection.SectionId }));
                var copy = editor.Duplicate();
                Assert.That(copy.Name, Is.EqualTo("Report copy"));
                Assert.That(editor.Rename("Report"), Is.False, "another report has the name");
                Assert.That(editor.Rename("Streams"), Is.True);
                Assert.That(editor.MoveSection(2, -1), Is.EqualTo(1));
                Assert.That(editor.MoveSection(0, -1), Is.EqualTo(0));
                editor.RemoveSection(0);
                Assert.That(editor.Current.Sections[0].Section, Is.EqualTo(StreamTableSection.SectionId));
                Assert.That(editor.AddSection(EquipmentSection.SectionId), Is.Not.Null);
                Assert.That(editor.Current.Sections.Count, Is.EqualTo(6));

                var schema = editor.SchemaOf(editor.Current.Sections[0]);
                Assert.That(schema.Objects.Select(o => o.Id), Is.EqualTo(new[] { "S-1", "S-2", "S-3", "S-10" }));
                Assert.That(schema.Properties.Select(x => x.Id), Is.SupersetOf(StreamProperties.Default()));
                Assert.That(schema.Properties.Select(x => x.Id), Is.Unique);
                Assert.That(schema.Properties.First(x => x.Id == "PROP_MS_102").Label, Does.EndWith("per compound"));
                Assert.That(schema.Options.Select(o => o.Name), Is.EqualTo(new[] { "EnergyStreams", "ColumnWidth" }));
                Assert.That(editor.SchemaOf(editor.Current.Sections.Last()).Objects.Select(o => o.Id), Is.EquivalentTo(new[] { "V-1", "H-1" }));

                var pages = editor.Preview();
                Assert.That(pages.Count, Is.GreaterThanOrEqualTo(5));
                Assert.That(editor.Warnings, Is.Empty);
                Assert.That(editor.Preview(), Is.SameAs(editor.Pages), "a new preview replaces the pages");

                editor.Save();
                Assert.That(fs.ReportDefinitions.Select(d => d.Name), Is.EqualTo(new[] { "Report", "Streams" }));
                editor.Delete();
                Assert.That(editor.Current.Name, Is.EqualTo("Report"));
                editor.Delete();
                Assert.That(editor.Definitions.Count, Is.EqualTo(1), "the list is never empty");

                var template = Path.Combine(Path.GetTempPath(), "dwsim-report-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    editor.Current.Title = "From a template";
                    editor.ExportTemplate(template);
                    Assert.That(editor.Import(template).Title, Is.EqualTo("From a template"));
                    Assert.That(editor.Current.Name, Is.EqualTo("Report 2"));
                }
                finally { try { File.Delete(template); } catch { } }
            }
        }

        [Test]
        public void TheTablesAreWrittenAsCsvAndAsText()
        {
            var fs = Plant();
            var doc = ReportGenerator.Build(fs.Inner, fs.CreateReportDefinition(), out _);
            var csv = CsvWriter.Text(doc).Replace("\r", "").Split('\n');
            Assert.That(csv, Has.Some.EqualTo("Property,Unit,S-1,S-2,S-3,S-10"));
            Assert.That(csv, Has.Some.StartsWith("Temperature,C,40,"));
            var text = DWSIM.Reports.TextWriter.Text(doc);
            Assert.That(text, Does.Contain("Stream Table").And.Contain("[Vapor Phase]").And.Contain("Gas-Liquid Separator"));
        }

        [Test]
        public void TheAutomationFlowsheetWritesTheReportToAStream()
        {
            var fs = Plant();
            var automation = (DWSIM.Automation.Flowsheet2)fs.Inner;
            using (var all = new MemoryStream())
            using (var some = new MemoryStream())
            {
                automation.GenerateReport(null, "PDF", all);
                Assert.That(System.Text.Encoding.ASCII.GetString(all.ToArray(), 0, 5), Is.EqualTo("%PDF-"));
                var chosen = fs.Inner.SimulationObjects.Values.Where(o => o.GraphicObject.Tag == "S-1" || o.GraphicObject.Tag == "S-3").ToList();
                automation.GenerateReport(chosen, "csv", some);
                var csv = System.Text.Encoding.UTF8.GetString(some.ToArray());
                Assert.That(csv, Does.Contain("Property,Unit,S-1,S-3"));
                Assert.That(csv, Does.Not.Contain("Gas-Liquid Separator"), "the equipment summary has none of the chosen objects");
                Assert.Throws<NotImplementedException>(() => automation.GenerateReport(null, "ODT", some));
            }
        }

        static string SamplesFolder()
        {
            var folder = TestContext.CurrentContext.TestDirectory;
            while (folder != null && !Directory.Exists(Path.Combine(folder, "tests", "flowsheets"))) folder = Path.GetDirectoryName(folder);
            Assert.That(folder, Is.Not.Null, "tests/flowsheets not found");
            return Path.Combine(folder!, "tests", "flowsheets");
        }

        static IEnumerable<string> Samples() => Directory.GetFiles(SamplesFolder()).Where(f => f.EndsWith(".dwxml") || f.EndsWith(".dwxmz")).Select(Path.GetFileName).OrderBy(f => f);

        [Test]
        public void ANewReportStartsFromATemplate()
        {
            var fs = Plant();
            Assert.That(ReportTemplates.All().Select(t => t.Id), Is.EqualTo(new[] { ReportTemplates.Complete, ReportTemplates.StreamSummary, ReportTemplates.HeatAndMaterialBalance, ReportTemplates.Equipment, ReportTemplates.Troubleshooting }));
            using (var editor = new ReportEditor(fs.Inner))
            {
                var streams = editor.New(ReportTemplates.Get(ReportTemplates.StreamSummary));
                Assert.That(streams.Name, Is.EqualTo("Stream Summary"));
                Assert.That(streams.Sections.Select(s => s.Section), Is.EqualTo(new[] { FlowsheetDiagramSection.SectionId, StreamTableSection.SectionId }));
                // the plant does not have profiles or utilities, so the equipment report leaves those sections out
                var equipment = editor.New(ReportTemplates.Get(ReportTemplates.Equipment));
                Assert.That(equipment.Sections.Select(s => s.Section), Is.EqualTo(new[] { FlowsheetDiagramSection.SectionId, EquipmentSection.SectionId }));
                Assert.That(equipment.Sections[1].Flag("AllProperties"), Is.True);
                var trouble = editor.New(ReportTemplates.Get("Troubleshooting"));
                Assert.That(trouble.IncludeCover, Is.False);
                Assert.That(trouble.Sections.Select(s => s.Section), Is.EqualTo(new[] { DiagnosticsSection.SectionId, BalanceSection.SectionId }));

                // a template of the user is listed after it is saved, and it does not carry the objects of the simulation
                editor.Select(1);
                editor.Current.Sections[1].Objects = new List<string> { "S-1", "S-3" };
                editor.Current.Subtitle = "Streams of the client";
                var file = editor.SaveUserTemplate("Client streams");
                Assert.That(File.Exists(file));
                var mine = editor.Templates.Last();
                Assert.That(mine.Name, Is.EqualTo("Client streams"));
                Assert.That(mine.BuiltIn, Is.False);
                var again = editor.New(mine);
                Assert.That(again.Name, Is.EqualTo("Client streams"));
                Assert.That(again.Subtitle, Is.EqualTo("Streams of the client"));
                Assert.That(again.Sections[1].Objects, Is.Empty);
                File.Delete(file);
            }
        }

        [Test]
        public void ATemplateFromAnotherSimulationIsFittedToThisOne()
        {
            var fs = Plant();
            var d = fs.CreateReportDefinition();
            d.Name = "Other plant";
            d.Sections.Single(s => s.Section == StreamTableSection.SectionId).Objects = new List<string> { "S-1", "FEED-77" };
            d.Sections.Add(new ReportSectionEntry { Section = ProfilesSection.SectionId });
            d.Sections.Add(new ReportSectionEntry { Section = "plus.unknown" });
            var path = Path.Combine(Path.GetTempPath(), "dwsim-report-" + Guid.NewGuid().ToString("N") + ".dwrpt");
            try
            {
                d.Save(path);
                using (var editor = new ReportEditor(fs.Inner))
                {
                    var loaded = editor.Import(path);
                    Assert.That(loaded.Sections.Single(s => s.Section == StreamTableSection.SectionId).Objects, Is.EqualTo(new[] { "S-1" }));
                    Assert.That(loaded.Sections.Select(s => s.Section), Does.Not.Contain(ProfilesSection.SectionId), "the plant does not have profiles");
                    Assert.That(loaded.Sections.Select(s => s.Section), Does.Contain("plus.unknown"), "a section of an extension stays, and the report says that it is missing");
                    editor.Preview();
                    Assert.That(editor.Warnings.Single(), Does.Contain("plus.unknown"));
                }
            }
            finally { try { File.Delete(path); } catch { } }
        }

        [Test]
        public void TheBrandingOfTheUserStartsTheNewReports()
        {
            var fs = Plant();
            try
            {
                using (var editor = new ReportEditor(fs.Inner))
                {
                    var b = editor.Current.Branding;
                    Assert.That(b.Company, Is.Empty);
                    b.Company = "ACME"; b.Author = "Process group"; b.Project = "P-100"; b.Revision = "B";
                    b.AccentColor = "#8B1A1A"; b.FooterNote = "Confidential"; b.FontFamily = "Georgia";
                    editor.SaveBrandingAsDefault();
                    var next = editor.New().Branding;
                    Assert.That(new[] { next.Company, next.Author, next.AccentColor, next.FooterNote }, Is.EqualTo(new[] { "ACME", "Process group", "#8B1A1A", "Confidential" }));
                    Assert.That(next.FontFamily, Is.EqualTo("Georgia"));
                    Assert.That(next.Project + next.Revision, Is.Empty, "the project and the revision belong to one report");
                    Assert.That(editor.New(ReportTemplates.Get(ReportTemplates.StreamSummary)).Branding.Company, Is.EqualTo("ACME"));
                }
                // the report of the automation interfaces does not depend on the user
                Assert.That(fs.CreateReportDefinition().Branding.Company, Is.Empty);
            }
            finally { try { File.Delete(Path.Combine(userFolder, "branding.json")); } catch { } }
        }

        [Test]
        public void TheAccentColourReachesEveryFormat()
        {
            var fs = Plant();
            var d = fs.CreateReportDefinition();
            d.Branding.AccentColor = "#8B1A1A";
            d.Branding.FooterNote = "Confidential";
            var doc = ReportGenerator.Build(fs.Inner, d, out _);
            Assert.That(doc.Style.Title, Is.EqualTo("#8B1A1A"));
            Assert.That(doc.Style.HeaderFill, Is.Not.EqualTo(new ReportStyle().HeaderFill));
            Assert.That(doc.FooterLeft, Does.EndWith("Confidential"));
            Assert.That(doc.Style.FontFamily, Is.Empty);
            d.Branding.FontFamily = "Georgia";
            Assert.That(ReportGenerator.Build(fs.Inner, d, out _).Style.FontFamily, Is.EqualTo("Georgia"));
            Assert.That(HtmlWriter.ToHtml(doc), Does.Contain("#8B1A1A").And.Not.Contain(ReportStyle.DefaultAccent));
            var pages = PageRenderer.Render(doc);
            try
            {
                var dump = Environment.GetEnvironmentVariable("REPORT_DUMP");
                if (!string.IsNullOrEmpty(dump)) File.WriteAllBytes(Path.Combine(dump, "accent-page4.png"), pages[3].ToPng(1.3f));
                using (var bitmap = SkiaSharp.SKBitmap.Decode(pages[0].ToPng(1f)))
                {
                    var found = false;
                    for (var y = 0; y < bitmap.Height && !found; y++) for (var x = 0; x < bitmap.Width && !found; x++) found = bitmap.GetPixel(x, y) == SkiaSharp.SKColor.Parse("#8B1A1A");
                    Assert.That(found, "the title of the cover is drawn in the colour");
                }
            }
            finally { foreach (var p in pages) p.Dispose(); }
            Assert.That(ReportStyle.FromAccent("not a colour").Title, Is.EqualTo(ReportStyle.DefaultAccent));
            Assert.That(ReportStyle.FromAccent("").HeaderFill, Is.EqualTo("#DDE3EA"));
        }

        static List<Block> SectionOf(ReportDocument doc, string heading)
        {
            var blocks = doc.Blocks.SkipWhile(b => !(b is Heading h && h.Level == 1 && h.Text == heading)).Skip(1).TakeWhile(b => !(b is Heading h && h.Level == 1)).ToList();
            Assert.That(blocks, Is.Not.Empty, heading);
            return blocks;
        }

        static ReportDocument Only(Flowsheet fs, string section, out List<string> warnings, Action<ReportSectionEntry> setup = null)
        {
            var d = fs.CreateReportDefinition();
            d.Sections.RemoveAll(s => s.Section != section);
            Assert.That(d.Sections.Count, Is.EqualTo(1), section + " is available");
            setup?.Invoke(d.Sections[0]);
            return ReportGenerator.Build(fs.Inner, d, out warnings);
        }

        static void Dump(ReportDocument doc, string name)
        {
            var dump = Environment.GetEnvironmentVariable("REPORT_DUMP");
            if (string.IsNullOrEmpty(dump)) return;
            var pages = PageRenderer.Render(doc);
            for (var i = 0; i < pages.Count; i++) File.WriteAllBytes(Path.Combine(dump, name + "-page" + (i + 1) + ".png"), pages[i].ToPng(1.3f));
            foreach (var p in pages) p.Dispose();
        }

        [Test]
        public void TheBalanceClosesAroundTheFlowsheetAndItsUnits()
        {
            var fs = Plant();
            var doc = Only(fs, BalanceSection.SectionId, out var warnings);
            Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
            Dump(doc, "balance");
            var tables = SectionOf(doc, "Mass and Energy Balance").OfType<Table>().ToList();
            var streams = tables[0];
            Assert.That(streams.Rows.Where(r => !Table.IsGroup(r)).Select(r => r[0].Text), Is.EqualTo(new[] { "S-1", "Total", "S-3", "S-10", "Total" }));
            var energy = tables[1];
            Assert.That(energy.Rows.Select(r => r[0].Text), Does.Contain("Q-1").And.Contain("Supplied to the flowsheet"));
            var totals = tables[2];
            Assert.That(totals.Rows[0][1].Number.Value, Is.EqualTo(DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertFromSI(fs.Inner.FlowsheetOptions.SelectedUnitSystem.massflow, 3.0)).Within(1e-6), "the mass that enters");
            Assert.That(Math.Abs(totals.Rows[0][4].Number.Value), Is.LessThan(1e-3), "the mass difference, in percent");
            Assert.That(totals.Rows[1][1].Number.Value, Is.Not.EqualTo(0.0));
            Assert.That(Math.Abs(totals.Rows[1][4].Number.Value), Is.LessThan(0.01), "the energy difference, in percent");
            var units = tables[3];
            Assert.That(units.Rows.Select(r => r[0].Text), Is.EqualTo(new[] { "H-1", "V-1" }));
            Assert.That(units.Rows.All(r => r[0].Fill == null), "a closed balance is not highlighted");
            Assert.That(doc.Blocks.OfType<VectorPicture>().Single().Data.Header, Does.Contain("Feeds").And.Contain("Products"));
        }

        [Test]
        public void AnOpenBalanceIsHighlightedAndWarned()
        {
            var fs = Plant();
            // the liquid of the separator is changed by hand, so that the mass does not close anymore
            fs.Inner.GetFlowsheetSimulationObject("S-10").SetPropertyValue("PROP_MS_2", 1.0);
            var doc = Only(fs, BalanceSection.SectionId, out var warnings);
            Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
            Assert.That(doc.Blocks.OfType<Paragraph>().Last().Text, Does.Contain("around: V-1."));
            var units = SectionOf(doc, "Mass and Energy Balance").OfType<Table>().Last();
            Assert.That(units.Rows.Single(r => r[0].Text == "V-1")[0].Fill, Is.Not.Null);
            Assert.That(units.Rows.Single(r => r[0].Text == "H-1")[0].Fill, Is.Null);
        }

        [Test]
        public void TheDiagnosticsListTheStateAndTheFindings()
        {
            var fs = Plant();
            var doc = Only(fs, DiagnosticsSection.SectionId, out var warnings);
            Assert.That(warnings, Is.Empty);
            var blocks = SectionOf(doc, "Diagnostics");
            var state = blocks.OfType<Table>().First();
            Assert.That(state.Rows.Single(r => r[0].Text == "Objects")[1].Text, Is.EqualTo("7"));
            Assert.That(state.Rows.Single(r => r[0].Text == "With errors")[1].Text, Is.EqualTo("0"));
            Assert.That(blocks.OfType<Paragraph>().Select(p => p.Text), Does.Contain("Every active object is calculated."));

            // a feed without a flow and a heater that lost its inlet are things for the check to find
            fs.AddMaterialStream("S-20");
            fs.AddHeater("H-2");
            doc = Only(fs, DiagnosticsSection.SectionId, out warnings, e => e.Set("Explanations", true));
            Dump(doc, "diagnostics");
            blocks = SectionOf(doc, "Diagnostics");
            var findings = blocks.OfType<Table>().Single(t => t.Header.Contains("Suggested fix"));
            Assert.That(findings.Rows.Select(r => r[1].Text), Does.Contain("H-2"));
            Assert.That(findings.Rows.All(r => r[2].Text.Length > 0));
            Assert.That(findings.Rows.Any(r => r[3].Text.Length > 0), "a finding suggests its fix");
            Assert.That(blocks.OfType<Table>().Any(t => t.Header.Contains("What it means") && t.Rows.Count > 0));
            var blockers = Only(fs, DiagnosticsSection.SectionId, out warnings, e => e.Set("Severity", "Blockers"));
            var fewer = SectionOf(blockers, "Diagnostics").OfType<Table>().SingleOrDefault(t => t.Header.Contains("Suggested fix"));
            Assert.That(fewer == null || fewer.Rows.All(r => r[0].Text == "Blocker"));
        }

        static DWSIM.SharedClasses.Flowsheet.Optimization.SensitivityAnalysisCase HeaterStudy(Flowsheet fs)
        {
            var heater = fs.Inner.GetFlowsheetSimulationObject("H-1");
            var duty = fs.Inner.GetFlowsheetSimulationObject("Q-1");
            var c = new DWSIM.SharedClasses.Flowsheet.Optimization.SensitivityAnalysisCase { name = "Heater study", description = "The duty against the outlet temperature." };
            c.iv1.objectID = heater.Name; c.iv1.objectTAG = "H-1"; c.iv1.propID = "PROP_HT_2"; c.iv1.unit = "C"; c.iv1.points = 4;
            c.depvariables.Add("d1", new DWSIM.SharedClasses.Flowsheet.Optimization.SAVariable { objectID = duty.Name, objectTAG = "Q-1", propID = "PROP_ES_0", unit = "kW", id = "d1" });
            // the points of a run: the two independent variables and the dependent one, in SI units
            for (var i = 0; i < 4; i++) c.results.Add(new[] { 323.15 + 10 * i, 0.0, 100.0 + 25.5 * i });
            return c;
        }

        [Test]
        public void TheResultsOfTheCasesAreSavedWithTheSimulationAndReported()
        {
            var fs = Plant();
            var inner = (DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner;
            Assert.That(fs.CreateReportDefinition().Sections.Select(s => s.Section), Does.Not.Contain(SensitivitySection.SectionId), "without cases, the section is not offered");
            inner.SensAnalysisCollection.Add(HeaterStudy(fs));
            var opt = new DWSIM.SharedClasses.Flowsheet.Optimization.OptimizationCase { name = "Least duty" };
            opt.variables.Add("x", new DWSIM.SharedClasses.Flowsheet.Optimization.OPTVariable { name = "x", objectTAG = "H-1", objectID = fs.Inner.GetFlowsheetSimulationObject("H-1").Name, propID = "PROP_HT_2", unit = "C", lowerlimit = 323.15, upperlimit = 373.15, initialvalue = 363.15, currentvalue = 323.15 });
            foreach (var v in new[] { 180.0, 140.0, 110.0, 101.0, 100.0 }) opt.results.Add(v);
            inner.OptimizationCollection.Add(opt);

            var path = Path.Combine(Path.GetTempPath(), "dwsim-report-" + Guid.NewGuid().ToString("N") + ".dwxmz");
            try
            {
                fs.Save(path);
                var loaded = Flowsheet.Load(path);
                var cases = ((DWSIM.FlowsheetBase.FlowsheetBase)loaded.Inner).SensAnalysisCollection;
                Assert.That(cases.Single().results.Count, Is.EqualTo(4));
                Assert.That((double[])cases.Single().results[3], Is.EqualTo(new[] { 353.15, 0.0, 176.5 }));
                Assert.That(((DWSIM.FlowsheetBase.FlowsheetBase)loaded.Inner).OptimizationCollection.Single().results.Cast<double>(), Is.EqualTo(new[] { 180.0, 140.0, 110.0, 101.0, 100.0 }));

                var doc = Only(loaded, SensitivitySection.SectionId, out var warnings);
                Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
                Dump(doc, "sensitivity");
                var blocks = SectionOf(doc, "Sensitivity Analysis");
                Assert.That(blocks.OfType<Heading>().Select(h => h.Text), Is.EqualTo(new[] { "Heater study" }));
                var points = blocks.OfType<Table>().Last();
                Assert.That(points.Header.Count, Is.EqualTo(2), "one independent variable and one dependent");
                Assert.That(points.Header[0], Does.StartWith("H-1 - ").And.EndWith("(C)"));
                Assert.That(points.Rows.Select(r => r[0].Number.Value), Is.EqualTo(new[] { 50.0, 60.0, 70.0, 80.0 }).Within(1e-9));
                Assert.That(points.Rows[3][1].Number.Value, Is.EqualTo(176.5).Within(1e-9));
                var chart = blocks.OfType<VectorPicture>().Single();
                Assert.That(chart.Data.Rows.Count, Is.EqualTo(4));

                doc = Only(loaded, OptimizationSection.SectionId, out warnings);
                Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
                Dump(doc, "optimization");
                blocks = SectionOf(doc, "Optimization");
                var setup = blocks.OfType<Table>().First();
                Assert.That(setup.Rows.Single(r => r[0].Text == "Iterations of the last run")[1].Text, Is.EqualTo("5"));
                var variables = blocks.OfType<Table>().Last();
                Assert.That(variables.Rows.Single()[4].Number.Value, Is.EqualTo(50.0).Within(1e-9), "the lower limit, in the unit of the variable");
                Assert.That(blocks.OfType<VectorPicture>().Count(), Is.EqualTo(1));
            }
            finally { try { File.Delete(path); } catch { } }
        }

        [Test]
        public void ACaseWithoutResultsSaysSo()
        {
            var fs = Plant();
            var c = HeaterStudy(fs);
            c.results.Clear();
            ((DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner).SensAnalysisCollection.Add(c);
            var doc = Only(fs, SensitivitySection.SectionId, out _);
            var blocks = SectionOf(doc, "Sensitivity Analysis");
            Assert.That(blocks.OfType<Paragraph>().Last().Text, Does.StartWith("This case does not have results."));
            Assert.That(blocks.OfType<VectorPicture>(), Is.Empty);
        }

        [Test]
        public void TheUtilitiesOfAnObjectAreReported()
        {
            var fs = Plant();
            var stream = fs.Inner.GetFlowsheetSimulationObject("S-3");
            var utility = fs.Inner.GetUtility(DWSIM.Interfaces.Enums.FlowsheetUtility.TrueCriticalPoint);
            utility.Name = "Critical point";
            utility.AttachedTo = stream;
            stream.AttachedUtilities.Add(utility);
            var doc = Only(fs, UtilitiesSection.SectionId, out var warnings, e => e.Set("Update", true));
            Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
            Dump(doc, "utilities");
            var blocks = SectionOf(doc, "Utilities");
            Assert.That(blocks.OfType<Heading>().Single().Text, Does.StartWith("S-3: Critical point"));
            Assert.That(blocks.OfType<Table>().First().Rows.Count, Is.GreaterThan(0));
        }

        [Test]
        public void TheHistoryOfADynamicRunIsCharted()
        {
            var fs = Plant();
            var manager = fs.Inner.DynamicsManager;
            var integrator = new DWSIM.DynamicsManager.Integrator { Description = "Main", IntegrationStep = TimeSpan.FromSeconds(5), Duration = TimeSpan.FromMinutes(10) };
            var stream = fs.Inner.GetFlowsheetSimulationObject("S-3");
            integrator.MonitoredVariables.Add(new DWSIM.DynamicsManager.MonitoredVariable { Description = "", ObjectID = stream.Name, PropertyID = "PROP_MS_0", PropertyUnits = "C" });
            for (var i = 0; i <= 120; i++)
            {
                var time = new DateTime().AddSeconds(5 * i);
                integrator.MonitoredVariableValues.Add(time.Ticks, new List<DWSIM.Interfaces.IDynamicsMonitoredVariable>
                {
                    new DWSIM.DynamicsManager.MonitoredVariable { ObjectID = stream.Name, PropertyID = "PROP_MS_0", PropertyUnits = "C", TimeStamp = time,
                        PropertyValue = (90 - 40 * Math.Exp(-i / 30.0)).ToString(System.Globalization.CultureInfo.InvariantCulture) }
                });
            }
            manager.IntegratorList.Add(integrator.ID, integrator);
            var doc = Only(fs, DynamicsSection.SectionId, out var warnings, e => e.Set("Tables", true).Set("TableRows", 11));
            Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
            Dump(doc, "dynamics");
            var blocks = SectionOf(doc, "Dynamic Simulation");
            var chart = blocks.OfType<VectorPicture>().Single();
            Assert.That(chart.Data.Rows.Count, Is.EqualTo(121));
            Assert.That(chart.Data.Header[0], Is.EqualTo("Time (min)"));
            var table = blocks.OfType<Table>().Last();
            Assert.That(table.Header[1], Does.StartWith("S-3 - ").And.EndWith("(C)"));
            Assert.That(table.Rows.Count, Is.EqualTo(11));
            Assert.That(table.Rows.First()[0].Number.Value, Is.EqualTo(0.0));
            Assert.That(table.Rows.Last()[0].Number.Value, Is.EqualTo(10.0).Within(1e-9));
        }

        [Test]
        public void TheProfilesOfAColumnAreCharted()
        {
            var sample = Samples().FirstOrDefault(f => Flowsheet.Load(Path.Combine(SamplesFolder(), f)).Inner.SimulationObjects.Values.Any(o => o.GetType().Name == "DistillationColumn"));
            Assume.That(sample, Is.Not.Null, "a sample with a distillation column");
            var fs = Flowsheet.Load(Path.Combine(SamplesFolder(), sample));
            var doc = Only(fs, ProfilesSection.SectionId, out var warnings, e => e.Set("Tables", true));
            Assert.That(warnings, Is.Empty, string.Join(" / ", warnings));
            Dump(doc, "profiles");
            var blocks = SectionOf(doc, "Profiles and Curves");
            var column = fs.Inner.SimulationObjects.Values.First(o => o.GetType().Name == "DistillationColumn");
            var charts = blocks.SkipWhile(b => !(b is Heading h && h.Text.StartsWith(column.GraphicObject.Tag + " ("))).Skip(1).TakeWhile(b => !(b is Heading)).OfType<VectorPicture>().ToList();
            Assert.That(charts.Select(c => c.DataName), Is.EqualTo(new[] { "Temperature Profile", "Pressure Profile", "Vapor Flow Profile", "Liquid Flow Profile" }));
            var stages = (int)Convert.ToDouble(column.GetType().GetProperty("NumberOfStages").GetValue(column));
            Assert.That(charts[0].Data.Rows.Count, Is.EqualTo(stages));
            // the report in another system of units draws the charts in it, and leaves the simulation as it was
            var units = fs.Inner.FlowsheetOptions.SelectedUnitSystem;
            var other = fs.Inner.AvailableSystemsOfUnits.First(u => u.temperature != units.temperature);
            var d = fs.CreateReportDefinition();
            d.Sections.RemoveAll(s => s.Section != ProfilesSection.SectionId);
            d.UnitSystem = other.Name;
            var converted = ReportGenerator.Build(fs.Inner, d, out _);
            Assert.That(converted.Blocks.OfType<VectorPicture>().First().Data.Header.Any(h => h.Contains("(" + other.temperature + ")")));
            Assert.That(fs.Inner.FlowsheetOptions.SelectedUnitSystem, Is.SameAs(units));
        }

        /// <summary>A report in Portuguese while the interface is in English: the texts of the document follow the report, and the interface stays as it is.</summary>
        [Test]
        public void AReportIsBuiltInItsOwnLanguage()
        {
            var root = Path.Combine(Path.GetTempPath(), "dwsim-report-l10n-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "pt-BR"));
            File.WriteAllText(Path.Combine(root, "pt-BR", "reports.po"),
                "msgid \"Stream Table\"\nmsgstr \"Tabela de Correntes\"\n\n" +
                "msgid \"Property\"\nmsgstr \"Propriedade\"\n\n" +
                "msgid \"Contents\"\nmsgstr \"Sumário\"\n\n" +
                "msgid \"Date\"\nmsgstr \"Data\"\n");
            var folders = L10n.Folders.ToList();
            L10n.SetFolders(new[] { root });
            L10n.SetLanguage("en");
            try
            {
                var fs = Plant();
                var d = fs.CreateReportDefinition();
                Assert.That(d.Language, Is.EqualTo("en"), "a new report starts with the language of the interface");
                d.Language = "pt-BR";
                var doc = ReportGenerator.Build(fs.Inner, d, out var warnings);
                Assert.That(warnings, Is.Empty);
                Assert.That(doc.Blocks.OfType<Heading>().Select(h => h.Text), Does.Contain("Tabela de Correntes").And.Not.Contain("Stream Table"));
                Assert.That(doc.Blocks.OfType<Table>().Any(t => t.Header.Count > 2 && t.Header[0] == "Propriedade" && t.Header.Contains("S-1")), Is.True);
                Assert.That(doc.TableOfContentsTitle, Is.EqualTo("Sumário"));
                Assert.That(doc.Cover.Fields.Select(f => f.Key), Does.Contain("Data"));
                Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Contents"), "after the build the texts follow the interface again");
            }
            finally
            {
                L10n.SetFolders(folders);
                try { Directory.Delete(root, true); } catch { }
            }
        }

        /// <summary>The default report of every sample flowsheet, as it was saved, is built and written in every format.</summary>
        [TestCaseSource(nameof(Samples))]
        public void TheDefaultReportOfASampleIsWritten(string sample)
        {
            var fs = Flowsheet.Load(Path.Combine(SamplesFolder(), sample));
            var doc = ReportGenerator.Build(fs.Inner, fs.CreateReportDefinition(), out var warnings);
            Assert.That(warnings, Is.Empty);
            var streams = fs.Inner.SimulationObjects.Values.Count(o => o.GraphicObject != null && o.GraphicObject.ObjectType == DWSIM.Interfaces.Enums.GraphicObjects.ObjectType.MaterialStream);
            if (streams > 0)
            {
                var tables = doc.Blocks.OfType<Table>().Where(t => t.Header.Count > 2 && t.Header[0] == "Property" && t.Rows.Any(r => Table.IsGroup(r) && r[0].Text == "Overall")).ToList();
                Assert.That(tables.Sum(t => t.Header.Count - 2), Is.EqualTo(streams), "one column per material stream");
            }
            var folder = Path.Combine(Path.GetTempPath(), "dwsim-report-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var ext in ReportGenerator.Formats)
                {
                    var path = Path.Combine(folder, "sample" + ext);
                    ReportGenerator.Write(doc, path);
                    Assert.That(new FileInfo(path).Length, Is.GreaterThan(2000), ext);
                }
                var dump = Environment.GetEnvironmentVariable("REPORT_DUMP");
                if (!string.IsNullOrEmpty(dump)) File.Copy(Path.Combine(folder, "sample.pdf"), Path.Combine(dump, Path.GetFileNameWithoutExtension(sample) + ".pdf"), true);
            }
            finally { try { Directory.Delete(folder, true); } catch { } }
        }
    }
}
