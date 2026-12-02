using System;
using System.Collections.Generic;
using System.Linq;

namespace DWSIM.Reports
{
    /// <summary>
    /// Splits a table with fixed column widths into parts that fit a text width. Each part repeats
    /// the leading columns of the table (the property names of a stream table).
    /// </summary>
    public static class TableSplitter
    {
        public static List<Table> Split(Table t, double textWidth)
        {
            var whole = new List<Table> { t };
            var n = Math.Min(t.Header.Count, t.Widths.Count);
            if (!t.FixedWidths || n < 2 || t.Widths.Take(n).Sum() <= textWidth + 0.5) return whole;

            var lead = Math.Max(0, Math.Min(n - 1, t.RepeatColumns));
            var leadWidth = t.Widths.Take(lead).Sum();
            var parts = new List<Table>();
            var i = lead;
            while (i < n)
            {
                var columns = Enumerable.Range(0, lead).ToList();
                var width = leadWidth;
                var taken = 0;
                while (i < n && (taken == 0 || width + t.Widths[i] <= textWidth + 0.5))
                {
                    columns.Add(i);
                    width += t.Widths[i];
                    taken++;
                    i++;
                }
                parts.Add(Slice(t, columns));
            }
            return parts;
        }

        static Table Slice(Table t, List<int> columns)
        {
            var part = new Table { Small = t.Small, FixedWidths = t.FixedWidths, RepeatColumns = t.RepeatColumns };
            foreach (var c in columns)
            {
                part.Header.Add(t.Header[c]);
                part.Widths.Add(t.Widths[c]);
                part.Alignments.Add(c < t.Alignments.Count ? t.Alignments[c] : CellAlign.Left);
            }
            foreach (var row in t.Rows)
            {
                if (Table.IsGroup(row)) { part.Rows.Add(row); continue; }
                part.Rows.Add(columns.Select(c => c < row.Count && row[c] != null ? row[c] : new Cell("")).ToList());
            }
            return part;
        }
    }
}
