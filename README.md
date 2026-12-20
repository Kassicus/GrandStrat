# GrandStrat

A grand strategy game in the making. The goal is a strategy game that blends Hearts of Iron, Age of History and Ages of Conflict with the AI-assisted gameplay of Pax Historia.

What is in place so far is the map the game will be played on: 242 countries and territories, divided into 3,472 provinces, with 4,471 cities. Click a country, a province or a city to see basic facts about it. Provinces can change hands, and the countries on the map redraw themselves when they do.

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
| Click the map from far out | Select a country and open its panel |
| Click the map from close in | Select a province and open its panel |
| Click a city's dot | Select the province the city is in |
| Click a country, province or city named in the panel | Jump to it |
| `F`, or the Locate button | Centre the view on the selection |
| `Esc`, the × button, or a click on the sea | Clear the selection |

Provinces appear, and take over from countries as what a click selects, once you zoom in to about the size of a continent. Cities appear in four steps as you zoom: world cities first, then capitals and cities of a million or more, then large cities, then the rest. Capitals have a gold dot.

The map wraps around east to west, so you can keep panning across the Pacific.

## How it is put together

Everything for the game lives in `GrandStratUnity/Assets/GrandStrat/`.

| Folder | Contents |
| --- | --- |
| `Scripts/Runtime/Map/` | Map data, who holds which province, drawing, picking, the camera and input |
| `Scripts/Runtime/Geometry/` | Polygon triangulation |
| `Scripts/Editor/` | The importer that bakes the map, and the scene builder |
| `UI/MapHud/` | The on-screen display, built with UI Toolkit |
| `Shaders/` | The three shaders the map is drawn with: fills, lines and city dots |
| `Data/` | The baked map: `WorldMap.asset` and `WorldMapGeometry.bytes` |
| `Settings/` | `MapStyle.asset`: the map's colours, line widths and the zoom levels at which things appear |
| `Tests/EditMode/` | Unit tests, including checks on the baked map |

The map is vector data, not a picture. Shapes are baked in the editor into triangles and boundary lines, and drawn as meshes at run time, so borders stay sharp at any zoom. A click is resolved by testing the point against the province shapes.

### Provinces are the unit of land

The province is the smallest piece of land on the map, and the only thing that has a shape of its own. Every boundary between two provinces is stored once and shared by both, so neighbours always fit together exactly.

A country has no shape of its own. It is whatever provinces it holds at the moment. `Territory` keeps the holder of each province, and a country's outline, area, neighbours and place on the map are all worked out from that. Changing a holder is one call:

```csharp
WorldMapView map = ...;
int alsace = map.Data.IndexOfProvince("FRA-5273");   // Bas-Rhin
int germany = map.Data.IndexOf("DEU");
map.Territory.SetOwner(alsace, germany);
```

The map recolours the province and moves the border, and the province's panel shows who holds it and whom it belonged to at the start. `Territory.OwnerChanged` and `WorldMapView.OwnerChanged` report each change, and `Territory.Reset()` puts everything back.

### What the data holds

`WorldMap.asset` holds three lists. Entries refer to each other by position in these lists, and each can also be looked up by its id.

- **Countries** (`CountryDefinition`): names, codes, capital, population, GDP and region. The id is the three-letter code, such as `FRA`.
- **Provinces** (`ProvinceDefinition`): name, kind (state, region, department...), the country it starts in, area, whether it has a coast, the provinces it borders and the cities in it. The id is Natural Earth's code for the unit, such as `USA-3536` for Texas.
- **Cities** (`CityDefinition`): name, province, position, population, how prominent it is, and whether it is the capital of a country or the seat of its province. A province lists its seat first, then its other cities by population.

### Editor menu

- **GrandStrat > World Map > Rebuild Map Data** bakes the map again from the files in `GrandStratUnity/SourceData/`.
- **GrandStrat > World Map > Create Map Scene** builds `WorldMap.unity` again from scratch.

### Tests

Open **Window > General > Test Runner** in Unity and run the EditMode tests.

## Data and credits

- Provinces, cities and country facts are from [Natural Earth](https://www.naturalearthdata.com/), which is in the public domain. See `GrandStratUnity/SourceData/README.md` for how the map is made from it and where its limits are.
- Triangulation is a C# port of [earcut](https://github.com/mapbox/earcut) by Mapbox, used under the ISC licence. The licence text is at the top of `Earcut.cs`.
