using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Localization;

namespace DWSIM.Reports
{
    /// <summary>A number format that the report window offers, with the text that the list shows for it.</summary>
    public sealed class ReportNumberFormat
    {
        /// <summary>The .NET format. It is empty for the format of the simulation.</summary>
        public string Format = "";
        public string Label = "";

        public override string ToString() => Label;
    }

    /// <summary>The number formats that the report window offers, each one with an example.</summary>
    public static class ReportNumberFormats
    {
        /// <summary>The value that the examples of the numbers show.</summary>
        public const double NumberSample = 1234.56789;

        /// <summary>The value that the examples of the fractions show.</summary>
        public const double FractionSample = 0.0123456789;

        // in the language of the interface: the table is built the first time a list is asked for, after the host has set it
        static readonly (string Format, string Style)[] Styles =
        {
            ("N0", L10n.T("Fixed, 0 decimals")),
            ("N1", L10n.T("Fixed, 1 decimal")),
            ("N2", L10n.T("Fixed, 2 decimals")),
            ("N3", L10n.T("Fixed, 3 decimals")),
            ("N4", L10n.T("Fixed, 4 decimals")),
            ("N6", L10n.T("Fixed, 6 decimals")),
            ("N8", L10n.T("Fixed, 8 decimals")),
            ("G4", L10n.T("4 significant digits")),
            ("G6", L10n.T("6 significant digits")),
            ("G8", L10n.T("8 significant digits")),
            ("0.####", L10n.T("Up to 4 decimals")),
            ("0.######", L10n.T("Up to 6 decimals")),
            ("E2", L10n.T("Scientific, 2 decimals")),
            ("E4", L10n.T("Scientific, 4 decimals")),
        };

        /// <summary>
        /// The formats of the list. The first one is the format of the simulation. If the report has
        /// a format that the list does not have, it is added at the end, so that the report keeps it.
        /// </summary>
        public static List<ReportNumberFormat> List(string simulationFormat, string current, double sample, CultureInfo culture = null)
        {
            culture = culture ?? CultureInfo.CurrentCulture;
            if (string.IsNullOrEmpty(simulationFormat)) simulationFormat = "N4";
            var list = new List<ReportNumberFormat>
            {
                new ReportNumberFormat { Format = "", Label = L10n.T("Same as the simulation ({0}): {1}", simulationFormat, Example(simulationFormat, sample, culture)) }
            };
            foreach (var s in Styles)
                list.Add(new ReportNumberFormat { Format = s.Format, Label = L10n.T("{0} ({1}): {2}", s.Style, s.Format, Example(s.Format, sample, culture)) });
            current = (current ?? "").Trim();
            if (current.Length > 0 && !list.Any(f => f.Format == current))
                list.Add(new ReportNumberFormat { Format = current, Label = L10n.T("Custom ({0}): {1}", current, Example(current, sample, culture)) });
            return list;
        }

        /// <summary>The position of a format in the list. An empty format is the first one.</summary>
        public static int IndexOf(IList<ReportNumberFormat> list, string format)
        {
            format = (format ?? "").Trim();
            for (var i = 0; i < list.Count; i++)
                if (list[i].Format == format) return i;
            return 0;
        }

        public static string Example(string format, double sample, CultureInfo culture = null)
        {
            try { return sample.ToString(format, culture ?? CultureInfo.CurrentCulture); }
            catch (FormatException) { return "not a valid format"; }
        }
    }
}
