//    The texts of one language, with the fallback to the base language and to English.
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace DWSIM.Localization
{
    /// <summary>
    /// Translates into one language. When the language is pt-BR, the translator looks in the pt-BR
    /// catalog first, then in the pt catalog, and gives back the English text when neither has it,
    /// so that a missing entry never blanks the interface.
    /// </summary>
    public class Translator
    {
        private readonly IList<Catalog> _chain;

        public Translator(string language, IList<Catalog> chain)
        {
            Language = language;
            _chain = chain ?? new List<Catalog>();
        }

        /// <summary>The language code, as the user picked it ("en", "pt-BR", "qps").</summary>
        public string Language { get; private set; }

        /// <summary>True for English, where every text stays as the code writes it.</summary>
        public bool IsSource => _chain.Count == 0;

        /// <summary>The catalogs, from the exact language to the base language.</summary>
        public IList<Catalog> Catalogs => _chain;

        /// <summary>The translation of an English text, or the text itself.</summary>
        public string T(string text)
        {
            string result;
            return TryTranslate(text, out result) ? result : text;
        }

        /// <summary>
        /// Translates a format text and fills in its placeholders. The numbers follow the current
        /// culture of the thread, which the interface language doesn't change.
        /// </summary>
        public string T(string text, params object[] args)
        {
            return Format(T(text), text, args);
        }

        /// <summary>
        /// True when a catalog carries the text. The code that walks the controls of a window uses
        /// it, so that it changes only the texts that it knows.
        /// </summary>
        public bool TryTranslate(string text, out string translation)
        {
            if (!string.IsNullOrEmpty(text))
            {
                foreach (var c in _chain)
                    if (c.TryGet(text, out translation)) return true;
            }
            translation = null;
            return false;
        }

        /// <summary>
        /// True when the text is already a translation that the catalogs give for another text. A
        /// text that the code translated with T, and that is also an English text of the catalogs
        /// (the Portuguese "Data", for "Date"), must not be translated a second time.
        /// </summary>
        public bool IsTranslation(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var c in _chain)
                if (c.IsTranslation(text)) return true;
            return false;
        }

        /// <summary>
        /// The translation of a string that the code reads by its key (the name of an old .resx
        /// entry). When the catalogs don't carry it, the English text comes back, and the key
        /// itself when the caller doesn't have the English text either.
        /// </summary>
        public string Key(string key, string english)
        {
            string result;
            if (!string.IsNullOrEmpty(key))
            {
                foreach (var c in _chain)
                    if (c.TryGetByKey(key, english, out result)) return result;
            }
            return english ?? key;
        }

        /// <summary>The singular or plural form for n, translated.</summary>
        public string N(string singular, string plural, long n)
        {
            string result;
            foreach (var c in _chain)
                if (c.TryGetPlural(singular, n, out result)) return result;
            return n == 1 ? singular : plural;
        }

        /// <summary>The form for n, with its placeholders filled in.</summary>
        public string N(string singular, string plural, long n, params object[] args)
        {
            return Format(N(singular, plural, n), n == 1 ? singular : plural, args);
        }

        private static string Format(string translated, string english, object[] args)
        {
            if (args == null || args.Length == 0) return translated;
            try
            {
                return string.Format(CultureInfo.CurrentCulture, translated, args);
            }
            catch (FormatException)
            {
                // a translation with broken placeholders falls back to the English text
                try { return string.Format(CultureInfo.CurrentCulture, english, args); }
                catch (FormatException) { return english; }
            }
        }
    }
}
