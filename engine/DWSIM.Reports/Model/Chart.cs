using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SkiaSharp;

namespace DWSIM.Reports
{
    public enum ChartKind
    {
        /// <summary>Lines through the points of each series, with numbers on both axes.</summary>
        Line,
        /// <summary>Bars side by side for each category, with the categories on the horizontal axis.</summary>
        Bar
    }

    /// <summary>A series of a chart: the points of a line, or one bar per category.</summary>
    public sealed class ChartSeries
    {
        public string Name = "";
        /// <summary>The horizontal values of a line. A bar chart does not use them.</summary>
        public List<double> X = new List<double>();
        public List<double> Y = new List<double>();
        public bool Markers;

        public ChartSeries() { }

        public ChartSeries(string name, IEnumerable<double> x, IEnumerable<double> y)
        {
            Name = name ?? "";
            if (x != null) X.AddRange(x);
            if (y != null) Y.AddRange(y);
        }
    }

    /// <summary>
    /// A chart of a report. It draws itself into any canvas, so it is vectorial in the PDF, and it
    /// gives its numbers as a table for the formats that carry data.
    /// </summary>
    public sealed class Chart
    {
        public ChartKind Kind = ChartKind.Line;
        public string Title = "";
        public string XTitle = "";
        public string YTitle = "";
        public List<ChartSeries> Series = new List<ChartSeries>();
        /// <summary>The names under the bars of a bar chart.</summary>
        public List<string> Categories = new List<string>();
        /// <summary>When true, the vertical axis grows downwards, which is how the stages of a column are read.</summary>
        public bool ReverseY;
        /// <summary>When true, the vertical axis shows whole numbers only (stages, points).</summary>
        public bool IntegerY;
        public string NumberFormat = "G5";
        public CultureInfo Culture = CultureInfo.CurrentCulture;

        static readonly SKColor[] Palette =
        {
            SKColor.Parse("#2E6DA4"), SKColor.Parse("#E08A1E"), SKColor.Parse("#3A9A5C"), SKColor.Parse("#C8463D"),
            SKColor.Parse("#7B5EA7"), SKColor.Parse("#2A9D9D"), SKColor.Parse("#8C6D31"), SKColor.Parse("#6B7280")
        };

        static readonly SKColor Ink = SKColor.Parse("#1F2D3D"), Soft = SKColor.Parse("#5B6672"), Grid = SKColor.Parse("#E3E7EC"), Frame = SKColor.Parse("#9AA4AF");

