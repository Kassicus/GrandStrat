# Source data

The raw files the world map is baked from. Unity does not import this folder. The importer reads these files and writes the baked map to `Assets/GrandStrat/Data/`.

To bake the map again after changing anything here, choose **GrandStrat > World Map > Rebuild Map Data** in the Unity editor.

## Natural Earth

| File | Natural Earth dataset | Used for |
| --- | --- | --- |
| `NaturalEarth/ne_50m_admin_0_countries.geojson` | 1:50m Cultural Vectors, Admin 0 – Countries | Country shapes and facts |
| `NaturalEarth/ne_50m_populated_places_simple.geojson` | 1:50m Cultural Vectors, Populated Places | Capital cities and their positions |

Both files are unchanged copies from the `geojson/` folder of <https://github.com/nvkelso/natural-earth-vector> (`master` branch, version 5.2.0-pre), downloaded on 20 December 2026.

[Natural Earth](https://www.naturalearthdata.com/) is in the public domain. No permission or credit is needed to use it.

### What to know about the data

- **Figures are estimates.** Population and GDP are Natural Earth's own estimates, mostly for 2019. Each country records the year of its figures.
- **Area is computed, not looked up.** The importer measures each country's area from its shape. Coastlines are simplified at this scale, so areas differ a little from official figures. The tests hold a sample of countries to within 4%.
- **Borders are as administered.** Natural Earth draws de facto boundaries, which is why places such as Somaliland and Northern Cyprus appear as their own entries.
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
