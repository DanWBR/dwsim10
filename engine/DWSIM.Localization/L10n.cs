//    The entry point of the translations: the language of the interface and the catalog folders.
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
using System.Text;

namespace DWSIM.Localization
{
    /// <summary>
    /// The translations of the interface. The code writes its texts in English and passes them
    /// through <see cref="T(string)"/>; the strings that the code reads by key go through
    /// <see cref="Key"/>.
    /// <para>
    /// The catalogs live in <c>locales/&lt;language&gt;/&lt;domain&gt;.po</c> under each catalog
    /// folder: the <c>locales</c> folder next to the application, the folders that extensions add
    /// with <see cref="AddFolder"/>, and <c>%APPDATA%/DWSIM/locales</c>, in that order. When two
    /// folders carry the same entry, the later folder wins, so that the user can try a corrected
    /// file without reinstalling DWSIM. The templates (<c>locales/templates/*.pot</c>) feed the
    /// pseudo-language <see cref="PseudoLanguage"/>.
    /// </para>
    /// <para>
    /// The language changes only the texts. It doesn't change the culture of the numbers, and the
    /// host applies it once at start: a change of language takes effect when DWSIM restarts.
    /// </para>
    /// </summary>
    public static class L10n
    {
        /// <summary>The language of the source texts.</summary>
        public const string SourceLanguage = "en";

        /// <summary>The pseudo-language that marks every text that goes through the catalogs.</summary>
        public const string PseudoLanguage = "qps";

        private const string TemplatesFolder = "templates";

        /// <summary>
        /// The domains of other programs whose catalogs live beside the ones of DWSIM, so that the
        /// same merge, check and glossary cover them, but which DWSIM doesn't read: the 3D window
        /// (Godot) reads locales/&lt;language&gt;/viewer3d.po itself. Its texts and their
        /// translations would otherwise take the place of DWSIM's ones.
        /// </summary>
        public static readonly IReadOnlyCollection<string> OtherPrograms = new[] { "viewer3d" };

        private static readonly object _lock = new object();
        private static readonly List<string> _folders = new List<string>();
        private static readonly Dictionary<string, Translator> _cache = new Dictionary<string, Translator>(StringComparer.OrdinalIgnoreCase);
        private static string _userFolder;
        private static bool _defaultsAdded;
        private static Translator _current = new Translator(SourceLanguage, null);

        /// <summary>The translator of the interface language.</summary>
        public static Translator Current => _current;

        /// <summary>The language of the interface ("en" until the host sets it).</summary>
        public static string Language => _current.Language;

        /// <summary>The errors of the catalogs of the current folders that could not be read (the file and the reason).</summary>
        public static IList<string> LoadErrors { get; } = new List<string>();

        /// <summary>
        /// Sets the language of the interface. An empty code means English; an unknown code gives
        /// English texts too, because no catalog matches it.
        /// </summary>
        public static void SetLanguage(string language)
        {
            _current = For(language);
        }

        /// <summary>
        /// The translator of any language, for the texts that don't follow the interface (a report
        /// in English while the interface is in Portuguese).
        /// </summary>
        public static Translator For(string language)
        {
            language = Normalize(language);
            lock (_lock)
            {
                Translator t;
                if (_cache.TryGetValue(language, out t)) return t;
                t = new Translator(language, LoadChain(language));
                _cache[language] = t;
                return t;
            }
        }

