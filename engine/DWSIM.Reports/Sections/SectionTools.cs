using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DWSIM.Interfaces;
using DWSIM.Localization;
using DWSIM.Interfaces.Enums.GraphicObjects;

namespace DWSIM.Reports.Sections
{
    /// <summary>What the basic sections share: the objects of a flowsheet in report order and the cells of their values.</summary>
    public static class SectionTools
    {
        /// <summary>Compares names the way people read them: S-2 comes before S-10.</summary>
        public static readonly IComparer<string> NaturalOrder = new NaturalComparer();

        sealed class NaturalComparer : IComparer<string>
        {
            public int Compare(string a, string b)
            {
                a = a ?? ""; b = b ?? "";
                int i = 0, j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                    {
                        int si = i, sj = j;
                        while (i < a.Length && char.IsDigit(a[i])) i++;
                        while (j < b.Length && char.IsDigit(b[j])) j++;
                        var na = a.Substring(si, i - si).TrimStart('0');
                        var nb = b.Substring(sj, j - sj).TrimStart('0');
                        if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                        var c = string.CompareOrdinal(na, nb);
                        if (c != 0) return c;
                    }
                    else
                    {
                        var c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                        if (c != 0) return c;
                        i++; j++;
                    }
                }
                return (a.Length - i).CompareTo(b.Length - j);
            }
        }

        public static string Tag(ISimulationObject obj)
        {
            var tag = obj?.GraphicObject?.Tag;
            return string.IsNullOrEmpty(tag) ? obj?.Name ?? "" : tag;
        }

        public static ObjectType TypeOf(ISimulationObject obj) => obj?.GraphicObject != null ? obj.GraphicObject.ObjectType : ObjectType.Nenhum;

        /// <summary>
        /// The objects of a section: the ones the entry names (by tag or by name) in that order, or
        /// every object the filter accepts, in the natural order of the tags.
        /// </summary>
        public static List<ISimulationObject> Objects(ReportContext context, ReportSectionEntry entry, Func<ISimulationObject, bool> filter)
        {
            var all = context.Flowsheet.SimulationObjects.Values.Where(o => o != null && o.GraphicObject != null && filter(o)).ToList();
            if (entry.Objects == null || entry.Objects.Count == 0) return all.OrderBy(Tag, NaturalOrder).ToList();
            var chosen = new List<ISimulationObject>();
            foreach (var name in entry.Objects)
            {
                var obj = all.FirstOrDefault(o => string.Equals(Tag(o), name, StringComparison.OrdinalIgnoreCase))
                    ?? all.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
                if (obj == null) context.Warnings.Add(L10n.T("The object '{0}' was not found in the flowsheet.", name));
                else if (!chosen.Contains(obj)) chosen.Add(obj);
            }
            return chosen;
        }

        /// <summary>The value of a property as the object returns it, or null when the object fails to give it.</summary>
        public static object Value(ISimulationObject obj, string property, IUnitsOfMeasure units)
        {
            try { return obj.GetPropertyValue(property, units); }
            catch { return null; }
        }

        public static string Unit(ISimulationObject obj, string property, IUnitsOfMeasure units)
        {
            try { return obj.GetPropertyUnit(property, units) ?? ""; }
            catch { return ""; }
        }

        public static bool IsNumber(object value, out double number)
        {
            number = double.NaN;
            if (value == null || value is bool || value is string || value is Enum) return false;
            if (!(value is IConvertible)) return false;
            try { number = Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return false; }
            return true;
        }

        /// <summary>The cell of a property value: a number in the format of the report, or the text of anything else.</summary>
        public static Cell ValueCell(ReportContext context, object value, bool fraction = false)
        {
            if (value == null) return new Cell("");
            if (IsNumber(value, out var number))
            {
                if (double.IsNaN(number) || double.IsInfinity(number)) return new Cell("");
                return Cell.Num(number, fraction ? context.FormatFraction(number) : context.Format(number));
            }
            if (value is bool flag) return new Cell(flag ? ReportL10n.T("Yes") : ReportL10n.T("No")) { Align = CellAlign.Right };
            if (value is string text) return new Cell(text) { Align = CellAlign.Right };
            if (value is System.Collections.IEnumerable list)
            {
                var items = list.Cast<object>().Take(12).Select(v => IsNumber(v, out var n) ? context.Format(n) : Convert.ToString(v, context.Culture));
                return new Cell(string.Join("; ", items)) { Align = CellAlign.Right };
            }
            return new Cell(Convert.ToString(value, context.Culture)) { Align = CellAlign.Right };
        }

        static readonly Regex Suffix = new Regex(@"\s*\([^()]*\)\s*$", RegexOptions.Compiled);

        /// <summary>A property name without the phase it ends with ("Density (Vapor)"), for rows under a title that names the phase.</summary>
        public static string WithoutSuffix(string name)
        {
            var s = Suffix.Replace(name ?? "", "");
            return s.Length > 0 ? s : name ?? "";
        }

        /// <summary>
        /// A table with the objects in columns: the names, the units and one column per object. It is
        /// split into parts when the objects do not fit the page.
        /// </summary>
        public static Table ColumnTable(string first, IEnumerable<string> tags, double nameWidth = 150, double unitWidth = 58, double valueWidth = 66)
        {
            var t = new Table { FixedWidths = true, RepeatColumns = 2, Small = true };
            t.Column(first, nameWidth).Column(ReportL10n.T("Unit"), unitWidth);
            foreach (var tag in tags) t.Column(tag, valueWidth, CellAlign.Right);
            return t;
        }

        /// <summary>Adds a row of values when at least one of them is not empty.</summary>
        public static bool AddRow(Table table, string name, string unit, IList<Cell> values)
        {
            if (values.All(v => v == null || string.IsNullOrEmpty(v.Text))) return false;
            var row = new List<Cell> { name ?? "", unit ?? "" };
            row.AddRange(values.Select(v => v ?? new Cell("")));
            table.Rows.Add(row);
            return true;
        }
    }
}
