using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.UnitOperations.UnitOperations;
using DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps;
using DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps.Predictors;
using Flowsheet = DWSIM.Automation.FluentAPI.Flowsheet;

namespace DWSIM.FluentAPI.Tests
{
    // The column predictors (RigorousColumnSolvers/ColumnPredictors.vb) on a benzene/toluene column: the clean-up of a
    // predicted estimate, the structure key, when P1 and P2 apply and when they give nothing, the fallback to the
    // default estimates when a column fails from a prediction, and that a prediction never changes the answer.
    internal static class ColumnPredictorsTest
    {
        internal sealed class Col
        {
            public Flowsheet Fs;
            public DistillationColumn Column;
            public MaterialStreamBuilder Feed;
            public MaterialStreamBuilder Distillate;
        }

        internal static Col Build(int stages = 15, string reboilerSpec = "Product Molar Flow Rate", double reboilerValue = 50.0,
                                  string reboilerUnit = "mol/s", string[] compounds = null)
        {
            compounds ??= new[] { "Benzene", "Toluene" };
            var fs = Flowsheet.Create("ColumnPredictors").WithCompounds(compounds).WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("feed").At(90.0.Celsius(), 1.5.Bar()).WithMolarFlow(100.0.MolPerSecond());
            feed.WithComposition(c => { foreach (var k in compounds) c.Mole(k, 1.0 / compounds.Length); });
            var dist = fs.AddMaterialStream("distillate");
            var bott = fs.AddMaterialStream("bottoms");
            var col = fs.AddDistillationColumn("T-1")
                .WithNumberOfStages(stages).WithFeed(feed, stages / 2)
                .WithDistillate(dist).WithBottoms(bott)
                .WithCondenserDuty(fs.AddEnergyStream("qc")).WithReboilerDuty(fs.AddEnergyStream("qr"))
                .WithCondenserSpec("Reflux Ratio", 2.0, "")
                .WithReboilerSpec(reboilerSpec, reboilerValue, reboilerUnit)
                .WithTopPressure(1.2.Bar()).WithColumnPressureDrop(0.0.Pascal());
            return new Col { Fs = fs, Column = (DistillationColumn)col.Object, Feed = feed, Distillate = dist };
        }

        static void SetFeed(Col c, double molPerSecond) => c.Feed.Object.SetMolarFlow(molPerSecond);

        static (int Iterations, bool Fallback, ColumnPredictionInfo Info) Solve(Col c, string provider)
        {
            c.Column.InitialEstimatesProvider = provider;
            var errors = c.Fs.TrySolve();
            if (errors.Count > 0) throw new Exception("the column did not solve: " + string.Join("; ", errors.Select(e => e.Message)));
            return (c.Column.ic, c.Column.SolvedByPredictorFallback, ColumnPredictors.GetLastPrediction(c.Column));
        }

        static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }

        public static void RunSanitize()
        {
            int ns = 2, nc = 2;
            ColumnState Make() => new ColumnState
            {
                T = new[] { 350.0, 360.0, 370.0 }, L = new[] { 10.0, -5.0, 10.0 }, V = new[] { 10.0, 10.0, 0.0 },
                X = new[] { new[] { 0.5, 0.5 }, new[] { -0.2, 1.4 }, new[] { 0.3, 0.3 } },
                Y = new[] { new[] { 0.6, 0.4 }, new[] { 0.5, 0.5 }, new[] { 0.9, 0.1 } },
                LSS = new[] { 0.0, -1.0, 0.0 }, VSS = new[] { 0.0, 0.0, 0.0 }
            };
            var s = Make();
            Require(ColumnPredictors.Sanitize(s, ns, nc, 355.0, 365.0), "a fixable state was rejected");
            Require(s.X.All(r => Math.Abs(r.Sum() - 1.0) < 1e-12 && r.All(v => v > 0.0 && v <= 1.0)), "compositions were not clipped and normalised");
            Require(s.L.All(v => v > 0.0) && s.V.All(v => v > 0.0) && s.LSS.All(v => v >= 0.0), "a negative flow survived");
            Require(s.T[0] >= 355.0 - ColumnPredictorSettings.TemperatureClipMargin, "a temperature was not clipped");
            var bad = Make(); bad.X[1][0] = double.NaN;
            Require(!ColumnPredictors.Sanitize(bad, ns, nc, double.NaN, double.NaN), "a NaN composition was accepted");
            var bad2 = Make(); bad2.T[2] = double.PositiveInfinity;
            Require(!ColumnPredictors.Sanitize(bad2, ns, nc, double.NaN, double.NaN), "an infinite temperature was accepted");
            Require(!ColumnPredictors.Sanitize(Make(), ns + 1, nc, double.NaN, double.NaN), "a state of the wrong size was accepted");
        }

