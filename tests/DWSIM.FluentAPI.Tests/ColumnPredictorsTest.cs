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

        // A column with a loose tolerance is never warm-started: the default start is the only one that repeats there.
        // nothing is kept for a flowsheet with no predictor; the collection starts when one of its columns uses one
        public static void RunCollectionOnlyWithAPredictor()
        {
            ColumnPredictors.Clear();
            var c = Build();
            foreach (var f in new[] { 100.0, 110.0 }) { SetFeed(c, f); Solve(c, ""); }
            var none = ColumnPredictors.StoredCounts();
            Console.WriteLine($"  default estimates: {none.Solutions} solutions kept");
            Require(none.Solutions == 0 && none.ColumnsWithHistory == 0, "a flowsheet with no predictor filled the bank");
            foreach (var f in new[] { 120.0, 130.0 }) { SetFeed(c, f); Solve(c, ColumnPredictorSettings.ChainedName); }
            var some = ColumnPredictors.StoredCounts();
            Console.WriteLine($"  with a predictor: {some.Solutions} solutions kept");
            Require(some.Solutions == 2 && some.ColumnsWithHistory == 1, "a column on a predictor was not recorded");
        }

        public static void RunLooseTolerance()
        {
            ColumnPredictors.Clear();
            var c = Build();
            c.Column.ExternalLoopTolerance = 20.0; c.Column.InternalLoopTolerance = 20.0;
            foreach (var f in new[] { 100.0, 110.0, 120.0 }) { SetFeed(c, f); Solve(c, ColumnPredictorSettings.ChainedName); }
            var info = ColumnPredictors.GetLastPrediction(c.Column);
            Console.WriteLine($"  tolerance 20: {info.Source} ({info.Note})");
            Require(info.Source == "default" && info.Note.Contains("tolerance"), "a column at tolerance 20 was warm-started");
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

        // The fallback on every column method: Wang-Henke, its modified form and Naphtali-Sandholm on the benzene/toluene
        // column, Burningham-Otto and Naphtali-Sandholm on the lean-oil absorber. A predictor that throws must end in
        // the column's fallback; one that hands over NaN temperatures, in the default start's answer by either net.
        public static void RunFallbackEveryMethod()
        {
            var cases = new List<(string Label, Func<(Flowsheet Fs, Column Col, Func<double> Product)> Build, string Method)>();
            foreach (var m in new[] { "Wang-Henke (Bubble Point)", "Modified Wang-Henke (Bubble Point)", "Naphtali-Sandholm (Simultaneous Correction)" })
                cases.Add(("distillation, " + m, () => { var c = Build(); return (c.Fs, (Column)c.Column, () => c.Distillate.Object.GetOverallComposition()[0]); }, m));
            foreach (var m in new[] { "Burningham-Otto (Sum Rates)", "Naphtali-Sandholm (Simultaneous Correction)" })
                cases.Add(("absorber, " + m, () =>
                {
                    var fs = DWSIM.Tests.Shared.ColumnCases.LeanOilAbsorber();
                    var col = fs.Inner.SimulationObjects.Values.OfType<AbsorptionColumn>().First();
                    var top = fs.Inner.SimulationObjects.Values.OfType<DWSIM.Thermodynamics.Streams.MaterialStream>().First(s => s.GraphicObject.Tag == "lean gas");
                    return (fs, (Column)col, () => top.GetOverallComposition()[0]);
                }, m));

            var saved = Column.ExternalInitialEstimatesProviders[ColumnPredictorSettings.SecantName];
            try
            {
                foreach (var (label, build, method) in cases)
                {
                    var reference = build();
                    reference.Col.SolvingMethodName = method;
                    reference.Col.InitialEstimatesProvider = "Internal (Default)";
                    var e0 = reference.Fs.TrySolve();
                    Require(e0.Count == 0, label + ": the default start did not solve: " + string.Join("; ", e0.Select(e => e.Message)));
                    double x0 = reference.Product();

                    foreach (var broken in new[] { new BrokenProvider { Throw = true }, new BrokenProvider { Throw = false } })
                    {
                        Column.ExternalInitialEstimatesProviders[ColumnPredictorSettings.SecantName] = broken;
                        var c = build();
                        c.Col.SolvingMethodName = method;
                        c.Col.InitialEstimatesProvider = ColumnPredictorSettings.SecantName;
                        var e = c.Fs.TrySolve();
                        double x = e.Count == 0 ? c.Product() : double.NaN;
                        Console.WriteLine($"  {label}, predictor {(broken.Throw ? "throws" : "gives NaN")}: {(e.Count == 0 ? "solved" : "FAILED")}, fallback {c.Col.SolvedByPredictorFallback}, product {x:F6} (default start {x0:F6})");
                        Require(e.Count == 0, label + ": the column did not solve after a broken prediction: " + string.Join("; ", e.Select(er => er.Message)));
                        Require(Math.Abs(x - x0) < 1e-4, label + ": another answer than the default start's");
                        if (broken.Throw) Require(c.Col.SolvedByPredictorFallback, label + ": the column did not fall back");
                    }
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
