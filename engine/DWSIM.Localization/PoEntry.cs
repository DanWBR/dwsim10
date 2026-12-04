//    One entry of a gettext catalog.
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

using System.Collections.Generic;
using System.Linq;

namespace DWSIM.Localization
{
    /// <summary>
    /// One entry of a .po or .pot file. <see cref="Context"/> carries the key of the strings that
    /// the code reads by key (the old .resx names); it is null for the strings that the code reads
    /// by their English text.
    /// </summary>
    public class PoEntry
    {
        public string Context { get; set; }
        public string Id { get; set; } = "";
        public string IdPlural { get; set; }

        /// <summary>The translations: one for a plain entry, one per plural form otherwise.</summary>
        public List<string> Strings { get; } = new List<string>();

        /// <summary>The flags of the "#," line (fuzzy, csharp-format...).</summary>
        public List<string> Flags { get; } = new List<string>();

        /// <summary>The "# " lines, written by the translator.</summary>
        public List<string> TranslatorComments { get; } = new List<string>();

        /// <summary>The "#." lines, written by the extractor for the translator.</summary>
        public List<string> ExtractedComments { get; } = new List<string>();

        /// <summary>The "#:" lines: the files the text comes from.</summary>
        public List<string> References { get; } = new List<string>();

        /// <summary>The "#| msgid" line: the English text before it changed (fuzzy entries).</summary>
        public string PreviousId { get; set; }

        /// <summary>True for the "#~" entries that the sources don't use any more.</summary>
        public bool Obsolete { get; set; }

        public bool IsHeader => Context == null && Id.Length == 0;

        public bool IsFuzzy => Flags.Contains("fuzzy");

        /// <summary>True when every form has a translation and the entry isn't fuzzy.</summary>
        public bool IsTranslated => !IsFuzzy && Strings.Count > 0 && Strings.All(s => !string.IsNullOrEmpty(s));

        public string Translation => Strings.Count > 0 ? Strings[0] : "";

        /// <summary>The key that identifies the entry in a catalog: context and English text.</summary>
        public string LookupKey => MakeKey(Context, Id);

        internal static string MakeKey(string context, string id)
        {
            return context == null ? id : context + "\u0004" + id;
        }

        public void SetFuzzy(bool fuzzy)
        {
            Flags.Remove("fuzzy");
            if (fuzzy) Flags.Insert(0, "fuzzy");
        }
    }
}
