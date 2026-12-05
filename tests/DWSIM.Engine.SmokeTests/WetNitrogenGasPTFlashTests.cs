//    Pressure-temperature flash of a natural gas with 55 % nitrogen and 0.44 % water below its water
//    dew point (dwsim11 discussion #173): the vapour-liquid flash has to find the water-rich liquid.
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
using DWSIM.GlobalSettings;
using DWSIM.Interfaces.Enums;
using DWSIM.Thermodynamics.PropertyPackages;
using DWSIM.Thermodynamics.Streams;
using NUnit.Framework;

namespace DWSIM.Engine.SmokeTests
{
    [TestFixture]
    public class WetNitrogenGasPTFlashTests
    {
        private static readonly string[] Names = { "Methane", "Ethane", "Propane", "Isobutane", "N-butane", "Isopentane", "Nitrogen", "Oxygen", "Water", "Carbon dioxide", "Hydrogen sulfide" };
        private static readonly double[] Z = { 0.30840648, 0.060257573, 0.033287046, 0.0044115362, 0.01283356, 0.0036094387, 0.55114123, 0.0019049814, 0.004396748, 0.015239644, 0.0045117604 };
        private const double P = 30.65e5;
        private const int Water = 8;

        private DWSIM.DynamicRunner.Flowsheet _fs = null!;
        private PengRobinsonPropertyPackage _pp = null!;

        [OneTimeSetUp]
        public void Setup()
        {
            Settings.AutomationMode = true;
            Settings.InspectorEnabled = false;
            Settings.CultureInfo = "en";
            FlowsheetBase.FlowsheetBase.AddPropPacks();
            _fs = new DWSIM.DynamicRunner.Flowsheet(null, null);
            _fs.Init();
            foreach (var n in Names) _fs.AddCompound(n);
            _pp = new PengRobinsonPropertyPackage { Flowsheet = _fs };
            _fs.AddPropertyPackage(_pp);
        }

        private MaterialStream Flash(double T, string type, bool insideOut)
        {
            _pp.FlashSettings[FlashSetting.ForceEquilibriumCalculationType] = type;
            _pp.FlashSettings[FlashSetting.UseIOFlash] = insideOut ? "True" : "False";
            var o = _fs.AddObject(DWSIM.Interfaces.Enums.GraphicObjects.ObjectType.MaterialStream, 0, 0, "s" + Guid.NewGuid().ToString("N"));
            var ms = (MaterialStream)_fs.SimulationObjects[o.Name];
            ms.SetFlowsheet(_fs);
            ms.SetPropertyPackage(_pp);
            ms.SetOverallComposition(Z);
            ms.SetTemperature(T);
            ms.SetPressure(P);
            ms.SetMassFlow(55095.6 / 3600.0);
            ms.Calculate();
            return ms;
        }

        // the water dew point of the gas is near 48.6 C at 30.65 bar; below 40 C the nested-loops and the
        // inside-out flashes drifted to a hydrocarbon-rich liquid that vanished and reported all vapour
        [TestCase(298.15, false)]
        [TestCase(303.15, false)]
        [TestCase(308.15, false)]
        [TestCase(313.15, false)]
        [TestCase(308.15, true)]
        public void TheVapourLiquidFlashFindsTheWaterRichLiquid(double T, bool insideOut)
        {
            var vle = Flash(T, "VLE", insideOut);
            var vlle = Flash(T, "VLLE", false);
            double vfVle = Convert.ToDouble(vle.Phases[2].Properties.molarfraction);
            double vfVlle = Convert.ToDouble(vlle.Phases[2].Properties.molarfraction);
            double xw = Convert.ToDouble(vle.Phases[3].Compounds[Names[Water]].MoleFraction);
            TestContext.WriteLine($"T {T - 273.15:F1} C: vapour fraction VLE {vfVle:F6}, VLLE {vfVlle:F6}, water in the liquid {xw:F5}");
            Assert.That(vfVle, Is.LessThan(0.999), "the flash reported the gas as all vapour");
            Assert.That(xw, Is.GreaterThan(0.99), "the liquid is not the water-rich one");
            Assert.That(vfVle, Is.EqualTo(vfVlle).Within(1e-5));
        }
    }
}
