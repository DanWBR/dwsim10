//    Tests for the catalogs in locales/ and for the seed and skipTemplates of tools/DWSIM.L10n.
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
using DWSIM.Tools.L10n;
using NUnit.Framework;

namespace DWSIM.Localization.Tests
{
    [TestFixture]
    [NonParallelizable]
    public class ShippedCatalogTests
    {
        private static string RepositoryRoot()
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "locales", "l10n.json"))) dir = dir.Parent;
            if (dir == null) Assert.Ignore("The test doesn't run inside the repository.");
            return dir.FullName;
        }

        [TearDown]
        public void Reset()
        {
            L10n.SetFolders(Array.Empty<string>());
            L10n.SetLanguage("en");
        }

        [Test]
        public void EveryCatalogParsesAndKeepsThePlaceholders()
        {
            var config = Config.Load(Path.Combine(RepositoryRoot(), "locales", "l10n.json"));
            var checkedCatalogs = 0;
            foreach (var lang in config.Languages())
            {
                foreach (var domain in config.Domains)
                {
                    var path = config.CatalogPath(lang, domain.Name);
                    if (!File.Exists(path)) continue;
                    var r = new Commands.CheckResult();
                    Commands.CheckOne(PoFile.Load(config.TemplatePath(domain.Name)), PoFile.Load(path), null, r);
                    Assert.That(r.Errors, Is.Empty, lang + "/" + domain.Name);
                    Assert.That(r.Extra, Is.EqualTo(0), lang + "/" + domain.Name + ": run merge");
                    checkedCatalogs++;
                }
            }
            Assert.That(checkedCatalogs, Is.GreaterThan(0));
        }

        [Test]
        public void TheEngineKeysReadThePortugueseCatalog()
        {
            var root = RepositoryRoot();
            var po = PoFile.Load(Path.Combine(root, "locales", "pt-BR", "engine.po"));
            L10n.SetFolders(new[] { Path.Combine(root, "locales") });
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.LoadErrors, Is.Empty);

            foreach (var prefix in new[] { "Strings/", "Properties/", "Thermodynamics/", "UnitOperations/" })
            {
                var e = po.Entries.First(x => !x.Obsolete && x.IsTranslated && x.Context != null && x.Context.StartsWith(prefix, StringComparison.Ordinal) && x.Translation != x.Id);
                Assert.That(L10n.Key(e.Context, e.Id), Is.EqualTo(e.Translation), e.Context);
                // the reports may ask for English while the interface is in Portuguese
                Assert.That(L10n.For("en").Key(e.Context, e.Id), Is.EqualTo(e.Id), e.Context);
            }
        }

        [Test]
        public void TheSeedTakesOnlyTranslationsThatFit()
        {
            Assert.That(Seeder.Fit("Pressure", " Pressão "), Is.EqualTo("Pressão"));
            Assert.That(Seeder.Fit("Pressure ", "Pressão "), Is.EqualTo("Pressão "));
            Assert.That(Seeder.Fit("Pressure", "Pressure"), Is.Null);
            Assert.That(Seeder.Fit("Stream {0}", "Corrente"), Is.Null);
            Assert.That(Seeder.Fit("Stream {0}", "Corrente {0}"), Is.EqualTo("Corrente {0}"));
        }

        [Test]
        public void ExtractLeavesATemplateThatAnotherScriptWrites()
        {
            var dir = Path.Combine(Path.GetTempPath(), "l10n-tool-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "locales", "templates"));
            try
            {
                var pot = "msgid \"\"\nmsgstr \"\"\n\"Project-Id-Version: DWSIM 3D\\n\"\n\nmsgid \"Walk\"\nmsgstr \"\"\n";
                File.WriteAllText(Path.Combine(dir, "locales", "templates", "viewer3d.pot"), pot);
                File.WriteAllText(Path.Combine(dir, "l10n.json"),
                    "{ \"root\": \".\", \"locales\": \"locales\", \"domains\": [ { \"name\": \"viewer3d\", \"templateTool\": \"make_pot.py\" } ] }");
                var config = Config.Load(Path.Combine(dir, "l10n.json"));
                var output = new StringWriter();
                Assert.That(Commands.Extract(config, new List<string>(), output), Is.EqualTo(0));
                Assert.That(output.ToString(), Does.Contain("make_pot.py"));
                Assert.That(File.ReadAllText(config.TemplatePath("viewer3d")), Is.EqualTo(pot));

                Assert.That(Commands.Merge(config, new List<string>(), new List<string> { "pt-BR" }, TextWriter.Null), Is.EqualTo(0));
                Assert.That(PoFile.Load(config.CatalogPath("pt-BR", "viewer3d")).Entries.Select(e => e.Id), Does.Contain("Walk"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void ExtractCheckFindsAnOutdatedTemplate()
        {
            var dir = Path.Combine(Path.GetTempPath(), "l10n-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "src"));
            try
            {
                File.WriteAllText(Path.Combine(dir, "src", "A.cs"), "class A { string a = L10n.T(\"Pressure\"); string b = L10n.T(\"Walk\"); }");
                File.WriteAllText(Path.Combine(dir, "l10n.json"),
                    "{ \"root\": \".\", \"locales\": \"locales\", \"calls\": [ { \"name\": \"L10n.T\" } ], \"domains\": [ { \"name\": \"app\", \"sources\": [ \"src/*.cs\" ] } ] }");
                var config = Config.Load(Path.Combine(dir, "l10n.json"));
                Assert.That(Commands.Extract(config, new List<string>(), TextWriter.Null), Is.EqualTo(0));
                Assert.That(Commands.Extract(config, new List<string>(), TextWriter.Null, false, true), Is.EqualTo(0));

                // a new text in the sources, and one that left them
                File.WriteAllText(Path.Combine(dir, "src", "A.cs"), "class A { string a = L10n.T(\"Pressure\"); string c = L10n.T(\"Run\"); }");
                var output = new StringWriter();
                Assert.That(Commands.Extract(config, new List<string>(), output, false, true), Is.EqualTo(1));
                Assert.That(output.ToString(), Does.Contain("not in the template: \"Run\""));
                Assert.That(output.ToString(), Does.Contain("no longer in the sources: \"Walk\""));
                // the check doesn't write the template
                Assert.That(PoFile.Load(config.TemplatePath("app")).Entries.Select(e => e.Id), Does.Contain("Walk"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void SeedAndSkipTemplates()
        {
            var dir = Path.Combine(Path.GetTempPath(), "l10n-seed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string Resx(params string[] pairs)
                {
                    var data = string.Concat(Enumerable.Range(0, pairs.Length / 2).Select(i =>
                        "<data name=\"" + pairs[2 * i] + "\" xml:space=\"preserve\"><value>" + pairs[2 * i + 1] + "</value></data>"));
                    return "<?xml version=\"1.0\" encoding=\"utf-8\"?><root>" + data + "</root>";
                }
                File.WriteAllText(Path.Combine(dir, "Strings.en.resx"), Resx("Shared", "Pressure", "Own", "Temperature", "Same", "Mass Flow"));
                File.WriteAllText(Path.Combine(dir, "Strings.pt.resx"), Resx("Shared", "Pressão", "Own", "EnergyFlow da Temperatura", "Same", "Mass Flow"));
                File.WriteAllText(Path.Combine(dir, "other.pot"), "msgctxt \"Strings/Shared\"\nmsgid \"Pressure\"\nmsgstr \"\"\n");
                File.WriteAllText(Path.Combine(dir, "l10n.json"),
                    "{ \"root\": \".\", \"locales\": \"locales\", \"domains\": [ { \"name\": \"ui\", " +
                    "\"resx\": [ { \"path\": \"Strings.en.resx\", \"prefix\": \"Strings\" } ], \"skipTemplates\": [ \"other.pot\" ] } ] }");
                File.WriteAllText(Path.Combine(dir, "legacy.json"),
                    "{ \"languages\": { \"pt-BR\": { \"files\": [ { \"path\": \"Strings.pt.resx\", \"prefix\": \"Strings\" } ], " +
                    "\"replace\": [ [ \"EnergyFlow\", \"Energia\" ] ] } } }");

                var config = Config.Load(Path.Combine(dir, "l10n.json"));
                Assert.That(Commands.Extract(config, new List<string>(), TextWriter.Null), Is.EqualTo(0));
                var pot = PoFile.Load(config.TemplatePath("ui"));
                Assert.That(pot.Entries.Select(e => e.Context), Is.EquivalentTo(new[] { "Strings/Own", "Strings/Same" }));

                Assert.That(Seeder.Seed(config, Path.Combine(dir, "legacy.json"), new List<string>(), new List<string>(), TextWriter.Null), Is.EqualTo(0));
                var po = PoFile.Load(config.CatalogPath("pt-BR", "ui")).Entries.ToDictionary(e => e.Context);
                Assert.That(po["Strings/Own"].Translation, Is.EqualTo("Energia da Temperatura"));
                Assert.That(po["Strings/Own"].IsFuzzy, Is.True);
                Assert.That(po["Strings/Same"].Translation, Is.EqualTo(""));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
