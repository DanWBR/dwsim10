//    The translations of one language, read from one or more .po files.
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

namespace DWSIM.Localization
{
    /// <summary>
    /// The translated entries of one language. When two files carry the same entry, the file added
    /// last wins, so that a file in the user's folder can correct the one that DWSIM installs.
    /// Fuzzy and empty entries are left out, as gettext does.
    /// </summary>
    public class Catalog
    {
        private readonly Dictionary<string, PoEntry> _byKey = new Dictionary<string, PoEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, PoEntry> _byContext = new Dictionary<string, PoEntry>(StringComparer.Ordinal);
        private readonly HashSet<string> _translations = new HashSet<string>(StringComparer.Ordinal);

        public Catalog(string language)
        {
            Language = language;
        }

        public string Language { get; private set; }

        public PluralRule Plural { get; private set; } = PluralRule.English;

        /// <summary>The number of translated entries.</summary>
        public int Count => _byKey.Count;

        public void Add(PoFile file)
        {
            var rule = file.GetHeader("Plural-Forms");
            if (rule != null) Plural = PluralRule.FromHeader(rule);
            foreach (var e in file.Entries)
                Add(e);
        }

        public void Add(PoEntry entry)
        {
            if (entry.Obsolete || entry.IsHeader || !entry.IsTranslated) return;
            _byKey[entry.LookupKey] = entry;
            if (entry.Context != null) _byContext[entry.Context] = entry;
            var t = entry.Translation;
            if (!string.IsNullOrEmpty(t) && t != entry.Id) _translations.Add(t);
        }

        /// <summary>True when the text is the translation of another text of this catalog ("Data", for "Date").</summary>
        public bool IsTranslation(string text) => text != null && _translations.Contains(text);

        /// <summary>The translation of an English text (with no context).</summary>
        public bool TryGet(string text, out string translation)
        {
            PoEntry e;
            if (text != null && _byKey.TryGetValue(text, out e))
            {
                translation = e.Translation;
                return true;
            }
            translation = null;
            return false;
        }

        /// <summary>
        /// The translation of a string that the code reads by its key. The entry whose English text
        /// is the given one wins, so that two editions that give one key different texts each find
        /// their own; any entry of the key serves when none has that text.
        /// </summary>
        public bool TryGetByKey(string key, string english, out string translation)
        {
            PoEntry e;
            if (key != null && english != null && _byKey.TryGetValue(PoEntry.MakeKey(key, english), out e))
            {
                translation = e.Translation;
                return true;
            }
            return TryGetByKey(key, out translation);
        }

        /// <summary>The translation of a string that the code reads by its key, whatever its English text.</summary>
        public bool TryGetByKey(string key, out string translation)
        {
            PoEntry e;
            if (key != null && _byContext.TryGetValue(key, out e))
            {
                translation = e.Translation;
                return true;
            }
            translation = null;
            return false;
        }

        /// <summary>The plural form for n of an English text that has a plural.</summary>
        public bool TryGetPlural(string singular, long n, out string translation)
        {
            PoEntry e;
            if (singular != null && _byKey.TryGetValue(singular, out e) && e.IdPlural != null)
            {
                var index = Plural.Evaluate(n);
                if (index < e.Strings.Count && e.Strings[index].Length > 0)
                {
                    translation = e.Strings[index];
                    return true;
                }
            }
            translation = null;
            return false;
        }
    }
}
