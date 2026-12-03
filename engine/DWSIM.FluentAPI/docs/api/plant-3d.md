# 3D Plant (DWSIM 3D)

Everything the DWSIM 3D window does with a flowsheet is available to scripts through `Plant3D`, in the
`DWSIM.Extensions.SolidCraft` extension (namespace `DWSIM.Extensions.SolidCraft.Viewer3D.Fluent`):

- the arrangement of the equipment in 3D;
- the flowsheet built from the 3D plant;
- the site around the plant (buildings, roads, fences, nature, paving), its terrain and its budget;
- the user's own 3D objects;
- an imported 3D model of the plant, with its groups;
- the point clouds of the plant (laser scans): import, measuring, the plant found in them, and the checks of an existing plant;
- the field operator's valves, gauges and PPE areas, the field operations and readings, and the field station;
- the window itself: open, select, capture, flyby video;
- pictures drawn offline, with a chosen view, size, hour, weather and quality.

Lengths are in metres (x east, y north, z up) and turns in degrees, in quarter turns. Every change goes
through the same link the window uses. When a window is open, the change shows in it at once. The checks
are the window's too, so a refused change throws a `Plant3DException` with the message the window would show.

```csharp
using DWSIM.Extensions.SolidCraft.Viewer3D.Fluent;

var fs = Flowsheet.Load("plant.dwxmz");
var plant = fs.Plant3D();

plant.Place("D-100", 0, 0).Place("P-100", 6, -3, 0, 90).Turn("V-100", 180);
plant.Site.Add("controlroom", -25, 20, 180);
plant.Site.AddLine("road", -40, -20, 40, -20);
plant.Site.NewTerrain(-50, -30, 100, 80).Raise(0, 40, 15, 4).Apply();
Console.WriteLine(plant.Site.Budget()["total"]);

plant.Render().Views("IsoSE", "Plan").Time(19.5).Weather("Rain").Clean().SaveTo("pictures");
```

From Python, the entry is `Plant3D.Of(fs.Inner)`, because pythonnet does not call extension methods on
the instance:

```python
clr.AddReference("DWSIM.Extensions.SolidCraft")   # from the extenders folder
from DWSIM.Extensions.SolidCraft.Viewer3D.Fluent import Plant3D
plant = Plant3D.Of(fs.Inner)
plant.Place("D-100", 0, 0)
```

