# GrandStrat

A grand strategy game in the making. The goal is a strategy game that blends Hearts of Iron, Age of History and Ages of Conflict with the AI-assisted gameplay of Pax Historia.

What is in place so far:

- **The map** the game will be played on: 242 countries and territories, divided into 3,472 provinces, with 4,471 cities. Click a country, a province or a city to see basic facts about it. Provinces can change hands, and the countries on the map redraw themselves when they do.
- **A simple economy** on top of it. Every province has people and an output. A calendar runs, each country banks income from the provinces it holds and keeps a pool of manpower, and you can take charge of a country.
- **Research and infrastructure.** A country researches technologies, and each one unlocks things to build in its provinces: civil ones such as rail networks, data centers and a space center, and military ones such as army bases, naval bases and air bases. This is the groundwork for raising military units, which will cost money and men and need somewhere to be based.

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
| `Esc`, the × button, or a click on the sea | Clear the selection. With a window open, `Esc` closes the window instead |
| `Space`, or the Pause / Resume button | Stop and start the calendar. The game starts paused |
| `1` `2` `3`, or the speed buttons | Run the calendar at 2, 8 or 30 days a second |
| The Play button on a country's panel | Take charge of that country. Release hands it back |
| `R`, or the Research block in the top bar | Open and close the Research window, to choose what your country researches |
| `B`, or the Build… button on a province's panel | Open and close the Build window for the selected province. Only on land you hold |
| Click a notice under the top bar | Go to what it is about: the Research window, or the province where something was finished |

Provinces appear, and take over from countries as what a click selects, once you zoom in to about the size of a continent. Cities appear in four steps as you zoom: world cities first, then capitals and cities of a million or more, then large cities, then the rest. Capitals have a gold dot.

The map wraps around east to west, so you can keep panning across the Pacific.

## The economy

The game starts on 1 January 2026, paused, with you watching. Until you take a country you are an observer, and every country simply banks its income.

| Rule | How it works | Setting |
| --- | --- | --- |
| Income | Each month a country banks a twelfth of 3% of the yearly output of the provinces it holds. | `budgetShare` |
| Occupied land | A province held by a country other than the one it started in pays half, and gives no manpower. | `occupiedYield` |
| Manpower | A country can call on 1.5% of the people in the provinces that are its own. The pool starts full. | `manpowerShare` |
| Recovery | Manpower that has been spent comes back over 24 months. A pool that is over its limit, after losing land, is kept but does not grow. | `manpowerRecoveryMonths` |
| Starting money | A country begins with a year of income in its treasury. | `startingTreasuryMonths` |

The settings are on the `Game` object in the scene, under **Economy**. There is no upkeep yet. That will come with military units.

A country's population and GDP on its panel are those of the provinces it holds, so they move with its borders. When they differ from where the country started, the panel shows the starting figure beside them.

## Research

Every country makes research points each month and spends them on one technology at a time. A technology is finished when its cost is covered, and what is left over goes to the next one.

| Rule | How it works | Setting |
| --- | --- | --- |
| Research each month | 1 point, plus half the square root of the output reaching the country in billions of dollars, plus what its universities, data centers and space center add. France, at $2,716 billion, makes 1 + ½ × √2,716 ≈ 27. Big economies research faster, but not in proportion. | `researchBase`, `researchPerRootBillion` |
| Occupied land | Counts at half towards research, as it does towards income. | `occupiedYield` |
| No project | Points are saved for the next project, up to a year's worth. Changing project costs nothing: the points move with you. | `researchBankMonths` |
| Head start | A country begins with what it would have researched in three years, taken in the order the technologies are listed. The United States starts with nine of the twelve, France with six, Burundi with none. | `headStartMonths` |

