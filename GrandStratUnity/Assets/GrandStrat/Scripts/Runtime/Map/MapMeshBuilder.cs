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

        /// <summary>Vertex colour for a line drawn in the line shader's main style.</summary>
        public static readonly Color32 MainLine = new Color32(255, 255, 255, 255);

        /// <summary>Vertex colour for a line drawn in the line shader's secondary style.</summary>
        public static readonly Color32 SecondaryLine = new Color32(0, 0, 0, 255);

        /// <summary>
        /// One mesh with every province's fill. Its vertices are <see cref="MapGeometry.Points"/>, in
        /// order, so a province's colour can be changed later by rewriting its range of
        /// <paramref name="vertexColors"/> and setting the colours again.
        /// </summary>
        public static Mesh BuildFill(MapGeometry geometry, Color[] vertexColors, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Fill");

            Vector2[] points = geometry.Points;
            var vertices = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++) vertices[i] = points[i];

            mesh.SetVertices(vertices);
            mesh.SetColors(vertexColors);
            mesh.SetIndices(geometry.Triangles, MeshTopology.Triangles, 0, true);
            return mesh;
        }

        /// <summary>Writes one colour over a province's vertices in a fill mesh's colour array.</summary>
        public static void PaintProvince(MapGeometry geometry, int province, Color color, Color[] vertexColors)
        {
            ProvinceShape shape = geometry.Provinces[province];
            int end = shape.firstPoint + shape.pointCount;
            for (int i = shape.firstPoint; i < end; i++) vertexColors[i] = color;
        }

        /// <summary>The fill of a set of provinces, uncoloured. Used for hover and selection overlays.</summary>
        public static Mesh BuildProvinceFill(MapGeometry geometry, IReadOnlyList<int> provinces, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Province Fill");

            int vertexCount = 0, indexCount = 0;
            for (int i = 0; i < provinces.Count; i++)
            {
                ProvinceShape shape = geometry.Provinces[provinces[i]];
                vertexCount += shape.pointCount;
                indexCount += shape.indexCount;
            }

            var vertices = new Vector3[vertexCount];
            var indices = new int[indexCount];
            int vertex = 0, index = 0;
            for (int i = 0; i < provinces.Count; i++)
            {
                ProvinceShape shape = geometry.Provinces[provinces[i]];
                int shift = vertex - shape.firstPoint;
                for (int k = 0; k < shape.pointCount; k++) vertices[vertex++] = geometry.Points[shape.firstPoint + k];
                for (int k = 0; k < shape.indexCount; k++) indices[index++] = geometry.Triangles[shape.firstIndex + k] + shift;
            }

            mesh.SetVertices(vertices);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, true);
            return mesh;
        }

        /// <summary>
        /// Lines along the arcs that <paramref name="include"/> accepts, each arc drawn on its own.
        ///
        /// Each line is a strip of quads whose vertices sit on the centre line and carry, in UV0, the
        /// direction to push them sideways (xy) and which side they are on (z). The line shader does
        /// the pushing in screen pixels, so lines keep their width at any zoom.
        /// </summary>
        /// <param name="arcVertexStart">
        /// If given (one entry per arc, plus one), filled with where each arc's vertices start in the
        /// mesh, so a caller can restyle single arcs through the vertex colours.
        /// </param>
        public static Mesh BuildArcLines(MapGeometry geometry, Func<int, bool> include, Mesh target = null, int[] arcVertexStart = null)
        {
            Mesh mesh = Prepare(target, "Map Lines");
            var buffers = new LineBuffers();
            var run = new List<Vector2>(256);

            for (int a = 0; a < geometry.Arcs.Length; a++)
            {
                if (arcVertexStart != null) arcVertexStart[a] = buffers.vertices.Count;
                if (!include(a)) continue;

                ArcInfo arc = geometry.Arcs[a];
                run.Clear();
                for (int i = 0; i < arc.pointCount; i++) run.Add(geometry.ArcPoints[arc.firstPoint + i]);
                AddRun(run, buffers);
            }

            if (arcVertexStart != null) arcVertexStart[geometry.Arcs.Length] = buffers.vertices.Count;

            buffers.Apply(mesh);
            return mesh;
        }

        /// <summary>Lines through runs of points, each run a line of its own: routes across the map, say.</summary>
        public static Mesh BuildPolylines(IReadOnlyList<List<Vector2>> runs, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Polylines");
            var buffers = new LineBuffers();
            var run = new List<Vector2>(64);

            for (int i = 0; runs != null && i < runs.Count; i++)
            {
                if (runs[i] == null) continue;

                // Copied, because drawing a run tidies it.
                run.Clear();
                run.AddRange(runs[i]);
                AddRun(run, buffers);
            }

            buffers.Apply(mesh);
            return mesh;
        }

        /// <summary>
        /// The outline of a set of provinces: the arcs with the set on one side only, joined end to
        /// end into continuous lines so corners are mitred all the way round.
        /// </summary>
        /// <param name="inSet">Marks the provinces in the set. Indexed by province.</param>
        /// <param name="provinces">The same provinces as a list.</param>
        public static Mesh BuildOutline(MapGeometry geometry, IReadOnlyList<int> provinces, bool[] inSet, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Outline");
            var buffers = new LineBuffers();

            // The arcs on the edge of the set, and which of them meet at each point.
            var edge = new List<int>();
            var arcScratch = new List<int>();
            for (int i = 0; i < provinces.Count; i++)
            {
                arcScratch.Clear();
                geometry.GetProvinceArcs(provinces[i], arcScratch);
                foreach (int a in arcScratch)
                {
                    ArcInfo arc = geometry.Arcs[a];
                    if (arc.seam) continue;
                    if (arc.right >= 0 && inSet[arc.left] && inSet[arc.right]) continue; // inside the set
                    edge.Add(a);
                }
            }

            var atPoint = new Dictionary<Vector2, List<int>>(edge.Count * 2);
            var run = new List<Vector2>(256);
            var used = new HashSet<int>();

            foreach (int a in edge)
            {
                ArcInfo arc = geometry.Arcs[a];
                Vector2 first = geometry.ArcPoints[arc.firstPoint];
                Vector2 last = geometry.ArcPoints[arc.firstPoint + arc.pointCount - 1];
                if (first == last)
                {
                    // An arc that closes on itself is a whole outline already.
                    if (!used.Add(a)) continue;
                    run.Clear();
                    for (int i = 0; i < arc.pointCount; i++) run.Add(geometry.ArcPoints[arc.firstPoint + i]);
                    AddRun(run, buffers);
                    continue;
                }

                Meet(atPoint, first, a);
                Meet(atPoint, last, a);
            }

            foreach (int start in edge)
            {
                if (used.Contains(start)) continue;

                // Walk back to where this line begins (or all the way round, if it is a loop)...
                int current = start;
                bool forwards = true;
                for (int guard = edge.Count; guard > 0; guard--)
                {
                    Vector2 tail = End(geometry, current, !forwards);
                    int previous = Other(atPoint, tail, current, used);
                    if (previous < 0 || previous == start) break;
                    forwards = End(geometry, previous, true) == tail;
                    current = previous;
                }

                // ...then walk it forwards, laying down points.
                run.Clear();
                while (true)
                {
                    used.Add(current);
                    ArcInfo arc = geometry.Arcs[current];
                    for (int i = 0; i < arc.pointCount; i++)
                    {
                        Vector2 point = geometry.ArcPoints[arc.firstPoint + (forwards ? i : arc.pointCount - 1 - i)];
                        if (i > 0 || run.Count == 0) run.Add(point);
                    }

                    Vector2 head = End(geometry, current, forwards);
                    int next = Other(atPoint, head, current, used);
                    if (next < 0) break;
                    forwards = End(geometry, next, false) == head;
                    current = next;
                }

                AddRun(run, buffers);
            }

            buffers.Apply(mesh);
            return mesh;
        }

        /// <summary>
        /// City markers. Each city is a quad collapsed onto the city's position; the point shader
        /// opens it out to a dot of a fixed size in pixels. See the shader for what each channel carries.
        /// </summary>
        public static Mesh BuildCityDots(IReadOnlyList<CityDefinition> cities, IReadOnlyList<Vector2> points, MapStyle style, Mesh target = null)
        {
            Mesh mesh = Prepare(target, "Map Cities");

            int count = cities.Count;
            var vertices = new Vector3[count * 4];
            var corners = new Vector4[count * 4];
            var tiers = new Color32[count * 4];
            var indices = new int[count * 6];

            // Drawn back to front: the least important first, so the dots that matter end up on top.
            for (int slot = 0; slot < count; slot++)
            {
                int city = count - 1 - slot;
                CityDefinition definition = cities[city];
                float size = style.CitySize(definition);
                float capital = definition.IsNationalCapital ? 1f : 0f;
                Color32 tier = TierMask(definition.tier);

                int v = slot * 4;
                for (int corner = 0; corner < 4; corner++)
                {
                    vertices[v + corner] = points[city];
                    tiers[v + corner] = tier;
                }

                corners[v] = new Vector4(-1f, -1f, size, capital);
                corners[v + 1] = new Vector4(-1f, 1f, size, capital);
                corners[v + 2] = new Vector4(1f, 1f, size, capital);
                corners[v + 3] = new Vector4(1f, -1f, size, capital);

                int t = slot * 6;
                indices[t] = v;
                indices[t + 1] = v + 1;
                indices[t + 2] = v + 2;
                indices[t + 3] = v;
                indices[t + 4] = v + 2;
                indices[t + 5] = v + 3;
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, corners);
            mesh.SetColors(tiers);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, true);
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

        static Color32 TierMask(int tier)
        {
            switch (tier)
            {
                case 1: return new Color32(255, 0, 0, 0);
                case 2: return new Color32(0, 255, 0, 0);
                case 3: return new Color32(0, 0, 255, 0);
                default: return new Color32(0, 0, 0, 255);
            }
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

        static void Meet(Dictionary<Vector2, List<int>> atPoint, Vector2 point, int arc)
        {
            if (!atPoint.TryGetValue(point, out List<int> arcs)) atPoint.Add(point, arcs = new List<int>(2));
            arcs.Add(arc);
        }

        /// <summary>An arc's last point when walked in the given direction.</summary>
        static Vector2 End(MapGeometry geometry, int arcIndex, bool forwards)
        {
            ArcInfo arc = geometry.Arcs[arcIndex];
            return geometry.ArcPoints[forwards ? arc.firstPoint + arc.pointCount - 1 : arc.firstPoint];
        }

        /// <summary>Another arc that meets <paramref name="arc"/> at a point and hasn't been drawn yet, or -1.</summary>
        static int Other(Dictionary<Vector2, List<int>> atPoint, Vector2 point, int arc, HashSet<int> used)
        {
            if (!atPoint.TryGetValue(point, out List<int> arcs)) return -1;
            foreach (int candidate in arcs)
            {
                if (candidate != arc && !used.Contains(candidate)) return candidate;
            }

            return -1;
        }

        sealed class LineBuffers
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> extrusions = new List<Vector3>();
            public readonly List<int> indices = new List<int>();

            public void Apply(Mesh mesh)
            {
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, extrusions);
                mesh.SetIndices(indices, MeshTopology.Triangles, 0, true);
            }
        }

        /// <summary>Adds a line through a run of points. A run that ends where it began is drawn as a closed loop.</summary>
        static void AddRun(List<Vector2> points, LineBuffers buffers)
        {
            // Repeated points have no direction to take a corner from.
            int write = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (write > 0 && points[i] == points[write - 1]) continue;
                points[write++] = points[i];
            }

            points.RemoveRange(write, points.Count - write);

            bool closed = points.Count > 3 && points[0] == points[points.Count - 1];
            if (closed) points.RemoveAt(points.Count - 1);
            AddPolyline(points, closed, buffers);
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
