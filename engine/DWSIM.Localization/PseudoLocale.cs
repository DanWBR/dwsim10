//    The pseudo-language that shows which texts go through the catalogs.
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
using System.Text;

namespace DWSIM.Localization
{
    /// <summary>
    /// Turns "Temperature" into "[Ţéɱþéŕàţüŕé ~~~~]": the letters get accents, and the text grows by
    /// about 30 %, so that a text that the catalog doesn't carry stays plain and a label that cuts
    /// the text shows it. Placeholders ("{0}", "{1:N2}"), markup ("&lt;b&gt;") and access keys ("&amp;File")
    /// keep their form, so that the formatting and the mnemonics still work.
    /// </summary>
    public static class PseudoLocale
    {
        private const string Plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        private const string Accented = "àƀçðéƒĝĥîĵķļɱñöþǫŕšţüṽŵẋýžÅƁÇÐÉƑĜĤÎĴĶĻṀÑÖÞǪŔŠŢÜṼŴẊÝŽ";

        public static string Transform(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length * 2);
            var letters = 0;
            sb.Append('[');
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '{' || c == '<')
                {
                    // copy a placeholder or a tag as it is
                    var close = text.IndexOf(c == '{' ? '}' : '>', i);
                    if (close > i)
                    {
                        sb.Append(text, i, close - i + 1);
                        i = close;
                        continue;
                    }
                }
                if (c == '&' && i + 1 < text.Length)
                {
                    // an access key: "&File" keeps the "&" before the same letter
                    sb.Append(c).Append(text[i + 1]);
                    i++;
                    continue;
                }
                var k = Plain.IndexOf(c);
                if (k >= 0)
                {
                    sb.Append(Accented[k]);
                    letters++;
                }
                else
                    sb.Append(c);
            }
            var pad = (int)Math.Ceiling(Math.Max(1, letters) * 0.3);
            sb.Append(' ').Append('~', pad).Append(']');
            return sb.ToString();
        }

        /// <summary>A catalog that translates every entry of the templates into the pseudo-language.</summary>
        public static Catalog FromTemplates(string language, System.Collections.Generic.IEnumerable<PoFile> templates)
        {
            var catalog = new Catalog(language);
            foreach (var template in templates)
            {
                foreach (var e in template.Entries)
                {
                    if (e.Obsolete || e.IsHeader) continue;
                    var p = new PoEntry { Context = e.Context, Id = e.Id, IdPlural = e.IdPlural };
                    p.Strings.Add(Transform(e.Id));
                    if (e.IdPlural != null) p.Strings.Add(Transform(e.IdPlural));
                    catalog.Add(p);
                }
            }
            return catalog;
        }
    }
}
