using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GrandStrat.Map;
using UnityEditor;
using UnityEngine;

namespace GrandStrat.EditorTools
{
    /// <summary>
    /// Bakes Natural Earth GeoJSON into the assets the game loads: a <see cref="WorldMapData"/> asset
    /// with the facts about each country, province and city, and a binary file with the province shapes.
    ///
    /// Provinces come from Natural Earth's first-level administrative units (states, regions,
    /// departments...). Where a country's units are too small to be useful on a world map they are
    /// merged; the rules and their thresholds are in <see cref="BakeOptions"/>.
    ///
    /// Run it from GrandStrat &gt; World Map &gt; Rebuild Map Data after changing anything in SourceData/.
    /// </summary>
    public static class NaturalEarthImporter
    {
        // Relative to the project folder (the parent of Assets/).
        public const string CountriesSourcePath = "SourceData/NaturalEarth/ne_50m_admin_0_countries.geojson";
        public const string ProvincesSourcePath = "SourceData/NaturalEarth/ne_10m_admin_1_states_provinces.geojson.gz";
        public const string PlacesSourcePath = "SourceData/NaturalEarth/ne_10m_populated_places_simple.geojson.gz";
        public const string CapitalOverridesPath = "SourceData/capital_overrides.json";

        public const string DataAssetPath = "Assets/GrandStrat/Data/WorldMap.asset";
        public const string GeometryAssetPath = "Assets/GrandStrat/Data/WorldMapGeometry.bytes";

        const string SourceDescription =
            "Natural Earth 1:10m Admin 1 - States and Provinces and Populated Places, with country facts from " +
            "1:50m Admin 0 - Countries (public domain, naturalearthdata.com)";

        public sealed class BakeOptions
        {
            public TopologyOptions topology = new TopologyOptions();

            /// <summary>A country or territory with less land than this (km²) is a single province.</summary>
            public double microCountryKm2 = 3000;

            /// <summary>
            /// Where a country's typical unit (the median) is smaller than this (km²), and its units are
            /// tagged with regions, the units are merged into those regions.
            /// </summary>
            public double fineUnitMedianKm2 = 600;

            /// <summary>The share of a country's units that must carry a region for the merge above to happen.</summary>
            public double regionCoverage = 0.8;

            /// <summary>A unit smaller than this (km²) joins the neighbour in its country it shares the most border with.</summary>
            public double speckKm2 = 150;

            /// <summary>Towns below this population are left out unless they are a capital or a province's only town.</summary>
            public double cityMinPopulation = 100000;

            /// <summary>How far outside any province (map units) a city may sit and still be given to the nearest one.</summary>
            public float cityAssignTolerance = 0.5f;

            /// <summary>
            /// Cities of at least this many people are counted over the land around them rather than at
            /// one spot: the source gives the population of a whole urban area, suburbs and all.
            /// </summary>
            public double metroMinPopulation = 250000;

            /// <summary>
            /// How many people a square kilometre of a big city's urban area holds on average. This sets
            /// how far a city reaches: four million people at 3,000 to the square kilometre fill a
            /// circle some 20 km in radius.
            /// </summary>
            public double metroDensity = 3000;

            /// <summary>How each country's people and output are shared out among its provinces.</summary>
            public ProvinceEconomyOptions economy = new ProvinceEconomyOptions();
        }

        public sealed class BakeResult
        {
            public MapGeometry Geometry;
            public List<CountryDefinition> Countries;
            public List<ProvinceDefinition> Provinces;
            public List<CityDefinition> Cities;
            public BakeReport Report;
        }

        public sealed class BakeReport
        {
            public int countries;
            public int provinces;
            public int cities;

            public int sourceUnits;
            public int microCountries;
            public int regionMergedCountries;
            public int absorbedSpecks;
            public int mergedUnnamed;
            public int correctedNames;
            public int provincesNamedForCapital;
            public readonly List<string> droppedUnits = new List<string>();

            public int countriesWithCapital;
            public int nationalCapitals;
            public int addedCapitals;
            public int placesOffTheMap;
            public int provincesWithoutCity;

            public long people;
            public double gdpMillionsUsd;
            public int provincesWithoutPeople;

            public TopologyReport topology = new TopologyReport();
            public readonly List<string> warnings = new List<string>();

            public override string ToString()
            {
                var sb = new StringBuilder();
                sb.AppendLine($"World map baked: {countries} countries, {provinces} provinces, {cities} cities.");
                sb.AppendLine($"Provinces: {sourceUnits} source units; {microCountries} small countries made single provinces, " +
                              $"{regionMergedCountries} countries merged by region, {absorbedSpecks} specks absorbed, {mergedUnnamed} unnamed pieces attached.");
                sb.AppendLine($"Names: {correctedNames} wrong English names replaced by the local name, " +
                              $"{provincesNamedForCapital} provinces named after the capital they took in.");
                sb.AppendLine($"Shapes: {topology.sourcePoints} source points -> {topology.arcPoints} points in {topology.arcs} arcs " +
                              $"({topology.borderArcs} border, {topology.coastArcs} coast, {topology.seamArcs} seam); " +
                              $"{topology.polygons} polygons, {topology.rings} rings, {topology.points} ring points, {topology.triangles} triangles.");
                sb.AppendLine($"Left out: {topology.droppedIslets} islets, {topology.droppedLakes} lakes" +
                              (droppedUnits.Count > 0 ? $", units {string.Join(", ", droppedUnits)}." : "."));
                sb.AppendLine($"Simplification: {topology.relaxedArcs} arcs given detail back over {topology.repairPasses} passes, " +
                              $"{topology.remainingCrossings} crossings left.");
                sb.AppendLine($"Triangulation: max area deviation {topology.maxTriangulationDeviation:E2}, " +
                              $"{topology.untriangulatedPolygons} polygons without triangles.");
                sb.AppendLine($"Capitals: {countriesWithCapital} of {countries} countries, {nationalCapitals} on the map ({addedCapitals} added from the overrides).");
                sb.AppendLine($"Cities: {provincesWithoutCity} provinces have none; {placesOffTheMap} places were too far from land to keep.");
                sb.AppendLine($"Economy: {people:N0} people and an output of ${gdpMillionsUsd:N0} million shared out among the provinces; " +
                              $"{provincesWithoutPeople} provinces have nobody.");
                if (topology.edgesWithExtraOwners + topology.brokenRings + topology.orphanHoles + topology.arcMismatches > 0)
                {
                    sb.AppendLine($"Source oddities: {topology.edgesWithExtraOwners} edges with more than two owners, {topology.brokenRings} open rings, " +
                                  $"{topology.orphanHoles} holes outside any shape, {topology.arcMismatches} arcs that didn't match their other side.");
                }

                foreach (string warning in warnings) sb.AppendLine("Warning: " + warning);
                return sb.ToString().TrimEnd();
            }
        }

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        [MenuItem("GrandStrat/World Map/Rebuild Map Data", priority = 0)]
        static void RebuildFromMenu()
        {
            Debug.Log(Rebuild().ToString());
        }

