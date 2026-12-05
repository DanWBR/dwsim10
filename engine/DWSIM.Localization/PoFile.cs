//    Reads and writes gettext .po and .pot files.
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

namespace DWSIM.Localization
{
    /// <summary>
    /// A gettext catalog file: the header and the entries, in the order of the file.
    /// </summary>
    public class PoFile
    {
        public PoEntry Header { get; set; }

        public List<PoEntry> Entries { get; } = new List<PoEntry>();

        /// <summary>The value of one header field ("Plural-Forms", "Language"...), or null.</summary>
        public string GetHeader(string name)
        {
            if (Header == null) return null;
            foreach (var line in Header.Translation.Split('\n'))
            {
                var colon = line.IndexOf(':');
                if (colon > 0 && string.Equals(line.Substring(0, colon).Trim(), name, StringComparison.OrdinalIgnoreCase))
                    return line.Substring(colon + 1).Trim();
            }
            return null;
        }

        /// <summary>Sets one header field, and adds it when the header doesn't have it.</summary>
        public void SetHeader(string name, string value)
        {
            if (Header == null)
            {
                Header = new PoEntry();
                Header.Strings.Add("");
            }
            var lines = Header.Translation.Split('\n').Where(l => l.Length > 0).ToList();
            var index = lines.FindIndex(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));
            var line = name + ": " + value;
            if (index >= 0) lines[index] = line; else lines.Add(line);
            Header.Strings[0] = string.Join("\n", lines) + "\n";
        }

        public static PoFile Load(string path)
        {
            using (var reader = new StreamReader(path, Encoding.UTF8, true))
                return Parse(reader, path);
        }

        public static PoFile Parse(string text)
        {
            using (var reader = new StringReader(text))
                return Parse(reader, "");
        }

        public static PoFile Parse(TextReader reader, string source)
        {
            var file = new PoFile();
            var entry = new PoEntry();
            var started = false;      // the entry has a msgctxt or a msgid
            var sawString = false;    // the entry has a msgstr: a new keyword starts the next entry
            List<string> target = null;
            int targetIndex = -1;     // -1: msgctxt, -2: msgid, -3: msgid_plural, -4: previous, n >= 0: msgstr[n]
            var lineNumber = 0;

            Action finish = () =>
            {
                if (started)
                {
                    if (entry.IsHeader && !entry.Obsolete && file.Header == null) file.Header = entry;
                    else file.Entries.Add(entry);
                }
                entry = new PoEntry();
                started = false;
                sawString = false;
                target = null;
                targetIndex = -5;
            };

            string line;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                var text = line.Trim();
                if (text.Length == 0)
                {
                    finish();
                    continue;
                }

                var obsolete = false;
                if (text.StartsWith("#~"))
                {
                    obsolete = true;
                    text = text.Substring(2).Trim();
                    if (text.StartsWith("|")) continue;   // previous text of an obsolete entry
                }
                else if (text.StartsWith("#"))
                {
                    if (sawString) finish();
                    if (text.StartsWith("#,"))
                    {
                        foreach (var flag in text.Substring(2).Split(','))
                        {
                            var f = flag.Trim();
                            if (f.Length > 0 && !entry.Flags.Contains(f)) entry.Flags.Add(f);
                        }
                    }
                    else if (text.StartsWith("#."))
                        entry.ExtractedComments.Add(text.Substring(2).Trim());
                    else if (text.StartsWith("#:"))
                        entry.References.AddRange(text.Substring(2).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
                    else if (text.StartsWith("#|"))
                    {
                        var previous = text.Substring(2).Trim();
                        if (previous.StartsWith("msgid "))
                        {
                            entry.PreviousId = ReadQuoted(previous.Substring(6), source, lineNumber);
                            targetIndex = -4;
                        }
                        else if (previous.StartsWith("\"") && targetIndex == -4)
                            entry.PreviousId += ReadQuoted(previous, source, lineNumber);
                    }
                    else
                        entry.TranslatorComments.Add(text.Length > 1 && text[1] == ' ' ? text.Substring(2) : text.Substring(1));
                    continue;
                }

                if (text.StartsWith("\""))
                {
                    var value = ReadQuoted(text, source, lineNumber);
                    switch (targetIndex)
                    {
                        case -1: entry.Context += value; break;
                        case -2: entry.Id += value; break;
                        case -3: entry.IdPlural += value; break;
                        case -4: entry.PreviousId += value; break;
                        default:
                            if (target != null && targetIndex >= 0) target[targetIndex] += value;
                            break;
                    }
                    continue;
                }

                var space = text.IndexOf(' ');
                if (space < 0) throw Error(source, lineNumber, "a keyword without a value");
                var keyword = text.Substring(0, space);
                var quoted = ReadQuoted(text.Substring(space + 1).Trim(), source, lineNumber);

                if (keyword == "msgctxt" || (keyword == "msgid" && sawString))
                {
                    if (sawString || (keyword == "msgctxt" && started)) finish();
                }

                entry.Obsolete |= obsolete;
                if (keyword == "msgctxt")
                {
                    entry.Context = quoted;
                    targetIndex = -1;
                    started = true;
                }
                else if (keyword == "msgid")
                {
                    entry.Id = quoted;
                    targetIndex = -2;
                    started = true;
                }
                else if (keyword == "msgid_plural")
                {
                    entry.IdPlural = quoted;
                    targetIndex = -3;
                }
                else if (keyword.StartsWith("msgstr"))
                {
                    var index = 0;
                    if (keyword.Length > 6)
                    {
                        if (!keyword.EndsWith("]") || keyword[6] != '[' || !int.TryParse(keyword.Substring(7, keyword.Length - 8), out index))
                            throw Error(source, lineNumber, "an invalid keyword '" + keyword + "'");
                    }
                    while (entry.Strings.Count <= index) entry.Strings.Add("");
                    entry.Strings[index] = quoted;
                    target = entry.Strings;
                    targetIndex = index;
                    sawString = true;
                }
                else
                    throw Error(source, lineNumber, "an unknown keyword '" + keyword + "'");
            }
            finish();
            return file;
        }

