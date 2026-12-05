//    Tests for the language setting of the interface.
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
using System.IO;
using NUnit.Framework;

namespace DWSIM.GlobalSettings.Tests
{
    [TestFixture]
    [NonParallelizable]
    public class UILanguageTests
    {
        private string _path;
        private string _saved;
        private bool _savedFollows;

        [SetUp]
        public void SetUp()
        {
            _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".ini");
            _saved = Settings.UILanguage;
            _savedFollows = Settings.UILanguageFollowsSystem;
        }

        [TearDown]
        public void TearDown()
        {
            Settings.UILanguage = _saved;
            Settings.UILanguageFollowsSystem = _savedFollows;
            if (File.Exists(_path)) File.Delete(_path);
        }

        private string Load(params string[] lines)
        {
            File.WriteAllText(_path, string.Join(Environment.NewLine, lines));
            Settings.LoadSettings(_path);
            return Settings.UILanguage;
        }

        [Test]
        public void TheOldNamesReadAndWriteTheSameValue()
        {
            Settings.CultureInfo = "pt-BR";
            Assert.That(Settings.UILanguage, Is.EqualTo("pt-BR"));
            Assert.That(Settings.CurrentCulture, Is.EqualTo("pt-BR"));
            Settings.CurrentCulture = "es";
            Assert.That(Settings.UILanguage, Is.EqualTo("es"));
            Assert.That(Settings.CultureInfo, Is.EqualTo("es"));
        }

        [Test]
        public void AFileOfAnOlderVersionKeepsItsLanguage()
        {
            Assert.That(Load("[Localization]", "CultureInfo = pt-BR"), Is.EqualTo("pt-BR"));
        }

        [Test]
        public void AFileWithoutALanguageIsEnglish()
        {
            Assert.That(Load("[Misc]", "EnableParallelProcessing = True"), Is.EqualTo("en"));
        }

        [Test]
        public void AnOlderVersionThatChangedTheLanguageLastWins()
        {
            Assert.That(Load("[Localization]", "UILanguage = pt-BR", "CultureInfo = de"), Is.EqualTo("de"));
        }

        [Test]
        public void AFileWithoutALanguageFollowsTheSystem()
        {
            Load("[Misc]", "EnableParallelProcessing = True");
            Assert.That(Settings.UILanguageFollowsSystem, Is.True);
        }

        [Test]
        public void TheEnglishOfAnOlderVersionFollowsTheSystem()
        {
            Load("[Localization]", "CultureInfo = en-US");
            Assert.That(Settings.UILanguageFollowsSystem, Is.True);
        }

        [Test]
        public void AnotherLanguageOfAnOlderVersionIsAChoice()
        {
            Load("[Localization]", "CultureInfo = pt-BR");
            Assert.That(Settings.UILanguageFollowsSystem, Is.False);
        }

        [Test]
        public void AChosenEnglishStaysChosen()
        {
            Assert.That(Load("[Localization]", "UILanguage = en", "CultureInfo = en", "FollowSystemLanguage = False"), Is.EqualTo("en"));
            Assert.That(Settings.UILanguageFollowsSystem, Is.False);
        }

        [Test]
        public void ALanguageThatAnOlderVersionChangedLastIsAChoice()
        {
            Load("[Localization]", "UILanguage = pt-BR", "CultureInfo = de", "FollowSystemLanguage = True");
            Assert.That(Settings.UILanguageFollowsSystem, Is.False);
        }

        [Test]
        public void SavingKeepsTheChoiceToFollowTheSystem()
        {
            Load("[Localization]", "CultureInfo = en");
            Settings.UILanguage = "es";
            Settings.UILanguageFollowsSystem = true;
            Settings.SaveSettings(_path);
            Assert.That(Load(File.ReadAllLines(_path)), Is.EqualTo("es"));
            Assert.That(Settings.UILanguageFollowsSystem, Is.True);
            Settings.UILanguageFollowsSystem = false;
            Settings.SaveSettings(_path);
            Load(File.ReadAllLines(_path));
            Assert.That(Settings.UILanguageFollowsSystem, Is.False);
        }

        [Test]
        public void SavingWritesBothKeys()
        {
            Load("[Localization]", "CultureInfo = en");
            Settings.UILanguage = "pt-BR";
            Settings.SaveSettings(_path);
            var source = new IniConfigSource(_path);
            Assert.That(source.Configs["Localization"].Get("UILanguage"), Is.EqualTo("pt-BR"));
            Assert.That(source.Configs["Localization"].Get("CultureInfo"), Is.EqualTo("pt-BR"));
            Assert.That(Load(File.ReadAllLines(_path)), Is.EqualTo("pt-BR"));
        }
    }
}
