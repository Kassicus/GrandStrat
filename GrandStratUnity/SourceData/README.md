# Source data

The raw files the world map is baked from. Unity does not import this folder. The importer reads these files and writes the baked map to `Assets/GrandStrat/Data/`.

To bake the map again after changing anything here, choose **GrandStrat > World Map > Rebuild Map Data** in the Unity editor. It takes a few seconds and prints a summary of what it did to the Console.

## Natural Earth

| File | Natural Earth dataset | Used for |
| --- | --- | --- |
| `NaturalEarth/ne_10m_admin_1_states_provinces.geojson.gz` | 1:10m Cultural Vectors, Admin 1 – States, Provinces | Every shape on the map, and province names |
| `NaturalEarth/ne_10m_populated_places_simple.geojson.gz` | 1:10m Cultural Vectors, Populated Places | Cities |
| `NaturalEarth/ne_50m_admin_0_countries.geojson` | 1:50m Cultural Vectors, Admin 0 – Countries | The list of countries and the facts about them |

The files are from the `geojson/` folder of <https://github.com/nvkelso/natural-earth-vector> (`master` branch, version 5.2.0-pre), downloaded on 20 December 2026. The two 1:10m files are stored compressed with gzip and are otherwise unchanged. The importer reads `.gz` files directly.

