using System;
using System.Collections.Generic;
using System.IO;
using GrandStrat.Geometry;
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

    /// <summary>
    /// A map of four provinces, put together arc by arc. In degrees of longitude (x) and latitude (y):
    ///
    ///   A  x 0..10, y 0..10
    ///   B  x 10..20, y 0..10, with a hole at x 14..16, y 4..6
    ///   C  fills the hole in B
    ///   D  two islands: x 22..26, y 0..4 and x 40..41, y 0..1
    ///
    /// Three countries hold them at the start: West has A, East has B and D, Mid has C.
    /// </summary>
    static class TestMap
    {
        public const int A = 0, B = 1, C = 2, D = 3;
        public const int West = 0, East = 1, Mid = 2;

        // Arcs.
        public const int BorderAB = 0, CoastA = 1, CoastB = 2, BorderBC = 3, CoastD = 4, CoastIslet = 5;

        // Polygons.
        public const int PolygonA = 0, PolygonB = 1, PolygonC = 2, PolygonD = 3, PolygonIslet = 4;

        public static float Y(float latitude)
        {
            return MapProjection.Project(0f, latitude).y;
        }

        public static Vector2 At(float longitude, float latitude)
        {
            return MapProjection.Project(longitude, latitude);
        }

        public static MapGeometry Build()
        {
            var lonLat = new List<Vector2>();
            var arcs = new List<ArcInfo>();

            void Arc(int left, int right, params float[] coordinates)
            {
                arcs.Add(new ArcInfo { firstPoint = lonLat.Count, pointCount = coordinates.Length / 2, left = left, right = right });
                for (int i = 0; i < coordinates.Length; i += 2) lonLat.Add(new Vector2(coordinates[i], coordinates[i + 1]));
            }

            // Each arc has the province on its left as it is walked. A closed arc ends where it began.
            Arc(A, B, 10, 0, 10, 10);
            Arc(A, -1, 10, 10, 0, 10, 0, 0, 10, 0);
            Arc(B, -1, 10, 0, 20, 0, 20, 10, 10, 10);
            Arc(C, B, 14, 4, 16, 4, 16, 6, 14, 6, 14, 4);
            Arc(D, -1, 22, 0, 26, 0, 26, 4, 22, 4, 22, 0);
            Arc(D, -1, 40, 0, 41, 0, 41, 1, 40, 1, 40, 0);

            var geometry = new MapGeometry
            {
                ArcLonLat = lonLat.ToArray(),
                Arcs = arcs.ToArray(),
                ArcRefs = new[] { BorderAB, CoastA, ~BorderAB, CoastB, ~BorderBC, BorderBC, CoastD, CoastIslet },
                Rings = new[]
                {
                    new RingInfo { firstArcRef = 0, arcRefCount = 2, polygon = PolygonA },
                    new RingInfo { firstArcRef = 2, arcRefCount = 2, polygon = PolygonB },
                    new RingInfo { firstArcRef = 4, arcRefCount = 1, polygon = PolygonB, isHole = true },
                    new RingInfo { firstArcRef = 5, arcRefCount = 1, polygon = PolygonC },
                    new RingInfo { firstArcRef = 6, arcRefCount = 1, polygon = PolygonD },
                    new RingInfo { firstArcRef = 7, arcRefCount = 1, polygon = PolygonIslet },
                },
                Polygons = new[]
                {
                    new PolygonInfo { firstRing = 0, ringCount = 1, province = A },
                    new PolygonInfo { firstRing = 1, ringCount = 2, province = B },
                    new PolygonInfo { firstRing = 3, ringCount = 1, province = C },
                    new PolygonInfo { firstRing = 4, ringCount = 1, province = D },
                    new PolygonInfo { firstRing = 5, ringCount = 1, province = D },
                },
                Provinces = new[]
                {
                    new ProvinceShape { firstPolygon = 0, polygonCount = 1 },
                    new ProvinceShape { firstPolygon = 1, polygonCount = 1 },
                    new ProvinceShape { firstPolygon = 2, polygonCount = 1 },
                    new ProvinceShape { firstPolygon = 3, polygonCount = 2 },
                },
            };

            // Lay the rings out, fill each polygon with triangles, and measure again.
            geometry.ComputeDerived();
            var triangles = new List<int>();
            for (int p = 0; p < geometry.Polygons.Length; p++)
            {
                PolygonInfo polygon = geometry.Polygons[p];
                int firstPoint = geometry.Rings[polygon.firstRing].firstPoint;

                var coordinates = new List<double>();
                var holes = new List<int>();
                for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                {
                    RingInfo ring = geometry.Rings[r];
                    if (r > polygon.firstRing) holes.Add(coordinates.Count / 2);
                    for (int i = ring.firstPoint; i < ring.firstPoint + ring.pointCount; i++)
                    {
                        coordinates.Add(geometry.Points[i].x);
                        coordinates.Add(geometry.Points[i].y);
                    }
                }

                List<int> local = Earcut.Triangulate(coordinates.ToArray(), holes.Count > 0 ? holes.ToArray() : null);
                foreach (int index in local) triangles.Add(firstPoint + index);
                geometry.Polygons[p].indexCount = local.Count;
            }

            geometry.Triangles = triangles.ToArray();
            geometry.ComputeDerived();
            return geometry;
        }

        public static readonly int[] StartOwners = { West, East, Mid, East };
        public static readonly double[] Areas = { 100, 96, 4, 17 };

        public static Territory CreateTerritory(MapGeometry geometry = null, bool withAreas = true)
        {
            return new Territory(geometry ?? Build(), 3, StartOwners, withAreas ? Areas : null);
        }
    }

    public class MapGeometryTests
    {
        MapGeometry geometry;

        [SetUp]
        public void SetUp()
        {
            geometry = TestMap.Build();
        }

        [Test]
        public void Rings_AreLaidOutFromTheirArcs()
        {
            Assert.AreEqual(24, geometry.Points.Length, "Six rings of four points; no ring repeats its first point.");

            // A walks its border with B northwards, then its coast.
            RingInfo a = geometry.Rings[0];
            Assert.AreEqual(0, a.firstPoint);
            Assert.AreEqual(4, a.pointCount);
            CollectionAssert.AreEqual(
                new[] { TestMap.At(10, 0), TestMap.At(10, 10), TestMap.At(0, 10), TestMap.At(0, 0) },
                new ArraySegment<Vector2>(geometry.Points, a.firstPoint, a.pointCount));

            // B walks the same border the other way.
            RingInfo b = geometry.Rings[1];
            CollectionAssert.AreEqual(
                new[] { TestMap.At(10, 10), TestMap.At(10, 0), TestMap.At(20, 0), TestMap.At(20, 10) },
                new ArraySegment<Vector2>(geometry.Points, b.firstPoint, b.pointCount));

            // A hole is the enclave's outline walked backwards.
            RingInfo hole = geometry.Rings[2];
            RingInfo enclave = geometry.Rings[3];
            Assert.IsTrue(hole.isHole);
            Assert.Less(TestShapes.RingArea(geometry, hole), 0);
            Assert.Greater(TestShapes.RingArea(geometry, enclave), 0);
            Assert.AreEqual(-TestShapes.RingArea(geometry, enclave), TestShapes.RingArea(geometry, hole), 1e-4);
        }

        [Test]
        public void ArcPoints_AreProjected()
        {
            Assert.AreEqual(geometry.ArcLonLat.Length, geometry.ArcPoints.Length);
            for (int i = 0; i < geometry.ArcLonLat.Length; i++)
            {
                Assert.AreEqual(MapProjection.Project(geometry.ArcLonLat[i]), geometry.ArcPoints[i]);
            }
        }

        [Test]
        public void Polygons_AreMeasured()
        {
            PolygonInfo a = geometry.Polygons[TestMap.PolygonA];
            Assert.AreEqual(0f, a.bounds.xMin, 1e-5f);
            Assert.AreEqual(10f, a.bounds.xMax, 1e-5f);
            Assert.AreEqual(0f, a.bounds.yMin, 1e-5f);
            Assert.AreEqual(TestMap.Y(10), a.bounds.yMax, 1e-5f);
            Assert.AreEqual(10f * TestMap.Y(10), a.area, 1e-3f);
            Assert.AreEqual(6, a.indexCount);
            Assert.AreEqual(0, a.firstIndex);

            PolygonInfo b = geometry.Polygons[TestMap.PolygonB];
            Assert.AreEqual(10f * TestMap.Y(10), b.area, 1e-3f, "A polygon's area is that of its outline; holes aren't taken off.");
            Assert.AreEqual(24, b.indexCount, "A square with a square hole takes eight triangles.");
            Assert.AreEqual(6, b.firstIndex);
        }

        [Test]
        public void Provinces_AreMeasured()
        {
            ProvinceShape b = geometry.Provinces[TestMap.B];
            Assert.AreEqual(4, b.firstPoint);
            Assert.AreEqual(8, b.pointCount, "The outline and the hole.");
            Assert.AreEqual(TestMap.PolygonB, b.largestPolygon);

            ProvinceShape d = geometry.Provinces[TestMap.D];
            Assert.AreEqual(2, d.polygonCount);
            Assert.AreEqual(8, d.pointCount);
            Assert.AreEqual(12, d.indexCount);
            Assert.AreEqual(TestMap.PolygonD, d.largestPolygon);
            Assert.AreEqual(22f, d.bounds.xMin, 1e-5f);
            Assert.AreEqual(41f, d.bounds.xMax, 1e-5f, "A province's bounds take in all its pieces.");
            Assert.AreEqual(TestMap.Y(4), d.bounds.yMax, 1e-5f);

            Assert.AreEqual(4, geometry.ProvinceCount);
            Assert.AreEqual(0f, geometry.Bounds.xMin, 1e-5f);
            Assert.AreEqual(41f, geometry.Bounds.xMax, 1e-5f);
            Assert.AreEqual(TestMap.Y(10), geometry.Bounds.yMax, 1e-5f);
        }

        [Test]
        public void Triangles_FillEachProvince()
        {
            float cell = 10f * TestMap.Y(10);
            float enclave = 2f * (TestMap.Y(6) - TestMap.Y(4));
            double[] expected = { cell, cell - enclave, enclave, 4f * TestMap.Y(4) + TestMap.Y(1) };

            for (int v = 0; v < geometry.ProvinceCount; v++)
            {
                ProvinceShape shape = geometry.Provinces[v];
                double filled = TestShapes.TriangleArea(geometry, shape.firstIndex, shape.indexCount, shape.firstPoint, shape.pointCount);
                Assert.AreEqual(expected[v], filled, 1e-3, $"province {v}");
            }
        }

        [Test]
        public void ArcRefs_SayWhichArcAndWhichWay()
        {
            Assert.AreEqual(3, MapGeometry.ArcIndex(3));
            Assert.IsFalse(MapGeometry.IsReversed(3));
            Assert.AreEqual(3, MapGeometry.ArcIndex(~3));
            Assert.IsTrue(MapGeometry.IsReversed(~3));
            Assert.AreEqual(0, MapGeometry.ArcIndex(~0), "Arc zero can be walked backwards too.");
            Assert.IsTrue(MapGeometry.IsReversed(~0));
        }

        [Test]
        public void Arcs_KnowTheirSides()
        {
            ArcInfo border = geometry.Arcs[TestMap.BorderAB];
            Assert.IsTrue(border.IsInterior);
            Assert.IsFalse(border.IsCoast);
            Assert.AreEqual(TestMap.B, border.Other(TestMap.A));
            Assert.AreEqual(TestMap.A, border.Other(TestMap.B));

            ArcInfo coast = geometry.Arcs[TestMap.CoastA];
            Assert.IsTrue(coast.IsCoast);
            Assert.IsFalse(coast.IsInterior);
            Assert.AreEqual(-1, coast.Other(TestMap.A));

            var seam = new ArcInfo { left = 0, right = -1, seam = true };
            Assert.IsFalse(seam.IsCoast, "A seam has nothing on its other side, but it isn't a shoreline.");
            Assert.IsFalse(seam.IsInterior);
        }

        [Test]
        public void GetProvinceArcs_ListsTheArcsAroundAProvince()
        {
            var arcs = new List<int>();

            geometry.GetProvinceArcs(TestMap.A, arcs);
            CollectionAssert.AreEqual(new[] { TestMap.BorderAB, TestMap.CoastA }, arcs);

            arcs.Clear();
            geometry.GetProvinceArcs(TestMap.B, arcs);
            CollectionAssert.AreEqual(new[] { TestMap.BorderAB, TestMap.CoastB, TestMap.BorderBC }, arcs);

            arcs.Clear();
            geometry.GetProvinceArcs(TestMap.D, arcs);
            CollectionAssert.AreEqual(new[] { TestMap.CoastD, TestMap.CoastIslet }, arcs);
        }

        [Test]
        public void NextInRing_WrapsAround()
        {
            RingInfo ring = geometry.Rings[1];

            Assert.AreEqual(ring.firstPoint + 1, MapGeometry.NextInRing(ring, ring.firstPoint));
            Assert.AreEqual(ring.firstPoint, MapGeometry.NextInRing(ring, ring.firstPoint + ring.pointCount - 1));
        }

        [Test]
        public void Bytes_RoundTrip()
        {
            MapGeometry copy = MapGeometry.FromBytes(geometry.ToBytes());

            CollectionAssert.AreEqual(geometry.ArcLonLat, copy.ArcLonLat);
            CollectionAssert.AreEqual(geometry.ArcPoints, copy.ArcPoints);
            CollectionAssert.AreEqual(geometry.Arcs, copy.Arcs);
            CollectionAssert.AreEqual(geometry.ArcRefs, copy.ArcRefs);
            CollectionAssert.AreEqual(geometry.Rings, copy.Rings);
            CollectionAssert.AreEqual(geometry.Polygons, copy.Polygons);
            CollectionAssert.AreEqual(geometry.Provinces, copy.Provinces);
            CollectionAssert.AreEqual(geometry.Points, copy.Points);
            CollectionAssert.AreEqual(geometry.Triangles, copy.Triangles);
            Assert.AreEqual(geometry.Bounds, copy.Bounds);
        }

        [Test]
        public void Bytes_FromSomethingElse_AreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => MapGeometry.FromBytes(null));
            Assert.Throws<InvalidDataException>(() => MapGeometry.FromBytes(new byte[0]));
            Assert.Throws<InvalidDataException>(() => MapGeometry.FromBytes(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }));
        }

        [Test]
        public void Bytes_FromAnotherVersion_SayToRebuild()
        {
            byte[] bytes = geometry.ToBytes();
            bytes[4] = 1; // the version follows the four bytes that mark the file

            var error = Assert.Throws<InvalidDataException>(() => MapGeometry.FromBytes(bytes));

            StringAssert.Contains("version 1", error.Message);
            StringAssert.Contains("Rebuild the map data", error.Message);
        }
    }

    public class MapPickerTests
    {
        MapGeometry geometry;

        [OneTimeSetUp]
        public void SetUp()
        {
            geometry = TestMap.Build();
        }

        [TestCase(5f, 5f, TestMap.A)]
        [TestCase(12f, 5f, TestMap.B)]
        [TestCase(15f, 3f, TestMap.B)]
        [TestCase(15f, 5f, TestMap.C)]
        [TestCase(24f, 2f, TestMap.D)]
        [TestCase(40.5f, 0.5f, TestMap.D)]
        [TestCase(21f, 5f, -1)]
        [TestCase(24f, 6f, -1)]
        [TestCase(5f, -5f, -1)]
        [TestCase(40.5f, 3f, -1)]
        public void PickProvince(float longitude, float latitude, int expected)
        {
            Assert.AreEqual(expected, MapPicker.PickProvince(geometry, TestMap.At(longitude, latitude)));
        }

        [Test]
        public void PickProvince_WorksOnAnyRepeatOfTheMap()
        {
            Assert.AreEqual(TestMap.A, MapPicker.PickProvince(geometry, TestMap.At(5f, 5f) + new Vector2(360f, 0f)));
            Assert.AreEqual(TestMap.C, MapPicker.PickProvince(geometry, TestMap.At(15f, 5f) - new Vector2(720f, 0f)));
            Assert.AreEqual(-1, MapPicker.PickProvince(geometry, TestMap.At(21f, 5f) + new Vector2(360f, 0f)));
        }

        [Test]
        public void PickProvince_WithNoMap_FindsNothing()
        {
            Assert.AreEqual(-1, MapPicker.PickProvince(null, Vector2.zero));
        }

        [Test]
        public void AHole_IsNotPartOfItsPolygon()
        {
            Assert.IsTrue(MapPicker.PolygonContains(geometry, TestMap.PolygonB, TestMap.At(12f, 5f)));
            Assert.IsFalse(MapPicker.PolygonContains(geometry, TestMap.PolygonB, TestMap.At(15f, 5f)));
            Assert.IsTrue(MapPicker.PolygonContains(geometry, TestMap.PolygonC, TestMap.At(15f, 5f)));
            Assert.IsFalse(MapPicker.ProvinceContains(geometry, TestMap.B, TestMap.At(15f, 5f)));
        }

        [Test]
        public void AProvince_ContainsAllItsPieces()
        {
            Assert.IsTrue(MapPicker.ProvinceContains(geometry, TestMap.D, TestMap.At(24f, 2f)));
            Assert.IsTrue(MapPicker.ProvinceContains(geometry, TestMap.D, TestMap.At(40.5f, 0.5f)));
            Assert.IsFalse(MapPicker.ProvinceContains(geometry, TestMap.D, TestMap.At(30f, 0.5f)));
        }

        [Test]
        public void RowSpan_FindsTheStretchAroundAPoint()
        {
            var crossings = new List<float>();

            // Level with the hole, B is cut into two stretches.
            Assert.IsTrue(MapPicker.TryGetRowSpan(geometry, TestMap.PolygonB, TestMap.Y(5), 12f, crossings, out float left, out float right));
            Assert.AreEqual(10f, left, 1e-4f);
            Assert.AreEqual(14f, right, 1e-4f);

            Assert.IsTrue(MapPicker.TryGetRowSpan(geometry, TestMap.PolygonB, TestMap.Y(5), 18f, crossings, out left, out right));
            Assert.AreEqual(16f, left, 1e-4f);
            Assert.AreEqual(20f, right, 1e-4f);

            // Below the hole it is whole.
            Assert.IsTrue(MapPicker.TryGetRowSpan(geometry, TestMap.PolygonB, TestMap.Y(2), 12f, crossings, out left, out right));
            Assert.AreEqual(10f, left, 1e-4f);
            Assert.AreEqual(20f, right, 1e-4f);

            Assert.IsFalse(MapPicker.TryGetRowSpan(geometry, TestMap.PolygonB, TestMap.Y(12), 12f, crossings, out left, out right));
        }

        [Test]
        public void SelectSpan_PrefersTheStretchAroundThePoint_ElseTheWidest()
        {
            Assert.IsTrue(MapPicker.SelectSpan(new List<float> { 5f, 1f, 9f, 3f }, 2f, out float left, out float right));
            Assert.AreEqual(1f, left);
            Assert.AreEqual(3f, right);

            Assert.IsTrue(MapPicker.SelectSpan(new List<float> { 5f, 1f, 9f, 3f }, 100f, out left, out right));
            Assert.AreEqual(5f, left);
            Assert.AreEqual(9f, right);

            Assert.IsFalse(MapPicker.SelectSpan(new List<float> { 4f }, 4f, out left, out right));
            Assert.IsFalse(MapPicker.SelectSpan(new List<float>(), 0f, out left, out right));
        }
    }

    public class TerritoryTests
    {
        MapGeometry geometry;
        Territory territory;
        List<(int province, int previous, int current)> changes;

        [SetUp]
        public void SetUp()
        {
            geometry = TestMap.Build();
            territory = TestMap.CreateTerritory(geometry);
            changes = new List<(int, int, int)>();
            territory.OwnerChanged += (province, previous, current) => changes.Add((province, previous, current));
        }

        [Test]
        public void Start_EveryProvinceIsWithItsOwner()
        {
            Assert.AreSame(geometry, territory.Geometry);
            Assert.AreEqual(4, territory.ProvinceCount);
            Assert.AreEqual(3, territory.CountryCount);
            Assert.AreEqual(0, territory.Version);

            Assert.AreEqual(TestMap.West, territory.OwnerOf(TestMap.A));
            Assert.AreEqual(TestMap.East, territory.OwnerOf(TestMap.D));
            Assert.AreEqual(TestMap.East, territory.StartOwnerOf(TestMap.D));
            Assert.IsFalse(territory.IsOccupied(TestMap.D));

            CollectionAssert.AreEqual(new[] { TestMap.A }, territory.ProvincesOf(TestMap.West));
            CollectionAssert.AreEqual(new[] { TestMap.B, TestMap.D }, territory.ProvincesOf(TestMap.East));
            CollectionAssert.AreEqual(new[] { TestMap.C }, territory.ProvincesOf(TestMap.Mid));

            Assert.AreEqual(96, territory.AreaOfProvince(TestMap.B));
            Assert.AreEqual(113, territory.AreaOf(TestMap.East));
        }

        [Test]
        public void BadStartingOwners_AreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new Territory(null, 3, TestMap.StartOwners));
            Assert.Throws<ArgumentNullException>(() => new Territory(geometry, 3, null));
            Assert.Throws<ArgumentException>(() => new Territory(geometry, 3, new[] { 0, 1, 2 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Territory(geometry, 3, new[] { 0, 1, 2, 3 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Territory(geometry, 3, new[] { 0, 1, -1, 1 }));
        }

        [Test]
        public void SetOwner_HandsAProvinceOver()
        {
            Assert.IsTrue(territory.SetOwner(TestMap.A, TestMap.East));

            Assert.AreEqual(TestMap.East, territory.OwnerOf(TestMap.A));
            Assert.AreEqual(TestMap.West, territory.StartOwnerOf(TestMap.A));
            Assert.IsTrue(territory.IsOccupied(TestMap.A));
            Assert.AreEqual(1, territory.Version);
            CollectionAssert.AreEqual(new[] { (TestMap.A, TestMap.West, TestMap.East) }, changes);

            CollectionAssert.IsEmpty(territory.ProvincesOf(TestMap.West));
            CollectionAssert.AreEqual(new[] { TestMap.A, TestMap.B, TestMap.D }, territory.ProvincesOf(TestMap.East), "Kept in order.");
            Assert.AreEqual(0, territory.AreaOf(TestMap.West));
            Assert.AreEqual(213, territory.AreaOf(TestMap.East));
        }

        [Test]
        public void SetOwner_ToTheSameCountry_ChangesNothing()
        {
            Assert.IsFalse(territory.SetOwner(TestMap.A, TestMap.West));

            Assert.AreEqual(0, territory.Version);
            CollectionAssert.IsEmpty(changes);
        }

        [Test]
        public void SetOwner_RejectsWhatDoesNotExist()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => territory.SetOwner(4, TestMap.West));
            Assert.Throws<ArgumentOutOfRangeException>(() => territory.SetOwner(-1, TestMap.West));
            Assert.Throws<ArgumentOutOfRangeException>(() => territory.SetOwner(TestMap.A, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => territory.SetOwner(TestMap.A, -1));
            Assert.AreEqual(0, territory.Version);
        }

        [Test]
        public void TheListener_SeesTheNewState()
        {
            int ownerSeen = -1;
            territory.OwnerChanged += (province, previous, current) => ownerSeen = territory.OwnerOf(province);

            territory.SetOwner(TestMap.C, TestMap.East);

            Assert.AreEqual(TestMap.East, ownerSeen);
        }

        [Test]
        public void Reset_HandsEverythingBack()
        {
            territory.SetOwner(TestMap.A, TestMap.East);
            territory.SetOwner(TestMap.C, TestMap.West);
            changes.Clear();

            territory.Reset();

            for (int p = 0; p < territory.ProvinceCount; p++)
            {
                Assert.AreEqual(TestMap.StartOwners[p], territory.OwnerOf(p));
                Assert.IsFalse(territory.IsOccupied(p));
            }

            CollectionAssert.AreEqual(new[] { (TestMap.A, TestMap.East, TestMap.West), (TestMap.C, TestMap.West, TestMap.Mid) }, changes);
            Assert.AreEqual(4, territory.Version);
        }

        [Test]
        public void ProvinceNeighbors_ShareABorder()
        {
            var neighbors = new List<int> { 99 };

            territory.GetNeighborProvinces(TestMap.B, neighbors);
            CollectionAssert.AreEqual(new[] { TestMap.A, TestMap.C }, neighbors, "The list is cleared first.");

            territory.GetNeighborProvinces(TestMap.C, neighbors);
            CollectionAssert.AreEqual(new[] { TestMap.B }, neighbors);

            territory.GetNeighborProvinces(TestMap.D, neighbors);
            CollectionAssert.IsEmpty(neighbors);
        }

        [Test]
        public void CountryNeighbors_FollowTheProvinces()
        {
            var neighbors = new List<int>();

            territory.GetNeighbors(TestMap.East, neighbors);
            CollectionAssert.AreEqual(new[] { TestMap.West, TestMap.Mid }, neighbors);
            territory.GetNeighbors(TestMap.West, neighbors);
            CollectionAssert.AreEqual(new[] { TestMap.East }, neighbors);

            // Mid takes B: it now borders West, and East has no land neighbours left.
            territory.SetOwner(TestMap.B, TestMap.Mid);

            territory.GetNeighbors(TestMap.Mid, neighbors);
            CollectionAssert.AreEqual(new[] { TestMap.West }, neighbors);
            territory.GetNeighbors(TestMap.West, neighbors);
            CollectionAssert.AreEqual(new[] { TestMap.Mid }, neighbors);
            territory.GetNeighbors(TestMap.East, neighbors);
            CollectionAssert.IsEmpty(neighbors);
        }

        [Test]
        public void CountryBorders_FollowTheProvinces()
        {
            Assert.IsTrue(territory.IsCountryBorder(geometry.Arcs[TestMap.BorderAB]));
            Assert.IsTrue(territory.IsCountryBorder(geometry.Arcs[TestMap.BorderBC]));
            Assert.IsFalse(territory.IsCountryBorder(geometry.Arcs[TestMap.CoastA]), "A coast is not a border.");

            territory.SetOwner(TestMap.A, TestMap.East);

            Assert.IsFalse(territory.IsCountryBorder(geometry.Arcs[TestMap.BorderAB]), "Now it is a border between two of East's provinces.");
            Assert.IsTrue(territory.IsCountryBorder(geometry.Arcs[TestMap.BorderBC]));
        }

        [Test]
        public void RowSpan_RunsAcrossACountrysOwnProvinces()
        {
            var crossings = new List<float>();
            float y = TestMap.Y(5);

            Assert.IsTrue(territory.TryGetRowSpan(TestMap.East, y, 12f, crossings, out float left, out float right));
            Assert.AreEqual(10f, left, 1e-4f);
            Assert.AreEqual(14f, right, 1e-4f, "Mid's enclave is in the way.");

            territory.SetOwner(TestMap.A, TestMap.East);
            Assert.IsTrue(territory.TryGetRowSpan(TestMap.East, y, 12f, crossings, out left, out right));
            Assert.AreEqual(0f, left, 1e-4f, "The border with A no longer interrupts it.");
            Assert.AreEqual(14f, right, 1e-4f);

            territory.SetOwner(TestMap.C, TestMap.East);
            Assert.IsTrue(territory.TryGetRowSpan(TestMap.East, y, 12f, crossings, out left, out right));
            Assert.AreEqual(0f, left, 1e-4f);
            Assert.AreEqual(20f, right, 1e-4f);

            Assert.IsFalse(territory.TryGetRowSpan(TestMap.West, y, 5f, crossings, out left, out right), "West has nothing left.");
        }

        [Test]
        public void RowSpan_PrefersTheStretchAroundThePoint_ElseTheWidest()
        {
            var crossings = new List<float>();
            float y = TestMap.Y(2);

            Assert.IsTrue(territory.TryGetRowSpan(TestMap.East, y, 24f, crossings, out float left, out float right));
            Assert.AreEqual(22f, left, 1e-4f);
            Assert.AreEqual(26f, right, 1e-4f);

            Assert.IsTrue(territory.TryGetRowSpan(TestMap.East, y, 21f, crossings, out left, out right));
            Assert.AreEqual(10f, left, 1e-4f);
            Assert.AreEqual(20f, right, 1e-4f);

            Assert.IsFalse(territory.TryGetRowSpan(TestMap.East, TestMap.Y(20), 12f, crossings, out left, out right));
        }

        [Test]
        public void FocusBounds_FrameTheMainBlock_AndWhatLiesNearIt()
        {
            // East's main block is B. Its island D is too far off to belong in the picture.
            Assert.IsTrue(territory.TryGetFocusBounds(TestMap.East, out Rect bounds));
            Assert.AreEqual(10f, bounds.xMin, 1e-4f);
            Assert.AreEqual(20f, bounds.xMax, 1e-4f);
            Assert.AreEqual(0f, bounds.yMin, 1e-4f);
            Assert.AreEqual(TestMap.Y(10), bounds.yMax, 1e-4f);

            // With A as well the block is twice as wide, and the island counts as nearby. Its far islet never does.
            territory.SetOwner(TestMap.A, TestMap.East);
            Assert.IsTrue(territory.TryGetFocusBounds(TestMap.East, out bounds));
            Assert.AreEqual(0f, bounds.xMin, 1e-4f);
            Assert.AreEqual(26f, bounds.xMax, 1e-4f);

            Assert.IsFalse(territory.TryGetFocusBounds(TestMap.West, out bounds), "A country with no land has nothing to frame.");
        }

        [Test]
        public void FocusBounds_PickTheBlockWithTheMostLand()
        {
            // West takes East's island, which is smaller than West's own province.
            territory.SetOwner(TestMap.D, TestMap.West);
            Assert.IsTrue(territory.TryGetFocusBounds(TestMap.West, out Rect bounds));
            Assert.AreEqual(0f, bounds.xMin, 1e-4f);
            Assert.AreEqual(10f, bounds.xMax, 1e-4f);

            // Mid's enclave is its only land.
            Assert.IsTrue(territory.TryGetFocusBounds(TestMap.Mid, out bounds));
            Assert.AreEqual(14f, bounds.xMin, 1e-4f);
            Assert.AreEqual(16f, bounds.xMax, 1e-4f);
            Assert.AreEqual(TestMap.Y(4), bounds.yMin, 1e-4f);
            Assert.AreEqual(TestMap.Y(6), bounds.yMax, 1e-4f);
        }

        [Test]
        public void WithoutAreas_ShapesStandIn()
        {
            Territory plain = TestMap.CreateTerritory(geometry, withAreas: false);

            Assert.AreEqual(0, plain.AreaOf(TestMap.East));
            Assert.IsTrue(plain.TryGetFocusBounds(TestMap.East, out Rect bounds));
            Assert.AreEqual(10f, bounds.xMin, 1e-4f, "B is still East's bigger piece, going by its size on the map.");
            Assert.AreEqual(20f, bounds.xMax, 1e-4f);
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
        public void ShortMoney_IsGivenInMillions_ToThreeFigures()
        {
            Assert.AreEqual("$21.4T", CountryFormat.Money(21433226));
            Assert.AreEqual("$642B", CountryFormat.Money(642000));
            Assert.AreEqual("$53.5B", CountryFormat.Money(53500));
            Assert.AreEqual("$1.23B", CountryFormat.Money(1234));
            Assert.AreEqual("$178M", CountryFormat.Money(178.4));
            Assert.AreEqual("$12.5M", CountryFormat.Money(12.5));
            Assert.AreEqual("$950K", CountryFormat.Money(0.95));
            Assert.AreEqual("$1.5K", CountryFormat.Money(0.0015));
            Assert.AreEqual("$400", CountryFormat.Money(0.0004));
            Assert.AreEqual("$0", CountryFormat.Money(0));
            Assert.AreEqual("-$5.2M", CountryFormat.Money(-5.2));

            // A figure never rounds up into the next unit's four digits.
            Assert.AreEqual("$1T", CountryFormat.Money(999999.9));
            Assert.AreEqual("$1B", CountryFormat.Money(999.96));
        }

        [Test]
        public void ShortNumbers()
        {
            Assert.AreEqual("1.4B", CountryFormat.Short(1397715000));
            Assert.AreEqual("4.92M", CountryFormat.Short(4923593));
            Assert.AreEqual("125K", CountryFormat.Short(125300));
            Assert.AreEqual("12.3K", CountryFormat.Short(12345));
            Assert.AreEqual("9,800", CountryFormat.Short(9800));
            Assert.AreEqual("0", CountryFormat.Short(0));
        }

        [Test]
        public void Measures()
        {
            Assert.AreEqual("547,557 km²", CountryFormat.Area(547557.2));
            Assert.AreEqual("Under 1 km²", CountryFormat.Area(0.44));
            Assert.AreEqual("1 km²", CountryFormat.Area(1.2));
            Assert.AreEqual(CountryFormat.Missing, CountryFormat.Area(0));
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

        [Test]
        public void CityPopulations_AreRounded()
        {
            Assert.AreEqual("2.15 million", CountryFormat.CityPopulation(2148000));
            Assert.AreEqual("37.4 million", CountryFormat.CityPopulation(37393000));
            Assert.AreEqual("123,000", CountryFormat.CityPopulation(123456));
            Assert.AreEqual("84,300", CountryFormat.CityPopulation(84321));
            Assert.AreEqual("5,430", CountryFormat.CityPopulation(5432));
            Assert.AreEqual(CountryFormat.Missing, CountryFormat.CityPopulation(0));
        }

        [Test]
        public void ProvinceTypes_DefaultToProvince()
        {
            Assert.AreEqual("State", CountryFormat.ProvinceType(new ProvinceDefinition { type = "State" }));
            Assert.AreEqual("Province", CountryFormat.ProvinceType(new ProvinceDefinition { type = "" }));
            Assert.AreEqual("Province", CountryFormat.ProvinceType(new ProvinceDefinition()));
        }
    }

    /// <summary>The map data asset's own lookups, on a hand-made asset.</summary>
    public class WorldMapDataLookupTests
    {
        WorldMapData data;

        [SetUp]
        public void SetUp()
        {
            data = ScriptableObject.CreateInstance<WorldMapData>();
            data.countries.Add(new CountryDefinition { id = "WST", name = "West" });
            data.countries.Add(new CountryDefinition { id = "EST", name = "East" });
            data.countries.Add(new CountryDefinition { id = "MID", name = "Mid" });
            data.provinces.Add(new ProvinceDefinition { id = "WST-1", name = "A", country = TestMap.West, areaKm2 = 100 });
            data.provinces.Add(new ProvinceDefinition { id = "EST-1", name = "B", country = TestMap.East, areaKm2 = 96 });
            data.provinces.Add(new ProvinceDefinition { id = "MID-1", name = "C", country = TestMap.Mid, areaKm2 = 4, cities = new[] { 1, 0 } });
            data.provinces.Add(new ProvinceDefinition { id = "EST-2", name = "D", country = TestMap.East, areaKm2 = 17 });
            data.cities.Add(new CityDefinition { name = "Midburg", province = TestMap.C, capitalOf = TestMap.Mid });
            data.cities.Add(new CityDefinition { name = "Seat", province = TestMap.C, adminCapital = true });
            data.cities.Add(new CityDefinition { name = "Town", province = TestMap.A });
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(data);
        }

        [Test]
        public void Countries_AreFoundById()
        {
            Assert.AreEqual(3, data.Count);
            Assert.AreEqual("East", data[1].name);
            Assert.AreEqual(1, data.IndexOf("EST"));
            Assert.AreEqual("Mid", data.Find("MID").name);
            Assert.AreEqual(-1, data.IndexOf("est"), "Ids are matched exactly.");
            Assert.AreEqual(-1, data.IndexOf(""));
            Assert.AreEqual(-1, data.IndexOf(null));
            Assert.IsNull(data.Find("XXX"));
        }

        [Test]
        public void Provinces_AreFoundById()
        {
            Assert.AreEqual(3, data.IndexOfProvince("EST-2"));
            Assert.AreEqual("C", data.FindProvince("MID-1").name);
            Assert.AreEqual(-1, data.IndexOfProvince("EST-9"));
            Assert.AreEqual(-1, data.IndexOfProvince(null));
            Assert.IsNull(data.FindProvince("XXX"));
        }

        [Test]
        public void Lookups_NoticeAddedEntries()
        {
            Assert.AreEqual(-1, data.IndexOf("NEW"));

            data.countries.Add(new CountryDefinition { id = "NEW", name = "Newland" });

            Assert.AreEqual(3, data.IndexOf("NEW"));
        }

        [Test]
        public void MainCity_IsTheFirstListed()
        {
            Assert.AreEqual(1, data.provinces[TestMap.C].MainCity);
            Assert.AreEqual(-1, data.provinces[TestMap.A].MainCity, "A province with no cities listed has no main city.");
        }

        [Test]
        public void CityRoles()
        {
            Assert.AreEqual("Capital of Mid", CountryFormat.CityRole(data.cities[0], data));
            Assert.AreEqual("Provincial capital", CountryFormat.CityRole(data.cities[1], data));
            Assert.AreEqual("City", CountryFormat.CityRole(data.cities[2], data));
            Assert.IsTrue(data.cities[0].IsNationalCapital);
            Assert.IsFalse(data.cities[1].IsNationalCapital);
        }

        [Test]
        public void CreateTerritory_StartsFromTheProvincesCountries()
        {
            Territory territory = data.CreateTerritory(TestMap.Build());

            Assert.AreEqual(3, territory.CountryCount);
            CollectionAssert.AreEqual(new[] { TestMap.B, TestMap.D }, territory.ProvincesOf(TestMap.East));
            Assert.AreEqual(113, territory.AreaOf(TestMap.East));
            Assert.AreEqual(TestMap.Mid, territory.OwnerOf(TestMap.C));
        }

        [Test]
        public void LoadGeometry_WithoutBakedShapes_SaysToRebuild()
        {
            var error = Assert.Throws<InvalidOperationException>(() => data.LoadGeometry());

            StringAssert.Contains("Rebuild the map data", error.Message);
        }
    }
}
