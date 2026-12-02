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
using DWSIM.Reports;
using DWSIM.Reports.Sections;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    [TestFixture]
    public class SimulationReportTests
    {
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
                Is.EqualTo(new[] { "Process Flow Diagram", "Simulation Basis", "Stream Table", "Equipment Summary" }));
            Assert.That(doc.Blocks.OfType<VectorPicture>().Count(), Is.EqualTo(1));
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

        static string SamplesFolder()
        {
            var folder = TestContext.CurrentContext.TestDirectory;
            while (folder != null && !Directory.Exists(Path.Combine(folder, "tests", "flowsheets"))) folder = Path.GetDirectoryName(folder);
            Assert.That(folder, Is.Not.Null, "tests/flowsheets not found");
            return Path.Combine(folder!, "tests", "flowsheets");
        }

        static IEnumerable<string> Samples() => Directory.GetFiles(SamplesFolder()).Where(f => f.EndsWith(".dwxml") || f.EndsWith(".dwxmz")).Select(Path.GetFileName).OrderBy(f => f);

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