[Natural Earth](https://www.naturalearthdata.com/) is in the public domain. No permission or credit is needed to use it.

## How provinces are made

A province starts as one of Natural Earth's first-level units: a state, region, department and so on. The file has 4,595 of them, and their sizes vary enormously from country to country, so the importer merges some. The map ends up with 3,472 provinces.

| Rule | What happens | Setting |
| --- | --- | --- |
| Small countries | A country or territory with less than 3,000 km² of land is one province, named after the country. | `microCountryKm2` |
| Countries cut very finely | Where a country's typical unit is under 600 km² and at least 80% of its units are tagged with a region, the units are merged into those regions. This applies to seven countries. | `fineUnitMedianKm2`, `regionCoverage` |
| Specks | A unit under 150 km² joins the neighbour in its own country that it shares the most border with. | `speckKm2` |
| Unnamed pieces | A piece with no name joins the nearest named unit of its country. | |
| Tiny islands | An island under 25 km² is left out, unless it is at least a twentieth the size of its province's largest piece. A province always keeps its largest piece. | `minIsletKm2`, `minIsletShare` |
| Simplifying | Boundaries are simplified to within 0.01° of the source. A boundary shared by two provinces is simplified once, so both sides still match. | `simplifyTolerance` |

The settings are fields of `BakeOptions` and `TopologyOptions` in `Assets/GrandStrat/Scripts/Editor/`.

A country's provinces are the units Natural Earth files under it. Units of a dependency that is not a country on this map go to the state it belongs to.

### Names

A province takes Natural Earth's English name for the unit. Three kinds of mistake in those names are put right:

- An English name that is plainly wrong gives way to the local name. This catches a unit named after its whole country ("Denmark" for Hovedstaden), a name that is the first word of the unit's kind ("Federal" for Distrito Federal), and a small unit given the name of a larger one beside it. 18 names are replaced.
- A province that absorbed a speck holding a national capital is named after the capital. Paris, Damascus and Dublin are tiny units in the source and would otherwise vanish into a neighbour that goes by another name. 19 provinces are named this way.
- A name cut off at a hyphen loses the hyphen.

## How cities are chosen

The places file has about 7,300 entries. The map keeps a place if it is a national capital, the seat of a first-level unit, has at least 100,000 people (`cityMinPopulation`), or is one Natural Earth ranks as prominent. A province left with no city gets its largest town, if the file has one. 749 provinces have none.

Each city has a tier from 1 to 4, which decides how far out it shows:

| Tier | Which cities | About how many |
| --- | --- | --- |
| 1 | 5 million people or more, or a capital of 2.5 million or more | 70 |
| 2 | Other national capitals, and cities of 1.5 million or more | 400 |
| 3 | Cities of 300,000 or more | 1,500 |
| 4 | The rest | 2,500 |

Natural Earth's own ranking of how prominent a place is can also lift a city into a tier that its population alone would not reach.

A city belongs to the province its position falls in. A city just off a simplified coast goes to the nearest province.

## How a province's population and output are estimated

Natural Earth has population and GDP for countries, but not for their provinces. The importer shares each country's figures out among its provinces, using the places file as a guide to where people live. A country's provinces always add up exactly to the country.

1. **Townspeople.** Every place in the file, including the small ones the map does not show, counts toward the province it stands in. A city of 250,000 or more (`metroMinPopulation`) is spread over a circle sized for 3,000 people per km² (`metroDensity`), denser toward the middle, so that a metropolis reaches into the provinces around it. The part of the circle that falls in the sea or in another country is ignored. If the places listed add up to more than 85% of the country (`maxUrbanShare`), they are scaled down to that.
2. **The countryside.** The rest of the country's people are shared out by a weight for each province: its habitable land to the power 0.25, times its townspeople (plus a little for empty land) to the power 0.65. Towns draw the countryside around them, and size counts for much less than towns do. Land counts in full up to 50° of latitude and falls to 2% of its area at 62° and beyond.
3. **A limit on crowding.** No province's countryside holds more than 1,500 people per km² (`ruralDensityCap`). What will not fit goes to the country's other provinces.
4. **Output.** A country's GDP is shared out with a townsman counting for twice what a countryman does (`ruralProductivity`).

The settings are fields of `BakeOptions` and `ProvinceEconomyOptions` in `Assets/GrandStrat/Scripts/Editor/`, and the model is `ProvinceEconomyModel`.

Against real figures for about 60 well-known provinces, the estimate is typically within a factor of about 1.5 of the truth. California comes out at 47.9 million (really 39.5), Texas at 27.6 (29.1), Ontario at 14.2 (14.6), Bavaria at 10.5 (13.1), Greater London at 8.8 (8.9) and São Paulo at 45.0 (46.0). The tests hold a sample of provinces to within a factor of 1.7.

## What to know about the data

- **Figures are estimates.** Population and GDP are Natural Earth's own estimates, mostly for 2019. Each country records the year of its figures. City populations are for the wider urban area.
- **Province figures are modelled, not measured.** They are good enough to make a rich, crowded province worth more than an empty one, and no better. The weakest spots are deserts and high plateaus, which get too many people (Tibet about five times too many, Xinjiang nearly three), densely farmed land with few listed cities, which gets too few (Bihar about a quarter of its real population), and city-provinces whose metropolis spills into the neighbours (Delhi, Seoul and Moscow come out at half to two thirds). Every province in a country has much the same output per person, apart from the gap between town and country. Real figures for provinces would need another data source.
- **Area is computed, not looked up.** The importer measures each province from its shape before simplifying it, and a country's area is the sum of its provinces. The tests hold a sample of countries and provinces to within 4% of official figures.
- **Borders are as administered.** Natural Earth draws de facto boundaries. Somaliland and Northern Cyprus are their own entries, and Crimea is a province of Russia. If the game should start from different borders, the place to change them is the starting holder of the provinces concerned.
- **Lakes are land.** The province shapes do not have lakes cut out of them, so the Great Lakes are part of the states and provinces around them. Drawing lakes needs another Natural Earth file.
- **Province sizes are uneven.** The merging rules deal with the extremes, but Italy, France, Uganda, the Philippines and Turkey still have 80 to 110 provinces each, while Germany has 16.
- **Some names repeat.** Where a city and the region around it are separate units with the same English name, both keep it: Moscow, Kyiv and Zagreb, for example. Ids are always unique.
- **City names are Natural Earth's.** Most are English, but a few are local, such as København.
- **Countries include their integral overseas parts.** France includes French Guiana, for example, so France borders Brazil and Suriname.
- **Seven entries have no capital**: Antarctica, Ashmore and Cartier Islands, the French Southern and Antarctic Lands, Heard Island and McDonald Islands, the Indian Ocean Territories, the British Indian Ocean Territory and the Siachen Glacier.

## `capital_overrides.json`

Capitals the importer uses instead of what it finds in the Natural Earth places list. An entry is keyed by the country's three-letter id:

```json
"ZAF": { "name": "Pretoria" },
"NFK": { "name": "Kingston", "lon": 167.96, "lat": -29.06 }
```

With `lon` and `lat`, the position is taken from the entry. Without them, the city is looked up by name in the Natural Earth list.

An entry is needed in three cases: Natural Earth lists several capitals for a country and its first choice is not the official one, it lists the capital under a different country code, or it has no capital for a territory.

A capital is matched to a place of the same name first. If the list has none, a place of another name on the same spot is used, and failing that the capital is added to the map as a city with no population figure. 16 capitals are added this way.
