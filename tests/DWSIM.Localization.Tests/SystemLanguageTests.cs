//    Tests for the choice of the interface language from the language of the system.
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

using NUnit.Framework;

namespace DWSIM.Localization.Tests
{
    [TestFixture]
    public class SystemLanguageTests
    {
        private static readonly string[] Shipped = { "en", "de", "es", "pt-BR", "zh-CN", "zh-TW", "qps" };

        [TestCase("pt-BR", "pt-BR")]
        [TestCase("pt_BR", "pt-BR")]
        [TestCase("pt-PT", "pt-BR")]
        [TestCase("es-MX", "es")]
        [TestCase("es-ES", "es")]
        [TestCase("de-AT", "de")]
        [TestCase("de", "de")]
        [TestCase("zh-CN", "zh-CN")]
        [TestCase("zh-Hans-CN", "zh-CN")]
        [TestCase("zh-SG", "zh-CN")]
        [TestCase("zh-TW", "zh-TW")]
        [TestCase("zh-HK", "zh-TW")]
        [TestCase("zh-MO", "zh-TW")]
        [TestCase("zh-Hant-HK", "zh-TW")]
        [TestCase("zh-Hant", "zh-TW")]
        [TestCase("zh-Hans", "zh-CN")]
        [TestCase("zh", "zh-CN")]
        [TestCase("en-GB", "en")]
        [TestCase("fr-FR", "en")]
        [TestCase("", "en")]
        public void ASystemCultureGetsTheLanguageItsUsersRead(string culture, string expected)
        {
            Assert.That(L10n.Match(culture, Shipped), Is.EqualTo(expected));
        }

        [Test]
        public void TheSimplifiedCatalogDoesNotServeTraditionalChinese()
        {
            var simplifiedOnly = new[] { "en", "pt-BR", "zh-CN" };
            Assert.That(L10n.Match("zh-TW", simplifiedOnly), Is.EqualTo("en"));
            Assert.That(L10n.Match("zh-CN", new[] { "en", "zh-TW" }), Is.EqualTo("en"));
        }

        [Test]
        public void ThePseudoLanguageIsNeverTheSystemLanguage()
        {
            Assert.That(L10n.Match("qps", Shipped), Is.EqualTo("en"));
        }

        [Test]
        public void TheSystemLanguageIsOneOfTheAvailableLanguages()
        {
            Assert.That(L10n.AvailableLanguages(), Does.Contain(L10n.SystemLanguage()));
        }
    }
}