        /// <summary>Reads the source data, bakes it, and writes the map assets.</summary>
        public static BakeReport Rebuild()
        {
            string root = ProjectRoot;
            string overridesPath = Path.Combine(root, CapitalOverridesPath);

            BakeResult result = Bake(
                ReadText(Path.Combine(root, CountriesSourcePath)),
                ReadText(Path.Combine(root, ProvincesSourcePath)),
                ReadText(Path.Combine(root, PlacesSourcePath)),
                File.Exists(overridesPath) ? ReadText(overridesPath) : null);

            string geometryFullPath = Path.Combine(root, GeometryAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(geometryFullPath));
            File.WriteAllBytes(geometryFullPath, result.Geometry.ToBytes());
            AssetDatabase.ImportAsset(GeometryAssetPath, ImportAssetOptions.ForceUpdate);

            var data = AssetDatabase.LoadAssetAtPath<WorldMapData>(DataAssetPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<WorldMapData>();
                AssetDatabase.CreateAsset(data, DataAssetPath);
            }

            data.source = SourceDescription;
            data.geometry = AssetDatabase.LoadAssetAtPath<TextAsset>(GeometryAssetPath);
            data.countries = result.Countries;
            data.provinces = result.Provinces;
            data.cities = result.Cities;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);

            // Any map already showing in an open scene picks up the new data.
            foreach (WorldMapView view in Resources.FindObjectsOfTypeAll<WorldMapView>())
            {
                if (view.gameObject.scene.IsValid() && view.isActiveAndEnabled) view.Rebuild();
            }

            return result.Report;
        }

        /// <summary>Gives every province its share of its country's population and output.</summary>
        static void ShareOutEconomy(
            List<SourceCountry> countries, List<ProvinceDefinition> provinces, List<SourcePlace> places, MapGeometry geometry,
            BakeOptions options, BakeReport report)
        {
            var population = new long[countries.Count];
            var gdp = new double[countries.Count];
            for (int c = 0; c < countries.Count; c++)
            {
                population[c] = Math.Max(0, (long)Math.Round(countries[c].Number("POP_EST")));
                gdp[c] = Math.Max(0, countries[c].Number("GDP_MD"));
            }

            var inputs = new ProvinceEconomyModel.Province[provinces.Count];
            for (int p = 0; p < inputs.Length; p++)
            {
                inputs[p] = new ProvinceEconomyModel.Province
                {
                    country = provinces[p].country,
                    areaKm2 = provinces[p].areaKm2,
                    latitude = provinces[p].labelLonLat.y,
                };
            }

            double[] settlement = CountSettlement(places, provinces, geometry, options);
            for (int p = 0; p < inputs.Length; p++) inputs[p].settlement = settlement[p];

            ProvinceEconomyModel.Result shares = ProvinceEconomyModel.Estimate(population, gdp, inputs, options.economy);
            for (int p = 0; p < inputs.Length; p++)
            {
                provinces[p].population = shares.population[p];
                provinces[p].gdpMillionsUsd = shares.gdpMillionsUsd[p];
                report.people += shares.population[p];
                report.gdpMillionsUsd += shares.gdpMillionsUsd[p];
                if (shares.population[p] == 0) report.provincesWithoutPeople++;
            }
        }

        // A big city is sampled on this many rings around its centre, with this many points on each.
        const int MetroRings = 8, MetroSpokes = 16;
        const double KilometresPerDegree = 111.32;

        /// <summary>
        /// Adds up, for every province, the people of the listed towns and cities living in it.
        ///
        /// Every listed place counts, not just the cities that made it onto the map: a village too small
        /// to show still says that people live there. A town counts towards the province it stands in.
        /// A big city is spread over a circle around its centre instead, densest in the middle, and each
        /// part goes to the province it falls in. Only land in the city's own country counts, so a city
        /// on the coast or the border keeps all its people.
        /// </summary>
        static double[] CountSettlement(List<SourcePlace> places, List<ProvinceDefinition> provinces, MapGeometry geometry, BakeOptions options)
        {
            var settlement = new double[provinces.Count];

            var provincesOf = new Dictionary<int, List<int>>();
            for (int p = 0; p < provinces.Count; p++)
            {
                if (!provincesOf.TryGetValue(provinces[p].country, out List<int> list)) provincesOf[provinces[p].country] = list = new List<int>();
                list.Add(p);
            }

            var share = new Dictionary<int, int>();
            foreach (SourcePlace place in places)
            {
                if (place.province < 0 || !(place.population > 0)) continue;

                if (place.population < options.metroMinPopulation || options.metroDensity <= 0)
                {
                    settlement[place.province] += place.population;
                    continue;
                }

                // Equal numbers of people live in each ring, so the inner rings, being smaller, are denser.
                List<int> candidates = provincesOf[provinces[place.province].country];
                double radiusKm = Math.Sqrt(place.population / (Math.PI * options.metroDensity));
                double kmPerDegreeEast = KilometresPerDegree * Math.Max(0.1, Math.Cos(place.lonLat.y * Math.PI / 180));

                share.Clear();
                int onLand = 0;
                for (int ring = 0; ring < MetroRings; ring++)
                {
                    double distanceKm = radiusKm * (ring + 0.5) / MetroRings;
                    for (int spoke = 0; spoke < MetroSpokes; spoke++)
                    {
                        // Every other ring is turned half a step, so the points don't line up.
                        double angle = 2 * Math.PI * (spoke + 0.5 * (ring % 2)) / MetroSpokes;
                        Vector2 point = MapProjection.Project(
                            (float)(place.lonLat.x + distanceKm * Math.Cos(angle) / kmPerDegreeEast),
                            (float)(place.lonLat.y + distanceKm * Math.Sin(angle) / KilometresPerDegree));

                        int province = ProvinceAt(geometry, candidates, place.province, point);
                        if (province < 0) continue;

                        share.TryGetValue(province, out int points);
                        share[province] = points + 1;
                        onLand++;
                    }
                }

                if (onLand == 0)
                {
                    settlement[place.province] += place.population;
                    continue;
                }

                foreach (KeyValuePair<int, int> part in share) settlement[part.Key] += place.population * part.Value / onLand;
            }

            return settlement;
        }

        /// <summary>The province among <paramref name="candidates"/> that contains a point, trying the likeliest one first.</summary>
        static int ProvinceAt(MapGeometry geometry, List<int> candidates, int likeliest, Vector2 point)
        {
            if (MapPicker.ProvinceContains(geometry, likeliest, point)) return likeliest;

            foreach (int candidate in candidates)
            {
                if (candidate != likeliest && MapPicker.ProvinceContains(geometry, candidate, point)) return candidate;
            }

            return -1;
        }

