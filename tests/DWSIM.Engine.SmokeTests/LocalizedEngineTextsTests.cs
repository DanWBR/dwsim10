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
using DWSIM.Automation.FluentAPI;
using DWSIM.Localization;
using NUnit.Framework;
using FluentFlowsheet = DWSIM.Automation.FluentAPI.Flowsheet;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// The engine reads its log messages, object names and property names by key. When the interface
    /// language has a catalog in locales/, these texts come from the catalog, and a report may still ask
    /// for English.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class LocalizedEngineTextsTests
    {
        [OneTimeSetUp]
        public void Setup()
        {
            DWSIM.GlobalSettings.Settings.AutomationMode = true;
            DWSIM.GlobalSettings.Settings.InspectorEnabled = false;
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "locales", "pt-BR", "engine.po"))) dir = dir.Parent;
            if (dir == null) Assert.Ignore("The test doesn't run inside the repository.");
            L10n.SetFolders(new[] { Path.Combine(dir.FullName, "locales") });
            L10n.SetLanguage("pt-BR");
        }

        [OneTimeTearDown]
        public void Reset()
        {
            L10n.SetFolders(Array.Empty<string>());
            L10n.SetLanguage("en");
        }

        [Test]
        public void TheFlowsheetTranslatesItsKeys()
        {
            var fs = FluentFlowsheet.Create("l10n").WithCompounds("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var fb = (DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner;

            Assert.That(fb.GetTranslatedString("PROP_MS_0"), Is.EqualTo("Temperatura"));
            Assert.That(fb.GetTranslatedString("PROP_MS_0", "en"), Is.EqualTo("Temperature"));
            Assert.That(fb.GetTranslatedString("PROP_MS_0", ""), Is.EqualTo("Temperatura"));
            // a key that the resources don't have comes back as it is
            Assert.That(fb.GetTranslatedString("not a key"), Is.EqualTo("not a key"));
        }

        [Test]
        public void TheThermodynamicsAndUnitOperationsTranslateTheirKeys()
        {
            Assert.That(DWSIM.UnitOperations.ResMan.GetLocalString("ADJ_Desc"), Is.EqualTo("Bloco lógico para controle de uma variável no fluxograma"));
            Assert.That(DWSIM.Thermodynamics.Calculator.GetLocalString("DescBOPP"), Does.StartWith("Um pacote de propriedades simplificado"));
        }
    }
}
