//    The PID controller's feedforward through save and load (issue #160).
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
using DWSIM.UnitOperations.SpecialOps;
using Valve = DWSIM.UnitOperations.UnitOperations.Valve;
using Flowsheet = DWSIM.Automation.FluentAPI.Flowsheet;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// A PID whose only action is the feedforward (all tuning gains zero, the output on the valve's own span):
    /// the valve then moves by gain x the feed step, and a copy saved and opened again must move it the same.
    /// </summary>
    [TestFixture]
    public class PidFeedforwardTest
    {
        private const double StepAt = 300.0;

        private static Flowsheet Tank(string name, bool feedforward)
        {
            var fs = Flowsheet.Create(name).WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            var inlet = fs.AddMaterialStream("Inlet").At(25.0.Celsius(), 130000.0.Pascal())
                .WithMassFlow(10.0.KgPerSecond()).AsFlowSpec();
            var s1 = fs.AddMaterialStream("S-1").AsPressureSpec();
            var s2 = fs.AddMaterialStream("S-2").AsPressureSpec();
            var outlet = fs.AddMaterialStream("Outlet").AsPressureSpec();
            fs.AddValve("V-01").WithCalcMode(Valve.CalculationMode.Kv_Liquid).WithKv(100.0)
                .WithOpeningPercent(50.0).ConnectFeed(inlet).ConnectProduct(s1);
            fs.AddTank("T-01").WithVolume(2.0.CubicMeters()).WithHeight(2.0.Meters())
                .ConnectFeed(s1).ConnectProduct(s2);
            fs.AddValve("V-02").WithCalcMode(Valve.CalculationMode.Kv_Liquid).WithKv(400.0)
                .WithOpeningKvRelationship().WithOpeningPercent(29.0)
                .ConnectFeed(s2).ConnectProduct(outlet);
            fs.Solve();
            outlet.Object.Phases[0].Properties.pressure = 101325.0;

            fs.Dynamics.DefineIntegrator("Int1")
                .WithIntegrationStep(5.0.Seconds()).WithDuration((StepAt + 300.0).Seconds())
                .Monitor("T-01", "Liquid Level", "m", "level")
                .Monitor("V-02", "PROP_VA_5", "", "opening");
            fs.Dynamics.DefineEventSet("FeedStep")
                .AddStepChange("Inlet", "PROP_MS_2", 12.0, StepAt.Seconds(), "kg/s", "feed 10 -> 12 kg/s");
            fs.Dynamics.DefineSchedule("Run").WithIntegrator("Int1").WithEventSet("FeedStep")
                .UseCurrentStateAsInitial(true).MakeCurrent();

            var pid = fs.AddPIDController("LC-100")
                .Controls("T-01", "Liquid Level", "m")
                .Manipulates("V-02", "PROP_VA_5", "")
                .WithSetPoint(1.0)
                .WithTuning(0.0, 0.0, 0.0)
                .WithOffset(29.0)
                .WithOutputLimits(0.0, 100.0);
            pid.Object.ManipulatedVariableSpan = 100.0;
            if (feedforward)
                pid.References("Inlet", "PROP_MS_2", "kg/s").WithFeedforward(2.5, 0.0.Seconds(), 0.0.Seconds());
            return fs;
        }

        private static double[] Opening(Flowsheet fs)
        {
            var result = fs.RunDynamics("Run").Execute();
            if (result.Errors.Count > 0) throw new Exception(string.Join("; ", result.Errors.Select(e => e.Message)));
            return result.GetSeries("opening").Values.ToArray();
        }

        private static PIDController Pid(Flowsheet fs) =>
            (PIDController)fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "LC-100");

        [Test]
        public void TheFeedforwardSurvivesSaveAndOpen()
        {
            var fs = Tank("PIDFeedforward", feedforward: true);
            var inlet = fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "Inlet");
            Assert.That(Pid(fs).FeedforwardActive, Is.True);

            // SaveData / LoadData and the clone keep the measured disturbance
            var copy = new PIDController();
            copy.LoadData(Pid(fs).SaveData());
            Assert.That(copy.DisturbanceObjectData.ID, Is.EqualTo(inlet.Name));
            Assert.That(copy.DisturbanceObjectData.PropertyName, Is.EqualTo("PROP_MS_2"));
            Assert.That(copy.DisturbanceObjectData.Units, Is.EqualTo("kg/s"));
            Assert.That(((PIDController)Pid(fs).CloneXML()).DisturbanceObjectData.ID, Is.EqualTo(inlet.Name));

            // a file saved before the disturbance was written opens with the feedforward off, without an error
            var old = Pid(fs).SaveData().Where(x => x.Name != "DisturbanceObjectData").ToList();
            var legacy = new PIDController();
            legacy.LoadData(old);
            Assert.That(legacy.FeedforwardGain, Is.EqualTo(2.5));
            Assert.That(legacy.FeedforwardActive, Is.False, "a gain without a disturbance doesn't act");

            var path = Path.Combine(Path.GetTempPath(), "dwsim-pid-feedforward-" + Guid.NewGuid().ToString("N") + ".dwxmz");
            try
            {
                // saved before the run: the run leaves the feed at 12 kg/s, and the reopened copy starts from the file
                fs.Save(path);
                var before = Opening(fs);
                var reopened = Flowsheet.Load(path);
                var pid = Pid(reopened);
                Assert.That(pid.DisturbanceObjectData.ID, Is.EqualTo(inlet.Name));
                Assert.That(pid.FeedforwardActive, Is.True);
                var after = Opening(reopened);
                var without = Opening(Tank("PIDNoFeedforward", feedforward: false));

                TestContext.WriteLine("opening at the end: with feedforward " + before.Last() + " %, reopened " + after.Last() + " %, without " + without.Last() + " %");
                // the valve opens by the gain times the 2 kg/s step, and the reopened copy does the same
                Assert.That(before.Last() - without.Last(), Is.EqualTo(5.0).Within(0.05));
                Assert.That(after.Last(), Is.EqualTo(before.Last()).Within(1e-6));
            }
            finally { try { File.Delete(path); } catch (Exception) { } }
        }
    }
}