        public static void RunStructureKey()
        {
            string Key(Col c) { c.Fs.TrySolve(); return ColumnPredictors.StructureKey(c.Column, c.Column.GetSolverInputData()); }
            var k0 = Key(Build());
            Require(k0 == Key(Build()), "two identical columns have different keys");
            Require(k0 != Key(Build(stages: 16)), "the key ignores the number of stages");
            Require(k0 != Key(Build(compounds: new[] { "Benzene", "Toluene", "N-hexane" })), "the key ignores the compounds");
            Require(k0 != Key(Build(reboilerSpec: "Reboiler Duty", reboilerValue: 1000.0, reboilerUnit: "kW")), "the key ignores the specification's type");
        }

        public static void RunSecant()
        {
            ColumnPredictors.Clear();
            var c = Build();
            const string P1 = ColumnPredictorSettings.SecantName;

            SetFeed(c, 100.0); var r = Solve(c, P1);
            Require(r.Info.Source == "default", "P1 predicted with no history");
            SetFeed(c, 110.0); r = Solve(c, P1);
            Require(r.Info.Source == "default", "P1 predicted from one solution");
            SetFeed(c, 120.0); r = Solve(c, P1);
            Console.WriteLine($"  P1 at 120 mol/s: {r.Info.Source}, alpha {r.Info.Alpha:F3}, cosine {r.Info.Cosine:F3}, {r.Iterations} iterations");
            Require(r.Info.Source == "P1" && Math.Abs(r.Info.Alpha - 1.0) < 1e-6 && r.Info.Cosine > 0.999, "P1 did not extrapolate a collinear step");
            r = Solve(c, P1);
            Require(r.Info.Source == "P1" && r.Info.Alpha == 0.0, "P1 did not reuse the last solution for the same input");

            c.Column.Stages[0].P = 1.3e5;   // the top pressure alone: a direction the history never moved in
            c.Column.Stages.ForEach(st => st.P = 1.3e5);
            r = Solve(c, P1);
            Console.WriteLine($"  P1 on a pressure change: {r.Info.Source}, cosine {r.Info.Cosine:F3} ({r.Info.Note})");
            Require(r.Info.Source == "default", "P1 extrapolated in a direction the history never moved in");

            ColumnPredictors.Clear();
            c = Build();
            SetFeed(c, 100.0); Solve(c, P1);
            SetFeed(c, 101.0); Solve(c, P1);
            SetFeed(c, 130.0); r = Solve(c, P1);
            Console.WriteLine($"  P1 on a step 30 times the last: {r.Info.Source}, alpha {r.Info.Alpha:F1} ({r.Info.Note})");
            Require(r.Info.Source == "default" && r.Info.Alpha > ColumnPredictorSettings.SecantMaxAlpha, "P1 extrapolated beyond alpha max");
        }

