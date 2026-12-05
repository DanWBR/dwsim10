# 14 — Water Electrolyzer

An electrolyzer fed 2 MW of power at 65 % efficiency (thermoneutral basis):
that share of the power splits water and the rest leaves as waste heat. The
power stream goes on the electrolyzer's energy port 1, the hydrogen leaves on
outlet 0 and the oxygen on outlet 1. The feed is given as pure water by
compound: a stream given only a total flow is an equal-molar mixture of every
compound in the flowsheet, which here would feed hydrogen and oxygen too.
The hydrogen outlet is saturated with water, so the example reports the
hydrogen in it.

=== "Python"

    ```python
    from DWSIM.Automation.FluentAPI import Flowsheet, PropertyPackages, Q

    fs = (Flowsheet.Create("PyEL")
          .WithCompounds("Water", "Hydrogen", "Oxygen")
          .WithPropertyPackage(PropertyPackages.PengRobinson))

    water  = (fs.AddMaterialStream("DI-water")
              .At(Q.Kelvin(298), Q.Bar(2))
              .SetCompoundMassFlow("Water",    0.5)
              .SetCompoundMassFlow("Hydrogen", 0.0)
              .SetCompoundMassFlow("Oxygen",   0.0))
    power  = fs.AddEnergyStream("PV-power").WithEnergyFlow(Q.Megawatts(2))
    h2_out = fs.AddMaterialStream("H2")
    o2_out = fs.AddMaterialStream("O2")

    el = (fs.AddWaterElectrolyzer("EL-1")
            .WithEfficiencyPercent(65)
            .ConnectEnergyFeed(power, 1)
            .ConnectFeed(water)
            .ConnectProduct(h2_out, 0)
            .ConnectProduct(o2_out, 1))

    fs.AutoLayout(); fs.Solve()
    h2 = h2_out.MassFlowKgPerSecond * h2_out.OverallMassFraction("Hydrogen")
    print(f"H2 flow = {h2*3600:.2f} kg/h")
    ```

=== "C#"

    ```csharp
    using DWSIM.Automation.FluentAPI;

    var fs = Flowsheet.Create("EL")
        .WithCompounds("Water", "Hydrogen", "Oxygen")
        .WithPropertyPackage(PropertyPackages.PengRobinson);

    var water = fs.AddMaterialStream("DI-water")
        .At(298.Kelvin(), 2.Bar())
        .SetCompoundMassFlow("Water",    0.5)
        .SetCompoundMassFlow("Hydrogen", 0.0)
        .SetCompoundMassFlow("Oxygen",   0.0);
    var power = fs.AddEnergyStream("PV-power").WithEnergyFlow(2.0.Megawatts());
    var h2 = fs.AddMaterialStream("H2");
    var o2 = fs.AddMaterialStream("O2");

    fs.AddWaterElectrolyzer("EL-1")
      .WithEfficiencyPercent(65)
      .ConnectEnergyFeed(power, 1)
      .ConnectFeed(water)
      .ConnectProduct(h2, 0)
      .ConnectProduct(o2, 1);

    fs.AutoLayout();
    fs.Solve();
    var h2kgs = h2.MassFlowKgPerSecond * h2.OverallMassFraction("Hydrogen");
    System.Console.WriteLine($"H2 = {h2kgs*3600:F2} kg/h");
    ```

=== "VB.NET"

    ```vbnet
    Imports DWSIM.Automation.FluentAPI

    Dim fs = Flowsheet.Create("EL") _
        .WithCompounds("Water", "Hydrogen", "Oxygen") _
        .WithPropertyPackage(PropertyPackages.PengRobinson)

    Dim water = fs.AddMaterialStream("DI-water") _
        .At(298.0.Kelvin(), 2.0.Bar()) _
        .SetCompoundMassFlow("Water", 0.5) _
        .SetCompoundMassFlow("Hydrogen", 0.0) _
        .SetCompoundMassFlow("Oxygen", 0.0)
    Dim power = fs.AddEnergyStream("PV-power").WithEnergyFlow(2.0.Megawatts())
    Dim h2 = fs.AddMaterialStream("H2")
    Dim o2 = fs.AddMaterialStream("O2")

    fs.AddWaterElectrolyzer("EL-1") _
      .WithEfficiencyPercent(65) _
      .ConnectEnergyFeed(power, 1) _
      .ConnectFeed(water) _
      .ConnectProduct(h2, 0) _
      .ConnectProduct(o2, 1)

    fs.AutoLayout()
    fs.Solve()
    Dim h2kgs = h2.MassFlowKgPerSecond * h2.OverallMassFraction("Hydrogen")
    Console.WriteLine($"H2 = {h2kgs * 3600:F2} kg/h")
    ```
