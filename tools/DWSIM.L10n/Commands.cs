//    The commands of the l10n tool: extract, merge and check.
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
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DWSIM.Localization;

namespace DWSIM.Tools.L10n
{
    public static class Commands
    {
        private static readonly Regex Placeholder = new Regex(@"(?<!\{)\{(\d+)(?:[,:][^{}]*)?\}(?!\})", RegexOptions.Compiled);

        // ------------------------------------------------------------------------------------
        // extract
        // ------------------------------------------------------------------------------------

        /// <summary>
        /// Writes locales/templates/&lt;domain&gt;.pot for each domain. With <paramref name="checkOnly"/>
        /// it writes nothing: it compares the texts of the sources with the ones of each template and
        /// returns 1 when a text of the sources is missing from it or the template has a text the
        /// sources don't have any more (the template is out of date). The order of the entries and
        /// their references don't count, so the check gives the same answer on every system.
        /// </summary>
        public static int Extract(Config config, IList<string> onlyDomains, TextWriter output, bool verbose = false, bool checkOnly = false)
        {
            var shared = new SourceScanner(config);
            var outdated = 0;
            foreach (var domain in Selected(config, onlyDomains))
            {
                if (!string.IsNullOrEmpty(domain.TemplateTool))
                {
                    output.WriteLine("{0,-12} the template comes from {1}", domain.Name, domain.TemplateTool);
                    continue;
                }
                var scanner = domain.TextMembers.Count > 0 ? new SourceScanner(config.WithTextMembers(domain.TextMembers)) : shared;
                var pot = NewTemplate(domain.Name);
                var index = new Dictionary<string, PoEntry>(StringComparer.Ordinal);
                var files = 0;
                var skip = new HashSet<string>(StringComparer.Ordinal);
                foreach (var other in domain.SkipTemplates)
                {
                    var path = Path.Combine(config.RootPath, other);
                    if (!File.Exists(path)) throw new FileNotFoundException("The domain " + domain.Name + " skips the entries of " + other + ", which doesn't exist.");
                    foreach (var e in PoFile.Load(path).Entries) skip.Add(e.LookupKey);
                }
                var skippedOther = 0;

                void Add(string file, FoundText t)
                {
                    var key = t.Context == null ? t.Id : t.Context + "\u0004" + t.Id;
                    if (skip.Contains(key)) { skippedOther++; return; }
                    if (!index.TryGetValue(key, out var e))
                    {
                        e = new PoEntry { Context = t.Context, Id = t.Id, IdPlural = t.IdPlural };
                        if (Placeholder.IsMatch(t.Id)) e.Flags.Add("csharp-format");
                        index[key] = e;
                        pot.Entries.Add(e);
                    }
                    if (!e.References.Contains(file)) e.References.Add(file);
                    if (!string.IsNullOrEmpty(t.Comment) && !e.ExtractedComments.Contains(t.Comment)) e.ExtractedComments.Add(t.Comment);
                    if (e.IdPlural == null && t.IdPlural != null) e.IdPlural = t.IdPlural;
                }

                foreach (var resx in domain.Resx)
                {
                    var path = Path.Combine(config.RootPath, resx.Path);
                    if (!File.Exists(path)) throw new FileNotFoundException("The domain " + domain.Name + " lists " + resx.Path + ", which doesn't exist.");
                    foreach (var t in SourceScanner.ScanResx(path))
                    {
                        t.Context = resx.KeyPrefix + "/" + t.Context;
                        Add(resx.Path.Replace('\\', '/'), t);
                    }
                    files++;
                }

                foreach (var rel in Glob.Files(config.RootPath, domain.FormResx, config.Exclude.Concat(domain.Exclude)))
                {
                    if (SourceScanner.IsCultureResx(rel)) continue;
                    foreach (var t in SourceScanner.ScanFormResx(Path.Combine(config.RootPath, rel))) Add(rel, t);
                    files++;
                }

                foreach (var rel in Glob.Files(config.RootPath, domain.LiteralFiles, config.Exclude.Concat(domain.Exclude)))
                {
                    foreach (var t in scanner.ScanAllLiterals(rel, ReadSource(Path.Combine(config.RootPath, rel)))) Add(rel, t);
                    files++;
                }

                var skipped = 0;
                foreach (var rel in Glob.Files(config.RootPath, domain.Sources, config.Exclude.Concat(domain.Exclude)))
                {
                    var text = ReadSource(Path.Combine(config.RootPath, rel));
                    var before = scanner.Skipped;
                    foreach (var t in scanner.Scan(rel, text)) Add(rel, t);
                    skipped += scanner.Skipped - before;
                    files++;
                }

                var target = config.TemplatePath(domain.Name);
                if (checkOnly)
                {
                    var saved = File.Exists(target) ? PoFile.Load(target).Entries.Where(e => !e.IsHeader && !e.Obsolete).ToList() : new List<PoEntry>();
                    var savedKeys = new HashSet<string>(saved.Select(e => e.LookupKey + "\u0005" + e.IdPlural), StringComparer.Ordinal);
                    var sourceKeys = new HashSet<string>(pot.Entries.Select(e => e.LookupKey + "\u0005" + e.IdPlural), StringComparer.Ordinal);
                    var missing = pot.Entries.Where(e => !savedKeys.Contains(e.LookupKey + "\u0005" + e.IdPlural)).ToList();
                    var gone = saved.Where(e => !sourceKeys.Contains(e.LookupKey + "\u0005" + e.IdPlural)).ToList();
                    foreach (var e in missing) output.WriteLine("{0}: not in the template: {1}", domain.Name, Describe(e));
                    foreach (var e in gone) output.WriteLine("{0}: no longer in the sources: {1}", domain.Name, Describe(e));
                    output.WriteLine("{0,-12} {1,6} texts, {2} missing from the template, {3} left in it", domain.Name, pot.Entries.Count, missing.Count, gone.Count);
                    if (missing.Count + gone.Count > 0) outdated++;
                    scanner.SkippedAt.Clear();
                    continue;
                }
                pot.Save(target);
                output.WriteLine("{0,-12} {1,6} texts from {2,5} files -> {3}{4}", domain.Name, pot.Entries.Count, files,
                    Glob.Relative(config.RootPath, target),
                    (skipped > 0 ? "  (" + skipped + " texts built at run time were left out)" : "") +
                    (skippedOther > 0 ? "  (" + skippedOther + " texts are in the skipped templates)" : ""));
                if (verbose)
                    foreach (var at in scanner.SkippedAt) output.WriteLine("built at run time: " + at);
                scanner.SkippedAt.Clear();
            }
            if (checkOnly && outdated > 0)
            {
                output.WriteLine("Run extract and merge, and commit the templates and the catalogs.");
                return 1;
            }
            return 0;
        }

