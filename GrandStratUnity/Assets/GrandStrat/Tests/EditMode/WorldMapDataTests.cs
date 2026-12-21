using System;
using System.Collections.Generic;
using System.Linq;
using GrandStrat.EditorTools;
using GrandStrat.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GrandStrat.Tests
{
    /// <summary>Checks the baked world map the game ships with.</summary>
    public class WorldMapDataTests
    {
        WorldMapData data;
        MapGeometry geometry;
        Territory territory;

        [OneTimeSetUp]
        public void Load()
        {
            data = AssetDatabase.LoadAssetAtPath<WorldMapData>(NaturalEarthImporter.DataAssetPath);
            Assert.IsNotNull(data, "No baked map. Run GrandStrat > World Map > Rebuild Map Data.");
            geometry = data.LoadGeometry();
            territory = data.CreateTerritory(geometry);
        }

        int Pick(float longitude, float latitude)
        {
            return MapPicker.PickProvince(geometry, MapProjection.Project(longitude, latitude));
        }

        string CountryAt(float longitude, float latitude)
        {
            int province = Pick(longitude, latitude);
            return province >= 0 ? data[data.provinces[province].country].id : null;
        }

        string ProvinceAt(float longitude, float latitude)
        {
            int province = Pick(longitude, latitude);
            return province >= 0 ? data.provinces[province].name : null;
        }

        List<string> NeighborsOf(string id)
        {
            var neighbors = new List<int>();
            territory.GetNeighbors(data.IndexOf(id), neighbors);
            return neighbors.ConvertAll(index => data[index].id);
        }

        CityDefinition City(string name, string country)
        {
            int index = data.IndexOf(country);
            CityDefinition city = data.cities.Find(c => c.name == name && data.provinces[c.province].country == index);
            Assert.IsNotNull(city, $"{name} ({country}) is not on the map.");
            return city;
        }

        [Test]
        public void World_HasItsCountriesProvincesAndCities()
        {
            Assert.GreaterOrEqual(data.Count, 240);
            Assert.That(data.provinces.Count, Is.InRange(3000, 4500));
            Assert.That(data.cities.Count, Is.InRange(4000, 6000));
            Assert.AreEqual(data.provinces.Count, geometry.ProvinceCount);
            StringAssert.Contains("Natural Earth", data.source);

            var ids = new HashSet<string>();
            foreach (CountryDefinition country in data.countries)
            {
                Assert.IsNotEmpty(country.id);
                Assert.IsNotEmpty(country.name, country.id);
                Assert.IsTrue(ids.Add(country.id), $"{country.id} appears twice.");
            }

            ids.Clear();
            foreach (ProvinceDefinition province in data.provinces)
            {
                Assert.IsNotEmpty(province.id);
                Assert.IsNotEmpty(province.name, province.id);
                Assert.IsNotNull(province.type, province.id);
                Assert.IsTrue(ids.Add(province.id), $"{province.id} appears twice.");
            }

            foreach (string id in new[] { "FRA", "USA", "CHN", "RUS", "BRA", "IND", "ZAF", "AUS", "JPN", "DEU", "GBR", "ATA" })
            {
                Assert.IsNotNull(data.Find(id), id);
            }
        }

        [Test]
        public void EveryCountry_HasProvinces_ListedTogether()
        {
            int previous = 0;
            foreach (ProvinceDefinition province in data.provinces)
            {
                Assert.That(province.country, Is.InRange(0, data.Count - 1), province.id);
                Assert.GreaterOrEqual(province.country, previous, $"{province.id} is out of order.");
                previous = province.country;
            }

            for (int c = 0; c < data.Count; c++)
            {
                Assert.Greater(territory.ProvincesOf(c).Count, 0, $"{data[c].id} has no provinces.");
            }
        }

        [TestCase("USA", 52)]   // the states, the District of Columbia and the minor outlying islands
        [TestCase("DEU", 16)]
        [TestCase("CAN", 13)]
        [TestCase("AUS", 11)]
        [TestCase("JPN", 47)]
        [TestCase("LUX", 1)]    // too small to split
        [TestCase("MCO", 1)]
        [TestCase("ATA", 1)]
        public void ProvinceCount(string id, int expected)
        {
            Assert.AreEqual(expected, territory.ProvincesOf(data.IndexOf(id)).Count);
        }

        [TestCase(2.35f, 48.85f, "FRA")]      // Paris
        [TestCase(-77.04f, 38.9f, "USA")]     // Washington
        [TestCase(-150f, 64f, "USA")]         // Alaska
        [TestCase(138.5f, 36.2f, "JPN")]      // Nagano
        [TestCase(37.6f, 55.75f, "RUS")]      // Moscow
        [TestCase(-175f, 66.5f, "RUS")]       // Chukotka, across the antimeridian
        [TestCase(-47.9f, -15.8f, "BRA")]     // Brasília
        [TestCase(133f, -25f, "AUS")]
        [TestCase(-53f, 4f, "FRA")]           // French Guiana is part of France in this data
        [TestCase(28.2f, -29.6f, "LSO")]      // Lesotho, inside the hole in South Africa
        [TestCase(24f, -30f, "ZAF")]
        [TestCase(0f, -85f, "ATA")]
        public void Point_OnLand_PicksItsCountry(float longitude, float latitude, string expected)
        {
            Assert.AreEqual(expected, CountryAt(longitude, latitude));
        }

        [TestCase(-99f, 31f, "Texas")]
        [TestCase(-150f, 64f, "Alaska")]
        [TestCase(-155.5f, 19.6f, "Hawaii")]
        [TestCase(-85f, 50f, "Ontario")]
        [TestCase(11.5f, 48.8f, "Bavaria")]
        [TestCase(146f, -32f, "New South Wales")]
        [TestCase(142.8f, 43.4f, "Hokkaidō")]
        [TestCase(-46.6f, -23.5f, "São Paulo")]
        [TestCase(37.6f, 55.75f, "Moscow")]
        [TestCase(-0.12f, 51.5f, "Greater London")]             // the United Kingdom's counties are merged into its regions
        [TestCase(103.82f, 1.35f, "Singapore")]                 // a country too small to split
        [TestCase(0f, -85f, "Antarctica")]
        [TestCase(-77.04f, 38.9f, "District of Columbia")]      // the source's English name is "Washington", like the state
        [TestCase(12.3f, 55.93f, "Hovedstaden")]                // the source's English name is "Denmark"
        [TestCase(2.35f, 48.85f, "Paris")]                      // Paris itself is tiny; the province is named for it all the same
        [TestCase(36.29f, 33.51f, "Damascus")]
        public void Point_OnLand_PicksItsProvince(float longitude, float latitude, string expected)
        {
            Assert.AreEqual(expected, ProvinceAt(longitude, latitude));
        }

        [TestCase(-40f, 30f)]   // North Atlantic
        [TestCase(-140f, 0f)]   // Pacific
        [TestCase(80f, -30f)]   // Indian Ocean
        [TestCase(0f, 88f)]     // Arctic Ocean
        [TestCase(51f, 42f)]    // Caspian Sea
        public void Point_AtSea_PicksNothing(float longitude, float latitude)
        {
            Assert.AreEqual(-1, Pick(longitude, latitude));
        }

        [Test]
        public void EveryProvince_HasAShapeThatCoversItsOutline()
        {
            for (int v = 0; v < geometry.ProvinceCount; v++)
            {
                string id = data.provinces[v].id;
                ProvinceShape shape = geometry.Provinces[v];
                Assert.Greater(shape.polygonCount, 0, id);
                Assert.Greater(shape.indexCount, 0, id);

                double outline = 0;
                for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
                {
                    PolygonInfo polygon = geometry.Polygons[p];
                    Assert.AreEqual(v, polygon.province, id);
                    for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                    {
                        Assert.GreaterOrEqual(geometry.Rings[r].pointCount, 3, id);
                        double ring = Math.Abs(TestShapes.RingArea(geometry, geometry.Rings[r]));
                        outline += geometry.Rings[r].isHole ? -ring : ring;
                    }
                }

                double filled = TestShapes.TriangleArea(geometry, shape.firstIndex, shape.indexCount, shape.firstPoint, shape.pointCount);
                Assert.AreEqual(outline, filled, Math.Max(outline * 1e-3, 1e-6), $"{id}: the triangles don't match the outline.");
            }
        }

        [Test]
        public void Borders_AreSharedByTheProvincesEitherSide()
        {
            int count = geometry.ProvinceCount;
            var coastal = new bool[count];
            int borders = 0;
            foreach (ArcInfo arc in geometry.Arcs)
            {
                Assert.That(arc.left, Is.InRange(0, count - 1));
                Assert.That(arc.right, Is.InRange(-1, count - 1));
                Assert.AreNotEqual(arc.left, arc.right);
                Assert.GreaterOrEqual(arc.pointCount, 2);
                if (arc.IsInterior) borders++;
                if (arc.IsCoast) coastal[arc.left] = true;
            }

            Assert.Greater(borders, count, "A map of this many provinces has more borders than provinces.");

            var fromArcs = new List<int>();
            for (int p = 0; p < count; p++)
            {
                ProvinceDefinition province = data.provinces[p];
                territory.GetNeighborProvinces(p, fromArcs);

                CollectionAssert.AreEqual(fromArcs, province.neighbors, province.id);
                CollectionAssert.DoesNotContain(province.neighbors, p, province.id);
                Assert.AreEqual(coastal[p], province.coastal, province.id);
                foreach (int neighbor in province.neighbors)
                {
                    CollectionAssert.Contains(data.provinces[neighbor].neighbors, p, $"{data.provinces[neighbor].id} should border {province.id} back.");
                }
            }
        }

        [Test]
        public void CountryNeighbors_MatchGeography()
        {
            CollectionAssert.IsSupersetOf(NeighborsOf("FRA"), new[] { "DEU", "ESP", "ITA", "BEL", "CHE", "BRA" });
            CollectionAssert.AreEquivalent(new[] { "ESP" }, NeighborsOf("PRT"));
            CollectionAssert.AreEquivalent(new[] { "ZAF" }, NeighborsOf("LSO"));
            CollectionAssert.AreEquivalent(new[] { "CAN", "MEX" }, NeighborsOf("USA"));
            CollectionAssert.AreEquivalent(new[] { "CHN", "KOR", "RUS" }, NeighborsOf("PRK"));
            CollectionAssert.IsEmpty(NeighborsOf("ISL"));
            CollectionAssert.IsEmpty(NeighborsOf("AUS"));

            foreach (CountryDefinition country in data.countries)
            {
                foreach (string neighbor in NeighborsOf(country.id))
                {
                    CollectionAssert.Contains(NeighborsOf(neighbor), country.id, $"{neighbor} should border {country.id} back.");
                }
            }
        }

        [TestCase("RUS", 17.1e6)]
        [TestCase("CAN", 9.98e6)]
        [TestCase("BRA", 8.52e6)]
        [TestCase("AUS", 7.69e6)]
        [TestCase("KAZ", 2.72e6)]
        [TestCase("DEU", 0.357e6)]
        [TestCase("JPN", 0.378e6)]
        public void CountryArea_IsCloseToTheRealFigure(string id, double squareKilometres)
        {
            Assert.AreEqual(squareKilometres, data.Find(id).areaKm2, squareKilometres * 0.04);
        }

        [TestCase("USA-3536", "Texas", 695.7e3)]
        [TestCase("DEU-1591", "Bavaria", 70.55e3)]
        [TestCase("AUS-2654", "New South Wales", 801.2e3)]
        [TestCase("CAN-682", "Ontario", 1076.4e3)]
        public void ProvinceArea_IsCloseToTheRealFigure(string id, string name, double squareKilometres)
        {
            ProvinceDefinition province = data.FindProvince(id);

            Assert.IsNotNull(province, id);
            Assert.AreEqual(name, province.name);
            Assert.AreEqual(squareKilometres, province.areaKm2, squareKilometres * 0.04);
        }

        [Test]
        public void ACountrysPeopleAndOutput_AreThoseOfItsProvinces()
        {
            var people = new long[data.Count];
            var output = new double[data.Count];
            foreach (ProvinceDefinition province in data.provinces)
            {
                Assert.GreaterOrEqual(province.population, 0, province.id);
                Assert.GreaterOrEqual(province.gdpMillionsUsd, 0, province.id);
                people[province.country] += province.population;
                output[province.country] += province.gdpMillionsUsd;
            }

            for (int c = 0; c < data.Count; c++)
            {
                Assert.AreEqual(data[c].population, people[c], data[c].id);
                Assert.AreEqual(data[c].gdpMillionsUsd, output[c], 1e-6 * System.Math.Max(1, data[c].gdpMillionsUsd), data[c].id);
            }
        }

        // The source has no figures for provinces, so these are estimates from where the towns are.
        // They should land in the right region of the real figure, not on it.
        [TestCase("USA-3521", "California", 39.5e6)]
        [TestCase("USA-3536", "Texas", 29.1e6)]
        [TestCase("USA-3558", "New Jersey", 9.3e6)]       // most of its people are in the suburbs of cities across the state line
        [TestCase("CAN-682", "Ontario", 14.6e6)]
        [TestCase("DEU-1591", "Bavaria", 13.1e6)]
        [TestCase("AUS-2654", "New South Wales", 8.1e6)]
        [TestCase(null, "Greater London", 8.9e6)]
        [TestCase(null, "Tokyo", 14e6)]                   // the city's 36 million spread over four prefectures
        [TestCase(null, "São Paulo", 46e6)]
        [TestCase(null, "Lagos", 13e6)]
        public void ProvincePopulation_IsInTheRegionOfTheRealFigure(string id, string name, double real)
        {
            ProvinceDefinition province = id != null
                ? data.FindProvince(id)
                : data.provinces.Where(p => p.name == name).OrderByDescending(p => p.population).First();
            Assert.AreEqual(name, province.name);
            Assert.That((double)province.population, Is.InRange(real / 1.7, real * 1.7));
        }

        [TestCase("Nunavut", 500e3)]
        [TestCase("Wyoming", 1.5e6)]
        [TestCase("Northern Territory", 1e6)]
        [TestCase("Gibraltar", 400e3)]
        public void AnEmptyProvince_HoldsFewPeople(string name, double atMost)
        {
            ProvinceDefinition province = data.provinces.First(p => p.name == name);
            Assert.That((double)province.population, Is.InRange(1.0, atMost));
        }

        [Test]
        public void NoProvince_IsImpossiblyCrowded()
        {
            foreach (ProvinceDefinition province in data.provinces)
            {
                if (province.areaKm2 < 1) continue;
                Assert.Less(province.population / province.areaKm2, 60000, $"{province.name} ({province.id})");
            }
        }

        [Test]
        public void RicherCountries_HaveRicherProvinces()
        {
            // A province's output per person stays within its country's range: between a countryman's and a townsman's.
            foreach (ProvinceDefinition province in data.provinces)
            {
                CountryDefinition country = data[province.country];
                if (province.population < 1000 || country.population <= 0 || country.gdpMillionsUsd <= 0) continue;

                double perPerson = province.gdpMillionsUsd * 1e6 / province.population;
                Assert.That(perPerson, Is.InRange(country.GdpPerCapitaUsd * 0.45, country.GdpPerCapitaUsd * 2.2), $"{province.name} ({province.id})");
            }
        }

        [Test]
        public void ACountrysArea_IsThatOfItsProvinces()
        {
            for (int c = 0; c < data.Count; c++)
            {
                Assert.AreEqual(territory.AreaOf(c), data[c].areaKm2, 1.0, data[c].id);
            }

            foreach (ProvinceDefinition province in data.provinces)
            {
                Assert.GreaterOrEqual(province.areaKm2, 0, province.id);
            }
        }

        [TestCase("FRA", "Paris")]
        [TestCase("JPN", "Tokyo")]
        [TestCase("DEU", "Berlin")]
        [TestCase("BRA", "Brasília")]
        [TestCase("ZAF", "Pretoria")]
        [TestCase("SDS", "Juba")]
        [TestCase("AUS", "Canberra")]
        [TestCase("USA", "Washington, D.C.")]
        [TestCase("CYP", "Nicosia")]
        [TestCase("CYN", "North Nicosia")]    // the other half of the same city, and a city of its own on the map
        public void Capital_IsACityInItsOwnCountry(string id, string capital)
        {
            int index = data.IndexOf(id);
            CountryDefinition country = data[index];

            Assert.AreEqual(capital, country.capital);
            Assert.IsTrue(country.hasCapitalLocation);
            Assert.That(country.capitalCity, Is.InRange(0, data.cities.Count - 1));

            CityDefinition city = data.cities[country.capitalCity];
            Assert.AreEqual(capital, city.name);
            Assert.AreEqual(index, city.capitalOf);
            Assert.AreEqual(index, data.provinces[city.province].country);
            Assert.LessOrEqual(city.tier, 2, "A national capital is always prominent.");
            Assert.AreEqual(country.capitalCity, data.provinces[city.province].MainCity, "It is its province's main city.");
        }

        [Test]
        public void Capitals_AreConsistent()
        {
            int onTheMap = 0;
            for (int c = 0; c < data.Count; c++)
            {
                CountryDefinition country = data[c];
                if (country.capitalCity < 0) continue;

                // The city may go by another name than the capital (the seat of government is sometimes a
                // district of it), but it is at the same spot.
                CityDefinition city = data.cities[country.capitalCity];
                Assert.AreEqual(c, city.capitalOf, country.id);
                Assert.IsTrue(country.hasCapitalLocation, country.id);
                Assert.Less((city.lonLat - country.capitalLonLat).magnitude, 0.1f, country.id);
                Assert.AreEqual(c, data.provinces[city.province].country, $"{country.id}'s capital is in another country's province.");
                onTheMap++;
            }

            Assert.GreaterOrEqual(onTheMap, 225);
            Assert.AreEqual(onTheMap, data.cities.Count(city => city.IsNationalCapital), "No city is the capital of two countries, or of none that knows it.");
        }

        [Test]
        public void Cities_AreListedByTheirProvinces()
        {
            var listed = new int[data.cities.Count];
            for (int p = 0; p < data.provinces.Count; p++)
            {
                foreach (int city in data.provinces[p].cities)
                {
                    Assert.That(city, Is.InRange(0, data.cities.Count - 1), data.provinces[p].id);
                    Assert.AreEqual(p, data.cities[city].province, data.cities[city].name);
                    listed[city]++;
                }
            }

            int previousTier = 1;
            for (int i = 0; i < data.cities.Count; i++)
            {
                CityDefinition city = data.cities[i];
                Assert.IsNotEmpty(city.name);
                Assert.AreEqual(1, listed[i], $"{city.name} should be listed by its province once.");
                Assert.That(city.tier, Is.InRange(1, WorldMapData.CityTiers), city.name);
                Assert.GreaterOrEqual(city.tier, previousTier, "Cities are stored most prominent first.");
                Assert.GreaterOrEqual(city.population, 0, city.name);
                Assert.That(city.lonLat.x, Is.InRange(-180f, 180f), city.name);
                Assert.That(city.lonLat.y, Is.InRange(-90f, 90f), city.name);
                previousTier = city.tier;

                // A city sits in its province, or just off its simplified coast.
                Rect bounds = geometry.Provinces[city.province].bounds;
                Vector2 point = MapProjection.Project(city.lonLat);
                float dx = Mathf.Max(bounds.xMin - point.x, 0f, point.x - bounds.xMax);
                float dy = Mathf.Max(bounds.yMin - point.y, 0f, point.y - bounds.yMax);
                Assert.LessOrEqual(dx * dx + dy * dy, 0.5f * 0.5f, $"{city.name} is far from its province.");
            }
        }

        [TestCase("New York", "USA", "New York", 1)]
        [TestCase("Los Angeles", "USA", "California", 1)]
        [TestCase("Shanghai", "CHN", "Shanghai", 1)]
        [TestCase("Munich", "DEU", "Bavaria", 3)]
        [TestCase("Sydney", "AUS", "New South Wales", 2)]
        [TestCase("Anchorage", "USA", "Alaska", 4)]
        public void City_IsInItsProvince(string name, string country, string province, int maxTier)
        {
            CityDefinition city = City(name, country);

            Assert.AreEqual(province, data.provinces[city.province].name);
            Assert.LessOrEqual(city.tier, maxTier);
            Assert.Greater(city.population, 100000);
        }

        [Test]
        public void MainCities_LeadTheirProvinces()
        {
            Assert.AreEqual("Austin", data.cities[data.FindProvince("USA-3536").MainCity].name, "The seat of government, not the biggest city.");
            Assert.AreEqual("Munich", data.cities[data.FindProvince("DEU-1591").MainCity].name);
            Assert.AreEqual("Ottawa", data.cities[data.FindProvince("CAN-682").MainCity].name, "A national capital outranks a provincial one.");

            ProvinceDefinition texas = data.FindProvince("USA-3536");
            Assert.GreaterOrEqual(texas.cities.Length, 5);
            for (int i = 2; i < texas.cities.Length; i++)
            {
                Assert.GreaterOrEqual(data.cities[texas.cities[i - 1]].population, data.cities[texas.cities[i]].population,
                    "After the main city, the rest are listed largest first.");
            }
        }

        [Test]
        public void Facts_ArePlausible()
        {
            CountryDefinition france = data.Find("FRA");
            Assert.AreEqual("France", france.name);
            Assert.AreEqual("FR", france.iso2);
            Assert.AreEqual("FRA", france.iso3);
            Assert.AreEqual("Europe", france.continent);
            Assert.That(france.population, Is.InRange(60_000_000L, 75_000_000L));
            Assert.That(france.GdpPerCapitaUsd, Is.InRange(25_000d, 70_000d));
            Assert.IsFalse(france.isDependency);

            Assert.IsTrue(data.Find("GRL").isDependency);
            Assert.AreEqual("Denmark", data.Find("GRL").sovereign);

            int withCapital = 0;
            foreach (CountryDefinition country in data.countries)
            {
                Assert.That(country.mapColor, Is.InRange(1, 9), country.id);
                Assert.GreaterOrEqual(country.population, 0, country.id);
                Assert.GreaterOrEqual(country.areaKm2, 0, country.id);
                if (!string.IsNullOrEmpty(country.capital)) withCapital++;
            }

            Assert.GreaterOrEqual(withCapital, 225);
        }

        [Test]
        public void LabelPoints_LieOnTheMap()
        {
            foreach (CountryDefinition country in data.countries)
            {
                Assert.That(country.labelLonLat.x, Is.InRange(-180f, 180f), country.id);
                Assert.That(country.labelLonLat.y, Is.InRange(-90f, 90f), country.id);
            }

            for (int p = 0; p < data.provinces.Count; p++)
            {
                Vector2 label = MapProjection.Project(data.provinces[p].labelLonLat);
                Assert.IsTrue(MapPicker.ProvinceContains(geometry, p, label), $"{data.provinces[p].id}: the name would sit outside the province.");
            }
        }

        [Test]
        public void TakingAProvince_RedrawsTheCountries()
        {
            int alsace = Pick(7.5f, 48.3f);
            int france = data.IndexOf("FRA");
            int germany = data.IndexOf("DEU");
            Assert.AreEqual(france, territory.OwnerOf(alsace));
            double franceBefore = territory.AreaOf(france);
            double germanyBefore = territory.AreaOf(germany);

            try
            {
                Assert.IsTrue(territory.SetOwner(alsace, germany));

                Assert.IsTrue(territory.IsOccupied(alsace));
                Assert.AreEqual(17, territory.ProvincesOf(germany).Count);
                Assert.AreEqual(franceBefore - data.provinces[alsace].areaKm2, territory.AreaOf(france), 1e-6);
                Assert.AreEqual(germanyBefore + data.provinces[alsace].areaKm2, territory.AreaOf(germany), 1e-6);
                CollectionAssert.Contains(NeighborsOf("DEU"), "FRA", "They still share a border, further west.");
            }
            finally
            {
                territory.Reset();
            }

            Assert.AreEqual(france, territory.OwnerOf(alsace));
            Assert.AreEqual(16, territory.ProvincesOf(germany).Count);
        }
    }
}
