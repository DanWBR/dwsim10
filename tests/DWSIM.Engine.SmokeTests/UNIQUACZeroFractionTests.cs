//    UNIQUAC with compounds at zero mole fraction, and compound JSON files exported from a database.
//    Copyright 2026 Daniel Wagner Oliveira de Medeiros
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
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Interfaces.Enums;
using DWSIM.Thermodynamics.BaseClasses;
using DWSIM.Thermodynamics.PropertyPackages;
using NUnit.Framework;
using FluentFlowsheet = DWSIM.Automation.FluentAPI.Flowsheet;
using PPNames = DWSIM.Automation.FluentAPI.PropertyPackages;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// If a UNIQUAC mixture lists a compound that isn't present, its combinatorial term must take the
    /// infinite-dilution value: fi/teta is 0/0 at x = 0, and the NaN it gave made the T-VF flash return
    /// P = NaN near the dew point. A compound JSON exported from a database must keep its OriginalDB,
    /// because that flag decides whether the liquid density equation is read in kmol/m3 or in kg/m3.
    /// </summary>
    [TestFixture]
    public class UNIQUACZeroFractionTests
    {
        private const double T = 422.0388889; // 300 F

        [OneTimeSetUp]
        public void Setup()
        {
            DWSIM.GlobalSettings.Settings.AutomationMode = true;
            DWSIM.GlobalSettings.Settings.InspectorEnabled = false;
            DWSIM.GlobalSettings.Settings.CultureInfo = "en";
        }

        private static PropertyPackage MekTolueneWater(out string[] names)
        {
            var fs = FluentFlowsheet.Create("UNIQUACZero").WithCompounds("Methyl ethyl ketone", "Toluene", "Water")
                .WithPropertyPackage(PPNames.UNIQUAC);
            fs.AddMaterialStream("S1");
            var ms = (DWSIM.Thermodynamics.Streams.MaterialStream)fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "S1");
            var pp = (PropertyPackage)fs.Inner.PropertyPackages.Values.First();
            pp.CurrentMaterialStream = ms;
            names = pp.RET_VNAMES();
            return pp;
        }

        private static double[] Feed(string[] names, double water)
        {
            var z = names.Select(n => n == "Water" ? water : 0.5).ToArray();
            var s = z.Sum();
            return z.Select(v => v / s).ToArray();
        }

        [Test]
        public void AnAbsentCompoundGetsItsInfiniteDilutionFugacity()
        {
            var pp = MekTolueneWater(out var names);

            var atZero = pp.DW_CalcFugCoeff(Feed(names, 0.0), T, 500000.0, State.Liquid);
            var nearZero = pp.DW_CalcFugCoeff(Feed(names, 1e-12), T, 500000.0, State.Liquid);

            for (int i = 0; i < names.Length; i++)
            {
                TestContext.WriteLine("{0}: phiL(x=0) {1:G8}, phiL(x=1e-12) {2:G8}", names[i], atZero[i], nearZero[i]);
                Assert.That(double.IsNaN(atZero[i]) || double.IsInfinity(atZero[i]), Is.False, names[i]);
                Assert.That(atZero[i], Is.EqualTo(nearZero[i]).Within(1e-6).Percent, names[i]);
            }
        }

        [TestCase(0.99)]
        [TestCase(1.0)]
        public void TheDewSideTVFlashConvergesWithAnAbsentCompound(double vf)
        {
            var pp = MekTolueneWater(out var names);

            var r0 = pp.CalculateEquilibrium(FlashCalculationType.TemperatureVaporFraction, T, vf, Feed(names, 0.0), null, 0.0);
            var r1 = pp.CalculateEquilibrium(FlashCalculationType.TemperatureVaporFraction, T, vf, Feed(names, 1e-10), null, 0.0);

            TestContext.WriteLine("VF {0}: P(x_water=0) {1:F1} Pa, P(x_water=1e-10) {2:F1} Pa", vf, r0.CalculatedPressure, r1.CalculatedPressure);
            Assert.That(r0.CalculatedPressure.HasValue && !double.IsNaN(r0.CalculatedPressure.Value), Is.True);
            Assert.That(r0.CalculatedPressure.Value, Is.EqualTo(r1.CalculatedPressure.Value).Within(0.01).Percent);
        }

        [Test]
        public void AJsonExportedFromChemSepKeepsItsLiquidDensity()
        {
            var lib = FluentFlowsheet.Create("JsonExport").WithCompounds("Toluene").WithPropertyPackage(PPNames.Raoult);
            var toluene = (ConstantProperties)lib.Inner.SelectedCompounds["Toluene"];
            Assume.That(toluene.OriginalDB, Is.EqualTo("ChemSep"));

            var tag = Guid.NewGuid().ToString("N").Substring(0, 8);
            var exported = Newtonsoft.Json.JsonConvert.DeserializeObject<ConstantProperties>(Newtonsoft.Json.JsonConvert.SerializeObject(toluene));
            exported.Name = "Toluene-" + tag;
            exported.CAS_Number = "108-88-3-" + tag;
            var withOrigin = Path.Combine(Path.GetTempPath(), "toluene-" + tag + ".json");
            File.WriteAllText(withOrigin, Newtonsoft.Json.JsonConvert.SerializeObject(exported));

            var blank = Newtonsoft.Json.JsonConvert.DeserializeObject<ConstantProperties>(Newtonsoft.Json.JsonConvert.SerializeObject(exported));
            blank.Name = "Toluene-blank-" + tag;
            blank.CAS_Number = "108-88-3-blank-" + tag;
            blank.OriginalDB = null;
            var withoutOrigin = Path.Combine(Path.GetTempPath(), "toluene-blank-" + tag + ".json");
            File.WriteAllText(withoutOrigin, Newtonsoft.Json.JsonConvert.SerializeObject(blank));

            try
            {
                var fs = FluentFlowsheet.Create("JsonImport").WithCompounds("Toluene")
                    .WithCompoundFromJson(withOrigin).WithCompoundFromJson(withoutOrigin)
                    .WithPropertyPackage(PPNames.Raoult);
                var pp = (PropertyPackage)fs.Inner.PropertyPackages.Values.First();

                var clone = fs.Inner.SelectedCompounds[exported.Name];
                Assert.That(clone.OriginalDB, Is.EqualTo("ChemSep"));
                Assert.That(clone.CurrentDB, Is.EqualTo("User"));
                Assert.That(fs.Inner.SelectedCompounds[blank.Name].OriginalDB, Is.EqualTo("User"));

                var rhoLib = pp.AUX_LIQDENSi(fs.Inner.SelectedCompounds["Toluene"], 298.15);
                var rhoClone = pp.AUX_LIQDENSi(clone, 298.15);
                TestContext.WriteLine("liquid density at 298.15 K: library {0:F2}, imported {1:F2} kg/m3", rhoLib, rhoClone);
                Assert.That(rhoClone, Is.EqualTo(rhoLib).Within(1e-9).Percent);
                Assert.That(rhoLib, Is.InRange(850.0, 880.0));
            }
            finally
            {
                File.Delete(withOrigin);
                File.Delete(withoutOrigin);
            }
        }
    }
}