        public static void RunNearest()
        {
            ColumnPredictors.Clear();
            var c = Build();
            const string P2 = ColumnPredictorSettings.NearestName;
            SetFeed(c, 100.0); var r = Solve(c, P2);
            Require(r.Info.Source == "default", "P2 predicted from an empty bank");
            foreach (var f in new[] { 110.0, 120.0 }) { SetFeed(c, f); Solve(c, "Internal (Default)"); }   // the bank forms passively
            SetFeed(c, 112.0); r = Solve(c, P2);
            Console.WriteLine($"  P2 at 112 mol/s: {r.Info.Source}, distance {r.Info.Distance:F4}, {r.Iterations} iterations");
            Require(r.Info.Source == "P2" && r.Info.Distance < ColumnPredictorSettings.NNMaxDistance, "P2 did not take a near solution");
            SetFeed(c, 400.0); r = Solve(c, P2);
            Console.WriteLine($"  P2 at 400 mol/s: {r.Info.Source}, distance {r.Info.Distance:F3} ({r.Info.Note})");
            Require(r.Info.Source == "default", "P2 took a solution beyond its maximum distance");

            var other = Build(stages: 16);
            var r2 = Solve(other, P2);
            Require(r2.Info.Source == "default", "P2 mixed a column of another structure in");
        }

        // Providers registered under the predictor's name that break: one throws, one hands the solver NaN temperatures.
        sealed class BrokenProvider : DWSIM.UnitOperations.IExternalColumnInitialEstimatesProvider
        {
            public bool Throw;
            public ColumnSolverInputData GetInitialEstimates(Column column)
            {
                if (Throw) throw new InvalidOperationException("a predictor that fails");
                var input = column.GetSolverInputData();
                input.StageTemperatures = input.StageTemperatures.Select(t => double.NaN).ToList();
                return input;
            }
        }

        public static void RunFallback()
        {
            var reference = Build();
            Solve(reference, "Internal (Default)");
            double xRef = reference.Distillate.Object.GetOverallComposition()[0];

            var saved = Column.ExternalInitialEstimatesProviders[ColumnPredictorSettings.SecantName];
            try
            {
                foreach (var broken in new[] { new BrokenProvider { Throw = true }, new BrokenProvider { Throw = false } })
                {
                    Column.ExternalInitialEstimatesProviders[ColumnPredictorSettings.SecantName] = broken;
                    var c = Build();
                    var r = Solve(c, ColumnPredictorSettings.SecantName);
                    double x = c.Distillate.Object.GetOverallComposition()[0];
                    Console.WriteLine($"  from a predictor that {(broken.Throw ? "throws" : "gives NaN temperatures")}: fallback {r.Fallback}, distillate benzene {x:F6} (default start {xRef:F6})");
                    Require(Math.Abs(x - xRef) < 1e-4, "the column did not reach the default start's answer");
                    // a predictor that throws is caught by the column's fallback; NaN temperatures by the solver's own retry
                    // from the default estimates (the bubble-point solvers have one), which is as good: the answer is the same
                    if (broken.Throw) Require(r.Fallback, "the column did not fall back to the default estimates");
                }
            }
            finally
            {
                Column.ExternalInitialEstimatesProviders[ColumnPredictorSettings.SecantName] = saved;
            }
        }

        public static void RunSameSolution()
        {
            ColumnPredictors.Clear();
            var p = Build(); var a = Build();
            double maxDT = 0.0, maxDx = 0.0;
            foreach (var f in new[] { 100.0, 105.0, 110.0, 115.0, 120.0, 125.0 })
            {
                SetFeed(p, f); SetFeed(a, f);
                Solve(p, ColumnPredictorSettings.ChainedName);
                Solve(a, "Internal (Default)");
                for (int i = 0; i < p.Column.Tf.Length; i++) maxDT = Math.Max(maxDT, Math.Abs(p.Column.Tf[i] - a.Column.Tf[i]));
                maxDx = Math.Max(maxDx, Math.Abs(p.Distillate.Object.GetOverallComposition()[0] - a.Distillate.Object.GetOverallComposition()[0]));
            }
            Console.WriteLine($"  chained vs default over a feed sweep: max stage dT {maxDT:E2} K, max distillate dx {maxDx:E2}");
            Require(maxDT < 0.01 && maxDx < 1e-4, "a predicted start converged to another answer");
        }
    }
}
