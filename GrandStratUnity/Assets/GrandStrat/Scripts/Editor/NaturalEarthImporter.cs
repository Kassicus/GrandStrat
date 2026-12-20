using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GrandStrat.Geometry;
using GrandStrat.Map;
using UnityEditor;
using UnityEngine;

namespace GrandStrat.EditorTools
{
    /// <summary>
    /// Bakes Natural Earth GeoJSON into the assets the game loads: a <see cref="WorldMapData"/> asset
    /// with the facts about each country, and a binary file with their shapes.
    ///
    /// Run it from GrandStrat &gt; World Map &gt; Rebuild Map Data after changing anything in SourceData/.
    /// </summary>
    public static class NaturalEarthImporter
    {
        // Relative to the project folder (the parent of Assets/).
        public const string CountriesSourcePath = "SourceData/NaturalEarth/ne_50m_admin_0_countries.geojson";
        public const string PlacesSourcePath = "SourceData/NaturalEarth/ne_50m_populated_places_simple.geojson";
        public const string CapitalOverridesPath = "SourceData/capital_overrides.json";

        public const string DataAssetPath = "Assets/GrandStrat/Data/WorldMap.asset";
        public const string GeometryAssetPath = "Assets/GrandStrat/Data/WorldMapGeometry.bytes";

        const string SourceDescription =
            "Natural Earth 1:50m Admin 0 - Countries and Populated Places (public domain, naturalearthdata.com)";

        const double EarthRadiusKm = 6371.0088;
        const double Deg2Rad = Math.PI / 180.0;

        public sealed class BakeResult
        {
            public MapGeometry Geometry;
            public List<CountryDefinition> Countries;
            public BakeReport Report;
        }

        public sealed class BakeReport
        {
            public int countries;
            public int polygons;
            public int rings;
            public int points;
            public int triangles;
            public int borderEdges;
            public int coastEdges;
            public int seamEdges;
            public int countriesWithCapital;
            public int skippedRings;
            public int untriangulatedPolygons;
            public double maxTriangulationDeviation;
            public readonly List<string> warnings = new List<string>();

            public override string ToString()
            {
                var sb = new StringBuilder();
                sb.AppendLine($"World map baked: {countries} countries, {polygons} polygons, {rings} rings, {points} points, {triangles} triangles.");
                sb.AppendLine($"Edges: {borderEdges} land border, {coastEdges} coast, {seamEdges} seam.");
                sb.AppendLine($"Capitals: {countriesWithCapital} of {countries} countries.");
                sb.AppendLine($"Triangulation: max area deviation {maxTriangulationDeviation:E2}, {untriangulatedPolygons} polygons without triangles, {skippedRings} degenerate rings skipped.");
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
            string countriesJson = File.ReadAllText(Path.Combine(root, CountriesSourcePath), Encoding.UTF8);
            string placesJson = File.ReadAllText(Path.Combine(root, PlacesSourcePath), Encoding.UTF8);
            string overridesPath = Path.Combine(root, CapitalOverridesPath);
            string overridesJson = File.Exists(overridesPath) ? File.ReadAllText(overridesPath, Encoding.UTF8) : null;

            BakeResult result = Bake(countriesJson, placesJson, overridesJson);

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
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);

            // Any map already showing in an open scene picks up the new data.
            foreach (WorldMapView view in Resources.FindObjectsOfTypeAll<WorldMapView>())
            {
                if (view.gameObject.scene.IsValid() && view.isActiveAndEnabled) view.Rebuild();
            }

            return result.Report;
        }

