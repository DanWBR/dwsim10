using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace DWSIM.Reports
{
    public enum PageSize { A4, Letter }

    public enum CellAlign { Left, Center, Right }

    /// <summary>
    /// A report as a list of blocks (headings, paragraphs, tables, pictures, drawings), written to
    /// PDF, Word, Excel and HTML from the same content by <see cref="PdfWriter"/>,
    /// <see cref="DocxWriter"/>, <see cref="XlsxWriter"/> and <see cref="HtmlWriter"/>.
    /// </summary>
    public sealed class ReportDocument
    {
        public string Title = "";
        public string Subtitle = "";
        public List<Block> Blocks = new List<Block>();

        /// <summary>The colours of the headings and of the table headers.</summary>
        public ReportStyle Style = new ReportStyle();

        public PageSize PageSize = PageSize.A4;
        /// <summary>The orientation of the pages until the first <see cref="SectionBreak"/>.</summary>
        public bool Landscape = true;

        /// <summary>A cover page. When it is null, the title and the subtitle open the first page.</summary>
        public ReportCover Cover;

        /// <summary>When true, a table of contents with the headings of levels 1 and 2 follows the cover.</summary>
        public bool TableOfContents;
        public string TableOfContentsTitle = "Contents";

        /// <summary>The page header. It is drawn when the logo or one of the two texts is set.</summary>
        public byte[] Logo;
        public string HeaderLeft;
        public string HeaderRight;

        /// <summary>The footer texts. They accept {title}, {page}, {pages} and {date}.</summary>
        public string FooterLeft;
        public string FooterRight = "{title}, page {page}";

        /// <summary>When true, the Word file also carries the header and the footer.</summary>
        public bool WordHeaderAndFooter;

        public bool HasHeader => (Logo != null && Logo.Length > 0) || !string.IsNullOrEmpty(HeaderLeft) || !string.IsNullOrEmpty(HeaderRight);

        public ReportDocument Heading(string text, int level = 1) { Blocks.Add(new Heading { Text = text, Level = level }); return this; }

        public ReportDocument Paragraph(string text, bool italic = false) { Blocks.Add(new Paragraph { Text = text, Italic = italic }); return this; }

        public ReportDocument Table(Table t) { Blocks.Add(t); return this; }

        public ReportDocument Picture(byte[] png, double widthFraction = 1.0, string caption = null)
        {
            if (png != null && png.Length > 0) Blocks.Add(new Picture { Png = png, WidthFraction = widthFraction, Caption = caption });
            return this;
        }

        /// <summary>A vector drawing: the PDF keeps it as vectors, and the other formats receive a PNG.</summary>
        public ReportDocument Drawing(Action<SKCanvas, float, float> draw, double aspect, double widthFraction = 1.0, string caption = null)
        {
            if (draw != null) Blocks.Add(new VectorPicture { Draw = draw, Aspect = aspect, WidthFraction = widthFraction, Caption = caption });
            return this;
        }

        /// <summary>A chart. The formats that carry data (Excel, CSV, text) receive its numbers as a table.</summary>
        public ReportDocument Chart(Chart chart, double aspect = 0.5, double widthFraction = 1.0, string caption = null)
        {
            if (chart == null || !chart.HasData) return this;
            Blocks.Add(new VectorPicture
            {
                Draw = (canvas, width, height) =>
                {
                    if (string.IsNullOrEmpty(chart.FontFamily)) chart.FontFamily = Style?.FontFamily ?? "";
                    chart.Draw(canvas, width, height);
                },
                Aspect = aspect, WidthFraction = widthFraction, Caption = caption,
                Data = chart.ToTable(), DataName = string.IsNullOrEmpty(chart.Title) ? caption : chart.Title
            });
            return this;
        }

        public ReportDocument PageBreak() { Blocks.Add(new PageBreak()); return this; }

        /// <summary>Starts a new page with the given orientation, which holds until the next section.</summary>
        public ReportDocument Section(bool landscape) { Blocks.Add(new SectionBreak { Landscape = landscape }); return this; }

        /// <summary>A footer or header template with its fields replaced.</summary>
        public string Fill(string template, int page, int pages)
        {
            if (string.IsNullOrEmpty(template)) return "";
            return template.Replace("{title}", Title ?? "").Replace("{page}", page.ToString()).Replace("{pages}", pages.ToString())
                .Replace("{date}", DateTime.Now.ToString("yyyy-MM-dd"));
        }
    }

    /// <summary>The cover page: a logo, the title, the subtitle and a list of named fields (author, date, revision).</summary>
    /// <summary>
    /// The colours of a report. They all come from one accent colour, so that a company colour
    /// changes the headings and the table headers together.
    /// </summary>
    public sealed class ReportStyle
    {
        public const string DefaultAccent = "#1F3B57";

        /// <summary>The colour of the title and of the first level headings.</summary>
        public string Title = DefaultAccent;
        /// <summary>The colour of the other headings.</summary>
        public string Heading = "#2B5079";
        /// <summary>The colour of the subtitle and of the names on the cover.</summary>
        public string Soft = "#4A6278";
        public string HeaderFill = "#DDE3EA";
        public string GroupFill = "#EEF1F5";
        /// <summary>The font family of the text. When it is empty, the report uses its own font (Calibri, or the closest one that the system has).</summary>
        public string FontFamily = "";

        public ReportStyle() { }

        /// <summary>The same style with the text in the given font family.</summary>
        public ReportStyle WithFont(string family)
        {
            FontFamily = CleanFont(family);
            return this;
        }

        /// <summary>The name of a font family without the characters that a style sheet or a document part cannot carry.</summary>
        public static string CleanFont(string family)
        {
            var s = new string((family ?? "").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.').ToArray()).Trim();
            return s.Length > 64 ? s.Substring(0, 64) : s;
        }

        /// <summary>The font families that this computer has, in alphabetical order.</summary>
        public static System.Collections.Generic.List<string> InstalledFonts()
        {
            try
            {
                return SkiaSharp.SKFontManager.Default.FontFamilies.Where(f => !string.IsNullOrWhiteSpace(f) && CleanFont(f) == f)
                    .Distinct(System.StringComparer.OrdinalIgnoreCase).OrderBy(f => f, System.StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch { return new System.Collections.Generic.List<string>(); }
        }

        /// <summary>The style of an accent colour written as #RRGGBB. Anything else gives the default style.</summary>
        public static ReportStyle FromAccent(string accent)
        {
            var style = new ReportStyle();
            if (!TryParse(accent, out var r, out var g, out var b)) return style;
            if (string.Equals(Hex(r, g, b), DefaultAccent, System.StringComparison.OrdinalIgnoreCase)) return style;
            style.Title = Hex(r, g, b);
            style.Heading = Mix(r, g, b, 0.12);
            style.Soft = Mix(r, g, b, 0.30);
            style.HeaderFill = Mix(r, g, b, 0.84);
            style.GroupFill = Mix(r, g, b, 0.93);
            return style;
        }

        public static bool TryParse(string colour, out int r, out int g, out int b)
        {
            r = g = b = 0;
            var s = (colour ?? "").Trim().TrimStart('#');
            if (s.Length != 6) return false;
            return int.TryParse(s.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out r)
                && int.TryParse(s.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out g)
                && int.TryParse(s.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out b);
        }

        static string Hex(int r, int g, int b) => "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");

        /// <summary>The colour mixed with white: 0 keeps it and 1 gives white.</summary>
        static string Mix(int r, int g, int b, double white) =>
            Hex((int)System.Math.Round(r + (255 - r) * white), (int)System.Math.Round(g + (255 - g) * white), (int)System.Math.Round(b + (255 - b) * white));
    }

    public sealed class ReportCover
    {
        public string Title = "";
        public string Subtitle = "";
        public byte[] Logo;
        public List<KeyValuePair<string, string>> Fields = new List<KeyValuePair<string, string>>();

        public ReportCover Field(string name, string value)
        {
            if (!string.IsNullOrEmpty(value)) Fields.Add(new KeyValuePair<string, string>(name ?? "", value));
            return this;
        }
    }

    public abstract class Block { }

    public sealed class Heading : Block
    {
        public string Text = "";
        public int Level = 1;
    }

    public sealed class Paragraph : Block
    {
        public string Text = "";
        public bool Italic;
    }

    public sealed class PageBreak : Block { }

    public sealed class SectionBreak : Block
    {
        public bool Landscape;
    }

    public sealed class Picture : Block
    {
        public byte[] Png;
        /// <summary>The width on the page, as a fraction of the text width.</summary>
        public double WidthFraction = 1.0;
        public string Caption;
    }

    public sealed class VectorPicture : Block
    {
        /// <summary>Draws into a canvas whose origin is the top left corner of the drawing, given its width and height.</summary>
        public Action<SKCanvas, float, float> Draw;
        /// <summary>The height divided by the width.</summary>
        public double Aspect = 0.5;
        public double WidthFraction = 1.0;
        public string Caption;
        /// <summary>The numbers behind the drawing, for the formats that carry data in place of pictures.</summary>
        public Table Data;
        public string DataName;

        /// <summary>The drawing as a PNG of the given pixel width, on white.</summary>
        public byte[] ToPng(int pixelWidth = 1600)
        {
            var w = Math.Max(16, pixelWidth);
            var h = Math.Max(16, (int)Math.Round(w * Math.Max(0.01, Aspect)));
            using (var surface = SKSurface.Create(new SKImageInfo(w, h)))
            {
                if (surface == null) return null;
                surface.Canvas.Clear(SKColors.White);
                Draw?.Invoke(surface.Canvas, w, h);
                using (var image = surface.Snapshot())
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }
    }

    /// <summary>A cell: its text, an optional fill (#RRGGBB), bold text, an alignment and the number behind the text.</summary>
    public sealed class Cell
    {
        public string Text = "";
        public string Fill;
        public bool Bold;
        /// <summary>The alignment. When it is null, the cell follows its column.</summary>
        public CellAlign? Align;
        /// <summary>The value behind the text. The Excel file stores it as a number.</summary>
        public double? Number;
        /// <summary>When true, the cell is alone in its row and spans every column (a group title).</summary>
        public bool Span;

        public Cell() { }
        public Cell(string text, string fill = null, bool bold = false) { Text = text ?? ""; Fill = fill; Bold = bold; }

        /// <summary>A numeric cell, aligned to the right, with the text that the pages show.</summary>
        public static Cell Num(double value, string text) => new Cell(text) { Number = value, Align = CellAlign.Right };

        public static implicit operator Cell(string s) => new Cell(s);
    }

    /// <summary>A table with a header row that repeats on every page, and relative or fixed column widths.</summary>
    public sealed class Table : Block
    {
        public List<string> Header = new List<string>();
        public List<double> Widths = new List<double>();
        public List<CellAlign> Alignments = new List<CellAlign>();
        public List<List<Cell>> Rows = new List<List<Cell>>();
        /// <summary>A smaller type for wide tables (the worksheet).</summary>
        public bool Small;
        /// <summary>
        /// When true, the widths are points. If the columns do not fit the page, the table is split
        /// into parts and each part repeats the first <see cref="RepeatColumns"/> columns.
        /// </summary>
        public bool FixedWidths;
        public int RepeatColumns = 1;

        public Table Columns(params (string title, double width)[] cols)
        {
            foreach (var c in cols) { Header.Add(c.title); Widths.Add(c.width); }
            return this;
        }

        public Table Column(string title, double width, CellAlign align = CellAlign.Left)
        {
            while (Alignments.Count < Header.Count) Alignments.Add(CellAlign.Left);
            Header.Add(title); Widths.Add(width); Alignments.Add(align);
            return this;
        }

        public Table Row(params Cell[] cells) { Rows.Add(new List<Cell>(cells)); return this; }

        /// <summary>A row with a single title that spans every column.</summary>
        public Table Group(string text)
        {
            Rows.Add(new List<Cell> { new Cell(text, null, true) { Span = true } });
            return this;
        }

        public static bool IsGroup(IList<Cell> row) => row != null && row.Count > 0 && row[0] != null && row[0].Span;

        public CellAlign AlignOf(int column, Cell cell)
        {
            if (cell != null && cell.Align.HasValue) return cell.Align.Value;
            return column < Alignments.Count ? Alignments[column] : CellAlign.Left;
        }
    }

    /// <summary>The page sizes in points.</summary>
    public static class PageGeometry
    {
        public static void Size(PageSize size, bool landscape, out float width, out float height)
        {
            float w = size == PageSize.Letter ? 612f : 595f, h = size == PageSize.Letter ? 792f : 842f;
            width = landscape ? h : w;
            height = landscape ? w : h;
        }
    }
}