        /// <summary>Reads a text file, unpacking it first when its name ends in .gz.</summary>
        public static string ReadText(string path)
        {
            if (!path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)) return File.ReadAllText(path, Encoding.UTF8);

            using FileStream file = File.OpenRead(path);
            using var unpacked = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(unpacked, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        /// <summary>Bakes GeoJSON text into shapes and definitions without touching any asset.</summary>
        /// <param name="countriesGeoJson">Natural Earth "Admin 0 - Countries". Only the properties are used.</param>
        /// <param name="provincesGeoJson">Natural Earth "Admin 1 - States, Provinces".</param>
        /// <param name="placesGeoJson">Natural Earth "Populated Places", or null for a map without cities.</param>
        /// <param name="capitalOverridesJson">Contents of capital_overrides.json, or null.</param>
        public static BakeResult Bake(
            string countriesGeoJson, string provincesGeoJson, string placesGeoJson, string capitalOverridesJson, BakeOptions options = null)
        {
            options ??= new BakeOptions();
            var report = new BakeReport();

            List<SourceCountry> countries = ReadCountries(countriesGeoJson);
            countries.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            var countryIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            var sovereignIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int c = 0; c < countries.Count; c++)
            {
                countryIndex[countries[c].Id] = c;
                string sovereignCode = countries[c].String("SOV_A3");
                if (sovereignCode.Length > 0 && countries[c].String("ADMIN") == countries[c].String("SOVEREIGNT"))
                {
                    sovereignIndex[sovereignCode] = c;
                }
            }

            // 1. Provinces: read the units, decide which to merge, and build their shapes.
            var topology = new MapTopology();
            List<Unit> units = ReadUnits(provincesGeoJson, topology, countryIndex, sovereignIndex, report);
            List<ProvinceSeed> seeds = GroupUnits(units, topology, countries, countryIndex, options, report, out int[] groupOfUnit);
            MapGeometry geometry = topology.Dissolve(groupOfUnit, seeds.Count, options.topology, report.topology);

            var provinces = new List<ProvinceDefinition>(seeds.Count);
            var neighbors = new SortedSet<int>[seeds.Count];
            var coastal = new bool[seeds.Count];
            for (int p = 0; p < seeds.Count; p++) neighbors[p] = new SortedSet<int>();
            foreach (ArcInfo arc in geometry.Arcs)
            {
                if (arc.right >= 0)
                {
                    neighbors[arc.left].Add(arc.right);
                    neighbors[arc.right].Add(arc.left);
                }
                else if (!arc.seam)
                {
                    coastal[arc.left] = true;
                }
            }

            var scratch = new List<float>();
            for (int p = 0; p < seeds.Count; p++)
            {
                ProvinceSeed seed = seeds[p];
                if (geometry.Provinces[p].polygonCount == 0) report.warnings.Add($"Province {seed.id} ({seed.name}) has no usable shape.");

                provinces.Add(new ProvinceDefinition
                {
                    id = seed.id,
                    name = seed.name.Length > 0 ? seed.name : countries[seed.country].String("NAME"),
                    type = seed.type,
                    country = seed.country,
                    areaKm2 = Math.Round(seed.areaKm2, 1),
                    labelLonLat = LabelPoint(geometry, p, seed.hasLabel, seed.label, scratch),
                    coastal = coastal[p],
                    neighbors = neighbors[p].ToArray(),
                });
            }

            // 2. Capitals and cities.
            List<SourcePlace> places = ReadPlaces(placesGeoJson, countryIndex, sovereignIndex);
            Dictionary<string, Capital> capitals = ResolveCapitals(countries, places, capitalOverridesJson, report);
            List<CityDefinition> cities = BuildCities(places, capitals, countries, provinces, geometry, options, report);

            // A capital's own district is often tiny and has been merged into the unit around it.
            // The province is then named after the capital: Paris, not the department next door.
            foreach (CityDefinition city in cities)
            {
                if (city.capitalOf < 0 || provinces[city.province].country != city.capitalOf) continue;

                List<int> absorbed = seeds[city.province].absorbed;
                if (absorbed == null) continue;

                foreach (int unit in absorbed)
                {
                    if (!topology.UnitContains(unit, city.lonLat.x, city.lonLat.y)) continue;

                    provinces[city.province].name = city.name;
                    provinces[city.province].type = units[unit].type;
                    report.provincesNamedForCapital++;
                    break;
                }
            }

            // 3. People and output. The source has these for countries only, so they are shared out.
            ShareOutEconomy(countries, provinces, places, geometry, options, report);

            // 4. Country facts.
            var areas = new double[countries.Count];
            var provinceCounts = new int[countries.Count];
            foreach (ProvinceDefinition province in provinces)
            {
                areas[province.country] += province.areaKm2;
                provinceCounts[province.country]++;
            }

            var capitalCities = new int[countries.Count];
            for (int c = 0; c < capitalCities.Length; c++) capitalCities[c] = -1;
            for (int i = 0; i < cities.Count; i++)
            {
                if (cities[i].capitalOf >= 0) capitalCities[cities[i].capitalOf] = i;
            }

            var definitions = new List<CountryDefinition>(countries.Count);
            for (int c = 0; c < countries.Count; c++)
            {
                SourceCountry s = countries[c];
                if (provinceCounts[c] == 0) report.warnings.Add($"{s.Id} has no provinces.");

                var definition = new CountryDefinition
                {
                    id = s.Id,
                    iso2 = CodeOrEmpty(s.String("ISO_A2_EH")),
                    iso3 = CodeOrEmpty(s.String("ISO_A3_EH")),
                    name = s.String("NAME"),
                    longName = s.String("NAME_LONG"),
                    formalName = s.String("FORMAL_EN"),
                    sovereign = s.String("SOVEREIGNT"),
                    isDependency = s.String("ADMIN") != s.String("SOVEREIGNT"),
                    type = s.String("TYPE"),
                    continent = s.String("CONTINENT"),
                    region = s.String("REGION_UN"),
                    subregion = s.String("SUBREGION"),
                    population = Math.Max(0, (long)Math.Round(s.Number("POP_EST"))),
                    populationYear = (int)s.Number("POP_YEAR"),
                    gdpMillionsUsd = Math.Max(0, s.Number("GDP_MD")),
                    gdpYear = (int)s.Number("GDP_YEAR"),
                    economy = StripRank(s.String("ECONOMY")),
                    incomeGroup = StripRank(s.String("INCOME_GRP")),
                    areaKm2 = Math.Round(areas[c]),
                    labelLonLat = new Vector2((float)s.Number("LABEL_X"), (float)s.Number("LABEL_Y")),
                    mapColor = (int)s.Number("MAPCOLOR9"),
                    capitalCity = capitalCities[c],
                };

                if (string.IsNullOrEmpty(definition.longName)) definition.longName = definition.name;

                if (capitals.TryGetValue(s.Id, out Capital capital))
                {
                    definition.capital = capital.name;
                    definition.hasCapitalLocation = capital.hasLocation;
                    definition.capitalLonLat = capital.lonLat;
                    report.countriesWithCapital++;
                }
                else
                {
                    definition.capital = string.Empty;
                }

                definitions.Add(definition);
            }

            report.countries = countries.Count;
            report.provinces = provinces.Count;
            report.cities = cities.Count;

            return new BakeResult
            {
                Geometry = geometry,
                Countries = definitions,
                Provinces = provinces,
                Cities = cities,
                Report = report,
            };
        }

