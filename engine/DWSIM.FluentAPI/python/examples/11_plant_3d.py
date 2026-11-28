"""
The DWSIM 3D plant from Python: arrange the equipment, build the site around the plant, shape the
terrain, declare the field operator's items, read the budget, and save the scene (and, with
DWSIM_RENDER=1, pictures drawn by the DWSIM 3D window).

The 3D plant lives in the SolidCraft extension (extenders folder). Its entry is
Plant3D.Of(fs.Inner); in C# the same object is fs.Plant3D(). Lengths are in metres and turns in
degrees (quarter turns).
"""
import os
import sys
import clr

DWSIM_BIN = os.environ.get(
    "DWSIM_BIN",
    r"C:\Users\danie\source\repos\DanWBR\DWSIM_Private\DWSIM\bin\x64\Debug",
)
for folder in ("", "extenders", "unitops", "ppacks"):
    sys.path.append(os.path.join(DWSIM_BIN, folder))
clr.AddReference("DWSIM.Automation.FluentAPI")
clr.AddReference("DWSIM.Extensions.SolidCraft")

from DWSIM.Automation.FluentAPI import Flowsheet, PropertyPackages, Q  # noqa: E402
from DWSIM.Extensions.SolidCraft.Viewer3D.Fluent import Plant3D  # noqa: E402


def build():
    fs = (Flowsheet.Create("Plant3D example")
          .WithCompound("Water")
          .WithPropertyPackage(PropertyPackages.SteamTables))
    feed = fs.AddMaterialStream("1").At(Q.Kelvin(360.0), Q.Bar(5.0)).WithMassFlow(Q.KgPerSecond(2.0))
    drum_in = fs.AddMaterialStream("2")
    vapour = fs.AddMaterialStream("3")
    liquid = fs.AddMaterialStream("4")
    pumped = fs.AddMaterialStream("5")
    fs.AddValve("V-100").ConnectFeed(feed, 0).ConnectProduct(drum_in, 0).WithOutletPressure(Q.Bar(1.2))
    fs.AddSeparator("D-100").ConnectFeed(drum_in, 0).ConnectProduct(vapour, 0).ConnectProduct(liquid, 1)
    fs.AddPump("P-100").ConnectFeed(liquid, 0).ConnectProduct(pumped, 0).WithOutletPressure(Q.Bar(4.0))
    fs.Solve()
    return fs


def main():
    fs = build()
    plant = Plant3D.Of(fs.Inner)

    # the arrangement: the drum in the middle, the valve before it, the pump after it
    plant.Place("D-100", 0, 0).Place("V-100", -8, 0).Place("P-100", 6, -3, 0, 90)
    for item in plant.Locations():
        print(item)

    # the site: a control room, a workshop, a road, a fence and a paved yard
    site = plant.Site
    site.Add("controlroom", -25, 20, 180)
    site.Add("workshop", 25, 25)
    site.AddLine("road", -40, -20, 40, -20)
    site.AddLine("fence", -35, -15, 35, -15, 35, 35, -35, 35, -35, -15)
    site.AddArea("concrete", -15, -10, 15, -10, 15, 10, -15, 10)

    # a hill behind the plant and a pond beside it
    site.NewTerrain(-50, -30, 100, 80, 1.0).Raise(0, 40, 15, 4).Water(30, -5, 4).Apply()

    # the field operator: a drain valve at the drum, a local gauge on its liquid, and a noise area at the pump
    field = plant.Field
    field.AddValve("XV-101", standsBy="D-100", size=50)
    field.AddGauge("TI-101", "4", "PROP_MS_0", "C", 0, 150, 10)
    field.AddArea("P-100 noise area", "noise", "P-100", 4.0)
    print("TI-101 shows", round(field.GaugeValue("TI-101"), 1), "C")

    budget = site.Budget()
    print("site budget:", budget["total"], budget["currency"], "embodied", budget["co2e_kg"], "kg CO2e")

    plant.SaveScene("plant3d_scene.json")
    print("scene saved to plant3d_scene.json")

    if os.environ.get("DWSIM_RENDER") == "1":
        pictures = (plant.Render().Views("IsoSE", "Plan").Size(1600, 1000)
                    .Time(17.5).Weather("Clear").Clean().SaveTo(os.path.abspath("plant3d_pictures")))
        for view in pictures.Keys:
            print(view, pictures[view])


if __name__ == "__main__":
    main()
