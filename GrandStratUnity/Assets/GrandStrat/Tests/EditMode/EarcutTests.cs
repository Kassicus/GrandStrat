using System;
using System.Collections.Generic;
using GrandStrat.Geometry;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public class EarcutTests
    {
        [Test]
        public void Square_BecomesTwoTriangles()
        {
            double[] square = { 0, 0, 10, 0, 10, 10, 0, 10 };

            List<int> triangles = Earcut.Triangulate(square);

            Assert.AreEqual(6, triangles.Count);
            Assert.AreEqual(0, Earcut.Deviation(square, null, triangles), 1e-12);
        }

        [Test]
        public void WindingOrder_DoesNotMatter()
        {
            double[] clockwise = { 0, 10, 10, 10, 10, 0, 0, 0 };

            List<int> triangles = Earcut.Triangulate(clockwise);

            Assert.AreEqual(6, triangles.Count);
            Assert.AreEqual(0, Earcut.Deviation(clockwise, null, triangles), 1e-12);
        }

        [Test]
        public void ConcavePolygon_IsCoveredExactly()
        {
            // An L shape: a 10x10 square with its top-right 5x5 corner removed.
            double[] shape = { 0, 0, 10, 0, 10, 5, 5, 5, 5, 10, 0, 10 };

            List<int> triangles = Earcut.Triangulate(shape);

            Assert.AreEqual(4 * 3, triangles.Count);
            Assert.AreEqual(0, Earcut.Deviation(shape, null, triangles), 1e-12);
            Assert.AreEqual(75, TriangleArea(shape, triangles), 1e-9);
        }

        [Test]
        public void Hole_IsLeftEmpty()
        {
            double[] shape =
            {
                0, 0, 10, 0, 10, 10, 0, 10, // outer
                3, 3, 7, 3, 7, 7, 3, 7,     // hole
            };
            int[] holes = { 4 };

            List<int> triangles = Earcut.Triangulate(shape, holes);

            Assert.AreEqual(8 * 3, triangles.Count);
            Assert.AreEqual(0, Earcut.Deviation(shape, holes, triangles), 1e-12);
            Assert.AreEqual(100 - 16, TriangleArea(shape, triangles), 1e-9);
        }

        [Test]
        public void TwoHoles_AreLeftEmpty()
        {
            double[] shape =
            {
                0, 0, 20, 0, 20, 10, 0, 10,
                2, 2, 6, 2, 6, 6, 2, 6,
                12, 3, 17, 3, 17, 8, 12, 8,
            };
            int[] holes = { 4, 8 };

            List<int> triangles = Earcut.Triangulate(shape, holes);

            Assert.AreEqual(0, Earcut.Deviation(shape, holes, triangles), 1e-12);
            Assert.AreEqual(200 - 16 - 25, TriangleArea(shape, triangles), 1e-9);
        }

        [Test]
        public void LargeJaggedPolygon_IsCoveredExactly()
        {
            // Enough points to take the spatially hashed path, with a deeply concave outline like a coastline.
            const int count = 600;
            var random = new Random(12345);
            var shape = new double[count * 2];
            for (int i = 0; i < count; i++)
            {
                double angle = i * 2 * Math.PI / count;
                double radius = 50 + 40 * random.NextDouble();
                shape[i * 2] = Math.Cos(angle) * radius;
                shape[i * 2 + 1] = Math.Sin(angle) * radius;
            }

            List<int> triangles = Earcut.Triangulate(shape);

            Assert.AreEqual((count - 2) * 3, triangles.Count);
            Assert.AreEqual(0, Earcut.Deviation(shape, null, triangles), 1e-9);
        }

        [Test]
        public void DegenerateInput_GivesNoTriangles()
        {
            Assert.AreEqual(0, Earcut.Triangulate(new double[0]).Count);
            Assert.AreEqual(0, Earcut.Triangulate(new double[] { 0, 0, 1, 1 }).Count);
        }

        static double TriangleArea(double[] data, List<int> triangles)
        {
            double area = 0;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i] * 2, b = triangles[i + 1] * 2, c = triangles[i + 2] * 2;
                area += Math.Abs((data[b] - data[a]) * (data[c + 1] - data[a + 1]) - (data[c] - data[a]) * (data[b + 1] - data[a + 1])) / 2;
            }

            return area;
        }
    }
}