        /// <summary>Bakes GeoJSON text into geometry and country definitions without touching any asset.</summary>
        /// <param name="countriesGeoJson">Natural Earth "Admin 0 - Countries" feature collection.</param>
        /// <param name="placesGeoJson">Natural Earth "Populated Places" feature collection, or null.</param>
        /// <param name="capitalOverridesJson">Contents of capital_overrides.json, or null.</param>
        public static BakeResult Bake(string countriesGeoJson, string placesGeoJson, string capitalOverridesJson)
        {
            var report = new BakeReport();
            List<SourceCountry> source = ReadCountries(countriesGeoJson);
            source.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

            int n = source.Count;
            var lonLat = new List<Vector2>(100000);
            var rings = new List<RingInfo>();
            var polygons = new List<PolygonInfo>();
            var shapes = new CountryShape[n];

            // 1. Lay the points out country by country, polygon by polygon, ring by ring.
            for (int c = 0; c < n; c++)
            {
                shapes[c].firstPolygon = polygons.Count;
                shapes[c].firstPoint = lonLat.Count;

                foreach (List<object> polygon in source[c].Polygons)
                {
                    int polygonIndex = polygons.Count;
                    int firstRing = rings.Count;

                    for (int r = 0; r < polygon.Count; r++)
                    {
                        List<Vector2> ring = CleanRing((List<object>)polygon[r]);
                        bool isHole = r > 0;
                        if (ring.Count < 3)
                        {
                            report.skippedRings++;
                            if (!isHole) break; // without an outer ring there is no polygon
                            continue;
                        }

                        // Outer rings run counter-clockwise, holes clockwise.
                        if ((SignedArea(ring) > 0) == isHole) ring.Reverse();

                        rings.Add(new RingInfo
                        {
                            firstPoint = lonLat.Count,
                            pointCount = ring.Count,
                            polygon = polygonIndex,
                            isHole = isHole,
                        });
                        lonLat.AddRange(ring);
                    }

                    if (rings.Count > firstRing)
                    {
                        polygons.Add(new PolygonInfo { firstRing = firstRing, ringCount = rings.Count - firstRing, country = c });
                    }
                }

                shapes[c].polygonCount = polygons.Count - shapes[c].firstPolygon;
                shapes[c].pointCount = lonLat.Count - shapes[c].firstPoint;
                if (shapes[c].polygonCount == 0) report.warnings.Add($"{source[c].Id} has no usable geometry.");
            }

            // 2. Classify every edge and derive which countries border each other.
            var edgeKinds = new byte[lonLat.Count];
            var neighbors = new SortedSet<int>[n];
            for (int c = 0; c < n; c++) neighbors[c] = new SortedSet<int>();
            var firstSeen = new Dictionary<EdgeKey, (int point, int country)>(lonLat.Count);

            foreach (RingInfo ring in rings)
            {
                int country = polygons[ring.polygon].country;
                for (int i = ring.firstPoint; i < ring.firstPoint + ring.pointCount; i++)
                {
                    Vector2 a = lonLat[i];
                    Vector2 b = lonLat[MapGeometry.NextInRing(ring, i)];

                    if (IsSeam(a, b))
                    {
                        edgeKinds[i] = (byte)EdgeKind.Seam;
                        report.seamEdges++;
                        continue;
                    }

                    var key = new EdgeKey(a, b);
                    if (!firstSeen.TryGetValue(key, out (int point, int country) first))
                    {
                        firstSeen.Add(key, (i, country));
                    }
                    else if (first.country != country)
                    {
                        edgeKinds[first.point] = (byte)EdgeKind.Border;
                        edgeKinds[i] = (byte)EdgeKind.BorderDuplicate;
                        neighbors[country].Add(first.country);
                        neighbors[first.country].Add(country);
                    }
                }
            }

            foreach (byte kind in edgeKinds)
            {
                if (kind == (byte)EdgeKind.Border) report.borderEdges++;
                else if (kind == (byte)EdgeKind.Coast) report.coastEdges++;
            }

            // 3. Triangulate each polygon in map space, the space it is drawn in.
            var projected = new Vector2[lonLat.Count];
            for (int i = 0; i < projected.Length; i++) projected[i] = MapProjection.Project(lonLat[i]);

            var triangles = new List<int>(lonLat.Count * 3);
            for (int c = 0; c < n; c++)
            {
                shapes[c].firstIndex = triangles.Count;

                for (int p = shapes[c].firstPolygon; p < shapes[c].firstPolygon + shapes[c].polygonCount; p++)
                {
                    PolygonInfo polygon = polygons[p];
                    int firstPoint = rings[polygon.firstRing].firstPoint;
                    int pointCount = 0;
                    int[] holes = polygon.ringCount > 1 ? new int[polygon.ringCount - 1] : null;
                    for (int r = 0; r < polygon.ringCount; r++)
                    {
                        if (r > 0) holes[r - 1] = pointCount;
                        pointCount += rings[polygon.firstRing + r].pointCount;
                    }

                    var coords = new double[pointCount * 2];
                    for (int i = 0; i < pointCount; i++)
                    {
                        coords[i * 2] = projected[firstPoint + i].x;
                        coords[i * 2 + 1] = projected[firstPoint + i].y;
                    }

                    List<int> local = Earcut.Triangulate(coords, holes);
                    if (local.Count == 0)
                    {
                        report.untriangulatedPolygons++;
                        continue;
                    }

                    report.maxTriangulationDeviation = Math.Max(report.maxTriangulationDeviation, Earcut.Deviation(coords, holes, local));
                    foreach (int index in local) triangles.Add(firstPoint + index);
                }

                shapes[c].indexCount = triangles.Count - shapes[c].firstIndex;
            }

            var geometry = new MapGeometry
            {
                LonLat = lonLat.ToArray(),
                EdgeKinds = edgeKinds,
                Rings = rings.ToArray(),
                Polygons = polygons.ToArray(),
                Countries = shapes,
                Triangles = triangles.ToArray(),
            };
            geometry.ComputeDerived();

            // 4. Country facts.
            Dictionary<string, Capital> capitals = ResolveCapitals(source, placesGeoJson, capitalOverridesJson, report);
            var definitions = new List<CountryDefinition>(n);
            for (int c = 0; c < n; c++)
            {
                SourceCountry s = source[c];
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
                    areaKm2 = Math.Round(AreaKm2(geometry, c)),
                    labelLonLat = new Vector2((float)s.Number("LABEL_X"), (float)s.Number("LABEL_Y")),
                    mapColor = (int)s.Number("MAPCOLOR9"),
                    neighbors = neighbors[c].Select(i => source[i].Id).ToList(),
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

            report.countries = n;
            report.polygons = polygons.Count;
            report.rings = rings.Count;
            report.points = lonLat.Count;
            report.triangles = triangles.Count / 3;

            return new BakeResult { Geometry = geometry, Countries = definitions, Report = report };
        }

        // ---- Source parsing -------------------------------------------------------------------------

        sealed class SourceCountry
        {
            public string Id;
            public Dictionary<string, object> Properties;
            public List<List<object>> Polygons; // each polygon is a list of rings

            public string String(string key)
            {
                return Properties.TryGetValue(key, out object value) && value is string s ? CleanText(s) : string.Empty;
            }

            public double Number(string key)
            {
                return Properties.TryGetValue(key, out object value) && value is double d ? d : 0;
            }
        }

        static List<SourceCountry> ReadCountries(string geoJson)
        {
            var result = new List<SourceCountry>();
            var ids = new HashSet<string>();

            foreach (Dictionary<string, object> feature in Features(geoJson))
            {
                var properties = (Dictionary<string, object>)feature["properties"];
                if (!(feature["geometry"] is Dictionary<string, object> geometry)) continue;

                var country = new SourceCountry { Properties = properties, Polygons = new List<List<object>>() };
                country.Id = country.String("ADM0_A3");
                if (string.IsNullOrEmpty(country.Id)) throw new FormatException("A country feature has no ADM0_A3 code.");
                if (!ids.Add(country.Id)) throw new FormatException($"Country code {country.Id} appears more than once.");

                var coordinates = (List<object>)geometry["coordinates"];
                switch ((string)geometry["type"])
                {
                    case "Polygon":
                        country.Polygons.Add(coordinates);
                        break;
                    case "MultiPolygon":
                        foreach (object polygon in coordinates) country.Polygons.Add((List<object>)polygon);
                        break;
                    default:
                        throw new FormatException($"{country.Id} has unsupported geometry type {geometry["type"]}.");
                }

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

        /// <summary>Converts a GeoJSON ring to points, dropping the closing point and any repeats.</summary>
        static List<Vector2> CleanRing(List<object> ring)
        {
            var points = new List<Vector2>(ring.Count);
            foreach (object position in ring)
            {
                var pair = (List<object>)position;
                var point = new Vector2((float)(double)pair[0], (float)(double)pair[1]);
                if (points.Count == 0 || points[points.Count - 1] != point) points.Add(point);
            }

            if (points.Count > 1 && points[0] == points[points.Count - 1]) points.RemoveAt(points.Count - 1);
            return points;
        }

        // ---- Geometry helpers -----------------------------------------------------------------------

        /// <summary>Twice the signed area of a ring; positive when counter-clockwise.</summary>
        static double SignedArea(List<Vector2> ring)
        {
            double sum = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i, i++)
            {
                sum += (double)ring[j].x * ring[i].y - (double)ring[i].x * ring[j].y;
            }

            return sum;
        }

        /// <summary>
        /// An edge that exists only because the source cut a polygon at the antimeridian or closed it
        /// along the pole. Drawing it would put a line across the map's wrap seam.
        /// </summary>
        static bool IsSeam(Vector2 a, Vector2 b)
        {
            const float edgeOfMap = 179.999f;
            const float pole = -89.9f;
            return (Mathf.Abs(a.x) >= edgeOfMap && Mathf.Abs(b.x) >= edgeOfMap) || (a.y <= pole && b.y <= pole);
        }

        /// <summary>Land area of a country on the sphere, from its longitude/latitude rings.</summary>
        static double AreaKm2(MapGeometry geometry, int country)
        {
            CountryShape shape = geometry.Countries[country];
            double total = 0;
            for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
            {
                PolygonInfo polygon = geometry.Polygons[p];
                for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                {
                    RingInfo ring = geometry.Rings[r];
                    double sum = 0;
                    int end = ring.firstPoint + ring.pointCount;
                    for (int i = ring.firstPoint, j = end - 1; i < end; j = i, i++)
                    {
                        Vector2 a = geometry.LonLat[j];
                        Vector2 b = geometry.LonLat[i];
                        sum += (b.x - a.x) * Deg2Rad * (2 + Math.Sin(a.y * Deg2Rad) + Math.Sin(b.y * Deg2Rad));
                    }

                    double area = Math.Abs(sum) * EarthRadiusKm * EarthRadiusKm / 2;
                    total += ring.isHole ? -area : area;
                }
            }

            return Math.Max(0, total);
        }

        readonly struct EdgeKey : IEquatable<EdgeKey>
        {
            readonly float ax, ay, bx, by;

            public EdgeKey(Vector2 a, Vector2 b)
            {
                // Direction-independent: the two countries sharing a border walk it in opposite directions.
                if (a.x > b.x || (a.x == b.x && a.y > b.y)) (a, b) = (b, a);
                ax = a.x;
                ay = a.y;
                bx = b.x;
                by = b.y;
            }

            public bool Equals(EdgeKey other)
            {
                return ax == other.ax && ay == other.ay && bx == other.bx && by == other.by;
            }

            public override bool Equals(object obj)
            {
                return obj is EdgeKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(ax, ay, bx, by);
            }
        }

        // ---- Capitals -------------------------------------------------------------------------------

        struct Capital
        {
            public string name;
            public bool hasLocation;
            public Vector2 lonLat;
        }

        sealed class Place
        {
            public string name;
            public string country;
            public int rank;        // 0 = capital, 1 = regional capital, 2 = alternative capital
            public bool primary;
            public double population;
            public Vector2 lonLat;
        }

        static Dictionary<string, Capital> ResolveCapitals(
            List<SourceCountry> countries, string placesGeoJson, string overridesJson, BakeReport report)
        {
            var places = new List<Place>();
            if (!string.IsNullOrEmpty(placesGeoJson))
            {
                foreach (Dictionary<string, object> feature in Features(placesGeoJson))
                {
                    var p = (Dictionary<string, object>)feature["properties"];
                    string featureClass = p.TryGetValue("featurecla", out object fc) ? fc as string ?? string.Empty : string.Empty;
                    if (!featureClass.StartsWith("Admin-0", StringComparison.Ordinal)) continue;
                    if (!(feature["geometry"] is Dictionary<string, object> geometry)) continue;

                    var position = (List<object>)geometry["coordinates"];
                    places.Add(new Place
                    {
                        name = CleanText(p["name"] as string),
                        country = p.TryGetValue("adm0_a3", out object code) ? code as string ?? string.Empty : string.Empty,
                        rank = featureClass == "Admin-0 capital" ? 0 : featureClass == "Admin-0 region capital" ? 1 : 2,
                        primary = p.TryGetValue("adm0cap", out object cap) && cap is double d && d >= 1,
                        population = p.TryGetValue("pop_max", out object pop) && pop is double popValue ? popValue : 0,
                        lonLat = new Vector2((float)(double)position[0], (float)(double)position[1]),
                    });
                }
            }

            var result = new Dictionary<string, Capital>();

            // Default: the best-ranked capital Natural Earth lists for the country.
            foreach (IGrouping<string, Place> group in places.GroupBy(p => p.country))
            {
                Place best = group
                    .OrderBy(p => p.rank)
                    .ThenBy(p => p.primary ? 0 : 1)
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
                            Place listed = places.Where(p => p.name == name)
                                .OrderBy(p => p.country == entry.Key ? 0 : 1)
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
