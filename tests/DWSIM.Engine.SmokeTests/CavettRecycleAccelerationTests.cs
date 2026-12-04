//    The Cavett problem solved with every acceleration method of the Recycle block.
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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using DWSIM.GlobalSettings;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.UnitOperations.SpecialOps;
using NUnit.Framework;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// The Cavett problem - four flash drums, three compressors, three valves and three recycles that
    /// share streams - is the classic test of a sequential-modular solver's tear convergence. Every
    /// acceleration method is put on all three recycles at once and the flowsheet is solved from the
    /// sample as saved, with its own tolerances and with tighter ones. Each method that converges must
    /// land on the same products; Anderson and both flowsheet-level methods must converge, in both legacy modes,
    /// and Global Anderson must take fewer calculations than Wegstein.
    /// </summary>
    [TestFixture]
    public class CavettRecycleAccelerationTests
    {
        private static readonly AccelMethod[] Methods =
        {
            AccelMethod.None, AccelMethod.Wegstein, AccelMethod.Dominant_Eigenvalue,
            AccelMethod.GlobalBroyden, AccelMethod.Anderson, AccelMethod.GlobalAnderson, AccelMethod.Automatic
        };

        [OneTimeSetUp]
        public void RegisterPropertyPackages()
        {
            Settings.AutomationMode = true;
            Settings.InspectorEnabled = false;
            Settings.CultureInfo = "en";

            FlowsheetBase.FlowsheetBase.AddPropPacks();
        }

        private static string Sample
        {
            get
            {
                var folder = TestContext.CurrentContext.TestDirectory;
                while (folder != null && !Directory.Exists(Path.Combine(folder, "tests", "flowsheets")))
                    folder = Path.GetDirectoryName(folder);
                Assert.That(folder, Is.Not.Null, "could not find tests/flowsheets above the test directory");
                return Path.Combine(folder, "tests", "flowsheets", "CavettProblem.dwxml");
            }
        }

        private sealed class Outcome
        {
            public bool Solved;
            public string Passes;
            public int MostPasses;
            public int Calculations;                      // unit operations the solver calculated
            public int NoiseFloors;                       // recycles that reported reaching their noise floor
            public Dictionary<string, double> Products;   // kg/s by stream tag
            public double Seconds;
            public string Error;
        }

        private static Outcome Solve(AccelMethod method, bool legacy, double? massFlowTol, double? temperatureTol, double? pressureTol)
        {
            var flowsheet = new DWSIM.DynamicRunner.Flowsheet(null, null);
            flowsheet.Init();
            flowsheet.LoadFromXML(XDocument.Load(Sample));

            var recycles = flowsheet.SimulationObjects.Values.OfType<Recycle>().OrderBy(r => r.GraphicObject.Tag).ToList();
            Assert.That(recycles.Count, Is.EqualTo(3), "the Cavett sample should have three recycles");
            foreach (var r in recycles)
            {
                r.AccelerationMethod = method;
                r.LegacyMode = legacy;
                r.MaximumIterations = 200;
                if (massFlowTol.HasValue) r.ConvergenceParameters.VazaoMassica = massFlowTol.Value;
                if (temperatureTol.HasValue) r.ConvergenceParameters.Temperatura = temperatureTol.Value;
                if (pressureTol.HasValue) r.ConvergenceParameters.Pressao = pressureTol.Value;
            }

            // every unit operation the solver calculates is counted, which is the work a method saves
            int calculations = 0;
            DWSIM.FlowsheetSolver.CustomEvent counter = (sender, e, info) => calculations++;
            DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationStarted += counter;
            var sw = Stopwatch.StartNew();
            List<Exception> errors;
            try { errors = flowsheet.SolveFlowsheet2(); }
            finally { sw.Stop(); DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationStarted -= counter; }

            var products = flowsheet.SimulationObjects.Values
                .Where(o => o.GraphicObject != null && o.GraphicObject.ObjectType == ObjectType.MaterialStream &&
                            !o.GraphicObject.OutputConnectors[0].IsAttached)
                .ToDictionary(o => o.GraphicObject.Tag,
                              o => ((IMaterialStream)o).GetMassFlow());

            return new Outcome
            {
                Solved = errors.Count == 0,
                Passes = string.Join("/", recycles.Select(r => r.IterationsTaken)),
                MostPasses = recycles.Max(r => r.IterationsTaken),
                Calculations = calculations,
                NoiseFloors = recycles.Count(r => r.NoiseFloorFoundAtPass > 0),
                Products = products,
                Seconds = sw.Elapsed.TotalSeconds,
                Error = string.Join("; ", errors.Select(e => e.Message.Split('\n')[0]))
            };
        }

        private static Dictionary<(AccelMethod, bool), Outcome> Compare(string title, double? w, double? t, double? p)
        {
            var results = new Dictionary<(AccelMethod, bool), Outcome>();
            TestContext.Progress.WriteLine($"  Cavett problem - {title}");
            TestContext.Progress.WriteLine($"  {"method",-20} {"legacy",-6} {"unit-op calcs",13} {"products (kg/s)",-40} {"time (s)",8}");
            foreach (var legacy in new[] { true, false })
            {
                foreach (var method in Methods)
                {
                    var o = Solve(method, legacy, w, t, p);
                    results[(method, legacy)] = o;
                    var products = string.Join(" ", o.Products.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value:F5}"));
                    TestContext.Progress.WriteLine(o.Solved
                        ? $"  {method,-20} {legacy,-6} {o.Calculations,13} {products,-40} {o.Seconds,8:F2}"
                        : $"  {method,-20} {legacy,-6} {"FAILED",13} {"",-40} {o.Seconds,8:F2}  {o.Error}");
                }
            }
            return results;
        }

        private static void AgreeAndConverge(Dictionary<(AccelMethod, bool), Outcome> results, double relativeTolerance)
        {
            var reference = results[(AccelMethod.None, true)];
            Assert.That(reference.Solved, "substitution did not solve the Cavett problem: " + reference.Error);

            foreach (var kv in results.Where(r => r.Value.Solved))
                foreach (var product in reference.Products)
                {
                    var value = kv.Value.Products[product.Key];
                    Assert.That(Math.Abs(value - product.Value), Is.LessThanOrEqualTo(relativeTolerance * Math.Max(Math.Abs(product.Value), 1.0E-6)),
                                $"{kv.Key.Item1} (legacy {kv.Key.Item2}): {product.Key} is {value}, substitution gives {product.Value}");
                }

            // a sample that converges cleanly is never reported as stuck at its noise floor, by any method
            foreach (var kv in results)
                Assert.That(kv.Value.NoiseFloors, Is.Zero, $"{kv.Key.Item1} (legacy {kv.Key.Item2}) reported a noise floor on the Cavett problem");

            foreach (var method in new[] { AccelMethod.Anderson, AccelMethod.GlobalBroyden, AccelMethod.GlobalAnderson, AccelMethod.Automatic })
                foreach (var legacy in new[] { true, false })
                    Assert.That(results[(method, legacy)].Solved,
                                $"{method} (legacy {legacy}) did not solve the Cavett problem: " + results[(method, legacy)].Error);
        }

        [Test]
        public void EveryMethodSolvesTheCavettProblemAtItsOwnTolerances()
        {
            AgreeAndConverge(Compare("as saved: 0.01 kg/s, 0.1 K, 0.1 Pa", null, null, null), 1.0E-2);
        }

        [Test]
        public void EveryMethodSolvesTheCavettProblemAtTightTolerances()
        {
            var results = Compare("tight: 1e-5 kg/s, 1e-3 K, 1 Pa", 1.0E-05, 1.0E-03, 1.0);
            AgreeAndConverge(results, 1.0E-3);

            // the recycles share streams, which a method on one recycle cannot see and one over all of them can:
            // Global Anderson took 90 unit operation calculations here, Wegstein 150 and plain substitution 330
            foreach (var legacy in new[] { true, false })
                Assert.That(results[(AccelMethod.GlobalAnderson, legacy)].Calculations,
                            Is.LessThan(results[(AccelMethod.Wegstein, legacy)].Calculations),
                            $"Global Anderson (legacy {legacy}) took more calculations than Wegstein");
        }
    }
}
