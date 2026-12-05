//    Tests for the .po reader, the plural rules and the translators.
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
using System.Threading;
using NUnit.Framework;

namespace DWSIM.Localization.Tests
{
    [TestFixture]
    public class PoFileTests
    {
        private const string Sample =
@"# Portuguese translation of DWSIM.
msgid """"
msgstr """"
""Language: pt-BR\n""
""Plural-Forms: nplurals=2; plural=(n > 1);\n""

# a note of the translator
#. a note of the extractor
#: ui/A.cs ui/B.axaml
#, fuzzy, csharp-format
#| msgid ""Old {0}""
msgid ""New {0}""
msgstr ""Novo {0}""

msgctxt ""Strings/CalculatingWith""
msgid """"
""Calculating '{0}'\n""
""with \""{1}\""...""
msgstr ""Calculando '{0}'\ncom \""{1}\""...""

msgid ""One file""
msgid_plural ""{0} files""
msgstr[0] ""Um arquivo""
msgstr[1] ""{0} arquivos""

#~ msgid ""Gone""
#~ msgstr ""Sumiu""
";

        [Test]
        public void ParsesEveryPartOfAnEntry()
        {
            var po = PoFile.Parse(Sample);
            Assert.That(po.GetHeader("Language"), Is.EqualTo("pt-BR"));
            Assert.That(po.Entries, Has.Count.EqualTo(4));

            var fuzzy = po.Entries[0];
            Assert.That(fuzzy.Id, Is.EqualTo("New {0}"));
            Assert.That(fuzzy.Translation, Is.EqualTo("Novo {0}"));
            Assert.That(fuzzy.IsFuzzy, Is.True);
            Assert.That(fuzzy.IsTranslated, Is.False);
            Assert.That(fuzzy.Flags, Does.Contain("csharp-format"));
            Assert.That(fuzzy.PreviousId, Is.EqualTo("Old {0}"));
            Assert.That(fuzzy.References, Is.EqualTo(new[] { "ui/A.cs", "ui/B.axaml" }));
            Assert.That(fuzzy.TranslatorComments, Is.EqualTo(new[] { "a note of the translator" }));
            Assert.That(fuzzy.ExtractedComments, Is.EqualTo(new[] { "a note of the extractor" }));

            var keyed = po.Entries[1];
            Assert.That(keyed.Context, Is.EqualTo("Strings/CalculatingWith"));
            Assert.That(keyed.Id, Is.EqualTo("Calculating '{0}'\nwith \"{1}\"..."));
            Assert.That(keyed.Translation, Is.EqualTo("Calculando '{0}'\ncom \"{1}\"..."));

            var plural = po.Entries[2];
            Assert.That(plural.IdPlural, Is.EqualTo("{0} files"));
            Assert.That(plural.Strings, Is.EqualTo(new[] { "Um arquivo", "{0} arquivos" }));

            Assert.That(po.Entries[3].Obsolete, Is.True);
            Assert.That(po.Entries[3].Translation, Is.EqualTo("Sumiu"));
        }

        [Test]
        public void WritesWhatItReads()
        {
            var first = PoFile.Parse(Sample);
            var text = first.ToText();
            var second = PoFile.Parse(text);
            Assert.That(second.ToText(), Is.EqualTo(text));
            Assert.That(second.Entries.Select(e => e.LookupKey), Is.EqualTo(first.Entries.Select(e => e.LookupKey)));
            Assert.That(second.Entries[1].Translation, Is.EqualTo(first.Entries[1].Translation));
            Assert.That(text, Does.Contain("#~ msgid \"Gone\""));
        }

        [Test]
        public void ReportsTheLineOfAnError()
        {
            var ex = Assert.Throws<FormatException>(() => PoFile.Parse("msgid \"a\"\nmsgstr \"b\"\n\nmsgfoo \"c\"\n"));
            Assert.That(ex.Message, Does.Contain("line 4"));
        }

        [Test]
        public void SetsAndReplacesHeaderFields()
        {
            var po = new PoFile();
            po.SetHeader("Language", "pt");
            po.SetHeader("Language", "pt-BR");
            po.SetHeader("MIME-Version", "1.0");
            Assert.That(po.GetHeader("Language"), Is.EqualTo("pt-BR"));
            Assert.That(po.Header.Translation, Is.EqualTo("Language: pt-BR\nMIME-Version: 1.0\n"));
        }
    }

    [TestFixture]
    public class PluralRuleTests
    {
        [Test]
        public void PortugueseUsesTheSingularForZeroAndOne()
        {
            var rule = PluralRule.FromHeader("nplurals=2; plural=(n > 1);");
            Assert.That(new[] { 0, 1, 2, 10 }.Select(n => rule.Evaluate(n)), Is.EqualTo(new[] { 0, 0, 1, 1 }));
        }

        [Test]
        public void RussianHasThreeForms()
        {
            var rule = PluralRule.FromHeader("nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);");
            Assert.That(new[] { 1, 2, 5, 11, 12, 21, 22, 25, 111 }.Select(n => rule.Evaluate(n)),
                Is.EqualTo(new[] { 0, 1, 2, 2, 2, 0, 1, 2, 2 }));
        }

        [Test]
        public void ChineseHasOneForm()
        {
            var rule = PluralRule.FromHeader("nplurals=1; plural=0;");
            Assert.That(rule.Evaluate(5), Is.EqualTo(0));
        }

        [Test]
        public void AMissingRuleIsEnglish()
        {
            Assert.That(PluralRule.FromHeader(null).Evaluate(1), Is.EqualTo(0));
            Assert.That(PluralRule.FromHeader("").Evaluate(2), Is.EqualTo(1));
        }

        [Test]
        public void AnInvalidRuleFailsWhenItIsRead()
        {
            Assert.Throws<FormatException>(() => PluralRule.FromHeader("nplurals=2; plural=(n > ;"));
        }
    }

    [TestFixture]
    public class PseudoLocaleTests
    {
        [Test]
        public void AccentsTheLettersAndPadsTheText()
        {
            Assert.That(PseudoLocale.Transform("Temperature"), Is.EqualTo("[Ţéɱþéŕàţüŕé ~~~~]"));
        }

        [Test]
        public void KeepsPlaceholdersMarkupAndAccessKeys()
        {
            var t = PseudoLocale.Transform("&Save {0:N2} <b>now</b>");
            Assert.That(t, Does.Contain("&S"));
            Assert.That(t, Does.Contain("{0:N2}"));
            Assert.That(t, Does.Contain("<b>"));
            Assert.That(t, Does.Contain("</b>"));
            Assert.That(string.Format(t.Replace("{0:N2}", "{0}"), 1), Does.Contain("1"));
        }

        [Test]
        public void TheTwoAlphabetsHaveTheSameLength()
        {
            var plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
            var t = PseudoLocale.Transform(plain);
            Assert.That(t.Substring(1, plain.Length).Distinct().Count(), Is.EqualTo(plain.Length));
        }
    }

    [TestFixture]
    [NonParallelizable]
    public class L10nTests
    {
        private string _root;
        private string _user;
        private CultureInfo _culture;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "dwsim-l10n-" + Guid.NewGuid().ToString("N"));
            _user = Path.Combine(_root, "user");
            _culture = Thread.CurrentThread.CurrentCulture;

            Write("app/pt-BR/ui.po", "msgid \"Pressure\"\nmsgstr \"Pressão\"\n\n" +
                                     "#, fuzzy\nmsgid \"Flash\"\nmsgstr \"Flash errado\"\n\n" +
                                     "msgid \"Empty\"\nmsgstr \"\"\n\n" +
                                     "msgctxt \"Strings/Saving\"\nmsgid \"Saving...\"\nmsgstr \"Salvando...\"\n\n" +
                                     "msgid \"Stream {0} at {1:N1} K\"\nmsgstr \"Corrente {0} a {1:N1} K\"\n\n" +
                                     "msgid \"Broken {0}\"\nmsgstr \"Quebrado {1}\"\n\n" +
                                     "msgid \"One object\"\nmsgid_plural \"{0} objects\"\nmsgstr[0] \"Um objeto\"\nmsgstr[1] \"{0} objetos\"\n");
            Write("app/pt-BR/header.po", "msgid \"\"\nmsgstr \"Plural-Forms: nplurals=2; plural=(n > 1);\\n\"\n");
            Write("app/pt/ui.po", "msgid \"Temperature\"\nmsgstr \"Temperatura\"\n\nmsgid \"Pressure\"\nmsgstr \"Pressão (pt)\"\n");
            Write("app/templates/ui.pot", "msgid \"Pressure\"\nmsgstr \"\"\n\nmsgctxt \"Strings/Saving\"\nmsgid \"Saving...\"\nmsgstr \"\"\n");
            Write("user/pt_BR/fix.po", "msgid \"Temperature\"\nmsgstr \"Temperatura (usuário)\"\n");
            L10n.SetFolders(new[] { Path.Combine(_root, "app"), _user });
        }

        [TearDown]
        public void TearDown()
        {
            Thread.CurrentThread.CurrentCulture = _culture;
            L10n.SetLanguage("en");
            L10n.SetFolders(new string[0]);
            try { Directory.Delete(_root, true); } catch (IOException) { }
        }

        private void Write(string rel, string text)
        {
            var path = Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        [Test]
        public void EnglishLeavesEveryTextAsItIs()
        {
            L10n.SetLanguage("en");
            Assert.That(L10n.Current.IsSource, Is.True);
            Assert.That(L10n.T("Pressure"), Is.EqualTo("Pressure"));
            Assert.That(L10n.Key("Strings/Saving", "Saving..."), Is.EqualTo("Saving..."));
        }

        [Test]
        public void TheExactLanguageWinsOverItsBaseLanguage()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.T("Pressure"), Is.EqualTo("Pressão"));
        }

        [Test]
        public void TheLaterFolderWinsOverTheEarlierOne()
        {
            // the user's pt_BR folder corrects the application's pt catalog
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.T("Temperature"), Is.EqualTo("Temperatura (usuário)"));
            Assert.That(L10n.For("pt").T("Temperature"), Is.EqualTo("Temperatura"));
        }

        [Test]
        public void FuzzyEmptyAndUnknownTextsStayInEnglish()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.T("Flash"), Is.EqualTo("Flash"));
            Assert.That(L10n.T("Empty"), Is.EqualTo("Empty"));
            Assert.That(L10n.T("Never seen"), Is.EqualTo("Never seen"));
            Assert.That(L10n.TryTranslate("Never seen", out _), Is.False);
        }

        [Test]
        public void TheCatalogsKnowTheirOwnTranslations()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.IsTranslation("Pressão"), Is.True);
            Assert.That(L10n.IsTranslation("Pressure"), Is.False);
            Assert.That(L10n.IsTranslation("Flash"), Is.False);
        }

        [Test]
        public void KeysFindTheirEntryAndFallBackToTheEnglishText()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.Key("Strings/Saving", "Saving..."), Is.EqualTo("Salvando..."));
            Assert.That(L10n.Key("Strings/Missing", "Missing"), Is.EqualTo("Missing"));
            Assert.That(L10n.Key("Strings/Missing", null), Is.EqualTo("Strings/Missing"));
        }

        [Test]
        public void FormatsWithTheCultureOfTheNumbersAndNotWithTheLanguage()
        {
            L10n.SetLanguage("pt-BR");
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.That(L10n.T("Stream {0} at {1:N1} K", "S1", 300.5), Is.EqualTo("Corrente S1 a 300.5 K"));
        }

        [Test]
        public void ABrokenTranslationFallsBackToTheEnglishFormat()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.T("Broken {0}", "x"), Is.EqualTo("Broken x"));
        }

        [Test]
        public void PluralsFollowTheRuleOfTheLanguage()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.N("One object", "{0} objects", 1, 1), Is.EqualTo("Um objeto"));
            Assert.That(L10n.N("One object", "{0} objects", 3, 3), Is.EqualTo("3 objetos"));
            L10n.SetLanguage("en");
            Assert.That(L10n.N("One object", "{0} objects", 0, 0), Is.EqualTo("0 objects"));
        }

        [Test]
        public void ThePseudoLanguageMarksOnlyTheTextsOfTheTemplates()
        {
            L10n.SetLanguage(L10n.PseudoLanguage);
            Assert.That(L10n.T("Pressure"), Is.EqualTo(PseudoLocale.Transform("Pressure")));
            Assert.That(L10n.Key("Strings/Saving", "Saving..."), Is.EqualTo(PseudoLocale.Transform("Saving...")));
            Assert.That(L10n.T("Built at run time"), Is.EqualTo("Built at run time"));
        }

        [Test]
        public void ListsTheLanguagesWithCatalogs()
        {
            Assert.That(L10n.AvailableLanguages(), Is.EqualTo(new[] { "en", "pt", "pt-BR" }));
        }

        [Test]
        public void TheCatalogsOfOtherProgramsStayOut()
        {
            // the 3D window has its own translation of a text that DWSIM translates too, and a
            // language that only the 3D window has
            Write("app/pt-BR/viewer3d.po", "msgid \"Pressure\"\nmsgstr \"Pressão (3D)\"\n\nmsgid \"Walk\"\nmsgstr \"Caminhar\"\n");
            Write("app/fr/viewer3d.po", "msgid \"Walk\"\nmsgstr \"Marcher\"\n");
            L10n.SetFolders(new[] { Path.Combine(_root, "app"), _user });
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.T("Pressure"), Is.EqualTo("Pressão"));
            Assert.That(L10n.T("Walk"), Is.EqualTo("Walk"));
            Assert.That(L10n.AvailableLanguages(), Is.EqualTo(new[] { "en", "pt", "pt-BR" }));
        }

        [Test]
        public void AMachineTranslationIsNamedWithANotice()
        {
            // the German catalog says that a language model wrote it; the Brazilian one doesn't
            Write("app/de/engine.po", "msgid \"\"\nmsgstr \"\"\n\"Language: de\\n\"\n\"X-Translation-Review: machine\\n\"\n\nmsgid \"Pressure\"\nmsgstr \"Druck\"\n");
            Write("app/pt-BR/zz.po", "msgid \"machine translation\"\nmsgstr \"tradução automática\"\n");
            L10n.SetFolders(new[] { Path.Combine(_root, "app") });
            Assert.That(L10n.IsMachineTranslation("de"), Is.True);
            Assert.That(L10n.IsMachineTranslation("pt-BR"), Is.False);
            Assert.That(L10n.IsMachineTranslation("en"), Is.False);
            // the machine translation is still used: it isn't fuzzy
            Assert.That(L10n.For("de").T("Pressure"), Is.EqualTo("Druck"));
            L10n.SetLanguage("pt-BR");
            Assert.That(L10n.LanguageName("de"), Is.EqualTo("Deutsch (tradução automática)"));
            Assert.That(L10n.LanguageName("pt-BR"), Is.EqualTo("Português (Brasil)"));
        }

        [Test]
        public void NormalizesLanguageCodes()
        {
            Assert.That(L10n.Normalize("pt_br"), Is.EqualTo("pt-BR"));
            Assert.That(L10n.Normalize("ZH-hans-cn"), Is.EqualTo("zh-Hans-CN"));
            Assert.That(L10n.Normalize(""), Is.EqualTo("en"));
            Assert.That(L10n.FallbackChain("zh_Hans_CN"), Is.EqualTo(new[] { "zh-Hans-CN", "zh-Hans", "zh" }));
        }

        [Test]
        public void AFileThatDoesNotParseIsReportedAndSkipped()
        {
            Write("app/de/bad.po", "msgid \"a\"\nmsgfoo \"b\"\n");
            Write("app/de/good.po", "msgid \"Pressure\"\nmsgstr \"Druck\"\n");
            L10n.SetFolders(new[] { Path.Combine(_root, "app") });
            L10n.LoadErrors.Clear();
            Assert.That(L10n.For("de").T("Pressure"), Is.EqualTo("Druck"));
            Assert.That(L10n.LoadErrors.Single(), Does.Contain("bad.po"));
        }
    }
}
