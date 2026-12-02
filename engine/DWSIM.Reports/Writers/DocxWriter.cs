using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace DWSIM.Reports
{
    /// <summary>
    /// Writes a <see cref="ReportDocument"/> as a Word document (Office Open XML): the cover, the
    /// table of contents, heading styles, tables whose header repeats on each page, cell fills,
    /// pictures, sections with their own orientation, and the header and the footer. Written by
    /// hand, so it does not need a library.
    /// </summary>
    public static class DocxWriter
    {
        const string X = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
        const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Namespaces = " xmlns:w=\"" + W + "\" xmlns:r=\"" + R + "\""
            + " xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\""
            + " xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"";

        // twentieths of a point, 1.5 cm margins
        const int Margin = 850;

        sealed class Ctx
        {
            public ReportDocument Doc;
            public int PageW, PageH;
            public bool Landscape;
            public bool Furniture;
            public List<byte[]> Images = new List<byte[]>();
            public StringBuilder Body = new StringBuilder();
            public bool First = true;
            public int TextW => PageW - 2 * Margin;

            public void Orient(bool landscape)
            {
                Landscape = landscape;
                PageGeometry.Size(Doc.PageSize, landscape, out var w, out var h);
                PageW = (int)Math.Round(w * 20);
                PageH = (int)Math.Round(h * 20);
                // A4 in twentieths of a point is 11906 x 16838, which the rounding of 595 x 842 points misses
                if (Doc.PageSize == PageSize.A4) { PageW = landscape ? 16838 : 11906; PageH = landscape ? 11906 : 16838; }
            }
        }

        public static void Write(ReportDocument doc, string path)
        {
            if (File.Exists(path)) File.Delete(path);
            var c = new Ctx { Doc = doc, Furniture = doc.WordHeaderAndFooter };
            // without a cover and without contents, the title shares its page with the first section
            var underTitle = doc.Cover == null && !doc.TableOfContents;
            c.Orient(underTitle && doc.Blocks.Count > 0 && doc.Blocks[0] is SectionBreak first ? first.Landscape : doc.Landscape);
            var body = c.Body;

            if (doc.Cover != null) Cover(c, doc.Cover);
            else
            {
                body.Append(P(doc.Title, "Title"));
                if (!string.IsNullOrEmpty(doc.Subtitle)) body.Append(P(doc.Subtitle, "Subtitle"));
            }
            if (doc.TableOfContents) Contents(c);
            var empty = doc.Cover != null || doc.TableOfContents || underTitle;
            foreach (var b in doc.Blocks)
            {
                if (b is SectionBreak s)
                {
                    if (s.Landscape != c.Landscape)
                    {
                        // the section properties of a paragraph close the section that ends there
                        body.Append("<w:p><w:pPr>" + SectPr(c) + "</w:pPr></w:p>");
                        c.First = false;
                        c.Orient(s.Landscape);
                    }
                    else if (!empty) body.Append(PageBreakXml);
                    empty = true;
                    continue;
                }
                if (b is PageBreak)
                {
                    // the cover, the contents and a section already end their page
                    if (!empty) body.Append(PageBreakXml);
                    empty = false;
                    continue;
                }
                empty = false;
                if (b is Heading h) body.Append(P(h.Text, "Heading" + Math.Max(1, Math.Min(3, h.Level))));
                else if (b is Paragraph p) body.Append(P(p.Text, null, p.Italic));
                else if (b is Picture pic) body.Append(Image(c, pic.Png, pic.WidthFraction, pic.Caption));
                else if (b is VectorPicture d) body.Append(Image(c, d.ToPng(), d.WidthFraction, d.Caption));
                else if (b is Table t) foreach (var part in TableSplitter.Split(t, c.TextW / 20.0)) body.Append(TableXml(c, part));
            }
            body.Append(SectPr(c));

            var logo = c.Furniture && doc.Logo != null && doc.Logo.Length > 0 && PngSize(doc.Logo, out _, out _);
            using (var fs = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                void Put(string name, string text)
                {
                    var e = zip.CreateEntry(name);
                    using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(text);
                }
                void PutBytes(string name, byte[] bytes)
                {
                    var e = zip.CreateEntry(name);
                    using (var s = e.Open()) s.Write(bytes, 0, bytes.Length);
                }
                Put("[Content_Types].xml", X + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                    + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                    + "<Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/>"
                    + "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>"
                    + "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>"
                    + (c.Furniture ? "<Override PartName=\"/word/header1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml\"/>"
                        + "<Override PartName=\"/word/footer1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml\"/>" : "")
                    + "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/></Types>");
                Put("_rels/.rels", X + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                    + "<Relationship Id=\"rId1\" Type=\"" + R + "/officeDocument\" Target=\"word/document.xml\"/>"
                    + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/></Relationships>");
                Put("docProps/core.xml", X + "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
                    + "<dc:title>" + E(doc.Title) + "</dc:title><dc:creator>DWSIM</dc:creator></cp:coreProperties>");
                Put("word/_rels/document.xml.rels", X + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                    + "<Relationship Id=\"rStyles\" Type=\"" + R + "/styles\" Target=\"styles.xml\"/>"
                    + (c.Furniture ? "<Relationship Id=\"rHeader\" Type=\"" + R + "/header\" Target=\"header1.xml\"/><Relationship Id=\"rFooter\" Type=\"" + R + "/footer\" Target=\"footer1.xml\"/>" : "")
                    + string.Concat(c.Images.Select((img, i) => "<Relationship Id=\"rImg" + (i + 1) + "\" Type=\"" + R + "/image\" Target=\"media/image" + (i + 1) + ".png\"/>"))
                    + "</Relationships>");
                Put("word/styles.xml", Styles(doc.Style));
                Put("word/document.xml", X + "<w:document" + Namespaces + "><w:body>" + body + "</w:body></w:document>");
                for (var i = 0; i < c.Images.Count; i++) PutBytes("word/media/image" + (i + 1) + ".png", c.Images[i]);
                if (c.Furniture)
                {
                    var logoXml = logo ? Inline("rLogo", 9000, doc.Logo, 16 * 12700L) : "";
                    Put("word/header1.xml", X + "<w:hdr" + Namespaces + ">" + Bar(logoXml, Fields(doc, doc.HeaderLeft), Fields(doc, doc.HeaderRight)) + "</w:hdr>");
                    Put("word/footer1.xml", X + "<w:ftr" + Namespaces + ">" + Bar("", Fields(doc, doc.FooterLeft), Fields(doc, doc.FooterRight)) + "</w:ftr>");
                    if (logo)
                    {
                        Put("word/_rels/header1.xml.rels", X + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                            + "<Relationship Id=\"rLogo\" Type=\"" + R + "/image\" Target=\"media/logo.png\"/></Relationships>");
                        PutBytes("word/media/logo.png", doc.Logo);
                    }
                }
            }
        }

        const string PageBreakXml = "<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>";

        static string E(string s) => SecurityElement.Escape(s ?? "") ?? "";

        static string SectPr(Ctx c)
        {
            var refs = c.Furniture ? "<w:headerReference w:type=\"default\" r:id=\"rHeader\"/><w:footerReference w:type=\"default\" r:id=\"rFooter\"/>" : "";
            // the first page of the first section is the cover, which does not carry the header and the footer
            var title = c.Furniture && c.First && c.Doc.Cover != null ? "<w:titlePg/>" : "";
            return "<w:sectPr>" + refs + "<w:pgSz w:w=\"" + c.PageW + "\" w:h=\"" + c.PageH + "\"" + (c.Landscape ? " w:orient=\"landscape\"" : "") + "/><w:pgMar w:top=\"" + Margin + "\" w:right=\"" + Margin
                + "\" w:bottom=\"" + Margin + "\" w:left=\"" + Margin + "\" w:header=\"400\" w:footer=\"400\" w:gutter=\"0\"/>" + title + "</w:sectPr>";
        }

        /// <summary>Runs of text, with line breaks for the line feeds of the text.</summary>
        static string Runs(string text, bool bold = false, bool italic = false, int halfPoints = 0, string color = null)
        {
            var rpr = (bold ? "<w:b/>" : "") + (italic ? "<w:i/>" : "") + (color != null ? "<w:color w:val=\"" + color + "\"/>" : "")
                + (halfPoints > 0 ? "<w:sz w:val=\"" + halfPoints + "\"/><w:szCs w:val=\"" + halfPoints + "\"/>" : "");
            var lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder("<w:r>" + (rpr.Length > 0 ? "<w:rPr>" + rpr + "</w:rPr>" : ""));
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append("<w:br/>");
                sb.Append("<w:t xml:space=\"preserve\">" + E(lines[i]) + "</w:t>");
            }
            return sb.Append("</w:r>").ToString();
        }

        static string P(string text, string style, bool italic = false) =>
            "<w:p>" + (style != null ? "<w:pPr><w:pStyle w:val=\"" + style + "\"/></w:pPr>" : "") + Runs(text, false, italic) + "</w:p>";

        static string Field(string instruction, string shown, int halfPoints, string color) =>
            "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> " + instruction + " </w:instrText></w:r>"
            + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>" + Runs(shown, false, false, halfPoints, color) + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

        /// <summary>The runs of a header or footer template of a document, with its title and the date in place.</summary>
        static string Fields(ReportDocument doc, string template) =>
            Fields((template ?? "").Replace("{title}", doc.Title ?? "").Replace("{date}", DateTime.Now.ToString("yyyy-MM-dd")));

        /// <summary>The runs of a header or footer template, with {page} and {pages} as Word fields.</summary>
        static string Fields(string template)
        {
            if (string.IsNullOrEmpty(template)) return "";
            const string page = "\u0001", pages = "\u0002";
            var text = template.Replace("{pages}", pages).Replace("{page}", page);
            var sb = new StringBuilder();
            var run = new StringBuilder();
            void Flush()
            {
                if (run.Length == 0) return;
                sb.Append(Runs(run.ToString(), false, false, 16, "777777"));
                run.Clear();
            }
            foreach (var ch in text)
            {
                if (ch == page[0]) { Flush(); sb.Append(Field("PAGE", "1", 16, "777777")); }
                else if (ch == pages[0]) { Flush(); sb.Append(Field("NUMPAGES", "1", 16, "777777")); }
                else run.Append(ch);
            }
            Flush();
            return sb.ToString();
        }

        /// <summary>A header or footer line: a table without borders, with the left runs and the right runs.</summary>
        static string Bar(string picture, string left, string right)
        {
            return "<w:tbl><w:tblPr><w:tblW w:w=\"5000\" w:type=\"pct\"/></w:tblPr><w:tblGrid><w:gridCol w:w=\"5000\"/><w:gridCol w:w=\"5000\"/></w:tblGrid><w:tr>"
                + "<w:tc><w:tcPr><w:tcW w:w=\"2500\" w:type=\"pct\"/></w:tcPr><w:p>" + (picture.Length > 0 ? "<w:r>" + picture + "</w:r><w:r><w:t xml:space=\"preserve\">  </w:t></w:r>" : "") + left + "</w:p></w:tc>"
                + "<w:tc><w:tcPr><w:tcW w:w=\"2500\" w:type=\"pct\"/></w:tcPr><w:p><w:pPr><w:jc w:val=\"right\"/></w:pPr>" + right + "</w:p></w:tc></w:tr></w:tbl><w:p/>";
        }

        static void Cover(Ctx c, ReportCover cover)
        {
            var body = c.Body;
            body.Append("<w:p><w:pPr><w:spacing w:before=\"1800\"/></w:pPr></w:p>");
            if (cover.Logo != null && cover.Logo.Length > 0) body.Append(Image(c, cover.Logo, 0.3, null, 80 * 12700L));
            body.Append("<w:p><w:pPr><w:pStyle w:val=\"Title\"/><w:jc w:val=\"center\"/><w:spacing w:before=\"480\"/></w:pPr>" + Runs(cover.Title, false, false, 56) + "</w:p>");
            if (!string.IsNullOrEmpty(cover.Subtitle))
                body.Append("<w:p><w:pPr><w:pStyle w:val=\"Subtitle\"/><w:jc w:val=\"center\"/></w:pPr>" + Runs(cover.Subtitle, false, false, 30) + "</w:p>");
            if (cover.Fields.Count > 0)
            {
                body.Append("<w:p><w:pPr><w:spacing w:before=\"1600\"/></w:pPr></w:p>");
                int name = c.TextW * 30 / 100, value = c.TextW * 45 / 100;
                body.Append("<w:tbl><w:tblPr><w:tblW w:w=\"" + (name + value) + "\" w:type=\"dxa\"/><w:jc w:val=\"center\"/><w:tblLayout w:type=\"fixed\"/></w:tblPr>"
                    + "<w:tblGrid><w:gridCol w:w=\"" + name + "\"/><w:gridCol w:w=\"" + value + "\"/></w:tblGrid>");
                foreach (var f in cover.Fields)
                    body.Append("<w:tr><w:tc><w:tcPr><w:tcW w:w=\"" + name + "\" w:type=\"dxa\"/></w:tcPr><w:p>" + Runs(f.Key, true, false, 22, c.Doc.Style.Soft.TrimStart('#')) + "</w:p></w:tc>"
                        + "<w:tc><w:tcPr><w:tcW w:w=\"" + value + "\" w:type=\"dxa\"/></w:tcPr><w:p>" + Runs(f.Value, false, false, 22) + "</w:p></w:tc></w:tr>");
                body.Append("</w:tbl>");
            }
            body.Append(PageBreakXml);
        }

        /// <summary>
        /// A table of contents field, already filled with the headings. Word writes the page
        /// numbers when the field is updated.
        /// </summary>
        static void Contents(Ctx c)
        {
            var doc = c.Doc;
            var body = c.Body;
            body.Append(P(doc.TableOfContentsTitle, "TOCHeading"));
            var entries = doc.Blocks.OfType<Heading>().Where(h => h.Level <= 2).ToList();
            body.Append("<w:p><w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> TOC \\o \"1-2\" \\h \\z \\u </w:instrText></w:r>"
                + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r></w:p>");
            foreach (var h in entries) body.Append(P(h.Text, h.Level <= 1 ? "TOC1" : "TOC2"));
            body.Append("<w:p><w:r><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>");
            body.Append(PageBreakXml);
        }

        static string TableXml(Ctx c, Table t)
        {
            if (t.Widths.Count == 0) return "";
            var total = t.Widths.Sum();
            // relative widths fill the text width; fixed ones are points, shrunk only when they do not fit
            var scale = t.FixedWidths ? Math.Min(20.0, c.TextW / total) : c.TextW / total;
            var widths = t.Widths.Select(w => (int)(w * scale)).ToList();
            var tableW = t.FixedWidths ? widths.Sum() : c.TextW;
            var size = t.Small ? 16 : 18;
            var sb = new StringBuilder("<w:tbl><w:tblPr><w:tblW w:w=\"" + tableW + "\" w:type=\"dxa\"/><w:tblLayout w:type=\"fixed\"/>"
                + "<w:tblBorders><w:top w:val=\"single\" w:sz=\"4\" w:color=\"999999\"/><w:left w:val=\"single\" w:sz=\"4\" w:color=\"999999\"/><w:bottom w:val=\"single\" w:sz=\"4\" w:color=\"999999\"/>"
                + "<w:right w:val=\"single\" w:sz=\"4\" w:color=\"999999\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"999999\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"999999\"/></w:tblBorders>"
                + "<w:tblCellMar><w:left w:w=\"60\" w:type=\"dxa\"/><w:right w:w=\"60\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr><w:tblGrid>");
            foreach (var w in widths) sb.Append("<w:gridCol w:w=\"" + w + "\"/>");
            sb.Append("</w:tblGrid>");
            sb.Append("<w:tr><w:trPr><w:tblHeader/><w:cantSplit/></w:trPr>");
            for (var i = 0; i < t.Header.Count && i < widths.Count; i++)
                sb.Append(CellXml(new Cell(t.Header[i], c.Doc.Style.HeaderFill, true), widths[i], size, i < t.Alignments.Count ? t.Alignments[i] : CellAlign.Left, 1));
            sb.Append("</w:tr>");
            foreach (var row in t.Rows)
            {
                sb.Append("<w:tr><w:trPr><w:cantSplit/></w:trPr>");
                if (Table.IsGroup(row))
                {
                    var g = row[0];
                    sb.Append(CellXml(new Cell(g.Text, g.Fill ?? c.Doc.Style.GroupFill, true), widths.Sum(), size, g.Align ?? CellAlign.Left, widths.Count));
                }
                else
                {
                    for (var i = 0; i < widths.Count; i++)
                    {
                        var cell = i < row.Count && row[i] != null ? row[i] : new Cell("");
                        sb.Append(CellXml(cell, widths[i], size, t.AlignOf(i, cell), 1));
                    }
                }
                sb.Append("</w:tr>");
            }
            sb.Append("</w:tbl><w:p/>");
            return sb.ToString();
        }

        static string CellXml(Cell c, int width, int size, CellAlign align, int span)
        {
            var fill = string.IsNullOrEmpty(c.Fill) ? "" : "<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"" + c.Fill.TrimStart('#') + "\"/>";
            var jc = align == CellAlign.Right ? "<w:jc w:val=\"right\"/>" : align == CellAlign.Center ? "<w:jc w:val=\"center\"/>" : "";
            return "<w:tc><w:tcPr><w:tcW w:w=\"" + width + "\" w:type=\"dxa\"/>" + (span > 1 ? "<w:gridSpan w:val=\"" + span + "\"/>" : "") + fill
                + "</w:tcPr><w:p><w:pPr><w:spacing w:before=\"20\" w:after=\"20\"/>" + jc + "</w:pPr>"
                + Runs(c.Text, c.Bold, false, size) + "</w:p></w:tc>";
        }

        /// <summary>An inline picture that refers to a relationship, with a width or, when given, a height in EMU.</summary>
        static string Inline(string relationship, int id, byte[] png, long height = 0, long width = 0, long maxHeight = 0)
        {
            if (!PngSize(png, out var pw, out var ph)) return "";
            long cx, cy;
            if (height > 0) { cy = height; cx = cy * pw / ph; }
            else { cx = width; cy = cx * ph / pw; }
            if (maxHeight > 0 && cy > maxHeight) { cx = cx * maxHeight / cy; cy = maxHeight; }
            return "<w:drawing><wp:inline><wp:extent cx=\"" + cx + "\" cy=\"" + cy + "\"/><wp:docPr id=\"" + id + "\" name=\"Picture " + id + "\"/>"
                + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:pic><pic:nvPicPr><pic:cNvPr id=\"" + id + "\" name=\"image" + id + ".png\"/><pic:cNvPicPr/></pic:nvPicPr>"
                + "<pic:blipFill><a:blip r:embed=\"" + relationship + "\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>"
                + "<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"" + cx + "\" cy=\"" + cy + "\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></pic:spPr></pic:pic>"
                + "</a:graphicData></a:graphic></wp:inline></w:drawing>";
        }

        static string Image(Ctx c, byte[] png, double widthFraction, string caption, long height = 0)
        {
            if (!PngSize(png, out _, out _)) return "";
            c.Images.Add(png);
            var id = c.Images.Count;
            // EMU: 914400 per inch, 635 per twentieth of a point
            var cx = (long)(c.TextW * 635L * Math.Max(0.05, Math.Min(1.0, widthFraction)));
            // the room of a page less the heading above the picture and the caption below it, so that the three stay together
            var maxH = (c.PageH - 2 * Margin - 2000) * 635L;
            var xml = "<w:p><w:pPr><w:jc w:val=\"center\"/></w:pPr><w:r>" + Inline("rImg" + id, id, png, height, cx, maxH) + "</w:r></w:p>";
            if (!string.IsNullOrEmpty(caption)) xml += P(caption, "Caption");
            return xml;
        }

        /// <summary>The pixel size of a PNG, from its IHDR chunk.</summary>
        public static bool PngSize(byte[] png, out int w, out int h)
        {
            w = h = 0;
            if (png == null || png.Length < 24 || png[0] != 0x89 || png[1] != 0x50) return false;
            w = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            h = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            return w > 0 && h > 0;
        }

        static string Styles(ReportStyle look)
        {
            string Style(string id, string name, int halfPoints, bool bold, string color, int before, int after, bool keep = true, bool italic = false, int indent = 0) =>
                "<w:style w:type=\"paragraph\" w:styleId=\"" + id + "\"><w:name w:val=\"" + name + "\"/><w:basedOn w:val=\"Normal\"/><w:next w:val=\"Normal\"/>"
                + (id.StartsWith("Heading") ? "<w:uiPriority w:val=\"9\"/><w:qFormat/>" : "")
                + "<w:pPr>" + (keep ? "<w:keepNext/>" : "") + "<w:spacing w:before=\"" + before + "\" w:after=\"" + after + "\"/>"
                + (indent > 0 ? "<w:ind w:left=\"" + indent + "\"/>" : "")
                + (id.StartsWith("Heading") ? "<w:outlineLvl w:val=\"" + (id[id.Length - 1] - '1') + "\"/>" : "") + "</w:pPr>"
                + "<w:rPr>" + (bold ? "<w:b/>" : "") + (italic ? "<w:i/>" : "") + "<w:color w:val=\"" + color + "\"/><w:sz w:val=\"" + halfPoints + "\"/><w:szCs w:val=\"" + halfPoints + "\"/></w:rPr></w:style>";
            var font = ReportStyle.CleanFont(look.FontFamily);
            if (font.Length == 0) font = "Calibri";
            return X + "<w:styles xmlns:w=\"" + W + "\"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"" + font + "\" w:hAnsi=\"" + font + "\" w:cs=\"" + font + "\"/>"
                + "<w:sz w:val=\"20\"/><w:szCs w:val=\"20\"/><w:lang w:val=\"en-US\"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after=\"100\" w:line=\"264\" w:lineRule=\"auto\"/></w:pPr></w:pPrDefault></w:docDefaults>"
                + "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:qFormat/></w:style>"
                + Style("Title", "Title", 44, true, look.Title.TrimStart('#'), 0, 120)
                + Style("Subtitle", "Subtitle", 26, false, look.Soft.TrimStart('#'), 0, 240)
                + Style("Heading1", "heading 1", 32, true, look.Title.TrimStart('#'), 360, 120)
                + Style("Heading2", "heading 2", 26, true, look.Heading.TrimStart('#'), 240, 80)
                + Style("Heading3", "heading 3", 22, true, look.Heading.TrimStart('#'), 160, 60)
                + Style("Caption", "caption", 18, false, "555555", 40, 200, false, true)
                + Style("TOCHeading", "TOC Heading", 32, true, look.Title.TrimStart('#'), 0, 160)
                + Style("TOC1", "toc 1", 20, true, "000000", 60, 20, false)
                + Style("TOC2", "toc 2", 20, false, "000000", 0, 20, false, false, 280)
                + "</w:styles>";
        }
    }
}
