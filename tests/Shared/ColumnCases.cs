using System;
using DWSIM.Automation.FluentAPI;

namespace DWSIM.Tests.Shared
{
    /// <summary>
    /// Rigorous columns that complete DWSIM's samples for testing column solvers and their initial estimates, built
    /// through the Fluent API: a depropanizer, an ethanol/water column near the azeotrope, a BTX column held to a
    /// distillate purity, and a lean-oil absorber. Linked into the Fluent API tests (each must solve) and the engine
    /// smoke tests (the column predictor benchmark sweeps them).
    /// </summary>
    public static class ColumnCases
    {
        public static Flowsheet Depropanizer()
        {
            var fs = Flowsheet.Create("Depropanizer")
                .WithCompounds("Ethane", "Propane", "Isobutane", "N-butane", "Isopentane", "N-pentane")
                .WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("feed").At(60.0.Celsius(), 17.0.Bar()).WithMolarFlow(100.0.MolPerSecond())
                .WithComposition(c => c.Mole("Ethane", 0.05).Mole("Propane", 0.35).Mole("Isobutane", 0.15)
                                       .Mole("N-butane", 0.25).Mole("Isopentane", 0.10).Mole("N-pentane", 0.10));
            fs.AddDistillationColumn("DEPROPANIZER").WithNumberOfStages(25).WithFeed(feed, 12)
              .WithDistillate(fs.AddMaterialStream("propane")).WithBottoms(fs.AddMaterialStream("butanes plus"))
              .WithCondenserDuty(fs.AddEnergyStream("qc")).WithReboilerDuty(fs.AddEnergyStream("qr"))
              .WithCondenserSpec("Reflux Ratio", 2.5, "")
              .WithReboilerSpec("Product Molar Flow Rate", 60.0, "mol/s")
              .WithTopPressure(16.0.Bar()).WithColumnPressureDrop(0.3.Bar());
            return fs;
        }

        public static Flowsheet EthanolWater()
        {
            var fs = Flowsheet.Create("EthanolWater")
                .WithCompounds("Ethanol", "Water").WithPropertyPackage(PropertyPackages.NRTL);
            var feed = fs.AddMaterialStream("feed").At(85.0.Celsius(), 1.2.Bar()).WithMolarFlow(100.0.MolPerSecond())
                .WithComposition(c => c.Mole("Ethanol", 0.10).Mole("Water", 0.90));
            fs.AddDistillationColumn("BEER COLUMN").WithNumberOfStages(30).WithFeed(feed, 20).WithSolvingMethod("Naphtali-Sandholm").WithMaxIterations(500)
              .WithDistillate(fs.AddMaterialStream("ethanol")).WithBottoms(fs.AddMaterialStream("vinasse"))
              .WithCondenserDuty(fs.AddEnergyStream("qc")).WithReboilerDuty(fs.AddEnergyStream("qr"))
              .WithCondenserSpec("Reflux Ratio", 3.0, "")
              .WithReboilerSpec("Product Molar Flow Rate", 88.0, "mol/s")
              .WithTopPressure(1.01325.Bar()).WithColumnPressureDrop(0.1.Bar());
            return fs;
        }

        public static Flowsheet BtxPurity()
        {
            var fs = Flowsheet.Create("BtxPurity")
                .WithCompounds("Benzene", "Toluene", "O-xylene").WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("feed").At(100.0.Celsius(), 1.5.Bar()).WithMolarFlow(100.0.MolPerSecond())
                .WithComposition(c => c.Mole("Benzene", 0.35).Mole("Toluene", 0.40).Mole("O-xylene", 0.25));
            fs.AddDistillationColumn("BENZENE COLUMN").WithNumberOfStages(30).WithFeed(feed, 15)
              .WithDistillate(fs.AddMaterialStream("benzene")).WithBottoms(fs.AddMaterialStream("toluene plus"))
              .WithCondenserDuty(fs.AddEnergyStream("qc")).WithReboilerDuty(fs.AddEnergyStream("qr"))
              .WithCondenserSpec("Component Fraction", 0.98, "Molar", "Benzene")
              .WithReboilerSpec("Product Molar Flow Rate", 65.0, "mol/s")
              .WithTopPressure(1.2.Bar()).WithColumnPressureDrop(0.2.Bar());
            return fs;
        }

        public static Flowsheet LeanOilAbsorber()
        {
            var fs = Flowsheet.Create("LeanOilAbsorber")
                .WithCompounds("Methane", "Ethane", "Propane", "N-butane", "N-decane")
                .WithPropertyPackage(PropertyPackages.PengRobinson);
            var gas = fs.AddMaterialStream("rich gas").At(30.0.Celsius(), 40.0.Bar()).WithMolarFlow(100.0.MolPerSecond())
                .WithComposition(c => c.Mole("Methane", 0.85).Mole("Ethane", 0.08).Mole("Propane", 0.05).Mole("N-butane", 0.02).Mole("N-decane", 0.0));
            var oil = fs.AddMaterialStream("lean oil").At(30.0.Celsius(), 40.0.Bar()).WithMolarFlow(20.0.MolPerSecond())
                .WithComposition(c => c.Mole("Methane", 0.0).Mole("Ethane", 0.0).Mole("Propane", 0.0).Mole("N-butane", 0.0).Mole("N-decane", 1.0));
            fs.AddAbsorptionColumn("ABSORBER").WithNumberOfStages(10)
              .WithFeed(oil, 0).WithFeed(gas, 9)   // the absorber counts its stages from 0 (the editor's Stage1 is index 0)
              .WithTopProduct(fs.AddMaterialStream("lean gas")).WithBottoms(fs.AddMaterialStream("rich oil"))
              .WithTopPressure(40.0.Bar()).WithColumnPressureDrop(0.2.Bar());
            return fs;
        }

        public static readonly (string File, Func<Flowsheet> Build)[] Cases =
        {
            ("Depropanizer.dwxmz", Depropanizer),
            ("EthanolWaterColumn.dwxmz", EthanolWater),
            ("BtxBenzenePurity.dwxmz", BtxPurity),
            ("LeanOilAbsorber.dwxmz", LeanOilAbsorber),
        };

    }
}
