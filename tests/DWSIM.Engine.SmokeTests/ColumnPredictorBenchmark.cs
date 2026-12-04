//    The column predictors benchmarked on DWSIM's sample columns.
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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using DWSIM.GlobalSettings;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.UnitOperations.UnitOperations;
using DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps.Predictors;
using NUnit.Framework;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// A benchmark, not a test: ignored unless COLUMN_BENCH_CASE names a flowsheet. Its first rigorous column (or the
    /// one COLUMN_BENCH_COLUMN names) is solved alone, again and again, while one input is swept - the feed flow
    /// (±30 %), the condenser specification (±20 %), the column pressure (±10 %), the feed composition (the main
    /// compound ±15 %), each up and back in 25 points, and the feed flow points in a random order - with five settings:
    /// A the default estimates, B the default with the column's estimates updated from its last solution, C P1,
    /// D P2, E the chain. One CSV row per solve (COLUMN_BENCH_OUT): converged, the fallback, iterations, time, the
    /// predictor used, alpha, cosine, distance, and the largest stage temperature and product mole fraction
    /// differences from A at the same point (0.01 K and 1e-4 say "another solution").
    /// </summary>
    [TestFixture, Category("Benchmark")]
    public class ColumnPredictorBenchmark
    {
        [OneTimeSetUp]
        public void RegisterPropertyPackages()
        {
            Settings.AutomationMode = true;
            Settings.InspectorEnabled = false;
            Settings.CultureInfo = "en";
            FlowsheetBase.FlowsheetBase.AddPropPacks();
        }

        static readonly string[] Configs = { "A", "B", "C", "D", "E" };

        static string Provider(string config) => config switch
        {
            "C" => ColumnPredictorSettings.SecantName,
            "D" => ColumnPredictorSettings.NearestName,
            "E" => ColumnPredictorSettings.ChainedName,
            _ => "Internal (Default)"
        };

        static double[] UpAndBack(double lo, double hi, int n)
        {
            int half = (n + 1) / 2;
            var up = Enumerable.Range(0, half).Select(i => lo + (hi - lo) * i / (half - 1)).ToList();
            return up.Concat(up.Take(half - 1).Reverse().Skip(0)).Take(n).ToArray();
        }

        sealed class Case
        {
            public IFlowsheet Fs;
            public object Keep;   // the Fluent API flowsheet a case was built through
            public Column Col;
            public DWSIM.Thermodynamics.Streams.MaterialStream Feed;
            public double F0, Spec0;
            public double[] Z0, P0;
        }

        // a file's path, or "fluent:<file name of a case in tests/Shared/ColumnCases.cs>", built through the Fluent API
        static Case Load(string path, string columnTag)
        {
            IFlowsheet fs;
            object keep = null;
            Settings.SolverTimeoutSeconds = 300;
            if (path.StartsWith("fluent:", StringComparison.OrdinalIgnoreCase))
            {
                var name = path.Substring("fluent:".Length);
                var built = DWSIM.Tests.Shared.ColumnCases.Cases.First(cs => cs.File.Equals(name, StringComparison.OrdinalIgnoreCase)).Build();
                built.TrySolve();
                fs = built.Inner;
                keep = built;
            }
            else
            {
                var dr = new DWSIM.DynamicRunner.Flowsheet(null, null);
                dr.Init();
                if (path.EndsWith("z", StringComparison.OrdinalIgnoreCase)) dr.LoadZippedXML(path); else dr.LoadFromXML(XDocument.Load(path));
                dr.SolveFlowsheet2();
                fs = dr;
            }
            var col = fs.SimulationObjects.Values.OfType<Column>()
                        .Where(c => c is DistillationColumn || c is AbsorptionColumn)
                        .FirstOrDefault(c => string.IsNullOrEmpty(columnTag) || c.GraphicObject.Tag == columnTag);
            Assert.That(col, Is.Not.Null, "no rigorous column");
            var feed = col.GraphicObject.InputConnectors.Where(k => k.IsAttached)
                          .Select(k => fs.SimulationObjects[k.AttachedConnector.AttachedFrom.Name])
                          .OfType<DWSIM.Thermodynamics.Streams.MaterialStream>()
                          .OrderByDescending(m => m.GetMassFlow()).First();
            var spec = col.Specs.ContainsKey("C") ? col.Specs["C"] : col.Specs.Values.First();
            return new Case
            {
                Fs = fs, Keep = keep, Col = col, Feed = feed, F0 = feed.GetMolarFlow(), Spec0 = spec.SpecValue,
                Z0 = (double[])feed.GetOverallComposition().Clone(), P0 = col.Stages.Select(s => s.P).ToArray()
            };
        }

        static void Apply(Case c, string sweep, double f)
        {
            switch (sweep)
            {
                case "feed": case "random":
                    c.Feed.SetMolarFlow(c.F0 * f); break;
                case "spec":
                    (c.Col.Specs.ContainsKey("C") ? c.Col.Specs["C"] : c.Col.Specs.Values.First()).SpecValue = c.Spec0 * f; break;
                case "pressure":
                    for (int i = 0; i < c.Col.Stages.Count; i++) c.Col.Stages[i].P = c.P0[i] * f; break;
                case "composition":
                    int k = Array.IndexOf(c.Z0, c.Z0.Max());
                    var z = (double[])c.Z0.Clone();
                    z[k] = Math.Min(c.Z0[k] * f, 0.999);
                    double rest = 1.0 - z[k], rest0 = 1.0 - c.Z0[k];
                    for (int j = 0; j < z.Length; j++) if (j != k) z[j] = rest0 > 0 ? c.Z0[j] / rest0 * rest : 0.0;
                    c.Feed.SetOverallComposition(z); c.Feed.SetMolarFlow(c.F0); break;
            }
            ((ISimulationObject)c.Feed).Solve();
        }

        [Test]
        public void SweepTheColumn()
        {
            var path = Environment.GetEnvironmentVariable("COLUMN_BENCH_CASE");
            if (string.IsNullOrEmpty(path)) Assert.Ignore("COLUMN_BENCH_CASE names the flowsheet to benchmark");
            var tag = Environment.GetEnvironmentVariable("COLUMN_BENCH_COLUMN");
            var outFile = Environment.GetEnvironmentVariable("COLUMN_BENCH_OUT") ?? "column-predictors.csv";
            int perSolve = int.Parse(Environment.GetEnvironmentVariable("COLUMN_BENCH_TIMEOUT") ?? "60", CultureInfo.InvariantCulture);
            var sweeps = (Environment.GetEnvironmentVariable("COLUMN_BENCH_SWEEPS") ?? "feed,spec,pressure,composition,random").Split(',');
            var ci = CultureInfo.InvariantCulture;

            bool header = !File.Exists(outFile);
            using var csv = new StreamWriter(outFile, append: true);
            if (header) csv.WriteLine("case,column,sweep,config,point,factor,converged,fallback,iterations,seconds,source,alpha,cosine,distance,maxdT_vs_A,maxdx_vs_A,error");

            foreach (var sweep in sweeps)
            {
                double[] factors = sweep switch
                {
                    "feed" => UpAndBack(0.7, 1.3, 25),
                    "spec" => UpAndBack(0.8, 1.2, 25),
                    "pressure" => UpAndBack(0.9, 1.1, 25),
                    "composition" => UpAndBack(0.85, 1.15, 25),
                    _ => UpAndBack(0.7, 1.3, 25).OrderBy(x => new Random(7).Next()).ToArray()
                };
                if (sweep == "random") { var rnd = new Random(7); factors = UpAndBack(0.7, 1.3, 13).OrderBy(_ => rnd.Next()).ToArray(); }
                var reference = new Dictionary<int, (double[] T, double[] X)>();

                var configs = (Environment.GetEnvironmentVariable("COLUMN_BENCH_CONFIGS") ?? string.Join(",", Configs)).Split(',');
                foreach (var config in configs)
                {
                    var c = Load(path, tag);
                    ColumnPredictors.Clear();
                    // a column saved with a loose tolerance stops wherever its start puts it, so answers from different
                    // starts cannot be compared: COLUMN_BENCH_TOL sets both loops' tolerance, the same for every setting
                    var tol = Environment.GetEnvironmentVariable("COLUMN_BENCH_TOL");
                    if (!string.IsNullOrEmpty(tol))
                    {
                        c.Col.ExternalLoopTolerance = double.Parse(tol, CultureInfo.InvariantCulture);
                        c.Col.InternalLoopTolerance = double.Parse(tol, CultureInfo.InvariantCulture);
                    }
                    c.Col.InitialEstimatesProvider = Provider(config);
                    c.Col.AutoUpdateInitialEstimates = config == "B";
                    if (config == "B")
                    {
                        // the estimates the column updates are read only with these on: B is then "start from the last solution"
                        c.Col.UseTemperatureEstimates = true; c.Col.UseLiquidFlowEstimates = true;
                        c.Col.UseVaporFlowEstimates = true; c.Col.UseCompositionEstimates = true;
                    }

                    for (int p = 0; p < factors.Length; p++)
                    {
                        Apply(c, sweep, factors[p]);
                        var sw = Stopwatch.StartNew();
                        string error = "";
                        var task = Task.Run(() => ((ISimulationObject)c.Col).Solve());
                        // Wait rethrows a solve that failed: that is a result of the point, not the end of the benchmark
                        bool finished;
                        try { finished = task.Wait(TimeSpan.FromSeconds(perSolve)); }
                        catch (AggregateException) { finished = true; }
                        sw.Stop();
                        if (!finished)
                        {
                            csv.WriteLine(string.Join(",", Path.GetFileName(path), c.Col.GraphicObject.Tag, sweep, config, p, factors[p].ToString(ci), 0, 0, 0, sw.Elapsed.TotalSeconds.ToString("0.00", ci), "", "", "", "", "", "", "\"TIMEOUT\""));
                            csv.Flush();
                            Environment.Exit(3);   // a spinning solve would hold every later point: end the process
                        }
                        bool ok = !task.IsFaulted;
                        if (!ok) { var ex = task.Exception.GetBaseException(); error = ex.Message.Split('\n')[0].Replace("\"", "'"); }

                        var info = ColumnPredictors.GetLastPrediction(c.Col);
                        var T = ok ? (double[])c.Col.Tf.Clone() : null;
                        var X = ok ? ((double[])c.Col.xf[0]).Concat((double[])c.Col.xf[c.Col.xf.Count - 1]).ToArray() : null;
                        string dT = "", dx = "";
                        if (ok && config == "A") reference[p] = (T, X);
                        if (ok && config != "A" && reference.TryGetValue(p, out var r) && r.T.Length == T.Length)
                        {
                            dT = Enumerable.Range(0, T.Length).Max(i => Math.Abs(T[i] - r.T[i])).ToString("E2", ci);
                            dx = Enumerable.Range(0, X.Length).Max(i => Math.Abs(X[i] - r.X[i])).ToString("E2", ci);
                        }
                        csv.WriteLine(string.Join(",", Path.GetFileName(path), c.Col.GraphicObject.Tag, sweep, config, p, factors[p].ToString(ci),
                            ok ? 1 : 0, c.Col.SolvedByPredictorFallback ? 1 : 0, ok ? c.Col.ic : 0, sw.Elapsed.TotalSeconds.ToString("0.000", ci),
                            info?.Source ?? (config == "B" ? "last solution (B)" : "default"),
                            info == null || double.IsNaN(info.Alpha) ? "" : info.Alpha.ToString("0.###", ci),
                            info == null || double.IsNaN(info.Cosine) ? "" : info.Cosine.ToString("0.###", ci),
                            info == null || double.IsNaN(info.Distance) ? "" : info.Distance.ToString("0.####", ci),
                            dT, dx, "\"" + error + "\""));
                        csv.Flush();
                    }
                    TestContext.Progress.WriteLine($"  {Path.GetFileName(path)} {sweep} {config} done");
                }
            }
        }

        /// <summary>
        /// The use the predictors are for: a sensitivity study that solves the WHOLE flowsheet at each point, columns,
        /// recycles and all. FLOWSHEET_BENCH_CASE names the flowsheet; its largest feed (a stream with no inlet) is
        /// swept +-20 % up and back in 13 points with A (every column on the default estimates), B (every column from its
        /// last solution) and E (every column on the chain). One CSV row per point (FLOWSHEET_BENCH_OUT): solved, wall
        /// time, column solves and their iterations summed, and the largest difference of the products from A's - their
        /// mass flows (relative) and compositions.
        /// </summary>
        [Test]
        public void SweepTheFlowsheet()
        {
            var path = Environment.GetEnvironmentVariable("FLOWSHEET_BENCH_CASE");
            if (string.IsNullOrEmpty(path)) Assert.Ignore("FLOWSHEET_BENCH_CASE names the flowsheet to benchmark");
            var outFile = Environment.GetEnvironmentVariable("FLOWSHEET_BENCH_OUT") ?? "flowsheet-predictors.csv";
            var ci = CultureInfo.InvariantCulture;
            bool header = !File.Exists(outFile);
            using var csv = new StreamWriter(outFile, append: true);
            if (header) csv.WriteLine("case,config,point,factor,solved,seconds,column_solves,column_iterations,max_flow_rel_vs_A,max_x_vs_A,error");

            var factors = UpAndBack(0.8, 1.2, 13);
            var reference = new Dictionary<int, Dictionary<string, double[]>>();
            foreach (var config in new[] { "A", "B", "E" })
            {
                var c = Load(path, null);
                ColumnPredictors.Clear();
                var fstol = Environment.GetEnvironmentVariable("FLOWSHEET_BENCH_TOL");   // every column's loop tolerance, the same for each setting
                foreach (var col in c.Fs.SimulationObjects.Values.OfType<Column>())
                {
                    if (!string.IsNullOrEmpty(fstol))
                    {
                        col.ExternalLoopTolerance = double.Parse(fstol, CultureInfo.InvariantCulture);
                        col.InternalLoopTolerance = double.Parse(fstol, CultureInfo.InvariantCulture);
                    }
                    col.InitialEstimatesProvider = Provider(config);
                    col.AutoUpdateInitialEstimates = config == "B";
                    if (config == "B") { col.UseTemperatureEstimates = true; col.UseLiquidFlowEstimates = true; col.UseVaporFlowEstimates = true; col.UseCompositionEstimates = true; }
                }
                var feed = c.Fs.SimulationObjects.Values.OfType<DWSIM.Thermodynamics.Streams.MaterialStream>()
                             .Where(m => m.GraphicObject != null && !m.GraphicObject.InputConnectors[0].IsAttached && m.GraphicObject.OutputConnectors[0].IsAttached)
                             .OrderByDescending(m => m.GetMassFlow()).First();
                double w0 = feed.GetMassFlow();

                for (int p = 0; p < factors.Length; p++)
                {
                    feed.SetMassFlow(w0 * factors[p]);
                    int solves = 0, iterations = 0;
                    DWSIM.FlowsheetSolver.CustomEvent done = (sender, e, info) =>
                    {
                        if (info is DWSIM.FlowsheetSolver.CalculationArgs a && c.Fs.SimulationObjects.TryGetValue(a.Name, out var o) && o is Column col)
                        { solves++; iterations += col.ic; }
                    };
                    DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationFinished += done;
                    var sw = Stopwatch.StartNew();
                    List<Exception> errors;
                    try { errors = c.Fs is DWSIM.DynamicRunner.Flowsheet dr ? dr.SolveFlowsheet2() : ((DWSIM.Automation.FluentAPI.Flowsheet)c.Keep).TrySolve().ToList(); }
                    finally { sw.Stop(); DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationFinished -= done; }

                    var products = c.Fs.SimulationObjects.Values.OfType<DWSIM.Thermodynamics.Streams.MaterialStream>()
                        .Where(m => m.GraphicObject != null && m.GraphicObject.InputConnectors[0].IsAttached && !m.GraphicObject.OutputConnectors[0].IsAttached)
                        .ToDictionary(m => m.GraphicObject.Tag, m => new[] { m.GetMassFlow() }.Concat((double[])m.GetOverallComposition()).ToArray());
                    string dw = "", dx = "";
                    if (errors.Count == 0 && config == "A") reference[p] = products;
                    if (errors.Count == 0 && config != "A" && reference.TryGetValue(p, out var r))
                    {
                        double mw = 0.0, mx = 0.0;
                        foreach (var kv in products)
                        {
                            if (!r.TryGetValue(kv.Key, out var a) || a.Length != kv.Value.Length) continue;
                            mw = Math.Max(mw, Math.Abs(kv.Value[0] - a[0]) / Math.Max(Math.Abs(a[0]), 1e-9));
                            for (int j = 1; j < a.Length; j++) mx = Math.Max(mx, Math.Abs(kv.Value[j] - a[j]));
                        }
                        dw = mw.ToString("E2", ci); dx = mx.ToString("E2", ci);
                    }
                    csv.WriteLine(string.Join(",", Path.GetFileName(path), config, p, factors[p].ToString(ci), errors.Count == 0 ? 1 : 0,
                        sw.Elapsed.TotalSeconds.ToString("0.00", ci), solves, iterations, dw, dx,
                        "\"" + (errors.Count == 0 ? "" : errors[0].Message.Split('\n')[0].Replace("\"", "'")) + "\""));
                    csv.Flush();
                }
                TestContext.Progress.WriteLine($"  {Path.GetFileName(path)} {config} done");
            }
        }
    }
}
