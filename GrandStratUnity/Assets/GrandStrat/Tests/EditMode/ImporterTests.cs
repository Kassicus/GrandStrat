using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GrandStrat.EditorTools;
using GrandStrat.Map;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    public class MiniJsonTests
    {
        [Test]
        public void Parses_NestedValues()
        {
            Dictionary<string, object> root = MiniJson.ParseObject(
                "{ \"name\": \"Côte d'Ivoire\", \"pop\": 25716544, \"ratio\": -1.5e-2, \"ok\": true, \"none\": null,\n" +
                "  \"rings\": [[[0, 1.5], [2, 3]], []], \"nested\": { \"a\": {} } }");

            Assert.AreEqual("Côte d'Ivoire", root["name"]);
            Assert.AreEqual(25716544d, root["pop"]);
            Assert.AreEqual(-0.015d, (double)root["ratio"], 1e-12);
            Assert.AreEqual(true, root["ok"]);
            Assert.IsNull(root["none"]);

            var rings = (List<object>)root["rings"];
            var firstPoint = (List<object>)((List<object>)rings[0])[0];
            Assert.AreEqual(1.5d, firstPoint[1]);
            Assert.AreEqual(0, ((List<object>)rings[1]).Count);
            Assert.IsInstanceOf<Dictionary<string, object>>(((Dictionary<string, object>)root["nested"])["a"]);
        }

        [Test]
        public void Parses_Escapes()
        {
            object value = MiniJson.Parse("\"a\\\"b\\\\c\\n\\u00e9\\t/\"");

            Assert.AreEqual("a\"b\\c\né\t/", value);
        }

        [TestCase("{")]
        [TestCase("[1, 2")]
        [TestCase("{\"a\" 1}")]
        [TestCase("\"unterminated")]
        [TestCase("tru")]
        [TestCase("[1] extra")]
        [TestCase("-")]
        public void Rejects_MalformedText(string json)
        {
            Assert.Throws<FormatException>(() => MiniJson.Parse(json));
        }
    }

    /// <summary>Builds GeoJSON text for made-up worlds.</summary>
    static class TestGeoJson
    {
        public static string Collection(IEnumerable<string> features)
        {
            return "{ \"type\": \"FeatureCollection\", \"features\": [\n" + string.Join(",\n", features) + "\n] }";
        }

        public static string Feature(string properties, string geometry)
        {
            return "{ \"type\": \"Feature\", \"properties\": { " + properties + " }, \"geometry\": " + geometry + " }";
        }

        /// <summary>A ring through the given longitude/latitude pairs, closed back to its first point.</summary>
        public static string Ring(params double[] lonLat)
        {
            var points = new List<string>();
            for (int i = 0; i + 1 < lonLat.Length; i += 2) points.Add(Position(lonLat[i], lonLat[i + 1]));
            points.Add(points[0]);
            return "[" + string.Join(",", points) + "]";
        }

        public static string Box(double west, double south, double east, double north)
        {
            return Ring(west, south, east, south, east, north, west, north);
        }

        /// <param name="rings">The outer ring first, then any holes.</param>
        public static string Polygon(params string[] rings)
        {
            return "{ \"type\": \"Polygon\", \"coordinates\": [" + string.Join(",", rings) + "] }";
        }

        /// <param name="polygons">Each polygon as its rings: the outer ring first, then any holes.</param>
        public static string MultiPolygon(params string[][] polygons)
        {
            return "{ \"type\": \"MultiPolygon\", \"coordinates\": [" +
                   string.Join(",", polygons.Select(rings => "[" + string.Join(",", rings) + "]")) + "] }";
        }

        public static string Point(double longitude, double latitude)
        {
            return "{ \"type\": \"Point\", \"coordinates\": " + Position(longitude, latitude) + " }";
        }

        public static string Number(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        static string Position(double longitude, double latitude)
        {
            return "[" + Number(longitude) + "," + Number(latitude) + "]";
        }
    }

    /// <summary>Bakes a made-up world, small enough to check by hand.</summary>
    public class NaturalEarthImporterTests
    {
        // The world, in degrees of longitude (x) and latitude (y):
        //
        //   West   Northwest  x 0..10, y 5..10, and an unnamed islet at x -3..-2, y 9..10
        //          Southwest  x 0..10, y 0..5, and Pebble, a speck stuck to its south coast
        //          Outpost    x -8..-6, y 0..2, listed under a territory code that isn't a country here
        //   East   Eastland   x 10..20, y 0..10, with a hole at x 14..16, y 4..6, an island at
        //                     x 30..32, y 0..2, and an islet too small to keep
        //   Mid    Midtown    fills the hole in Eastland
        //   Dot    two tiny units, x 50..50.2, y 0..0.4: too small a country to split
        //   Fine   eight tiny units in a 4 x 2 grid, x 40..40.8, y 0..0.4, tagged North or South
        //
        // Countries sort by code and provinces by country then code, which gives these indices.
        const int DotCountry = 0, East = 1, Fine = 2, Mid = 3, West = 4;
        const int Dot = 0, Eastland = 1, North = 2, South = 3, Midtown = 4, Northwest = 5, Southwest = 6, Outpost = 7;

        // Cities come out most prominent first.
        const int Bigtown = 0, Westhaven = 1, WestCity = 2, OldHarbour = 3, Midburg = 4, Westport = 5, Edgeton = 6, Pier = 7, Northby = 8;

        const string Countries = @"{ ""type"": ""FeatureCollection"", ""features"": [
            { ""type"": ""Feature"", ""geometry"": null,
              ""properties"": { ""ADM0_A3"": ""WST"", ""NAME"": ""West"", ""NAME_LONG"": ""Westland"", ""ADMIN"": ""West"", ""SOVEREIGNT"": ""West"", ""SOV_A3"": ""WS1"",
                                ""TYPE"": ""Sovereign country"", ""POP_EST"": 1000000.0, ""POP_YEAR"": 2020, ""GDP_MD"": 5000, ""GDP_YEAR"": 2019,
                                ""INCOME_GRP"": ""2. High income: nonOECD"", ""ECONOMY"": ""6. Developing region"", ""ISO_A2_EH"": ""WS"", ""ISO_A3_EH"": ""-99"",
                                ""MAPCOLOR9"": 3, ""LABEL_X"": 5, ""LABEL_Y"": 5, ""CONTINENT"": ""Testia"", ""SUBREGION"": ""Western Testia"" } },
            { ""type"": ""Feature"", ""geometry"": null,
              ""properties"": { ""ADM0_A3"": ""EST"", ""NAME"": ""East"", ""ADMIN"": ""East"", ""SOVEREIGNT"": ""East"", ""SOV_A3"": ""EST"", ""TYPE"": ""Sovereign country"" } },
            { ""type"": ""Feature"", ""geometry"": null,
              ""properties"": { ""ADM0_A3"": ""MID"", ""NAME"": ""Mid"", ""ADMIN"": ""Mid"", ""SOVEREIGNT"": ""East"", ""SOV_A3"": ""EST"", ""TYPE"": ""Dependency"" } },
            { ""type"": ""Feature"", ""geometry"": null,
              ""properties"": { ""ADM0_A3"": ""FIN"", ""NAME"": ""Fine"", ""ADMIN"": ""Fine"", ""SOVEREIGNT"": ""Fine"", ""SOV_A3"": ""FIN"", ""TYPE"": ""Sovereign country"" } },
            { ""type"": ""Feature"", ""geometry"": null,
              ""properties"": { ""ADM0_A3"": ""DOT"", ""NAME"": ""Dot"", ""ADMIN"": ""Dot"", ""SOVEREIGNT"": ""Dot"", ""SOV_A3"": ""DOT"", ""TYPE"": ""Sovereign country"" } }
        ] }";

        // MID's capital shares its name with a village in West, so the position given here must win.
        // EST is given a capital by name only, one the source lists under another country code.
        const string Overrides = @"{ ""capitals"": {
            ""MID"": { ""name"": ""Midburg"", ""lon"": 15, ""lat"": 5 },
            ""EST"": { ""name"": ""Old Harbour"" },
            ""XXX"": { ""name"": ""Nowhere"", ""lon"": 0, ""lat"": 0 } } }";

        static string Unit(
            string code, string name, string country, string geometry,
            string type = "State", string region = "", string sovereign = "", string more = "",
            double labelLongitude = double.NaN, double labelLatitude = double.NaN)
        {
            string properties =
                $"\"adm1_code\": \"{code}\", \"name\": \"{name}\", \"type_en\": \"{type}\", \"adm0_a3\": \"{country}\", " +
                $"\"sov_a3\": \"{sovereign}\", \"region\": \"{region}\", \"admin\": \"{country} proper\"";
            if (!double.IsNaN(labelLongitude))
            {
                properties += $", \"longitude\": {TestGeoJson.Number(labelLongitude)}, \"latitude\": {TestGeoJson.Number(labelLatitude)}";
            }

            if (more.Length > 0) properties += ", " + more;
            return TestGeoJson.Feature(properties, geometry);
        }

        static string Provinces()
        {
            var units = new List<string>
            {
                Unit("WST-1", "Northwest", "WST", TestGeoJson.Polygon(TestGeoJson.Ring(0, 5, 10, 5, 10, 10, 0, 10)),
                    labelLongitude: 5, labelLatitude: 7.5),

                // The two extra points on the south coast are where Pebble is attached.
                Unit("WST-2", "Southwest", "WST", TestGeoJson.Polygon(TestGeoJson.Ring(0, 0, 4, 0, 4.1, 0, 10, 0, 10, 5, 0, 5)),
                    labelLongitude: 5, labelLatitude: 2.5),
                Unit("WST-3", "Pebble", "WST", TestGeoJson.Polygon(TestGeoJson.Box(4, -0.1, 4.1, 0)),
                    labelLongitude: 4.05, labelLatitude: -0.05),
                Unit("WST-9", "", "WST", TestGeoJson.Polygon(TestGeoJson.Box(-3, 9, -2, 10)),
                    labelLongitude: -2.5, labelLatitude: 9.5),
                Unit("WSX-1", "Outpost", "WSX", TestGeoJson.Polygon(TestGeoJson.Box(-8, 0, -6, 2)),
                    type: "Territory", sovereign: "WS1", labelLongitude: -7, labelLatitude: 1),

                Unit("EST-1", "Eastland", "EST",
                    TestGeoJson.MultiPolygon(
                        new[] { TestGeoJson.Ring(10, 0, 20, 0, 20, 10, 10, 10, 10, 5), TestGeoJson.Box(14, 4, 16, 6) },
                        new[] { TestGeoJson.Box(30, 0, 32, 2) },
                        new[] { TestGeoJson.Box(25, 0, 25.02, 0.02) }),
                    type: "Province", labelLongitude: 12, labelLatitude: 8),

                // Wound the other way round, and with an English name that should be preferred.
                Unit("MID-1", "Mittelstadt", "MID", TestGeoJson.Polygon(TestGeoJson.Ring(14, 4, 14, 6, 16, 6, 16, 4)),
                    type: "City", more: "\"name_en\": \"Midtown\"", labelLongitude: 15, labelLatitude: 5),

                Unit("DOT-1", "Upper", "DOT", TestGeoJson.Polygon(TestGeoJson.Box(50, 0.2, 50.2, 0.4))),
                Unit("DOT-2", "Lower", "DOT", TestGeoJson.Polygon(TestGeoJson.Box(50, 0, 50.2, 0.2))),

                // Neither of these may end up on the map: one belongs to no known country, the other has no shape.
                Unit("ZZZ-1", "Nowhere", "ZZZ", TestGeoJson.Polygon(TestGeoJson.Box(-60, -40, -58, -38)), sovereign: "ZZ1"),
                Unit("WST-0", "Ghost", "WST", "null"),
            };

            // Fine's grid. One unit in the southern row carries no region; it has two southern neighbours and one northern.
            for (int column = 0; column < 4; column++)
            {
                double west = 40 + column / 5.0;
                double east = 40 + (column + 1) / 5.0;
                units.Add(Unit($"FIN-N{column}", $"North {column}", "FIN", TestGeoJson.Polygon(TestGeoJson.Box(west, 0.2, east, 0.4)),
                    type: "Municipality", region: "North"));
                units.Add(Unit($"FIN-S{column}", $"South {column}", "FIN", TestGeoJson.Polygon(TestGeoJson.Box(west, 0, east, 0.2)),
                    type: "Municipality", region: column == 1 ? "" : "South"));
            }

            return TestGeoJson.Collection(units);
        }

        static string Place(
            string name, string country, string featureClass, double population, double longitude, double latitude,
            bool primaryCapital = false, int scaleRank = 10)
        {
            string properties =
                $"\"name\": \"{name}\", \"adm0_a3\": \"{country}\", \"featurecla\": \"{featureClass}\", " +
                $"\"adm0cap\": {(primaryCapital ? 1 : 0)}, \"pop_max\": {TestGeoJson.Number(population)}, \"scalerank\": {scaleRank}";
            return TestGeoJson.Feature(properties, TestGeoJson.Point(longitude, latitude));
        }

        static string Places()
        {
            return TestGeoJson.Collection(new[]
            {
                // West: the listed capital is smaller than the alternative one, and must still win.
                Place("West City", "WST", "Admin-0 capital", 100000, 5, 6, primaryCapital: true),
                Place("Westhaven", "WST", "Admin-0 capital alt", 5000000, 8, 8),
                Place("Westport", "WST", "Admin-1 capital", 900000, 1, 1),
                Place("Hamlet", "WST", "Populated place", 500, 2, 2),
                Place("Midburg", "WST", "Populated place", 100, 2, 8),
                Place("Pier", "WST", "Populated place", 150000, -0.2, 2),       // just off Southwest's coast
                Place("Base", "WST", "Scientific station", 5000000, 5, 5.5),

                Place("Eastville", "EST", "Admin-0 capital", 50000, 18, 8, primaryCapital: true),
                Place("Bigtown", "EST", "Populated place", 9000000, 12, 2),
                Place("Edgeton", "EST", "Populated place", 200000, 9.9, 2),     // East's, but just across the border
                Place("Old  Harbour", "OLD", "Admin-0 capital", 100, 19, 1, primaryCapital: true),

                Place("Northby", "FIN", "Populated place", 800, 40.1, 0.3),
                Place("Northby Minor", "FIN", "Populated place", 300, 40.3, 0.3),

                Place("Atlantis", "ATL", "Populated place", 1000000, -60, -40),
            });
        }

        NaturalEarthImporter.BakeResult result;

        [OneTimeSetUp]
        public void Bake()
        {
            result = NaturalEarthImporter.Bake(Countries, Provinces(), Places(), Overrides);
        }

        [Test]
        public void Provinces_ShareOutTheirCountrysPeopleAndOutput()
        {
            // West has a million people and an economy of 5,000 million dollars.
            ProvinceDefinition northwest = result.Provinces[Northwest];
            ProvinceDefinition southwest = result.Provinces[Southwest];
            ProvinceDefinition outpost = result.Provinces[Outpost];

            Assert.AreEqual(1000000, northwest.population + southwest.population + outpost.population);
            Assert.AreEqual(5000, northwest.gdpMillionsUsd + southwest.gdpMillionsUsd + outpost.gdpMillionsUsd, 1e-6);

            Assert.Greater(northwest.population, southwest.population, "Westhaven, by far the biggest city, is in Northwest.");
            Assert.Greater(southwest.population, outpost.population, "Outpost has no town at all.");
            Assert.Greater(outpost.population, 0);
            Assert.Greater(northwest.gdpMillionsUsd, southwest.gdpMillionsUsd);

            // A research station is not a town, however many people the source says it has.
            Assert.Less(northwest.population, 900000);

            // East has no figures on record.
            Assert.AreEqual(0, result.Provinces[Eastland].population);
            Assert.AreEqual(0, result.Provinces[Eastland].gdpMillionsUsd);
        }

        int Pick(float longitude, float latitude)
        {
            return MapPicker.PickProvince(result.Geometry, MapProjection.Project(longitude, latitude));
        }

        [Test]
        public void Countries_AreSortedByCode()
        {
            CollectionAssert.AreEqual(new[] { "DOT", "EST", "FIN", "MID", "WST" }, result.Countries.ConvertAll(c => c.id));
            Assert.AreEqual(5, result.Report.countries);
        }

        [Test]
        public void Provinces_AreSortedByCountryThenCode()
        {
            CollectionAssert.AreEqual(
                new[] { "Dot", "Eastland", "North", "South", "Midtown", "Northwest", "Southwest", "Outpost" },
                result.Provinces.ConvertAll(p => p.name));
            CollectionAssert.AreEqual(
                new[] { DotCountry, East, Fine, Fine, Mid, West, West, West },
                result.Provinces.ConvertAll(p => p.country));

            // A merged province takes the code of its largest unit.
            List<string> ids = result.Provinces.ConvertAll(p => p.id);
            Assert.AreEqual("DOT-2", ids[Dot], "The unit nearer the equator covers a little more ground.");
            StringAssert.StartsWith("FIN-N", ids[North]);
            StringAssert.StartsWith("FIN-S", ids[South]);
            CollectionAssert.AreEqual(new[] { "EST-1", "MID-1", "WST-1", "WST-2", "WSX-1" }, new[] { ids[Eastland], ids[Midtown], ids[Northwest], ids[Southwest], ids[Outpost] });
            CollectionAssert.AllItemsAreUnique(ids);

            Assert.AreEqual(8, result.Geometry.ProvinceCount);
            Assert.AreEqual(8, result.Report.provinces);
            Assert.IsEmpty(result.Report.warnings);
        }

        [Test]
        public void Units_AreMergedByTheRules()
        {
            NaturalEarthImporter.BakeReport report = result.Report;

            Assert.AreEqual(17, report.sourceUnits);
            Assert.AreEqual(1, report.microCountries, "Dot is too small to split.");
            Assert.AreEqual(1, report.regionMergedCountries, "Fine's municipalities become its regions.");
            Assert.AreEqual(1, report.absorbedSpecks, "Pebble joins Southwest.");
            Assert.AreEqual(1, report.mergedUnnamed, "The unnamed islet joins Northwest.");
            CollectionAssert.AreEqual(new[] { "ZZZ-1" }, report.droppedUnits);

            Assert.AreEqual(string.Empty, result.Provinces[Dot].type);
            Assert.AreEqual("Region", result.Provinces[North].type);
            Assert.AreEqual("Region", result.Provinces[South].type);
            Assert.AreEqual("City", result.Provinces[Midtown].type);
            Assert.AreEqual("State", result.Provinces[Southwest].type, "Absorbing a speck doesn't rename a province.");
            Assert.AreEqual("Territory", result.Provinces[Outpost].type);
        }

        [Test]
        public void Rules_CanBeSwitchedOff()
        {
            var options = new NaturalEarthImporter.BakeOptions { microCountryKm2 = 0, fineUnitMedianKm2 = 0, speckKm2 = 0 };

            NaturalEarthImporter.BakeResult plain = NaturalEarthImporter.Bake(Countries, Provinces(), null, null, options);

            Assert.AreEqual(16, plain.Provinces.Count, "Every named unit is its own province; only the unnamed islet is attached.");
            CollectionAssert.Contains(plain.Provinces.ConvertAll(p => p.name), "Pebble");
            CollectionAssert.Contains(plain.Provinces.ConvertAll(p => p.name), "South 1");
            Assert.IsEmpty(plain.Cities);
        }

        [Test]
        public void Shapes_KeepTheirPiecesAndHoles()
        {
            MapGeometry geometry = result.Geometry;
            TopologyReport topology = result.Report.topology;

            Assert.AreEqual(2, geometry.Provinces[Eastland].polygonCount, "A mainland and an island; the islet is too small.");
            Assert.AreEqual(1, topology.droppedIslets);
            Assert.AreEqual(2, geometry.Polygons[geometry.Provinces[Eastland].largestPolygon].ringCount, "The mainland has a hole.");
            Assert.AreEqual(5 + 4 + 4, geometry.Provinces[Eastland].pointCount);

            Assert.AreEqual(2, geometry.Provinces[Northwest].polygonCount, "The islet came with it.");
            Assert.AreEqual(1, geometry.Provinces[Southwest].polygonCount);
            Assert.AreEqual(8, geometry.Provinces[Southwest].pointCount, "A rectangle with Pebble's bump on its south side.");
            Assert.AreEqual(1, geometry.Provinces[Dot].polygonCount, "The border between Dot's two units is gone.");
            Assert.AreEqual(4, geometry.Provinces[North].pointCount, "Points along a straight edge are simplified away.");

            Assert.AreEqual(0, topology.brokenRings + topology.orphanHoles + topology.arcMismatches + topology.edgesWithExtraOwners);
            Assert.AreEqual(0, topology.remainingCrossings);
            Assert.AreEqual(0, topology.untriangulatedPolygons);
            Assert.Less(topology.maxTriangulationDeviation, 1e-9);
        }

        [Test]
        public void Borders_AreStoredOnce()
        {
            MapGeometry geometry = result.Geometry;
            TopologyReport topology = result.Report.topology;

            // Northwest|Southwest, Northwest|Eastland, Southwest|Eastland, Eastland|Midtown and North|South.
            Assert.AreEqual(5, topology.borderArcs);
            Assert.AreEqual(9, topology.coastArcs);
            Assert.AreEqual(0, topology.seamArcs);
            Assert.AreEqual(14, geometry.Arcs.Length);

            // A border belongs to the rings either side of it, walked in opposite directions; a coast to one ring.
            var forwards = new int[geometry.Arcs.Length];
            var backwards = new int[geometry.Arcs.Length];
            foreach (int arcRef in geometry.ArcRefs)
            {
                if (MapGeometry.IsReversed(arcRef)) backwards[MapGeometry.ArcIndex(arcRef)]++;
                else forwards[MapGeometry.ArcIndex(arcRef)]++;
            }

            for (int a = 0; a < geometry.Arcs.Length; a++)
            {
                ArcInfo arc = geometry.Arcs[a];
                Assert.AreEqual(1, forwards[a], $"arc {a}");
                Assert.AreEqual(arc.IsInterior ? 1 : 0, backwards[a], $"arc {a}");
                Assert.AreNotEqual(arc.left, arc.right, $"arc {a}");
                Assert.GreaterOrEqual(arc.pointCount, 2, $"arc {a}");
            }
        }

        [Test]
        public void Neighbors_ComeFromSharedBorders()
        {
            CollectionAssert.AreEqual(new[] { Midtown, Northwest, Southwest }, result.Provinces[Eastland].neighbors);
            CollectionAssert.AreEqual(new[] { Eastland }, result.Provinces[Midtown].neighbors);
            CollectionAssert.AreEqual(new[] { Eastland, Southwest }, result.Provinces[Northwest].neighbors);
            CollectionAssert.AreEqual(new[] { Eastland, Northwest }, result.Provinces[Southwest].neighbors);
            CollectionAssert.AreEqual(new[] { South }, result.Provinces[North].neighbors);
            CollectionAssert.AreEqual(new[] { North }, result.Provinces[South].neighbors);
            CollectionAssert.IsEmpty(result.Provinces[Dot].neighbors);
            CollectionAssert.IsEmpty(result.Provinces[Outpost].neighbors);

            Assert.IsFalse(result.Provinces[Midtown].coastal, "Midtown is surrounded by Eastland.");
            foreach (int province in new[] { Dot, Eastland, North, South, Northwest, Southwest, Outpost })
            {
                Assert.IsTrue(result.Provinces[province].coastal, result.Provinces[province].name);
            }
        }

        [Test]
        public void Triangles_CoverEachProvince()
        {
            MapGeometry geometry = result.Geometry;
            for (int v = 0; v < geometry.ProvinceCount; v++)
            {
                ProvinceShape shape = geometry.Provinces[v];
                Assert.Greater(shape.indexCount, 0, result.Provinces[v].name);

                double outline = 0;
                for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
                {
                    PolygonInfo polygon = geometry.Polygons[p];
                    for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                    {
                        double ring = Math.Abs(TestShapes.RingArea(geometry, geometry.Rings[r]));
                        outline += geometry.Rings[r].isHole ? -ring : ring;
                    }
                }

                double filled = TestShapes.TriangleArea(geometry, shape.firstIndex, shape.indexCount, shape.firstPoint, shape.pointCount);
                Assert.AreEqual(outline, filled, outline * 1e-5, result.Provinces[v].name);
            }
        }

        [Test]
        public void Picking_FindsEachProvince()
        {
            Assert.AreEqual(Northwest, Pick(5f, 7f));
            Assert.AreEqual(Southwest, Pick(5f, 2f));
            Assert.AreEqual(Southwest, Pick(4.05f, -0.05f), "Pebble is part of Southwest now.");
            Assert.AreEqual(Northwest, Pick(-2.5f, 9.5f), "So is the islet of Northwest.");
            Assert.AreEqual(Eastland, Pick(12f, 8f));
            Assert.AreEqual(Midtown, Pick(15f, 5f));
            Assert.AreEqual(Eastland, Pick(31f, 1f));
            Assert.AreEqual(Outpost, Pick(-7f, 1f));
            Assert.AreEqual(Dot, Pick(50.1f, 0.3f));
            Assert.AreEqual(Dot, Pick(50.1f, 0.1f));
            Assert.AreEqual(North, Pick(40.3f, 0.3f));
            Assert.AreEqual(South, Pick(40.3f, 0.1f), "The untagged unit went to the region it shares more border with.");
            Assert.AreEqual(-1, Pick(25.01f, 0.01f), "The islet was left out.");
            Assert.AreEqual(-1, Pick(25f, 5f));
            Assert.AreEqual(-1, Pick(-59f, -39f), "A unit of no known country isn't on the map.");
        }

        [Test]
        public void Area_IsMeasuredOnTheSphere()
        {
            // A 10 x 10 degree cell at the equator is about 1.23 million square kilometres.
            const double cell = 1.2302e6;
            const double enclave = 4.927e4;    // 2 x 2 degrees around 5°N
            const double square = 4.945e4;     // 2 x 2 degrees at the equator
            const double islet = 1.219e4;      // 1 x 1 degree around 9.5°N

            Assert.AreEqual(enclave, result.Provinces[Midtown].areaKm2, enclave * 0.005);
            Assert.AreEqual(square, result.Provinces[Outpost].areaKm2, square * 0.005);
            Assert.AreEqual(6.1744e5 + 124, result.Provinces[Southwest].areaKm2, 6.2e5 * 0.005, "The southern half of West, and Pebble.");
            Assert.AreEqual(cell + islet + 124, result.Provinces[Northwest].areaKm2 + result.Provinces[Southwest].areaKm2, cell * 0.005);

            // A country is the sum of its provinces. A hole is not part of the province around it,
            // while an islet too small to draw still counts towards the area.
            Assert.AreEqual(enclave, result.Countries[Mid].areaKm2, enclave * 0.005);
            Assert.AreEqual(cell - enclave + square, result.Countries[East].areaKm2, cell * 0.005);
            Assert.AreEqual(
                result.Provinces[Northwest].areaKm2 + result.Provinces[Southwest].areaKm2 + result.Provinces[Outpost].areaKm2,
                result.Countries[West].areaKm2, 1.0);
        }

        [Test]
        public void Facts_AreReadAndCleanedUp()
        {
            CountryDefinition west = result.Countries[West];

            Assert.AreEqual("West", west.name);
            Assert.AreEqual("Westland", west.longName);
            Assert.AreEqual(1000000L, west.population);
            Assert.AreEqual(2020, west.populationYear);
            Assert.AreEqual(5000d, west.gdpMillionsUsd);
            Assert.AreEqual(5000d, west.GdpPerCapitaUsd, 1e-6);
            Assert.AreEqual("High income: nonOECD", west.incomeGroup);
            Assert.AreEqual("Developing region", west.economy);
            Assert.AreEqual("WS", west.iso2);
            Assert.AreEqual(string.Empty, west.iso3, "-99 means the code doesn't exist.");
            Assert.AreEqual(3, west.mapColor);
            Assert.IsFalse(west.isDependency);

            Assert.AreEqual("East", result.Countries[East].longName, "The long name falls back to the name.");
            Assert.IsTrue(result.Countries[Mid].isDependency);
        }

        [Test]
        public void LabelPoints_LieInsideTheirProvince()
        {
            for (int p = 0; p < result.Provinces.Count; p++)
            {
                Vector2 label = result.Provinces[p].labelLonLat;
                Assert.IsTrue(MapPicker.ProvinceContains(result.Geometry, p, MapProjection.Project(label)), result.Provinces[p].name);
            }

            Assert.AreEqual(12f, result.Provinces[Eastland].labelLonLat.x, 1e-4f, "The source's own label point is kept when it is on land.");
            Assert.AreEqual(8f, result.Provinces[Eastland].labelLonLat.y, 1e-4f);
        }

        [Test]
        public void Capitals_PreferTheListedCapital_AndOverridesWin()
        {
            CountryDefinition west = result.Countries[West];
            Assert.AreEqual("West City", west.capital, "The main capital, not the bigger alternative.");
            Assert.IsTrue(west.hasCapitalLocation);
            Assert.AreEqual(5f, west.capitalLonLat.x, 1e-5f);
            Assert.AreEqual(WestCity, west.capitalCity);

            CountryDefinition mid = result.Countries[Mid];
            Assert.AreEqual("Midburg", mid.capital);
            Assert.AreEqual(15f, mid.capitalLonLat.x, 1e-5f);
            Assert.AreEqual(Midburg, mid.capitalCity);
            Assert.AreEqual(Midtown, result.Cities[Midburg].province, "The capital was added where the override put it.");
            Assert.AreEqual(1, result.Report.addedCapitals);

            CountryDefinition east = result.Countries[East];
            Assert.AreEqual("Old Harbour", east.capital, "Doubled spaces in source names are collapsed.");
            Assert.AreEqual(19f, east.capitalLonLat.x, 1e-5f);
            Assert.AreEqual(OldHarbour, east.capitalCity);

            Assert.AreEqual(string.Empty, result.Countries[Fine].capital);
            Assert.AreEqual(-1, result.Countries[Fine].capitalCity);

            Assert.AreEqual(3, result.Report.countriesWithCapital);
            Assert.AreEqual(3, result.Report.nationalCapitals);
        }

        [Test]
        public void Capitals_DefaultToTheListedCapital()
        {
            NaturalEarthImporter.BakeResult plain = NaturalEarthImporter.Bake(Countries, Provinces(), Places(), null);

            CountryDefinition east = plain.Countries[East];
            Assert.AreEqual("Eastville", east.capital);
            Assert.AreEqual("Eastville", plain.Cities[east.capitalCity].name);
            Assert.AreEqual(East, plain.Cities[east.capitalCity].capitalOf);

            Assert.AreEqual(string.Empty, plain.Countries[Mid].capital);
            Assert.AreEqual(-1, plain.Countries[Mid].capitalCity);
            Assert.AreEqual(2, plain.Report.countriesWithCapital);
            Assert.AreEqual(0, plain.Report.addedCapitals);
        }

        [Test]
        public void Cities_AreTheOnesThatMatter_MostProminentFirst()
        {
            CollectionAssert.AreEqual(
                new[] { "Bigtown", "Westhaven", "West City", "Old Harbour", "Midburg", "Westport", "Edgeton", "Pier", "Northby" },
                result.Cities.ConvertAll(c => c.name),
                "Villages, a second town in a province that only gets one, research stations and places off the map are left out.");
            CollectionAssert.AreEqual(new[] { 1, 1, 2, 2, 2, 3, 4, 4, 4 }, result.Cities.ConvertAll(c => c.tier));

            Assert.AreEqual(West, result.Cities[WestCity].capitalOf);
            Assert.AreEqual(East, result.Cities[OldHarbour].capitalOf);
            Assert.AreEqual(Mid, result.Cities[Midburg].capitalOf);
            Assert.AreEqual(-1, result.Cities[Bigtown].capitalOf);
            Assert.IsTrue(result.Cities[WestCity].IsNationalCapital);

            Assert.IsTrue(result.Cities[Westport].adminCapital);
            Assert.IsFalse(result.Cities[Bigtown].adminCapital);
            Assert.AreEqual(9000000L, result.Cities[Bigtown].population);

            Assert.AreEqual(1, result.Report.placesOffTheMap, "Atlantis.");
            Assert.AreEqual(9, result.Report.cities);
        }

        [Test]
        public void Cities_AreGivenToProvinces()
        {
            Assert.AreEqual(Eastland, result.Cities[Bigtown].province);
            Assert.AreEqual(Eastland, result.Cities[Edgeton].province, "A town that stands just over the border still belongs to its own country.");
            Assert.AreEqual(Southwest, result.Cities[Pier].province, "A town just off the coast gets the nearest province.");
            Assert.AreEqual(Northwest, result.Cities[Westhaven].province);
            Assert.AreEqual(North, result.Cities[Northby].province);

            // The main city comes first: the national capital, else the seat of government, else the biggest town.
            CollectionAssert.AreEqual(new[] { OldHarbour, Bigtown, Edgeton }, result.Provinces[Eastland].cities);
            CollectionAssert.AreEqual(new[] { WestCity, Westhaven }, result.Provinces[Northwest].cities);
            CollectionAssert.AreEqual(new[] { Westport, Pier }, result.Provinces[Southwest].cities);
            CollectionAssert.AreEqual(new[] { Midburg }, result.Provinces[Midtown].cities);
            CollectionAssert.AreEqual(new[] { Northby }, result.Provinces[North].cities, "A province with no big town keeps its biggest.");
            Assert.AreEqual(WestCity, result.Provinces[Northwest].MainCity);

            CollectionAssert.IsEmpty(result.Provinces[South].cities);
            Assert.AreEqual(-1, result.Provinces[South].MainCity);
            Assert.AreEqual(3, result.Report.provincesWithoutCity, "Dot, South and Outpost.");
        }
    }

    /// <summary>How the people of the listed towns and cities are counted towards provinces.</summary>
    public class ProvincePeopleTests
    {
        static string Country(string code, string name, long population)
        {
            return TestGeoJson.Feature(
                $"\"ADM0_A3\": \"{code}\", \"NAME\": \"{name}\", \"ADMIN\": \"{name}\", \"SOVEREIGNT\": \"{name}\", \"SOV_A3\": \"{code}\", " +
                $"\"POP_EST\": {population}, \"GDP_MD\": 1000", "null");
        }

        static string Unit(string code, string name, string countryCode, string geometry)
        {
            return TestGeoJson.Feature(
                $"\"adm1_code\": \"{code}\", \"name\": \"{name}\", \"type_en\": \"State\", \"adm0_a3\": \"{countryCode}\", \"admin\": \"{countryCode}\"",
                geometry);
        }

        static string Town(string name, string country, double population, double longitude, double latitude)
        {
            return TestGeoJson.Feature(
                $"\"name\": \"{name}\", \"adm0_a3\": \"{country}\", \"featurecla\": \"Populated place\", " +
                $"\"adm0cap\": 0, \"pop_max\": {TestGeoJson.Number(population)}, \"scalerank\": 3",
                TestGeoJson.Point(longitude, latitude));
        }

        // Two countries side by side, each a northern and a southern half of the same size.
        //   Home    x 0..10:  North (y 5..10) and South (y 0..5)
        //   Abroad  x 10..20: Upper (y 5..10) and Lower (y 0..5)
        const int Lower = 0, Upper = 1, North = 2, South = 3;

        static NaturalEarthImporter.BakeResult Bake(params string[] towns)
        {
            string countries = TestGeoJson.Collection(new[] { Country("HOM", "Home", 10000000), Country("ABR", "Abroad", 1000000) });
            string provinces = TestGeoJson.Collection(new[]
            {
                Unit("HOM-1", "North", "HOM", TestGeoJson.Polygon(TestGeoJson.Box(0, 5, 10, 10))),
                Unit("HOM-2", "South", "HOM", TestGeoJson.Polygon(TestGeoJson.Box(0, 0, 10, 5))),
                Unit("ABR-1", "Lower", "ABR", TestGeoJson.Polygon(TestGeoJson.Box(10, 0, 20, 5))),
                Unit("ABR-2", "Upper", "ABR", TestGeoJson.Polygon(TestGeoJson.Box(10, 5, 20, 10))),
            });

            NaturalEarthImporter.BakeResult result = NaturalEarthImporter.Bake(countries, provinces, TestGeoJson.Collection(towns), null);
            Assert.AreEqual("South", result.Provinces[South].name);
            Assert.AreEqual("Lower", result.Provinces[Lower].name);
            return result;
        }

        [Test]
        public void ABigCity_ReachesIntoTheProvinceNextDoor()
        {
            // Four million people don't fit on the two kilometres between the city's centre and the
            // provincial border: its suburbs are on the other side.
            NaturalEarthImporter.BakeResult atTheBorder = Bake(Town("Metropolis", "HOM", 4000000, 5, 5.02));
            NaturalEarthImporter.BakeResult inland = Bake(Town("Metropolis", "HOM", 4000000, 5, 7.5));

            long north = atTheBorder.Provinces[North].population, south = atTheBorder.Provinces[South].population;
            Assert.AreEqual(10000000, north + south);
            Assert.Greater(north, south, "The centre, where a city is densest, is in North.");
            Assert.Greater(south, 3000000);

            Assert.Less(inland.Provinces[South].population, 2500000, "Far from the border, the city is North's alone.");
        }

        [Test]
        public void ATown_StaysInItsProvince()
        {
            NaturalEarthImporter.BakeResult atTheBorder = Bake(Town("Smallville", "HOM", 200000, 5, 5.02));
            NaturalEarthImporter.BakeResult inland = Bake(Town("Smallville", "HOM", 200000, 5, 7.5));

            Assert.AreEqual(inland.Provinces[South].population, atTheBorder.Provinces[South].population);
        }

        [Test]
        public void ACity_DoesNotReachAbroad()
        {
            // Metropolis is on Home's eastern border, next to Abroad's Upper. Abroad has no towns of its
            // own, so its people are spread evenly over its two halves, and must stay so.
            NaturalEarthImporter.BakeResult result = Bake(Town("Metropolis", "HOM", 4000000, 9.98, 7.5));
            NaturalEarthImporter.BakeResult without = Bake();

            Assert.AreEqual(without.Provinces[Upper].population, result.Provinces[Upper].population);
            Assert.AreEqual(1000000, result.Provinces[Upper].population + result.Provinces[Lower].population);
            Assert.AreEqual(10000000, result.Provinces[North].population + result.Provinces[South].population);
        }

        [Test]
        public void ACityOnTheCoast_KeepsAllItsPeople()
        {
            // Half the circle around a coastal city is water. Nobody lives there: the city's people are
            // all on land, so a coastal city counts for as much as the same city inland.
            NaturalEarthImporter.BakeResult coastal = Bake(Town("Seaside", "HOM", 4000000, 0.02, 7.5));
            NaturalEarthImporter.BakeResult inland = Bake(Town("Seaside", "HOM", 4000000, 5, 7.5));

            Assert.AreEqual(inland.Provinces[North].population, coastal.Provinces[North].population);
        }
    }

    /// <summary>How provinces get their names where the source's own would mislead.</summary>
    public class ProvinceNamingTests
    {
        static string Country(string code, string name)
        {
            return TestGeoJson.Feature(
                $"\"ADM0_A3\": \"{code}\", \"NAME\": \"{name}\", \"ADMIN\": \"{name}\", \"SOVEREIGNT\": \"{name}\", \"SOV_A3\": \"{code}\"", "null");
        }

        static string Unit(string code, string englishName, string localName, string type, string countryCode, string countryName, string geometry)
        {
            return TestGeoJson.Feature(
                $"\"adm1_code\": \"{code}\", \"name_en\": \"{englishName}\", \"name\": \"{localName}\", \"type_en\": \"{type}\", " +
                $"\"adm0_a3\": \"{countryCode}\", \"admin\": \"{countryName}\"",
                geometry);
        }

        static string Capital(string name, string country, double population, double longitude, double latitude, bool isCapital)
        {
            return TestGeoJson.Feature(
                $"\"name\": \"{name}\", \"adm0_a3\": \"{country}\", \"featurecla\": \"{(isCapital ? "Admin-0 capital" : "Populated place")}\", " +
                $"\"adm0cap\": {(isCapital ? 1 : 0)}, \"pop_max\": {TestGeoJson.Number(population)}, \"scalerank\": 3",
                TestGeoJson.Point(longitude, latitude));
        }

        [Test]
        public void EnglishNames_ThatArePlainlyWrong_GiveWayToTheLocalName()
        {
            string Box(int column, double width = 1)
            {
                return TestGeoJson.Polygon(TestGeoJson.Box(column * 2, 0, column * 2 + width, 1));
            }

            string countries = TestGeoJson.Collection(new[] { Country("TST", "Testland") });
            string provinces = TestGeoJson.Collection(new[]
            {
                Unit("TST-1", "Testland", "Hovedstad", "Region", "TST", "Testland", Box(0)),                    // the country's own name
                Unit("TST-2", "Federal", "Distrito Federal", "Federal District", "TST", "Testland", Box(1)),    // a type with its last word missing
                Unit("TST-3", "Riverton", "Riverton", "State", "TST", "Testland", Box(2)),
                Unit("TST-4", "Riverton", "Riverton City District", "City", "TST", "Testland", Box(3, 0.5)),    // the bigger unit's name
                Unit("TST-5", "Bavaria", "Bayern", "State", "TST", "Testland", Box(4)),                         // a proper translation
                Unit("TST-6", "Kyiv", "Kiev", "Region", "TST", "Testland", Box(5)),                             // shared, but nobody's local name
                Unit("TST-7", "Kyiv", "Kiev City", "Municipality", "TST", "Testland", Box(6, 0.5)),
                Unit("TST-8", "", "Nameless", "State", "TST", "Testland", Box(7)),                              // no English name at all
                Unit("TST-9", "Westmark-", "Westmarkisch", "Region", "TST", "Testland", Box(8)),               // cut short at a hyphen
            });

            NaturalEarthImporter.BakeResult result = NaturalEarthImporter.Bake(countries, provinces, null, null);

            CollectionAssert.AreEqual(
                new[] { "Hovedstad", "Distrito Federal", "Riverton", "Riverton City District", "Bavaria", "Kyiv", "Kyiv", "Nameless", "Westmark" },
                result.Provinces.ConvertAll(p => p.name));
            Assert.AreEqual(3, result.Report.correctedNames);
        }

        [Test]
        public void ACountryOfOneUnit_MayShareItsName()
        {
            string countries = TestGeoJson.Collection(new[] { Country("ONE", "Oneland") });
            string provinces = TestGeoJson.Collection(new[]
            {
                Unit("ONE-1", "Oneland", "Einland", "", "ONE", "Oneland", TestGeoJson.Polygon(TestGeoJson.Box(0, 0, 5, 5))),
            });

            NaturalEarthImporter.BakeResult result = NaturalEarthImporter.Bake(countries, provinces, null, null);

            Assert.AreEqual("Oneland", result.Provinces[0].name);
            Assert.AreEqual(0, result.Report.correctedNames);
        }

        [Test]
        public void TwoCapitalsInOneCity_AreTwoCities()
        {
            // A city on the border between two countries. The source lists it once, under its southern
            // half's country; the northern country's capital is given by hand, a stone's throw away.
            string countries = TestGeoJson.Collection(new[] { Country("NTH", "Northland"), Country("STH", "Southland") });
            string provinces = TestGeoJson.Collection(new[]
            {
                Unit("NTH-1", "Northland", "Northland", "", "NTH", "Northland", TestGeoJson.Polygon(TestGeoJson.Box(0, 5, 10, 10))),
                Unit("STH-1", "Southland", "Southland", "", "STH", "Southland", TestGeoJson.Polygon(TestGeoJson.Box(0, 0, 10, 5))),
            });
            string places = TestGeoJson.Collection(new[] { Capital("Twin City", "STH", 500000, 5, 4.99, true) });
            const string overrides = "{ \"capitals\": { \"NTH\": { \"name\": \"North Twin City\", \"lon\": 5, \"lat\": 5.01 } } }";

            NaturalEarthImporter.BakeResult result = NaturalEarthImporter.Bake(countries, provinces, places, overrides);

            Assert.AreEqual(2, result.Cities.Count);
            CityDefinition south = result.Cities[result.Countries[1].capitalCity];
            Assert.AreEqual("Twin City", south.name);
            Assert.AreEqual(500000L, south.population, "The listed city stays with the country it is the capital of by name.");
            Assert.AreEqual(1, result.Provinces[south.province].country);

            CityDefinition north = result.Cities[result.Countries[0].capitalCity];
            Assert.AreEqual("North Twin City", north.name);
            Assert.AreEqual(0, result.Provinces[north.province].country);
            Assert.AreEqual(1, result.Report.addedCapitals);
        }

        // Two big states, each with a district too small to stand alone stuck to its east side.
        // The country's capital is in the first district; a much bigger town is in the second.
        static string CapitalWorld()
        {
            return TestGeoJson.Collection(new[]
            {
                Unit("CAP-1", "Mainland", "Mainland", "State", "CAP", "Capland",
                    TestGeoJson.Polygon(TestGeoJson.Ring(0, 0, 10, 0, 10, 5, 10, 5.1, 10, 10, 0, 10))),
                Unit("CAP-2", "Capital District", "Capital District", "Federal District", "CAP", "Capland",
                    TestGeoJson.Polygon(TestGeoJson.Box(10, 5, 10.1, 5.1))),
                Unit("CAP-3", "Otherland", "Otherland", "State", "CAP", "Capland",
                    TestGeoJson.Polygon(TestGeoJson.Ring(0, 10, 10, 10, 10, 15, 10, 15.1, 10, 20, 0, 20))),
                Unit("CAP-4", "Port District", "Port District", "City", "CAP", "Capland",
                    TestGeoJson.Polygon(TestGeoJson.Box(10, 15, 10.1, 15.1))),
            });
        }

        [Test]
        public void ATinyCapitalDistrict_NamesTheProvinceThatTakesItIn()
        {
            string countries = TestGeoJson.Collection(new[] { Country("CAP", "Capland") });
            string places = TestGeoJson.Collection(new[]
            {
                Capital("Capitol", "CAP", 500000, 10.05, 5.05, true),
                Capital("Portside", "CAP", 3000000, 10.05, 15.05, false),
            });

            NaturalEarthImporter.BakeResult result = NaturalEarthImporter.Bake(countries, CapitalWorld(), places, null);

            Assert.AreEqual(2, result.Report.absorbedSpecks);
            Assert.AreEqual(2, result.Provinces.Count);

            ProvinceDefinition capital = result.Provinces[0];
            Assert.AreEqual("Capitol", capital.name, "Named for the capital, not for the state around it.");
            Assert.AreEqual("Federal District", capital.type);
            Assert.AreEqual("CAP-1", capital.id, "The id is still that of its largest part.");
            Assert.AreEqual("Capitol", result.Cities[capital.MainCity].name);
            Assert.AreEqual(0, MapPicker.PickProvince(result.Geometry, MapProjection.Project(5f, 5f)), "It is the whole merged province.");

            ProvinceDefinition other = result.Provinces[1];
            Assert.AreEqual("Otherland", other.name, "A town that isn't the capital changes nothing, however big.");
            Assert.AreEqual("State", other.type);
            Assert.AreEqual("Portside", result.Cities[other.MainCity].name);

            Assert.AreEqual(1, result.Report.provincesNamedForCapital);
        }

        [Test]
        public void ACapitalInTheMainUnit_ChangesNoNames()
        {
            string countries = TestGeoJson.Collection(new[] { Country("CAP", "Capland") });
            string places = TestGeoJson.Collection(new[] { Capital("Capitol", "CAP", 500000, 5, 5, true) });

            NaturalEarthImporter.BakeResult result = NaturalEarthImporter.Bake(countries, CapitalWorld(), places, null);

            CollectionAssert.AreEqual(new[] { "Mainland", "Otherland" }, result.Provinces.ConvertAll(p => p.name));
            Assert.AreEqual(0, result.Report.provincesNamedForCapital);

            NaturalEarthImporter.BakeResult withoutCities = NaturalEarthImporter.Bake(countries, CapitalWorld(), null, null);
            CollectionAssert.AreEqual(new[] { "Mainland", "Otherland" }, withoutCities.Provinces.ConvertAll(p => p.name));
        }
    }

    /// <summary>Builds shapes straight from rings, without the GeoJSON on top.</summary>
    public class MapTopologyTests
    {
        static double[] Box(double west, double south, double east, double north)
        {
            return new[] { west, south, east, south, east, north, west, north };
        }

        static int[] OneGroupEach(MapTopology topology)
        {
            return Enumerable.Range(0, topology.UnitCount).ToArray();
        }

        [Test]
        public void AddRing_MeasuresTheSphere_AndSkipsWhatHasNoArea()
        {
            var topology = new MapTopology();
            int unit = topology.AddUnit();

            Assert.AreEqual(1.2302e6, topology.AddRing(unit, Box(0, 0, 10, 10), false), 0.002e6);
            Assert.AreEqual(0, topology.AddRing(unit, new double[] { 0, 0, 1, 1 }, false));
            Assert.AreEqual(0, topology.AddRing(unit, new double[] { 3, 3, 3, 3, 3, 3 }, false));
            Assert.AreEqual(1, topology.SourceRingCount);
        }

        [Test]
        public void UnitContains_FollowsTheShapeAsAdded()
        {
            var topology = new MapTopology();
            int unit = topology.AddUnit();
            topology.AddRing(unit, Box(0, 0, 10, 10), false);
            topology.AddRing(unit, Box(4, 4, 6, 6), true);
            topology.AddRing(unit, Box(20, 0, 22, 2), false);
            int other = topology.AddUnit();
            topology.AddRing(other, Box(4, 4, 6, 6), false);

            Assert.IsTrue(topology.UnitContains(unit, 2, 2));
            Assert.IsFalse(topology.UnitContains(unit, 5, 5), "A hole is outside.");
            Assert.IsTrue(topology.UnitContains(unit, 21, 1), "Every piece counts.");
            Assert.IsFalse(topology.UnitContains(unit, 15, 1));
            Assert.IsTrue(topology.UnitContains(other, 5, 5));
            Assert.IsFalse(topology.UnitContains(other, 2, 2));
        }

        [Test]
        public void SharedBorder_IsMeasuredPerPairOfUnits()
        {
            var topology = new MapTopology();
            topology.AddRing(topology.AddUnit(), Box(0, 0, 10, 10), false);
            topology.AddRing(topology.AddUnit(), Box(10, 0, 20, 10), false);
            topology.AddRing(topology.AddUnit(), Box(40, 0, 50, 10), false);

            Dictionary<long, double> lengths = topology.UnitBorderLengths();

            Assert.AreEqual(1, lengths.Count);
            Assert.AreEqual(10.0, lengths[1L], 1e-9, "Units 0 and 1, packed with the smaller index in the high half.");
        }

        [Test]
        public void ASharedBorder_IsSimplifiedOnce_SoNeighboursStillFit()
        {
            // The border between the two units wanders by a thousandth of a degree.
            var topology = new MapTopology();
            topology.AddRing(topology.AddUnit(), new[] { 0, 0, 10, 0, 10.001, 2.5, 9.999, 5, 10.001, 7.5, 10, 10, 0, 10 }, false);
            topology.AddRing(topology.AddUnit(), new[] { 10, 0, 20, 0, 20, 10, 10, 10, 10.001, 7.5, 9.999, 5, 10.001, 2.5 }, false);

            var report = new TopologyReport();
            MapGeometry simplified = topology.Dissolve(OneGroupEach(topology), 2, new TopologyOptions { simplifyTolerance = 0.01 }, report);
            MapGeometry exact = topology.Dissolve(OneGroupEach(topology), 2, new TopologyOptions { simplifyTolerance = 0 }, null);

            Assert.AreEqual(1, report.borderArcs);
            ArcInfo border = simplified.Arcs.Single(arc => arc.IsInterior);
            Assert.AreEqual(2, border.pointCount, "The wander is below the tolerance.");
            Assert.AreEqual(5, exact.Arcs.Single(arc => arc.IsInterior).pointCount);
            Assert.AreEqual(4, simplified.Provinces[0].pointCount);
            Assert.AreEqual(4, simplified.Provinces[1].pointCount);

            // Together the two provinces cover the whole rectangle exactly: no gap and no overlap between them.
            float rectangle = 20f * MapProjection.Project(0f, 10f).y;
            Assert.AreEqual(rectangle, simplified.Polygons[0].area + simplified.Polygons[1].area, rectangle * 1e-5f);
            Assert.AreEqual(rectangle, exact.Polygons[0].area + exact.Polygons[1].area, rectangle * 1e-5f);
        }

        [Test]
        public void UnitsInOneGroup_LoseTheBorderBetweenThem()
        {
            var topology = new MapTopology();
            topology.AddRing(topology.AddUnit(), Box(0, 0, 10, 10), false);
            topology.AddRing(topology.AddUnit(), Box(10, 0, 20, 10), false);
            topology.AddRing(topology.AddUnit(), Box(20, 0, 30, 10), false);

            var report = new TopologyReport();
            MapGeometry geometry = topology.Dissolve(new[] { 0, 0, 1 }, 2, null, report);

            Assert.AreEqual(1, report.borderArcs, "Only the border with the third unit is left.");
            Assert.AreEqual(1, geometry.Provinces[0].polygonCount);
            Assert.AreEqual(20f, geometry.Provinces[0].bounds.width, 1e-4f);
            Assert.AreEqual(6, geometry.Provinces[0].indexCount, "Two triangles for the merged rectangle.");
            Assert.AreEqual(0, MapPicker.PickProvince(geometry, MapProjection.Project(10f, 5f)), "The old border is now the middle of the province.");
        }

        [Test]
        public void UnitsLeftOut_HaveNoShape()
        {
            var topology = new MapTopology();
            topology.AddRing(topology.AddUnit(), Box(0, 0, 10, 10), false);
            topology.AddRing(topology.AddUnit(), Box(10, 0, 20, 10), false);

            var report = new TopologyReport();
            MapGeometry geometry = topology.Dissolve(new[] { 0, -1 }, 1, null, report);

            Assert.AreEqual(0, report.borderArcs, "With its neighbour gone, the border is coast.");
            Assert.AreEqual(-1, MapPicker.PickProvince(geometry, MapProjection.Project(15f, 5f)));
        }

        [Test]
        public void SmallIslands_AreLeftOut_UnlessTheProvinceIsAllSmallIslands()
        {
            var topology = new MapTopology();

            // A mainland with an islet of about five square kilometres.
            int mainland = topology.AddUnit();
            topology.AddRing(mainland, Box(0, 0, 2, 2), false);
            topology.AddRing(mainland, Box(3, 0, 3.02, 0.02), false);

            // An atoll: three islets of that size and one a hundred times smaller.
            int atoll = topology.AddUnit();
            topology.AddRing(atoll, Box(20, 0, 20.02, 0.02), false);
            topology.AddRing(atoll, Box(20.1, 0, 20.12, 0.02), false);
            topology.AddRing(atoll, Box(20.2, 0, 20.22, 0.02), false);
            topology.AddRing(atoll, Box(20.3, 0, 20.302, 0.002), false);

            var report = new TopologyReport();
            MapGeometry geometry = topology.Dissolve(OneGroupEach(topology), 2, null, report);

            Assert.AreEqual(1, geometry.Provinces[mainland].polygonCount);
            Assert.AreEqual(3, geometry.Provinces[atoll].polygonCount);
            Assert.AreEqual(2, report.droppedIslets);

            // Without the allowance for provinces of small islands, an atoll would be left with one islet.
            MapGeometry strict = topology.Dissolve(OneGroupEach(topology), 2, new TopologyOptions { minIsletShare = 1000 }, null);
            Assert.AreEqual(1, strict.Provinces[atoll].polygonCount);
        }

        [Test]
        public void EdgesAlongTheAntimeridian_AreSeams()
        {
            var topology = new MapTopology();
            topology.AddRing(topology.AddUnit(), Box(170, -5, 180, 5), false);

            var report = new TopologyReport();
            MapGeometry geometry = topology.Dissolve(OneGroupEach(topology), 1, null, report);

            Assert.AreEqual(1, report.seamArcs);
            Assert.AreEqual(1, report.coastArcs);
            ArcInfo seam = geometry.Arcs.Single(arc => arc.seam);
            Assert.IsFalse(seam.IsCoast, "A seam is where the source cut the shape, not a shoreline.");
            Assert.AreEqual(180f, geometry.ArcLonLat[seam.firstPoint].x, 1e-4f);
        }

        [Test]
        public void ThinShapes_KeepAnInside()
        {
            // Half the simplification tolerance tall: simplifying it carelessly would flatten it to a line.
            var topology = new MapTopology();
            topology.AddRing(topology.AddUnit(), new[] { 0, 0, 0.5, 0, 1, 0, 0.5, 0.005 }, false);

            var report = new TopologyReport();
            MapGeometry geometry = topology.Dissolve(OneGroupEach(topology), 1, new TopologyOptions { simplifyTolerance = 0.01, minIsletKm2 = 0 }, report);

            Assert.AreEqual(1, geometry.Provinces[0].polygonCount);
            Assert.GreaterOrEqual(geometry.Provinces[0].pointCount, 3);
            Assert.Greater(geometry.Polygons[0].area, 0f);
            Assert.AreEqual(0, report.untriangulatedPolygons);
        }
    }

    /// <summary>Measurements shared by the shape tests.</summary>
    static class TestShapes
    {
        /// <summary>Signed area of a ring in map space.</summary>
        public static double RingArea(MapGeometry geometry, RingInfo ring)
        {
            double sum = 0;
            int end = ring.firstPoint + ring.pointCount;
            for (int i = ring.firstPoint, j = end - 1; i < end; j = i, i++)
            {
                Vector2 a = geometry.Points[j];
                Vector2 b = geometry.Points[i];
                sum += (double)a.x * b.y - (double)b.x * a.y;
            }

            return sum * 0.5;
        }

        /// <summary>Total area of a run of triangles, checking on the way that they only use the points they should.</summary>
        public static double TriangleArea(MapGeometry geometry, int firstIndex, int indexCount, int firstPoint, int pointCount)
        {
            double total = 0;
            for (int i = firstIndex; i < firstIndex + indexCount; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    Assert.That(geometry.Triangles[i + k], Is.InRange(firstPoint, firstPoint + pointCount - 1));
                }

                Vector2 a = geometry.Points[geometry.Triangles[i]];
                Vector2 b = geometry.Points[geometry.Triangles[i + 1]];
                Vector2 c = geometry.Points[geometry.Triangles[i + 2]];
                total += Math.Abs(((double)b.x - a.x) * ((double)c.y - a.y) - ((double)c.x - a.x) * ((double)b.y - a.y)) * 0.5;
            }

            return total;
        }
    }
}
