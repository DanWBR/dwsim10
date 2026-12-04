//    The l10n.json file: where the sources and the catalogs of each domain are.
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

namespace DWSIM.Tools.L10n
{
    /// <summary>A method whose string arguments are texts of the interface.</summary>
    public class CallSpec
    {
        /// <summary>The method, with or without its class ("L10n.T", "CreateAndAddLabelRow").</summary>
        public string Name { get; set; } = "";

        /// <summary>The positions of the text arguments, from 0.</summary>
        public List<int> Args { get; set; } = new List<int> { 0 };

        /// <summary>"text" (default), "plural" (singular, plural) or "key" (key, English text).</summary>
        public string Kind { get; set; } = "text";

        /// <summary>
        /// The positions of the arguments that hold lists of texts, such as the options of a drop-down
        /// (<c>new List&lt;string&gt; { "Molar", "Mass" }</c>): every literal inside them is a text.
        /// </summary>
        public List<int> ListArgs { get; set; } = new List<int>();
    }

    /// <summary>
    /// A .resx file whose entries the code reads by key. The key of an entry in the catalogs is
    /// "&lt;prefix&gt;/&lt;name&gt;", so that two files may use the same name for different texts.
    /// </summary>
    public class ResxSource
    {
        /// <summary>The English .resx file, relative to the root.</summary>
        public string Path { get; set; } = "";

        /// <summary>The prefix of the keys; the file name up to its first dot when it is empty.</summary>
        public string Prefix { get; set; } = "";

        public string KeyPrefix => Prefix.Length > 0 ? Prefix : System.IO.Path.GetFileName(Path).Split('.')[0];
    }

    public class DomainConfig
    {
        public string Name { get; set; } = "";

        /// <summary>The globs of the C#, VB and AXAML files, relative to the root.</summary>
        public List<string> Sources { get; set; } = new List<string>();

        public List<string> Exclude { get; set; } = new List<string>();

        /// <summary>
        /// The globs of the source files, relative to the root, whose every literal is a text: the
        /// classes that only return the options of the drop-downs.
        /// </summary>
        public List<string> LiteralFiles { get; set; } = new List<string>();

        /// <summary>
        /// The members whose declaration returns a text in this domain only, beside the ones of
        /// the whole file (see Config.TextMembers): the report sections name themselves with a
        /// DisplayName, a member that other domains use for data.
        /// </summary>
        public List<string> TextMembers { get; set; } = new List<string>();

        /// <summary>
        /// The script, relative to the root, that writes the template of a domain whose texts this
        /// tool can't read (the GDScript of the 3D window). When it is set, extract leaves the
        /// template alone, and merge and check work on it as on any other.
        /// </summary>
        public string TemplateTool { get; set; } = "";

        /// <summary>The English .resx files whose entries the code reads by key.</summary>
        public List<ResxSource> Resx { get; set; } = new List<ResxSource>();

        /// <summary>
        /// The globs, relative to the root, of the .resx files of WinForms forms and controls. The
        /// tool reads the neutral file of each form and the English one beside it (Form1.en.resx),
        /// whose entries win, and takes the texts of the controls (Text, ToolTipText, HeaderText,
        /// the tooltips): the texts the form shows when the interface is in English.
        /// </summary>
        public List<string> FormResx { get; set; } = new List<string>();

        /// <summary>
        /// Templates of other catalogs, relative to the root, whose entries this domain leaves out:
        /// the classic interface reads most of its keys from the engine catalog, and a text that
        /// is already there doesn't need a second translation.
        /// </summary>
        public List<string> SkipTemplates { get; set; } = new List<string>();
    }

    public class Config
    {
        /// <summary>A copy of the settings with more members whose declaration returns a text.</summary>
        public Config WithTextMembers(IEnumerable<string> members)
        {
            var copy = (Config)MemberwiseClone();
            copy.TextMembers = TextMembers.Concat(members).Distinct(StringComparer.Ordinal).ToList();
            return copy;
        }

        /// <summary>The folder the other paths start from, relative to the l10n.json file.</summary>
        public string Root { get; set; } = "..";

        /// <summary>The folder of the language folders, relative to the root.</summary>
        public string Locales { get; set; } = "locales";

        public List<DomainConfig> Domains { get; set; } = new List<DomainConfig>();

        public List<CallSpec> Calls { get; set; } = new List<CallSpec>();

        /// <summary>
        /// The methods whose literal argument is the key of a text and not a text, such as
        /// resources.GetString("Label1.Text"): when a text argument of a call is one of these, the
        /// scan doesn't report it as a text built at run time.
        /// </summary>
        public List<string> Lookups { get; set; } = new List<string>();

        /// <summary>The properties whose assignment to a literal is a text ("Text", "Header").</summary>
        public List<string> Properties { get; set; } = new List<string>();

        /// <summary>
        /// The properties whose declaration returns a text: C# <c>DisplayText =&gt; "..."</c>,
        /// <c>{ get { return "..."; } }</c> or <c>{ get; } = "..."</c>, and VB <c>Property DisplayText
        /// As String</c> with <c>Return "..."</c> in its getter (the menu texts of the extensions).
        /// </summary>
        public List<string> TextMembers { get; set; } = new List<string>();

        /// <summary>The AXAML attributes that hold texts ("Text", "ToolTip.Tip").</summary>
        public List<string> XamlAttributes { get; set; } = new List<string>();

        /// <summary>The AXAML elements whose inner text is a text ("TextBlock", "Run").</summary>
        public List<string> XamlTextElements { get; set; } = new List<string>();

        /// <summary>The globs, relative to the root, that every domain leaves out.</summary>
        public List<string> Exclude { get; set; } = new List<string> { "**/bin/**", "**/obj/**" };

        // resolved paths
        public string RootPath { get; private set; } = "";
        public string LocalesPath => Path.Combine(RootPath, Locales);
        public string TemplatesPath => Path.Combine(LocalesPath, "templates");

        public static Config Load(string path)
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            var config = JsonSerializer.Deserialize<Config>(File.ReadAllText(path), options)
                ?? throw new InvalidDataException(path + " is empty.");
            var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
            config.RootPath = Path.GetFullPath(Path.Combine(dir, config.Root));
            foreach (var d in config.Domains)
                if (string.IsNullOrWhiteSpace(d.Name)) throw new InvalidDataException(path + ": a domain doesn't have a name.");
            return config;
        }

        /// <summary>The language folders that exist under the locales folder.</summary>
        public IEnumerable<string> Languages()
        {
            if (!Directory.Exists(LocalesPath)) yield break;
            foreach (var dir in Directory.GetDirectories(LocalesPath))
            {
                var name = Path.GetFileName(dir);
                if (!string.Equals(name, "templates", StringComparison.OrdinalIgnoreCase)) yield return name;
            }
        }

        public string TemplatePath(string domain) => Path.Combine(TemplatesPath, domain + ".pot");

        public string CatalogPath(string language, string domain) => Path.Combine(LocalesPath, language, domain + ".po");
    }
}