        public Chart Add(string name, IEnumerable<double> x, IEnumerable<double> y, bool markers = false)
        {
            Series.Add(new ChartSeries(name, x, y) { Markers = markers });
            return this;
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        /// <summary>The points of a series that are numbers.</summary>
        static List<(double x, double y)> Points(ChartSeries s)
        {
            var list = new List<(double, double)>();
            for (var i = 0; i < Math.Min(s.X.Count, s.Y.Count); i++)
                if (Finite(s.X[i]) && Finite(s.Y[i])) list.Add((s.X[i], s.Y[i]));
            return list;
        }

        /// <summary>Whether the chart has anything to draw.</summary>
        public bool HasData => Kind == ChartKind.Bar ? Series.Any(s => s.Y.Any(Finite)) : Series.Any(s => Points(s).Count > 0);

        /// <summary>Round steps for an axis that covers the given range with about the given number of divisions.</summary>
        public static List<double> Ticks(ref double min, ref double max, int divisions, bool whole = false)
        {
            if (!Finite(min) || !Finite(max)) { min = 0; max = 1; }
            if (max < min) { var t = min; min = max; max = t; }
            if (max - min < 1e-12 * Math.Max(1.0, Math.Abs(max)))
            {
                var pad = Math.Abs(max) > 1e-12 ? Math.Abs(max) * 0.1 : 1.0;
                min -= pad; max += pad;
            }
            var raw = (max - min) / Math.Max(1, divisions);
            var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            var fraction = raw / magnitude;
            var step = (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10) * magnitude;
            if (whole) step = Math.Max(1, Math.Ceiling(step));
            min = Math.Floor(min / step + 1e-9) * step;
            max = Math.Ceiling(max / step - 1e-9) * step;
            var ticks = new List<double>();
            for (var v = min; v <= max + step * 1e-6; v += step) ticks.Add(Math.Abs(v) < step * 1e-9 ? 0 : v);
            return ticks;
        }

        string Label(double v) => v.ToString(NumberFormat, Culture);

        /// <summary>The font family of the texts. When it is empty, the chart takes the font of the report.</summary>
        public string FontFamily = "";

        /// <summary>Draws the chart into a rectangle of the given size at the origin of the canvas.</summary>
        public void Draw(SKCanvas canvas, float width, float height)
        {
            using (var face = PageRenderer.Face(SKFontStyle.Normal, FontFamily))
            using (var bold = PageRenderer.Face(SKFontStyle.Bold, FontFamily))
            using (var font = new SKFont(face, 8f))
            using (var titleFont = new SKFont(bold, 10f))
            using (var text = new SKPaint { Color = Soft, IsAntialias = true })
            using (var ink = new SKPaint { Color = Ink, IsAntialias = true })
            using (var grid = new SKPaint { Color = Grid, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f })
            using (var frame = new SKPaint { Color = Frame, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f })
            {
                float top = 6;
                if (!string.IsNullOrEmpty(Title))
                {
                    canvas.DrawText(Title, (width - PageRenderer.Measure(titleFont, Title)) / 2, top + 10, titleFont, ink);
                    top += 20;
                }

                // the ranges of the axes
                double xMin = double.MaxValue, xMax = double.MinValue, yMin = double.MaxValue, yMax = double.MinValue;
                if (Kind == ChartKind.Bar)
                {
                    foreach (var v in Series.SelectMany(s => s.Y).Where(Finite)) { yMin = Math.Min(yMin, v); yMax = Math.Max(yMax, v); }
                    // bars start at zero
                    yMin = Math.Min(yMin, 0); yMax = Math.Max(yMax, 0);
                    xMin = 0; xMax = 1;
                }
                else
                {
                    foreach (var p in Series.SelectMany(Points))
                    {
                        xMin = Math.Min(xMin, p.x); xMax = Math.Max(xMax, p.x);
                        yMin = Math.Min(yMin, p.y); yMax = Math.Max(yMax, p.y);
                    }
                }
                if (xMin > xMax) { xMin = 0; xMax = 1; }
                if (yMin > yMax) { yMin = 0; yMax = 1; }
                var yTicks = Ticks(ref yMin, ref yMax, Math.Max(3, (int)(height / 45)), IntegerY);
                var xTicks = Kind == ChartKind.Bar ? new List<double>() : Ticks(ref xMin, ref xMax, Math.Max(3, (int)(width / 90)));

                // the legend takes rows at the bottom when there is more than one series
                var named = Series.Where(s => !string.IsNullOrEmpty(s.Name)).ToList();
                var legendRows = 0;
                var legendItems = new List<(ChartSeries s, float w)>();
                if (named.Count > 1 || (named.Count == 1 && Kind == ChartKind.Bar && Series.Count > 1))
                {
                    legendItems = named.Select(s => (s, PageRenderer.Measure(font, s.Name) + 26)).ToList();
                    float x = 0;
                    legendRows = 1;
                    foreach (var item in legendItems)
                    {
                        if (x > 0 && x + item.w > width - 20) { legendRows++; x = 0; }
                        x += item.w;
                    }
                }

                var yLabelWidth = yTicks.Max(t => PageRenderer.Measure(font, Label(t)));
                var left = 8 + (string.IsNullOrEmpty(YTitle) ? 0 : 12) + yLabelWidth + 6;
                var right = width - 14;
                var bottom = height - 6 - legendRows * 12 - (string.IsNullOrEmpty(XTitle) ? 0 : 12) - 12;
                if (right - left < 20 || bottom - top < 20) return;
                var plot = new SKRect(left, top, right, bottom);

                float PX(double v) => plot.Left + (float)((v - xMin) / (xMax - xMin)) * plot.Width;
                float PY(double v)
                {
                    var f = (float)((v - yMin) / (yMax - yMin));
                    return ReverseY ? plot.Top + f * plot.Height : plot.Bottom - f * plot.Height;
                }

                foreach (var t in yTicks)
                {
                    var y = PY(t);
                    canvas.DrawLine(plot.Left, y, plot.Right, y, grid);
                    var label = Label(t);
                    canvas.DrawText(label, plot.Left - 5 - PageRenderer.Measure(font, label), y + 3, font, text);
                }
                foreach (var t in xTicks)
                {
                    var x = PX(t);
                    canvas.DrawLine(x, plot.Top, x, plot.Bottom, grid);
                    var label = Label(t);
                    canvas.DrawText(label, x - PageRenderer.Measure(font, label) / 2, plot.Bottom + 11, font, text);
                }
                canvas.DrawRect(plot, frame);

                if (!string.IsNullOrEmpty(XTitle))
                    canvas.DrawText(XTitle, plot.MidX - PageRenderer.Measure(font, XTitle) / 2, plot.Bottom + 23, font, ink);
                if (!string.IsNullOrEmpty(YTitle))
                {
                    canvas.Save();
                    canvas.Translate(12, plot.MidY);
                    canvas.RotateDegrees(-90);
                    canvas.DrawText(YTitle, -PageRenderer.Measure(font, YTitle) / 2, 0, font, ink);
                    canvas.Restore();
                }

                canvas.Save();
                canvas.ClipRect(new SKRect(plot.Left - 1, plot.Top - 1, plot.Right + 1, plot.Bottom + 1));
                if (Kind == ChartKind.Bar) DrawBars(canvas, plot, PY, font, text);
                else DrawLines(canvas, PX, PY);
                canvas.Restore();

                if (Kind == ChartKind.Bar)
                {
                    var n = Math.Max(1, Categories.Count);
                    var slot = plot.Width / n;
                    for (var i = 0; i < Categories.Count; i++)
                    {
                        var label = Shorten(Categories[i] ?? "", font, slot - 4);
                        canvas.DrawText(label, plot.Left + slot * (i + 0.5f) - PageRenderer.Measure(font, label) / 2, plot.Bottom + 11, font, text);
                    }
                }

                if (legendRows > 0)
                {
                    float x = plot.Left, y = height - 6 - (legendRows - 1) * 12;
                    foreach (var item in legendItems)
                    {
                        if (x > plot.Left && x + item.w > width - 10) { x = plot.Left; y += 12; }
                        using (var p = new SKPaint { Color = Palette[Series.IndexOf(item.s) % Palette.Length], IsAntialias = true, StrokeWidth = 2f, Style = SKPaintStyle.StrokeAndFill })
                        {
                            if (Kind == ChartKind.Bar) canvas.DrawRect(x, y - 7, 12, 7, p);
                            else canvas.DrawLine(x, y - 3, x + 14, y - 3, p);
                        }
                        canvas.DrawText(item.s.Name, x + 18, y, font, text);
                        x += item.w;
                    }
                }
            }
        }

        static string Shorten(string text, SKFont font, float width)
        {
            if (PageRenderer.Measure(font, text) <= width || text.Length < 3) return text;
            var s = text;
            while (s.Length > 1 && PageRenderer.Measure(font, s + "...") > width) s = s.Substring(0, s.Length - 1);
            return s + "...";
        }

        void DrawLines(SKCanvas canvas, Func<double, float> px, Func<double, float> py)
        {
            for (var k = 0; k < Series.Count; k++)
            {
                var points = Points(Series[k]);
                if (points.Count == 0) continue;
                var color = Palette[k % Palette.Length];
                using (var stroke = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, StrokeJoin = SKStrokeJoin.Round })
                using (var fill = new SKPaint { Color = color, IsAntialias = true })
                using (var path = new SKPath())
                {
                    path.MoveTo(px(points[0].x), py(points[0].y));
                    for (var i = 1; i < points.Count; i++) path.LineTo(px(points[i].x), py(points[i].y));
                    canvas.DrawPath(path, stroke);
                    if (Series[k].Markers || points.Count == 1)
                        foreach (var p in points) canvas.DrawCircle(px(p.x), py(p.y), 1.8f, fill);
                }
            }
        }

