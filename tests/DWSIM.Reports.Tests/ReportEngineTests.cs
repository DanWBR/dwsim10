using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DWSIM.Interfaces;
using NUnit.Framework;
using SkiaSharp;

namespace DWSIM.Reports.Tests
{
    [TestFixture]
    public class ReportEngineTests
    {
        string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "dwsim-reports-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(folder, true); } catch { }
        }

        static byte[] Png(int w, int h, SKColor color)
        {
            using (var surface = SKSurface.Create(new SKImageInfo(w, h)))
            {
                surface.Canvas.Clear(color);
                using (var image = surface.Snapshot())
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        /// <summary>A stream table: the property names, then one column of 80 points per stream.</summary>
        static Table StreamTable(int streams)
        {
            var t = new Table { FixedWidths = true, RepeatColumns = 1 };
            t.Column("Property", 120);
            for (var i = 1; i <= streams; i++) t.Column("S-" + i, 80, CellAlign.Right);
            t.Group("Overall");
            foreach (var name in new[] { "Temperature (K)", "Pressure (Pa)", "Mass flow (kg/s)" })
            {
                var row = new List<Cell> { name };
                for (var i = 1; i <= streams; i++) row.Add(Cell.Num(100.5 * i, (100.5 * i).ToString("N2")));
                t.Rows.Add(row);
            }
            t.Group("Vapor");
            t.Rows.Add(new List<Cell> { "Molar fraction" }.Concat(Enumerable.Range(1, streams).Select(i => Cell.Num(0.5, "0.5000"))).ToList());
            return t;
        }

        /// <summary>A document with every kind of block: cover, contents, sections in both orientations, a long table and a wide one.</summary>
        static ReportDocument Sample()
        {
            var doc = new ReportDocument
            {
                Title = "Sample Report",
                Landscape = false,
                TableOfContents = true,
                Logo = Png(120, 40, SKColors.SteelBlue),
                HeaderLeft = "ACME  |  Unit 100",
                HeaderRight = "DOC-001  |  Rev. A",
                FooterLeft = "{date}",
                FooterRight = "{title}, page {page} of {pages}",
                WordHeaderAndFooter = true
            };
            doc.Cover = new ReportCover { Title = "Sample Report", Subtitle = "Synthetic content", Logo = Png(200, 80, SKColors.SteelBlue) }
                .Field("Author", "Tester").Field("Revision", "A").Field("Empty", "");
            doc.Section(false).Heading("Introduction").Paragraph("First paragraph.\nSecond line.").Paragraph("An italic note.", true);
            doc.Picture(Png(400, 200, SKColors.Orange), 0.5, "A picture");
            doc.Drawing((canvas, w, h) =>
            {
                using (var paint = new SKPaint { Color = SKColors.DarkGreen, IsStroke = true, StrokeWidth = 2 })
                    canvas.DrawOval(new SKRect(4, 4, w - 4, h - 4), paint);
            }, 0.4, 0.6, "A drawing");
            doc.Heading("Long table", 2);
            var longTable = new Table().Columns(("Tag", 1), ("Description", 3), ("Value", 1));
            longTable.Alignments.AddRange(new[] { CellAlign.Left, CellAlign.Left, CellAlign.Right });
            for (var i = 0; i < 200; i++) longTable.Row("E-" + i, "Equipment number " + i, Cell.Num(i * 1.5, (i * 1.5).ToString("N1")));
            doc.Table(longTable);
            doc.Section(true).Heading("Streams").Table(StreamTable(14));
            doc.Section(false).Heading("Closing").Paragraph("The end.");
            return doc;
        }

        [Test]
        public void A_table_with_relative_widths_is_not_split()
        {
            var t = new Table().Columns(("A", 1), ("B", 5));
            Assert.That(TableSplitter.Split(t, 100).Single(), Is.SameAs(t));
        }

        [Test]
        public void A_fixed_table_that_fits_is_not_split()
        {
            var t = StreamTable(4);
            Assert.That(TableSplitter.Split(t, 515).Single(), Is.SameAs(t));
        }

        [Test]
        public void A_wide_table_is_split_and_each_part_repeats_the_first_column()
        {
            // 515 points take the 120 of the property names and four columns of 80
            var parts = TableSplitter.Split(StreamTable(10), 515);
            Assert.That(parts.Select(p => p.Header.Count), Is.EqualTo(new[] { 5, 5, 3 }));
            Assert.That(parts.All(p => p.Header[0] == "Property"));
            Assert.That(parts[1].Header.Skip(1), Is.EqualTo(new[] { "S-5", "S-6", "S-7", "S-8" }));
            Assert.That(parts[2].Header.Skip(1), Is.EqualTo(new[] { "S-9", "S-10" }));
            Assert.That(parts.All(p => p.Widths.Sum() <= 515.5));
            // the group rows stay whole, and the values follow their column
            Assert.That(parts.All(p => Table.IsGroup(p.Rows[0]) && p.Rows[0][0].Text == "Overall"));
            Assert.That(parts[1].Rows[1][1].Number, Is.EqualTo(100.5 * 5));
            Assert.That(parts[2].Alignments, Is.EqualTo(new[] { CellAlign.Left, CellAlign.Right, CellAlign.Right }));
        }

        [Test]
        public void A_column_wider_than_the_page_still_gets_its_own_part()
        {
            var t = new Table { FixedWidths = true };
            t.Column("Name", 100).Column("A", 900).Column("B", 900);
            Assert.That(TableSplitter.Split(t, 500).Select(p => p.Header.Count), Is.EqualTo(new[] { 2, 2 }));
        }

        [Test]
        public void A_plain_document_keeps_the_landscape_A4_page()
        {
            var doc = new ReportDocument { Title = "Plain", Subtitle = "Sub" };
            doc.Heading("One").Paragraph("Text");
            var pages = PageRenderer.Render(doc);
            Assert.That(pages.Count, Is.EqualTo(1));
            Assert.That(pages[0].Width, Is.EqualTo(842f));
            Assert.That(pages[0].Height, Is.EqualTo(595f));
            foreach (var p in pages) p.Dispose();
        }

        [Test]
        public void The_pages_follow_the_orientation_of_their_section()
        {
            var pages = PageRenderer.Render(Sample());
            try
            {
                Assert.That(pages.Count, Is.GreaterThan(6));
                Assert.That(pages.Select(p => p.Number), Is.EqualTo(Enumerable.Range(1, pages.Count)));
                // the cover and the contents are portrait, the stream table is landscape, the closing is portrait
                Assert.That(pages[0].Width, Is.EqualTo(595f));
                Assert.That(pages[1].Width, Is.EqualTo(595f));
                Assert.That(pages.Count(p => p.Width == 842f), Is.GreaterThanOrEqualTo(1));
                Assert.That(pages.Last().Width, Is.EqualTo(595f));
                var landscape = pages.FindIndex(p => p.Width == 842f);
                Assert.That(pages.Skip(landscape).TakeWhile(p => p.Width == 842f).Count(), Is.EqualTo(pages.Count(p => p.Width == 842f)), "the landscape pages are together");
                var png = pages[2].ToPng(1f);
                Assert.That(png.Take(4), Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));
                Assert.That(DocxWriter.PngSize(png, out var w, out var h) && w == 595 && h == 842);
            }
            finally { foreach (var p in pages) p.Dispose(); }
        }

        [Test]
        public void A_section_at_the_start_does_not_leave_an_empty_page()
        {
            var doc = new ReportDocument { Title = "T", Landscape = false, Cover = new ReportCover { Title = "T" } };
            doc.Section(true).Heading("Only").Paragraph("Text");
            var pages = PageRenderer.Render(doc);
            Assert.That(pages.Select(p => p.Width), Is.EqualTo(new[] { 595f, 842f }));
            foreach (var p in pages) p.Dispose();
        }

        [Test]
        public void The_pdf_has_the_pages_of_the_layout()
        {
            var doc = Sample();
            var path = Path.Combine(folder, "sample.pdf");
            PdfWriter.Write(doc, path);
            var bytes = File.ReadAllBytes(path);
            Assert.That(Encoding.ASCII.GetString(bytes, 0, 5), Is.EqualTo("%PDF-"));
            var text = Encoding.GetEncoding("ISO-8859-1").GetString(bytes);
            var expected = PageRenderer.Render(doc);
            Assert.That(Regex.Matches(text, @"/Type\s*/Page\b(?!s)").Count, Is.EqualTo(expected.Count));
            foreach (var p in expected) p.Dispose();
        }

        static Dictionary<string, string> Unzip(string path)
        {
            var parts = new Dictionary<string, string>();
            using (var zip = ZipFile.OpenRead(path))
                foreach (var e in zip.Entries)
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8))
                        parts[e.FullName] = r.ReadToEnd();
            return parts;
        }

        [Test]
        public void The_word_file_has_sections_header_footer_and_group_rows()
        {
            var path = Path.Combine(folder, "sample.docx");
            DocxWriter.Write(Sample(), path);
            var parts = Unzip(path);
            foreach (var name in new[] { "[Content_Types].xml", "word/document.xml", "word/styles.xml", "word/header1.xml", "word/footer1.xml", "word/_rels/header1.xml.rels", "word/_rels/document.xml.rels" })
                Assert.That(parts.ContainsKey(name), name);
            foreach (var name in parts.Keys.Where(k => k.EndsWith(".xml") || k.EndsWith(".rels"))) XDocument.Parse(parts[name]);

            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var document = XDocument.Parse(parts["word/document.xml"]);
            var sizes = document.Descendants(w + "pgSz").Select(e => (string)e.Attribute(w + "orient") ?? "portrait").ToList();
            Assert.That(sizes, Is.EqualTo(new[] { "portrait", "landscape", "portrait" }));
            Assert.That(document.Descendants(w + "titlePg").Count(), Is.EqualTo(1));
            // the 14 streams do not fit the landscape page: 757 points take the names and seven columns
            var tables = document.Descendants(w + "body").Elements(w + "tbl").ToList();
            Assert.That(tables.Count, Is.EqualTo(1 + 1 + 2), "cover fields, long table, two parts of the stream table");
            Assert.That(tables[2].Descendants(w + "gridSpan").Select(e => (string)e.Attribute(w + "val")).Distinct(), Is.EqualTo(new[] { "8" }));
            Assert.That(tables[1].Descendants(w + "tblHeader").Count(), Is.EqualTo(1));
            Assert.That(parts["word/footer1.xml"], Does.Contain(" PAGE ").And.Contain(" NUMPAGES "));
            Assert.That(parts["word/footer1.xml"] + parts["word/header1.xml"], Does.Not.Contain("{"), "the title and the date are written in place of their marks");
            Assert.That(parts["word/document.xml"], Does.Contain("TOC \\o"));
            // two pictures in the body, the cover logo, and the header logo in its own part
            Assert.That(parts.Keys.Count(k => k.StartsWith("word/media/image")), Is.EqualTo(3));
            Assert.That(parts.ContainsKey("word/media/logo.png"));
        }

        [Test]
        public void A_plain_word_file_does_not_carry_a_header()
        {
            var doc = new ReportDocument { Title = "Plain" };
            doc.Heading("One").Paragraph("Text").PageBreak().Paragraph("More");
            var path = Path.Combine(folder, "plain.docx");
            DocxWriter.Write(doc, path);
            var parts = Unzip(path);
            Assert.That(parts.ContainsKey("word/header1.xml"), Is.False);
            Assert.That(parts["word/document.xml"], Does.Contain("w:orient=\"landscape\"").And.Contain("w:w=\"16838\"").And.Contain("w:br w:type=\"page\""));
            Assert.That(parts["word/document.xml"], Does.Not.Contain("headerReference"));
        }

        [Test]
        public void The_workbook_has_a_sheet_per_table_and_stores_numbers()
        {
            var path = Path.Combine(folder, "sample.xlsx");
            XlsxWriter.Write(Sample(), path);
            var parts = Unzip(path);
            XNamespace m = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var names = XDocument.Parse(parts["xl/workbook.xml"]).Descendants(m + "sheet").Select(e => (string)e.Attribute("name")).ToList();
            Assert.That(names, Is.EqualTo(new[] { "Long table", "Streams" }));
            var streams = XDocument.Parse(parts["xl/worksheets/sheet2.xml"]);
            var rows = streams.Descendants(m + "row").ToList();
            // the wide table stays whole: the names and the 14 streams
            Assert.That(rows[0].Elements(m + "c").Count(), Is.EqualTo(15));
            Assert.That((string)rows[1].Elements(m + "c").First().Descendants(m + "t").First(), Is.EqualTo("Overall"));
            var value = rows[2].Elements(m + "c").ElementAt(2);
            Assert.That(value.Attribute("t"), Is.Null);
            Assert.That((string)value.Element(m + "v"), Is.EqualTo("201"));
        }

        [Test]
        public void The_html_page_carries_its_pictures_and_links_the_contents()
        {
            var path = Path.Combine(folder, "sample.html");
            HtmlWriter.Write(Sample(), path);
            var html = File.ReadAllText(path);
            Assert.That(html, Does.StartWith("<!DOCTYPE html>"));
            Assert.That(Regex.Matches(html, "data:image/png;base64,").Count, Is.EqualTo(3), "cover logo, picture, drawing");
            Assert.That(html, Does.Contain("href=\"#h1\"").And.Contain("id=\"h1\"").And.Contain("colspan=\"15\"").And.Contain("First paragraph.<br>Second line."));
            Assert.That(Regex.Matches(html, "<table").Count, Is.EqualTo(3), "cover fields, long table, stream table");
            Assert.That(html, Does.Not.Contain("src=\"http"));
        }

        static ReportDocument Charts()
        {
            var doc = new ReportDocument { Title = "Charts", Landscape = false };
            var stages = Enumerable.Range(1, 12).Select(i => (double)i).ToList();
            var profile = new Chart { Title = "Temperature profile", XTitle = "Temperature (C)", YTitle = "Stage", ReverseY = true, IntegerY = true };
            profile.Add("Temperature", stages.Select(i => 40 + 6.5 * i), stages, true);
            profile.Add("Bubble point", stages.Select(i => 35 + 7.1 * i), stages);
            doc.Heading("Profiles").Chart(profile, 0.6, 1.0, "Figure 1: temperature along the column");
            var bars = new Chart { Kind = ChartKind.Bar, Title = "Duties", YTitle = "kW" };
            bars.Categories.AddRange(new[] { "E-101", "E-102", "A very long exchanger name", "E-104" });
            bars.Add("Design", null, new[] { 120.0, 340, -80, 15 });
            bars.Add("Rated", null, new[] { 132.0, 310, -95, double.NaN });
            doc.Chart(bars, 0.45, 0.8);
            return doc;
        }

        [Test]
        public void The_ticks_of_a_chart_are_round_and_cover_the_data()
        {
            double min = 3.2, max = 97.4;
            var ticks = Chart.Ticks(ref min, ref max, 6);
            Assert.That(min, Is.LessThanOrEqualTo(3.2));
            Assert.That(max, Is.GreaterThanOrEqualTo(97.4));
            Assert.That(ticks.First(), Is.EqualTo(min).Within(1e-9));
            Assert.That(ticks.Last(), Is.EqualTo(max).Within(1e-9));
            Assert.That(ticks.Count, Is.InRange(4, 12));
            double a = 1, b = 12;
            Assert.That(Chart.Ticks(ref a, ref b, 6, true).All(t => Math.Abs(t - Math.Round(t)) < 1e-9));
            double c = 5, d = 5;
            Assert.That(Chart.Ticks(ref c, ref d, 6).Count, Is.GreaterThan(1), "a flat series still gets an axis");
            Assert.That(d, Is.GreaterThan(c));
        }

        [Test]
        public void A_chart_is_drawn_on_the_page_and_gives_its_numbers_to_the_workbook()
        {
            var doc = Charts();
            var pages = PageRenderer.Render(doc);
            try
            {
                Assert.That(pages.Count, Is.EqualTo(1));
                var dump = Environment.GetEnvironmentVariable("REPORT_DUMP");
                if (!string.IsNullOrEmpty(dump)) File.WriteAllBytes(Path.Combine(dump, "charts.png"), pages[0].ToPng(2f));
                using (var bitmap = SKBitmap.Decode(pages[0].ToPng(1f)))
                {
                    var colours = new HashSet<SKColor>();
                    for (var y = 0; y < bitmap.Height; y += 2) for (var x = 0; x < bitmap.Width; x += 2) colours.Add(bitmap.GetPixel(x, y));
                    Assert.That(colours.Contains(SKColor.Parse("#2E6DA4")), "the first series is drawn in the first colour of the palette");
                    Assert.That(colours.Contains(SKColor.Parse("#E08A1E")), "the second series is drawn in the second colour");
                }
            }
            finally { foreach (var p in pages) p.Dispose(); }

            var path = Path.Combine(folder, "charts.xlsx");
            XlsxWriter.Write(doc, path);
            var parts = Unzip(path);
            XNamespace m = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var names = XDocument.Parse(parts["xl/workbook.xml"]).Descendants(m + "sheet").Select(e => (string)e.Attribute("name")).ToList();
            Assert.That(names, Is.EqualTo(new[] { "Temperature profile", "Duties" }));
            var rows = XDocument.Parse(parts["xl/worksheets/sheet1.xml"]).Descendants(m + "row").ToList();
            Assert.That(rows.Count, Is.EqualTo(13), "the header and the twelve stages");

            foreach (var extension in new[] { ".pdf", ".docx", ".html", ".txt", ".csv" })
            {
                var file = Path.Combine(folder, "charts" + extension);
                switch (extension)
                {
                    case ".pdf": PdfWriter.Write(doc, file); break;
                    case ".docx": DocxWriter.Write(doc, file); break;
                    case ".html": HtmlWriter.Write(doc, file); break;
                    case ".txt": TextWriter.Write(doc, file); break;
                    default: CsvWriter.Write(doc, file); break;
                }
                Assert.That(new FileInfo(file).Length, Is.GreaterThan(100), extension);
            }
            Assert.That(File.ReadAllText(Path.Combine(folder, "charts.txt")), Does.Contain("Bubble point"));
        }

        [Test]
        public void A_chart_without_points_does_not_fail()
        {
            var doc = new ReportDocument { Title = "Empty" };
            var chart = new Chart { Title = "Nothing" };
            chart.Add("Empty", new double[0], new double[0]);
            Assert.That(chart.HasData, Is.False);
            doc.Chart(chart);
            var pages = PageRenderer.Render(doc);
            Assert.That(pages.Count, Is.EqualTo(1));
            foreach (var p in pages) p.Dispose();
        }

        [Test]
        public void The_text_of_a_report_is_escaped()
        {
            var doc = new ReportDocument { Title = "A & B <C>" };
            doc.Paragraph("x < y & z").Table(new Table().Columns(("<h>", 1)).Row("a & b"));
            HtmlWriter.Write(doc, Path.Combine(folder, "e.html"));
            DocxWriter.Write(doc, Path.Combine(folder, "e.docx"));
            XlsxWriter.Write(doc, Path.Combine(folder, "e.xlsx"));
            PdfWriter.Write(doc, Path.Combine(folder, "e.pdf"));
            Assert.That(File.ReadAllText(Path.Combine(folder, "e.html")), Does.Contain("A &amp; B &lt;C&gt;").And.Contain("x &lt; y &amp; z"));
            foreach (var file in new[] { "e.docx", "e.xlsx" })
                foreach (var part in Unzip(Path.Combine(folder, file)).Where(p => p.Key.EndsWith(".xml")))
                    XDocument.Parse(part.Value);
        }

        [Test]
        public void A_definition_survives_json()
        {
            var d = new ReportDefinition { Name = "Full", Title = "Plant", Landscape = true, UnitSystem = "SI", NumberFormat = "G6" };
            d.Branding.Company = "ACME";
            d.Branding.Logo = new byte[] { 1, 2, 3 };
            d.Sections.Add(new ReportSectionEntry { Section = "streams", Landscape = true, Objects = { "S-1", "S-2" }, Properties = { "PROP_MS_0", "PROP_MS_102/Water" } }.Set("basis", "molar").Set("phases", true));
            d.Sections.Add(new ReportSectionEntry { Section = "equipment", Enabled = false });
            var path = Path.Combine(folder, "d.json");
            d.Save(path);
            var r = ReportDefinition.Load(path);
            Assert.That(r.ToJson(), Is.EqualTo(d.ToJson()));
            Assert.That(r.Branding.Logo, Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(r.Sections[0].Option("basis"), Is.EqualTo("molar"));
            Assert.That(r.Sections[0].Flag("phases"), Is.True);
            Assert.That(r.Sections[0].Flag("missing", true), Is.True);
            Assert.That(r.Sections[1].Landscape, Is.Null);
            // a file written by hand may leave lists out
            var bare = ReportDefinition.FromJson("{\"Sections\":[{\"Section\":\"streams\",\"Objects\":null}]}");
            Assert.That(bare.Sections[0].Objects, Is.Empty);
            Assert.That(bare.Sections[0].Options, Is.Empty);
            Assert.That(ReportDefinition.FromJson("").Sections, Is.Empty);
        }

        // --- the generator, against a flowsheet that answers every member with its default ---

        public class Stub : DispatchProxy
        {
            public Dictionary<string, object> Answers = new Dictionary<string, object>();

            protected override object Invoke(MethodInfo method, object[] args)
            {
                if (Answers.TryGetValue(method.Name, out var a)) return a;
                var t = method.ReturnType;
                return t == typeof(void) || !t.IsValueType ? null : Activator.CreateInstance(t);
            }

            public static T Of<T>(params (string member, object answer)[] answers) where T : class
            {
                var proxy = Create<T, Stub>();
                foreach (var (member, answer) in answers) ((Stub)(object)proxy).Answers[member] = answer;
                return proxy;
            }
        }

        sealed class FakeSection : IReportSection
        {
            public string Id { get; set; }
            public string DisplayName { get; set; }
            public string Description => "";
            public bool Available = true, Fails;
            public bool IsAvailable(IFlowsheet flowsheet) => Available;
            public ReportSectionEntry CreateDefaultEntry(IFlowsheet flowsheet) => new ReportSectionEntry { Landscape = Id == "test.wide" };
            public ReportSectionSchema Describe(IFlowsheet flowsheet) => new ReportSectionSchema();
            public void Build(ReportContext context, ReportSectionEntry entry, ReportDocument document)
            {
                if (Fails) throw new InvalidOperationException("no data");
                document.Paragraph(DisplayName + " in " + context.NumberFormat).Table(new Table().Columns(("Value", 1)).Row(context.Number(1234.5)));
            }
        }

        static IFlowsheet Flowsheet()
        {
            var options = Stub.Of<IFlowsheetOptions>(("get_SimulationName", "Test Plant"), ("get_SimulationAuthor", "Someone"), ("get_NumberFormat", "N2"), ("get_FractionNumberFormat", "N6"));
            return Stub.Of<IFlowsheet>(("get_FlowsheetOptions", options), ("GetTranslatedString", "translated"));
        }

        [Test]
        public void The_generator_builds_the_sections_in_order_and_survives_a_failing_one()
        {
            ReportSectionRegistry.Register(new FakeSection { Id = "test.basis", DisplayName = "Basis" });
            ReportSectionRegistry.Register(new FakeSection { Id = "test.wide", DisplayName = "Wide" });
            ReportSectionRegistry.Register(new FakeSection { Id = "test.broken", DisplayName = "Broken", Fails = true });
            ReportSectionRegistry.Register(new FakeSection { Id = "test.hidden", DisplayName = "Hidden", Available = false });
            var fs = Flowsheet();

            var d = ReportGenerator.CreateDefault(fs);
            var mine = d.Sections.Where(s => s.Section.StartsWith("test.")).Select(s => s.Section).ToList();
            Assert.That(mine, Is.EqualTo(new[] { "test.basis", "test.wide", "test.broken" }));
            d.Sections.RemoveAll(s => !s.Section.StartsWith("test."));
            d.Sections.Add(new ReportSectionEntry { Section = "test.unknown" });
            d.Sections[0].Title = "Design basis";
            d.UnitSystem = "Missing units";

            var doc = ReportGenerator.Build(fs, d, out var warnings);
            Assert.That(doc.Title, Is.EqualTo("Test Plant"));
            Assert.That(doc.Cover.Fields.Single(f => f.Key == "Author").Value, Is.EqualTo("Someone"));
            Assert.That(doc.Blocks.OfType<Heading>().Select(h => h.Text), Is.EqualTo(new[] { "Design basis", "Wide", "Broken" }));
            Assert.That(doc.Blocks.OfType<SectionBreak>().Select(s => s.Landscape), Is.EqualTo(new[] { false, true, false }));
            Assert.That(doc.Blocks.OfType<Paragraph>().First().Text, Is.EqualTo("Basis in N2"));
            Assert.That(doc.Blocks.OfType<Table>().First().Rows[0][0].Number, Is.EqualTo(1234.5));
            Assert.That(warnings.Count, Is.EqualTo(3), string.Join(" / ", warnings));
            Assert.That(warnings.Any(x => x.Contains("Missing units")) && warnings.Any(x => x.Contains("no data")) && warnings.Any(x => x.Contains("test.unknown")));

            foreach (var ext in ReportGenerator.Formats)
            {
                var path = Path.Combine(folder, "generated" + ext);
                ReportGenerator.Write(doc, path);
                Assert.That(new FileInfo(path).Length, Is.GreaterThan(ext == ".csv" || ext == ".txt" ? 40 : 500), ext);
            }
            Assert.Throws<NotSupportedException>(() => ReportGenerator.Write(doc, Path.Combine(folder, "generated.odt")));
        }

        [Test]
        public void Without_a_cover_the_first_section_starts_under_the_title()
        {
            var doc = new ReportDocument { Title = "Plain" };
            doc.Section(false).Heading("First").Paragraph("Text of the first section.");
            doc.Section(false).Heading("Second").Paragraph("Text of the second section.");
            var pages = PageRenderer.Render(doc);
            Assert.That(pages.Count, Is.EqualTo(2), "the title shares its page with the first section");
            foreach (var p in pages) p.Dispose();
        }

        [Test]
        public void A_heading_goes_to_the_next_page_with_its_chart()
        {
            var doc = new ReportDocument { Title = "Plain" };
            doc.Section(false).Heading("First");
            // text down to the last third of the page, where a heading still fits and its chart does not
            for (var i = 0; i < 27; i++) doc.Paragraph("Line " + i);
            var chart = new Chart { Title = "Chart" };
            chart.Add("Series", new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 });
            doc.Heading("With a chart", 2).Chart(chart, 0.5, 0.85);
            var pages = PageRenderer.Render(doc);
            Assert.That(pages.Count, Is.EqualTo(2));
            var alone = new ReportDocument { Title = "Plain" };
            alone.Section(false).Heading("First");
            for (var i = 0; i < 27; i++) alone.Paragraph("Line " + i);
            alone.Heading("With a chart", 2);
            var one = PageRenderer.Render(alone);
            Assert.That(one.Count, Is.EqualTo(1), "the heading alone fits the first page, so it moved because of the chart");
            foreach (var p in pages.Concat(one)) p.Dispose();
        }

        [Test]
        public void The_font_of_the_style_reaches_every_format()
        {
            ReportDocument Doc(string family)
            {
                var doc = new ReportDocument { Title = "Fonts", Landscape = false, Style = new ReportStyle().WithFont(family) };
                doc.Heading("Streams").Paragraph("The quick brown fox jumps over the lazy dog, 0123456789.");
                doc.Table(new Table().Column("Name", 2).Column("Value", 1, CellAlign.Right).Row("Temperature", "298.15").Row("Pressure", "101325"));
                var chart = new Chart { Kind = ChartKind.Line, Title = "Profile", XTitle = "Stage", YTitle = "Temperature" };
                chart.Add("T", new double[] { 1, 2, 3 }, new double[] { 350, 360, 375 }, true);
                return doc.Chart(chart, 0.4, 0.8);
            }

            Assert.That(ReportStyle.CleanFont(" Courier New' ;} "), Is.EqualTo("Courier New"));
            Assert.That(new ReportStyle().FontFamily, Is.Empty);

            var docx = Path.Combine(folder, "font.docx");
            DocxWriter.Write(Doc("Courier New"), docx);
            Assert.That(Unzip(docx)["word/styles.xml"], Does.Contain("w:ascii=\"Courier New\"").And.Not.Contain("Calibri"));
            var xlsx = Path.Combine(folder, "font.xlsx");
            XlsxWriter.Write(Doc("Courier New"), xlsx);
            Assert.That(Unzip(xlsx)["xl/styles.xml"], Does.Contain("<name val=\"Courier New\"/>").And.Not.Contain("Calibri"));
            Assert.That(HtmlWriter.ToHtml(Doc("Courier New")), Does.Contain("font-family:'Courier New',Calibri,"));
            Assert.That(HtmlWriter.ToHtml(Doc("")), Does.Contain("font-family:Calibri,"));
            DocxWriter.Write(Doc(""), docx);
            Assert.That(Unzip(docx)["word/styles.xml"], Does.Contain("w:ascii=\"Calibri\""));

            // the pages are drawn with the font when the computer has it, and with the usual one when it does not
            byte[] Page(string family)
            {
                var pages = PageRenderer.Render(Doc(family));
                try { return pages[0].ToPng(1f); }
                finally { foreach (var p in pages) p.Dispose(); }
            }
            var usual = Page("");
            Assert.That(Page("A font that nobody has"), Is.EqualTo(usual));
            var other = ReportStyle.InstalledFonts().FirstOrDefault(f => f == "Courier New" || f == "DejaVu Sans Mono" || f == "Liberation Mono");
            Assume.That(other, Is.Not.Null, "the computer has a monospaced font");
            Assert.That(Page(other), Is.Not.EqualTo(usual), other);
        }
    }
}
