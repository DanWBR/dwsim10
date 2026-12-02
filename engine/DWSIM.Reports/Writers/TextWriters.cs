using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DWSIM.Reports
{
    /// <summary>Writes the tables of a document as comma separated values, one table after the other under its heading.</summary>
    public static class CsvWriter
    {
        static string Field(string text)
        {
            text = text ?? "";
            return text.IndexOfAny(new[] { ',', '"', '\n', '\r', ';' }) >= 0 ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
        }

        public static string Text(ReportDocument doc)
        {
            var sb = new StringBuilder();
            foreach (var sheet in XlsxWriter.Sheets(doc))
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(Field(sheet.Name));
                sb.AppendLine(string.Join(",", sheet.Header.Select(Field)));
                foreach (var row in sheet.Rows)
                    sb.AppendLine(string.Join(",", row.Select(c => c == null ? "" : c.Number.HasValue ? c.Number.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : Field(c.Text))));
            }
            return sb.ToString();
        }

        public static void Write(ReportDocument doc, string path) => File.WriteAllText(path, Text(doc), new UTF8Encoding(true));
    }

    /// <summary>Writes a document as plain text, with the tables in aligned columns.</summary>
    public static class TextWriter
    {
        public static string Text(ReportDocument doc)
        {
            var sb = new StringBuilder();
            sb.AppendLine(doc.Title ?? "");
            if (!string.IsNullOrEmpty(doc.Subtitle)) sb.AppendLine(doc.Subtitle);
            if (doc.Cover != null)
                foreach (var f in doc.Cover.Fields) sb.AppendLine(f.Key + ": " + f.Value);
            foreach (var b in doc.Blocks)
            {
                if (b is Heading h)
                {
                    sb.AppendLine();
                    sb.AppendLine(h.Text);
                    sb.AppendLine(new string(h.Level <= 1 ? '=' : '-', Math.Max(3, (h.Text ?? "").Length)));
                }
                else if (b is Paragraph p) sb.AppendLine(p.Text);
                else if (b is Table t) Table(sb, t);
                else if (b is VectorPicture v && v.Data != null)
                {
                    if (!string.IsNullOrEmpty(v.DataName)) sb.AppendLine(v.DataName);
                    Table(sb, v.Data);
                }
                else if (b is VectorPicture || b is Picture) sb.AppendLine("[picture]");
            }
            return sb.ToString();
        }

        static void Table(StringBuilder sb, Table t)
        {
            var rows = new List<List<string>> { t.Header.ToList() };
            rows.AddRange(t.Rows.Select(r => r.Select(c => (c?.Text ?? "").Replace("\r", "").Replace("\n", " ")).ToList()));
            var n = rows.Max(r => r.Count);
            var widths = new int[n];
            foreach (var r in rows.Where(r => r.Count > 1 || n == 1))
                for (var i = 0; i < r.Count; i++) widths[i] = Math.Max(widths[i], r[i].Length);
            sb.AppendLine();
            for (var k = 0; k < rows.Count; k++)
            {
                var r = rows[k];
                // a group title spans the table, so it is written alone
                if (k > 0 && DWSIM.Reports.Table.IsGroup(t.Rows[k - 1])) { sb.AppendLine("[" + r[0] + "]"); continue; }
                var line = new StringBuilder();
                for (var i = 0; i < r.Count; i++)
                {
                    var right = k > 0 && i < t.Rows[k - 1].Count && t.AlignOf(i, t.Rows[k - 1][i]) == CellAlign.Right;
                    line.Append(right ? r[i].PadLeft(widths[i]) : r[i].PadRight(widths[i]));
                    if (i < r.Count - 1) line.Append("  ");
                }
                sb.AppendLine(line.ToString().TrimEnd());
                if (k == 0) sb.AppendLine(string.Join("  ", widths.Select(w => new string('-', Math.Max(1, w)))));
            }
        }

        public static void Write(ReportDocument doc, string path) => File.WriteAllText(path, Text(doc), new UTF8Encoding(true));
    }
}