        void DrawBars(SKCanvas canvas, SKRect plot, Func<double, float> py, SKFont font, SKPaint text)
        {
            var n = Math.Max(1, Categories.Count);
            var slot = plot.Width / n;
            var group = slot * 0.72f;
            var bar = group / Math.Max(1, Series.Count);
            var zero = py(0);
            for (var k = 0; k < Series.Count; k++)
            {
                using (var fill = new SKPaint { Color = Palette[k % Palette.Length], IsAntialias = true })
                {
                    for (var i = 0; i < Math.Min(n, Series[k].Y.Count); i++)
                    {
                        var v = Series[k].Y[i];
                        if (!Finite(v)) continue;
                        var x = plot.Left + slot * i + (slot - group) / 2 + bar * k;
                        var y = py(v);
                        canvas.DrawRect(new SKRect(x + 0.5f, Math.Min(y, zero), x + bar - 0.5f, Math.Max(y, zero)), fill);
                    }
                }
            }
        }

        /// <summary>
        /// The numbers of the chart as a table: one row per point with a column per series when the
        /// series share their horizontal values, and one pair of columns per series when they do not.
        /// </summary>
        public Table ToTable()
        {
            var t = new Table { Small = true };
            if (Kind == ChartKind.Bar)
            {
                t.Column(string.IsNullOrEmpty(XTitle) ? ReportL10n.T("Item") : XTitle, 2);
                foreach (var s in Series) t.Column(string.IsNullOrEmpty(s.Name) ? YTitle : s.Name, 1.4, CellAlign.Right);
                for (var i = 0; i < Categories.Count; i++)
                {
                    var row = new List<Cell> { Categories[i] ?? "" };
                    foreach (var s in Series) row.Add(i < s.Y.Count && Finite(s.Y[i]) ? Cell.Num(s.Y[i], Label(s.Y[i])) : new Cell(""));
                    t.Rows.Add(row);
                }
                return t;
            }
            // a profile along the vertical axis (the stages of a column) reads better with that axis in the first column
            if (ReverseY && Series.Count > 0 && Series.All(s => s.Y.SequenceEqual(Series[0].Y)))
            {
                t.Column(string.IsNullOrEmpty(YTitle) ? "Y" : YTitle, 1.4, CellAlign.Right);
                foreach (var s in Series) t.Column(Series.Count == 1 && !string.IsNullOrEmpty(XTitle) ? XTitle : (string.IsNullOrEmpty(s.Name) ? "X" : s.Name), 1.4, CellAlign.Right);
                for (var i = 0; i < Series[0].Y.Count; i++)
                {
                    var row = new List<Cell> { Finite(Series[0].Y[i]) ? Cell.Num(Series[0].Y[i], Label(Series[0].Y[i])) : new Cell("") };
                    foreach (var s in Series) row.Add(i < s.X.Count && Finite(s.X[i]) ? Cell.Num(s.X[i], Label(s.X[i])) : new Cell(""));
                    t.Rows.Add(row);
                }
                return t;
            }
            var shared = Series.Count > 0 && Series.All(s => s.X.SequenceEqual(Series[0].X));
            if (shared)
            {
                t.Column(string.IsNullOrEmpty(XTitle) ? "X" : XTitle, 1.4, CellAlign.Right);
                foreach (var s in Series) t.Column(string.IsNullOrEmpty(s.Name) ? (string.IsNullOrEmpty(YTitle) ? "Y" : YTitle) : s.Name, 1.4, CellAlign.Right);
                for (var i = 0; i < Series[0].X.Count; i++)
                {
                    var row = new List<Cell> { Finite(Series[0].X[i]) ? Cell.Num(Series[0].X[i], Label(Series[0].X[i])) : new Cell("") };
                    foreach (var s in Series) row.Add(i < s.Y.Count && Finite(s.Y[i]) ? Cell.Num(s.Y[i], Label(s.Y[i])) : new Cell(""));
                    t.Rows.Add(row);
                }
                return t;
            }
            foreach (var s in Series)
            {
                t.Column((string.IsNullOrEmpty(s.Name) ? "" : s.Name + ": ") + (string.IsNullOrEmpty(XTitle) ? "X" : XTitle), 1.4, CellAlign.Right);
                t.Column((string.IsNullOrEmpty(s.Name) ? "" : s.Name + ": ") + (string.IsNullOrEmpty(YTitle) ? "Y" : YTitle), 1.4, CellAlign.Right);
            }
            var rows = Series.Count == 0 ? 0 : Series.Max(s => Math.Min(s.X.Count, s.Y.Count));
            for (var i = 0; i < rows; i++)
            {
                var row = new List<Cell>();
                foreach (var s in Series)
                {
                    var has = i < s.X.Count && i < s.Y.Count && Finite(s.X[i]) && Finite(s.Y[i]);
                    row.Add(has ? Cell.Num(s.X[i], Label(s.X[i])) : new Cell(""));
                    row.Add(has ? Cell.Num(s.Y[i], Label(s.Y[i])) : new Cell(""));
                }
                t.Rows.Add(row);
            }
            return t;
        }
    }
}
