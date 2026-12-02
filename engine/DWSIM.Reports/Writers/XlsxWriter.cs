using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace DWSIM.Reports
{
    /// <summary>A sheet of a workbook: a header row, rows of cells, and the column widths (characters).</summary>
    public sealed class Sheet
    {
        public string Name = "Sheet";
        public List<string> Header = new List<string>();
        public List<double> Widths = new List<double>();
        public List<List<Cell>> Rows = new List<List<Cell>>();
    }

    /// <summary>
    /// Writes an Excel workbook (Office Open XML) by hand: one sheet per <see cref="Sheet"/>, the
    /// header bold on grey and frozen, text wrapped and aligned to the top, thin borders, cell fills
    /// (the risk colours), and numbers stored as numbers.
    /// </summary>
    public static class XlsxWriter
    {
        const string X = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
        const string M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        /// <summary>A sheet name Excel accepts: at most 31 characters, without []:*?/\ and unique in the workbook.</summary>
        public static string SafeName(string name, ICollection<string> taken)
        {
            var s = new string((name ?? "Sheet").Select(c => "[]:*?/\\".IndexOf(c) >= 0 ? '-' : c).ToArray()).Trim();
            if (s.Length == 0) s = "Sheet";
            if (s.Length > 31) s = s.Substring(0, 31);
            var baseName = s;
            var n = 2;
            while (taken.Contains(s, StringComparer.OrdinalIgnoreCase))
            {
                var suffix = " (" + n++ + ")";
                s = (baseName.Length + suffix.Length > 31 ? baseName.Substring(0, 31 - suffix.Length) : baseName) + suffix;
            }
            taken.Add(s);
            return s;
        }

        /// <summary>
        /// The sheets of a report: one per table, named after the heading above it. A wide table
        /// stays whole, because a sheet does not have a page width.
        /// </summary>
        public static List<Sheet> Sheets(ReportDocument doc)
        {
            var sheets = new List<Sheet>();
            var heading = doc.Title;
            var used = 0;
            foreach (var b in doc.Blocks)
            {
                if (b is Heading h) { heading = h.Text; used = 0; }
                var t = b as Table ?? (b as VectorPicture)?.Data;
                if (t == null || t.Header.Count == 0) continue;
                if (b is VectorPicture chart && !string.IsNullOrEmpty(chart.DataName)) { heading = chart.DataName; used = 0; }
                used++;
                var total = t.Widths.Sum();
                var sheet = new Sheet
                {
                    Name = string.IsNullOrEmpty(heading) ? "Sheet" : used > 1 ? heading + " " + used : heading,
                    Header = t.Header.ToList(),
                    // points to characters for fixed widths; relative widths share about 160 characters
                    Widths = t.Widths.Select(w => Math.Max(8.0, Math.Min(80.0, t.FixedWidths ? w / 5.0 : w * 160.0 / Math.Max(1e-9, total)))).ToList(),
                    Rows = t.Rows
                };
                sheets.Add(sheet);
            }
            return sheets;
        }

        public static void Write(ReportDocument doc, string path) => Write(Sheets(doc), path, doc.Style);

        public static void Write(IList<Sheet> sheets, string path, ReportStyle look = null)
        {
            if (File.Exists(path)) File.Delete(path);
            // the styles: 0 default, then one per (fill, bold) pair that the cells use
            var fills = new List<string> { "none", "gray125" };
            var xfs = new List<(int fill, bool bold)> { (0, false) };
            int Style(string fill, bool bold)
            {
                var f = 0;
                if (!string.IsNullOrEmpty(fill))
                {
                    var key = fill.TrimStart('#').ToUpperInvariant();
                    f = fills.IndexOf(key);
                    if (f < 0) { fills.Add(key); f = fills.Count - 1; }
                }
                var i = xfs.IndexOf((f, bold));
                if (i < 0) { xfs.Add((f, bold)); i = xfs.Count - 1; }
                return i;
            }
            look = look ?? new ReportStyle();
            var fontName = ReportStyle.CleanFont(look.FontFamily);
            if (fontName.Length == 0) fontName = "Calibri";
            var headerStyle = Style(look.HeaderFill, true);
            var sheetXml = new List<string>();
            foreach (var sh in sheets)
            {
                var sb = new StringBuilder(X + "<worksheet xmlns=\"" + M + "\"><sheetViews><sheetView workbookViewId=\"0\">"
                    + "<pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><cols>");
                for (var i = 0; i < sh.Widths.Count; i++)
                    sb.Append("<col min=\"" + (i + 1) + "\" max=\"" + (i + 1) + "\" width=\"" + sh.Widths[i].ToString("0.#", CultureInfo.InvariantCulture) + "\" customWidth=\"1\"/>");
                sb.Append("</cols><sheetData>");
                var all = new List<List<Cell>> { sh.Header.Select(h => new Cell(h, null, true)).ToList() };
                all.AddRange(sh.Rows);
                for (var r = 0; r < all.Count; r++)
                {
                    sb.Append("<row r=\"" + (r + 1) + "\">");
                    var group = r > 0 && Table.IsGroup(all[r]);
                    for (var c = 0; c < all[r].Count; c++)
                    {
                        var cell = all[r][c] ?? new Cell("");
                        var s = r == 0 ? headerStyle : group ? Style(cell.Fill ?? look.GroupFill, true) : Style(cell.Fill, cell.Bold);
                        var reference = Column(c) + (r + 1);
                        double num;
                        var text = cell.Text ?? "";
                        if (r > 0 && cell.Number.HasValue && !double.IsNaN(cell.Number.Value) && !double.IsInfinity(cell.Number.Value))
                            sb.Append("<c r=\"" + reference + "\" s=\"" + s + "\"><v>" + cell.Number.Value.ToString("R", CultureInfo.InvariantCulture) + "</v></c>");
                        else if (r > 0 && text.Length > 0 && text.Length < 16 && System.Text.RegularExpressions.Regex.IsMatch(text, @"^-?\d+(\.\d+)?$")
                            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                            sb.Append("<c r=\"" + reference + "\" s=\"" + s + "\"><v>" + num.ToString("R", CultureInfo.InvariantCulture) + "</v></c>");
                        else
                            sb.Append("<c r=\"" + reference + "\" t=\"inlineStr\" s=\"" + s + "\"><is><t xml:space=\"preserve\">" + E(text.Replace("\r\n", "\n")) + "</t></is></c>");
                    }
                    sb.Append("</row>");
                }
                sb.Append("</sheetData>");
                if (sh.Rows.Count > 0) sb.Append("<autoFilter ref=\"A1:" + Column(Math.Max(0, sh.Header.Count - 1)) + (sh.Rows.Count + 1) + "\"/>");
                sb.Append("<pageMargins left=\"0.4\" right=\"0.4\" top=\"0.5\" bottom=\"0.5\" header=\"0.3\" footer=\"0.3\"/><pageSetup orientation=\"landscape\" paperSize=\"9\" fitToWidth=\"1\" fitToHeight=\"0\"/></worksheet>");
                sheetXml.Add(sb.ToString());
            }

            using (var fs = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                void Put(string name, string text)
                {
                    var e = zip.CreateEntry(name);
                    using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(text);
                }
                Put("[Content_Types].xml", X + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                    + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                    + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"
                    + "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>"
                    + string.Concat(sheets.Select((s, i) => "<Override PartName=\"/xl/worksheets/sheet" + (i + 1) + ".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"))
                    + "</Types>");
                Put("_rels/.rels", X + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                var taken = new List<string>();
                Put("xl/workbook.xml", X + "<workbook xmlns=\"" + M + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>"
                    + string.Concat(sheets.Select((s, i) => "<sheet name=\"" + E(SafeName(s.Name, taken)) + "\" sheetId=\"" + (i + 1) + "\" r:id=\"rId" + (i + 1) + "\"/>")) + "</sheets>"
                    + "<definedNames>" + string.Concat(sheets.Select((s, i) => s.Rows.Count == 0 ? "" : "<definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"" + i + "\" hidden=\"1\">'"
                        + E(taken[i].Replace("'", "''")) + "'!$A$1:$" + Column(Math.Max(0, s.Header.Count - 1)) + "$" + (s.Rows.Count + 1) + "</definedName>")) + "</definedNames></workbook>");
                Put("xl/_rels/workbook.xml.rels", X + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                    + string.Concat(sheets.Select((s, i) => "<Relationship Id=\"rId" + (i + 1) + "\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet" + (i + 1) + ".xml\"/>"))
                    + "<Relationship Id=\"rId" + (sheets.Count + 1) + "\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
                var st = new StringBuilder(X + "<styleSheet xmlns=\"" + M + "\"><fonts count=\"2\"><font><sz val=\"10\"/><name val=\"" + fontName + "\"/></font><font><b/><sz val=\"10\"/><name val=\"" + fontName + "\"/></font></fonts>");
                st.Append("<fills count=\"" + fills.Count + "\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>");
                foreach (var f in fills.Skip(2)) st.Append("<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF" + f + "\"/><bgColor indexed=\"64\"/></patternFill></fill>");
                st.Append("</fills><borders count=\"2\"><border/><border><left style=\"thin\"><color rgb=\"FF999999\"/></left><right style=\"thin\"><color rgb=\"FF999999\"/></right>"
                    + "<top style=\"thin\"><color rgb=\"FF999999\"/></top><bottom style=\"thin\"><color rgb=\"FF999999\"/></bottom><diagonal/></border></borders>"
                    + "<cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"" + xfs.Count + "\">");
                foreach (var x in xfs)
                    st.Append("<xf fontId=\"" + (x.bold ? 1 : 0) + "\" fillId=\"" + x.fill + "\" borderId=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf>");
                st.Append("</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");
                Put("xl/styles.xml", st.ToString());
                for (var i = 0; i < sheetXml.Count; i++) Put("xl/worksheets/sheet" + (i + 1) + ".xml", sheetXml[i]);
            }
        }

        static string E(string s) => SecurityElement.Escape(s ?? "") ?? "";

        static string Column(int j)
        {
            var s = "";
            j++;
            while (j > 0) { var m = (j - 1) % 26; s = (char)('A' + m) + s; j = (j - m) / 26; }
            return s;
        }
    }
}