        private static string Describe(PoEntry e)
            => (e.Context != null ? "[" + e.Context + "] " : "") + "\"" + e.Id.Replace("\n", "\\n") + "\""
               + (e.References.Count > 0 ? " (" + e.References[0] + ")" : "");

        /// <summary>
        /// The text of a source file. A file without a byte order mark that isn't valid UTF-8 is
        /// read as Latin-1, as the compilers read the old VB files saved in the Windows code page.
        /// </summary>
        internal static string ReadSource(string path)
        {
            var bytes = File.ReadAllBytes(path);
            try
            {
                return new System.Text.UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            }
            catch (System.Text.DecoderFallbackException)
            {
                return System.Text.Encoding.Latin1.GetString(bytes);
            }
        }

        private static PoFile NewTemplate(string domain)
        {
            var pot = new PoFile();
            pot.SetHeader("Project-Id-Version", "DWSIM " + domain);
            pot.SetHeader("MIME-Version", "1.0");
            pot.SetHeader("Content-Type", "text/plain; charset=UTF-8");
            pot.SetHeader("Content-Transfer-Encoding", "8bit");
            pot.Header.TranslatorComments.Add("Template of the DWSIM \"" + domain + "\" texts. Written by tools/DWSIM.L10n; don't edit it by hand.");
            return pot;
        }

