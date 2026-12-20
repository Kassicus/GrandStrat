using System;
using System.Collections.Generic;
using GrandStrat.EditorTools;
using GrandStrat.Map;
using NUnit.Framework;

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

    /// <summary>Bakes a made-up three-country world, small enough to check by hand.</summary>
    public class NaturalEarthImporterTests
    {
        // West (0..10) and East (10..20) share the edge at x = 10. East has an island at x = 30..32,
        // and a hole at (14..16, 4..6) filled by the enclave Mid.
        const string Countries = @"{ ""type"": ""FeatureCollection"", ""features"": [
            { ""type"": ""Feature"",
              ""properties"": { ""ADM0_A3"": ""WST"", ""NAME"": ""West"", ""NAME_LONG"": ""Westland"", ""ADMIN"": ""West"", ""SOVEREIGNT"": ""West"",
                                ""TYPE"": ""Sovereign country"", ""POP_EST"": 1000000.0, ""POP_YEAR"": 2020, ""GDP_MD"": 5000, ""GDP_YEAR"": 2019,
                                ""INCOME_GRP"": ""2. High income: nonOECD"", ""ECONOMY"": ""6. Developing region"", ""ISO_A2_EH"": ""WS"", ""ISO_A3_EH"": ""-99"",
                                ""MAPCOLOR9"": 3, ""LABEL_X"": 5, ""LABEL_Y"": 5, ""CONTINENT"": ""Testia"", ""SUBREGION"": ""Western Testia"" },
              ""geometry"": { ""type"": ""Polygon"", ""coordinates"": [[[0,0],[0,10],[10,10],[10,0],[0,0]]] } },
            { ""type"": ""Feature"",
              ""properties"": { ""ADM0_A3"": ""EST"", ""NAME"": ""East"", ""ADMIN"": ""East"", ""SOVEREIGNT"": ""East"", ""TYPE"": ""Sovereign country"" },
              ""geometry"": { ""type"": ""MultiPolygon"", ""coordinates"": [
                  [[[10,0],[20,0],[20,10],[10,10],[10,0]], [[14,4],[16,4],[16,6],[14,6],[14,4]]],
                  [[[30,0],[32,0],[32,2],[30,2],[30,0]]] ] } },
            { ""type"": ""Feature"",
              ""properties"": { ""ADM0_A3"": ""MID"", ""NAME"": ""Mid"", ""ADMIN"": ""Mid"", ""SOVEREIGNT"": ""East"", ""TYPE"": ""Dependency"" },
              ""geometry"": { ""type"": ""Polygon"", ""coordinates"": [[[14,4],[14,6],[16,6],[16,4],[14,4]]] } }
        ] }";

        const string Places = @"{ ""type"": ""FeatureCollection"", ""features"": [
            { ""type"": ""Feature"", ""properties"": { ""name"": ""Westport"", ""adm0_a3"": ""WST"", ""featurecla"": ""Admin-0 capital alt"", ""adm0cap"": 0, ""pop_max"": 900000 },
              ""geometry"": { ""type"": ""Point"", ""coordinates"": [1, 1] } },
            { ""type"": ""Feature"", ""properties"": { ""name"": ""Midburg"", ""adm0_a3"": ""WST"", ""featurecla"": ""Admin-0 region capital"", ""adm0cap"": 0, ""pop_max"": 100 },
              ""geometry"": { ""type"": ""Point"", ""coordinates"": [2, 8] } },
            { ""type"": ""Feature"", ""properties"": { ""name"": ""Old  Harbour"", ""adm0_a3"": ""OLD"", ""featurecla"": ""Admin-0 capital"", ""adm0cap"": 1, ""pop_max"": 100 },
              ""geometry"": { ""type"": ""Point"", ""coordinates"": [19, 1] } },
            { ""type"": ""Feature"", ""properties"": { ""name"": ""West City"", ""adm0_a3"": ""WST"", ""featurecla"": ""Admin-0 capital"", ""adm0cap"": 1, ""pop_max"": 100000 },
              ""geometry"": { ""type"": ""Point"", ""coordinates"": [5, 6] } },
            { ""type"": ""Feature"", ""properties"": { ""name"": ""Eastville"", ""adm0_a3"": ""EST"", ""featurecla"": ""Admin-0 capital"", ""adm0cap"": 1, ""pop_max"": 50000 },
              ""geometry"": { ""type"": ""Point"", ""coordinates"": [18, 8] } },
            { ""type"": ""Feature"", ""properties"": { ""name"": ""Bigtown"", ""adm0_a3"": ""EST"", ""featurecla"": ""Populated place"", ""adm0cap"": 0, ""pop_max"": 9000000 },
              ""geometry"": { ""type"": ""Point"", ""coordinates"": [12, 2] } }
        ] }";

        // MID's capital shares its name with a town in West, so its own position must win.
        // EST is given a capital by name only, listed under another country code.
        const string Overrides = @"{ ""capitals"": {
            ""MID"": { ""name"": ""Midburg"", ""lon"": 15, ""lat"": 5 },
            ""EST"": { ""name"": ""Old Harbour"" },
            ""XXX"": { ""name"": ""Nowhere"", ""lon"": 0, ""lat"": 0 } } }";

        NaturalEarthImporter.BakeResult result;

        [OneTimeSetUp]
        public void Bake()
        {
            result = NaturalEarthImporter.Bake(Countries, Places, Overrides);
        }

        CountryDefinition Country(string id)
        {
            return result.Countries.Find(c => c.id == id);
        }

        [Test]
        public void Countries_AreSortedById()
        {
            CollectionAssert.AreEqual(new[] { "EST", "MID", "WST" }, result.Countries.ConvertAll(c => c.id));
            Assert.AreEqual(3, result.Geometry.CountryCount);
        }

        [Test]
        public void Shapes_KeepTheirPolygonsAndHoles()
        {
            MapGeometry geometry = result.Geometry;

            Assert.AreEqual(2, geometry.Countries[0].polygonCount, "East has a mainland and an island.");
            Assert.AreEqual(2, geometry.Polygons[geometry.Countries[0].firstPolygon].ringCount, "East's mainland has a hole.");
            Assert.AreEqual(4 + 4 + 4, geometry.Countries[0].pointCount, "Closing points are dropped.");
            Assert.AreEqual(0, result.Report.skippedRings);
            Assert.AreEqual(0, result.Report.untriangulatedPolygons);
            Assert.Less(result.Report.maxTriangulationDeviation, 1e-9);
        }

        [Test]
        public void Triangles_StayInsideTheirCountry()
        {
            MapGeometry geometry = result.Geometry;
            for (int c = 0; c < geometry.CountryCount; c++)
            {
                CountryShape shape = geometry.Countries[c];
                Assert.Greater(shape.indexCount, 0);
                for (int i = shape.firstIndex; i < shape.firstIndex + shape.indexCount; i++)
                {
                    Assert.That(geometry.Triangles[i], Is.InRange(shape.firstPoint, shape.firstPoint + shape.pointCount - 1));
                }
            }
        }

        [Test]
        public void Neighbors_ComeFromSharedEdges()
        {
            CollectionAssert.AreEquivalent(new[] { "EST" }, Country("WST").neighbors);
            CollectionAssert.AreEquivalent(new[] { "MID", "WST" }, Country("EST").neighbors);
            CollectionAssert.AreEquivalent(new[] { "EST" }, Country("MID").neighbors);
        }

        [Test]
        public void SharedEdges_AreDrawnOnce()
        {
            // West|East share one edge and East|Mid share four. Each is a border on one side and a duplicate on the other.
            Assert.AreEqual(5, result.Report.borderEdges);

            int duplicates = 0;
            foreach (byte kind in result.Geometry.EdgeKinds)
            {
                if (kind == (byte)EdgeKind.BorderDuplicate) duplicates++;
            }

            Assert.AreEqual(5, duplicates);
            Assert.AreEqual(3 + 3 + 4, result.Report.coastEdges);
        }

        [Test]
        public void Facts_AreReadAndCleanedUp()
        {
            CountryDefinition west = Country("WST");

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

            Assert.AreEqual("East", Country("EST").longName, "The long name falls back to the name.");
            Assert.IsTrue(Country("MID").isDependency);
        }

        [Test]
        public void Area_IsMeasuredOnTheSphere()
        {
            // A 10 x 10 degree cell at the equator is about 1.23 million square kilometres.
            Assert.AreEqual(1.23e6, Country("WST").areaKm2, 0.01e6);

            // East is the same cell minus the enclave, plus a small island.
            double enclave = Country("MID").areaKm2;
            Assert.AreEqual(4.94e4, enclave, 0.05e4);
            Assert.AreEqual(1.23e6 - enclave + 4.94e4, Country("EST").areaKm2, 0.01e6);
        }

        [Test]
        public void Capitals_PreferTheMainCapital_AndOverridesWin()
        {
            Assert.AreEqual("West City", Country("WST").capital);
            Assert.IsTrue(Country("WST").hasCapitalLocation);
            Assert.AreEqual(5f, Country("WST").capitalLonLat.x, 1e-5f);

            Assert.AreEqual("Midburg", Country("MID").capital);
            Assert.AreEqual(15f, Country("MID").capitalLonLat.x, 1e-5f);

            Assert.AreEqual("Old Harbour", Country("EST").capital, "Doubled spaces in source names are collapsed.");
            Assert.AreEqual(19f, Country("EST").capitalLonLat.x, 1e-5f);

            Assert.AreEqual(3, result.Report.countriesWithCapital);
            Assert.IsEmpty(result.Report.warnings);
        }

        [Test]
        public void Capitals_DefaultToTheListedCapital_NotTheBiggestCity()
        {
            NaturalEarthImporter.BakeResult plain = NaturalEarthImporter.Bake(Countries, Places, null);

            Assert.AreEqual("Eastville", plain.Countries.Find(c => c.id == "EST").capital);
            Assert.AreEqual(string.Empty, plain.Countries.Find(c => c.id == "MID").capital);
            Assert.AreEqual(2, plain.Report.countriesWithCapital);
        }

        [Test]
        public void Picking_FindsEachCountry()
        {
            MapGeometry geometry = result.Geometry;

            Assert.AreEqual(2, MapPicker.PickCountry(geometry, MapProjection.Project(5f, 5f)));
            Assert.AreEqual(0, MapPicker.PickCountry(geometry, MapProjection.Project(12f, 8f)));
            Assert.AreEqual(1, MapPicker.PickCountry(geometry, MapProjection.Project(15f, 5f)));
            Assert.AreEqual(0, MapPicker.PickCountry(geometry, MapProjection.Project(31f, 1f)));
            Assert.AreEqual(-1, MapPicker.PickCountry(geometry, MapProjection.Project(25f, 5f)));
        }
    }
}
