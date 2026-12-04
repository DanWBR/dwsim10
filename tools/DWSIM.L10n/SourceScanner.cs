//    Finds the texts of the interface in C#, VB and AXAML files.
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
using System.Xml;
using System.Xml.Linq;

namespace DWSIM.Tools.L10n
{
    /// <summary>One text found in a source file.</summary>
    public class FoundText
    {
        public string Context;
        public string Id = "";
        public string IdPlural;
        public string Comment;
        public int Line;
    }

    /// <summary>A string literal of the code and where it is.</summary>
    public class Literal
    {
        public int Start;        // the first character of the literal, prefix included
        public int End;          // the character after the closing quote
        public string Value = "";
        public bool Extractable; // false for interpolated, raw and character literals
    }

    /// <summary>
    /// Reads a C# or VB file into its literals and a masked copy of the text, where the comments and
    /// the contents of the literals are blanks. The patterns that look for calls and assignments run
    /// on the masked copy, so that a comma or a parenthesis inside a string never misleads them.
    /// </summary>
    public class SourceScanner
    {
        private readonly Config _config;
        private readonly List<(CallSpec spec, Regex regex)> _calls;
        private readonly Regex _csAssign;
        private readonly Regex _vbAssign;
        private readonly Regex _lookup;
        private readonly Regex _csMember;
        private readonly Regex _vbMember;
        private static readonly Regex VbReturn = new Regex(@"\bReturn[ \t]+", RegexOptions.Compiled);
        private static readonly Regex VbEndProperty = new Regex(@"\bEnd[ \t]+Property\b", RegexOptions.Compiled);
        private static readonly Regex Localize = new Regex(@"^\s*\.\s*Localize\s*\(\s*\)", RegexOptions.Compiled);
        private static readonly Regex Letter = new Regex(@"\p{L}", RegexOptions.Compiled);
        private static readonly Regex TranslatorNote = new Regex(@"(?://|')\s*L10n:\s*(.+?)\s*$", RegexOptions.Compiled);

        /// <summary>The literals that the scan saw but could not take (interpolated, concatenated).</summary>
        public int Skipped { get; private set; }

        /// <summary>Where the skipped literals are: "file:line: code".</summary>
        public List<string> SkippedAt { get; } = new List<string>();

        private string _path = "";

        public SourceScanner(Config config)
        {
            _config = config;
            _calls = config.Calls.Select(c => (c, CallRegex(c.Name))).ToList();
            if (config.Lookups.Count > 0)
                _lookup = new Regex(@"^(?:[\w()]+\s*\.\s*)*(?:" + string.Join("|", config.Lookups.Select(Regex.Escape)) + @")\s*\(", RegexOptions.Compiled);
            if (config.Properties.Count > 0)
            {
                var names = string.Join("|", config.Properties.Select(Regex.Escape));
                // C#: "x.Text = ", "Text = " in an object initializer; never "==" nor "=>"
                _csAssign = new Regex(@"(?<![\w])(?:" + names + @")\s*=(?![=>])\s*", RegexOptions.Compiled);
                // VB: only at the start of a statement, because "=" is also the comparison of VB
                _vbAssign = new Regex(@"(?:^|:)[ \t]*(?:[\w()]*\.)*(?:" + names + @")[ \t]*=[ \t]*", RegexOptions.Compiled | RegexOptions.Multiline);
            }
            if (config.TextMembers.Count > 0)
            {
                var names = string.Join("|", config.TextMembers.Select(Regex.Escape));
                // C#: "DisplayText => ", "DisplayText { get { return ", "DisplayText { get; } = ",
                // "DisplayText { get => "
                _csMember = new Regex(@"(?<![\w.])(?:" + names + @")\s*(?:=>|\{\s*get\s*(?:=>|\{\s*return\b)|\{\s*get\s*;\s*(?:(?:private\s+|protected\s+|internal\s+)?set\s*;\s*)?\}\s*=)\s*", RegexOptions.Compiled);
                // VB: the declaration; the scan takes the first Return of its getter
                _vbMember = new Regex(@"\bProperty[ \t]+(?:" + names + @")\b(?:\(\))?[ \t]+As[ \t]+String\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
            }
        }

        private static Regex CallRegex(string name)
        {
            var parts = name.Split('.').Select(p => Regex.Escape(p.Trim()));
            return new Regex(@"(?<![\w])" + string.Join(@"\s*\.\s*", parts) + @"\s*(?:<[^<>()]*>)?\s*\(", RegexOptions.Compiled);
        }

        /// <summary>Every literal of a file whose literals are all texts (see DomainConfig.LiteralFiles).</summary>
        public List<FoundText> ScanAllLiterals(string path, string text)
        {
            var vb = Path.GetExtension(path).Equals(".vb", StringComparison.OrdinalIgnoreCase);
            var literals = vb ? LexVB(text, out _) : LexCSharp(text, out _);
            var lineStarts = LineStarts(text);
            var found = new List<FoundText>();
            foreach (var lit in literals)
            {
                if (!lit.Extractable || string.IsNullOrEmpty(lit.Value) || !Letter.IsMatch(lit.Value)) continue;
                var line = LineOf(lineStarts, lit.Start);
                found.Add(new FoundText { Id = lit.Value, Line = line, Comment = NoteFor(text, lineStarts, line) });
            }
            return found;
        }

        public List<FoundText> Scan(string path, string text)
        {
            _path = path;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".axaml" || ext == ".xaml") return ScanXaml(path, text);
            var vb = ext == ".vb";
            var literals = vb ? LexVB(text, out var masked) : LexCSharp(text, out masked);
            return ScanCode(text, masked, literals, vb);
        }

