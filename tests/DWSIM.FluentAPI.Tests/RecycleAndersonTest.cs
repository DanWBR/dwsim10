using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Interfaces.Enums;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.UnitOperations.SpecialOps;
using DWSIM.UnitOperations.UnitOperations.Auxiliary;
using FS = DWSIM.Automation.FluentAPI.Flowsheet;

namespace DWSIM.FluentAPI.Tests
{
    // Anderson acceleration of the Recycle block, measured against the block's other methods on the
    // same build, the same loops and the same tolerances, in legacy mode and out of it:
    //
    //   hydrogen - a component separator sends 90 % of the hydrogen back and none of the methane.
    //              Each compound is its own linear loop with a factor of 0.9, so the answer is exact,
    //              R = 0.9 (0.5 + R) = 4.5 mol/s of hydrogen back, and plain substitution needs 131
    //              passes for 1e-9 kg/s. Wegstein's per-variable secant is exact on such a loop.
    //   flash    - a light-hydrocarbon feed is cooled to -20 C, flashed at 30 bar, and 90 % of the
    //              vapour goes back. The flash couples every compound with the others and with the
    //              temperature. Its flash solves to about 1e-4 K and 3e-4 of the recycled flow, so
    //              below that no method converges, substitution included; the loop is held to
    //              1e-7 kg/s and 1e-3 K, and its answer is checked by the mass balance over the
    //              flowsheet boundary and against the other methods'.
    internal static class RecycleAndersonTest
    {
        private static readonly AccelMethod[] Methods =
        {
            AccelMethod.None, AccelMethod.Wegstein, AccelMethod.Dominant_Eigenvalue,
            AccelMethod.GlobalBroyden, AccelMethod.Anderson, AccelMethod.GlobalAnderson, AccelMethod.Automatic
        };

        private struct Outcome
        {
            public bool Solved;
            public int Iterations;
            public double Answer;      // mol/s
            public double Imbalance;   // (in - out) / in, by mass, over the flowsheet boundary
            public double Seconds;
            public string Error;
        }

        internal sealed class Loop
        {
            public FS Flowsheet;
            public Recycle Recycle;
            public Func<double> Answer;
            public Func<double> Imbalance;
        }

        /// <summary>Every method on the hydrogen loop; Anderson must reach the exact answer in fewer passes than substitution.</summary>
        public static void RunHydrogenLoop()
        {
            var results = Compare("hydrogen, 90 % back", (w, t) => BuildHydrogenLoop(w, t));
            RequireTheGlobalMethods(results, 4.5, 1.0E-6);
            foreach (var legacy in new[] { true, false })
            {
                var anderson = results[(AccelMethod.Anderson, legacy)];
                var none = results[(AccelMethod.None, legacy)];
                Require(anderson.Solved, $"Anderson (legacy {legacy}) did not solve the hydrogen loop: " + anderson.Error);
                Check($"Anderson (legacy {legacy}), hydrogen back (mol/s)", anderson.Answer, 4.5, 1.0E-6);
                Check($"Anderson (legacy {legacy}), mass imbalance", anderson.Imbalance, 0.0, 1.0E-6);
                Require(none.Solved && anderson.Iterations < none.Iterations / 5,
                        $"Anderson (legacy {legacy}) took {anderson.Iterations} passes, substitution {none.Iterations}");
            }
        }

        /// <summary>Every method on the flash loop; Anderson must close the balance, agree with Wegstein and beat substitution.</summary>
        public static void RunFlashLoop()
        {
            var results = Compare("flash, 90 % of the vapour back", BuildFlashLoop, 1.0E-07, 1.0E-03);
            var reference = results[(AccelMethod.Wegstein, true)];
            Require(reference.Solved, "Wegstein did not solve the flash loop: " + reference.Error);
            var none = results[(AccelMethod.None, true)];
            RequireTheGlobalMethods(results, reference.Answer, 5.0E-4 * reference.Answer);

            foreach (var legacy in new[] { true, false })
            {
                var anderson = results[(AccelMethod.Anderson, legacy)];
                Require(anderson.Solved, $"Anderson (legacy {legacy}) did not solve the flash loop: " + anderson.Error);
                Check($"Anderson (legacy {legacy}), vapour back (mol/s)", anderson.Answer, reference.Answer, 5.0E-4 * reference.Answer);
                Check($"Anderson (legacy {legacy}), mass imbalance", anderson.Imbalance, 0.0, 1.0E-4);  // the flash leaves 2e-5 whatever the method
                Require(!none.Solved || anderson.Iterations < none.Iterations / 5,
                        $"Anderson (legacy {legacy}) took {anderson.Iterations} passes, substitution {none.Iterations}");
            }
        }

