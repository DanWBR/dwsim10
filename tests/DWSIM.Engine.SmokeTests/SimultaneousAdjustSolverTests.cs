//    The simultaneous adjust solver: two coupled adjusts, one of them on a negative manipulated variable.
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
using DWSIM.Automation.FluentAPI;
using NUnit.Framework;
using FluentFlowsheet = DWSIM.Automation.FluentAPI.Flowsheet;

namespace DWSIM.Engine.SmokeTests
{
    [TestFixture]
    public class SimultaneousAdjustSolverTests
    {
        /// <summary>
        /// Water heated by H-1 to 60 C and then cooled by H-2 (negative heat added) to 40 C, both duties found by
        /// simultaneous adjusts that are coupled - H-2's inlet is H-1's outlet. Both targets are met, and the flowsheet
        /// is solved a handful of times: the Jacobian is built once (four solves) and then updated.
        /// </summary>
        [Test]
        public void TwoCoupledAdjustsMeetTheirTargets()
        {
            var fs = FluentFlowsheet.Create("SADJ").WithCompound("Water")
                .WithPropertyPackage(PropertyPackages.SteamTables);
            var feed = fs.AddMaterialStream("Feed").At(25.0.Celsius(), 3.0.Bar()).WithMassFlow(2.0.KgPerSecond());
            var warm = fs.AddMaterialStream("Warm");
            var cooled = fs.AddMaterialStream("Cooled");
            var q1 = fs.AddEnergyStream("Q-1");
            var q2 = fs.AddEnergyStream("Q-2");
            fs.AddHeater("H-1").WithHeatAdded(100.0.Kilowatts()).ConnectFeed(feed).ConnectProduct(warm).ConnectEnergyFeed(q1, 1);
            var h2 = fs.AddHeater("H-2").WithHeatAdded((-10.0).Kilowatts()).ConnectFeed(warm).ConnectProduct(cooled).ConnectEnergyFeed(q2, 1);

            var adj1 = fs.AddAdjust("ADJ-1").Manipulates("H-1", "PROP_HT_3").Controls("Warm", "PROP_MS_0")
                .WithTargetValue(60.0.Celsius()).WithTolerance(0.001);
            var adj2 = fs.AddAdjust("ADJ-2").Manipulates("H-2", "PROP_HT_3").Controls("Cooled", "PROP_MS_0")
                .WithTargetValue(40.0.Celsius()).WithTolerance(0.001);

            int solves = 0;
            DWSIM.FlowsheetSolver.CustomEvent count = (sender, e, extra) =>
            {
                if (extra is DWSIM.Interfaces.ICalculationArgs a && a.Tag == "H-1") solves++;
            };
            DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationStarted += count;
            try { fs.Solve(); }
            finally { DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationStarted -= count; }

            TestContext.WriteLine($"Warm {warm.TemperatureK - 273.15:F4} C, cooled {cooled.TemperatureK - 273.15:F4} C, H-1 solved {solves} times");
            Assert.That(adj1.Object.SimultaneousAdjust && adj2.Object.SimultaneousAdjust, Is.True);
            Assert.That(warm.TemperatureK, Is.EqualTo(333.15).Within(0.01));
            Assert.That(cooled.TemperatureK, Is.EqualTo(313.15).Within(0.01));
            Assert.That(solves, Is.LessThanOrEqualTo(15));
        }
    }
}