        // ------------------------------------------------------------------------------------
        // code
        // ------------------------------------------------------------------------------------

        private List<FoundText> ScanCode(string text, string masked, List<Literal> literals, bool vb)
        {
            var found = new List<FoundText>();
            var byStart = literals.ToDictionary(l => l.Start);
            var lineStarts = LineStarts(text);
            var used = new HashSet<int>();

            int After(int pos, bool acrossLines)
            {
                // the next character that isn't a blank; VB goes to the next line only after a
                // " _" continuation, or after an operator (acrossLines)
                while (pos < masked.Length)
                {
                    var c = masked[pos];
                    if (c == '\n' && vb && !acrossLines) return pos;
                    if (vb && c == '_' && (pos + 1 >= masked.Length || char.IsWhiteSpace(masked[pos + 1])) && (pos == 0 || char.IsWhiteSpace(masked[pos - 1])))
                    {
                        pos++;
                        while (pos < masked.Length && masked[pos] != '\n') pos++;
                        if (pos < masked.Length) pos++;
                        continue;
                    }
                    if (!char.IsWhiteSpace(c)) return pos;
                    pos++;
                }
                return pos;
            }

            Literal Chain(Literal lit)
            {
                // "A" & "B" or "A" + "B": the Designer splits a long text into literals joined
                // like this, and the form shows them as one text
                Literal last = lit;
                StringBuilder sb = null;
                var extractable = lit.Extractable;
                while (true)
                {
                    var op = After(last.End, false);
                    if (op >= masked.Length || (masked[op] != '&' && masked[op] != '+')) break;
                    if (op + 1 < masked.Length && masked[op + 1] == '=') break;
                    var next = After(op + 1, true);
                    if (!byStart.TryGetValue(next, out var n)) break;
                    if (sb == null) sb = new StringBuilder(lit.Value);
                    sb.Append(n.Value);
                    extractable &= n.Extractable;
                    used.Add(n.Start);
                    last = n;
                }
                if (sb == null) return lit;
                return new Literal { Start = lit.Start, End = last.End, Value = sb.ToString(), Extractable = extractable };
            }

            Literal LiteralAt(int from, int to)
            {
                // the span [from, to) holds exactly one literal, or literals joined by & or +,
                // and blanks around it
                while (from < to && char.IsWhiteSpace(masked[from])) from++;
                while (to > from && char.IsWhiteSpace(masked[to - 1])) to--;
                if (!byStart.TryGetValue(from, out var lit)) return null;
                if (lit.End == to) return lit;
                var chain = Chain(lit);
                return chain.End == to ? chain : null;
            }

            bool IsLookup(int from, int to)
            {
                if (_lookup == null) return false;
                var span = masked.Substring(from, to - from).Trim();
                return _lookup.IsMatch(span) && span.EndsWith(")", StringComparison.Ordinal);
            }

            void Skip(int at)
            {
                Skipped++;
                var line = LineOf(lineStarts, at);
                var start = lineStarts[line - 1];
                var end = text.IndexOf('\n', start);
                if (end < 0) end = text.Length;
                SkippedAt.Add(_path + ":" + line + ": " + text.Substring(start, end - start).Trim());
            }

            void Add(Literal lit, string context, string id, string plural)
            {
                if (lit != null) used.Add(lit.Start);
                if (string.IsNullOrEmpty(id) || !Letter.IsMatch(id)) return;
                var line = LineOf(lineStarts, lit?.Start ?? 0);
                found.Add(new FoundText { Context = context, Id = id, IdPlural = plural, Line = line, Comment = NoteFor(text, lineStarts, line) });
            }

            // calls: L10n.T("..."), CreateAndAddLabelRow(page, "...")
            foreach (var (spec, regex) in _calls)
            {
                foreach (Match m in regex.Matches(masked))
                {
                    var args = SplitArguments(masked, m.Index + m.Length);
                    if (args == null) continue;
                    Literal Arg(int i) => i < args.Count ? LiteralAt(args[i].start, args[i].end) : null;
                    if (spec.Kind == "plural")
                    {
                        if (spec.Args.Count < 2) continue;
                        var s = Arg(spec.Args[0]);
                        var p = Arg(spec.Args[1]);
                        if (s != null && p != null && s.Extractable && p.Extractable) { Add(s, null, s.Value, p.Value); used.Add(p.Start); }
                        else Skip(m.Index);
                    }
                    else if (spec.Kind == "key")
                    {
                        if (spec.Args.Count < 2) continue;
                        var k = Arg(spec.Args[0]);
                        var e = Arg(spec.Args[1]);
                        if (k != null && e != null && k.Extractable && e.Extractable) { Add(e, k.Value, e.Value, null); used.Add(k.Start); }
                        else Skip(m.Index);
                    }
                    else
                    {
                        foreach (var i in spec.Args)
                        {
                            if (i >= args.Count) continue;
                            var lit = Arg(i);
                            if (lit != null && lit.Extractable) Add(lit, null, lit.Value, null);
                            else if (HasLiteral(literals, args[i].start, args[i].end) && !IsLookup(args[i].start, args[i].end)) Skip(args[i].start);
                        }
                    }
                    foreach (var i in spec.ListArgs)
                    {
                        if (i >= args.Count) continue;
                        foreach (var lit in literals.Where(l => l.Start >= args[i].start && l.End <= args[i].end && !used.Contains(l.Start)))
                            if (lit.Extractable) Add(lit, null, lit.Value, null);
                    }
                }
            }

            // assignments: label.Text = "..."
            var assign = vb ? _vbAssign : _csAssign;
            if (assign != null)
            {
                foreach (Match m in assign.Matches(masked))
                {
                    var at = m.Index + m.Length;
                    if (!byStart.TryGetValue(at, out var lit)) continue;
                    if (used.Contains(lit.Start)) continue;
                    lit = Chain(lit);
                    var next = NextNonBlank(masked, lit.End, vb);
                    var ends = vb ? next == '\0' || next == '\n' || next == ',' || next == ')' || next == '}'
                                  : next == ';' || next == ',' || next == '}' || next == ')' || next == ']';
                    if (lit.Extractable && ends) Add(lit, null, lit.Value, null);
                    else if (!used.Contains(lit.Start)) Skip(lit.Start);
                }
            }

            // members that return a text: DisplayText => "..."
            if (!vb && _csMember != null)
            {
                foreach (Match m in _csMember.Matches(masked))
                {
                    var at = m.Index + m.Length;
                    if (!byStart.TryGetValue(at, out var lit) || used.Contains(lit.Start)) continue;
                    lit = Chain(lit);
                    var next = NextNonBlank(masked, lit.End, false);
                    if (lit.Extractable && (next == ';' || next == '}')) Add(lit, null, lit.Value, null);
                    else Skip(lit.Start);
                }
            }
            if (vb && _vbMember != null)
            {
                foreach (Match m in _vbMember.Matches(masked))
                {
                    var end = VbEndProperty.Match(masked, m.Index + m.Length);
                    var limit = end.Success ? end.Index : masked.Length;
                    var ret = VbReturn.Match(masked, m.Index + m.Length);
                    if (!ret.Success || ret.Index >= limit) continue;
                    var at = ret.Index + ret.Length;
                    if (!byStart.TryGetValue(at, out var lit) || used.Contains(lit.Start)) continue;
                    lit = Chain(lit);
                    var next = NextNonBlank(masked, lit.End, true);
                    if (lit.Extractable && (next == '\0' || next == '\n')) Add(lit, null, lit.Value, null);
                    else Skip(lit.Start);
                }
            }

            // "...".Localize()
            foreach (var lit in literals)
            {
                if (!lit.Extractable || used.Contains(lit.Start)) continue;
                if (Localize.IsMatch(masked.AsSpan(lit.End, Math.Min(64, masked.Length - lit.End)).ToString()))
                    Add(lit, null, lit.Value, null);
            }
            return found;
        }