The example [`11_plant_3d.py`](https://github.com/DanWBR/dwsim11/blob/master/engine/DWSIM.FluentAPI/python/examples/11_plant_3d.py)
builds a small plant, arranges it, builds its site and terrain, declares the field items and saves the scene.

## The arrangement and the flowsheet

| Method | What it does |
|---|---|
| `Place(tag, x, y, z = 0, rotation = 0)` | Puts a unit operation (or a site object, by its id) at a place. |
| `Move(tag, dx, dy, dz = 0)`, `Turn(tag, degrees)` | Moves or turns it from where it stands. |
| `Where(tag)`, `Locations()` | Where an item stands (`Location3D`: X, Y, Z, Rotation), or every unit operation. |
| `ResetLayout(tags...)` | Puts the items (all of them without tags) back where the flowsheet drawing places them. |
| `Undo()`, `Redo()` | Takes back, or makes again, the last change of the 3D layout or the site. |
| `Add(objectType, tag, x, y, z, rotation)` | Adds a unit operation where it stands in 3D ("Vessel", "Pump", "HeatExchanger"...) and returns its tag. |
| `AddExtension(paletteKey, tag, x, y, ...)` | Adds a unit operation of an extension, by its key in `Palette()`. |
| `Connect(from, to, fromPort, toPort, streamTag)` | Joins two unit operations with a new material stream and returns its tag; `ConnectEnergy` does it with an energy stream. |
| `Feed(to, ...)`, `Product(from, ...)` | A stream from or to the battery limit. |
| `Disconnect(from, to)`, `Delete(tags...)`, `Rename(tag, newTag)` | As in the window. |
| `ProcessOrder()` | The unit operations in the order the material goes through them (the tour of a flyby). |
| `Scene()`, `SaveScene(path)` | The scene the window gets, as JSON (lengths in mm), or saved to a file. |

## The site

`plant.Site` places the objects of `Catalog()` (each with its kind, name, category, shape, size and
indicative cost); the props of the user's library are kinds too.

| Method | What it does |
|---|---|
| `Add(kind, x, y, rotation, scale, variant, z)` | A point object (a building, a tank, a vehicle, a tree); returns its id. |
| `AddLine(kind, x1, y1, x2, y2, ...)` | A line object (a road, a path, a fence, a wall, a hedge, a row of trees). |
| `AddArea(kind, x1, y1, x2, y2, x3, y3, ...)` | An area (asphalt, concrete, gravel, a parking lot, a bund, woods). |
| `Place(id, x, y, z, rotation)`, `Remove(ids...)`, `RemoveInside(x0, y0, x1, y1)` | Moves, removes, or bulldozes everything that touches a rectangle. |
| `Objects()` | The objects of the site. |
| `Budget()` | The indicative cost of the site by category (USD of 2026), the earthworks, and the embodied CO2. |
| `NewTerrain(x0, y0, width, depth, cell)`, `EditTerrain()` | A terrain to shape with `Raise`, `Lower`, `Level` and `Water`, then `Apply()`. |
| `Terrain()`, `SetTerrain(t)`, `ClearTerrain()` | The terrain as the flowsheet keeps it. |

## The user's own 3D objects

`plant.Props` brings model files into the library of this computer (glTF, GLB, FBX, OBJ, STL, PLY, 3D DWF,
IFC; STEP, IGES, Rhino and FreeCAD through SolidCraft): `Import(path, name, category, cost, height)`,
`Edit(...)`, `Remove(id)`, `Find(id)`, `All()`. `Folder` sets where the library lives. A prop's `Kind`
places it with `Site.Add`.

## The 3D model of the plant

`plant.Model.Import(path)` reads a model of the plant and waits until DWSIM has cut it into groups and
proposed the flowsheet object of each equipment group. `Info()` and `Groups()` describe the result.
`Assign(group, tag)`, `Accept(group)`, `Role(group, role)`, `Merge(groups...)`, `Split(group, islands...)`
and `Create(group, objectType)` do what the review of the window does. `Suggest()` proposes again
after the flowsheet changed, and `Remove()` stops using the model. A group that you change gets an id
of its own, so read the groups again after a change.

## Point clouds

`plant.Clouds` works with the laser scans of the plant. The flowsheet keeps the path of each file and
where the cloud sits in the plant, and it never keeps the points. DWSIM indexes a file once into a
cache on the computer (`%LOCALAPPDATA%/DWSIM/Plant3DClouds`), and it makes the cache again from the
file when a flowsheet comes from another computer. Lengths are in metres, in the frame of the plant.
A cloud is named by its id or by its file name, and the name can be left out (`null`) while the
flowsheet has only one cloud.

| Method | What it does |
|---|---|
| `Import(path)` | Adds an E57, LAS, PTS, PTX, XYZ or PLY file, waits until DWSIM has indexed it and returns its info. |
| `List()`, `Info(cloud)`, `IdOf(cloud)` | The clouds of the flowsheet: id, name, count, place, hidden volumes, scanner stations and deviation map. |
| `Place(cloud, x, y, z, rotation)`, `Show(cloud, shown)`, `Remove(cloud)` | Moves and turns a cloud in the plant, shows or hides it, or takes it out of the flowsheet. |
| `Pick(origin, direction, width)`, `PointBelow(x, y, fromZ)` | The first point of the clouds along a ray, which is what a click of the window finds; null when the ray misses. |
| `Fit(kind, x, y, z, cloud)` | Fits a `cylinder` (a pipe or a shell), a `line` (a pipe followed through its bends), a `plane` or a `sphere` to the points round a point. The answer has `ok` and the sizes of the shape. |
| `Create(fit, objectType, tag)`, `Adopt(fit, tag)` | Makes a unit operation from a fitted cylinder or sphere, or gives an object of the flowsheet the place and the size of the fit. |
| `Extract(cloud, replace)`, `CancelExtract()` | Finds the plant in the cloud (ground, walls, lines, shells, spheres and bodies) and makes it the plant model, to be reviewed with `plant.Model`. |
| `Bridge(cloud, schedule)` | What the extraction says to the simulation: the lines of the field with their hydraulic profiles, and the sizes of the equipment beside those of the simulation. |
| `ApplyLine(line, target, schedule, ...)`, `Accept(tag, quantities...)` | Writes the profile of a line of the field to a Pipe Segment (or to a new one in the place of a stream), or the field values of an object (`diameter`, `length`, `orientation`). |
| `HideVolume(min, max, name, cloud)`, `RestoreVolume(index, cloud)` | Hides the points inside a box (what was demolished), or shows them again. |
| `Clashes(tolerance, tags...)` | The objects that have points of the clouds inside them. Without tags it tests the new ones: the equipment the scan did not see, and the lines that start or end at one of them. |
| `Deviation(cloud, range, against)`, `ClearDeviation(cloud)` | Writes the deviation map, which is the distance of each point to the flowsheet's equipment (`flowsheet`) or to the plant model (`model`). |
| `WriteSynthetic(path, angleStep, noise, stationSpacing, maxRange)` | Writes a synthetic scan of the plant as the 3D window draws it, to try these tools without a real scan. |
| `Busy()` | What runs in the background: `importing`, `extracting`, `comparing` or null. |

`Import`, `Extract` and `Deviation` wait for the end of their work and throw a `Plant3DException` when
it fails. A fit that starts on the side of a pipe is better than one that starts on its top or its
bottom, because a scanner on the ground does not see the top of a line. `Extract`, `Clashes` and
`Deviation` do not change the simulation; only `Create`, `Adopt`, `ApplyLine` and `Accept` write to
the flowsheet.

```csharp
var clouds = fs.Plant3D().Clouds;
clouds.WriteSynthetic(@"C:\scans\plant.e57");           // or a scan of the real plant
var cloud = clouds.Import(@"C:\scans\plant.e57");
clouds.Place(null, 0, 0, 0, 0);                          // a new cloud is centred on the plant

// a click from the side of a line, 4.5 m up, and the pipe round the point it finds
var point = clouds.Pick(new[] { 2.0, 0.4, 4.5 }, new[] { -1.0, 0, 0 });
var pipe = clouds.Fit("cylinder", point[0], point[1], point[2]);
Console.WriteLine(2000 * (double)pipe["radius"] + " mm, " + pipe["nominal"]["text"]);

// the new equipment against the existing plant, and how far the plant is from the flowsheet
foreach (var clash in clouds.Clashes(0.05)["items"]) Console.WriteLine(clash["tag"] + ": " + clash["points"] + " points inside");
Console.WriteLine(clouds.Deviation(null, 0.1)["deviationText"]);
```

```python
clouds = plant.Clouds
clouds.WriteSynthetic(r"C:\scans\plant.e57")
clouds.Import(r"C:\scans\plant.e57")
clouds.Place(None, 0, 0, 0, 0)
print(clouds.Clashes(0.05)["text"])
```

The sample "DWSIM 3D - Existing Plant against a Point Cloud" that comes with DWSIM has a small
synthetic scan beside it and a new drum that stands across a scanned line.

## The field operator

`plant.Field` declares what exists only in the field:

- `AddValve(tag, standsBy, x, y, size)` and `ValveEffect(valve, object, property, closed, open)` declare a valve;
- `AddGauge(tag, object, property, units, min, max, divisions, x, y)` declares a gauge;
- `AddArea(name, kind, around, radius)` or `AddAreaAt(name, kind, x, y, radius)`, with `AreaNeeds(name, items...)`, declare a PPE area.

It also acts in the field, as the field operator of the 3D window does:

- `Operate(tag, opening)` turns a manual valve, the bypass of a control valve or a field valve;
- `Readings()` and `GaugeValue(tag)` give the readings;
- `Read(gauge, value)`, `Radio(text)`, `Ppe(who, items...)`, `Position(x, y)` and `Touch(tag)` report what the operator does.

When an Operator Training session runs on the flowsheet, the operations go to its journal. `StartStation(password, port)`,
`StationStatus()` and `StopStation()` run the field station, and `RadioToField(text)` speaks to the connected field operator.

## The window and pictures

| Method | What it does |
|---|---|
| `Open(compatibilityRenderer, mute)` | Opens the DWSIM 3D window and waits until it is connected; `IsOpen` tells. |
| `Select(tags...)` | Selects objects in the flowsheet and in the window. |
| `Highlight(color, tags...)` | Marks objects in a colour of their own ("#rrggbb"), now or when the window opens, and in the pictures; with no tags the mark is cleared. |
| `Highlighted()` | The ids of the objects the mark covers. |
| `Capture(view, width, height)`, `CaptureTo(path, ...)` | A picture of the open window, PNG. |
| `Close()` | Closes the window. |
| `RecordFlyby(folder, fps, secondsPerUnit)` | Records a flyby video (MP4 when ffmpeg is found) and returns its file. |
| `Render()` | Pictures without opening the window for the user: `Views(...)`, `Size(w, h)`, `Time(hour)`, `Weather(name)`, `Quality(name)`, `Zoom(factor)`, `Focus(tag)`, `Clean()`, `AllLabels()`, `HideEquipment()`, `After(seconds)`, then `SaveTo(folder)`. |

The views are IsoSE, IsoSW, IsoNW, IsoNE, Plan, Front, Back, Left and Right. The weathers are Clear,
Cloudy, Rain, Storm, Snow and Fog, and the qualities are Low, Medium and High. `Render()` starts the
window with a saved scene; the window draws on the screen for a few seconds and closes.

## The protocol

`plant.Link` is the link of the open window, or a link of the `Plant3D` object's own when no window
is open, and `plant.Send(message)` sends any message of `SceneProtocol` to it, for what the methods above
do not cover.