        private static FormatException Error(string source, int line, string what)
        {
            return new FormatException((source.Length > 0 ? source : "catalog") + ", line " + line + ": " + what + ".");
        }

        private static string ReadQuoted(string text, string source, int line)
        {
            if (text.Length < 2 || text[0] != '"' || text[text.Length - 1] != '"')
                throw Error(source, line, "a string without quotes");
            var sb = new StringBuilder();
            for (var i = 1; i < text.Length - 1; i++)
            {
                var c = text[i];
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (i + 1 >= text.Length - 1) throw Error(source, line, "a backslash at the end of a string");
                var e = text[++i];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'a': sb.Append('\a'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'v': sb.Append('\v'); break;
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    default: sb.Append('\\').Append(e); break;
                }
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------------------------
        // writing
        // ------------------------------------------------------------------------------------

        public void Save(string path)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, ToText(), new UTF8Encoding(false));
        }

        /// <summary>The file as text, with "\n" line ends on every platform.</summary>
        public string ToText()
        {
            var sb = new StringBuilder();
            if (Header != null)
            {
                WriteEntry(sb, Header);
                sb.Append('\n');
            }
            foreach (var e in Entries.Where(e => !e.Obsolete))
            {
                WriteEntry(sb, e);
                sb.Append('\n');
            }
            foreach (var e in Entries.Where(e => e.Obsolete))
            {
                WriteEntry(sb, e);
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd('\n') + "\n";
        }

        private static void WriteEntry(StringBuilder sb, PoEntry e)
        {
            foreach (var c in e.TranslatorComments) sb.Append(c.Length > 0 ? "# " + c : "#").Append('\n');
            foreach (var c in e.ExtractedComments) sb.Append("#. ").Append(c).Append('\n');
            if (e.References.Count > 0) sb.Append("#: ").Append(string.Join(" ", e.References)).Append('\n');
            if (e.Flags.Count > 0) sb.Append("#, ").Append(string.Join(", ", e.Flags)).Append('\n');
            var prefix = e.Obsolete ? "#~ " : "";
            if (e.PreviousId != null && !e.Obsolete) WriteString(sb, "#| ", "msgid", e.PreviousId);
            if (e.Context != null) WriteString(sb, prefix, "msgctxt", e.Context);
            WriteString(sb, prefix, "msgid", e.Id);
            if (e.IdPlural != null)
            {
                WriteString(sb, prefix, "msgid_plural", e.IdPlural);
                // a template writes two empty forms; a catalog writes the forms of its language,
                // which is one in Chinese and Japanese
                var count = e.Strings.Count > 0 ? e.Strings.Count : 2;
                for (var i = 0; i < count; i++)
                    WriteString(sb, prefix, "msgstr[" + i + "]", i < e.Strings.Count ? e.Strings[i] : "");
            }
            else
                WriteString(sb, prefix, "msgstr", e.Translation);
        }

        private static void WriteString(StringBuilder sb, string prefix, string keyword, string value)
        {
            // a text with line breaks inside goes one line per break, as gettext writes it
            var breakInside = value.IndexOf('\n') >= 0 && value.IndexOf('\n') < value.Length - 1;
            if (!breakInside)
            {
                sb.Append(prefix).Append(keyword).Append(" \"").Append(Escape(value)).Append("\"\n");
                return;
            }
            sb.Append(prefix).Append(keyword).Append(" \"\"\n");
            var start = 0;
            while (start < value.Length)
            {
                var end = value.IndexOf('\n', start);
                var piece = end < 0 ? value.Substring(start) : value.Substring(start, end - start + 1);
                sb.Append(prefix).Append('"').Append(Escape(piece)).Append("\"\n");
                start += piece.Length;
            }
        }

        public static string Escape(string value)
        {
            var sb = new StringBuilder(value.Length + 8);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }
}