        // ---- Source parsing -------------------------------------------------------------------------

        sealed class SourceCountry
        {
            public string Id;
            public Dictionary<string, object> Properties;

            public string String(string key)
            {
                return Text(Properties, key);
            }

            public double Number(string key)
            {
                return NaturalEarthImporter.Number(Properties, key, 0);
            }
        }

        static string Text(Dictionary<string, object> properties, string key)
        {
            return properties.TryGetValue(key, out object value) && value is string s ? CleanText(s) : string.Empty;
        }

        /// <summary>A name without the dangling hyphen or comma the source leaves where it cut one short ("Plzeň-").</summary>
        static string WholeName(string name)
        {
            return name.TrimEnd('-', '\u2013', ',', ' ');
        }

        static double Number(Dictionary<string, object> properties, string key, double fallback)
        {
            return properties.TryGetValue(key, out object value) && value is double d ? d : fallback;
        }

        static List<SourceCountry> ReadCountries(string geoJson)
        {
            var result = new List<SourceCountry>();
            var ids = new HashSet<string>();

            foreach (Dictionary<string, object> feature in Features(geoJson))
            {
                var country = new SourceCountry { Properties = (Dictionary<string, object>)feature["properties"] };
                country.Id = country.String("ADM0_A3");
                if (string.IsNullOrEmpty(country.Id)) throw new FormatException("A country feature has no ADM0_A3 code.");
                if (!ids.Add(country.Id)) throw new FormatException($"Country code {country.Id} appears more than once.");
                result.Add(country);
            }

            return result;
        }

        static IEnumerable<Dictionary<string, object>> Features(string geoJson)
        {
            Dictionary<string, object> root = MiniJson.ParseObject(geoJson);
            if (!(root.TryGetValue("features", out object features) && features is List<object> list))
            {
                throw new FormatException("Expected a GeoJSON FeatureCollection.");
            }

            foreach (object feature in list) yield return (Dictionary<string, object>)feature;
        }

        // ---- Provinces ------------------------------------------------------------------------------

        /// <summary>One first-level administrative unit as Natural Earth lists it.</summary>
        sealed class Unit
        {
            public string code;
            public string name;
            public string localName;
            public string type;
            public string region;
            public string sourceCountry;     // the unit's own country code, which may not be a country on this map
            public string sourceCountryName;
            public int country;              // index of the country it belongs to on this map
            public bool hasLabel;
            public Vector2 label;
            public double areaKm2;

            // Set when a rule merged the unit into something bigger, to name the result.
            public string mergedName;
            public string mergedType;
        }

        /// <summary>A province to be: what to call it and which country it starts in.</summary>
        sealed class ProvinceSeed
        {
            public string id;
            public string name;
            public string type;
            public int country;
            public double areaKm2;
            public bool hasLabel;
            public Vector2 label;

            // Named units that were merged into this province by size alone, when the province kept
            // its largest unit's name. Null otherwise.
            public List<int> absorbed;
        }

        static List<Unit> ReadUnits(
            string geoJson, MapTopology topology, Dictionary<string, int> countryIndex, Dictionary<string, int> sovereignIndex, BakeReport report)
        {
            var units = new List<Unit>();
            var codes = new HashSet<string>();
            var coordinates = new List<double>();

            foreach (Dictionary<string, object> feature in Features(geoJson))
            {
                var properties = (Dictionary<string, object>)feature["properties"];
                if (!(feature["geometry"] is Dictionary<string, object> geometry)) continue;

                var unit = new Unit
                {
                    code = Text(properties, "adm1_code"),
                    name = WholeName(Text(properties, "name_en")),
                    localName = Text(properties, "name"),
                    type = Text(properties, "type_en"),
                    region = Text(properties, "region"),
                    sourceCountry = Text(properties, "adm0_a3"),
                    sourceCountryName = Text(properties, "admin"),
                };

                if (unit.name.Length == 0) unit.name = unit.localName;
                if (unit.code.Length == 0) throw new FormatException("A province feature has no adm1_code.");
                if (!codes.Add(unit.code)) throw new FormatException($"Province code {unit.code} appears more than once.");

                // Territories that aren't countries on this map are filed under the state they belong to.
                if (!countryIndex.TryGetValue(unit.sourceCountry, out unit.country) &&
                    !sovereignIndex.TryGetValue(Text(properties, "sov_a3"), out unit.country))
                {
                    report.droppedUnits.Add(unit.code);
                    continue;
                }

                if (properties.TryGetValue("longitude", out object lon) && lon is double lonValue &&
                    properties.TryGetValue("latitude", out object lat) && lat is double latValue)
                {
                    unit.hasLabel = true;
                    unit.label = new Vector2((float)lonValue, (float)latValue);
                }

                var polygons = new List<List<object>>();
                var shape = (List<object>)geometry["coordinates"];
                switch ((string)geometry["type"])
                {
                    case "Polygon":
                        polygons.Add(shape);
                        break;
                    case "MultiPolygon":
                        foreach (object polygon in shape) polygons.Add((List<object>)polygon);
                        break;
                    default:
                        throw new FormatException($"{unit.code} has unsupported geometry type {geometry["type"]}.");
                }

                int index = topology.AddUnit();
                foreach (List<object> polygon in polygons)
                {
                    for (int r = 0; r < polygon.Count; r++)
                    {
                        coordinates.Clear();
                        foreach (object position in (List<object>)polygon[r])
                        {
                            var pair = (List<object>)position;
                            coordinates.Add((double)pair[0]);
                            coordinates.Add((double)pair[1]);
                        }

                        double area = topology.AddRing(index, coordinates, r > 0);
                        unit.areaKm2 += r > 0 ? -area : area;
                        if (area == 0 && r == 0) break; // without an outer ring there is no polygon
                    }
                }

                unit.areaKm2 = Math.Max(0, unit.areaKm2);
                units.Add(unit);
            }

            report.sourceUnits = units.Count;
            report.correctedNames = CorrectNames(units);
            return units;
        }

