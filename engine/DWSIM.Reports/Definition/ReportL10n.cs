using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Localization;

namespace DWSIM.Reports
{
    /// <summary>
    /// The texts of a report, in the language of the report. A report has its own language
    /// (<see cref="ReportDefinition.Language"/>), so that a user can write a report in English for a
    /// client while the interface is in Portuguese. The generator opens a scope with
    /// <see cref="Use"/> while it builds and writes a document, and the sections and writers pass
    /// their texts through <see cref="T(string)"/>. Outside a scope the texts follow the interface.
    /// The texts that the report window shows (the warnings, the options of a section) go through
    /// <see cref="L10n.T(string)"/> instead.
    /// </summary>
    public static class ReportL10n
    {
        [ThreadStatic] private static Translator _current;

        /// <summary>The translator of the report being built, or the one of the interface outside a report.</summary>
        public static Translator Current => _current ?? L10n.Current;

        /// <summary>The language of the report being built ("en", "pt-BR").</summary>
        public static string Language => Current.Language;

        /// <summary>
        /// The language a report has when its definition doesn't set one: the language of the
        /// interface, except the pseudo-language, which only marks the interface texts.
        /// </summary>
        public static string DefaultLanguage => L10n.Language == L10n.PseudoLanguage ? L10n.SourceLanguage : L10n.Language;

        /// <summary>
        /// Makes the texts of this thread follow <paramref name="language"/> until the returned scope
        /// is disposed. An empty language means the language of the interface.
        /// </summary>
        public static IDisposable Use(string language)
        {
            var previous = _current;
            _current = string.IsNullOrEmpty(language) ? L10n.Current : L10n.For(language);
            return new Scope(previous);
        }

        /// <summary>
        /// The languages that a report may have: English, the languages that have catalogs, and
        /// <paramref name="current"/> when the list doesn't have it, so that a report keeps a
        /// language this computer doesn't have. The pseudo-language stays out.
        /// </summary>
        public static List<ReportLanguage> Languages(string current)
        {
            var codes = new List<string> { L10n.SourceLanguage };
            foreach (var code in L10n.AvailableLanguages())
                if (!codes.Contains(code, StringComparer.OrdinalIgnoreCase) && code != L10n.PseudoLanguage) codes.Add(code);
            if (!string.IsNullOrEmpty(current) && !codes.Contains(current, StringComparer.OrdinalIgnoreCase)) codes.Add(current);
            return codes.Select(c => new ReportLanguage(c)).ToList();
        }

        /// <summary>The position of a language in a list of <see cref="Languages"/>; an empty language is the one of the interface.</summary>
        public static int IndexOf(IList<ReportLanguage> list, string language)
        {
            if (string.IsNullOrEmpty(language)) language = DefaultLanguage;
            for (var i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Code, language, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        public static string T(string text) => Current.T(text);

        public static string T(string text, params object[] args) => Current.T(text, args);

        public static string N(string singular, string plural, long n) => Current.N(singular, plural, n);

        public static string N(string singular, string plural, long n, params object[] args) => Current.N(singular, plural, n, args);

        /// <summary>A language of the list of the report windows: its code and its name in that language.</summary>
        public sealed class ReportLanguage
        {
            public ReportLanguage(string code)
            {
                Code = code;
                Name = NativeName(code);
            }

            public string Code { get; }
            public string Name { get; }

            public override string ToString() => Name;

            /// <summary>"Português (Brasil)", "English"; the code when .NET doesn't know the language.</summary>
            static string NativeName(string code)
            {
                try
                {
                    var culture = CultureInfo.GetCultureInfo(code);
                    var name = culture.NativeName;
                    return string.IsNullOrEmpty(name) ? code : char.ToUpper(name[0], culture) + name.Substring(1);
                }
                catch (CultureNotFoundException) { return code; }
            }
        }

        private sealed class Scope : IDisposable
        {
            private readonly Translator _previous;
            private bool _disposed;

            public Scope(Translator previous) { _previous = previous; }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _current = _previous;
            }
        }
    }
}