        private static bool HasLiteral(List<Literal> literals, int from, int to)
        {
            return literals.Any(l => l.Start >= from && l.End <= to);
        }

        /// <summary>The spans of the arguments of a call whose "(" ends just before start.</summary>
        private static List<(int start, int end)> SplitArguments(string masked, int start)
        {
            var args = new List<(int, int)>();
            var depth = 0;
            var argStart = start;
            for (var i = start; i < masked.Length; i++)
            {
                var c = masked[i];
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}')
                {
                    if (depth == 0)
                    {
                        if (c != ')') return null;
                        if (i > argStart || args.Count > 0) args.Add((argStart, i));
                        return args;
                    }
                    depth--;
                }
                else if (c == ',' && depth == 0)
                {
                    args.Add((argStart, i));
                    argStart = i + 1;
                }
            }
            return null;
        }

        private static char NextNonBlank(string masked, int from, bool vb)
        {
            for (var i = from; i < masked.Length; i++)
            {
                var c = masked[i];
                if (c == '\n') return vb ? '\n' : NextNonBlank(masked, i + 1, false);
                if (!char.IsWhiteSpace(c)) return c;
            }
            return '\0';
        }

        private static string NoteFor(string text, int[] lineStarts, int line)
        {
            // a "// L10n: note" or "' L10n: note" on the line of the text or on the line above
            for (var l = line; l >= Math.Max(1, line - 1); l--)
            {
                var s = lineStarts[l - 1];
                var e = l < lineStarts.Length ? lineStarts[l] : text.Length;
                var m = TranslatorNote.Match(text.Substring(s, e - s).TrimEnd('\r', '\n'));
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }

        private static int[] LineStarts(string text)
        {
            var list = new List<int> { 0 };
            for (var i = 0; i < text.Length; i++) if (text[i] == '\n') list.Add(i + 1);
            return list.ToArray();
        }

        private static int LineOf(int[] lineStarts, int pos)
        {
            var i = Array.BinarySearch(lineStarts, pos);
            return i >= 0 ? i + 1 : ~i;
        }

        // ------------------------------------------------------------------------------------
        // C#
        // ------------------------------------------------------------------------------------

        public static List<Literal> LexCSharp(string text, out string masked)
        {
            var m = text.ToCharArray();
            var literals = new List<Literal>();
            var i = 0;
            void Blank(int from, int to) { for (var k = from; k < to && k < m.Length; k++) if (m[k] != '\n' && m[k] != '\r') m[k] = ' '; }

            while (i < text.Length)
            {
                var c = text[i];
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    var e = text.IndexOf('\n', i);
                    if (e < 0) e = text.Length;
                    Blank(i, e);
                    i = e;
                }
                else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    var e = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    e = e < 0 ? text.Length : e + 2;
                    Blank(i, e);
                    i = e;
                }
                else if (c == '\'')
                {
                    // a character literal: '"' must not start a string
                    var e = i + 1;
                    while (e < text.Length && text[e] != '\'' && text[e] != '\n') e += text[e] == '\\' ? 2 : 1;
                    Blank(i + 1, e);
                    i = Math.Min(text.Length, e + 1);
                }
                else if (c == '"' || ((c == '$' || c == '@') && StringAhead(text, i)))
                {
                    var lit = ReadCSharpString(text, i);
                    literals.Add(lit);
                    // keep the quotes at the ends of the literal, so that the spans still line up
                    Blank(lit.Start + 1, lit.End - 1);
                    for (var k = lit.Start; k < lit.End; k++) if (text[k] == '$' || text[k] == '@') m[k] = ' ';
                    m[lit.Start] = '"';
                    i = lit.End;
                }
                else if (char.IsLetterOrDigit(c) || c == '_')
                {
                    // an identifier: "a@" or "x$" never starts a string here
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                }
                else i++;
            }
            masked = new string(m);
            return literals;
        }

        private static bool StringAhead(string text, int i)
        {
            for (var k = i; k < text.Length && k < i + 3; k++)
            {
                if (text[k] == '"') return true;
                if (text[k] != '$' && text[k] != '@') return false;
            }
            return false;
        }

        private static Literal ReadCSharpString(string text, int start)
        {
            var i = start;
            var interpolated = false;
            var verbatim = false;
            var dollars = 0;
            while (text[i] != '"')
            {
                if (text[i] == '$') { interpolated = true; dollars++; }
                if (text[i] == '@') verbatim = true;
                i++;
            }
            var lit = new Literal { Start = start, Extractable = !interpolated };

            // a raw literal: """ ... """ (in a verbatim string, "" is a quote instead)
            if (!verbatim && i + 2 < text.Length && text[i + 1] == '"' && text[i + 2] == '"')
            {
                var q = 0;
                while (i < text.Length && text[i] == '"') { q++; i++; }
                var close = new string('"', q);
                var e = text.IndexOf(close, i, StringComparison.Ordinal);
                lit.End = e < 0 ? text.Length : e + q;
                lit.Extractable = false;
                return lit;
            }

            var sb = new StringBuilder();
            i++;
            var depth = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (depth > 0)
                {
                    // inside a hole of an interpolated string: skip nested strings and braces
                    if (c == '"' || ((c == '$' || c == '@') && StringAhead(text, i)))
                    {
                        var inner = ReadCSharpString(text, i);
                        i = inner.End;
                        continue;
                    }
                    if (c == '{') depth++;
                    else if (c == '}') depth--;
                    i++;
                    continue;
                }
                if (interpolated && c == '{')
                {
                    if (i + 1 < text.Length && text[i + 1] == '{') { sb.Append('{'); i += 2; continue; }
                    depth = 1;
                    i++;
                    continue;
                }
                if (interpolated && c == '}' && i + 1 < text.Length && text[i + 1] == '}') { sb.Append('}'); i += 2; continue; }
                if (verbatim)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        i++;
                        break;
                    }
                    sb.Append(c);
                    i++;
                    continue;
                }
                if (c == '"') { i++; break; }
                if (c == '\n') break;   // an unterminated string: stop at the end of the line
                if (c == '\\' && i + 1 < text.Length)
                {
                    var e = text[i + 1];
                    i += 2;
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case '0': sb.Append('\0'); break;
                        case '"': sb.Append('"'); break;
                        case '\'': sb.Append('\''); break;
                        case '\\': sb.Append('\\'); break;
                        case 'u':
                            if (i + 4 <= text.Length && int.TryParse(text.Substring(i, 4), System.Globalization.NumberStyles.HexNumber, null, out var code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                    continue;
                }
                sb.Append(c);
                i++;
            }
            lit.End = i;
            lit.Value = sb.ToString();
            return lit;
        }

        // ------------------------------------------------------------------------------------
        // VB
        // ------------------------------------------------------------------------------------

        public static List<Literal> LexVB(string text, out string masked)
        {
            var m = text.ToCharArray();
            var literals = new List<Literal>();
            var i = 0;
            void Blank(int from, int to) { for (var k = from; k < to && k < m.Length; k++) if (m[k] != '\n' && m[k] != '\r') m[k] = ' '; }

            while (i < text.Length)
            {
                var c = text[i];
                if (c == '\'')
                {
                    var e = text.IndexOf('\n', i);
                    if (e < 0) e = text.Length;
                    Blank(i, e);
                    i = e;
                }
                else if (c == '"' || (c == '$' && i + 1 < text.Length && text[i + 1] == '"'))
                {
                    var start = i;
                    var interpolated = c == '$';
                    if (interpolated) i++;
                    i++;
                    var sb = new StringBuilder();
                    var depth = 0;
                    while (i < text.Length)
                    {
                        var d = text[i];
                        if (depth > 0)
                        {
                            if (d == '"')
                            {
                                // a string inside a hole
                                i++;
                                while (i < text.Length && !(text[i] == '"' && (i + 1 >= text.Length || text[i + 1] != '"'))) i += text[i] == '"' ? 2 : 1;
                                i++;
                                continue;
                            }
                            if (d == '{') depth++;
                            else if (d == '}') depth--;
                            i++;
                            continue;
                        }
                        if (interpolated && d == '{')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '{') { sb.Append('{'); i += 2; continue; }
                            depth = 1;
                            i++;
                            continue;
                        }
                        if (d == '"')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                            i++;
                            break;
                        }
                        if (d == '\n') break;
                        sb.Append(d);
                        i++;
                    }
                    var lit = new Literal { Start = start, End = i, Value = sb.ToString(), Extractable = !interpolated };
                    // "x"c is a character
                    if (i < text.Length && (text[i] == 'c' || text[i] == 'C') && (i + 1 >= text.Length || !char.IsLetterOrDigit(text[i + 1])))
                    {
                        lit.Extractable = false;
                        i++;
                    }
                    literals.Add(lit);
                    Blank(start + 1, lit.End - 1);
                    m[start] = '"';
                }
                else if (char.IsLetterOrDigit(c) || c == '_')
                {
                    var s = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    // REM starts a comment when it is a word of its own
                    if (i - s == 3 && string.Equals(text.Substring(s, 3), "REM", StringComparison.OrdinalIgnoreCase)
                        && (s == 0 || text[s - 1] == '\n' || char.IsWhiteSpace(text[s - 1])) && LineStartsWith(text, s))
                    {
                        var e = text.IndexOf('\n', s);
                        if (e < 0) e = text.Length;
                        Blank(s, e);
                        i = e;
                    }
                }
                else i++;
            }
            masked = new string(m);
            return literals;
        }

        private static bool LineStartsWith(string text, int pos)
        {
            for (var k = pos - 1; k >= 0 && text[k] != '\n'; k--)
                if (!char.IsWhiteSpace(text[k])) return false;
            return true;
        }

        // ------------------------------------------------------------------------------------
        // AXAML
        // ------------------------------------------------------------------------------------

        private static readonly Regex MarkupT = new Regex(@"^\{\s*l:T\s+(?:Text\s*=\s*)?'((?:[^']|'')*)'\s*\}$", RegexOptions.Compiled);

        private List<FoundText> ScanXaml(string path, string text)
        {
            var found = new List<FoundText>();
            XDocument doc;
            try
            {
                doc = XDocument.Parse(text, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
            }
            catch (XmlException ex)
            {
                throw new InvalidDataException(path + ": " + ex.Message);
            }
            var attributes = new HashSet<string>(_config.XamlAttributes, StringComparer.Ordinal);
            var textElements = new HashSet<string>(_config.XamlTextElements, StringComparer.Ordinal);
            foreach (var el in doc.Descendants())
            {
                foreach (var a in el.Attributes())
                {
                    if (a.IsNamespaceDeclaration || !attributes.Contains(a.Name.LocalName)) continue;
                    var value = a.Value;
                    if (value.StartsWith("{", StringComparison.Ordinal))
                    {
                        if (value.StartsWith("{}", StringComparison.Ordinal)) value = value.Substring(2);
                        else
                        {
                            var mt = MarkupT.Match(value);
                            if (!mt.Success) continue;
                            value = mt.Groups[1].Value.Replace("''", "'");
                        }
                    }
                    AddXaml(found, value, (IXmlLineInfo)a);
                }
                if (textElements.Contains(el.Name.LocalName))
                    foreach (var t in el.Nodes().OfType<XText>())
                        AddXaml(found, t.Value.Trim(), (IXmlLineInfo)t);
            }
            return found;
        }

        private static void AddXaml(List<FoundText> found, string value, IXmlLineInfo info)
        {
            if (string.IsNullOrEmpty(value) || !Letter.IsMatch(value)) return;
            found.Add(new FoundText { Id = value, Line = info.HasLineInfo() ? info.LineNumber : 0 });
        }

        // ------------------------------------------------------------------------------------
        // resx
        // ------------------------------------------------------------------------------------

        private static readonly Regex FormTextName = new Regex(@"^(\$this|\w+)\.(Text|ToolTipText|HeaderText|ToolTip\d*|TabText|Caption|Title)$", RegexOptions.Compiled);
        private static readonly Regex DesignerName = new Regex(@"^[A-Za-z]+\d+$", RegexOptions.Compiled);
        private static HashSet<string> _cultures;

        /// <summary>True when a .resx file name ends with a culture, such as Form1.en.resx.</summary>
        public static bool IsCultureResx(string path)
        {
            var parts = Path.GetFileNameWithoutExtension(path).Split('.');
            if (parts.Length < 2) return false;
            if (_cultures == null)
                _cultures = new HashSet<string>(System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.AllCultures)
                    .Select(c => c.Name).Where(n => n.Length > 0), StringComparer.OrdinalIgnoreCase);
            return _cultures.Contains(parts[parts.Length - 1]);
        }

        /// <summary>
        /// The texts a WinForms form shows in English: the control texts of its neutral .resx, with
        /// the entries of the English .resx beside it (Form1.en.resx) in their place. A form that
        /// isn't localizable keeps its texts in the Designer code, so its .resx gives none.
        /// </summary>
        public static List<FoundText> ScanFormResx(string neutralPath)
        {
            var found = new List<FoundText>();
            if (IsCultureResx(neutralPath)) return found;
            var english = Path.Combine(Path.GetDirectoryName(neutralPath) ?? ".", Path.GetFileNameWithoutExtension(neutralPath) + ".en.resx");
            var texts = FormTexts(neutralPath, out var localizable);
            if (File.Exists(english))
                foreach (var kv in FormTexts(english, out _)) texts[kv.Key] = kv.Value;
            else if (!localizable) return found;
            // the neutral file keeps the entries of controls that were renamed or removed: only
            // the ones the Designer code reads are texts of the form
            var designer = DesignerCode(neutralPath);
            foreach (var kv in texts.OrderBy(k => k.Value.line))
            {
                var value = kv.Value.text;
                var control = kv.Key.Substring(0, kv.Key.IndexOf('.'));
                if (designer != null && control != "$this")
                {
                    var read = kv.Key.Contains(".ToolTip") && !kv.Key.EndsWith(".ToolTipText", StringComparison.Ordinal)
                        ? designer.Contains("\"" + kv.Key + "\"")
                        : designer.Contains("\"" + control + "\"");
                    if (!read) continue;
                }
                // the name the Designer gave the control ("Label6", "ToolStrip1") isn't a text
                if (value == control || DesignerName.IsMatch(value)) continue;
                if (!Letter.IsMatch(value)) continue;
                found.Add(new FoundText { Id = value, Line = kv.Value.line });
            }
            return found;
        }

        /// <summary>The code of the Designer file beside a form's .resx, or null when it doesn't have one.</summary>
        private static string DesignerCode(string resxPath)
        {
            var dir = Path.GetDirectoryName(resxPath) ?? ".";
            var stem = Path.GetFileNameWithoutExtension(resxPath);
            foreach (var ext in new[] { ".Designer.vb", ".Designer.cs" })
            {
                var match = Directory.EnumerateFiles(dir, stem + ".*")
                    .FirstOrDefault(f => string.Equals(Path.GetFileName(f), stem + ext, StringComparison.OrdinalIgnoreCase));
                if (match != null) return File.ReadAllText(match);
            }
            return null;
        }

        private static Dictionary<string, (string text, int line)> FormTexts(string path, out bool localizable)
        {
            var texts = new Dictionary<string, (string, int)>(StringComparer.Ordinal);
            localizable = false;
            var doc = XDocument.Load(path, LoadOptions.SetLineInfo);
            foreach (var data in doc.Root?.Elements("data") ?? Enumerable.Empty<XElement>())
            {
                var name = (string)data.Attribute("name") ?? "";
                if (name == "$this.Localizable") localizable = true;
                if (data.Attribute("type") != null || data.Attribute("mimetype") != null) continue;
                if (!FormTextName.IsMatch(name)) continue;
                var value = ((string)data.Element("value") ?? "").Replace("\r\n", "\n");
                if (value.Length > 0) texts[name] = (value, ((IXmlLineInfo)data).LineNumber);
            }
            return texts;
        }

        /// <summary>The string entries of a .resx file: the name becomes the context.</summary>
        public static List<FoundText> ScanResx(string path)
        {
            var found = new List<FoundText>();
            var doc = XDocument.Load(path, LoadOptions.SetLineInfo);
            foreach (var data in doc.Root?.Elements("data") ?? Enumerable.Empty<XElement>())
            {
                if (data.Attribute("type") != null || data.Attribute("mimetype") != null) continue;
                var name = (string)data.Attribute("name");
                if (string.IsNullOrEmpty(name) || name.StartsWith(">>", StringComparison.Ordinal) || name.StartsWith("$this", StringComparison.Ordinal)) continue;
                var value = (string)data.Element("value") ?? "";
                if (value.Length == 0) continue;
                found.Add(new FoundText
                {
                    Context = name,
                    Id = value.Replace("\r\n", "\n"),
                    Comment = (string)data.Element("comment"),
                    Line = ((IXmlLineInfo)data).LineNumber,
                });
            }
            return found;
        }
    }
}
