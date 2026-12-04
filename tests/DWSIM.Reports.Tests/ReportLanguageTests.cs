using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DWSIM.Localization;
using NUnit.Framework;

namespace DWSIM.Reports.Tests
{
    /// <summary>The language of a report, apart from the language of the interface.</summary>
    [TestFixture]
    public class ReportLanguageTests
    {
        string root;
        List<string> folders;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "dwsim-report-l10n-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "pt-BR"));
            File.WriteAllText(Path.Combine(root, "pt-BR", "reports.po"),
                "msgid \"\"\nmsgstr \"Plural-Forms: nplurals=2; plural=(n > 1);\\n\"\n\n" +
                "msgid \"Contents\"\nmsgstr \"Sumário\"\n\n" +
                "msgid \"Rev. {0}\"\nmsgstr \"Rev. {0}\"\n\n" +
                "msgid \"One stream\"\nmsgid_plural \"{0} streams\"\nmsgstr[0] \"Uma corrente\"\nmsgstr[1] \"{0} correntes\"\n");
            folders = L10n.Folders.ToList();
            L10n.SetFolders(new[] { root });
            L10n.SetLanguage("en");
        }

        [TearDown]
        public void TearDown()
        {
            L10n.SetLanguage("en");
            L10n.SetFolders(folders);
            try { Directory.Delete(root, true); } catch (IOException) { }
        }

        [Test]
        public void AScopeTranslatesTheTextsOfTheReportOnly()
        {
            using (ReportL10n.Use("pt-BR"))
            {
                Assert.That(ReportL10n.Language, Is.EqualTo("pt-BR"));
                Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Sumário"));
                Assert.That(ReportL10n.N("One stream", "{0} streams", 3, 3), Is.EqualTo("3 correntes"));
                Assert.That(L10n.T("Contents"), Is.EqualTo("Contents"), "the interface stays in English");
            }
            Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Contents"), "the scope ended");
        }

        [Test]
        public void OutsideAScopeTheReportFollowsTheInterface()
        {
            L10n.SetLanguage("pt-BR");
            Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Sumário"));
            using (ReportL10n.Use("en")) Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Contents"));
            using (ReportL10n.Use("")) Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Sumário"), "an empty language is the one of the interface");
            Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Sumário"));
        }

        [Test]
        public void ScopesNestAndStayOnTheirThread()
        {
            using (ReportL10n.Use("pt-BR"))
            {
                using (ReportL10n.Use("en")) Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Contents"));
                Assert.That(ReportL10n.T("Contents"), Is.EqualTo("Sumário"), "the outer scope is back");
                var other = Task.Run(() => ReportL10n.T("Contents")).Result;
                Assert.That(other, Is.EqualTo("Contents"), "another thread follows the interface");
            }
        }

        [Test]
        public void TheListHasEnglishTheCatalogsAndTheLanguageOfTheReport()
        {
            var list = ReportL10n.Languages("");
            Assert.That(list.Select(l => l.Code), Is.EqualTo(new[] { "en", "pt-BR" }));
            Assert.That(list[1].Name, Does.StartWith("Português"));

            list = ReportL10n.Languages("de");
            Assert.That(list.Select(l => l.Code), Is.EqualTo(new[] { "en", "pt-BR", "de" }), "a report keeps a language that this computer doesn't have");
            Assert.That(ReportL10n.IndexOf(list, "de"), Is.EqualTo(2));
            Assert.That(ReportL10n.IndexOf(list, "PT-br"), Is.EqualTo(1));
        }

        [Test]
        public void ANewReportStartsWithTheInterfaceLanguage()
        {
            var list = ReportL10n.Languages("");
            Assert.That(ReportL10n.DefaultLanguage, Is.EqualTo("en"));
            L10n.SetLanguage("pt-BR");
            Assert.That(ReportL10n.DefaultLanguage, Is.EqualTo("pt-BR"));
            Assert.That(ReportL10n.IndexOf(list, ""), Is.EqualTo(1));
            L10n.SetLanguage(L10n.PseudoLanguage);
            Assert.That(ReportL10n.DefaultLanguage, Is.EqualTo("en"), "the pseudo-language only marks the interface");
        }
    }
}