        /// <summary>
        /// Adds a catalog folder (one that holds language folders), for an extension that ships its
        /// own catalogs. The folder wins over the application's folder and loses to the user's.
        /// </summary>
        public static void AddFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (_lock)
            {
                EnsureDefaults();
                var full = Path.GetFullPath(path);
                if (_folders.Any(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase))) return;
                _folders.Add(full);
                Reload();
            }
        }

        /// <summary>
        /// Uses only the given folders and forgets the default ones (the tests and the tools use it).
        /// The user's folder stays out unless it is in the list.
        /// </summary>
        public static void SetFolders(IEnumerable<string> folders)
        {
            lock (_lock)
            {
                _folders.Clear();
                _folders.AddRange(folders.Select(Path.GetFullPath));
                _userFolder = null;
                _defaultsAdded = true;
                Reload();
            }
        }

        /// <summary>The catalog folders, in the order they are read (the last one wins).</summary>
        public static IList<string> Folders
        {
            get
            {
                lock (_lock)
                {
                    EnsureDefaults();
                    var list = new List<string>(_folders);
                    if (_userFolder != null) list.Add(_userFolder);
                    return list;
                }
            }
        }

        /// <summary>The languages that have a catalog folder, English first.</summary>
        public static IList<string> AvailableLanguages()
        {
            var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in Folders)
            {
                if (!Directory.Exists(root)) continue;
                foreach (var dir in Directory.GetDirectories(root))
                {
                    var name = Path.GetFileName(dir);
                    if (string.Equals(name, TemplatesFolder, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Files(dir, "*.po").Any()) found.Add(Normalize(name));
                }
            }
            found.Remove(SourceLanguage);
            var list = new List<string> { SourceLanguage };
            list.AddRange(found);
            return list;
        }

        /// <summary>
        /// The language of the system when DWSIM has a catalog for it, or English. The hosts use it
        /// when the user hasn't chosen a language, so that DWSIM starts in the language of the system.
        /// </summary>
        public static string SystemLanguage()
        {
            return Match(SystemCulture(), AvailableLanguages());
        }

        /// <summary>
        /// The language among <paramref name="available"/> that a user of <paramref name="culture"/>
        /// reads: the same code or a broader one ("pt-BR", "de" for "de-AT"), then another variant of
        /// the same language ("pt-BR" for "pt-PT", "es" for "es-MX"). A Chinese variant serves
        /// only the cultures of its own script: zh-TW serves zh-HK and zh-Hant, and zh-CN serves zh-SG
        /// and zh-Hans. When nothing matches, the result is English.
        /// </summary>
        public static string Match(string culture, IEnumerable<string> available)
        {
            if (string.IsNullOrWhiteSpace(culture)) return SourceLanguage;
            var list = available.Select(Normalize)
                .Where(c => !string.Equals(c, PseudoLanguage, StringComparison.OrdinalIgnoreCase)).ToList();
            culture = Normalize(culture);
            foreach (var code in FallbackChain(culture))
                foreach (var a in list)
                    if (string.Equals(a, code, StringComparison.OrdinalIgnoreCase)) return a;
            var language = culture.Split('-')[0];
            foreach (var a in list)
                if (string.Equals(a.Split('-')[0], language, StringComparison.OrdinalIgnoreCase)
                    && (language != "zh" || IsTraditionalChinese(a) == IsTraditionalChinese(culture))) return a;
            return SourceLanguage;
        }

        /// <summary>True for the Chinese codes written in Traditional characters: zh-TW, zh-HK, zh-MO and zh-Hant.</summary>
        private static bool IsTraditionalChinese(string code)
        {
            return Normalize(code).Split('-').Skip(1).Any(p => p == "Hant" || p == "TW" || p == "HK" || p == "MO");
        }

        /// <summary>
        /// The display language of the user's system. On Windows it comes from the system and not
        /// from the culture of the thread, because the classic interface sets that one to English
        /// before it reads the settings. Elsewhere it comes from LC_ALL, LC_MESSAGES or LANG.
        /// </summary>
        private static string SystemCulture()
        {
            try
            {
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    return new CultureInfo(GetUserDefaultUILanguage()).Name;
            }
            catch (Exception) { }
            foreach (var variable in new[] { "LC_ALL", "LC_MESSAGES", "LANG" })
            {
                var value = Environment.GetEnvironmentVariable(variable);
                if (string.IsNullOrWhiteSpace(value)) continue;
                value = value.Split('.', '@')[0];
                return value == "C" || value == "POSIX" ? SourceLanguage : value;
            }
            return CultureInfo.CurrentUICulture.Name;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern ushort GetUserDefaultUILanguage();

        /// <summary>
        /// The header of a .po file that says how far its translations were reviewed. The value
        /// <see cref="MachineTranslation"/> marks the catalogs that a language model wrote and that
        /// nobody has reviewed yet: the language lists show them with a notice.
        /// </summary>
        public const string ReviewHeader = "X-Translation-Review";

        /// <summary>The value of <see cref="ReviewHeader"/> for a translation that a language model made.</summary>
        public const string MachineTranslation = "machine";

        private static readonly Dictionary<string, bool> _machine = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// True when a catalog of the language says, in its <see cref="ReviewHeader"/>, that a
        /// language model made it and nobody has reviewed it yet.
        /// </summary>
        public static bool IsMachineTranslation(string language)
        {
            language = Normalize(language);
            lock (_lock)
            {
                bool known;
                if (_machine.TryGetValue(language, out known)) return known;
                var machine = false;
                foreach (var root in Folders)
                    foreach (var dir in LanguageFolders(root, language))
                        foreach (var file in Files(dir, "*.po"))
                            if (string.Equals(ReadHeader(file, ReviewHeader), MachineTranslation, StringComparison.OrdinalIgnoreCase)) machine = true;
                _machine[language] = machine;
                return machine;
            }
        }

        /// <summary>
        /// The name of a language in that language ("Português (Brasil)", "English"), with a notice
        /// in the interface language when it is a machine translation.
        /// </summary>
        public static string LanguageName(string code)
        {
            if (string.Equals(code, PseudoLanguage, StringComparison.OrdinalIgnoreCase)) return "Pseudo-language (qps)";
            string name;
            try
            {
                var culture = CultureInfo.GetCultureInfo(code);
                name = culture.NativeName;
                name = string.IsNullOrEmpty(name) || name == code ? code : char.ToUpper(name[0], culture) + name.Substring(1);
            }
            catch (CultureNotFoundException) { name = code; }
            return IsMachineTranslation(code) ? name + " (" + L10n.T("machine translation") + ")" : name;
        }

        /// <summary>A field of the header of a .po file (its first entry), or null.</summary>
        private static string ReadHeader(string path, string name)
        {
            try
            {
                var sb = new StringBuilder();
                using (var reader = new StreamReader(path, Encoding.UTF8))
                {
                    string line;
                    var started = false;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Trim().Length == 0) { if (started) break; continue; }
                        started = true;
                        sb.AppendLine(line);
                    }
                }
                return PoFile.Parse(sb.ToString()).GetHeader(name)?.Trim();
            }
            catch (Exception) { return null; }
        }

        public static string T(string text) => _current.T(text);

        public static string T(string text, params object[] args) => _current.T(text, args);

        public static string Key(string key, string english) => _current.Key(key, english);

        public static string N(string singular, string plural, long n) => _current.N(singular, plural, n);

        public static string N(string singular, string plural, long n, params object[] args) => _current.N(singular, plural, n, args);

        public static bool TryTranslate(string text, out string translation) => _current.TryTranslate(text, out translation);

        /// <summary>True when the text is already the translation of another text (see <see cref="Translator.IsTranslation"/>).</summary>
        public static bool IsTranslation(string text) => _current.IsTranslation(text);

        /// <summary>"pt_BR" and "PT-br" become "pt-BR"; an empty code becomes "en".</summary>
        public static string Normalize(string language)
        {
            if (string.IsNullOrWhiteSpace(language)) return SourceLanguage;
            var parts = language.Trim().Replace('_', '-').Split('-');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i == 0) parts[i] = parts[i].ToLowerInvariant();
                else if (parts[i].Length == 2) parts[i] = parts[i].ToUpperInvariant();
                else if (parts[i].Length == 4) parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1).ToLowerInvariant();
            }
            return string.Join("-", parts);
        }

        /// <summary>"zh-Hans-CN" gives "zh-Hans-CN", "zh-Hans" and "zh".</summary>
        public static IList<string> FallbackChain(string language)
        {
            var chain = new List<string>();
            var parts = Normalize(language).Split('-');
            for (var n = parts.Length; n >= 1; n--)
                chain.Add(string.Join("-", parts.Take(n)));
            return chain;
        }

        private static void EnsureDefaults()
        {
            if (_defaultsAdded) return;
            _defaultsAdded = true;
            _folders.Insert(0, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "locales"));
            try
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (!string.IsNullOrEmpty(appData)) _userFolder = Path.Combine(appData, "DWSIM", "locales");
            }
            catch (Exception) { }
        }

        private static void Reload()
        {
            _cache.Clear();
            _machine.Clear();
            lock (LoadErrors) LoadErrors.Clear();
            var language = _current.Language;
            _current = new Translator(language, LoadChain(language));
            _cache[language] = _current;
        }

        private static IList<Catalog> LoadChain(string language)
        {
            EnsureDefaults();
            var roots = new List<string>(_folders);
            if (_userFolder != null) roots.Add(_userFolder);

            var chain = new List<Catalog>();
            if (string.Equals(language, PseudoLanguage, StringComparison.OrdinalIgnoreCase))
            {
                var templates = new List<PoFile>();
                foreach (var root in roots)
                    foreach (var file in Files(Path.Combine(root, TemplatesFolder), "*.pot"))
                    {
                        var po = Read(file);
                        if (po != null) templates.Add(po);
                    }
                chain.Add(PseudoLocale.FromTemplates(language, templates));
                return chain;
            }

            foreach (var code in FallbackChain(language))
            {
                var catalog = new Catalog(code);
                foreach (var root in roots)
                    foreach (var dir in LanguageFolders(root, code))
                        foreach (var file in Files(dir, "*.po"))
                        {
                            var po = Read(file);
                            if (po != null) catalog.Add(po);
                        }
                if (catalog.Count > 0) chain.Add(catalog);
            }
            return chain;
        }

        private static IEnumerable<string> LanguageFolders(string root, string code)
        {
            if (!Directory.Exists(root)) yield break;
            foreach (var dir in Directory.GetDirectories(root))
                if (string.Equals(Normalize(Path.GetFileName(dir)), code, StringComparison.OrdinalIgnoreCase))
                    yield return dir;
        }

        private static IEnumerable<string> Files(string dir, string pattern)
        {
            if (!Directory.Exists(dir)) return Enumerable.Empty<string>();
            var files = Directory.GetFiles(dir, pattern)
                .Where(f => !OtherPrograms.Contains(Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase))
                .ToArray();
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            return files;
        }

        private static PoFile Read(string path)
        {
            try
            {
                return PoFile.Load(path);
            }
            catch (Exception ex)
            {
                lock (LoadErrors) LoadErrors.Add(path + ": " + ex.Message);
                return null;
            }
        }
    }
}
