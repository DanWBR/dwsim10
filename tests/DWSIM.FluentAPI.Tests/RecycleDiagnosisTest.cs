using System;
using System.Linq;
using DWSIM.Interfaces.Enums;
using DWSIM.UnitOperations.SpecialOps;
using Diagnosis = DWSIM.UnitOperations.SpecialOps.Helpers.Recycle.ConvergenceDiagnosis;

namespace DWSIM.FluentAPI.Tests
{
    // The Recycle's convergence diagnosis, on the loops of RecycleAndersonTest:
    //
    //   - a loop that sends 90 % back with no acceleration converges by a factor of 0.90 per pass and needs 131
    //     passes for 1e-9 kg/s; stopped at 50, the diagnosis must read that rate and about 81 passes still needed;
    //   - the cooled-flash loop out of legacy mode, held to 1e-7 kg/s, falls to about 1e-5 of its flow and then
    //     scatters there until its 400 passes run out: the diagnosis must find that noise floor early, and the
    //     tolerances it proposes must be met when they are set;
    //   - with StopAtNoiseFloor the same solve ends where the floor was found, not at the iteration limit;
    //   - a loop that converges cleanly is never reported as stuck, by any method.
    internal static class RecycleDiagnosisTest
    {
        public static void RunSlowLoop()
        {
            var loop = RecycleAndersonTest.BuildHydrogenLoop(1.0E-09, 1.0E-06);
            loop.Recycle.AccelerationMethod = AccelMethod.None;
            loop.Recycle.MaximumIterations = 50;

            var errors = loop.Flowsheet.TrySolve();
            Require(errors.Count > 0, "a loop that needs 131 passes solved in 50");
            var message = string.Join(" ", errors.Select(e => e.Message));
            var d = loop.Recycle.Diagnose();
            Console.WriteLine($"  stopped at 50 passes: rate {d.Rate:0.000}, {d.PassesLeft} passes still needed; message: {message}");

            Check("rate per pass", d.Rate, 0.90, 0.01);
            Require(d.PassesLeft >= 70 && d.PassesLeft <= 95, $"passes still needed: {d.PassesLeft}, about 81 expected");
            Require(message.Contains("per pass") && message.Contains(d.PassesLeft.ToString()),
                    "the iteration-limit message does not carry the diagnosis: " + message);
            Require(loop.Recycle.NoiseFloorFoundAtPass == 0, "a slow, clean loop was reported at its noise floor");
        }

        public static void RunNoiseFloor()
        {
            var loop = NoisyLoop();
            var errors = loop.Flowsheet.TrySolve();
            var d = loop.Recycle.Diagnose();
            int foundAt = loop.Recycle.NoiseFloorFoundAtPass;
            Console.WriteLine($"  1e-7 kg/s: {(errors.Count > 0 ? "failed" : "solved")} after {loop.Recycle.ConvergenceLog.Count} passes, " +
                              $"noise floor found at pass {foundAt}, around {d.FloorMassFlow:G2} kg/s and {d.FloorTemperature:G2} K");

            Require(errors.Count > 0, "the noisy loop met 1e-7 kg/s; the test no longer shows a noise floor");
            Require(d.State == Diagnosis.DiagnosisState.NoiseFloor, "the noise floor was not found: " + d.State);
            Require(foundAt >= 40 && foundAt <= 200, $"the noise floor was found at pass {foundAt}, of 400");
            Require(d.FloorMassFlow > 1.0E-07, $"the floor ({d.FloorMassFlow} kg/s) is below the tolerance it defeated");
            Require(string.Join(" ", errors.Select(e => e.Message)).Contains("noise"), "the failure does not say why");
            // the advice loosens the tolerance that sits below the floor - the mass flow's - and leaves the temperature
            // tolerance, already looser than the floor, alone (it once advised tightening it to 6e-8 K)
            Require(d.Message.Contains("mass flow tolerance"), "the advice does not name the mass flow tolerance: " + d.Message);
            Require(!d.Message.Contains("temperature tolerance"), "the advice touches a temperature tolerance already above the floor: " + d.Message);

            // the advice: tolerances of three times the floor
            var advised = NoisyLoop(3.0 * d.FloorMassFlow, Math.Max(3.0 * d.FloorTemperature, 1.0E-03));
            var errors2 = advised.Flowsheet.TrySolve();
            Console.WriteLine($"  at the advised {3.0 * d.FloorMassFlow:G2} kg/s: {(errors2.Count > 0 ? "failed" : "solved")} in {advised.Recycle.ConvergenceLog.Count} passes");
            Require(errors2.Count == 0, "the tolerances the diagnosis advised were not met: " + string.Join("; ", errors2.Select(e => e.Message)));
        }