        private static Dictionary<(AccelMethod, bool), Outcome> Compare(
            string title, Func<double, double, Loop> build, double massFlowTolerance = 1.0E-09, double temperatureTolerance = 1.0E-06)
        {
            var results = new Dictionary<(AccelMethod, bool), Outcome>();
            Console.WriteLine($"  {title} - tolerances {massFlowTolerance:G2} kg/s, {temperatureTolerance:G2} K");
            Console.WriteLine($"  {"method",-20} {"legacy",-6} {"passes",6}  {"answer (mol/s)",16}  {"imbalance",10}  {"time (s)",8}");
            foreach (var legacy in new[] { true, false })
            {
                foreach (var method in Methods)
                {
                    var loop = build(massFlowTolerance, temperatureTolerance);
                    loop.Recycle.AccelerationMethod = method;
                    loop.Recycle.LegacyMode = legacy;

                    var sw = Stopwatch.StartNew();
                    var errors = loop.Flowsheet.TrySolve();
                    sw.Stop();

                    var solved = errors.Count == 0;
                    var o = new Outcome
                    {
                        Solved = solved,
                        Iterations = loop.Recycle.IterationsTaken,
                        Answer = solved ? loop.Answer() : double.NaN,
                        Imbalance = solved ? loop.Imbalance() : double.NaN,
                        Seconds = sw.Elapsed.TotalSeconds,
                        Error = solved ? "" : string.Join("; ", errors.Select(e => e.Message.Split('\n')[0]))
                    };
                    results[(method, legacy)] = o;

                    var shown = solved ? $"{o.Iterations,6}  {o.Answer,16:F9}  {o.Imbalance,10:E1}" : $"{"",6}  {"FAILED",16}  {"",10}";
                    Console.WriteLine($"  {method,-20} {legacy,-6} {shown}  {o.Seconds,8:F2}" + (solved ? "" : "  " + o.Error));
                }
            }
            return results;
        }

        private static Recycle AddRecycle(FS fs, MaterialStreamBuilder tear, MaterialStreamBuilder back,
                                          double massFlowTolerance, double temperatureTolerance)
        {
            var rec = fs.AddUnitOperation(ObjectType.OT_Recycle, "REC-1").ConnectFeed(tear, 0).ConnectProduct(back, 0);
            var recycle = (Recycle)rec.Object;
            recycle.MaximumIterations = 400;
            recycle.ConvergenceParameters.VazaoMassica = massFlowTolerance;      // kg/s
            recycle.ConvergenceParameters.Temperatura = temperatureTolerance;    // K
            recycle.ConvergenceParameters.Pressao = 1.0E-03;                     // Pa
            return recycle;
        }

        private static double MassFlow(MaterialStreamBuilder s) => s.Object.Phases[0].Properties.massflow.GetValueOrDefault();

        internal static Loop BuildHydrogenLoop(double massFlowTolerance, double temperatureTolerance, double backMolPerSecond = 0.01)
        {
            var fs = FS.Create("RecycleAndersonHydrogen")
                       .WithCompound("Hydrogen")
                       .WithCompound("Methane")
                       .WithPropertyPackage(PropertyPackages.PengRobinson);

            var feed = fs.AddMaterialStream("FEED").At(25.0.Celsius(), 5.0.Bar()).WithMolarFlow(1.0.MolPerSecond())
                         .WithComposition(c => c.Mole("Hydrogen", 0.5).Mole("Methane", 0.5));
            var back = fs.AddMaterialStream("BACK").At(25.0.Celsius(), 5.0.Bar()).WithMolarFlow(backMolPerSecond.MolPerSecond())
                         .WithComposition(c => c.Mole("Hydrogen", 1.0).Mole("Methane", 0.0));
            var mixed = fs.AddMaterialStream("MIXED");
            var permeate = fs.AddMaterialStream("PERMEATE");
            var outlet = fs.AddMaterialStream("OUT");

            fs.AddMixer("M-1").ConnectFeed(feed, 0).ConnectFeed(back, 1).ConnectProduct(mixed, 0);
            fs.AddComponentSeparator("CS-1").WithSpecifiedOutlet(0)
              .WithSeparationSpec("Hydrogen", SeparationSpec.PercentInletMolarFlow, 90.0)
              .WithSeparationSpec("Methane", SeparationSpec.PercentInletMolarFlow, 0.0)
              .ConnectFeed(mixed, 0).ConnectProduct(permeate, 0).ConnectProduct(outlet, 1)
              .ConnectEnergyProduct(fs.AddEnergyStream("CS-1 DUTY"));

            return new Loop
            {
                Flowsheet = fs,
                Recycle = AddRecycle(fs, permeate, back, massFlowTolerance, temperatureTolerance),
                Answer = () => back.Object.Phases[0].Properties.molarflow.GetValueOrDefault() *
                               back.Object.Phases[0].Compounds["Hydrogen"].MoleFraction.GetValueOrDefault(),
                Imbalance = () => (MassFlow(feed) - MassFlow(outlet)) / MassFlow(feed)
            };
        }

