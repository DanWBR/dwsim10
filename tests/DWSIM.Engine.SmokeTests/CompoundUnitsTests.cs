//    Rescaling a database record's liquid density when it becomes a User compound.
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

using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Thermodynamics.BaseClasses;
using DWSIM.Thermodynamics.CompoundEditing;
using DWSIM.Thermodynamics.PropertyPackages;
using NUnit.Framework;
using FluentFlowsheet = DWSIM.Automation.FluentAPI.Flowsheet;
using PPNames = DWSIM.Automation.FluentAPI.PropertyPackages;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// If a ChemSep record is turned into a User compound (the classic Compound Creator does it on save),
    /// its liquid density equation must be rescaled from kmol/m3 to kg/m3, so that the property packages
    /// give the same density before and after.
    /// </summary>
    [TestFixture]
    public class CompoundUnitsTests
    {
        private static readonly double[] Temperatures = { 250.0, 300.0, 350.0, 420.0, 480.0 };

        [OneTimeSetUp]
        public void Setup()
        {
            DWSIM.GlobalSettings.Settings.AutomationMode = true;
            DWSIM.GlobalSettings.Settings.InspectorEnabled = false;
            DWSIM.GlobalSettings.Settings.CultureInfo = "en";
        }

        private static PropertyPackage Package(out FluentFlowsheet fs)
        {
            fs = FluentFlowsheet.Create("CompoundUnits").WithCompounds("Toluene", "Water", "Methyl ethyl ketone")
                .WithPropertyPackage(PPNames.Raoult);
            return (PropertyPackage)fs.Inner.PropertyPackages.Values.First();
        }

        [TestCase("Toluene")]
        [TestCase("Water")]
        [TestCase("Methyl ethyl ketone")]
        public void AChemSepRecordKeepsItsDensityAsAUserCompound(string name)
        {
            var pp = Package(out var fs);
            var record = (ConstantProperties)fs.Inner.SelectedCompounds[name];
            Assume.That(record.OriginalDB, Is.EqualTo("ChemSep"));

            var user = (ConstantProperties)record.Clone();
            Assert.That(CompoundUnits.ConvertToUserOrigin(user), Is.True);
            Assert.That(user.OriginalDB, Is.EqualTo("User"));
            Assert.That(user.CurrentDB, Is.EqualTo("User"));

            foreach (var T in Temperatures.Where(t => t < 0.95 * record.Critical_Temperature))
            {
                var before = pp.AUX_LIQDENSi(record, T);
                var after = pp.AUX_LIQDENSi(user, T);
                TestContext.WriteLine("{0} (eq {1}) at {2} K: {3:F3} -> {4:F3} kg/m3", name, record.LiquidDensityEquation, T, before, after);
                Assert.That(after, Is.EqualTo(before).Within(1e-9).Percent);
            }
        }

        [TestCase("1", 0.9, 0.0, 0.0, 0.0, 0.0)]
        [TestCase("100", 1.2, -1e-3, 1e-6, 0.0, 0.0)]
        [TestCase("101", 2.0, -50.0, 0.01, 1e-6, 2.0)]
        [TestCase("102", 0.5, 0.1, 1.0, 10.0, 0.0)]
        [TestCase("103", 9.0, 1.0, 100.0, 1.0, 0.0)]
        [TestCase("105", 0.89799, 0.27359, 591.75, 0.30006, 0.0)]
        [TestCase("106", 10.0, 0.3, 0.1, 0.01, 0.0)]
        [TestCase("116", 5.0, 3.0, 2.0, 1.0, 0.5)]
        [TestCase("16", 5.0, -100.0, 1.0, 1e-3, 0.0)]
        [TestCase("17", 5.0, 1.0, -1e-3, 0.0, 0.0)]
        [TestCase("119", -100.0, 2.0, -1e-3, 0.0, 0.1)]
        [TestCase("208", 1.0, 100.0, -10.0, 0.0, 0.0)]
        [TestCase("210", 1.0, -50.0, -1e-3, 0.0, 0.0)]
        public void EveryEquationFormGivesTheSameDensity(string eq, double a, double b, double c, double d, double e)
        {
            var pp = Package(out var fs);
            var record = (ConstantProperties)((ConstantProperties)fs.Inner.SelectedCompounds["Toluene"]).Clone();
            record.LiquidDensityEquation = eq;
            record.Liquid_Density_Const_A = a;
            record.Liquid_Density_Const_B = b;
            record.Liquid_Density_Const_C = c;
            record.Liquid_Density_Const_D = d;
            record.Liquid_Density_Const_E = e;

            var user = (ConstantProperties)record.Clone();
            Assert.That(CompoundUnits.ConvertToUserOrigin(user), Is.True);

            foreach (var T in Temperatures)
            {
                var before = pp.AUX_LIQDENSi(record, T);
                var after = pp.AUX_LIQDENSi(user, T);
                Assert.That(after, Is.EqualTo(before).Within(1e-9).Percent, $"eq {eq} at {T} K");
            }
        }

        [Test]
        public void OtherOriginsAndUserExpressionsAreLeftAlone()
        {
            Package(out var fs);
            var toluene = (ConstantProperties)fs.Inner.SelectedCompounds["Toluene"];

            var user = (ConstantProperties)toluene.Clone();
            user.OriginalDB = "User";
            Assert.That(CompoundUnits.ConvertToUserOrigin(user), Is.False);
            Assert.That(user.Liquid_Density_Const_A, Is.EqualTo(toluene.Liquid_Density_Const_A));

            var expression = (ConstantProperties)toluene.Clone();
            expression.LiquidDensityEquation = "a/b^(1+(1-T/c)^d)";
            Assert.That(CompoundUnits.ConvertToUserOrigin(expression), Is.False);
            Assert.That(expression.OriginalDB, Is.EqualTo("ChemSep"));
            Assert.That(expression.LiquidDensityEquation, Is.EqualTo("a/b^(1+(1-T/c)^d)"));
        }
    }
}
