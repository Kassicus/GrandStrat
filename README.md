# GrandStrat

A grand strategy game in the making. The goal is a strategy game that blends Hearts of Iron, Age of History and Ages of Conflict with the AI-assisted gameplay of Pax Historia.

The first milestone is in place: a world map of 242 countries and territories. Click one to see basic facts about it.

## Running it

1. Open the `GrandStratUnity/` folder with Unity 6000.7.1f1.
2. Open the scene `Assets/GrandStrat/Scenes/WorldMap.unity`.
3. Press Play.

## Controls

| Input | What it does |
| --- | --- |
| Drag with any mouse button | Pan the map |
| Scroll wheel, or `=` and `-` | Zoom in and out |
| `W` `A` `S` `D` or the arrow keys | Pan the map |
| Click a country | Select it and open its panel |
| Click a name under Borders | Jump to that neighbour |
| `F`, or the Locate button | Centre the view on the selected country |
| `Esc`, the × button, or a click on the sea | Clear the selection |

The map wraps around east to west, so you can keep panning across the Pacific.

## How it is put together

Everything for the game lives in `GrandStratUnity/Assets/GrandStrat/`.

| Folder | Contents |
| --- | --- |
| `Scripts/Runtime/Map/` | Map data, drawing, picking, the camera and input |
| `Scripts/Runtime/Geometry/` | Polygon triangulation |
| `Scripts/Editor/` | The importer that bakes the map, and the scene builder |
| `UI/MapHud/` | The on-screen display, built with UI Toolkit |
| `Shaders/` | The two shaders the map is drawn with |
| `Data/` | The baked map: `WorldMap.asset` and `WorldMapGeometry.bytes` |
| `Settings/` | `MapStyle.asset`: the map's colours and line widths |
| `Tests/EditMode/` | Unit tests, including checks on the baked map |

The map is vector data, not a picture. Country shapes are baked in the editor into triangles and border lines, and drawn as meshes at run time, so borders stay sharp at any zoom. A click is resolved by testing the point against the country shapes.

Each country is a `CountryDefinition` in `WorldMap.asset`: names, codes, capital, population, GDP, area, region and the list of countries it borders. Game systems can look countries up by their three-letter id, such as `FRA`.

### Editor menu

- **GrandStrat > World Map > Rebuild Map Data** bakes the map again from the files in `GrandStratUnity/SourceData/`.
- **GrandStrat > World Map > Create Map Scene** builds `WorldMap.unity` again from scratch.

### Tests

Open **Window > General > Test Runner** in Unity and run the EditMode tests.

## Data and credits

- Country shapes and facts are from [Natural Earth](https://www.naturalearthdata.com/), which is in the public domain. See `GrandStratUnity/SourceData/README.md` for what the data covers and where its limits are.
- Triangulation is a C# port of [earcut](https://github.com/mapbox/earcut) by Mapbox, used under the ISC licence. The licence text is at the top of `Earcut.cs`.
