using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GrandStrat.Map
{
    /// <summary>Turns <see cref="MapGeometry"/> into the meshes the map is drawn with.</summary>
    public static class MapMeshBuilder
    {
        /// <summary>Longest a line corner may stick out, as a multiple of half the line width.</summary>
        const float MiterLimit = 2.5f;

        /// <summary>One mesh with every country's fill, coloured per vertex.</summary>
        public static Mesh BuildFill(MapGeometry geometry, IReadOnlyList<Color> countryColors, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Fill");

            Vector2[] points = geometry.Points;
            var vertices = new Vector3[points.Length];
            var colors = new Color[points.Length];
            for (int c = 0; c < geometry.Countries.Length; c++)
            {
                CountryShape shape = geometry.Countries[c];
                Color color = countryColors[c];
                for (int i = shape.firstPoint; i < shape.firstPoint + shape.pointCount; i++)
                {
                    vertices[i] = points[i];
                    colors[i] = color;
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetIndices(geometry.Triangles, MeshTopology.Triangles, 0, true);
            return mesh;
        }

        /// <summary>The fill of a single country, uncoloured. Used for hover and selection overlays.</summary>
        public static Mesh BuildCountryFill(MapGeometry geometry, int country, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Country Fill");
            if (country < 0 || country >= geometry.Countries.Length) return mesh;

            CountryShape shape = geometry.Countries[country];
            var vertices = new Vector3[shape.pointCount];
            for (int i = 0; i < shape.pointCount; i++) vertices[i] = geometry.Points[shape.firstPoint + i];

            var indices = new int[shape.indexCount];
            for (int i = 0; i < shape.indexCount; i++) indices[i] = geometry.Triangles[shape.firstIndex + i] - shape.firstPoint;

            mesh.SetVertices(vertices);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, true);
            return mesh;
        }

        /// <summary>
        /// Lines along the ring edges that <paramref name="include"/> accepts.
        ///
        /// Each line is a strip of quads whose vertices sit on the centre line and carry, in UV0, the
        /// direction to push them sideways (xy) and which side they are on (z). The line shader does
        /// the pushing in screen pixels, so lines keep their width at any zoom.
        /// </summary>
        /// <param name="country">Restrict to one country's rings, or -1 for the whole map.</param>
        public static Mesh BuildLines(MapGeometry geometry, Func<EdgeKind, bool> include, int country = -1, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Lines");
            var buffers = new LineBuffers();

            int firstPolygon = 0;
            int polygonEnd = geometry.Polygons.Length;
            if (country >= 0)
            {
                if (country >= geometry.Countries.Length) return mesh;
                firstPolygon = geometry.Countries[country].firstPolygon;
                polygonEnd = firstPolygon + geometry.Countries[country].polygonCount;
            }

            var run = new List<Vector2>(256);
            for (int p = firstPolygon; p < polygonEnd; p++)
            {
                PolygonInfo polygon = geometry.Polygons[p];
                for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                {
                    AddRing(geometry, geometry.Rings[r], include, run, buffers);
                }
            }

            mesh.SetVertices(buffers.vertices);
            mesh.SetUVs(0, buffers.extrusions);
            mesh.SetIndices(buffers.indices, MeshTopology.Triangles, 0, true);
            return mesh;
        }

        /// <summary>A rectangle, used for the ocean.</summary>
        public static Mesh BuildQuad(Rect rect, Color color, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Quad");
            mesh.SetVertices(new[]
            {
                new Vector3(rect.xMin, rect.yMin),
                new Vector3(rect.xMin, rect.yMax),
                new Vector3(rect.xMax, rect.yMax),
                new Vector3(rect.xMax, rect.yMin),
            });
            mesh.SetColors(new[] { color, color, color, color });
            mesh.SetIndices(new[] { 0, 1, 2, 0, 2, 3 }, MeshTopology.Triangles, 0, true);
            return mesh;
        }

        static Mesh Prepare(Mesh target, string name)
        {
            if (target == null)
            {
                target = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            }
            else
            {
                target.Clear();
            }

            target.indexFormat = IndexFormat.UInt32;
            return target;
        }

        sealed class LineBuffers
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> extrusions = new List<Vector3>();
            public readonly List<int> indices = new List<int>();
        }

        static void AddRing(MapGeometry geometry, RingInfo ring, Func<EdgeKind, bool> include, List<Vector2> run, LineBuffers buffers)
        {
            int n = ring.pointCount;
            int first = ring.firstPoint;
            Vector2[] points = geometry.Points;
            byte[] kinds = geometry.EdgeKinds;

            int included = 0;
            int firstExcluded = -1;
            for (int k = 0; k < n; k++)
            {
                if (include((EdgeKind)kinds[first + k])) included++;
                else if (firstExcluded < 0) firstExcluded = k;
            }

            if (included == 0) return;

            run.Clear();
            if (included == n)
            {
                for (int k = 0; k < n; k++) run.Add(points[first + k]);
                AddPolyline(run, true, buffers);
                return;
            }

            // Start just after an excluded edge, so no run straddles the ring's first point.
            for (int step = 1; step <= n; step++)
            {
                int k = (firstExcluded + step) % n; // the edge from point k to the next point
                if (include((EdgeKind)kinds[first + k]))
                {
                    if (run.Count == 0) run.Add(points[first + k]);
                    run.Add(points[first + (k + 1) % n]);
                }
                else if (run.Count > 0)
                {
                    AddPolyline(run, false, buffers);
                    run.Clear();
                }
            }

            if (run.Count > 0) AddPolyline(run, false, buffers);
        }

        static void AddPolyline(List<Vector2> points, bool closed, LineBuffers buffers)
        {
            int count = points.Count;
            if (count < 2) return;

            int baseVertex = buffers.vertices.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 point = points[i];
                bool hasPrevious = closed || i > 0;
                bool hasNext = closed || i < count - 1;

                Vector2 directionIn = hasPrevious ? (point - points[(i - 1 + count) % count]).normalized : Vector2.zero;
                Vector2 directionOut = hasNext ? (points[(i + 1) % count] - point).normalized : Vector2.zero;
                if (!hasPrevious) directionIn = directionOut;
                if (!hasNext) directionOut = directionIn;

                var normalIn = new Vector2(-directionIn.y, directionIn.x);
                var normalOut = new Vector2(-directionOut.y, directionOut.x);

                // The miter points along the corner's bisector and is lengthened so both edges keep their width.
                Vector2 miter = normalIn + normalOut;
                float length = miter.magnitude;
                if (length < 1e-4f)
                {
                    miter = normalOut; // the line doubles back on itself
                }
                else
                {
                    miter /= length;
                    miter /= Mathf.Max(Vector2.Dot(miter, normalOut), 1f / MiterLimit);
                }

                buffers.vertices.Add(point);
                buffers.vertices.Add(point);
                buffers.extrusions.Add(new Vector3(miter.x, miter.y, 1f));
                buffers.extrusions.Add(new Vector3(-miter.x, -miter.y, -1f));
            }

            int segments = closed ? count : count - 1;
            for (int i = 0; i < segments; i++)
            {
                int a = baseVertex + i * 2;
                int b = baseVertex + ((i + 1) % count) * 2;
                buffers.indices.Add(a);
                buffers.indices.Add(a + 1);
                buffers.indices.Add(b);
                buffers.indices.Add(b);
                buffers.indices.Add(a + 1);
                buffers.indices.Add(b + 1);
            }
        }
    }
}