        // ------------------------------------------------------------------------------------
        // merge
        // ------------------------------------------------------------------------------------

        /// <summary>
        /// Brings locales/&lt;language&gt;/&lt;domain&gt;.po up to date with the templates. The
        /// translations stay; a new text comes in empty; when the English text of a keyed entry
        /// changes, its translation stays and the entry becomes fuzzy; the translations whose text
        /// left the sources go to the end of the file as obsolete entries.
        /// </summary>
        public static int Merge(Config config, IList<string> onlyDomains, IList<string> languages, TextWriter output)
        {
            var langs = languages.Count > 0 ? languages.Select(Localization.L10n.Normalize).ToList() : config.Languages().ToList();
            foreach (var lang in langs)
            {
                foreach (var domain in Selected(config, onlyDomains))
                {
                    var templatePath = config.TemplatePath(domain.Name);
                    if (!File.Exists(templatePath))
                    {
                        output.WriteLine("{0}: run extract first ({1} is missing).", domain.Name, Glob.Relative(config.RootPath, templatePath));
                        return 2;
                    }
                    var template = PoFile.Load(templatePath);
                    var path = config.CatalogPath(lang, domain.Name);
                    var old = File.Exists(path) ? PoFile.Load(path) : null;
                    var merged = MergeOne(template, old, lang, domain.Name, out var added, out var fuzzied, out var obsoleted);
                    merged.Save(path);
                    output.WriteLine("{0,-8} {1,-12} {2} new, {3} fuzzy, {4} obsolete -> {5}", lang, domain.Name, added, fuzzied, obsoleted, Glob.Relative(config.RootPath, path));
                }
            }
            return 0;
        }

        public static PoFile MergeOne(PoFile template, PoFile old, string language, string domain, out int added, out int fuzzied, out int obsoleted)
        {
            added = fuzzied = obsoleted = 0;
            var result = new PoFile();
            if (old?.Header != null)
            {
                result.Header = old.Header;
                result.Header.Flags.Remove("fuzzy");
            }
            if (result.GetHeader("Project-Id-Version") == null) result.SetHeader("Project-Id-Version", "DWSIM " + domain);
            result.SetHeader("Language", language);
            result.SetHeader("MIME-Version", "1.0");
            result.SetHeader("Content-Type", "text/plain; charset=UTF-8");
            result.SetHeader("Content-Transfer-Encoding", "8bit");
            if (result.GetHeader("Plural-Forms") == null) result.SetHeader("Plural-Forms", DefaultPluralForms(language));
            var forms = PluralRule.FromHeader(result.GetHeader("Plural-Forms")).Count;

            var oldEntries = old?.Entries ?? new List<PoEntry>();
            var byKey = new Dictionary<string, PoEntry>(StringComparer.Ordinal);
            var byContext = new Dictionary<string, PoEntry>(StringComparer.Ordinal);
            foreach (var e in oldEntries)
            {
                byKey[e.LookupKey] = e;
                if (e.Context != null && !e.Obsolete) byContext[e.Context] = e;
            }
            var usedOld = new HashSet<PoEntry>();

            foreach (var t in template.Entries)
            {
                if (t.Obsolete) continue;
                var e = new PoEntry { Context = t.Context, Id = t.Id, IdPlural = t.IdPlural };
                e.References.AddRange(t.References);
                e.ExtractedComments.AddRange(t.ExtractedComments);
                e.Flags.AddRange(t.Flags);

                if (byKey.TryGetValue(t.LookupKey, out var same))
                {
                    usedOld.Add(same);
                    e.Strings.AddRange(same.Strings);
                    e.TranslatorComments.AddRange(same.TranslatorComments);
                    if (same.IsFuzzy) { e.SetFuzzy(true); e.PreviousId = same.PreviousId; }
                }
                else if (t.Context != null && byContext.TryGetValue(t.Context, out var moved) && moved.Strings.Any(s => s.Length > 0))
                {
                    // the English text of a keyed entry changed: keep the translation for review
                    usedOld.Add(moved);
                    e.Strings.AddRange(moved.Strings);
                    e.TranslatorComments.AddRange(moved.TranslatorComments);
                    e.PreviousId = moved.Id;
                    e.SetFuzzy(true);
                    fuzzied++;
                }
                else
                {
                    added++;
                }

                var wanted = e.IdPlural != null ? forms : 1;
                while (e.Strings.Count < wanted) e.Strings.Add("");
                if (e.Strings.Count > wanted) e.Strings.RemoveRange(wanted, e.Strings.Count - wanted);
                result.Entries.Add(e);
            }

            foreach (var e in oldEntries)
            {
                if (usedOld.Contains(e) || e.Strings.All(s => s.Length == 0)) continue;
                e.Obsolete = true;
                e.References.Clear();
                e.PreviousId = null;
                result.Entries.Add(e);
                obsoleted++;
            }
            return result;
        }