        /// <summary>
        /// Natural Earth's English names are matched by machine and a few are plainly wrong. Where one
        /// is the country's own name ("Denmark" for the region around Copenhagen), a type with its
        /// last word cut off ("Federal"), or a name that properly belongs to a larger unit of the
        /// country ("Washington" for the District of Columbia), the local name is used instead.
        /// </summary>
        static int CorrectNames(List<Unit> units)
        {
            var unitsPerCountry = new Dictionary<string, int>(StringComparer.Ordinal);

            // The largest unit of each country that has a name as both its English and its local name.
            var properlyNamed = new Dictionary<(string country, string name), double>();
            foreach (Unit unit in units)
            {
                unitsPerCountry.TryGetValue(unit.sourceCountry, out int count);
                unitsPerCountry[unit.sourceCountry] = count + 1;
                if (!SameName(unit.name, unit.localName)) continue;

                (string, string) key = (unit.sourceCountry, unit.name.ToUpperInvariant());
                properlyNamed.TryGetValue(key, out double largest);
                properlyNamed[key] = Math.Max(largest, unit.areaKm2);
            }

            int corrected = 0;
            foreach (Unit unit in units)
            {
                if (unit.localName.Length == 0 || SameName(unit.name, unit.localName)) continue;

                bool isCountryName = unitsPerCountry[unit.sourceCountry] > 1 && SameName(unit.name, unit.sourceCountryName);
                bool isCutOffType = unit.type.StartsWith(unit.name + " ", StringComparison.OrdinalIgnoreCase);
                bool isTaken = properlyNamed.TryGetValue((unit.sourceCountry, unit.name.ToUpperInvariant()), out double holder) &&
                               holder > unit.areaKm2;
                if (!isCountryName && !isCutOffType && !isTaken) continue;

                unit.name = unit.localName;
                corrected++;
            }

            return corrected;
        }

        static bool SameName(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Union-find over the units, tracking each group's members and area.</summary>
        sealed class Grouping
        {
            readonly int[] parent;
            public readonly double[] area;
            public readonly List<int>[] members;

            public Grouping(List<Unit> units)
            {
                parent = new int[units.Count];
                area = new double[units.Count];
                members = new List<int>[units.Count];
                for (int i = 0; i < units.Count; i++)
                {
                    parent[i] = i;
                    area[i] = units[i].areaKm2;
                    members[i] = new List<int> { i };
                }
            }

            public int Find(int unit)
            {
                while (parent[unit] != unit)
                {
                    parent[unit] = parent[parent[unit]];
                    unit = parent[unit];
                }

                return unit;
            }

            public bool IsRoot(int unit)
            {
                return parent[unit] == unit;
            }

            public int Union(int keep, int absorb)
            {
                keep = Find(keep);
                absorb = Find(absorb);
                if (keep == absorb) return keep;

                parent[absorb] = keep;
                area[keep] += area[absorb];
                members[keep].AddRange(members[absorb]);
                members[absorb] = null;
                return keep;
            }
        }

        /// <summary>
        /// Decides which units become provinces on their own and which are merged, and returns the
        /// provinces in their final order (by country, then id).
        /// </summary>
        static List<ProvinceSeed> GroupUnits(
            List<Unit> units, MapTopology topology, List<SourceCountry> countries, Dictionary<string, int> countryIndex,
            BakeOptions options, BakeReport report, out int[] groupOfUnit)
        {
            var grouping = new Grouping(units);

            var adjacency = new List<(int other, double length)>[units.Count];
            for (int i = 0; i < adjacency.Length; i++) adjacency[i] = new List<(int, double)>();
            foreach (KeyValuePair<long, double> border in topology.UnitBorderLengths())
            {
                int a = (int)(border.Key >> 32);
                int b = (int)(border.Key & 0xFFFFFFFF);
                adjacency[a].Add((b, border.Value));
                adjacency[b].Add((a, border.Value));
            }

            // The group a group shares the most border with, among those `accept` allows; -1 if none.
            int LongestSharedBorder(int root, Func<int, bool> accept)
            {
                var lengths = new SortedDictionary<int, double>();
                foreach (int member in grouping.members[root])
                {
                    foreach ((int other, double length) in adjacency[member])
                    {
                        int otherRoot = grouping.Find(other);
                        if (otherRoot == root || !accept(otherRoot)) continue;
                        lengths.TryGetValue(otherRoot, out double total);
                        lengths[otherRoot] = total + length;
                    }
                }

                int best = -1;
                double longest = 0;
                foreach (KeyValuePair<int, double> entry in lengths)
                {
                    if (entry.Value > longest)
                    {
                        longest = entry.Value;
                        best = entry.Key;
                    }
                }

                return best;
            }

            var bySourceCountry = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < units.Count; i++)
            {
                if (!bySourceCountry.TryGetValue(units[i].sourceCountry, out List<int> list))
                {
                    bySourceCountry.Add(units[i].sourceCountry, list = new List<int>());
                }

                list.Add(i);
            }

            foreach (KeyValuePair<string, List<int>> entry in bySourceCountry)
            {
                List<int> list = entry.Value;
                if (list.Count < 2) continue;

                double total = 0;
                foreach (int unit in list) total += units[unit].areaKm2;

                // Rule 1: a very small country is one province, named after the country.
                if (total < options.microCountryKm2)
                {
                    string wholeName = countryIndex.TryGetValue(entry.Key, out int known)
                        ? countries[known].String("NAME")
                        : units[list[0]].sourceCountryName;
                    foreach (int unit in list)
                    {
                        grouping.Union(list[0], unit);
                        units[unit].mergedName = wholeName;
                        units[unit].mergedType = string.Empty;
                    }

                    report.microCountries++;
                    continue;
                }

                // Rule 2: where the units are tiny (municipalities, boroughs), use the regions they are tagged with.
                List<double> sorted = list.Select(unit => units[unit].areaKm2).OrderBy(area => area).ToList();
                double median = sorted[sorted.Count / 2];
                int withRegion = list.Count(unit => units[unit].region.Length > 0);
                if (median >= options.fineUnitMedianKm2 || withRegion < options.regionCoverage * list.Count) continue;

                var firstOfRegion = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (int unit in list)
                {
                    string region = units[unit].region;
                    if (region.Length == 0) continue;
                    if (firstOfRegion.TryGetValue(region, out int first)) grouping.Union(first, unit);
                    else firstOfRegion.Add(region, unit);
                    units[unit].mergedName = region;
                    units[unit].mergedType = "Region";
                }

                // Units without a region join the region they share the most border with.
                string sourceCountry = entry.Key;
                bool progress = true;
                while (progress)
                {
                    progress = false;
                    foreach (int unit in list)
                    {
                        if (units[unit].mergedName != null) continue;

                        int target = LongestSharedBorder(grouping.Find(unit), root =>
                            units[root].sourceCountry == sourceCountry && units[root].mergedName != null);
                        if (target < 0) continue;

                        units[unit].mergedName = units[target].mergedName;
                        units[unit].mergedType = units[target].mergedType;
                        grouping.Union(target, unit);
                        progress = true;
                    }
                }

                report.regionMergedCountries++;
            }

            // Rule 3: pieces Natural Earth left unnamed (stray islets) join the nearest named unit of their country.
            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];
                if (unit.name.Length > 0 || unit.mergedName != null || !unit.hasLabel) continue;

