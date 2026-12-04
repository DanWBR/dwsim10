//    The glossary of a language: the agreed translation of the technical terms.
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
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DWSIM.Tools.L10n
{
    /// <summary>
    /// Reads locales/glossary.&lt;language&gt;.tsv: one term per line, with the English term, the
    /// translation and a note, separated by tabs. The translation may list the accepted forms
    /// separated by "|" ("refervedor|refervedores"). Lines that start with "#" are comments.
    /// </summary>
    public class Glossary
    {
        public class Term
        {
            public string English = "";
            public List<string> Accepted = new List<string>();
            public string Note = "";
            public Regex Pattern;
        }

        public List<Term> Terms { get; } = new List<Term>();

        public static Glossary Load(string path)
        {
            if (!File.Exists(path)) return null;
            var g = new Glossary();
            var first = true;
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var cols = line.Split('\t');
                if (first)
                {
                    first = false;
                    if (string.Equals(cols[0].Trim(), "en", StringComparison.OrdinalIgnoreCase)) continue;   // the header
                }
                if (cols.Length < 2 || cols[0].Trim().Length == 0 || cols[1].Trim().Length == 0)
                    throw new InvalidDataException(path + ": \"" + line + "\" needs the English term and its translation.");
                var english = cols[0].Trim();
                g.Terms.Add(new Term
                {
                    English = english,
                    Accepted = cols[1].Split('|').Select(s => s.Trim()).Where(s => s.Length > 0).ToList(),
                    Note = cols.Length > 2 ? cols[2].Trim() : "",
                    // the term as a word of its own, with its English plural
                    Pattern = new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(english).Replace(@"\ ", @"\s+") + @"(?:s|es)?(?![\p{L}\p{N}])",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                });
            }
            return g;
        }

        /// <summary>The terms of the English text whose agreed translation the translation doesn't use.</summary>
        public IEnumerable<string> Check(string english, string translation)
        {
            foreach (var t in Terms)
            {
                if (!t.Pattern.IsMatch(english)) continue;
                if (t.Accepted.Any(a => translation.IndexOf(a, StringComparison.CurrentCultureIgnoreCase) >= 0)) continue;
                yield return "\"" + t.English + "\" is \"" + string.Join("\" or \"", t.Accepted) + "\", but the translation of \"" +
                    english.Replace("\n", "\\n") + "\" is \"" + translation.Replace("\n", "\\n") + "\"";
            }
        }
    }
}
