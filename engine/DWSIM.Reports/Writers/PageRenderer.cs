using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace DWSIM.Reports
{
    /// <summary>A laid out page of a report, as a picture that draws into any canvas (the PDF or a preview).</summary>
    public sealed class ReportPage : IDisposable
    {
        public float Width, Height;
        /// <summary>The page number, starting at 1.</summary>
        public int Number;
        public SKPicture Content;

        public void Draw(SKCanvas canvas)
        {
            if (Content != null) canvas.DrawPicture(Content);
        }

        /// <summary>The page as a PNG on white. A scale of 1 gives one pixel per point.</summary>
        public byte[] ToPng(float scale = 2f)
        {
            var info = new SKImageInfo((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(Height * scale));
            using (var surface = SKSurface.Create(info))
            {
                if (surface == null) return null;
                surface.Canvas.Clear(SKColors.White);
                surface.Canvas.Scale(scale);
                Draw(surface.Canvas);
                using (var image = surface.Snapshot())
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        public void Dispose()
        {
            Content?.Dispose();
            Content = null;
        }
    }

    /// <summary>
    /// Lays a <see cref="ReportDocument"/> out into pages with SkiaSharp: the cover, the table of
    /// contents, headings, wrapped paragraphs, tables that break across pages with their header
    /// repeated, wide tables split into parts, pictures, vector drawings, and the header and the
    /// footer of each page. <see cref="PdfWriter"/> and the preview windows draw the same pages.
    /// It runs the same on Windows, Linux and macOS.
    /// </summary>
    public static class PageRenderer
    {
        const float Margin = 40f, Foot = 22f, HeaderHeight = 24f;

        sealed class Slot
        {
            public float W, H;
            public bool Plain;
            public SKPictureRecorder Recorder;
            public SKCanvas Canvas;
            public SKPicture Body;
        }

        sealed class TocEntry
        {
            public string Text;
            public int Level, Page;
        }

        sealed class State : IDisposable
        {
            public ReportDocument Doc;
            public List<Slot> Pages = new List<Slot>();
            public Slot Current;
            public SKCanvas Canvas;
            public float PageW, PageH, Y;
            public bool Landscape, Blank;
            public List<TocEntry> Toc = new List<TocEntry>();
            public SKTypeface Regular, Bold, Italic;

            public float Top => Margin + (Doc.HasHeader ? HeaderHeight : 0f);
            public float TextW => PageW - 2 * Margin;
            public float BodyH => PageH - Top - Margin - Foot;

            public void Dispose()
            {
                Regular?.Dispose();
                Bold?.Dispose();
                Italic?.Dispose();
            }
        }

        /// <summary>The typeface of the report: the wanted family when the system has it, and otherwise the first of the usual ones.</summary>
        internal static SKTypeface Face(SKFontStyle style, string wanted = null)
        {
            var families = new List<string> { "Calibri", "Segoe UI", "Arial", "Helvetica", "DejaVu Sans", "Liberation Sans" };
            if (!string.IsNullOrWhiteSpace(wanted)) families.Insert(0, wanted.Trim());
            foreach (var family in families)
            {
                var t = SKTypeface.FromFamilyName(family, style);
                if (t != null && string.Equals(t.FamilyName, family, StringComparison.OrdinalIgnoreCase)) return t;
                t?.Dispose();
            }
            return SKTypeface.FromFamilyName(null, style) ?? SKTypeface.Default;
        }

        public static List<ReportPage> Render(ReportDocument doc)
        {
            using (var st = new State { Doc = doc, Landscape = doc.Landscape, Regular = Face(SKFontStyle.Normal, doc.Style?.FontFamily), Bold = Face(SKFontStyle.Bold, doc.Style?.FontFamily), Italic = Face(SKFontStyle.Italic, doc.Style?.FontFamily) })
            {
                if (doc.Cover != null)
                {
                    NewPage(st, true);
                    Cover(st, doc.Cover);
                }
                else
                {
                    // the title shares its page with the first section, so the page takes the orientation of that section
                    if (!doc.TableOfContents && doc.Blocks.Count > 0 && doc.Blocks[0] is SectionBreak first) st.Landscape = first.Landscape;
                    NewPage(st);
                    if (!string.IsNullOrEmpty(doc.Title)) Text(st, doc.Title, st.Bold, 22, SKColor.Parse(st.Doc.Style.Title), 6);
                    if (!string.IsNullOrEmpty(doc.Subtitle)) Text(st, doc.Subtitle, st.Regular, 13, SKColor.Parse(st.Doc.Style.Soft), 14);
                }

                // the pages of the table of contents are reserved now and drawn at the end, when
                // the page of each heading is known
                var tocSlots = new List<Slot>();
                var tocStart = 0f;
                const float tocLine = 15f, tocHead = 34f;
                if (doc.TableOfContents)
                {
                    var entries = doc.Blocks.OfType<Heading>().Count(h => h.Level <= 2);
                    if (doc.Cover != null) NewPage(st);
                    tocStart = st.Y;
                    tocSlots.Add(st.Current);
                    var room = (int)Math.Max(1, (st.PageH - Margin - Foot - tocStart - tocHead) / tocLine);
                    var perPage = (int)Math.Max(1, st.BodyH / tocLine);
                    for (var left = entries - room; left > 0; left -= perPage)
                    {
                        Detach(st);
                        NewPage(st);
                        tocSlots.Add(st.Current);
                    }
                    Detach(st);
                    NewPage(st);
                }

                // without a cover and without contents, the first section starts under the title
                var underTitle = doc.Cover == null && !doc.TableOfContents;
                for (var index = 0; index < doc.Blocks.Count; index++)
                {
                    var b = doc.Blocks[index];
                    if (b is Heading h)
                    {
                        var size = h.Level <= 1 ? 16f : h.Level == 2 ? 13f : 11.5f;
                        var need = size * 2 + 60;
                        // a heading stays with the chart that follows it
                        if (index + 1 < doc.Blocks.Count && doc.Blocks[index + 1] is VectorPicture next)
                        {
                            var body = st.PageH - 2 * Margin - Foot;
                            var height = st.TextW * (float)Math.Max(0.05, Math.Min(1.0, next.WidthFraction)) * (float)Math.Max(0.01, next.Aspect);
                            need = Math.Max(need, size * 2 + 24 + Math.Min(height, 0.4f * body));
                        }
                        if (Remaining(st) < need) NewPage(st);
                        if (!st.Blank) st.Y += h.Level <= 1 ? 10 : 6;
                        else if (doc.Cover == null && !doc.TableOfContents) st.Y += h.Level <= 1 ? 10 : 6;
                        if (h.Level <= 2) st.Toc.Add(new TocEntry { Text = h.Text, Level = h.Level, Page = st.Pages.Count });
                        Text(st, h.Text, st.Bold, size, SKColor.Parse(h.Level <= 1 ? st.Doc.Style.Title : st.Doc.Style.Heading), 4);
                    }
                    else if (b is Paragraph p) Text(st, p.Text, p.Italic ? st.Italic : st.Regular, 10, SKColors.Black, 6);
                    else if (b is PageBreak) NewPage(st);
                    else if (b is SectionBreak s)
                    {
                        if (s.Landscape != st.Landscape || (!st.Blank && !underTitle))
                        {
                            st.Landscape = s.Landscape;
                            if (st.Blank) Discard(st);
                            NewPage(st);
                        }
                    }
                    else if (b is Picture pic) Image(st, pic);
                    else if (b is VectorPicture d) DrawingBlock(st, d);
                    else if (b is Table t) TableBlock(st, t);
                    underTitle = false;
                }
                Close(st.Current);

                if (tocSlots.Count > 0) Contents(st, tocSlots, tocStart, tocLine);
                foreach (var slot in tocSlots) Close(slot);

                // the header and the footer go over the body of each page, now that the page count is known
                var pages = new List<ReportPage>();
                for (var i = 0; i < st.Pages.Count; i++)
                {
                    var slot = st.Pages[i];
                    using (var recorder = new SKPictureRecorder())
                    {
                        var canvas = recorder.BeginRecording(new SKRect(0, 0, slot.W, slot.H));
                        if (slot.Body != null) canvas.DrawPicture(slot.Body);
                        if (!slot.Plain) HeaderAndFooter(st, canvas, slot, i + 1, st.Pages.Count);
                        pages.Add(new ReportPage { Width = slot.W, Height = slot.H, Number = i + 1, Content = recorder.EndRecording() });
                    }
                    slot.Body?.Dispose();
                }
                return pages;
            }
        }

        [ThreadStatic] static SKPaint measurer;

        /// <summary>The width of a text in a font (through a paint, which this SkiaSharp measures strings with).</summary>
        internal static float Measure(SKFont font, string text)
        {
            var p = measurer ?? (measurer = new SKPaint());
            p.Typeface = font.Typeface;
            p.TextSize = font.Size;
            return p.MeasureText(text ?? "");
        }

        static float Remaining(State st) => st.PageH - Margin - Foot - st.Y;

        static void NewPage(State st, bool plain = false)
        {
            Close(st.Current);
            PageGeometry.Size(st.Doc.PageSize, st.Landscape, out st.PageW, out st.PageH);
            var slot = new Slot { W = st.PageW, H = st.PageH, Plain = plain, Recorder = new SKPictureRecorder() };
            slot.Canvas = slot.Recorder.BeginRecording(new SKRect(0, 0, slot.W, slot.H));
            st.Pages.Add(slot);
            st.Current = slot;
            st.Canvas = slot.Canvas;
            st.Y = plain ? Margin : st.Top;
            st.Blank = true;
        }

        static void Close(Slot slot)
        {
            if (slot == null || slot.Recorder == null) return;
            slot.Body = slot.Recorder.EndRecording();
            slot.Recorder.Dispose();
            slot.Recorder = null;
            slot.Canvas = null;
        }

        /// <summary>Leaves the current page open, so that it is drawn into later (the table of contents).</summary>
        static void Detach(State st)
        {
            st.Current = null;
            st.Canvas = null;
        }

        /// <summary>Drops the current page, which is still empty.</summary>
        static void Discard(State st)
        {
            var slot = st.Current;
            if (slot == null) return;
            Close(slot);
            slot.Body?.Dispose();
            st.Pages.Remove(slot);
            st.Current = null;
            st.Canvas = null;
        }

        static void HeaderAndFooter(State st, SKCanvas canvas, Slot slot, int page, int total)
        {
            var doc = st.Doc;
            using (var font = new SKFont(st.Regular, 8))
            using (var paint = new SKPaint { Color = SKColor.Parse("#777777"), IsAntialias = true })
            using (var line = new SKPaint { Color = SKColor.Parse("#BBBBBB"), IsStroke = true, StrokeWidth = 0.5f })
            {
                var right = doc.Fill(doc.FooterRight, page, total);
                if (right.Length > 0) canvas.DrawText(right, slot.W - Margin - Measure(font, right), slot.H - Margin + 6, font, paint);
                var left = doc.Fill(doc.FooterLeft, page, total);
                if (left.Length > 0) canvas.DrawText(left, Margin, slot.H - Margin + 6, font, paint);

                if (!doc.HasHeader) return;
                var x = Margin;
                var baseline = Margin + 8;
                if (doc.Logo != null && doc.Logo.Length > 0)
                {
                    using (var img = SKImage.FromEncodedData(doc.Logo))
                    {
                        if (img != null)
                        {
                            const float h = 16f;
                            var w = Math.Min(120f, h * img.Width / img.Height);
                            using (var ip = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
                                canvas.DrawImage(img, new SKRect(x, Margin - 4, x + w, Margin - 4 + h), ip);
                            x += w + 8;
                        }
                    }
                }
                var hl = doc.Fill(doc.HeaderLeft, page, total);
                if (hl.Length > 0) canvas.DrawText(hl, x, baseline, font, paint);
                var hr = doc.Fill(doc.HeaderRight, page, total);
                if (hr.Length > 0) canvas.DrawText(hr, slot.W - Margin - Measure(font, hr), baseline, font, paint);
                canvas.DrawLine(Margin, Margin + 15, slot.W - Margin, Margin + 15, line);
            }
        }

        static void Cover(State st, ReportCover cover)
        {
            st.Blank = false;
            st.Y = st.PageH * 0.18f;
            if (cover.Logo != null && cover.Logo.Length > 0)
            {
                using (var img = SKImage.FromEncodedData(cover.Logo))
                {
                    if (img != null)
                    {
                        var h = 80f;
                        var w = h * img.Width / img.Height;
                        if (w > 240f) { h = h * 240f / w; w = 240f; }
                        var x = (st.PageW - w) / 2;
                        using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
                            st.Canvas.DrawImage(img, new SKRect(x, st.Y, x + w, st.Y + h), paint);
                        st.Y += h + 36;
                    }
                }
            }
            Centered(st, cover.Title, st.Bold, 28, SKColor.Parse(st.Doc.Style.Title), 10);
            Centered(st, cover.Subtitle, st.Regular, 15, SKColor.Parse(st.Doc.Style.Soft), 10);
            if (cover.Fields.Count == 0) return;

            st.Y = Math.Max(st.Y + 30, st.PageH * 0.58f);
            using (var name = new SKFont(st.Bold, 11))
            using (var value = new SKFont(st.Regular, 11))
            using (var grey = new SKPaint { Color = SKColor.Parse(st.Doc.Style.Soft), IsAntialias = true })
            using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            {
                var nameW = Math.Min(st.TextW * 0.35f, cover.Fields.Max(f => Measure(name, f.Key)) + 16);
                var x = Margin + st.TextW * 0.18f;
                var valueW = st.PageW - Margin - x - nameW;
                foreach (var f in cover.Fields)
                {
                    var lines = Wrap(f.Value, value, valueW);
                    if (Remaining(st) < lines.Count * 16f) break;
                    st.Canvas.DrawText(f.Key, x, st.Y + 11, name, grey);
                    foreach (var l in lines)
                    {
                        st.Canvas.DrawText(l, x + nameW, st.Y + 11, value, ink);
                        st.Y += 16;
                    }
                    st.Y += 4;
                }
            }
        }

        static void Centered(State st, string text, SKTypeface face, float size, SKColor color, float after)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (var font = new SKFont(face, size))
            using (var paint = new SKPaint { Color = color, IsAntialias = true })
            {
                foreach (var line in Wrap(text, font, st.TextW))
                {
                    st.Y += size;
                    st.Canvas.DrawText(line, (st.PageW - Measure(font, line)) / 2, st.Y, font, paint);
                    st.Y += size * 0.3f;
                }
                st.Y += after;
            }
        }

        static void Contents(State st, List<Slot> slots, float start, float lineHeight)
        {
            var doc = st.Doc;
            using (var head = new SKFont(st.Bold, 16))
            using (var regular = new SKFont(st.Regular, 10))
            using (var bold = new SKFont(st.Bold, 10))
            using (var title = new SKPaint { Color = SKColor.Parse(st.Doc.Style.Title), IsAntialias = true })
            using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            using (var dots = new SKPaint { Color = SKColor.Parse("#999999"), IsAntialias = true })
            {
                var index = 0;
                var slot = slots[index];
                var canvas = slot.Canvas;
                var y = start + 10 + 16;
                canvas.DrawText(doc.TableOfContentsTitle ?? "", Margin, y, head, title);
                y += 34f - 26f;
                foreach (var e in st.Toc)
                {
                    if (y + lineHeight > slot.H - Margin - Foot)
                    {
                        if (index + 1 >= slots.Count) break;
                        slot = slots[++index];
                        canvas = slot.Canvas;
                        y = st.Top;
                    }
                    y += lineHeight;
                    var font = e.Level <= 1 ? bold : regular;
                    var x = Margin + (e.Level <= 1 ? 0 : 14);
                    var number = e.Page.ToString();
                    var numberW = Measure(regular, number);
                    var room = slot.W - Margin - numberW - 12 - x;
                    var text = e.Text ?? "";
                    if (Measure(font, text) > room)
                    {
                        while (text.Length > 1 && Measure(font, text + "...") > room) text = text.Substring(0, text.Length - 1);
                        text += "...";
                    }
                    canvas.DrawText(text, x, y, font, ink);
                    canvas.DrawText(number, slot.W - Margin - numberW, y, regular, ink);
                    var from = x + Measure(font, text) + 4;
                    var to = slot.W - Margin - numberW - 4;
                    for (var d = from; d < to; d += 4) canvas.DrawText(".", d, y, regular, dots);
                }
            }
        }

        /// <summary>The lines of a text wrapped to a width (line feeds kept, words longer than the width cut).</summary>
        static List<string> Wrap(string text, SKFont font, float width)
        {
            var lines = new List<string>();
            foreach (var para in (text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' '))
                {
                    var w = word;
                    var trial = line.Length == 0 ? w : line + " " + w;
                    if (Measure(font, trial) <= width) { line = trial; continue; }
                    if (line.Length > 0) lines.Add(line);
                    while (Measure(font, w) > width && w.Length > 1)
                    {
                        var n = w.Length - 1;
                        while (n > 1 && Measure(font, w.Substring(0, n)) > width) n--;
                        lines.Add(w.Substring(0, n));
                        w = w.Substring(n);
                    }
                    line = w;
                }
                lines.Add(line);
            }
            return lines;
        }

        static void Text(State st, string text, SKTypeface face, float size, SKColor color, float after)
        {
            using (var font = new SKFont(face, size))
            using (var paint = new SKPaint { Color = color, IsAntialias = true })
            {
                var lh = size * 1.3f;
                foreach (var line in Wrap(text, font, st.TextW))
                {
                    if (Remaining(st) < lh) NewPage(st);
                    st.Blank = false;
                    st.Y += size;
                    st.Canvas.DrawText(line, Margin, st.Y, font, paint);
                    st.Y += lh - size;
                }
                st.Y += after;
            }
        }

        /// <summary>The rectangle of a picture of the given proportions, on this page or at the top of the next one.</summary>
        static SKRect Place(State st, double widthFraction, double aspect, bool caption)
        {
            var w = st.TextW * (float)Math.Max(0.05, Math.Min(1.0, widthFraction));
            var h = w * (float)aspect;
            var maxH = st.PageH - 2 * Margin - Foot - 24 - (st.Top - Margin);
            if (h > maxH) { w = w * maxH / h; h = maxH; }
            var need = caption ? 18f : 4f;
            if (Remaining(st) < h + need)
            {
                var room = Remaining(st) - need;
                if (room >= 0.4f * (st.PageH - 2 * Margin - Foot)) { w = w * room / h; h = room; }
                else NewPage(st);
            }
            st.Blank = false;
            var x = Margin + (st.TextW - w) / 2;
            return new SKRect(x, st.Y, x + w, st.Y + h);
        }

        static void Image(State st, Picture pic)
        {
            using (var img = SKImage.FromEncodedData(pic.Png))
            {
                if (img == null) return;
                var rect = Place(st, pic.WidthFraction, (double)img.Height / img.Width, pic.Caption != null);
                using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
                    st.Canvas.DrawImage(img, rect, paint);
                st.Y += rect.Height + 4;
            }
            if (!string.IsNullOrEmpty(pic.Caption)) Text(st, pic.Caption, st.Italic, 9, SKColor.Parse("#555555"), 8);
        }

        static void DrawingBlock(State st, VectorPicture d)
        {
            if (d.Draw == null) return;
            var rect = Place(st, d.WidthFraction, Math.Max(0.01, d.Aspect), d.Caption != null);
            st.Canvas.Save();
            st.Canvas.Translate(rect.Left, rect.Top);
            st.Canvas.ClipRect(new SKRect(0, 0, rect.Width, rect.Height));
            try { d.Draw(st.Canvas, rect.Width, rect.Height); }
            finally { st.Canvas.Restore(); }
            st.Y += rect.Height + 4;
            if (!string.IsNullOrEmpty(d.Caption)) Text(st, d.Caption, st.Italic, 9, SKColor.Parse("#555555"), 8);
        }

        static void TableBlock(State st, Table table)
        {
            foreach (var t in TableSplitter.Split(table, st.TextW)) TablePart(st, t);
        }

        static void TablePart(State st, Table t)
        {
            if (t.Widths.Count == 0) return;
            var size = t.Small ? 7f : 8f;
            const float pad = 3f;
            var lh = size * 1.25f;
            var total = t.Widths.Sum();
            // relative widths fill the text width; fixed ones are points, shrunk only when they do not fit
            var scale = t.FixedWidths ? Math.Min(1.0, st.TextW / total) : st.TextW / total;
            var widths = t.Widths.Select(w => (float)(w * scale)).ToList();
            var tableW = widths.Sum();
            using (var regular = new SKFont(st.Regular, size))
            using (var bold = new SKFont(st.Bold, size))
            using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            using (var grid = new SKPaint { Color = SKColor.Parse("#999999"), IsStroke = true, StrokeWidth = 0.5f })
            using (var fill = new SKPaint { IsAntialias = false })
            {
                List<List<string>> Lines(IList<Cell> row)
                {
                    if (Table.IsGroup(row)) return new List<List<string>> { Wrap(row[0].Text, bold, tableW - 2 * pad) };
                    return widths.Select((w, i) =>
                    {
                        var c = i < row.Count && row[i] != null ? row[i] : new Cell("");
                        return Wrap(c.Text, c.Bold ? bold : regular, w - 2 * pad);
                    }).ToList();
                }

                void DrawCell(Cell c, SKRect rect, List<string> lines, SKFont font, CellAlign align)
                {
                    if (!string.IsNullOrEmpty(c.Fill))
                    {
                        fill.Color = SKColor.Parse(c.Fill);
                        st.Canvas.DrawRect(rect, fill);
                    }
                    st.Canvas.DrawRect(rect, grid);
                    var y = rect.Top + pad + size;
                    foreach (var line in lines)
                    {
                        var x = rect.Left + pad;
                        if (align == CellAlign.Right) x = rect.Right - pad - Measure(font, line);
                        else if (align == CellAlign.Center) x = rect.Left + (rect.Width - Measure(font, line)) / 2;
                        st.Canvas.DrawText(line, x, y, font, ink);
                        y += lh;
                    }
                }

                void DrawRow(IList<Cell> row, List<List<string>> lines, float height, bool header)
                {
                    st.Blank = false;
                    if (Table.IsGroup(row))
                    {
                        var g = row[0];
                        DrawCell(new Cell(g.Text, g.Fill ?? st.Doc.Style.GroupFill, true), new SKRect(Margin, st.Y, Margin + tableW, st.Y + height), lines[0], bold, g.Align ?? CellAlign.Left);
                        st.Y += height;
                        return;
                    }
                    var x = Margin;
                    for (var i = 0; i < widths.Count; i++)
                    {
                        var c = i < row.Count && row[i] != null ? row[i] : new Cell("");
                        var align = header ? (i < t.Alignments.Count ? t.Alignments[i] : CellAlign.Left) : t.AlignOf(i, c);
                        DrawCell(c, new SKRect(x, st.Y, x + widths[i], st.Y + height), lines[i], c.Bold ? bold : regular, align);
                        x += widths[i];
                    }
                    st.Y += height;
                }

                var head = t.Header.Select(h => new Cell(h, st.Doc.Style.HeaderFill, true)).ToList();
                var headLines = Lines(head);
                var headH = headLines.Max(l => l.Count) * lh + 2 * pad;
                if (Remaining(st) < headH + 3 * lh) NewPage(st);
                DrawRow(head, headLines, headH, true);
                foreach (var row in t.Rows)
                {
                    var lines = Lines(row);
                    var h = lines.Max(l => Math.Max(1, l.Count)) * lh + 2 * pad;
                    var room = st.BodyH - headH;
                    if (h > room)
                    {
                        // a row taller than a page keeps the lines that fit
                        var keep = (int)((room - 2 * pad) / lh);
                        lines = lines.Select(l => l.Take(keep).ToList()).ToList();
                        h = room;
                    }
                    if (Remaining(st) < h)
                    {
                        NewPage(st);
                        DrawRow(head, headLines, headH, true);
                    }
                    DrawRow(row, lines, h, false);
                }
                st.Y += 10;
            }
        }
    }
}
