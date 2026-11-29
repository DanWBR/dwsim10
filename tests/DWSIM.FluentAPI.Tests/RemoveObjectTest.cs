using System;
using System.Collections.Generic;
using DWSIM.Automation.FluentAPI;

namespace DWSIM.FluentAPI.Tests
{
    /// <summary>
    /// Remove takes a block out of the flowsheet and leaves its streams free, so another block can take its place on the
    /// same streams and the flowsheet solves again; Disconnect cuts a connection and keeps both objects.
    /// </summary>
    internal static class RemoveObjectTest
    {
        public static void Run()
        {
            var fs = Flowsheet.Create("RemoveObject")
                .WithCompounds("Methane", "Ethane")
                .WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("FEED").At(300.Kelvin(), 1e6.Pascal())
                .SetCompoundMolarFlow("Methane", 1.0).SetCompoundMolarFlow("Ethane", 1.0);
            var hot = fs.AddMaterialStream("HOT");
            var q = fs.AddEnergyStream("Q");
            fs.AddHeater("E-1").ConnectFeed(feed, 0).ConnectProduct(hot, 0).ConnectEnergyFeed(q, 1)
                .WithOutletTemperature(350.Kelvin());
            Solve(fs, "with the heater");

            fs.Remove("E-1");
            var errors = new List<string>();
            if (fs.Inner.GetFlowsheetSimulationObject("E-1") != null) errors.Add("E-1 is still in the flowsheet");
            if (feed.Object.GraphicObject.OutputConnectors[0].IsAttached) errors.Add("FEED is still connected");
            if (hot.Object.GraphicObject.InputConnectors[0].IsAttached) errors.Add("HOT is still connected");
            if (fs.Inner.GetFlowsheetSimulationObject("Q") == null) errors.Add("the energy stream Q was removed with the block");
            try { fs.Remove("E-1"); errors.Add("a second Remove of E-1 didn't throw"); }
            catch (KeyNotFoundException) { }

            // a cooler on the same streams
            fs.AddCooler("E-2").ConnectFeed(feed, 0).ConnectProduct(hot, 0).ConnectEnergyProduct(q, 1)
                .WithOutletTemperature(280.Kelvin());
            Solve(fs, "with the cooler");
            double t = hot.Object.GetTemperature();
            Console.WriteLine($"HOT after the swap: {t:F3} K");
            if (Math.Abs(t - 280.0) > 1e-6) errors.Add($"HOT is at {t} K after the swap, expected 280 K");

            fs.Disconnect("FEED", "E-2");
            if (feed.Object.GraphicObject.OutputConnectors[0].IsAttached) errors.Add("FEED is still connected to E-2");
            if (fs.Inner.GetFlowsheetSimulationObject("E-2") == null) errors.Add("Disconnect removed E-2");

            if (errors.Count > 0) throw new Exception(string.Join("; ", errors));
        }

        private static void Solve(Flowsheet fs, string when)
        {
            var errs = fs.TrySolve();
            if (errs.Count > 0) throw new Exception($"{when}: {errs[0].Message}");
        }
    }
}