        /// <summary>The gettext plural rule of the common languages.</summary>
        public static string DefaultPluralForms(string language)
        {
            var lang = Localization.L10n.Normalize(language).Split('-')[0];
            switch (lang)
            {
                case "pt":
                case "fr":
                    return "nplurals=2; plural=(n > 1);";
                case "zh":
                case "ja":
                case "ko":
                case "id":
                case "vi":
                case "th":
                    return "nplurals=1; plural=0;";
                case "ru":
                case "uk":
                    return "nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);";
                case "pl":
                    return "nplurals=3; plural=(n==1 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);";
                case "cs":
                case "sk":
                    return "nplurals=3; plural=(n==1) ? 0 : (n>=2 && n<=4) ? 1 : 2;";
                default:
                    return "nplurals=2; plural=(n != 1);";
            }
        }

        // ------------------------------------------------------------------------------------
        // check
        // ------------------------------------------------------------------------------------

        public class CheckResult
        {
            public string Language = "";
            public string Domain = "";
            public int Total, Translated, Fuzzy, Missing, Extra;
            public List<string> Errors = new List<string>();
            public List<string> Warnings = new List<string>();
            public double Coverage => Total == 0 ? 1 : (double)Translated / Total;
        }

        /// <summary>
        /// Counts the translated, fuzzy and missing entries of each catalog, and finds the errors:
        /// files that don't parse and translations whose placeholders differ from the English text.
        /// The glossary of the language (locales/glossary.&lt;language&gt;.tsv) adds warnings.
        /// Returns 2 when there are errors, 1 when requireComplete is set and an entry is missing,
        /// and 0 otherwise.
        /// </summary>
        public static int Check(Config config, IList<string> onlyDomains, IList<string> languages, bool requireComplete, bool verbose, TextWriter output)
        {
            var results = new List<CheckResult>();
            var langs = languages.Count > 0 ? languages.Select(Localization.L10n.Normalize).ToList() : config.Languages().ToList();
            foreach (var lang in langs)
            {
                var glossary = Glossary.Load(Path.Combine(config.LocalesPath, "glossary." + lang + ".tsv"));
                foreach (var domain in Selected(config, onlyDomains))
                {
                    var r = new CheckResult { Language = lang, Domain = domain.Name };
                    results.Add(r);
                    var templatePath = config.TemplatePath(domain.Name);
                    if (!File.Exists(templatePath))
                    {
                        r.Errors.Add(Glob.Relative(config.RootPath, templatePath) + " is missing; run extract.");
                        continue;
                    }
                    PoFile template, po = null;
                    try { template = PoFile.Load(templatePath); }
                    catch (FormatException ex) { r.Errors.Add(ex.Message); continue; }
                    var path = config.CatalogPath(lang, domain.Name);
                    if (File.Exists(path))
                    {
                        try { po = PoFile.Load(path); }
                        catch (FormatException ex) { r.Errors.Add(ex.Message); continue; }
                    }
                    CheckOne(template, po, glossary, r);
                }
            }

            output.WriteLine("{0,-8} {1,-12} {2,15} {3,8} {4,6} {5,8} {6,6} {7,8} {8,8}", "language", "domain", "translated", "coverage", "fuzzy", "missing", "extra", "errors", "glossary");
            foreach (var r in results)
                output.WriteLine("{0,-8} {1,-12} {2,15} {3,8} {4,6} {5,8} {6,6} {7,8} {8,8}", r.Language, r.Domain,
                    r.Translated + "/" + r.Total, (r.Coverage * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %",
                    r.Fuzzy, r.Missing, r.Extra, r.Errors.Count, r.Warnings.Count);
            foreach (var r in results.Where(r => r.Errors.Count > 0))
                foreach (var e in r.Errors) output.WriteLine("error: {0}/{1}: {2}", r.Language, r.Domain, e);
            if (verbose)
                foreach (var r in results)
                    foreach (var w in r.Warnings) output.WriteLine("glossary: {0}/{1}: {2}", r.Language, r.Domain, w);

            if (results.Any(r => r.Errors.Count > 0)) return 2;
            if (requireComplete && results.Any(r => r.Missing > 0 || r.Fuzzy > 0)) return 1;
            return 0;
        }

        public static void CheckOne(PoFile template, PoFile po, Glossary glossary, CheckResult r)
        {
            var entries = new Dictionary<string, PoEntry>(StringComparer.Ordinal);
            if (po != null)
                foreach (var e in po.Entries.Where(e => !e.Obsolete)) entries[e.LookupKey] = e;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in template.Entries.Where(e => !e.Obsolete))
            {
                keys.Add(t.LookupKey);
                r.Total++;
                if (!entries.TryGetValue(t.LookupKey, out var e) || e.Strings.All(s => s.Length == 0)) { r.Missing++; continue; }
                if (e.IsFuzzy) r.Fuzzy++;
                else if (e.IsTranslated) r.Translated++;
                else r.Missing++;

                var english = Placeholders(t.Id);
                if (t.IdPlural != null) english.UnionWith(Placeholders(t.IdPlural));
                for (var i = 0; i < e.Strings.Count; i++)
                {
                    var s = e.Strings[i];
                    if (s.Length == 0) continue;
                    var translated = Placeholders(s);
                    // a plural form may leave out the count ("one file" for {0} = 1)
                    var ok = t.IdPlural != null ? translated.IsSubsetOf(english) : translated.SetEquals(english);
                    if (!ok)
                        r.Errors.Add("the placeholders of \"" + Short(s) + "\" (" + string.Join(" ", translated.Select(p => "{" + p + "}")) +
                            ") don't match those of \"" + Short(t.Id) + "\" (" + string.Join(" ", english.Select(p => "{" + p + "}")) + ")");
                    if (Unbalanced(s)) r.Errors.Add("\"" + Short(s) + "\" has a brace that doesn't close");
                }
                if (glossary != null && e.IsTranslated)
                    r.Warnings.AddRange(glossary.Check(t.Id, e.Translation));
            }
            r.Extra = entries.Keys.Count(k => !keys.Contains(k));
        }

        internal static SortedSet<int> Placeholders(string text)
        {
            var set = new SortedSet<int>();
            foreach (Match m in Placeholder.Matches(text)) set.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            return set;
        }

        private static bool Unbalanced(string text)
        {
            // "{{" and "}}" are literal braces; any other brace belongs to a placeholder
            var t = text.Replace("{{", "").Replace("}}", "");
            var depth = 0;
            foreach (var c in t)
            {
                if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth < 0) return true; }
            }
            return depth != 0;
        }

        private static string Short(string s)
        {
            s = s.Replace("\n", "\\n");
            return s.Length > 60 ? s.Substring(0, 57) + "..." : s;
        }

        internal static IEnumerable<DomainConfig> Selected(Config config, IList<string> only)
        {
            if (only.Count == 0) return config.Domains;
            var unknown = only.Where(d => !config.Domains.Any(x => string.Equals(x.Name, d, StringComparison.OrdinalIgnoreCase))).ToList();
            if (unknown.Count > 0) throw new ArgumentException("Unknown domain: " + string.Join(", ", unknown));
            return config.Domains.Where(d => only.Any(o => string.Equals(o, d.Name, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