| Technology | Tier | Points | Needs | Unlocks |
| --- | --- | --- | --- | --- |
| Modern Logistics | 1 | 100 | | Rail network, Commercial port |
| Grid Modernisation | 1 | 100 | | Power grid |
| Field Engineering | 1 | 100 | | Fortifications |
| Naval Engineering | 1 | 100 | | Naval base |
| Military Aviation | 2 | 250 | Field Engineering | Air base |
| Industrial Automation | 2 | 250 | Grid Modernisation | Industrial zone |
| Digital Networks | 2 | 250 | Grid Modernisation | Data center |
| Rocketry | 3 | 600 | Military Aviation | Missile battery |
| Carrier Aviation | 3 | 600 | Naval Engineering, Military Aviation | Carrier dock |
| Advanced Reactors | 3 | 600 | Industrial Automation | Nuclear plant |
| High-Speed Rail | 3 | 600 | Modern Logistics, Industrial Automation | High-speed line |
| Orbital Launch | 4 | 1,200 | Rocketry, Digital Networks | Space center |

Only the country you play chooses projects and builds. The others keep what they started with for now.

## Infrastructure

Buildings are how a province is developed. They are bought from the treasury on the province's Build window.

- A building is **paid for at the start** and does nothing until it is finished.
- A province builds **one thing at a time**.
- Most buildings have **levels**. Each level costs and takes as much again as the first: level 2 costs twice the first level and takes twice as long.
- The price is a fixed sum plus a share of the province's starting output, so a building that raises output pays back at the same rate in a rich province as in a poor one.
- Buildings **stay with the land** and work for whoever holds it. An occupier may build. What was still being built when a province changes hands is lost, and not paid back.
- Roads and railways make everything after them in the province **build faster**.

| Civil building | Needs | Each level gives | Levels | Cost of the first level | Months |
| --- | --- | --- | --- | --- | --- |
| Road network | | +3% output, builds 10% faster | 2 | $20M + 0.5% of output | 6 |
| University | | Research: 0.5 a month for each $100B of the province's output | 2 | $100M + 0.8% | 12 |
| Rail network | Modern Logistics | +5% output, builds 20% faster | 2 | $300M + 1.2% | 18 |
| Commercial port | Modern Logistics, a coast | +6% output | 2 | $200M + 1% | 12 |
| Power grid | Grid Modernisation | +6% output | 2 | 1.2% | 9 |
| Industrial zone | Industrial Automation | +10% output | 3 | 2% | 12 |
| Data center | Digital Networks | Research: 1 a month for each $100B of output, and +2% output | 3 | $1B + 1% | 12 |
| Nuclear plant | Advanced Reactors | +12% output | 1 | $6B + 1.5% | 30 |
| High-speed line | High-Speed Rail | +8% output, builds 30% faster | 1 | $2B + 2% | 24 |
| Space center | Orbital Launch | +25 research a month. One per country | 1 | $15B | 36 |

| Military building | Needs | Each level gives | Levels | Cost of the first level | Months |
| --- | --- | --- | --- | --- | --- |
| Army base | | +2 army capacity, +10% manpower from the province | 2 | $400M | 9 |
| Fortifications | Field Engineering | +1 defence | 3 | $300M + 0.2% | 9 |
| Naval base | Naval Engineering, a coast | +4 naval capacity | 2 | $3B | 18 |
| Air base | Military Aviation | +3 air capacity | 2 | $2B | 12 |
| Missile battery | Rocketry | +2 defence | 1 | $2.5B | 12 |
| Carrier dock | Carrier Aviation, a coast | +6 naval capacity, +2 air capacity | 1 | $8B | 30 |

Output, manpower, research and build speed take effect today. **Capacity and defence are recorded but do nothing yet**: they are what military units will be raised against and fought over, and a country's panel already totals them under Bases.

The technologies and buildings are data, in `Settings/GameRules.asset`. Select it to change a cost, add a building or add a technology. The asset checks itself and warns in the Console about anything that does not add up, such as a building that needs a technology that is not there. **Reset to the game's own rules** in its context menu puts back the lists above.

### In code