        internal static Loop BuildFlashLoop(double massFlowTolerance, double temperatureTolerance)
        {
            var fs = FS.Create("RecycleAndersonFlash")
                       .WithCompound("Methane")
                       .WithCompound("Propane")
                       .WithCompound("N-butane")
                       .WithCompound("N-pentane")
                       .WithPropertyPackage(PropertyPackages.PengRobinson);

            var feed = fs.AddMaterialStream("FEED").At(30.0.Celsius(), 30.0.Bar()).WithMolarFlow(1.0.MolPerSecond())
                         .WithComposition(c => c.Mole("Methane", 0.4).Mole("Propane", 0.3).Mole("N-butane", 0.2).Mole("N-pentane", 0.1));
            var back = fs.AddMaterialStream("BACK").At((-20.0).Celsius(), 30.0.Bar()).WithMolarFlow(0.1.MolPerSecond())
                         .WithComposition(c => c.Mole("Methane", 1.0).Mole("Propane", 0.0).Mole("N-butane", 0.0).Mole("N-pentane", 0.0));
            var mixed = fs.AddMaterialStream("MIXED");
            var cold = fs.AddMaterialStream("COLD");
            var vapour = fs.AddMaterialStream("VAPOUR");
            var liquid = fs.AddMaterialStream("LIQUID");
            var purge = fs.AddMaterialStream("PURGE");
            var tear = fs.AddMaterialStream("TEAR");

            fs.AddMixer("M-1").ConnectFeed(feed, 0).ConnectFeed(back, 1).ConnectProduct(mixed, 0);
            fs.AddCooler("C-1").ConnectFeed(mixed, 0).ConnectProduct(cold, 0)
              .ConnectEnergyProduct(fs.AddEnergyStream("C-1 DUTY"))
              .WithOutletTemperature((-20.0).Celsius());
            fs.AddSeparator("V-1").ConnectFeed(cold, 0).ConnectProduct(vapour, 0).ConnectProduct(liquid, 1);
            fs.AddSplitter("S-1").ConnectFeed(vapour, 0).ConnectProduct(purge, 0).ConnectProduct(tear, 1)
              .Configure(s => { s.Ratios.Clear(); s.Ratios.Add(0.1); s.Ratios.Add(0.9); s.Ratios.Add(0.0); });

            return new Loop
            {
                Flowsheet = fs,
                Recycle = AddRecycle(fs, tear, back, massFlowTolerance, temperatureTolerance),
                Answer = () => back.Object.Phases[0].Properties.molarflow.GetValueOrDefault(),
                Imbalance = () => (MassFlow(feed) - MassFlow(liquid) - MassFlow(purge)) / MassFlow(feed)
            };
        }

        // Global Broyden wrote only the stream's total mass flow property, which the stream never took, and could
        // not move a loop's flow: it failed both loops before its tear vector carried each compound's flow.
        private static void RequireTheGlobalMethods(Dictionary<(AccelMethod, bool), Outcome> results, double answer, double tol)
        {
            foreach (var method in new[] { AccelMethod.GlobalBroyden, AccelMethod.GlobalAnderson, AccelMethod.Automatic })
                foreach (var legacy in new[] { true, false })
                {
                    var o = results[(method, legacy)];
                    Require(o.Solved, $"{method} (legacy {legacy}) did not solve: " + o.Error);
                    Check($"{method} (legacy {legacy}), answer (mol/s)", o.Answer, answer, tol);
                }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Check(string what, double value, double expected, double tol)
        {
            if (!(Math.Abs(value - expected) <= tol))
                throw new Exception($"{what}: expected {expected} +/- {tol}, got {value}");
        }
    }
}
