//    Solves a corpus of flowsheets with every acceleration method of the Recycle block.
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
    /// A benchmark, not a test: run by hand, and ignored in a normal test run, which sets no RECYCLE_CORPUS. It solves every flowsheet of a list with
    /// each acceleration method put on all its recycles, and writes one CSV row per solve - whether it solved, the
    /// unit operation calculations the solver made, the time, and the mass flow of every product stream, so that
    /// the answers of the methods can be compared. The flowsheets are read where they are (the installed DWSIM's
    /// samples and tests folders, say); nothing is copied.
    /// <code>
    /// set RECYCLE_CORPUS=list.txt          (one flowsheet path per line)
    /// set RECYCLE_METHODS=Saved,None,Wegstein,Dominant_Eigenvalue,GlobalBroyden,Anderson,GlobalAnderson
    /// set RECYCLE_OUT=results.csv
    /// set RECYCLE_TIMEOUT=60               (seconds per solve)
    /// set RECYCLE_SHARD=0/3                (this process takes every third flowsheet, from the first)
    /// dotnet test tests\DWSIM.Engine.SmokeTests --filter FullyQualifiedName~RecycleCorpusBenchmark
    /// </code>
    /// "Saved" leaves each recycle's method as the file has it.
    /// </summary>
    [TestFixture, Category("Benchmark")]
    public class RecycleCorpusBenchmark
    {
        [OneTimeSetUp]
        public void RegisterPropertyPackages()
        {
            Settings.AutomationMode = true;
            Settings.InspectorEnabled = false;
            Settings.CultureInfo = "en";
            FlowsheetBase.FlowsheetBase.AddPropPacks();
        }

        [Test]
        public void SolveTheCorpus()
        {
            // without a corpus there is nothing to run, which is every ordinary test run
            var listFile = Environment.GetEnvironmentVariable("RECYCLE_CORPUS");
            if (string.IsNullOrEmpty(listFile)) Assert.Ignore("RECYCLE_CORPUS names the list of flowsheets to benchmark");
            var outFile = Environment.GetEnvironmentVariable("RECYCLE_OUT") ?? "recycle-benchmark.csv";
            var methods = (Environment.GetEnvironmentVariable("RECYCLE_METHODS") ?? "Saved").Split(',').Select(m => m.Trim()).ToArray();
            int timeout = int.Parse(Environment.GetEnvironmentVariable("RECYCLE_TIMEOUT") ?? "60", CultureInfo.InvariantCulture);
            var shard = (Environment.GetEnvironmentVariable("RECYCLE_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();

            var files = File.ReadAllLines(listFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            bool header = !File.Exists(outFile);
            using var csv = new StreamWriter(outFile, append: true);
            if (header) csv.WriteLine("file,method,solved,calculations,seconds,recycles,error,products");

            Settings.SolverTimeoutSeconds = timeout;
            for (int i = 0; i < files.Count; i++)
            {
                if (i % shard[1] != shard[0]) continue;
                foreach (var method in methods)
                {
                    var row = SolveOne(files[i], method);
                    csv.WriteLine(row);
                    csv.Flush();
                    TestContext.Progress.WriteLine($"  [{i + 1}/{files.Count}] {row.Substring(0, Math.Min(row.Length, 160))}");
                }
            }
        }

        private static string SolveOne(string path, string method)
        {
            string name = Path.GetFileName(path);
            int calculations = 0;
            DWSIM.FlowsheetSolver.CustomEvent counter = (sender, e, info) => calculations++;
            var sw = Stopwatch.StartNew();
            try
            {
                var flowsheet = new DWSIM.DynamicRunner.Flowsheet(null, null);
                flowsheet.Init();
                if (path.EndsWith("z", StringComparison.OrdinalIgnoreCase)) flowsheet.LoadZippedXML(path);
                else flowsheet.LoadFromXML(XDocument.Load(path));

                var recycles = flowsheet.SimulationObjects.Values.OfType<Recycle>().ToList();
                if (method != "Saved")
                {
                    var m = (AccelMethod)Enum.Parse(typeof(AccelMethod), method);
                    foreach (var r in recycles) r.AccelerationMethod = m;
                }

                // a flowsheet saved converged starts its solve on the answer; RECYCLE_PERTURB multiplies the flow of
                // every recycle's outlet (the torn stream) by a factor first, so that the loops have to converge
                var perturb = Environment.GetEnvironmentVariable("RECYCLE_PERTURB");
                if (!string.IsNullOrEmpty(perturb))
                {
                    double factor = double.Parse(perturb, CultureInfo.InvariantCulture);
                    foreach (var r in recycles)
                    {
                        var conn = r.GraphicObject.OutputConnectors[0];
                        if (!conn.IsAttached) continue;
                        if (flowsheet.SimulationObjects[conn.AttachedConnector.AttachedTo.Name] is IMaterialStream torn)
                            torn.SetMassFlow(torn.GetMassFlow() * factor);
                    }
                }

                sw.Restart();
                DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationStarted += counter;
                List<Exception> errors;
                try { errors = flowsheet.SolveFlowsheet2(); }
                finally { DWSIM.FlowsheetSolver.FlowsheetSolver.UnitOpCalculationStarted -= counter; sw.Stop(); }

                var products = flowsheet.SimulationObjects.Values
                    .Where(o => o.GraphicObject != null && o.GraphicObject.ObjectType == ObjectType.MaterialStream &&
                                o.GraphicObject.InputConnectors[0].IsAttached && !o.GraphicObject.OutputConnectors[0].IsAttached)
                    .OrderBy(o => o.GraphicObject.Tag, StringComparer.Ordinal)
                    .Select(o => o.GraphicObject.Tag.Replace(";", " ").Replace("=", " ") + "=" +
                                 ((IMaterialStream)o).GetMassFlow().ToString("R", CultureInfo.InvariantCulture));
                var error = errors.Count == 0 ? "" : errors[0].Message.Split('\n')[0];
                return Row(name, method, errors.Count == 0, calculations, sw.Elapsed.TotalSeconds, recycles.Count, error, string.Join(";", products));
            }
            catch (Exception ex)
            {
                sw.Stop();
                return Row(name, method, false, calculations, sw.Elapsed.TotalSeconds, -1, "EXCEPTION " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0], "");
            }
        }

        private static string Row(string file, string method, bool solved, int calcs, double seconds, int recycles, string error, string products)
        {
            static string Q(string s) => "\"" + (s ?? "").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ") + "\"";
            return string.Join(",", Q(file), method, solved ? "1" : "0", calcs.ToString(CultureInfo.InvariantCulture),
                               seconds.ToString("0.00", CultureInfo.InvariantCulture), recycles.ToString(CultureInfo.InvariantCulture),
                               Q(error.Length > 160 ? error.Substring(0, 160) : error), Q(products));
        }
    }
}
