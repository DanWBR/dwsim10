using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace DWSIM.Reports
{
    /// <summary>
    /// Writes a <see cref="ReportDocument"/> as a single HTML page that carries its own style sheet
    /// and its pictures, so that the file opens anywhere without other files next to it. A wide
    /// table stays whole and scrolls sideways.
    /// </summary>
    public static class HtmlWriter
    {
        const string Css = "body{font-family:Calibri,'Segoe UI',Arial,Helvetica,sans-serif;font-size:11pt;color:#000;margin:0;background:#f3f5f7}"
            + "main{max-width:1100px;margin:0 auto;padding:32px 40px;background:#fff}"
            + "h1.title{font-size:24pt;color:#1F3B57;margin:0 0 4px}p.subtitle{font-size:14pt;color:#4A6278;margin:0 0 20px}"
            + "h1{font-size:17pt;color:#1F3B57;margin:28px 0 8px}h2{font-size:14pt;color:#2B5079;margin:22px 0 6px}h3{font-size:12pt;color:#2B5079;margin:16px 0 4px}"
            + "p{margin:0 0 8px;line-height:1.35}div.wide{overflow-x:auto;margin:0 0 14px}"
            + "table{border-collapse:collapse;font-size:9pt}table.fill{width:100%}table.small{font-size:8pt}"
            + "th,td{border:1px solid #999;padding:3px 5px;vertical-align:top;text-align:left}th{background:#DDE3EA}"
            + "td.g{background:#EEF1F5;font-weight:bold}.r{text-align:right}.c{text-align:center}"
            + "figure{margin:0 0 14px;text-align:center}figure img{max-width:100%}figcaption{font-size:9pt;font-style:italic;color:#555}"
            + "header.cover{text-align:center;padding:60px 0 40px;border-bottom:1px solid #BBB;margin-bottom:24px}"
            + "header.cover h1{font-size:28pt;color:#1F3B57;margin:16px 0 6px}header.cover p{font-size:15pt;color:#4A6278}"
            + "header.cover table{margin:28px auto 0;font-size:11pt}header.cover td{border:0;padding:3px 12px}header.cover td.n{font-weight:bold;color:#4A6278}"
            + "nav{margin:0 0 24px}nav a{display:block;color:#1F3B57;text-decoration:none;line-height:1.5}nav a.l2{padding-left:18px;color:#000}"
            + "@media print{body{background:#fff}main{max-width:none;padding:0}div.wide{overflow:visible}}";

        static string StyleSheet(ReportStyle look)
        {
            var normal = new ReportStyle();
            var font = ReportStyle.CleanFont(look.FontFamily);
            return (font.Length == 0 ? Css : Css.Replace("font-family:Calibri,", "font-family:'" + font + "',Calibri,")).Replace(normal.Title, look.Title).Replace(normal.Heading, look.Heading).Replace(normal.Soft, look.Soft)
                .Replace(normal.HeaderFill, look.HeaderFill).Replace(normal.GroupFill, look.GroupFill);
        }

        public static string ToHtml(ReportDocument doc)
        {
            var sb = new StringBuilder("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><meta name=\"generator\" content=\"DWSIM\"><title>"
                + E(doc.Title) + "</title><style>" + StyleSheet(doc.Style) + "</style></head><body><main>\n");
            if (doc.Cover != null)
            {
                var c = doc.Cover;
                sb.Append("<header class=\"cover\">");
                if (c.Logo != null && c.Logo.Length > 0) sb.Append("<img alt=\"\" style=\"max-height:110px\" src=\"" + Data(c.Logo) + "\">");
                sb.Append("<h1>" + Lines(c.Title) + "</h1>");
                if (!string.IsNullOrEmpty(c.Subtitle)) sb.Append("<p>" + Lines(c.Subtitle) + "</p>");
                if (c.Fields.Count > 0)
                    sb.Append("<table>" + string.Concat(c.Fields.Select(f => "<tr><td class=\"n\">" + E(f.Key) + "</td><td>" + Lines(f.Value) + "</td></tr>")) + "</table>");
                sb.Append("</header>\n");
            }
            else
            {
                sb.Append("<h1 class=\"title\">" + Lines(doc.Title) + "</h1>\n");
                if (!string.IsNullOrEmpty(doc.Subtitle)) sb.Append("<p class=\"subtitle\">" + Lines(doc.Subtitle) + "</p>\n");
            }

            if (doc.TableOfContents)
            {
                sb.Append("<nav><h2>" + E(doc.TableOfContentsTitle) + "</h2>");
                var n = 0;
                foreach (var b in doc.Blocks)
                    if (b is Heading h && ++n > 0 && h.Level <= 2)
                        sb.Append("<a class=\"l" + Math.Max(1, h.Level) + "\" href=\"#h" + n + "\">" + E(h.Text) + "</a>");
                sb.Append("</nav>\n");
            }

            var heading = 0;
            foreach (var b in doc.Blocks)
            {
                if (b is Heading h)
                {
                    var level = Math.Max(1, Math.Min(3, h.Level));
                    sb.Append("<h" + level + " id=\"h" + (++heading) + "\">" + Lines(h.Text) + "</h" + level + ">\n");
                }
                else if (b is Paragraph p) sb.Append("<p>" + (p.Italic ? "<i>" : "") + Lines(p.Text) + (p.Italic ? "</i>" : "") + "</p>\n");
                else if (b is Picture pic) Figure(sb, pic.Png, pic.WidthFraction, pic.Caption);
                else if (b is VectorPicture d) Figure(sb, d.ToPng(), d.WidthFraction, d.Caption);
                else if (b is Table t) TableHtml(sb, t);
            }
            sb.Append("</main></body></html>\n");
            return sb.ToString();
        }

        public static void Write(ReportDocument doc, string path)
        {
            File.WriteAllText(path, ToHtml(doc), new UTF8Encoding(false));
        }

        static string E(string s) => WebUtility.HtmlEncode(s ?? "");

        static string Lines(string s) => E((s ?? "").Replace("\r\n", "\n")).Replace("\n", "<br>");

        static string Data(byte[] png) => "data:image/png;base64," + Convert.ToBase64String(png);

        static void Figure(StringBuilder sb, byte[] png, double widthFraction, string caption)
        {
            if (png == null || png.Length == 0) return;
            var width = (int)Math.Round(100 * Math.Max(0.05, Math.Min(1.0, widthFraction)));
            sb.Append("<figure><img alt=\"\" style=\"width:" + width + "%\" src=\"" + Data(png) + "\">");
            if (!string.IsNullOrEmpty(caption)) sb.Append("<figcaption>" + Lines(caption) + "</figcaption>");
            sb.Append("</figure>\n");
        }

        static string Class(CellAlign align) => align == CellAlign.Right ? "r" : align == CellAlign.Center ? "c" : "";

        static void TableHtml(StringBuilder sb, Table t)
        {
            var n = t.Header.Count;
            if (n == 0) return;
            var total = Math.Max(1e-9, t.Widths.Sum());
            sb.Append("<div class=\"wide\"><table class=\"" + (t.FixedWidths ? "" : "fill") + (t.Small ? " small" : "") + "\"><colgroup>");
            for (var i = 0; i < n; i++)
            {
                var w = i < t.Widths.Count ? t.Widths[i] : 0;
                // fixed widths are points; relative ones share the width of the page
                sb.Append(t.FixedWidths ? "<col style=\"min-width:" + (int)Math.Round(w) + "pt\">" : "<col style=\"width:" + (100 * w / total).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%\">");
            }
            sb.Append("</colgroup><thead><tr>");
            for (var i = 0; i < n; i++)
            {
                var cls = Class(i < t.Alignments.Count ? t.Alignments[i] : CellAlign.Left);
                sb.Append("<th" + (cls.Length > 0 ? " class=\"" + cls + "\"" : "") + ">" + Lines(t.Header[i]) + "</th>");
            }
            sb.Append("</tr></thead><tbody>\n");
            foreach (var row in t.Rows)
            {
                sb.Append("<tr>");
                if (Table.IsGroup(row))
                {
                    var g = row[0];
                    sb.Append("<td class=\"g\" colspan=\"" + n + "\"" + (string.IsNullOrEmpty(g.Fill) ? "" : " style=\"background:" + E(g.Fill) + "\"") + ">" + Lines(g.Text) + "</td>");
                }
                else
                {
                    for (var i = 0; i < n; i++)
                    {
                        var c = i < row.Count && row[i] != null ? row[i] : new Cell("");
                        var cls = Class(t.AlignOf(i, c));
                        var style = (string.IsNullOrEmpty(c.Fill) ? "" : "background:" + E(c.Fill) + ";") + (c.Bold ? "font-weight:bold;" : "");
                        sb.Append("<td" + (cls.Length > 0 ? " class=\"" + cls + "\"" : "") + (style.Length > 0 ? " style=\"" + style + "\"" : "") + ">" + Lines(c.Text) + "</td>");
                    }
                }
                sb.Append("</tr>\n");
            }
            sb.Append("</tbody></table></div>\n");
        }
    }
}
