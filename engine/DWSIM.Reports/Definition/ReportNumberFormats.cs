using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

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

        static readonly (string Format, string Style)[] Styles =
        {
            ("N0", "Fixed, 0 decimals"),
            ("N1", "Fixed, 1 decimal"),
            ("N2", "Fixed, 2 decimals"),
            ("N3", "Fixed, 3 decimals"),
            ("N4", "Fixed, 4 decimals"),
            ("N6", "Fixed, 6 decimals"),
            ("N8", "Fixed, 8 decimals"),
            ("G4", "4 significant digits"),
            ("G6", "6 significant digits"),
            ("G8", "8 significant digits"),
            ("0.####", "Up to 4 decimals"),
            ("0.######", "Up to 6 decimals"),
            ("E2", "Scientific, 2 decimals"),
            ("E4", "Scientific, 4 decimals"),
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
                new ReportNumberFormat { Format = "", Label = "Same as the simulation (" + simulationFormat + "): " + Example(simulationFormat, sample, culture) }
            };
            foreach (var s in Styles)
                list.Add(new ReportNumberFormat { Format = s.Format, Label = s.Style + " (" + s.Format + "): " + Example(s.Format, sample, culture) });
            current = (current ?? "").Trim();
            if (current.Length > 0 && !list.Any(f => f.Format == current))
                list.Add(new ReportNumberFormat { Format = current, Label = "Custom (" + current + "): " + Example(current, sample, culture) });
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
