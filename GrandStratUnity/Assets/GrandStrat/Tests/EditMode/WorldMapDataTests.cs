using System;
using System.Collections.Generic;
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

        [OneTimeSetUp]
        public void Load()
        {
            data = AssetDatabase.LoadAssetAtPath<WorldMapData>(NaturalEarthImporter.DataAssetPath);
            Assert.IsNotNull(data, "No baked map. Run GrandStrat > World Map > Rebuild Map Data.");
            geometry = data.LoadGeometry();
        }

        int Pick(float longitude, float latitude)
        {
            return MapPicker.PickCountry(geometry, MapProjection.Project(longitude, latitude));
        }

        string PickId(float longitude, float latitude)
        {
            int index = Pick(longitude, latitude);
            return index >= 0 ? data[index].id : null;
        }

        [Test]
        public void World_HasItsCountries()
        {
            Assert.GreaterOrEqual(data.Count, 240);
            Assert.AreEqual(data.Count, geometry.CountryCount);

            var ids = new HashSet<string>();
            foreach (CountryDefinition country in data.countries)
            {
                Assert.IsNotEmpty(country.id);
                Assert.IsNotEmpty(country.name, country.id);
                Assert.IsTrue(ids.Add(country.id), $"{country.id} appears twice.");
            }

            foreach (string id in new[] { "FRA", "USA", "CHN", "RUS", "BRA", "IND", "ZAF", "AUS", "JPN", "DEU", "GBR", "ATA" })
            {
                Assert.IsNotNull(data.Find(id), id);
            }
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
            Assert.AreEqual(expected, PickId(longitude, latitude));
        }

        [TestCase(-40f, 30f)]   // North Atlantic
        [TestCase(-140f, 0f)]   // Pacific
        [TestCase(80f, -30f)]   // Indian Ocean
        [TestCase(0f, 88f)]     // Arctic Ocean
        public void Point_AtSea_PicksNothing(float longitude, float latitude)
        {
            Assert.IsNull(PickId(longitude, latitude));
        }

        [Test]
        public void EveryCountry_HasAShapeThatCoversItsOutline()
        {
            for (int c = 0; c < geometry.CountryCount; c++)
            {
                CountryShape shape = geometry.Countries[c];
                Assert.Greater(shape.polygonCount, 0, data[c].id);
                Assert.Greater(shape.indexCount, 0, data[c].id);

                double outline = 0;
                for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
                {
                    PolygonInfo polygon = geometry.Polygons[p];
                    for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                    {
                        double ring = Math.Abs(RingArea(geometry.Rings[r]));
                        outline += geometry.Rings[r].isHole ? -ring : ring;
                    }
                }

                double filled = 0;
                for (int i = shape.firstIndex; i < shape.firstIndex + shape.indexCount; i += 3)
                {
                    Vector2 a = geometry.Points[geometry.Triangles[i]];
                    Vector2 b = geometry.Points[geometry.Triangles[i + 1]];
                    Vector2 d = geometry.Points[geometry.Triangles[i + 2]];
                    filled += Math.Abs(((double)b.x - a.x) * ((double)d.y - a.y) - ((double)d.x - a.x) * ((double)b.y - a.y)) * 0.5;
                }

                Assert.AreEqual(outline, filled, Math.Max(outline * 1e-3, 1e-6), $"{data[c].id}: the triangles don't match the outline.");
            }
        }

        double RingArea(RingInfo ring)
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

        [Test]
        public void Neighbors_AreMutual_AndMatchGeography()
        {
            foreach (CountryDefinition country in data.countries)
            {
                CollectionAssert.DoesNotContain(country.neighbors, country.id);
                foreach (string neighbor in country.neighbors)
                {
                    CountryDefinition other = data.Find(neighbor);
                    Assert.IsNotNull(other, $"{country.id} borders unknown {neighbor}.");
                    CollectionAssert.Contains(other.neighbors, country.id, $"{neighbor} should border {country.id} back.");
                }
            }

            CollectionAssert.IsSupersetOf(data.Find("FRA").neighbors, new[] { "DEU", "ESP", "ITA", "BEL", "CHE", "BRA" });
            CollectionAssert.AreEquivalent(new[] { "ESP" }, data.Find("PRT").neighbors);
            CollectionAssert.AreEquivalent(new[] { "ZAF" }, data.Find("LSO").neighbors);
            CollectionAssert.AreEquivalent(new[] { "CAN", "MEX" }, data.Find("USA").neighbors);
            CollectionAssert.IsEmpty(data.Find("ISL").neighbors);
            CollectionAssert.IsEmpty(data.Find("AUS").neighbors);
        }

        [TestCase("RUS", 17.1e6)]
        [TestCase("CAN", 9.98e6)]
        [TestCase("BRA", 8.52e6)]
        [TestCase("AUS", 7.69e6)]
        [TestCase("KAZ", 2.72e6)]
        [TestCase("DEU", 0.357e6)]
        [TestCase("JPN", 0.378e6)]
        public void Area_IsCloseToTheRealFigure(string id, double squareKilometres)
        {
            Assert.AreEqual(squareKilometres, data.Find(id).areaKm2, squareKilometres * 0.04);
        }

        [TestCase("FRA", "Paris")]
        [TestCase("JPN", "Tokyo")]
        [TestCase("DEU", "Berlin")]
        [TestCase("BRA", "Brasília")]
        [TestCase("ZAF", "Pretoria")]
        [TestCase("SDS", "Juba")]
        [TestCase("AUS", "Canberra")]
        public void Capital_IsKnown(string id, string capital)
        {
            CountryDefinition country = data.Find(id);

            Assert.AreEqual(capital, country.capital);
            Assert.IsTrue(country.hasCapitalLocation);
            Assert.AreEqual(id, PickId(country.capitalLonLat.x, country.capitalLonLat.y) ?? id,
                "A capital may sit just off the simplified coast, but never inside another country.");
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
                Assert.Greater(country.areaKm2, 0, country.id);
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
        }
    }
}
