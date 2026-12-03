using System;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Tests.Shared;

namespace DWSIM.FluentAPI.Tests
{
    // Four rigorous columns that complete DWSIM's samples for testing column solvers and their initial estimates: a
    // depropanizer, an ethanol/water column near the azeotrope, a BTX column held to a distillate purity, and a
    // lean-oil absorber. Each must solve; with COLUMN_CASES_SAVE_DIR set they are saved there as .dwxmz, which is how
    // tests/flowsheets/columns/ was made.
    internal static class ColumnCasesTest
    {
        public static void Run()
        {
            var dir = Environment.GetEnvironmentVariable("COLUMN_CASES_SAVE_DIR");
            foreach (var (file, build) in ColumnCases.Cases)
            {
                var fs = build();
                fs.AutoLayout();
                var errors = fs.TrySolve();
                Console.WriteLine($"  {file}: {(errors.Count == 0 ? "solved" : "FAILED " + errors[0].Message.Split('\n')[0])}");
                if (errors.Count > 0) throw new Exception(file + " did not solve: " + string.Join("; ", errors.Select(e => e.Message)));
                if (!string.IsNullOrEmpty(dir)) { Directory.CreateDirectory(dir); fs.Save(Path.Combine(dir, file)); }
            }
        }
    }
}