`GameSession` (on the `Game` object) owns the calendar and the economy, and knows which country the player has taken. `WorldEconomy`, `Research` and `Infrastructure` are plain C# with no Unity dependencies beyond the map data, so the rules are covered by unit tests.

```csharp
GameSession session = ...;
WorldMapView map = ...;
WorldEconomy economy = session.Economy;
int france = session.PlayerCountry;

double money = economy.TreasuryOf(france);        // in millions of US dollars
long men = economy.ManpowerOf(france);

// What raising a unit will look like: take the money and the men together, or neither.
if (economy.TrySpend(france, 250, 10000)) { /* raise it */ }

// Research and building, for the country the player has taken.
RuleSet rules = economy.Rules;
session.StartResearch(rules.IndexOfTechnology("rocketry"));

int province = map.Data.IndexOfProvince("FRA-5274");   // Bouches-du-Rhône
int navalBase = rules.IndexOfBuilding("navalbase");
BuildBlock inTheWay = economy.CheckBuild(france, province, navalBase);   // None, NeedsCoast, NotResearched, CannotAfford...
if (inTheWay == BuildBlock.None) session.Build(province, navalBase);

// What units will ask of a country's bases, and of the province they fight over.
double fleets = economy.Infrastructure.EffectOf(EffectKind.NavalCapacity, france);
double defence = economy.Infrastructure.EffectOfProvince(EffectKind.Defence, province);
```

`GameClock.DayPassed` and `MonthPassed` are the hooks for anything else that should happen on the calendar. `GameSession.Changed` is raised whenever a figure a display might show has changed, and `ResearchCompleted` and `BuildingCompleted` when something is finished.

## How it is put together

Everything for the game lives in `GrandStratUnity/Assets/GrandStrat/`.

| Folder | Contents |
| --- | --- |
| `Scripts/Runtime/Map/` | Map data, who holds which province, drawing, picking, the camera and input |
| `Scripts/Runtime/Simulation/` | The calendar, the economy, research, infrastructure and the game in progress |
| `Scripts/Runtime/Simulation/Rules/` | What a technology and a building are, and the ones the game comes with |
| `Scripts/Runtime/Geometry/` | Polygon triangulation |
| `Scripts/Editor/` | The importer that bakes the map, and the scene builder |
| `UI/MapHud/` | The on-screen display, built with UI Toolkit |
| `Shaders/` | The three shaders the map is drawn with: fills, lines and city dots |
| `Data/` | The baked map: `WorldMap.asset` and `WorldMapGeometry.bytes` |
| `Settings/` | `MapStyle.asset`: the map's colours, line widths and the zoom levels at which things appear. `GameRules.asset`: the technologies and buildings |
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
- **Provinces** (`ProvinceDefinition`): name, kind (state, region, department...), the country it starts in, area, an estimate of its population and yearly output, whether it has a coast, the provinces it borders and the cities in it. The id is Natural Earth's code for the unit, such as `USA-3536` for Texas.
- **Cities** (`CityDefinition`): name, province, position, population, how prominent it is, and whether it is the capital of a country or the seat of its province. A province lists its seat first, then its other cities by population.

### Editor menu

- **GrandStrat > World Map > Rebuild Map Data** bakes the map again from the files in `GrandStratUnity/SourceData/`.
- **GrandStrat > World Map > Create Map Scene** builds `WorldMap.unity` again from scratch.
- **GrandStrat > Rules > Create Game Rules Asset** makes `GameRules.asset` if it is missing. An asset that is already there is left alone.

### Tests

Open **Window > General > Test Runner** in Unity and run the EditMode tests.

## Data and credits

- Provinces, cities and country facts are from [Natural Earth](https://www.naturalearthdata.com/), which is in the public domain. See `GrandStratUnity/SourceData/README.md` for how the map is made from it and where its limits are.
- Triangulation is a C# port of [earcut](https://github.com/mapbox/earcut) by Mapbox, used under the ISC licence. The licence text is at the top of `Earcut.cs`.