                int nearest = -1;
                float nearestDistance = float.MaxValue;
                for (int j = 0; j < units.Count; j++)
                {
                    Unit other = units[j];
                    if (j == i || other.country != unit.country || !other.hasLabel) continue;
                    if (other.name.Length == 0 && other.mergedName == null) continue;

                    float distance = DegreesApart(unit.label, other.label);
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearest = j;
                    }
                }

                if (nearest < 0) continue;
                grouping.Union(nearest, i);
                report.mergedUnnamed++;
            }

            // Rule 4: specks join the neighbour in the same country they share the most border with, smallest first.
            var stuck = new HashSet<int>();
            while (true)
            {
                int speck = -1;
                for (int i = 0; i < units.Count; i++)
                {
                    if (!grouping.IsRoot(i) || stuck.Contains(i) || grouping.area[i] >= options.speckKm2) continue;
                    if (speck < 0 || grouping.area[i] < grouping.area[speck]) speck = i;
                }

                if (speck < 0) break;

                int country = units[speck].country;
                int target = LongestSharedBorder(speck, root => units[root].country == country);
                if (target < 0)
                {
                    stuck.Add(speck);
                    continue;
                }

                grouping.Union(target, speck);
                report.absorbedSpecks++;
            }

            // Name each group after its largest unit, or after the rule that made it.
            var seeds = new List<ProvinceSeed>();
            var rootOfSeed = new List<int>();
            for (int i = 0; i < units.Count; i++)
            {
                if (!grouping.IsRoot(i)) continue;

                List<int> members = grouping.members[i];
                int largest = members[0];
                foreach (int member in members)
                {
                    int byArea = units[member].areaKm2.CompareTo(units[largest].areaKm2);
                    if (byArea > 0 || (byArea == 0 && string.CompareOrdinal(units[member].code, units[largest].code) < 0)) largest = member;
                }

                Unit main = units[largest];
                List<int> absorbed = null;
                if (main.mergedName == null && members.Count > 1)
                {
                    absorbed = members.Where(member => member != largest && units[member].name.Length > 0).ToList();
                }

                seeds.Add(new ProvinceSeed
                {
                    id = main.code,
                    name = main.mergedName ?? main.name,
                    type = main.mergedName != null ? main.mergedType : main.type,
                    country = main.country,
                    areaKm2 = grouping.area[i],
                    hasLabel = members.Count == 1 && main.hasLabel,
                    label = main.label,
                    absorbed = absorbed,
                });
                rootOfSeed.Add(i);
            }

            int[] order = Enumerable.Range(0, seeds.Count).ToArray();
            Array.Sort(order, (a, b) =>
            {
                int byCountry = seeds[a].country.CompareTo(seeds[b].country);
                return byCountry != 0 ? byCountry : string.CompareOrdinal(seeds[a].id, seeds[b].id);
            });

            var indexOfRoot = new Dictionary<int, int>();
            var ordered = new List<ProvinceSeed>(seeds.Count);
            for (int i = 0; i < order.Length; i++)
            {
                ordered.Add(seeds[order[i]]);
                indexOfRoot[rootOfSeed[order[i]]] = i;
            }

            groupOfUnit = new int[units.Count];
            for (int i = 0; i < units.Count; i++) groupOfUnit[i] = indexOfRoot[grouping.Find(i)];
            return ordered;
        }

        /// <summary>
        /// Where a province's name goes: Natural Earth's own label point when it is still inside the
        /// shape, otherwise the middle of the province's largest piece.
        /// </summary>
        static Vector2 LabelPoint(MapGeometry geometry, int province, bool hasSourceLabel, Vector2 sourceLabel, List<float> scratch)
        {
            ProvinceShape shape = geometry.Provinces[province];
            if (shape.polygonCount == 0) return sourceLabel;
            if (hasSourceLabel && MapPicker.ProvinceContains(geometry, province, MapProjection.Project(sourceLabel))) return sourceLabel;

            int polygon = shape.largestPolygon;
            RingInfo outer = geometry.Rings[geometry.Polygons[polygon].firstRing];
            double area = 0, cx = 0, cy = 0;
            int end = outer.firstPoint + outer.pointCount;
            for (int i = outer.firstPoint, j = end - 1; i < end; j = i, i++)
            {
                Vector2 a = geometry.Points[j];
                Vector2 b = geometry.Points[i];
                double cross = (double)a.x * b.y - (double)b.x * a.y;
                area += cross;
                cx += (a.x + b.x) * cross;
                cy += (a.y + b.y) * cross;
            }

            Vector2 centre = Math.Abs(area) > 1e-12
                ? new Vector2((float)(cx / (3 * area)), (float)(cy / (3 * area)))
                : geometry.Polygons[polygon].bounds.center;

            // A crescent's centre of mass can fall outside it; slide sideways onto the widest stretch of land.
            if (!MapPicker.PolygonContains(geometry, polygon, centre) &&
                MapPicker.TryGetRowSpan(geometry, polygon, centre.y, centre.x, scratch, out float left, out float right))
            {
                centre.x = (left + right) * 0.5f;
            }

            return MapProjection.Unproject(centre);
        }

        // ---- Capitals -------------------------------------------------------------------------------

        struct Capital
        {
            public string name;
            public bool hasLocation;
            public Vector2 lonLat;
        }

        sealed class SourcePlace
        {
            public string name;
            public string countryCode;
            public string featureClass;
            public bool primaryCapital;
            public double population;
            public int scaleRank;
            public Vector2 lonLat;

            public int country = -1;   // index of the country the place is listed under, if it is on this map
            public int capitalOf = -1;
            public int province = -1;
            public int tier;

            /// <summary>0 = capital, 1 = regional capital, 2 = alternative capital. Only meaningful for Admin-0 places.</summary>
            public int CapitalRank => featureClass == "Admin-0 capital" ? 0 : featureClass == "Admin-0 region capital" ? 1 : 2;

            /// <summary>True for the seat of a first-level unit: a state capital and the like.</summary>
            public bool IsSeat => featureClass.StartsWith("Admin-1", StringComparison.Ordinal);
        }

        static List<SourcePlace> ReadPlaces(string geoJson, Dictionary<string, int> countryIndex, Dictionary<string, int> sovereignIndex)
        {
            var places = new List<SourcePlace>();
            if (string.IsNullOrEmpty(geoJson)) return places;

            foreach (Dictionary<string, object> feature in Features(geoJson))
            {
                var p = (Dictionary<string, object>)feature["properties"];
                if (!(feature["geometry"] is Dictionary<string, object> geometry)) continue;

                var position = (List<object>)geometry["coordinates"];
                var place = new SourcePlace
                {
                    name = Text(p, "name"),
                    countryCode = Text(p, "adm0_a3"),
                    featureClass = Text(p, "featurecla"),
                    primaryCapital = Number(p, "adm0cap", 0) >= 1,
                    population = Math.Max(0, Number(p, "pop_max", 0)),
                    scaleRank = (int)Number(p, "scalerank", 10),
                    lonLat = new Vector2((float)(double)position[0], (float)(double)position[1]),
                };

                if (!countryIndex.TryGetValue(place.countryCode, out place.country) &&
                    !sovereignIndex.TryGetValue(Text(p, "sov_a3"), out place.country))
                {
                    place.country = -1;
                }

                places.Add(place);
            }

            return places;
        }

        static Dictionary<string, Capital> ResolveCapitals(
            List<SourceCountry> countries, List<SourcePlace> allPlaces, string overridesJson, BakeReport report)
        {
            List<SourcePlace> places = allPlaces.Where(p => p.featureClass.StartsWith("Admin-0", StringComparison.Ordinal)).ToList();
            var result = new Dictionary<string, Capital>();

            // Default: the best-ranked capital Natural Earth lists for the country.
            foreach (IGrouping<string, SourcePlace> group in places.GroupBy(p => p.countryCode))
            {
                SourcePlace best = group
                    .OrderBy(p => p.CapitalRank)
                    .ThenBy(p => p.primaryCapital ? 0 : 1)
                    .ThenByDescending(p => p.population)
                    .First();
                result[group.Key] = new Capital { name = best.name, hasLocation = true, lonLat = best.lonLat };
            }

            // Overrides win.
            if (!string.IsNullOrEmpty(overridesJson))
            {
                Dictionary<string, object> root = MiniJson.ParseObject(overridesJson);
                if (root.TryGetValue("capitals", out object capitalsObject) && capitalsObject is Dictionary<string, object> overrides)
                {
                    foreach (KeyValuePair<string, object> entry in overrides)
                    {
                        var fields = (Dictionary<string, object>)entry.Value;
                        string name = fields["name"] as string;
                        if (string.IsNullOrEmpty(name))
                        {
                            report.warnings.Add($"Capital override for {entry.Key} has no name.");
                            continue;
                        }

                        // A position given in the override is used as is. Without one, look the city up by
                        // name, preferring a match in the same country: several capitals share a name.
                        var capital = new Capital { name = name };
                        if (fields.TryGetValue("lon", out object lon) && lon is double lonValue &&
                            fields.TryGetValue("lat", out object lat) && lat is double latValue)
                        {
                            capital.hasLocation = true;
                            capital.lonLat = new Vector2((float)lonValue, (float)latValue);
                        }
                        else
                        {
                            SourcePlace listed = places.Where(p => p.name == name)
                                .OrderBy(p => p.countryCode == entry.Key ? 0 : 1)
                                .FirstOrDefault();
                            if (listed != null)
                            {
                                capital.hasLocation = true;
                                capital.lonLat = listed.lonLat;
                            }
                            else
                            {
                                report.warnings.Add($"Capital override for {entry.Key} names {name}, which has no position.");
                            }
                        }

                        result[entry.Key] = capital;
                    }
                }
            }

            var known = new HashSet<string>(countries.Select(c => c.Id));
            foreach (string code in result.Keys.Where(code => !known.Contains(code)).ToList()) result.Remove(code);
            return result;
        }

        // ---- Cities ---------------------------------------------------------------------------------

        static List<CityDefinition> BuildCities(
            List<SourcePlace> places, Dictionary<string, Capital> capitals, List<SourceCountry> countries,
            List<ProvinceDefinition> provinces, MapGeometry geometry, BakeOptions options, BakeReport report)
        {
            // Research stations and ruins aren't cities.
            List<SourcePlace> candidates = places.Where(p =>
                p.featureClass != "Scientific station" && p.featureClass != "Meteorological Station" && p.featureClass != "Historic place").ToList();

            // Mark each country's capital. Places with the capital's own name are claimed first, for
            // every country, so that a neighbour whose capital is the other half of the same city (North
            // Nicosia) can't take it. Then comes a place of another name on the same spot, and a capital
            // Natural Earth doesn't list at all is added.
            var found = new bool[countries.Count];
            for (int pass = 0; pass < 2; pass++)
            {
                bool byName = pass == 0;
                for (int c = 0; c < countries.Count; c++)
                {
                    if (found[c] || !capitals.TryGetValue(countries[c].Id, out Capital capital) || !capital.hasLocation) continue;

                    SourcePlace match = null;
                    float nearest = byName ? 1.5f : 0.08f;
                    foreach (SourcePlace place in candidates)
                    {
                        if (place.capitalOf >= 0) continue;
                        if (string.Equals(place.name, capital.name, StringComparison.OrdinalIgnoreCase) != byName) continue;

                        float distance = DegreesApart(place.lonLat, capital.lonLat);
                        if (distance > nearest) continue;
                        nearest = distance;
                        match = place;
                    }

                    if (match == null && byName) continue;

                    if (match == null)
                    {
                        match = new SourcePlace
                        {
                            name = capital.name,
                            countryCode = countries[c].Id,
                            featureClass = "Admin-0 capital",
                            scaleRank = 8,
                            lonLat = capital.lonLat,
                        };
                        candidates.Add(match);
                        report.addedCapitals++;
                    }

                    match.capitalOf = c;
                    match.country = c;
                    found[c] = true;
                }
            }

            // Put every place in a province.
            foreach (SourcePlace place in candidates)
            {
                place.province = AssignProvince(geometry, provinces, place, options.cityAssignTolerance);
                if (place.province < 0) report.placesOffTheMap++;
            }

            candidates.RemoveAll(place => place.province < 0);

            // Keep the places that matter: capitals, seats of first-level units, and big towns.
            var keep = new HashSet<SourcePlace>();
            var hasCity = new bool[provinces.Count];
            foreach (SourcePlace place in candidates)
            {
                if (place.capitalOf < 0 && !place.IsSeat && place.population < options.cityMinPopulation && place.scaleRank > 4) continue;
                keep.Add(place);
                hasCity[place.province] = true;
            }

            // A province with none of those still gets its biggest town, if it has one.
            foreach (IGrouping<int, SourcePlace> group in candidates.Where(p => !hasCity[p.province]).GroupBy(p => p.province).ToList())
            {
                keep.Add(group.OrderByDescending(p => p.population).ThenBy(p => p.name, StringComparer.Ordinal).First());
                hasCity[group.Key] = true;
            }

            report.provincesWithoutCity = hasCity.Count(has => !has);

            // Tiers decide how far out a city shows. Roughly: 80 world cities, 400 capitals and
            // million-cities, 1,500 large cities, and the rest. (Natural Earth's own "megacity" flag is
            // too generous to use here: it marks nearly 600 places.)
            foreach (SourcePlace place in keep)
            {
                bool capital = place.capitalOf >= 0;
                if (place.population >= 5e6 || place.scaleRank <= 0 || (capital && place.population >= 2.5e6)) place.tier = 1;
                else if (capital || place.population >= 1.5e6 || place.scaleRank <= 2) place.tier = 2;
                else if (place.population >= 300e3 || place.scaleRank <= 4) place.tier = 3;
                else place.tier = WorldMapData.CityTiers;
            }

            // Most prominent first, so a city's index says roughly how much it matters.
            List<SourcePlace> ordered = keep
                .OrderBy(p => p.tier)
                .ThenBy(p => p.capitalOf >= 0 ? 0 : 1)
                .ThenByDescending(p => p.population)
                .ThenBy(p => p.name, StringComparer.Ordinal)
                .ThenBy(p => p.lonLat.x)
                .ThenBy(p => p.lonLat.y)
                .ToList();

            var cities = new List<CityDefinition>(ordered.Count);
            var byProvince = new List<int>[provinces.Count];
            for (int i = 0; i < ordered.Count; i++)
            {
                SourcePlace place = ordered[i];
                cities.Add(new CityDefinition
                {
                    name = place.name,
                    province = place.province,
                    lonLat = place.lonLat,
                    population = (long)Math.Round(place.population),
                    tier = place.tier,
                    capitalOf = place.capitalOf,
                    adminCapital = place.IsSeat,
                });

                (byProvince[place.province] ??= new List<int>()).Add(i);
                if (place.capitalOf >= 0) report.nationalCapitals++;
            }

            // In each province the main city comes first: the national capital if it is here, otherwise
            // the biggest seat of government, otherwise the biggest town. The rest follow by size.
            for (int p = 0; p < provinces.Count; p++)
            {
                List<int> here = byProvince[p];
                if (here == null) continue;

                int main = here
                    .OrderBy(i => ordered[i].capitalOf >= 0 ? 0 : ordered[i].IsSeat ? 1 : 2)
                    .ThenByDescending(i => ordered[i].population)
                    .ThenBy(i => i)
                    .First();

                var list = new List<int> { main };
                list.AddRange(here.Where(i => i != main).OrderByDescending(i => ordered[i].population).ThenBy(i => i));
                provinces[p].cities = list.ToArray();
            }

            return cities;
        }

        /// <summary>
        /// The province a place belongs to: the one it stands in, unless that belongs to a different
        /// country and one of its own country's provinces is right next to it (simplified borders can
        /// put a border town on the wrong side). Places just off the coast get the nearest province.
        /// </summary>
        static int AssignProvince(MapGeometry geometry, List<ProvinceDefinition> provinces, SourcePlace place, float tolerance)
        {
            Vector2 point = MapProjection.Project(place.lonLat);
            int standingIn = MapPicker.PickProvince(geometry, point);
            if (standingIn >= 0 && (place.country < 0 || provinces[standingIn].country == place.country)) return standingIn;

            if (place.country >= 0)
            {
                // A capital belongs to its country however far its last scrap of land is.
                float reach = standingIn >= 0 ? 0.3f : place.capitalOf >= 0 ? float.MaxValue : tolerance;
                int own = NearestProvince(geometry, provinces, point, place.country, reach);
                if (own >= 0) return own;
            }

            return standingIn >= 0 ? standingIn : NearestProvince(geometry, provinces, point, -1, tolerance);
        }

        static int NearestProvince(MapGeometry geometry, List<ProvinceDefinition> provinces, Vector2 point, int country, float reach)
        {
            int best = -1;
            float bestSquared = reach >= float.MaxValue ? float.MaxValue : reach * reach;
            for (int p = 0; p < provinces.Count; p++)
            {
                if (country >= 0 && provinces[p].country != country) continue;

                ProvinceShape shape = geometry.Provinces[p];
                if (shape.polygonCount == 0 || SquaredDistance(shape.bounds, point) >= bestSquared) continue;

                for (int g = shape.firstPolygon; g < shape.firstPolygon + shape.polygonCount; g++)
                {
                    PolygonInfo polygon = geometry.Polygons[g];
                    if (SquaredDistance(polygon.bounds, point) >= bestSquared) continue;

                    RingInfo outer = geometry.Rings[polygon.firstRing];
                    int end = outer.firstPoint + outer.pointCount;
                    for (int i = outer.firstPoint, j = end - 1; i < end; j = i, i++)
                    {
                        float squared = SquaredDistance(geometry.Points[j], geometry.Points[i], point);
                        if (squared < bestSquared)
                        {
                            bestSquared = squared;
                            best = p;
                        }
                    }
                }
            }

            return best;
        }

        static float SquaredDistance(Rect rect, Vector2 point)
        {
            float dx = Mathf.Max(rect.xMin - point.x, 0f, point.x - rect.xMax);
            float dy = Mathf.Max(rect.yMin - point.y, 0f, point.y - rect.yMax);
            return dx * dx + dy * dy;
        }

        static float SquaredDistance(Vector2 a, Vector2 b, Vector2 point)
        {
            Vector2 along = b - a;
            float lengthSquared = along.sqrMagnitude;
            float t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(point - a, along) / lengthSquared) : 0f;
            return (a + along * t - point).sqrMagnitude;
        }

        /// <summary>Rough distance between two (longitude, latitude) points in degrees, the short way round the world.</summary>
        static float DegreesApart(Vector2 a, Vector2 b)
        {
            float dx = Mathf.Abs(a.x - b.x);
            if (dx > 180f) dx = 360f - dx;
            float dy = a.y - b.y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // ---- Text helpers ---------------------------------------------------------------------------

        static readonly Regex RankPrefix = new Regex(@"^\d+\.\s*", RegexOptions.Compiled);
        static readonly Regex WhitespaceRun = new Regex(@"\s+", RegexOptions.Compiled);

        /// <summary>Trims a name and collapses doubled spaces, which the source has in places ("Washington,  D.C.").</summary>
        static string CleanText(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : WhitespaceRun.Replace(value, " ").Trim();
        }

        /// <summary>Natural Earth prefixes ordered categories with a rank, e.g. "2. High income: nonOECD".</summary>
        static string StripRank(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : RankPrefix.Replace(value, string.Empty);
        }

        /// <summary>Natural Earth writes -99 where a code doesn't exist.</summary>
        static string CodeOrEmpty(string code)
        {
            return string.IsNullOrEmpty(code) || code.StartsWith("-", StringComparison.Ordinal) ? string.Empty : code;
        }
    }
}