        public static void RunStopAtNoiseFloor()
        {
            var loop = NoisyLoop();
            loop.Recycle.StopAtNoiseFloor = true;
            var errors = loop.Flowsheet.TrySolve();
            int passes = loop.Recycle.ConvergenceLog.Count;
            Console.WriteLine($"  StopAtNoiseFloor: stopped after {passes} passes (noise floor found at {loop.Recycle.NoiseFloorFoundAtPass})");

            Require(errors.Count > 0, "the noisy loop met 1e-7 kg/s");
            Require(passes == loop.Recycle.NoiseFloorFoundAtPass, $"stopped after {passes} passes, the floor was found at {loop.Recycle.NoiseFloorFoundAtPass}");
            Require(passes < 200, $"it ran {passes} passes of 400");
        }

        public static void RunNoFalseAlarms()
        {
            foreach (var method in Enum.GetValues(typeof(AccelMethod)).Cast<AccelMethod>())
                foreach (var legacy in new[] { true, false })
                {
                    var loop = RecycleAndersonTest.BuildHydrogenLoop(1.0E-09, 1.0E-06);
                    loop.Recycle.AccelerationMethod = method;
                    loop.Recycle.LegacyMode = legacy;
                    loop.Flowsheet.TrySolve();
                    Require(loop.Recycle.NoiseFloorFoundAtPass == 0, $"{method} (legacy {legacy}) reported a noise floor on a loop that converges cleanly");
                }
        }

        // Every method from a tear stream left all but empty (1e-9 mol/s), as a recycle's outlet often is when a user
        // has not estimated it: each must reach the exact 4.5 mol/s of hydrogen back. Measured: substitution 132
        // passes, Wegstein 8, dominant eigenvalue 44, Anderson 10, Global Anderson 11, Global Broyden 35.
        public static void RunFromAnEmptyTear()
        {
            foreach (var method in Enum.GetValues(typeof(AccelMethod)).Cast<AccelMethod>())
            {
                var loop = RecycleAndersonTest.BuildHydrogenLoop(1.0E-09, 1.0E-06, 1.0E-9);
                loop.Recycle.AccelerationMethod = method;
                var errors = loop.Flowsheet.TrySolve();
                Console.WriteLine($"  from an empty tear, {method}: {(errors.Count == 0 ? "solved" : "failed")} in {loop.Recycle.ConvergenceLog.Count} passes");
                Require(errors.Count == 0, $"{method} did not solve from an empty tear: " + string.Join("; ", errors.Select(e => e.Message)));
                // the recycle stops when inlet and outlet differ by its 1e-9 kg/s (5e-7 mol/s of hydrogen); on a loop that
                // sends 0.9 back the answer is then up to that difference / (1 - 0.9) away - 5e-6 mol/s - which is
                // where substitution (4.499996) and the dominant eigenvalue (4.5000036) stop
                Check($"{method}, hydrogen back (mol/s)", loop.Answer(), 4.5, 1.0E-5);
            }
        }

        private static RecycleAndersonTest.Loop NoisyLoop(double massFlowTolerance = 1.0E-07, double temperatureTolerance = 1.0E-03)
        {
            var loop = RecycleAndersonTest.BuildFlashLoop(massFlowTolerance, temperatureTolerance);
            loop.Recycle.AccelerationMethod = AccelMethod.None;
            loop.Recycle.LegacyMode = false;
            return loop;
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
