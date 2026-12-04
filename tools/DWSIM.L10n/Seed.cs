//    The seed command: fills the catalogs from the translations of the old .resx files.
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
using System.Text.Json;
using System.Text.RegularExpressions;
using DWSIM.Localization;

namespace DWSIM.Tools.L10n
{
    /// <summary>A translated .resx file and the prefix of its keys in the catalogs.</summary>
    public class LegacyFile
    {
        /// <summary>The file, relative to the legacy JSON file.</summary>
        public string Path { get; set; } = "";

        public string Prefix { get; set; } = "";
    }

    public class LegacyLanguage
    {
        public List<LegacyFile> Files { get; set; } = new List<LegacyFile>();

        /// <summary>
        /// Whole-word replacements, as [from, to] pairs, applied to every old translation before it
        /// is used. They undo the global replaces that left English words in the old texts.
        /// </summary>
        public List<List<string>> Replace { get; set; } = new List<List<string>>();
    }

    /// <summary>
    /// The legacy JSON file: for each language, the old .resx files that hold its translations.
    /// It names files outside the repository, so it isn't kept in it.
    /// </summary>
    public class LegacyConfig
    {
        public Dictionary<string, LegacyLanguage> Languages { get; set; } = new Dictionary<string, LegacyLanguage>();

        public string BasePath { get; private set; } = "";

        public static LegacyConfig Load(string path)
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            var legacy = JsonSerializer.Deserialize<LegacyConfig>(File.ReadAllText(path), options)
                ?? throw new InvalidDataException(path + " is empty.");
            legacy.BasePath = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? ".";
            return legacy;
        }

        /// <summary>The old translations of a language, by "&lt;prefix&gt;/&lt;name&gt;".</summary>
        public Dictionary<string, string> Read(LegacyLanguage language)
        {
            var replace = language.Replace
                .Where(p => p.Count == 2 && p[0].Length > 0)
                .Select(p => new KeyValuePair<Regex, string>(new Regex(@"\b" + Regex.Escape(p[0]) + @"\b"), p[1]))
                .ToList();
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in language.Files)
            {
                var path = System.IO.Path.Combine(BasePath, f.Path);
                if (!File.Exists(path)) throw new FileNotFoundException("The legacy file " + f.Path + " doesn't exist.");
                foreach (var t in SourceScanner.ScanResx(path))
                {
                    var text = t.Id;
                    foreach (var r in replace) text = r.Key.Replace(text, r.Value);
                    values[f.Prefix + "/" + t.Context] = text;
                }
            }
            return values;
        }
    }

    public static class Seeder
    {
        public const string SeedComment = "seeded from the old .resx translation";

        /// <summary>
        /// Fills the empty entries of the catalogs of each language that the legacy file lists.
        /// A keyed entry takes the old translation of its key; an entry without a key takes the
        /// translation of a keyed entry with the same English text. Every seeded entry is fuzzy,
        /// so it reaches the interface only after a translator reviews it. An old translation is
        /// left out when it is the English text itself or when its placeholders differ.
        /// </summary>
        public static int Seed(Config config, string legacyPath, IList<string> onlyDomains, IList<string> languages, TextWriter output)
        {
            var legacy = LegacyConfig.Load(legacyPath);
            var domains = Commands.Selected(config, onlyDomains).ToList();
            foreach (var pair in legacy.Languages)
            {
                var lang = Localization.L10n.Normalize(pair.Key);
                if (languages.Count > 0 && !languages.Any(l => Localization.L10n.Normalize(l) == lang)) continue;
                var old = legacy.Read(pair.Value);

                var catalogs = new List<KeyValuePair<DomainConfig, PoFile>>();
                foreach (var domain in domains)
                {
                    var templatePath = config.TemplatePath(domain.Name);
                    if (!File.Exists(templatePath))
                    {
                        output.WriteLine("{0}: run extract first ({1} is missing).", domain.Name, Glob.Relative(config.RootPath, templatePath));
                        return 2;
                    }
                    var path = config.CatalogPath(lang, domain.Name);
                    var po = Commands.MergeOne(PoFile.Load(templatePath), File.Exists(path) ? PoFile.Load(path) : null, lang, domain.Name, out _, out _, out _);
                    catalogs.Add(new KeyValuePair<DomainConfig, PoFile>(domain, po));
                }

                // the keyed entries, and what each English text became
                var byEnglish = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
                var keyed = new Dictionary<string, int>();
                foreach (var c in catalogs)
                {
                    var n = 0;
                    foreach (var e in c.Value.Entries.Where(e => !e.Obsolete && e.Context != null && e.IdPlural == null))
                    {
                        if (IsEmpty(e) && old.TryGetValue(e.Context, out var text))
                        {
                            text = Fit(e.Id, text);
                            if (text != null)
                            {
                                e.Strings.Clear();
                                e.Strings.Add(text);
                                e.SetFuzzy(true);
                                if (!e.TranslatorComments.Contains(SeedComment)) e.TranslatorComments.Add(SeedComment);
                                n++;
                            }
                        }
                        if (!IsEmpty(e))
                        {
                            if (!byEnglish.TryGetValue(e.Id, out var counts)) byEnglish[e.Id] = counts = new Dictionary<string, int>(StringComparer.Ordinal);
                            counts.TryGetValue(e.Translation, out var k);
                            counts[e.Translation] = k + 1;
                        }
                    }
                    keyed[c.Key.Name] = n;
                }

                foreach (var c in catalogs)
                {
                    var n = 0;
                    foreach (var e in c.Value.Entries.Where(e => !e.Obsolete && e.Context == null && e.IdPlural == null && IsEmpty(e)))
                    {
                        if (!byEnglish.TryGetValue(e.Id, out var counts)) continue;
                        var text = Fit(e.Id, counts.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key);
                        if (text == null) continue;
                        e.Strings.Clear();
                        e.Strings.Add(text);
                        e.SetFuzzy(true);
                        e.TranslatorComments.Add(SeedComment);
                        n++;
                    }
                    var path = config.CatalogPath(lang, c.Key.Name);
                    c.Value.Save(path);
                    output.WriteLine("{0,-8} {1,-12} {2} keyed and {3} other entries seeded -> {4}", lang, c.Key.Name, keyed[c.Key.Name], n, Glob.Relative(config.RootPath, path));
                }
            }
            return 0;
        }

        private static bool IsEmpty(PoEntry e) => e.Strings.All(s => s.Length == 0);

        /// <summary>The old translation as the catalog takes it, or null when it doesn't fit.</summary>
        public static string Fit(string english, string translation)
        {
            if (english.Trim() == english) translation = translation.Trim();
            if (translation.Length == 0) return null;
            if (string.Equals(translation, english, StringComparison.Ordinal)) return null;
            if (!Commands.Placeholders(translation).SetEquals(Commands.Placeholders(english))) return null;
            return translation;
        }
    }
}
