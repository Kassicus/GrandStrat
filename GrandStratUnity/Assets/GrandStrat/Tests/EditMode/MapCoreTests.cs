using System.Collections.Generic;
using System.IO;
using GrandStrat.Map;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    public class MapProjectionTests
    {
        [Test]
        public void Longitude_IsX_AndEquatorIsZero()
        {
            Vector2 point = MapProjection.Project(-73.5f, 0f);

            Assert.AreEqual(-73.5f, point.x, 1e-5f);
            Assert.AreEqual(0f, point.y, 1e-5f);
        }

        [Test]
        public void North_IsUp_AndPolesAreFinite()
        {
            Assert.Greater(MapProjection.Project(0f, 45f).y, MapProjection.Project(0f, 10f).y);
            Assert.AreEqual(131.98f, MapProjection.Project(0f, 90f).y, 0.01f);
            Assert.AreEqual(-131.98f, MapProjection.Project(0f, -90f).y, 0.01f);
        }

        [TestCase(0f, 0f)]
        [TestCase(2.35f, 48.85f)]
        [TestCase(-122.4f, 37.8f)]
        [TestCase(151.2f, -33.9f)]
        [TestCase(-68.3f, -54.8f)]
        [TestCase(18.9f, 78.2f)]
        public void Unproject_ReversesProject(float longitude, float latitude)
        {
            Vector2 lonLat = MapProjection.Unproject(MapProjection.Project(longitude, latitude));

            Assert.AreEqual(longitude, lonLat.x, 1e-3f);
            Assert.AreEqual(latitude, lonLat.y, 1e-3f);
        }

        [TestCase(0f, 0f)]
        [TestCase(179f, 179f)]
        [TestCase(180f, -180f)]
        [TestCase(190f, -170f)]
        [TestCase(-190f, 170f)]
        [TestCase(545f, -175f)]
        [TestCase(-900f, 180f - 360f)]
        public void WrapX_StaysOnThePrimaryMap(float x, float expected)
        {
            Assert.AreEqual(expected, MapProjection.WrapX(x), 1e-4f);
        }

        [Test]
        public void NearestWrappedX_PicksTheClosestRepeat()
        {
            Assert.AreEqual(190f, MapProjection.NearestWrappedX(-170f, 175f), 1e-4f);
            Assert.AreEqual(-190f, MapProjection.NearestWrappedX(170f, -175f), 1e-4f);
            Assert.AreEqual(20f, MapProjection.NearestWrappedX(20f, 40f), 1e-4f);
        }
    }

    public class MapPickerTests
    {
        // Country 0: a square from (0,0) to (10,10) with a hole from (4,4) to (6,6).
        // Country 1: the square that fills that hole.
        // Country 2: a square straddling the far east edge of the map, from x = 170 to 180.
        static MapGeometry BuildGeometry()
        {
            var geometry = new MapGeometry
            {
                LonLat = new[]
                {
                    new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10), new Vector2(0, 10),
                    new Vector2(4, 4), new Vector2(4, 6), new Vector2(6, 6), new Vector2(6, 4),
                    new Vector2(4, 4), new Vector2(6, 4), new Vector2(6, 6), new Vector2(4, 6),
                    new Vector2(170, -5), new Vector2(180, -5), new Vector2(180, 5), new Vector2(170, 5),
                },
                EdgeKinds = new byte[16],
                Rings = new[]
                {
                    new RingInfo { firstPoint = 0, pointCount = 4, polygon = 0 },
                    new RingInfo { firstPoint = 4, pointCount = 4, polygon = 0, isHole = true },
                    new RingInfo { firstPoint = 8, pointCount = 4, polygon = 1 },
                    new RingInfo { firstPoint = 12, pointCount = 4, polygon = 2 },
                },
                Polygons = new[]
                {
                    new PolygonInfo { firstRing = 0, ringCount = 2, country = 0 },
                    new PolygonInfo { firstRing = 2, ringCount = 1, country = 1 },
                    new PolygonInfo { firstRing = 3, ringCount = 1, country = 2 },
                },
                Countries = new[]
                {
                    new CountryShape { firstPolygon = 0, polygonCount = 1, firstPoint = 0, pointCount = 8 },
                    new CountryShape { firstPolygon = 1, polygonCount = 1, firstPoint = 8, pointCount = 4 },
                    new CountryShape { firstPolygon = 2, polygonCount = 1, firstPoint = 12, pointCount = 4 },
                },
                Triangles = new int[0],
            };
            geometry.ComputeDerived();
            return geometry;
        }

        static int Pick(MapGeometry geometry, float longitude, float latitude)
        {
            return MapPicker.PickCountry(geometry, MapProjection.Project(longitude, latitude));
        }

        [Test]
        public void Point_InsideACountry_PicksIt()
        {
            Assert.AreEqual(0, Pick(BuildGeometry(), 2f, 2f));
        }

        [Test]
        public void Point_InAHole_PicksTheCountryFillingIt()
        {
            Assert.AreEqual(1, Pick(BuildGeometry(), 5f, 5f));
        }

        [Test]
        public void Point_InOpenWater_PicksNothing()
        {
            MapGeometry geometry = BuildGeometry();

            Assert.AreEqual(-1, Pick(geometry, 20f, 2f));
            Assert.AreEqual(-1, Pick(geometry, 2f, 30f));
            Assert.AreEqual(-1, MapPicker.PickCountry(null, Vector2.zero));
        }

        [Test]
        public void Point_OnARepeatOfTheMap_PicksTheSameCountry()
        {
            MapGeometry geometry = BuildGeometry();
            Vector2 point = MapProjection.Project(175f, 0f);

            Assert.AreEqual(2, MapPicker.PickCountry(geometry, point));
            Assert.AreEqual(2, MapPicker.PickCountry(geometry, point + new Vector2(MapProjection.MapWidth, 0f)));
            Assert.AreEqual(2, MapPicker.PickCountry(geometry, point - new Vector2(MapProjection.MapWidth, 0f)));
        }

        [Test]
        public void RowSpan_FindsTheLandEitherSideOfAHole()
        {
            MapGeometry geometry = BuildGeometry();
            var scratch = new List<float>();
            float throughHole = MapProjection.Project(0f, 5f).y;
            float belowHole = MapProjection.Project(0f, 2f).y;

            Assert.IsTrue(MapPicker.TryGetRowSpan(geometry, 0, belowHole, 3f, scratch, out float left, out float right));
            Assert.AreEqual(0f, left, 1e-4f);
            Assert.AreEqual(10f, right, 1e-4f);

            Assert.IsTrue(MapPicker.TryGetRowSpan(geometry, 0, throughHole, 8f, scratch, out left, out right));
            Assert.AreEqual(6f, left, 1e-4f);
            Assert.AreEqual(10f, right, 1e-4f);

            // A point in the hole is on no stretch of land, so the widest stretch is returned.
            Assert.IsTrue(MapPicker.TryGetRowSpan(geometry, 0, throughHole, 5f, scratch, out left, out right));
            Assert.AreEqual(4f, right - left, 1e-4f);

            Assert.IsFalse(MapPicker.TryGetRowSpan(geometry, 0, MapProjection.Project(0f, 40f).y, 5f, scratch, out left, out right));
        }

        [Test]
        public void DerivedData_DescribesTheShapes()
        {
            MapGeometry geometry = BuildGeometry();

            Assert.AreEqual(0f, geometry.Countries[0].bounds.xMin, 1e-4f);
            Assert.AreEqual(10f, geometry.Countries[0].bounds.xMax, 1e-4f);
            Assert.AreEqual(170f, geometry.Bounds.xMax - 10f, 1e-4f);
            Assert.AreEqual(2, geometry.Countries[2].largestPolygon);
        }
    }

    public class MapGeometryTests
    {
        [Test]
        public void Bytes_RoundTrip()
        {
            var original = new MapGeometry
            {
                LonLat = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10), new Vector2(0, 10) },
                EdgeKinds = new[] { (byte)EdgeKind.Coast, (byte)EdgeKind.Border, (byte)EdgeKind.Seam, (byte)EdgeKind.BorderDuplicate },
                Rings = new[] { new RingInfo { firstPoint = 0, pointCount = 4, polygon = 0 } },
                Polygons = new[] { new PolygonInfo { firstRing = 0, ringCount = 1, country = 0 } },
                Countries = new[] { new CountryShape { firstPolygon = 0, polygonCount = 1, firstPoint = 0, pointCount = 4, firstIndex = 0, indexCount = 6 } },
                Triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };

            MapGeometry copy = MapGeometry.FromBytes(original.ToBytes());

            CollectionAssert.AreEqual(original.LonLat, copy.LonLat);
            CollectionAssert.AreEqual(original.EdgeKinds, copy.EdgeKinds);
            CollectionAssert.AreEqual(original.Triangles, copy.Triangles);
            Assert.AreEqual(1, copy.CountryCount);
            Assert.AreEqual(6, copy.Countries[0].indexCount);
            Assert.AreEqual(4, copy.Rings[0].pointCount);
            Assert.AreEqual(4, copy.Points.Length, "Points are projected on load.");
            Assert.Greater(copy.Polygons[0].area, 0f);
        }

        [Test]
        public void ForeignBytes_AreRejected()
        {
            Assert.Throws<InvalidDataException>(() => MapGeometry.FromBytes(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        }

        [Test]
        public void NextInRing_WrapsToTheFirstPoint()
        {
            var ring = new RingInfo { firstPoint = 10, pointCount = 4 };

            Assert.AreEqual(11, MapGeometry.NextInRing(ring, 10));
            Assert.AreEqual(10, MapGeometry.NextInRing(ring, 13));
        }
    }

    public class CountryFormatTests
    {
        [Test]
        public void Numbers()
        {
            Assert.AreEqual("67,059,887", CountryFormat.Number(67059887));
            Assert.AreEqual("67.1 million", CountryFormat.Compact(67059887));
            Assert.AreEqual("1.4 billion", CountryFormat.Compact(1397715000));
            Assert.AreEqual("328 million", CountryFormat.Compact(328239523));
            Assert.AreEqual("38,019", CountryFormat.Compact(38019));
        }

        [Test]
        public void Money()
        {
            Assert.AreEqual("$2.72 trillion", CountryFormat.Dollars(2715518e6));
            Assert.AreEqual("$40,494", CountryFormat.Dollars(40494));
            Assert.AreEqual(CountryFormat.Missing, CountryFormat.Dollars(0));
        }

        [Test]
        public void Measures()
        {
            Assert.AreEqual("547,557 km²", CountryFormat.Area(547557.2));
            Assert.AreEqual("122 per km²", CountryFormat.Density(122.4));
            Assert.AreEqual("3.4 per km²", CountryFormat.Density(3.4));
            Assert.AreEqual(CountryFormat.Missing, CountryFormat.Population(0));
            Assert.AreEqual("48.9°N  2.4°E", CountryFormat.Coordinates(2.35f, 48.86f));
            Assert.AreEqual("33.9°S  70.7°W", CountryFormat.Coordinates(-70.67f, -33.87f));
        }

        [Test]
        public void Status()
        {
            Assert.AreEqual("Sovereign state", CountryFormat.Status(new CountryDefinition { type = "Sovereign country", sovereign = "Japan" }));
            Assert.AreEqual("Sovereign state", CountryFormat.Status(new CountryDefinition { type = "Country", sovereign = "France" }));
            Assert.AreEqual("Autonomous territory of Denmark",
                CountryFormat.Status(new CountryDefinition { type = "Country", sovereign = "Denmark", isDependency = true }));
            Assert.AreEqual("Dependency of United Kingdom",
                CountryFormat.Status(new CountryDefinition { type = "Dependency", sovereign = "United Kingdom", isDependency = true }));
            Assert.AreEqual("Sovereign state", CountryFormat.Status(new CountryDefinition { type = "Disputed", sovereign = "Kosovo" }));
            Assert.AreEqual("Disputed territory",
                CountryFormat.Status(new CountryDefinition { type = "Disputed", sovereign = "Kashmir", isDependency = true }));
            Assert.AreEqual("Indeterminate status", CountryFormat.Status(new CountryDefinition { type = "Indeterminate" }));
        }
    }
}
